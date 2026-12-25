using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using EksarElmalal.Contracts.Questions;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Application.Questions;

public static class QuestionPackWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        // People edit these files by hand, so keep the Arabic readable.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    /// <returns>UTF-8 JSON that <see cref="QuestionPackReader"/> reads back.</returns>
    public static byte[] Write(IEnumerable<Question> questions) =>
        JsonSerializer.SerializeToUtf8Bytes(new QuestionPack(QuestionPack.FormatName, QuestionPack.CurrentVersion,
            [.. questions.Select(q => new QuestionPackItem(QuestionNames.Of(q.Type), q.Text,
                QuestionNames.OfEach(q.Vibes), (int)q.Boldness, q.Options.Count > 0 ? q.Options : null))]), JsonOptions);
}
