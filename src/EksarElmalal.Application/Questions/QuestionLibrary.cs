using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Application.Questions;

/// <param name="AlreadyOwned">Skipped, because the visitor has them in some spelling.</param>
public sealed record ImportResult(int Added, int AlreadyOwned);

/// <summary>A visitor's own questions. Nobody else can list them, and they never enter the shared bank.</summary>
public sealed class QuestionLibrary(IQuestionStore store, IOptions<GameLimits> options, TimeProvider clock)
{
    private readonly GameLimits _limits = options.Value;

    public Task<IReadOnlyList<Question>> ListAsync(long ownerVisitorId, CancellationToken ct) =>
        store.GetOwnedAsync(ownerVisitorId, ct);

    public Task<int> CountAsync(long ownerVisitorId, CancellationToken ct) => store.CountOwnedAsync(ownerVisitorId, ct);

    public async Task<Question> AddAsync(long ownerVisitorId, QuestionDraft draft, CancellationToken ct)
    {
        if (await store.CountOwnedAsync(ownerVisitorId, ct) >= _limits.MaxOwnQuestions)
            throw new GameRuleException(GameError.TooManyOwnQuestions);

        var question = Question.Create(draft, QuestionSource.Custom, ownerVisitorId, clock.GetUtcNow());
        return await store.TryAddAsync([question], ct) ? question : throw new GameRuleException(GameError.QuestionAlreadyOwned);
    }

    /// <summary>
    /// Keeps a question written inside a room. If the writer already has it, the new wording replaces theirs and it
    /// becomes suitable for this session as well.
    /// </summary>
    public async Task<Question> AddOrUpdateAsync(long ownerVisitorId, QuestionDraft draft, CancellationToken ct)
    {
        if (await store.FindOwnedAsync(ownerVisitorId, draft.ContentHash, ct) is not { } owned)
            return await AddAsync(ownerVisitorId, draft, ct);

        var boldness = (Boldness)Math.Min((byte)owned.Boldness, (byte)draft.Boldness);
        owned.Update(QuestionDraft.Create(
            draft.Type, draft.Text, SuitableFor(owned.Vibes | draft.Vibes, boldness), boldness, draft.Options));
        return owned;
    }

    public Task<bool> DeleteAsync(long ownerVisitorId, PublicId id, CancellationToken ct) =>
        store.DeleteOwnedAsync(ownerVisitorId, id, ct);

    /// <exception cref="QuestionPackException">Something in the file is wrong. Nothing was added.</exception>
    public async Task<ImportResult> ImportAsync(long ownerVisitorId, Stream pack, CancellationToken ct)
    {
        var drafts = await QuestionPackReader.ReadAsync(pack, ct);
        var owned = (await store.GetOwnedAsync(ownerVisitorId, ct)).Select(q => Convert.ToHexString(q.ContentHash)).ToHashSet();
        var fresh = drafts.Where(d => !owned.Contains(Convert.ToHexString(d.ContentHash))).ToList();
        if (owned.Count + fresh.Count > _limits.MaxOwnQuestions) throw new GameRuleException(GameError.TooManyOwnQuestions);

        var now = clock.GetUtcNow();
        var questions = fresh.Select(d => Question.Create(d, QuestionSource.Import, ownerVisitorId, now)).ToList();
        return await store.TryAddAsync(questions, ct)
            ? new ImportResult(fresh.Count, drafts.Count - fresh.Count)
            : throw new GameRuleException(GameError.QuestionAlreadyOwned);
    }

    /// <summary>Very bold questions are never for families, whatever else they suit.</summary>
    public static Vibes SuitableFor(Vibes vibes, Boldness boldness) =>
        boldness == Boldness.VeryBold ? vibes & ~Vibes.Family : vibes;
}
