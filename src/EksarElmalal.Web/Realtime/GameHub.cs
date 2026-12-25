using EksarElmalal.Application.Sessions;
using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace EksarElmalal.Web.Realtime;

public interface IGameClient
{
    /// <summary>The whole room, after any change. Ignore it if its version is lower than the one you have.</summary>
    Task State(SessionState state);

    /// <summary>This device is no longer in the room. Reload the room page to see what to do next.</summary>
    Task Removed();
}

/// <summary>
/// Pushes state to the devices in a room. It takes no commands: those go through the HTTP API, which already
/// validates, authorizes and serializes them. Connect with <c>?code=ROOMCODE</c>.
/// </summary>
[Authorize]
public sealed class GameHub(GameService game, RoomRegistry rooms) : Hub<IGameClient>
{
    public const string Path = "/hubs/game";

    private const string SessionKey = "session";

    // The session, not the room code: codes are reused, and an old page must not follow someone else's new room.
    public static string GroupOf(PublicId session) => session.Value;

    public override async Task OnConnectedAsync()
    {
        var code = RoomCode.Clean(Context.GetHttpContext()?.Request.Query["code"]);
        var session = code is not null && Context.User?.GetVisitorId() is { } visitor
            ? await TryConnectAsync(code, visitor)
            : null;

        if (session is null) await Clients.Caller.Removed();
        else Context.Items[SessionKey] = session.Value;
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items[SessionKey] is PublicId session) rooms.Disconnect(session, Context.ConnectionId);
        return Task.CompletedTask;
    }

    private async Task<PublicId?> TryConnectAsync(string code, PublicId visitor)
    {
        try
        {
            return await game.ConnectAsync(code, visitor, Context.ConnectionId,
                session => Groups.AddToGroupAsync(Context.ConnectionId, GroupOf(session)), Context.ConnectionAborted);
        }
        catch (SessionNotFoundException)
        {
            return null;
        }
    }
}
