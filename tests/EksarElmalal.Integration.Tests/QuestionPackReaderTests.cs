using System.Text;
using EksarElmalal.Application.Questions;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Integration.Tests;

public class QuestionPackReaderTests
{
    private const string Valid = """{"type":"yesNo","text":"بتغني؟","vibes":["friends","family"],"boldness":2}""";

    [Fact]
    public async Task Reads_a_valid_pack()
    {
        var draft = Assert.Single(await Read(Pack(Valid)));
        Assert.Equal((QuestionType.YesNo, "بتغني؟", Vibes.Friends | Vibes.Family, Boldness.Bold),
            (draft.Type, draft.Text, draft.Vibes, draft.Boldness));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{"format":"other","version":1,"questions":[]}""")]
    [InlineData("""{"format":"eksar-elmalal.questions","version":2,"questions":[]}""")]
    [InlineData("""{"format":"eksar-elmalal.questions","version":1}""")]
    [InlineData("""{"format":"eksar-elmalal.questions","version":1,"questions":null}""")]
    public Task Rejects_a_broken_pack(string json) => AssertRejected(json);

    [Theory]
    [InlineData("null")]
    [InlineData("""{"type":"nope","text":"س","vibes":["friends"],"boldness":1}""")]
    [InlineData("""{"type":"yesNo","text":"س","vibes":["aliens"],"boldness":1}""")]
    [InlineData("""{"type":"yesNo","text":"س","vibes":[null],"boldness":1}""")]
    [InlineData("""{"type":"yesNo","text":"س","vibes":["friends"],"boldness":257}""")]
    [InlineData("""{"type":"yesNo","text":"س","vibes":["friends"],"boldness":"1"}""")]
    [InlineData("""{"type":"yesNo","text":null,"vibes":["friends"],"boldness":1}""")]
    [InlineData("""{"type":"yesNo","text":"س","vibes":["friends"],"boldness":1,"ownerVisitorId":5}""")]
    [InlineData("""{"type":"scenario","text":"س","vibes":["friends"],"boldness":1,"options":["أ",null]}""")]
    [InlineData(Valid + "," + Valid)]
    public Task Rejects_a_broken_question(string items) => AssertRejected(Pack(items));

    private static string Pack(string items) =>
        $$"""{"format":"eksar-elmalal.questions","version":1,"questions":[{{items}}]}""";

    private static Task AssertRejected(string json) => Assert.ThrowsAsync<QuestionPackException>(() => Read(json));

    private static Task<IReadOnlyList<QuestionDraft>> Read(string json) =>
        QuestionPackReader.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(json)));
}
