using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Respawn;
using Testcontainers.MsSql;
using Xunit;

namespace IntegrationTests;

/// <summary>
/// One SQL Server container for the whole test run (a collection fixture), with the real schema from sql/schema.sql,
/// and the API hosted in memory against it. Respawn empties the tables before each test: the only isolation method.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // Pinned to the tag used everywhere else in this portfolio, so the image is pulled once.
    private readonly MsSqlContainer _container = new MsSqlBuilder()
        .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    private Respawner _respawner = null!;
    public string ConnectionString { get; private set; } = "";
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public TimeSpan StartupTime { get; private set; }

    public async Task InitializeAsync()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await _container.StartAsync();

        var master = _container.GetConnectionString();
        await ExecuteAsync(master, "CREATE DATABASE invoices;");
        ConnectionString = new SqlConnectionStringBuilder(master) { InitialCatalog = "invoices" }.ConnectionString;
        await ExecuteAsync(ConnectionString, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql")));

        await using (var connection = new SqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
                DbAdapter = DbAdapter.SqlServer,
                TablesToInclude = ["invoices", "invoice_lines"],
                WithReseed = true,
            });
        }

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseSetting("ConnectionStrings:Invoices", ConnectionString));
        StartupTime = watch.Elapsed;
    }

    public async Task ResetAsync()
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner.ResetAsync(connection);
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _container.DisposeAsync();
    }

    public static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
