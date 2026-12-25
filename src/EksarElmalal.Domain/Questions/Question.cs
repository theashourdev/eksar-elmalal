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

    public static Question Create(QuestionDraft draft, QuestionSource source, long? ownerVisitorId, DateTimeOffset now) => new()
    {
        PublicId = PublicId.New(),
        Type = draft.Type,
        Text = draft.Text,
        Options = [.. draft.Options],
        Vibes = draft.Vibes,
        Boldness = draft.Boldness,
        Source = source,
        OwnerVisitorId = ownerVisitorId,
        ContentHash = draft.ContentHash,
        CreatedAt = now,
    };

    /// <summary>Applies a new edition of the same question, meaning one with the same content hash.</summary>
    public void Update(QuestionDraft draft)
    {
        if (!draft.ContentHash.AsSpan().SequenceEqual(ContentHash))
            throw new ArgumentException("The new text is a different question.", nameof(draft));

        Text = draft.Text;
        Vibes = draft.Vibes;
        Boldness = draft.Boldness;
        if (!Options.SequenceEqual(draft.Options)) Options = [.. draft.Options];
        IsActive = true;
    }

    /// <summary>Whether it can be asked in a session with these settings.</summary>
    public bool Suits(Vibes vibes, Boldness maxBoldness) => IsActive && (Vibes & vibes) != 0 && Boldness <= maxBoldness;

    public void Retire() => IsActive = false;
}
