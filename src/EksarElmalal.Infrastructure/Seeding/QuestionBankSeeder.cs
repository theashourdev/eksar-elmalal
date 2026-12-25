using EksarElmalal.Application.Questions;
using EksarElmalal.Domain.Questions;
using EksarElmalal.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EksarElmalal.Infrastructure.Seeding;

/// <summary>
/// Makes the shared bank match the embedded pack. Safe to run on every start: it adds new questions,
/// updates changed ones and retires removed ones. Questions from players are never touched.
/// </summary>
public sealed class QuestionBankSeeder(GameDbContext db, TimeProvider clock, ILogger<QuestionBankSeeder> logger)
{
    private const string ResourceName = "bank.ar-EG.json";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        await using var json = typeof(QuestionBankSeeder).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        var drafts = await QuestionPackReader.ReadAsync(json, ct);

        var existing = await db.Questions
            .Where(q => q.OwnerVisitorId == null && q.Source == QuestionSource.Bank)
            .ToDictionaryAsync(q => Convert.ToHexString(q.ContentHash), ct);

        foreach (var draft in drafts)
        {
            if (existing.Remove(Convert.ToHexString(ArabicText.ContentHash(draft.Type, draft.Text)), out var question))
                question.Update(draft.Text, draft.Vibes, draft.Boldness, draft.Options);
            else
                db.Questions.Add(Question.Create(draft.Type, draft.Text, draft.Vibes, draft.Boldness, draft.Options,
                    QuestionSource.Bank, ownerVisitorId: null, clock.GetUtcNow()));
        }

        foreach (var removed in existing.Values) removed.Retire();

        var changes = await db.SaveChangesAsync(ct);
        logger.LogInformation("Question bank ready: {Total} questions, {Changes} rows changed.", drafts.Count, changes);
    }
}
