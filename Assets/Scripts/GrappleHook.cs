using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// Grapple hooks (two hands): hold LMB or RMB to charge, release to throw toward the cursor.
// Hits a surface with little length left = grabs and pulls the player. Too much length left = bounces off.
// Misses = comes back. Space while pulling breaks the hook.
// LMB + RMB together = both hands fly symmetrically; cursor height sets the angle between them.
// Throwing one hand while the other is out sends the old one back.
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
    // chargeCurve: spring resistance curve while charging. 1 = linear; > 1 = fast at start, tighter/slower near max.
    public float chargeCurve = 2.5f;
    // chargeDot: optional small sprite shown near the cursor while charging (can stay empty).
    public Transform chargeDot;
    // chargeDotOffset: offset from the cursor in world units (default: slightly to the right).
    public Vector2 chargeDotOffset = new Vector2(0.5f, 0f);
    // Charge indicator colors: smoothly blends low -> mid -> high as you hold.
    public Color chargeColorLow = Color.green;
    public Color chargeColorMid = Color.yellow;
    public Color chargeColorHigh = Color.red;
    // chargeJitterStart: charge fraction (0..1) where the dot starts trembling (0.65 = 65%).
    [Range(0f, 0.99f)] public float chargeJitterStart = 0.65f;
    // chargeJitterStrength: max tremble radius in world units at 100% charge. 0 = off.
    public float chargeJitterStrength = 0.06f;
    // chargeScaleMin / chargeScaleMax: size multiplier of chargeDot from 0% to 100% charge.
    public float chargeScaleMin = 0.7f;
    public float chargeScaleMax = 1.3f;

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
    // pullStartSpeed: initial speed when the player starts being pulled. Lower = gentler start; keep > 0.
    public float pullStartSpeed = 5f;
    // pullAcceleration: constant acceleration (units/s^2) over time while pulling. Higher = speeds up faster.
    public float pullAcceleration = 45f;
    // pullSpeed: max speed limit during the pull (0 = no limit). Higher = faster top speed.
    public float pullSpeed = 24f;
    // stopDistance: the pull ends this close to the hook point. Higher = stops farther from the wall.
    public float stopDistance = 0.6f;
    // maxPullTime: safety limit for one pull in seconds. Lower = pull gives up sooner when stuck.
    public float maxPullTime = 1.5f;

    [Header("Two hooks")]
    // dualPressWindow: seconds between LMB and RMB presses that still count as "both together". Higher = easier dual throw; lower = must press at the same moment.
    public float dualPressWindow = 0.12f;
    // dualStopDistance: dual pull ends this close to the line between both hooks. Higher = stops earlier.
    public float dualStopDistance = 0.1f;

    enum State { Idle, Charging, Flying, Bouncing, Returning, Attached }

    // One hand of the skeleton: 0 = LMB, 1 = RMB
    class Hand
    {
        public State state = State.Idle;
        public ButtonControl button;
        public LineRenderer line;
        public Vector2 pos, dir, hookPoint, hookNormal;
        public float throwDistance, traveled, returnSpeed;
    }

    readonly Hand[] hands = { new Hand(), new Hand() };

    PlayerMovement player;
    WallHang wallHang;
    Rigidbody2D rb;
    SpriteRenderer chargeDotRenderer;
    Vector3 chargeDotBaseScale;

    float chargeStart, charge, timer, currentPullSpeed;
    Vector2 lastPos;

    // Dual throw: both hands thrown together; no new throws until both are back
    bool dualThrow;
    // Pull state: who pulls (one hand or both) and where to
    bool pulling, dualPull, dualHanging;
    public bool IsDualHanging => dualHanging;
    Hand pullHand;
    Vector2 pullTarget;
    float pullStopDistance;

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
        wallHang = GetComponent<WallHang>();
        rb = GetComponent<Rigidbody2D>();
        LineRenderer line = GetComponent<LineRenderer>();
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.startWidth = line.endWidth = lineWidth;
        line.sortingOrder = 10;
        if (line.sharedMaterial == null) line.material = new Material(Shader.Find("Sprites/Default"));
        line.enabled = false;
        if (chargeDot != null)
        {
            chargeDotRenderer = chargeDot.GetComponentInChildren<SpriteRenderer>(true);
            chargeDotBaseScale = chargeDot.localScale;
            chargeDot.gameObject.SetActive(false);
        }

        // Second hand gets its own line on a child object with the same look
        var second = new GameObject("SecondHandLine").AddComponent<LineRenderer>();
        second.transform.SetParent(transform, false);
        second.positionCount = 2;
        second.useWorldSpace = true;
        second.startWidth = second.endWidth = lineWidth;
        second.startColor = line.startColor;
        second.endColor = line.endColor;
        second.sortingOrder = line.sortingOrder;
        second.sharedMaterial = line.sharedMaterial;
        second.enabled = false;

        hands[0].line = line;
        hands[1].line = second;
    }

    void Update()
    {
        var mouse = Mouse.current;
        var kb = Keyboard.current;
        float dt = Time.deltaTime;

        if (mouse.leftButton.wasPressedThisFrame) TryStartCharge(0, mouse.leftButton);
        if (mouse.rightButton.wasPressedThisFrame) TryStartCharge(1, mouse.rightButton);

        // Charging: throw as soon as a charging button is released (disabled while hanging)
        bool hanging = wallHang != null && wallHang.IsHanging;
        bool anyCharging = false, released = false;
        foreach (var h in hands)
        {
            if (h.state != State.Charging) continue;
            if (hanging) { h.state = State.Idle; continue; }
            anyCharging = true;
            if (!h.button.isPressed) released = true;
        }
        if (anyCharging)
        {
            float t = Mathf.Clamp01((Time.time - chargeStart) / Mathf.Max(0.01f, fullChargeTime));
            charge = 1f - Mathf.Pow(1f - t, Mathf.Max(0.01f, chargeCurve));
            if (released) Throw();
        }

        foreach (var h in hands)
        {
            switch (h.state)
            {
                case State.Flying:
                    Fly(h, dt);
                    break;

                case State.Bouncing:
                    h.pos += h.dir * handSpeed * dt;
                    h.traveled += handSpeed * dt;
                    if (h.traveled >= bounceDistance) { StartReturn(h); CheckDualPull(); }
                    break;

                case State.Returning:
                    h.returnSpeed += Mathf.Max(0f, returnAcceleration) * dt;
                    h.pos = Vector2.MoveTowards(h.pos, rb.position, Mathf.Max(0.1f, h.returnSpeed) * dt);
                    if (Vector2.Distance(h.pos, rb.position) < 0.1f) h.state = State.Idle;
                    break;
            }
        }

        if ((pulling || dualHanging) && kb.spaceKey.wasPressedThisFrame) BreakHook();

        // Dual cooldown ends when both hands are back
        if (dualThrow && hands[0].state == State.Idle && hands[1].state == State.Idle) dualThrow = false;

        UpdateVisuals();
    }

    void FixedUpdate()
    {
        if (dualHanging)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }
        if (!pulling) return;

        // Pull accelerates smoothly over time from pullStartSpeed up to pullSpeed; stop when close, stuck, or too long
        float dt = Time.fixedDeltaTime;
        timer += dt;
        Vector2 toHook = pullTarget - rb.position;
        float dist = toHook.magnitude;

        currentPullSpeed += Mathf.Max(0f, pullAcceleration) * dt;
        if (pullSpeed > 0f) currentPullSpeed = Mathf.Min(currentPullSpeed, Mathf.Max(pullStartSpeed, pullSpeed));
        float speed = Mathf.Max(0.1f, currentPullSpeed);

        float minStep = Mathf.Min(0.02f, speed * dt * 0.25f);
        bool stuck = timer > 0.1f && (rb.position - lastPos).sqrMagnitude < minStep * minStep;
        if (dist <= pullStopDistance || stuck || timer >= maxPullTime)
        {
            if (dualPull)
            {
                pulling = false;
                dualHanging = true;
                rb.linearVelocity = Vector2.zero;
                return;
            }
            bool reachedSurface = dist <= pullStopDistance || (stuck && dist <= pullStopDistance + 1f);
            EndPull(reachedSurface);
            return;
        }
        lastPos = rb.position;
        speed = Mathf.Min(speed, dist / dt);
        rb.linearVelocity = (toHook / dist) * speed;
    }

    void TryStartCharge(int index, ButtonControl button)
    {
        if (dualThrow) return; // both hooks must come back first
        if (wallHang != null && wallHang.IsHanging) return; // cannot throw while hanging on a wall or ceiling
        Hand h = hands[index];
        Hand other = hands[1 - index];
        if (h.state != State.Idle) return;

        // Other button pressed just before: both charge together (dual throw)
        if (other.state == State.Charging)
        {
            if (Time.time - chargeStart <= dualPressWindow)
            {
                h.state = State.Charging;
                h.button = button;
            }
            return;
        }

        h.state = State.Charging;
        h.button = button;
        chargeStart = Time.time;
        charge = 0f;
    }

    void Throw()
    {
        float distance = Mathf.Lerp(minDistance, maxDistance, charge);
        Hand a = hands[0], b = hands[1];

        if (a.state == State.Charging && b.state == State.Charging)
        {
            // Dual: symmetric around the vertical. Cursor at screen center = 180 deg between lines, halfway up = 90 deg.
            float y = Mouse.current.position.ReadValue().y;
            float t = Mathf.Clamp((y - Screen.height * 0.5f) / (Screen.height * 0.5f), -1f, 1f);
            float half = 90f * (1f - t) * Mathf.Deg2Rad;
            Launch(a, new Vector2(-Mathf.Sin(half), Mathf.Cos(half)), distance);
            Launch(b, new Vector2(Mathf.Sin(half), Mathf.Cos(half)), distance);
            dualThrow = true;
            return;
        }

        // Single: toward the cursor. The other hand (if still out) comes back.
        Hand h = a.state == State.Charging ? a : b;
        Hand other = h == a ? b : a;
        Vector2 mouseWorld = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        Vector2 dir = mouseWorld - rb.position;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.up;
        Launch(h, dir, distance);

        if (other.state == State.Flying || other.state == State.Bouncing || other.state == State.Attached)
        {
            if (pulling) EndPull(false);
            StartReturn(other);
        }
    }

    void Launch(Hand h, Vector2 dir, float distance)
    {
        h.dir = dir;
        h.throwDistance = distance;
        h.pos = rb.position;
        h.traveled = 0f;
        h.state = State.Flying;
    }

    // Moves the hand forward with spring-like slowdown near the end and checks if it hit a surface on the way
    void Fly(Hand h, float dt)
    {
        float progress = h.throwDistance > 0.0001f ? Mathf.Clamp01(h.traveled / h.throwDistance) : 1f;
        float speed = handSpeed;
        if (progress > slowdownStart)
        {
            float t = (progress - slowdownStart) / Mathf.Max(0.0001f, 1f - slowdownStart);
            float factor = Mathf.Pow(Mathf.Clamp01(t), Mathf.Max(0.01f, slowdownCurve));
            speed = Mathf.Lerp(handSpeed, Mathf.Max(0.1f, minFlySpeed), factor);
        }

        float step = Mathf.Min(speed * dt, h.throwDistance - h.traveled);
        RaycastHit2D hit = Physics2D.Raycast(h.pos, h.dir, step, hookLayer);
        if (hit.collider != null)
        {
            h.pos = hit.point;
            float leftover = h.throwDistance - h.traveled - hit.distance;
            if (leftover <= grabRange) Grab(h, hit.point, hit.normal);
            else Bounce(h, hit.normal);
            return;
        }
        h.pos += h.dir * step;
        h.traveled += step;
        if (h.traveled >= h.throwDistance - 0.001f) { StartReturn(h); CheckDualPull(); } // missed
    }

    void Grab(Hand h, Vector2 point, Vector2 normal)
    {
        h.hookPoint = point;
        h.hookNormal = normal;
        h.state = State.Attached;
        if (dualThrow) CheckDualPull();
        else StartPull(h, false);
    }

    // Dual throw: pull with both if both grabbed; with one if the other missed; otherwise wait
    void CheckDualPull()
    {
        if (!dualThrow || pulling || dualHanging) return;
        Hand a = hands[0], b = hands[1];
        bool aDone = a.state != State.Flying && a.state != State.Bouncing;
        bool bDone = b.state != State.Flying && b.state != State.Bouncing;
        if (!aDone || !bDone) return;

        if (a.state == State.Attached && b.state == State.Attached) StartPull(null, true);
        else if (a.state == State.Attached) StartPull(a, false);
        else if (b.state == State.Attached) StartPull(b, false);
    }

    void StartPull(Hand h, bool dual)
    {
        if (wallHang != null) wallHang.Detach();
        pulling = true;
        dualPull = dual;
        dualHanging = false;
        pullHand = h;

        if (dual)
        {
            // Target: the point where both lines straighten into 180 deg (closest point on the line between hooks)
            pullTarget = ClosestPointOnSegment(hands[0].hookPoint, hands[1].hookPoint, rb.position);
            pullStopDistance = dualStopDistance;
        }
        else
        {
            pullTarget = h.hookPoint;
            pullStopDistance = stopDistance;
        }

        currentPullSpeed = Mathf.Max(0.1f, pullStartSpeed);
        timer = 0f;
        lastPos = rb.position + Vector2.one * 100f;
        player.controlsLocked = true;
        rb.gravityScale = 0f;
    }

    void EndPull(bool reached)
    {
        rb.linearVelocity = Vector2.zero;
        pulling = false;
        dualHanging = false;
        Unlock();
        foreach (var h in hands)
            if (h.state == State.Attached) StartReturn(h);
        // Reached a wall or ceiling with one hook: stick to it (floor = just let go)
        if (reached && !dualPull && wallHang != null)
        {
            wallHang.TryAttach(pullHand.hookNormal);
            if (wallHang.IsHanging)
            {
                foreach (var h in hands)
                    if (h.state == State.Charging) h.state = State.Idle;
            }
        }
    }

    // Overshoot: bounce up and away from the surface
    void Bounce(Hand h, Vector2 normal)
    {
        float side = Mathf.Abs(normal.x) > 0.1f ? Mathf.Sign(normal.x) : -Mathf.Sign(h.dir.x);
        h.dir = new Vector2(side, 1f).normalized;
        h.traveled = 0f;
        h.state = State.Bouncing;
    }

    void BreakHook()
    {
        EndPull(false);
    }

    void StartReturn(Hand h)
    {
        h.returnSpeed = Mathf.Max(0f, returnStartSpeed);
        h.state = State.Returning;
    }

    void Unlock()
    {
        rb.gravityScale = player.fallGravity;
        player.controlsLocked = false;
    }

    static Vector2 ClosestPointOnSegment(Vector2 a, Vector2 b, Vector2 p)
    {
        Vector2 ab = b - a;
        float len = ab.sqrMagnitude;
        if (len < 0.0001f) return a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len);
        return a + ab * t;
    }

    Color ChargeColor(float t)
    {
        t = Mathf.Clamp01(t);
        if (t < 0.5f) return Color.Lerp(chargeColorLow, chargeColorMid, t * 2f);
        return Color.Lerp(chargeColorMid, chargeColorHigh, (t - 0.5f) * 2f);
    }

    void UpdateVisuals()
    {
        bool charging = hands[0].state == State.Charging || hands[1].state == State.Charging;
        if (chargeDot != null)
        {
            chargeDot.gameObject.SetActive(charging);
            if (charging)
            {
                if (Camera.main != null)
                {
                    Vector2 mouseWorld = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
                    Vector2 jitter = Vector2.zero;
                    if (charge > chargeJitterStart && chargeJitterStrength > 0f)
                    {
                        float jitterT = (charge - chargeJitterStart) / Mathf.Max(0.0001f, 1f - chargeJitterStart);
                        jitter = Random.insideUnitCircle * (chargeJitterStrength * jitterT);
                    }
                    chargeDot.position = mouseWorld + chargeDotOffset + jitter;
                }
                float scale = Mathf.Lerp(chargeScaleMin, chargeScaleMax, charge);
                chargeDot.localScale = new Vector3(
                    chargeDotBaseScale.x * scale,
                    chargeDotBaseScale.y * scale,
                    chargeDotBaseScale.z);
                if (chargeDotRenderer != null) chargeDotRenderer.color = ChargeColor(charge);
            }
        }

        foreach (var h in hands)
        {
            h.line.enabled = h.state != State.Idle && h.state != State.Charging;
            if (h.line.enabled)
            {
                h.line.SetPosition(0, rb.position);
                h.line.SetPosition(1, h.pos);
            }
        }
    }
}