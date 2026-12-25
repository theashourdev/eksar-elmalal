using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;

namespace EksarElmalal.Domain.Tests;

/// <summary>A game with one device per player and a clock the test controls.</summary>
internal sealed class TestGame
{
    public static readonly GameLimits Limits = new();
    private static int _questionNumber;

    public TestGame(int players, SessionSettings? settings = null)
    {
        Session = Session.Create(settings ?? Settings(), "ABC123", Limits, Now);
        for (var i = 1; i <= players; i++) Join(i);
    }

    public Session Session { get; }
    public DateTimeOffset Now { get; set; } = new(2026, 12, 25, 20, 0, 0, TimeSpan.Zero);
    public Player this[int seat] => Session.Players.Single(p => p.Seat == seat);
    public Player Host => Session.Host!;
    public Round Round => Session.CurrentRound!;

    public static SessionSettings Settings(
        PlayMode mode = PlayMode.MultiDevice, bool revealScenarioVoters = false, bool useTimer = false) =>
        new(mode, SessionPreset.Friends, Boldness.VeryBold, 10,
            RevealScenarioVoters: revealScenarioVoters, UseTimer: useTimer);

    public static Question Question(
        QuestionType type, Boldness boldness = Boldness.Light, Vibes vibes = Vibes.Friends, string? text = null)
    {
        text ??= $"سؤال {Interlocked.Increment(ref _questionNumber)}";
        if (type == QuestionType.WhoKnowsBest) text += " عن {player}";
        string[] options = type is QuestionType.WhoKnowsBest or QuestionType.Scenario ? ["أ", "ب", "ج"] : [];
        return Questions.Question.Create(
            QuestionDraft.Create(type, text, vibes, boldness, options), QuestionSource.Bank, null, DateTimeOffset.UnixEpoch);
    }

    /// <summary>A question as it looks once it has been saved, with a database key.</summary>
    public static Question SavedQuestion(QuestionType type = QuestionType.YesNo, string? text = null)
    {
        var question = Question(type, text: text);
        typeof(Question).GetProperty(nameof(Questions.Question.Id))!.SetValue(question, (long)Interlocked.Increment(ref _questionNumber));
        return question;
    }

    public void Add(Question question) => Session.AddQuestion(question, Limits, new Random(1), Now);

    public Player Join(int number, string? nickname = null) =>
        Session.Join(nickname ?? $"لاعب {number}", number, Limits, Now);

    public TestGame Start(params QuestionType[] types)
    {
        Session.Start(Host, [.. types.Select(t => Question(t))], Limits, Now);
        return this;
    }

    public void Vote(int seat, byte option) => Session.SubmitVote(this[seat], Choice.Of(option), Now);
    public void VoteFor(int seat, int target) => Session.SubmitVote(this[seat], Choice.Of(this[target]), Now);
    public void Reveal() => Session.Reveal(Host, Now);
    public void Next() => Session.NextRound(Host, Limits, Now);
    public RoundResult Result => Round.GetResult(Limits);

    public static void Refused(GameError error, Action action) =>
        Assert.Equal(error, Assert.Throws<GameRuleException>(action).Error);
}
