using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 由 Owner 客户端运行玩家物理，并通过服务器把运动状态转发给另一客户端。
/// </summary>
public class NetworkPlayer : NetworkBehaviour
{
    private readonly NetworkVariable<PlayerSlot> _slot = new(PlayerSlot.None);
    private readonly NetworkVariable<Vector2> _spawnPosition = new();

    private const float RemoteSnapDistance = 2f;

    private PlayerController _player;
    private PlayerInputReader _inputReader;
    private Rigidbody2D _body;
    private NetworkRoom _networkRoom;

    private PlayerMotionState _remoteState;
    private Vector2 _remoteStartPosition;
    private float _remoteLerpElapsed;
    private float _remoteLerpDuration;
    private uint _nextMotionSequence;
    private uint _lastReceivedMotionSequence;
    private uint _nextCaptureSequence;
    private uint _lastAcceptedCaptureSequence;
    private uint _observedMatchId;
    private bool _hasRemoteState;
    private bool _remoteWasRespawning;
    private readonly ulong[] _remoteClientIds = new ulong[1];


    public PlayerSlot Slot => _slot.Value;
    public PlayerController Player => _player;

    private void Awake()
    {
        _player = GetComponent<PlayerController>();
        _inputReader = GetComponent<PlayerInputReader>();
        _body = GetComponent<Rigidbody2D>();
    }

    public override void OnNetworkSpawn()
    {
        _slot.OnValueChanged += HandleSlotChanged;
        _spawnPosition.OnValueChanged += HandleSpawnPositionChanged;
        NetworkManager.NetworkTickSystem.Tick += HandleNetworkTick;

        _networkRoom = FindObjectOfType<NetworkRoom>();
        SetLocalAuthority(IsClient && IsOwner && _slot.Value != PlayerSlot.None);

        if (_slot.Value != PlayerSlot.None)
            ConfigurePlayer(_slot.Value, _spawnPosition.Value);

        _observedMatchId = _networkRoom != null ? _networkRoom.MatchId : 0;
    }

    private void Update()
    {
        if (!IsClient || _networkRoom == null)
            return;

        if (IsOwner)
        {
            _player.SetMatchMoveEnable(_networkRoom.CanMove);

            if (_observedMatchId != _networkRoom.MatchId)
            {
                _observedMatchId = _networkRoom.MatchId;
                _player.ResetToSpawn();
            }

            return;
        }

        UpdateRemotePresentation();
    }

    private void HandleNetworkTick()
    {
        if (!IsClient || !IsOwner || _slot.Value == PlayerSlot.None)
            return;

        PlayerMotionState state = new()
        {
            Sequence = ++_nextMotionSequence,
            Position = _body.position,
            Velocity = _body.velocity,
            FacingRight = _player.IsFacingRight,
            IsRespawning = _player.IsRespawning
        };

        SubmitMotionServerRpc(state);
    }

    [ServerRpc(RequireOwnership = true, Delivery = RpcDelivery.Unreliable)]
    private void SubmitMotionServerRpc(
        PlayerMotionState state,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId ||
            state.Sequence <= _lastReceivedMotionSequence ||
            !IsFinite(state.Position) || !IsFinite(state.Velocity))
            return;

        _lastReceivedMotionSequence = state.Sequence;
        transform.position = state.Position;

        if (TryGetRemoteClientRpcParams(out ClientRpcParams clientRpcParams))
            ReceiveMotionClientRpc(state, clientRpcParams);
    }

    [ClientRpc(Delivery = RpcDelivery.Unreliable)]
    private void ReceiveMotionClientRpc(
        PlayerMotionState state,
        ClientRpcParams clientRpcParams = default)
    {
        if (IsOwner || state.Sequence <= _lastReceivedMotionSequence)
            return;

        _lastReceivedMotionSequence = state.Sequence;
        _remoteStartPosition = transform.position;
        _remoteState = state;
        _remoteLerpElapsed = 0f;
        _remoteLerpDuration = 2f / NetworkManager.NetworkConfig.TickRate;

        bool shouldSnap = !_hasRemoteState ||
                          (state.IsRespawning && !_remoteWasRespawning) ||
                          ((Vector2)transform.position - state.Position).sqrMagnitude >=
                          RemoteSnapDistance * RemoteSnapDistance;

        _hasRemoteState = true;
        _remoteWasRespawning = state.IsRespawning;

        if (shouldSnap)
        {
            transform.position = state.Position;
            _remoteStartPosition = state.Position;
        }
    }

    private void UpdateRemotePresentation()
    {
        if (!_hasRemoteState)
            return;

        _remoteLerpElapsed += Time.deltaTime;
        float t = _remoteLerpDuration <= 0f
            ? 1f
            : Mathf.Clamp01(_remoteLerpElapsed / _remoteLerpDuration);

        transform.position = Vector2.Lerp(_remoteStartPosition, _remoteState.Position, t);
        _player.ApplyPresentation(_remoteState.FacingRight, _remoteState.IsRespawning);
    }

    public bool ReportTargetCaptured(int targetId)
    {
        if (!IsClient || !IsOwner || _networkRoom == null ||
            !_networkRoom.CanMove || _player.IsRespawning || targetId <= 0)
            return false;

        ReportTargetCapturedServerRpc(
            _networkRoom.MatchId,
            targetId,
            ++_nextCaptureSequence);
        return true;
    }

    [ServerRpc(RequireOwnership = true)]
    private void ReportTargetCapturedServerRpc(
        uint matchId,
        int targetId,
        uint captureSequence,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId ||
            captureSequence <= _lastAcceptedCaptureSequence ||
            _slot.Value == PlayerSlot.None || _networkRoom == null)
            return;

        _lastAcceptedCaptureSequence = captureSequence;
        _networkRoom.TryCaptureTarget(_slot.Value, matchId, targetId);
    }

    public void ConfigureServer(PlayerSlot slot, Transform spawnPoint)
    {
        if (!IsServer)
            return;

        _spawnPosition.Value = spawnPoint.position;
        _slot.Value = slot;
        ConfigurePlayer(slot, spawnPoint.position);
    }

    public override void OnGainedOwnership()
    {
        if (IsClient)
            SetLocalAuthority(_slot.Value != PlayerSlot.None);
    }

    public override void OnLostOwnership()
    {
        SetLocalAuthority(false);
    }

    public override void OnNetworkDespawn()
    {
        _slot.OnValueChanged -= HandleSlotChanged;
        _spawnPosition.OnValueChanged -= HandleSpawnPositionChanged;

        if (NetworkManager != null && NetworkManager.NetworkTickSystem != null)
            NetworkManager.NetworkTickSystem.Tick -= HandleNetworkTick;

        _inputReader.ClearInput();
        SetLocalAuthority(false);
        _networkRoom = null;
    }

    private void HandleSlotChanged(PlayerSlot previous, PlayerSlot current)
    {
        if (current == PlayerSlot.None)
            return;

        ConfigurePlayer(current, _spawnPosition.Value);
        SetLocalAuthority(IsClient && IsOwner);

        gameObject.name = current.ToString();
        Debug.Log($"[NetworkPlayer] Client {OwnerClientId} assigned to {current}.");
    }

    private void HandleSpawnPositionChanged(Vector2 previous, Vector2 current)
    {
        if (_slot.Value != PlayerSlot.None)
            ConfigurePlayer(_slot.Value, current);
    }

    private void ConfigurePlayer(PlayerSlot slot, Vector2 spawnPosition)
    {
        _player.Configure(slot, spawnPosition);
    }

private void SetLocalAuthority(bool hasAuthority)
    {
        if (_inputReader == null || _player == null || _body == null)
            return;

        _inputReader.enabled = hasAuthority;
        _player.enabled = hasAuthority;

        if (hasAuthority)
        {
            _player.SetMatchMoveEnable(_networkRoom != null && _networkRoom.CanMove);
            return;
        }

        _inputReader.ClearInput();
        _body.velocity = Vector2.zero;
        _body.simulated = false;
    }

    private static bool IsFinite(Vector2 value)
    {
        return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
               !float.IsNaN(value.y) && !float.IsInfinity(value.y);
    }


private bool TryGetRemoteClientRpcParams(out ClientRpcParams clientRpcParams)
    {
        foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
        {
            if (clientId == NetworkManager.ServerClientId || clientId == OwnerClientId)
                continue;

            _remoteClientIds[0] = clientId;
            clientRpcParams = new ClientRpcParams
            {
                Send = new ClientRpcSendParams { TargetClientIds = _remoteClientIds }
            };
            return true;
        }

        clientRpcParams = default;
        return false;
    }
}

public struct PlayerMotionState : INetworkSerializable
{
    public uint Sequence;
    public Vector2 Position;
    public Vector2 Velocity;
    public bool FacingRight;
    public bool IsRespawning;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Sequence);
        serializer.SerializeValue(ref Position);
        serializer.SerializeValue(ref Velocity);
        serializer.SerializeValue(ref FacingRight);
        serializer.SerializeValue(ref IsRespawning);
    }
}
