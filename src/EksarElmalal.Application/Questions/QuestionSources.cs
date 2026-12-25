using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;

namespace EksarElmalal.Application.Questions;

/// <summary>
/// Somewhere questions come from. To add one, such as an AI generator, implement this and register it. Filtering,
/// duplicates, repeats, balance and order are handled afterwards in the same way for every source.
/// </summary>
public interface IQuestionSourceProvider
{
    /// <returns>Anything this source has for the session, or nothing if the session does not use it.</returns>
    Task<IReadOnlyList<DeckCandidate>> GetQuestionsAsync(Session session, CancellationToken ct);
}

public sealed class BankQuestions(IQuestionStore store) : IQuestionSourceProvider
{
    public async Task<IReadOnlyList<DeckCandidate>> GetQuestionsAsync(Session session, CancellationToken ct) =>
        session.QuestionMix == QuestionMix.MineOnly ? [] : [.. (await store.GetBankAsync(ct)).Select(q => new DeckCandidate(q))];
}

public sealed class HostQuestions(IQuestionStore store) : IQuestionSourceProvider
{
    public async Task<IReadOnlyList<DeckCandidate>> GetQuestionsAsync(Session session, CancellationToken ct) =>
        session.QuestionOwnerVisitorId is { } owner
            ? [.. (await store.GetOwnedAsync(owner, ct)).Select(q => new DeckCandidate(q, Priority: DeckPriority.Preferred))]
            : [];
}

public sealed class RoomQuestions(IQuestionStore store) : IQuestionSourceProvider
{
    public async Task<IReadOnlyList<DeckCandidate>> GetQuestionsAsync(Session session, CancellationToken ct) =>
        session.AddedQuestionIds.Count > 0
            ? [.. (await store.GetByIdsAsync(session.AddedQuestionIds, ct)).Select(q => new DeckCandidate(q, Priority: DeckPriority.Required))]
            : [];
}

/// <summary>Collects from every source and composes the deck.</summary>
public sealed class DeckBuilder(IEnumerable<IQuestionSourceProvider> sources, IQuestionStore store)
{
    /// <param name="visitorIds">The devices in the room, to avoid what they have already been asked.</param>
    public async Task<IReadOnlyList<Question>> BuildAsync(
        Session session, IReadOnlyCollection<long> visitorIds, GameLimits limits, CancellationToken ct)
    {
        // One at a time, because the sources share a database connection.
        var pool = new List<DeckCandidate>();
        foreach (var source in sources) pool.AddRange(await source.GetQuestionsAsync(session, ct));

        var lastSeen = await store.GetLastSeenAsync(visitorIds, ct);
        return DeckComposer.Compose(
            pool.Select(c => lastSeen.TryGetValue(c.Question.Id, out var at) ? c with { LastSeenAt = at } : c),
            session.Vibes, session.MaxBoldness, session.QuestionCount, limits.IcebreakerEvery, Random.Shared);
    }
}
