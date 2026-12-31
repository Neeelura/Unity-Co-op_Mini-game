using UnityEngine;

/// <summary>
/// 只负责采集本地键盘输入，不处理玩家运动。
/// </summary>
public class PlayerInputReader : MonoBehaviour
{
    [Header("Input Settings")]
    [SerializeField] private KeyCode leftKey = KeyCode.A;
    [SerializeField] private KeyCode rightKey = KeyCode.D;
    [SerializeField] private KeyCode jumpKey = KeyCode.W;

    private PlayerInputState _input;

    private void Update()
    {
        _input.MoveAxis = 0f;
        if (Input.GetKey(leftKey))
            _input.MoveAxis -= 1f;
        if (Input.GetKey(rightKey))
            _input.MoveAxis += 1f;

        if (Input.GetKeyDown(jumpKey))
            _input.JumpPressed = true;
        if (Input.GetKeyUp(jumpKey))
            _input.JumpReleased = true;
    }

    public PlayerInputState ConsumeInput()
    {
        PlayerInputState result = _input;
        _input.JumpPressed = false;
        _input.JumpReleased = false;
        return result;
    }

    public void ClearInput()
    {
        _input = default;
    }
}
