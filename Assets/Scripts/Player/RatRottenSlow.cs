using UnityEngine;

/// <summary>
/// Lives on the rat. Eating a rotten cheese (Q, handled by RatInvisibility) calls Activate:
/// the rat moves slower for a few seconds. GameUI shows the green popup + timer, SoundManager plays the "bad" sound.
/// </summary>
public class RatRottenSlow : MonoBehaviour
{
    public static bool Active { get; private set; }
    public static float Remaining { get; private set; }
    public static float Duration { get; private set; }
    public static event System.Action<float> Activated;      // seconds

    RatController controller;
    float remaining;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = false; Remaining = 0f; Duration = 0f; Activated = null; }

    void Awake() { controller = GetComponent<RatController>(); }

    public void Activate(float seconds, float slowMultiplier)
    {
        remaining = Mathf.Max(0.1f, seconds);    // another rotten cheese restarts the timer
        Active = true;
        Remaining = Duration = remaining;
        Apply(Mathf.Clamp(slowMultiplier, 0.05f, 1f));
        Activated?.Invoke(remaining);
    }

    void Update()
    {
        if (!Active) return;
        remaining -= Time.deltaTime;
        if (remaining <= 0f) { remaining = 0f; Active = false; Apply(1f); }
        Remaining = remaining;
    }

    void Apply(float m)
    {
        if (controller == null) controller = GetComponent<RatController>();
        if (controller != null) controller.SlowMultiplier = m;
    }

    void OnDisable() { Apply(1f); }
    void OnDestroy() { Active = false; Remaining = 0f; }
}
