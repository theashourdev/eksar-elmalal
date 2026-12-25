using System.Text.Encodings.Web;
using System.Text.Unicode;
using EksarElmalal.Application.Sessions;
using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Domain.Common;
using Microsoft.AspNetCore.SignalR;

namespace EksarElmalal.Web.Realtime;

internal static class RealtimeSetup
{
    public static void AddRealtime(this IServiceCollection services)
    {
        services.AddSignalR(o =>
            {
                // Notice a phone that vanished within 15 seconds instead of the default 30.
                o.KeepAliveInterval = TimeSpan.FromSeconds(5);
                o.ClientTimeoutInterval = TimeSpan.FromSeconds(15);
                o.MaximumReceiveMessageSize = 1024;
            })
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All));
        services.AddSingleton<IRoomNotifier, SignalRRoomNotifier>();
        services.AddHostedService<RoomMonitor>();
    }
}

internal sealed class SignalRRoomNotifier(IHubContext<GameHub, IGameClient> hub, ILogger<SignalRRoomNotifier> logger)
    : IRoomNotifier
{
    public void StateChanged(PublicId session, SessionState state) =>
        _ = SendAsync(() => hub.Clients.Group(GameHub.GroupOf(session)).State(state));

    public void Removed(PublicId session, IReadOnlyList<string> connectionIds)
    {
        if (connectionIds.Count == 0) return;
        _ = SendAsync(async () =>
        {
            foreach (var id in connectionIds) await hub.Groups.RemoveFromGroupAsync(id, GameHub.GroupOf(session));
            await hub.Clients.Clients(connectionIds).Removed();
        });
    }

    private async Task SendAsync(Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception e)
        {
            // The next state repairs whatever this one failed to deliver.
            logger.LogWarning(e, "Could not push to a room.");
        }
    }
}

/// <summary>Twice a second, acts on rooms where time alone changed something.</summary>
internal sealed class RoomMonitor(RoomRegistry rooms, IServiceScopeFactory scopes, ILogger<RoomMonitor> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await Parallel.ForEachAsync(rooms.GetDueRooms(),
                new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = stoppingToken }, RefreshAsync);
        }
    }

    private async ValueTask RefreshAsync(DueRoom room, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<GameService>().RefreshAsync(room, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // One broken room must not stop the others. It stays due, so the next tick tries again.
            logger.LogError(e, "Could not refresh room {RoomCode}.", room.RoomCode);
        }
    }
}
