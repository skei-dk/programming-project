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

    [Header("Jump forgiveness")]
    // coyoteTime: seconds after walking off a ledge when you can still jump. Higher = more forgiving; 0 = off.
    public float coyoteTime = 0.1f;
    // jumpBufferTime: seconds a Space press is remembered before landing. Higher = earlier presses still jump; 0 = off.
    public float jumpBufferTime = 0.1f;

    [Header("Air momentum (after swing)")]
    // airMomentumDrag: horizontal slowdown in mid-air after releasing a swing when not opposing it. Lower = flies farther; 0 = no drag.
    public float airMomentumDrag = 1.5f;
    // airControlAcceleration: how fast A/D steers or brakes in mid-air after releasing a swing. Higher = sharper air control.
    public float airControlAcceleration = 25f;

    [Header("Ground check")]
    // groundLayer: layers that count as ground (set to Ground).
    public LayerMask groundLayer;
    // groundCheckDistance: how far below the feet we look for ground. Too high = can jump slightly in mid-air.
    public float groundCheckDistance = 0.05f;

    [Header("Noclip")]
    // noclipKey: key that toggles noclip mode on/off (also accepts Numpad minus when set to Minus).
    public Key noclipKey = Key.Minus;
    // noclipSpeed: free-flight speed while noclip is active. Higher = flies faster.
    public float noclipSpeed = 8f;

    public bool IsNoclip { get; private set; }

    Rigidbody2D rb;
    BoxCollider2D col;
    SpriteRenderer sr;
    Animator anim;
    WallHang wallHang;
    GrappleHook grappleHook;
    float coyoteTimer, bufferTimer;
    bool preserveAirMomentum;

    // Set by GrappleHook while it moves the player; walking, jumping and gravity are paused
    [HideInInspector] public bool controlsLocked;

    // Called by GrappleHook when releasing a swing so horizontal launch momentum isn't overwritten in mid-air
    public void PreserveAirMomentum()
    {
        preserveAirMomentum = true;
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<BoxCollider2D>();
        sr = GetComponent<SpriteRenderer>();
        anim = GetComponent<Animator>();
        wallHang = GetComponent<WallHang>();
        grappleHook = GetComponent<GrappleHook>();
        // Zero friction so the player slides down walls instead of sticking to them
        col.sharedMaterial = new PhysicsMaterial2D("NoFriction") { friction = 0f };
    }

    void SetNoclip(bool enabled)
    {
        IsNoclip = enabled;
        coyoteTimer = 0f;
        bufferTimer = 0f;
        preserveAirMomentum = false;

        if (enabled)
        {
            if (wallHang != null) wallHang.Detach();
            if (grappleHook != null) grappleHook.CancelHook();
            controlsLocked = false;
            col.enabled = false;
            rb.gravityScale = 0f;
            rb.linearVelocity = Vector2.zero;
        }
        else
        {
            col.enabled = true;
            rb.gravityScale = fallGravity;
            rb.linearVelocity = Vector2.zero;
        }
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb[noclipKey].wasPressedThisFrame || (noclipKey == Key.Minus && kb.numpadMinusKey.wasPressedThisFrame)))
        {
            SetNoclip(!IsNoclip);
        }

        if (IsNoclip)
        {
            float nx = 0f;
            float ny = 0f;
            if (kb != null)
            {
                if (kb.aKey.isPressed) nx -= 1f;
                if (kb.dKey.isPressed) nx += 1f;
                if (kb.sKey.isPressed) ny -= 1f;
                if (kb.wKey.isPressed) ny += 1f;
            }

            Vector2 dir = new Vector2(nx, ny);
            if (dir.sqrMagnitude > 1f) dir.Normalize();

            rb.gravityScale = 0f;
            rb.linearVelocity = dir * noclipSpeed;

            if (sr != null && nx != 0f)
                sr.flipX = nx < 0f;

            if (anim != null)
            {
                anim.SetFloat("Speed", Mathf.Abs(rb.linearVelocity.x));
                anim.SetBool("IsGrounded", false);
                anim.SetFloat("VelocityY", rb.linearVelocity.y);
            }
            return;
        }

        if (controlsLocked)
        {
            coyoteTimer = 0f;
            bufferTimer = 0f;
            preserveAirMomentum = false;
            return;
        }

        bool groundedNow = IsGrounded() && rb.linearVelocity.y <= 0.01f;
        if (groundedNow) preserveAirMomentum = false;

        float x = 0;
        if (Keyboard.current.aKey.isPressed) x -= 1;
        if (Keyboard.current.dKey.isPressed) x += 1;

        float vx;
        if (preserveAirMomentum)
        {
            vx = rb.linearVelocity.x;
            float dt = Time.deltaTime;
            if (x == 0f)
            {
                vx = Mathf.MoveTowards(vx, 0f, airMomentumDrag * dt);
            }
            else if (Mathf.Sign(x) == Mathf.Sign(vx) && Mathf.Abs(vx) > moveSpeed)
            {
                vx = Mathf.MoveTowards(vx, x * moveSpeed, airMomentumDrag * dt);
            }
            else
            {
                vx = Mathf.MoveTowards(vx, x * moveSpeed, airControlAcceleration * dt);
            }
        }
        else
        {
            vx = x * moveSpeed;
        }
        rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);

        // Coyote time: refresh the timer while standing, count down in the air
        if (IsGrounded() && rb.linearVelocity.y <= 0.01f) coyoteTimer = coyoteTime;
        else coyoteTimer -= Time.deltaTime;

        // Jump buffer: remember the Space press for a short time
        if (Keyboard.current.spaceKey.wasPressedThisFrame) bufferTimer = jumpBufferTime;
        else bufferTimer -= Time.deltaTime;

        // Jump: start speed is chosen to reach exactly jumpHeight
        if (bufferTimer > 0f && coyoteTimer > 0f)
        {
            float g = Physics2D.gravity.magnitude * riseGravity;
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, Mathf.Sqrt(2f * g * jumpHeight));
            bufferTimer = 0f;
            coyoteTimer = 0f;
        }

        // Gravity by phase: hang at the peak, rise, fall
        float vy = rb.linearVelocity.y;
        if (Mathf.Abs(vy) < hangThreshold && !IsGrounded()) rb.gravityScale = hangGravity;
        else if (vy > 0) rb.gravityScale = riseGravity;
        else rb.gravityScale = fallGravity;

        // Clamp fall speed
        if (vy < -maxFallSpeed)
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, -maxFallSpeed);

        // Flip sprite horizontally to face movement direction
        if (sr != null && x != 0)
            sr.flipX = x < 0;

        // Update Animator parameters
        if (anim != null)
        {
            bool grounded = IsGrounded() && rb.linearVelocity.y <= 0.01f;
            anim.SetFloat("Speed", Mathf.Abs(rb.linearVelocity.x));
            anim.SetBool("IsGrounded", grounded);
            anim.SetFloat("VelocityY", rb.linearVelocity.y);
        }
    }

    // Casts the player box slightly down and checks if it hits ground
    public bool IsGrounded()
    {
        return Physics2D.BoxCast(col.bounds.center, col.bounds.size, 0f,
                                 Vector2.down, groundCheckDistance, groundLayer);
    }
}