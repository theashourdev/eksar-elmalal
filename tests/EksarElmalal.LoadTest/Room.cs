using System.Collections.Concurrent;
using System.Diagnostics;
using EksarElmalal.Contracts.Sessions;

namespace EksarElmalal.LoadTest;

internal sealed class Times
{
    public ConcurrentBag<double> Votes { get; } = [];
    public ConcurrentBag<double> Pushes { get; } = [];
    public ConcurrentBag<double> Rounds { get; } = [];
}

/// <summary>One group of friends, each with their own phone.</summary>
internal sealed class Room(IReadOnlyList<Phone> phones) : IAsyncDisposable
{
    // A quick group: everyone has voted within a few seconds of seeing the question.
    private const int MaxPauseMs = 4000;

    public static async Task<Room> OpenAsync(Uri server, int size)
    {
        var phones = new List<Phone> { await Phone.HostAsync(server) };
        while (phones.Count < size) phones.Add(await Phone.JoinAsync(server, phones[0].Code, phones.Count + 1));
        return new Room(phones);
    }

    public async Task PlayAsync(Times times)
    {
        var host = phones[0];
        var state = await host.SendAsync("/start", new { });
        while (state.Phase == "playing")
        {
            var round = state.Round!;
            if (!round.IsRevealed)
            {
                await Task.WhenAll(phones.Select(p => VoteAsync(p, round, times)));
                await EveryoneSees(s => s.Round is { IsRevealed: true } r && r.No == round.No);
            }

            var started = Stopwatch.GetTimestamp();
            state = await host.SendAsync("/next", new RoundRequest(round.No));
            if (state.Phase != "playing") return;
            await EveryoneSees(s => s.Round?.No > round.No);
            times.Rounds.Add(Since(started));
        }
    }

    private async Task VoteAsync(Phone phone, RoundState round, Times times)
    {
        await Task.Delay(Random.Shared.Next(MaxPauseMs));
        var started = Stopwatch.GetTimestamp();
        var seen = EveryoneSees(s => s.Round is { } r && (r.No > round.No || (r.No == round.No && !r.PendingVoterIds.Contains(phone.PlayerId))));
        await phone.SendAsync("/votes", round.Type == "whoAmongYou"
            ? new VoteRequest(round.No, phone.PlayerId, round.CandidateIds[Random.Shared.Next(round.CandidateIds.Count)], null)
            : new VoteRequest(round.No, phone.PlayerId, null, Random.Shared.Next(2)));
        times.Votes.Add(Since(started));
        await seen;
        times.Pushes.Add(Since(started));
    }

    private Task EveryoneSees(Func<SessionState, bool> condition) => Task.WhenAll(phones.Select(p => p.UntilAsync(condition)));

    private static double Since(long started) => Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    public async ValueTask DisposeAsync()
    {
        foreach (var phone in phones) await phone.DisposeAsync();
    }
}
