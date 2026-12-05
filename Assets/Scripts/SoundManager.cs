using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SoundManager : MonoBehaviour
{
    public static SoundManager Instance { get; private set; }

    [Range(0f, 1f)] public float masterVolume = 1f;
    [Range(0f, 1f)] public float musicVolume = 0.6f;
    [Range(0f, 1f)] public float sfxVolume = 0.9f;
    [Range(0f, 1f)] public float ambienceVolume = 0.45f;

    readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    AudioSource ui, sfx, music, ambience, chase;
    float musicTarget, chaseTarget;
    string musicName;

    // gameplay tracking
    GameObject player;
    CharacterController playerCC;
    bool wasGrounded = true;
    float airTime, stepTimer, scanTimer;
    bool wasCloaked, wasFast;
    int lastWarnSecond = -1, lastSpeedWarnSecond = -1;
    bool anyChasing;
    readonly List<ScientistAI> scientists = new List<ScientistAI>();
    readonly Dictionary<ScientistAI, float> sciStepTimer = new Dictionary<ScientistAI, float>();
    readonly Dictionary<Rigidbody, bool> carryState = new Dictionary<Rigidbody, bool>();
    GameUI.State lastState = (GameUI.State)(-1);

    //  startup
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("SoundManager");
        DontDestroyOnLoad(go);
        go.AddComponent<SoundManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        foreach (var c in Resources.LoadAll<AudioClip>("Audio")) clips[c.name] = c;
        if (clips.Count == 0) Debug.LogWarning("SoundManager: no sounds found in Assets/Resources/Audio");

        ui = MakeSource("UI", false, true);          // keeps playing on menus 
        sfx = MakeSource("SFX", false, false);
        music = MakeSource("Music", true, true);
        ambience = MakeSource("Ambience", true, false);
        chase = MakeSource("Chase", true, false);

        RatInvisibility.Activated += OnCheese;
        RatSpeedBoost.Activated += OnSpeedCheese;
        RatRottenSlow.Activated += OnRottenCheese;
        ScientistAI.PlayerGrabbed += OnGrabbed;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        RatInvisibility.Activated -= OnCheese;
        RatSpeedBoost.Activated -= OnSpeedCheese;
        RatRottenSlow.Activated -= OnRottenCheese;
        ScientistAI.PlayerGrabbed -= OnGrabbed;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void OnSceneLoaded(Scene s, LoadSceneMode m)
    {
        if (this == null) return;     
        ResetScene();
    }

    AudioSource MakeSource(string name, bool loop, bool ignorePause)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = loop;
        s.spatialBlend = 0f;
        s.ignoreListenerPause = ignorePause;
        return s;
    }

    void ResetScene()
    {
        player = null; playerCC = null;
        scientists.Clear(); sciStepTimer.Clear(); carryState.Clear();
        wasCloaked = false; anyChasing = false; chaseTarget = 0f; chase.volume = 0f; chase.Stop();
        lastWarnSecond = -1; wasFast = false; lastSpeedWarnSecond = -1;
        lastState = (GameUI.State)(-1);
    }

    //  public API
    public static void UI(string name, float volume = 1f)
    {
        if (Instance == null) return;
        var c = Instance.Get(name);
        if (c != null) Instance.ui.PlayOneShot(c, volume * Instance.sfxVolume * Instance.masterVolume);
    }

    
    public static void Play(string name, float volume = 1f)
    {
        if (Instance == null) return;
        var c = Instance.Get(name);
        if (c == null) return;
        Instance.sfx.pitch = Random.Range(0.94f, 1.06f);
        Instance.sfx.PlayOneShot(c, volume * Instance.sfxVolume * Instance.masterVolume);
    }

    AudioClip Get(string name)
    {
        if (clips.TryGetValue(name, out var c)) return c;
        var list = new List<AudioClip>();
        for (int i = 1; clips.TryGetValue(name + "_" + i, out var v); i++) list.Add(v);
        return list.Count > 0 ? list[Random.Range(0, list.Count)] : null;
    }

    void SetMusic(string name, float volume)
    {
        musicTarget = volume;
        if (name == musicName) return;
        musicName = name;
        var c = name != null ? Get(name) : null;
        if (c == null) { musicTarget = 0f; return; }
        music.clip = c;
        music.volume = 0f;
        music.Play();
    }

    //  per frame
    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        var gs = GameUI.Instance != null ? GameUI.Instance.CurrentState : GameUI.State.Playing;
        if (gs != lastState) OnStateChanged(gs);

        if (gs == GameUI.State.Playing) TrackGameplay(Time.deltaTime);

        music.volume = Mathf.MoveTowards(music.volume, musicTarget * musicVolume * masterVolume, dt * 0.8f);
        if (musicTarget <= 0f && music.volume <= 0.001f && music.isPlaying) { music.Stop(); musicName = null; }
        chase.volume = Mathf.MoveTowards(chase.volume, chaseTarget * musicVolume * masterVolume, dt * 0.7f);
        ambience.volume = ambienceVolume * masterVolume;
    }

    void OnStateChanged(GameUI.State s)
    {
        var prev = lastState;
        lastState = s;
        switch (s)
        {
            case GameUI.State.Title:
                SetMusic("music_title", 0.9f);
                break;
            case GameUI.State.Briefing:
                SetMusic("music_title", 0.5f);
                break;
            case GameUI.State.Playing:
                SetMusic(null, 0f);
                if (prev == GameUI.State.Briefing) UI("ui_start", 0.8f);
                var amb = Get("amb_lab_hum");
                if (amb != null && ambience.clip != amb) { ambience.clip = amb; }
                if (!ambience.isPlaying && ambience.clip != null) ambience.Play();
                break;
            case GameUI.State.Caught:
                chaseTarget = 0f;
                UI("caught_alarm", 0.9f);
                break;
            case GameUI.State.Escaped:
                chaseTarget = 0f;
                UI("escape_jingle", 1f);
                break;
        }
    }

    void TrackGameplay(float dt)
    {
        // rat movement
        if (player == null)
        {
            player = GameObject.FindWithTag("Player");
            playerCC = player != null ? player.GetComponent<CharacterController>() : null;
        }
        if (playerCC != null && playerCC.enabled)
        {
            bool grounded = playerCC.isGrounded;
            Vector3 v = playerCC.velocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            if (grounded && speed > 0.05f)
            {
                stepTimer -= dt;
                if (stepTimer <= 0f) { Play("rat_step", 0.35f); stepTimer = Mathf.Lerp(0.22f, 0.12f, Mathf.Clamp01(speed / 1.5f)); }
            }
            else stepTimer = 0f;

            if (wasGrounded && !grounded && v.y > 0.3f) Play("rat_jump", 0.5f);
            if (!grounded) airTime += dt;
            if (!wasGrounded && grounded) { if (airTime > 0.25f) Play("rat_land", 0.55f); airTime = 0f; }
            wasGrounded = grounded;
        }

        //  invisibility
        bool cloaked = RatInvisibility.Active;
        if (wasCloaked && !cloaked) Play("cloak_off", 0.8f);
        if (cloaked)
        {
            int sec = Mathf.CeilToInt(RatInvisibility.Remaining);
            if (sec <= 3 && sec != lastWarnSecond && sec > 0) { Play("cloak_warn", 0.7f); lastWarnSecond = sec; }
        }
        else lastWarnSecond = -1;
        wasCloaked = cloaked;

        //  speed boost (orange cheese) - same sounds as the cloak
        bool fast = RatSpeedBoost.Active;
        if (wasFast && !fast) Play("cloak_off", 0.8f);
        if (fast)
        {
            int sec = Mathf.CeilToInt(RatSpeedBoost.Remaining);
            if (sec <= 3 && sec != lastSpeedWarnSecond && sec > 0) { Play("cloak_warn", 0.7f); lastSpeedWarnSecond = sec; }
        }
        else lastSpeedWarnSecond = -1;
        wasFast = fast;

        //  refresh scientists / carryable items now and then 
        scanTimer -= dt;
        if (scanTimer <= 0f)
        {
            scanTimer = 1f;
            foreach (var s in FindObjectsByType<ScientistAI>(FindObjectsSortMode.None))
                if (!scientists.Contains(s)) { scientists.Add(s); AddStepSource(s); }
            foreach (var c in FindObjectsByType<CarryableObject>(FindObjectsSortMode.None))
            {
                var rb = c.GetComponent<Rigidbody>();
                if (rb != null && !carryState.ContainsKey(rb)) carryState[rb] = rb.isKinematic;
            }
        }

        //  pick up / drop 
        var changed = new List<Rigidbody>();
        foreach (var kv in carryState)
            if (kv.Key != null && kv.Key.isKinematic != kv.Value) changed.Add(kv.Key);
        foreach (var rb in changed)
        {
            Play(rb.isKinematic ? "pickup" : "drop", 0.7f);
            carryState[rb] = rb.isKinematic;
        }

        //  scientists: 3D rocket-boot thrusters + spotted alert + chase music
        bool chasing = false;
        foreach (var s in scientists)
        {
            if (s == null) continue;
            if (s.IsChasing) chasing = true;
            var cc = s.GetComponent<CharacterController>();
            if (cc == null) continue;
            Vector3 v = cc.velocity;
            float speed = new Vector2(v.x, v.z).magnitude;

            // Hover boots: a looping thruster roar that gets louder and higher as he speeds up.
            var thr = s.GetComponent<AudioSource>();
            if (thr != null && thr.loop && thr.clip != null)
            {
                float k = Mathf.Clamp01(speed / 1.5f);
                float targetVol = (0.35f + 0.65f * k) * sfxVolume * masterVolume * 0.8f;
                float targetPitch = 0.88f + 0.22f * k + (s.IsChasing ? 0.08f : 0f);
                thr.volume = Mathf.MoveTowards(thr.volume, targetVol, dt * 2f);
                thr.pitch = Mathf.MoveTowards(thr.pitch, targetPitch, dt * 0.8f);
                if (!thr.isPlaying) thr.Play();
                continue;
            }

            sciStepTimer.TryGetValue(s, out float t);
            if (speed > 0.15f)
            {
                t -= dt;
                if (t <= 0f)
                {
                    var src = s.GetComponent<AudioSource>();
                    var clip = Get("sci_step");
                    if (src != null && clip != null) { src.pitch = Random.Range(0.92f, 1.05f); src.PlayOneShot(clip, sfxVolume * masterVolume); }
                    t = s.IsChasing ? 0.36f : 0.55f;
                }
            }
            else t = 0f;
            sciStepTimer[s] = t;
        }
        if (chasing && !anyChasing)
        {
            Play("sci_alert", 0.9f);
            var c = Get("chase_loop");
            if (c != null && (chase.clip != c || !chase.isPlaying)) { chase.clip = c; chase.volume = 0f; chase.Play(); }
        }
        chaseTarget = chasing ? 0.8f : 0f;
        anyChasing = chasing;
    }

    void AddStepSource(ScientistAI s)
    {
        if (s.GetComponent<AudioSource>() != null) return;
        var src = s.gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;                  // 3D: louder when he's close, panned left/right
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 1f;
        src.maxDistance = 14f;
        src.dopplerLevel = 0f;
        var thruster = Get("sci_thruster");   // rocket boots hum instead of footsteps
        if (thruster != null)
        {
            src.clip = thruster;
            src.loop = true;
            src.volume = 0f;
            src.Play();
            src.time = Random.Range(0f, thruster.length * 0.9f);   // several scientists don't hum in sync
        }
    }

    //  events
    void OnCheese(float seconds)
    {
        Play("cheese_eat", 0.9f);
        CancelInvoke(nameof(CloakOn));
        Invoke(nameof(CloakOn), 0.25f);
        lastWarnSecond = -1;
    }

    void CloakOn() => Play("cloak_on", 0.8f);

    void OnRottenCheese(float seconds)
    {
        Play("cheese_eat", 0.9f);
        CancelInvoke(nameof(RottenSting));
        Invoke(nameof(RottenSting), 0.2f);
    }

    void RottenSting() => Play("rotten_cheese", 0.9f);   // sad "wah wah wah waaah"

    void OnSpeedCheese(float seconds)
    {
        Play("cheese_eat", 0.9f);
        CancelInvoke(nameof(CloakOn));
        Invoke(nameof(CloakOn), 0.25f);
        lastSpeedWarnSecond = -1;
    }

    void OnGrabbed(GameObject p)
    {
        Play("grab", 1f);
        chaseTarget = 0f;
    }
}
