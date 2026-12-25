using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using EksarElmalal.Contracts.Sessions;
using Microsoft.AspNetCore.SignalR.Client;

namespace EksarElmalal.LoadTest;

/// <summary>One browser: its own cookies, forms over HTTP and a live connection.</summary>
internal sealed partial class Phone : IAsyncDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly CookieContainer _cookies = new();
    private readonly HttpClient _http;
    private readonly object _lock = new();
    private readonly List<(Func<SessionState, bool> Condition, TaskCompletionSource Done)> _waiting = [];
    private SessionState? _state;

    /// <summary>Closed without being asked to. Any of these means the server or the network could not keep up.</summary>
    public static int DroppedConnections;
    private HubConnection? _hub;

    private Phone(Uri server) =>
        _http = new HttpClient(new SocketsHttpHandler { CookieContainer = _cookies, AllowAutoRedirect = false }) { BaseAddress = server };

    public string Code { get; private set; } = "";
    public string PlayerId { get; private set; } = "";

    public static async Task<Phone> HostAsync(Uri server)
    {
        var phone = new Phone(server);
        await phone.EnterAsync("/new", "/new", new()
        {
            ["Nickname"] = "لاعب 1", ["Preset"] = "Mix", ["Mode"] = "MultiDevice", ["Boldness"] = "Bold", ["QuestionCount"] = "5",
        });
        return phone;
    }

    public static async Task<Phone> JoinAsync(Uri server, string code, int number)
    {
        var phone = new Phone(server);
        await phone.EnterAsync($"/r/{code}", $"/r/{code}/join", new() { ["nickname"] = $"لاعب {number}" });
        return phone;
    }

    public async Task<SessionState> SendAsync(string path, object body)
    {
        using var response = await _http.PostAsJsonAsync($"/api/rooms/{Code}{path}", body);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{path} answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<RoomView>())!.State;
    }

    /// <summary>Waits for a pushed state, not for an answer to this phone's own request.</summary>
    public Task UntilAsync(Func<SessionState, bool> condition)
    {
        lock (_lock)
        {
            if (_state is not null && condition(_state)) return Task.CompletedTask;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting.Add((condition, done));
            return done.Task.WaitAsync(Patience);
        }
    }

    private async Task EnterAsync(string page, string action, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = FormToken().Match(await _http.GetStringAsync(page)).Groups[1].Value;
        using var response = await _http.PostAsync(action, new FormUrlEncodedContent(fields));
        if (response.StatusCode != HttpStatusCode.Redirect)
            throw new HttpRequestException($"{action} answered {(int)response.StatusCode}. Raise RateLimits on the server for this test.");

        Code = response.Headers.Location!.OriginalString.Split('/')[^1];
        var html = await _http.GetStringAsync($"/r/{Code}");
        _http.DefaultRequestHeaders.Add("X-CSRF-Token", WebUtility.HtmlDecode(RoomToken().Match(html).Groups[1].Value));
        PlayerId = (await _http.GetFromJsonAsync<RoomView>($"/api/rooms/{Code}"))!.MyPlayerIds[0];

        _hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_http.BaseAddress!, $"/hubs/game?code={Code}"), o => o.Cookies = _cookies)
            .WithKeepAliveInterval(TimeSpan.FromSeconds(5)).WithServerTimeout(TimeSpan.FromSeconds(15)).Build(); // As live.js does.
        _hub.On<SessionState>("State", Receive);
        _hub.Closed += e => { if (e is not null) Interlocked.Increment(ref DroppedConnections); return Task.CompletedTask; };
        await _hub.StartAsync();
    }

    private void Receive(SessionState state)
    {
        lock (_lock)
        {
            if (state.Version <= _state?.Version) return;
            _state = state;
            foreach (var (_, done) in _waiting.Where(w => w.Condition(state))) done.TrySetResult();
            _waiting.RemoveAll(w => w.Done.Task.IsCompleted);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_hub is not null) await _hub.DisposeAsync();
        _http.Dispose();
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex FormToken();

    [GeneratedRegex("data-csrf=\"([^\"]+)\"")]
    private static partial Regex RoomToken();
}
