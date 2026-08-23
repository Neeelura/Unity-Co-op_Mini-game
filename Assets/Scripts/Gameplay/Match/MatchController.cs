using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 管理比赛阶段、倒计时、计分以及运行时玩家注册
/// </summary>
public class MatchController : MonoBehaviour
{
    [Header("Match Settings")]
    public TargetSpawner targetSpawner;

    private PlayerController _player1;
    private PlayerController _player2;

    private MatchPhase _phase;

    private int _player1Score;
    private int _player2Score;
    private PlayerSlot _winner;

    private float _countdownTimer;

    private float _waitTime = 3f;
    private float _matchDuration = 90f;
    private int _preSuddenDeathScore;
    private int _lastCapturedTargetId = -1;
    private bool _isPaused;
    private float _resumeCountdownTimer;



    public MatchPhase Phase => _phase;
    public int Player1Score => _player1Score;
    public int Player2Score => _player2Score;
    public float CountdownTimer => _countdownTimer;
    public PlayerSlot Winner => _winner;
    public bool IsActive => _phase == MatchPhase.Countdown || _phase == MatchPhase.Playing || _phase == MatchPhase.SuddenDeath;
    public bool IsPaused => _isPaused;


    private void OnEnable()
    {
        targetSpawner.OnCaptured += HandleTargetCaptured;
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
            {
                _player1.SetMatchMoveEnable(true);
                _player2.SetMatchMoveEnable(true);
                targetSpawner.StartSpawning();
            }

            return;
        }

        if (_phase != MatchPhase.Countdown && _phase != MatchPhase.Playing)
            return;

        _countdownTimer -= Time.deltaTime;
        if (_countdownTimer <= 0f)
        {
            _countdownTimer = 0f;
            if (_phase == MatchPhase.Countdown)
                StartMatch();
            else if (_phase == MatchPhase.Playing)
                SettlementResults();
        }
    }

    private void OnDisable()
    {
        targetSpawner.OnCaptured -= HandleTargetCaptured;

        if (IsServerActive())
            targetSpawner.StopSpawning();
    }

public void EnterMatch()
    {
        if (!IsServerActive())
            return;

        // 两名玩家都由服务器创建并注册后，比赛才可以进入倒计时
        if (_player1 == null || _player2 == null)
            return;

        _isPaused = false;
        _resumeCountdownTimer = 0f;
        _phase = MatchPhase.Countdown;

        _player1Score = 0;
        _player2Score = 0;
        _preSuddenDeathScore = 0;
        _winner = PlayerSlot.None;

        _countdownTimer = _waitTime;

        _player1.SetMatchMoveEnable(false);
        _player2.SetMatchMoveEnable(false);
        _player1.ResetToSpawn();
        _player2.ResetToSpawn();

        targetSpawner.ResetSpawner();
    }
public void PauseForDisconnect()
    {
        if (!IsServerActive() || !IsActive)
            return;

        _isPaused = true;
        _resumeCountdownTimer = 0f;
        targetSpawner.StopSpawning();

        if (_player1 != null)
            _player1.SetMatchMoveEnable(false);
        if (_player2 != null)
            _player2.SetMatchMoveEnable(false);
    }

public void ResumeAfterReconnect()
    {
        if (!IsServerActive() || !_isPaused || _player1 == null || _player2 == null)
            return;

        _isPaused = false;
        _resumeCountdownTimer = 3f;
        targetSpawner.ResetSpawner();
        _player1.SetMatchMoveEnable(false);
        _player2.SetMatchMoveEnable(false);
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

        if (_player1 != null)
            _player1.SetMatchMoveEnable(false);
        if (_player2 != null)
            _player2.SetMatchMoveEnable(false);
    }


    private void StartMatch()
    {
        _phase = MatchPhase.Playing;

        _countdownTimer = _matchDuration;

        _player1.SetMatchMoveEnable(true);
        _player2.SetMatchMoveEnable(true);

        targetSpawner.StartSpawning();
    }

    private void HandleTargetCaptured(PlayerSlot playerSlot, int targetId)
    {
        if (!IsServerActive() || _isPaused ||
            (_phase != MatchPhase.Playing && _phase != MatchPhase.SuddenDeath) ||
            targetId <= _lastCapturedTargetId)
            return;

        if (playerSlot == PlayerSlot.Player1)
            _player1Score++;
        else if (playerSlot == PlayerSlot.Player2)
            _player2Score++;
        else
            return;

        _lastCapturedTargetId = targetId;

        if (_phase == MatchPhase.SuddenDeath &&
            (_player1Score - _preSuddenDeathScore >= 5 ||
             _player2Score - _preSuddenDeathScore >= 5))
            SettlementResults();
    }

    private void SettlementResults()
    {
        if (_player1Score > _player2Score)
            EndMatch(PlayerSlot.Player1);
        else if (_player2Score > _player1Score)
            EndMatch(PlayerSlot.Player2);
        else
        {
            // 常规时间平分时保留当前分数，并进入先追加 5 分获胜的突然死亡阶段
            _phase = MatchPhase.SuddenDeath;
            _countdownTimer = 0;
            _preSuddenDeathScore = _player1Score;
        }
    }

private void EndMatch(PlayerSlot winner)
    {
        _isPaused = false;
        _resumeCountdownTimer = 0f;
        _phase = MatchPhase.Finished;
        _countdownTimer = 0;
        _winner = winner;

        if (_player1 != null)
            _player1.SetMatchMoveEnable(false);
        if (_player2 != null)
            _player2.SetMatchMoveEnable(false);

        targetSpawner.StopSpawning();
    }

    public void RegisterPlayer(PlayerController player)
    {
        if (!IsServerActive())
            return;

        player.SetMatchMoveEnable(false);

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

        if (_player1 != null)
            _player1.SetMatchMoveEnable(false);

        if (_player2 != null)
            _player2.SetMatchMoveEnable(false);
    }
    private static bool IsServerActive()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
    }

}
