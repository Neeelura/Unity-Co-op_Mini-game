using System;
using System.Collections.Generic;
using System.Text;

using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 管理房间连接、Player1/Player2 槽位分配以及网络玩家的注册和移除
/// </summary>
public class NetworkRoom : NetworkBehaviour
{
    public NetworkManager networkManager;
    public MatchController matchController;

    [Header("Player Prefabs")]
    public NetworkObject player1Prefab;
    public NetworkObject player2Prefab;

    [Header("Spawn Points")]
    public Transform player1SpawnPoint;
    public Transform player2SpawnPoint;

    private readonly NetworkVariable<NetworkRoomState> _serverState = 
        new(NetworkRoomState.WaitingPlayers,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<uint> _matchId = new();
    private readonly NetworkVariable<MatchPhase> _matchPhase = new(MatchPhase.Waiting);
    private readonly NetworkVariable<int> _player1Score = new();
    private readonly NetworkVariable<int> _player2Score = new();
    private readonly NetworkVariable<int> _remainingSeconds = new();
    private readonly NetworkVariable<PlayerSlot> _winner = new(PlayerSlot.None);
    private readonly NetworkVariable<bool> _canMove = new();



    private readonly Dictionary<ulong, PlayerSlot> _slots = new();
    private readonly Dictionary<PlayerSlot, string> _reconnectTokens = new();
    private readonly Dictionary<PlayerSlot, float> _reconnectDeadlines = new();
    private readonly HashSet<ulong> _reconnectingClients = new();

    private const float ReconnectTimeoutSeconds = 60f;

    private MatchPhase _lastSyncedMatchPhase = MatchPhase.Waiting;

    public NetworkRoomState ClientState { get; private set; } = NetworkRoomState.Offline;
    public string LastConnectionError { get; private set; } = string.Empty;
    public uint MatchId => _matchId.Value;
    public MatchPhase MatchPhase => _matchPhase.Value;
    public int Player1Score => _player1Score.Value;
    public int Player2Score => _player2Score.Value;
    public int RemainingSeconds => _remainingSeconds.Value;
    public PlayerSlot Winner => _winner.Value;
    public bool CanMove => _canMove.Value;



    private void Awake()
    {
        // 连接审批由服务器决定是否接纳客户端以及使用哪个玩家预制体
        networkManager.NetworkConfig.ConnectionApproval = true;
        networkManager.ConnectionApprovalCallback += ApproveConnection;

        networkManager.OnClientConnectedCallback += HandleConnected;
        networkManager.OnClientDisconnectCallback += HandleDisconnected;
    }

    public override void OnNetworkSpawn()
    {
        _serverState.OnValueChanged += HandleServerStateChanged;

        if (IsServer)
        {
            _serverState.Value = NetworkRoomState.WaitingPlayers;
            _lastSyncedMatchPhase = matchController.Phase;
            SyncMatchState();
        }

        // Connecting 是客户端本地状态；连接后改为服务器同步下来的房间阶段
        if (IsClient)
            SetClientState(_serverState.Value);
    }

    public override void OnNetworkDespawn()
    {
        _serverState.OnValueChanged -= HandleServerStateChanged;

        if (IsClient)
            SetClientState(NetworkRoomState.Offline);
    }

    private void OnDestroy()
    {
        if (networkManager == null)
            return;

        networkManager.ConnectionApprovalCallback -= ApproveConnection;
        networkManager.OnClientConnectedCallback -= HandleConnected;
        networkManager.OnClientDisconnectCallback -= HandleDisconnected;
    }

private void Update()
    {
        if (!IsServer || !IsSpawned)
            return;

        ExpireReconnectReservations();
        SyncMatchState();
    }


private void ApproveConnection(
        NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        // Dedicated Server 也会经过连接审批，但它不占用玩家槽位或创建 PlayerObject。
        if (request.ClientNetworkId == NetworkManager.ServerClientId)
        {
            response.Approved = true;
            response.CreatePlayerObject = false;
            response.Pending = false;
            response.Reason = string.Empty;
            return;
        }

        ExpireReconnectReservations();

        string reconnectToken = ReadReconnectToken(request.Payload);
        PlayerSlot slot = FindReservedSlot(reconnectToken);
        bool isReconnect = slot != PlayerSlot.None;

        if (!isReconnect)
            slot = GetFreeSlot();

        bool approved = slot != PlayerSlot.None;

        if (approved)
        {
            if (string.IsNullOrEmpty(reconnectToken))
                reconnectToken = Guid.NewGuid().ToString("N");

            _slots[request.ClientNetworkId] = slot;
            _reconnectTokens[slot] = reconnectToken;

            if (isReconnect)
                _reconnectingClients.Add(request.ClientNetworkId);

            Transform spawnPoint = GetSpawnPoint(slot);
            response.PlayerPrefabHash = GetPlayerPrefab(slot).PrefabIdHash;
            response.Position = spawnPoint.position;
            response.Rotation = spawnPoint.rotation;
        }

        response.Approved = approved;
        response.CreatePlayerObject = approved;
        response.Pending = false;
        response.Reason = approved ? string.Empty : "Room is full.";
    }

private void HandleConnected(ulong clientId)
    {
        if (!networkManager.IsServer)
            return;

        if (clientId == NetworkManager.ServerClientId)
            return;

        if (!_slots.TryGetValue(clientId, out PlayerSlot slot))
        {
            Debug.LogError($"[NetworkRoom] Client {clientId} connected without an assigned slot.");
            return;
        }

        if (!networkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
            client.PlayerObject == null ||
            !client.PlayerObject.TryGetComponent(out NetworkPlayer networkPlayer))
        {
            Debug.LogError($"[NetworkRoom] Client {clientId} connected without a valid NetworkPlayer.");
            return;
        }

        Transform spawnPoint = GetSpawnPoint(slot);
        bool isReconnect = _reconnectingClients.Remove(clientId);
        _reconnectDeadlines.Remove(slot);

        networkPlayer.ConfigureServer(slot, spawnPoint);
        matchController.RegisterPlayer(networkPlayer.Player);

        if (isReconnect)
            matchController.ResumeAfterReconnect();

        _serverState.Value = GetRoomState();
    }

private PlayerSlot GetFreeSlot()
    {
        // 首个客户端成为 Player1，第二个成为 Player2；断线预留期间不复用槽位
        if (!_slots.ContainsValue(PlayerSlot.Player1) &&
            !_reconnectDeadlines.ContainsKey(PlayerSlot.Player1))
            return PlayerSlot.Player1;

        if (!_slots.ContainsValue(PlayerSlot.Player2) &&
            !_reconnectDeadlines.ContainsKey(PlayerSlot.Player2))
            return PlayerSlot.Player2;

        return PlayerSlot.None;
    }

private void HandleDisconnected(ulong clientId)
    {
        if (!networkManager.IsServer)
            return;

        if (_slots.TryGetValue(clientId, out PlayerSlot slot))
        {
            _slots.Remove(clientId);
            _reconnectDeadlines[slot] = Time.unscaledTime + ReconnectTimeoutSeconds;

            if (matchController.IsActive)
            {
                matchController.PauseForDisconnect();
                _serverState.Value = NetworkRoomState.MatchPaused;
            }
            else
            {
                _serverState.Value = NetworkRoomState.Reconnecting;
            }
        }
    }

    public void BeginConnecting()
    {
        LastConnectionError = string.Empty;
        SetClientState(NetworkRoomState.Connecting);
    }


    public void ConnectionSucceeded()
    {
        LastConnectionError = string.Empty;
        SetClientState(_serverState.Value);
    }

    public void BeginReconnecting()
    {
        LastConnectionError = "Reconnecting...";
        SetClientState(NetworkRoomState.Reconnecting);
    }

    public void ReconnectTimedOut()
    {
        LastConnectionError = "Reconnect timed out.";
        SetClientState(NetworkRoomState.ConnectionFailed);
    }

    public void ConnectionFailed(string reason)
    {
        LastConnectionError = string.IsNullOrEmpty(reason) ? "Connection failed." : reason;
        SetClientState(NetworkRoomState.ConnectionFailed);
    }


    public void RequestRestart()
    {
        if (IsClient && IsSpawned)
            RequestRestartServerRpc();
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestRestartServerRpc()
    {
        if (_slots.Count == 2 && matchController.Phase == MatchPhase.Finished)
            matchController.BeginMatchCountdown();
    }



    private void HandleServerStateChanged(NetworkRoomState previous, NetworkRoomState current)
    {
        if (IsClient)
            SetClientState(current);
    }

    private void SetClientState(NetworkRoomState state)
    {
        ClientState = state;
    }

private void SyncMatchState()
    {
        MatchPhase currentPhase = matchController.Phase;
        if (currentPhase == MatchPhase.Countdown &&
            _lastSyncedMatchPhase != MatchPhase.Countdown)
            _matchId.Value++;

        _lastSyncedMatchPhase = currentPhase;
        _matchPhase.Value = currentPhase;
        _player1Score.Value = matchController.Player1Score;
        _player2Score.Value = matchController.Player2Score;
        _remainingSeconds.Value = Mathf.CeilToInt(matchController.DisplaySeconds);
        _winner.Value = matchController.Winner;
        _canMove.Value = matchController.CanPlayersMove;

        NetworkRoomState roomState = GetRoomState();
        bool connectionFailureResult =
            _serverState.Value == NetworkRoomState.ConnectionFailed &&
            currentPhase == MatchPhase.Finished;

        if (!connectionFailureResult && _serverState.Value != roomState)
            _serverState.Value = roomState;
    }
    private string ReadReconnectToken(byte[] payload)
    {
        return payload == null || payload.Length == 0
            ? string.Empty
            : Encoding.UTF8.GetString(payload);
    }

    private PlayerSlot FindReservedSlot(string token)
    {
        if (string.IsNullOrEmpty(token))
            return PlayerSlot.None;

        foreach (var pair in _reconnectTokens)
        {
            if (_reconnectDeadlines.ContainsKey(pair.Key) && pair.Value == token)
                return pair.Key;
        }

        return PlayerSlot.None;
    }

    private void ExpireReconnectReservations()
    {
        PlayerSlot expiredSlot = PlayerSlot.None;

        foreach (var pair in _reconnectDeadlines)
        {
            if (Time.unscaledTime >= pair.Value)
            {
                expiredSlot = pair.Key;
                break;
            }
        }

        if (expiredSlot == PlayerSlot.None)
            return;

        _reconnectDeadlines.Remove(expiredSlot);
        _reconnectTokens.Remove(expiredSlot);

        if (matchController.IsActive)
        {
            matchController.EndMatchByDisconnect(expiredSlot);
            _serverState.Value = NetworkRoomState.ConnectionFailed;
        }
        else
        {
            _serverState.Value = NetworkRoomState.WaitingPlayers;
        }
    }

private NetworkRoomState GetRoomState()
    {
        if (matchController.IsPaused)
            return NetworkRoomState.MatchPaused;

        if (_reconnectDeadlines.Count > 0)
            return NetworkRoomState.Reconnecting;

        return matchController.Phase switch
        {
            MatchPhase.Countdown => NetworkRoomState.Countdown,
            MatchPhase.Playing => matchController.CanPlayersMove
                ? NetworkRoomState.Playing
                : NetworkRoomState.Countdown,
            MatchPhase.SuddenDeath => matchController.CanPlayersMove
                ? NetworkRoomState.SuddenDeath
                : NetworkRoomState.Countdown,
            MatchPhase.Finished => NetworkRoomState.Finished,
            _ => NetworkRoomState.WaitingPlayers
        };
    }



    private NetworkObject GetPlayerPrefab(PlayerSlot slot)
    {
        return slot == PlayerSlot.Player1 ? player1Prefab : player2Prefab;
    }

    private Transform GetSpawnPoint(PlayerSlot slot)
    {
        return slot == PlayerSlot.Player1 ? player1SpawnPoint : player2SpawnPoint;
    }


public bool TryCaptureTarget(PlayerSlot playerSlot, uint matchId, int targetId)
    {
        if (!IsServer || !IsSpawned || matchId != _matchId.Value ||
            !_canMove.Value || playerSlot == PlayerSlot.None)
            return false;

        return matchController.TryCaptureTarget(playerSlot, targetId);
    }
}