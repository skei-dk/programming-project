using UnityEngine;
using UnityEngine.SceneManagement;

// End of the level: an invisible trigger zone. When the player enters it, the game pauses
// and a window shows how many stars were collected out of all stars on the level.
[RequireComponent(typeof(Collider2D))]
public class LevelFinish : MonoBehaviour
{
    // titleText: window title.
    public string titleText = "Level complete!";
    // starsText: second line. {0} = collected, {1} = total.
    public string starsText = "Stars: {0} / {1}";
    // restartText: button that restarts the level.
    public string restartText = "Restart";
    // fontSizePercent: text size as a share of the screen height. Higher = bigger text.
    [Range(0.01f, 0.1f)] public float fontSizePercent = 0.045f;

    bool finished;
    GUIStyle label, button;

    void Awake()
    {
        GetComponent<Collider2D>().isTrigger = true;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (finished) return;
        if (other.GetComponentInParent<PlayerMovement>() == null) return;

        finished = true;
        Time.timeScale = 0f; // pause the game while the window is open
    }

    void OnGUI()
    {
        if (!finished) return;
        int size = Mathf.RoundToInt(Screen.height * fontSizePercent);
        if (label == null)
        {
            label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            button = new GUIStyle(GUI.skin.button);
        }
        label.fontSize = size;
        button.fontSize = size;

        int collected = LevelStars.Instance != null ? LevelStars.Instance.Collected : 0;
        int total = LevelStars.Instance != null ? LevelStars.Instance.Total : 0;

        // Dark box in the middle of the screen
        float w = Screen.width * 0.45f, h = size * 7f;
        Rect box = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUI.Box(box, GUIContent.none);
        GUI.Box(box, GUIContent.none);

        GUI.Label(new Rect(box.x, box.y + size * 0.6f, w, size * 1.5f), titleText, label);
        GUI.Label(new Rect(box.x, box.y + size * 2.4f, w, size * 1.5f), string.Format(starsText, collected, total), label);

        if (GUI.Button(new Rect(box.x + w * 0.25f, box.y + size * 4.6f, w * 0.5f, size * 1.6f), restartText, button))
        {
            Time.timeScale = 1f;
            Scene scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
            // In the editor this also works for scenes not added to Build Settings
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(scene.buildIndex);
#endif
        }
    }
}
