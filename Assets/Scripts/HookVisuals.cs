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
    // handSortingOrder: draw order of the hand. Higher = drawn on top of more things.
    public int handSortingOrder = 12;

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

    void Start()
    {
        hook = GetComponent<GrappleHook>();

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

        UpdateCursor();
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
}
