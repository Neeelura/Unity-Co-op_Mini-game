using System.Text;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 管理房间连接、Player1/Player2 槽位分配以及网络玩家的注册和移除
/// </summary>
public class NetworkRoom : NetworkBehaviour
{
    [SerializeField] private NetworkManager networkManager;
    [SerializeField] private MatchController matchController;

    [Header("Player Prefabs")]
    [SerializeField] private NetworkObject player1Prefab;
    [SerializeField] private NetworkObject player2Prefab;

    [Header("Spawn Points")]
    [SerializeField] private Transform player1SpawnPoint;
    [SerializeField] private Transform player2SpawnPoint;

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

    // ClientId 在每次连接时重新分配，Token 在断线预留期间保持不变。
    private sealed class RoomSlot
    {
        public readonly PlayerSlot Id;
        public ulong? ClientId;
        public string Token;
        public float ReservedUntil;
        public bool Connected;

        public RoomSlot(PlayerSlot id) => Id = id;
        public bool IsReserved => ReservedUntil > 0f;
        public bool IsFree => !ClientId.HasValue && !IsReserved;
    }

    private readonly RoomSlot _first = new(PlayerSlot.Player1);
    private readonly RoomSlot _second = new(PlayerSlot.Player2);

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

        response.Approved = false;
        response.CreatePlayerObject = false;
        response.Pending = false;
        string token = ReadReconnectToken(request.Payload);
        RoomSlot slot = FindSlotByToken(token);
        if (slot != null && slot.ClientId.HasValue)
        {
            response.Reason = "Client identity already in use.";
            return;
        }

        if (slot == null)
            slot = _first.IsFree ? _first : _second.IsFree ? _second : null;

        if (slot == null)
        {
            response.Reason = "Room is full.";
            return;
        }

        // 审批先占位，等 PlayerObject 就绪后才视为已连接。
        slot.ClientId = request.ClientNetworkId;
        slot.Token = token;
        Transform spawnPoint = GetSpawnPoint(slot.Id);
        response.Approved = true;
        response.CreatePlayerObject = true;
        response.PlayerPrefabHash = GetPlayerPrefab(slot.Id).PrefabIdHash;
        response.Position = spawnPoint.position;
        response.Rotation = spawnPoint.rotation;
    }

    private RoomSlot FindSlotByToken(string token)
    {
        if (string.IsNullOrEmpty(token))
            return null;

        if (_first.Token == token)
            return _first;

        return _second.Token == token ? _second : null;
    }

    private RoomSlot FindSlot(ulong clientId)
    {
        if (_first.ClientId == clientId)
            return _first;

        return _second.ClientId == clientId ? _second : null;
    }

    private void HandleConnected(ulong clientId)
    {
        if (!networkManager.IsServer || clientId == NetworkManager.ServerClientId)
            return;

        RoomSlot slot = FindSlot(clientId);
        if (slot == null ||
            !networkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
            client.PlayerObject == null ||
            !client.PlayerObject.TryGetComponent(out NetworkPlayer player))
        {
            Debug.LogError($"[NetworkRoom] Invalid player or slot for client {clientId}.");
            networkManager.DisconnectClient(clientId);
            return;
        }

        slot.Connected = true;
        slot.ReservedUntil = 0f;
        player.ConfigureServer(slot.Id, GetSpawnPoint(slot.Id));
        if (_first.Connected && _second.Connected)
        {
            if (matchController.IsPaused)
                matchController.ResumeAfterReconnect();
            else if (matchController.Phase == MatchPhase.Waiting)
                matchController.BeginMatchCountdown();
        }

        SyncMatchState();
    }

    private void HandleDisconnected(ulong clientId)
    {
        if (!networkManager.IsServer)
            return;

        RoomSlot slot = FindSlot(clientId);
        if (slot == null)
            return;

        slot.ClientId = null;
        if (!slot.Connected)
        {
            if (!slot.IsReserved)
                slot.Token = null;
            return;
        }

        slot.Connected = false;
        slot.ReservedUntil = Time.unscaledTime + ReconnectTimeoutSeconds;
        if (matchController.IsActive)
            matchController.PauseForDisconnect();

        SyncMatchState();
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
        if (_first.Connected && _second.Connected && matchController.Phase == MatchPhase.Finished)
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

    private void ExpireReconnectReservations()
    {
        ExpireReservation(_first);
        ExpireReservation(_second);
    }

    private void ExpireReservation(RoomSlot slot)
    {
        if (!slot.IsReserved || Time.unscaledTime < slot.ReservedUntil)
            return;

        slot.ReservedUntil = 0f;
        if (!slot.ClientId.HasValue)
            slot.Token = null;

        if (matchController.IsActive)
        {
            matchController.EndMatchByDisconnect(slot.Id);
            _serverState.Value = NetworkRoomState.ConnectionFailed;
        }
    }

    private NetworkRoomState GetRoomState()
    {
        if (matchController.IsPaused)
            return NetworkRoomState.MatchPaused;

        if (_first.IsReserved || _second.IsReserved)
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