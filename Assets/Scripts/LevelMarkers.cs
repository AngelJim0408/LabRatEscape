using UnityEngine;

// Marker components added by LabLevelGenerator.

/// <summary>
/// Cheese. The rat eats it with Q (see RatInvisibility).
/// Yellow cheese = invisibility. Orange cheese = short speed boost (see RatSpeedBoost).
/// Some cheeses are secretly rotten: they look like a normal yellow/orange cheese but slow the rat down (see RatRottenSlow).
/// If the thing a cheese is sitting on gets moved (carried, pushed, knocked), the cheese drops to whatever is below.
/// </summary>
public class LevelPickup : MonoBehaviour
{
    public enum Kind { Invisibility, Speed, Rotten }

    public Kind kind = Kind.Invisibility;
    [Tooltip("What a rotten cheese looks like (and what the [Q] prompt calls it).")]
    public Kind looksLike = Kind.Invisibility;
    public float invisibleSeconds = 30f;
    public float speedSeconds = 2f;
    public float speedMultiplier = 1.8f;
    public float slowSeconds = 6f;
    public float slowMultiplier = 0.5f;

    /// <summary>The kind the player sees - rotten cheese hides as a normal one.</summary>
    public Kind DisplayKind => kind == Kind.Rotten ? looksLike : kind;

    [Header("Falling")]
    [Tooltip("Drop to the ground when the object this cheese is sitting on moves.")]
    public bool dropWhenSupportMoves = true;
    public float moveTolerance = 0.02f;      // metres the support may shift before the cheese falls
    public float rotateTolerance = 4f;       // degrees

    const float Gravity = 9.81f;
    Transform support;
    Vector3 supportPos;
    Quaternion supportRot;
    bool falling, hasSupport;
    float fallSpeed, settleTimer = 1f;       // wait for physics props to settle after the level is built

    /// <summary>Recolours every renderer on this pickup (same model, different colour).</summary>
    public void Tint(Color c)
    {
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            // Per-object copies, so the yellow cheese keeps its colour (also safe when generating in edit mode).
            var src = r.sharedMaterials;
            var mats = new Material[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                if (src[i] == null) continue;
                var m = new Material(src[i]) { name = src[i].name + " (Tinted)" };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
    }

    //  falling
    void Update()
    {
        if (!dropWhenSupportMoves) return;
        float dt = Time.deltaTime;
        if (falling) { Fall(dt); return; }
        if (settleTimer > 0f)
        {
            settleTimer -= dt;
            if (settleTimer <= 0f) FindSupport();
            return;
        }
        if (hasSupport && SupportMoved()) { falling = true; fallSpeed = 0f; support = null; hasSupport = false; }
    }

    bool SupportMoved()
    {
        if (support == null || !support.gameObject.activeInHierarchy) return true;   // destroyed / hidden
        return (support.position - supportPos).sqrMagnitude > moveTolerance * moveTolerance ||
               Quaternion.Angle(support.rotation, supportRot) > rotateTolerance;
    }

    void FindSupport()
    {
        support = null;
        hasSupport = false;
        Physics.SyncTransforms();
        float bottom = Bottom(out Vector3 centre);
        if (CastDown(new Vector3(centre.x, bottom + 0.05f, centre.z), 0.4f, out RaycastHit hit))
        {
            support = hit.rigidbody != null ? hit.rigidbody.transform : hit.collider.transform;
            supportPos = support.position;
            supportRot = support.rotation;
            hasSupport = true;
        }
        // Nothing found right below (e.g. the cheese sits inside a furniture collider): leave it where it is.
    }

    void Fall(float dt)
    {
        fallSpeed = Mathf.Min(fallSpeed + Gravity * dt, 12f);
        float step = fallSpeed * dt;
        float bottom = Bottom(out Vector3 centre);
        if (CastDown(new Vector3(centre.x, bottom + 0.03f, centre.z), step + 0.03f, out RaycastHit hit))
        {
            transform.position += Vector3.up * (hit.point.y - bottom);   // land on it
            falling = false;
            fallSpeed = 0f;
            settleTimer = 0.15f;                                         // then watch the new support
            return;
        }
        transform.position += Vector3.down * step;
        if (transform.position.y < -20f) { falling = false; enabled = false; }   // fell out of the world
    }

    // Nearest solid thing below p, ignoring triggers, the rat, scientists and this cheese.
    bool CastDown(Vector3 p, float dist, out RaycastHit best)
    {
        best = default;
        bool found = false;
        var hits = Physics.RaycastAll(p, Vector3.down, dist, ~0, QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
        {
            var c = h.collider;
            if (c.transform.IsChildOf(transform)) continue;
            if (c is CharacterController || c.CompareTag("Player") || c.GetComponentInParent<CharacterController>() != null) continue;
            if (!found || h.distance < best.distance) { best = h; found = true; }
        }
        return found;
    }

    float Bottom(out Vector3 centre)
    {
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { centre = transform.position; return transform.position.y; }
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        centre = b.center;
        return b.min.y;
    }
}

public class LevelHazard : MonoBehaviour { }   // scientist
public class LevelGoal : MonoBehaviour { }     // win vent
