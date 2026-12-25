using EksarElmalal.Domain.Common;

namespace EksarElmalal.Domain.Visitors;

/// <summary>An anonymous browser or device. The signed cookie carries its <see cref="PublicId"/>.</summary>
public sealed class Visitor
{
    private Visitor() { }

    public Visitor(DateTimeOffset now)
    {
        PublicId = PublicId.New();
        CreatedAt = LastSeenAt = now;
    }

    public long Id { get; private set; }
    public PublicId PublicId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }
}

/// <summary>Remembers what a visitor was asked, so later sessions can avoid repeats.</summary>
public sealed class SeenQuestion
{
    public long VisitorId { get; init; }
    public long QuestionId { get; init; }
    public DateTimeOffset SeenAt { get; set; }
}
