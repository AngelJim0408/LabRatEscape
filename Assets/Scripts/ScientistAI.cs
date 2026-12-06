using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

/// <summary>
/// Scientist bot: walks a waypoint path; if the player (rat) is inside its view cone with a clear
/// line of sight it chases, and when close enough it grabs the player.
/// Needs colliders on furniture (LabLevelGenerator adds them) and a collider on the player.
/// The player is found by the "Player" tag unless you assign it.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class ScientistAI : MonoBehaviour
{
    public Transform player;
    public Vector3[] path = new Vector3[0];
    public bool loop = true;

    [Header("Movement")]
    public float walkSpeed = 0.9f;
    public float chaseSpeed = 1.5f;
    public float turnSpeed = 120f;               // degrees / second
    public float waypointTolerance = 0.3f;
    public float pauseAtWaypoint = 0.6f;

    [Header("Vision")]
    public float eyeHeight = 1.6f;
    public float viewDistance = 5f;
    public float viewAngle = 90f;               // full cone angle
    public float senseRadius = 0.25f;             // notices the player this close even from behind
    public float loseSightTime = 2f;             // keeps searching last known spot this long

    [Header("Grab")]
    public float grabDistance = 1.6f;            // horizontal reach
    public float grabMaxHeight = 1.4f;           // player standing higher than this (e.g. on a cabinet) is out of reach
    public bool freezePlayerOnGrab = true;       // disables the player's scripts + controller
    public bool reloadSceneOnGrab = true;        // ignored when the player has a Rat component (Rat.Kill() handles it)
    public float reloadDelay = 1.5f;
    public UnityEvent<GameObject> onPlayerGrabbed;
    public static event Action<GameObject> PlayerGrabbed;

    enum State { Patrol, Chase, Grabbed }
    State state = State.Patrol;
    public bool IsChasing => state == State.Chase;   // used by SoundManager (alert + chase music)
    CharacterController cc;
    NavMeshAgent agent;
    Collider playerCol;
    int index, dir = 1;
    float pause, lostTimer, destinationTimer;
    Vector3 lastSeen;
    Vector3 requestedDestination;
    bool hasRequestedDestination;

    public void SetPath(Vector3[] points, bool loopPath)
    {
        path = points;
        loop = loopPath;
        index = path.Length > 1 ? 1 : 0;
    }

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        agent = GetComponent<NavMeshAgent>();
        if (agent == null) agent = gameObject.AddComponent<NavMeshAgent>();
        // The CharacterController remains the movement motor; the agent supplies a route.
        agent.updatePosition = false;
        agent.updateRotation = false;
        agent.enabled = false;
    }

    void Start()
    {
        if (player == null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }
        if (player != null) playerCol = player.GetComponentInChildren<Collider>();

        agent.radius = cc.radius;
        agent.height = cc.height;
        agent.speed = walkSpeed;
        agent.angularSpeed = turnSpeed;
        agent.acceleration = Mathf.Max(chaseSpeed, walkSpeed) * 4f;
        agent.updatePosition = false;
        agent.updateRotation = false;
        agent.enabled = true;
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 1f, NavMesh.AllAreas))
            agent.Warp(hit.position);
        agent.nextPosition = transform.position;
    }

    void Update()
    {
        if (state == State.Grabbed) return;
        if (player == null) { Patrol(); return; }

        bool sees = CanSee();
        if (sees)
        {
            lastSeen = TargetPoint();
            lostTimer = 0f;

            state = State.Chase;
            if (InGrabReach()) { Grab(); return; }
        }

        if (state == State.Chase)
        {
            if (!sees)
            {
                lostTimer += Time.deltaTime;
                if (lostTimer >= loseSightTime) { state = State.Patrol; index = NearestWaypoint(); }
            }
            Vector3 flat = lastSeen - transform.position; flat.y = 0f;
            if (flat.magnitude > 0.2f) FollowRoute(lastSeen, chaseSpeed);   // else stand and look around
        }
        else Patrol();
    }

    // ------------------------------------------------------------ behaviour
    void Patrol()
    {
        if (path == null || path.Length == 0) return;
        if (pause > 0f) { pause -= Time.deltaTime; return; }

        Vector3 target = path[index];
        Vector3 flat = target - transform.position; flat.y = 0f;
        if (flat.magnitude <= waypointTolerance)
        {
            pause = pauseAtWaypoint;
            if (loop) index = (index + 1) % path.Length;
            else
            {
                if (index + dir < 0 || index + dir >= path.Length) dir = -dir;
                index = Mathf.Clamp(index + dir, 0, path.Length - 1);
            }
            return;
        }
        FollowRoute(target, walkSpeed);
    }

    void FollowRoute(Vector3 target, float speed)
    {
        if (!agent.enabled || !agent.isOnNavMesh) return;

        agent.nextPosition = transform.position;
        agent.speed = speed;
        destinationTimer -= Time.deltaTime;
        if (!hasRequestedDestination || (target - requestedDestination).sqrMagnitude > 0.09f || destinationTimer <= 0f)
        {
            agent.SetDestination(target);
            requestedDestination = target;
            hasRequestedDestination = true;
            destinationTimer = 0.2f;
        }

        Vector3 d = agent.steeringTarget - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude < 1e-6f) return;
        Quaternion want = Quaternion.LookRotation(d.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
        // Only walk once roughly facing the target so it doesn't moonwalk sideways.
        if (Quaternion.Angle(transform.rotation, want) < 60f)
        {
            cc.SimpleMove(transform.forward * speed);
            agent.nextPosition = transform.position;
        }
        else cc.SimpleMove(Vector3.zero);
    }

    int NearestWaypoint()
    {
        int best = 0; float bd = float.MaxValue;
        for (int i = 0; i < path.Length; i++)
        {
            float dd = (path[i] - transform.position).sqrMagnitude;
            if (dd < bd) { bd = dd; best = i; }
        }
        return best;
    }

    // ------------------------------------------------------------ perception
    Vector3 TargetPoint() => playerCol != null ? playerCol.bounds.center : player.position + Vector3.up * 0.08f;

    bool CanSee()
    {
        if (RatInvisibility.Active) return false;      // cheese power-up: the rat can't be seen or sensed
        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Vector3 target = TargetPoint();
        Vector3 to = target - eye;
        float dist = to.magnitude;
        if (dist > viewDistance) return false;

        Vector3 flatTo = new Vector3(to.x, 0f, to.z);
        bool close = flatTo.magnitude <= senseRadius;
        if (!close && flatTo.sqrMagnitude > 1e-6f)
        {
            if (Vector3.Angle(transform.forward, flatTo) > viewAngle * 0.5f) return false;
        }

        var hits = Physics.RaycastAll(eye, to.normalized, dist, ~0, QueryTriggerInteraction.Ignore);
        // Debug Draw
        Color rayColor = hits.Length > 0 ? Color.green : Color.red;
        Debug.DrawRay(eye, to.normalized * dist, rayColor);

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;       // ignore myself
            return h.collider.transform.IsChildOf(player);                 // first thing hit must be the player
        }
        return true;
    }

    bool InGrabReach()
    {
        Vector3 d = player.position - transform.position; d.y = 0f;
        return d.magnitude <= grabDistance && player.position.y - transform.position.y <= grabMaxHeight;
    }

    // ------------------------------------------------------------ grab
    void Grab()
    {
        state = State.Grabbed;
        if (agent != null && agent.enabled) agent.ResetPath();
        cc.SimpleMove(Vector3.zero);

        if (freezePlayerOnGrab)
        {
            foreach (var mb in player.GetComponentsInChildren<MonoBehaviour>()) mb.enabled = false;
            foreach (var c in player.GetComponentsInChildren<CharacterController>()) c.enabled = false;
            foreach (var rb in player.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
        }
        // Hold the rat in front of the chest.
        var hold = new GameObject("GrabPoint").transform;
        hold.SetParent(transform, false);
        hold.localPosition = new Vector3(0f, 1.1f, 0.5f);
        player.SetParent(hold, true);
        player.localPosition = Vector3.zero;

        Debug.Log("Scientist grabbed the rat!");
        onPlayerGrabbed?.Invoke(player.gameObject);
        PlayerGrabbed?.Invoke(player.gameObject);
        if (player.GetComponentInChildren<Rat>() != null || player.GetComponent<Rat>() != null)
            Invoke(nameof(KillRat), reloadDelay);          // James's Rat.Kill() reloads the scene
        else if (reloadSceneOnGrab) Invoke(nameof(Reload), reloadDelay);
    }

    void KillRat()
    {
        var rat = player.GetComponentInChildren<Rat>();
        if (rat != null) rat.Kill();
    }

    void Reload() { SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }

    // ------------------------------------------------------------ debug
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        if (path != null)
            for (int i = 0; i < path.Length; i++)
            {
                Gizmos.DrawSphere(path[i] + Vector3.up * 0.05f, 0.08f);
                if (i + 1 < path.Length) Gizmos.DrawLine(path[i], path[i + 1]);
                else if (loop && path.Length > 1) Gizmos.DrawLine(path[i], path[0]);
            }
        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Gizmos.color = state == State.Chase ? Color.red : Color.yellow;
        float half = viewAngle * 0.5f;
        Gizmos.DrawLine(eye, eye + Quaternion.Euler(0, half, 0) * transform.forward * viewDistance);
        Gizmos.DrawLine(eye, eye + Quaternion.Euler(0, -half, 0) * transform.forward * viewDistance);
    }
}
