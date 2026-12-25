using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using EksarElmalal.Application.Questions;
using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Domain.Questions;
using Microsoft.EntityFrameworkCore;

namespace EksarElmalal.Integration.Tests;

/// <summary>Writing, importing and exporting questions, and playing them.</summary>
[Collection(GameAppCollection.Name)]
public partial class OwnQuestionTests(GameApp app)
{
    [Fact]
    public async Task A_question_added_in_the_lobby_is_played_and_never_reaches_the_bank()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        var text = Unique("مين فيكم");
        var state = await phone.Post("/questions", new AddQuestionRequest("whoAmongYou", text));
        Assert.Equal(1, state.AddedQuestionCount);
        Assert.DoesNotContain(text, await phone.Client.GetStringAsync(phone.Url("")));

        await phone.Post("/start");
        await app.WithDb(async db =>
        {
            Assert.Equal(1, await db.Rounds.CountAsync(r => r.Text == text));
            var saved = await db.Questions.SingleAsync(q => q.Text == text);
            Assert.Equal(QuestionSource.Custom, saved.Source);
            Assert.NotNull(saved.OwnerVisitorId);
        });
    }

    [Fact]
    public async Task A_question_added_during_the_game_leaves_past_rounds_alone()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        var round = (await phone.StartUntilVoting()).Round!;
        await phone.Vote(round, round.PendingVoterIds[0]);
        var before = await Rounds();
        var text = Unique("تعمل إيه لو");

        var state = await phone.Post("/questions", new AddQuestionRequest("scenario", text, ["أجري", "أضحك"]));

        var after = await Rounds();
        Assert.Equal((5, round.No, 1), (state.RoundCount, state.Round!.No, state.Round.VoteCount));
        Assert.Equal(before.Take(round.No), after.Take(round.No));
        Assert.Single(after.Skip(round.No), t => t == text);
        Assert.Equal(4, before.Zip(after).Count(pair => pair.First == pair.Second));

        async Task<List<string>> Rounds()
        {
            List<string> texts = [];
            await app.WithDb(async db => texts = await db.Sessions.Where(s => s.RoomCode == phone.Code)
                .SelectMany(s => s.Rounds).OrderBy(r => r.RoundNo).Select(r => r.Text).ToListAsync());
            return texts;
        }
    }

    [Fact]
    public async Task Any_player_can_add_from_their_own_phone_and_keeps_the_question()
    {
        var host = await Phone.Host(app, "منى");
        var guest = await Phone.Join(app, host.Code, "كريم");
        var text = Unique("بتحب");
        await guest.Post("/questions", new AddQuestionRequest("yesNo", text));

        Assert.Equal(1, (await host.Get()).AddedQuestionCount);
        Assert.Contains(text, await guest.Client.GetStringAsync("/questions"));
        Assert.DoesNotContain(text, await host.Client.GetStringAsync("/questions"));
    }

    [Theory]
    [InlineData("yesNo", " ", "textMissing")]
    [InlineData("nope", "س", "unknownType")]
    [InlineData(null, null, "unknownType")]
    [InlineData("scenario", "س", "wrongOptionCount")]
    [InlineData("whoKnowsBest", "س", "subjectPlaceholderMissing")]
    public async Task A_bad_question_is_refused_with_a_reason(string? type, string? text, string code)
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        string[] options = type == "whoKnowsBest" ? ["أ", "ب"] : [];
        Assert.Equal((HttpStatusCode.BadRequest, code),
            await Phone.Error(await phone.TryPost("/questions", new AddQuestionRequest(type, text, options))));
        Assert.Equal(0, (await phone.Get()).AddedQuestionCount);
    }

    [Fact]
    public async Task A_refused_question_is_not_kept_either()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        for (var i = 0; i < 5; i++) await phone.Post("/questions", new AddQuestionRequest("yesNo", Unique("سؤال")));
        var text = Unique("زيادة");
        Assert.Equal((HttpStatusCode.Conflict, "deckFull"),
            await Phone.Error(await phone.TryPost("/questions", new AddQuestionRequest("yesNo", text))));
        Assert.DoesNotContain(text, await phone.Client.GetStringAsync("/questions"));
    }

    [Fact]
    public async Task Outsiders_cannot_add_to_a_room()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        var stranger = await Phone.StartGame(app, "دخيل", "صاحبه");
        stranger.Code = phone.Code;
        Assert.Equal((HttpStatusCode.NotFound, "notFound"),
            await Phone.Error(await stranger.TryPost("/questions", new AddQuestionRequest("yesNo", Unique("دخيل")))));
    }

    [Fact]
    public async Task Own_questions_can_be_the_whole_game()
    {
        var client = Phone.NewClient(app);
        for (var i = 0; i < 3; i++) await AddToPage(client, Unique("سؤالي"));

        var form = await client.GetStringAsync("/new");
        Assert.Contains("أسئلتي (3)", form);
        var phone = new Phone(client);
        await phone.OpenRoomWith("MineOnly", "منى", "كريم");
        Assert.Equal(3, (await phone.Post("/start")).RoundCount);
        await app.WithDb(async db => Assert.All(
            await db.Sessions.Where(s => s.RoomCode == phone.Code).SelectMany(s => s.Rounds).Select(r => r.Text).ToListAsync(),
            text => Assert.StartsWith("سؤالي", text)));
    }

    [Fact]
    public async Task A_mixed_game_uses_both_and_the_bank_only_game_uses_none()
    {
        var client = Phone.NewClient(app);
        for (var i = 0; i < 6; i++) await AddToPage(client, Unique("سؤالي"));

        Assert.InRange(await CountOwn("Both"), 3, 5);
        Assert.Equal(0, await CountOwn("BankOnly"));

        async Task<int> CountOwn(string mix)
        {
            var phone = new Phone(client);
            await phone.OpenRoomWith(mix, "منى", "كريم");
            await phone.Post("/start");
            var own = 0;
            await app.WithDb(async db => own = await db.Sessions.Where(s => s.RoomCode == phone.Code)
                .SelectMany(s => s.Rounds).CountAsync(r => r.Text.StartsWith("سؤالي")));
            return own;
        }
    }

    [Fact]
    public async Task Asking_for_only_own_questions_without_any_that_fit_is_refused_early()
    {
        var response = await Phone.SubmitForm(Phone.NewClient(app), "منى", "Friends", "Light", questionMix: "MineOnly");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("مفيش أسئلة مناسبة", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_page_shows_own_questions_as_plain_text()
    {
        var client = Phone.NewClient(app);
        await AddToPage(client, "<script>alert(1)</script> سؤال");
        var html = await client.GetStringAsync("/questions");
        Assert.DoesNotContain("<script>alert", html);
        Assert.Contains("&lt;script&gt;alert(1)", html);
    }

    [Fact]
    public async Task Nobody_can_see_export_or_delete_someone_elses_question()
    {
        var owner = Phone.NewClient(app);
        var text = Unique("سري");
        await AddToPage(owner, text);
        var id = DeleteLink().Match(await owner.GetStringAsync("/questions")).Groups[1].Value;
        Assert.Equal(12, id.Length);

        var other = Phone.NewClient(app);
        await AddToPage(other, Unique("بتاعي"));
        Assert.DoesNotContain(text, await other.GetStringAsync("/questions"));
        Assert.DoesNotContain(text, await other.GetStringAsync("/questions/export"));
        await Submit(other, $"/questions/{id}/delete");
        Assert.Contains(text, await owner.GetStringAsync("/questions"));

        await Submit(owner, $"/questions/{id}/delete");
        Assert.DoesNotContain(text, await owner.GetStringAsync("/questions"));
    }

    [Fact]
    public async Task Changing_questions_needs_the_anti_forgery_token()
    {
        var client = Phone.NewClient(app);
        foreach (var path in new[] { "/questions/new", "/questions/import", "/questions/ABCDEFGHJKMN/delete" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(path, new FormUrlEncodedContent([]))).StatusCode);
    }

    [Fact]
    public async Task An_exported_file_can_be_imported_by_someone_else_and_only_once()
    {
        var owner = Phone.NewClient(app);
        string[] texts = [Unique("أول"), Unique("تاني")];
        foreach (var text in texts) await AddToPage(owner, text);
        var file = await owner.GetByteArrayAsync("/questions/export");

        var friend = Phone.NewClient(app);
        Assert.Equal(HttpStatusCode.Redirect, (await Import(friend, file)).StatusCode);
        var page = await friend.GetStringAsync("/questions");
        Assert.All(texts, t => Assert.Contains(t, page));
        Assert.Contains("اتضاف من الملف: 2", page);

        await Import(friend, file);
        Assert.Contains("اتضاف من الملف: 0. موجود عندك قبل كده: 2", await friend.GetStringAsync("/questions"));
    }

    [Fact]
    public async Task A_bad_file_adds_nothing_and_says_what_to_fix()
    {
        var client = Phone.NewClient(app);
        var good = Unique("سليم");
        var json = $$"""
            {"format":"eksar-elmalal.questions","version":1,"questions":[
              {"type":"yesNo","text":"{{good}}","vibes":["friends"],"boldness":1},
              {"type":"yesNo","text":"س","vibes":["family"],"boldness":3}]}
            """;
        var response = await Import(client, Encoding.UTF8.GetBytes(json));
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("السؤال رقم 2", html);
        Assert.DoesNotContain(good, html);
        await app.WithDb(async db => Assert.False(await db.Questions.AnyAsync(q => q.Text == good)));
    }

    [Fact]
    public async Task Files_that_are_too_big_or_hold_too_many_questions_are_refused()
    {
        var client = Phone.NewClient(app);
        var big = await Import(client, new byte[2 * 1024 * 1024 + 1]);
        Assert.Equal(HttpStatusCode.BadRequest, big.StatusCode);
        Assert.Contains("الملف كبير", await big.Content.ReadAsStringAsync());

        var questions = Enumerable.Range(0, 501).Select(i => Question.Create(
            QuestionDraft.Create(QuestionType.YesNo, $"سؤال رقم {i}", Vibes.Friends, Boldness.Light, []), QuestionSource.Custom, 1, DateTimeOffset.UtcNow)).ToList();
        var many = await Import(client, QuestionPackWriter.Write(questions));
        Assert.Equal(HttpStatusCode.BadRequest, many.StatusCode);
        Assert.Contains("500", await many.Content.ReadAsStringAsync());

        // The largest allowed import still works.
        Assert.Equal(HttpStatusCode.Redirect, (await Import(client, QuestionPackWriter.Write(questions.Take(500)))).StatusCode);
        Assert.Contains("أسئلتي (500)", await client.GetStringAsync("/questions"));
    }

    [Fact]
    public async Task The_example_file_is_a_valid_pack_with_every_type()
    {
        await using var file = await Phone.NewClient(app).GetStreamAsync("/samples/questions.example.json");
        var drafts = await QuestionPackReader.ReadAsync(file);
        Assert.Equal(Enum.GetValues<QuestionType>(), drafts.Select(d => d.Type).Order());
    }

    [Fact]
    public async Task Deleting_a_question_during_the_game_does_not_change_the_game()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        var text = Unique("هيتمسح");
        await phone.Post("/questions", new AddQuestionRequest("yesNo", text));
        await phone.Post("/start");
        var id = DeleteLink().Match(await phone.Client.GetStringAsync("/questions")).Groups[1].Value;
        await Submit(phone.Client, $"/questions/{id}/delete");

        await app.WithDb(async db => Assert.Equal(1, await db.Rounds.CountAsync(r => r.Text == text)));
        await phone.PlayToEnd();
        Assert.Equal("finished", (await phone.Get()).Phase);
    }

    private static string Unique(string text) => $"{text} {Guid.NewGuid():N}";

    private static async Task AddToPage(HttpClient client, string text)
    {
        var response = await Submit(client, "/questions/new",
            ("Type", "yesNo"), ("Text", text), ("SuitsVibes", "Friends"), ("Boldness", "Light"));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> Submit(HttpClient client, string path, params (string Name, string Value)[] fields) =>
        await client.PostAsync(path, new FormUrlEncodedContent(fields
            .Append(("__RequestVerificationToken", await Phone.PageToken(client, "/questions")))
            .Select(f => KeyValuePair.Create(f.Item1, f.Item2))));

    private static async Task<HttpResponseMessage> Import(HttpClient client, byte[] file)
    {
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return await client.PostAsync("/questions/import", new MultipartFormDataContent
        {
            { new StringContent(await Phone.PageToken(client, "/questions")), "__RequestVerificationToken" },
            { content, "file", "questions.json" },
        });
    }

    [GeneratedRegex("formaction=\"/questions/([^/\"]+)/delete\"")]
    private static partial Regex DeleteLink();
}
