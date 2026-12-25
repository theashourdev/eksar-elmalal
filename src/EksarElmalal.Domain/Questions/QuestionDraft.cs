using System.Globalization;

namespace EksarElmalal.Domain.Questions;

/// <summary>The content of a question that has been tidied and passed <see cref="QuestionRules"/>, whoever wrote it.</summary>
public sealed record QuestionDraft
{
    private QuestionDraft() { }

    public required QuestionType Type { get; init; }
    public required string Text { get; init; }
    public required Vibes Vibes { get; init; }
    public required Boldness Boldness { get; init; }
    public required IReadOnlyList<string> Options { get; init; }

    public byte[] ContentHash => ArabicText.ContentHash(Type, Text);

    /// <exception cref="InvalidQuestionException">The content breaks the rules.</exception>
    public static QuestionDraft Create(
        QuestionType type, string? text, Vibes vibes, Boldness boldness, IReadOnlyList<string?>? options)
    {
        var tidyText = Tidy(text).Replace(QuestionRules.ArabicSubjectPlaceholder, QuestionRules.SubjectPlaceholder, StringComparison.Ordinal);
        string[] tidyOptions = [.. (options ?? []).Select(Tidy)];

        var errors = QuestionRules.Validate(type, tidyText, vibes, boldness, tidyOptions).ToList();
        if (errors.Count > 0) throw new InvalidQuestionException(errors);
        return new QuestionDraft { Type = type, Text = tidyText, Vibes = vibes, Boldness = boldness, Options = tidyOptions };
    }

    /// <summary>
    /// Collapses spaces and removes invisible characters, which could reverse the text around them or make two
    /// identical options look different to the server. The joiners stay because emoji and some words need them.
    /// </summary>
    private static string Tidy(string? text)
    {
        if (text is null) return "";
        var visible = string.Concat(text.Select(c => char.IsWhiteSpace(c) ? ' ' : c).Where(c =>
            c is '\u200C' or '\u200D' || char.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format)));
        return string.Join(' ', visible.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}

public sealed class InvalidQuestionException(IReadOnlyList<QuestionError> errors)
    : Exception($"Invalid question: {string.Join(", ", errors)}.")
{
    public IReadOnlyList<QuestionError> Errors { get; } = errors;
}
