using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Domain.Sessions;

/// <param name="Voters">Who picked this. Empty unless the round shows names.</param>
public sealed record ChoiceTally(Player? Target, byte? OptionIndex, int Count, IReadOnlyList<Player> Voters);

/// <summary>Everything players may see about a revealed round, and nothing more.</summary>
/// <param name="IsWithheld">
/// The round promised anonymity but closed with too few votes to keep it, so the counts stay hidden.
/// Without this, a host could reveal after one vote and learn exactly what that player chose.
/// </param>
/// <param name="CorrectOption">The subject's own answer in مين يعرف التاني أكتر؟, if they gave one.</param>
public sealed record RoundResult(
    VoteVisibility Visibility,
    bool IsWithheld,
    IReadOnlyList<ChoiceTally> Tallies,
    byte? CorrectOption,
    IReadOnlyList<Player> CorrectGuessers)
{
    internal static RoundResult From(Round round, GameLimits limits)
    {
        if (round.VoteVisibility == VoteVisibility.Anonymous && round.VoteCount < limits.MinVotersForAnonymity)
            return new RoundResult(round.VoteVisibility, IsWithheld: true, [], null, []);

        var tallies = round.Votes
            .GroupBy(v => (v.Target, v.OptionIndex))
            .Select(g => new ChoiceTally(g.Key.Target, g.Key.OptionIndex, g.Count(),
                round.VoteVisibility == VoteVisibility.Named ? [.. g.Select(v => v.Voter).OrderBy(p => p.Seat)] : []))
            .OrderByDescending(t => t.Count).ThenBy(t => t.OptionIndex).ThenBy(t => t.Target?.Seat)
            .ToList();

        var answer = round.Type == QuestionType.WhoKnowsBest
            ? round.Votes.FirstOrDefault(v => v.Voter == round.Subject)?.OptionIndex
            : null;
        var correct = round.Votes
            .Where(v => answer is not null && v.OptionIndex == answer && v.Voter != round.Subject)
            .Select(v => v.Voter).OrderBy(p => p.Seat).ToList();

        return new RoundResult(round.VoteVisibility, IsWithheld: false, tallies, answer, correct);
    }
}
