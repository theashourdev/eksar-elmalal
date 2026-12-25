using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Application.Questions;

/// <summary>
/// Reads and saves questions. Everything about a player's own questions takes the owner, so no caller can reach
/// someone else's by mistake.
/// </summary>
public interface IQuestionStore
{
    Task<IReadOnlyList<Question>> GetBankAsync(CancellationToken ct);
    Task<IReadOnlyList<Question>> GetByIdsAsync(IReadOnlyCollection<long> ids, CancellationToken ct);

    /// <summary>Newest first.</summary>
    Task<IReadOnlyList<Question>> GetOwnedAsync(long ownerVisitorId, CancellationToken ct);

    Task<int> CountOwnedAsync(long ownerVisitorId, CancellationToken ct);

    /// <summary>Tracked, so changes to it are saved with the next save.</summary>
    Task<Question?> FindOwnedAsync(long ownerVisitorId, byte[] contentHash, CancellationToken ct);

    /// <returns>False if the owner already has one of them, with nothing saved.</returns>
    Task<bool> TryAddAsync(IReadOnlyCollection<Question> questions, CancellationToken ct);

    Task<bool> DeleteOwnedAsync(long ownerVisitorId, PublicId id, CancellationToken ct);

    /// <summary>When any of these visitors was last asked each question they have seen.</summary>
    Task<IReadOnlyDictionary<long, DateTimeOffset>> GetLastSeenAsync(IReadOnlyCollection<long> visitorIds, CancellationToken ct);
}
