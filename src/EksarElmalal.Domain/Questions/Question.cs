using EksarElmalal.Domain.Common;

namespace EksarElmalal.Domain.Questions;

public sealed class Question
{
    private Question() { }

    public long Id { get; private set; }
    public PublicId PublicId { get; private set; }
    public QuestionType Type { get; private set; }
    public string Text { get; private set; } = "";
    public List<string> Options { get; private set; } = [];
    public Vibes Vibes { get; private set; }
    public Boldness Boldness { get; private set; }
    public QuestionSource Source { get; private set; }

    /// <summary>The creator of a custom question. Null for the shared bank.</summary>
    public long? OwnerVisitorId { get; private set; }

    public byte[] ContentHash { get; private set; } = [];
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; }

    public static Question Create(
        QuestionType type, string text, Vibes vibes, Boldness boldness, IReadOnlyList<string> options,
        QuestionSource source, long? ownerVisitorId, DateTimeOffset now)
    {
        ThrowIfInvalid(type, text, vibes, boldness, options);
        return new Question
        {
            PublicId = PublicId.New(),
            Type = type,
            Text = text.Trim(),
            Options = [.. options],
            Vibes = vibes,
            Boldness = boldness,
            Source = source,
            OwnerVisitorId = ownerVisitorId,
            ContentHash = ArabicText.ContentHash(type, text),
            CreatedAt = now,
        };
    }

    /// <summary>Applies a new edition of the same question, meaning one with the same content hash.</summary>
    public void Update(string text, Vibes vibes, Boldness boldness, IReadOnlyList<string> options)
    {
        ThrowIfInvalid(Type, text, vibes, boldness, options);
        if (!ArabicText.ContentHash(Type, text).AsSpan().SequenceEqual(ContentHash))
            throw new ArgumentException("The new text is a different question.", nameof(text));

        Text = text.Trim();
        Vibes = vibes;
        Boldness = boldness;
        if (!Options.SequenceEqual(options)) Options = [.. options];
        IsActive = true;
    }

    public void Retire() => IsActive = false;

    private static void ThrowIfInvalid(
        QuestionType type, string text, Vibes vibes, Boldness boldness, IReadOnlyList<string> options)
    {
        var errors = QuestionRules.Validate(type, text, vibes, boldness, options).ToList();
        if (errors.Count > 0)
            throw new ArgumentException($"Invalid question ({string.Join(", ", errors)}): {text}");
    }
}
