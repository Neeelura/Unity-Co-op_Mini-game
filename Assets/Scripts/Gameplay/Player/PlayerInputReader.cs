using UnityEngine;

public class PlayerInputReader : MonoBehaviour
{
    [Header("Input Settings")]
    public KeyCode leftKey = KeyCode.A;
    public KeyCode rightKey = KeyCode.D;
    public KeyCode jumpKey = KeyCode.W;

    private float _moveAxis;
    private bool _inputEnabled = true;
    private bool _jumpPressed;
    private bool _jumpReleased;

    public float MoveAxis
    {
        get { return _moveAxis; }
        private set { _moveAxis = value; }
    }
    public bool JumpPressed
    {
        get
        {
            bool temp = _jumpPressed;
            _jumpPressed = false;
            return temp;
        }
        private set { _jumpPressed = value; }
    }
    public bool JumpReleased
    {
        get
        {
            bool temp = _jumpReleased;
            _jumpReleased = false;
            return temp;
        }
        private set { _jumpReleased = value; }
    }

    void Update()
    {
        if (!_inputEnabled) return;

        _moveAxis = 0f;
        if (Input.GetKey(leftKey))
            _moveAxis -= 1f;
        if (Input.GetKey(rightKey))
            _moveAxis += 1f;

        if (Input.GetKeyDown(jumpKey))
            _jumpPressed = true;
        if (Input.GetKeyUp(jumpKey))
            _jumpReleased = true;
    }

    public void SetInputEnabled(bool enabled)
    {
        _inputEnabled = enabled;
        if (!_inputEnabled)
        {
            MoveAxis = 0f;
            _jumpPressed = false;
            _jumpReleased = false;
        }
    }
}
