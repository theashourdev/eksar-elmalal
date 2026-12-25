namespace EksarElmalal.Contracts.Questions;

/// <summary>The JSON format for the built-in bank and for importing and exporting questions.</summary>
public sealed record QuestionPack(string Format, int Version, IReadOnlyList<QuestionPackItem> Questions)
{
    public const string FormatName = "eksar-elmalal.questions";
    public const int CurrentVersion = 1;
}

/// <param name="Type">whoAmongYou, whoKnowsBest, scenario, yesNo or icebreaker.</param>
/// <param name="Vibes">Any of friends, family and engaged.</param>
/// <param name="Boldness">1 (light) to 3 (very bold).</param>
/// <param name="Options">Two to four choices, only for scenario and whoKnowsBest.</param>
public sealed record QuestionPackItem(
    string Type, string Text, IReadOnlyList<string> Vibes, int Boldness, IReadOnlyList<string>? Options = null);
