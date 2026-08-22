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


    private PlayerController _player;
    private PlayerInputReader _inputReader;
    private Rigidbody2D _body;
    private float _lastSentMoveAxis;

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

        // 只有拥有该玩家的客户端可以读取并发送本地输入
        _inputReader.enabled = IsClient && IsOwner;
        _player.enabled = false;
        _body.simulated = false;

        HandleSlotChanged(PlayerSlot.None, _slot.Value);
    }

    private void Update()
    {
        if (IsServer)
            SyncPresentationState();

        if (!IsClient)
            return;

        _player.ApplyPresentation(_facingRight.Value, _isRespawning.Value);

        if (!IsOwner)
            return;

        PlayerInputState input = _inputReader.ConsumeInput();
        bool moveChanged = !Mathf.Approximately(input.MoveAxis, _lastSentMoveAxis);

        // 水平轴没有变化且没有跳跃事件时，不重复发送相同输入
        if (!moveChanged && !input.JumpPressed && !input.JumpReleased)
            return;

        _lastSentMoveAxis = input.MoveAxis;
        SubmitInputServerRpc(input);
    }

    [ServerRpc(RequireOwnership = true, Delivery = RpcDelivery.Reliable)]
    private void SubmitInputServerRpc(PlayerInputState input)
    {
        input.MoveAxis = Mathf.Clamp(input.MoveAxis, -1f, 1f);
        _player.SetInput(input);
    }

    public void ConfigureServer(PlayerSlot slot, Transform spawnPoint)
    {
        if (!IsServer)
            return;

        _slot.Value = slot;
        _player.Configure(slot, spawnPoint);

        // 服务器是当前玩家物理和玩法状态的唯一执行端
        _body.simulated = true;
        _player.enabled = true;
        SyncPresentationState();
    }

    public override void OnNetworkDespawn()
    {
        _slot.OnValueChanged -= HandleSlotChanged;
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