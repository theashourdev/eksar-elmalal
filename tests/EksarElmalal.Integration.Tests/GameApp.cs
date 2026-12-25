using EksarElmalal.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EksarElmalal.Integration.Tests;

/// <summary>
/// Runs the real app on its own throwaway database, which is dropped afterwards.
/// Set EKSAR_TEST_SQL to use a server other than LocalDB.
/// </summary>
public sealed class GameApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _connectionString = new SqlConnectionStringBuilder(
        Environment.GetEnvironmentVariable("EKSAR_TEST_SQL")
        ?? @"Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True")
    {
        InitialCatalog = $"EksarElmalal_Test_{Guid.NewGuid():N}",
    }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Game", _connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");

        // Every test shares one address here. HardeningTests sets its own limits.
        builder.UseSetting("RateLimits:AddressCreationsPerTenMinutes", "100000");
        builder.UseSetting("RateLimits:AddressBurst", "100000");
        builder.UseSetting("RateLimits:VisitorBurst", "100000");

        // Short enough to wait for in a test.
        builder.UseSetting("Game:DisconnectGraceSeconds", "1");
        builder.UseSetting("Game:HostHandoverSeconds", "3");
        builder.UseSetting("Game:VoteSeconds", "5");
    }

    public async Task WithDb(Func<GameDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<GameDbContext>());
    }

    public async Task InitializeAsync()
    {
        try
        {
            _ = Services; // Starts the app, which migrates and seeds.
        }
        catch
        {
            await DropDatabaseAsync(); // xUnit skips disposal when initialization fails.
            throw;
        }
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await DropDatabaseAsync();
    }

    // Independent of the app's services, which may not exist if startup failed.
    private async Task DropDatabaseAsync()
    {
        await using var db = new GameDbContext(
            new DbContextOptionsBuilder<GameDbContext>().UseSqlServer(_connectionString).Options);
        await db.Database.EnsureDeletedAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class GameAppCollection : ICollectionFixture<GameApp>
{
    public const string Name = "Game app";
}
