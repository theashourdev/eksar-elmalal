using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace EksarElmalal.Infrastructure.Persistence;

public sealed class GameDbContext(DbContextOptions<GameDbContext> options)
    : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<Visitor> Visitors => Set<Visitor>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<SeenQuestion> SeenQuestions => Set<SeenQuestion>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Player> Players => Set<Player>();
    public DbSet<Round> Rounds => Set<Round>();
    public DbSet<Vote> Votes => Set<Vote>();
    public DbSet<SessionSummary> SessionSummaries => Set<SessionSummary>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<PublicId>().HaveConversion<PublicIdConverter>()
            .HaveMaxLength(PublicId.Length).AreFixedLength().AreUnicode(false);
        builder.Properties<DateTimeOffset>().HavePrecision(3);
    }

    protected override void OnModelCreating(ModelBuilder builder) =>
        builder.ApplyConfigurationsFromAssembly(typeof(GameDbContext).Assembly);

    private sealed class PublicIdConverter() : ValueConverter<PublicId, string>(id => id.Value, s => PublicId.Parse(s, null));
}
