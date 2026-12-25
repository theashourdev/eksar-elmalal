using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;

namespace EksarElmalal.Domain.Tests;

public class RandomPlayTests
{
    /// <summary>Throws random commands at random games, legal or not, and checks what must always hold.</summary>
    [Fact]
    public void No_sequence_of_commands_breaks_the_game()
    {
        var finished = 0;
        Parallel.For(0, 500, seed =>
        {
            var random = new Random(seed);
            var game = new TestGame(random.Next(1, 8), TestGame.Settings(useTimer: random.Next(2) == 0));
            var session = game.Session;

            // A few extra commands after the end check that a finished game stays finished.
            for (int step = 0, afterEnd = 0; step < 400 && afterEnd < 10; step++)
            {
                if (session.IsOver) afterEnd++;
                game.Now += TimeSpan.FromSeconds(random.Next(4));
                var before = (session.Status, session.CurrentRoundNo, Votes: session.CurrentRound?.VoteCount);
                var played = Opened(session);
                try
                {
                    Act(game, random);
                }
                catch (GameRuleException)
                {
                    Assert.Equal(before, (session.Status, session.CurrentRoundNo, session.CurrentRound?.VoteCount));
                }

                Check(session);
                Assert.Equal(played, Opened(session).Take(played.Count));
            }

            if (session.Status == SessionStatus.Finished) Interlocked.Increment(ref finished);
        });

        Assert.True(finished > 250, $"Only {finished} games finished, so the test is not exercising much.");
    }

    private static List<string> Opened(Session session) =>
        [.. session.Rounds.Where(r => r.Status != RoundStatus.Pending).OrderBy(r => r.RoundNo).Select(r => r.Text)];

    private static void Act(TestGame game, Random random)
    {
        var session = game.Session;
        var player = session.Players[random.Next(session.Players.Count)];
        var other = session.Players[random.Next(session.Players.Count)];
        switch (random.Next(100))
        {
            case < 60:
                session.SubmitVote(player, random.Next(2) == 0 ? Choice.Of(other) : Choice.Of((byte)random.Next(4)), game.Now);
                break;
            case < 65: game.Join(random.Next(1, 14)); break;
            case < 67: session.Leave(player, game.Now); break;
            case < 68: session.Kick(player, other, game.Now); break;
            case < 70: session.HandOverHost(_ => random.Next(2) == 0); break;
            case < 78: session.TryAutoReveal(_ => random.Next(4) > 0, game.Now); break;
            case < 82: session.Reveal(player, game.Now); break;
            case < 90: session.NextRound(random.Next(3) == 0 ? player : session.Host!, TestGame.Limits, game.Now); break;
            case < 92: session.SetRevealScenarioVoters(player, random.Next(2) == 0, game.Now); break;
            case < 94 when random.Next(4) == 0: session.AddQuestion(TestGame.SavedQuestion((QuestionType)random.Next(1, 6)), TestGame.Limits, random, game.Now); break;
            default:
                session.Start(session.Host!, [.. Enumerable.Range(0, 6).Select(_ =>
                    TestGame.Question((QuestionType)random.Next(1, 6)))], TestGame.Limits, game.Now);
                break;
        }
    }

    private static void Check(Session session)
    {
        Assert.Equal(session.Players.Count, session.Players.Select(p => p.Seat).Distinct().Count());
        Assert.Equal(session.Players.Count, session.Players.Select(p => p.Nickname).Distinct().Count());
        Assert.InRange(session.Players.Count(p => p.IsActive), 0, TestGame.Limits.MaxPlayers);
        if (!session.IsOver) Assert.True(session.Host is { IsActive: true });
        if (session.Status == SessionStatus.InProgress)
            Assert.True(session.Players.Count(p => p.IsActive) >= Session.MinPlayersToContinue);

        Assert.Equal(Enumerable.Range(1, session.Rounds.Count), session.Rounds.Select(r => (int)r.RoundNo));
        Assert.InRange(session.Rounds.Count, 0, TestGame.Limits.MaxQuestions);
        foreach (var round in session.Rounds)
        {
            Assert.Equal(round.Votes.Count, round.Votes.Select(v => v.Voter).Distinct().Count());
            if (round.Status != RoundStatus.Revealed) continue;

            var result = round.GetResult(TestGame.Limits);
            if (round.VoteVisibility != VoteVisibility.Named) Assert.All(result.Tallies, t => Assert.Empty(t.Voters));
            if (round.VoteVisibility == VoteVisibility.Anonymous && !result.IsWithheld)
                Assert.True(round.VoteCount >= TestGame.Limits.MinVotersForAnonymity);
        }

        session.GetScoreboard(TestGame.Limits);
    }
}
