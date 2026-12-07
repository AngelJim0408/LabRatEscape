using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gives the scientist a pair of rocket hover boots: the body floats a little off the floor and bobs,
/// leans into its movement, and jets of fire blast out of the bottom of each boot.
/// Purely visual - the CharacterController (and so collisions, sight and grabbing) stays where it was.
/// Positions are in the Scientist model's own units (metres, feet at y = 0, toes toward +Z).
/// </summary>
public class HoverBoots : MonoBehaviour
{
    [Header("Hover")]
    public float hoverHeight = 0.28f;
    public float bobAmount = 0.035f;
    public float bobSpeed = 2.2f;
    [Tooltip("Degrees the body leans forward at full walking speed.")]
    public float leanAngle = 8f;

    [Header("Boots (model space)")]
    [Tooltip("Sideways distance from the middle of the body to the middle of each foot.")]
    public float footSpacing = 0.1f;
    [Tooltip("Forward offset of the foot centre (toes point to +Z).")]
    public float footForward = 0.03f;
    public Color bootColor = new Color(0.16f, 0.17f, 0.2f);
    public Color trimColor = new Color(1f, 0.55f, 0.08f);

    [Header("Thrusters")]
    public Color flameHot = new Color(1f, 0.95f, 0.65f);
    public Color flameMid = new Color(1f, 0.5f, 0.07f);
    public Color flameEnd = new Color(0.75f, 0.08f, 0f);
    public bool thrusterLight = true;

    /// <summary>The floating part of the scientist (model + boots). Things that should move with the body can parent to it.</summary>
    public Transform Visual { get; private set; }

    Light glow;
    Vector3 lastPos;
    float lean, seed;
    readonly List<ParticleSystem> flames = new List<ParticleSystem>();

    void Awake()
    {
        seed = Random.value * 10f;
        BuildVisualPivot();
        BuildBoot(-1f);
        BuildBoot(1f);
        if (thrusterLight) BuildLight();
        lastPos = transform.position;
        Visual.localPosition = Vector3.up * hoverHeight;
    }

    // Move the model under a child we can lift and tilt without touching the CharacterController.
    void BuildVisualPivot()
    {
        var pivot = new GameObject("HoverVisual").transform;
        var kids = new List<Transform>();
        foreach (Transform c in transform) kids.Add(c);
        pivot.SetParent(transform, false);
        foreach (var c in kids) c.SetParent(pivot, false);

        // Single-mesh FBX: the mesh sits on the root itself, so draw a copy on the pivot instead.
        var mf = GetComponent<MeshFilter>();
        var mr = GetComponent<MeshRenderer>();
        if (mf != null && mr != null && mr.enabled)
        {
            var body = new GameObject("Body");
            body.transform.SetParent(pivot, false);
            body.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = body.AddComponent<MeshRenderer>();
            r.sharedMaterials = mr.sharedMaterials;
            r.shadowCastingMode = mr.shadowCastingMode;
            mr.enabled = false;
        }
        Visual = pivot;
    }

    void BuildBoot(float side)
    {
        float x = side * footSpacing, z = footForward;
        var boot = new GameObject(side < 0 ? "HoverBoot_L" : "HoverBoot_R").transform;
        boot.SetParent(Visual, false);
        boot.localPosition = new Vector3(x, 0f, z);

        var shell = LitMaterial(bootColor, 0.75f, 0.6f, Color.black);
        var trim = LitMaterial(trimColor, 0.2f, 0.5f, trimColor * 0.6f);
        var metal = LitMaterial(new Color(0.55f, 0.57f, 0.6f), 0.9f, 0.75f, Color.black);
        var hot = LitMaterial(new Color(1f, 0.6f, 0.15f), 0f, 0.3f, new Color(1f, 0.45f, 0.05f) * 2.5f);

        Part(boot, PrimitiveType.Cube, "Shell", new Vector3(0f, 0.085f, 0f), new Vector3(0.155f, 0.17f, 0.3f), shell);
        Part(boot, PrimitiveType.Cube, "ToeCap", new Vector3(0f, 0.05f, 0.14f), new Vector3(0.162f, 0.1f, 0.05f), metal);
        Part(boot, PrimitiveType.Cube, "Stripe", new Vector3(0f, 0.125f, 0f), new Vector3(0.165f, 0.022f, 0.305f), trim);
        Part(boot, PrimitiveType.Cylinder, "Cuff", new Vector3(0f, 0.18f, -0.03f), new Vector3(0.17f, 0.022f, 0.17f), metal);
        Part(boot, PrimitiveType.Cylinder, "Thruster", new Vector3(0f, -0.018f, -0.05f), new Vector3(0.11f, 0.022f, 0.11f), metal);
        Part(boot, PrimitiveType.Cylinder, "ThrusterFront", new Vector3(0f, -0.012f, 0.08f), new Vector3(0.07f, 0.015f, 0.07f), metal);
        Part(boot, PrimitiveType.Cylinder, "NozzleGlow", new Vector3(0f, -0.042f, -0.05f), new Vector3(0.08f, 0.004f, 0.08f), hot);
        Part(boot, PrimitiveType.Cylinder, "NozzleGlowFront", new Vector3(0f, -0.028f, 0.08f), new Vector3(0.05f, 0.003f, 0.05f), hot);

        BuildFire(boot, new Vector3(0f, -0.046f, -0.05f), 1f);
        BuildFire(boot, new Vector3(0f, -0.031f, 0.08f), 0.6f);
    }

    static void Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        // Remove the primitive's collider right away so it can't bump the CharacterController.
        var col = go.GetComponent<Collider>();
        if (col != null) DestroyImmediate(col);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
    }

    static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => matCache.Clear();

    static Material LitMaterial(Color c, float metallic, float smooth, Color emission)
    {
        string key = $"{c}{metallic}{smooth}{emission}";
        if (matCache.TryGetValue(key, out var cached) && cached != null) return cached;
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh) { name = "HoverBoots (runtime)" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (emission.maxColorComponent > 0f && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        matCache[key] = m;
        return m;
    }

    // Three layers: a bright white-yellow core, the orange-red flame around it, and a few sparks.
    void BuildFire(Transform boot, Vector3 nozzle, float power)
    {
        var holder = new GameObject("Thruster").transform;
        holder.SetParent(boot, false);
        holder.localPosition = nozzle;
        holder.localRotation = Quaternion.Euler(90f, 0f, 0f);   // shapes emit along +Z -> straight down

        // core
        var core = VfxUtil.NewSystem("FireCore", holder, true, true);
        var m = core.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(1.6f * power, 2.3f * power);
        m.startSize = new ParticleSystem.MinMaxCurve(0.045f * power, 0.07f * power);
        m.startColor = flameHot;
        var e = core.emission; e.rateOverTime = 70f * power;
        var s = core.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 5f; s.radius = 0.018f * power;
        var c = core.colorOverLifetime; c.enabled = true; c.color = VfxUtil.Fade(flameHot, flameMid, 1f);
        var z = core.sizeOverLifetime; z.enabled = true;
        z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.3f)));
        core.Play();
        flames.Add(core);

        // flame
        var fire = VfxUtil.NewSystem("Flame", holder, true, true);
        m = fire.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.28f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(1.0f * power, 1.6f * power);
        m.startSize = new ParticleSystem.MinMaxCurve(0.07f * power, 0.12f * power);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = Color.white;
        e = fire.emission; e.rateOverTime = 80f * power;
        s = fire.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 12f; s.radius = 0.03f * power;
        c = fire.colorOverLifetime; c.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(flameHot, 0f), new GradientColorKey(flameMid, 0.35f), new GradientColorKey(flameEnd, 1f) },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
        c.color = g;
        z = fire.sizeOverLifetime; z.enabled = true;
        z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(0.3f, 1.1f), new Keyframe(1f, 0.4f)));
        var rot = fire.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
        var n = fire.noise; n.enabled = true; n.strength = 0.25f; n.frequency = 3f; n.scrollSpeed = 2f;
        fire.Play();
        flames.Add(fire);

        // sparks
        if (power < 1f) return;
        var sparks = VfxUtil.NewSystem("Sparks", holder, true, true);
        m = sparks.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.018f);
        m.startColor = new Color(1f, 0.75f, 0.3f);
        m.gravityModifier = 0.6f;
        e = sparks.emission; e.rateOverTime = 10f;
        s = sparks.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 35f; s.radius = 0.02f;
        c = sparks.colorOverLifetime; c.enabled = true; c.color = VfxUtil.Fade(new Color(1f, 0.8f, 0.35f), flameEnd, 1f);
        var r = sparks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.04f; r.lengthScale = 1.5f;
        sparks.Play();
        flames.Add(sparks);
    }

    void BuildLight()
    {
        var go = new GameObject("ThrusterLight");
        go.transform.SetParent(Visual, false);
        go.transform.localPosition = new Vector3(0f, -0.08f, footForward);
        glow = go.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.5f, 0.12f);
        glow.range = 1.3f;
        glow.intensity = 1.5f;
        glow.shadows = LightShadows.None;
    }

    void LateUpdate()
    {
        if (Visual == null) return;
        float t = Time.time;

        // lean forward into the direction of travel
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        Vector3 vel = (transform.position - lastPos) / dt;
        lastPos = transform.position;
        float forwardSpeed = Vector3.Dot(vel, transform.forward);
        lean = Mathf.Lerp(lean, Mathf.Clamp(forwardSpeed / 1.5f, -1f, 1f) * leanAngle, 1f - Mathf.Exp(-5f * dt));

        float bob = Mathf.Sin((t + seed) * bobSpeed * Mathf.PI) * bobAmount;
        Visual.localPosition = Vector3.up * (hoverHeight + bob);
        Visual.localRotation = Quaternion.Euler(lean, 0f, Mathf.Sin((t + seed) * 1.3f) * 1.5f);

        if (glow != null)
            glow.intensity = 1.3f + 0.35f * Mathf.PerlinNoise(t * 14f, seed) + 0.15f * Mathf.Sin(t * 37f);
    }

    void OnDisable() { foreach (var f in flames) if (f != null) f.Stop(); }
    void OnEnable() { foreach (var f in flames) if (f != null) f.Play(); }
}
