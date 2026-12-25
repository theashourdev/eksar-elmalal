namespace EksarElmalal.Contracts.Sessions;

/// <summary>Every command returns this. Pushes carry only the state, because it is the same for the whole room.</summary>
/// <param name="MyPlayerIds">The players this device acts for. Several when people share a phone.</param>
public sealed record RoomView(SessionState State, IReadOnlyList<string> MyPlayerIds);

/// <summary>Everything a client needs to draw the current screen.</summary>
/// <param name="Version">Always increasing. Ignore a state with a lower version than the one you have.</param>
/// <param name="Mode">passAndPlay or multiDevice.</param>
/// <param name="Phase">lobby, playing, finished or abandoned.</param>
/// <param name="AddedQuestionCount">How many questions players added in this room. Their text stays a surprise.</param>
/// <param name="ResultsId">Public id for the results page, once the session has finished.</param>
public sealed record SessionState(
    long Version,
    string RoomCode,
    string Mode,
    string Phase,
    int MinPlayers,
    int MaxPlayers,
    bool RevealScenarioVoters,
    IReadOnlyList<PlayerState> Players,
    int RoundCount,
    int AddedQuestionCount,
    RoundState? Round,
    string? ResultsId);

/// <summary>Includes players who left, because earlier results still mention them.</summary>
public sealed record PlayerState(string Id, string Name, bool IsHost, bool IsActive, bool IsConnected);

/// <param name="Type">whoAmongYou, whoKnowsBest, scenario, yesNo or icebreaker.</param>
/// <param name="IsRevealed">False while voting is open.</param>
/// <param name="Visibility">none, anonymous, anonymousSmallGroup or named. Show it before people vote.</param>
/// <param name="CandidateIds">Players who can be picked in whoAmongYou.</param>
/// <param name="PendingVoterIds">Who still has to vote, in the order to pass the phone.</param>
/// <param name="MillisecondsLeft">Time left to vote when this was sent. Null without a timer.</param>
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
    int? MillisecondsLeft,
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

/// <param name="Text">In whoKnowsBest, {الاسم} or {player} stands for the player being guessed about.</param>
/// <param name="Options">Two to four choices, only for scenario and whoKnowsBest.</param>
public sealed record AddQuestionRequest(string? Type, string? Text, IReadOnlyList<string?>? Options = null);

public sealed record SettingsRequest(bool RevealScenarioVoters);

/// <summary>Names the round the player was looking at, so a late or repeated tap cannot affect the next one.</summary>
public sealed record RoundRequest(int RoundNo);

public sealed record VoteRequest(int RoundNo, string PlayerId, string? TargetId, int? Option);
