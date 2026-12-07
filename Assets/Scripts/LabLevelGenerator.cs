using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;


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

    class Surface { public Bounds b; public float top; public int room; }
    class Room { public RectInt t; public Rect area; public int dist; }   // t = tiles, area = usable floor in metres (x, z)

    //  assets
    [Header("Structure")]
    public GameObject floorTile;       
    public GameObject wallPanel;        
    public GameObject door;             
    public GameObject ratCage;          
    [Tooltip("AirVent model used as the WIN vents. Empty = first prefab in Wall Decor.")]
    public GameObject goalVent;
    public Vector2Int goalVentRange = new Vector2Int(1, 2);   // total vents in the level 
    [Header("Movable items")]
    public bool carryFloorProps = true;   
    public bool carryStepProps = true;
    public float carryHeight = 0.5f;      
    [Tooltip("Prefabs whose name contains this text are pushed (not carried) by the rat.")]
    public string pushableNameContains = "RollingCart";
    public float ventMinHeight = 1.0f;    
    public GameObject ratPrefab;        
    public GameObject ratVisual;        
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
    [Tooltip("How many seconds of invisibility one cheese gives. The on-screen timer adapts to this.")]
    [Min(1f)] public float cheeseInvisibleSeconds = 10f;
    [Tooltip("Chance that a cheese is an orange SPEED cheese instead of the yellow invisibility one.")]
    [Range(0f, 1f)] public float speedCheeseChance = 0.35f;
    [Min(0.1f)] public float speedBoostSeconds = 8f;
    [Tooltip("Rat speed is multiplied by this while the speed boost lasts.")]
    [Min(1f)] public float speedBoostMultiplier = 1.8f;
    public Color speedCheeseColor = new Color(1f, 0.45f, 0.05f);
    [Tooltip("Chance that a cheese is secretly ROTTEN. It looks like a normal yellow/orange cheese but slows the rat down.")]
    [Range(0f, 1f)] public float rottenCheeseChance = 0.2f;
    [Min(0.1f)] public float rottenSlowSeconds = 6f;
    [Tooltip("Rat speed is multiplied by this while slowed by rotten cheese.")]
    [Range(0.05f, 1f)] public float rottenSlowMultiplier = 0.5f;
    [Header("Hazards")]
    public List<Entry> hazards = new List<Entry>();     // Scientist
    [Header("Wall decor (no collider)")]
    public List<Entry> wallDecor = new List<Entry>();   // AirVent

    //  settings
    [Header("Room")]
    [Tooltip("Room size in tiles when Multi Room is off.")]
    [Min(1)] public int tilesX = 4;
    [Min(2)] public int tilesZ = 6;
    public float tileSize = 2f;               

    [Header("Layout (multiple rooms)")]
    [Tooltip("Off = one room of Tiles X by Tiles Z (the original single-room lab).")]
    public bool multiRoom = true;
    public Vector2Int roomCount = new Vector2Int(5, 7);
    [Tooltip("Min/max width and length of each room, in tiles (2 m each).")]
    public Vector2Int roomSizeTiles = new Vector2Int(3, 5);
    [Tooltip("Chance of an extra doorway between rooms that touch, so there is more than one route.")]
    [Range(0f, 1f)] public float extraDoorwayChance = 0.35f;
    [Tooltip("The Counts below are per this many square metres of floor (96 = the original 4x6-tile room).")]
    public float countsPerArea = 96f;

    [Header("Counts")]
    public Vector2Int furnitureCount = new Vector2Int(1, 3);
    public Vector2Int floorPropCount = new Vector2Int(4, 8);
    public Vector2Int wallPieceCount = new Vector2Int(2, 4);
    [Tooltip("Min/max scientists per game (picked at random each time, up to 3).")]
    public Vector2Int hazardCount = new Vector2Int(1, 3);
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
    public float scientistRadius = 0.25f;       // body clearance used for path planning + CharacterController
    public float walkSpeed = 0.9f;
    public float chaseSpeed = 1.5f;
    public float viewDistance = 3f;
    public float viewAngle = 70f;
    public float grabDistance = 0.6f;
    [Tooltip("Scientist flies around on rocket hover boots (visual only).")]
    public bool scientistHoverBoots = true;

    [Header("Ceiling")]
    public bool buildCeiling = true;
    [Tooltip("Model used for the ceiling. Empty = reuse the floor tile, flipped upside down.")]
    public GameObject ceilingTile;
    [Tooltip("Ceiling height in metres. 0 = match the top of the wall panels.")]
    public float ceilingHeight = 0f;
    public bool addCeilingLights = true;
    public float ceilingLightIntensity = 3f;
    public float ceilingLightRange = 6f;
    float wallTop;

    [Header("Misc")]
    public bool addColliders = true;           // adds BoxColliders (FBX imports have none)
    public bool generateOnStart = true;
    public bool useRandomSeed = true;
    public int seed = 12345;
    [SerializeField] int lastSeedUsed;

    //  state
    Transform root;
    System.Random rng;
    readonly List<Room> rooms = new List<Room>();
    readonly Dictionary<Vector2Int, int> tileRoom = new Dictionary<Vector2Int, int>();
    readonly HashSet<Vector3Int> doorways = new HashSet<Vector3Int>();   // (x, z, 0 = edge toward +x, 1 = edge toward +z)
    readonly List<Rect> doorZones = new List<Rect>();
    Rect area;                    
    int curRoom, startRoom, goalRoom;
    float wallThick = 0.1f;
    static readonly Vector2Int[] Dir = { new Vector2Int(0, -1), new Vector2Int(0, 1), new Vector2Int(-1, 0), new Vector2Int(1, 0) }; // S, N, W, E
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

    //  generate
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
        doorZones.Clear();

        LayoutRooms();
        BuildFloor();
        BuildWalls();         
        BuildCeiling();
        BuildStartAndGoal();

        // Big pieces first so stairs/clutter can build on them. Counts scale with each room's size.
        for (int r = 0; r < rooms.Count; r++)
        {
            UseRoom(r);
            PlaceMany(furniture, Scaled(furnitureCount), true);
            PlaceMany(wallPieces, Scaled(wallPieceCount), false);
            PlaceMany(floorProps, Scaled(floorPropCount), true, carryFloorProps);
        }
        BuildGoalVents();

        BuildStairsAndAdorn();
        PlaceHazards();
        for (int r = 0; r < rooms.Count; r++)
        {
            UseRoom(r);
            PlaceFloorPickups(Scaled(floorPickupCount));
            PlaceWallDecor(Scaled(wallDecorCount));
        }

        BuildRuntimeNavMesh();

        Debug.Log($"LabLevelGenerator: seed {lastSeedUsed}, {rooms.Count} rooms");
    }

    void BuildRuntimeNavMesh()
    {
        var navMesh = root.gameObject.AddComponent<NavMeshSurface>();
        navMesh.collectObjects = CollectObjects.Children;
        navMesh.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        navMesh.BuildNavMesh();
    }

    void MarkNotWalkable(GameObject go)
    {
        var modifier = go.GetComponent<NavMeshModifier>();
        if (modifier == null) modifier = go.AddComponent<NavMeshModifier>();
        modifier.overrideArea = true;
        modifier.area = NavMesh.GetAreaFromName("Not Walkable");
    }

    [ContextMenu("Clear")]
    public void Clear()
    {
        var old = transform.Find("GeneratedLab");
        if (old != null) Kill(old.gameObject);
        root = null;
    }

    // NEW layout
    void LayoutRooms()
    {
        rooms.Clear();
        tileRoom.Clear();
        doorways.Clear();
        if (!multiRoom) AddRoom(new RectInt(0, 0, tilesX, tilesZ));
        else
        {
            int target = Mathf.Max(1, rng.Next(roomCount.x, Mathf.Max(roomCount.x, roomCount.y) + 1));
            AddRoom(new RectInt(0, 0, RoomSize(), RoomSize()));
            for (int tries = 0; rooms.Count < target && tries < 300; tries++)
            {
                int parent = rng.Next(rooms.Count);
                RectInt pr = rooms[parent].t;
                int w = RoomSize(), h = RoomSize(), side = rng.Next(4);
                RectInt r;                                    
                if (side < 2) r = new RectInt(rng.Next(pr.xMin - w + 2, pr.xMax - 1), side == 0 ? pr.yMin - h : pr.yMax, w, h);
                else r = new RectInt(side == 2 ? pr.xMin - w : pr.xMax, rng.Next(pr.yMin - h + 2, pr.yMax - 1), w, h);
                if (!TilesFree(r)) continue;
                AddDoorway(parent, AddRoom(r));
            }
            
            for (int a = 0; a < rooms.Count; a++)
                for (int b = a + 1; b < rooms.Count; b++)
                    if (!Connected(a, b) && rng.NextDouble() < extraDoorwayChance) AddDoorway(a, b);
        }
        
        Distances(0);
        startRoom = Farthest();
        Distances(startRoom);      
        goalRoom = Farthest();
    }

    int RoomSize()
    {
        int lo = Mathf.Max(2, Mathf.Min(roomSizeTiles.x, roomSizeTiles.y));
        int hi = Mathf.Max(lo, Mathf.Max(roomSizeTiles.x, roomSizeTiles.y));
        return rng.Next(lo, hi + 1);
    }

    int AddRoom(RectInt t)
    {
        rooms.Add(new Room { t = t });
        foreach (var p in t.allPositionsWithin) tileRoom[p] = rooms.Count - 1;
        return rooms.Count - 1;
    }

    bool TilesFree(RectInt t)
    {
        foreach (var p in t.allPositionsWithin) if (tileRoom.ContainsKey(p)) return false;
        return true;
    }

    
    static Vector3Int EdgeKey(Vector2Int p, int dir)
    {
        switch (dir)
        {
            case 0: return new Vector3Int(p.x, p.y - 1, 1);
            case 1: return new Vector3Int(p.x, p.y, 1);
            case 2: return new Vector3Int(p.x - 1, p.y, 0);
            default: return new Vector3Int(p.x, p.y, 0);
        }
    }

    void DoorRooms(Vector3Int d, out int a, out int b)
    {
        a = tileRoom[new Vector2Int(d.x, d.y)];
        b = tileRoom[d.z == 0 ? new Vector2Int(d.x + 1, d.y) : new Vector2Int(d.x, d.y + 1)];
    }

    void AddDoorway(int a, int b)
    {
        var options = new List<Vector3Int>();
        foreach (var p in rooms[a].t.allPositionsWithin)
            for (int dir = 0; dir < 4; dir++)
                if (tileRoom.TryGetValue(p + Dir[dir], out int o) && o == b) options.Add(EdgeKey(p, dir));
        if (options.Count > 0) doorways.Add(options[rng.Next(options.Count)]);
    }

    bool Connected(int a, int b)
    {
        foreach (var d in doorways)
        {
            DoorRooms(d, out int x, out int y);
            if ((x == a && y == b) || (x == b && y == a)) return true;
        }
        return false;
    }

    void Distances(int from)
    {
        foreach (var r in rooms) r.dist = int.MaxValue;
        rooms[from].dist = 0;
        var queue = new Queue<int>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            int c = queue.Dequeue();
            foreach (var d in doorways)
            {
                DoorRooms(d, out int a, out int b);
                int n = a == c ? b : b == c ? a : -1;
                if (n >= 0 && rooms[n].dist == int.MaxValue) { rooms[n].dist = rooms[c].dist + 1; queue.Enqueue(n); }
            }
        }
    }

    int Farthest()
    {
        int best = 0;
        for (int i = 1; i < rooms.Count; i++)
            if (rooms[i].dist != int.MaxValue && rooms[i].dist > rooms[best].dist) best = i;
        return best;
    }

       
    public bool IsInsideLab(Vector3 p)
    {
        var tile = new Vector2Int(Mathf.FloorToInt(p.x / tileSize), Mathf.FloorToInt(p.z / tileSize));
        if (!tileRoom.TryGetValue(tile, out int r)) return false;
        return rooms[r].area.Contains(new Vector2(p.x, p.z));
    }

    void UseRoom(int r) { curRoom = r; area = rooms[r].area; }

    // A random count from the range, scaled by how big the current room is.
    int Scaled(Vector2Int range)
    {
        int n = rng.Next(range.x, Mathf.Max(range.x, range.y) + 1);
        RectInt t = rooms[curRoom].t;
        return Mathf.RoundToInt(n * t.width * t.height * tileSize * tileSize / Mathf.Max(1f, countsPerArea));
    }

    // Wall spots (tile + side) in a room that aren't doorways. outerOnly = only walls facing outside the lab.
    List<(Vector2Int p, int side)> WallSpots(int room, bool outerOnly)
    {
        var list = new List<(Vector2Int p, int side)>();
        foreach (var p in rooms[room].t.allPositionsWithin)
            for (int dir = 0; dir < 4; dir++)
            {
                bool hasNeighbour = tileRoom.TryGetValue(p + Dir[dir], out int o);
                if (hasNeighbour && o == room) continue;
                if (hasNeighbour && (outerOnly || doorways.Contains(EdgeKey(p, dir)))) continue;
                list.Add((p, dir));
            }
        return Shuffled(list);
    }

    //  structure
    void BuildFloor()
    {
        if (floorTile == null) return;
        foreach (var p in tileRoom.Keys)
        {
            var go = Spawn(floorTile, (p.x + 0.5f) * tileSize, (p.y + 0.5f) * tileSize, 0f, 0f, out Bounds b);
            Shift(go, ref b, Vector3.down * b.size.y);   // top surface at y = 0
            AddBox(go, b, false);
        }
    }

    void BuildWalls()
    {
        wallTop = 0f;
        wallThick = 0.1f;
        if (wallPanel != null)
        {
            bool first = true;
            foreach (var kv in tileRoom)
            {
                Vector2Int p = kv.Key;
                for (int dir = 0; dir < 4; dir++)
                {
                    bool shared = tileRoom.TryGetValue(p + Dir[dir], out int other);
                    if (shared && other == kv.Value) continue;                       // same room: no wall
                    if (shared && (dir == 0 || dir == 2)) continue;                  // wall between rooms: built once, from the other side
                    if (shared && doorways.Contains(EdgeKey(p, dir))) continue;      // doorway: leave a gap
                    float x = (p.x + 0.5f) * tileSize, z = (p.y + 0.5f) * tileSize;
                    if (dir == 0) z = p.y * tileSize;
                    else if (dir == 1) z = (p.y + 1) * tileSize;
                    else if (dir == 2) x = p.x * tileSize;
                    else x = (p.x + 1) * tileSize;
                    var go = Spawn(wallPanel, x, z, 0f, WallYawAlong[dir], out Bounds b);
                    float thick = dir < 2 ? b.size.z : b.size.x;
                    if (first || thick < wallThick) wallThick = thick;
                    first = false;
                    if (!shared)   // outer wall: panel sits just outside the lab
                        Shift(go, ref b, new Vector3(Dir[dir].x * b.extents.x, 0f, Dir[dir].y * b.extents.z));
                    wallTop = Mathf.Max(wallTop, b.max.y);
                    AddBox(go, b, false);
                }
            }
        }

        // Usable floor of each room, pulled in from the walls between rooms.
        float inset = wallThick * 0.5f + 0.02f;   
        foreach (var r in rooms)
            r.area = new Rect(r.t.xMin * tileSize + inset, r.t.yMin * tileSize + inset,
                              r.t.width * tileSize - 2f * inset, r.t.height * tileSize - 2f * inset);

        // Keep 1.2 m on both sides of every doorway clear so furniture never blocks the way through.
        foreach (var d in doorways)
        {
            float x0 = d.x * tileSize, z0 = d.y * tileSize;
            Rect zone = d.z == 0 ? new Rect(x0 + tileSize - 1.2f, z0, 2.4f, tileSize)
                                 : new Rect(x0, z0 + tileSize - 1.2f, tileSize, 2.4f);
            doorZones.Add(zone);
            footprints.Add(zone);
        }
    }

    
    void BuildCeiling()
    {
        if (!buildCeiling) return;
        GameObject tile = ceilingTile != null ? ceilingTile : floorTile;
        if (tile == null) return;

        float h = ceilingHeight > 0f ? ceilingHeight : (wallTop > 0f ? wallTop : 3f);

        foreach (var p in tileRoom.Keys)
        {
            var go = Instantiate(tile, Vector3.zero, Quaternion.Euler(180f, 0f, 0f), root);
            go.name = "CeilingTile";
            IgnoreFromNavMeshBuild(go);
            Bounds b = GetBounds(go);
            float x = (p.x + 0.5f) * tileSize, z = (p.y + 0.5f) * tileSize;
            Shift(go, ref b, new Vector3(x - b.center.x, h - b.min.y, z - b.center.z));
            AddBox(go, b, false);
        }

        if (!addCeilingLights) return;
        foreach (var r in rooms)
        {
            float rx = r.t.xMin * tileSize, rz = r.t.yMin * tileSize;
            float rw = r.t.width * tileSize, rl = r.t.height * tileSize;
            int nx = Mathf.Max(1, Mathf.RoundToInt(rw / 4f));
            int nz = Mathf.Max(1, Mathf.RoundToInt(rl / 4f));
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    var lg = new GameObject("CeilingLight");
                    lg.transform.SetParent(root, false);
                    lg.transform.position = new Vector3(rx + (i + 0.5f) * rw / nx, h - 0.3f, rz + (j + 0.5f) * rl / nz);
                    var l = lg.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.range = ceilingLightRange;
                    l.intensity = ceilingLightIntensity;
                }
        }
    }

    void BuildStartAndGoal()
    {
        // Start: rat cage against a wall of the start room, rat spawns in front of it.
        int cageSide = -1;
        UseRoom(startRoom);
        if (ratCage != null)
        {
            foreach (var (p, side) in WallSpots(startRoom, false))
            {
                var cage = SpawnAtWall(ratCage, p, side, out Bounds cb);
                if (!IsFree(BRect(cb))) { Kill(cage); continue; }
                AddBox(cage, cb, false);
                MarkNotWalkable(cage);
                Register(cb);
                footprints.Add(FrontRect(cb, side, 0.5f, 1.2f));   // keep exit clear
                cageSide = side;
                if (ratPrefab != null)
                {
                    Vector3 pos = cb.center + Inward(side) * (Ext(cb, side) + 0.4f);
                    var rat = Spawn(ratPrefab, pos.x, pos.z, 0f, WallYawInward[side], out _);
                    rat.name = "Rat (player spawn)";
                    rat.tag = "Player";   // scientists look for this tag
                    FitRat(rat);
                }
                break;
            }
        }
        else footprints.Add(new Rect(area.center.x - 1f, area.center.y - 1f, 2f, 2f));

        // Goal: door on an outside wall of the goal room.
        if (door != null)
        {
            UseRoom(goalRoom);
            var spots = WallSpots(goalRoom, true);
            if (spots.Count == 0) spots = WallSpots(goalRoom, false);
            if (goalRoom == startRoom)   // single room: prefer a different wall from the cage
                spots.Sort((s1, s2) => (s1.side == cageSide).CompareTo(s2.side == cageSide));
            foreach (var (p, side) in spots)
            {
                var d = SpawnAtWall(door, p, side, out Bounds db);
                if (!IsFree(BRect(db))) { Kill(d); continue; }
                AddBox(d, db, false);
                Register(db);
                footprints.Add(FrontRect(db, side, 0.3f, 1.2f));
                var trig = d.AddComponent<BoxCollider>();      // walk-up trigger in front of the door
                trig.isTrigger = true;
                trig.center = d.transform.InverseTransformPoint(db.center + Inward(side) * (Ext(db, side) + 0.3f));
                Vector3 ws = side < 2 ? new Vector3(db.size.x, db.size.y, 0.8f) : new Vector3(0.8f, db.size.y, db.size.z);
                Vector3 ts = d.transform.InverseTransformVector(ws);
                trig.size = new Vector3(Mathf.Abs(ts.x), Mathf.Abs(ts.y), Mathf.Abs(ts.z));
                break;
            }
        }
    }

    GameObject SpawnAtWall(GameObject prefab, Vector2Int p, int side, out Bounds b)
    {
        var go = Spawn(prefab, (p.x + 0.5f) * tileSize, (p.y + 0.5f) * tileSize, 0f, WallYawInward[side], out b);
        SnapToWall(go, ref b, side, true);
        return go;
    }

    static Vector3 Inward(int side) => side == 0 ? Vector3.forward : side == 1 ? Vector3.back : side == 2 ? Vector3.right : Vector3.left;
    static float Ext(Bounds b, int side) => side < 2 ? b.extents.z : b.extents.x;
    static Rect BRect(Bounds b) => new Rect(b.min.x, b.min.z, b.size.x, b.size.z);

    // Strip of floor in front of something standing against wall 'side'.
    static Rect FrontRect(Bounds b, int side, float pad, float depth)
    {
        switch (side)
        {
            case 0: return new Rect(b.min.x - pad, b.max.z, b.size.x + 2f * pad, depth);
            case 1: return new Rect(b.min.x - pad, b.min.z - depth, b.size.x + 2f * pad, depth);
            case 2: return new Rect(b.max.x, b.min.z - pad, depth, b.size.z + 2f * pad);
            default: return new Rect(b.min.x - depth, b.min.z - pad, depth, b.size.z + 2f * pad);
        }
    }

    bool OnDoorway(Bounds b)
    {
        Rect r = BRect(b);
        r.xMin -= 0.05f; r.yMin -= 0.05f; r.xMax += 0.05f; r.yMax += 0.05f;
        foreach (var z in doorZones) if (z.Overlaps(r)) return true;
        return false;
    }

    //  random placement
    void PlaceMany(List<Entry> list, int count, bool floor, bool carry = false)
    {
        for (int i = 0; i < count; i++)
        {
            Entry e = Pick(list);
            if (e == null) return;
            GameObject go = floor ? PlaceOnFloor(e.prefab, clearance, 40, out Bounds b)
                                  : PlaceAtWall(e.prefab, clearance, 40, out b);
            if (go == null) continue;
            AddBox(go, b, false);
            MarkNotWalkable(go);
            if (IsPushable(e.prefab)) { MakePushable(go); continue; }   // moves around, so no stairs/clutter on it
            if (carry) MakeCarryable(go, b);
            float top = e.surfaceTop > 0f ? e.surfaceTop : b.max.y;
            if (top <= maxSurfaceTop) surfaces.Add(new Surface { b = b, top = top, room = curRoom });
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
            float minX = area.xMin + e.x + wallClear, maxX = area.xMax - e.x - wallClear;
            float minZ = area.yMin + e.z + wallClear, maxZ = area.yMax - e.z - wallClear;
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
            if (wall < 2) { x = R(area.xMin + e.x + 0.05f, area.xMax - e.x - 0.05f); z = area.yMin + e.z; }
            else { z = R(area.yMin + e.z + 0.05f, area.yMax - e.z - 0.05f); x = area.xMin + e.x; }
            Shift(go, ref b, new Vector3(x - b.center.x, -b.min.y, z - b.center.z));
            SnapToWall(go, ref b, wall, true);
            Rect r = new Rect(b.min.x - margin, b.min.z - margin, b.size.x + 2f * margin, b.size.z + 2f * margin);
            if (IsFree(r)) { Register(b); return go; }
            Kill(go);
        }
        return null;
    }

    //  climbability
    void BuildStairsAndAdorn()
    {
        foreach (var s in surfaces)
        {
            UseRoom(s.room);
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

    //  surface / floor items
    void PlaceOnSurface(Entry e, Surface s, List<Rect> used, float lift, bool isPickup = false)
    {
        if (e == null || e.prefab == null) return;
        var go = Instantiate(e.prefab, Vector3.zero, Quaternion.Euler(0f, R(0f, 360f), 0f), root);
        go.tag = "Clutter";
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

    void PlaceFloorPickups(int n)
    {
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
        // 1-3 scientists, a new random number every game.
        int lo = Mathf.Clamp(Mathf.Min(hazardCount.x, hazardCount.y), 1, 3);
        int hi = Mathf.Clamp(Mathf.Max(hazardCount.x, hazardCount.y), lo, 3);
        int n = rng.Next(lo, hi + 1);
        var usedRooms = new HashSet<int>();
        for (int i = 0; i < n; i++)
        {
            Entry e = Pick(hazards);
            if (e == null) return;
            // Patrol a room other than the start room, so the rat isn't grabbed straight away.
            // Each scientist gets their own room when there are enough rooms.
            var candidates = new List<int>();
            for (int r = 0; r < rooms.Count; r++) if (r != startRoom || rooms.Count == 1) candidates.Add(r);
            List<Vector3> spawnPoints = null;
            foreach (int r in Shuffled(candidates))
            {
                UseRoom(r);
                spawnPoints = FindPatrolPath(1, out _);
                if (spawnPoints != null) break;
            }
            if (spawnPoints == null) { Debug.LogWarning("LabLevelGenerator: no clear spawn position found for a scientist (room too crowded?)"); continue; }
            var go = Instantiate(e.prefab, Vector3.zero, Quaternion.identity, root);
            IgnoreFromNavMeshBuild(go);
            Bounds b = GetBounds(go);
            Shift(go, ref b, new Vector3(spawnPoints[0].x - b.center.x, 0.02f - b.min.y, spawnPoints[0].z - b.center.z));

            // Body capsule: model bounds include outstretched arms, so use a fixed radius.
            var cc = go.AddComponent<CharacterController>();
            cc.height = b.size.y;
            cc.radius = scientistRadius;
            cc.center = new Vector3(0f, b.size.y * 0.5f, 0f);
            cc.stepOffset = 0.05f;

            go.AddComponent<LevelHazard>();
            if (scientistHoverBoots) go.AddComponent<HoverBoots>();   // rocket boots: floats + fire jets (visual only)
            var ai = go.AddComponent<ScientistAI>();
            // "Dumb" scientist: values are capped here so old Inspector values can't make it smarter.
            ai.walkSpeed = Mathf.Min(walkSpeed, 0.9f);
            ai.chaseSpeed = Mathf.Min(chaseSpeed, 1.5f);
            ai.viewDistance = Mathf.Min(viewDistance, 3f);
            ai.viewAngle = Mathf.Min(viewAngle, 70f);
            ai.grabDistance = Mathf.Min(grabDistance, 0.6f);
            ai.eyeHeight = b.size.y * 0.88f;
        }
    }

    // Find a valid initial position for the scientist in the selected room.
    List<Vector3> FindPatrolPath(int count, out bool loop)
    {
        loop = false;
        float r = scientistRadius + 0.1f;
        for (int attempt = 0; attempt < 80; attempt++)
        {
            var pts = new List<Vector3>();
            for (int k = 0; k < 30 && pts.Count < count; k++)
            {
                float x = R(area.xMin + r + 0.1f, area.xMax - r - 0.1f), z = R(area.yMin + r + 0.1f, area.yMax - r - 0.1f);
                if (!PointFree(x, z, r)) continue;
                if (pts.Count > 0)
                {
                    Vector3 p = pts[pts.Count - 1];
                    if (Vector3.Distance(p, new Vector3(x, 0f, z)) < 1.5f) continue;   // spread points out
                    if (!SegmentFree(p.x, p.z, x, z, r)) continue;
                }
                pts.Add(new Vector3(x, 0f, z));
            }
            if (pts.Count < count) continue;
            if (pts.Count > 1)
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

    void PlaceWallDecor(int n)
    {
        for (int i = 0; i < n; i++)
        {
            Entry e = Pick(wallDecor);
            if (e == null || e.prefab == null) return;
            if (e.prefab == GoalPrefab()) continue;      // vents are only the win vents, so the level has 1-2 in total
            int wall = rng.Next(4);
            var go = Instantiate(e.prefab, Vector3.zero, Quaternion.Euler(0f, WallYawInward[wall], 0f), root);
            Bounds b = GetBounds(go);
            float x, z;
            if (wall < 2) { x = R(area.xMin + b.extents.x + 0.3f, area.xMax - b.extents.x - 0.3f); z = area.yMin + b.extents.z; }
            else { z = R(area.yMin + b.extents.z + 0.3f, area.yMax - b.extents.z - 0.3f); x = area.xMin + b.extents.x; }
            Shift(go, ref b, new Vector3(x - b.center.x, R(1.2f, 2.2f) - b.min.y, z - b.center.z));
            SnapToWall(go, ref b, wall, true);
            if (OnDoorway(b)) Kill(go);                  // don't hang decor in a doorway gap
        }
    }

    //  helpers
    GameObject Spawn(GameObject prefab, float x, float z, float baseY, float yaw, out Bounds b)
    {
        var go = Instantiate(prefab, Vector3.zero, Quaternion.Euler(0f, yaw, 0f), root);
        b = GetBounds(go);
        Shift(go, ref b, new Vector3(x - b.center.x, baseY - b.min.y, z - b.center.z));
        return go;
    }

    static void Shift(GameObject go, ref Bounds b, Vector3 d) { go.transform.position += d; b.center += d; }

    // Moves the object flush against wall 0=S 1=N 2=W 3=E of the current room's usable area.
    void SnapToWall(GameObject go, ref Bounds b, int wall, bool inside)
    {
        Vector3 d = Vector3.zero;
        switch (wall)
        {
            case 0: d.z = inside ? area.yMin - b.min.z : area.yMin - b.max.z; break;
            case 1: d.z = inside ? area.yMax - b.max.z : area.yMax - b.min.z; break;
            case 2: d.x = inside ? area.xMin - b.min.x : area.xMin - b.max.x; break;
            default: d.x = inside ? area.xMax - b.max.x : area.xMax - b.min.x; break;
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

    bool InsideRoom(Rect r) => r.xMin >= area.xMin + 0.05f && r.yMin >= area.yMin + 0.05f && r.xMax <= area.xMax - 0.05f && r.yMax <= area.yMax - 0.05f;

    void MakePickup(GameObject go, Bounds b)
    {
        var bc = go.AddComponent<BoxCollider>();
        bc.isTrigger = true;
        bc.center = go.transform.InverseTransformPoint(b.center);
        Vector3 s = go.transform.InverseTransformVector(b.size * 1.3f);
        bc.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        var pickup = go.AddComponent<LevelPickup>();
        pickup.invisibleSeconds = cheeseInvisibleSeconds;
        if (rng.NextDouble() < speedCheeseChance)
        {
            pickup.kind = LevelPickup.Kind.Speed;
            pickup.speedSeconds = speedBoostSeconds;
            pickup.speedMultiplier = speedBoostMultiplier;
            pickup.Tint(speedCheeseColor);
            go.name = "SpeedCheese";
        }
        if (rng.NextDouble() < rottenCheeseChance)
        {
            pickup.looksLike = pickup.kind;          // keeps its yellow/orange look, so you can't tell
            pickup.kind = LevelPickup.Kind.Rotten;
            pickup.slowSeconds = rottenSlowSeconds;
            pickup.slowMultiplier = rottenSlowMultiplier;
        }
    }

    void AddBox(GameObject go, Bounds b, bool trigger)
    {
        if (!addColliders || go.GetComponentInChildren<Collider>() != null) return;
        var bc = go.AddComponent<BoxCollider>();
        bc.center = go.transform.InverseTransformPoint(b.center);
        Vector3 s = go.transform.InverseTransformVector(b.size);
        bc.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        bc.isTrigger = trigger;
        if(go.tag == "Clutter")         
        {
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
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

    
    void FitRat(GameObject rat)
    {
        IgnoreFromNavMeshBuild(rat);
        if (rat.GetComponent<RatInvisibility>() == null) rat.AddComponent<RatInvisibility>();   // Q to eat cheese
        if (rat.GetComponent<RatSpeedBoost>() == null) rat.AddComponent<RatSpeedBoost>();       // orange cheese = speed boost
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

    //  movable items
    void MakeCarryable(GameObject go, Bounds b)
    {
        if (!addColliders) return;
        AddMovingNavMeshObstacle(go, b);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 5f;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ | RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        // Bigger trigger so the rat only has to be close to pick it up.
        var tr = go.AddComponent<BoxCollider>();
        tr.isTrigger = true;
        tr.center = go.transform.InverseTransformPoint(b.center);
        Vector3 sz = go.transform.InverseTransformVector(b.size + new Vector3(0.7f, 0.2f, 0.7f));
        tr.size = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
        go.AddComponent<CarryableObject>().carryHeight = carryHeight;
    }

    void AddMovingNavMeshObstacle(GameObject go, Bounds b)
    {
        // Keep movable geometry out of the baked mesh; the obstacle carves its current position.
        IgnoreFromNavMeshBuild(go);

        var obstacle = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
        obstacle.center = go.transform.InverseTransformPoint(b.center);
        Vector3 size = go.transform.InverseTransformVector(b.size);
        obstacle.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;
    }

    void IgnoreFromNavMeshBuild(GameObject go)
    {
        var modifier = go.GetComponent<NavMeshModifier>();
        if (modifier == null) modifier = go.AddComponent<NavMeshModifier>();
        modifier.ignoreFromBuild = true;
    }

    //  goal vents
    // Win vents sit on a wall just above a climbable piece of furniture. Touching one calls Rat.Win().
    void BuildGoalVents()
    {
        GameObject prefab = GoalPrefab();
        if (prefab == null) return;

        int wanted = Mathf.Clamp(rng.Next(goalVentRange.x, goalVentRange.y + 1), 1, 2);
        int made = 0;
        // Win vents only go in the far half of the lab (counted in doorways from the start),
        // furthest rooms first, so the rat has to cross the lab to escape.
        int maxDist = 0;
        foreach (var r in rooms) if (r.dist != int.MaxValue) maxDist = Mathf.Max(maxDist, r.dist);
        int minDist = Mathf.CeilToInt(maxDist * 0.5f);
        var order = Shuffled(surfaces);
        order.Sort((s1, s2) => rooms[s2.room].dist.CompareTo(rooms[s1.room].dist));
        foreach (var sf in order)
        {
            if (made >= wanted || rooms[sf.room].dist < minDist) break;
            if (PlaceVentAbove(sf, prefab)) made++;
        }

        // No furniture against a wall? Put one there so the vent is always reachable.
        if (made == 0)
        {
            Entry e = Pick(furniture);
            UseRoom(goalRoom);
            if (e != null)
            {
                GameObject go = PlaceAtWall(e.prefab, clearance, 60, out Bounds b);
                if (go != null)
                {
                    AddBox(go, b, false);
                    float top = e.surfaceTop > 0f ? e.surfaceTop : b.max.y;
                    var sf = new Surface { b = b, top = Mathf.Min(top, maxSurfaceTop), room = goalRoom };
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
        UseRoom(sf.room);
        float dS = sf.b.min.z - area.yMin, dN = area.yMax - sf.b.max.z, dW = sf.b.min.x - area.xMin, dE = area.xMax - sf.b.max.x;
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
        if (OnDoorway(b)) { Kill(go); return false; }   // no vent hanging in a doorway gap
        MakeGoal(go, b);
        return true;
    }

    //  pushable items
    bool IsPushable(GameObject prefab)
    {
        return prefab != null && !string.IsNullOrEmpty(pushableNameContains) &&
               prefab.name.IndexOf(pushableNameContains, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    void MakePushable(GameObject go)
    {
        if (!addColliders) return;
        Bounds b = GetBounds(go);
        AddBox(go, b, false);
        AddMovingNavMeshObstacle(go, b);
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
