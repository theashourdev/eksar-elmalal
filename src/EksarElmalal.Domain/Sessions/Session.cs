using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Domain.Sessions;

// Persistence shape only. Step 2 adds the state machine that guards every change.

public sealed class Session
{
    public long Id { get; init; }
    public PublicId PublicId { get; init; } = PublicId.New();

    /// <summary>Short code players type to join. Reusable once the session ends.</summary>
    public required string RoomCode { get; init; }

    public PlayMode Mode { get; init; }
    public SessionPreset Preset { get; init; }
    public Vibes Vibes { get; init; }
    public Boldness MaxBoldness { get; init; }
    public byte QuestionCount { get; init; }

    /// <summary>Host option for مواقف واختيارات: show who picked what. Off unless the host turns it on.</summary>
    public bool RevealScenarioVoters { get; set; }

    public SessionStatus Status { get; set; } = SessionStatus.Lobby;
    public byte HostSeat { get; set; } = 1;
    public byte CurrentRoundNo { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset LastActivityAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public byte[] RowVersion { get; init; } = [];

    public List<Player> Players { get; } = [];
    public List<Round> Rounds { get; } = [];
}

public sealed class Player
{
    public long Id { get; init; }
    public PublicId PublicId { get; init; } = PublicId.New();
    public long SessionId { get; init; }

    /// <summary>The device acting for this player. One device controls several players in Pass &amp; Play.</summary>
    public long ControllerVisitorId { get; set; }

    public byte Seat { get; init; }
    public required string Nickname { get; init; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset JoinedAt { get; init; }
}

public sealed class Round
{
    public long Id { get; init; }
    public long SessionId { get; init; }
    public byte RoundNo { get; set; }
    public RoundStatus Status { get; set; } = RoundStatus.Pending;

    /// <summary>For history only. The round plays from its own copy below, so edits never touch past rounds.</summary>
    public long? QuestionId { get; init; }

    public QuestionType Type { get; init; }
    public required string Text { get; init; }
    public List<string> Options { get; init; } = [];

    /// <summary>The player being guessed about in مين يعرف التاني أكتر؟</summary>
    public long? SubjectPlayerId { get; init; }

    public VoteVisibility VoteVisibility { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? RevealedAt { get; set; }

    public List<Vote> Votes { get; } = [];
}

/// <summary>Exactly one of <see cref="TargetPlayerId"/> and <see cref="OptionIndex"/> is set.</summary>
public sealed class Vote
{
    public long Id { get; init; }
    public long RoundId { get; init; }
    public long VoterPlayerId { get; init; }
    public long? TargetPlayerId { get; init; }

    /// <summary>Position in the round's options. For أه ولا لأ: 0 is أه and 1 is لأ.</summary>
    public byte? OptionIndex { get; init; }

    public DateTimeOffset CastAt { get; init; }
}

public sealed class SessionSummary
{
    public long SessionId { get; init; }
    public required string ResultsJson { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
