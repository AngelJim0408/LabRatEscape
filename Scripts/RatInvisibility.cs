using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Lives on the rat. Press Q next to a cheese wedge to eat it: the cheese is consumed and scientists
/// cannot see or sense the rat for 30 seconds. Shows a hint, a countdown and a light screen tint.
/// </summary>
public class RatInvisibility : MonoBehaviour
{
    public static bool Active { get; private set; }

    public float eatDistance = 0.6f;     // how close the rat must be to the cheese (metres)

    float remaining;
    LevelPickup nearest;
    static Texture2D tint;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = false; tint = null; }

    public void Activate(float seconds)
    {
        remaining = Mathf.Max(0.1f, seconds);   // eating more cheese restarts the timer
        Active = true;
    }

    void Update()
    {
        if (Active)
        {
            remaining -= Time.deltaTime;
            if (remaining <= 0f) { remaining = 0f; Active = false; }
        }

        nearest = FindNearestCheese();
        if (nearest != null && QPressed())
        {
            Activate(nearest.invisibleSeconds);
            Destroy(nearest.gameObject);          // consumed
            nearest = null;
        }
    }

    LevelPickup FindNearestCheese()
    {
        LevelPickup best = null;
        float bestD = eatDistance;
        foreach (var c in FindObjectsByType<LevelPickup>(FindObjectsSortMode.None))
        {
            Vector3 p = transform.position;
            var r = c.GetComponentInChildren<Renderer>();
            float d = r != null ? Vector3.Distance(r.bounds.ClosestPoint(p), p)
                                : Vector3.Distance(c.transform.position, p);
            if (d <= bestD) { bestD = d; best = c; }
        }
        return best;
    }

    static bool QPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Q);
#endif
    }

    void OnDestroy() { Active = false; }

    void OnGUI()
    {
        if (nearest != null)
            GUI.Label(new Rect(Screen.width * 0.5f - 90, Screen.height * 0.6f, 220, 24), "Press Q to eat cheese");
        if (!Active) return;
        if (tint == null)
        {
            tint = new Texture2D(1, 1);
            tint.SetPixel(0, 0, new Color(0.55f, 0.8f, 1f, 0.12f));
            tint.Apply();
        }
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), tint);
        GUI.Label(new Rect(12, 10, 400, 24), $"INVISIBLE  {Mathf.CeilToInt(remaining)}s");
    }
}
