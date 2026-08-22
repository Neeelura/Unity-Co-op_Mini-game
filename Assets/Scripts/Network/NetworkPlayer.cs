using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

/// <summary>
/// 将 Owner 客户端输入发送到服务器，并同步服务器权威的玩家状态
/// </summary>
public class NetworkPlayer : NetworkBehaviour
{
    private readonly NetworkVariable<PlayerSlot> _slot = new(PlayerSlot.None);
    private readonly NetworkVariable<bool> _facingRight = new(true);
    private readonly NetworkVariable<bool> _isRespawning = new(false);


    private const double InputTimeoutSeconds = 0.2d;
    private const int MaxInputsPerSecond = 60;
    private const float PositionSnapDistance = 2f;
    private const float MovementSpeedTolerance = 1f;
    private const float MaxFallSpeed = 20f;
    private const float ValidationLogInterval = 1f;


    private PlayerController _player;
    private PlayerInputReader _inputReader;
    private Rigidbody2D _body;
    private NetworkTransform _networkTransform;
    private uint _nextInputSequence;
    private uint _lastAcceptedInputSequence;
    private uint _lastAcceptedClientTick;
    private int _serverTick;
    private double _lastInputReceiveTime;
    private double _inputRateWindowStartTime;
    private float _latestMoveAxis;
    private Vector2 _lastServerPosition;
    private int _acceptedInputsInWindow;
    private bool _pendingJumpPressed;
    private bool _pendingJumpReleased;
    private bool _serverJumpHeld;
    private bool _hasServerPositionSample;
    private bool _hasAcceptedInput;
    private float _lastValidationLogTime = -ValidationLogInterval;



    public PlayerSlot Slot => _slot.Value;
    public PlayerController Player => _player;
    public uint LastAcceptedInputSequence => _lastAcceptedInputSequence;
    public uint LastAcceptedClientTick => _lastAcceptedClientTick;
    public int ServerTick => _serverTick;


    private void Awake()
    {
        _player = GetComponent<PlayerController>();
        _inputReader = GetComponent<PlayerInputReader>();
        _body = GetComponent<Rigidbody2D>();
        _networkTransform = GetComponent<NetworkTransform>();
    }

    public override void OnNetworkSpawn()
    {
        _slot.OnValueChanged += HandleSlotChanged;
        NetworkManager.NetworkTickSystem.Tick += HandleNetworkTick;

        // 只有拥有该玩家的客户端可以读取并发送本地输入
        _inputReader.enabled = IsClient && IsOwner;
        _player.enabled = false;
        _body.simulated = false;

        HandleSlotChanged(PlayerSlot.None, _slot.Value);
    }

private void Update()
    {
        if (IsServer)
        {
            SyncPresentationState();
            ApplyServerPositionSnapIfRequested();
            ValidateServerPhysicsState();
            SnapLargeServerPositionChange();
        }

        if (IsClient)
            _player.ApplyPresentation(_facingRight.Value, _isRespawning.Value);
    }

    private void ApplyServerPositionSnapIfRequested()
    {
        if (!_player.ConsumePositionSnapRequest())
            return;

        SnapServerPosition();
    }

    private void SnapLargeServerPositionChange()
    {
        Vector2 currentPosition = _body.position;
        if (!_hasServerPositionSample)
        {
            _lastServerPosition = currentPosition;
            _hasServerPositionSample = true;
            return;
        }

        if ((currentPosition - _lastServerPosition).sqrMagnitude >=
            PositionSnapDistance * PositionSnapDistance)
        {
            LogValidationWarning($"Large server position change detected for {Slot}; snapping.");
            SnapServerPosition();
            return;
        }

        _lastServerPosition = currentPosition;
    }

    private void ValidateServerPhysicsState()
    {
        if (_player == null || _body == null ||
            !_body.simulated || _slot.Value == PlayerSlot.None || _isRespawning.Value)
            return;

        Vector2 position = _body.position;
        if (!IsFinite(position))
        {
            LogValidationWarning($"Server position became non-finite for {Slot}; resetting to spawn.");
            _player.ResetToSpawn();
            ApplyServerPositionSnapIfRequested();
            return;
        }

        Vector2 velocity = _body.velocity;
        if (!IsFinite(velocity))
        {
            _body.velocity = Vector2.zero;
            LogValidationWarning($"Server velocity became non-finite for {Slot}; resetting velocity.");
            return;
        }

        float horizontalLimit = Mathf.Abs(_player.moveSpeed) + MovementSpeedTolerance;
        float upwardLimit = Mathf.Abs(_player.jumpSpeed) + MovementSpeedTolerance;
        if (Mathf.Abs(velocity.x) > horizontalLimit)
        {
            velocity.x = Mathf.Sign(velocity.x) * horizontalLimit;
            _body.velocity = velocity;
            LogValidationWarning($"Server horizontal speed exceeded limit for {Slot}; clamped.");
        }

        if (velocity.y > upwardLimit)
        {
            velocity.y = upwardLimit;
            _body.velocity = velocity;
            LogValidationWarning($"Server upward speed exceeded limit for {Slot}; clamped.");
        }
        else if (velocity.y < -MaxFallSpeed)
        {
            velocity.y = -MaxFallSpeed;
            _body.velocity = velocity;
            LogValidationWarning($"Server fall speed exceeded limit for {Slot}; clamped.");
        }
    }

    private static bool IsFinite(Vector2 value)
    {
        return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
               !float.IsNaN(value.y) && !float.IsInfinity(value.y);
    }



    /// <summary>
    /// 服务器强制纠正当前位置时使用，通知客户端跳过 NetworkTransform 插值。
    /// </summary>
    public void SnapServerPosition()
    {
        if (!IsServer || !IsSpawned || _networkTransform == null)
            return;

        _lastServerPosition = _body.position;
        _hasServerPositionSample = true;
        _networkTransform.Teleport(transform.position, transform.rotation, transform.localScale);
    }


    private void HandleNetworkTick()
    {
        if (IsClient && IsOwner)
            SendInputForTick();

        if (!IsServer)
            return;

        // NGO Tick 负责输入消费节奏，Rigidbody2D 物理仍由 FixedUpdate 推进。
        _serverTick = NetworkManager.ServerTime.Tick;
        ApplyServerInputForTick();
    }

    private void SendInputForTick()
    {
        PlayerInputState input = _inputReader.ConsumeInput(
            ++_nextInputSequence,
            (uint)NetworkManager.LocalTime.Tick);

        SubmitInputServerRpc(input);
    }

    private void ApplyServerInputForTick()
    {
        if (_hasAcceptedInput &&
            NetworkManager.ServerTime.Time - _lastInputReceiveTime >= InputTimeoutSeconds)
        {
            _latestMoveAxis = 0f;
            _pendingJumpPressed = false;
            _pendingJumpReleased = false;
            _serverJumpHeld = false;
        }

        PlayerInputState input = new()
        {
            InputSequence = _lastAcceptedInputSequence,
            ClientTick = _lastAcceptedClientTick,
            MoveAxis = _latestMoveAxis,
            JumpPressed = _pendingJumpPressed,
            JumpReleased = _pendingJumpReleased
        };

        _pendingJumpPressed = false;
        _pendingJumpReleased = false;
        _player.SetInput(input);
    }


[ServerRpc(RequireOwnership = true, Delivery = RpcDelivery.Reliable)]
    private void SubmitInputServerRpc(
        PlayerInputState input,
        ServerRpcParams rpcParams = default)
    {
        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (_slot.Value == PlayerSlot.None ||
            !NetworkManager.ConnectedClients.ContainsKey(senderClientId) ||
            senderClientId != OwnerClientId)
        {
            RejectInput("sender is not the owning client", senderClientId, input);
            return;
        }

        if (_hasAcceptedInput && input.InputSequence <= _lastAcceptedInputSequence)
        {
            RejectInput("input sequence is stale", senderClientId, input);
            return;
        }

        if (float.IsNaN(input.MoveAxis) || float.IsInfinity(input.MoveAxis))
        {
            RejectInput("move axis is not finite", senderClientId, input);
            return;
        }

        if (!TryResolveJumpState(input, out bool nextJumpHeld,
            out bool jumpPressed, out bool jumpReleased))
        {
            RejectInput("jump state transition is invalid", senderClientId, input);
            return;
        }

        double receiveTime = NetworkManager.ServerTime.Time;
        if (!IsInputRateAllowed(receiveTime))
        {
            RejectInput("input rate exceeded", senderClientId, input);
            return;
        }

        _lastAcceptedInputSequence = input.InputSequence;
        _lastAcceptedClientTick = input.ClientTick;
        _lastInputReceiveTime = receiveTime;
        _latestMoveAxis = Mathf.Clamp(input.MoveAxis, -1f, 1f);
        _pendingJumpPressed |= jumpPressed;
        _pendingJumpReleased |= jumpReleased;
        _serverJumpHeld = nextJumpHeld;
        _hasAcceptedInput = true;
    }

    private bool IsInputRateAllowed(double receiveTime)
    {
        if (receiveTime - _inputRateWindowStartTime >= 1d)
        {
            _inputRateWindowStartTime = receiveTime;
            _acceptedInputsInWindow = 0;
        }

        if (_acceptedInputsInWindow >= MaxInputsPerSecond)
            return false;

        _acceptedInputsInWindow++;
        return true;
    }

    private void RejectInput(string reason, ulong senderClientId, PlayerInputState input)
    {
        LogValidationWarning(
            $"Rejected input: client={senderClientId}, slot={Slot}, sequence={input.InputSequence}, " +
            $"clientTick={input.ClientTick}, reason={reason}.");
    }

    private void LogValidationWarning(string message)
    {
        if (!IsServer ||
            NetworkManager.ServerTime.Time - _lastValidationLogTime < ValidationLogInterval)
            return;

        _lastValidationLogTime = (float)NetworkManager.ServerTime.Time;
        Debug.LogWarning($"[NetworkPlayer] {message}");
    }


    private bool TryResolveJumpState(
        PlayerInputState input,
        out bool nextJumpHeld,
        out bool jumpPressed,
        out bool jumpReleased)
    {
        nextJumpHeld = _serverJumpHeld;
        jumpPressed = input.JumpPressed;
        jumpReleased = input.JumpReleased;

        if (jumpPressed && jumpReleased)
            return input.JumpHeld == _serverJumpHeld;

        if (jumpPressed)
        {
            if (_serverJumpHeld || !input.JumpHeld)
                return false;

            nextJumpHeld = true;
        }
        else if (jumpReleased)
        {
            if (!_serverJumpHeld || input.JumpHeld)
                return false;

            nextJumpHeld = false;
        }
        else if (input.JumpHeld != _serverJumpHeld)
        {
            nextJumpHeld = input.JumpHeld;
            jumpPressed = input.JumpHeld;
            jumpReleased = !input.JumpHeld;
        }

        return true;
    }


    public void ConfigureServer(PlayerSlot slot, Transform spawnPoint)
    {
        if (!IsServer)
            return;

        _hasAcceptedInput = false;
        _lastAcceptedInputSequence = 0;
        _lastAcceptedClientTick = 0;
        _lastInputReceiveTime = 0d;
        _inputRateWindowStartTime = NetworkManager.ServerTime.Time;
        _latestMoveAxis = 0f;
        _acceptedInputsInWindow = 0;
        _pendingJumpPressed = false;
        _pendingJumpReleased = false;
        _serverJumpHeld = false;

        _slot.Value = slot;
        _player.Configure(slot, spawnPoint);
        ApplyServerPositionSnapIfRequested();

        // 服务器是当前玩家物理和玩法状态的唯一执行端
        _body.simulated = true;
        _player.enabled = true;
        SyncPresentationState();
    }

    public override void OnNetworkDespawn()
    {
        _slot.OnValueChanged -= HandleSlotChanged;
        NetworkManager.NetworkTickSystem.Tick -= HandleNetworkTick;
        _inputReader.ClearInput();
    }

    private void HandleSlotChanged(PlayerSlot previous, PlayerSlot current)
    {
        if (current == PlayerSlot.None)
            return;

        gameObject.name = current.ToString();

        Debug.Log($"[NetworkPlayer] Client {OwnerClientId} assigned to {current}.");
    }

    private void SyncPresentationState()
    {
        if (_facingRight.Value != _player.IsFacingRight)
            _facingRight.Value = _player.IsFacingRight;

        if (_isRespawning.Value != _player.IsRespawning)
            _isRespawning.Value = _player.IsRespawning;
    }




}