using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Domain.Sessions;

public static class VoteVisibilityPolicy
{
    /// <summary>
    /// Decided once, when voting opens, and stored on the round. The host therefore cannot
    /// switch names on after people have voted believing they were anonymous.
    /// </summary>
    public static VoteVisibility Decide(
        QuestionType type, bool revealScenarioVoters, int voterCount, int minVotersForAnonymity) => type switch
    {
        QuestionType.Icebreaker => VoteVisibility.None,
        QuestionType.WhoKnowsBest => VoteVisibility.Named,
        QuestionType.Scenario when revealScenarioVoters => VoteVisibility.Named,
        _ => voterCount < minVotersForAnonymity ? VoteVisibility.AnonymousSmallGroup : VoteVisibility.Anonymous,
    };
}
