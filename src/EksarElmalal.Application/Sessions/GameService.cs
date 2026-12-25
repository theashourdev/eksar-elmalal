using System.Text.Json;
using EksarElmalal.Application.Questions;
using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Application.Sessions;

/// <summary>There is no such session, or this visitor is not part of it. Callers are not told which.</summary>
public sealed class SessionNotFoundException() : Exception("Session not found.");

/// <param name="PreviousName">The name this visitor used here before leaving, if any.</param>
public sealed record RoomInvitation(string HostName, string? PreviousName);

/// <summary>
/// Every action a client can take. The visitor comes from the signed cookie, and the server works out which
/// players that device may act for, so a client cannot claim to be someone else.
/// </summary>
public sealed class GameService(
    IGameStore store, DeckBuilder decks, QuestionLibrary library, SessionGate gate, RoomRegistry rooms, IRoomNotifier notifier,
    IOptions<GameLimits> options, TimeProvider clock)
{
    private const int RoomCodeAttempts = 5;

    private readonly GameLimits _limits = options.Value;

    private DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Visitor?> FindVisitorAsync(PublicId? id, CancellationToken ct) =>
        id is { } known ? await store.FindVisitorAsync(known, ct) : null;

    /// <summary>Finds the visitor, or registers a new one if there is no cookie or its record is gone.</summary>
    public async Task<Visitor> GetOrAddVisitorAsync(PublicId? id, CancellationToken ct)
    {
        if (await FindVisitorAsync(id, ct) is not { } known) return await store.AddVisitorAsync(Now, ct);

        // Saved along with whatever they came to do.
        known.Seen(Now);
        return known;
    }

    /// <summary>Call when the visitor's cookie is renewed. Visitors whose cookie has run out are deleted.</summary>
    public Task MarkVisitorSeenAsync(PublicId id, CancellationToken ct) => store.MarkVisitorSeenAsync(id, Now, ct);

    /// <returns>The room code.</returns>
    public async Task<string> CreateAsync(SessionSettings settings, string? hostNickname, Visitor host, CancellationToken ct)
    {
        // Say so now, while the choices can still be changed.
        if (settings.QuestionMix == QuestionMix.MineOnly
            && !(await library.ListAsync(host.Id, ct)).Any(q => q.Suits(settings.Vibes, settings.MaxBoldness)))
            throw new GameRuleException(GameError.NoQuestions);

        for (var attempt = 0; attempt < RoomCodeAttempts; attempt++)
        {
            var session = Session.Create(settings, RoomCode.New(_limits.RoomCodeLength), _limits, Now, host.Id);
            session.Join(hostNickname, host.Id, _limits, Now);
            if (await store.TryAddSessionAsync(session, ct)) return session.RoomCode;
        }

        throw new InvalidOperationException("Could not find a free room code. RoomCodeLength may be too short.");
    }

    public async Task<string?> FindOpenRoomAsync(PublicId visitor, CancellationToken ct) =>
        await store.FindVisitorAsync(visitor, ct) is { } found ? await store.FindOpenRoomAsync(found.Id, ct) : null;

    public async Task<RoomView> GetViewAsync(string roomCode, PublicId visitor, CancellationToken ct)
    {
        var (session, visitorId) = await LoadAsync(roomCode, visitor, ct);
        return new RoomView(ToState(session), IdsOf(session, visitorId));
    }

    /// <summary>What someone with the code may see before joining. Null if they cannot join from their own phone.</summary>
    public async Task<RoomInvitation?> FindInvitationAsync(string roomCode, PublicId? visitor, CancellationToken ct)
    {
        if (await store.FindOpenSessionAsync(roomCode, ct) is not { Mode: PlayMode.MultiDevice } session) return null;

        var known = visitor is { } id ? await store.FindVisitorAsync(id, ct) : null;
        var previous = session.Players.LastOrDefault(p => p.ControllerVisitorId == known?.Id && p.Status == PlayerStatus.Left);
        return new RoomInvitation(session.Host!.Nickname, previous?.Nickname);
    }

    /// <summary>Joins from the visitor's own phone, or returns them to the seat they left.</summary>
    public async Task JoinAsync(string roomCode, Visitor visitor, string? nickname, CancellationToken ct)
    {
        using var turn = await gate.EnterAsync(roomCode, ct);
        if (await store.FindOpenSessionAsync(roomCode, ct) is not { Mode: PlayMode.MultiDevice } session)
            throw new SessionNotFoundException();

        session.Join(nickname, visitor.Id, _limits, Now);
        await store.SaveAsync(ct);
        Publish(session);
    }

    /// <summary>Registers a live connection from a device in the room and brings the room up to date.</summary>
    /// <returns>The session to follow, or null if this visitor is not in a multi-device room with this code.</returns>
    public async Task<PublicId?> ConnectAsync(
        string roomCode, PublicId visitor, string connectionId, Func<PublicId, Task> follow, CancellationToken ct)
    {
        using var turn = await gate.EnterAsync(roomCode, ct);
        var (session, visitorId) = await LoadAsync(roomCode, visitor, ct);
        if (session.Mode != PlayMode.MultiDevice || session.IsOver) return null;

        // Follow before publishing, so the new connection receives this state and misses nothing after it.
        rooms.Connect(session.PublicId, session.RoomCode, visitorId, connectionId);
        await follow(session.PublicId);
        Publish(session);
        return session.PublicId;
    }

    /// <summary>Applies what time alone changes: the countdown, dropped connections and an absent host.</summary>
    public async Task RefreshAsync(DueRoom room, CancellationToken ct)
    {
        using var turn = await gate.EnterAsync(room.RoomCode, ct);
        if (await store.FindSessionAsync(room.SessionId, ct) is not { } session) return;

        if (!session.IsOver)
        {
            if (rooms.IsHostGone(session.PublicId, session.Host!.ControllerVisitorId)) session.HandOverHost(p => IsConnected(session, p));
            session.TryAutoReveal(p => IsConnected(session, p), Now);
            await store.SaveAsync(ct);
        }

        Publish(session);
    }

    /// <summary>Closes a room nobody has touched since a given time, and tells any phone that still shows it.</summary>
    public async Task<bool> CloseIfIdleAsync(PublicId sessionId, string roomCode, DateTimeOffset idleSince, CancellationToken ct)
    {
        using var turn = await gate.EnterAsync(roomCode, ct);
        if (await store.FindSessionAsync(sessionId, ct) is not { IsOver: false } session || session.LastActivityAt >= idleSince)
            return false;

        session.Abandon(Now);
        await store.SaveAsync(ct);
        Publish(session);
        return true;
    }

    /// <summary>Adds someone who plays on this same device.</summary>
    public Task<RoomView> AddPlayerAsync(string roomCode, PublicId visitor, string? nickname, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            session.Join(nickname, visitorId, _limits, Now);
            return Task.CompletedTask;
        }, ct);

    /// <summary>A device removing its own player means that player left. Removing anyone else is a kick by the host.</summary>
    public Task<RoomView> RemovePlayerAsync(string roomCode, PublicId visitor, string playerId, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            var player = session.Players.FirstOrDefault(p => p.PublicId.Value == playerId) ?? throw new SessionNotFoundException();
            if (player.ControllerVisitorId == visitorId) session.Leave(player, Now);
            else session.Kick(ActingPlayer(session, visitorId), player, Now);
            return Task.CompletedTask;
        }, ct);

    public Task<RoomView> StartAsync(string roomCode, PublicId visitor, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, async (session, visitorId) =>
        {
            var deck = await decks.BuildAsync(session, DevicesIn(session), _limits, ct);
            session.Start(ActingPlayer(session, visitorId), deck, _limits, Now);
            await MarkCurrentQuestionSeenAsync(session, ct);
        }, ct);

    /// <summary>Any player can add a question before or during the game. It is also kept among their own questions.</summary>
    /// <exception cref="InvalidQuestionException">The question breaks the rules.</exception>
    public Task<RoomView> AddQuestionAsync(string roomCode, PublicId visitor, AddQuestionRequest request, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, async (session, visitorId) =>
        {
            // Whoever adds it decides that it suits this group, so it takes the session's own vibes and limit.
            var draft = QuestionDraft.Create(QuestionNames.ParseType(request.Type), request.Text,
                QuestionLibrary.SuitableFor(session.Vibes, session.MaxBoldness), session.MaxBoldness, request.Options);
            session.EnsureCanAddQuestion(draft.Type, draft.Text, _limits);
            var question = await library.AddOrUpdateAsync(visitorId, draft, ct);
            session.AddQuestion(question, _limits, Random.Shared, Now);
        }, ct);

    public Task<RoomView> VoteAsync(string roomCode, PublicId visitor, VoteRequest request, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            RequireCurrentRound(session, request.RoundNo);
            var voter = session.Players.FirstOrDefault(p =>
                p.PublicId.Value == request.PlayerId && p.ControllerVisitorId == visitorId)
                ?? throw new GameRuleException(GameError.NotInRound);
            session.SubmitVote(voter, ToChoice(session, request), Now);
            return Task.CompletedTask;
        }, ct);

    public Task<RoomView> RevealAsync(string roomCode, PublicId visitor, int roundNo, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            RequireCurrentRound(session, roundNo);
            session.Reveal(ActingPlayer(session, visitorId), Now);
            return Task.CompletedTask;
        }, ct);

    public Task<RoomView> NextRoundAsync(string roomCode, PublicId visitor, int roundNo, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, async (session, visitorId) =>
        {
            RequireCurrentRound(session, roundNo);
            session.NextRound(ActingPlayer(session, visitorId), _limits, Now);
            if (!session.IsOver) await MarkCurrentQuestionSeenAsync(session, ct);
        }, ct);

    public Task<RoomView> ChangeSettingsAsync(string roomCode, PublicId visitor, SettingsRequest request, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            session.SetRevealScenarioVoters(ActingPlayer(session, visitorId), request.RevealScenarioVoters, Now);
            return Task.CompletedTask;
        }, ct);

    public Task<RoomView> EndAsync(string roomCode, PublicId visitor, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            session.EndByHost(ActingPlayer(session, visitorId), Now);
            return Task.CompletedTask;
        }, ct);

    /// <summary>The shareable final card. Open to anyone with the link, so it holds only names, points and titles.</summary>
    public async Task<GameResults?> GetResultsAsync(PublicId sessionId, CancellationToken ct) =>
        await store.FindResultsJsonAsync(sessionId, ct) is { } json ? JsonSerializer.Deserialize<GameResults>(json) : null;

    private async Task<RoomView> ExecuteAsync(
        string roomCode, PublicId visitor, Func<Session, long, Task> command, CancellationToken ct)
    {
        using var turn = await gate.EnterAsync(roomCode, ct);
        var (session, visitorId) = await LoadAsync(roomCode, visitor, ct);
        var devices = DevicesIn(session);
        var wasOver = session.IsOver;
        await command(session, visitorId);

        // On one shared phone the group reveals together, so the last voter does not see the result alone.
        if (session.Mode == PlayMode.MultiDevice) session.TryAutoReveal(p => IsConnected(session, p), Now);
        if (!wasOver && session.Status == SessionStatus.Finished) store.AddSummary(Summarize(session));
        await store.SaveAsync(ct);

        foreach (var device in devices.Except(DevicesIn(session)))
            notifier.Removed(session.PublicId, rooms.Remove(session.PublicId, device));
        return new RoomView(Publish(session), IdsOf(session, visitorId));
    }

    private SessionSummary Summarize(Session session)
    {
        var board = session.GetScoreboard(_limits);
        var results = new GameResults(
            [.. board.Titles.Select(t => new TitleResult(QuestionNames.Of(t.Title), [.. t.Winners.Select(p => p.Nickname)]))],
            [.. board.Scores.Select(s => new ScoreResult(s.Player.Nickname, s.Points))]);
        return new SessionSummary { SessionId = session.Id, ResultsJson = JsonSerializer.Serialize(results), CreatedAt = Now };
    }

    private SessionState Publish(Session session)
    {
        var state = ToState(session);
        if (session.Mode == PlayMode.MultiDevice)
        {
            rooms.Published(session);
            notifier.StateChanged(session.PublicId, state);
        }

        return state;
    }

    private SessionState ToState(Session session) =>
        session.ToState(_limits, rooms.NextVersion(), p => IsConnected(session, p), Now);

    private bool IsConnected(Session session, Player player) =>
        session.Mode == PlayMode.PassAndPlay || rooms.IsConnected(session.PublicId, player.ControllerVisitorId);

    private static List<string> IdsOf(Session session, long visitorId) =>
        [.. session.Players.Where(p => p.IsActive && p.ControllerVisitorId == visitorId).OrderBy(p => p.Seat).Select(p => p.PublicId.Value)];

    private async Task<(Session Session, long VisitorId)> LoadAsync(string roomCode, PublicId visitor, CancellationToken ct)
    {
        var found = await store.FindVisitorAsync(visitor, ct) ?? throw new SessionNotFoundException();
        var session = await store.FindSessionAsync(roomCode, found.Id, ct) ?? throw new SessionNotFoundException();

        // Someone who left or was removed no longer sees the game. Once it is over, its results are open anyway.
        if (!session.IsOver && !session.Players.Any(p => p.IsActive && p.ControllerVisitorId == found.Id))
            throw new SessionNotFoundException();
        return (session, found.Id);
    }

    /// <summary>The host if this device controls them, otherwise one of its players. The session decides what they may do.</summary>
    private static Player ActingPlayer(Session session, long visitorId) =>
        session.Players.Where(p => p.IsActive && p.ControllerVisitorId == visitorId)
            .OrderByDescending(p => p.Seat == session.HostSeat).First();

    private static void RequireCurrentRound(Session session, int roundNo)
    {
        if (session.CurrentRoundNo != roundNo) throw new GameRuleException(GameError.WrongPhase);
    }

    private static Choice ToChoice(Session session, VoteRequest request) => request switch
    {
        { TargetId: { } targetId, Option: null } when session.Players.FirstOrDefault(p => p.PublicId.Value == targetId) is { } target
            => Choice.Of(target),
        { TargetId: null, Option: >= 0 and <= byte.MaxValue } => Choice.Of((byte)request.Option),
        _ => throw new GameRuleException(GameError.InvalidChoice),
    };

    private static List<long> DevicesIn(Session session) =>
        [.. session.Players.Where(p => p.IsActive).Select(p => p.ControllerVisitorId).Distinct()];

    private async Task MarkCurrentQuestionSeenAsync(Session session, CancellationToken ct)
    {
        if (session.CurrentRound?.QuestionId is { } questionId)
            await store.MarkSeenAsync(questionId, DevicesIn(session), Now, ct);
    }
}
