using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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
        if (_isCaptured) return;
        _isCaptured = true;

        PlayerController player = collision.GetComponent<PlayerController>();
        OnCaptured?.Invoke(player.playerSlot);
    }
}
