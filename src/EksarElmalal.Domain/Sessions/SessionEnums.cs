namespace EksarElmalal.Domain.Sessions;

// Stored as numbers: never renumber existing members.

public enum PlayMode : byte { PassAndPlay = 1, MultiDevice = 2 }

/// <summary>صحاب، عيلة، مخطوبين، مكس، مخصص.</summary>
public enum SessionPreset : byte { Friends = 1, Family = 2, Engaged = 3, Mix = 4, Custom = 5 }

/// <summary>Where the deck comes from. Questions added inside the room are always included.</summary>
public enum QuestionMix : byte { BankOnly = 1, Both = 2, MineOnly = 3 }

public enum SessionStatus : byte { Lobby = 1, InProgress = 2, Finished = 3, Abandoned = 4 }

/// <summary>Someone who leaves can come back. Someone the host removed cannot.</summary>
public enum PlayerStatus : byte { Active = 1, Left = 2, Kicked = 3 }

public enum RoundStatus : byte { Pending = 1, Voting = 2, Revealed = 3 }

public enum VoteVisibility : byte
{
    /// <summary>The round has no vote.</summary>
    None = 0,

    /// <summary>Counts only.</summary>
    Anonymous = 1,

    /// <summary>Counts only, but so few voters that choices can be worked out. Players are warned before voting.</summary>
    AnonymousSmallGroup = 2,

    /// <summary>Voter names are shown at reveal.</summary>
    Named = 3,
}
