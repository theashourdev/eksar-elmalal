using EksarElmalal.Domain.Common;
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
        db.Questions.Add(Question.Create(existing.Type, existing.Text + " !!", Vibes.All, Boldness.Light, [],
            QuestionSource.Bank, null, Now));

        await AssertUniqueViolation(db);
    });

    [Fact]
    public Task A_player_cannot_vote_twice_in_a_round() => app.WithDb(async db =>
    {
        var (_, players, round) = await AddGame(db);
        db.Votes.Add(new Vote { RoundId = round.Id, VoterPlayerId = players[0].Id, OptionIndex = 0, CastAt = Now });
        await db.SaveChangesAsync();

        db.Votes.Add(new Vote { RoundId = round.Id, VoterPlayerId = players[0].Id, OptionIndex = 1, CastAt = Now });
        await AssertUniqueViolation(db);
    });

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public Task A_vote_must_hold_exactly_one_choice(bool target, bool option) => app.WithDb(async db =>
    {
        var (_, players, round) = await AddGame(db);
        db.Votes.Add(new Vote
        {
            RoundId = round.Id,
            VoterPlayerId = players[0].Id,
            TargetPlayerId = target ? players[1].Id : null,
            OptionIndex = option ? (byte)0 : null,
            CastAt = Now,
        });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("CK_Votes_OneChoice", error.InnerException!.Message);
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
        db.Votes.Add(new Vote { RoundId = round.Id, VoterPlayerId = players[0].Id, TargetPlayerId = players[1].Id, CastAt = Now });
        db.SessionSummaries.Add(new SessionSummary { SessionId = session.Id, ResultsJson = "{}", CreatedAt = Now });
        await db.SaveChangesAsync();

        await db.Sessions.Where(s => s.Id == session.Id).ExecuteDeleteAsync();

        Assert.False(await db.Players.AnyAsync(p => p.SessionId == session.Id));
        Assert.False(await db.Votes.AnyAsync(v => v.RoundId == round.Id));
        Assert.False(await db.SessionSummaries.AnyAsync(s => s.SessionId == session.Id));
    });

    private static async Task<(Session, List<Player>, Round)> AddGame(GameDbContext db)
    {
        var visitor = new Visitor(Now);
        db.Visitors.Add(visitor);
        await db.SaveChangesAsync();

        var question = Question.Create(QuestionType.Scenario, $"تختار إيه؟ {Guid.NewGuid()}", Vibes.Friends,
            Boldness.Light, ["ده", "ده برضه"], QuestionSource.Custom, visitor.Id, Now);
        db.Questions.Add(question);
        await db.SaveChangesAsync();

        var session = NewSession(PublicId.New().Value[..8]);
        session.Players.Add(new Player { Seat = 1, Nickname = "منى", ControllerVisitorId = visitor.Id, JoinedAt = Now });
        session.Players.Add(new Player { Seat = 2, Nickname = "كريم", ControllerVisitorId = visitor.Id, JoinedAt = Now });
        session.Rounds.Add(new Round
        {
            RoundNo = 1, Type = question.Type, Text = question.Text, Options = question.Options, QuestionId = question.Id,
        });
        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        return (session, session.Players, session.Rounds[0]);
    }

    private static Session NewSession(string roomCode) => new()
    {
        RoomCode = roomCode,
        Mode = PlayMode.PassAndPlay,
        Preset = SessionPreset.Friends,
        Vibes = Vibes.Friends,
        MaxBoldness = Boldness.Light,
        QuestionCount = 10,
        CreatedAt = Now,
        LastActivityAt = Now,
    };

    private static async Task AssertUniqueViolation(GameDbContext db)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(2601, Assert.IsType<SqlException>(error.InnerException).Number);
    }
}
