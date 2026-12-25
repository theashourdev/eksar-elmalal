using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;
using EksarElmalal.Infrastructure.Persistence;
using EksarElmalal.Infrastructure.Seeding;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EksarElmalal.Integration.Tests;

[Collection(GameAppCollection.Name)]
public class DatabaseTests(GameApp app)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly GameLimits Limits = new();

    [Fact]
    public Task Migrations_match_the_model() => app.WithDb(db =>
    {
        Assert.False(db.Database.HasPendingModelChanges());
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Bank_covers_every_type_and_vibe_and_reseeding_changes_nothing()
    {
        List<Question> before = [], after = [];
        await app.WithDb(async db => before = await Bank(db));

        await using (var scope = app.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<QuestionBankSeeder>().SeedAsync();
        await app.WithDb(async db => after = await Bank(db));

        Assert.All(before, q => Assert.True(q.IsActive));
        Assert.Equal(before.Select(q => (q.Id, q.PublicId, q.Text)), after.Select(q => (q.Id, q.PublicId, q.Text)));
        foreach (var type in Enum.GetValues<QuestionType>())
            foreach (var vibe in new[] { Vibes.Friends, Vibes.Family, Vibes.Engaged })
                Assert.Contains(before, q => q.Type == type && q.Vibes.HasFlag(vibe));

        static Task<List<Question>> Bank(GameDbContext db) => db.Questions.AsNoTracking()
            .Where(q => q.Source == QuestionSource.Bank).OrderBy(q => q.Id).ToListAsync();
    }

    [Fact]
    public Task Shared_bank_rejects_a_respelled_duplicate() => app.WithDb(async db =>
    {
        var existing = await db.Questions.AsNoTracking()
            .FirstAsync(q => q.OwnerVisitorId == null && q.Type == QuestionType.YesNo);
        db.Questions.Add(Question.Create(
            QuestionDraft.Create(existing.Type, existing.Text + " !!", Vibes.All, Boldness.Light, []), QuestionSource.Bank, null, Now));

        await AssertUniqueViolation(db);
    });

    [Fact]
    public Task Database_blocks_a_second_vote_even_without_the_engine() => app.WithDb(async db =>
    {
        var (_, players, round) = await AddGame(db);
        await InsertVote(db, round, players[0], null, 0);

        var error = await Assert.ThrowsAsync<SqlException>(() => InsertVote(db, round, players[0], null, 1));
        Assert.Equal(2601, error.Number);
    });

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public Task A_vote_must_hold_exactly_one_choice(bool target, bool option) => app.WithDb(async db =>
    {
        var (_, players, round) = await AddGame(db);

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            InsertVote(db, round, players[0], target ? players[1].Id : null, option ? 0 : null));
        Assert.Contains("CK_Votes_OneChoice", error.Message);
    });

    [Fact]
    public Task A_room_code_is_unique_until_its_session_ends() => app.WithDb(async db =>
    {
        var (first, _, _) = await AddGame(db);
        db.Sessions.Add(NewSession(first.RoomCode));
        await AssertUniqueViolation(db);

        db.ChangeTracker.Clear();
        await db.Sessions.Where(s => s.Id == first.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SessionStatus.Finished));
        db.Sessions.Add(NewSession(first.RoomCode));
        await db.SaveChangesAsync();
    });

    [Fact]
    public Task Deleting_a_question_keeps_past_rounds_intact() => app.WithDb(async db =>
    {
        var (_, _, round) = await AddGame(db);
        await db.Questions.Where(q => q.Id == round.QuestionId).ExecuteDeleteAsync();

        var reloaded = await db.Rounds.AsNoTracking().SingleAsync(r => r.Id == round.Id);
        Assert.Null(reloaded.QuestionId);
        Assert.Equal(round.Text, reloaded.Text);
        Assert.Equal(round.Options, reloaded.Options);
    });

    [Fact]
    public Task Cleanup_can_delete_a_whole_session_in_one_statement() => app.WithDb(async db =>
    {
        var (session, players, round) = await AddGame(db);
        await InsertVote(db, round, players[0], players[1].Id, null);
        db.SessionSummaries.Add(new SessionSummary { SessionId = session.Id, ResultsJson = "{}", CreatedAt = Now });
        await db.SaveChangesAsync();

        await db.Sessions.Where(s => s.Id == session.Id).ExecuteDeleteAsync();

        Assert.False(await db.Players.AnyAsync(p => p.SessionId == session.Id));
        Assert.False(await db.Votes.AnyAsync(v => v.RoundId == round.Id));
        Assert.False(await db.SessionSummaries.AnyAsync(s => s.SessionId == session.Id));
    });

    private static async Task<(Session, IReadOnlyList<Player>, Round)> AddGame(GameDbContext db)
    {
        var visitor = new Visitor(Now);
        db.Visitors.Add(visitor);
        await db.SaveChangesAsync();

        var question = Question.Create(QuestionDraft.Create(QuestionType.Scenario, $"تختار إيه؟ {Guid.NewGuid()}", Vibes.Friends,
            Boldness.Light, ["ده", "ده برضه"]), QuestionSource.Custom, visitor.Id, Now);
        db.Questions.Add(question);
        await db.SaveChangesAsync();

        var session = NewSession(RoomCode.New(8));
        var host = session.Join("منى", visitor.Id, Limits, Now);
        session.Join("كريم", visitor.Id, Limits, Now);
        session.Start(host, [question], Limits, Now);
        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        return (session, session.Players, session.Rounds[0]);
    }

    private static Session NewSession(string roomCode) => Session.Create(
        new SessionSettings(PlayMode.PassAndPlay, SessionPreset.Friends, Boldness.Light, 10), roomCode, Limits, Now);

    private static Task InsertVote(GameDbContext db, Round round, Player voter, long? targetId, int? option) =>
        db.Database.ExecuteSqlAsync($"""
            INSERT INTO Votes (RoundId, VoterPlayerId, TargetPlayerId, OptionIndex, CastAt)
            VALUES ({round.Id}, {voter.Id}, {targetId}, {option}, {Now})
            """);

    private static async Task AssertUniqueViolation(GameDbContext db)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(2601, Assert.IsType<SqlException>(error.InnerException).Number);
    }
}
