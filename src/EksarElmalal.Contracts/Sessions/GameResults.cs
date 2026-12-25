namespace EksarElmalal.Contracts.Sessions;

/// <summary>The final card. Saved when a game ends, so it outlives the votes it was worked out from.</summary>
public sealed record GameResults(IReadOnlyList<TitleResult> Titles, IReadOnlyList<ScoreResult> Scores);

/// <param name="Title">starOfTheNight, underTheRadar, knowsEveryone, openBook or closedBook.</param>
/// <param name="Winners">Nicknames. Several when players tie.</param>
public sealed record TitleResult(string Title, IReadOnlyList<string> Winners);

public sealed record ScoreResult(string Name, int Points);
