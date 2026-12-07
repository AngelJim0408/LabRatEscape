using UnityEngine;

/// <summary>
/// Little dust puffs and glittery motes left behind the rat as it walks (only while it's on the ground and moving).
/// While the orange speed cheese is active the trail turns into a denser orange streak; while invisible it goes cyan.
/// Added automatically by RatController.
/// </summary>
public class RatTrail : MonoBehaviour
{
    public Color dustColor = new Color(0.78f, 0.74f, 0.68f);
    public Color sparkleColor = new Color(0.85f, 0.95f, 1f);
    public Color speedColor = new Color(1f, 0.5f, 0.1f);
    public Color cloakColor = new Color(0.3f, 0.95f, 1f);
    public Color rottenColor = new Color(0.45f, 0.85f, 0.25f);
    [Tooltip("Dust puffs per metre walked.")]
    public float puffsPerMetre = 14f;
    [Tooltip("Sparkles per metre walked.")]
    public float sparklesPerMetre = 6f;

    CharacterController cc;
    Transform holder;
    ParticleSystem dust, sparkles;
    float airTime;

    void Start()
    {
        cc = GetComponent<CharacterController>();
        holder = new GameObject("RatTrail").transform;
        holder.SetParent(transform, false);
        holder.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // shapes emit along +Z -> upwards
        dust = BuildDust(holder);
        sparkles = BuildSparkles(holder);
        PlaceAtFeet();
    }

    ParticleSystem BuildDust(Transform parent)
    {
        var ps = VfxUtil.NewSystem("Dust", parent, false, true);
        var m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.15f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = dustColor;
        m.gravityModifier = -0.005f;
        var e = ps.emission; e.rateOverTime = 0f; e.rateOverDistance = puffsPerMetre;
        var s = ps.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 35f; s.radius = 0.05f;
        var c = ps.colorOverLifetime; c.enabled = true; c.color = VfxUtil.Fade(dustColor, dustColor, 0f, 0.45f);
        var z = ps.sizeOverLifetime; z.enabled = true;
        z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 2.6f)));
        var r = ps.rotationOverLifetime; r.enabled = true; r.z = new ParticleSystem.MinMaxCurve(-1f, 1f);
        ps.Play();
        return ps;
    }

    ParticleSystem BuildSparkles(Transform parent)
    {
        var ps = VfxUtil.NewSystem("Sparkles", parent, true, true);
        var m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.3f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.018f);
        m.startColor = sparkleColor;
        var e = ps.emission; e.rateOverTime = 0f; e.rateOverDistance = sparklesPerMetre;
        var s = ps.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 45f; s.radius = 0.06f;
        var c = ps.colorOverLifetime; c.enabled = true; c.color = VfxUtil.Fade(Color.white, Color.white, 1f);
        var n = ps.noise; n.enabled = true; n.strength = 0.08f; n.frequency = 2f;
        ps.Play();
        return ps;
    }

    // Keep the emitter at the bottom of the CharacterController (its size is changed after spawn).
    void PlaceAtFeet()
    {
        float feet = cc != null ? cc.center.y - cc.height * 0.5f + 0.01f : -0.2f;
        holder.localPosition = new Vector3(0f, feet, 0f);
    }

    void LateUpdate()
    {
        if (holder == null) return;
        PlaceAtFeet();

        bool grounded = cc == null || !cc.enabled || cc.isGrounded;
        airTime = grounded ? 0f : airTime + Time.deltaTime;
        bool onFloor = airTime < 0.12f;                 // brief grace so bumps don't cut the trail

        bool fast = RatSpeedBoost.Active, cloaked = RatInvisibility.Active;
        float boost = fast ? 3f : 1f;

        var de = dust.emission;
        de.enabled = onFloor;
        de.rateOverDistance = puffsPerMetre * (fast ? 1.6f : 1f);
        var dm = dust.main;
        bool slowed = RatRottenSlow.Active;
        dm.startColor = fast ? Color.Lerp(dustColor, speedColor, 0.5f) : slowed ? Color.Lerp(dustColor, rottenColor, 0.55f) : dustColor;

        var se = sparkles.emission;
        se.enabled = onFloor || fast;
        se.rateOverDistance = sparklesPerMetre * boost;
        var sm = sparkles.main;
        sm.startColor = fast ? speedColor : cloaked ? cloakColor : slowed ? rottenColor : sparkleColor;
        sm.startSize = fast ? new ParticleSystem.MinMaxCurve(0.012f, 0.03f) : new ParticleSystem.MinMaxCurve(0.008f, 0.018f);
    }
}
