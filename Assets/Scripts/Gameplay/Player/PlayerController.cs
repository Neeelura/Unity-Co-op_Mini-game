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
    private float _blinkTimer;
    private bool _matchCanMove;
    private bool _isFacingRight = true;
    private bool _isRespawning;
    private bool _isBlinking;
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
        _blinkTimer = BlinkInterval;
        _isBlinking = false;
        _inputReader.ClearInput();
        _body.simulated = false;
        _body.velocity = Vector2.zero;
        PlaceAtRespawnPosition();
        ApplyFacing(true);
    }

private void UpdateRespawn(float deltaTime)
    {
        _body.velocity = Vector2.zero;
        PlaceAtRespawnPosition();
        _respawnLockTimer -= deltaTime;
        _blinkTimer -= deltaTime;

        if (_respawnLockTimer <= 0f)
        {
            _inputReader.ClearInput();
            _isRespawning = false;
            SetRenderersVisible(true);
            PlaceAtRespawnPosition();
            _body.simulated = _matchCanMove;
            return;
        }

        if (_blinkTimer <= 0f)
        {
            _blinkTimer = BlinkInterval;
            _isBlinking = !_isBlinking;
            SetRenderersVisible(!_isBlinking);
        }
    }

public void SetMatchMoveEnable(bool canMove)
    {
        if (_matchCanMove != canMove)
            _inputReader.ClearInput();

        _matchCanMove = canMove;
        _body.simulated = canMove && !_isRespawning;

        if (!canMove)
        {
            _inputReader.ClearInput();
            _body.velocity = Vector2.zero;
        }
    }

    public void ApplyPresentation(bool facingRight, bool isRespawning)
    {
        ApplyFacing(facingRight);
        bool visible = !isRespawning || Mathf.FloorToInt(Time.time / BlinkInterval) % 2 == 0;
        SetRenderersVisible(visible);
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
        _isBlinking = false;
        _respawnLockTimer = 0f;
        _blinkTimer = 0f;
        _inputReader.ClearInput();
        _body.simulated = false;
        _body.velocity = Vector2.zero;
        PlaceAtRespawnPosition();
        _body.simulated = _matchCanMove;
        SetRenderersVisible(true);
        ApplyFacing(true);
    }

    private void ApplyFacing(bool facingRight)
    {
        _isFacingRight = facingRight;
        Vector3 scale = _visualRoot.localScale;
        scale.x = facingRight ? _visualFacingScaleX : -_visualFacingScaleX;
        _visualRoot.localScale = scale;
    }

    private void SetRenderersVisible(bool visible)
    {
        foreach (SpriteRenderer renderer in _spriteRenderers)
            renderer.enabled = visible;
    }


private void Update()
    {
        if (_isConfigured && _matchCanMove && _isRespawning)
            UpdateRespawn(Time.deltaTime);
    }


private void PlaceAtRespawnPosition()
    {
        transform.position = _respawnPosition;
        _body.position = _respawnPosition;
    }
}
