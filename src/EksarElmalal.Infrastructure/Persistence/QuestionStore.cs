using EksarElmalal.Application.Questions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EksarElmalal.Infrastructure.Persistence;

internal sealed class QuestionStore(GameDbContext db) : IQuestionStore
{
    public async Task<IReadOnlyList<Question>> GetBankAsync(CancellationToken ct) =>
        await db.Questions.AsNoTracking().Where(q => q.OwnerVisitorId == null && q.IsActive).ToListAsync(ct);

    public async Task<IReadOnlyList<Question>> GetByIdsAsync(IReadOnlyCollection<long> ids, CancellationToken ct) =>
        await db.Questions.AsNoTracking().Where(q => ids.Contains(q.Id)).ToListAsync(ct);

    public async Task<IReadOnlyList<Question>> GetOwnedAsync(long ownerVisitorId, CancellationToken ct) =>
        await db.Questions.AsNoTracking().Where(q => q.OwnerVisitorId == ownerVisitorId)
            .OrderByDescending(q => q.Id).ToListAsync(ct);

    public Task<int> CountOwnedAsync(long ownerVisitorId, CancellationToken ct) =>
        db.Questions.CountAsync(q => q.OwnerVisitorId == ownerVisitorId, ct);

    public Task<Question?> FindOwnedAsync(long ownerVisitorId, byte[] contentHash, CancellationToken ct) =>
        db.Questions.SingleOrDefaultAsync(q => q.OwnerVisitorId == ownerVisitorId && q.ContentHash == contentHash, ct);

    public async Task<bool> TryAddAsync(IReadOnlyCollection<Question> questions, CancellationToken ct)
    {
        db.Questions.AddRange(questions);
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

    public async Task<bool> DeleteOwnedAsync(long ownerVisitorId, PublicId id, CancellationToken ct) =>
        await db.Questions.Where(q => q.OwnerVisitorId == ownerVisitorId && q.PublicId == id).ExecuteDeleteAsync(ct) > 0;

    public async Task<IReadOnlyDictionary<long, DateTimeOffset>> GetLastSeenAsync(
        IReadOnlyCollection<long> visitorIds, CancellationToken ct) =>
        await db.SeenQuestions.Where(s => visitorIds.Contains(s.VisitorId))
            .GroupBy(s => s.QuestionId)
            .Select(g => new { QuestionId = g.Key, SeenAt = g.Max(s => s.SeenAt) })
            .ToDictionaryAsync(s => s.QuestionId, s => s.SeenAt, ct);
}

internal static class DbErrors
{
    private const int UniqueIndexViolation = 2601;

    public static bool IsUniqueViolation(this DbUpdateException error) =>
        error.InnerException is SqlException { Number: UniqueIndexViolation };
}
