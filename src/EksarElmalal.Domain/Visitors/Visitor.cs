using EksarElmalal.Domain.Common;

namespace EksarElmalal.Domain.Visitors;

/// <summary>An anonymous browser or device. The signed cookie carries its <see cref="PublicId"/>.</summary>
public sealed class Visitor
{
    /// <summary>How long the cookie lasts without a visit.</summary>
    public static readonly TimeSpan RememberedFor = TimeSpan.FromDays(180);

    private Visitor() { }

    public Visitor(DateTimeOffset now)
    {
        PublicId = PublicId.New();
        CreatedAt = LastSeenAt = now;
    }

    public long Id { get; private set; }
    public PublicId PublicId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the cookie was last issued or renewed, not every visit.</summary>
    public DateTimeOffset LastSeenAt { get; private set; }

    public void Seen(DateTimeOffset now) => LastSeenAt = now;
}

/// <summary>Remembers what a visitor was asked, so later sessions can avoid repeats.</summary>
public sealed class SeenQuestion
{
    public long VisitorId { get; init; }
    public long QuestionId { get; init; }
    public DateTimeOffset SeenAt { get; set; }
}
