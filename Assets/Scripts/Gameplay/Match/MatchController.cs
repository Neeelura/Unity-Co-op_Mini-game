using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

public class MatchController : MonoBehaviour
{
    [Header("Match Settings")]
    public PlayerController player1;
    public PlayerController player2;
    public TargetSpawner targetSpawner;

    private MatchPhase _phase;

    private int _player1Score;
    private int _player2Score;

    private float _countdownTimer;

    private float _waitTime = 3f;
    private float _matchDuration = 90f;
    private int _preSuddenDeathScore;

    private void OnEnable()
    {
        targetSpawner.OnCaptured += HandleTargetCaptured;
    }

    void Start()
    {
        EnterMatch();
    }

    void Update()
    {
        if (_phase != MatchPhase.Waiting && _phase != MatchPhase.Playing)   return;

        _countdownTimer -= Time.deltaTime;
        if (_countdownTimer <= 0)
        {
            _countdownTimer = 0;
            if (_phase == MatchPhase.Waiting)
            {
                StartMatch();
            }
            else if (_phase == MatchPhase.Playing)
            {
                SettlementResults();
            }
        }
    }

    private void OnDisable()
    {
        targetSpawner.OnCaptured -= HandleTargetCaptured;
    }

    private void EnterMatch()
    {
        _phase = MatchPhase.Waiting;

        _player1Score = 0;
        _player2Score = 0;

        _countdownTimer = _waitTime;

        player1.CanMove(false);
        player2.CanMove(false);

        targetSpawner.SpawnTarget();
    }

    private void StartMatch()
    {
        _phase = MatchPhase.Playing;

        _countdownTimer = _matchDuration;

        player1.CanMove(true);
        player2.CanMove(true);
    }

    private void HandleTargetCaptured(PlayerSlot playerSlot)
    {
        if (playerSlot == PlayerSlot.Player1)
            _player1Score++;
        else if (playerSlot == PlayerSlot.Player2)
            _player2Score++;

        if (_phase == MatchPhase.SuddenDeath)
        {
            if (_player1Score - _preSuddenDeathScore >= 5 || _player2Score - _preSuddenDeathScore >= 5)
                SettlementResults();
        }

        Debug.Log($"Player 1 Score: {_player1Score}, Player 2 Score: {_player2Score}");
    }

    private void SettlementResults()
    {
        if (_player1Score > _player2Score)
            EndMatch(PlayerSlot.Player1);
        else if (_player2Score > _player1Score)
            EndMatch(PlayerSlot.Player2);
        else
        {
            _phase = MatchPhase.SuddenDeath;
            _preSuddenDeathScore = _player1Score;
        }
    }

    private void EndMatch(PlayerSlot winner)
    {
        _phase = MatchPhase.Finished;

        player1.CanMove(false);
        player2.CanMove(false);

        Debug.Log($"Match ended. Winner: {winner}");
    }
}
