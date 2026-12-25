using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Domain.Common;

namespace EksarElmalal.Application.Sessions;

/// <summary>
/// Pushes to connected devices. Calls return at once, so one slow phone cannot hold up a room.
/// Anything that arrives late or out of order is sorted out by the state's version.
/// </summary>
public interface IRoomNotifier
{
    void StateChanged(PublicId session, SessionState state);
    void Removed(PublicId session, IReadOnlyList<string> connectionIds);
}
