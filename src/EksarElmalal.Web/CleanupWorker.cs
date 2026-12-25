using EksarElmalal.Infrastructure.Cleanup;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Web;

/// <summary>Runs the cleanup shortly after the start and then on its interval, for as long as the site is up.</summary>
internal sealed class CleanupWorker(
    IServiceScopeFactory scopes, IOptions<CleanupOptions> options, ILogger<CleanupWorker> logger) : BackgroundService
{
    // Lets a restarted server take its players back first.
    private static readonly TimeSpan FirstRun = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(FirstRun, stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.IntervalMinutes));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<DataCleanup>().RunAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Cleanup failed. It will run again next time.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
