using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
    // moveSpeed: walkspeed: higher = faster; lower = slower. 0 = no movement.
    public float moveSpeed = 6f;
    Rigidbody2D rb;

    void Awake() { rb = GetComponent<Rigidbody2D>(); }

    void Update()
    {
        float x = 0;
        if (Keyboard.current.aKey.isPressed) x -= 1;
        if (Keyboard.current.dKey.isPressed) x += 1;
        rb.linearVelocity = new Vector2(x * moveSpeed, rb.linearVelocity.y);
    }
}