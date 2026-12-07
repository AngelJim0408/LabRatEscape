using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

/// <summary>
/// Scientist bot: patrols random NavMesh points; if the player (rat) is inside its view cone with a clear
/// line of sight it chases, and when close enough it grabs the player.
/// Needs colliders on furniture (LabLevelGenerator adds them) and a collider on the player.
/// The player is found by the "Player" tag unless you assign it.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class ScientistAI : MonoBehaviour
{
    public Transform player;

    [Header("Movement")]
    public float walkSpeed = 0.9f;
    public float chaseSpeed = 1.5f;
    public float turnSpeed = 120f;               // degrees / second
    public float patrolPointTolerance = 0.5f;
    public float pauseAtPatrolPoint = 0.6f;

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
    float pause, lostTimer, destinationTimer;
    Vector3 lastSeen;
    Vector3 patrolTarget;
    Vector3 requestedDestination;
    bool hasRequestedDestination;
    bool hasPatrolTarget;
    NavMeshPath candidatePath;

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
        candidatePath = new NavMeshPath();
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
                if (lostTimer >= loseSightTime)
                {
                    state = State.Patrol;
                    hasPatrolTarget = false;
                }
            }
            Vector3 flat = lastSeen - transform.position; flat.y = 0f;
            if (flat.magnitude > 0.2f) FollowRoute(lastSeen, chaseSpeed);   // else stand and look around
        }
        else Patrol();
    }

    // ------------------------------------------------------------ behaviour
    void Patrol()
    {
        if (pause > 0f) { pause -= Time.deltaTime; return; }

        if (!hasPatrolTarget || HorizontalDistance(transform.position, patrolTarget) <= patrolPointTolerance)
        {
            hasPatrolTarget = TryPickRandomPatrolPoint(out patrolTarget);
            if (!hasPatrolTarget) return;
            pause = pauseAtPatrolPoint;
            return;
        }
        FollowRoute(patrolTarget, walkSpeed);
    }

    bool TryPickRandomPatrolPoint(out Vector3 point)
    {
        point = transform.position;
        if (!agent.enabled || !agent.isOnNavMesh) return false;

        NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
        if (mesh.indices == null || mesh.indices.Length < 3) return false;

        float totalArea = 0f;
        for (int i = 0; i < mesh.indices.Length; i += 3)
            totalArea += TriangleArea(mesh.vertices[mesh.indices[i]], mesh.vertices[mesh.indices[i + 1]], mesh.vertices[mesh.indices[i + 2]]);
        if (totalArea <= 0f) return false;

        for (int attempt = 0; attempt < 30; attempt++)
        {
            float pick = UnityEngine.Random.value * totalArea;
            int triangle = mesh.indices.Length - 3;
            for (int i = 0; i < mesh.indices.Length; i += 3)
            {
                pick -= TriangleArea(mesh.vertices[mesh.indices[i]], mesh.vertices[mesh.indices[i + 1]], mesh.vertices[mesh.indices[i + 2]]);
                if (pick <= 0f) { triangle = i; break; }
            }

            Vector3 a = mesh.vertices[mesh.indices[triangle]];
            Vector3 b = mesh.vertices[mesh.indices[triangle + 1]];
            Vector3 c = mesh.vertices[mesh.indices[triangle + 2]];
            float root = Mathf.Sqrt(UnityEngine.Random.value);
            float along = UnityEngine.Random.value;
            Vector3 candidate = (1f - root) * a + root * (1f - along) * b + root * along * c;

            if (HorizontalDistance(transform.position, candidate) <= patrolPointTolerance * 2f) continue;
            if (!agent.CalculatePath(candidate, candidatePath) || candidatePath.status != NavMeshPathStatus.PathComplete) continue;
            point = candidate;
            return true;
        }
        return false;
    }

    static float TriangleArea(Vector3 a, Vector3 b, Vector3 c) => Vector3.Cross(b - a, c - a).magnitude * 0.5f;

    static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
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
        var boots = GetComponent<HoverBoots>();
        hold.SetParent(boots != null && boots.Visual != null ? boots.Visual : transform, false);   // move with the floating body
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
        if (hasPatrolTarget) Gizmos.DrawSphere(patrolTarget + Vector3.up * 0.05f, 0.12f);
        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Gizmos.color = state == State.Chase ? Color.red : Color.yellow;
        float half = viewAngle * 0.5f;
        Gizmos.DrawLine(eye, eye + Quaternion.Euler(0, half, 0) * transform.forward * viewDistance);
        Gizmos.DrawLine(eye, eye + Quaternion.Euler(0, -half, 0) * transform.forward * viewDistance);
    }
}
