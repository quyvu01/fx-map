using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using FxMap.Analyzers;

namespace FxMap.Expressions.Building;

/// <summary>
/// Builds the comparison of a condition (<c>Status = 'Active'</c>, <c>Level &gt; 2</c>, <c>Name contains 'an'</c>): the literal on the
/// right is turned into a constant of the type of the property on the left, so that the comparison is the one C# would write
/// (<c>x.Status == MemberStatus.Active</c>) and a LINQ provider such as EF Core can translate it.
/// </summary>
/// <remarks>
/// A literal that cannot be turned into the type of the property is an <see cref="InvalidOperationException"/> that names the
/// property, its type and the literal, when the expression is built (before the query reaches the database).
/// </remarks>
internal static class ComparisonBuilder
{
    private static readonly MethodInfo StringContainsMethod =
        typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;

    private static readonly MethodInfo StringStartsWithMethod =
        typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;

    private static readonly MethodInfo StringEndsWithMethod =
        typeof(string).GetMethod(nameof(string.EndsWith), [typeof(string)])!;

    private static readonly MethodInfo StringCompareMethod =
        typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>Builds <c>left op right</c>, where <paramref name="right"/> is the literal of the condition.</summary>
    /// <param name="left">The property (or function) on the left of the operator.</param>
    /// <param name="op">The operator.</param>
    /// <param name="right">The literal on the right of the operator.</param>
    /// <param name="leftText">How the left side is written in the expression, for the errors.</param>
    public static Expression Build(Expression left, ComparisonOperator op, LiteralNode right, string leftText)
    {
        var (leftOperand, rightOperand) = Coerce(left, op, right, leftText);
        return Compare(leftOperand, op, rightOperand, leftText);
    }

    private static (Expression Left, Expression Right) Coerce(Expression left, ComparisonOperator op, LiteralNode literal,
        string leftText)
    {
        var leftType = left.Type;
        var nullableUnderlying = Nullable.GetUnderlyingType(leftType);
        var valueType = nullableUnderlying ?? leftType;

        if (literal.LiteralType == LiteralType.Null)
        {
            if (op is not (ComparisonOperator.Equal or ComparisonOperator.NotEqual))
                throw new InvalidOperationException(
                    $"'{leftText}' {OperatorText(op)} null: only '=' and '!=' compare with null.");

            // A reference type or Nullable<T> compares with a null of its own type. A value type that cannot be null
            // (int, an enum...) is lifted to Nullable<T>, as C# does: x.Level == null is false, x.Level != null is true.
            if (!leftType.IsValueType || nullableUnderlying != null)
                return (left, Expression.Constant(null, leftType));

            var lifted = typeof(Nullable<>).MakeGenericType(leftType);
            return (Expression.Convert(left, lifted), Expression.Constant(null, lifted));
        }

        if (op is ComparisonOperator.Contains or ComparisonOperator.StartsWith or ComparisonOperator.EndsWith)
        {
            if (leftType != typeof(string))
                throw new InvalidOperationException(
                    $"'{OperatorText(op)}' compares text, but '{leftText}' is {TypeName(leftType)}.");

            var text = literal.LiteralType switch
            {
                LiteralType.String => (string)literal.Value,
                LiteralType.Number => ((decimal)literal.Value).ToString(Invariant),
                _ => throw new InvalidOperationException(
                    $"'{leftText}' {OperatorText(op)} {LiteralText(literal)}: '{OperatorText(op)}' needs a text, e.g. '{OperatorText(op)} 'abc''.")
            };
            return (left, Expression.Constant(text, typeof(string)));
        }

        if (TryConvert(literal, valueType, out var converted, out var reason))
            return (left, Expression.Constant(converted, leftType));

        // A number that an integral property cannot hold exactly (Level > 2.5, Grade < 300 on a byte): compare as double,
        // which every database translates, instead of cutting the literal to the type of the property.
        if (literal.LiteralType == LiteralType.Number && IsIntegral(valueType))
        {
            var doubleType = nullableUnderlying != null ? typeof(double?) : typeof(double);
            var value = (double)(decimal)literal.Value;
            return (Expression.Convert(left, doubleType), Expression.Constant(value, doubleType));
        }

        if (reason is null)
        {
            // Not a type FxMap knows: keep what 5.1.1 did (a conversion operator defined on the type of the property, e.g. an
            // implicit operator from string of a value object), and name the property when there is none.
            try
            {
                var constant = Expression.Constant(literal.Value, literal.Value.GetType());
                return (left, Expression.Convert(constant, leftType));
            }
            catch (InvalidOperationException)
            {
                reason = $"{TypeName(leftType)} has no conversion from {TypeName(literal.Value.GetType())}";
            }
        }

        throw new InvalidOperationException(
            $"Cannot compare '{leftText}' ({TypeName(leftType)}) with {LiteralText(literal)}: {reason}.");
    }

    /// <summary>
    /// Turns the literal into a value of <paramref name="type"/>. False with a <paramref name="reason"/> when the literal is wrong
    /// for the type; false with no reason when the type is not one FxMap knows.
    /// </summary>
    private static bool TryConvert(LiteralNode literal, Type type, out object value, out string reason)
    {
        value = null;
        reason = null;
        var raw = literal.Value;

        if (type == typeof(object))
        {
            value = raw;
            return true;
        }

        if (type.IsEnum) return TryConvertEnum(literal, type, out value, out reason);

        if (type == typeof(string))
        {
            switch (literal.LiteralType)
            {
                case LiteralType.String:
                    value = raw;
                    return true;
                case LiteralType.Number:
                    value = ((decimal)raw).ToString(Invariant);
                    return true;
                default:
                    reason = "write the text between quotes, e.g. 'true'";
                    return false;
            }
        }

        if (type == typeof(bool))
        {
            if (literal.LiteralType == LiteralType.Boolean)
            {
                value = raw;
                return true;
            }

            if (literal.LiteralType == LiteralType.String && bool.TryParse((string)raw, out var parsed))
            {
                value = parsed;
                return true;
            }

            reason = "a bool compares with true or false";
            return false;
        }

        if (IsNumeric(type))
        {
            decimal number;
            switch (literal.LiteralType)
            {
                case LiteralType.Number:
                    number = (decimal)raw;
                    break;
                case LiteralType.String when decimal.TryParse((string)raw, NumberStyles.Number, Invariant, out var parsed):
                    number = parsed;
                    break;
                default:
                    reason = $"{TypeName(type)} compares with a number, e.g. 42 or 4.2";
                    return false;
            }

            return TryConvertNumber(number, type, out value, out reason);
        }

        if (literal.LiteralType != LiteralType.String)
        {
            if (!IsKnownTextType(type)) return false;
            reason = $"write the {TypeName(type)} between quotes, e.g. {Example(type)}";
            return false;
        }

        var text = ((string)raw).Trim();
        var ok = type switch
        {
            _ when type == typeof(Guid) => TryParse(Guid.TryParse(text, out var g), g, out value),
            // '2024-05-01T08:30:00Z' and '...+07:00' are UTC (Kind Utc, what Npgsql needs for timestamptz); a text without a zone
            // ('2024-05-01') is that date and time as written (Kind Unspecified), never the local time of the server.
            _ when type == typeof(DateTime) => TryParse(
                DateTime.TryParse(text, Invariant, DateTimeStyles.AdjustToUniversal, out var d), d, out value),
            _ when type == typeof(DateTimeOffset) => TryParse(
                DateTimeOffset.TryParse(text, Invariant, DateTimeStyles.AssumeUniversal, out var o), o, out value),
            _ when type == typeof(DateOnly) => TryParse(
                DateOnly.TryParse(text, Invariant, DateTimeStyles.None, out var dateOnly), dateOnly, out value),
            _ when type == typeof(TimeOnly) => TryParse(
                TimeOnly.TryParse(text, Invariant, DateTimeStyles.None, out var timeOnly), timeOnly, out value),
            _ when type == typeof(TimeSpan) => TryParse(TimeSpan.TryParse(text, Invariant, out var span), span, out value),
            _ when type == typeof(char) => TryParse(((string)raw).Length == 1, ((string)raw).Length == 1 ? ((string)raw)[0] : default,
                out value),
            _ => (bool?)null
        };

        if (ok is null) return false;
        if (ok.Value) return true;

        reason = $"'{raw}' is not a {TypeName(type)}, e.g. {Example(type)}";
        return false;
    }

    private static bool? TryParse<T>(bool parsed, T result, out object value)
    {
        value = parsed ? result : null;
        return parsed;
    }

    private static bool TryConvertEnum(LiteralNode literal, Type enumType, out object value, out string reason)
    {
        value = null;
        reason = null;
        switch (literal.LiteralType)
        {
            case LiteralType.String:
            {
                var text = ((string)literal.Value).Trim();
                // A name (any case) or the number of a member: 'Active', 'active', '0'. A name that is not a member is an error
                // (Enum.TryParse would also take any number, so a number has to be a member too, unless the enum is [Flags]).
                if (text.Length > 0 && Enum.TryParse(enumType, text, ignoreCase: true, out var parsed) &&
                    (!IsNumberText(text) || IsMember(enumType, parsed)))
                {
                    value = parsed;
                    return true;
                }

                reason = $"'{literal.Value}' is not a value of the enum {enumType.Name}. Its values are: " +
                         string.Join(", ", Enum.GetNames(enumType));
                return false;
            }
            case LiteralType.Number:
            {
                var number = (decimal)literal.Value;
                if (number == decimal.Truncate(number) && number >= long.MinValue && number <= ulong.MaxValue)
                {
                    var candidate = number < 0
                        ? Enum.ToObject(enumType, (long)number)
                        : Enum.ToObject(enumType, (ulong)number);
                    if (IsMember(enumType, candidate))
                    {
                        value = candidate;
                        return true;
                    }
                }

                reason = $"{number.ToString(Invariant)} is not a value of the enum {enumType.Name}. Its values are: " +
                         string.Join(", ", Enum.GetValues(enumType).Cast<object>()
                             .Select(v => $"{v} = {Convert.ToDecimal(v, Invariant).ToString(Invariant)}"));
                return false;
            }
            default:
                reason = $"an enum compares with the name of a member between quotes, e.g. '{Enum.GetNames(enumType).FirstOrDefault()}'";
                return false;
        }
    }

    private static bool IsNumberText(string text) => text[0] is '-' or '+' || char.IsDigit(text[0]);

    private static bool IsMember(Type enumType, object value)
    {
        if (Enum.IsDefined(enumType, value)) return true;
        if (!enumType.IsDefined(typeof(FlagsAttribute), false)) return false;

        // A combination of flags: every bit belongs to a member.
        var bits = Convert.ToUInt64(value, Invariant);
        var all = Enum.GetValues(enumType).Cast<object>().Aggregate(0UL, (acc, v) => acc | Convert.ToUInt64(v, Invariant));
        return (bits & ~all) == 0;
    }

    private static bool TryConvertNumber(decimal number, Type type, out object value, out string reason)
    {
        value = null;
        reason = null;

        if (type == typeof(decimal))
        {
            value = number;
            return true;
        }

        if (type == typeof(double))
        {
            value = (double)number;
            return true;
        }

        if (type == typeof(float))
        {
            value = (float)number;
            return true;
        }

        // Integral: only a whole number in the range of the type (the caller compares as double otherwise).
        if (number != decimal.Truncate(number)) return false;
        try
        {
            value = Convert.ChangeType(number, type, Invariant);
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private static Expression Compare(Expression left, ComparisonOperator op, Expression right, string leftText)
    {
        switch (op)
        {
            case ComparisonOperator.Contains:
                return Expression.Call(left, StringContainsMethod, right);
            case ComparisonOperator.StartsWith:
                return Expression.Call(left, StringStartsWithMethod, right);
            case ComparisonOperator.EndsWith:
                return Expression.Call(left, StringEndsWithMethod, right);
            case ComparisonOperator.Equal:
                return Expression.Equal(left, right);
            case ComparisonOperator.NotEqual:
                return Expression.NotEqual(left, right);
        }

        var type = Nullable.GetUnderlyingType(left.Type) ?? left.Type;

        if (type == typeof(string))
        {
            // string has no < operator: string.Compare(a, b) > 0, which EF Core translates to a > b.
            var compare = Expression.Call(StringCompareMethod, left, right);
            return Order(op, compare, Expression.Constant(0));
        }

        if (type.IsEnum || type == typeof(char))
        {
            // As C# does: an enum is ordered by its number, a char by its code.
            var target = type.IsEnum ? Enum.GetUnderlyingType(type) : typeof(int);
            if (Nullable.GetUnderlyingType(left.Type) != null) target = typeof(Nullable<>).MakeGenericType(target);
            return Order(op, Expression.Convert(left, target), Expression.Convert(right, target));
        }

        try
        {
            return Order(op, left, right);
        }
        catch (InvalidOperationException)
        {
            throw new InvalidOperationException(
                $"'{OperatorText(op)}' does not apply to '{leftText}' ({TypeName(left.Type)}): it has no order. Use '=' or '!='.");
        }
    }

    private static BinaryExpression Order(ComparisonOperator op, Expression left, Expression right) => op switch
    {
        ComparisonOperator.GreaterThan => Expression.GreaterThan(left, right),
        ComparisonOperator.LessThan => Expression.LessThan(left, right),
        ComparisonOperator.GreaterThanOrEqual => Expression.GreaterThanOrEqual(left, right),
        ComparisonOperator.LessThanOrEqual => Expression.LessThanOrEqual(left, right),
        _ => throw new InvalidOperationException($"Unknown operator: {op}")
    };

    private static bool IsIntegral(Type type) =>
        type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) ||
        type == typeof(sbyte) || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort);

    private static bool IsNumeric(Type type) =>
        IsIntegral(type) || type == typeof(decimal) || type == typeof(double) || type == typeof(float);

    private static bool IsKnownTextType(Type type) =>
        type == typeof(Guid) || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(DateOnly) ||
        type == typeof(TimeOnly) || type == typeof(TimeSpan) || type == typeof(char);

    private static string Example(Type type) => type switch
    {
        _ when type == typeof(Guid) => "'3f2504e0-4f89-11d3-9a0c-0305e82c3301'",
        _ when type == typeof(DateTime) => "'2024-05-01' or '2024-05-01T08:30:00Z'",
        _ when type == typeof(DateTimeOffset) => "'2024-05-01T08:30:00+07:00'",
        _ when type == typeof(DateOnly) => "'2024-05-01'",
        _ when type == typeof(TimeOnly) => "'08:30' or '08:30:15'",
        _ when type == typeof(TimeSpan) => "'01:30:00' or '2.04:00:00'",
        _ when type == typeof(char) => "'A'",
        _ => "'...'"
    };

    private static string TypeName(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        return underlying != null ? $"{underlying.Name}?" : type.Name;
    }

    private static string LiteralText(LiteralNode literal) => literal.LiteralType switch
    {
        LiteralType.String => $"'{literal.Value}'",
        LiteralType.Number => ((decimal)literal.Value).ToString(Invariant),
        LiteralType.Boolean => (bool)literal.Value ? "true" : "false",
        _ => "null"
    };

    private static string OperatorText(ComparisonOperator op) => op switch
    {
        ComparisonOperator.Equal => "=",
        ComparisonOperator.NotEqual => "!=",
        ComparisonOperator.GreaterThan => ">",
        ComparisonOperator.LessThan => "<",
        ComparisonOperator.GreaterThanOrEqual => ">=",
        ComparisonOperator.LessThanOrEqual => "<=",
        ComparisonOperator.Contains => "contains",
        ComparisonOperator.StartsWith => "startswith",
        ComparisonOperator.EndsWith => "endswith",
        _ => op.ToString()
    };

    /// <summary>How a node on the left of a comparison is written in the expression: Status, User.Name, Name:length.</summary>
    public static string Describe(ExpressionNode node) => node switch
    {
        PropertyNode p => p.Name,
        NavigationNode n => string.Join(".", n.Segments.Select(Describe)),
        FunctionNode f => $"{Describe(f.Source)}:{f.FunctionName.ToString().ToLowerInvariant()}",
        _ => node.GetType().Name
    };
}
