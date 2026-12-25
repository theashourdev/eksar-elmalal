namespace EksarElmalal.Domain.Sessions;

/// <summary>Operating limits, read from the <c>Game</c> section of the configuration.</summary>
public sealed record GameLimits
{
    public const string Section = "Game";

    public int MinPlayers { get; init; } = 2;
    public int MaxPlayers { get; init; } = 10;
    public int MinQuestions { get; init; } = 5;
    public int MaxQuestions { get; init; } = 30;

    /// <summary>One كسر رتم card for every this many rounds. 0 turns them off.</summary>
    public int IcebreakerEvery { get; init; } = 5;

    public int MinVotersForAnonymity { get; init; } = 4;
    public int VoteSeconds { get; init; } = 30;
    public int RoomCodeLength { get; init; } = 6;

    /// <summary>How many questions one visitor can keep, however they were added.</summary>
    public int MaxOwnQuestions { get; init; } = 500;

    /// <summary>How long a dropped connection still counts as connected, so a brief loss changes nothing.</summary>
    public int DisconnectGraceSeconds { get; init; } = 8;

    /// <summary>How long the host can be gone before the next player takes over.</summary>
    public int HostHandoverSeconds { get; init; } = 60;

    public bool AreValid() =>
        MinPlayers >= Session.MinPlayersToContinue && MaxPlayers >= MinPlayers && MaxPlayers <= 50
        && MinQuestions >= 1 && MaxQuestions >= MinQuestions && MaxQuestions <= 100
        && IcebreakerEvery is 0 or >= 2
        && MinVotersForAnonymity >= 3
        && VoteSeconds is >= 5 and <= 250
        && RoomCodeLength is >= RoomCode.MinLength and <= RoomCode.MaxLength
        && MaxOwnQuestions is >= 1 and <= 5000
        && DisconnectGraceSeconds >= 1 && HostHandoverSeconds >= DisconnectGraceSeconds;
}
