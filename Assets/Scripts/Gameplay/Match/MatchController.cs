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
    private PlayerSlot _winner;

    private float _countdownTimer;

    private float _waitTime = 3f;
    private float _matchDuration = 90f;
    private int _preSuddenDeathScore;

    public MatchPhase Phase => _phase;
    public int Player1Score => _player1Score;
    public int Player2Score => _player2Score;
    public float CountdownTimer => _countdownTimer;
    public PlayerSlot Winner => _winner;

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
        if (_phase != MatchPhase.Countdown && _phase != MatchPhase.Playing)   return;

        _countdownTimer -= Time.deltaTime;
        if (_countdownTimer <= 0)
        {
            _countdownTimer = 0;
            if (_phase == MatchPhase.Countdown)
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

    public void EnterMatch()
    {
        _phase = MatchPhase.Countdown;

        _player1Score = 0;
        _player2Score = 0;
        _preSuddenDeathScore = 0;
        _winner = PlayerSlot.None;

        _countdownTimer = _waitTime;

        player1.SetMatchMoveEnable(false);
        player2.SetMatchMoveEnable(false);
        player1.ResetToSpawn();
        player2.ResetToSpawn();

        targetSpawner.ResetSpawner();
    }

    private void StartMatch()
    {
        _phase = MatchPhase.Playing;

        _countdownTimer = _matchDuration;

        player1.SetMatchMoveEnable(true);
        player2.SetMatchMoveEnable(true);

        targetSpawner.StartSpawning();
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
            _countdownTimer = 0;
            _preSuddenDeathScore = _player1Score;
        }
    }

    private void EndMatch(PlayerSlot winner)
    {
        _phase = MatchPhase.Finished;
        _countdownTimer = 0;
        _winner = winner;

        player1.SetMatchMoveEnable(false);
        player2.SetMatchMoveEnable(false);
        targetSpawner.StopSpawning();
    }
}
