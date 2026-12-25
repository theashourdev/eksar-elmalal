using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Application.Sessions;

/// <summary>There is no such session, or this visitor is not part of it. Callers are not told which.</summary>
public sealed class SessionNotFoundException() : Exception("Session not found.");

/// <summary>
/// Every action a client can take. The visitor comes from the signed cookie, and the server works out which
/// players that device may act for, so a client cannot claim to be someone else.
/// </summary>
public sealed class GameService(IGameStore store, SessionGate gate, IOptions<GameLimits> options, TimeProvider clock)
{
    private const int RoomCodeAttempts = 5;

    private readonly GameLimits _limits = options.Value;

    private DateTimeOffset Now => clock.GetUtcNow();

    /// <summary>Finds the visitor, or registers a new one if there is no cookie or its record is gone.</summary>
    public async Task<Visitor> GetOrAddVisitorAsync(PublicId? id, CancellationToken ct) =>
        (id is { } known ? await store.FindVisitorAsync(known, ct) : null) ?? await store.AddVisitorAsync(Now, ct);

    /// <returns>The room code.</returns>
    public async Task<string> CreateAsync(SessionSettings settings, string? hostNickname, Visitor host, CancellationToken ct)
    {
        for (var attempt = 0; attempt < RoomCodeAttempts; attempt++)
        {
            var session = Session.Create(settings, RoomCode.New(_limits.RoomCodeLength), _limits, Now);
            session.Join(hostNickname, host.Id, _limits, Now);
            if (await store.TryAddSessionAsync(session, ct)) return session.RoomCode;
        }

        throw new InvalidOperationException("Could not find a free room code. RoomCodeLength may be too short.");
    }

    public async Task<string?> FindOpenRoomAsync(PublicId visitor, CancellationToken ct) =>
        await store.FindVisitorAsync(visitor, ct) is { } found ? await store.FindOpenRoomAsync(found.Id, ct) : null;

    public async Task<SessionState> GetStateAsync(string roomCode, PublicId visitor, CancellationToken ct) =>
        (await LoadAsync(roomCode, visitor, ct)).Session.ToState(_limits);

    public Task<SessionState> AddPlayerAsync(string roomCode, PublicId visitor, string? nickname, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            session.Join(nickname, visitorId, _limits, Now);
            return Task.CompletedTask;
        }, ct);

    /// <summary>A device removing its own player means that player left. Removing anyone else is a kick by the host.</summary>
    public Task<SessionState> RemovePlayerAsync(string roomCode, PublicId visitor, string playerId, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            var player = session.Players.FirstOrDefault(p => p.PublicId.Value == playerId) ?? throw new SessionNotFoundException();
            if (player.ControllerVisitorId == visitorId) session.Leave(player, Now);
            else session.Kick(ActingPlayer(session, visitorId), player, Now);
            return Task.CompletedTask;
        }, ct);

    public Task<SessionState> StartAsync(string roomCode, PublicId visitor, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, async (session, visitorId) =>
        {
            var pool = await store.GetDeckCandidatesAsync(DevicesIn(session), ct);
            var deck = DeckComposer.Compose(
                pool, session.Vibes, session.MaxBoldness, session.QuestionCount, _limits.IcebreakerEvery, Random.Shared);
            session.Start(ActingPlayer(session, visitorId), deck, _limits, Now);
            await MarkCurrentQuestionSeenAsync(session, ct);
        }, ct);

    public Task<SessionState> VoteAsync(string roomCode, PublicId visitor, VoteRequest request, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            RequireCurrentRound(session, request.RoundNo);
            var voter = session.Players.FirstOrDefault(p =>
                p.PublicId.Value == request.PlayerId && p.ControllerVisitorId == visitorId)
                ?? throw new GameRuleException(GameError.NotInRound);
            session.SubmitVote(voter, ToChoice(session, request), Now);

            // On one shared phone the group reveals together, so the last voter does not see the result alone.
            if (session.Mode == PlayMode.MultiDevice) session.TryAutoReveal(_ => true, Now);
            return Task.CompletedTask;
        }, ct);

    public Task<SessionState> RevealAsync(string roomCode, PublicId visitor, int roundNo, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            RequireCurrentRound(session, roundNo);
            session.Reveal(ActingPlayer(session, visitorId), Now);
            return Task.CompletedTask;
        }, ct);

    public Task<SessionState> NextRoundAsync(string roomCode, PublicId visitor, int roundNo, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, async (session, visitorId) =>
        {
            RequireCurrentRound(session, roundNo);
            session.NextRound(ActingPlayer(session, visitorId), _limits, Now);
            if (!session.IsOver) await MarkCurrentQuestionSeenAsync(session, ct);
        }, ct);

    public Task<SessionState> EndAsync(string roomCode, PublicId visitor, CancellationToken ct) =>
        ExecuteAsync(roomCode, visitor, (session, visitorId) =>
        {
            session.EndByHost(ActingPlayer(session, visitorId), Now);
            return Task.CompletedTask;
        }, ct);

    /// <summary>The shareable final card. Open to anyone with the link, so it holds only names, points and titles.</summary>
    public async Task<Scoreboard?> GetResultsAsync(PublicId sessionId, CancellationToken ct) =>
        await store.FindSessionAsync(sessionId, ct) is { Status: SessionStatus.Finished } session
            ? session.GetScoreboard(_limits)
            : null;

    private async Task<SessionState> ExecuteAsync(
        string roomCode, PublicId visitor, Func<Session, long, Task> command, CancellationToken ct)
    {
        using var turn = await gate.EnterAsync(roomCode, ct);
        var (session, visitorId) = await LoadAsync(roomCode, visitor, ct);
        await command(session, visitorId);
        await store.SaveAsync(ct);
        return session.ToState(_limits);
    }

    private async Task<(Session Session, long VisitorId)> LoadAsync(string roomCode, PublicId visitor, CancellationToken ct)
    {
        var found = await store.FindVisitorAsync(visitor, ct) ?? throw new SessionNotFoundException();
        var session = await store.FindSessionAsync(roomCode, found.Id, ct) ?? throw new SessionNotFoundException();
        return (session, found.Id);
    }

    /// <summary>The host if this device controls them, otherwise one of its players. The session decides what they may do.</summary>
    private static Player ActingPlayer(Session session, long visitorId) =>
        session.Players.Where(p => p.ControllerVisitorId == visitorId)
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
