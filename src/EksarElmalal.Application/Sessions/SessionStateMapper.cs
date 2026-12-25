using System.Text.Json;
using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Domain.Sessions;

namespace EksarElmalal.Application.Sessions;

internal static class SessionStateMapper
{
    public static SessionState ToState(this Session session, GameLimits limits) => new(
        session.RoomCode,
        session.Status switch
        {
            SessionStatus.Lobby => "lobby",
            SessionStatus.InProgress => "playing",
            SessionStatus.Finished => "finished",
            _ => "abandoned",
        },
        limits.MinPlayers,
        limits.MaxPlayers,
        [.. session.Players.OrderBy(p => p.Seat).Select(p =>
            new PlayerState(p.PublicId.Value, p.Nickname, p.Seat == session.HostSeat, p.IsActive))],
        session.Rounds.Count,
        session.Status == SessionStatus.InProgress ? ToState(session, session.CurrentRound!, limits) : null,
        session.Status == SessionStatus.Finished ? session.PublicId.Value : null);

    private static RoundState ToState(Session session, Round round, GameLimits limits) => new(
        round.RoundNo,
        Name(round.Type),
        round.DisplayText,
        round.Options,
        round.Subject?.PublicId.Value,
        round.Status == RoundStatus.Revealed,
        Name(round.VoteVisibility),
        Ids(session.GetPlayersInCurrentRound()),
        Ids(session.GetPendingVoters()),
        round.VoteCount,
        round.Status == RoundStatus.Revealed ? ToState(round.GetResult(limits)) : null);

    private static RoundResultState ToState(RoundResult result) => new(
        result.IsWithheld,
        [.. result.Tallies.Select(t => new TallyState(t.Target?.PublicId.Value, t.OptionIndex, t.Count, Ids(t.Voters)))],
        result.CorrectOption,
        Ids(result.CorrectGuessers));

    private static IReadOnlyList<string> Ids(IEnumerable<Player> players) => [.. players.Select(p => p.PublicId.Value)];

    private static string Name<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
