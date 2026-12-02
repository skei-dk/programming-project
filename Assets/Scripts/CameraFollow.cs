using UnityEngine;

// Camera follow: keeps the player centered, lags a little while moving, shakes on hard landings.
public class CameraFollow : MonoBehaviour
{
    [Header("Target")]
    // target: the object to follow (drag Player here).
    public Rigidbody2D target;

    [Header("Follow")]
    // smoothTime: how long the camera takes to catch up while moving. Higher = more lag; 0 = no lag.
    public float smoothTime = 0.15f;
    // stopSmoothTime: how long the camera takes to settle after the player stops. Higher = gentler, slower settle.
    public float stopSmoothTime = 0.35f;
    // catchUpDistance: if the player is farther than this, the camera catches up faster. Lower = speeds up sooner.
    public float catchUpDistance = 3f;
    // catchUpSmoothTime: lag while catching up. Lower = snaps back faster.
    public float catchUpSmoothTime = 0.05f;

    [Header("Landing shake")]
    // weakShakeHeight: fall height (units) that triggers a weak shake. Lower = shakes more often.
    public float weakShakeHeight = 4f;
    // weakShakeStrength: how far the weak shake moves the camera. Higher = stronger.
    public float weakShakeStrength = 0.08f;
    // weakShakeDuration: weak shake length in seconds. Higher = longer.
    public float weakShakeDuration = 0.12f;
    // strongShakeHeight: fall height (units) that triggers a strong shake. Lower = strong shake more often.
    public float strongShakeHeight = 8f;
    // strongShakeStrength: how far the strong shake moves the camera. Higher = stronger.
    public float strongShakeStrength = 0.2f;
    // strongShakeDuration: strong shake length in seconds. Higher = longer.
    public float strongShakeDuration = 0.25f;

    Vector3 basePos, velocity;
    float shakeTimer, shakeDuration, shakeStrength;
    float peakY, lastVy;

    void Start()
    {
        basePos = transform.position;
        if (target == null) return;
        basePos = Goal();
        peakY = target.position.y;
    }

    void LateUpdate()
    {
        if (target == null) return;

        // Follow with a little lag; catch up faster when far behind, settle gently when stopped
        Vector3 goal = Goal();
        bool isMoving = target.linearVelocity.sqrMagnitude > 0.01f;
        float time = Vector2.Distance(basePos, goal) > catchUpDistance
            ? catchUpSmoothTime
            : (isMoving ? smoothTime : stopSmoothTime);
        basePos = Vector3.SmoothDamp(basePos, goal, ref velocity, time);

        DetectLanding();

        // Shake fades out over its duration
        Vector3 shake = Vector3.zero;
        if (shakeTimer > 0f)
        {
            shakeTimer -= Time.deltaTime;
            shake = (Vector3)(Random.insideUnitCircle * shakeStrength * (shakeTimer / shakeDuration));
        }
        transform.position = basePos + shake;
    }

    // Landing = was falling, now stopped. Fall height = highest point in the air minus current height.
    void DetectLanding()
    {
        float vy = target.linearVelocity.y;
        float y = target.position.y;
        if (Mathf.Abs(vy) > 0.01f) peakY = Mathf.Max(peakY, y);

        if (lastVy < -1f && Mathf.Abs(vy) <= 0.01f)
        {
            float height = peakY - y;
            if (height >= strongShakeHeight) Shake(strongShakeStrength, strongShakeDuration);
            else if (height >= weakShakeHeight) Shake(weakShakeStrength, weakShakeDuration);
            peakY = y;
        }
        if (Mathf.Abs(vy) <= 0.01f) peakY = y;
        lastVy = vy;
    }

    public void Shake(float strength, float duration)
    {
        shakeStrength = strength;
        shakeDuration = Mathf.Max(0.01f, duration);
        shakeTimer = shakeDuration;
    }

    Vector3 Goal()
    {
        return new Vector3(target.position.x, target.position.y, transform.position.z);
    }
}