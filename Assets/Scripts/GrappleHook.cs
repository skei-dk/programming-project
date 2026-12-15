using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Tilemaps;

// Grapple hooks (two alternating hands): hold LMB or RMB to charge, release to throw toward the cursor.
// Hits a surface with little length left = grabs and pulls the player. Too much length left = bounces off.
// Misses = comes back. Space while pulling breaks the hook.
// Throwing one hand while the other is out (or pulling) sends the old one back; cannot charge both at once.
// Shift while pulling = swing on the hook like a rope (pendulum); Shift again = pull again.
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
    // showChargeDot: temporarily enable/disable the charge dot without unassigning it.
    public bool showChargeDot = true;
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
    public bool scaleChargeDot = true;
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
    // closeGrabDistance: surfaces within this distance from the player always grab (never miss from minDistance=0 and never bounce off). 0 = off.
    [Min(0f)] public float closeGrabDistance = 1.5f;
    // cornerSnapDistance: when hitting the underside of a block near its side edge, snap the grab onto that side wall (units). 0 = off.
    public float cornerSnapDistance = 0.5f;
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
    // attachSoundLeadDistance: play the WallHang attach sound this far before stopDistance so audio hits right on visual contact. 0 = play on attach.
    [Min(0f)] public float attachSoundLeadDistance = 0.6f;
    // maxPullTime: safety limit for one pull in seconds. Lower = pull gives up sooner when stuck.
    public float maxPullTime = 1.5f;

    [Header("Swing (Shift while pulling)")]
    // swingKey: key that switches between pulling and swinging.
    public Key swingKey = Key.LeftShift;
    // swingGravity: gravity multiplier while swinging. Higher = faster, heavier swings; lower = slow, floaty swings.
    public float swingGravity = 4.5f;
    // swingDamping: air drag while swinging. Higher = settles under the hook sooner; 0 = swings almost forever.
    public float swingDamping = 0.08f;
    // swingMinLaunchSpeed: tangential boost when pressing Shift right at the start of a pull.
    public float swingMinLaunchSpeed = 10f;
    // swingMaxLaunchSpeed: tangential boost when pressing Shift at full pull speed.
    public float swingMaxLaunchSpeed = 15f;
    // swingMaxSpeed: max tangential speed while swinging (0 = no limit). Keeps long swings controlled.
    public float swingMaxSpeed = 22f;
    // swingPumpAcceleration: acceleration from A/D while swinging on the hook. Higher = pumps faster; 0 = off.
    public float swingPumpAcceleration = 20f;
    // swingMinLength: shortest rope length (units). Higher = never swings too close to the hook point.
    public float swingMinLength = 1f;
    // swingReleaseKeepsMomentum: Space while swinging lets go and keeps the swing speed (true) or stops in place (false).
    public bool swingReleaseKeepsMomentum = true;
    // swingDotSize: size of the feedback dot shown at the hook point while swinging (units). 0 = no dot.
    public float swingDotSize = 0.25f;
    // swingDotColor: color of the feedback dot.
    public Color swingDotColor = Color.cyan;

    [Header("Audio")]
    // bounceSound: sound played when the hook bounces off a surface.
    public AudioClip bounceSound;
    // bounceVolume: playback volume of bounceSound (0..1).
    [Range(0f, 1f)] public float bounceVolume = 1f;

    enum State { Idle, Charging, Flying, Bouncing, Returning, Attached }

    // One hand: 0 = LMB, 1 = RMB
    class Hand
    {
        public State state = State.Idle;
        public ButtonControl button;
        public LineRenderer line;
        public Vector2 pos, dir, hookPoint, hookNormal;
        public float throwDistance, traveled, returnSpeed;
        public bool allowWallHang = true;
        public bool bounced;
    }

    readonly Hand[] hands = { new Hand(), new Hand() };

    // Read-only info for HookVisuals (hand sprites, chain, cursor, bounce sparks); does not change the hook logic
    public int HandCount => hands.Length;
    public bool IsHandOut(int i) => hands[i].state != State.Idle && hands[i].state != State.Charging;
    public bool IsHandGrabbing(int i) => hands[i].state == State.Attached;
    public bool IsHandReturning(int i) => hands[i].state == State.Returning;
    public bool IsHandBounced(int i) => hands[i].bounced;
    public Vector2 HandPosition(int i) => hands[i].pos;
    public LineRenderer HandLine(int i) => hands[i].line;
    public LayerMask HookLayer => hookLayer;
    public event System.Action<Vector2, Vector2> OnHookBounced;
    public bool IsCharging => hands[0].state == State.Charging || hands[1].state == State.Charging;
    public float Charge => charge;
    public float ChargeTime01 => IsCharging ? Mathf.Clamp01((Time.time - chargeStart) / Mathf.Max(0.01f, fullChargeTime)) : 0f;
    public int ThrowCount { get; private set; }
    public Vector3 ChargeDotBaseScale => chargeDotBaseScale;
    public float ChargeDotScaleFactor => scaleChargeDot ? Mathf.Lerp(chargeScaleMin, chargeScaleMax, charge) : 1f;

    PlayerMovement player;
    WallHang wallHang;
    HandCursor handCursor;
    AudioSource audioSource;
    Rigidbody2D rb;
    SpriteRenderer sr;
    SpriteRenderer chargeDotRenderer;
    Vector3 chargeDotBaseScale;

    float chargeStart, charge, timer, currentPullSpeed;
    Vector2 lastPos;

    bool pulling;
    bool attachSoundPlayedThisPull;
    Hand pullHand;

    // Swing: the rope only stops the player from getting farther than ropeLength; gravity does the rest
    bool swinging;
    float ropeLength;
    float swingInput;
    LineRenderer swingDot;
    float defaultDamping;

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
        wallHang = GetComponent<WallHang>();
        handCursor = GetComponent<HandCursor>();
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }
        rb = GetComponent<Rigidbody2D>();
        sr = GetComponent<SpriteRenderer>();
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

        defaultDamping = rb.linearDamping;

        // Feedback dot: a zero-length line with round caps
        swingDot = new GameObject("SwingDot").AddComponent<LineRenderer>();
        swingDot.transform.SetParent(transform, false);
        swingDot.positionCount = 2;
        swingDot.useWorldSpace = true;
        swingDot.numCapVertices = 8;
        swingDot.startWidth = swingDot.endWidth = swingDotSize;
        swingDot.startColor = swingDot.endColor = swingDotColor;
        swingDot.sortingOrder = line.sortingOrder + 1;
        swingDot.sharedMaterial = line.sharedMaterial;
        swingDot.enabled = false;
    }

    void Update()
    {
        var mouse = Mouse.current;
        var kb = Keyboard.current;
        float dt = Time.deltaTime;

        if (mouse.leftButton.wasPressedThisFrame) TryStartCharge(0, mouse.leftButton);
        if (mouse.rightButton.wasPressedThisFrame) TryStartCharge(1, mouse.rightButton);

        // Charging: only one hand can charge at a time; throw when its button is released (disabled while hanging)
        bool hanging = wallHang != null && wallHang.IsHanging;
        for (int i = 0; i < hands.Length; i++)
        {
            Hand h = hands[i];
            if (h.state != State.Charging) continue;
            if (hanging) { h.state = State.Idle; continue; }

            float t = Mathf.Clamp01((Time.time - chargeStart) / Mathf.Max(0.01f, fullChargeTime));
            charge = 1f - Mathf.Pow(1f - t, Mathf.Max(0.01f, chargeCurve));
            if (!h.button.isPressed) Throw(h, hands[1 - i]);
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
                    if (h.traveled >= bounceDistance) StartReturn(h);
                    break;

                case State.Returning:
                    h.returnSpeed += Mathf.Max(0f, returnAcceleration) * dt;
                    h.pos = Vector2.MoveTowards(h.pos, rb.position, Mathf.Max(0.1f, h.returnSpeed) * dt);
                    if (Vector2.Distance(h.pos, rb.position) < 0.1f)
                    {
                        h.state = State.Idle;
                        h.bounced = false;
                    }
                    break;
            }
        }

        // Shift: pulling <-> swinging
        if (kb[swingKey].wasPressedThisFrame)
        {
            if (pulling) StartSwing();
            else if (swinging) ResumePull();
        }

        if ((pulling || swinging) && kb.spaceKey.wasPressedThisFrame) BreakHook();

        if (swinging)
        {
            swingInput = 0f;
            if (kb.aKey.isPressed) swingInput -= 1f;
            if (kb.dKey.isPressed) swingInput += 1f;
            if (sr != null && swingInput != 0f) sr.flipX = swingInput < 0f;
        }
        else
        {
            swingInput = 0f;
        }

        UpdateVisuals();
    }

    void FixedUpdate()
    {
        if (swinging) { ApplyRope(); return; }
        if (!pulling) return;

        // Pull accelerates smoothly over time from pullStartSpeed up to pullSpeed; stop when close, stuck, or too long
        float dt = Time.fixedDeltaTime;
        timer += dt;
        Vector2 toHook = pullHand.hookPoint - rb.position;
        float dist = toHook.magnitude;

        currentPullSpeed += Mathf.Max(0f, pullAcceleration) * dt;
        if (pullSpeed > 0f) currentPullSpeed = Mathf.Min(currentPullSpeed, Mathf.Max(pullStartSpeed, pullSpeed));
        float speed = Mathf.Max(0.1f, currentPullSpeed);

        float minStep = Mathf.Min(0.02f, speed * dt * 0.25f);
        bool stuck = timer > 0.1f && (rb.position - lastPos).sqrMagnitude < minStep * minStep;

        // Play attach sound slightly ahead of stopping so it lands right on visual contact (compensates audio buffer latency)
        if (!attachSoundPlayedThisPull &&
            attachSoundLeadDistance > 0f &&
            wallHang != null &&
            pullHand.allowWallHang &&
            pullHand.hookNormal.y <= wallHang.minWallSteepness &&
            dist <= stopDistance + attachSoundLeadDistance)
        {
            attachSoundPlayedThisPull = true;
            wallHang.PlayAttachSound();
        }

        if (dist <= stopDistance || stuck || timer >= maxPullTime)
        {
            bool reachedSurface = dist <= stopDistance || (stuck && dist <= stopDistance + 1f);
            EndPull(reachedSurface);
            return;
        }
        lastPos = rb.position;
        speed = Mathf.Min(speed, dist / dt);
        rb.linearVelocity = (toHook / dist) * speed;
    }

    void TryStartCharge(int index, ButtonControl button)
    {
        if (player.IsNoclip) return; // disabled while noclip is active
        if (wallHang != null && wallHang.IsHanging) return; // cannot throw while hanging on a wall or ceiling
        Hand h = hands[index];
        Hand other = hands[1 - index];
        if (h.state != State.Idle) return;
        if (other.state == State.Charging) return; // cannot charge both hands at once

        h.state = State.Charging;
        h.button = button;
        chargeStart = Time.time;
        charge = 0f;
    }

    Vector2 GetAimScreenPosition()
    {
        if (handCursor != null && handCursor.isActiveAndEnabled)
            return handCursor.GetAimScreenPosition();
        return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
    }

    void Throw(Hand h, Hand other)
    {
        float distance = Mathf.Lerp(minDistance, maxDistance, charge);
        if (closeGrabDistance > 0f) distance = Mathf.Max(distance, closeGrabDistance);
        Vector2 mouseWorld = Camera.main.ScreenToWorldPoint(GetAimScreenPosition());
        Vector2 dir = mouseWorld - rb.position;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.up;
        Launch(h, dir, distance);
        ThrowCount++;

        // Sending out a new hand recalls the old hand (and cancels its pull/swing if active, keeping swing momentum)
        if (other.state == State.Flying || other.state == State.Bouncing || other.state == State.Attached)
        {
            if (pulling || swinging) BreakHook();
            else StartReturn(other);
        }
    }

    void Launch(Hand h, Vector2 dir, float distance)
    {
        h.dir = dir;
        h.throwDistance = distance;
        h.pos = rb.position;
        h.traveled = 0f;
        h.bounced = false;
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
            float totalDist = h.traveled + hit.distance;
            float leftover = h.throwDistance - totalDist;
            if (leftover <= grabRange || totalDist <= closeGrabDistance) Grab(h, hit);
            else Bounce(h, hit.normal);
            return;
        }
        h.pos += h.dir * step;
        h.traveled += step;
        if (h.traveled >= h.throwDistance - 0.001f) StartReturn(h); // missed
    }

    void Grab(Hand h, RaycastHit2D hit)
    {
        Vector2 rayDir = h.dir;
        if (TrySnapCeilingToSideWall(hit, out RaycastHit2D sideHit, out Vector2 sideRayDir))
        {
            hit = sideHit;
            rayDir = sideRayDir;
            h.pos = hit.point;
        }

        h.hookPoint = hit.point;
        h.hookNormal = hit.normal;
        h.allowWallHang = CanHangOnHit(hit, rayDir);
        h.state = State.Attached;
        StartPull(h);
    }

    // If the hook clips the underside of a block near an exposed side edge (toward the player),
    // redirect the grab onto that side wall so climbing pillars doesn't accidentally attach as a ceiling.
    bool TrySnapCeilingToSideWall(RaycastHit2D hit, out RaycastHit2D sideHit, out Vector2 sideRayDir)
    {
        sideHit = default;
        sideRayDir = Vector2.zero;

        if (cornerSnapDistance <= 0f) return false;
        float steepness = wallHang != null ? wallHang.minWallSteepness : 0.7f;
        if (hit.normal.y >= -steepness) return false; // not a ceiling/underside hit

        float dx = rb.position.x - hit.point.x;
        if (Mathf.Abs(dx) < 0.05f) return false; // player is directly underneath, keep as ceiling

        float towardPlayer = Mathf.Sign(dx);
        float insideY = hit.point.y + 0.08f;

        // Step outward toward the player to find where the underside ends (real ceilings stay solid)
        const int steps = 4;
        Vector2 probe = Vector2.zero;
        bool foundEdge = false;
        for (int i = 1; i <= steps; i++)
        {
            float d = cornerSnapDistance * (i / (float)steps);
            Vector2 p = new Vector2(hit.point.x + towardPlayer * d, insideY);
            if (!Physics2D.OverlapPoint(p, hookLayer))
            {
                probe = p;
                foundEdge = true;
                break;
            }
        }
        if (!foundEdge) return false;

        Vector2 inwardDir = new Vector2(-towardPlayer, 0f);
        RaycastHit2D wall = Physics2D.Raycast(probe, inwardDir, cornerSnapDistance + 0.05f, hookLayer);
        if (wall.collider == null || Mathf.Abs(wall.normal.y) > steepness) return false;
        if (Mathf.Sign(wall.normal.x) != towardPlayer) return false;

        // Lift the grab slightly up the side wall if it continues vertically, so the player pulls cleanly beside the block
        Vector2 higherProbe = new Vector2(wall.point.x + towardPlayer * 0.1f, hit.point.y + 0.35f);
        if (!Physics2D.OverlapPoint(higherProbe, hookLayer))
        {
            RaycastHit2D higherWall = Physics2D.Raycast(higherProbe, inwardDir, 0.2f, hookLayer);
            if (higherWall.collider != null &&
                Mathf.Abs(higherWall.normal.y) <= steepness &&
                Mathf.Abs(higherWall.point.x - wall.point.x) < 0.05f)
            {
                wall = higherWall;
            }
        }

        sideHit = wall;
        sideRayDir = inwardDir;
        return true;
    }

    bool CanHangOnHit(RaycastHit2D hit, Vector2 rayDir)
    {
        Tilemap tilemap = hit.collider.GetComponent<Tilemap>();
        if (tilemap == null) tilemap = hit.collider.GetComponentInParent<Tilemap>();
        if (tilemap != null)
        {
            Vector3Int cell = tilemap.WorldToCell(hit.point - hit.normal * 0.05f);
            TileBase tile = tilemap.GetTile(cell);
            if (tile == null)
            {
                cell = tilemap.WorldToCell(hit.point + rayDir * 0.05f);
                tile = tilemap.GetTile(cell);
            }
            if (tile is NoHangTile noHang) return noHang.allowWallHang;
        }
        return true;
    }

    void StartPull(Hand h)
    {
        if (wallHang != null) wallHang.Detach();
        pulling = true;
        attachSoundPlayedThisPull = false;
        pullHand = h;
        currentPullSpeed = Mathf.Max(0.1f, pullStartSpeed);
        timer = 0f;
        lastPos = rb.position + Vector2.one * 100f;
        player.controlsLocked = true;
        rb.gravityScale = 0f;
    }

    void EndPull(bool reached, bool keepVelocity = false)
    {
        StopSwing();
        if (!keepVelocity) rb.linearVelocity = Vector2.zero;
        pulling = false;
        Unlock();
        foreach (var h in hands)
            if (h.state == State.Attached) StartReturn(h);
        // Reached a wall or ceiling: stick to it unless the hooked tile forbids hanging (floor = just let go)
        if (reached && pullHand.allowWallHang && wallHang != null)
        {
            wallHang.TryAttach(pullHand.hookNormal, pullHand.hookPoint, !attachSoundPlayedThisPull);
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
        h.bounced = true;
        h.state = State.Bouncing;
        if (bounceSound != null && audioSource != null)
            audioSource.PlayOneShot(bounceSound, bounceVolume);
        OnHookBounced?.Invoke(h.pos, normal);
    }

    public void CancelHook()
    {
        StopSwing();
        pulling = false;
        Unlock();
        foreach (var h in hands)
        {
            h.state = State.Idle;
            h.bounced = false;
        }
        UpdateVisuals();
    }

    void BreakHook()
    {
        bool keepMomentum = swinging && swingReleaseKeepsMomentum;
        EndPull(false, keepMomentum);
        if (keepMomentum) player.PreserveAirMomentum();
    }

    // Stop pulling and hang on the hook like on a rope; the current distance becomes the rope length
    void StartSwing()
    {
        pulling = false;
        swinging = true;

        Vector2 fromHook = rb.position - pullHand.hookPoint;
        float dist = fromHook.magnitude;
        ropeLength = Mathf.Max(swingMinLength, dist);

        Vector2 n = dist > 0.0001f ? fromHook / dist : Vector2.down;
        Vector2 v = rb.linearVelocity;

        // Measure pull speed toward the hook; if FixedUpdate has not ticked yet on the grab frame, use currentPullSpeed
        float radial = Vector2.Dot(v, n);
        float inward = Mathf.Max(0f, -radial);
        if (timer <= 0f) inward = Mathf.Max(inward, currentPullSpeed);

        // Keep any existing tangential speed and cancel radial motion so the rope stays tight
        Vector2 tangentVel = v - n * radial;

        // Remap pull speed [pullStartSpeed..pullSpeed] into a consistent [swingMinLaunchSpeed..swingMaxLaunchSpeed] kick
        float maxRefSpeed = pullSpeed > pullStartSpeed ? pullSpeed : pullStartSpeed + 10f;
        float pullT = Mathf.InverseLerp(pullStartSpeed, maxRefSpeed, inward);
        float launchSpeed = Mathf.Lerp(swingMinLaunchSpeed, swingMaxLaunchSpeed, pullT);

        // Smooth angle falloff: 0 when nearly vertical, full launch speed from ~30 degrees and wider
        Vector2 downhill = Vector2.down - n * Vector2.Dot(Vector2.down, n);
        float angleFactor = downhill.magnitude; // = |n.x|: 0 when vertical, 1 when horizontal
        float angleScale = Mathf.SmoothStep(0.05f, 0.5f, angleFactor);
        if (angleScale > 0.001f && launchSpeed > 0f)
        {
            Vector2 downhillDir = downhill / angleFactor;
            tangentVel += downhillDir * (launchSpeed * angleScale);
        }

        if (swingMaxSpeed > 0f && tangentVel.sqrMagnitude > swingMaxSpeed * swingMaxSpeed)
            tangentVel = tangentVel.normalized * swingMaxSpeed;

        rb.linearVelocity = tangentVel;
        rb.gravityScale = swingGravity;
        rb.linearDamping = swingDamping;
    }

    // Rope done by hand (no Unity joint, so collisions stay normal):
    // predicts the next physics step with gravity and keeps the player on the rope arc without bleeding tangential speed
    void ApplyRope()
    {
        float dt = Time.fixedDeltaTime;
        Vector2 fromHook = rb.position - pullHand.hookPoint;
        float dist = fromHook.magnitude;
        if (dist < 0.0001f) return;

        Vector2 gravityStep = Physics2D.gravity * (rb.gravityScale * dt);
        Vector2 pumpStep = Vector2.right * (swingInput * Mathf.Max(0f, swingPumpAcceleration) * dt);
        Vector2 predictedVel = rb.linearVelocity + gravityStep + pumpStep;
        Vector2 predictedFromHook = fromHook + predictedVel * dt;
        float predictedDist = predictedFromHook.magnitude;
        if (predictedDist <= ropeLength || predictedDist < 0.0001f)
        {
            if (pumpStep.sqrMagnitude > 0f) rb.linearVelocity += pumpStep;
            return; // rope is slack
        }

        Vector2 targetFromHook;
        if (dist >= ropeLength - 0.01f)
        {
            // Rope is already taut: advance along the exact circle arc using tangential speed (preserves swing energy)
            Vector2 n = fromHook / dist;
            Vector2 tangent = new Vector2(-n.y, n.x);
            float vt = Vector2.Dot(predictedVel, tangent);
            if (swingMaxSpeed > 0f) vt = Mathf.Clamp(vt, -swingMaxSpeed, swingMaxSpeed);
            float excess = dist - ropeLength;
            float targetRadius = excess > 0.02f ? dist - Mathf.Min(excess, 0.05f) : ropeLength;
            float dTheta = (vt * dt) / targetRadius;
            float cos = Mathf.Cos(dTheta);
            float sin = Mathf.Sin(dTheta);
            Vector2 rotatedN = new Vector2(n.x * cos - n.y * sin, n.x * sin + n.y * cos);
            targetFromHook = rotatedN * targetRadius;
        }
        else
        {
            // Just caught on a slack rope: clamp predicted position onto the rope circle
            targetFromHook = (predictedFromHook / predictedDist) * ropeLength;
        }

        Vector2 desiredVelAfterGravity = (targetFromHook - fromHook) / dt;
        rb.linearVelocity = desiredVelAfterGravity - gravityStep;
    }

    void ResumePull()
    {
        StopSwing();
        StartPull(pullHand);
    }

    void StopSwing()
    {
        if (!swinging) return;
        swinging = false;
        swingInput = 0f;
        rb.linearDamping = defaultDamping;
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
            bool showDot = showChargeDot && charging;
            chargeDot.gameObject.SetActive(showDot);
            if (showDot)
            {
                if (Camera.main != null)
                {
                    Vector2 mouseWorld = Camera.main.ScreenToWorldPoint(GetAimScreenPosition());
                    Vector2 jitter = Vector2.zero;
                    if (charge > chargeJitterStart && chargeJitterStrength > 0f)
                    {
                        float jitterT = (charge - chargeJitterStart) / Mathf.Max(0.0001f, 1f - chargeJitterStart);
                        jitter = Random.insideUnitCircle * (chargeJitterStrength * jitterT);
                    }
                    chargeDot.position = mouseWorld + chargeDotOffset + jitter;
                }
                float scale = ChargeDotScaleFactor;
                chargeDot.localScale = new Vector3(
                    chargeDotBaseScale.x * scale,
                    chargeDotBaseScale.y * scale,
                    chargeDotBaseScale.z);
                if (chargeDotRenderer != null) chargeDotRenderer.color = ChargeColor(charge);
            }
        }

        swingDot.enabled = swinging && swingDotSize > 0f;
        if (swingDot.enabled)
        {
            swingDot.SetPosition(0, pullHand.hookPoint - new Vector2(0.01f, 0f));
            swingDot.SetPosition(1, pullHand.hookPoint + new Vector2(0.01f, 0f));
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
