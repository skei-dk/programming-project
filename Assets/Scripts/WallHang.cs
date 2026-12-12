using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;

// Wall/ceiling hang: after the hook pulls the player to a side wall or ceiling, the player sticks to it.
// Side wall: A/D turns the face; Space facing wall = climb jump, facing away = kick off sideways.
// Ceiling: Space while holding A/D = launch sideways and fall; Space alone = let go and drop down.
// Works only together with GrappleHook.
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
    // minWallSteepness: normal.y threshold to tell floor, wall and ceiling apart (0..1). Higher = stricter vertical/horizontal check.
    [Range(0f, 1f)] public float minWallSteepness = 0.7f;
    // ceilingCheckDistance: how far above the player's head we verify a real ceiling before entering ceiling-hang mode.
    public float ceilingCheckDistance = 0.25f;

    [Header("Attach Sound")]
    // attachSound: audio clip played when the player attaches to a wall or ceiling (not when the hook hits).
    public AudioClip attachSound;
    // sfxMixerGroup: optional Audio Mixer Group (e.g. SFX) to route this sound through.
    public AudioMixerGroup sfxMixerGroup;
    // attachVolume: volume / gain of the attach sound (0 = muted, 1 = original, > 1 = boosted louder than the clip).
    [Range(0f, 5f)] public float attachVolume = 1f;
    // attachStartTime: start offset in seconds (supports tenths/hundredths, e.g. 0.05).
    [Range(0f, 1f)] public float attachStartTime = 0f;
    // attachEndTime: end time in seconds (supports tenths/hundredths; 0 or <= startTime = play until the end).
    [Range(0f, 1f)] public float attachEndTime = 0f;

    public bool IsHanging { get; private set; }

    PlayerMovement player;
    Rigidbody2D rb;
    BoxCollider2D col;
    SpriteRenderer sr;
    AudioSource audioSource;
    AudioClip trimmedClip;
    AudioClip cachedSourceClip;
    float cachedStartTime = -1f;
    float cachedEndTime = -1f;
    float cachedVolume = -1f;
    float wallSide;        // -1 = wall on the left, 1 = wall on the right
    bool facingWall;
    bool isCeiling;
    float lockTimer;

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<BoxCollider2D>();
        sr = GetComponent<SpriteRenderer>();
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }
        EnsureTrimmedClip();
    }

    void OnDestroy()
    {
        if (trimmedClip != null) Destroy(trimmedClip);
    }

    // Called by GrappleHook when the pull ends. normal = surface direction at the hook point.
    public void TryAttach(Vector2 normal)
    {
        TryAttach(normal, rb.position - normal, true);
    }

    public void TryAttach(Vector2 normal, Vector2 hookPoint, bool playSound = true)
    {
        if (normal.y > minWallSteepness) return; // floor (surface below): do not stick

        bool ceiling = normal.y < -minWallSteepness;
        float side = -Mathf.Sign(normal.x);

        // Safety check: only stay in ceiling mode if there is actually a ceiling above the player's head;
        // otherwise treat it as a side wall so the player can still wall-jump up.
        if (ceiling && !HasCeilingAbove())
        {
            ceiling = false;
            side = DetectWallSide(hookPoint);
        }

        isCeiling = ceiling;
        lockTimer = 0f;
        IsHanging = true;
        player.controlsLocked = true;
        rb.gravityScale = 0f;
        rb.linearVelocity = Vector2.zero;

        if (!isCeiling)
        {
            wallSide = side;
            facingWall = true;
            Face(wallSide);
        }

        if (playSound) PlayAttachSound();
    }

    public void PlayAttachSound()
    {
        if (attachSound == null || audioSource == null) return;

        EnsureTrimmedClip();
        if (trimmedClip == null) return;

        audioSource.Stop();
        audioSource.clip = trimmedClip;
        audioSource.volume = Mathf.Clamp01(attachVolume);
        if (sfxMixerGroup != null) audioSource.outputAudioMixerGroup = sfxMixerGroup;
        audioSource.Play();
    }

    // Pre-slices the [attachStartTime..attachEndTime] range and bakes gain (> 1) into an in-memory PCM AudioClip
    // so playback starts immediately at the exact sample with zero seeking or scheduling delay.
    void EnsureTrimmedClip()
    {
        if (attachSound == null) return;
        if (trimmedClip != null &&
            cachedSourceClip == attachSound &&
            Mathf.Approximately(cachedStartTime, attachStartTime) &&
            Mathf.Approximately(cachedEndTime, attachEndTime) &&
            Mathf.Approximately(cachedVolume, attachVolume))
        {
            return;
        }

        if (attachSound.loadState != AudioDataLoadState.Loaded)
            attachSound.LoadAudioData();

        int totalSamples = attachSound.samples;
        int channels = attachSound.channels;
        int freq = attachSound.frequency;
        float clipLength = attachSound.length;
        if (totalSamples <= 0 || channels <= 0 || freq <= 0 || clipLength <= 0f) return;

        float start = Mathf.Clamp(attachStartTime, 0f, Mathf.Max(0f, clipLength - 0.001f));
        float end = attachEndTime > start ? Mathf.Min(attachEndTime, clipLength) : clipLength;

        int startSample = Mathf.Clamp(Mathf.RoundToInt(start * freq), 0, totalSamples - 1);
        int endSample = Mathf.Clamp(Mathf.RoundToInt(end * freq), startSample + 1, totalSamples);
        int sampleCount = endSample - startSample;
        if (sampleCount <= 0) return;

        float[] data = new float[sampleCount * channels];
        if (!attachSound.GetData(data, startSample)) return;

        float gain = attachVolume > 1f ? attachVolume : 1f;
        if (gain > 1.001f)
        {
            for (int i = 0; i < data.Length; i++)
                data[i] = Mathf.Clamp(data[i] * gain, -1f, 1f);
        }

        if (trimmedClip != null) Destroy(trimmedClip);
        trimmedClip = AudioClip.Create("AttachSoundTrimmed", sampleCount, channels, freq, false);
        trimmedClip.SetData(data, 0);

        cachedSourceClip = attachSound;
        cachedStartTime = attachStartTime;
        cachedEndTime = attachEndTime;
        cachedVolume = attachVolume;
    }

    bool HasCeilingAbove()
    {
        if (col == null || !col.enabled) return true;
        Vector2 checkSize = new Vector2(col.bounds.size.x * 0.6f, col.bounds.size.y);
        return Physics2D.BoxCast(col.bounds.center, checkSize, 0f, Vector2.up, ceilingCheckDistance, player.groundLayer);
    }

    float DetectWallSide(Vector2 hookPoint)
    {
        if (col != null && col.enabled)
        {
            Vector2 checkSize = new Vector2(col.bounds.size.x, col.bounds.size.y * 0.6f);
            bool hitRight = Physics2D.BoxCast(col.bounds.center, checkSize, 0f, Vector2.right, ceilingCheckDistance, player.groundLayer);
            bool hitLeft = Physics2D.BoxCast(col.bounds.center, checkSize, 0f, Vector2.left, ceilingCheckDistance, player.groundLayer);
            if (hitRight && !hitLeft) return 1f;
            if (hitLeft && !hitRight) return -1f;
        }
        return hookPoint.x >= rb.position.x ? 1f : -1f;
    }

    public void Detach()
    {
        lockTimer = 0f;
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

        if (isCeiling)
        {
            // Ceiling: hold A/D + Space to kick off sideways and drop; Space alone simply lets go
            float holdX = 0f;
            if (kb.aKey.isPressed) holdX -= 1f;
            if (kb.dKey.isPressed) holdX += 1f;
            if (holdX != 0f) Face(holdX);

            if (kb.spaceKey.wasPressedThisFrame)
            {
                if (holdX != 0f) CeilingKickOff(holdX);
                else Detach();
            }
            return;
        }

        // Side wall: A/D turns the face toward or away from the wall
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

    void CeilingKickOff(float dir)
    {
        Detach();
        Face(dir);
        rb.gravityScale = player.fallGravity;
        rb.linearVelocity = new Vector2(dir * kickOffSpeed, 0f);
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