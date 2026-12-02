using FxMap.Abstractions;
using FxMap.Fluent;
using Microsoft.EntityFrameworkCore;

namespace FxMap.Tests.IntegrationTests.EfCore.TypedFilters;

public enum FilterMemberStatus { Active, Deactivated }

public enum FilterRole { Owner, Manager, Designer, Sales }

public enum FilterTier { Free, Pro, Enterprise }

/// <summary>A workshop with its members: the shape of the 2026-12-02 incident (Tenant.Members filtered on two enums).</summary>
public class FilterShop
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public List<FilterMember> Members { get; set; } = [];
}

/// <summary>A member with a property of every type a condition compares.</summary>
public class FilterMember
{
    public Guid Id { get; set; }
    public Guid ShopId { get; set; }
    public string Name { get; set; }
    public string Nickname { get; set; }
    public FilterMemberStatus Status { get; set; }
    public FilterRole Role { get; set; }
    public FilterTier? Tier { get; set; }
    public Guid UserId { get; set; }
    public Guid? ManagerId { get; set; }
    public DateTime JoinedAt { get; set; }
    public DateTime? LeftAt { get; set; }
    public DateTimeOffset LastSeen { get; set; }
    public DateOnly Birthday { get; set; }
    public TimeOnly ShiftStart { get; set; }
    public bool IsAdmin { get; set; }
    public bool? Verified { get; set; }
    public int Level { get; set; }
    public int? Age { get; set; }
    public long Points { get; set; }
    public short Rank { get; set; }
    public decimal Salary { get; set; }
    public double Score { get; set; }
}

public sealed class FilterShopKey : IDistributedKey;

public sealed class FilterShopConfig : EntityConfigureOf<FilterShop>
{
    protected override void Configure()
    {
        Id(x => x.Id);
        DefaultProperty(x => x.Name);
        UseDistributedKey<FilterShopKey>();
    }
}

/// <summary>The view of the incident: the ids of the active members of each role.</summary>
public sealed class FilterShopDirectory
{
    public Guid ShopId { get; set; }
    public List<Guid> OwnerIds { get; set; }
    public List<Guid> ManagerIds { get; set; }
    public List<Guid> InactiveIds { get; set; }
    public int ActiveCount { get; set; }
}

public sealed class FilterShopDirectoryProfile : ProfileOf<FilterShopDirectory>
{
    protected override void Configure() =>
        UseDistributedKey<FilterShopKey>()
            .Of(x => x.ShopId)
            .For(x => x.OwnerIds, "Members:where(Status = 'Active' && Role = 'Owner').UserId")
            .For(x => x.ManagerIds, "Members:where(Status = 'active' && Role = 1).UserId")
            .For(x => x.InactiveIds, "Members:where(Status != 'Active').UserId")
            .For(x => x.ActiveCount, "Members:where(Status = 'Active'):count");
}

/// <summary>The enums are stored as text (<c>HasConversion&lt;string&gt;()</c>), as in the incident; the nullable one as a number.</summary>
public sealed class FilterDbContext(DbContextOptions<FilterDbContext> options) : DbContext(options)
{
    public DbSet<FilterShop> Shops { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FilterShop>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasMany(x => x.Members).WithOne().HasForeignKey(x => x.ShopId);
        });
        modelBuilder.Entity<FilterMember>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Salary).HasPrecision(18, 2);
        });
    }
}

public static class FilterData
{
    public static readonly Guid ShopId = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    public static readonly Guid AnnaUser = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301");
    public static readonly Guid BaoUser = Guid.Parse("11111111-2222-3333-4444-555555555555");
    public static readonly Guid ChiUser = Guid.Parse("22222222-3333-4444-5555-666666666666");
    public static readonly Guid DungUser = Guid.Parse("33333333-4444-5555-6666-777777777777");

    public static FilterShop Shop() => new()
    {
        Id = ShopId,
        Name = "Workshop",
        Members =
        [
            new FilterMember
            {
                Id = Guid.NewGuid(), Name = "Anna", Nickname = "An", Status = FilterMemberStatus.Active,
                Role = FilterRole.Owner, Tier = FilterTier.Pro, UserId = AnnaUser, ManagerId = null,
                JoinedAt = new DateTime(2024, 5, 1, 8, 30, 0, DateTimeKind.Utc), LeftAt = null,
                LastSeen = new DateTimeOffset(2024, 6, 1, 8, 0, 0, TimeSpan.Zero), Birthday = new DateOnly(1990, 1, 15),
                ShiftStart = new TimeOnly(8, 30), IsAdmin = true, Verified = true, Level = 3, Age = 34,
                Points = 5_000_000_000, Rank = 2, Salary = 1500.50m, Score = 9.5
            },
            new FilterMember
            {
                Id = Guid.NewGuid(), Name = "Bao", Nickname = null, Status = FilterMemberStatus.Deactivated,
                Role = FilterRole.Owner, Tier = null, UserId = BaoUser, ManagerId = AnnaUser,
                JoinedAt = new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                LeftAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                LastSeen = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), Birthday = new DateOnly(2000, 12, 31),
                ShiftStart = new TimeOnly(14, 0), IsAdmin = false, Verified = null, Level = 1, Age = null, Points = 10,
                Rank = -1, Salary = 900m, Score = 6.25
            },
            new FilterMember
            {
                Id = Guid.NewGuid(), Name = "Chi", Nickname = "C", Status = FilterMemberStatus.Active,
                Role = FilterRole.Manager, Tier = FilterTier.Free, UserId = ChiUser, ManagerId = AnnaUser,
                JoinedAt = new DateTime(2024, 2, 1, 0, 0, 0, DateTimeKind.Utc), LeftAt = null,
                LastSeen = new DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero), Birthday = new DateOnly(1995, 6, 1),
                ShiftStart = new TimeOnly(9, 0), IsAdmin = false, Verified = false, Level = 2, Age = 29, Points = 300,
                Rank = 1, Salary = 1200m, Score = 7.75
            },
            new FilterMember
            {
                Id = Guid.NewGuid(), Name = "Dung", Nickname = "D", Status = FilterMemberStatus.Active,
                Role = FilterRole.Designer, Tier = FilterTier.Enterprise, UserId = DungUser, ManagerId = ChiUser,
                JoinedAt = new DateTime(2022, 7, 1, 0, 0, 0, DateTimeKind.Utc), LeftAt = null,
                LastSeen = new DateTimeOffset(2024, 5, 1, 0, 0, 0, TimeSpan.Zero), Birthday = new DateOnly(1988, 3, 3),
                ShiftStart = new TimeOnly(22, 0), IsAdmin = false, Verified = true, Level = 4, Age = 36, Points = 50,
                Rank = 3, Salary = 2000m, Score = 8.0
            }
        ]
    };
}
