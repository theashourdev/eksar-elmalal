using EksarElmalal.Domain.Questions;
using static EksarElmalal.Domain.Tests.TestGame;

namespace EksarElmalal.Domain.Tests;

public class DeckComposerTests
{
    private static readonly QuestionType[] VotingTypes =
        [QuestionType.WhoAmongYou, QuestionType.WhoKnowsBest, QuestionType.Scenario, QuestionType.YesNo];

    private static List<DeckCandidate> Pool(int perType, Func<int, Boldness>? boldness = null) =>
    [
        .. Enum.GetValues<QuestionType>().SelectMany(type => Enumerable.Range(0, perType)
            .Select(i => new DeckCandidate(Question(type, boldness?.Invoke(i) ?? Boldness.Light)))),
    ];

    private static IReadOnlyList<Question> Compose(
        IEnumerable<DeckCandidate> pool, int count = 10, int seed = 1, Boldness max = Boldness.VeryBold,
        Vibes vibes = Vibes.Friends, int icebreakerEvery = 5) =>
        DeckComposer.Compose(pool, vibes, max, count, icebreakerEvery, new Random(seed));

    [Fact]
    public void Decks_are_paced_balanced_and_free_of_repeats()
    {
        var pool = Pool(12, i => (Boldness)(i % 3 + 1));
        for (var seed = 0; seed < 300; seed++)
        {
            var count = 5 + seed % 26;
            var deck = Compose(pool, count, seed);

            Assert.Equal(count, deck.Count);
            Assert.Equal(count, deck.Distinct().Count());
            Assert.Equal(count / 5, deck.Count(q => q.Type == QuestionType.Icebreaker));
            Assert.NotEqual(QuestionType.Icebreaker, deck[0].Type);
            Assert.NotEqual(QuestionType.Icebreaker, deck[^1].Type);

            var voting = deck.Where(q => q.Type != QuestionType.Icebreaker).ToList();
            Assert.All(voting.Zip(voting.Skip(1)), pair => Assert.NotEqual(pair.First.Type, pair.Second.Type));
            var perType = VotingTypes.Select(t => voting.Count(q => q.Type == t)).ToList();
            Assert.True(perType.Max() - perType.Min() <= 1);
        }
    }

    [Fact]
    public void Boldness_rises_through_the_game()
    {
        var pool = Pool(12, i => (Boldness)(i % 3 + 1));
        double early = 0, late = 0;
        for (var seed = 0; seed < 100; seed++)
        {
            var voting = Compose(pool, 20, seed).Where(q => q.Type != QuestionType.Icebreaker).ToList();
            early += voting.Take(8).Average(q => (int)q.Boldness);
            late += voting.Skip(8).Average(q => (int)q.Boldness);
        }

        Assert.True(late > early * 1.3, $"early {early}, late {late}");
    }

    [Fact]
    public void Vibe_boldness_and_retired_questions_are_filtered()
    {
        var retired = Question(QuestionType.YesNo);
        retired.Retire();
        var fits = Question(QuestionType.YesNo, Boldness.Bold, Vibes.All);
        DeckCandidate[] pool =
        [
            new(retired), new(fits), new(Question(QuestionType.YesNo, Boldness.VeryBold)),
            new(Question(QuestionType.YesNo, vibes: Vibes.Engaged)),
        ];
        Assert.Equal([fits], Compose(pool, max: Boldness.Bold));
    }

    [Fact]
    public void Unseen_questions_come_before_seen_ones_and_the_oldest_repeat_first()
    {
        var now = DateTimeOffset.UnixEpoch;
        var unseen = Enumerable.Range(0, 3).Select(_ => new DeckCandidate(Question(QuestionType.YesNo))).ToList();
        var seen = Enumerable.Range(0, 5)
            .Select(i => new DeckCandidate(Question(QuestionType.Scenario), now.AddDays(i))).ToList();

        var deck = Compose([.. seen, .. unseen], count: 5, icebreakerEvery: 0);
        Assert.Equal(
            unseen.Concat(seen.Take(2)).Select(c => c.Question.PublicId.Value).Order(),
            deck.Select(q => q.PublicId.Value).Order());
    }

    [Fact]
    public void Questions_added_in_the_room_always_get_in()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            DeckCandidate[] pinned =
            [
                .. Enumerable.Range(0, 3).Select(_ => new DeckCandidate(Question(QuestionType.Icebreaker), DateTimeOffset.UnixEpoch, DeckPriority.Required)),
                .. Enumerable.Range(0, 2).Select(_ => new DeckCandidate(Question(QuestionType.YesNo, Boldness.VeryBold, Vibes.Engaged), null, DeckPriority.Required)),
            ];
            var deck = Compose([.. Pool(10), .. Preferred(10), .. pinned], count: 5, seed, max: Boldness.Light);
            Assert.Equal(5, deck.Count);
            Assert.All(pinned, c => Assert.Contains(c.Question, deck));
        }
    }

    [Fact]
    public void The_same_question_from_two_sources_appears_once()
    {
        var bank = Question(QuestionType.YesNo, text: "عمرك نمت في المواصلات؟");
        var custom = Question(QuestionType.YesNo, text: "عمرك نِمت فى المواصلات");
        Assert.Equal([custom], Compose([new(bank), new(custom, Priority: DeckPriority.Required)]));
    }

    [Fact]
    public void The_hosts_own_questions_get_half_the_deck_and_leave_room_for_the_bank()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var own = Preferred(10);
            var deck = Compose([.. Pool(10), .. own], count: 10, seed, icebreakerEvery: 0);
            Assert.InRange(deck.Count(q => own.Any(c => c.Question == q)), 5, 9);
        }
    }

    [Fact]
    public void Own_questions_nobody_has_seen_come_before_the_ones_already_played()
    {
        var unseen = Preferred(5);
        var seen = Preferred(20).Select(c => c with { LastSeenAt = DateTimeOffset.UnixEpoch });
        var deck = Compose([.. Pool(20), .. seen, .. unseen], count: 10);
        Assert.All(unseen, c => Assert.Contains(c.Question, deck));
    }

    private static List<DeckCandidate> Preferred(int count) =>
        [.. Enumerable.Range(0, count).Select(_ => new DeckCandidate(Question(QuestionType.YesNo), Priority: DeckPriority.Preferred))];

    [Fact]
    public void A_small_pool_gives_a_shorter_deck()
    {
        Assert.Empty(Compose([]));
        Assert.Equal(3, Compose(Enumerable.Range(0, 3).Select(_ => new DeckCandidate(Question(QuestionType.YesNo)))).Count);
    }
}
