using System;
using System.Collections;
using UnityEngine;

public class TargetSpawner : MonoBehaviour
{
    public Target targetPrefab;
    public Transform[] spawnPoints;

    private float _spawnDelay = 0.5f;
    private Target _currentTarget;
    private int _preSpawnIndex = -1;

    private Coroutine _spawnCoroutine;
    private bool _isSpawning;

    public event Action<PlayerSlot> OnCaptured;

    public void StartSpawning()
    {
        StopSpawning();
        _isSpawning = true;
        SpawnTarget();
    }

    private void SpawnTarget()
    {
        int pointIndex = SelectSpawnIndex();
        Transform spawnPoint = spawnPoints[pointIndex];

        _currentTarget = Instantiate(targetPrefab, spawnPoint.position, Quaternion.identity);
        _currentTarget.OnCaptured += HandleTargetCaptured;
        _preSpawnIndex = pointIndex;
    }

    private int SelectSpawnIndex()
    {
        int pointIndex;
        do
        {
            pointIndex = UnityEngine.Random.Range(0, spawnPoints.Length);
        }
        while (pointIndex == _preSpawnIndex);

        return pointIndex;
    }

    private void HandleTargetCaptured(PlayerSlot playerSlot)
    {
        _currentTarget.OnCaptured -= HandleTargetCaptured;

        Destroy(_currentTarget.gameObject);
        _currentTarget = null;

        OnCaptured?.Invoke(playerSlot);

        if (_isSpawning)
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
        _isSpawning = false;

        if (_spawnCoroutine != null)
        {
            StopCoroutine(SpawnAfterDelay());
            _spawnCoroutine = null;
        }

        if (_currentTarget != null)
        {
            _currentTarget.OnCaptured -= HandleTargetCaptured;
            Destroy(_currentTarget.gameObject);
            _currentTarget = null;
        }
    }
}
