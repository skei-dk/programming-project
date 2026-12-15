using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Hook art from Timur: hand sprite at the end of each hook, bone-chain instead of a plain line,
// and a bony cursor. Only draws things; all hook logic stays in GrappleHook.
// Put it on the Player next to GrappleHook and drag the sprites from Assets/Art/Hook into the fields.
[RequireComponent(typeof(GrappleHook))]
public class HookVisuals : MonoBehaviour
{
    [Header("Hand sprites (drawn at the hook tip, pointing away from the player)")]
    // handFlying: hand while the hook flies out or bounces (hook_3).
    public Sprite handFlying;
    // handGrabbed: hand while it holds a surface (hook_2).
    public Sprite handGrabbed;
    // handReturning: hand while it comes back (hook_1).
    public Sprite handReturning;
    // handBounced: hand after bouncing off a wall, kept while bouncing and returning back to the player (hook_4).
    public Sprite handBounced;
    // handSortingOrder: draw order of the hand. Higher = drawn on top of more things.
    public int handSortingOrder = 12;

    [Header("Bounce Sparks")]
    // enableBounceSparks: spawn white sparks at the impact point whenever the hook bounces off a wall.
    public bool enableBounceSparks = true;
    // sparkCount: total number of sparks spawned per bounce.
    [Range(0, 80)] public int sparkCount = 12;
    // sparkEmitDuration: seconds over which sparks are generated (0 = instant burst on impact; > 0 = continuous stream).
    [Min(0f)] public float sparkEmitDuration = 0f;
    // sparkLifetime: how long each spark stays alive before disappearing (seconds).
    [Min(0.05f)] public float sparkLifetime = 0.5f;
    // sparkLifetimeVariance: random +/- variation fraction on each spark's lifetime.
    [Range(0f, 0.8f)] public float sparkLifetimeVariance = 0.2f;
    // sparkSpeedMin / sparkSpeedMax: launch force/speed range (units/s) away from the wall.
    [Min(0f)] public float sparkSpeedMin = 4f;
    [Min(0f)] public float sparkSpeedMax = 10f;
    // sparkSpreadAngle: emission cone range in degrees around the wall normal (clamped so sparks never launch into the wall).
    [Range(0f, 170f)] public float sparkSpreadAngle = 140f;
    // sparkGravity: downward gravity pulling sparks (units/s^2).
    [Min(0f)] public float sparkGravity = 18f;
    // sparkBounciness: velocity multiplier kept when sparks bounce off walls/floors/ceilings (0..1).
    [Range(0f, 1f)] public float sparkBounciness = 0.65f;
    // sparkDrag: air resistance slowing sparks over time.
    [Min(0f)] public float sparkDrag = 1.2f;
    // sparkLengthMin / sparkLengthMax: base length range of each spark line in world units.
    [Min(0.01f)] public float sparkLengthMin = 0.14f;
    [Min(0.01f)] public float sparkLengthMax = 0.30f;
    // sparkThickness: line thickness of each spark in world units (~0.0625 = 1 pixel at 16 PPU).
    [Min(0.005f)] public float sparkThickness = 0.045f;
    // sparkSpeedStretch: extra line length per unit/s of speed so fast sparks streak longer (0 = fixed length).
    [Min(0f)] public float sparkSpeedStretch = 0.015f;
    // sparkColor: color of the bounce sparks.
    public Color sparkColor = Color.white;
    // sparkSortingOrder: draw order of sparks.
    public int sparkSortingOrder = 15;
    // sparkCollisionMask: solid layers sparks bounce off. Leave Nothing to automatically use GrappleHook's hookLayer (walls/ground only, passing through the hook and player).
    public LayerMask sparkCollisionMask;

    [Header("Chain")]
    // chainSprite: one bone link (chain_bone), repeated along the hook line.
    public Sprite chainSprite;
    // chainScale: link size multiplier. 1 = original pixel size; higher = bigger links.
    public float chainScale = 1f;
    // chainTint: color multiplier for the chain. White = original colors.
    public Color chainTint = Color.white;

    [Header("Cursor")]
    // cursorNormal: cursor sprite while aiming (cursor_1). Empty = keep the system cursor.
    public Sprite cursorNormal;
    // cursorCharging: cursor sprite while holding a mouse button to charge (cursor_2). Empty = use cursorNormal.
    public Sprite cursorCharging;
    // cursorSortingOrder: draw order of the cursor. Keep it the highest so it is always on top.
    public int cursorSortingOrder = 100;
    // cursorScale: size multiplier of the drawn cursor (also scales the attached chargeDot and its offset proportionally).
    [Min(0.1f)] public float cursorScale = 1f;
    // cursorJitterOnCharge: tremble the cursor while charging using GrappleHook's chargeJitterStart and chargeJitterStrength.
    public bool cursorJitterOnCharge = true;

    GrappleHook hook;
    SpriteRenderer[] handRenderers;
    SpriteRenderer cursorRenderer;

    class Spark
    {
        public SpriteRenderer renderer;
        public Vector2 pos;
        public Vector2 vel;
        public float age;
        public float lifetime;
        public float baseLength;
        public float thickness;
        public float angle;
        public float distSinceBounce;
    }

    class SparkEmitter
    {
        public Vector2 point;
        public Vector2 normal;
        public float elapsed;
        public float duration;
        public int total;
        public int emitted;
    }

    readonly List<Spark> activeSparks = new List<Spark>();
    readonly Stack<Spark> sparkPool = new Stack<Spark>();
    readonly List<SparkEmitter> activeEmitters = new List<SparkEmitter>();
    Transform sparksRoot;
    Texture2D sparkTexture;
    Sprite sparkSprite;

    void Start()
    {
        hook = GetComponent<GrappleHook>();
        hook.OnHookBounced += HandleHookBounced;

        // Shared 1x1 white pixel sprite for bounce sparks (pivot at right edge = leading tip, so tail trails behind velocity)
        sparkTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        sparkTexture.filterMode = FilterMode.Point;
        sparkTexture.SetPixel(0, 0, Color.white);
        sparkTexture.Apply();
        sparkSprite = Sprite.Create(sparkTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(1f, 0.5f), 1f);
        sparksRoot = new GameObject("BounceSparks").transform;

        // One sprite object per hand
        handRenderers = new SpriteRenderer[hook.HandCount];
        for (int i = 0; i < handRenderers.Length; i++)
        {
            var go = new GameObject("HandSprite" + i);
            handRenderers[i] = go.AddComponent<SpriteRenderer>();
            handRenderers[i].sortingOrder = handSortingOrder;
            go.SetActive(false);
        }

        // Turn the hook lines into a repeating bone chain
        if (chainSprite != null)
        {
            var mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = chainSprite.texture };
            mat.mainTexture.wrapMode = TextureWrapMode.Repeat;
            float linkLength = chainSprite.rect.width / chainSprite.pixelsPerUnit * chainScale;
            float linkWidth = chainSprite.rect.height / chainSprite.pixelsPerUnit * chainScale;
            for (int i = 0; i < hook.HandCount; i++)
            {
                LineRenderer line = hook.HandLine(i);
                line.material = mat;
                line.textureMode = LineTextureMode.Tile;
                line.textureScale = new Vector2(1f / linkLength, 1f);
                line.startWidth = line.endWidth = linkWidth;
                line.startColor = line.endColor = chainTint;
            }
        }

        // Bony cursor drawn in the world; the system cursor is hidden while it is used
        if (cursorNormal != null)
        {
            var go = new GameObject("BoneCursor");
            cursorRenderer = go.AddComponent<SpriteRenderer>();
            cursorRenderer.sortingOrder = cursorSortingOrder;
        }
    }

    void LateUpdate()
    {
        Vector2 player = transform.position;

        for (int i = 0; i < handRenderers.Length; i++)
        {
            SpriteRenderer r = handRenderers[i];
            bool show = hook.IsHandOut(i);
            r.gameObject.SetActive(show);
            if (!show) continue;

            r.sprite = hook.IsHandGrabbing(i) ? handGrabbed
                     : (hook.IsHandBounced(i) && handBounced != null) ? handBounced
                     : hook.IsHandReturning(i) ? handReturning
                     : handFlying;

            // Point the arm from the player to the hand; flip so the hand is never upside down
            Vector2 pos = hook.HandPosition(i);
            Vector2 dir = pos - player;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            r.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, 0f, angle));
            r.flipY = dir.x < 0f;

            // End the chain where the arm sprite starts, so they do not overlap
            if (r.sprite != null && dir.sqrMagnitude > 0.0001f)
            {
                float armLength = r.sprite.bounds.size.x;
                LineRenderer line = hook.HandLine(i);
                float len = dir.magnitude;
                line.SetPosition(1, player + dir / len * Mathf.Max(0f, len - armLength));
            }
        }

        UpdateSparks(Time.deltaTime);
        UpdateCursor();
    }

    void HandleHookBounced(Vector2 hitPoint, Vector2 hitNormal)
    {
        if (!enableBounceSparks || sparkCount <= 0) return;

        Vector2 normal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector2.up;
        if (sparkEmitDuration <= 0.0001f)
        {
            for (int i = 0; i < sparkCount; i++)
                SpawnSpark(hitPoint, normal);
        }
        else
        {
            var emitter = new SparkEmitter
            {
                point = hitPoint,
                normal = normal,
                elapsed = 0f,
                duration = sparkEmitDuration,
                total = sparkCount,
                emitted = 1
            };
            SpawnSpark(hitPoint, normal);
            if (emitter.emitted < emitter.total)
                activeEmitters.Add(emitter);
        }
    }

    void SpawnSpark(Vector2 hitPoint, Vector2 hitNormal)
    {
        if (sparksRoot == null || sparkSprite == null) return;

        Spark s = sparkPool.Count > 0 ? sparkPool.Pop() : CreateSpark();
        float minLen = Mathf.Min(sparkLengthMin, sparkLengthMax);
        float maxLen = Mathf.Max(sparkLengthMin, sparkLengthMax);
        s.baseLength = Random.Range(minLen, maxLen);
        s.thickness = Mathf.Max(0.005f, sparkThickness);

        float radius = s.thickness * 0.5f;
        s.pos = hitPoint + hitNormal * (radius + 0.02f);

        float baseAngle = Mathf.Atan2(hitNormal.y, hitNormal.x) * Mathf.Rad2Deg;
        float halfSpread = Mathf.Min(sparkSpreadAngle * 0.5f, 82f);
        float launchDeg = baseAngle + Random.Range(-halfSpread, halfSpread);
        float angleRad = launchDeg * Mathf.Deg2Rad;
        Vector2 dir = new Vector2(Mathf.Cos(angleRad), Mathf.Sin(angleRad));

        float minSpd = Mathf.Min(sparkSpeedMin, sparkSpeedMax);
        float maxSpd = Mathf.Max(sparkSpeedMin, sparkSpeedMax);
        s.vel = dir * Random.Range(minSpd, maxSpd);
        s.angle = launchDeg;
        s.distSinceBounce = s.thickness;

        float variance = Random.Range(1f - sparkLifetimeVariance, 1f + sparkLifetimeVariance);
        s.lifetime = Mathf.Max(0.05f, sparkLifetime * variance);
        s.age = 0f;

        s.renderer.sortingOrder = sparkSortingOrder;
        s.renderer.color = sparkColor;
        s.renderer.transform.SetPositionAndRotation(s.pos, Quaternion.Euler(0f, 0f, s.angle));
        s.renderer.transform.localScale = new Vector3(s.thickness, s.thickness, 1f);
        s.renderer.gameObject.SetActive(true);
        activeSparks.Add(s);
    }

    Spark CreateSpark()
    {
        var go = new GameObject("BounceSpark");
        go.transform.SetParent(sparksRoot, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sparkSprite;
        return new Spark { renderer = sr };
    }

    void UpdateSparks(float dt)
    {
        if (dt <= 0f) return;

        // Handle timed spark emission when sparkEmitDuration > 0
        for (int i = activeEmitters.Count - 1; i >= 0; i--)
        {
            SparkEmitter e = activeEmitters[i];
            e.elapsed += dt;
            float t = Mathf.Clamp01(e.elapsed / Mathf.Max(0.0001f, e.duration));
            int target = Mathf.Clamp(Mathf.CeilToInt(t * e.total), 0, e.total);
            while (e.emitted < target)
            {
                SpawnSpark(e.point, e.normal);
                e.emitted++;
            }
            if (e.emitted >= e.total || e.elapsed >= e.duration)
                activeEmitters.RemoveAt(i);
        }

        if (activeSparks.Count == 0) return;

        LayerMask mask = sparkCollisionMask.value != 0 ? sparkCollisionMask : hook.HookLayer;

        for (int i = activeSparks.Count - 1; i >= 0; i--)
        {
            Spark s = activeSparks[i];
            s.age += dt;
            if (s.age >= s.lifetime)
            {
                s.renderer.gameObject.SetActive(false);
                sparkPool.Push(s);
                activeSparks.RemoveAt(i);
                continue;
            }

            s.vel.y -= sparkGravity * dt;
            if (sparkDrag > 0f)
                s.vel *= Mathf.Max(0f, 1f - sparkDrag * dt);

            float radius = s.thickness * 0.5f;
            float speed = s.vel.magnitude;
            float remainingDist = speed * dt;

            for (int bounce = 0; bounce < 3 && remainingDist > 0.0001f; bounce++)
            {
                Vector2 dir = s.vel / speed;
                RaycastHit2D hit = Physics2D.CircleCast(s.pos, radius, dir, remainingDist, mask);
                if (hit.collider != null)
                {
                    s.pos = hit.centroid + hit.normal * 0.005f;
                    s.vel = Vector2.Reflect(s.vel, hit.normal) * sparkBounciness;
                    if (Vector2.Dot(s.vel, hit.normal) < 0f)
                        s.vel -= hit.normal * Vector2.Dot(s.vel, hit.normal);
                    s.distSinceBounce = 0f;

                    float leftover = Mathf.Max(0f, remainingDist - hit.distance) * sparkBounciness;
                    speed = s.vel.magnitude;
                    if (speed < 0.05f)
                    {
                        s.vel = Vector2.zero;
                        break;
                    }
                    remainingDist = leftover;
                }
                else
                {
                    s.pos += dir * remainingDist;
                    s.distSinceBounce += remainingDist;
                    break;
                }
            }

            float finalSpeed = s.vel.magnitude;
            if (finalSpeed > 0.05f)
                s.angle = Mathf.Atan2(s.vel.y, s.vel.x) * Mathf.Rad2Deg;

            float life01 = s.age / s.lifetime;
            float alpha = life01 > 0.55f ? 1f - (life01 - 0.55f) / 0.45f : 1f;
            float lengthMul = life01 > 0.6f ? Mathf.Lerp(1f, 0.25f, (life01 - 0.6f) / 0.4f) : 1f;

            float targetLen = (s.baseLength + finalSpeed * sparkSpeedStretch) * lengthMul;
            float clampedLen = Mathf.Max(s.thickness, Mathf.Min(targetLen, s.distSinceBounce));

            Color c = sparkColor;
            c.a *= Mathf.Clamp01(alpha);
            s.renderer.color = c;
            s.renderer.transform.SetPositionAndRotation(s.pos, Quaternion.Euler(0f, 0f, s.angle));
            s.renderer.transform.localScale = new Vector3(clampedLen, s.thickness, 1f);
        }
    }

    void UpdateCursor()
    {
        if (cursorRenderer == null || Camera.main == null || Mouse.current == null) return;

        // Show the system cursor again when the game is paused (menus, level finish window)
        bool paused = Time.timeScale == 0f;
        Cursor.visible = paused;
        cursorRenderer.enabled = !paused;
        if (paused) return;

        cursorRenderer.sprite = hook.IsCharging && cursorCharging != null ? cursorCharging : cursorNormal;
        Vector2 mouseWorld = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        Vector2 jitter = Vector2.zero;
        if (cursorJitterOnCharge && hook.IsCharging && hook.Charge > hook.chargeJitterStart && hook.chargeJitterStrength > 0f)
        {
            float jitterT = (hook.Charge - hook.chargeJitterStart) / Mathf.Max(0.0001f, 1f - hook.chargeJitterStart);
            jitter = Random.insideUnitCircle * (hook.chargeJitterStrength * jitterT);
        }
        Vector2 cursorPos = mouseWorld + jitter;
        cursorRenderer.transform.position = cursorPos;
        cursorRenderer.transform.localScale = Vector3.one * cursorScale;

        // Keep the charge dot pixel-locked and proportionally scaled with the cursor hand so they move and tremble as one piece
        if (hook.showChargeDot && hook.chargeDot != null && hook.IsCharging)
        {
            hook.chargeDot.position = cursorPos + hook.chargeDotOffset * cursorScale;
            float dotScale = hook.ChargeDotScaleFactor * cursorScale;
            Vector3 baseScale = hook.ChargeDotBaseScale;
            hook.chargeDot.localScale = new Vector3(baseScale.x * dotScale, baseScale.y * dotScale, baseScale.z);
        }
    }

    void OnDisable()
    {
        Cursor.visible = true;
    }

    void OnDestroy()
    {
        if (hook != null) hook.OnHookBounced -= HandleHookBounced;
        if (sparksRoot != null) Destroy(sparksRoot.gameObject);
        if (sparkSprite != null) Destroy(sparkSprite);
        if (sparkTexture != null) Destroy(sparkTexture);
    }
}
