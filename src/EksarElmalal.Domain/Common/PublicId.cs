using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace EksarElmalal.Domain.Common;

/// <summary>
/// The only identifier that may leave the server, e.g. <c>K7M2QX9WTB4H</c>.
/// It is random rather than derived from the database key, so it cannot be decoded or guessed in sequence.
/// It is not a permission: every request still checks access.
/// </summary>
public readonly record struct PublicId : IParsable<PublicId>
{
    public const int Length = 12;

    // 32 symbols without I, L, O and U, so ids survive being read aloud or typed. 12 symbols = 60 random bits.
    internal const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private readonly string? _value;

    private PublicId(string value) => _value = value;

    public string Value => _value ?? throw new InvalidOperationException("PublicId was not initialized.");

    public static PublicId New() => new(RandomNumberGenerator.GetString(Alphabet, Length));

    public static PublicId Parse(string s, IFormatProvider? provider = null) =>
        TryParse(s, provider, out var id) ? id : throw new FormatException("Invalid public id.");

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out PublicId result)
    {
        result = default;
        if (s is not { Length: Length }) return false;

        var upper = s.ToUpperInvariant();
        if (upper.AsSpan().ContainsAnyExcept(Alphabet)) return false;

        result = new PublicId(upper);
        return true;
    }

    public override string ToString() => Value;
}
