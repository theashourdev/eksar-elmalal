using System.Collections.Concurrent;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Sessions;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Application.Sessions;

/// <summary>A room that needs attention although nobody sent a command.</summary>
public sealed record DueRoom(PublicId SessionId, string RoomCode);

/// <summary>
/// Knows which devices are connected to each multi-device room, and when a room needs attention.
/// Only in memory: after a restart, devices reconnect and fill it again within seconds.
/// </summary>
public sealed class RoomRegistry(TimeProvider clock, IOptions<GameLimits> options)
{
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(10);

    private readonly TimeSpan _grace = TimeSpan.FromSeconds(options.Value.DisconnectGraceSeconds);
    private readonly TimeSpan _hostHandover = TimeSpan.FromSeconds(options.Value.HostHandoverSeconds);
    private readonly ConcurrentDictionary<PublicId, Room> _rooms = new();
    private long _lastVersion;

    /// <summary>
    /// Always increasing, also across restarts because it starts from the clock. Clients use it to ignore
    /// a state that arrives after a newer one.
    /// </summary>
    public long NextVersion()
    {
        while (true)
        {
            var last = Volatile.Read(ref _lastVersion);
            var next = Math.Max(last + 1, clock.GetUtcNow().ToUnixTimeMilliseconds());
            if (Interlocked.CompareExchange(ref _lastVersion, next, last) == last) return next;
        }
    }

    public void Connect(PublicId session, string roomCode, long visitorId, string connectionId)
    {
        var room = GetRoom(session, roomCode);
        lock (room)
        {
            room.Connections[connectionId] = visitorId;
            room.AwaySince.Remove(visitorId);
        }
    }

    public void Disconnect(PublicId session, string connectionId)
    {
        if (!_rooms.TryGetValue(session, out var room)) return;
        lock (room)
        {
            if (room.Connections.Remove(connectionId, out var visitorId) && !room.Connections.ContainsValue(visitorId))
                room.AwaySince[visitorId] = clock.GetUtcNow();
        }
    }

    /// <summary>
    /// A short drop still counts as connected, and so does a device that has not had time to connect yet:
    /// one that just joined, or any device right after a server restart.
    /// </summary>
    public bool IsConnected(PublicId session, long visitorId)
    {
        if (!_rooms.TryGetValue(session, out var room)) return true;
        lock (room) return IsConnected(room, visitorId);
    }

    /// <summary>Whether the host has been gone long enough for someone else to take over.</summary>
    public bool IsHostGone(PublicId session, long hostVisitorId)
    {
        if (!_rooms.TryGetValue(session, out var room)) return false;
        lock (room) return IsGoneFor(room, hostVisitorId, _hostHandover);
    }

    /// <summary>Records what was just sent to players, so <see cref="GetDueRooms"/> can tell when it goes out of date.</summary>
    public void Published(Session session)
    {
        if (session.IsOver)
        {
            _rooms.TryRemove(session.PublicId, out _);
            return;
        }

        var room = GetRoom(session.PublicId, session.RoomCode);
        lock (room)
        {
            room.HostVisitorId = session.Host!.ControllerVisitorId;
            room.VotingEndsAt = session.CurrentRound is { Status: RoundStatus.Voting } round ? round.VotingEndsAt : null;
            room.Published = session.Players.Where(p => p.IsActive).Select(p => p.ControllerVisitorId).Distinct()
                .ToDictionary(id => id, id => IsConnected(room, id));
        }
    }

    /// <summary>Drops a device that no longer has a player in the room.</summary>
    /// <returns>Its open connections.</returns>
    public IReadOnlyList<string> Remove(PublicId session, long visitorId)
    {
        if (!_rooms.TryGetValue(session, out var room)) return [];
        lock (room)
        {
            var connections = room.Connections.Where(c => c.Value == visitorId).Select(c => c.Key).ToList();
            foreach (var connection in connections) room.Connections.Remove(connection);
            room.AwaySince.Remove(visitorId);
            return connections;
        }
    }

    /// <summary>
    /// Rooms where time ran out, someone's connection status changed, or the host has been gone too long.
    /// Rooms with nobody connected wait until someone returns.
    /// </summary>
    public IReadOnlyList<DueRoom> GetDueRooms()
    {
        var due = new List<DueRoom>();
        foreach (var (session, room) in _rooms)
        {
            lock (room)
            {
                if (room.Connections.Count == 0)
                {
                    var lastSeen = room.AwaySince.Values.Append(room.CreatedAt).Max();
                    if (clock.GetUtcNow() - lastSeen > ForgetAfter) _rooms.TryRemove(session, out _);
                    continue;
                }

                var isDue = room.VotingEndsAt <= clock.GetUtcNow()
                    || room.Published.Any(p => p.Value != IsConnected(room, p.Key))
                    || (IsGoneFor(room, room.HostVisitorId, _hostHandover)
                        && room.Published.Keys.Any(id => id != room.HostVisitorId && IsConnected(room, id)));
                if (isDue) due.Add(new DueRoom(session, room.RoomCode));
            }
        }

        return due;
    }

    private Room GetRoom(PublicId session, string roomCode) =>
        _rooms.GetOrAdd(session, _ => new Room(roomCode, clock.GetUtcNow()));

    private bool IsConnected(Room room, long visitorId) => !IsGoneFor(room, visitorId, _grace);

    private bool IsGoneFor(Room room, long visitorId, TimeSpan duration)
    {
        if (room.Connections.ContainsValue(visitorId)) return false;
        if (!room.AwaySince.TryGetValue(visitorId, out var since))
            room.AwaySince[visitorId] = since = clock.GetUtcNow();
        return clock.GetUtcNow() - since >= duration;
    }

    private sealed class Room(string roomCode, DateTimeOffset createdAt)
    {
        public string RoomCode { get; } = roomCode;
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public Dictionary<string, long> Connections { get; } = [];
        public Dictionary<long, DateTimeOffset> AwaySince { get; } = [];
        public long HostVisitorId { get; set; }
        public DateTimeOffset? VotingEndsAt { get; set; }
        public Dictionary<long, bool> Published { get; set; } = [];
    }
}
