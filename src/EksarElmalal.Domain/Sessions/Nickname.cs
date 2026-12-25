using System.Globalization;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Domain.Sessions;

public static class Nickname
{
    public const int MaxLength = 20;

    /// <summary>
    /// Tidies a nickname, or returns null if nothing usable is left. Invisible characters are removed because
    /// they could imitate another player's name or reverse the text around it.
    /// </summary>
    public static string? Clean(string? input)
    {
        if (input is null || input.Length > MaxLength * 4) return null;

        var visible = string.Concat(input.Select(c => char.IsWhiteSpace(c) ? ' ' : c).Where(c =>
            char.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format)));
        var name = string.Join(' ', visible.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return name.Length is > 0 and <= MaxLength ? name : null;
    }

    /// <summary>Whether players would read the two names as the same one, such as أحمد and احمد.</summary>
    public static bool AreAlike(string a, string b)
    {
        var (left, right) = (ArabicText.Normalize(a), ArabicText.Normalize(b));

        // Names made only of emoji normalize to nothing, so compare those as they are.
        return left.Length == 0 && right.Length == 0 ? a == b : left == right;
    }
}
