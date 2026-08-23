using UnityEngine;

public static class PlayerMovement
{
    public static Vector2 CalculateVelocity(
        Vector2 velocity,
        PlayerInputState input,
        bool isGrounded,
        float moveSpeed,
        float jumpSpeed,
        float jumpReleaseMultiplier)
    {
        velocity.x = input.MoveAxis * moveSpeed * (isGrounded ? 1f : 0.75f);

        if (input.JumpPressed && isGrounded)
            velocity.y = jumpSpeed;

        if (input.JumpReleased && velocity.y > 0f)
            velocity.y *= jumpReleaseMultiplier;

        return velocity;
    }

    public static bool IsGrounded(Vector2 center, Vector2 size, LayerMask groundMask)
    {
        return Physics2D.OverlapBox(center, size, 0f, groundMask);
    }
}
