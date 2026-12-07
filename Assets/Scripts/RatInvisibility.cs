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
    public static float Remaining { get; private set; }      // seconds of invisibility left
    public static float Duration { get; private set; }       // length of the current invisibility (for the timer bar)
    public static bool CheeseInRange { get; private set; }   // rat is close enough to eat a cheese
    public static LevelPickup.Kind CheeseInRangeKind { get; private set; }   // which cheese that is (yellow / orange)
    public static event System.Action<float> Activated;      // fired when cheese is eaten (seconds) - GameUI shows the popup

    public float eatDistance = 0.6f;     // how close the rat must be to the cheese (metres)

    float remaining;
    LevelPickup nearest;
    static Texture2D tint;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = false; Remaining = 0f; Duration = 0f; CheeseInRange = false; Activated = null; tint = null; }

    public void Activate(float seconds)
    {
        remaining = Mathf.Max(0.1f, seconds);   // eating more cheese restarts the timer
        Active = true;
        Remaining = Duration = remaining;
        Activated?.Invoke(remaining);
    }

    void Update()
    {
        if (Active)
        {
            remaining -= Time.deltaTime;
            if (remaining <= 0f) { remaining = 0f; Active = false; }
            Remaining = remaining;
        }

        nearest = FindNearestCheese();
        CheeseInRange = nearest != null;
        if (nearest != null) CheeseInRangeKind = nearest.DisplayKind;   // rotten cheese looks like a normal one
        if (nearest != null && QPressed())
        {
            if (nearest.kind == LevelPickup.Kind.Rotten)
            {
                var slow = GetComponent<RatRottenSlow>();
                if (slow == null) slow = gameObject.AddComponent<RatRottenSlow>();
                slow.Activate(nearest.slowSeconds, nearest.slowMultiplier);
            }
            else if (nearest.kind == LevelPickup.Kind.Speed)
            {
                var boost = GetComponent<RatSpeedBoost>();
                if (boost == null) boost = gameObject.AddComponent<RatSpeedBoost>();
                boost.Activate(nearest.speedSeconds, nearest.speedMultiplier);
            }
            else Activate(nearest.invisibleSeconds);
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

    void OnDestroy() { Active = false; Remaining = 0f; CheeseInRange = false; }
    void OnDisable() { CheeseInRange = false; }

    void OnGUI()
    {
        bool fancyUI = GameUI.Instance != null;   // GameUI draws the prompt + timer; these labels are the fallback
        if (nearest != null && !fancyUI)
            GUI.Label(new Rect(Screen.width * 0.5f - 90, Screen.height * 0.6f, 220, 24),
                      nearest.DisplayKind == LevelPickup.Kind.Speed ? "Press Q to eat speed cheese" : "Press Q to eat cheese");
        if (RatSpeedBoost.Active && !fancyUI)
            GUI.Label(new Rect(12, 34, 400, 24), $"SPEED BOOST  {RatSpeedBoost.Remaining:0.0}s");
        if (RatRottenSlow.Active && !fancyUI)
            GUI.Label(new Rect(12, 58, 400, 24), $"ROTTEN CHEESE - SLOWED  {RatRottenSlow.Remaining:0.0}s");
        if (!Active) return;
        if (tint == null)
        {
            tint = new Texture2D(1, 1);
            tint.SetPixel(0, 0, new Color(0.55f, 0.8f, 1f, 0.12f));
            tint.Apply();
        }
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), tint);
        if (!fancyUI) GUI.Label(new Rect(12, 10, 400, 24), $"INVISIBLE  {Mathf.CeilToInt(remaining)}s");
    }
}
