using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;
using Microsoft.EntityFrameworkCore;

namespace EksarElmalal.Integration.Tests;

[Collection(GameAppCollection.Name)]
public class FullGameTests(GameApp app)
{
    private static readonly GameLimits Limits = new();

    /// <summary>
    /// Plays a whole game from the real bank and reloads everything from SQL Server before every action.
    /// If any state lived only in memory, a refresh or restart would lose it and this would fail.
    /// </summary>
    [Fact]
    public async Task A_full_game_survives_a_reload_before_every_action()
    {
        var code = RoomCode.New(6);
        await app.WithDb(async db =>
        {
            var visitor = new Visitor(DateTimeOffset.UtcNow);
            db.Visitors.Add(visitor);
            await db.SaveChangesAsync();

            var session = Session.Create(
                new SessionSettings(PlayMode.PassAndPlay, SessionPreset.Friends, Boldness.VeryBold, 10, RevealScenarioVoters: true),
                code, Limits, DateTimeOffset.UtcNow);
            foreach (var name in new[] { "😀", "😎", "كريم", "سارة" })
                session.Join(name, visitor.Id, Limits, DateTimeOffset.UtcNow);

            var bank = await db.Questions.AsNoTracking().Where(q => q.Source == QuestionSource.Bank).ToListAsync();
            var deck = DeckComposer.Compose(bank.Select(q => new DeckCandidate(q)), session.Vibes, session.MaxBoldness,
                session.QuestionCount, Limits.IcebreakerEvery, new Random(7));
            session.Start(session.Host!, deck, Limits, DateTimeOffset.UtcNow);
            db.Sessions.Add(session);
            await db.SaveChangesAsync();
        });

        for (var step = 0; step < 100 && await Play(Step); step++) { }

        await Play(session =>
        {
            Assert.Equal(SessionStatus.Finished, session.Status);
            Assert.Equal(10, session.Rounds.Count);
            Assert.All(session.Rounds, r => Assert.Equal(r.Type == QuestionType.Icebreaker ? 0 : 4, r.VoteCount));
            var guesses = session.Rounds.Count(r => r.Type == QuestionType.WhoKnowsBest);
            Assert.All(session.GetScoreboard(Limits).Scores, s => Assert.InRange(s.Points, 0, guesses));
            Assert.Equal(guesses * 3, session.GetScoreboard(Limits).Scores.Sum(s => s.Points));
        });

        void Step(Session session)
        {
            var round = session.CurrentRound!;
            if (round.Status == RoundStatus.Revealed)
            {
                session.NextRound(session.Host!, Limits, DateTimeOffset.UtcNow);
                return;
            }

            var voter = session.GetPendingVoters()[0];
            session.SubmitVote(voter, round.Type == QuestionType.WhoAmongYou ? Choice.Of(session.Host!) : Choice.Of(1),
                DateTimeOffset.UtcNow);
            session.TryAutoReveal(_ => true, DateTimeOffset.UtcNow);
        }

        async Task<bool> Play(Action<Session> action)
        {
            var isOver = false;
            await app.WithDb(async db =>
            {
                var session = await db.Sessions.Include(s => s.Players).Include("Rounds.Votes")
                    .AsSplitQuery().SingleAsync(s => s.RoomCode == code);
                action(session);
                await db.SaveChangesAsync();
                isOver = session.IsOver;
            });
            return !isOver;
        }
    }

    [Fact]
    public Task Two_devices_changing_one_session_at_once_cannot_overwrite_each_other() => app.WithDb(async db =>
    {
        var visitor = new Visitor(DateTimeOffset.UtcNow);
        db.Visitors.Add(visitor);
        await db.SaveChangesAsync();
        var session = Session.Create(new SessionSettings(PlayMode.MultiDevice, SessionPreset.Mix, Boldness.Light, 5),
            RoomCode.New(6), Limits, DateTimeOffset.UtcNow);
        session.Join("منى", visitor.Id, Limits, DateTimeOffset.UtcNow);
        db.Sessions.Add(session);
        await db.SaveChangesAsync();

        await app.WithDb(async other =>
        {
            var copy = await other.Sessions.Include(s => s.Players).SingleAsync(s => s.Id == session.Id);
            copy.EndByHost(copy.Host!, DateTimeOffset.UtcNow);
            await other.SaveChangesAsync();
        });

        session.SetRevealScenarioVoters(session.Host!, true, DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
    });
}
