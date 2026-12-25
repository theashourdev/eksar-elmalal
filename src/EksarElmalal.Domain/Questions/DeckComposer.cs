namespace EksarElmalal.Domain.Questions;

/// <param name="LastSeenAt">When someone in the room was last asked this. Null if never.</param>
/// <param name="IsPinned">Added for this session, so it takes priority over everything else.</param>
public sealed record DeckCandidate(Question Question, DateTimeOffset? LastSeenAt = null, bool IsPinned = false);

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
            .Where(c => c.Question.IsActive && (c.Question.Vibes & vibes) != 0 && c.Question.Boldness <= maxBoldness)
            .GroupBy(c => Convert.ToHexString(c.Question.ContentHash))
            .Select(MergeDuplicates)
            .ToList();

        var cards = candidates.Where(c => c.Question.Type == QuestionType.Icebreaker).ToList();
        var votes = candidates.Where(c => c.Question.Type != QuestionType.Icebreaker).ToList();

        // The usual share of cards, bent as needed so that every pinned question gets in.
        var share = icebreakerEvery == 0 ? 0 : count / icebreakerEvery;
        var pinnedCards = Math.Min(cards.Count(c => c.IsPinned), count);
        var roomForCards = Math.Max(count - votes.Count(c => c.IsPinned), pinnedCards);

        var icebreakers = Pick(cards, Math.Clamp(share, pinnedCards, roomForCards), random);
        var voting = Pick(votes, count - icebreakers.Count, random);

        return Interleave(OrderVoting(voting, random), icebreakers);
    }

    // The same question can come from two sources. Remember that it was seen under either of them.
    private static DeckCandidate MergeDuplicates(IEnumerable<DeckCandidate> copies)
    {
        var all = copies.ToList();
        return all.MaxBy(c => c.IsPinned)! with { LastSeenAt = all.Max(c => c.LastSeenAt) };
    }

    /// <summary>Pinned first, then never seen, then the ones seen longest ago.</summary>
    private static List<Question> Pick(List<DeckCandidate> candidates, int count, Random random)
    {
        var shuffled = candidates.ToArray();
        random.Shuffle(shuffled);

        var picked = new List<Question>();
        TakeBalanced(shuffled.Where(c => c.IsPinned));
        TakeBalanced(shuffled.Where(c => !c.IsPinned && c.LastSeenAt is null));
        picked.AddRange(shuffled.Where(c => !c.IsPinned && c.LastSeenAt is not null)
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
