using UnityEngine;

// One per scene. Counts all stars on the level, how many were collected,
// and shows a short "you got a star" popup. Simple OnGUI text for playtests (real UI later).
public class LevelStars : MonoBehaviour
{
    public static LevelStars Instance { get; private set; }

    [Header("Star popup")]
    // pickupText: text shown when a star is collected. {0} = collected, {1} = total.
    public string pickupText = "Nice! You found a star! ({0}/{1})";
    // popupDuration: how long the popup stays on screen (seconds). Higher = stays longer.
    public float popupDuration = 1.5f;
    // fontSizePercent: text size as a share of the screen height. Higher = bigger text.
    [Range(0.01f, 0.1f)] public float fontSizePercent = 0.04f;

    public int Total { get; private set; }
    public int Collected { get; private set; }

    float popupTimer;
    GUIStyle style;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        // Count every star placed on the level (also inactive ones)
        Total = FindObjectsByType<Star>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        Collected = 0;
    }

    public void Collect()
    {
        Collected++;
        popupTimer = popupDuration;
    }

    void Update()
    {
        if (popupTimer > 0f) popupTimer -= Time.unscaledDeltaTime;
    }

    void OnGUI()
    {
        if (popupTimer <= 0f) return;
        if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        style.fontSize = Mathf.RoundToInt(Screen.height * fontSizePercent);

        // Fade out during the last third of the popup
        float alpha = Mathf.Clamp01(popupTimer / (popupDuration / 3f));
        style.normal.textColor = new Color(1f, 0.9f, 0.2f, alpha);

        Rect r = new Rect(0, Screen.height * 0.15f, Screen.width, style.fontSize * 2f);
        GUI.Label(r, string.Format(pickupText, Collected, Total), style);
    }
}
