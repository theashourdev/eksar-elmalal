using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Domain.Sessions;

public sealed class Round
{
    private readonly List<Vote> _votes = [];

    private Round() { }

    internal Round(Question question, byte roundNo)
    {
        RoundNo = roundNo;
        SetQuestion(question);
    }

    /// <summary>Copies the question in. Only for a round nobody has seen.</summary>
    internal void SetQuestion(Question question)
    {
        if (Status != RoundStatus.Pending) throw new InvalidOperationException("The round has already been opened.");
        QuestionId = question.Id == 0 ? null : question.Id;
        Type = question.Type;
        Text = question.Text;
        Options = [.. question.Options];
    }

    public long Id { get; private set; }
    public long SessionId { get; private set; }
    public byte RoundNo { get; private set; }
    public RoundStatus Status { get; private set; } = RoundStatus.Pending;

    /// <summary>For history only. The round plays from its own copy below, so edits never touch past rounds.</summary>
    public long? QuestionId { get; private set; }

    public QuestionType Type { get; private set; }

    /// <summary>As written, possibly with a placeholder. Show <see cref="DisplayText"/> to players.</summary>
    public string Text { get; private set; } = "";

    public List<string> Options { get; private set; } = [];

    /// <summary>The player being guessed about in مين يعرف التاني أكتر؟</summary>
    public Player? Subject { get; private set; }

    public long? SubjectPlayerId { get; private set; }
    public VoteVisibility VoteVisibility { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? VotingEndsAt { get; private set; }
    public DateTimeOffset? RevealedAt { get; private set; }

    /// <summary>Raw votes, for the engine and the database. Everyone else uses <see cref="GetResult"/>.</summary>
    internal IReadOnlyList<Vote> Votes => _votes;

    public int VoteCount => _votes.Count;

    public string DisplayText => Text.Replace(QuestionRules.SubjectPlaceholder, Subject?.Nickname, StringComparison.Ordinal);

    /// <summary>Safe to show during voting: that someone voted, never what they chose.</summary>
    public bool HasVoted(Player player) => _votes.Any(v => v.Voter == player);

    /// <summary>Throws until the round is revealed, so a choice cannot slip out early.</summary>
    public RoundResult GetResult(GameLimits limits) =>
        Status == RoundStatus.Revealed
            ? RoundResult.From(this, limits)
            : throw new GameRuleException(GameError.WrongPhase);

    internal void Open(Player? subject, VoteVisibility visibility, DateTimeOffset now, byte? voteSeconds)
    {
        Subject = subject;
        VoteVisibility = visibility;
        StartedAt = now;

        // A كسر رتم card has nothing to vote on, so it is ready to move on at once.
        if (visibility == VoteVisibility.None)
        {
            Reveal(now);
            return;
        }

        Status = RoundStatus.Voting;
        VotingEndsAt = voteSeconds is { } seconds ? now.AddSeconds(seconds) : null;
    }

    internal bool Asks(QuestionType type, string text) =>
        Type == type && ArabicText.Normalize(Text) == ArabicText.Normalize(text);

    internal bool IsOutOfTime(DateTimeOffset now) => VotingEndsAt <= now;

    internal void AddVote(Vote vote) => _votes.Add(vote);

    internal void Reveal(DateTimeOffset now)
    {
        Status = RoundStatus.Revealed;
        RevealedAt = now;
    }
}

/// <summary>What a player picked: another player for مين فيكم؟ and an option for the rest.</summary>
public sealed record Choice
{
    private Choice(Player? target, byte? optionIndex) => (Target, OptionIndex) = (target, optionIndex);

    public Player? Target { get; }
    public byte? OptionIndex { get; }

    public static Choice Of(Player target) => new(target, null);

    /// <param name="optionIndex">Position in the options. For أه ولا لأ: 0 is أه and 1 is لأ.</param>
    public static Choice Of(byte optionIndex) => new(null, optionIndex);
}

/// <summary>Exactly one of <see cref="Target"/> and <see cref="OptionIndex"/> is set.</summary>
public sealed class Vote
{
    private Vote() { }

    internal Vote(Player voter, Choice choice, DateTimeOffset now)
    {
        Voter = voter;
        Target = choice.Target;
        OptionIndex = choice.OptionIndex;
        CastAt = now;
    }

    public long Id { get; private set; }
    public long RoundId { get; private set; }
    public Player Voter { get; private set; } = null!;
    public long VoterPlayerId { get; private set; }
    public Player? Target { get; private set; }
    public long? TargetPlayerId { get; private set; }
    public byte? OptionIndex { get; private set; }
    public DateTimeOffset CastAt { get; private set; }
}
