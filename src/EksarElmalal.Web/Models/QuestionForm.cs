using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Web.Models;

public sealed class QuestionForm
{
    public QuestionType Type { get; set; } = QuestionType.WhoAmongYou;
    public string? Text { get; set; }
    public string?[] Options { get; set; } = [];
    public Vibes[] SuitsVibes { get; set; } = [];
    public Boldness Boldness { get; set; } = Boldness.Light;

    /// <summary>The form keeps option boxes the chosen type does not use, and boxes left empty.</summary>
    public QuestionDraft ToDraft() => QuestionDraft.Create(
        Type, Text, SuitsVibes.Aggregate(Vibes.None, (all, vibe) => all | vibe), Boldness,
        Type is QuestionType.Scenario or QuestionType.WhoKnowsBest ? [.. Options.Where(o => !string.IsNullOrWhiteSpace(o))] : []);
}
