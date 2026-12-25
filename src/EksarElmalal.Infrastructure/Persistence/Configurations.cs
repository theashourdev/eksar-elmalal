using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EksarElmalal.Infrastructure.Persistence;

internal sealed class VisitorConfiguration : IEntityTypeConfiguration<Visitor>
{
    public void Configure(EntityTypeBuilder<Visitor> b) => b.HasIndex(x => x.PublicId).IsUnique();
}

internal sealed class QuestionConfiguration : IEntityTypeConfiguration<Question>
{
    public void Configure(EntityTypeBuilder<Question> b)
    {
        b.Property(x => x.Text).HasMaxLength(QuestionRules.MaxTextLength);
        b.Property(x => x.Options).HasMaxLength(1000);
        b.Property(x => x.ContentHash).HasMaxLength(32).IsFixedLength();
        b.HasIndex(x => x.PublicId).IsUnique();

        // No filter: EF would otherwise skip null owners, leaving the shared bank open to duplicates.
        b.HasIndex(x => new { x.OwnerVisitorId, x.ContentHash }).IsUnique().HasFilter(null);
        b.HasOne<Visitor>().WithMany().HasForeignKey(x => x.OwnerVisitorId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class SeenQuestionConfiguration : IEntityTypeConfiguration<SeenQuestion>
{
    public void Configure(EntityTypeBuilder<SeenQuestion> b)
    {
        b.HasKey(x => new { x.VisitorId, x.QuestionId });
        b.HasOne<Visitor>().WithMany().HasForeignKey(x => x.VisitorId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Question>().WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> b)
    {
        b.Property(x => x.RoomCode).HasMaxLength(RoomCode.MaxLength).IsUnicode(false);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.QuestionMix).HasDefaultValue(QuestionMix.BankOnly).HasSentinel((QuestionMix)0);
        b.HasOne<Visitor>().WithMany().HasForeignKey(x => x.QuestionOwnerVisitorId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => x.PublicId).IsUnique();
        b.HasIndex(x => x.RoomCode).IsUnique()
            .HasFilter($"[Status] IN ({(int)SessionStatus.Lobby}, {(int)SessionStatus.InProgress})");
        b.HasIndex(x => new { x.Status, x.LastActivityAt });
        b.HasMany(x => x.Players).WithOne().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Rounds).WithOne().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PlayerConfiguration : IEntityTypeConfiguration<Player>
{
    public void Configure(EntityTypeBuilder<Player> b)
    {
        // Compared exactly. The domain decides which names are too alike, and older SQL Server collations
        // treat all emoji as equal.
        b.Property(x => x.Nickname).HasMaxLength(Nickname.MaxLength).UseCollation("Latin1_General_100_BIN2");
        b.HasIndex(x => x.PublicId).IsUnique();
        b.HasIndex(x => new { x.SessionId, x.Nickname }).IsUnique();
        b.HasIndex(x => new { x.SessionId, x.Seat }).IsUnique();
        b.HasOne<Visitor>().WithMany().HasForeignKey(x => x.ControllerVisitorId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class RoundConfiguration : IEntityTypeConfiguration<Round>
{
    public void Configure(EntityTypeBuilder<Round> b)
    {
        b.Property(x => x.Text).HasMaxLength(QuestionRules.MaxTextLength);
        b.Property(x => x.Options).HasMaxLength(1000);
        b.HasIndex(x => new { x.SessionId, x.RoundNo }).IsUnique();
        b.HasOne<Question>().WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectPlayerId).OnDelete(DeleteBehavior.NoAction);
        b.HasMany<Vote>("Votes").WithOne().HasForeignKey(x => x.RoundId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class VoteConfiguration : IEntityTypeConfiguration<Vote>
{
    public void Configure(EntityTypeBuilder<Vote> b)
    {
        b.ToTable(t => t.HasCheckConstraint("CK_Votes_OneChoice",
            "([TargetPlayerId] IS NULL AND [OptionIndex] IS NOT NULL) OR ([TargetPlayerId] IS NOT NULL AND [OptionIndex] IS NULL)"));

        // The final guard against voting twice, whatever the application code does.
        b.HasIndex(x => new { x.RoundId, x.VoterPlayerId }).IsUnique();
        b.HasOne(x => x.Voter).WithMany().HasForeignKey(x => x.VoterPlayerId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.Target).WithMany().HasForeignKey(x => x.TargetPlayerId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class SessionSummaryConfiguration : IEntityTypeConfiguration<SessionSummary>
{
    public void Configure(EntityTypeBuilder<SessionSummary> b)
    {
        b.HasKey(x => x.SessionId);
        b.Property(x => x.SessionId).ValueGeneratedNever();
        b.HasOne<Session>().WithOne().HasForeignKey<SessionSummary>(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
    }
}
