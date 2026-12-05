using UnityEngine;
using UnityEngine.InputSystem;

// Wall hang: after the hook pulls the player to a wall, the player sticks to it.
// A/D turns the face (toward or away from the wall). Space: facing the wall = jump up along it,
// facing away = kick off sideways. Works only together with GrappleHook.
[RequireComponent(typeof(PlayerMovement))]
public class WallHang : MonoBehaviour
{
    [Header("Wall jump (facing the wall)")]
    // climbJumpHeight: how high the jump along the wall goes (units). Higher = jumps higher.
    public float climbJumpHeight = 3f;

    [Header("Kick off (facing away)")]
    // kickOffHeight: how high the kick-off goes (units). Higher = flies higher.
    public float kickOffHeight = 2f;
    // kickOffSpeed: sideways speed of the kick-off. Higher = flies farther from the wall.
    public float kickOffSpeed = 9f;
    // kickOffControlDelay: seconds after the kick-off before A/D work again. Higher = longer, cleaner arc; 0 = instant control.
    public float kickOffControlDelay = 0.2f;

    [Header("Wall detection")]
    // minWallSteepness: how vertical a surface must be to stick (0..1). Higher = only straight walls; lower = slopes too.
    [Range(0f, 1f)] public float minWallSteepness = 0.7f;

    public bool IsHanging { get; private set; }

    PlayerMovement player;
    Rigidbody2D rb;
    SpriteRenderer sr;
    float wallSide;        // -1 = wall on the left, 1 = wall on the right
    bool facingWall;
    float lockTimer;

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
        rb = GetComponent<Rigidbody2D>();
        sr = GetComponent<SpriteRenderer>();
    }

    // Called by GrappleHook when the pull ends. normal = surface direction at the hook point.
    public void TryAttach(Vector2 normal)
    {
        if (Mathf.Abs(normal.x) < minWallSteepness) return; // floor or ceiling: do not stick

        wallSide = -Mathf.Sign(normal.x);
        facingWall = true;
        IsHanging = true;
        player.controlsLocked = true;
        rb.gravityScale = 0f;
        rb.linearVelocity = Vector2.zero;
        Face(wallSide);
    }

    public void Detach()
    {
        if (!IsHanging) return;
        IsHanging = false;
        player.controlsLocked = false;
        rb.gravityScale = player.fallGravity;
    }

    void Update()
    {
        // After a kick-off, keep the arc for a moment before giving control back
        if (lockTimer > 0f)
        {
            lockTimer -= Time.deltaTime;
            if (lockTimer <= 0f) player.controlsLocked = false;
            return;
        }
        if (!IsHanging) return;

        var kb = Keyboard.current;
        rb.linearVelocity = Vector2.zero;

        // A/D turns the face toward or away from the wall
        if (kb.aKey.wasPressedThisFrame) facingWall = wallSide < 0;
        if (kb.dKey.wasPressedThisFrame) facingWall = wallSide > 0;
        Face(facingWall ? wallSide : -wallSide);

        if (kb.spaceKey.wasPressedThisFrame)
        {
            if (facingWall) ClimbJump();
            else KickOff();
        }
    }

    void ClimbJump()
    {
        Detach();
        rb.gravityScale = player.riseGravity;
        rb.linearVelocity = new Vector2(0f, JumpSpeed(climbJumpHeight));
    }

    void KickOff()
    {
        Detach();
        rb.gravityScale = player.riseGravity;
        rb.linearVelocity = new Vector2(-wallSide * kickOffSpeed, JumpSpeed(kickOffHeight));
        if (kickOffControlDelay > 0f)
        {
            player.controlsLocked = true;
            lockTimer = kickOffControlDelay;
        }
    }

    float JumpSpeed(float height)
    {
        return Mathf.Sqrt(2f * Physics2D.gravity.magnitude * player.riseGravity * height);
    }

    void Face(float dir)
    {
        if (sr != null) sr.flipX = dir < 0;
    }
}