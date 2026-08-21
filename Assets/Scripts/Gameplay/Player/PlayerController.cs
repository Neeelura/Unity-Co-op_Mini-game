using UnityEngine;

public class PlayerController : MonoBehaviour
{
    [Header("Player Slot")]
    public PlayerSlot playerSlot = PlayerSlot.None;

    [Header("Movement Settings")]
    public float moveSpeed = 5f;
    public float jumpSpeed = 8f;

    [Header("Ground Check Settings")]
    public Transform groundCheck;
    public Vector2 groundCheckSize = new(0.5f, 0.1f);
    public LayerMask groundMask;

    [Header("Respawn Settings")]
    public Transform respawnPoint;
    public float deadY = -6.5f;

    private float _jumpMulti = 0.4f;

    private bool _matchCanMove;

    private bool _isRespawning;
    private float _respawnLockTime = 3f;
    private float _respawnLockTimer;
    private float _blinkInterval = 0.2f;
    private bool _isBlinking;
    private float _blinkTimer;

    private bool _isFacingRight = true;

    public bool IsRespawning => _isRespawning;

    private Rigidbody2D _body;
    private PlayerInputReader _reader;
    private Transform _visualRoot;
    private SpriteRenderer[] _spriteRenderers;

    private void Awake()
    {
        _body = GetComponent<Rigidbody2D>();
        _reader = GetComponent<PlayerInputReader>();

        _visualRoot = transform.Find("VisualRoot");

        _spriteRenderers = GetComponentsInChildren<SpriteRenderer>();
    }

    private void FixedUpdate()
    {
        if (_isRespawning)
        {
            Respawn();
            return;
        }

        if (transform.position.y < deadY)
        {
            Dead();
            return;
        }

        Movement();
    }

    private void Movement()
    {
        bool isGrounded = Physics2D.OverlapBox(groundCheck.position, groundCheckSize, 0f, groundMask);

        Vector2 velocity = _body.velocity;

        if (isGrounded)
            velocity.x = _reader.MoveAxis * moveSpeed;
        else
            velocity.x = _reader.MoveAxis * moveSpeed * 0.75f;

        // 按下时给予完整起跳速度
        if (_reader.JumpPressed && isGrounded)
            velocity.y = jumpSpeed;
        // 上升阶段提前松开，立即削减上升速度
        if (_reader.JumpReleased && velocity.y > 0f)
            velocity.y *= _jumpMulti;

        _body.velocity = velocity;

        UpdateFacing();
    }

    private void UpdateFacing()
    {
        if (_reader.MoveAxis == 0f)   return;

        bool _nowInputDir = _reader.MoveAxis > 0 ? true : false;
        if (_nowInputDir != _isFacingRight)
        {
            _isFacingRight = _nowInputDir;
            Vector3 scale = _visualRoot.transform.localScale;
            scale.x *= -1;
            _visualRoot.transform.localScale = scale;
        }
    }

    private void Dead()
    {
        _isRespawning = true;
        _respawnLockTimer = _respawnLockTime;
        _blinkTimer = _blinkInterval;

        RefreshMoveState();
        
        if (!_isFacingRight)
        {
            _isFacingRight = true;
            Vector3 scale = _visualRoot.transform.localScale;
            scale.x *= -1;
            _visualRoot.transform.localScale = scale;
        }
        _body.position = respawnPoint.position;
    }

    private void Respawn()
    {
        _respawnLockTimer -= Time.fixedDeltaTime;
        _blinkTimer -= Time.fixedDeltaTime;

        if (_respawnLockTimer <= 0f)
        {
            _isRespawning = false;
            foreach (var renderer in _spriteRenderers)
            {
                renderer.enabled = true;
            }
            RefreshMoveState();
            return;
        }

        if (_blinkTimer <= 0f)
        {
            _blinkTimer = _blinkInterval;
            foreach (var renderer in _spriteRenderers)
            {
                renderer.enabled = _isBlinking;
            }
            _isBlinking = !_isBlinking;
        }
    }

    public void SetMatchMoveEnable(bool canMove)
    {
        _matchCanMove = canMove;
        RefreshMoveState();
    }

    public void Configure(PlayerSlot slot, Transform spawnPoint)
    {
        playerSlot = slot;
        respawnPoint = spawnPoint;
        ResetToSpawn();
    }

    private void RefreshMoveState()
    {
        bool canMove = _matchCanMove && !_isRespawning;

        _reader.SetInputEnabled(canMove);
        if (!canMove)
            _body.velocity = Vector2.zero;
    }

    public void ResetToSpawn()
    {
        _isRespawning = false;
        _isBlinking = false;
        _respawnLockTimer = 0f;
        _blinkTimer = 0f;

        _body.velocity = Vector2.zero;
        _body.position = respawnPoint.position;

        foreach (SpriteRenderer renderer in _spriteRenderers)
        {
            renderer.enabled = true;
        }

        RefreshMoveState();
    }
}
