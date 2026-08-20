using UnityEngine;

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
    public Transform respawnPoint;
    public float deadY = -6.5f;

    [Header("Player ID")]
    public int playerID = 1;

    private float _moveInput;
    private float _jumpMulti = 0.4f;
    private bool _jumpPressed;
    private bool _jumpReleased;

    private float _respawnLockTime = 3f;
    private float _blinkTnterval = 0.2f;
    private bool _isRespawning;
    private float _respawnLockTimer;
    private bool _isBlinking;
    private float _blinkTimer;

    private bool _isFacingRight = true;


    private Rigidbody2D _body;
    private Transform _visualRoot;
    private SpriteRenderer[] _spriteRenderers;

    private void Awake()
    {
        _body = GetComponent<Rigidbody2D>();

        _visualRoot = transform.Find("VisualRoot");
        _spriteRenderers = GetComponentsInChildren<SpriteRenderer>();
    }

    // Update is called once per frame
    void Update()
    {
        if (_isRespawning)  return;

        _moveInput = Input.GetAxis("Horizontal");

        UpdateFacing();

        // 按 W 跳跃
        if (Input.GetKeyDown(KeyCode.W))
            _jumpPressed = true;
        if (Input.GetKeyUp(KeyCode.W))
            _jumpReleased = true;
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
            velocity.x = _moveInput * moveSpeed;
        else
            velocity.x = _moveInput * moveSpeed * 0.75f;

        // 按下时给予完整起跳速度
        if (_jumpPressed && isGrounded)
            velocity.y = jumpSpeed;
        // 上升阶段提前松开，立即削减上升速度
        if (_jumpReleased && velocity.y > 0f)
            velocity.y *= _jumpMulti;

        _body.velocity = velocity;

        _jumpPressed = false;
        _jumpReleased = false;
    }

    private void UpdateFacing()
    {
        if (_moveInput == 0f)   return;

        bool _nowInputDir = _moveInput > 0 ? true : false;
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
        _blinkTimer = _blinkTnterval;

        _moveInput = 0f;
        _jumpPressed = false;
        _jumpReleased = false;
        _body.velocity = Vector2.zero;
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
            return;
        }

        if (_blinkTimer <= 0f)
        {
            _blinkTimer = _blinkTnterval;
            foreach (var renderer in _spriteRenderers)
            {
                renderer.enabled = _isBlinking;
            }
            _isBlinking = !_isBlinking;
        }
    }
}
