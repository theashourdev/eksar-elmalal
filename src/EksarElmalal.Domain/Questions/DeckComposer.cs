namespace EksarElmalal.Domain.Questions;

/// <param name="LastSeenAt">When someone in the room was last asked this. Null if never.</param>
public sealed record DeckCandidate(
    Question Question, DateTimeOffset? LastSeenAt = null, DeckPriority Priority = DeckPriority.Normal);

public enum DeckPriority
{
    Normal,

    /// <summary>From the host's own questions. They get up to half the deck before anything else is picked.</summary>
    Preferred,

    /// <summary>Added for this very session, so it always gets in, whatever its vibes and boldness.</summary>
    Required,
}

/// <summary>
/// Picks and orders the questions for a session, from any mix of sources. It avoids repeats, balances the types,
/// starts light and gets bolder, and spreads كسر رتم cards between the voting rounds.
/// </summary>
public static class DeckComposer
{
    /// <returns>At most <paramref name="count"/> questions. Fewer if not enough match.</returns>
    public static IReadOnlyList<Question> Compose(
        IEnumerable<DeckCandidate> pool, Vibes vibes, Boldness maxBoldness, int count, int icebreakerEvery, Random random)
    {
        var candidates = pool
            .Where(c => IsRequired(c) || c.Question.Suits(vibes, maxBoldness))
            .GroupBy(c => Convert.ToHexString(c.Question.ContentHash))
            .Select(MergeDuplicates)
            .ToList();
        candidates = Promote(candidates, count, random);

        var cards = candidates.Where(c => c.Question.Type == QuestionType.Icebreaker).ToList();
        var votes = candidates.Where(c => c.Question.Type != QuestionType.Icebreaker).ToList();

        // The usual share of cards, bent as needed so that every required question gets in.
        var share = icebreakerEvery == 0 ? 0 : count / icebreakerEvery;
        var requiredCards = Math.Min(cards.Count(IsRequired), count);
        var roomForCards = Math.Max(count - votes.Count(IsRequired), requiredCards);

        var icebreakers = Pick(cards, Math.Clamp(share, requiredCards, roomForCards), random);
        var voting = Pick(votes, count - icebreakers.Count, random);

        return Interleave(OrderVoting(voting, random), icebreakers);
    }

    // The same question can come from two sources. Remember that it was seen under either of them.
    private static DeckCandidate MergeDuplicates(IEnumerable<DeckCandidate> copies)
    {
        var all = copies.ToList();
        return all.MaxBy(c => c.Priority)! with { LastSeenAt = all.Max(c => c.LastSeenAt) };
    }

    /// <summary>Makes enough preferred questions required to fill half of what is still open, starting with unseen ones.</summary>
    private static List<DeckCandidate> Promote(List<DeckCandidate> candidates, int count, Random random)
    {
        var open = Math.Max(0, count - candidates.Count(IsRequired));
        var preferred = candidates.Where(c => c.Priority == DeckPriority.Preferred).ToArray();
        random.Shuffle(preferred);
        var promoted = preferred.OrderBy(c => c.LastSeenAt ?? DateTimeOffset.MinValue).Take((open + 1) / 2).ToHashSet();
        return [.. candidates.Select(c => promoted.Contains(c) ? c with { Priority = DeckPriority.Required } : c)];
    }

    private static bool IsRequired(DeckCandidate candidate) => candidate.Priority == DeckPriority.Required;

    /// <summary>Required first, then never seen, then the ones seen longest ago.</summary>
    private static List<Question> Pick(List<DeckCandidate> candidates, int count, Random random)
    {
        var shuffled = candidates.ToArray();
        random.Shuffle(shuffled);

        var picked = new List<Question>();
        TakeBalanced(shuffled.Where(IsRequired));
        TakeBalanced(shuffled.Where(c => !IsRequired(c) && c.LastSeenAt is null));
        picked.AddRange(shuffled.Where(c => !IsRequired(c) && c.LastSeenAt is not null)
            .OrderBy(c => c.LastSeenAt).Take(count - picked.Count).Select(c => c.Question));
        return picked;

        void TakeBalanced(IEnumerable<DeckCandidate> group)
        {
            var byType = group.GroupBy(c => c.Question.Type)
                .Select(g => (Type: g.Key, Queue: new Queue<Question>(g.Select(c => c.Question)))).ToList();
            while (picked.Count < count && byType.Any(t => t.Queue.Count > 0))
            {
                var next = byType.Where(t => t.Queue.Count > 0).MinBy(t => picked.Count(q => q.Type == t.Type));
                picked.Add(next.Queue.Dequeue());
            }
        }
    }

    /// <summary>Rising boldness, without the same type twice in a row whenever that is possible.</summary>
    private static List<Question> OrderVoting(List<Question> questions, Random random)
    {
        var shuffled = questions.ToArray();
        random.Shuffle(shuffled);
        var remaining = shuffled.OrderBy(q => q.Boldness).ToList();

        var ordered = new List<Question>(remaining.Count);
        while (remaining.Count > 0)
        {
            var previous = ordered.LastOrDefault()?.Type;

            // Once one type fills more than half of what is left, it has to go now or it will bunch up at the end.
            var crowded = remaining.GroupBy(q => q.Type).FirstOrDefault(g => g.Count() * 2 > remaining.Count)?.Key;
            var next = remaining.Find(q => q.Type == crowded && q.Type != previous)
                ?? remaining.Find(q => q.Type != previous)
                ?? remaining[0];
            remaining.Remove(next);
            ordered.Add(next);
        }

        return ordered;
    }

    private static List<Question> Interleave(List<Question> voting, List<Question> icebreakers)
    {
        var deck = new List<Question>(voting);

        // From the back, so earlier positions stay correct.
        for (var i = icebreakers.Count; i >= 1; i--)
            deck.Insert(voting.Count * i / (icebreakers.Count + 1), icebreakers[i - 1]);
        return deck;
    }
}
