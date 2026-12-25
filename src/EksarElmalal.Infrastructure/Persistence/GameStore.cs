using EksarElmalal.Application.Sessions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;
using Microsoft.EntityFrameworkCore;

namespace EksarElmalal.Infrastructure.Persistence;

internal sealed class GameStore(GameDbContext db) : IGameStore
{
    // Votes are internal to the domain so nothing else can read them before reveal, hence the name in a string.
    private IQueryable<Session> FullSessions =>
        db.Sessions.Include(s => s.Players).Include("Rounds.Votes").AsSplitQuery();

    public Task<Visitor?> FindVisitorAsync(PublicId id, CancellationToken ct) =>
        db.Visitors.SingleOrDefaultAsync(v => v.PublicId == id, ct);

    public async Task<Visitor> AddVisitorAsync(DateTimeOffset now, CancellationToken ct)
    {
        var visitor = new Visitor(now);
        db.Visitors.Add(visitor);
        await db.SaveChangesAsync(ct);
        return visitor;
    }

    public Task MarkVisitorSeenAsync(PublicId id, DateTimeOffset now, CancellationToken ct) =>
        db.Visitors.Where(v => v.PublicId == id).ExecuteUpdateAsync(v => v.SetProperty(x => x.LastSeenAt, now), ct);

    public Task<Session?> FindSessionAsync(string roomCode, long visitorId, CancellationToken ct) =>
        FullSessions.Where(s => s.RoomCode == roomCode && s.Players.Any(p => p.ControllerVisitorId == visitorId))
            .OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);

    public Task<Session?> FindSessionAsync(PublicId id, CancellationToken ct) =>
        FullSessions.OrderBy(s => s.Id).FirstOrDefaultAsync(s => s.PublicId == id, ct);

    public Task<Session?> FindOpenSessionAsync(string roomCode, CancellationToken ct) =>
        FullSessions.Where(s => s.RoomCode == roomCode
                && (s.Status == SessionStatus.Lobby || s.Status == SessionStatus.InProgress))
            .OrderBy(s => s.Id).FirstOrDefaultAsync(ct);

    public Task<string?> FindOpenRoomAsync(long visitorId, CancellationToken ct) =>
        db.Sessions
            .Where(s => (s.Status == SessionStatus.Lobby || s.Status == SessionStatus.InProgress)
                && s.Players.Any(p => p.ControllerVisitorId == visitorId && p.Status == PlayerStatus.Active))
            .OrderByDescending(s => s.Id).Select(s => s.RoomCode).FirstOrDefaultAsync(ct);

    public async Task<bool> TryAddSessionAsync(Session session, CancellationToken ct)
    {
        db.Sessions.Add(session);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation())
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task MarkSeenAsync(
        long questionId, IReadOnlyCollection<long> visitorIds, DateTimeOffset now, CancellationToken ct)
    {
        var existing = await db.SeenQuestions
            .Where(s => s.QuestionId == questionId && visitorIds.Contains(s.VisitorId)).ToDictionaryAsync(s => s.VisitorId, ct);
        foreach (var visitorId in visitorIds)
        {
            if (existing.TryGetValue(visitorId, out var seen)) seen.SeenAt = now;
            else db.SeenQuestions.Add(new SeenQuestion { VisitorId = visitorId, QuestionId = questionId, SeenAt = now });
        }
    }

    public void AddSummary(SessionSummary summary) => db.SessionSummaries.Add(summary);

    public Task<string?> FindResultsJsonAsync(PublicId sessionId, CancellationToken ct) =>
        db.SessionSummaries.Where(x => db.Sessions.Any(s => s.Id == x.SessionId && s.PublicId == sessionId))
            .Select(x => x.ResultsJson).FirstOrDefaultAsync(ct);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
