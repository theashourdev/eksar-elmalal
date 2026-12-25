using System.Security.Cryptography;
using EksarElmalal.Domain.Common;

namespace EksarElmalal.Domain.Sessions;

public static class RoomCode
{
    public const int MinLength = 5;
    public const int MaxLength = 10;

    public static string New(int length) => RandomNumberGenerator.GetString(PublicId.Alphabet, length);

    /// <summary>Forgives what people do when typing a code: lower case, spaces, dashes, and O, I or L for 0 and 1.</summary>
    public static string? Clean(string? input)
    {
        if (input is null || input.Length > MaxLength * 3) return null;

        var code = string.Concat(input.Where(c => c != '-' && !char.IsWhiteSpace(c)))
            .ToUpperInvariant().Replace('O', '0').Replace('I', '1').Replace('L', '1');
        return code.Length is >= MinLength and <= MaxLength && !code.AsSpan().ContainsAnyExcept(PublicId.Alphabet)
            ? code
            : null;
    }
}
