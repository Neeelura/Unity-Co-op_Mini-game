/// <summary>
/// 表示客户端进入正式比赛前所处的房间阶段
/// </summary>
public enum NetworkRoomState
{
    Offline,
    Connecting,
    WaitingPlayers,
    Countdown,
    MatchPaused,
    Reconnecting,
    ConnectionFailed
}