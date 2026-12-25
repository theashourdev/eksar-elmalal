using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace EksarElmalal.Domain.Questions;

/// <summary>Reduces Arabic text to a comparison form so spelling variants of one question count as duplicates.</summary>
public static class ArabicText
{
    private const char Tatweel = '\u0640';

    public static string Normalize(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormKC))
        {
            var category = char.GetUnicodeCategory(c);
            if (c == Tatweel || category is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format) continue;

            if (category == UnicodeCategory.DecimalDigitNumber)
                result.Append((char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)));
            else if (char.IsLetter(c))
                result.Append(Fold(c));
            else if (result.Length > 0 && result[^1] != ' ')
                result.Append(' ');
        }

        return result.ToString().TrimEnd();
    }

    public static byte[] ContentHash(QuestionType type, string text) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{(byte)type}|{Normalize(text)}"));

    private static char Fold(char c) => c switch
    {
        'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
        'ى' or 'ئ' => 'ي',
        'ؤ' => 'و',
        'ة' => 'ه',
        _ => char.ToLowerInvariant(c),
    };
}
