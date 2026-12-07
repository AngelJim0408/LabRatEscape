using UnityEngine;

/// <summary>
/// Small helpers for building particle effects from code (the level is generated at runtime,
/// so the vent air, boot flames etc. are created on the fly instead of living in prefabs).
/// Materials come from Resources/VFX so the URP particle shader is always included in builds.
/// </summary>
public static class VfxUtil
{
    static Texture2D softDot;
    static Material alphaBase, additiveBase;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { softDot = null; alphaBase = null; additiveBase = null; }

    /// <summary>Round, soft-edged white dot used as the particle texture.</summary>
    public static Texture2D SoftDot
    {
        get
        {
            if (softDot != null) return softDot;
            const int n = 64;
            softDot = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "VFX_SoftDot" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a = a * a * (3f - 2f * a);                      // smoothstep falloff
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            softDot.SetPixels32(px);
            softDot.Apply();
            return softDot;
        }
    }

    /// <summary>A transparent particle material. additive = glowing (fire), otherwise alpha-blended (air, smoke).</summary>
    public static Material ParticleMaterial(bool additive)
    {
        ref Material baseMat = ref additive ? ref additiveBase : ref alphaBase;
        if (baseMat == null)
        {
            baseMat = Resources.Load<Material>(additive ? "VFX/VFX_ParticleAdditive" : "VFX/VFX_ParticleAlpha");
            if (baseMat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                baseMat = new Material(sh);
            }
        }
        var m = new Material(baseMat) { name = additive ? "VFX_Additive (runtime)" : "VFX_Alpha (runtime)" };
        // Make sure the blend setup is right even if the asset was edited.
        SetF(m, "_Surface", 1f);
        SetF(m, "_Blend", additive ? 2f : 0f);
        SetF(m, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        SetF(m, "_DstBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        SetF(m, "_SrcBlendAlpha", 1f);
        SetF(m, "_DstBlendAlpha", additive ? 1f : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        SetF(m, "_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", SoftDot);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", SoftDot);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        return m;
    }

    static void SetF(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }

    /// <summary>Creates a stopped, empty particle system as a child of parent, ready to configure.</summary>
    public static ParticleSystem NewSystem(string name, Transform parent, bool additive, bool worldSpace)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = true;
        main.loop = true;
        main.simulationSpace = worldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Local;   // sizes are in metres, whatever the parent scale
        main.gravityModifier = 0f;
        main.maxParticles = 300;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = ParticleMaterial(additive);
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingFudge = additive ? -1f : 0f;
        return ps;
    }

    public static Gradient Fade(Color a, Color b, float startAlpha, float peakAlpha = -1f)
    {
        var g = new Gradient();
        if (peakAlpha < 0f)
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                      new[] { new GradientAlphaKey(startAlpha, 0f), new GradientAlphaKey(0f, 1f) });
        else
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peakAlpha, 0.2f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    /// <summary>Renderer bounds of everything under t (world space).</summary>
    public static bool TryGetBounds(Transform t, out Bounds b)
    {
        b = default;
        bool any = false;
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any;
    }
}
