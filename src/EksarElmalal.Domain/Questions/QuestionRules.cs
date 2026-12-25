namespace EksarElmalal.Domain.Questions;

public enum QuestionError
{
    TextMissing,
    TextTooLong,
    UnknownType,
    UnknownBoldness,
    VibesMissing,
    TooBoldForFamily,
    WrongOptionCount,
    OptionInvalid,
    OptionsNotAllowed,
    SubjectPlaceholderMissing,
    SubjectPlaceholderNotAllowed,
}

/// <summary>One set of rules for every source: bank, custom, import and AI.</summary>
public static class QuestionRules
{
    public const int MaxTextLength = 300;
    public const int MaxOptionLength = 100;
    public const int MinOptions = 2;
    public const int MaxOptions = 4;

    /// <summary>Replaced with the subject player's name when a <see cref="QuestionType.WhoKnowsBest"/> round starts.</summary>
    public const string SubjectPlaceholder = "{player}";

    /// <summary>What people type and see instead, because Latin braces are awkward inside Arabic text.</summary>
    public const string ArabicSubjectPlaceholder = "{الاسم}";

    public static IEnumerable<QuestionError> Validate(
        QuestionType type, string? text, Vibes vibes, Boldness boldness, IReadOnlyList<string> options)
    {
        if (!Enum.IsDefined(type)) yield return QuestionError.UnknownType;
        if (!Enum.IsDefined(boldness)) yield return QuestionError.UnknownBoldness;
        if (vibes == Vibes.None || (vibes & ~Vibes.All) != 0) yield return QuestionError.VibesMissing;
        if (vibes.HasFlag(Vibes.Family) && boldness == Boldness.VeryBold) yield return QuestionError.TooBoldForFamily;

        // Text made only of symbols normalizes to nothing and could not be compared for duplicates.
        if (string.IsNullOrWhiteSpace(text) || ArabicText.Normalize(text).Length == 0)
        {
            yield return QuestionError.TextMissing;
        }
        else
        {
            if (text.Length > MaxTextLength) yield return QuestionError.TextTooLong;

            var hasPlaceholder = text.Contains(SubjectPlaceholder, StringComparison.Ordinal);
            if (type == QuestionType.WhoKnowsBest && !hasPlaceholder) yield return QuestionError.SubjectPlaceholderMissing;
            if (type != QuestionType.WhoKnowsBest && hasPlaceholder) yield return QuestionError.SubjectPlaceholderNotAllowed;
        }

        if (type is QuestionType.Scenario or QuestionType.WhoKnowsBest)
        {
            if (options.Count is < MinOptions or > MaxOptions) yield return QuestionError.WrongOptionCount;
            if (options.Any(o => string.IsNullOrWhiteSpace(o) || o.Length > MaxOptionLength)
                || options.Distinct(StringComparer.Ordinal).Count() != options.Count)
                yield return QuestionError.OptionInvalid;
        }
        else if (options.Count > 0)
        {
            yield return QuestionError.OptionsNotAllowed;
        }
    }
}
