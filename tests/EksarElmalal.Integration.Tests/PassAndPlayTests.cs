using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using EksarElmalal.Contracts.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace EksarElmalal.Integration.Tests;

/// <summary>Plays over HTTP the way a browser does, with its cookies and anti-forgery tokens.</summary>
[Collection(GameAppCollection.Name)]
public partial class PassAndPlayTests(GameApp app)
{
    [Fact]
    public async Task A_game_runs_from_the_form_to_a_shareable_result()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم", "سارة", "علي");
        var state = await phone.Post("/start");
        Assert.Equal((1, 5), (state.Round!.No, state.RoundCount));

        while (state.Phase == "playing")
        {
            var round = state.Round!;
            if (round.IsRevealed) state = await phone.Post("/next", new RoundRequest(round.No));
            else if (round.PendingVoterIds.Count > 0) state = await phone.Vote(round, round.PendingVoterIds[0]);
            else state = await phone.Post("/reveal", new RoundRequest(round.No));
        }

        var stranger = Phone.NewClient(app);
        var html = await stranger.GetStringAsync($"/results/{state.ResultsId}");
        Assert.Contains("ألقاب السهرة", html);
        var old = await phone.Client.GetAsync($"/r/{phone.Code}");
        Assert.Equal($"/results/{state.ResultsId}", old.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Reloading_after_voting_keeps_the_vote_and_reveals_no_choice()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم", "سارة", "علي");
        var state = await phone.StartUntilVoting();
        var voter = state.Round!.PendingVoterIds[0];
        await phone.Vote(state.Round, voter);

        var json = await phone.Client.GetStringAsync(phone.Url(""));
        var reloaded = await phone.Get();
        Assert.DoesNotContain(voter, reloaded.Round!.PendingVoterIds);
        Assert.Equal(1, reloaded.Round.VoteCount);
        Assert.Null(reloaded.Round.Result);
        Assert.Contains("\"result\":null", json);

        var again = await phone.TryPost("/votes", Phone.Ballot(reloaded.Round, voter));
        Assert.Equal((HttpStatusCode.Conflict, "alreadyVoted"), await Error(again));
    }

    [Fact]
    public async Task Another_device_cannot_see_or_touch_the_room()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        var intruder = await Phone.StartGame(app, "دخيل", "صاحبه");
        var state = await phone.StartUntilVoting();
        intruder.Code = phone.Code;

        Assert.Equal(HttpStatusCode.NotFound, (await intruder.Client.GetAsync($"/r/{phone.Code}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await intruder.Client.GetAsync(phone.Url(""))).StatusCode);
        Assert.Equal((HttpStatusCode.NotFound, "notFound"),
            await Error(await intruder.TryPost("/votes", Phone.Ballot(state.Round!, state.Round!.PendingVoterIds[0]))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Phone.NewClient(app).GetAsync(phone.Url(""))).StatusCode);
    }

    [Fact]
    public async Task Requests_without_the_anti_forgery_token_are_refused()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        var response = await phone.Client.PostAsJsonAsync(phone.Url("/start"), new { });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("lobby", (await phone.Get()).Phase);
    }

    [Fact]
    public async Task A_repeated_tap_cannot_skip_a_round()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        var state = await phone.StartUntilVoting();
        var revealed = await phone.Post("/reveal", new RoundRequest(state.Round!.No));
        var taps = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => phone.TryPost("/next", new RoundRequest(revealed.Round!.No))));

        Assert.Single(taps, t => t.IsSuccessStatusCode);
        Assert.All(taps.Where(t => !t.IsSuccessStatusCode), t => Assert.Equal(HttpStatusCode.Conflict, t.StatusCode));
    }

    [Fact]
    public async Task Simultaneous_votes_for_one_player_count_once()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم", "سارة");
        var round = (await phone.StartUntilVoting()).Round!;
        var votes = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => phone.TryPost("/votes", Phone.Ballot(round, round.PendingVoterIds[0]))));

        Assert.Single(votes, v => v.IsSuccessStatusCode);
        Assert.Equal(1, (await phone.Get()).Round!.VoteCount);
    }

    [Fact]
    public async Task Too_few_players_get_a_clear_message()
    {
        var phone = await Phone.StartGame(app, "منى");
        var response = await phone.TryPost("/start");
        Assert.Equal("لازم 2 على الأقل عشان تبدأوا.", (await response.Content.ReadFromJsonAsync<ApiError>())!.Message);
    }

    [Fact]
    public async Task Names_are_never_treated_as_markup()
    {
        var phone = await Phone.StartGame(app, "</script><b>");
        var html = await phone.Client.GetStringAsync($"/r/{phone.Code}");
        Assert.DoesNotContain("</script><b>", html);
    }

    [Theory]
    [InlineData("Family", "VeryBold", "منى")]
    [InlineData("Friends", "Light", "   ")]
    [InlineData("Nope", "Light", "منى")]
    public async Task The_form_explains_what_is_wrong(string preset, string boldness, string nickname)
    {
        var response = await Phone.SubmitForm(Phone.NewClient(app), nickname, preset, boldness);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("role=\"alert\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Playing_again_on_the_same_phone_brings_new_questions()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        await phone.Post("/start");
        await phone.PlayToEnd();
        await phone.OpenRoom("منى", "كريم");
        await phone.Post("/start");
        await phone.PlayToEnd();

        await app.WithDb(async db =>
        {
            var codes = phone.Codes;
            var questions = await db.Sessions.Where(s => codes.Contains(s.RoomCode))
                .SelectMany(s => s.Rounds).Select(r => r.QuestionId).ToListAsync();
            Assert.Equal(10, questions.Count);
            Assert.Equal(10, questions.Distinct().Count());
        });
    }

    private static async Task<(HttpStatusCode, string)> Error(HttpResponseMessage response) =>
        (response.StatusCode, (await response.Content.ReadFromJsonAsync<ApiError>())!.Code);

    private sealed partial class Phone(HttpClient client)
    {
        private string _token = "";

        public HttpClient Client => client;
        public string Code { get; set; } = "";
        public List<string> Codes { get; } = [];

        // HTTPS, because the visitor cookie is only sent over secure connections outside development.
        public static HttpClient NewClient(GameApp app) => app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        public static async Task<Phone> StartGame(GameApp app, params string[] names)
        {
            var phone = new Phone(NewClient(app));
            await phone.OpenRoom(names);
            return phone;
        }

        public async Task OpenRoom(params string[] names)
        {
            var created = await SubmitForm(client, names[0], "Friends", "VeryBold");
            Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
            var location = created.Headers.Location!.OriginalString;
            Code = location.Split('/')[^1];
            Codes.Add(Code);
            _token = WebUtility.HtmlDecode(RoomToken().Match(await client.GetStringAsync(location)).Groups[1].Value);
            foreach (var name in names.Skip(1)) await Post("/players", new AddPlayerRequest(name));
        }

        public static async Task<HttpResponseMessage> SubmitForm(HttpClient client, string nickname, string preset, string boldness)
        {
            var token = FormToken().Match(await client.GetStringAsync("/new")).Groups[1].Value;
            return await client.PostAsync("/new", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["Nickname"] = nickname, ["Preset"] = preset,
                ["Boldness"] = boldness, ["QuestionCount"] = "5",
            }));
        }

        public string Url(string path) => $"/api/rooms/{Code}{path}";

        public async Task<SessionState> Get() => (await client.GetFromJsonAsync<SessionState>(Url("")))!;

        public Task<HttpResponseMessage> TryPost(string path, object? body = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, Url(path)) { Content = JsonContent.Create(body ?? new { }) };
            request.Headers.Add("X-CSRF-Token", _token);
            return client.SendAsync(request);
        }

        public async Task<SessionState> Post(string path, object? body = null)
        {
            var response = await TryPost(path, body);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<SessionState>())!;
        }

        public Task<SessionState> Vote(RoundState round, string voterId) => Post("/votes", Ballot(round, voterId));

        public static VoteRequest Ballot(RoundState round, string voterId) => round.Type == "whoAmongYou"
            ? new VoteRequest(round.No, voterId, round.CandidateIds[0], null)
            : new VoteRequest(round.No, voterId, null, 0);

        /// <summary>Starts, and moves past a كسر رتم card if the deck opens with one.</summary>
        public async Task<SessionState> StartUntilVoting()
        {
            var state = await Post("/start");
            while (state.Round!.IsRevealed) state = await Post("/next", new RoundRequest(state.Round.No));
            return state;
        }

        public async Task PlayToEnd()
        {
            var state = await Get();
            while (state.Phase == "playing")
                state = await Post(state.Round!.IsRevealed ? "/next" : "/reveal", new RoundRequest(state.Round.No));
        }

        [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
        private static partial Regex FormToken();

        [GeneratedRegex("data-csrf=\"([^\"]+)\"")]
        private static partial Regex RoomToken();
    }
}
