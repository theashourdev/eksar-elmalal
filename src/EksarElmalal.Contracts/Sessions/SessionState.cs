namespace EksarElmalal.Contracts.Sessions;

/// <summary>Everything a client needs to draw the current screen. Every command returns a fresh one.</summary>
/// <param name="Phase">lobby, playing, finished or abandoned.</param>
/// <param name="ResultsId">Public id for the results page, once the session has finished.</param>
public sealed record SessionState(
    string RoomCode,
    string Phase,
    int MinPlayers,
    int MaxPlayers,
    IReadOnlyList<PlayerState> Players,
    int RoundCount,
    RoundState? Round,
    string? ResultsId);

/// <summary>Includes players who left, because earlier results still mention them.</summary>
public sealed record PlayerState(string Id, string Name, bool IsHost, bool IsActive);

/// <param name="Type">whoAmongYou, whoKnowsBest, scenario, yesNo or icebreaker.</param>
/// <param name="IsRevealed">False while voting is open.</param>
/// <param name="Visibility">none, anonymous, anonymousSmallGroup or named. Show it before people vote.</param>
/// <param name="CandidateIds">Players who can be picked in whoAmongYou.</param>
/// <param name="PendingVoterIds">Who still has to vote, in the order to pass the phone.</param>
/// <param name="Result">Null until the round is revealed.</param>
public sealed record RoundState(
    int No,
    string Type,
    string Text,
    IReadOnlyList<string> Options,
    string? SubjectId,
    bool IsRevealed,
    string Visibility,
    IReadOnlyList<string> CandidateIds,
    IReadOnlyList<string> PendingVoterIds,
    int VoteCount,
    RoundResultState? Result);

/// <param name="IsWithheld">Too few people voted to keep the promise of anonymity, so there are no counts.</param>
public sealed record RoundResultState(
    bool IsWithheld,
    IReadOnlyList<TallyState> Tallies,
    int? CorrectOption,
    IReadOnlyList<string> CorrectGuesserIds);

public sealed record TallyState(string? TargetId, int? Option, int Count, IReadOnlyList<string> VoterIds);

public sealed record ApiError(string Code, string Message);

public sealed record AddPlayerRequest(string? Nickname);

/// <summary>Names the round the player was looking at, so a late or repeated tap cannot affect the next one.</summary>
public sealed record RoundRequest(int RoundNo);

public sealed record VoteRequest(int RoundNo, string PlayerId, string? TargetId, int? Option);
