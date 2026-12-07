using UnityEngine;

/// <summary>
/// Lives on the rat. Eating an orange cheese (Q, handled by RatInvisibility) calls Activate:
/// the rat runs faster for a couple of seconds. GameUI shows the popup, timer and orange screen glow.
/// </summary>
public class RatSpeedBoost : MonoBehaviour
{
    public static bool Active { get; private set; }
    public static float Remaining { get; private set; }
    public static float Duration { get; private set; }
    public static event System.Action<float> Activated;      // seconds

    RatController controller;
    float remaining, multiplier = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = false; Remaining = 0f; Duration = 0f; Activated = null; }

    void Awake() { controller = GetComponent<RatController>(); }

    public void Activate(float seconds, float speedMultiplier)
    {
        remaining = Mathf.Max(0.1f, seconds);    // eating another one restarts the timer
        multiplier = Mathf.Max(1f, speedMultiplier);
        Active = true;
        Remaining = Duration = remaining;
        Apply(multiplier);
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
        if (controller != null) controller.BoostMultiplier = m;
    }

    void OnDisable() { Apply(1f); }
    void OnDestroy() { Active = false; Remaining = 0f; }
}
