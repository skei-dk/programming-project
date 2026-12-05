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
    // handSpeed: initial speed when thrown (and bounce speed). Higher = faster launch.
    public float handSpeed = 35f;
    // minFlySpeed: lowest speed near the end of the throw. Lower = slower tip; keep > 0.
    public float minFlySpeed = 6f;
    // slowdownStart: fraction of throw distance (0..1) where slowdown begins. 0 = slows from start; 0.5 = slows in second half.
    [Range(0f, 0.95f)] public float slowdownStart = 0.25f;
    // slowdownCurve: shape of the slowdown. 1 = linear; > 1 = stays fast in the middle, drops more toward the end.
    public float slowdownCurve = 1.5f;
    // grabRange: max length left over when hitting a surface that still lets the hook grab. Higher = easier to grab; lower = needs precise charge.
    public float grabRange = 3f;
    // bounceDistance: how far the hand bounces up and sideways on overshoot. Higher = bigger bounce.
    public float bounceDistance = 1.5f;
    // hookLayer: layers the hook can hit (set to Ground).
    public LayerMask hookLayer;
    // lineWidth: line thickness in units (1/16 = one pixel). Higher = thicker line.
    public float lineWidth = 0.0625f;

    [Header("Return")]
    // returnStartSpeed: initial speed when the hook begins returning. Higher = snappier start; 0 = starts from rest.
    public float returnStartSpeed = 6f;
    // returnAcceleration: constant acceleration (units/s^2) while returning to the player. Higher = whips back faster.
    public float returnAcceleration = 120f;

    [Header("Pull")]
    // pullStartSpeed: slow initial speed when the player starts being pulled. Lower = slower start; keep > 0.
    public float pullStartSpeed = 5f;
    // pullSpeed: peak speed the player reaches near the end of the pull. Higher = faster finish.
    public float pullSpeed = 24f;
    // pullAccelStart: fraction of pull distance (0..1) where acceleration begins. 0 = speeds up from start; 0.2 = brief slow start.
    [Range(0f, 0.95f)] public float pullAccelStart = 0.15f;
    // pullAccelCurve: shape of the ramp-up. 1 = linear; > 1 = slower at the start, stronger rush toward the end.
    public float pullAccelCurve = 1.6f;
    // stopDistance: the pull ends this close to the hook point. Higher = stops farther from the wall.
    public float stopDistance = 0.6f;
    // maxPullTime: safety limit for one pull in seconds. Lower = pull gives up sooner when stuck.
    public float maxPullTime = 1.5f;

    enum State { Idle, Charging, Flying, Bouncing, Returning, Pulling }
    State state = State.Idle;

    PlayerMovement player;
    WallHang wallHang;
    Rigidbody2D rb;
    LineRenderer line;
    ButtonControl heldButton;

    float chargeStart, charge, throwDistance, traveled, timer, returnSpeed, pullStartDistance;
    Vector2 handPos, dir, hookPoint, hookNormal, lastPos;

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
        wallHang = GetComponent<WallHang>();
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
                if (traveled >= bounceDistance) StartReturn();
                break;

            case State.Returning:
                returnSpeed += Mathf.Max(0f, returnAcceleration) * dt;
                handPos = Vector2.MoveTowards(handPos, rb.position, Mathf.Max(0.1f, returnSpeed) * dt);
                if (Vector2.Distance(handPos, rb.position) < 0.1f) state = State.Idle;
                break;

            case State.Pulling:
                if (kb.spaceKey.wasPressedThisFrame) BreakHook();
                break;
        }

        UpdateVisuals();
    }

    void FixedUpdate()
    {
        if (state != State.Pulling) return;

        // Pull starts slow, then accelerates like a spring toward the hook point; stop when close, stuck, or too long
        timer += Time.fixedDeltaTime;
        Vector2 toHook = hookPoint - rb.position;
        float dist = toHook.magnitude;

        float span = Mathf.Max(0.0001f, pullStartDistance - stopDistance);
        float progress = Mathf.Clamp01((pullStartDistance - dist) / span);
        float speed = Mathf.Max(0.1f, pullStartSpeed);
        if (progress > pullAccelStart)
        {
            float t = (progress - pullAccelStart) / Mathf.Max(0.0001f, 1f - pullAccelStart);
            float factor = Mathf.Pow(Mathf.Clamp01(t), Mathf.Max(0.01f, pullAccelCurve));
            speed = Mathf.Lerp(speed, Mathf.Max(speed, pullSpeed), factor);
        }

        float minStep = Mathf.Min(0.02f, speed * Time.fixedDeltaTime * 0.25f);
        bool stuck = timer > 0.1f && (rb.position - lastPos).sqrMagnitude < minStep * minStep;
        if (dist <= stopDistance || stuck || timer >= maxPullTime)
        {
            rb.linearVelocity = Vector2.zero;
            Unlock();
            StartReturn();
            // Reached a wall: stick to it (floor or ceiling = just let go)
            if (wallHang != null && (dist <= stopDistance || stuck)) wallHang.TryAttach(hookNormal);
            return;
        }
        lastPos = rb.position;
        speed = Mathf.Min(speed, dist / Time.fixedDeltaTime);
        rb.linearVelocity = (toHook / dist) * speed;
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

    // Moves the hand forward with spring-like slowdown near the end and checks if it hit a surface on the way
    void Fly(float dt)
    {
        float progress = throwDistance > 0.0001f ? Mathf.Clamp01(traveled / throwDistance) : 1f;
        float speed = handSpeed;
        if (progress > slowdownStart)
        {
            float t = (progress - slowdownStart) / Mathf.Max(0.0001f, 1f - slowdownStart);
            float factor = Mathf.Pow(Mathf.Clamp01(t), Mathf.Max(0.01f, slowdownCurve));
            speed = Mathf.Lerp(handSpeed, Mathf.Max(0.1f, minFlySpeed), factor);
        }

        float step = Mathf.Min(speed * dt, throwDistance - traveled);
        RaycastHit2D hit = Physics2D.Raycast(handPos, dir, step, hookLayer);
        if (hit.collider != null)
        {
            handPos = hit.point;
            float leftover = throwDistance - traveled - hit.distance;
            if (leftover <= grabRange) Grab(hit.point, hit.normal);
            else Bounce(hit.normal);
            return;
        }
        handPos += dir * step;
        traveled += step;
        if (traveled >= throwDistance - 0.001f) StartReturn(); // missed
    }

    void Grab(Vector2 point, Vector2 normal)
    {
        if (wallHang != null) wallHang.Detach();
        hookPoint = point;
        hookNormal = normal;
        pullStartDistance = Vector2.Distance(rb.position, point);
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
        rb.linearVelocity = Vector2.zero;
        Unlock();
        StartReturn();
    }

    void StartReturn()
    {
        returnSpeed = Mathf.Max(0f, returnStartSpeed);
        state = State.Returning;
    }

    void Unlock()
    {
        rb.gravityScale = player.fallGravity;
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