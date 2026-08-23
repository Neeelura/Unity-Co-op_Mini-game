using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 检测服务器上的玩家触碰并发出捕获事件，同时负责各端的目标浮动表现
/// </summary>
public class Target : NetworkBehaviour
{
    private int _targetId = -1;
    private int _anchorId = -1;

    public event Action<Target, PlayerSlot> OnCaptured;

    private Transform _visualRoot;
    private Vector3 _startPosition;
    private bool _isCaptured;

    public int TargetId => _targetId;
    public int AnchorId => _anchorId;

    private void Awake()
    {
        _visualRoot = transform.Find("VisualRoot");
    }

    private void Start()
    {
        _startPosition = _visualRoot.localPosition;
    }

    private void Update()
    {
        float offsetY = Mathf.Sin(Time.time * 3f) * 0.075f;
        _visualRoot.localPosition = _startPosition + Vector3.up * offsetY;
    }

    public void InitializeServer(int targetId, int anchorId)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            return;

        _targetId = targetId;
        _anchorId = anchorId;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        // 首个通过服务器校验的物理回调立即锁定目标，同一物理帧不设槽位优先级。
        if (!IsServer || _isCaptured ||
            !TryGetValidPlayer(collision, out PlayerSlot playerSlot))
            return;

        _isCaptured = true;
        OnCaptured?.Invoke(this, playerSlot);
    }

    private static bool TryGetValidPlayer(Collider2D collision, out PlayerSlot playerSlot)
    {
        playerSlot = PlayerSlot.None;

        if (!collision.TryGetComponent(out NetworkPlayer networkPlayer) ||
            !networkPlayer.IsServer ||
            !networkPlayer.IsSpawned ||
            networkPlayer.Slot == PlayerSlot.None ||
            networkPlayer.Player == null ||
            networkPlayer.Player.Slot != networkPlayer.Slot ||
            networkPlayer.Player.IsRespawning)
            return false;

        playerSlot = networkPlayer.Slot;
        return true;
    }
}
