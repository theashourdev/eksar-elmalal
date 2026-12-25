using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Domain.Sessions;

public enum Title
{
    /// <summary>نجم السهرة. Most votes received in مين فيكم؟</summary>
    StarOfTheNight = 1,

    /// <summary>تحت الرادار. Fewest votes received in مين فيكم؟</summary>
    UnderTheRadar = 2,

    /// <summary>فاهم الكل. Most correct guesses.</summary>
    KnowsEveryone = 3,

    /// <summary>كتاب مفتوح. The easiest player to guess.</summary>
    OpenBook = 4,

    /// <summary>صندوق أسرار. The hardest player to guess.</summary>
    ClosedBook = 5,
}

public sealed record PlayerScore(Player Player, int Points);

public sealed record TitleAward(Title Title, IReadOnlyList<Player> Winners);

/// <summary>
/// Points and titles, worked out only from what players already saw at reveal. Points come from correct guesses
/// alone: rewarding any other choice would give away an anonymous vote.
/// </summary>
public sealed record Scoreboard(IReadOnlyList<PlayerScore> Scores, IReadOnlyList<TitleAward> Titles)
{
    internal static Scoreboard From(Session session, GameLimits limits)
    {
        var players = session.Players.Where(p => p.Status != PlayerStatus.Kicked).OrderBy(p => p.Seat).ToList();
        var revealed = session.Rounds.Where(r => r.Status == RoundStatus.Revealed)
            .Select(r => (Round: r, Result: r.GetResult(limits)))
            .Where(r => !r.Result.IsWithheld).ToList();

        var scores = players
            .Select(p => new PlayerScore(p, revealed.Count(r => r.Result.CorrectGuessers.Contains(p))))
            .OrderByDescending(s => s.Points).ToList();

        var received = players.ToDictionary(p => p, p => (double)revealed
            .Where(r => r.Round.Type == QuestionType.WhoAmongYou)
            .Sum(r => r.Result.Tallies.Where(t => t.Target == p).Sum(t => t.Count)));

        // Late joiners had fewer chances to be picked, so "fewest votes" would be unfair to them.
        var receivedAllGame = received.Where(r => r.Key.IsActive && r.Key.FirstRoundNo == 1).ToDictionary();

        var guessedRate = revealed
            .Where(r => r.Result.CorrectOption is not null && r.Round.VoteCount > 1)
            .GroupBy(r => r.Round.Subject!)
            .Where(g => players.Contains(g.Key))
            .ToDictionary(g => g.Key, g =>
                (double)g.Sum(r => r.Result.CorrectGuessers.Count) / g.Sum(r => r.Round.VoteCount - 1));

        TitleAward?[] titles =
        [
            Award(Title.StarOfTheNight, received, highest: true),
            Award(Title.UnderTheRadar, receivedAllGame, highest: false),
            Award(Title.KnowsEveryone, scores.ToDictionary(s => s.Player, s => (double)s.Points), highest: true),
            Award(Title.OpenBook, guessedRate, highest: true),
            Award(Title.ClosedBook, guessedRate, highest: false),
        ];
        return new Scoreboard(scores, [.. titles.OfType<TitleAward>()]);
    }

    /// <summary>Ties share the title. If everyone ties, it means nothing and nobody gets it.</summary>
    private static TitleAward? Award(Title title, Dictionary<Player, double> values, bool highest)
    {
        if (values.Values.Distinct().Count() < 2) return null;

        var best = highest ? values.Values.Max() : values.Values.Min();
        return new TitleAward(title, [.. values.Where(v => v.Value == best).Select(v => v.Key).OrderBy(p => p.Seat)]);
    }
}
