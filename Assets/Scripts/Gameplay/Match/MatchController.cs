using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 管理服务器权威的比赛阶段、倒计时、计分和玩家注册。
/// </summary>
public class MatchController : MonoBehaviour
{
    [Header("Match Settings")]
    public TargetSpawner targetSpawner;

    private const float StartCountdownSeconds = 3f;
    private const float MatchDurationSeconds = 90f;
    private const int SuddenDeathScoreToWin = 5;

    private PlayerController _player1;
    private PlayerController _player2;
    private MatchPhase _phase;
    private int _player1Score;
    private int _player2Score;
    private int _preSuddenDeathScore;
    private int _lastCapturedTargetId = -1;
    private PlayerSlot _winner;
    private float _countdownTimer;
    private float _resumeCountdownTimer;
    private bool _isPaused;

    public MatchPhase Phase => _phase;
    public int Player1Score => _player1Score;
    public int Player2Score => _player2Score;
    public float DisplaySeconds => _resumeCountdownTimer > 0f ? _resumeCountdownTimer : _countdownTimer;
    public PlayerSlot Winner => _winner;
    public bool IsActive =>
        _phase == MatchPhase.Countdown ||
        _phase == MatchPhase.Playing ||
        _phase == MatchPhase.SuddenDeath;
    public bool IsPaused => _isPaused;
    public bool CanPlayersMove =>
        !_isPaused &&
        _resumeCountdownTimer <= 0f &&
        (_phase == MatchPhase.Playing || _phase == MatchPhase.SuddenDeath);

    private void OnEnable()
    {
        targetSpawner.OnCaptured += HandleTargetCaptured;
    }

    private void OnDisable()
    {
        targetSpawner.OnCaptured -= HandleTargetCaptured;

        if (IsServerActive())
            targetSpawner.StopSpawning();
    }

    private void Update()
    {
        if (!IsServerActive() || _isPaused)
            return;

        if (_resumeCountdownTimer > 0f)
        {
            _resumeCountdownTimer -= Time.deltaTime;
            if (_resumeCountdownTimer <= 0f &&
                (_phase == MatchPhase.Playing || _phase == MatchPhase.SuddenDeath))
                targetSpawner.StartSpawning();

            return;
        }

        if (_phase != MatchPhase.Countdown && _phase != MatchPhase.Playing)
            return;

        _countdownTimer -= Time.deltaTime;
        if (_countdownTimer > 0f)
            return;

        _countdownTimer = 0f;
        if (_phase == MatchPhase.Countdown)
            StartMatch();
        else
            SettleResults();
    }

    public void EnterMatch()
    {
        if (!IsServerActive() || _player1 == null || _player2 == null)
            return;

        _isPaused = false;
        _resumeCountdownTimer = 0f;
        _phase = MatchPhase.Countdown;
        _player1Score = 0;
        _player2Score = 0;
        _preSuddenDeathScore = 0;
        _lastCapturedTargetId = -1;
        _winner = PlayerSlot.None;
        _countdownTimer = StartCountdownSeconds;
        targetSpawner.ResetSpawner();
    }

    public void PauseForDisconnect()
    {
        if (!IsServerActive() || !IsActive)
            return;

        _isPaused = true;
        _resumeCountdownTimer = 0f;
        targetSpawner.StopSpawning();
    }

    public void ResumeAfterReconnect()
    {
        if (!IsServerActive() || !_isPaused || _player1 == null || _player2 == null)
            return;

        _isPaused = false;
        // 开局期间重连只重置开局倒计时，避免连续等待两次。
        if (_phase == MatchPhase.Countdown)
            _countdownTimer = StartCountdownSeconds;
        else
            _resumeCountdownTimer = StartCountdownSeconds;
        targetSpawner.ResetSpawner();
    }

    public void EndConnectionFailure(PlayerSlot disconnectedSlot)
    {
        if (!IsServerActive())
            return;

        _isPaused = false;
        _resumeCountdownTimer = 0f;
        _phase = MatchPhase.Finished;
        _countdownTimer = 0f;
        _winner = disconnectedSlot == PlayerSlot.Player1
            ? PlayerSlot.Player2
            : PlayerSlot.Player1;
        targetSpawner.StopSpawning();
    }

    public bool TryCaptureTarget(PlayerSlot playerSlot, int targetId)
    {
        if (!IsServerActive() || !CanPlayersMove || playerSlot == PlayerSlot.None)
            return false;

        return targetSpawner.TryCapture(playerSlot, targetId);
    }

    public void RegisterPlayer(PlayerController player)
    {
        if (!IsServerActive())
            return;

        if (player.Slot == PlayerSlot.Player1)
            _player1 = player;
        else if (player.Slot == PlayerSlot.Player2)
            _player2 = player;

        if (_player1 != null && _player2 != null && _phase == MatchPhase.Waiting)
            EnterMatch();
    }

    public void UnregisterPlayer(PlayerSlot slot)
    {
        if (!IsServerActive())
            return;

        if (slot == PlayerSlot.Player1)
            _player1 = null;
        else if (slot == PlayerSlot.Player2)
            _player2 = null;

        EnterWaiting();
    }

    private void StartMatch()
    {
        _phase = MatchPhase.Playing;
        _countdownTimer = MatchDurationSeconds;
        targetSpawner.StartSpawning();
    }

    private void HandleTargetCaptured(PlayerSlot playerSlot, int targetId)
    {
        if (!CanPlayersMove || targetId <= _lastCapturedTargetId)
            return;

        if (playerSlot == PlayerSlot.Player1)
            _player1Score++;
        else if (playerSlot == PlayerSlot.Player2)
            _player2Score++;
        else
            return;

        _lastCapturedTargetId = targetId;

        if (_phase == MatchPhase.SuddenDeath &&
            (_player1Score - _preSuddenDeathScore >= SuddenDeathScoreToWin ||
             _player2Score - _preSuddenDeathScore >= SuddenDeathScoreToWin))
            SettleResults();
    }

    private void SettleResults()
    {
        if (_player1Score > _player2Score)
            EndMatch(PlayerSlot.Player1);
        else if (_player2Score > _player1Score)
            EndMatch(PlayerSlot.Player2);
        else
        {
            _phase = MatchPhase.SuddenDeath;
            _countdownTimer = 0f;
            _preSuddenDeathScore = _player1Score;
        }
    }

    private void EndMatch(PlayerSlot winner)
    {
        _isPaused = false;
        _resumeCountdownTimer = 0f;
        _phase = MatchPhase.Finished;
        _countdownTimer = 0f;
        _winner = winner;
        targetSpawner.StopSpawning();
    }

    private void EnterWaiting()
    {
        if (!IsServerActive())
            return;

        _isPaused = false;
        _resumeCountdownTimer = 0f;
        _phase = MatchPhase.Waiting;
        _countdownTimer = 0f;
        _winner = PlayerSlot.None;
        targetSpawner.StopSpawning();
    }

    private static bool IsServerActive()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
    }
}
