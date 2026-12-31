using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 在正式 UI 中显示连接状态和本地玩家身份
/// </summary>
public class RoomStatusPanel : MonoBehaviour
{
    [SerializeField] private NetworkManager networkManager;
    [SerializeField] private NetworkRoom networkRoom;

    [SerializeField] private Text txtStatus;
    [SerializeField] private Text txtPlayerSlot;

    private NetworkRoomState _lastState;
    private PlayerSlot _lastSlot;
    private string _lastError;
    private bool _initialized;

    private void Update()
    {
        NetworkRoomState state = networkRoom.ClientState;
        PlayerSlot slot = GetLocalPlayerSlot();
        string error = networkRoom.LastConnectionError;

        // 状态没有变化时不重复修改 Text，避免无意义的每帧 UI 刷新
        if (_initialized && state == _lastState && slot == _lastSlot && error == _lastError)
            return;

        _initialized = true;
        _lastState = state;
        _lastSlot = slot;
        _lastError = error;

        Refresh(state, slot, error);
    }

    private PlayerSlot GetLocalPlayerSlot()
    {
        if (!networkManager.IsConnectedClient)
            return PlayerSlot.None;

        NetworkObject playerObject = networkManager.LocalClient.PlayerObject;
        if (playerObject == null)
            return PlayerSlot.None;

        NetworkPlayer networkPlayer = playerObject.GetComponent<NetworkPlayer>();
        return networkPlayer == null ? PlayerSlot.None : networkPlayer.Slot;
    }

    private void Refresh(NetworkRoomState state, PlayerSlot slot, string error)
    {
        txtStatus.text = state switch
        {
            NetworkRoomState.Connecting => "Connecting",
            NetworkRoomState.WaitingPlayers => "Waiting for player",
            NetworkRoomState.Countdown => "Starting",
            NetworkRoomState.Playing => "Playing",
            NetworkRoomState.SuddenDeath => "Sudden death",
            NetworkRoomState.Finished => "Finished",
            NetworkRoomState.MatchPaused => "Match paused - reconnecting",
            NetworkRoomState.Reconnecting => "Reconnecting",
            NetworkRoomState.ConnectionFailed => string.IsNullOrEmpty(error) ? "Connection failed" : error,
            _ => string.IsNullOrEmpty(error) ? "Offline" : error
        };

        txtPlayerSlot.text = slot switch
        {
            PlayerSlot.Player1 => "Player 1",
            PlayerSlot.Player2 => "Player 2",
            _ => string.Empty
        };
    }
}