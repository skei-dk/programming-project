using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
    // moveSpeed: walkspeed: higher = faster; lower = slower. 0 = no movement.
    public float moveSpeed = 6f;

    [Header("Jump")]
    // jumpHeight: jump height in units (1 unit = 16 px). Higher = jumps higher.
    public float jumpHeight = 3f;
    // riseGravity: gravity multiplier while going up. Higher = snappier, shorter jump; lower = floatier.
    public float riseGravity = 3f;
    // hangThreshold: |vertical speed| below this counts as the jump peak. Higher = longer hang at the top.
    public float hangThreshold = 1.5f;
    // hangGravity: gravity multiplier at the peak. Lower = stronger hang; higher = barely any hang.
    public float hangGravity = 1.5f;
    // fallGravity: gravity multiplier while falling. Higher = falls faster and feels heavier.
    public float fallGravity = 5f;
    // maxFallSpeed: fall speed limit. Lower = slower, floatier fall; higher = faster drop.
    public float maxFallSpeed = 18f;

    [Header("Ground check")]
    // groundLayer: layers that count as ground (set to Ground).
    public LayerMask groundLayer;
    // groundCheckDistance: how far below the feet we look for ground. Too high = can jump slightly in mid-air.
    public float groundCheckDistance = 0.05f;

    Rigidbody2D rb;
    BoxCollider2D col;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<BoxCollider2D>();
        // Zero friction so the player slides down walls instead of sticking to them
        col.sharedMaterial = new PhysicsMaterial2D("NoFriction") { friction = 0f };
    }

    void Update()
    {
        float x = 0;
        if (Keyboard.current.aKey.isPressed) x -= 1;
        if (Keyboard.current.dKey.isPressed) x += 1;
        rb.linearVelocity = new Vector2(x * moveSpeed, rb.linearVelocity.y);

        // Jump: only from the ground; start speed is chosen to reach exactly jumpHeight
        if (Keyboard.current.spaceKey.wasPressedThisFrame && IsGrounded())
        {
            float g = Physics2D.gravity.magnitude * riseGravity;
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, Mathf.Sqrt(2f * g * jumpHeight));
        }

        // Gravity by phase: hang at the peak, rise, fall
        float vy = rb.linearVelocity.y;
        if (Mathf.Abs(vy) < hangThreshold && !IsGrounded()) rb.gravityScale = hangGravity;
        else if (vy > 0) rb.gravityScale = riseGravity;
        else rb.gravityScale = fallGravity;

        // Clamp fall speed
        if (vy < -maxFallSpeed)
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, -maxFallSpeed);
    }

    // Casts the player box slightly down and checks if it hits ground
    bool IsGrounded()
    {
        return Physics2D.BoxCast(col.bounds.center, col.bounds.size, 0f,
                                 Vector2.down, groundCheckDistance, groundLayer);
    }
}