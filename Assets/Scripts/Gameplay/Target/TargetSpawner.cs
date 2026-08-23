using System;
using System.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 由服务器管理目标生成、首个有效捕获报告和延迟重生。
/// </summary>
public class TargetSpawner : MonoBehaviour
{
    public Target targetPrefab;
    public Transform[] spawnPoints;

    private const float SpawnDelay = 0.5f;

    private Target _currentTarget;
    private int _currentTargetId = -1;
    private int _nextTargetId;
    private int _previousSpawnIndex = -1;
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

    public bool TryCapture(PlayerSlot playerSlot, int targetId)
    {
        if (!_isSpawning || playerSlot == PlayerSlot.None ||
            _currentTarget == null || targetId != _currentTargetId)
            return false;

        Target capturedTarget = _currentTarget;
        _currentTarget = null;
        _currentTargetId = -1;

        if (capturedTarget.NetworkObject.IsSpawned)
            capturedTarget.NetworkObject.Despawn();

        OnCaptured?.Invoke(playerSlot, targetId);
        _spawnCoroutine = StartCoroutine(SpawnAfterDelay());
        return true;
    }

    private void SpawnTarget()
    {
        if (!IsServerActive() || !_isSpawning)
            return;

        int anchorId = SelectSpawnIndex();
        int targetId = ++_nextTargetId;
        Transform spawnPoint = spawnPoints[anchorId];

        _currentTarget = Instantiate(targetPrefab, spawnPoint.position, Quaternion.identity);
        _currentTargetId = targetId;
        _currentTarget.NetworkObject.Spawn();
        _currentTarget.InitializeServer(targetId);
        _previousSpawnIndex = anchorId;
    }

    private int SelectSpawnIndex()
    {
        int pointIndex;
        do
        {
            pointIndex = UnityEngine.Random.Range(0, spawnPoints.Length);
        }
        while (spawnPoints.Length > 1 && pointIndex == _previousSpawnIndex);

        return pointIndex;
    }

    private IEnumerator SpawnAfterDelay()
    {
        yield return new WaitForSeconds(SpawnDelay);

        _spawnCoroutine = null;
        if (_isSpawning)
            SpawnTarget();
    }

    public void ResetSpawner()
    {
        StopSpawning();
        _previousSpawnIndex = -1;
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

        if (_currentTarget != null)
        {
            if (_currentTarget.NetworkObject.IsSpawned)
                _currentTarget.NetworkObject.Despawn();

            _currentTarget = null;
        }

        _currentTargetId = -1;
    }

    private static bool IsServerActive()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
    }
}
