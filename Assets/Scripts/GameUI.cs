using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

public class GameUI : MonoBehaviour
{
    public static GameUI Instance { get; private set; }

    public enum State { Title, Briefing, Playing, Caught, Escaped }
    State state;
    public State CurrentState => state;

    static bool showTitleNext = true;     // false after Retry / New lab, so you go straight to the briefing

    //  theme
    static readonly Color Cyan  = new Color(0.30f, 0.95f, 1.00f);
    static readonly Color Red   = new Color(1.00f, 0.25f, 0.28f);
    static readonly Color Green = new Color(0.35f, 1.00f, 0.60f);
    static readonly Color Amber = new Color(1.00f, 0.72f, 0.22f);
    static readonly Color Cheese = new Color(1.00f, 0.86f, 0.30f);
    static readonly Color Orange = new Color(1.00f, 0.50f, 0.10f);   // speed cheese
    static readonly Color Rotten = new Color(0.45f, 0.90f, 0.25f);   // rotten cheese
    static readonly Color Dim   = new Color(0.60f, 0.72f, 0.80f);
    static readonly Color Deep  = new Color(0.01f, 0.03f, 0.06f, 0.94f);
    public static Color CarryDropColor => Cyan;

    readonly List<Behaviour> frozen = new List<Behaviour>();   
    Font font;
    Canvas canvas;
    GameObject titleScreen, briefScreen, caughtScreen, escapedScreen, hud;
    Text titleText, titlePrompt, liveText, briefPrompt, caughtTitle, caughtTime, escapedTime, hudTime;
    readonly List<Text> briefLines = new List<Text>();
    readonly List<string> briefStrings = new List<string>();
    readonly List<RawImage> scanlines = new List<RawImage>();
    RectTransform caughtTitleRT;
    Image caughtFlash;
    Texture2D gridTex, scanTex, vignetteTex;
    float playTime, stateTime;

    // cheese / invisibility HUD
    RectTransform cloakBox, cloakFill, popup;
    Image cloakFillImg, cloakEdge;
    Text cloakTime, popupSub, popupTitle, popupHeader, cheesePrompt;
    RectTransform speedBox, speedFill, slowBox, slowFill;
    Text speedTime, slowTime;
    RawImage cloakVignette;
    CanvasGroup popupGroup, offlineGroup;
    float popupTimer = -1f, offlineTimer = -1f;
    bool wasCloaked;

    // grab / drop prompt
    RectTransform grabBox;
    Text grabPrompt;
    Image grabEdge;
    CarryableObject[] carryables;
    float carryScan;
    bool briefReady;

    //  startup
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("GameUI");
        DontDestroyOnLoad(go);
        go.AddComponent<GameUI>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        font = Font.CreateDynamicFontFromOSFont(new[] { "Menlo", "Consolas", "DejaVu Sans Mono", "Courier New" }, 32);
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        MakeTextures();
        BuildCanvas();
        BuildTitle();
        BuildBriefing();
        BuildCaught();
        BuildEscaped();
        BuildHud();
        foreach (var s in scanlines) s.transform.SetAsLastSibling();   // scanlines over everything
        SceneManager.sceneLoaded += OnSceneLoaded;
        RatInvisibility.Activated += OnCloak;
        RatSpeedBoost.Activated += OnSpeed;
        RatRottenSlow.Activated += OnRotten;
    }

    void Start() => BeginScene();

    void OnDestroy()
    {
        if (Instance == this) { Instance = null; SceneManager.sceneLoaded -= OnSceneLoaded; RatInvisibility.Activated -= OnCloak; RatSpeedBoost.Activated -= OnSpeed; RatRottenSlow.Activated -= OnRotten; Time.timeScale = 1f; }
    }

    void OnSceneLoaded(Scene s, LoadSceneMode m) => BeginScene();

    void BeginScene()
    {
        EnsureEventSystem();
        frozen.Clear();
        carryables = null;
        carryScan = 0f;
        playTime = 0f;
        popupTimer = offlineTimer = -1f;
        popupGroup.alpha = offlineGroup.alpha = 0f;
        wasCloaked = false;
        if (showTitleNext) ShowTitle(); else ShowBriefing();
    }

    //  called by Rat.cs
    public void ShowCaught()
    {
        if (state != State.Playing) return;
        caughtTime.text = "TIME AT LARGE  " + FormatTime(playTime);
        SetState(State.Caught);
    }

    public void ShowEscaped()
    {
        if (state != State.Playing) return;
        escapedTime.text = "ESCAPE TIME  " + FormatTime(playTime);
        SetState(State.Escaped);
    }

    
    void ShowTitle() => SetState(State.Title);

    void ShowBriefing()
    {
        SetState(State.Briefing);
        StartCoroutine(TypeBriefing());
    }

    void StartPlaying()
    {
        SetState(State.Playing);
        foreach (var b in frozen) if (b != null) b.enabled = true;
        frozen.Clear();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Retry() { showTitleNext = false; Reload(); }
    void MainMenu() { showTitleNext = true; Reload(); }

    void Reload()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void SetState(State s)
    {
        StopAllCoroutines();
        state = s;
        stateTime = 0f;
        titleScreen.SetActive(s == State.Title);
        briefScreen.SetActive(s == State.Briefing);
        caughtScreen.SetActive(s == State.Caught);
        escapedScreen.SetActive(s == State.Escaped);
        hud.SetActive(s == State.Playing);
        Time.timeScale = s == State.Playing ? 1f : 0f;
        AudioListener.pause = s != State.Playing;
        EventSystem.current?.SetSelectedGameObject(null);
        var open = s == State.Title ? titleScreen : s == State.Caught ? caughtScreen : s == State.Escaped ? escapedScreen : null;
        if (open != null) StartCoroutine(OpenAnim(open.transform.Find("Panel") as RectTransform));
    }

    //  per frame
    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        stateTime += dt;

        foreach (var s in scanlines)
            if (s.isActiveAndEnabled) { var uv = s.uvRect; uv.y = (uv.y - dt * 0.6f) % 1f; s.uvRect = uv; }

        if (state != State.Playing)
        {
            // Keep the player frozen and the mouse free while a screen is up.
            var player = GameObject.FindWithTag("Player");
            if (player != null)
                foreach (var mb in player.GetComponentsInChildren<MonoBehaviour>())
                    if (mb.enabled && !(mb is Rat)) { mb.enabled = false; frozen.Add(mb); }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        switch (state)
        {
            case State.Title:
                Flicker(titleText, Cyan);
                Blink(titlePrompt, 1.1f);
                liveText.color = new Color(Red.r, Red.g, Red.b, Mathf.Repeat(stateTime, 1f) < 0.6f ? 1f : 0.15f);
                if (Pressed(Key.Enter) || Pressed(Key.NumpadEnter) || Pressed(Key.Space)) { SoundManager.UI("ui_click"); ShowBriefing(); }
                break;

            case State.Briefing:
                if (briefReady) Blink(briefPrompt, 1.1f);
                if (stateTime > 0.4f && (AnyKey() || Clicked()))
                {
                    if (briefReady) StartPlaying();
                    else SkipTyping();
                }
                if (briefReady && stateTime > 9f) StartPlaying();   // don't wait forever
                break;

            case State.Playing:
                playTime += Time.deltaTime;
                hudTime.text = "T+ " + FormatTime(playTime);
                UpdateCloakHud(Time.deltaTime);
                UpdateGrabHud(Time.deltaTime);
                break;

            case State.Caught:
                caughtFlash.color = new Color(Red.r, Red.g, Red.b, 0.10f + 0.08f * Mathf.Sin(stateTime * 5f));
                // occasional glitch jolt on the title
                caughtTitleRT.anchoredPosition = new Vector2(Random.value < 0.06f ? Random.Range(-14f, 14f) : 0f, 150f);
                Flicker(caughtTitle, Red);
                if (Pressed(Key.R) || Pressed(Key.Enter)) { SoundManager.UI("ui_click"); Retry(); }
                if (Pressed(Key.M)) { SoundManager.UI("ui_click"); MainMenu(); }
                break;

            case State.Escaped:
                if (Pressed(Key.R) || Pressed(Key.Enter)) { SoundManager.UI("ui_click"); Retry(); }
                if (Pressed(Key.M)) { SoundManager.UI("ui_click"); MainMenu(); }
                break;
        }
    }

    static string FormatTime(float t) => $"{(int)(t / 60f):00}:{(int)(t % 60f):00}";

    void Flicker(Text t, Color c)
    {
        float a = Random.value < 0.03f ? 0.35f : 0.92f + 0.08f * Mathf.Sin(stateTime * 30f);
        t.color = new Color(c.r, c.g, c.b, a);
    }

    void Blink(Text t, float period)
    {
        var c = t.color;
        c.a = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(stateTime * Mathf.PI / period));
        t.color = c;
    }

    IEnumerator OpenAnim(RectTransform panel)
    {
        if (panel == null) yield break;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.25f)
        {
            float e = 1f - Mathf.Pow(1f - t, 3f);
            panel.localScale = new Vector3(1f, Mathf.Max(0.02f, e), 1f);
            yield return null;
        }
        panel.localScale = Vector3.one;
    }

    IEnumerator TypeBriefing()
    {
        briefReady = false;
        briefPrompt.color = new Color(Dim.r, Dim.g, Dim.b, 0f);
        foreach (var l in briefLines) l.text = "";
        yield return OpenAnim(briefScreen.transform.Find("Panel") as RectTransform);
        for (int i = 0; i < briefLines.Count; i++)
        {
            string full = briefStrings[i];
            for (int c = 1; c <= full.Length; c++)
            {
                briefLines[i].text = full.Substring(0, c);
                if (c % 2 == 0 && full[c - 1] != ' ') SoundManager.UI("ui_type", 0.5f);
                yield return new WaitForSecondsRealtime(0.022f);
            }
            yield return new WaitForSecondsRealtime(0.25f);
        }
        briefReady = true;
        stateTime = 0f;
    }

    void SkipTyping()
    {
        StopAllCoroutines();
        for (int i = 0; i < briefLines.Count; i++) briefLines[i].text = briefStrings[i];
        briefScreen.transform.Find("Panel").localScale = Vector3.one;
        briefReady = true;
        stateTime = 0f;
    }

    //  input
#if ENABLE_INPUT_SYSTEM
    static bool Pressed(Key k) => Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;
    static bool AnyKey() => Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
    static bool Clicked() => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
    enum Key { Enter, NumpadEnter, Space, R, M }
    static bool Pressed(Key k)
    {
        switch (k)
        {
            case Key.Enter: return Input.GetKeyDown(KeyCode.Return);
            case Key.NumpadEnter: return Input.GetKeyDown(KeyCode.KeypadEnter);
            case Key.Space: return Input.GetKeyDown(KeyCode.Space);
            case Key.R: return Input.GetKeyDown(KeyCode.R);
            default: return Input.GetKeyDown(KeyCode.M);
        }
    }
    static bool AnyKey() => Input.anyKeyDown && !Input.GetMouseButtonDown(0);
    static bool Clicked() => Input.GetMouseButtonDown(0);
#endif

    void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindFirstObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem");
        es.transform.SetParent(transform, false);
        es.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
        es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
#else
        es.AddComponent<StandaloneInputModule>();
#endif
    }

    //  screens
    void BuildTitle()
    {
        titleScreen = Layer("TitleScreen", Cyan, 0.97f);
        var t = titleScreen.transform;

        TopBar(t, "BIOLAB-7 // SUBJECT CONTAINMENT TERMINAL", Cyan);
        liveText = Label(t, "Live", "REC  LIVE FEED", 22, Red, new Vector2(-40f, -34f), TextAnchor.MiddleRight, new Vector2(1f, 1f));

        var p = Panel(t, new Vector2(1200f, 600f), Cyan);
        Label(p, "Tag", "PROJECT // CLASSIFIED", 24, Dim, new Vector2(0f, 210f));
        titleText = Label(p, "Title", "LAB RAT ESCAPE", 118, Cyan, new Vector2(0f, 120f), TextAnchor.MiddleCenter, default, FontStyle.Bold);
        Glow(titleText, Cyan);
        Label(p, "Sub", "SUBJECT #0408  //  STATUS: CONTAINED", 26, Dim, new Vector2(0f, 30f));
        Divider(p, new Vector2(0f, -10f), 760f, Cyan);
        titlePrompt = Label(p, "Prompt", "[ PRESS ENTER TO BEGIN ]", 30, Cyan, new Vector2(0f, -70f));
        MakeButton(p, "START", Cyan, new Vector2(-200f, -170f), ShowBriefing);
        MakeButton(p, "QUIT", Dim, new Vector2(200f, -170f), Quit);

        Label(t, "Controls", "WASD MOVE    SPACE JUMP    MOUSE LOOK    E PICK UP / DROP    Q EAT CHEESE",
              22, Dim, new Vector2(0f, 60f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f));
    }

    void BuildBriefing()
    {
        briefScreen = Layer("BriefingScreen", Cyan, 0.9f);
        var t = briefScreen.transform;
        TopBar(t, "INCOMING TRANSMISSION // CHANNEL 07", Cyan);

        var p = Panel(t, new Vector2(1100f, 520f), Cyan);
        Label(p, "Header", "MISSION BRIEFING", 26, Dim, new Vector2(0f, 205f));
        Divider(p, new Vector2(0f, 175f), 1000f, Cyan);

        AddBriefLine(p, "> CONTAINMENT BREACH DETECTED IN SECTOR 7", 28, Dim, 120f, FontStyle.Normal);
        AddBriefLine(p, "> PRIMARY OBJECTIVE:", 28, Dim, 70f, FontStyle.Normal);
        AddBriefLine(p, "FIND THE VENT TO ESCAPE", 64, Cyan, 0f, FontStyle.Bold);
        Glow(briefLines[briefLines.Count - 1], Cyan);
        AddBriefLine(p, "> AVOID THE SCIENTISTS.  EAT CHEESE [Q] FOR POWERUPS.", 24, Dim, -72f, FontStyle.Normal);
        AddBriefLine(p, "> GRAB BOXES [E] AND STACK THEM TO CLIMB HIGHER.", 24, Dim, -112f, FontStyle.Normal);

        briefPrompt = Label(p, "Prompt", "[ PRESS ANY KEY TO START ]", 26, Dim, new Vector2(0f, -200f));
    }

    void AddBriefLine(RectTransform p, string s, int size, Color c, float y, FontStyle style)
    {
        var line = Label(p, "Line" + briefLines.Count, "", size, c, new Vector2(0f, y), TextAnchor.MiddleCenter, default, style);
        briefLines.Add(line);
        briefStrings.Add(s);
    }

    void BuildCaught()
    {
        caughtScreen = Layer("CaughtScreen", Red, 0.9f);
        var t = caughtScreen.transform;
        caughtFlash = Img(t, "RedFlash", new Color(Red.r, Red.g, Red.b, 0.12f));
        Stretch(caughtFlash.rectTransform);
        caughtFlash.transform.SetSiblingIndex(1);
        TopBar(t, "SECURITY ALERT // SUBJECT RECOVERED", Red);

        var p = Panel(t, new Vector2(1150f, 560f), Red);
        Label(p, "Header", "[ ALERT ]   CONTAINMENT RESTORED", 26, Red, new Vector2(0f, 230f));
        caughtTitle = Label(p, "Title", "SPECIMEN RECAPTURED", 92, Red, new Vector2(0f, 150f), TextAnchor.MiddleCenter, default, FontStyle.Bold);
        caughtTitleRT = caughtTitle.rectTransform;
        Glow(caughtTitle, Red);
        Label(p, "Sub", "The scientist caught you. Returning subject to its cage...", 28, Dim, new Vector2(0f, 60f));
        Divider(p, new Vector2(0f, 15f), 900f, Red);
        caughtTime = Label(p, "Time", "TIME AT LARGE  00:00", 30, Color.white, new Vector2(0f, -40f));
        MakeButton(p, "RETRY  [R]", Red, new Vector2(-200f, -170f), Retry);
        MakeButton(p, "MAIN MENU  [M]", Dim, new Vector2(200f, -170f), MainMenu);
    }

    void BuildEscaped()
    {
        escapedScreen = Layer("EscapedScreen", Green, 0.9f);
        var t = escapedScreen.transform;
        TopBar(t, "FACILITY ALERT // SUBJECT MISSING", Green);

        var p = Panel(t, new Vector2(1150f, 560f), Green);
        Label(p, "Header", "[ VENTILATION SHAFT 04 ]   EXIT CONFIRMED", 26, Green, new Vector2(0f, 230f));
        var title = Label(p, "Title", "ESCAPE SUCCESSFUL", 96, Green, new Vector2(0f, 150f), TextAnchor.MiddleCenter, default, FontStyle.Bold);
        Glow(title, Green);
        Label(p, "Sub", "Subject #0408 has left the facility through the vents.", 28, Dim, new Vector2(0f, 60f));
        Divider(p, new Vector2(0f, 15f), 900f, Green);
        escapedTime = Label(p, "Time", "ESCAPE TIME  00:00", 30, Color.white, new Vector2(0f, -40f));
        MakeButton(p, "NEW LAB  [R]", Green, new Vector2(-200f, -170f), Retry);
        MakeButton(p, "MAIN MENU  [M]", Dim, new Vector2(200f, -170f), MainMenu);
    }

    void BuildHud()
    {
        hud = new GameObject("HUD", typeof(RectTransform));
        hud.transform.SetParent(canvas.transform, false);
        Stretch((RectTransform)hud.transform);
        var box = NewRect("Objective", hud.transform);
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(0f, 1f);
        box.anchoredPosition = new Vector2(30f, -30f);
        box.sizeDelta = new Vector2(430f, 86f);
        Img(box, "Bg", new Color(0f, 0.02f, 0.05f, 0.55f)).rectTransform.Fill();
        Img(box, "Edge", Cyan).rectTransform.Set(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(4f, 0f), new Vector2(0f, 0.5f));
        Label(box, "Obj", "OBJECTIVE // FIND THE VENT", 22, Cyan, new Vector2(20f, -26f), TextAnchor.MiddleLeft, new Vector2(0f, 1f));
        hudTime = Label(box, "Time", "T+ 00:00", 20, Dim, new Vector2(20f, -60f), TextAnchor.MiddleLeft, new Vector2(0f, 1f));
        BuildCloakHud();
        BuildGrabHud();
    }

    //  grab / drop prompt
    void BuildGrabHud()
    {
        grabBox = NewRect("GrabPrompt", hud.transform);
        grabBox.anchoredPosition = new Vector2(0f, -215f);
        grabBox.sizeDelta = new Vector2(420f, 54f);
        Img(grabBox, "Bg", new Color(0f, 0.02f, 0.05f, 0.6f)).rectTransform.Fill();
        grabEdge = Img(grabBox, "Edge", Green);
        grabEdge.rectTransform.Set(new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2f), new Vector2(0.5f, 0f));
        grabPrompt = Label(grabBox, "Text", "[E]  GRAB", 26, Green, Vector2.zero);
        grabBox.gameObject.SetActive(false);
    }

    // Shows "[E] GRAB <item>" 
    // and "[E] DROP <item>" while carrying 
    void UpdateGrabHud(float dt)
    {
        carryScan -= dt;
        if (carryScan <= 0f || carryables == null)
        {
            carryables = FindObjectsByType<CarryableObject>(FindObjectsSortMode.None);
            carryScan = 0.5f;
        }

        string text = null;
        Color c = Green;
        var player = GameObject.FindWithTag("Player");
        if (player != null)
        {
            Vector3 pp = player.transform.position;
            CarryableObject held = null, near = null;
            float best = float.MaxValue;
            foreach (var co in carryables)
            {
                if (co == null) continue;
                var rb = co.GetComponent<Rigidbody>();
                if (rb != null && rb.isKinematic) { held = co; break; }
                foreach (var col in co.GetComponents<Collider>())
                {
                    if (!col.isTrigger || !col.enabled) continue;
                    float d = col.bounds.SqrDistance(pp);              // 0 when the rat is inside the pick-up zone
                    if (d < 0.15f * 0.15f && d < best) { best = d; near = co; }
                }
            }
            if (held != null) { text = "[E]  DROP " + Pretty(held.name); c = Cyan; }
            else if (near != null) text = "[E]  GRAB " + Pretty(near.name);
        }

        grabBox.gameObject.SetActive(text != null);
        if (text == null) return;
        grabPrompt.text = text;
        grabPrompt.color = c;
        grabEdge.color = c;
        grabBox.sizeDelta = new Vector2(Mathf.Max(330f, grabPrompt.preferredWidth + 70f), 54f);
    }

    // "WoodenCrate(Clone)" -> "WOODEN CRATE"
    static string Pretty(string n)
    {
        n = n.Replace("(Clone)", "").Trim();
        return Regex.Replace(n, "(?<=[a-z])(?=[A-Z])", " ").ToUpperInvariant();
    }

    //  cheese / invisibility HUD
    void BuildCloakHud()
    {
        var h = hud.transform;

        // cyan glow around the screen edges while invisible
        cloakVignette = Raw(h, "CloakVignette", vignetteTex, new Color(Cyan.r, Cyan.g, Cyan.b, 0f));
        cloakVignette.transform.SetAsFirstSibling();

        // timer box under the objective
        cloakBox = NewRect("CloakTimer", h);
        cloakBox.anchorMin = cloakBox.anchorMax = cloakBox.pivot = new Vector2(0f, 1f);
        cloakBox.anchoredPosition = new Vector2(30f, -130f);
        cloakBox.sizeDelta = new Vector2(430f, 84f);
        Img(cloakBox, "Bg", new Color(0f, 0.02f, 0.05f, 0.55f)).rectTransform.Fill();
        cloakEdge = Img(cloakBox, "Edge", Cyan);
        cloakEdge.rectTransform.Set(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(4f, 0f), new Vector2(0f, 0.5f));
        Label(cloakBox, "Label", "CLOAK // INVISIBLE", 22, Cyan, new Vector2(20f, -24f), TextAnchor.MiddleLeft, new Vector2(0f, 1f));
        cloakTime = Label(cloakBox, "Time", "30.0s", 24, Cyan, new Vector2(-18f, -24f), TextAnchor.MiddleRight, new Vector2(1f, 1f), FontStyle.Bold);
        var barBg = Img(cloakBox, "BarBg", new Color(Cyan.r, Cyan.g, Cyan.b, 0.15f)).rectTransform;
        barBg.anchorMin = new Vector2(0f, 0f); barBg.anchorMax = new Vector2(1f, 0f); barBg.pivot = new Vector2(0.5f, 0f);
        barBg.offsetMin = new Vector2(20f, 16f); barBg.offsetMax = new Vector2(-18f, 28f);
        cloakFillImg = Img(barBg, "Fill", Cyan);
        cloakFill = cloakFillImg.rectTransform;
        cloakFill.anchorMin = Vector2.zero; cloakFill.anchorMax = Vector2.one;
        cloakFill.offsetMin = cloakFill.offsetMax = Vector2.zero;
        cloakBox.gameObject.SetActive(false);

        // "power-up" popup
        popup = Panel(h, new Vector2(720f, 170f), Cyan);
        popup.name = "PowerUpPopup";
        popup.anchoredPosition = new Vector2(0f, 250f);
        popupGroup = popup.gameObject.AddComponent<CanvasGroup>();
        popupGroup.alpha = 0f;
        popupGroup.blocksRaycasts = false;
        popupHeader = Label(popup, "Header", "[ POWER-UP ACQUIRED ]", 22, Cheese, new Vector2(0f, 52f));
        var title = Label(popup, "Title", "CHEESE CLOAK ENGAGED", 46, Cyan, new Vector2(0f, 2f), TextAnchor.MiddleCenter, default, FontStyle.Bold);
        Glow(title, Cyan);
        popupTitle = title;
        popupSub = Label(popup, "Sub", "Scientists can't see you for 30 seconds", 22, Dim, new Vector2(0f, -50f));

        // "cloak offline" warning when it runs out
        var off = NewRect("CloakOffline", h);
        off.anchoredPosition = new Vector2(0f, 250f);
        off.sizeDelta = new Vector2(900f, 80f);
        offlineGroup = off.gameObject.AddComponent<CanvasGroup>();
        offlineGroup.alpha = 0f;
        offlineGroup.blocksRaycasts = false;
        var offText = Label(off, "Text", "CLOAK OFFLINE // YOU ARE VISIBLE", 40, Red, Vector2.zero, TextAnchor.MiddleCenter, default, FontStyle.Bold);
        Glow(offText, Red);

        // "[Q] eat cheese" prompt 
        var prompt = NewRect("CheesePrompt", h);
        prompt.anchoredPosition = new Vector2(0f, -150f);
        prompt.sizeDelta = new Vector2(420f, 54f);
        Img(prompt, "Bg", new Color(0f, 0.02f, 0.05f, 0.6f)).rectTransform.Fill();
        Line(prompt, Cheese, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2f));
        cheesePrompt = Label(prompt, "Text", "[Q]  EAT CHEESE", 26, Cheese, Vector2.zero);
        prompt.gameObject.SetActive(false);

        // speed boost timer (orange cheese), under the cloak timer
        speedBox = NewRect("SpeedTimer", h);
        speedBox.anchorMin = speedBox.anchorMax = speedBox.pivot = new Vector2(0f, 1f);
        speedBox.anchoredPosition = new Vector2(30f, -224f);
        speedBox.sizeDelta = new Vector2(430f, 84f);
        Img(speedBox, "Bg", new Color(0.05f, 0.02f, 0f, 0.55f)).rectTransform.Fill();
        Img(speedBox, "Edge", Orange).rectTransform.Set(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(4f, 0f), new Vector2(0f, 0.5f));
        Label(speedBox, "Label", "TURBO // SPEED BOOST", 22, Orange, new Vector2(20f, -24f), TextAnchor.MiddleLeft, new Vector2(0f, 1f));
        speedTime = Label(speedBox, "Time", "2.0s", 24, Orange, new Vector2(-18f, -24f), TextAnchor.MiddleRight, new Vector2(1f, 1f), FontStyle.Bold);
        var sBarBg = Img(speedBox, "BarBg", new Color(Orange.r, Orange.g, Orange.b, 0.15f)).rectTransform;
        sBarBg.anchorMin = new Vector2(0f, 0f); sBarBg.anchorMax = new Vector2(1f, 0f); sBarBg.pivot = new Vector2(0.5f, 0f);
        sBarBg.offsetMin = new Vector2(20f, 16f); sBarBg.offsetMax = new Vector2(-18f, 28f);
        speedFill = Img(sBarBg, "Fill", Orange).rectTransform;
        speedFill.anchorMin = Vector2.zero; speedFill.anchorMax = Vector2.one;
        speedFill.offsetMin = speedFill.offsetMax = Vector2.zero;
        speedBox.gameObject.SetActive(false);

        // slowed timer (rotten cheese), under the speed timer
        slowBox = NewRect("SlowTimer", h);
        slowBox.anchorMin = slowBox.anchorMax = slowBox.pivot = new Vector2(0f, 1f);
        slowBox.anchoredPosition = new Vector2(30f, -318f);
        slowBox.sizeDelta = new Vector2(430f, 84f);
        Img(slowBox, "Bg", new Color(0.01f, 0.05f, 0f, 0.55f)).rectTransform.Fill();
        Img(slowBox, "Edge", Rotten).rectTransform.Set(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(4f, 0f), new Vector2(0f, 0.5f));
        Label(slowBox, "Label", "ROTTEN // SLOWED DOWN", 22, Rotten, new Vector2(20f, -24f), TextAnchor.MiddleLeft, new Vector2(0f, 1f));
        slowTime = Label(slowBox, "Time", "6.0s", 24, Rotten, new Vector2(-18f, -24f), TextAnchor.MiddleRight, new Vector2(1f, 1f), FontStyle.Bold);
        var rBarBg = Img(slowBox, "BarBg", new Color(Rotten.r, Rotten.g, Rotten.b, 0.15f)).rectTransform;
        rBarBg.anchorMin = new Vector2(0f, 0f); rBarBg.anchorMax = new Vector2(1f, 0f); rBarBg.pivot = new Vector2(0.5f, 0f);
        rBarBg.offsetMin = new Vector2(20f, 16f); rBarBg.offsetMax = new Vector2(-18f, 28f);
        slowFill = Img(rBarBg, "Fill", Rotten).rectTransform;
        slowFill.anchorMin = Vector2.zero; slowFill.anchorMax = Vector2.one;
        slowFill.offsetMin = slowFill.offsetMax = Vector2.zero;
        slowBox.gameObject.SetActive(false);
    }

    void SetPopupHeader(string text, Color c) { popupHeader.text = text; popupHeader.color = c; }

    void OnRotten(float seconds)
    {
        SetPopupHeader("[ WARNING: SPOILED CHEESE ]", Rotten);
        SetPopupTitle("ROTTEN CHEESE!", Rotten);
        popupSub.text = $"Yuck! You've been slowed down for {seconds:0.#} seconds";
        popupTimer = 0f;
    }

    void SetPopupTitle(string text, Color c)
    {
        popupTitle.text = text;
        popupTitle.color = c;
        var o = popupTitle.GetComponent<Outline>();
        if (o != null) o.effectColor = new Color(c.r, c.g, c.b, 0.35f);
        foreach (var sh in popupTitle.GetComponents<Shadow>())
            if (!(sh is Outline)) sh.effectColor = new Color(c.r, c.g, c.b, 0.2f);
    }

    void OnSpeed(float seconds)
    {
        SetPopupHeader("[ POWER-UP ACQUIRED ]", Cheese);
        SetPopupTitle("SPEED BOOST ENGAGED", Orange);
        popupSub.text = $"Turbo paws for {seconds:0.#} seconds - run!";
        popupTimer = 0f;
    }

    void OnCloak(float seconds)
    {
        SetPopupHeader("[ POWER-UP ACQUIRED ]", Cheese);
        SetPopupTitle("CHEESE CLOAK ENGAGED", Cyan);
        popupSub.text = $"Scientists can't see you for {Mathf.RoundToInt(seconds)} seconds";
        popupTimer = 0f;
        offlineTimer = -1f;
        offlineGroup.alpha = 0f;
    }

    void UpdateCloakHud(float dt)
    {
        bool cloaked = RatInvisibility.Active;
        cloakBox.gameObject.SetActive(cloaked);
        if (cloaked)
        {
            float rem = RatInvisibility.Remaining;
            float dur = Mathf.Max(0.01f, RatInvisibility.Duration);
            cloakFill.anchorMax = new Vector2(Mathf.Clamp01(rem / dur), 1f);
            bool warn = rem <= Mathf.Min(5f, dur * 0.3f);               // last few seconds: amber + blinking
            Color c = warn ? Amber : Cyan;
            if (warn && Mathf.Repeat(Time.time * 4f, 1f) < 0.5f) c.a = 0.35f;
            cloakFillImg.color = c;
            cloakEdge.color = c;
            cloakTime.color = c;
            cloakTime.text = rem.ToString("0.0") + "s";
            cloakVignette.color = new Color(c.r, c.g, c.b, 0.35f + 0.1f * Mathf.Sin(Time.time * 3f));
        }
        else if (RatSpeedBoost.Active)
            cloakVignette.color = new Color(Orange.r, Orange.g, Orange.b, 0.3f + 0.12f * Mathf.Sin(Time.time * 10f));
        else if (RatRottenSlow.Active)
            cloakVignette.color = new Color(Rotten.r, Rotten.g, Rotten.b, 0.3f + 0.08f * Mathf.Sin(Time.time * 2f));
        else cloakVignette.color = Color.clear;

        bool slowed = RatRottenSlow.Active;
        slowBox.gameObject.SetActive(slowed);
        if (slowed)
        {
            slowFill.anchorMax = new Vector2(Mathf.Clamp01(RatRottenSlow.Remaining / Mathf.Max(0.01f, RatRottenSlow.Duration)), 1f);
            slowTime.text = RatRottenSlow.Remaining.ToString("0.0") + "s";
        }

        bool fast = RatSpeedBoost.Active;
        speedBox.gameObject.SetActive(fast);
        if (fast)
        {
            speedFill.anchorMax = new Vector2(Mathf.Clamp01(RatSpeedBoost.Remaining / Mathf.Max(0.01f, RatSpeedBoost.Duration)), 1f);
            speedTime.text = RatSpeedBoost.Remaining.ToString("0.0") + "s";
        }

        if (wasCloaked && !cloaked) offlineTimer = 0f;
        wasCloaked = cloaked;

        // popup
        if (popupTimer >= 0f)
        {
            popupTimer += dt;
            float a = popupTimer < 0.2f ? popupTimer / 0.2f : popupTimer > 2.5f ? 1f - (popupTimer - 2.5f) / 0.5f : 1f;
            popupGroup.alpha = Mathf.Clamp01(a);
            popup.localScale = Vector3.one * (popupTimer < 0.2f ? Mathf.Lerp(1.25f, 1f, popupTimer / 0.2f) : 1f);
            if (popupTimer > 3f) { popupTimer = -1f; popupGroup.alpha = 0f; }
        }

        if (offlineTimer >= 0f)
        {
            offlineTimer += dt;
            offlineGroup.alpha = Mathf.Clamp01(1f - (offlineTimer - 1.2f) / 0.6f) * (Mathf.Repeat(offlineTimer * 3f, 1f) < 0.8f ? 1f : 0.4f);
            if (offlineTimer > 1.8f) { offlineTimer = -1f; offlineGroup.alpha = 0f; }
        }

        cheesePrompt.transform.parent.gameObject.SetActive(RatInvisibility.CheeseInRange);
        if (RatInvisibility.CheeseInRange)
        {
            bool speedCheese = RatInvisibility.CheeseInRangeKind == LevelPickup.Kind.Speed;
            cheesePrompt.text = speedCheese ? "[Q]  EAT SPEED CHEESE" : "[Q]  EAT CHEESE";
            cheesePrompt.color = speedCheese ? Orange : Cheese;
        }
    }

    //  building blocks
    void BuildCanvas()
    {
        var go = new GameObject("Canvas", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
    }

    // Full-screen layer
    GameObject Layer(string name, Color accent, float darkness)
    {
        var rt = NewRect(name, canvas.transform);
        Stretch(rt);
        Img(rt, "Fill", new Color(Deep.r, Deep.g, Deep.b, darkness)).rectTransform.Fill();
        var grid = Raw(rt, "Grid", gridTex, new Color(accent.r, accent.g, accent.b, 0.07f));
        grid.uvRect = new Rect(0f, 0f, 1920f / 64f, 1080f / 64f);
        Raw(rt, "Vignette", vignetteTex, Color.black);
        var scan = Raw(rt, "Scanlines", scanTex, new Color(0f, 0f, 0f, 0.45f));
        scan.uvRect = new Rect(0f, 0f, 1f, 1080f / 4f);
        scanlines.Add(scan);
        scan.transform.SetAsLastSibling();
        rt.gameObject.SetActive(false);
        return rt.gameObject;
    }

    void TopBar(Transform parent, string text, Color accent)
    {
        var bar = NewRect("TopBar", parent);
        bar.anchorMin = new Vector2(0f, 1f); bar.anchorMax = new Vector2(1f, 1f); bar.pivot = new Vector2(0.5f, 1f);
        bar.sizeDelta = new Vector2(0f, 68f);
        bar.anchoredPosition = Vector2.zero;
        Img(bar, "Bg", new Color(accent.r, accent.g, accent.b, 0.06f)).rectTransform.Fill();
        Img(bar, "Line", new Color(accent.r, accent.g, accent.b, 0.5f)).rectTransform.Set(Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, 2f), new Vector2(0.5f, 0f));
        Label(bar, "Text", text, 22, accent, new Vector2(40f, -34f), TextAnchor.MiddleLeft, new Vector2(0f, 1f));
        bar.SetAsLastSibling();
    }

    // Centred panel with a thin border and bright corner brackets.
    RectTransform Panel(Transform parent, Vector2 size, Color accent)
    {
        var p = NewRect("Panel", parent);
        p.sizeDelta = size;
        Img(p, "Bg", new Color(0.02f, 0.05f, 0.09f, 0.85f)).rectTransform.Fill();
        Color edge = new Color(accent.r, accent.g, accent.b, 0.25f);
        Line(p, edge, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 2f));
        Line(p, edge, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2f));
        Line(p, edge, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(2f, 0f));
        Line(p, edge, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(2f, 0f));
        for (int i = 0; i < 4; i++)
        {
            var corner = new Vector2(i % 2, i / 2);
            var h = Img(p, "CornerH", accent).rectTransform;
            h.anchorMin = h.anchorMax = h.pivot = corner; h.sizeDelta = new Vector2(56f, 5f); h.anchoredPosition = Vector2.zero;
            var v = Img(p, "CornerV", accent).rectTransform;
            v.anchorMin = v.anchorMax = v.pivot = corner; v.sizeDelta = new Vector2(5f, 56f); v.anchoredPosition = Vector2.zero;
        }
        return p;
    }

    void Line(RectTransform p, Color c, Vector2 aMin, Vector2 aMax, Vector2 size)
    {
        var r = Img(p, "Edge", c).rectTransform;
        r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = size; r.anchoredPosition = Vector2.zero;
    }

    void Divider(RectTransform p, Vector2 pos, float width, Color accent)
    {
        var r = Img(p, "Divider", new Color(accent.r, accent.g, accent.b, 0.45f)).rectTransform;
        r.sizeDelta = new Vector2(width, 2f);
        r.anchoredPosition = pos;
        var tick = Img(p, "Tick", accent).rectTransform;
        tick.sizeDelta = new Vector2(80f, 4f);
        tick.anchoredPosition = pos;
    }

    void MakeButton(RectTransform parent, string label, Color accent, Vector2 pos, UnityAction onClick)
    {
        var rt = NewRect("Button " + label, parent);
        rt.sizeDelta = new Vector2(340f, 68f);
        rt.anchoredPosition = pos;
        var bg = rt.gameObject.AddComponent<Image>();
        bg.color = accent;
        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        var cb = btn.colors;
        cb.normalColor = new Color(1f, 1f, 1f, 0.10f);
        cb.highlightedColor = new Color(1f, 1f, 1f, 0.30f);
        cb.selectedColor = new Color(1f, 1f, 1f, 0.10f);
        cb.pressedColor = new Color(1f, 1f, 1f, 0.50f);
        cb.fadeDuration = 0.08f;
        btn.colors = cb;
        btn.onClick.AddListener(() => SoundManager.UI("ui_click"));
        btn.onClick.AddListener(onClick);
        var hover = rt.gameObject.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => SoundManager.UI("ui_hover", 0.6f));
        hover.triggers.Add(enter);
        Color edge = new Color(accent.r, accent.g, accent.b, 0.8f);
        Line(rt, edge, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 2f));
        Line(rt, edge, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2f));
        Line(rt, edge, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(2f, 0f));
        Line(rt, edge, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(2f, 0f));
        var txt = Label(rt, "Label", label, 26, accent, Vector2.zero);
        txt.raycastTarget = false;
    }

    Text Label(Transform parent, string name, string text, int size, Color color, Vector2 pos,
               TextAnchor align = TextAnchor.MiddleCenter, Vector2 anchor = default, FontStyle style = FontStyle.Normal)
    {
        if (anchor == default) anchor = new Vector2(0.5f, 0.5f);
        var rt = NewRect(name, parent);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = align == TextAnchor.MiddleLeft ? new Vector2(0f, 0.5f) : align == TextAnchor.MiddleRight ? new Vector2(1f, 0.5f) : new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(1600f, size * 1.6f);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = align;
        t.text = text;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static void Glow(Text t, Color c)
    {
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(c.r, c.g, c.b, 0.35f);
        o.effectDistance = new Vector2(3f, -3f);
        var s = t.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(c.r, c.g, c.b, 0.2f);
        s.effectDistance = new Vector2(-4f, 4f);
    }

    static Image Img(Transform parent, string name, Color c)
    {
        var rt = NewRect(name, parent);
        var i = rt.gameObject.AddComponent<Image>();
        i.color = c;
        i.raycastTarget = false;
        return i;
    }

    static RawImage Raw(Transform parent, string name, Texture tex, Color c)
    {
        var rt = NewRect(name, parent);
        Stretch(rt);
        var r = rt.gameObject.AddComponent<RawImage>();
        r.texture = tex;
        r.color = c;
        r.raycastTarget = false;
        return r;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }

    void MakeTextures()
    {
        gridTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                gridTex.SetPixel(x, y, (x == 0 || y == 0) ? Color.white : (x % 16 == 0 && y % 16 == 0) ? new Color(1f, 1f, 1f, 0.6f) : Color.clear);
        gridTex.Apply();

        scanTex = new Texture2D(1, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
        scanTex.SetPixel(0, 0, Color.white); scanTex.SetPixel(0, 1, Color.clear);
        scanTex.SetPixel(0, 2, Color.clear); scanTex.SetPixel(0, 3, Color.clear);
        scanTex.Apply();

        vignetteTex = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                float dx = (x - 63.5f) / 63.5f, dy = (y - 63.5f) / 63.5f;
                float a = Mathf.SmoothStep(0f, 0.85f, Mathf.Clamp01((Mathf.Sqrt(dx * dx + dy * dy) - 0.55f) / 0.75f));
                vignetteTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        vignetteTex.Apply();
    }
}

static class RectExt
{
    public static void Fill(this RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }

    public static void Set(this RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 size, Vector2 pivot)
    {
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.pivot = pivot;
        rt.sizeDelta = size; rt.anchoredPosition = Vector2.zero;
    }
}
