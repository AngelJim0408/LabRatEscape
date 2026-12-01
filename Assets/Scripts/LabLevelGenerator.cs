using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural lab-room generator for a rat-escape platformer.
///
/// Builds: floor tiles + walls, RatCage (start) + Door (goal), then randomly scatters
/// furniture, loose props, wall pieces, scientists (patrolling hazards), cheese pickups and
/// tabletop clutter. Anything taller than the rat can jump gets a randomly built
/// "staircase" of crates / books / stool / cart so every surface is reachable.
///
/// SETUP: empty GameObject at world origin (position 0, no rotation/scale) -> add this script
/// -> drag your FBX/prefabs into the slots -> Play. R = new level. Right-click header > Generate
/// builds in the editor. Model fronts are assumed to face +Z (Unity default for Blender exports).
/// </summary>
public class LabLevelGenerator : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public GameObject prefab;
        [Min(0f)] public float weight = 1f;
        [Tooltip("Height of the walkable top surface in metres. 0 = use the model's bounding box " +
                 "(set ~0.9 for CounterSink so cheese doesn't float at faucet height).")]
        public float surfaceTop = 0f;
    }

    class Surface { public Bounds b; public float top; }

    // ---------------------------------------------------------------- assets
    [Header("Structure")]
    public GameObject floorTile;        // FloorTile_2m
    public GameObject wallPanel;        // WallPanel_2m
    public GameObject door;             // Door  (goal)
    public GameObject ratCage;          // RatCage (start)
    [Tooltip("AirVent model used as the WIN vents. Empty = first prefab in Wall Decor.")]
    public GameObject goalVent;
    public Vector2Int goalVentRange = new Vector2Int(1, 2);   // total vents in the level (decor vents are not spawned)
    [Header("Movable items")]
    public bool carryFloorProps = true;   // rat can pick these up (Interact key) and move them
    public bool carryStepProps = true;
    public float carryHeight = 0.5f;      // how far above the rat a carried item floats
    [Tooltip("Prefabs whose name contains this text are pushed (not carried) by the rat.")]
    public string pushableNameContains = "RollingCart";
    public float ventMinHeight = 1.0f;    // goal vents never spawn lower than this (bottom edge, metres)
    public GameObject ratPrefab;        // James's Rat.prefab (optional - spawned in front of the cage)
    public GameObject ratVisual;        // optional: Rat.fbx, parented under the player; hides the placeholder sphere
    public bool fitRatController = true;
    public float ratRadius = 0.15f, ratHeight = 0.4f, ratStepOffset = 0.35f;

    [Header("Big furniture (random floor placement)")]
    public List<Entry> furniture = new List<Entry>();   // CounterSegment, CounterSink, Desk, LabTable, RollingCart, Stool
    [Header("Loose floor props")]
    public List<Entry> floorProps = new List<Entry>();  // CardboardBox, WoodenCrate, BookStack, TrashCan, FireExtinguisher
    [Header("Wall-hugging pieces")]
    public List<Entry> wallPieces = new List<Entry>();  // Shelf, StorageCabinet
    [Header("Climb helpers (used to build stairs up to tall pieces)")]
    public List<Entry> stepProps = new List<Entry>();   // WoodenCrate, BookStack, CardboardBox, Stool, RollingCart
    [Header("Tabletop clutter")]
    public List<Entry> clutter = new List<Entry>();     // Microscope, Monitor, Clipboard, TestTubeRack, Beaker, Flask
    [Header("Pickups")]
    public List<Entry> pickups = new List<Entry>();     // CheeseWedge
    [Header("Hazards")]
    public List<Entry> hazards = new List<Entry>();     // Scientist
    [Header("Wall decor (no collider)")]
    public List<Entry> wallDecor = new List<Entry>();   // AirVent

    // ---------------------------------------------------------------- settings
    [Header("Room")]
    [Min(1)] public int tilesX = 4;
    [Min(2)] public int tilesZ = 6;
    public float tileSize = 2f;                // matches FloorTile_2m / WallPanel_2m

    [Header("Counts")]
    public Vector2Int furnitureCount = new Vector2Int(6, 9);
    public Vector2Int floorPropCount = new Vector2Int(4, 8);
    public Vector2Int wallPieceCount = new Vector2Int(2, 4);
    public Vector2Int hazardCount = new Vector2Int(1, 1);
    public Vector2Int wallDecorCount = new Vector2Int(2, 4);
    public Vector2Int floorPickupCount = new Vector2Int(3, 6);
    public Vector2Int clutterPerSurface = new Vector2Int(0, 3);
    [Range(0f, 1f)] public float surfacePickupChance = 0.7f;

    [Header("Rat movement (tune to your controller)")]
    [Tooltip("Max height the rat can hop up. Staircases are built in steps no bigger than this.")]
    public float maxStepHeight = 0.35f;
    [Tooltip("Surfaces taller than this are not climbable / get no cheese or clutter.")]
    public float maxSurfaceTop = 1.5f;
    [Tooltip("Free gap kept between furniture so the rat (about 0.1 m wide) can squeeze through.")]
    public float clearance = 0.3f;
    public float stepGap = 0.03f;

    [Header("Scientist AI")]
    public Vector2Int patrolPoints = new Vector2Int(3, 5);
    public float scientistRadius = 0.4f;       // body clearance used for path planning + CharacterController
    public float walkSpeed = 0.9f;
    public float chaseSpeed = 1.5f;
    public float viewDistance = 3f;
    public float viewAngle = 70f;
    public float grabDistance = 0.6f;

    [Header("Misc")]
    public bool addColliders = true;           // adds BoxColliders (FBX imports have none)
    public bool generateOnStart = true;
    public bool useRandomSeed = true;
    public int seed = 12345;
    [SerializeField] int lastSeedUsed;

    // ---------------------------------------------------------------- state
    Transform root;
    System.Random rng;
    float W, L;
    readonly List<Rect> footprints = new List<Rect>();
    readonly List<Surface> surfaces = new List<Surface>();
    static readonly float[] WallYawInward = { 0f, 180f, 90f, 270f }; // S, N, W, E : local +Z points into room
    static readonly float[] WallYawAlong = { 0f, 0f, 90f, 90f };

    void Start() { if (generateOnStart) Generate(); }

    void Update()
    {
        bool pressed;
#if ENABLE_INPUT_SYSTEM
        pressed = UnityEngine.InputSystem.Keyboard.current != null &&
                  UnityEngine.InputSystem.Keyboard.current.rKey.wasPressedThisFrame;
#else
        pressed = Input.GetKeyDown(KeyCode.R);
#endif
        if (pressed) Generate();
    }

    // ================================================================ generate
    [ContextMenu("Generate")]
    public void Generate()
    {
        Clear();
        lastSeedUsed = useRandomSeed ? System.Environment.TickCount : seed;
        rng = new System.Random(lastSeedUsed);
        root = new GameObject("GeneratedLab").transform;
        root.SetParent(transform, false);
        footprints.Clear();
        surfaces.Clear();
        W = tilesX * tileSize;
        L = tilesZ * tileSize;

        BuildFloor();
        BuildWalls();
        BuildStartAndGoal();

        // Big pieces first so stairs/clutter can build on them.
        PlaceMany(furniture, furnitureCount, true);
        PlaceMany(wallPieces, wallPieceCount, false);
        PlaceMany(floorProps, floorPropCount, true, carryFloorProps);
        BuildGoalVents();

        BuildStairsAndAdorn();
        PlaceHazards();
        PlaceFloorPickups();
        PlaceWallDecor();

        Debug.Log($"LabLevelGenerator: seed {lastSeedUsed}");
    }

    [ContextMenu("Clear")]
    public void Clear()
    {
        var old = transform.Find("GeneratedLab");
        if (old != null) Kill(old.gameObject);
        root = null;
    }

    // ================================================================ structure
    void BuildFloor()
    {
        if (floorTile == null) return;
        for (int i = 0; i < tilesX; i++)
            for (int j = 0; j < tilesZ; j++)
            {
                var go = Spawn(floorTile, (i + 0.5f) * tileSize, (j + 0.5f) * tileSize, 0f, 0f, out Bounds b);
                Shift(go, ref b, Vector3.down * b.size.y);   // top surface at y = 0
                AddBox(go, b, false);
            }
    }

    void BuildWalls()
    {
        if (wallPanel == null) return;
        for (int wall = 0; wall < 4; wall++)
        {
            int n = wall < 2 ? tilesX : tilesZ;
            for (int i = 0; i < n; i++)
            {
                float a = (i + 0.5f) * tileSize;
                float x = wall < 2 ? a : (wall == 2 ? 0f : W);
                float z = wall < 2 ? (wall == 0 ? 0f : L) : a;
                var go = Spawn(wallPanel, x, z, 0f, WallYawAlong[wall], out Bounds b);
                SnapToWall(go, ref b, wall, false);        // panel sits just outside the room
                AddBox(go, b, false);
            }
        }
    }

    void BuildStartAndGoal()
    {
        // Start: rat cage against the south wall, rat spawns in front of it.
        float sx = R(1.2f, W - 1.2f);
        if (ratCage != null)
        {
            var cage = Spawn(ratCage, sx, 1f, 0f, WallYawInward[0], out Bounds cb);
            SnapToWall(cage, ref cb, 0, true);
            AddBox(cage, cb, false);
            Register(cb);
            footprints.Add(new Rect(cb.min.x - 0.5f, cb.max.z, cb.size.x + 1f, 1.2f)); // keep exit clear
            if (ratPrefab != null)
            {
                var rat = Spawn(ratPrefab, cb.center.x, cb.max.z + 0.4f, 0f, 0f, out _);
                rat.name = "Rat (player spawn)";
                rat.tag = "Player";   // scientists look for this tag
                FitRat(rat);
            }
        }
        else footprints.Add(new Rect(sx - 1f, 0f, 2f, 2f));

        // Goal: door on the north wall.
        if (door != null)
        {
            var d = Spawn(door, W * 0.5f, L - 0.5f, 0f, WallYawInward[1], out Bounds db);
            SnapToWall(d, ref db, 1, true);
            AddBox(d, db, false);
            Register(db);
            footprints.Add(new Rect(db.min.x - 0.3f, db.min.z - 1.2f, db.size.x + 0.6f, 1.2f));
            var trig = d.AddComponent<BoxCollider>();      // walk-up trigger in front of the door
            trig.isTrigger = true;
            trig.center = d.transform.InverseTransformPoint(new Vector3(db.center.x, db.center.y, db.min.z - 0.3f));
            Vector3 ts = d.transform.InverseTransformVector(new Vector3(db.size.x, db.size.y, 0.8f));
            trig.size = new Vector3(Mathf.Abs(ts.x), Mathf.Abs(ts.y), Mathf.Abs(ts.z));
        }
    }

    // ================================================================ random placement
    void PlaceMany(List<Entry> list, Vector2Int range, bool floor, bool carry = false)
    {
        int count = rng.Next(range.x, range.y + 1);
        for (int i = 0; i < count; i++)
        {
            Entry e = Pick(list);
            if (e == null) return;
            GameObject go = floor ? PlaceOnFloor(e.prefab, clearance, 40, out Bounds b)
                                  : PlaceAtWall(e.prefab, clearance, 40, out b);
            if (go == null) continue;
            AddBox(go, b, false);
            if (IsPushable(e.prefab)) { MakePushable(go); continue; }   // moves around, so no stairs/clutter on it
            if (carry) MakeCarryable(go, b);
            float top = e.surfaceTop > 0f ? e.surfaceTop : b.max.y;
            if (top <= maxSurfaceTop) surfaces.Add(new Surface { b = b, top = top });
        }
    }

    GameObject PlaceOnFloor(GameObject prefab, float margin, int tries, out Bounds b)
    {
        b = default;
        if (prefab == null) return null;
        var go = Instantiate(prefab, Vector3.zero, Quaternion.Euler(0f, 90f * rng.Next(4), 0f), root);
        b = GetBounds(go);
        Vector3 e = b.extents;
        const float wallClear = 0.05f;
        for (int t = 0; t < tries; t++)
        {
            float minX = e.x + wallClear, maxX = W - e.x - wallClear;
            float minZ = e.z + wallClear, maxZ = L - e.z - wallClear;
            if (minX > maxX || minZ > maxZ) break;
            float x = R(minX, maxX), z = R(minZ, maxZ);
            if (!IsFree(RectAt(x, z, e, margin))) continue;
            Shift(go, ref b, new Vector3(x - b.center.x, -b.min.y, z - b.center.z));
            Register(b);
            return go;
        }
        Kill(go);
        return null;
    }

    GameObject PlaceAtWall(GameObject prefab, float margin, int tries, out Bounds b)
    {
        b = default;
        if (prefab == null) return null;
        for (int t = 0; t < tries; t++)
        {
            int wall = rng.Next(4);
            var go = Instantiate(prefab, Vector3.zero, Quaternion.Euler(0f, WallYawInward[wall], 0f), root);
            b = GetBounds(go);
            Vector3 e = b.extents;
            float x, z;
            if (wall < 2) { x = R(e.x + 0.05f, W - e.x - 0.05f); z = e.z; }
            else { z = R(e.z + 0.05f, L - e.z - 0.05f); x = e.x; }
            Shift(go, ref b, new Vector3(x - b.center.x, -b.min.y, z - b.center.z));
            SnapToWall(go, ref b, wall, true);
            Rect r = new Rect(b.min.x - margin, b.min.z - margin, b.size.x + 2f * margin, b.size.z + 2f * margin);
            if (IsFree(r)) { Register(b); return go; }
            Kill(go);
        }
        return null;
    }

    // ================================================================ climbability
    void BuildStairsAndAdorn()
    {
        foreach (var s in surfaces)
        {
            bool reachable = BuildStairs(s);
            if (!reachable) continue;          // no way up -> no cheese/clutter there
            var used = new List<Rect>();
            int n = rng.Next(clutterPerSurface.x, clutterPerSurface.y + 1);
            for (int i = 0; i < n; i++) PlaceOnSurface(Pick(clutter), s, used, 0f);
            if (rng.NextDouble() < surfacePickupChance) PlaceOnSurface(Pick(pickups), s, used, 0.05f, true);
        }
    }

    bool BuildStairs(Surface s)
    {
        float h = s.top;
        Bounds cur = s.b;
        for (int guard = 0; guard < 6 && h > maxStepHeight + 0.001f; guard++)
        {
            bool placed = false;
            foreach (var e in Shuffled(stepProps))
            {
                if (e.prefab == null) continue;
                var go = Instantiate(e.prefab, Vector3.zero, Quaternion.Euler(0f, 90f * rng.Next(4), 0f), root);
                Bounds hb = GetBounds(go);
                float top = e.surfaceTop > 0f ? e.surfaceTop : hb.size.y;
                if (top > h - 0.05f || top < h - maxStepHeight) { Kill(go); continue; }

                int start = rng.Next(4);
                for (int k = 0; k < 4 && !placed; k++)
                {
                    float along = R(-0.3f, 0.3f);
                    float cx, cz;
                    switch ((start + k) % 4)
                    {
                        case 0: cx = cur.center.x + along * cur.extents.x; cz = cur.max.z + hb.extents.z + stepGap; break;
                        case 1: cx = cur.center.x + along * cur.extents.x; cz = cur.min.z - hb.extents.z - stepGap; break;
                        case 2: cx = cur.max.x + hb.extents.x + stepGap; cz = cur.center.z + along * cur.extents.z; break;
                        default: cx = cur.min.x - hb.extents.x - stepGap; cz = cur.center.z + along * cur.extents.z; break;
                    }
                    Rect r = RectAt(cx, cz, hb.extents, 0f);
                    if (!InsideRoom(r) || !IsFree(r)) continue;
                    Shift(go, ref hb, new Vector3(cx - hb.center.x, -hb.min.y, cz - hb.center.z));
                    Register(hb);
                    AddBox(go, hb, false);
                    if (carryStepProps) MakeCarryable(go, hb);
                    cur = hb; h = top; placed = true;
                }
                if (placed) break;
                Kill(go);
            }
            if (!placed) return false;
        }
        return h <= maxStepHeight + 0.001f;
    }

    // ================================================================ surface / floor items
    void PlaceOnSurface(Entry e, Surface s, List<Rect> used, float lift, bool isPickup = false)
    {
        if (e == null || e.prefab == null) return;
        var go = Instantiate(e.prefab, Vector3.zero, Quaternion.Euler(0f, R(0f, 360f), 0f), root);
        Bounds b = GetBounds(go);
        const float edge = 0.08f;
        float rx = s.b.extents.x - b.extents.x - edge, rz = s.b.extents.z - b.extents.z - edge;
        if (rx < 0f || rz < 0f) { Kill(go); return; }
        for (int t = 0; t < 12; t++)
        {
            float x = s.b.center.x + R(-rx, rx), z = s.b.center.z + R(-rz, rz);
            Rect r = RectAt(x, z, b.extents, 0.03f);
            bool ok = true;
            foreach (var u in used) if (u.Overlaps(r)) { ok = false; break; }
            if (!ok) continue;
            Shift(go, ref b, new Vector3(x - b.center.x, s.top + lift - b.min.y, z - b.center.z));
            used.Add(r);
            if (isPickup) MakePickup(go, b); else AddBox(go, b, false);
            return;
        }
        Kill(go);
    }

    void PlaceFloorPickups()
    {
        int n = rng.Next(floorPickupCount.x, floorPickupCount.y + 1);
        for (int i = 0; i < n; i++)
        {
            Entry e = Pick(pickups);
            if (e == null) return;
            var go = PlaceOnFloor(e.prefab, 0.1f, 40, out Bounds b);
            if (go != null) MakePickup(go, b);
        }
    }

    void PlaceHazards()
    {
        int n = Mathf.Min(1, rng.Next(hazardCount.x, hazardCount.y + 1));   // only one scientist allowed
        for (int i = 0; i < n; i++)
        {
            Entry e = Pick(hazards);
            if (e == null) return;
            List<Vector3> pts = FindPatrolPath(rng.Next(patrolPoints.x, patrolPoints.y + 1), out bool loop);
            if (pts == null) { Debug.LogWarning("LabLevelGenerator: no clear patrol path found for a scientist (room too crowded?)"); continue; }

            var go = Instantiate(e.prefab, Vector3.zero, Quaternion.identity, root);
            Bounds b = GetBounds(go);
            Shift(go, ref b, new Vector3(pts[0].x - b.center.x, 0.02f - b.min.y, pts[0].z - b.center.z));

            // Body capsule: model bounds include outstretched arms, so use a fixed radius.
            var cc = go.AddComponent<CharacterController>();
            cc.height = b.size.y;
            cc.radius = scientistRadius;
            cc.center = new Vector3(0f, b.size.y * 0.5f, 0f);
            cc.stepOffset = 0.05f;

            go.AddComponent<LevelHazard>();
            var ai = go.AddComponent<ScientistAI>();
            // "Dumb" scientist: values are capped here so old Inspector values can't make it smarter.
            ai.walkSpeed = Mathf.Min(walkSpeed, 0.9f);
            ai.chaseSpeed = Mathf.Min(chaseSpeed, 1.5f);
            ai.viewDistance = Mathf.Min(viewDistance, 3f);
            ai.viewAngle = Mathf.Min(viewAngle, 70f);
            ai.grabDistance = Mathf.Min(grabDistance, 0.6f);
            ai.eyeHeight = b.size.y * 0.88f;
            ai.SetPath(pts.ToArray(), loop);
            // face the first leg of the path
            if (pts.Count > 1)
            {
                Vector3 d = pts[1] - pts[0]; d.y = 0f;
                go.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
        }
    }

    // Random waypoints on open floor where every leg (and the loop-closing leg, if possible) avoids all furniture.
    List<Vector3> FindPatrolPath(int count, out bool loop)
    {
        loop = false;
        float r = scientistRadius + 0.1f;
        for (int attempt = 0; attempt < 80; attempt++)
        {
            var pts = new List<Vector3>();
            for (int k = 0; k < 30 && pts.Count < count; k++)
            {
                float x = R(r + 0.1f, W - r - 0.1f), z = R(r + 0.1f, L - r - 0.1f);
                if (!PointFree(x, z, r)) continue;
                if (pts.Count > 0)
                {
                    Vector3 p = pts[pts.Count - 1];
                    if (Vector3.Distance(p, new Vector3(x, 0f, z)) < 1.5f) continue;   // spread points out
                    if (!SegmentFree(p.x, p.z, x, z, r)) continue;
                }
                pts.Add(new Vector3(x, 0f, z));
            }
            if (pts.Count < 2) continue;
            loop = SegmentFree(pts[pts.Count - 1].x, pts[pts.Count - 1].z, pts[0].x, pts[0].z, r);
            return pts;
        }
        return null;
    }

    bool PointFree(float x, float z, float r)
        => InsideRoom(new Rect(x - r, z - r, 2f * r, 2f * r)) && IsFree(new Rect(x - r, z - r, 2f * r, 2f * r));

    bool SegmentFree(float x0, float z0, float x1, float z1, float r)
    {
        float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
        int steps = Mathf.Max(1, Mathf.CeilToInt(len / 0.2f));
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            if (!PointFree(Mathf.Lerp(x0, x1, t), Mathf.Lerp(z0, z1, t), r)) return false;
        }
        return true;
    }

    void PlaceWallDecor()
    {
        int n = rng.Next(wallDecorCount.x, wallDecorCount.y + 1);
        for (int i = 0; i < n; i++)
        {
            Entry e = Pick(wallDecor);
            if (e == null || e.prefab == null) return;
            if (e.prefab == GoalPrefab()) continue;      // vents are only the win vents, so the level has 1-2 in total
            int wall = rng.Next(4);
            var go = Instantiate(e.prefab, Vector3.zero, Quaternion.Euler(0f, WallYawInward[wall], 0f), root);
            Bounds b = GetBounds(go);
            float x, z;
            if (wall < 2) { x = R(b.extents.x + 0.3f, W - b.extents.x - 0.3f); z = b.extents.z; }
            else { z = R(b.extents.z + 0.3f, L - b.extents.z - 0.3f); x = b.extents.x; }
            Shift(go, ref b, new Vector3(x - b.center.x, R(1.2f, 2.2f) - b.min.y, z - b.center.z));
            SnapToWall(go, ref b, wall, true);
        }
    }

    // ================================================================ helpers
    GameObject Spawn(GameObject prefab, float x, float z, float baseY, float yaw, out Bounds b)
    {
        var go = Instantiate(prefab, Vector3.zero, Quaternion.Euler(0f, yaw, 0f), root);
        b = GetBounds(go);
        Shift(go, ref b, new Vector3(x - b.center.x, baseY - b.min.y, z - b.center.z));
        return go;
    }

    static void Shift(GameObject go, ref Bounds b, Vector3 d) { go.transform.position += d; b.center += d; }

    // Moves the object flush against wall 0=S(z=0) 1=N(z=L) 2=W(x=0) 3=E(x=W), inside or outside the room.
    void SnapToWall(GameObject go, ref Bounds b, int wall, bool inside)
    {
        Vector3 d = Vector3.zero;
        switch (wall)
        {
            case 0: d.z = inside ? -b.min.z : -b.max.z; break;
            case 1: d.z = inside ? L - b.max.z : L - b.min.z; break;
            case 2: d.x = inside ? -b.min.x : -b.max.x; break;
            default: d.x = inside ? W - b.max.x : W - b.min.x; break;
        }
        Shift(go, ref b, d);
    }

    void Register(Bounds b) { footprints.Add(new Rect(b.min.x, b.min.z, b.size.x, b.size.z)); }

    static Rect RectAt(float x, float z, Vector3 ext, float margin)
        => new Rect(x - ext.x - margin, z - ext.z - margin, (ext.x + margin) * 2f, (ext.z + margin) * 2f);

    bool IsFree(Rect r)
    {
        foreach (var f in footprints) if (f.Overlaps(r)) return false;
        return true;
    }

    bool InsideRoom(Rect r) => r.xMin >= 0.05f && r.yMin >= 0.05f && r.xMax <= W - 0.05f && r.yMax <= L - 0.05f;

    void MakePickup(GameObject go, Bounds b)
    {
        var bc = go.AddComponent<BoxCollider>();
        bc.isTrigger = true;
        bc.center = go.transform.InverseTransformPoint(b.center);
        Vector3 s = go.transform.InverseTransformVector(b.size * 1.3f);
        bc.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        go.AddComponent<LevelPickup>();
    }

    void AddBox(GameObject go, Bounds b, bool trigger)
    {
        if (!addColliders || go.GetComponentInChildren<Collider>() != null) return;
        var bc = go.AddComponent<BoxCollider>();
        bc.center = go.transform.InverseTransformPoint(b.center);
        Vector3 s = go.transform.InverseTransformVector(b.size);
        bc.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        bc.isTrigger = trigger;
    }

    float R(float a, float b)
    {
        if (a > b) { float t = a; a = b; b = t; }
        return a + (float)rng.NextDouble() * (b - a);
    }

    Entry Pick(List<Entry> list)
    {
        if (list == null) return null;
        float total = 0f;
        foreach (var e in list) if (e != null && e.prefab != null) total += e.weight;
        if (total <= 0f) return null;
        float r = (float)rng.NextDouble() * total;
        foreach (var e in list)
        {
            if (e == null || e.prefab == null) continue;
            r -= e.weight;
            if (r <= 0f) return e;
        }
        return null;
    }

    List<T> Shuffled<T>(List<T> list)
    {
        var copy = new List<T>(list);
        for (int i = copy.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (copy[i], copy[j]) = (copy[j], copy[i]);
        }
        return copy;
    }

    static Bounds GetBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length > 0)
        {
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }
        return new Bounds(go.transform.position, Vector3.one * 0.1f);
    }

    static void Kill(GameObject go)
    {
        if (go == null) return;
        if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
    }

    // Shrinks James's placeholder rat to the FBX rat's size and optionally swaps in the real model.
    void FitRat(GameObject rat)
    {
        if (rat.GetComponent<RatInvisibility>() == null) rat.AddComponent<RatInvisibility>();   // Q to eat cheese
        if (ratVisual != null)
        {
            foreach (var r in rat.GetComponents<MeshRenderer>()) r.enabled = false;
            var v = Instantiate(ratVisual, rat.transform);
            // The FBX was exported with a camera and light; remove them so they don't hijack the view.
            foreach (var c in v.GetComponentsInChildren<Camera>(true)) Destroy(c.gameObject);
            foreach (var l in v.GetComponentsInChildren<Light>(true)) Destroy(l.gameObject);
            foreach (var a in v.GetComponentsInChildren<AudioListener>(true)) Destroy(a);
            v.transform.localPosition = new Vector3(0f, -ratHeight * 0.5f, 0f);
            v.transform.localRotation = Quaternion.identity;
        }
        var cc = rat.GetComponent<CharacterController>();
        if (fitRatController && cc != null)
        {
            cc.enabled = false;
            cc.radius = ratRadius; cc.height = ratHeight;
            cc.center = Vector3.zero; cc.stepOffset = ratStepOffset;
            Vector3 p = rat.transform.position;
            rat.transform.position = new Vector3(p.x, ratHeight * 0.5f + cc.skinWidth + 0.02f, p.z);
            cc.enabled = true;
        }
    }

    // ================================================================ movable items
    void MakeCarryable(GameObject go, Bounds b)
    {
        if (!addColliders) return;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 1f;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        // Bigger trigger so the rat only has to be close to pick it up.
        var tr = go.AddComponent<BoxCollider>();
        tr.isTrigger = true;
        tr.center = go.transform.InverseTransformPoint(b.center);
        Vector3 sz = go.transform.InverseTransformVector(b.size + new Vector3(0.7f, 0.2f, 0.7f));
        tr.size = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
        go.AddComponent<CarryableObject>().carryHeight = carryHeight;
    }

    // ================================================================ goal vents
    // Win vents sit on a wall just above a climbable piece of furniture. Touching one calls Rat.Win().
    void BuildGoalVents()
    {
        GameObject prefab = GoalPrefab();
        if (prefab == null) return;

        int wanted = Mathf.Clamp(rng.Next(goalVentRange.x, goalVentRange.y + 1), 1, 2);
        int made = 0;
        foreach (var sf in Shuffled(surfaces))
        {
            if (made >= wanted) break;
            if (PlaceVentAbove(sf, prefab)) made++;
        }

        // No furniture against a wall? Put one there so the vent is always reachable.
        if (made == 0)
        {
            Entry e = Pick(furniture);
            if (e != null)
            {
                GameObject go = PlaceAtWall(e.prefab, clearance, 60, out Bounds b);
                if (go != null)
                {
                    AddBox(go, b, false);
                    float top = e.surfaceTop > 0f ? e.surfaceTop : b.max.y;
                    var sf = new Surface { b = b, top = Mathf.Min(top, maxSurfaceTop) };
                    surfaces.Add(sf);
                    if (PlaceVentAbove(sf, prefab)) made++;
                }
            }
            if (made == 0) Debug.LogWarning("LabLevelGenerator: could not place a reachable win vent. Press R to regenerate.");
        }
    }

    // Puts a vent high on the wall next to this surface (never lower than ventMinHeight).
    bool PlaceVentAbove(Surface sf, GameObject prefab)
    {
        float dS = sf.b.min.z, dN = L - sf.b.max.z, dW = sf.b.min.x, dE = W - sf.b.max.x;
        float best = Mathf.Min(Mathf.Min(dS, dN), Mathf.Min(dW, dE));
        if (best > 0.6f) return false;                       // furniture not against a wall
        int wall = best == dS ? 0 : best == dN ? 1 : best == dW ? 2 : 3;

        var go = Instantiate(prefab, Vector3.zero, Quaternion.Euler(0f, WallYawInward[wall], 0f), root);
        Bounds b = GetBounds(go);
        float x = wall < 2 ? sf.b.center.x : b.center.x;
        float z = wall < 2 ? b.center.z : sf.b.center.z;
        float y = Mathf.Max(sf.top + 0.1f, ventMinHeight);
        Shift(go, ref b, new Vector3(x - b.center.x, y - b.min.y, z - b.center.z));
        SnapToWall(go, ref b, wall, true);
        MakeGoal(go, b);
        return true;
    }

    // ================================================================ pushable items
    bool IsPushable(GameObject prefab)
    {
        return prefab != null && !string.IsNullOrEmpty(pushableNameContains) &&
               prefab.name.IndexOf(pushableNameContains, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    void MakePushable(GameObject go)
    {
        if (!addColliders) return;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 2f;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    GameObject GoalPrefab()
    {
        if (goalVent != null) return goalVent;
        return wallDecor.Count > 0 && wallDecor[0] != null ? wallDecor[0].prefab : null;
    }

    void MakeGoal(GameObject go, Bounds b)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = false;
        var trig = go.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.center = go.transform.InverseTransformPoint(b.center);
        Vector3 sz = go.transform.InverseTransformVector(b.size + new Vector3(0.3f, 0.3f, 0.3f));
        trig.size = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
        go.AddComponent<LevelGoal>();
        go.AddComponent<Vent>();     // James's script: touching it calls Rat.Win()
        go.name = "GoalVent";
    }
}
