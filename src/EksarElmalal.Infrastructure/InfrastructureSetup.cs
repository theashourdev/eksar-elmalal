using EksarElmalal.Application.Questions;
using EksarElmalal.Application.Sessions;
using EksarElmalal.Infrastructure.Cleanup;
using EksarElmalal.Infrastructure.Persistence;
using EksarElmalal.Infrastructure.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Infrastructure;

public sealed class DatabaseOptions
{
    public const string Section = "Database";

    /// <summary>Convenient in development. On a host, prefer applying the migration script during deployment.</summary>
    public bool MigrateOnStartup { get; init; }

    public bool SeedOnStartup { get; init; } = true;
}

public static class InfrastructureSetup
{
    // SQL Server 2019 features only, so any supported SQL Server or Azure SQL host works.
    private const int SqlCompatibilityLevel = 150;

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.Section));
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContext<GameDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString("Game");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("Set the connection string ConnectionStrings:Game.");
            options.UseSqlServer(connectionString, sql => sql
                .UseCompatibilityLevel(SqlCompatibilityLevel)
                .EnableRetryOnFailure());
        });
        services.AddScoped<QuestionBankSeeder>();
        services.AddScoped<IGameStore, GameStore>();
        services.AddScoped<IQuestionStore, QuestionStore>();
        services.AddScoped<GameService>();
        services.AddScoped<QuestionLibrary>();

        // A new source of questions only needs to be added here.
        services.AddScoped<DeckBuilder>();
        services.AddScoped<IQuestionSourceProvider, BankQuestions>();
        services.AddScoped<IQuestionSourceProvider, HostQuestions>();
        services.AddScoped<IQuestionSourceProvider, RoomQuestions>();

        services.AddScoped<DataCleanup>();
        services.AddOptions<CleanupOptions>().BindConfiguration(CleanupOptions.Section)
            .Validate(o => o.AreValid(), $"The {CleanupOptions.Section} configuration section has values out of range.")
            .ValidateOnStart();
        services.AddSingleton<SessionGate>();
        services.AddSingleton<RoomRegistry>();
        services.AddHealthChecks().AddDbContextCheck<GameDbContext>();
        return services;
    }

    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;

        if (options.MigrateOnStartup)
            await scope.ServiceProvider.GetRequiredService<GameDbContext>().Database.MigrateAsync(ct);
        if (options.SeedOnStartup)
            await scope.ServiceProvider.GetRequiredService<QuestionBankSeeder>().SeedAsync(ct);
    }
}
