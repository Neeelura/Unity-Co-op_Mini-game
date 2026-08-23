using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 在客户端检测本地 Owner 触碰，并向该玩家的网络组件报告当前目标 ID。
/// </summary>
public class Target : NetworkBehaviour
{
    private readonly NetworkVariable<int> _targetId = new(
        -1,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    private Transform _visualRoot;
    private Vector3 _startPosition;
    private bool _captureReported;

    public int TargetId => _targetId.Value;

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

    public void InitializeServer(int targetId)
    {
        if (IsServer && IsSpawned)
            _targetId.Value = targetId;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        TryReportCapture(collision);
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        TryReportCapture(collision);
    }

    private void TryReportCapture(Collider2D collision)
    {
        if (!IsClient || _captureReported || _targetId.Value <= 0 ||
            !collision.TryGetComponent(out NetworkPlayer networkPlayer) ||
            !networkPlayer.IsOwner || networkPlayer.Slot == PlayerSlot.None ||
            networkPlayer.Player == null || networkPlayer.Player.IsRespawning)
            return;

        _captureReported = networkPlayer.ReportTargetCaptured(_targetId.Value);
    }
}
