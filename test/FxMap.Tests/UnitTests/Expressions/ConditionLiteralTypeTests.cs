using FxMap.Accessors.TypeAccessors;
using FxMap.Delegates;
using FxMap.Expressions.Building;
using Shouldly;
using Xunit;

namespace FxMap.Tests.UnitTests.Expressions;

/// <summary>
/// A literal in a condition (<c>:where(...)</c>, <c>:any(...)</c>, <c>:all(...)</c>, a ternary) is compared with a property of
/// any type: the literal becomes a value of the type of the property. Before 5.1.2 only numbers against int/long/double and
/// values of the same type worked: <c>Status = 'Active'</c> on an enum threw "No coercion operator is defined".
/// </summary>
public class ConditionLiteralTypeTests
{
    public enum MemberStatus { Active, Deactivated }

    public enum MemberRole { Owner = 1, Manager = 2, Designer = 3 }

    public enum Tier : byte { Free, Pro, Enterprise }

    [Flags]
    public enum Perm { None = 0, Read = 1, Write = 2, Admin = 4 }

    public class Profile
    {
        public string City { get; set; }
        public int Floor { get; set; }
        public MemberStatus Status { get; set; }
    }

    public class Member
    {
        public string Id { get; set; }
        public MemberStatus Status { get; set; }
        public MemberRole Role { get; set; }
        public Tier? Tier { get; set; }
        public Perm Perms { get; set; }
        public Guid UserId { get; set; }
        public Guid? ManagerId { get; set; }
        public DateTime JoinedAt { get; set; }
        public DateTime? LeftAt { get; set; }
        public DateTimeOffset LastSeen { get; set; }
        public DateOnly Birthday { get; set; }
        public DateOnly? Anniversary { get; set; }
        public TimeOnly ShiftStart { get; set; }
        public TimeSpan ShiftLength { get; set; }
        public bool IsAdmin { get; set; }
        public bool? Verified { get; set; }
        public int Level { get; set; }
        public int? Age { get; set; }
        public long Points { get; set; }
        public short Rank { get; set; }
        public byte Grade { get; set; }
        public uint Visits { get; set; }
        public decimal Salary { get; set; }
        public decimal? Bonus { get; set; }
        public double Score { get; set; }
        public float Rating { get; set; }
        public char Initial { get; set; }
        public string Name { get; set; }
        public string Nickname { get; set; }
        public Profile Profile { get; set; }
    }

    public class Shop
    {
        public string Id { get; set; }
        public List<Member> Members { get; set; } = [];
    }

    private static readonly Guid AnnaId = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301");
    private static readonly Guid BaoId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static readonly Member Anna = new()
    {
        Id = "anna", Status = MemberStatus.Active, Role = MemberRole.Owner, Tier = Tier.Pro, Perms = Perm.Read | Perm.Write,
        UserId = AnnaId, ManagerId = null, JoinedAt = new DateTime(2024, 5, 1, 8, 30, 0, DateTimeKind.Utc), LeftAt = null,
        LastSeen = new DateTimeOffset(2024, 6, 1, 15, 0, 0, TimeSpan.FromHours(7)), Birthday = new DateOnly(1990, 1, 15),
        Anniversary = new DateOnly(2020, 2, 2), ShiftStart = new TimeOnly(8, 30), ShiftLength = TimeSpan.FromHours(8),
        IsAdmin = true, Verified = true, Level = 3, Age = 34, Points = 5_000_000_000, Rank = 2, Grade = 200, Visits = 10,
        Salary = 1500.50m, Bonus = 100m, Score = 9.5, Rating = 4.5f, Initial = 'A', Name = "Anna", Nickname = "An",
        Profile = new Profile { City = "Hanoi", Floor = 5, Status = MemberStatus.Active }
    };

    private static readonly Member Bao = new()
    {
        Id = "bao", Status = MemberStatus.Deactivated, Role = MemberRole.Manager, Tier = null, Perms = Perm.Admin,
        UserId = BaoId, ManagerId = AnnaId, JoinedAt = new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        LeftAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        LastSeen = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), Birthday = new DateOnly(2000, 12, 31),
        Anniversary = null, ShiftStart = new TimeOnly(14, 0), ShiftLength = TimeSpan.FromHours(4), IsAdmin = false,
        Verified = null, Level = 1, Age = null, Points = 10, Rank = -1, Grade = 7, Visits = 0, Salary = 900m, Bonus = null,
        Score = 6.25, Rating = 3f, Initial = 'B', Name = "Bao", Nickname = null,
        Profile = new Profile { City = "Hue", Floor = 1, Status = MemberStatus.Deactivated }
    };

    private static readonly Shop TheShop = new() { Id = "s1", Members = [Anna, Bao] };

    private static readonly GetTypeAccessor Accessors = type => new TypeAccessor(type, _ => null!);

    private static object Evaluate<T>(T model, string expression) where T : class
    {
        var builder = new ProjectionBuilder<T>(
            (System.Linq.Expressions.Expression<Func<T, object>>)(x => x), null!, Accessors);
        return builder.Build([expression]).Compile()(model)[1];
    }

    /// <summary>The ids of the members the condition keeps.</summary>
    private static string[] Where(string condition) =>
        ((IEnumerable<string>)Evaluate(TheShop, $"Members:where({condition}).Id")).ToArray();

    private static string BuildError(string condition) =>
        Should.Throw<Exception>(() => Where(condition)).Message;

    [Theory]
    // enum: the name (any case), the number, both sides of the operator kinds
    [InlineData("Status = 'Active'", "anna")]
    [InlineData("Status = 'active'", "anna")]
    [InlineData("Status = ' Deactivated '", "bao")]
    [InlineData("Status != 'Active'", "bao")]
    [InlineData("Status = 0", "anna")]
    [InlineData("Status = '1'", "bao")]
    [InlineData("Role = 'Owner'", "anna")]
    [InlineData("Role = 2", "bao")]
    [InlineData("Role > 'Owner'", "bao")]
    [InlineData("Role <= 1", "anna")]
    [InlineData("Status = 'Active' && Role = 'Owner'", "anna")]
    [InlineData("Status = 'Active' || Role = 'Manager'", "anna,bao")]
    [InlineData("Status = 'Deactivated', Role = 'Manager'", "bao")]
    // groups between parentheses
    [InlineData("(Status = 'Active' && Role = 'Owner') || Role = 'Manager'", "anna,bao")]
    [InlineData("Status = 'Deactivated' && (Role = 'Owner' || Role = 'Manager')", "bao")]
    [InlineData("((Level > 2))", "anna")]
    [InlineData("(Level > 2 || Level < 2) && (IsAdmin = false)", "bao")]
    // Nullable<enum>
    [InlineData("Tier = 'Pro'", "anna")]
    [InlineData("Tier = 1", "anna")]
    [InlineData("Tier = null", "bao")]
    [InlineData("Tier != null", "anna")]
    [InlineData("Tier >= 'Free'", "anna")]
    // [Flags] enum
    [InlineData("Perms = 'Read, Write'", "anna")]
    [InlineData("Perms = 3", "anna")]
    [InlineData("Perms = 'admin'", "bao")]
    // Guid and Guid?
    [InlineData("UserId = '3f2504e0-4f89-11d3-9a0c-0305e82c3301'", "anna")]
    [InlineData("UserId = '3F2504E0-4F89-11D3-9A0C-0305E82C3301'", "anna")]
    [InlineData("UserId = '{11111111-2222-3333-4444-555555555555}'", "bao")]
    [InlineData("UserId != '3f2504e0-4f89-11d3-9a0c-0305e82c3301'", "bao")]
    [InlineData("ManagerId = '3f2504e0-4f89-11d3-9a0c-0305e82c3301'", "bao")]
    [InlineData("ManagerId = null", "anna")]
    // DateTime, DateTime?, DateTimeOffset, DateOnly, DateOnly?, TimeOnly, TimeSpan
    [InlineData("JoinedAt = '2024-05-01T08:30:00Z'", "anna")]
    [InlineData("JoinedAt > '2024-01-01'", "anna")]
    [InlineData("JoinedAt < '2024-01-01T00:00:00Z'", "bao")]
    [InlineData("LeftAt = null", "anna")]
    [InlineData("LeftAt <= '2024-06-01'", "bao")]
    [InlineData("LastSeen = '2024-06-01T08:00:00Z'", "anna")]
    [InlineData("LastSeen = '2024-06-01T15:00:00+07:00'", "anna")]
    [InlineData("LastSeen < '2024-02-01'", "bao")]
    [InlineData("Birthday = '1990-01-15'", "anna")]
    [InlineData("Birthday >= '1995-01-01'", "bao")]
    [InlineData("Anniversary = null", "bao")]
    [InlineData("Anniversary = '2020-02-02'", "anna")]
    [InlineData("ShiftStart = '08:30'", "anna")]
    [InlineData("ShiftStart > '12:00:00'", "bao")]
    [InlineData("ShiftLength = '08:00:00'", "anna")]
    [InlineData("ShiftLength < '05:00:00'", "bao")]
    // bool and bool?
    [InlineData("IsAdmin = true", "anna")]
    [InlineData("IsAdmin = false", "bao")]
    [InlineData("IsAdmin != true", "bao")]
    [InlineData("IsAdmin = 'true'", "anna")]
    [InlineData("Verified = true", "anna")]
    [InlineData("Verified = null", "bao")]
    [InlineData("Verified != true", "bao")]
    // numbers: int, int?, long, short, byte, uint, decimal, decimal?, double, float
    [InlineData("Level = 3", "anna")]
    [InlineData("Level > 1", "anna")]
    [InlineData("Level >= 1", "anna,bao")]
    [InlineData("Level = '3'", "anna")]
    [InlineData("Level > 2.5", "anna")]
    [InlineData("Level = 2.5", "")]
    [InlineData("Level < 1.5", "bao")]
    [InlineData("Level = null", "")]
    [InlineData("Level != null", "anna,bao")]
    [InlineData("Age = 34", "anna")]
    [InlineData("Age = null", "bao")]
    [InlineData("Age > 30", "anna")]
    [InlineData("Age < 30.5", "")]
    [InlineData("Points > 4000000000", "anna")]
    [InlineData("Points = 10", "bao")]
    [InlineData("Rank = -1", "bao")]
    [InlineData("Rank < 0", "bao")]
    [InlineData("Grade = 200", "anna")]
    [InlineData("Grade < 300", "anna,bao")]
    [InlineData("Grade > -1", "anna,bao")]
    [InlineData("Visits = 0", "bao")]
    [InlineData("Visits > 5", "anna")]
    [InlineData("Salary = 1500.50", "anna")]
    [InlineData("Salary = 1500.5", "anna")]
    [InlineData("Salary < 1000", "bao")]
    [InlineData("Bonus = null", "bao")]
    [InlineData("Bonus >= 100", "anna")]
    [InlineData("Score = 9.5", "anna")]
    [InlineData("Score > 7", "anna")]
    [InlineData("Score < 6.3", "bao")]
    [InlineData("Rating = 4.5", "anna")]
    [InlineData("Rating <= 3", "bao")]
    // char
    [InlineData("Initial = 'A'", "anna")]
    [InlineData("Initial != 'A'", "bao")]
    [InlineData("Initial > 'A'", "bao")]
    // string: =, !=, ordering, contains/startswith/endswith, null
    [InlineData("Name = 'Anna'", "anna")]
    [InlineData("Name != 'Anna'", "bao")]
    [InlineData("Name > 'Anna'", "bao")]
    [InlineData("Name <= 'Anna'", "anna")]
    [InlineData("Name contains 'nn'", "anna")]
    [InlineData("Name startswith 'B'", "bao")]
    [InlineData("Name endswith 'ao'", "bao")]
    [InlineData("Nickname = null", "bao")]
    [InlineData("Nickname != null", "anna")]
    // nested navigation in a condition
    [InlineData("Profile.City = 'Hanoi'", "anna")]
    [InlineData("Profile.Status = 'Active'", "anna")]
    [InlineData("Profile.Floor >= 5", "anna")]
    // a function on the left
    [InlineData("Name:count = 4", "anna")]
    [InlineData("Name:upper = 'BAO'", "bao")]
    [InlineData("JoinedAt:year = 2023", "bao")]
    public void A_literal_is_compared_with_a_property_of_its_type(string condition, string expected)
    {
        Where(condition).ShouldBe(expected.Length == 0 ? [] : expected.Split(','), condition);
    }

    [Theory]
    [InlineData("Status = 'Actve'", "'Actve' is not a value of the enum MemberStatus. Its values are: Active, Deactivated")]
    [InlineData("Status = 5", "5 is not a value of the enum MemberStatus. Its values are: Active = 0, Deactivated = 1")]
    [InlineData("Status = '7'", "'7' is not a value of the enum MemberStatus")]
    [InlineData("Status = 0.5", "0.5 is not a value of the enum MemberStatus")]
    [InlineData("Status = true", "an enum compares with the name of a member between quotes, e.g. 'Active'")]
    [InlineData("Tier = 'Gold'", "Cannot compare 'Tier' (Tier?) with 'Gold'")]
    [InlineData("Perms = 8", "8 is not a value of the enum Perm")]
    [InlineData("UserId = 'abc'", "Cannot compare 'UserId' (Guid) with 'abc': 'abc' is not a Guid")]
    [InlineData("UserId = 5", "write the Guid between quotes")]
    [InlineData("JoinedAt = 'yesterday'", "'yesterday' is not a DateTime")]
    [InlineData("Birthday = '2024-13-45'", "is not a DateOnly")]
    [InlineData("ShiftStart = 'noon'", "is not a TimeOnly")]
    [InlineData("Initial = 'AB'", "'AB' is not a Char")]
    [InlineData("IsAdmin = 1", "a bool compares with true or false")]
    [InlineData("IsAdmin = 'yes'", "a bool compares with true or false")]
    [InlineData("Level = 'three'", "Int32 compares with a number")]
    [InlineData("Level = true", "Int32 compares with a number")]
    [InlineData("Name = true", "write the text between quotes")]
    [InlineData("Level > null", "only '=' and '!=' compare with null")]
    [InlineData("Status contains 'Act'", "'contains' compares text, but 'Status' is MemberStatus")]
    [InlineData("Level startswith '1'", "'startswith' compares text, but 'Level' is Int32")]
    [InlineData("Name contains null", "only '=' and '!=' compare with null")]
    [InlineData("Name endswith true", "'endswith' needs a text")]
    [InlineData("IsAdmin > false", "'>' does not apply to 'IsAdmin' (Boolean)")]
    [InlineData("(Level > 2 Name = 'x'", "Expected ')' after the condition in parentheses")]
    public void A_literal_of_the_wrong_kind_gives_an_error_that_names_the_property(string condition, string message)
    {
        BuildError(condition).ShouldContain(message, Case.Sensitive, condition);
    }

    [Fact]
    public void A_number_is_accepted_against_a_string_property()
    {
        Where("Nickname = 'An'").ShouldBe(["anna"]);
        Evaluate(new Member { Id = "x", Name = "123" }, "Name = 123 ? 'yes' : 'no'").ShouldBe("yes");
        Evaluate(new Member { Id = "x", Name = "x12y" }, "Name contains 12 ? 'yes' : 'no'").ShouldBe("yes");
    }

    [Theory]
    [InlineData("Status = 'Active' ? 'on' : 'off'", "on")]
    [InlineData("Role = 'manager' ? 'm' : 'other'", "other")]
    [InlineData("Tier = 'Pro' && UserId = '3f2504e0-4f89-11d3-9a0c-0305e82c3301' ? 'yes' : 'no'", "yes")]
    [InlineData("JoinedAt >= '2024-01-01' || Level > 10 ? 'new' : 'old'", "new")]
    public void A_ternary_condition_takes_the_same_literals(string expression, string expected)
    {
        Evaluate(Anna, expression).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Members:any(Status = 'Deactivated')", true)]
    [InlineData("Members:any(Role = 'Designer')", false)]
    [InlineData("Members:all(UserId != '00000000-0000-0000-0000-000000000000')", true)]
    [InlineData("Members:all(Tier = 'Pro')", false)]
    public void Any_and_all_take_the_same_literals(string expression, bool expected)
    {
        Evaluate(TheShop, expression).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Members:where(Status = 'Active'):count", 1)]
    [InlineData("Members:where(Role = 'Owner' || Role = 'Manager'):count", 2)]
    public void A_filtered_collection_can_be_counted(string expression, int expected)
    {
        Evaluate(TheShop, expression).ShouldBe(expected);
    }

    [Fact]
    public void The_incident_expression_of_5_1_1_works()
    {
        // Members:where(Status = 'Active' && Role = 'Owner').UserId threw "No coercion operator is defined between types
        // 'System.String' and 'MemberStatus'" in 5.1.1.
        var ids = (IEnumerable<Guid>)Evaluate(TheShop, "Members:where(Status = 'Active' && Role = 'Owner').UserId");

        ids.ShouldBe([AnnaId]);
    }

    [Fact]
    public void A_null_literal_against_a_value_type_is_false_for_equal_and_true_for_not_equal()
    {
        Evaluate(Anna, "Level = null ? 'null' : 'value'").ShouldBe("value");
        Evaluate(Anna, "Status != null ? 'value' : 'null'").ShouldBe("value");
    }

    [Theory]
    [InlineData("2024-05-01T08:30:00Z", DateTimeKind.Utc, 8)]
    [InlineData("2024-05-01T15:30:00+07:00", DateTimeKind.Utc, 8)]
    [InlineData("2024-05-01T08:30:00", DateTimeKind.Unspecified, 8)]
    [InlineData("2024-05-01", DateTimeKind.Unspecified, 0)]
    public void A_date_with_a_zone_is_utc_and_one_without_is_kept_as_written(string text, DateTimeKind kind, int hour)
    {
        var node = new FxMap.Analyzers.BinaryConditionNode(new FxMap.Analyzers.PropertyNode("JoinedAt"),
            FxMap.Analyzers.ComparisonOperator.Equal, FxMap.Analyzers.LiteralNode.String(text));
        var parameter = System.Linq.Expressions.Expression.Parameter(typeof(Member), "m");
        var comparison = (System.Linq.Expressions.BinaryExpression)FxMap.Expressions.Building.ComparisonBuilder.Build(
            System.Linq.Expressions.Expression.Property(parameter, nameof(Member.JoinedAt)), node.Operator,
            (FxMap.Analyzers.LiteralNode)node.Right, "JoinedAt");

        var value = (DateTime)((System.Linq.Expressions.ConstantExpression)comparison.Right).Value!;
        value.Kind.ShouldBe(kind);
        value.Hour.ShouldBe(hour);
    }

    [Fact]
    public void A_property_after_a_collection_is_read_on_each_element()
    {
        var names = (IEnumerable<string>)Evaluate(TheShop, "Members.Name");
        names.ShouldBe(["Anna", "Bao"]);

        var cities = (IEnumerable<string>)Evaluate(TheShop, "Members:where(Level > 0).Profile.City");
        cities.ShouldBe(["Hanoi", "Hue"]);
    }

    public class Company
    {
        public string Id { get; set; }
        public List<Shop> Shops { get; set; } = [];
    }

    [Fact]
    public void A_collection_after_a_collection_is_flattened()
    {
        var company = new Company
        {
            Id = "c", Shops = [TheShop, new Shop { Id = "s2", Members = [new Member { Id = "chi", Status = MemberStatus.Active }] }]
        };

        Evaluate(company, "Shops.Members:count").ShouldBe(3);
        ((IEnumerable<string>)Evaluate(company, "Shops.Members:where(Status = 'Active').Id")).ShouldBe(["anna", "chi"]);
    }

    [Fact]
    public void A_property_of_the_collection_itself_wins_over_one_of_its_elements()
    {
        Evaluate(TheShop, "Members.Count").ShouldBe(2);
    }

    [Fact]
    public void A_property_missing_on_the_collection_and_its_elements_is_an_error()
    {
        Should.Throw<InvalidOperationException>(() => Evaluate(TheShop, "Members.Nope"))
            .Message.ShouldContain("Property 'Nope' not found");
    }

    [Fact]
    public void A_comparison_with_something_else_than_a_literal_on_the_right_is_an_error()
    {
        var node = new FxMap.Analyzers.BinaryConditionNode(new FxMap.Analyzers.PropertyNode("Level"),
            FxMap.Analyzers.ComparisonOperator.Equal, new FxMap.Analyzers.PropertyNode("Rank"));

        Should.Throw<InvalidOperationException>(() => LinqExpressionBuilder.Build<Member>(node, Accessors))
            .Message.ShouldContain("The right side of the comparison with 'Level' must be a literal");
    }

    [Theory]
    [InlineData("Level", "Level")]
    [InlineData("Profile.City", "Profile.City")]
    [InlineData("Name:upper = 'X'", "Name:upper")]
    public void An_error_names_the_left_side_as_it_is_written(string left, string expected)
    {
        var node = FxMap.Analyzers.ExpressionParser.Parse($"{left.Split(' ')[0]} > null ? 1 : 2");
        Should.Throw<InvalidOperationException>(() => LinqExpressionBuilder.Build<Member>(node, Accessors))
            .Message.ShouldBe($"'{expected}' > null: only '=' and '!=' compare with null.");
    }
}
