// ============================================================================
// Bootstrap.cs - Entry point for GALAXY BREAKOUT (forward-flying asteroid belt
// shooter). Builds everything at runtime after any scene loads: chase camera,
// streaking starfield, scrolling lane markers, asteroids, rock trains, player.
// Owns game state (start screen, score, lives, waves, game over), the forward
// scroll speed and the per-wave DISTANCE bar + exit gate, OnGUI HUD, restart,
// camera shake/FOV kick, explosion FX (shards, shockwave, flash, arcs),
// procedural retro SFX and shared neon helpers (core + additive halo lines).
// ============================================================================
using System.Collections.Generic;
using UnityEngine;

public class Bootstrap : MonoBehaviour
{
    public const int Cols = 30, Rows = 32, PlayerRows = 8;
    public static readonly Vector3 FieldScale = new Vector3(1.2f, 1.4f, 1.2f); // wider + deeper arena

    public enum State { Start, Playing, GameOver, Win }
    public enum Snd { Shoot, Hit, Boom }

    public static Bootstrap I;
    public State state;
    public int score, lives, wave;
    public float scroll; // forward speed: everything in the world moves toward the ship at this rate (units/s)
    public Transform root;
    public Player player;
    public RockTrains trains;
    public Asteroids rocks;

    float progress;           // 0..1 distance through the current wave
    bool gateSpawned;
    float flashA;             // white screen flash
    readonly List<Transform> movers = new List<Transform>(); // scrolling one-offs (exit gates)
    readonly List<Transform> lanes = new List<Transform>();  // scrolling lane dashes (wrap around)
    class Star { public Vector3 p; public LineRenderer lr; public Color c; }
    readonly List<Star> stars = new List<Star>();

    static Material lineMat, addMat;
    static readonly Dictionary<Color, Material> solidMats = new Dictionary<Color, Material>();

    Camera cam;
    Vector3 camBase;
    Quaternion camRot;
    float camX, camRoll, fovKick;
    static Font monoFont;
    // Halo strength for Wire(); gameplay builders lower it so small shapes stay crisp.
    public static float Halo = 1f;
    // Core line thickness multiplier (gameplay objects use 2x).
    public static float Thick = 1.33f;
    public static void Gameplay(bool on) { Halo = on ? 0.9f : 1f; Thick = on ? 2f : 1.33f; }
    float shake, startTime, waveBannerTime;

    AudioSource audioSrc, chainSrc;
    int chainMult;
    float chainTime = -10f;
    AudioClip sShoot, sHit, sBoom;

    class Shard { public Transform t; public LineRenderer lr; public Vector3 v; public float spin, life, max; public Color c; }
    readonly List<Shard> shards = new List<Shard>();

    GUIStyle hud, big, small;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        lineMat = null;
        addMat = null;
        solidMats.Clear();
        new GameObject("Bootstrap").AddComponent<Bootstrap>();
    }

    void Awake()
    {
        I = this;
        SetupCamera();
        BuildStars();
        SetupAudio();
        state = State.Start; // start screen: starfield only, nothing built until Space
    }

    void SetupCamera()
    {
        cam = Camera.main;
        if (cam == null)
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            cam = go.AddComponent<Camera>();
        }
        if (Object.FindAnyObjectByType<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.orthographic = false;
        cam.fieldOfView = 65f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 600f;
        // Floor is the XY plane, "up" is -Z. Camera sits behind/above the player end, pitched 36 deg down.
        const float pitch = 27f; // chase cam: low, close, looking well ahead down the field
        Vector3 fwd = new Vector3(0f, Mathf.Cos(pitch * Mathf.Deg2Rad), Mathf.Sin(pitch * Mathf.Deg2Rad));
        camRot = Quaternion.LookRotation(fwd, Vector3.back);
        camBase = new Vector3((Cols - 1) * 0.5f * FieldScale.x, -8f, -10f);
        cam.transform.SetPositionAndRotation(camBase, camRot);

        RenderSettings.fog = false;
    }

    static float ScrollForWave(int w) => Mathf.Min(6f + 1.1f * (w - 1), 16f);
    static float WaveDistance(int w) => 280f + 30f * (w - 1); // units to the exit gate (~45s on wave 1)

    void BuildGame()
    {
        score = 0;
        lives = 3;
        wave = 1;
        scroll = ScrollForWave(wave);
        progress = 0f;
        gateSpawned = false;
        state = State.Playing;
        shards.Clear();
        movers.Clear();
        lanes.Clear();
        shake = 0f;
        startTime = waveBannerTime = Time.time;
        root = new GameObject("Game").transform;
        root.localScale = FieldScale;
        BuildLanes();

        rocks = new GameObject("Asteroids").AddComponent<Asteroids>();
        rocks.transform.SetParent(root, false);

        trains = new GameObject("RockTrains").AddComponent<RockTrains>();
        trains.transform.SetParent(root, false);

        player = new GameObject("Player").AddComponent<Player>();
        player.transform.SetParent(root, false);
        player.Build();
    }

    // Thin dashed lane markers along both edges of the belt; they scroll toward the ship (nothing is static).
    void BuildLanes()
    {
        var g = new GameObject("Lanes").transform;
        g.SetParent(root, false);
        foreach (float x in new[] { -0.8f, Cols - 0.2f })
            for (float y = -8f; y < LaneSpan - 8f; y += 3f)
            {
                var d = Wire(g, new[] { V(0f, -0.6f, 0f), V(0f, 0.6f, 0f) }, new Color(0.35f, 0.55f, 1f, 0.6f), 0.03f, false, false);
                d.transform.localPosition = V(x, y, 0.3f);
                lanes.Add(d.transform);
            }
    }
    const float LaneSpan = 48f;

    // Exit gate: a big neon ring the ship flies through as the DISTANCE bar fills.
    void BuildGate(float y)
    {
        var g = new GameObject("ExitGate").transform;
        g.SetParent(root, false);
        g.localPosition = V((Cols - 1) * 0.5f, y, 0f);
        Wire(g, Ring(40, Cols * 0.5f + 1.5f, 7f, Vector3.zero, 1), new Color(0.5f, 0.85f, 1f), 0.12f, true);
        Wire(g, Ring(36, Cols * 0.5f, 6f, Vector3.zero, 1), new Color(0.85f, 0.95f, 1f), 0.06f, true);
        movers.Add(g);
    }

    // Streaking starfield (persistent, also on the start screen): stars rush toward the camera,
    // faster each wave; streak length grows with speed.
    void BuildStars()
    {
        var go = new GameObject("Stars").transform;
        go.localScale = FieldScale; // same units as the arena
        for (int i = 0; i < 90; i++)
        {
            float b = Random.Range(0.25f, 0.7f);
            Color c = Random.value < 0.5f ? new Color(b, b, b, 1f) : new Color(b * 0.75f, b * 0.85f, b, 1f); // white / pale blue
            var w = Wire(go, new[] { Vector3.zero, Vector3.up }, c, 0.04f, false, false);
            stars.Add(new Star { p = RandomStar(Random.Range(-10f, 160f)), lr = w.GetComponent<LineRenderer>(), c = c });
        }
    }

    static Vector3 RandomStar(float y)
    {
        float z = Random.value < 0.7f ? Random.Range(-35f, -3f) : Random.Range(3f, 15f); // above / below the play plane
        return V(Random.Range(-45f, Cols + 45f), y, z);
    }

    void UpdateStars(float speed)
    {
        float len = Mathf.Clamp(speed * 0.08f, 0.3f, 4f);
        foreach (var st in stars)
        {
            st.p.y -= speed * Time.deltaTime;
            if (st.p.y < -12f) st.p = RandomStar(160f);
            st.lr.SetPosition(0, st.p);
            st.lr.SetPosition(1, st.p + V(0f, len, 0f));
            st.lr.startColor = st.c;
            st.lr.endColor = new Color(st.c.r, st.c.g, st.c.b, 0f); // fading tail
        }
    }

    void Update()
    {
        if (state == State.Start)
        {
            UpdateStars(12f); // gentle drift behind the title
            if (Input.GetKeyDown(KeyCode.Space)) BuildGame(); // begin wave 1
            return; // nothing else runs until Space
        }
        if (state == State.GameOver && (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Space)))
        {
            Destroy(root.gameObject);
            BuildGame();
            return;
        }

        // camera: follow 25% of player x, roll on strafe, idle bob/sway, shake, FOV kick
        float cdt = Time.deltaTime, ct = Time.time;
        shake = Mathf.Max(0f, shake - cdt * 2.5f);
        fovKick = Mathf.MoveTowards(fovKick, 0f, cdt * 18f);
        cam.fieldOfView = 65f + fovKick;
        float px = player != null ? player.transform.position.x : camBase.x;
        camX = Mathf.Lerp(camX, (px - camBase.x) * 0.7f, 1f - Mathf.Exp(-3.5f * cdt));
        float pvx = player != null ? player.Velocity.x : 0f;
        camRoll = Mathf.Lerp(camRoll, -pvx * 0.18f, 1f - Mathf.Exp(-5f * cdt));
        Vector3 bob = new Vector3(Mathf.Sin(ct * 0.6f) * 0.12f, Mathf.Sin(ct * 0.9f) * 0.08f, Mathf.Sin(ct * 1.3f) * 0.08f);
        cam.transform.position = camBase + new Vector3(camX, 0f, 0f) + bob + Random.insideUnitSphere * shake * 0.4f;
        cam.transform.rotation = camRot * Quaternion.Euler(Mathf.Sin(ct * 0.7f) * 0.3f, Mathf.Sin(ct * 0.5f) * 0.4f, camRoll);

        float dt = Time.deltaTime;
        flashA = Mathf.MoveTowards(flashA, 0f, dt * 2.5f);
        bool playing = state == State.Playing;
        float flow = playing ? scroll : 0f;
        UpdateStars(playing ? scroll * 3.5f : 4f);

        if (playing)
        {
            // distance to the exit gate; the gate appears ahead and arrives as the bar fills
            float dist = WaveDistance(wave);
            progress += scroll * dt / dist;
            if (!gateSpawned && progress >= 0.9f)
            {
                gateSpawned = true;
                BuildGate((player != null ? player.transform.localPosition.y : 1f) + (1f - progress) * dist);
            }
            if (progress >= 1f) Win();
        }
        // everything scrolls toward the ship
        foreach (var ln in lanes)
        {
            Vector3 lp = ln.localPosition;
            lp.y -= flow * dt;
            if (lp.y < -8f) lp.y += LaneSpan;
            ln.localPosition = lp;
        }
        for (int i = movers.Count - 1; i >= 0; i--)
        {
            if (movers[i] == null) { movers.RemoveAt(i); continue; }
            movers[i].localPosition += Vector3.down * flow * dt;
            if (movers[i].localPosition.y < -10f) { Destroy(movers[i].gameObject); movers.RemoveAt(i); }
        }

        // explosion shards (drift with the belt)
        for (int i = shards.Count - 1; i >= 0; i--)
        {
            var s = shards[i];
            s.life += dt;
            if (s.t == null || s.life >= s.max)
            {
                if (s.t != null) Destroy(s.t.gameObject);
                shards.RemoveAt(i);
                continue;
            }
            s.t.localPosition += (s.v + Vector3.down * flow) * dt;
            s.v *= 1f - 2.5f * dt;
            s.t.Rotate(0f, 0f, s.spin * dt);
            float k = 1f - s.life / s.max;
            if (s.spin == 0f) s.t.localScale = Vector3.one * (1f + s.life * 9f); // floor flash ring expands
            s.lr.startColor = s.lr.endColor = new Color(s.c.r * k, s.c.g * k, s.c.b * k, k);
        }
    }

    // ---- game events --------------------------------------------------------
    public void AddScore(int s) { score += s; }

    public void PlayerHit()
    {
        lives--;
        player.Die(lives > 0);
        if (lives <= 0) state = State.GameOver;
    }

    // DISTANCE bar full: SECTOR CLEARED, next (harder) wave. The flight never stops.
    public void Win()
    {
        wave++;
        scroll = ScrollForWave(wave);
        progress = 0f;
        gateSpawned = false;
        waveBannerTime = Time.time;
    }

    public static void ScreenFlash(float a) { I.flashA = Mathf.Max(I.flashA, a); }

    public void Shake(float amount) { shake = Mathf.Max(shake, amount); }
    public void Kick(float amount) { fovKick = Mathf.Min(fovKick + amount, 8f); }

    // ---- small helpers + explosion FX ------------------------------------------
    static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
    public static Color Dim(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);
    public static Color Fade(Color c, float k) => new Color(c.r, c.g, c.b, c.a * k);

    public static void Burst(Vector3 pos, Color c, int n, float speed = 7f)
    {
        if (n >= 14) FloorFlash(pos, c);
        for (int i = 0; i < n; i++)
        {
            var go = new GameObject("Shard");
            go.transform.SetParent(I.root, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float len = Random.Range(0.1f, 0.3f);
            float hh, ss, vv;
            Color.RGBToHSV(c, out hh, out ss, out vv);
            Color sc = Color.HSVToRGB(Mathf.Repeat(hh + Random.Range(-0.05f, 0.05f), 1f), ss * Random.Range(0.6f, 1f), 1f);
            var lr = AddLine(go, new[] { new Vector3(-len, 0f, 0f), new Vector3(len, 0f, 0f) }, sc, 0.06f, false, AddMat);
            Vector2 d = Random.insideUnitCircle.normalized;
            if (i == 0) I.Kick(Mathf.Min(n * 0.15f, 5f));
            I.shards.Add(new Shard
            {
                t = go.transform, lr = lr, c = sc,
                v = new Vector3(d.x, d.y, Random.Range(-0.4f, 0.4f)) * Random.Range(0.3f, 1f) * speed,
                spin = Random.Range(-720f, 720f) + 1f, max = Random.Range(0.35f, 0.7f)
            });
        }
    }

    // short bright ring flash on the floor under big explosions
    static void FloorFlash(Vector3 pos, Color c)
    {
        var go = new GameObject("Flash");
        go.transform.SetParent(I.root, false);
        go.transform.localPosition = new Vector3(pos.x, pos.y, 0.48f);
        var lr = AddLine(go, Ring(20, 0.12f, 0.12f, Vector3.zero), Color.Lerp(c, Color.white, 0.5f), 0.06f, true, AddMat);
        I.shards.Add(new Shard { t = go.transform, lr = lr, c = Color.Lerp(c, Color.white, 0.5f), v = Vector3.zero, spin = 0f, max = 0.28f });
        // short bright core flash at the blast point
        var fl = new GameObject("Flash");
        fl.transform.SetParent(I.root, false);
        fl.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
        var flr = AddLine(fl, OctaPts(0.18f), Color.white, 0.08f, false, AddMat);
        I.shards.Add(new Shard { t = fl.transform, lr = flr, c = Color.Lerp(c, Color.white, 0.7f), v = Vector3.zero, spin = 0f, max = 0.15f });
    }

    // ---- sound --------------------------------------------------------------
    void SetupAudio()
    {
        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.volume = 0.35f;
        chainSrc = gameObject.AddComponent<AudioSource>();
        chainSrc.playOnAwake = false;
        chainSrc.volume = 0.35f;
        sShoot = Tone("shoot", 0.06f, (t, u) => Sq(t * Mathf.Lerp(1500f, 700f, u)) * (1f - u) * 0.18f);
        sHit = Tone("hit", 0.05f, (t, u) => Sq(t * Mathf.Lerp(420f, 260f, u)) * (1f - u) * 0.25f);
        sBoom = Tone("boom", 0.4f, (t, u) => (Random.value * 2f - 1f) * (1f - u) * (1f - u) * 0.45f);
    }

    static float Sq(float phase) => Mathf.Repeat(phase, 1f) < 0.5f ? 1f : -1f;

    static AudioClip Tone(string name, float dur, System.Func<float, float, float> f)
    {
        const int rate = 44100;
        int n = Mathf.CeilToInt(rate * dur);
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = f(i / (float)rate, i / (float)n);
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // chain explosion beep, pitched up per link
    public void PlayChain(int link)
    {
        chainSrc.pitch = 1f + 0.15f * (link - 1);
        chainSrc.PlayOneShot(sBoom);
        chainSrc.PlayOneShot(sHit);
    }

    public void ShowChain(int mult) { chainMult = mult; chainTime = Time.time; }

    // expanding shockwave rings that end at the blast radius
    public static void BlastRing(Vector3 pos, float radius)
    {
        var go = new GameObject("BlastRing");
        go.transform.SetParent(I.root, false);
        go.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
        float r0 = radius / (1f + 0.3f * 9f);
        Color wc = new Color(1f, 0.92f, 0.75f);
        var lr = AddLine(go, Ring(32, r0, r0, Vector3.zero), wc, 0.12f, true, AddMat);
        I.shards.Add(new Shard { t = go.transform, lr = lr, c = wc, v = Vector3.zero, spin = 0f, max = 0.3f });
        // second ring standing upright, facing the camera
        var go2 = new GameObject("BlastRing");
        go2.transform.SetParent(I.root, false);
        go2.transform.localPosition = go.transform.localPosition;
        var lr2 = AddLine(go2, Ring(32, r0, r0, Vector3.zero, 1), wc, 0.08f, true, AddMat);
        I.shards.Add(new Shard { t = go2.transform, lr = lr2, c = Color.white, v = Vector3.zero, spin = 0f, max = 0.25f });
    }

    // short jagged electric arc between two points
    public static void Arc(Vector3 a, Vector3 b, Color c)
    {
        var go = new GameObject("Arc");
        go.transform.SetParent(I.root, false);
        go.transform.localPosition = new Vector3(a.x, a.y, -0.4f);
        const int n = 7;
        var pts = new Vector3[n];
        Vector3 d = b - a, perp = new Vector3(-d.y, d.x, 0f).normalized;
        for (int i = 0; i < n; i++)
            pts[i] = d * (i / (float)(n - 1)) + (i == 0 || i == n - 1 ? Vector3.zero : perp * Random.Range(-0.3f, 0.3f) + Vector3.forward * Random.Range(-0.2f, 0.2f));
        var lr = AddLine(go, pts, c, 0.06f, false, AddMat);
        I.shards.Add(new Shard { t = go.transform, lr = lr, c = Color.Lerp(c, Color.white, 0.5f), v = Vector3.zero, spin = 0.001f, max = 0.18f });
    }

    public void Play(Snd s)
    {
        AudioClip c = s == Snd.Shoot ? sShoot : s == Snd.Hit ? sHit : sBoom;
        audioSrc.PlayOneShot(c);
    }

    // ---- HUD ----------------------------------------------------------------
    void OnGUI()
    {
        if (hud == null || monoFont == null)
        {
            // keep a rooted, never-saved font so it isn't unloaded ("Deleting invalid font reference")
            if (monoFont == null)
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                // browsers can't load OS fonts: use Unity's built-in font in WebGL builds
                monoFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
                monoFont = Font.CreateDynamicFontFromOSFont(new[] { "Menlo", "Monaco", "Consolas", "Courier New" }, 20);
                monoFont.hideFlags = HideFlags.HideAndDontSave;
#endif
            }
            hud = new GUIStyle(GUI.skin.label) { font = monoFont, fontSize = 20, fontStyle = FontStyle.Bold };
            big = new GUIStyle(hud) { fontSize = 46, alignment = TextAnchor.MiddleCenter };
            small = new GUIStyle(hud) { fontSize = 18, alignment = TextAnchor.MiddleCenter };
        }
        float sc = Screen.height / 1080f;
        hud.fontSize = Mathf.RoundToInt(22 * sc);
        big.fontSize = Mathf.RoundToInt(52 * sc);
        small.fontSize = Mathf.RoundToInt(20 * sc);

        Color cyan = new Color(0.3f, 0.95f, 1f), amber = new Color(1f, 0.7f, 0.2f), mag = new Color(1f, 0.25f, 0.85f);
        float w = Screen.width, h = Screen.height, top = 14f * sc, lh = 34f * sc;

        if (state == State.Start)
        {
            big.fontSize = Mathf.RoundToInt(80 * sc);
            Glow(new Rect(0, h * 0.34f, w, 100 * sc), "GALAXY BREAKOUT", big, cyan);
            Glow(new Rect(0, h * 0.34f + 92 * sc, w, 30 * sc), "ASTEROID BELT RUN", small, new Color(0.6f, 0.8f, 1f));
            float sb = Mathf.Repeat(Time.time, 1f) < 0.5f ? 1f : 0.15f; // slow blink, once per second
            Glow(new Rect(0, h * 0.34f + 150 * sc, w, 30 * sc), "PRESS SPACE TO PLAY", small, new Color(1f, 1f, 1f, sb));
            return;
        }

        if (flashA > 0f)
        {
            GUI.color = new Color(1f, 1f, 1f, flashA);
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
        }
        GUI.color = new Color(0f, 0.01f, 0.04f, 0.6f);
        GUI.DrawTexture(new Rect(0, 0, w, top + lh + 6f * sc), Texture2D.whiteTexture);
        // DISTANCE bar under the HUD strip
        float bw = w * 0.36f, bh = 10f * sc, bx = (w - bw) * 0.5f, by = top + lh + 14f * sc;
        GUI.color = new Color(0.15f, 0.25f, 0.5f, 0.7f);
        GUI.DrawTexture(new Rect(bx - 2, by - 2, bw + 4, bh + 4), Texture2D.whiteTexture);
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.DrawTexture(new Rect(bx, by, bw, bh), Texture2D.whiteTexture);
        GUI.color = Color.Lerp(new Color(0.3f, 0.8f, 1f), Color.white, progress);
        GUI.DrawTexture(new Rect(bx, by, bw * Mathf.Clamp01(progress), bh), Texture2D.whiteTexture);
        GUI.color = Color.white;
        small.alignment = TextAnchor.MiddleRight;
        Glow(new Rect(0, by - 8f * sc, bx - 12f * sc, bh + 16f * sc), "DISTANCE", small, new Color(0.6f, 0.8f, 1f));
        small.alignment = TextAnchor.MiddleLeft;
        Glow(new Rect(bx + bw + 12f * sc, by - 8f * sc, 200f * sc, bh + 16f * sc), Mathf.FloorToInt(Mathf.Clamp01(progress) * 100f) + "%", small, new Color(0.6f, 0.8f, 1f));
        small.alignment = TextAnchor.MiddleCenter;
        float below = by + bh + 10f * sc;
        hud.alignment = TextAnchor.UpperLeft;
        Glow(new Rect(24 * sc, top, 500, lh), "SCORE " + score.ToString("D6"), hud, cyan);
        hud.alignment = TextAnchor.UpperCenter;
        Glow(new Rect(0, top, w, lh), "WAVE " + wave.ToString("D2"), hud, amber);
        if (Time.time - chainTime < 1.2f)
        {
            float ca = Mathf.Clamp01((1.2f - (Time.time - chainTime)) / 0.4f);
            Glow(new Rect(0, below, w, lh), "CHAIN x" + chainMult, hud, new Color(1f, 0.85f, 0.55f, ca));
        }
        if (state == State.Playing && trains != null)
            Glow(new Rect(0, below + lh + 4f * sc, w, 24f * sc), "CHARGES: " + trains.ChargesLeft(), small, new Color(1f, 0.85f, 0.6f, 0.9f));
        hud.alignment = TextAnchor.UpperRight;
        Glow(new Rect(0, top, w - 24 * sc, lh), "LIVES " + Mathf.Max(lives, 0), hud, cyan);

        if (state == State.Playing)
        {
            if (wave > 1 && Time.time - waveBannerTime < 2f)
            {
                float a = Mathf.Clamp01((2f - (Time.time - waveBannerTime)) / 0.6f);
                GUI.color = new Color(0f, 0.01f, 0.04f, 0.5f * a);
                GUI.DrawTexture(new Rect(0, h * 0.4f - 8 * sc, w, 112 * sc), Texture2D.whiteTexture);
                GUI.color = Color.white;
                Glow(new Rect(0, h * 0.4f, w, 70 * sc), "WAVE " + wave.ToString("D2") + "  //  " + (wave <= 2 ? "NORMAL" : wave <= 4 ? "HARD" : "INSANE"), big, new Color(amber.r, amber.g, amber.b, a));
                Glow(new Rect(0, h * 0.4f + 66 * sc, w, 30 * sc), "SECTOR CLEARED  //  SPEED UP", small, new Color(0.7f, 0.8f, 1f, a));
            }
        }
        else if (state == State.GameOver)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
            Glow(new Rect(0, h * 0.34f, w, 70 * sc), "GAME OVER", big, mag);
            Glow(new Rect(0, h * 0.34f + 80 * sc, w, 30 * sc), "FINAL SCORE  " + score.ToString("D6"), small, cyan);
            Glow(new Rect(0, h * 0.34f + 112 * sc, w, 30 * sc), "REACHED WAVE " + wave.ToString("D2"), small, amber);
            float blink = Mathf.Repeat(Time.time, 1f) < 0.6f ? 1f : 0.35f;
            Glow(new Rect(0, h * 0.34f + 170 * sc, w, 30 * sc), "PRESS SPACE TO PLAY AGAIN", small, new Color(0.8f, 0.8f, 0.9f, blink));
        }
    }

    static void Glow(Rect r, string text, GUIStyle s, Color c)
    {
        s.normal.textColor = new Color(c.r, c.g, c.b, c.a * 0.22f);
        for (int i = 0; i < 8; i++)
        {
            float rr = i < 4 ? 1.5f : 3f;
            float dx = (i % 2 == 0 ? -rr : rr), dy = ((i / 2) % 2 == 0 ? -rr : rr);
            GUI.Label(new Rect(r.x + dx, r.y + dy, r.width, r.height), text, s);
        }
        s.normal.textColor = c;
        GUI.Label(r, text, s);
    }

    // ---- neon helpers -------------------------------------------------------
    public static Material LineMat
    {
        get
        {
            if (lineMat == null) lineMat = new Material(Shader.Find("Sprites/Default"));
            return lineMat;
        }
    }

    public static Material AddMat
    {
        get
        {
            if (addMat == null)
            {
                Shader s = Shader.Find("Legacy Shaders/Particles/Additive");
                addMat = s != null ? new Material(s) : new Material(LineMat);
            }
            return addMat;
        }
    }

    public static Material SolidMat(Color c)
    {
        Material m;
        if (solidMats.TryGetValue(c, out m) && m != null) return m;
        Shader s = Shader.Find("Unlit/Color");
        if (s == null) s = Shader.Find("Sprites/Default");
        m = new Material(s) { color = c };
        solidMats[c] = m;
        return m;
    }

    // Fake bloom: bright thin core line + wide low-alpha additive halo.
    public static GameObject Wire(Transform parent, Vector3[] pts, Color c, float width, bool loop = false, bool glow = true)
    {
        var go = new GameObject("Wire");
        go.transform.SetParent(parent, false);
        float cw = width * 0.75f * Thick;
        AddLine(go, pts, c, cw, loop, LineMat);
        if (glow)
        {
            var g = new GameObject("Glow");
            g.transform.SetParent(go.transform, false);
            AddLine(g, pts, new Color(c.r, c.g, c.b, 0.32f * Halo), cw * 3.4f, loop, AddMat);
        }
        return go;
    }

    static LineRenderer AddLine(GameObject go, Vector3[] pts, Color c, float w, bool loop, Material mat)
    {
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = loop;
        lr.positionCount = pts.Length;
        lr.SetPositions(pts);
        lr.startWidth = lr.endWidth = w;
        lr.sharedMaterial = mat;
        lr.startColor = lr.endColor = c;
        lr.numCornerVertices = 2;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    public static void SetWireColor(GameObject go, Color c)
    {
        foreach (var lr in go.GetComponentsInChildren<LineRenderer>())
        {
            float a = lr.startColor.a;
            lr.startColor = lr.endColor = new Color(c.r, c.g, c.b, a);
        }
    }

    // Start->end color along the line (alpha scaled per renderer).
    public static void SetWireGradient(GameObject go, Color a, Color b)
    {
        foreach (var lr in go.GetComponentsInChildren<LineRenderer>())
        {
            float k = lr.startColor.a;
            lr.startColor = new Color(a.r, a.g, a.b, a.a * k);
            lr.endColor = new Color(b.r, b.g, b.b, b.a * k);
        }
    }

    // Single strip that traces all 12 cube edges.
    public static Vector3[] CubePts(float size)
    {
        float h = size * 0.5f;
        Vector3 V(int x, int y, int z) => new Vector3(x == 1 ? h : -h, y == 1 ? h : -h, z == 1 ? h : -h);
        return new[]
        {
            V(0,0,0), V(1,0,0), V(1,1,0), V(0,1,0), V(0,0,0), V(0,0,1), V(1,0,1), V(1,1,1), V(0,1,1), V(0,0,1),
            V(0,1,1), V(0,1,0), V(1,1,0), V(1,1,1), V(1,0,1), V(1,0,0)
        };
    }

    public static void SetColors(LineRenderer[] lrs, Color c)
    {
        foreach (var lr in lrs)
        {
            float a = lr.startColor.a;
            lr.startColor = lr.endColor = new Color(c.r, c.g, c.b, a);
        }
    }

    public static Vector3[] BoxPts(Vector3 c, Vector3 size)
    {
        var u = CubePts(1f);
        for (int i = 0; i < u.Length; i++) u[i] = c + Vector3.Scale(u[i], size);
        return u;
    }

    public static Vector3[] OctaPts(float rx, float ry, float rz)
    {
        var p = OctaPts(1f);
        for (int i = 0; i < p.Length; i++) p[i] = Vector3.Scale(p[i], new Vector3(rx, ry, rz));
        return p;
    }

    // Single strip that traces all 12 octahedron edges.
    public static Vector3[] OctaPts(float r)
    {
        Vector3 px = new Vector3(r, 0, 0), nx = -px, py = new Vector3(0, r, 0), ny = -py, pz = new Vector3(0, 0, r), nz = -pz;
        return new[] { px, py, nx, ny, px, pz, nx, nz, px, py, pz, ny, nz, py };
    }

    // Closed polygon / ellipse helper. plane: 0 = XY, 1 = XZ, 2 = YZ.
    public static Vector3[] Ring(int n, float rx, float ry, Vector3 center, int plane = 0, float a0 = 0f, float a1 = 360f)
    {
        var p = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Lerp(a0, a1, n == 1 ? 0f : i / (float)(a1 - a0 >= 360f ? n : n - 1)) * Mathf.Deg2Rad;
            float c = Mathf.Cos(a) * rx, s = Mathf.Sin(a) * ry;
            p[i] = center + (plane == 0 ? new Vector3(c, s, 0f) : plane == 1 ? new Vector3(c, 0f, s) : new Vector3(0f, c, s));
        }
        return p;
    }
}
