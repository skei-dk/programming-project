using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// Grapple hook (one hand): hold LMB or RMB to charge, release to throw toward the cursor.
// Hits a surface with little length left = grabs and pulls the player. Too much length left = bounces off.
// Misses = comes back. Space while pulling breaks the hook.
[RequireComponent(typeof(PlayerMovement), typeof(LineRenderer))]
public class GrappleHook : MonoBehaviour
{
    [Header("Charge")]
    // minDistance: throw length on a quick click (units). Higher = short clicks reach farther.
    public float minDistance = 2f;
    // maxDistance: throw length at full charge (units). Higher = longer max reach.
    public float maxDistance = 10f;
    // fullChargeTime: seconds of holding to reach maxDistance. Lower = charges faster.
    public float fullChargeTime = 1f;
    // chargeDot: optional small sprite shown on the player while charging (can stay empty).
    public Transform chargeDot;

    [Header("Throw")]
    // handSpeed: how fast the hand flies out and back. Higher = faster hook.
    public float handSpeed = 35f;
    // grabRange: max length left over when hitting a surface that still lets the hook grab. Higher = easier to grab; lower = needs precise charge.
    public float grabRange = 3f;
    // bounceDistance: how far the hand bounces up and sideways on overshoot. Higher = bigger bounce.
    public float bounceDistance = 1.5f;
    // hookLayer: layers the hook can hit (set to Ground).
    public LayerMask hookLayer;
    // lineWidth: line thickness in units (1/16 = one pixel). Higher = thicker line.
    public float lineWidth = 0.0625f;

    [Header("Pull")]
    // pullSpeed: constant speed the player is pulled at. Higher = faster pull.
    public float pullSpeed = 16f;
    // stopDistance: the pull ends this close to the hook point. Higher = stops farther from the wall.
    public float stopDistance = 0.6f;
    // maxPullTime: safety limit for one pull in seconds. Lower = pull gives up sooner when stuck.
    public float maxPullTime = 1.5f;
    // breakHangTime: hang in the air after breaking the hook with Space. Higher = longer hang; 0 = falls at once.
    public float breakHangTime = 0.15f;

    enum State { Idle, Charging, Flying, Bouncing, Returning, Pulling, BreakHang }
    State state = State.Idle;

    PlayerMovement player;
    Rigidbody2D rb;
    LineRenderer line;
    ButtonControl heldButton;

    float chargeStart, charge, throwDistance, traveled, timer;
    Vector2 handPos, dir, hookPoint, lastPos;

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
        rb = GetComponent<Rigidbody2D>();
        line = GetComponent<LineRenderer>();
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.startWidth = line.endWidth = lineWidth;
        line.sortingOrder = 10;
        if (line.sharedMaterial == null) line.material = new Material(Shader.Find("Sprites/Default"));
        line.enabled = false;
        if (chargeDot != null) chargeDot.gameObject.SetActive(false);
    }

    void Update()
    {
        var mouse = Mouse.current;
        var kb = Keyboard.current;
        float dt = Time.deltaTime;

        switch (state)
        {
            case State.Idle:
                if (mouse.leftButton.wasPressedThisFrame) StartCharge(mouse.leftButton);
                else if (mouse.rightButton.wasPressedThisFrame) StartCharge(mouse.rightButton);
                break;

            case State.Charging:
                charge = Mathf.Clamp01((Time.time - chargeStart) / fullChargeTime);
                if (!heldButton.isPressed) Throw();
                break;

            case State.Flying:
                Fly(dt);
                break;

            case State.Bouncing:
                handPos += dir * handSpeed * dt;
                traveled += handSpeed * dt;
                if (traveled >= bounceDistance) state = State.Returning;
                break;

            case State.Returning:
                handPos = Vector2.MoveTowards(handPos, rb.position, handSpeed * dt);
                if (Vector2.Distance(handPos, rb.position) < 0.1f) state = State.Idle;
                break;

            case State.Pulling:
                if (kb.spaceKey.wasPressedThisFrame) BreakHook();
                break;

            case State.BreakHang:
                handPos = Vector2.MoveTowards(handPos, rb.position, handSpeed * dt);
                timer -= dt;
                if (timer <= 0f) { Unlock(); state = State.Returning; }
                break;
        }

        UpdateVisuals();
    }

    void FixedUpdate()
    {
        if (state == State.BreakHang) rb.linearVelocity = Vector2.zero;
        if (state != State.Pulling) return;

        // Pull at constant speed; stop when close, stuck against something, or too long
        timer += Time.fixedDeltaTime;
        Vector2 toHook = hookPoint - rb.position;
        bool stuck = timer > 0.1f && (rb.position - lastPos).sqrMagnitude < 0.0004f;
        if (toHook.magnitude <= stopDistance || stuck || timer >= maxPullTime)
        {
            rb.linearVelocity = Vector2.zero;
            Unlock();
            state = State.Returning;
            return;
        }
        lastPos = rb.position;
        rb.linearVelocity = toHook.normalized * pullSpeed;
    }

    void StartCharge(ButtonControl button)
    {
        heldButton = button;
        chargeStart = Time.time;
        charge = 0f;
        state = State.Charging;
    }

    void Throw()
    {
        Vector2 mouseWorld = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        dir = mouseWorld - rb.position;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.up;
        throwDistance = Mathf.Lerp(minDistance, maxDistance, charge);
        handPos = rb.position;
        traveled = 0f;
        state = State.Flying;
    }

    // Moves the hand forward and checks if it hit a surface on the way
    void Fly(float dt)
    {
        float step = Mathf.Min(handSpeed * dt, throwDistance - traveled);
        RaycastHit2D hit = Physics2D.Raycast(handPos, dir, step, hookLayer);
        if (hit.collider != null)
        {
            handPos = hit.point;
            float leftover = throwDistance - traveled - hit.distance;
            if (leftover <= grabRange) Grab(hit.point);
            else Bounce(hit.normal);
            return;
        }
        handPos += dir * step;
        traveled += step;
        if (traveled >= throwDistance - 0.001f) state = State.Returning; // missed
    }

    void Grab(Vector2 point)
    {
        hookPoint = point;
        timer = 0f;
        lastPos = rb.position + Vector2.one * 100f;
        player.controlsLocked = true;
        rb.gravityScale = 0f;
        state = State.Pulling;
    }

    // Overshoot: bounce up and away from the surface
    void Bounce(Vector2 normal)
    {
        float side = Mathf.Abs(normal.x) > 0.1f ? Mathf.Sign(normal.x) : -Mathf.Sign(dir.x);
        dir = new Vector2(side, 1f).normalized;
        traveled = 0f;
        state = State.Bouncing;
    }

    void BreakHook()
    {
        timer = breakHangTime;
        rb.linearVelocity = Vector2.zero;
        state = State.BreakHang;
    }

    void Unlock()
    {
        player.controlsLocked = false;
    }

    void UpdateVisuals()
    {
        if (chargeDot != null)
        {
            chargeDot.gameObject.SetActive(state == State.Charging);
            chargeDot.position = rb.position;
        }

        line.enabled = state != State.Idle && state != State.Charging;
        if (line.enabled)
        {
            line.SetPosition(0, rb.position);
            line.SetPosition(1, handPos);
        }
    }
}