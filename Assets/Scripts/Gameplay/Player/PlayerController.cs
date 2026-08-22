using UnityEngine;

/// <summary>
/// 使用外部输入驱动服务器权威运动，并处理朝向、死亡重生和移动锁定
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

    private Transform _respawnPoint;
    
    private float _jumpMulti = 0.4f;

    private bool _matchCanMove;
    private bool _isFacingRight = true;

    private bool _isRespawning;
    private float _respawnLockTime = 3f;
    private float _respawnLockTimer;
    private float _blinkInterval = 0.2f;
    private bool _isBlinking;
    private float _blinkTimer;

    private PlayerSlot _playerSlot;
    private PlayerInputState _input;
    private bool _positionSnapRequested;

    public bool IsRespawning => _isRespawning;
    public bool IsFacingRight => _isFacingRight;

    public PlayerSlot Slot => _playerSlot;

    private Rigidbody2D _body;
    private Transform _visualRoot;
    private SpriteRenderer[] _spriteRenderers;
    private float _visualFacingScaleX;


    private void Awake()
    {
        _body = GetComponent<Rigidbody2D>();
        _visualRoot = transform.Find("VisualRoot");
        _visualFacingScaleX = Mathf.Abs(_visualRoot.localScale.x);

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
        PlayerInputState input = ConsumeInput();

        if (!_matchCanMove)
            return;

        bool isGrounded = Physics2D.OverlapBox(groundCheck.position, groundCheckSize, 0f, groundMask);

        Vector2 velocity = _body.velocity;

        if (isGrounded)
            velocity.x = input.MoveAxis * moveSpeed;
        else
            velocity.x = input.MoveAxis * moveSpeed * 0.75f;

        // 按下时给予完整起跳速度
        if (input.JumpPressed && isGrounded)
            velocity.y = jumpSpeed;
        // 上升阶段提前松开，立即削减上升速度
        if (input.JumpReleased && velocity.y > 0f)
            velocity.y *= _jumpMulti;

        _body.velocity = velocity;

        UpdateFacing(input.MoveAxis);
    }

    
    private PlayerInputState ConsumeInput()
    {
        PlayerInputState result = _input;
        _input.JumpPressed = false;
        _input.JumpReleased = false;
        return result;
    }

    private void UpdateFacing(float moveAxis)
    {
        if (moveAxis == 0f)
            return;

        ApplyFacing(moveAxis > 0f);
    }

    private void Dead()
    {
        // 掉出场景后立即回到出生点，并在锁定期间通过闪烁表示不可移动
        _isRespawning = true;
        _respawnLockTimer = _respawnLockTime;
        _blinkTimer = _blinkInterval;

        RefreshMoveState();
        ApplyFacing(true);
        _body.position = _respawnPoint.position;
        _positionSnapRequested = true;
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

    /// <summary>
    /// 客户端根据服务器复制的状态更新纯表现，不参与移动和重生判定。
    /// </summary>
    public void ApplyPresentation(bool facingRight, bool isRespawning)
    {
        ApplyFacing(facingRight);

        bool visible = !isRespawning || Mathf.FloorToInt(Time.time / _blinkInterval) % 2 == 0;
        foreach (SpriteRenderer renderer in _spriteRenderers)
            renderer.enabled = visible;
    }


    /// <summary>
    /// 接收服务器从网络层得到的最新输入意图
    /// </summary>
    public void SetInput(PlayerInputState input)
    {
        _input.MoveAxis = input.MoveAxis;

        // 锁定期间仍记录方向键，但不保留可能导致解锁后自动跳跃的瞬时输入
        if (!_matchCanMove || _isRespawning)
            return;

        _input.JumpPressed |= input.JumpPressed;
        _input.JumpReleased |= input.JumpReleased;
    }

    public void Configure(PlayerSlot slot, Transform spawnPoint)
    {
        // 网络玩家生成后，由服务器注入槽位和场景中的出生点
        _playerSlot = slot;
        _respawnPoint = spawnPoint;
        ResetToSpawn();
    }

    private void RefreshMoveState()
    {
        bool canMove = _matchCanMove && !_isRespawning;

        if (!canMove)
        {
            _input.JumpPressed = false;
            _input.JumpReleased = false;
            _body.velocity = Vector2.zero;
        }
    }

    private void ApplyFacing(bool facingRight)
    {
        _isFacingRight = facingRight;

        Vector3 scale = _visualRoot.localScale;
        scale.x = facingRight ? _visualFacingScaleX : -_visualFacingScaleX;
        _visualRoot.localScale = scale;
    }


    public void ResetToSpawn()
    {
        _isRespawning = false;
        _isBlinking = false;
        _respawnLockTimer = 0f;
        _blinkTimer = 0f;

        _body.velocity = Vector2.zero;
        _body.position = _respawnPoint.position;
        _positionSnapRequested = true;

        foreach (SpriteRenderer renderer in _spriteRenderers)
        {
            renderer.enabled = true;
        }

        RefreshMoveState();
    }


    public bool ConsumePositionSnapRequest()
    {
        bool requested = _positionSnapRequested;
        _positionSnapRequested = false;
        return requested;
    }
}
