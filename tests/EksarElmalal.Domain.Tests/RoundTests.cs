using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using static EksarElmalal.Domain.Tests.TestGame;

namespace EksarElmalal.Domain.Tests;

public class RoundTests
{
    private static readonly Func<Player, bool> Everyone = _ => true;

    [Fact]
    public void A_player_votes_once()
    {
        var game = new TestGame(4).Start(QuestionType.YesNo);
        game.Vote(1, 0);
        Refused(GameError.AlreadyVoted, () => game.Vote(1, 1));
        Assert.Equal(1, game.Round.VoteCount);
        Assert.True(game.Round.HasVoted(game[1]));
        Assert.False(game.Round.HasVoted(game[2]));
    }

    [Fact]
    public void Results_are_locked_until_reveal()
    {
        var game = new TestGame(4).Start(QuestionType.YesNo);
        game.Vote(1, 0);
        Refused(GameError.WrongPhase, () => game.Round.GetResult(Limits));
        Refused(GameError.WrongPhase, game.Next);
    }

    [Fact]
    public void Nobody_votes_after_reveal_and_only_the_host_controls_the_round()
    {
        var game = new TestGame(4).Start(QuestionType.YesNo, QuestionType.YesNo);
        Refused(GameError.NotHost, () => game.Session.Reveal(game[2], game.Now));
        game.Reveal();
        Refused(GameError.WrongPhase, () => game.Vote(1, 0));
        Refused(GameError.WrongPhase, game.Reveal);
        Refused(GameError.NotHost, () => game.Session.NextRound(game[2], Limits, game.Now));
    }

    [Fact]
    public void Choices_must_fit_the_question()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo, QuestionType.Scenario, QuestionType.WhoAmongYou);
        Refused(GameError.InvalidChoice, () => game.Vote(1, 2));
        Refused(GameError.InvalidChoice, () => game.VoteFor(1, 2));
        game.Reveal(); game.Next();
        Refused(GameError.InvalidChoice, () => game.Vote(1, 3));
        game.Reveal(); game.Next();
        Refused(GameError.InvalidChoice, () => game.Vote(1, 0));
        Refused(GameError.InvalidChoice, () => game.Session.SubmitVote(game[1], Choice.Of(new TestGame(1)[1]), game.Now));
        game.VoteFor(1, 1); // Voting for yourself is allowed.
    }

    [Fact]
    public void A_player_from_another_session_is_never_accepted()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo);
        Assert.Throws<ArgumentException>(() =>
            game.Session.SubmitVote(new TestGame(1)[1], Choice.Of(0), game.Now));
    }

    [Fact]
    public void Voting_ends_by_itself_when_every_connected_player_has_voted()
    {
        var game = new TestGame(4).Start(QuestionType.YesNo);
        Assert.False(game.Session.TryAutoReveal(_ => false, game.Now)); // Everyone dropped: wait.
        game.Vote(1, 0); game.Vote(2, 0); game.Vote(3, 1);
        Assert.False(game.Session.TryAutoReveal(Everyone, game.Now));
        Assert.True(game.Session.TryAutoReveal(p => p.Seat != 4, game.Now));
        Assert.False(game.Session.TryAutoReveal(Everyone, game.Now));
    }

    [Fact]
    public void The_timer_closes_voting()
    {
        var game = new TestGame(4, Settings(useTimer: true)).Start(QuestionType.YesNo);
        game.Now += TimeSpan.FromSeconds(29);
        game.Vote(1, 0);
        Assert.False(game.Session.TryAutoReveal(Everyone, game.Now));
        game.Now += TimeSpan.FromSeconds(1);
        Refused(GameError.VotingClosed, () => game.Vote(2, 0));
        Assert.True(game.Session.TryAutoReveal(Everyone, game.Now));
    }

    [Fact]
    public void Anonymous_rounds_show_counts_without_names()
    {
        var game = new TestGame(4).Start(QuestionType.WhoAmongYou);
        game.VoteFor(1, 2); game.VoteFor(2, 2); game.VoteFor(3, 2); game.VoteFor(4, 1);
        game.Reveal();
        Assert.Equal([(2, 3), (1, 1)], game.Result.Tallies.Select(t => ((int)t.Target!.Seat, t.Count)));
        Assert.All(game.Result.Tallies, t => Assert.Empty(t.Voters));
    }

    [Fact]
    public void Revealing_early_does_not_expose_the_few_who_voted()
    {
        var game = new TestGame(5).Start(QuestionType.YesNo);
        Assert.Equal(VoteVisibility.Anonymous, game.Round.VoteVisibility);
        game.Vote(2, 0);
        game.Reveal();
        Assert.True(game.Result.IsWithheld);
        Assert.Empty(game.Result.Tallies);
    }

    [Fact]
    public void Small_groups_are_warned_and_still_see_counts()
    {
        var game = new TestGame(2).Start(QuestionType.YesNo);
        Assert.Equal(VoteVisibility.AnonymousSmallGroup, game.Round.VoteVisibility);
        game.Vote(1, 0); game.Vote(2, 0);
        game.Reveal();
        var tally = Assert.Single(game.Result.Tallies);
        Assert.Equal(2, tally.Count);
        Assert.Empty(tally.Voters);
    }

    [Fact]
    public void The_host_cannot_turn_names_on_after_voting_opened()
    {
        var game = new TestGame(4).Start(QuestionType.Scenario, QuestionType.Scenario);
        Refused(GameError.NotHost, () => game.Session.SetRevealScenarioVoters(game[2], true, game.Now));
        for (var seat = 1; seat <= 4; seat++) game.Vote(seat, 0);
        game.Session.SetRevealScenarioVoters(game.Host, true, game.Now);
        game.Reveal();
        Assert.Empty(game.Result.Tallies[0].Voters);

        game.Next();
        for (var seat = 1; seat <= 4; seat++) game.Vote(seat, 0);
        game.Reveal();
        Assert.Equal(4, game.Result.Tallies[0].Voters.Count);
    }

    [Fact]
    public void Guessing_the_subject_scores_and_the_subject_rotates()
    {
        var game = new TestGame(3).Start(QuestionType.WhoKnowsBest, QuestionType.WhoKnowsBest);
        Assert.Same(game[1], game.Round.Subject);
        Assert.EndsWith("عن لاعب 1", game.Round.DisplayText);
        Assert.Equal([1, 2, 3], game.Session.GetPendingVoters().Select(p => (int)p.Seat));

        game.Vote(1, 2); game.Vote(2, 2); game.Vote(3, 0);
        game.Reveal();
        Assert.Equal((byte)2, game.Result.CorrectOption);
        Assert.Equal([game[2]], game.Result.CorrectGuessers);

        game.Next();
        Assert.Same(game[2], game.Round.Subject);
        Assert.Equal([2, 1, 3], game.Session.GetPendingVoters().Select(p => (int)p.Seat));
    }

    [Fact]
    public void Nobody_scores_if_the_subject_did_not_answer()
    {
        var game = new TestGame(3).Start(QuestionType.WhoKnowsBest);
        game.Vote(2, 0); game.Vote(3, 0);
        game.Reveal();
        Assert.Null(game.Result.CorrectOption);
        Assert.Empty(game.Result.CorrectGuessers);
    }

    [Fact]
    public void An_icebreaker_has_no_vote()
    {
        var game = new TestGame(3).Start(QuestionType.Icebreaker, QuestionType.YesNo);
        Assert.Equal(RoundStatus.Revealed, game.Round.Status);
        Refused(GameError.WrongPhase, () => game.Vote(1, 0));
        game.Next();
        Assert.Equal(RoundStatus.Voting, game.Round.Status);
    }

    [Fact]
    public void Someone_joining_mid_game_plays_from_the_next_round()
    {
        var game = new TestGame(2).Start(QuestionType.WhoAmongYou, QuestionType.WhoAmongYou);
        game.Join(3);
        Refused(GameError.NotInRound, () => game.VoteFor(3, 1));
        Refused(GameError.InvalidChoice, () => game.VoteFor(1, 3));
        game.Reveal(); game.Next();
        game.VoteFor(3, 1);
        Refused(GameError.JoinClosed, () => game.Join(4));
    }

    [Fact]
    public void Someone_who_left_returns_to_their_seat()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo);
        var player = game[3];
        game.Vote(3, 0);
        game.Session.Leave(player, game.Now);
        Refused(GameError.NicknameTaken, () => game.Join(9, player.Nickname));
        Assert.Same(player, game.Join(3));
        Refused(GameError.AlreadyVoted, () => game.Vote(3, 1));
    }

    [Fact]
    public void The_game_survives_the_host_leaving_and_ends_when_one_player_is_left()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo);
        game.Session.Leave(game[1], game.Now);
        Assert.Equal(2, game.Host.Seat);
        game.Session.Leave(game[2], game.Now);
        Assert.Equal(SessionStatus.Finished, game.Session.Status);
        Refused(GameError.SessionOver, () => game.Vote(3, 0));
    }

    [Fact]
    public void The_host_role_moves_to_the_next_connected_player()
    {
        var game = new TestGame(4);
        Assert.Same(game[3], game.Session.HandOverHost(p => p.Seat is 1 or 3));
        Assert.Same(game[1], game.Session.HandOverHost(p => p.Seat is 1 or 2));
        Assert.Null(game.Session.HandOverHost(_ => false));
        Assert.Equal(1, game.Host.Seat);
    }

    [Fact]
    public void The_session_finishes_after_the_last_round()
    {
        var game = new TestGame(2).Start(QuestionType.YesNo);
        game.Reveal(); game.Next();
        Assert.Equal(SessionStatus.Finished, game.Session.Status);
        Assert.Equal(game.Now, game.Session.EndedAt);
        Refused(GameError.SessionOver, game.Next);
        Refused(GameError.SessionOver, () => game.Session.EndByHost(game.Host, game.Now));
    }
}
