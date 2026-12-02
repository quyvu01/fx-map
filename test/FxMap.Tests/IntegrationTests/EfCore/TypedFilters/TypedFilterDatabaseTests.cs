using FxMap.Tests.ProviderTests;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FxMap.Tests.IntegrationTests.EfCore.TypedFilters;

/// <summary>SQLite in memory: a real SQL translation that every <c>dotnet test</c> runs (no server needed).</summary>
public sealed class SqliteTypedFilterTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;

    public SqliteTypedFilterTests()
    {
        _connection.Open();
        _provider = TypedFilterScenarios.CreateProvider(o => o.UseSqlite(_connection));
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    // EF Core cannot compare a DateTimeOffset in SQLite (it refuses to translate it), so that case runs on PostgreSQL only.
    [Fact]
    public Task Every_condition_keeps_the_expected_members() =>
        TypedFilterScenarios.Every_condition_keeps_the_expected_members(_provider,
            TypedFilterScenarios.Cases.Where(c => c.Everywhere));

    [Fact]
    public Task The_profile_of_the_incident_fills_the_directory() =>
        TypedFilterScenarios.The_profile_of_the_incident_fills_the_directory(_provider);

    [Fact]
    public Task A_wrong_enum_name_fails_with_the_valid_names() =>
        TypedFilterScenarios.A_wrong_enum_name_fails_with_the_valid_names(_provider);
}

/// <summary>The same conditions against a real PostgreSQL (set FXMAP_TEST_POSTGRES to run them).</summary>
[Collection(ProviderTestsCollection.Name)]
public sealed class PostgresTypedFilterTests : IDisposable
{
    private readonly string _server = ProviderEnvironment.Get(ProviderEnvironment.Postgres);
    private readonly string _database = $"fxmap_filters_{Guid.NewGuid():N}";
    private readonly Lazy<ServiceProvider> _provider;

    public PostgresTypedFilterTests()
    {
        _provider = new Lazy<ServiceProvider>(() =>
        {
            var connectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ToString();
            return TypedFilterScenarios.CreateProvider(o => o.UseNpgsql(connectionString));
        });
    }

    public void Dispose()
    {
        if (!_provider.IsValueCreated) return;
        _provider.Value.Dispose();
        NpgsqlConnection.ClearAllPools();
        using var connection = new NpgsqlConnection(_server);
        connection.Open();
        using var drop = connection.CreateCommand();
        drop.CommandText = $"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)";
        drop.ExecuteNonQuery();
    }

    [PostgresFact]
    public Task Every_condition_keeps_the_expected_members() =>
        TypedFilterScenarios.Every_condition_keeps_the_expected_members(_provider.Value, TypedFilterScenarios.Cases);

    [PostgresFact]
    public Task The_profile_of_the_incident_fills_the_directory() =>
        TypedFilterScenarios.The_profile_of_the_incident_fills_the_directory(_provider.Value);

    [PostgresFact]
    public Task A_wrong_enum_name_fails_with_the_valid_names() =>
        TypedFilterScenarios.A_wrong_enum_name_fails_with_the_valid_names(_provider.Value);
}
