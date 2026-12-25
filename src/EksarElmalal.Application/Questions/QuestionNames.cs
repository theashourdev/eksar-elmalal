using System.Text.Json;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Application.Questions;

/// <summary>The names used for enum values in JSON, such as whoAmongYou.</summary>
internal static class QuestionNames
{
    public static string Of<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    /// <returns>An undefined value for an unknown name, which <see cref="QuestionRules"/> then refuses.</returns>
    public static QuestionType ParseType(string? name) =>
        Enum.GetValues<QuestionType>().FirstOrDefault(type => Of(type) == name);

    /// <returns><see cref="Vibes.None"/> if any name is unknown, which <see cref="QuestionRules"/> then refuses.</returns>
    public static Vibes ParseVibes(IEnumerable<string?> names)
    {
        var all = Vibes.None;
        foreach (var name in names)
        {
            var vibe = Single.FirstOrDefault(v => Of(v) == name);
            if (vibe == Vibes.None) return Vibes.None;
            all |= vibe;
        }

        return all;
    }

    public static IReadOnlyList<string> OfEach(Vibes vibes) => [.. Single.Where(v => vibes.HasFlag(v)).Select(Of)];

    private static readonly Vibes[] Single = [Vibes.Friends, Vibes.Family, Vibes.Engaged];
}
