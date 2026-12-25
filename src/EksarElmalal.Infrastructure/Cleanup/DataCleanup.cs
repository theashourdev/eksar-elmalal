using EksarElmalal.Application.Sessions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;
using EksarElmalal.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Infrastructure.Cleanup;

/// <summary>How long things are kept, read from the <c>Cleanup</c> section of the configuration.</summary>
public sealed record CleanupOptions
{
    public const string Section = "Cleanup";

    public int IntervalMinutes { get; init; } = 60;
    public int IdleLobbyHours { get; init; } = 2;
    public int IdleGameHours { get; init; } = 6;

    /// <summary>Counted from the end of the game. The final card stays.</summary>
    public int KeepVotesHours { get; init; } = 24;

    public int KeepSessionsDays { get; init; } = 30;

    /// <summary>Must outlast the visitor cookie, so nobody who could still come back loses their questions.</summary>
    public int KeepVisitorsDays { get; init; } = 200;

    public bool AreValid() =>
        IntervalMinutes is >= 1 and <= 1440 && IdleLobbyHours >= 1 && IdleGameHours >= 1 && KeepVotesHours >= 1
        && KeepSessionsDays >= 1 && KeepSessionsDays * 24 >= KeepVotesHours
        && KeepVisitorsDays > Visitor.RememberedFor.TotalDays;
}

/// <summary>Closes forgotten rooms and deletes data that is no longer needed. Safe to run at any time and more than once.</summary>
public sealed class DataCleanup(
    GameDbContext db, GameService game, IOptions<CleanupOptions> options, TimeProvider clock, ILogger<DataCleanup> logger)
{
    // Small enough that a delete never locks a whole table while people are playing.
    private const int BatchSize = 1000;

    public async Task RunAsync(CancellationToken ct = default)
    {
        var limits = options.Value;
        var now = clock.GetUtcNow();

        var closed = await CloseIdleAsync(SessionStatus.Lobby, now.AddHours(-limits.IdleLobbyHours), ct)
            + await CloseIdleAsync(SessionStatus.InProgress, now.AddHours(-limits.IdleGameHours), ct);

        var votesBefore = now.AddHours(-limits.KeepVotesHours);
        var votes = await DeleteAsync(db.Votes.Where(v => db.Rounds.Any(r => r.Id == v.RoundId
            && db.Sessions.Any(s => s.Id == r.SessionId && s.EndedAt < votesBefore))).OrderBy(v => v.Id), ct);

        var sessionsBefore = now.AddDays(-limits.KeepSessionsDays);
        var sessions = await DeleteAsync(db.Sessions.Where(s => s.EndedAt < sessionsBefore).OrderBy(s => s.Id), ct);

        // Their cookies have expired, so nobody can open these questions any more.
        var visitorsBefore = now.AddDays(-limits.KeepVisitorsDays);
        await DeleteAsync(db.Questions.Where(q =>
            db.Visitors.Any(v => v.Id == q.OwnerVisitorId && v.LastSeenAt < visitorsBefore)).OrderBy(q => q.Id), ct);
        var visitors = await DeleteAsync(db.Visitors.Where(v => v.LastSeenAt < visitorsBefore
            && !db.Questions.Any(q => q.OwnerVisitorId == v.Id)
            && !db.Players.Any(p => p.ControllerVisitorId == v.Id)
            && !db.Sessions.Any(s => s.QuestionOwnerVisitorId == v.Id)).OrderBy(v => v.Id), ct);

        logger.LogInformation(
            "Cleanup: closed {Closed} idle rooms, deleted {Votes} votes, {Sessions} sessions and {Visitors} visitors.",
            closed, votes, sessions, visitors);
    }

    /// <summary>One at a time through the game itself, so phones still showing the room are told.</summary>
    private async Task<int> CloseIdleAsync(SessionStatus status, DateTimeOffset idleSince, CancellationToken ct)
    {
        var idle = await db.Sessions.Where(s => s.Status == status && s.LastActivityAt < idleSince)
            .OrderBy(s => s.LastActivityAt).Take(BatchSize).Select(s => new { s.PublicId, s.RoomCode }).ToListAsync(ct);

        var closed = 0;
        foreach (var room in idle)
        {
            if (await game.CloseIfIdleAsync(room.PublicId, room.RoomCode, idleSince, ct)) closed++;
            db.ChangeTracker.Clear();
        }

        return closed;
    }

    private static async Task<int> DeleteAsync<T>(IOrderedQueryable<T> rows, CancellationToken ct)
    {
        int total = 0, deleted;
        do
        {
            deleted = await rows.Take(BatchSize).ExecuteDeleteAsync(ct);
            total += deleted;
        }
        while (deleted == BatchSize);

        return total;
    }
}
