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

    public event Action<PlayerSlot> OnCaptured;

    public void SpawnTarget()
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

        OnCaptured?.Invoke(playerSlot);

        Target target = _currentTarget;
        _currentTarget = null;
        Destroy(target.gameObject);

        StartCoroutine(SpawnAfterDelay());
    }

    private IEnumerator SpawnAfterDelay()
    {
        yield return new WaitForSeconds(_spawnDelay);

        SpawnTarget();
    }
}
