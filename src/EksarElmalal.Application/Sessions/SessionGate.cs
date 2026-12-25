namespace EksarElmalal.Application.Sessions;

/// <summary>
/// Runs commands for one room one at a time. A fixed set of locks is shared by hash, so nothing has to be cleaned up;
/// two rooms occasionally sharing a lock only costs a short wait.
/// </summary>
public sealed class SessionGate
{
    private readonly SemaphoreSlim[] _locks = [.. Enumerable.Range(0, 256).Select(_ => new SemaphoreSlim(1, 1))];

    public async Task<IDisposable> EnterAsync(string roomCode, CancellationToken ct)
    {
        var semaphore = _locks[(uint)roomCode.GetHashCode(StringComparison.Ordinal) % _locks.Length];
        await semaphore.WaitAsync(ct);
        return new Releaser(semaphore);
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        public void Dispose() => semaphore.Release();
    }
}
