/// <summary>
/// 表示客户端连接和比赛过程中显示的房间状态。
/// </summary>
public enum NetworkRoomState
{
    Offline,
    Connecting,
    WaitingPlayers,
    Countdown,
    Playing,
    SuddenDeath,
    Finished,
    MatchPaused,
    Reconnecting,
    ConnectionFailed
}