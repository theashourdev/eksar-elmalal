using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using static EksarElmalal.Domain.Tests.TestGame;

namespace EksarElmalal.Domain.Tests;

public class ScoreboardTests
{
    [Fact]
    public void Points_and_titles_follow_the_revealed_rounds()
    {
        var game = new TestGame(4).Start(QuestionType.WhoAmongYou, QuestionType.WhoKnowsBest, QuestionType.WhoKnowsBest);
        game.VoteFor(1, 3); game.VoteFor(2, 3); game.VoteFor(3, 2); game.VoteFor(4, 1);
        game.Reveal(); game.Next();

        game.Vote(1, 0); game.Vote(2, 0); game.Vote(3, 0); game.Vote(4, 1); // Subject 1: guessed by 2 and 3.
        game.Reveal(); game.Next();
        game.Vote(2, 0); game.Vote(1, 1); game.Vote(3, 0); game.Vote(4, 1); // Subject 2: guessed by 3 only.
        game.Reveal(); game.Next();

        var board = game.Session.GetScoreboard(Limits);
        Assert.Equal([(3, 2), (2, 1), (1, 0), (4, 0)], board.Scores.Select(s => ((int)s.Player.Seat, s.Points)));
        Assert.Equal(
            [(Title.StarOfTheNight, 3), (Title.UnderTheRadar, 4), (Title.KnowsEveryone, 3), (Title.OpenBook, 1), (Title.ClosedBook, 2)],
            board.Titles.Select(t => (t.Title, (int)Assert.Single(t.Winners).Seat)));
    }

    [Fact]
    public void A_complete_tie_gives_no_titles()
    {
        var game = new TestGame(2).Start(QuestionType.WhoAmongYou);
        game.VoteFor(1, 2); game.VoteFor(2, 1);
        game.Reveal();
        Assert.Empty(game.Session.GetScoreboard(Limits).Titles);
    }

    [Fact]
    public void Withheld_and_unrevealed_votes_leave_no_trace()
    {
        var game = new TestGame(5).Start(QuestionType.WhoAmongYou, QuestionType.WhoAmongYou);
        game.VoteFor(1, 2);
        Assert.Empty(game.Session.GetScoreboard(Limits).Titles);
        game.Reveal();
        Assert.Empty(game.Session.GetScoreboard(Limits).Titles);
        game.Next();
        for (var seat = 1; seat <= 5; seat++) game.VoteFor(seat, 2);
        game.Session.EndByHost(game.Host, game.Now);
        Assert.Empty(game.Session.GetScoreboard(Limits).Titles);
    }

    [Fact]
    public void Kicked_players_are_not_listed()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo);
        game.Session.Kick(game.Host, game[2], game.Now);
        Assert.Equal([1, 3], game.Session.GetScoreboard(Limits).Scores.Select(s => (int)s.Player.Seat));
    }
}
