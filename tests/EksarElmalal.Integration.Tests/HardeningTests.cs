using System.Net;
using System.Net.Http.Json;
using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Visitors;
using EksarElmalal.Infrastructure.Cleanup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EksarElmalal.Integration.Tests;

/// <summary>Headers, rate limits, proxies, hotspot mode and cleanup.</summary>
[Collection(GameAppCollection.Name)]
public class HardeningTests(GameApp app)
{
    [Theory]
    [InlineData("/")]
    [InlineData("/new")]
    [InlineData("/nothing-here")]
    [InlineData("/css/site.css")]
    [InlineData("/api/rooms/ABC123")]
    public async Task Every_response_has_the_security_headers(string path)
    {
        var response = await Phone.NewClient(app).GetAsync(path);
        var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'none'", policy);
        Assert.DoesNotContain("unsafe", policy);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Equal(path != "/", response.Headers.Contains("X-Robots-Tag"));
    }

    [Fact]
    public async Task Pages_have_nothing_the_policy_would_block()
    {
        var phone = await Phone.Host(app, "منى");
        foreach (var path in new[] { "/", "/new", "/questions", "/questions/new", $"/r/{phone.Code}" })
        {
            var html = await phone.Client.GetStringAsync(path);
            Assert.DoesNotContain(" style=", html);
            Assert.DoesNotContain("<style", html);
            Assert.DoesNotMatch("<script(?![^>]*(src=|application/json))", html);
            Assert.DoesNotMatch(" on[a-z]+=\"", html);
        }
    }

    [Fact]
    public async Task Every_cookie_is_secure_and_hidden_from_scripts()
    {
        var response = await Phone.SubmitForm(Phone.NewClient(app), "منى", "Friends", "Light");
        var form = await Phone.NewClient(app).GetAsync("/new");
        var cookies = response.Headers.GetValues("Set-Cookie").Concat(form.Headers.GetValues("Set-Cookie")).ToList();
        Assert.True(cookies.Count >= 2);
        Assert.All(cookies, c =>
        {
            Assert.Contains("secure", c, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("httponly", c, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task Failed_pages_explain_themselves_and_keep_their_status()
    {
        var client = Phone.NewClient(app);
        var missing = await client.GetAsync("/nothing-here");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("الصفحة مش موجودة", await missing.Content.ReadAsStringAsync());

        var stale = await client.PostAsync("/new", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        Assert.Contains("الصفحة قدمت", await stale.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Requests_that_are_too_big_are_refused_before_they_are_read()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم");
        var response = await phone.TryPost("/players", new AddPlayerRequest(new string('س', 5000)));
        Assert.False(response.IsSuccessStatusCode);
        Assert.Single((await phone.Get()).Players, p => p.Name == "كريم");
        Assert.Equal(2, (await phone.Get()).Players.Count);
    }

    [Fact]
    public async Task A_flood_from_one_visitor_is_slowed_down_without_touching_others()
    {
        await using var limited = With(("RateLimits:VisitorBurst", "20"), ("RateLimits:VisitorRequestsPerSecond", "1"));
        var noisy = await HostOn(limited, "1.1.1.1");
        var quiet = await HostOn(limited, "1.1.1.1");

        var flood = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => noisy.Client.GetAsync(noisy.Url(""))));
        var refused = flood.First(r => r.StatusCode == HttpStatusCode.TooManyRequests);
        Assert.Contains(flood, r => r.IsSuccessStatusCode);
        Assert.Equal("tooManyRequests", (await refused.Content.ReadFromJsonAsync<ApiError>())!.Code);
        Assert.True(refused.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.OK, (await quiet.Client.GetAsync(quiet.Url(""))).StatusCode);
    }

    [Fact]
    public async Task Guessing_room_codes_stops_working_but_people_already_playing_are_not_affected()
    {
        await using var limited = With(("RateLimits:WrongCodesPerTenMinutes", "5"));
        var host = await HostOn(limited, "2.2.2.2");
        var guesser = ClientOn(limited, "2.2.2.2");

        // The real code can be opened as often as people like.
        for (var i = 0; i < 10; i++) Assert.Equal(HttpStatusCode.OK, (await guesser.GetAsync($"/r/{host.Code}")).StatusCode);
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.NotFound, (await guesser.GetAsync($"/r/ZZZZZ{i}")).StatusCode);

        var blocked = await guesser.GetAsync($"/r/{host.Code}");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Contains("استنى شوية", await blocked.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/r/{host.Code}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ClientOn(limited, "3.3.3.3").GetAsync($"/r/{host.Code}")).StatusCode);
    }

    [Fact]
    public async Task One_address_cannot_create_rooms_without_end()
    {
        await using var limited = With(("RateLimits:AddressCreationsPerTenMinutes", "3"));
        for (var i = 0; i < 3; i++) await HostOn(limited, "4.4.4.4");
        var refused = await Phone.SubmitForm(ClientOn(limited, "4.4.4.4"), "منى", "Friends", "Light");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        await HostOn(limited, "5.5.5.5");
    }

    [Fact]
    public async Task Only_a_trusted_proxy_can_say_where_a_request_came_from()
    {
        await using var limited = With(("RateLimits:AddressCreationsPerTenMinutes", "1"), ("Proxy:Trusted:0", "10.0.0.0/8"));

        // The proxy's own address is shared, so its customers must be told apart by the header.
        Assert.Equal(HttpStatusCode.Redirect, await Create("10.0.0.7", "6.6.6.6"));
        Assert.Equal(HttpStatusCode.Redirect, await Create("10.0.0.7", "6.6.6.7"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Create("10.0.0.7", "6.6.6.6"));

        // Anyone else is counted by their real address, whatever they claim.
        Assert.Equal(HttpStatusCode.Redirect, await Create("7.7.7.7", "8.8.8.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Create("7.7.7.7", "8.8.8.2"));

        async Task<HttpStatusCode> Create(string connection, string forwardedFor)
        {
            var client = ClientOn(limited, connection);
            client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
            return (await Phone.SubmitForm(client, "منى", "Friends", "Light")).StatusCode;
        }
    }

    [Fact]
    public async Task The_frameworks_own_proxy_switch_does_not_believe_a_faked_address()
    {
        await using var limited = With(("RateLimits:AddressCreationsPerTenMinutes", "1"), ("FORWARDEDHEADERS_ENABLED", "true"));
        Assert.Equal(HttpStatusCode.Redirect, await Create("1.2.3.4, 6.6.7.1"));

        // The proxy adds the last address. What comes before it is whatever the client sent.
        Assert.Equal(HttpStatusCode.TooManyRequests, await Create("4.3.2.1, 6.6.7.1"));

        async Task<HttpStatusCode> Create(string forwardedFor)
        {
            var client = ClientOn(limited, "10.0.0.7");
            client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
            return (await Phone.SubmitForm(client, "منى", "Friends", "Light")).StatusCode;
        }
    }

    [Fact]
    public async Task Hotspot_mode_works_over_plain_http_for_the_local_network_only()
    {
        await using var hotspot = With(("Hotspot:Enabled", "true"), ("Hotspot:Address", "192.168.137.1"));
        var guest = ClientOn(hotspot, "192.168.137.20", "http://192.168.137.1");
        var created = await Phone.SubmitForm(guest, "منى", "Friends", "Light");
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        Assert.StartsWith("/r/", created.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync(created.Headers.Location)).StatusCode);

        var laptop = await ClientOn(hotspot, "127.0.0.1", "http://localhost").GetAsync("/");
        Assert.StartsWith("http://192.168.137.1:", laptop.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Forbidden, (await ClientOn(hotspot, "8.8.8.8", "http://192.168.137.1").GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task Without_hotspot_mode_plain_http_is_sent_to_https()
    {
        await using var site = With(("https_port", "443"));
        var response = await ClientOn(site, "9.9.9.9", "http://localhost").GetAsync("/new");
        Assert.Equal("https://localhost/new", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Cleanup_closes_idle_rooms_and_leaves_active_ones()
    {
        var idleLobby = await Phone.StartGame(app, "منى", "كريم");
        var idleGame = await Phone.StartGame(app, "منى", "كريم");
        await idleGame.Post("/start");
        var slowGame = await Phone.StartGame(app, "منى", "كريم");
        await slowGame.Post("/start");
        await Backdate(idleLobby.Code, 3);
        await Backdate(idleGame.Code, 7);
        await Backdate(slowGame.Code, 3);

        await CleanUp();

        Assert.Equal("abandoned", (await idleLobby.Get()).Phase);
        Assert.Equal("abandoned", (await idleGame.Get()).Phase);
        Assert.Equal("playing", (await slowGame.Get()).Phase);

        Task Backdate(string code, int hours) => app.WithDb(db => db.Sessions.Where(s => s.RoomCode == code)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastActivityAt, DateTimeOffset.UtcNow.AddHours(-hours))));
    }

    [Fact]
    public async Task Cleanup_deletes_votes_after_a_day_and_the_rest_after_a_month_without_changing_the_result()
    {
        var phone = await Phone.StartGame(app, "منى", "كريم", "سارة", "علي");
        var state = await phone.Post("/start");
        while (state.Phase == "playing")
        {
            var round = state.Round!;
            state = round.IsRevealed ? await phone.Post("/next", new RoundRequest(round.No))
                : round.PendingVoterIds.Count > 0 ? await phone.Vote(round, round.PendingVoterIds[0])
                : await phone.Post("/reveal", new RoundRequest(round.No));
        }

        var results = $"/results/{state.ResultsId}";
        var before = await phone.Client.GetStringAsync(results);
        await CleanUp();
        Assert.True(await CountVotes() > 0);

        await EndedAgo(TimeSpan.FromHours(25));
        await CleanUp();
        Assert.Equal(0, await CountVotes());
        Assert.Equal(before, await phone.Client.GetStringAsync(results));

        await EndedAgo(TimeSpan.FromDays(31));
        await CleanUp();
        Assert.Equal(HttpStatusCode.NotFound, (await phone.Client.GetAsync(results)).StatusCode);
        await app.WithDb(async db => Assert.False(await db.Sessions.AnyAsync(s => s.RoomCode == phone.Code)));

        Task EndedAgo(TimeSpan ago) => app.WithDb(db => db.Sessions.Where(s => s.RoomCode == phone.Code)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedAt, DateTimeOffset.UtcNow - ago)));

        async Task<int> CountVotes()
        {
            var count = 0;
            await app.WithDb(async db => count = await db.Votes.CountAsync(v =>
                db.Rounds.Any(r => r.Id == v.RoundId && db.Sessions.Any(s => s.Id == r.SessionId && s.RoomCode == phone.Code))));
            return count;
        }
    }

    [Fact]
    public Task Cleanup_forgets_visitors_only_once_their_cookie_has_expired() => app.WithDb(async db =>
    {
        var gone = new Visitor(DateTimeOffset.UtcNow.AddDays(-201));
        var recent = new Visitor(DateTimeOffset.UtcNow.AddDays(-179));
        db.Visitors.AddRange(gone, recent);
        await db.SaveChangesAsync();
        foreach (var owner in new[] { gone, recent })
            db.Questions.Add(Question.Create(QuestionDraft.Create(QuestionType.YesNo, "سؤال", Vibes.Friends, Boldness.Light, []),
                QuestionSource.Custom, owner.Id, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        var bank = await db.Questions.CountAsync(q => q.OwnerVisitorId == null);

        await CleanUp();

        Assert.Equal([recent.Id], await db.Visitors.Where(v => v.Id == gone.Id || v.Id == recent.Id).Select(v => v.Id).ToListAsync());
        Assert.Equal([recent.Id], await db.Questions.Where(q => q.OwnerVisitorId == gone.Id || q.OwnerVisitorId == recent.Id)
            .Select(q => q.OwnerVisitorId!.Value).ToListAsync());
        Assert.Equal(bank, await db.Questions.CountAsync(q => q.OwnerVisitorId == null));
    });

    [Fact]
    public void Retention_shorter_than_the_cookie_is_refused()
    {
        Assert.True(new CleanupOptions().AreValid());
        Assert.False(new CleanupOptions { KeepVisitorsDays = 180 }.AreValid());
        Assert.False(new CleanupOptions { KeepVotesHours = 0 }.AreValid());
    }

    private async Task CleanUp()
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DataCleanup>().RunAsync();
    }

    /// <summary>The same site and database with other settings. Clients say which address they connect from.</summary>
    private WebApplicationFactory<Program> With(params (string Key, string Value)[] settings) => app.WithWebHostBuilder(builder =>
    {
        foreach (var (key, value) in settings) builder.UseSetting(key, value);
        builder.ConfigureServices(services => services.AddTransient<IStartupFilter, FakeConnection>());
    });

    private static HttpClient ClientOn(WebApplicationFactory<Program> site, string address, string baseAddress = "https://localhost")
    {
        var client = site.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(baseAddress), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(FakeConnection.Header, address);
        return client;
    }

    private static async Task<Phone> HostOn(WebApplicationFactory<Program> site, string address)
    {
        var phone = new Phone(ClientOn(site, address));
        await phone.EnterRoom(await Phone.SubmitForm(phone.Client, "منى", "Friends", "Light", "MultiDevice"));
        return phone;
    }

    /// <summary>The test server has no real connections, so this gives each request the address it asks for.</summary>
    private sealed class FakeConnection : IStartupFilter
    {
        public const string Header = "Test-Address";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => builder =>
        {
            builder.Use((context, following) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[Header].ToString());
                return following();
            });
            next(builder);
        };
    }
}
