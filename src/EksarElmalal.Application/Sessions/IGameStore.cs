using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Domain.Visitors;

namespace EksarElmalal.Application.Sessions;

/// <summary>Loads and saves games. Objects it returns are tracked until <see cref="SaveAsync"/>.</summary>
public interface IGameStore
{
    Task<Visitor?> FindVisitorAsync(PublicId id, CancellationToken ct);
    Task<Visitor> AddVisitorAsync(DateTimeOffset now, CancellationToken ct);

    /// <summary>The newest session with this code that the visitor ever joined, whether or not it is over.</summary>
    Task<Session?> FindSessionAsync(string roomCode, long visitorId, CancellationToken ct);

    Task<Session?> FindSessionAsync(PublicId id, CancellationToken ct);

    /// <summary>The unfinished session with this code, whoever is in it.</summary>
    Task<Session?> FindOpenSessionAsync(string roomCode, CancellationToken ct);

    /// <summary>The room code of the visitor's most recent unfinished session.</summary>
    Task<string?> FindOpenRoomAsync(long visitorId, CancellationToken ct);

    /// <returns>False if another active session already uses the room code.</returns>
    Task<bool> TryAddSessionAsync(Session session, CancellationToken ct);

    /// <summary>The bank, with the last time any of these visitors was asked each question.</summary>
    Task<IReadOnlyList<DeckCandidate>> GetDeckCandidatesAsync(IReadOnlyCollection<long> visitorIds, CancellationToken ct);

    Task MarkSeenAsync(long questionId, IReadOnlyCollection<long> visitorIds, DateTimeOffset now, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}
