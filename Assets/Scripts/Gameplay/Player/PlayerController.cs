using UnityEngine;

/// <summary>
/// 在 Owner 客户端运行移动、平台碰撞、掉落重生和重生锁定。
/// </summary>
public class PlayerController : MonoBehaviour
{
    [Header("Movement Settings")]
    public float moveSpeed = 5f;
    public float jumpSpeed = 8f;

    [Header("Ground Check Settings")]
    public Transform groundCheck;
    public Vector2 groundCheckSize = new(0.5f, 0.1f);
    public LayerMask groundMask;

    [Header("Respawn Settings")]
    public float deadY = -6.5f;

    private const float JumpReleaseMultiplier = 0.4f;
    private const float RespawnLockTime = 3f;
    private const float BlinkInterval = 0.2f;

    private PlayerInputReader _inputReader;
    private Rigidbody2D _body;
    private Transform _visualRoot;
    private SpriteRenderer[] _spriteRenderers;
    private Vector2 _respawnPosition;
    private PlayerSlot _playerSlot;
    private float _visualFacingScaleX;
    private float _respawnLockTimer;
    private bool _matchCanMove;
    private bool _isFacingRight = true;
    private bool _isRespawning;
    private bool _isConfigured;

    public bool IsRespawning => _isRespawning;
    public bool IsFacingRight => _isFacingRight;
    public PlayerSlot Slot => _playerSlot;

    private void Awake()
    {
        _inputReader = GetComponent<PlayerInputReader>();
        _body = GetComponent<Rigidbody2D>();
        _visualRoot = transform.Find("VisualRoot");
        _visualFacingScaleX = Mathf.Abs(_visualRoot.localScale.x);
        _spriteRenderers = GetComponentsInChildren<SpriteRenderer>();
    }

private void FixedUpdate()
    {
        if (!_isConfigured || !_matchCanMove || _isRespawning)
            return;

        if (_body.position.y < deadY)
        {
            BeginRespawn();
            return;
        }

        PlayerInputState input = _inputReader.ConsumeInput();
        bool isGrounded = PlayerMovement.IsGrounded(
            groundCheck.position,
            groundCheckSize,
            groundMask);

        _body.velocity = PlayerMovement.CalculateVelocity(
            _body.velocity,
            input,
            isGrounded,
            moveSpeed,
            jumpSpeed,
            JumpReleaseMultiplier);

        if (input.MoveAxis != 0f)
            ApplyFacing(input.MoveAxis > 0f);
    }

    private void BeginRespawn()
    {
        _isRespawning = true;
        _respawnLockTimer = RespawnLockTime;
        MoveToSpawnPoint();
    }

    private void Update()
    {
        if (!_isRespawning)
            return;

        if (_matchCanMove)
            _respawnLockTimer -= Time.deltaTime;

        if (_respawnLockTimer <= 0f)
        {
            _isRespawning = false;
            RefreshMovement();
        }

        UpdateBlink(_isRespawning);
    }

    public void SetMovementEnabled(bool canMove)
    {
        if (_matchCanMove == canMove)
            return;

        _matchCanMove = canMove;
        RefreshMovement();
    }

    private void RefreshMovement()
    {
        bool enabledNow = _isConfigured && _matchCanMove && !_isRespawning;
        _inputReader.enabled = enabledNow;
        _body.simulated = enabledNow;
        if (!enabledNow)
        {
            _inputReader.ClearInput();
            _body.velocity = Vector2.zero;
        }
    }

    public void ApplyPresentation(bool facingRight, bool isRespawning)
    {
        ApplyFacing(facingRight);
        UpdateBlink(isRespawning);
    }

    private void UpdateBlink(bool isRespawning)
    {
        bool visible = !isRespawning || Mathf.FloorToInt(Time.time / BlinkInterval) % 2 == 0;
        foreach (SpriteRenderer renderer in _spriteRenderers)
            renderer.enabled = visible;
    }

    public void Configure(PlayerSlot slot, Vector2 spawnPosition)
    {
        _playerSlot = slot;
        _respawnPosition = spawnPosition;
        _isConfigured = true;
        ResetToSpawn();
    }

public void ResetToSpawn()
    {
        if (!_isConfigured)
            return;

        _isRespawning = false;
        _respawnLockTimer = 0f;
        MoveToSpawnPoint();
    }

    private void MoveToSpawnPoint()
    {
        _inputReader.ClearInput();
        _body.velocity = Vector2.zero;
        transform.position = _respawnPosition;
        _body.position = _respawnPosition;
        RefreshMovement();
        UpdateBlink(_isRespawning);
        ApplyFacing(true);
    }

    private void ApplyFacing(bool facingRight)
    {
        _isFacingRight = facingRight;
        Vector3 scale = _visualRoot.localScale;
        scale.x = facingRight ? _visualFacingScaleX : -_visualFacingScaleX;
        _visualRoot.localScale = scale;
    }
}
