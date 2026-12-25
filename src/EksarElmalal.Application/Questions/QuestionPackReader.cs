using System.Text.Json;
using System.Text.Json.Serialization;
using EksarElmalal.Contracts.Questions;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Application.Questions;

public enum QuestionPackError
{
    NotAPack,
    UnsupportedVersion,
    InvalidQuestion,
    DuplicateQuestion,
}

/// <param name="questionNumber">Which question is wrong, counting from 1. Null if it is the file itself.</param>
/// <param name="reason">Why, when the error is <see cref="QuestionPackError.InvalidQuestion"/>.</param>
public sealed class QuestionPackException(
    QuestionPackError error, int? questionNumber = null, QuestionError? reason = null, Exception? inner = null)
    : Exception($"Question pack refused: {error}, question {questionNumber}, {reason}.", inner)
{
    public QuestionPackError Error { get; } = error;
    public int? QuestionNumber { get; } = questionNumber;
    public QuestionError? Reason { get; } = reason;
}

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
            throw new QuestionPackException(QuestionPackError.NotAPack, inner: e);
        }

        if (pack is not { Format: QuestionPack.FormatName }) throw new QuestionPackException(QuestionPackError.NotAPack);
        if (pack.Version != QuestionPack.CurrentVersion) throw new QuestionPackException(QuestionPackError.UnsupportedVersion);

        var drafts = new List<QuestionDraft>(pack.Questions.Count);
        var hashes = new HashSet<string>();
        foreach (var item in pack.Questions)
        {
            var number = drafts.Count + 1;
            var draft = ToDraft(item, number);
            if (!hashes.Add(Convert.ToHexString(draft.ContentHash)))
                throw new QuestionPackException(QuestionPackError.DuplicateQuestion, number);
            drafts.Add(draft);
        }

        return drafts;
    }

    // The serializer lets null through as a list item, whatever the type says.
    private static QuestionDraft ToDraft(QuestionPackItem? item, int number)
    {
        if (item is null) throw Invalid(QuestionError.TextMissing);

        // Checked before the cast, which would wrap 257 around to 1.
        if (item.Boldness is < (int)Boldness.Light or > (int)Boldness.VeryBold) throw Invalid(QuestionError.UnknownBoldness);
        try
        {
            return QuestionDraft.Create(QuestionNames.ParseType(item.Type), item.Text,
                QuestionNames.ParseVibes(item.Vibes), (Boldness)item.Boldness, item.Options);
        }
        catch (InvalidQuestionException e)
        {
            throw Invalid(e.Errors[0], e);
        }

        QuestionPackException Invalid(QuestionError reason, Exception? inner = null) =>
            new(QuestionPackError.InvalidQuestion, number, reason, inner);
    }
}
