using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using static EksarElmalal.Domain.Tests.TestGame;

namespace EksarElmalal.Domain.Tests;

public class AddedQuestionTests
{
    [Fact]
    public void In_the_lobby_questions_wait_for_the_deck_up_to_its_size()
    {
        var game = new TestGame(3);
        var first = SavedQuestion();
        game.Add(first);
        Refused(GameError.QuestionAlreadyInGame, () => game.Add(first));
        for (var i = 1; i < 10; i++) game.Add(SavedQuestion());

        Refused(GameError.DeckFull, () => game.Add(SavedQuestion()));
        Assert.Equal(10, game.Session.AddedQuestionIds.Count);
        Assert.Empty(game.Session.Rounds);
    }

    [Fact]
    public void During_the_game_a_question_takes_an_unopened_round_and_leaves_the_rest_alone()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo, QuestionType.YesNo, QuestionType.YesNo, QuestionType.YesNo);
        game.Vote(1, 0);
        game.Reveal();
        game.Next();
        game.Vote(2, 1);
        var before = game.Session.Rounds.Select(r => r.Text).ToList();
        var added = SavedQuestion(QuestionType.Scenario);

        game.Add(added);

        Assert.Equal(4, game.Session.Rounds.Count);
        Assert.Equal(before.Take(2), game.Session.Rounds.Take(2).Select(r => r.Text));
        Assert.Equal((1, 1), (game.Session.Rounds[0].VoteCount, game.Round.VoteCount));
        var round = Assert.Single(game.Session.Rounds, r => r.Text == added.Text);
        Assert.True(round.RoundNo > 2);
        Assert.Equal((added.Id, QuestionType.Scenario, 3), (round.QuestionId, round.Type, round.Options.Count));
    }

    [Fact]
    public void Added_questions_never_push_each_other_out_and_extend_the_game_when_needed()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo, QuestionType.YesNo, QuestionType.YesNo);
        var added = Enumerable.Range(0, 5).Select(_ => SavedQuestion()).ToList();
        added.ForEach(game.Add);

        Assert.Equal(6, game.Session.Rounds.Count);
        Assert.Equal(Enumerable.Range(1, 6), game.Session.Rounds.Select(r => (int)r.RoundNo));
        Assert.All(added, q => Assert.Single(game.Session.Rounds, r => r.Text == q.Text));
    }

    [Fact]
    public void A_question_can_still_be_added_on_the_last_round()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo);
        game.Reveal();
        var added = SavedQuestion();
        game.Add(added);
        game.Next();
        Assert.Equal(added.Text, game.Round.Text);
    }

    [Fact]
    public void The_game_stops_growing_at_the_limit()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo);
        for (var i = 1; i < Limits.MaxQuestions; i++) game.Add(SavedQuestion());
        Refused(GameError.DeckFull, () => game.Add(SavedQuestion()));
        Assert.Equal(Limits.MaxQuestions, game.Session.Rounds.Count);
    }

    [Fact]
    public void A_repeat_is_refused_only_if_that_gives_nothing_away()
    {
        var game = new TestGame(3);
        game.Session.Start(game.Host,
            [Question(QuestionType.YesNo, text: "عمرك نمت في المواصلات؟"), Question(QuestionType.YesNo, text: "بتغني؟"), Question(QuestionType.YesNo)],
            Limits, game.Now);

        Refused(GameError.QuestionAlreadyInGame, () => game.Add(SavedQuestion(text: "عمرك نِمت فى المواصلات")));

        // This one is still ahead, so the added copy quietly takes its place.
        game.Add(SavedQuestion(text: "بتغني!"));
        Assert.Equal(3, game.Session.Rounds.Count);
        Assert.Equal("بتغني!", game.Session.Rounds[1].Text);
        Refused(GameError.QuestionAlreadyInGame, () => game.Add(SavedQuestion(text: "بتغني")));
    }

    [Fact]
    public void Nothing_can_be_added_once_the_game_is_over()
    {
        var game = new TestGame(3).Start(QuestionType.YesNo);
        game.Session.EndByHost(game.Host, game.Now);
        Refused(GameError.SessionOver, () => game.Add(SavedQuestion()));
    }

    [Fact]
    public void Own_questions_belong_to_whoever_created_the_room()
    {
        var both = Settings() with { QuestionMix = QuestionMix.Both };
        Assert.Equal(5, Session.Create(both, "ABC123", Limits, DateTimeOffset.UtcNow, 5).QuestionOwnerVisitorId);
        Assert.Null(Session.Create(Settings(), "ABC123", Limits, DateTimeOffset.UtcNow, 5).QuestionOwnerVisitorId);
        Assert.Throws<ArgumentNullException>(() => Session.Create(both, "ABC123", Limits, DateTimeOffset.UtcNow));
    }
}
