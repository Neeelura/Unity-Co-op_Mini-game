using System;
using System.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 由服务器管理目标的生成、销毁和延迟重生，并向比赛模块转发捕获结果
/// </summary>
public class TargetSpawner : MonoBehaviour
{
    public Target targetPrefab;
    public Transform[] spawnPoints;

    private float _spawnDelay = 0.5f;
    private Target _currentTarget;
    private int _currentTargetId = -1;
    private int _nextTargetId;

    private int _preSpawnIndex = -1;
    private Coroutine _spawnCoroutine;
    private bool _isSpawning;

    public event Action<PlayerSlot, int> OnCaptured;

    public void StartSpawning()
    {
        if (!IsServerActive())
            return;

        StopSpawning();
        _isSpawning = true;
        SpawnTarget();
    }

    private void SpawnTarget()
    {
        if (!IsServerActive())
            return;

        int anchorId = SelectSpawnIndex();
        int targetId = ++_nextTargetId;
        Transform spawnPoint = spawnPoints[anchorId];

        _currentTarget = Instantiate(targetPrefab, spawnPoint.position, Quaternion.identity);
        _currentTarget.InitializeServer(targetId, anchorId);
        _currentTargetId = targetId;
        _currentTarget.OnCaptured += HandleTargetCaptured;
        _currentTarget.NetworkObject.Spawn();
        _preSpawnIndex = anchorId;
    }

    private int SelectSpawnIndex()
    {
        // 避免目标连续出现在同一个出生点。
        int pointIndex;
        do
        {
            pointIndex = UnityEngine.Random.Range(0, spawnPoints.Length);
        }
        while (pointIndex == _preSpawnIndex);

        return pointIndex;
    }

    private void HandleTargetCaptured(Target target, PlayerSlot playerSlot)
    {
        // 旧目标的延迟回调不能销毁新目标或触发重复计分。
        if (!_isSpawning ||
            target == null ||
            target != _currentTarget ||
            target.TargetId != _currentTargetId)
            return;

        int capturedTargetId = _currentTargetId;
        target.OnCaptured -= HandleTargetCaptured;
        target.NetworkObject.Despawn();
        _currentTarget = null;
        _currentTargetId = -1;

        OnCaptured?.Invoke(playerSlot, capturedTargetId);

        _spawnCoroutine = StartCoroutine(SpawnAfterDelay());
    }

    private IEnumerator SpawnAfterDelay()
    {
        yield return new WaitForSeconds(_spawnDelay);

        _spawnCoroutine = null;
        if (_isSpawning)
            SpawnTarget();
    }

    public void ResetSpawner()
    {
        StopSpawning();
        _preSpawnIndex = -1;
    }

    public void StopSpawning()
    {
        if (!IsServerActive())
            return;

        _isSpawning = false;

        if (_spawnCoroutine != null)
        {
            StopCoroutine(_spawnCoroutine);
            _spawnCoroutine = null;
        }

        if (_currentTarget == null)
        {
            _currentTargetId = -1;
            return;
        }

        _currentTarget.OnCaptured -= HandleTargetCaptured;
        _currentTarget.NetworkObject.Despawn();
        _currentTarget = null;
        _currentTargetId = -1;
    }

    private static bool IsServerActive()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
    }
}
