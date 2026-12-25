using System.Collections.Concurrent;
using System.Net;
using EksarElmalal.Contracts.Sessions;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace EksarElmalal.Integration.Tests;

/// <summary>Several phones in one room, each with its own cookies and its own live connection.</summary>
[Collection(GameAppCollection.Name)]
public class MultiDeviceTests(GameApp app)
{
    [Fact]
    public async Task Everyone_sees_joins_votes_and_results_without_asking()
    {
        var (phones, live) = await Room("منى", "كريم", "سارة", "علي");
        Assert.Equal(4, (await live[0].Until(s => s.Players.Count == 4)).Players.Count);

        var round = (await StartVoting(phones[0])).Round!;
        foreach (var phone in phones)
        {
            await live[3].Until(s => s.Round?.No == round.No);
            await phone.Vote(round, phone.MyPlayerIds[0]);
        }

        // The last vote reveals by itself, on every phone.
        foreach (var watcher in live)
        {
            var revealed = await watcher.Until(s => s.Round is { IsRevealed: true } r && r.No == round.No);
            Assert.Equal(4, revealed.Round!.VoteCount);
        }

        Assert.All(live, l => Assert.All(l.Seen, s => Assert.True(s.Round is null || s.Round.IsRevealed == (s.Round.Result is not null))));
        Assert.All(live, l => Assert.Equal(l.Seen.Select(s => s.Version).Order(), l.Seen.Select(s => s.Version)));
        await DisposeAll(live);
    }

    [Fact]
    public async Task A_phone_acts_only_for_its_own_player_and_only_the_host_runs_the_game()
    {
        var (phones, live) = await Room("منى", "كريم", "سارة");
        Assert.Equal((HttpStatusCode.Conflict, "notHost"), await Phone.Error(await phones[1].TryPost("/start")));
        var round = (await StartVoting(phones[0])).Round!;

        Assert.Equal((HttpStatusCode.Conflict, "notInRound"),
            await Phone.Error(await phones[1].TryPost("/votes", Phone.Ballot(round, phones[2].MyPlayerIds[0]))));
        foreach (var (path, body) in new (string, object)[]
        {
            ("/reveal", new RoundRequest(round.No)), ("/end", new { }), ("/settings", new SettingsRequest(true)),
            ($"/players/{phones[2].MyPlayerIds[0]}/remove", new { }),
        })
            Assert.Equal((HttpStatusCode.Conflict, "notHost"), await Phone.Error(await phones[1].TryPost(path, body)));
        await DisposeAll(live);
    }

    [Fact]
    public async Task A_dropped_phone_does_not_block_the_round_and_finds_its_place_again()
    {
        var (phones, live) = await Room("منى", "كريم", "سارة");
        var round = (await StartVoting(phones[0])).Round!;
        await live[2].DisposeAsync();
        await phones[0].Vote(round, phones[0].MyPlayerIds[0]);
        await phones[1].Vote(round, phones[1].MyPlayerIds[0]);

        var state = await live[0].Until(s => s.Round!.IsRevealed);
        Assert.Equal(2, state.Round!.VoteCount);
        Assert.False(state.Players.Single(p => p.Name == "سارة").IsConnected);

        await using var back = await Live.Connect(app, phones[2]);
        Assert.Equal(round.No, (await back.Until(_ => true)).Round!.No);
        await live[0].Until(s => s.Players.Single(p => p.Name == "سارة").IsConnected);
        await DisposeAll(live[..2]);
    }

    [Fact]
    public async Task A_quick_reconnect_goes_unnoticed()
    {
        var (phones, live) = await Room("منى", "كريم");
        await live[0].Until(s => s.Players.Count(p => p.IsConnected) == 2);
        await live[1].DisposeAsync();
        await using var back = await Live.Connect(app, phones[1]);
        await Task.Delay(1800);
        Assert.All(live[0].Seen.Where(s => s.Players.Count == 2), s => Assert.All(s.Players, p => Assert.True(p.IsConnected)));
        await live[0].DisposeAsync();
    }

    [Fact]
    public async Task The_next_player_takes_over_when_the_host_is_gone()
    {
        var (phones, live) = await Room("منى", "كريم", "سارة");
        await live[0].DisposeAsync();
        var state = await live[1].Until(s => s.Players.Single(p => p.IsHost).Name == "كريم");
        Assert.True(state.Players.Single(p => p.Name == "منى").IsActive);
        await phones[1].Post("/start");
        Assert.Equal((HttpStatusCode.Conflict, "notHost"), await Phone.Error(await phones[0].TryPost("/end")));
        await DisposeAll(live[1..]);
    }

    [Fact]
    public async Task The_timer_reveals_by_itself()
    {
        var host = await Phone.Host(app, "منى", useTimer: true);
        var guest = await Phone.Join(app, host.Code, "كريم");
        await using var live = await Live.Connect(app, guest);
        await using var hostLive = await Live.Connect(app, host);
        var round = (await StartVoting(host)).Round!;
        Assert.InRange(round.MillisecondsLeft!.Value, 3000, 5000);

        var state = await live.Until(s => s.Round is { IsRevealed: true } r && r.No == round.No);
        Assert.Equal(0, state.Round!.VoteCount);
    }

    [Fact]
    public async Task A_removed_phone_is_cut_off_at_once()
    {
        var (phones, live) = await Room("منى", "كريم", "سارة");
        await phones[0].Post($"/players/{phones[2].MyPlayerIds[0]}/remove");
        await live[2].WaitUntilRemoved();
        var seen = live[2].Seen.Count;

        await phones[0].Post("/start");
        await live[1].Until(s => s.Phase == "playing");
        Assert.Equal(seen, live[2].Seen.Count);
        Assert.Equal(HttpStatusCode.NotFound, (await phones[2].Client.GetAsync(phones[2].Url(""))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await phones[2].TryJoin(phones[0].Code, "اسم تاني")).StatusCode);

        await using var again = await Live.Connect(app, phones[2]);
        await again.WaitUntilRemoved();
        Assert.Empty(again.Seen);
        await DisposeAll(live);
    }

    [Fact]
    public async Task Someone_who_left_returns_to_the_same_seat()
    {
        var (phones, live) = await Room("منى", "كريم", "سارة");
        await StartVoting(phones[0]);
        var seat = phones[2].MyPlayerIds[0];
        await phones[2].Post($"/players/{seat}/remove");

        Assert.Contains("value=\"سارة\"", await phones[2].Client.GetStringAsync($"/r/{phones[0].Code}"));
        Assert.Equal(HttpStatusCode.Redirect, (await phones[2].TryJoin(phones[0].Code, "سارة")).StatusCode);
        Assert.True((await phones[2].Get()).Players.Single(p => p.Id == seat).IsActive);
        await DisposeAll(live);
    }

    [Fact]
    public async Task Two_people_can_share_a_phone_in_a_live_room()
    {
        var (phones, live) = await Room("منى", "كريم");
        await phones[1].Post("/players", new AddPlayerRequest("سارة"));
        Assert.Equal(2, phones[1].MyPlayerIds.Count);
        var round = (await StartVoting(phones[0])).Round!;
        await phones[1].Vote(round, phones[1].MyPlayerIds[0]);
        await phones[1].Vote(round, phones[1].MyPlayerIds[1]);
        await phones[0].Vote(round, phones[0].MyPlayerIds[0]);
        Assert.Equal(3, (await live[0].Until(s => s.Round!.IsRevealed)).Round!.VoteCount);
        await DisposeAll(live);
    }

    [Fact]
    public async Task Strangers_can_neither_watch_nor_enter_a_one_phone_game()
    {
        var shared = await Phone.StartGame(app, "منى", "كريم");
        var stranger = await Phone.Host(app, "غريب");
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync($"/r/{shared.Code}")).StatusCode);

        var room = await Phone.Host(app, "سارة");
        stranger.Code = room.Code;
        await using var live = await Live.Connect(app, stranger);
        await live.WaitUntilRemoved();
        Assert.Empty(live.Seen);
        await Assert.ThrowsAsync<HttpRequestException>(() => Live.Connect(app, new Phone(Phone.NewClient(app)) { Code = room.Code }));
    }

    [Fact]
    public async Task The_way_in_works_by_code_link_and_qr()
    {
        var host = await Phone.Host(app, "منى");
        var guest = Phone.NewClient(app);
        var typed = await guest.GetAsync($"/join?code=%20{host.Code.ToLowerInvariant()}%20");
        Assert.Equal($"/r/{host.Code}", typed.Headers.Location!.OriginalString);
        Assert.Contains("منى", await guest.GetStringAsync($"/r/{host.Code}"));
        Assert.StartsWith("<svg", await guest.GetStringAsync($"/r/{host.Code}/qr.svg"));
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.GetAsync("/join?code=!!")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync("/r/ZZZZZZ")).StatusCode);
    }

    private async Task<(Phone[] Phones, Live[] Live)> Room(params string[] names)
    {
        var phones = new List<Phone> { await Phone.Host(app, names[0]) };
        foreach (var name in names.Skip(1)) phones.Add(await Phone.Join(app, phones[0].Code, name));
        return ([.. phones], await Task.WhenAll(phones.Select(p => Live.Connect(app, p))));
    }

    private static Task<SessionState> StartVoting(Phone host) => host.StartUntilVoting();

    private static async Task DisposeAll(IEnumerable<Live> connections)
    {
        foreach (var connection in connections) await connection.DisposeAsync();
    }

    private sealed class Live : IAsyncDisposable
    {
        private readonly HubConnection _connection;
        private readonly ConcurrentQueue<SessionState> _seen = new();
        private readonly SemaphoreSlim _arrived = new(0);
        private readonly TaskCompletionSource _removed = new();

        private Live(GameApp app, Phone phone)
        {
            _connection = new HubConnectionBuilder().WithUrl($"https://localhost/hubs/game?code={phone.Code}", o =>
            {
                o.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                if (phone.Cookie is { } cookie) o.Headers["Cookie"] = cookie;
            }).Build();
            _connection.On<SessionState>("State", state => { _seen.Enqueue(state); _arrived.Release(); });
            _connection.On("Removed", () => _removed.TrySetResult());
        }

        public IReadOnlyCollection<SessionState> Seen => _seen;

        public static async Task<Live> Connect(GameApp app, Phone phone)
        {
            var live = new Live(app, phone);
            await live._connection.StartAsync();
            return live;
        }

        public Task WaitUntilRemoved() => _removed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        public async Task<SessionState> Until(Func<SessionState, bool> condition)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (true)
            {
                if (_seen.LastOrDefault() is { } last && condition(last)) return last;
                await _arrived.WaitAsync(timeout.Token);
            }
        }

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }
}
