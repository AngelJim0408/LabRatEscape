using UnityEngine;

/// <summary>
/// Air blowing out of a vent: soft, pale puffs streaming out of the grille plus a few fast dust specks.
/// Added automatically by Vent.cs. The air comes out of the vent's thinnest side
/// (the grille face, local +Z, for the AirVent model; straight up for a flat floor vent).
/// </summary>
public class VentAirParticles : MonoBehaviour
{
    public Color airColor = new Color(0.82f, 0.92f, 1f);
    [Min(0f)] public float strength = 1f;          // scales speed and amount
    [Min(0f)] public float puffsPerSecond = 35f;
    public float airSpeed = 1.1f;

    void Start() { Build(); }

    void Build()
    {
        if (!LocalBounds(out Bounds lb)) lb = new Bounds(Vector3.zero, new Vector3(0.8f, 0.45f, 0.07f));

        // Thinnest local axis = the direction the air leaves the vent.
        Vector3 s = lb.size;
        Vector3 axis, across1, across2;
        float faceW, faceH;
        if (s.z <= s.x && s.z <= s.y) { axis = Vector3.forward; across1 = Vector3.right; across2 = Vector3.up; faceW = s.x; faceH = s.y; }
        else if (s.y <= s.x) { axis = Vector3.up; across1 = Vector3.right; across2 = Vector3.forward; faceW = s.x; faceH = s.z; }
        else { axis = Vector3.right; across1 = Vector3.forward; across2 = Vector3.up; faceW = s.z; faceH = s.y; }

        Vector3 lossy = transform.lossyScale;
        Vector3 worldScale = new Vector3(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));
        float W = faceW * Vector3.Scale(across1, worldScale).magnitude;
        float H = faceH * Vector3.Scale(across2, worldScale).magnitude;
        // Very large debug plates (e.g. the 5x5 test vent) shouldn't spew a wall of fog.
        W = Mathf.Min(W, 1.2f); H = Mathf.Min(H, 1.2f);

        var holder = new GameObject("VentAir").transform;
        holder.SetParent(transform, false);
        holder.position = transform.TransformPoint(lb.center + axis * (Vector3.Dot(lb.extents, axis) + 0.005f));
        holder.rotation = Quaternion.LookRotation(transform.TransformDirection(axis), transform.TransformDirection(across2));

        BuildPuffs(holder, W, H);
        BuildSpecks(holder, W, H);
    }

    void BuildPuffs(Transform parent, float w, float h)
    {
        var ps = VfxUtil.NewSystem("AirPuffs", parent, false, true);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(airSpeed * 0.7f * strength, airSpeed * 1.3f * strength);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = airColor;
        main.gravityModifier = 0.015f;            // cool air sinks a little

        var em = ps.emission;
        em.rateOverTime = puffsPerSecond * strength;

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;   // emits along +Z (out of the grille)
        sh.scale = new Vector3(w * 0.85f, h * 0.8f, 0.01f);
        sh.randomDirectionAmount = 0.08f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = VfxUtil.Fade(airColor, Color.white, 0f, 0.28f);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 3.2f)));

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

        var drag = ps.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.limit = 0.15f;
        drag.dampen = 0.06f;                      // slows down as it spreads out

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.18f;
        noise.frequency = 0.8f;
        noise.scrollSpeed = 0.4f;

        ps.Play();
    }

    void BuildSpecks(Transform parent, float w, float h)
    {
        var ps = VfxUtil.NewSystem("AirSpecks", parent, false, true);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(airSpeed * 1.6f * strength, airSpeed * 2.4f * strength);
        main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.016f);
        main.startColor = Color.white;

        var em = ps.emission;
        em.rateOverTime = 14f * strength;

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(w * 0.85f, h * 0.8f, 0.01f);
        sh.randomDirectionAmount = 0.12f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = VfxUtil.Fade(Color.white, airColor, 0f, 0.6f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.3f;
        noise.frequency = 1.5f;

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;   // short streaks read as fast-moving air
        r.velocityScale = 0.05f;
        r.lengthScale = 2f;

        ps.Play();
    }

    // Mesh bounds of the vent in its own local space.
    bool LocalBounds(out Bounds b)
    {
        b = default;
        bool any = false;
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = transform.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        return any;
    }
}
