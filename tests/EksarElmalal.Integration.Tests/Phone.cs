using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using EksarElmalal.Contracts.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace EksarElmalal.Integration.Tests;

/// <summary>Uses the site over HTTP the way a browser does, with its own cookies and anti-forgery token.</summary>
internal sealed partial class Phone(HttpClient client)
{
    private string _token = "";

    public HttpClient Client => client;
    public string Code { get; set; } = "";
    public string? Cookie { get; private set; }
    public List<string> Codes { get; } = [];
    public IReadOnlyList<string> MyPlayerIds { get; private set; } = [];

    public static async Task<(HttpStatusCode, string)> Error(HttpResponseMessage response) =>
        (response.StatusCode, (await response.Content.ReadFromJsonAsync<ApiError>())!.Code);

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
        await EnterRoom(await SubmitForm(client, names[0], "Friends", "VeryBold"));
        foreach (var name in names.Skip(1)) await Post("/players", new AddPlayerRequest(name));
    }

    /// <summary>Opens a one-phone room with a choice of where the questions come from.</summary>
    public async Task OpenRoomWith(string questionMix, params string[] names)
    {
        await EnterRoom(await SubmitForm(client, names[0], "Friends", "VeryBold", questionMix: questionMix));
        foreach (var name in names.Skip(1)) await Post("/players", new AddPlayerRequest(name));
    }

    /// <summary>Opens a room others join from their own phones.</summary>
    public static async Task<Phone> Host(GameApp app, string name, bool useTimer = false)
    {
        var phone = new Phone(NewClient(app));
        await phone.EnterRoom(await SubmitForm(phone.Client, name, "Friends", "VeryBold", "MultiDevice", useTimer));
        return phone;
    }

    public static async Task<Phone> Join(GameApp app, string code, string name)
    {
        var phone = new Phone(NewClient(app));
        await phone.EnterRoom(await phone.TryJoin(code, name));
        return phone;
    }

    public async Task<HttpResponseMessage> TryJoin(string code, string name)
    {
        var token = await PageToken(client, $"/r/{code}");
        return await client.PostAsync($"/r/{code}/join", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["nickname"] = name,
        }));
    }

    private async Task EnterRoom(HttpResponseMessage redirect)
    {
        Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);
        var location = redirect.Headers.Location!.OriginalString;
        Cookie = redirect.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("eksar_visitor=")).Split(';')[0];
        Code = location.Split('/')[^1];
        Codes.Add(Code);
        _token = WebUtility.HtmlDecode(RoomToken().Match(await client.GetStringAsync(location)).Groups[1].Value);
        MyPlayerIds = (await client.GetFromJsonAsync<RoomView>(Url("")))!.MyPlayerIds;
    }

    public static async Task<HttpResponseMessage> SubmitForm(HttpClient client, string nickname, string preset, string boldness, string mode = "PassAndPlay", bool useTimer = false, string questionMix = "BankOnly")
    {
        var token = await PageToken(client, "/new");
        return await client.PostAsync("/new", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["Nickname"] = nickname, ["Preset"] = preset,
            ["Boldness"] = boldness, ["QuestionCount"] = "5",
            ["Mode"] = mode, ["UseTimer"] = useTimer ? "true" : "false",
            ["QuestionMix"] = questionMix,
        }));
    }

    public static async Task<string> PageToken(HttpClient client, string path) =>
        FormToken().Match(await client.GetStringAsync(path)).Groups[1].Value;

    public string Url(string path) => $"/api/rooms/{Code}{path}";

    public async Task<SessionState> Get() => (await client.GetFromJsonAsync<RoomView>(Url("")))!.State;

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
        var view = (await response.Content.ReadFromJsonAsync<RoomView>())!;
        MyPlayerIds = view.MyPlayerIds;
        return view.State;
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
