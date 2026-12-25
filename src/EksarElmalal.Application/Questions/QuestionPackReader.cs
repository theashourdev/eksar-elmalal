using System.Text.Json;
using System.Text.Json.Serialization;
using EksarElmalal.Contracts.Questions;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Application.Questions;

public sealed record QuestionDraft(
    QuestionType Type, string Text, Vibes Vibes, Boldness Boldness, IReadOnlyList<string> Options);

public sealed class QuestionPackException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Reads a pack strictly: unknown fields, unknown values and duplicates reject the whole pack.</summary>
public static class QuestionPackReader
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 8,
    };

    public static async Task<IReadOnlyList<QuestionDraft>> ReadAsync(Stream json, CancellationToken ct = default)
    {
        QuestionPack? pack;
        try
        {
            pack = await JsonSerializer.DeserializeAsync<QuestionPack>(json, JsonOptions, ct);
        }
        catch (JsonException e)
        {
            throw new QuestionPackException("The file is not a valid question pack.", e);
        }

        if (pack is not { Format: QuestionPack.FormatName, Version: QuestionPack.CurrentVersion })
            throw new QuestionPackException("Unsupported question pack format or version.");

        var drafts = new List<QuestionDraft>(pack.Questions.Count);
        var hashes = new HashSet<string>();
        for (var i = 0; i < pack.Questions.Count; i++)
        {
            var number = i + 1;
            var draft = ToDraft(pack.Questions[i] ?? throw new QuestionPackException($"Question {number} is empty."), number);
            if (!hashes.Add(Convert.ToHexString(ArabicText.ContentHash(draft.Type, draft.Text))))
                throw new QuestionPackException($"Question {number} is a duplicate: {draft.Text}");
            drafts.Add(draft);
        }

        return drafts;
    }

    private static QuestionDraft ToDraft(QuestionPackItem item, int number)
    {
        var type = item.Type switch
        {
            "whoAmongYou" => QuestionType.WhoAmongYou,
            "whoKnowsBest" => QuestionType.WhoKnowsBest,
            "scenario" => QuestionType.Scenario,
            "yesNo" => QuestionType.YesNo,
            "icebreaker" => QuestionType.Icebreaker,
            _ => throw new QuestionPackException($"Question {number} has an unknown type."),
        };

        var vibes = item.Vibes.Aggregate(Vibes.None, (all, vibe) => all | vibe switch
        {
            "friends" => Vibes.Friends,
            "family" => Vibes.Family,
            "engaged" => Vibes.Engaged,
            _ => throw new QuestionPackException($"Question {number} has an unknown vibe."),
        });

        // Checked before the cast, which would wrap 257 around to 1.
        if (item.Boldness is < (int)Boldness.Light or > (int)Boldness.VeryBold)
            throw new QuestionPackException($"Question {number} has an unknown boldness.");

        var draft = new QuestionDraft(type, item.Text, vibes, (Boldness)item.Boldness, item.Options ?? []);
        var errors = QuestionRules.Validate(draft.Type, draft.Text, draft.Vibes, draft.Boldness, draft.Options).ToList();
        return errors.Count == 0
            ? draft
            : throw new QuestionPackException($"Question {number} is invalid: {string.Join(", ", errors)}.");
    }
}
