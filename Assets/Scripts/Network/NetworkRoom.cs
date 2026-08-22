using System.Collections.Generic;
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

    private readonly NetworkVariable<MatchPhase> _matchPhase = new(MatchPhase.Waiting);
    private readonly NetworkVariable<int> _player1Score = new();
    private readonly NetworkVariable<int> _player2Score = new();
    private readonly NetworkVariable<int> _remainingSeconds = new();
    private readonly NetworkVariable<PlayerSlot> _winner = new(PlayerSlot.None);


    private readonly Dictionary<ulong, PlayerSlot> _slots = new();

    public NetworkRoomState ClientState { get; private set; } = NetworkRoomState.Offline;
    public string LastConnectionError { get; private set; } = string.Empty;
    public MatchPhase MatchPhase => _matchPhase.Value;
    public int Player1Score => _player1Score.Value;
    public int Player2Score => _player2Score.Value;
    public int RemainingSeconds => _remainingSeconds.Value;
    public PlayerSlot Winner => _winner.Value;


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
        if (IsServer && IsSpawned)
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

        PlayerSlot slot = GetFreeSlot();
        bool approved = slot != PlayerSlot.None;

        if (approved)
        {
            _slots[request.ClientNetworkId] = slot;

            // NGO 会按审批结果直接在对应出生点创建玩家对象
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
        if (!networkManager.IsServer || clientId == NetworkManager.ServerClientId)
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

        // 网络对象创建完成后，再交给比赛模块登记运行时玩家
        networkPlayer.ConfigureServer(slot, spawnPoint);
        matchController.RegisterPlayer(networkPlayer.Player);

        // 两名玩家都完成连接后，由服务器通知所有客户端进入开始阶段
        _serverState.Value = _slots.Count >= 2 ? NetworkRoomState.Countdown : NetworkRoomState.WaitingPlayers;
    }

    private PlayerSlot GetFreeSlot()
    {
        // 首个客户端成为 Player1，第二个成为 Player2
        if (!_slots.ContainsValue(PlayerSlot.Player1))
            return PlayerSlot.Player1;

        if (!_slots.ContainsValue(PlayerSlot.Player2))
            return PlayerSlot.Player2;

        return PlayerSlot.None;
    }

    private void HandleDisconnected(ulong clientId)
    {
        if (networkManager.IsServer)
        {
            if (_slots.TryGetValue(clientId, out PlayerSlot slot))
            {
                matchController.UnregisterPlayer(slot);
                _slots.Remove(clientId);

                if (IsSpawned)
                    _serverState.Value = NetworkRoomState.WaitingPlayers;
            }

            return;
        }

        // 连接审批失败时，服务器填写的 Reason 会出现在这里
        LastConnectionError = networkManager.DisconnectReason;
        SetClientState(NetworkRoomState.Offline);
    }

    public void BeginConnecting()
    {
        LastConnectionError = string.Empty;
        SetClientState(NetworkRoomState.Connecting);
    }

    public void ConnectionStartFailed()
    {
        LastConnectionError = "Failed to start connection.";
        SetClientState(NetworkRoomState.Offline);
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
            matchController.EnterMatch();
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
        _matchPhase.Value = matchController.Phase;
        _player1Score.Value = matchController.Player1Score;
        _player2Score.Value = matchController.Player2Score;
        _remainingSeconds.Value = Mathf.CeilToInt(matchController.CountdownTimer);
        _winner.Value = matchController.Winner;
    }


    private NetworkObject GetPlayerPrefab(PlayerSlot slot)
    {
        return slot == PlayerSlot.Player1 ? player1Prefab : player2Prefab;
    }

    private Transform GetSpawnPoint(PlayerSlot slot)
    {
        return slot == PlayerSlot.Player1 ? player1SpawnPoint : player2SpawnPoint;
    }
}