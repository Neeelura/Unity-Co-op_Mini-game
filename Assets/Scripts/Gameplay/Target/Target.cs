using System;
using UnityEngine;

/// <summary>
/// 检测玩家触碰目标并发出捕获事件，同时负责目标的浮动表现
/// </summary>
public class Target : MonoBehaviour
{
    public event Action<PlayerSlot> OnCaptured;

    private Transform _visualRoot;
    private Vector3 _startPosition;

    private bool _isCaptured = false;

    private void Awake()
    {
        _visualRoot = transform.Find("VisualRoot");
    }

    void Start()
    {
        _startPosition = _visualRoot.localPosition;
    }

    void Update()
    {
        float offsetY = Mathf.Sin(Time.time * 3f) * 0.075f;
        _visualRoot.localPosition = _startPosition + Vector3.up * offsetY;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        // 一个目标只接受第一次有效碰撞，防止同一目标重复计分
        if (_isCaptured || !collision.TryGetComponent(out PlayerController player) || player.IsRespawning) 
            return;
        _isCaptured = true;

        OnCaptured?.Invoke(player.Slot);
    }
}