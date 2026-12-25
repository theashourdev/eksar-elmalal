using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Domain.Sessions;

/// <summary>
/// One game from lobby to final card. All rules live here: every change goes through a method that checks it
/// and throws <see cref="GameRuleException"/> without changing anything if it is not allowed.
/// Not thread safe, so callers run one command at a time per session.
/// </summary>
public sealed class Session
{
    /// <summary>A game with fewer active players than this ends by itself.</summary>
    public const int MinPlayersToContinue = 2;

    private readonly List<Player> _players = [];
    private readonly List<Round> _rounds = [];

    private Session() { }

    public long Id { get; private set; }
    public PublicId PublicId { get; private set; }

    /// <summary>Short code players type to join. Reusable once the session ends.</summary>
    public string RoomCode { get; private set; } = "";

    public PlayMode Mode { get; private set; }
    public SessionPreset Preset { get; private set; }
    public Vibes Vibes { get; private set; }
    public Boldness MaxBoldness { get; private set; }

    /// <summary>What the host asked for. The deck can be shorter if too few questions match.</summary>
    public byte QuestionCount { get; private set; }

    public QuestionMix QuestionMix { get; private set; }

    /// <summary>Whose own questions to use. Fixed at creation, so a later host's private questions never show up uninvited.</summary>
    public long? QuestionOwnerVisitorId { get; private set; }

    /// <summary>Questions players added inside this room, before or during the game.</summary>
    public IReadOnlyList<long> AddedQuestionIds { get; private set; } = [];

    /// <summary>Host option for مواقف واختيارات: show who picked what. Off unless the host turns it on.</summary>
    public bool RevealScenarioVoters { get; private set; }

    /// <summary>Null when the host did not turn on the timer.</summary>
    public byte? VoteSeconds { get; private set; }

    public SessionStatus Status { get; private set; } = SessionStatus.Lobby;
    public byte HostSeat { get; private set; } = 1;
    public byte CurrentRoundNo { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastActivityAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyList<Player> Players => _players;
    public IReadOnlyList<Round> Rounds => _rounds;

    public Player? Host => _players.Find(p => p.Seat == HostSeat);
    public Round? CurrentRound => _rounds.Find(r => r.RoundNo == CurrentRoundNo);
    public bool IsOver => Status is SessionStatus.Finished or SessionStatus.Abandoned;

    private IEnumerable<Player> ActivePlayers => _players.Where(p => p.IsActive).OrderBy(p => p.Seat);

    /// <param name="creatorVisitorId">Needed when the settings ask for the creator's own questions.</param>
    public static Session Create(
        SessionSettings settings, string roomCode, GameLimits limits, DateTimeOffset now, long? creatorVisitorId = null)
    {
        Require(settings.AreValid(limits), GameError.InvalidSettings);
        var usesOwnQuestions = settings.QuestionMix != QuestionMix.BankOnly;
        if (usesOwnQuestions) ArgumentNullException.ThrowIfNull(creatorVisitorId);

        return new Session
        {
            PublicId = PublicId.New(),
            RoomCode = roomCode,
            Mode = settings.Mode,
            Preset = settings.Preset,
            Vibes = settings.Vibes,
            MaxBoldness = settings.MaxBoldness,
            QuestionCount = (byte)settings.QuestionCount,
            QuestionMix = settings.QuestionMix,
            QuestionOwnerVisitorId = usesOwnQuestions ? creatorVisitorId : null,
            RevealScenarioVoters = settings.RevealScenarioVoters,
            VoteSeconds = settings.UseTimer ? (byte)limits.VoteSeconds : null,
            CreatedAt = now,
            LastActivityAt = now,
        };
    }

    /// <summary>Adds a player, or brings one back who left. The first player to join is the host.</summary>
    public Player Join(string? nickname, long controllerVisitorId, GameLimits limits, DateTimeOffset now)
    {
        Require(!IsOver, GameError.SessionOver);

        var isHostDevice = Host is null || Host.ControllerVisitorId == controllerVisitorId;
        Require(Mode == PlayMode.MultiDevice || isHostDevice, GameError.NotHost);

        // The host's own phone may re-add someone it removed, as one phone often holds several players.
        Require(isHostDevice || !_players.Exists(p =>
            p.Status == PlayerStatus.Kicked && p.ControllerVisitorId == controllerVisitorId), GameError.Kicked);

        var name = Nickname.Clean(nickname) ?? throw new GameRuleException(GameError.NicknameInvalid);
        var sameName = _players.Find(p => Nickname.AreAlike(p.Nickname, name));
        Require(sameName is null || (!sameName.IsActive && sameName.ControllerVisitorId == controllerVisitorId),
            GameError.NicknameTaken);
        Require(ActivePlayers.Count() < limits.MaxPlayers && _players.Count < byte.MaxValue, GameError.RoomFull);
        Require(Status == SessionStatus.Lobby || sameName is not null || CurrentRoundNo < _rounds.Count, GameError.JoinClosed);

        LastActivityAt = now;
        if (sameName is not null)
        {
            sameName.Status = PlayerStatus.Active;
            return sameName;
        }

        var seat = (byte)(_players.Count == 0 ? 1 : _players.Max(p => p.Seat) + 1);
        var player = new Player(name, seat, controllerVisitorId, (byte)(CurrentRoundNo + 1), now);
        _players.Add(player);
        return player;
    }

    public void Leave(Player player, DateTimeOffset now)
    {
        RequireMember(player);
        if (!player.IsActive || IsOver) return;

        // Nothing refers to a lobby player yet, so forget them and free the name.
        if (Status == SessionStatus.Lobby && ActivePlayers.Count() > 1) _players.Remove(player);
        player.Status = PlayerStatus.Left;
        AfterDeparture(player, now);
    }

    public void Kick(Player by, Player player, DateTimeOffset now)
    {
        RequireHost(by);
        RequireMember(player);
        Require(!IsOver, GameError.SessionOver);
        Require(by != player, GameError.CannotKickSelf);
        if (!player.IsActive) return;

        player.Status = PlayerStatus.Kicked;
        AfterDeparture(player, now);
    }

    /// <summary>Makes the next available player host, for when the host has been gone too long.</summary>
    /// <returns>The new host, or null if nobody else is available.</returns>
    public Player? HandOverHost(Func<Player, bool> isConnected)
    {
        if (IsOver) return null;

        var next = ActivePlayers.Where(p => p.Seat != HostSeat && isConnected(p))
            .OrderBy(p => p.Seat < HostSeat).ThenBy(p => p.Seat).FirstOrDefault();
        if (next is not null) HostSeat = next.Seat;
        return next;
    }

    /// <summary>Applies from the next round. A round that is already open keeps the policy players were shown.</summary>
    public void SetRevealScenarioVoters(Player by, bool reveal, DateTimeOffset now)
    {
        RequireHost(by);
        Require(!IsOver, GameError.SessionOver);
        RevealScenarioVoters = reveal;
        LastActivityAt = now;
    }

    public void Start(Player by, IReadOnlyList<Question> deck, GameLimits limits, DateTimeOffset now)
    {
        RequireHost(by);
        Require(Status == SessionStatus.Lobby, GameError.WrongPhase);

        var count = ActivePlayers.Count();
        Require(count >= limits.MinPlayers, GameError.TooFewPlayers);
        Require(count <= limits.MaxPlayers, GameError.TooManyPlayers);
        Require(deck.Count > 0, GameError.NoQuestions);
        if (deck.Count > QuestionCount) throw new ArgumentException("The deck is larger than requested.", nameof(deck));

        _rounds.AddRange(deck.Select((question, i) => new Round(question, (byte)(i + 1))));
        Status = SessionStatus.InProgress;
        OpenRound(1, limits, now);
    }

    /// <summary>
    /// Any player can add a question. In the lobby it is kept for the deck. During the game it takes the place of a
    /// round nobody has seen yet, or goes at the end if every round left was also added by a player.
    /// Rounds already opened are never touched.
    /// </summary>
    public void AddQuestion(Question question, GameLimits limits, Random random, DateTimeOffset now)
    {
        if (question.Id == 0) throw new ArgumentException("Save the question first.", nameof(question));
        EnsureCanAddQuestion(question.Type, question.Text, limits);
        Require(!AddedQuestionIds.Contains(question.Id), GameError.QuestionAlreadyInGame);

        if (Status == SessionStatus.InProgress)
        {
            var open = _rounds.FindAll(IsReplaceable);
            if (open.Count == 0) _rounds.Add(new Round(question, (byte)(_rounds.Count + 1)));
            else (open.Find(r => r.Asks(question.Type, question.Text)) ?? open[random.Next(open.Count)]).SetQuestion(question);
        }

        AddedQuestionIds = [.. AddedQuestionIds, question.Id];
        LastActivityAt = now;
    }

    /// <summary>Checks everything that can be known before the question is saved.</summary>
    public void EnsureCanAddQuestion(QuestionType type, string text, GameLimits limits)
    {
        Require(!IsOver, GameError.SessionOver);
        if (Status == SessionStatus.Lobby)
        {
            Require(AddedQuestionIds.Count < QuestionCount, GameError.DeckFull);
            return;
        }

        // A match still waiting in the deck is not refused, because that would give away what is coming.
        Require(!_rounds.Exists(r => r.Asks(type, text) && !IsReplaceable(r)), GameError.QuestionAlreadyInGame);
        Require(_rounds.Count < limits.MaxQuestions || _rounds.Exists(IsReplaceable), GameError.DeckFull);
    }

    /// <summary>Records a vote. Votes are final.</summary>
    public void SubmitVote(Player voter, Choice choice, DateTimeOffset now)
    {
        RequireMember(voter);
        var round = RequireRound(RoundStatus.Voting);
        Require(!round.IsOutOfTime(now), GameError.VotingClosed);
        Require(IsInRound(voter, round), GameError.NotInRound);
        Require(!round.HasVoted(voter), GameError.AlreadyVoted);
        Require(IsValidChoice(choice, round), GameError.InvalidChoice);

        round.AddVote(new Vote(voter, choice, now));
        LastActivityAt = now;
    }

    /// <summary>
    /// Who still has to vote. In Pass &amp; Play, hand the phone to the first one.
    /// The subject of مين يعرف التاني أكتر؟ goes first because the others are guessing their answer.
    /// </summary>
    public IReadOnlyList<Player> GetPendingVoters() =>
        CurrentRound is { Status: RoundStatus.Voting } round
            ? [.. PlayersInRound(round).Where(p => !round.HasVoted(p)).OrderBy(p => p != round.Subject).ThenBy(p => p.Seat)]
            : [];

    public IReadOnlyList<Player> GetPlayersInCurrentRound() => CurrentRound is { } round ? [.. PlayersInRound(round)] : [];

    /// <summary>Reveals if time is up or every connected player has voted. Safe to call at any moment.</summary>
    public bool TryAutoReveal(Func<Player, bool> isConnected, DateTimeOffset now)
    {
        if (IsOver || CurrentRound is not { Status: RoundStatus.Voting } round) return false;

        // With no votes and nobody connected, wait for people to come back instead of skipping the round.
        var isComplete = round.VoteCount > 0 && !GetPendingVoters().Any(isConnected);
        if (!isComplete && !round.IsOutOfTime(now)) return false;

        round.Reveal(now);
        LastActivityAt = now;
        return true;
    }

    /// <summary>The host closes voting without waiting for everyone.</summary>
    public void Reveal(Player by, DateTimeOffset now)
    {
        RequireHost(by);
        RequireRound(RoundStatus.Voting).Reveal(now);
        LastActivityAt = now;
    }

    /// <summary>Opens the next round, or finishes the session after the last one.</summary>
    public void NextRound(Player by, GameLimits limits, DateTimeOffset now)
    {
        RequireHost(by);
        RequireRound(RoundStatus.Revealed);

        if (CurrentRoundNo == _rounds.Count) End(now);
        else OpenRound((byte)(CurrentRoundNo + 1), limits, now);
    }

    public void EndByHost(Player by, DateTimeOffset now)
    {
        RequireHost(by);
        Require(!IsOver, GameError.SessionOver);
        End(now);
    }

    /// <summary>Closes a session nobody is using. Called by the cleanup job.</summary>
    public void Abandon(DateTimeOffset now)
    {
        Require(!IsOver, GameError.SessionOver);
        Status = SessionStatus.Abandoned;
        EndedAt = now;
    }

    public Scoreboard GetScoreboard(GameLimits limits) => Scoreboard.From(this, limits);

    private bool IsReplaceable(Round round) =>
        round.Status == RoundStatus.Pending && !(round.QuestionId is { } id && AddedQuestionIds.Contains(id));

    private void OpenRound(byte roundNo, GameLimits limits, DateTimeOffset now)
    {
        CurrentRoundNo = roundNo;
        var round = CurrentRound!;
        var inRound = PlayersInRound(round).ToList();
        var subject = round.Type == QuestionType.WhoKnowsBest
            ? inRound.OrderBy(p => _rounds.Count(r => r.Subject == p)).ThenBy(p => p.Seat).First()
            : null;
        var visibility = VoteVisibilityPolicy.Decide(
            round.Type, RevealScenarioVoters, inRound.Count, limits.MinVotersForAnonymity);

        round.Open(subject, visibility, now, VoteSeconds);
        LastActivityAt = now;
    }

    private void AfterDeparture(Player player, DateTimeOffset now)
    {
        LastActivityAt = now;
        var remaining = ActivePlayers.Count();
        if (remaining == 0 || (Status == SessionStatus.InProgress && remaining < MinPlayersToContinue)) End(now);
        else if (player.Seat == HostSeat) HandOverHost(_ => true);
    }

    private void End(DateTimeOffset now)
    {
        Status = Status == SessionStatus.Lobby ? SessionStatus.Abandoned : SessionStatus.Finished;
        EndedAt = LastActivityAt = now;
    }

    private static bool IsInRound(Player player, Round round) => player.IsActive && player.FirstRoundNo <= round.RoundNo;

    private IEnumerable<Player> PlayersInRound(Round round) => ActivePlayers.Where(p => IsInRound(p, round));

    private bool IsValidChoice(Choice choice, Round round) => round.Type switch
    {
        QuestionType.WhoAmongYou => choice.Target is { } target && _players.Contains(target) && IsInRound(target, round),
        QuestionType.YesNo => choice.OptionIndex < 2,
        _ => choice.OptionIndex < round.Options.Count,
    };

    private Round RequireRound(RoundStatus status)
    {
        Require(!IsOver, GameError.SessionOver);
        return CurrentRound is { } round && round.Status == status
            ? round
            : throw new GameRuleException(GameError.WrongPhase);
    }

    private void RequireHost(Player by)
    {
        RequireMember(by);
        Require(by.IsActive && by.Seat == HostSeat, GameError.NotHost);
    }

    private void RequireMember(Player player)
    {
        if (!_players.Contains(player)) throw new ArgumentException("The player belongs to another session.", nameof(player));
    }

    private static void Require(bool condition, GameError error)
    {
        if (!condition) throw new GameRuleException(error);
    }
}

public sealed class SessionSummary
{
    public long SessionId { get; init; }
    public required string ResultsJson { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
