using EksarElmalal.Domain.Common;

namespace EksarElmalal.Domain.Sessions;

public sealed class Player
{
    private Player() { }

    internal Player(string nickname, byte seat, long controllerVisitorId, byte firstRoundNo, DateTimeOffset now)
    {
        PublicId = PublicId.New();
        Nickname = nickname;
        Seat = seat;
        ControllerVisitorId = controllerVisitorId;
        FirstRoundNo = firstRoundNo;
        JoinedAt = now;
    }

    public long Id { get; private set; }
    public PublicId PublicId { get; private set; }
    public long SessionId { get; private set; }

    /// <summary>The device acting for this player. One device controls several players in Pass &amp; Play.</summary>
    public long ControllerVisitorId { get; private set; }

    public byte Seat { get; private set; }
    public string Nickname { get; private set; } = "";
    public PlayerStatus Status { get; internal set; } = PlayerStatus.Active;

    /// <summary>Someone who joins during a game plays from the next round.</summary>
    public byte FirstRoundNo { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public bool IsActive => Status == PlayerStatus.Active;
}
