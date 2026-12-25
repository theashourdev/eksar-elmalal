using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;

namespace EksarElmalal.Domain.Tests;

public class VoteVisibilityPolicyTests
{
    [Theory]
    [InlineData(QuestionType.WhoAmongYou, false, 4, VoteVisibility.Anonymous)]
    [InlineData(QuestionType.WhoAmongYou, true, 4, VoteVisibility.Anonymous)]
    [InlineData(QuestionType.WhoAmongYou, false, 3, VoteVisibility.AnonymousSmallGroup)]
    [InlineData(QuestionType.YesNo, true, 2, VoteVisibility.AnonymousSmallGroup)]
    [InlineData(QuestionType.Scenario, false, 5, VoteVisibility.Anonymous)]
    [InlineData(QuestionType.Scenario, false, 2, VoteVisibility.AnonymousSmallGroup)]
    [InlineData(QuestionType.Scenario, true, 5, VoteVisibility.Named)]
    [InlineData(QuestionType.WhoKnowsBest, false, 5, VoteVisibility.Named)]
    [InlineData(QuestionType.Icebreaker, true, 5, VoteVisibility.None)]
    public void Visibility_follows_type_host_option_and_group_size(
        QuestionType type, bool revealScenarioVoters, int voters, VoteVisibility expected) =>
        Assert.Equal(expected, VoteVisibilityPolicy.Decide(type, revealScenarioVoters, voters, minVotersForAnonymity: 4));
}
