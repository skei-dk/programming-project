using UnityEngine;

// Collectible star (for now any sprite, e.g. a square). Touch it with the player to pick it up.
// Needs a LevelStars object in the scene to count it and show the popup.
[RequireComponent(typeof(Collider2D))]
public class Star : MonoBehaviour
{
    void Awake()
    {
        // The star is a trigger: the player passes through it instead of standing on it
        GetComponent<Collider2D>().isTrigger = true;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerMovement>() == null) return; // only the player collects

        if (LevelStars.Instance != null) LevelStars.Instance.Collect();
        gameObject.SetActive(false);
    }
}
