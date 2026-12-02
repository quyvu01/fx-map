using FxMap.Abstractions;
using FxMap.EntityFrameworkCore.Extensions;
using FxMap.Extensions;
using FxMap.Models;
using FxMap.Tests.ProviderTests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace FxMap.Tests.IntegrationTests.EfCore.TypedFilters;

/// <summary>
/// The conditions of <c>:where(...)</c> on every type, through the real pipeline (mapper, EF Core handler, SQL of the database):
/// the literal is a value of the type of the property, so EF Core translates the comparison (also through
/// <c>HasConversion&lt;string&gt;()</c>).
/// </summary>
public static class TypedFilterScenarios
{
    /// <summary>A condition and the members it keeps. <c>Everywhere</c> is false where SQLite cannot compare the type in SQL.</summary>
    public sealed record Case(string Condition, string Expected, bool Everywhere = true)
    {
        public override string ToString() => Condition;
    }

    public static readonly Case[] Cases =
    [
        // enum stored as text
        new("Status = 'Active' && Role = 'Owner'", "Anna"),
        new("Status = 'active'", "Anna,Chi,Dung"),
        new("Status != 'Active'", "Bao"),
        new("Status = 1", "Bao"),
        new("Role = 'Manager' || Role = 'Designer'", "Chi,Dung"),
        new("Role = 2", "Dung"),
        new("(Status = 'Active' && Role = 'Owner') || Role = 'Designer'", "Anna,Dung"),
        // Nullable<enum> stored as a number
        new("Tier = 'Pro'", "Anna"),
        new("Tier = null", "Bao"),
        new("Tier != null", "Anna,Chi,Dung"),
        new("Tier >= 'Pro'", "Anna,Dung"),
        new("Tier < 1", "Chi"),
        // Guid, Guid?
        new("UserId = '3f2504e0-4f89-11d3-9a0c-0305e82c3301'", "Anna"),
        new("UserId = '3F2504E0-4F89-11D3-9A0C-0305E82C3301'", "Anna"),
        new("ManagerId = '3f2504e0-4f89-11d3-9a0c-0305e82c3301'", "Bao,Chi"),
        new("ManagerId = null", "Anna"),
        // DateTime (UTC), DateTime?, DateTimeOffset, DateOnly, TimeOnly
        new("JoinedAt = '2024-05-01T08:30:00Z'", "Anna"),
        new("JoinedAt > '2024-01-01T00:00:00Z'", "Anna,Chi"),
        new("JoinedAt = '2024-05-01T15:30:00+07:00'", "Anna"),
        new("LeftAt = null", "Anna,Chi,Dung"),
        new("LeftAt < '2024-06-01T00:00:00Z'", "Bao"),
        new("LastSeen = '2024-06-01T08:00:00Z'", "Anna"),
        new("LastSeen < '2024-02-01T00:00:00+00:00'", "Bao", Everywhere: false),
        new("Birthday = '1990-01-15'", "Anna"),
        new("Birthday >= '1995-01-01'", "Bao,Chi"),
        new("ShiftStart = '08:30'", "Anna"),
        new("ShiftStart > '12:00'", "Bao,Dung"),
        // bool, bool?
        new("IsAdmin = true", "Anna"),
        new("IsAdmin != true", "Bao,Chi,Dung"),
        new("Verified = false", "Chi"),
        new("Verified = null", "Bao"),
        // numbers
        new("Level = 3", "Anna"),
        new("Level >= 2 && Level < 4", "Anna,Chi"),
        new("Level > 2.5", "Anna,Dung"),
        new("Level = null", ""),
        new("Age = null", "Bao"),
        new("Age > 30", "Anna,Dung"),
        new("Points > 4000000000", "Anna"),
        new("Rank < 0", "Bao"),
        new("Salary = 1500.50", "Anna"),
        new("Salary >= 1200", "Anna,Chi,Dung"),
        new("Score > 7.5", "Anna,Chi,Dung"),
        new("Score = 6.25", "Bao"),
        // string
        new("Name = 'Chi'", "Chi"),
        new("Name > 'Bao'", "Chi,Dung"),
        new("Name contains 'n'", "Anna,Dung"),
        new("Name startswith 'B'", "Bao"),
        new("Nickname = null", "Bao"),
        new("Nickname != null", "Anna,Chi,Dung")
    ];

    public static ServiceProvider CreateProvider(Action<DbContextOptionsBuilder> useDatabase)
    {
        var services = new ServiceCollection();
        services.AddDbContext<FilterDbContext>(useDatabase);
        services.AddFxMap(cfg =>
            {
                cfg.AddEntityConfigs(typeof(FilterShopConfig));
                cfg.AddProfileConfigs(typeof(FilterShopDirectoryProfile));
                cfg.ThrowIfException();
            })
            .AddEntityFrameworkCore(c => c.AddDbContexts(typeof(FilterDbContext)));
        var provider = services.BuildServiceProvider();

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FilterDbContext>();
        db.Database.EnsureCreated();
        db.Shops.Add(FilterData.Shop());
        db.SaveChanges();
        return provider;
    }

    /// <summary>
    /// The names of the members kept by each condition, one request per condition (in one request, every collection would be
    /// one more join of the same SQL query).
    /// </summary>
    public static async Task Every_condition_keeps_the_expected_members(IServiceProvider provider, IEnumerable<Case> cases)
    {
        var failures = new List<string>();
        foreach (var c in cases)
        {
            var expression = $"Members:where({c.Condition}):orderBy(Name).Name";
            try
            {
                await using var scope = provider.CreateAsyncScope();
                var response = await scope.ServiceProvider.GetRequiredService<IDistributedMapper>()
                    .FetchDataAsync<FilterShopKey>(new DistributedMapRequest([FilterData.ShopId.ToString()], [expression]));
                var row = response.Items.ShouldHaveSingleItem();
                var names = ProviderScenarios.ValueOf<List<string>>(row, expression) ?? [];
                var expected = c.Expected.Length == 0 ? [] : c.Expected.Split(',');
                if (!names.SequenceEqual(expected))
                    failures.Add($"{c.Condition}: got [{string.Join(",", names)}], expected [{c.Expected}]");
            }
            catch (Exception e)
            {
                failures.Add($"{c.Condition}: {e.GetType().Name}: {e.Message}");
            }
        }

        failures.ShouldBeEmpty();
    }

    /// <summary>The profile of the incident fills the view (5.1.1 threw "No coercion operator ... String and MemberStatus").</summary>
    public static async Task The_profile_of_the_incident_fills_the_directory(IServiceProvider provider)
    {
        var view = new FilterShopDirectory { ShopId = FilterData.ShopId };

        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDistributedMapper>().MapDataAsync(view);

        view.OwnerIds.ShouldBe([FilterData.AnnaUser]);
        view.ManagerIds.ShouldBe([FilterData.ChiUser]);
        view.InactiveIds.ShouldBe([FilterData.BaoUser]);
        view.ActiveCount.ShouldBe(3);
    }

    /// <summary>A literal that is not a value of the type fails the request with a message that names the property.</summary>
    public static async Task A_wrong_enum_name_fails_with_the_valid_names(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var mapper = scope.ServiceProvider.GetRequiredService<IDistributedMapper>();

        var error = await Should.ThrowAsync<Exception>(() => mapper.FetchDataAsync<FilterShopKey>(
            new DistributedMapRequest([FilterData.ShopId.ToString()], ["Members:where(Status = 'Actve'):count"])));

        error.ToString().ShouldContain("'Actve' is not a value of the enum FilterMemberStatus. Its values are: Active, Deactivated");
    }
}
