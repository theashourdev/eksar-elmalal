using System.Diagnostics;
using System.Text;
using EksarElmalal.LoadTest;

// Plays complete games in many rooms at once and reports how long phones wait. See "Performance" in ARCHITECTURE.md.
// It creates real rooms, so point it only at a server of your own.
Console.OutputEncoding = Encoding.UTF8;
if (args.Length != 3 || !Uri.TryCreate(args[0], UriKind.Absolute, out var server)
    || !int.TryParse(args[1], out var roomCount) || roomCount < 1
    || !int.TryParse(args[2], out var phonesPerRoom) || phonesPerRoom is < 2 or > 10)
{
    Console.WriteLine("Usage: dotnet run -c Release --project tests/EksarElmalal.LoadTest -- <address> <rooms> <phones per room, 2 to 10>");
    return 1;
}

var rooms = new Room?[roomCount];
var failures = new List<string>();
var times = new Times();

Console.WriteLine($"Opening {roomCount} rooms with {phonesPerRoom} phones each...");
await Parallel.ForAsync(0, roomCount, new ParallelOptions { MaxDegreeOfParallelism = 10 }, async (i, _) =>
    await Attempt(async () => rooms[i] = await Room.OpenAsync(server, phonesPerRoom)));

Console.WriteLine("Playing...");
var clock = Stopwatch.StartNew();
await Task.WhenAll(rooms.OfType<Room>().Select(room => Attempt(() => room.PlayAsync(times))));
clock.Stop();

Console.WriteLine($"{times.Votes.Count} votes in {clock.Elapsed.TotalSeconds:0.0} s, {failures.Count} failures, {Phone.DroppedConnections} dropped connections");
Report("Vote accepted", times.Votes);
Report("Vote seen on every phone", times.Pushes);
Report("Next question on every phone", times.Rounds);
foreach (var failure in failures.Distinct().Take(5)) Console.WriteLine($"  {failure}");
foreach (var room in rooms.OfType<Room>()) await room.DisposeAsync();
return failures.Count == 0 ? 0 : 2;

async Task Attempt(Func<Task> action)
{
    try
    {
        await action();
    }
    catch (Exception e)
    {
        lock (failures) failures.Add($"{e.GetType().Name}: {e.Message}");
    }
}

static void Report(string name, IReadOnlyCollection<double> milliseconds)
{
    if (milliseconds.Count == 0) return;
    var sorted = milliseconds.Order().ToArray();
    Console.WriteLine($"  {name,-30} median {At(0.5),5:0} ms   95% {At(0.95),5:0} ms   slowest {sorted[^1],5:0} ms");

    double At(double share) => sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * share))];
}
