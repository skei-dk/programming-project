using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Procedural bony-hand UI cursor (Screen Space - Overlay) that communicates hook charge tension:
// - Rest vs Charging sprite swap
// - Rotation around the wrist pivot while aiming hotspot sits in the palm/grip zone
// - AnimationCurve resistance, optional discrete angleStep for pixel-art feel, pullback offset
// - Micro-shake near peak charge, crisp white silhouette flash at 100%, and forward whip recoil on throw.
[RequireComponent(typeof(GrappleHook))]
public class HandCursor : MonoBehaviour
{
    [Header("Sprites")]
    // idleSprite: relaxed bony hand when not charging.
    public Sprite idleSprite;
    // chargingSprite: clenched / tense bony hand while charging (_1).
    public Sprite chargingSprite;
    // chargeSpriteThreshold: normalized charge (0..1) where the hand switches to chargingSprite.
    [Range(0f, 0.95f)] public float chargeSpriteThreshold = 0.01f;

    [Header("Size & Hotspot (1080p reference pixels)")]
    // cursorSize: square sprite size on a 1080p screen. Higher = bigger cursor.
    [Range(40f, 600f)] public float cursorSize = 210f;
    // wristPivot: normalized (0..1) pivot on the sprite where the wrist rotates.
    public Vector2 wristPivot = new Vector2(0.27f, 0.447f);
    // hotspotPoint: normalized (0..1) point on the sprite (palm/grip) that sits directly under the mouse at rest.
    public Vector2 hotspotPoint = new Vector2(0.56f, 0.468f);
    // canvasSortOrder: UI Canvas sort order so the cursor stays above everything.
    public int canvasSortOrder = 1000;
    // flipWhenLeftOfPlayer: mirror the hand horizontally to face left whenever the cursor is to the left of the player.
    public bool flipWhenLeftOfPlayer = true;

    [Header("Pull-Back Rotation & Tension Curve")]
    // useHookChargeCurve: false = sculpt tension purely with pullCurve over hold time (0..1); true = feed GrappleHook's chargeCurve into pullCurve.
    public bool useHookChargeCurve = false;
    // baseAngle: resting angle of the hand in degrees.
    public float baseAngle = 0f;
    // maxPullAngle: degrees the hand cocks back around the wrist at 100% charge (+ = up/back).
    public float maxPullAngle = 38f;
    // pullCurve: tension resistance curve (0..1 -> 0..1). Steep start + flat end = easy pull at first, heavy resistance near max.
    public AnimationCurve pullCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 2.2f),
        new Keyframe(1f, 1f, 0.25f, 0f));
    // angleStep: quantize rotation in degrees for a stylized pixel-art step feel. 0 = completely smooth.
    [Range(0f, 30f)] public float angleStep = 0f;
    // pullbackOffset: pixel shift of the wrist at 100% charge (negative X pulls the hand back like a bowstring).
    public Vector2 pullbackOffset = new Vector2(-14f, 2f);

    [Header("Peak Charge Feedback (Micro-Shake & 100% Flash)")]
    // shakeStart: normalized charge (0..1) where tension micro-shake begins (0.72 = 72%).
    [Range(0f, 0.99f)] public float shakeStart = 0.72f;
    // shakePositionPixels: max position jitter in 1080p pixels at 100% charge. 0 = off.
    [Min(0f)] public float shakePositionPixels = 4.5f;
    // shakeAngleDegrees: max angular jitter in degrees at 100% charge. 0 = off.
    [Min(0f)] public float shakeAngleDegrees = 2.5f;
    // flashOnFullCharge: brief silhouette flash the instant 100% charge is reached.
    public bool flashOnFullCharge = true;
    // fullChargeFlashColor: color of the 100% charge flash.
    public Color fullChargeFlashColor = Color.white;
    // fullChargeFlashIntensity: peak opacity of the flash (0..1).
    [Range(0f, 1f)] public float fullChargeFlashIntensity = 0.85f;
    // fullChargeFlashDuration: duration of the 100% charge flash in seconds.
    [Min(0.01f)] public float fullChargeFlashDuration = 0.14f;

    [Header("Release Recoil (Throw Whip)")]
    // releaseOvershootAngle: forward flick angle past baseAngle when releasing a full-charge throw (degrees).
    public float releaseOvershootAngle = -18f;
    // releaseKickOffset: forward pixel lunge when releasing a full-charge throw.
    public Vector2 releaseKickOffset = new Vector2(10f, -2f);
    // releaseDuration: seconds for the throw whip + settle back to rest.
    [Min(0.02f)] public float releaseDuration = 0.18f;

    [Header("Debug")]
    // showAimDebugDot: show a small dot at the exact aim point (palm center) to verify alignment live.
    public bool showAimDebugDot = true;
    // aimDebugDotSize: size of the debug aim dot in 1080p reference pixels.
    [Range(2f, 30f)] public float aimDebugDotSize = 8f;
    // aimDebugDotColor: color of the debug aim dot.
    public Color aimDebugDotColor = Color.red;

    [HideInInspector] public Shader flashShader;

    GrappleHook hook;
    Canvas cursorCanvas;
    RectTransform canvasRect;
    RectTransform cursorRect;
    Image handImage;
    Image flashImage;
    Material flashMaterial;
    RectTransform debugDotRect;
    Image debugDotImage;

    Vector2 currentAimScreenPos;
    bool hasAimScreenPos;

    // Returns the current screen-space position of the palm center (hotspotPoint),
    // including live rotation, pullback, and flip while charging.
    public Vector2 GetAimScreenPosition()
    {
        if (hasAimScreenPos && cursorCanvas != null && cursorCanvas.enabled && handImage != null && handImage.enabled)
            return currentAimScreenPos;
        return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
    }

    bool wasCharging;
    bool flashedThisCharge;
    int lastThrowCount;
    float lastChargeProgress;
    float currentPullAngle;
    Vector2 currentPullPos;

    float flashTimer;
    float releaseTimer;
    float releasePower;
    float releaseStartAngle;
    Vector2 releaseStartPos;

    void Start()
    {
        hook = GetComponent<GrappleHook>();
        lastThrowCount = hook.ThrowCount;
        BuildCanvas();
    }

    void BuildCanvas()
    {
        var canvasGo = new GameObject("HandCursorCanvas");
        cursorCanvas = canvasGo.AddComponent<Canvas>();
        cursorCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        cursorCanvas.sortingOrder = canvasSortOrder;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        canvasRect = canvasGo.GetComponent<RectTransform>();

        var handGo = new GameObject("BonyHandCursor");
        handGo.transform.SetParent(canvasGo.transform, false);
        cursorRect = handGo.AddComponent<RectTransform>();
        cursorRect.anchorMin = cursorRect.anchorMax = new Vector2(0.5f, 0.5f);
        cursorRect.pivot = wristPivot;
        cursorRect.sizeDelta = new Vector2(cursorSize, cursorSize);

        handImage = handGo.AddComponent<Image>();
        handImage.raycastTarget = false;
        handImage.preserveAspect = true;
        handImage.sprite = idleSprite;

        // Silhouette overlay child for the 100% charge flash
        var flashGo = new GameObject("FullChargeFlash");
        flashGo.transform.SetParent(handGo.transform, false);
        var flashRect = flashGo.AddComponent<RectTransform>();
        flashRect.anchorMin = Vector2.zero;
        flashRect.anchorMax = Vector2.one;
        flashRect.offsetMin = Vector2.zero;
        flashRect.offsetMax = Vector2.zero;

        flashImage = flashGo.AddComponent<Image>();
        flashImage.raycastTarget = false;
        flashImage.preserveAspect = true;
        Shader sh = flashShader != null ? flashShader : Shader.Find("UI/SilhouetteFlash");
        if (sh != null)
        {
            flashMaterial = new Material(sh);
            flashImage.material = flashMaterial;
        }
        flashImage.enabled = false;

        // Debug dot rendered on top of the hand at the exact live aim point
        var dotGo = new GameObject("AimDebugDot");
        dotGo.transform.SetParent(canvasGo.transform, false);
        debugDotRect = dotGo.AddComponent<RectTransform>();
        debugDotRect.anchorMin = debugDotRect.anchorMax = new Vector2(0.5f, 0.5f);
        debugDotRect.pivot = new Vector2(0.5f, 0.5f);
        debugDotRect.sizeDelta = new Vector2(aimDebugDotSize, aimDebugDotSize);

        debugDotImage = dotGo.AddComponent<Image>();
        debugDotImage.raycastTarget = false;
        debugDotImage.color = aimDebugDotColor;
        debugDotImage.enabled = showAimDebugDot;
    }

    void LateUpdate()
    {
        if (cursorCanvas == null || Mouse.current == null) return;

        cursorCanvas.sortingOrder = canvasSortOrder;

        // Restore system cursor while paused (e.g. level complete popup)
        bool paused = Time.timeScale == 0f;
        Cursor.visible = paused;
        cursorCanvas.enabled = !paused;
        if (paused) return;

        if (idleSprite == null)
        {
            handImage.enabled = false;
            if (debugDotImage != null) debugDotImage.enabled = false;
            hasAimScreenPos = false;
            Cursor.visible = true;
            return;
        }
        handImage.enabled = true;

        float dt = Time.unscaledDeltaTime;
        bool charging = hook.IsCharging;
        float rawProgress = charging ? (useHookChargeCurve ? hook.Charge : hook.ChargeTime01) : 0f;

        // Detect end of charge -> trigger forward whip recoil if a throw actually occurred
        if (wasCharging && !charging)
        {
            if (hook.ThrowCount != lastThrowCount)
            {
                releasePower = Mathf.Clamp01(Mathf.Max(0.25f, lastChargeProgress));
                releaseStartAngle = currentPullAngle;
                releaseStartPos = currentPullPos;
                releaseTimer = Mathf.Max(0.02f, releaseDuration);
            }
            flashedThisCharge = false;
        }
        lastThrowCount = hook.ThrowCount;

        float animAngleOffset = 0f;
        Vector2 animPosOffset = Vector2.zero;
        Vector2 shakePos = Vector2.zero;
        float shakeAng = 0f;

        if (charging)
        {
            releaseTimer = 0f;
            float curved = pullCurve != null ? pullCurve.Evaluate(rawProgress) : rawProgress;

            animAngleOffset = maxPullAngle * curved;
            animPosOffset = pullbackOffset * curved;

            if (rawProgress > shakeStart)
            {
                float shakeT = (rawProgress - shakeStart) / Mathf.Max(0.0001f, 1f - shakeStart);
                if (shakePositionPixels > 0f)
                    shakePos = Random.insideUnitCircle * (shakePositionPixels * shakeT);
                if (shakeAngleDegrees > 0f)
                    shakeAng = Random.Range(-1f, 1f) * (shakeAngleDegrees * shakeT);
            }

            if (flashOnFullCharge && !flashedThisCharge && rawProgress >= 0.995f)
            {
                flashedThisCharge = true;
                flashTimer = Mathf.Max(0.01f, fullChargeFlashDuration);
            }

            currentPullAngle = animAngleOffset;
            currentPullPos = animPosOffset;
            lastChargeProgress = curved;
        }
        else if (releaseTimer > 0f)
        {
            releaseTimer -= dt;
            float u = 1f - Mathf.Clamp01(releaseTimer / Mathf.Max(0.02f, releaseDuration));
            float targetOvershootAng = releaseOvershootAngle * releasePower;
            Vector2 targetKickPos = releaseKickOffset * releasePower;

            // First 25% of duration: rapid whip forward from cocked pose to overshoot; remaining 75%: elastic settle to rest
            const float whipSplit = 0.25f;
            if (u < whipSplit)
            {
                float w = Mathf.SmoothStep(0f, 1f, u / whipSplit);
                animAngleOffset = Mathf.LerpUnclamped(releaseStartAngle, targetOvershootAng, w);
                animPosOffset = Vector2.LerpUnclamped(releaseStartPos, targetKickPos, w);
            }
            else
            {
                float s = Mathf.SmoothStep(0f, 1f, (u - whipSplit) / (1f - whipSplit));
                animAngleOffset = Mathf.LerpUnclamped(targetOvershootAng, 0f, s);
                animPosOffset = Vector2.LerpUnclamped(targetKickPos, Vector2.zero, s);
            }
        }

        wasCharging = charging;

        // Choose sprite state
        Sprite activeSprite = (charging && chargingSprite != null && rawProgress >= chargeSpriteThreshold)
            ? chargingSprite
            : idleSprite;
        handImage.sprite = activeSprite;

        // Apply live-tunable size & pivot (preserving sprite aspect ratio so non-square sprites align 1:1 with pivot/hotspot)
        float aspect = activeSprite != null && activeSprite.rect.height > 0f
            ? activeSprite.rect.width / activeSprite.rect.height
            : 1f;
        Vector2 rectSize = aspect >= 1f
            ? new Vector2(cursorSize, cursorSize / aspect)
            : new Vector2(cursorSize * aspect, cursorSize);
        cursorRect.pivot = wristPivot;
        cursorRect.sizeDelta = rectSize;

        float totalAngle = baseAngle + animAngleOffset + shakeAng;
        if (angleStep > 0.01f)
            totalAngle = Mathf.Round(totalAngle / angleStep) * angleStep;

        // Flip horizontally to face left when the cursor is to the left of the player
        Vector2 mouseScreen = Mouse.current.position.ReadValue();
        bool facingLeft = false;
        if (flipWhenLeftOfPlayer && Camera.main != null)
        {
            Vector3 playerScreen = Camera.main.WorldToScreenPoint(transform.position);
            facingLeft = mouseScreen.x < playerScreen.x;
        }
        float dirSign = facingLeft ? -1f : 1f;

        // Place wrist so that hotspotPoint (palm/grip) aligns with the mouse pointer at rest
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, mouseScreen, null, out Vector2 localMouse);
        Vector2 localHotspotOffset = Vector2.Scale(hotspotPoint - wristPivot, rectSize);
        localHotspotOffset.x *= dirSign;
        Vector2 wristToHotspot = Rotate(localHotspotOffset, baseAngle * dirSign);
        Vector2 mirroredAnimPos = new Vector2(animPosOffset.x * dirSign, animPosOffset.y);

        cursorRect.localScale = new Vector3(dirSign, 1f, 1f);
        cursorRect.anchoredPosition = localMouse - wristToHotspot + mirroredAnimPos + shakePos;
        cursorRect.localRotation = Quaternion.Euler(0f, 0f, totalAngle * dirSign);

        // Compute the live screen-space position of the palm center (hotspotPoint) after rotation/pullback
        Vector2 localHotspot = Vector2.Scale(hotspotPoint - wristPivot, rectSize);
        Vector3 aimScreen3 = cursorRect.TransformPoint(new Vector3(localHotspot.x, localHotspot.y, 0f));
        currentAimScreenPos = new Vector2(aimScreen3.x, aimScreen3.y);
        hasAimScreenPos = true;

        // Update debug aim dot at the exact aim position
        if (debugDotImage != null)
        {
            debugDotImage.enabled = showAimDebugDot;
            if (showAimDebugDot)
            {
                debugDotRect.sizeDelta = new Vector2(aimDebugDotSize, aimDebugDotSize);
                debugDotRect.position = new Vector3(currentAimScreenPos.x, currentAimScreenPos.y, 0f);
                debugDotImage.color = aimDebugDotColor;
            }
        }

        // Update 100% charge flash overlay
        if (flashTimer > 0f)
        {
            flashTimer -= dt;
            float f = Mathf.Clamp01(flashTimer / Mathf.Max(0.01f, fullChargeFlashDuration));
            flashImage.enabled = true;
            flashImage.sprite = activeSprite;
            Color c = fullChargeFlashColor;
            c.a = f * fullChargeFlashIntensity;
            flashImage.color = c;
        }
        else if (flashImage.enabled)
        {
            flashImage.enabled = false;
        }
    }

    static Vector2 Rotate(Vector2 v, float degrees)
    {
        if (Mathf.Approximately(degrees, 0f)) return v;
        float rad = degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
    }

    void OnDisable()
    {
        Cursor.visible = true;
        if (cursorCanvas != null) cursorCanvas.enabled = false;
    }

    void OnDestroy()
    {
        Cursor.visible = true;
        if (flashMaterial != null) Destroy(flashMaterial);
        if (cursorCanvas != null) Destroy(cursorCanvas.gameObject);
    }
}
