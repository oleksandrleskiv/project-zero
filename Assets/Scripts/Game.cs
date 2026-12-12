using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// АРЕНА — Unity full build. Everything generated in code (no scene assets):
// 2 maps (sandy village arena + neon rooftops; NO yacht/pyramids/cave),
// 5 modes (race to 20, teams, gun race, capture 3 points, battle royale 20),
// 7 weapons with detailed viewmodels, ADS, shield, minimap, Ukrainian UI.
// Online is a placeholder button only ("Онлайн — скоро"), later phase.
public class Game : MonoBehaviour
{
    enum Mode { Race = 0, Teams = 1, GunRace = 2, Capture = 3, BattleRoyale = 4, Bomb = 5 }
    static readonly string[] ModeNames = {
        "Гонка до 20", "Команди", "Гонка зброї", "Захоплення 3 точок", "Battle Royale", "Бомба A/B" };
    static readonly string[] ModeDesc = {
        "Перший до 20 фрагів перемагає",
        "Червоні проти синіх — перша команда до 20",
        "Кожне вбивство — наступна зброя, фінал ножем",
        "Тримай точки A, B, C — перша команда до 100 очок",
        "Велика карта «Дикі землі»: лут, зона звужується, 20 гравців",
        "CS-стиль: заклади бомбу на A або B, раунди до 5 перемог" };
    static readonly string[] MapNames = { "Піщана арена", "Неонові дахи", "Дикі землі", "Місто — бомба" };
    // gun-race tier order (indexes into Weapons)
    static readonly int[] GunRaceTiers = { 0, 3, 1, 2, 5, 4, 6 };

    struct WeaponDef
    {
        public string Name; public int Damage; public int HeadDamage; public float Interval;
        public int Mag; public float Reload; public float Range; public bool Auto;
        public int Pellets; public float Spread; public float AdsFov; public float Kick;
    }
    static readonly WeaponDef[] Weapons = {
        new WeaponDef { Name="Пістолет",     Damage=18, HeadDamage=36,  Interval=0.26f, Mag=12,  Reload=1.1f, Range=90f,  Auto=false, Pellets=1, Spread=1.1f, AdsFov=58f, Kick=0.7f },
        new WeaponDef { Name="Автомат",      Damage=16, HeadDamage=32,  Interval=0.10f, Mag=30,  Reload=1.6f, Range=110f, Auto=true,  Pellets=1, Spread=1.6f, AdsFov=52f, Kick=0.8f },
        new WeaponDef { Name="Дробовик",     Damage=9,  HeadDamage=13,  Interval=0.85f, Mag=6,   Reload=2.4f, Range=45f,  Auto=false, Pellets=8, Spread=4.5f, AdsFov=58f, Kick=1.8f },
        new WeaponDef { Name="ПП (SMG)",     Damage=11, HeadDamage=20,  Interval=0.065f,Mag=36,  Reload=1.5f, Range=80f,  Auto=true,  Pellets=1, Spread=2.4f, AdsFov=55f, Kick=0.5f },
        new WeaponDef { Name="Снайперка",    Damage=85, HeadDamage=170, Interval=1.45f, Mag=5,   Reload=2.6f, Range=220f, Auto=false, Pellets=1, Spread=0.05f,AdsFov=24f, Kick=2.0f },
        new WeaponDef { Name="Кулемет",      Damage=12, HeadDamage=22,  Interval=0.075f,Mag=100, Reload=3.4f, Range=110f, Auto=true,  Pellets=1, Spread=3.0f, AdsFov=55f, Kick=0.9f },
        new WeaponDef { Name="Ніж",          Damage=40, HeadDamage=40,  Interval=0.45f, Mag=0,   Reload=0f,   Range=2.4f, Auto=false, Pellets=1, Spread=0f,   AdsFov=70f, Kick=0.6f },
    };
    const int KnifeIdx = 6;
    const float RespawnDelay = 3f, InvulnTime = 2f;
    const int MaxHP = 100, MaxShield = 50;

    // ---------- match state ----------
    Mode mode = Mode.Race; int mapId = 0, builtMap = -1;
    int menuMap = 0, menuTeam = 0; Mode menuMode = Mode.Race; float menuBots = 9f;
    bool inMenu = true, matchOver, paused, goldenFrag;
    float timer = 300f, matchElapsed, endAt;
    string endText = "";
    int[] teamScore = new int[2]; float[] captureScore = new float[2];
    // bomb mode (CS-style rounds)
    int[] roundScore = new int[2]; int bombRound = 1;
    bool bombPlanted; Vector3 bombPos; int bombSite = -1; float bombBeepAt;
    float plantProgress, defuseProgress, roundEndAt = -1; string roundBanner = "";
    Transform bombVisual, bombLightT;
    static readonly Vector3[] BombSites = { new Vector3(25f, 0f, -20f), new Vector3(25f, 0f, 20f) };
    int playerTeam = 0, playerFrags, playerDeaths, playerTier;
    int playerHP = MaxHP, playerShield = MaxShield;
    float playerRespawnAt = -1, playerInvulnUntil, playerLastHurtAt = -99, hurtFlashUntil;
    Bot playerLastAttacker; float playerLastAttackerAt = -99;
    string killfeed = ""; float killfeedUntil; float hitmarkUntil; bool hitmarkKill;

    public class Bot
    {
        public Transform t, gun, muzzle, legL, legR, armL, armR, marker;
        public CapsuleCollider col;
        public int hp = MaxHP, shield = MaxShield, frags, deaths, team = -1, tier;
        public bool alive = true;
        public float respawnAt = -1, invulnUntil, nextThink, nextShot, lastHurtAt = -99, seeSince = -1;
        public int burst; public float shieldRegen; public Vector3 dest; public string name; public float seed, walkPhase;
        public int destPoint = -1;
    }
    List<Bot> bots = new List<Bot>();

    // ---------- player / camera / weapons ----------
    CharacterController playerCC; Transform playerT, camT;
    float yaw, pitch, velY, menuOrbit;
    int weapon = 1; int[] ammo = new int[7];
    float nextShotAt, reloadEndsAt = -1, reloadDur = 1f, switchAt = -9, adsAmt;
    bool adsHeld, touchAds;
    Transform gunRoot; Transform[] gunModels = new Transform[7];
    Transform[] muzzleT = new Transform[7]; Transform[] magT = new Transform[7];
    Vector3[] magHome = new Vector3[7]; float[] sightY = new float[7];
    float gunKick, gunBobPhase, knifeSwing;
    Transform flashT; Light flashLight; float flashUntil;

    // ---------- map data ----------
    Transform mapRoot; Light sun; Light fillLight; Material skyMat;
    List<Vector3> spawns = new List<Vector3>(), waypoints = new List<Vector3>();
    List<int>[] graph; List<Vector3> nodes = new List<Vector3>();
    struct Area { public float x0, x1, z0, z1, h; public Vector2 a, b; public float width, ha, hb; public bool bridge; }
    List<Area> areas = new List<Area>();
    float mapBound = 38f, fallDeathY = -6f;
    List<Transform> clouds = new List<Transform>(); List<float> cloudSpeed = new List<float>();
    List<float> cloudBaseYaw = new List<float>();
    List<Transform> blinkers = new List<Transform>(); List<Transform> cars = new List<Transform>();
    class Pickup { public Transform t; public int kind; public float readyAt; public Vector3 home; }
    List<Pickup> pickups = new List<Pickup>();
    class CapPoint { public Vector3 pos; public string letter; public int owner = -1; public float progress;
        public Material ringMat, flagMat; public Transform flag, root; }
    List<CapPoint> capPoints = new List<CapPoint>();
    // battle royale zone
    Transform zoneWall; LineRenderer zoneRing;
    Vector2 zoneCenter, zoneFrom, zoneTo; float zoneRadius = 60f, zoneDmgTick;
    static readonly float[] ZoneRadii = { 60f, 38f, 24f, 13f, 6f, 2f };
    static readonly float[] ZoneRadiiBr = { 150f, 95f, 58f, 32f, 15f, 5f };
    static float[] ZoneRadiiFor(int map) => map == 2 ? ZoneRadiiBr : ZoneRadii;
    Vector2[] zoneCenters = new Vector2[6];

    // ---------- fx pools ----------
    class Tracer { public LineRenderer lr; public float until; }
    List<Tracer> tracers = new List<Tracer>(); int tracerIdx;
    class Particle { public Transform t; public Vector3 vel; public float life, maxLife, size; }
    List<Particle> particles = new List<Particle>(); int particleIdx;
    Material[] particleMats;
    AudioSource[] audioPool; int audioIdx;
    AudioClip clipShot, clipSniper, clipHit, clipKill, clipPickup, clipHurt, clipReload;
    AudioClip[] clipShots = new AudioClip[7];
    AudioClip clipClick, clipStep, clipDeath, clipZone, clipAmbient, clipJump;
    AudioClip clipStepGrass, clipStepAsphalt, clipAmbientDay, clipAmbientNight, clipLand;
    AudioSource ambientSrc; float masterVol = 0.9f, stepTimer; bool stepAlt;
    int crosshairColorIdx; Text volumeLabel, crosshairLabel;
    static readonly Color[] CrosshairColors = {
        Color.white, new Color(0.45f, 1f, 0.5f), new Color(0f, 0.9f, 1f),
        new Color(1f, 0.35f, 0.9f), new Color(1f, 0.85f, 0.3f) };
    static readonly string[] CrosshairNames = { "білий", "зелений", "ціан", "рожевий", "жовтий" };

    // ---------- touch ----------
    int joyId = -1, lookId = -1; Vector2 joyOrigin, joyVec, lookLast;
    bool touchFire; float weaponBtnDownAt = -1; Vector2 weaponBtnStart; bool wheelOpen;

    // ---------- UI ----------
    GUIStyle bigStyle, midStyle, smallStyle, btnStyle, tinyStyle;
    GameObject menuCanvasGo; Text botsLabel, menuNote, modeDescLabel;
    Slider botsSlider; Texture2D whiteTex;
    List<Image> mapBtnImgs = new List<Image>(), modeBtnImgs = new List<Image>(), teamBtnImgs = new List<Image>();
    GameObject settingsPanelGo; Text profileLabel, coinsLabel, qualityLabel, renderScaleLabel, sensLabel, fovLabel, monitorLabel;
    float sensMul = 1f, baseFov = 74f; int qualityPreset = 3;
    string nickname = "Гравець"; bool invertY;
    InputField nickField, nickFieldSettings; Text avatarLetter, charNameLabel, invertLabel;
    List<Collider> obstacles = new List<Collider>();
    // ---------- keybinds (rebindable, PlayerPrefs) ----------
    static readonly string[] BindNames = { "Вперед", "Назад", "Вліво", "Вправо", "Стрибок",
        "Біг", "Перезарядка", "Дія / бомба", "Попередня зброя", "Наступна зброя",
        "Пауза", "Меню", "Таблиця" };
    static readonly KeyCode[] BindDefaults = { KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D,
        KeyCode.Space, KeyCode.LeftShift, KeyCode.R, KeyCode.F, KeyCode.Q, KeyCode.E,
        KeyCode.P, KeyCode.M, KeyCode.Tab };
    const int B_FWD=0,B_BACK=1,B_LEFT=2,B_RIGHT=3,B_JUMP=4,B_SPRINT=5,B_RELOAD=6,
        B_INTERACT=7,B_PREV=8,B_NEXT=9,B_PAUSE=10,B_MENU=11,B_SCORE=12;
    KeyCode[] binds = (KeyCode[])BindDefaults.Clone();
    int listeningBind = -1;
    GameObject keybindPanelGo; Text[] bindLabels; Text bindHintLabel;
    bool BindHeld(int i) => binds[i] != KeyCode.None && Input.GetKey(binds[i]);
    bool BindDown(int i) => binds[i] != KeyCode.None && Input.GetKeyDown(binds[i]);
    string BindKeyName(KeyCode k)
    {
        if (k == KeyCode.None) return "—";
        if (k == KeyCode.Space) return "Пробіл";
        if (k == KeyCode.LeftShift || k == KeyCode.RightShift) return "Shift";
        if (k == KeyCode.LeftControl || k == KeyCode.RightControl) return "Ctrl";
        if (k == KeyCode.LeftAlt || k == KeyCode.RightAlt) return "Alt";
        if (k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9) return ((int)k - (int)KeyCode.Alpha0).ToString();
        return k.ToString();
    }
    void LoadBinds()
    {
        for (int i = 0; i < binds.Length; i++)
            binds[i] = (KeyCode)PlayerPrefs.GetInt("bind_" + i, (int)BindDefaults[i]);
    }
    void SaveBinds()
    {
        for (int i = 0; i < binds.Length; i++) PlayerPrefs.SetInt("bind_" + i, (int)binds[i]);
        PlayerPrefs.Save(); RefreshBindLabels();
    }
    void SetBind(int i, KeyCode k)
    {
        if (k != KeyCode.None)
            for (int j = 0; j < binds.Length; j++)
                if (j != i && binds[j] == k) binds[j] = KeyCode.None; // no duplicates
        binds[i] = k; listeningBind = -1; SaveBinds();
        Debug.Log("ARENA_BIND " + BindNames[i] + "=" + BindKeyName(k));
    }
    void ResetBinds() { System.Array.Copy(BindDefaults, binds, binds.Length); listeningBind = -1; SaveBinds(); }
    void RefreshBindLabels()
    {
        if (bindLabels != null)
            for (int i = 0; i < bindLabels.Length && i < binds.Length; i++)
                if (bindLabels[i]) bindLabels[i].text =
                    listeningBind == i ? "натисни клавішу…" : BindKeyName(binds[i]);
        if (bindHintLabel) bindHintLabel.text = listeningBind >= 0
            ? "Натисни нову клавішу для: " + BindNames[listeningBind] + "   (Esc — скасувати)"
            : "Клікни клавішу, щоб змінити • ✕ — очистити • колесо миші — гортати зброю";
    }
    // capture a key while rebinding (called from Update, menu or pause)
    bool CaptureBindKey()
    {
        if (listeningBind < 0) return false;
        if (Input.GetKeyDown(KeyCode.Escape)) { listeningBind = -1; RefreshBindLabels(); return true; }
        foreach (KeyCode k in System.Enum.GetValues(typeof(KeyCode)))
        {
            if (k == KeyCode.None || k == KeyCode.Escape) continue;
            if ((int)k >= (int)KeyCode.Mouse0 && (int)k <= (int)KeyCode.Mouse6) continue;
            if ((int)k >= (int)KeyCode.JoystickButton0) continue;
            if (Input.GetKeyDown(k)) { SetBind(listeningBind, k); return true; }
        }
        return true; // swallow input while listening
    }
    // ---------- bottom HUD inventory bar (uGUI) ----------
    GameObject hudCanvasGo; Image[] invSlotImgs, invStripImgs; Text[] invSlotTexts;
    static readonly string[] WeaponShort = { "Пістолет", "Автомат", "Дробовик", "ПП", "Снайпер", "Кулемет", "Ніж" };
    int NextOwnedWeapon(int from, int dir)
    {
        for (int step = 1; step <= 7; step++)
        {
            int idx = ((from + dir * step) % 7 + 7) % 7;
            if (mode != Mode.BattleRoyale || ownedWeapons[idx]) return idx;
        }
        return from;
    }
    void CycleWeapon(int dir)
    {
        if (mode == Mode.GunRace && !inMenu) return;
        int idx = NextOwnedWeapon(weapon, dir);
        if (idx != weapon) SetWeapon(idx);
    }
    void RefreshInventoryHud()
    {
        if (hudCanvasGo) hudCanvasGo.SetActive(!inMenu);
        if (invSlotImgs == null) return;
        int next = NextOwnedWeapon(weapon, 1);
        for (int i = 0; i < 7; i++)
        {
            bool cur = i == weapon, isNext = i == next && !cur;
            bool owned = mode != Mode.BattleRoyale || ownedWeapons[i];
            if (invSlotImgs[i]) invSlotImgs[i].color = cur
                ? new Color(0.10f, 0.62f, 0.42f, 0.96f)
                : owned ? new Color(0.05f, 0.09f, 0.15f, 0.82f)
                        : new Color(0.16f, 0.07f, 0.07f, 0.72f);
            if (invStripImgs[i]) invStripImgs[i].color = cur
                ? new Color(0.45f, 1f, 0.60f, 1f)
                : isNext ? new Color(1f, 0.85f, 0.30f, 1f)
                         : new Color(0.35f, 0.45f, 0.58f, 0.9f);
            if (invSlotTexts[i]) invSlotTexts[i].text =
                (i + 1) + "  " + WeaponShort[i] + "\n<size=17>" +
                (!owned ? "немає" : i == KnifeIdx ? "—" : ammo[i] + " / ∞") +
                (cur ? "  ◀" : isNext ? "  наступна" : "") + "</size>";
            if (invSlotTexts[i]) invSlotTexts[i].color = owned ? Color.white
                : new Color(0.75f, 0.62f, 0.62f);
        }
    }
    List<Material> waterMats = new List<Material>();
    bool[] ownedWeapons = new bool[7];
    PostFx postFx;

    // ================= materials / procedural textures =================
    static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();
    static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
    static Shader FindShader(params string[] names)
    {
        foreach (var n in names) { var s = Shader.Find(n); if (s != null) return s; }
        Debug.LogError("ARENA_SHADER_MISSING " + string.Join(",", names)); return null;
    }
    static Material Mat(Color c, float rough = 0.85f, float metallic = 0f, Color? emission = null)
    {
        string key = $"m{c.r:F2},{c.g:F2},{c.b:F2},{c.a:F2},{rough:F2},{metallic:F2}," +
            (emission.HasValue ? $"{emission.Value.r:F2},{emission.Value.g:F2},{emission.Value.b:F2}" : "-");
        if (matCache.TryGetValue(key, out var cached)) return cached;
        var shader = FindShader("Standard", "Legacy Shaders/Diffuse", "Unlit/Color");
        var m = shader != null ? new Material(shader)
            : new Material(GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Renderer>().sharedMaterial);
        m.color = c;
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 1f - rough);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (emission.HasValue && m.HasProperty("_EmissionColor"))
        { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); }
        // no flat-color blocks: every plain material gets a fine detail
        // albedo + detail normal layer (4K dirt set) so surfaces read textured
        if (!emission.HasValue && m.HasProperty("_DetailAlbedoMap"))
        {
            var detN = PbrTex("concrete", "normal");
            if (detN != null && m.HasProperty("_DetailNormalMap"))
            {
                m.SetTexture("_DetailNormalMap", detN);
                m.SetTextureScale("_DetailNormalMap", new Vector2(7f, 7f));
                m.SetFloat("_DetailNormalMapScale", 0.55f);
                m.EnableKeyword("_DETAIL_MULX2");
            }
        }
        if (c.a < 0.999f) MakeTransparent(m, false);
        matCache[key] = m; return m;
    }
    static void MakeTransparent(Material m, bool doubleSide)
    {
        if (!m.HasProperty("_Mode")) return;
        m.SetFloat("_Mode", 3f);
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0); if (doubleSide) m.SetInt("_Cull", 0);
        m.EnableKeyword("_ALPHABLEND_ON"); m.renderQueue = 3000;
    }
    static Texture2D NoiseTex(string name, Color baseC, Color varC, int size = 256, int cell = 4, float varAmt = 0.5f, int seed = 7)
    {
        if (texCache.TryGetValue(name, out var t)) return t;
        var rnd = new System.Random(seed);
        var tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        var px = new Color[size * size];
        var cells = new float[size / cell + 2, size / cell + 2];
        for (int i = 0; i < cells.GetLength(0); i++)
            for (int j = 0; j < cells.GetLength(1); j++) cells[i, j] = (float)rnd.NextDouble();
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float n = cells[x / cell, y / cell] * 0.7f + (float)rnd.NextDouble() * 0.3f;
            px[y * size + x] = Color.Lerp(baseC, varC, Mathf.Clamp01((n - 0.5f) * 2f * varAmt + 0.5f));
        }
        tex.SetPixels(px); tex.Apply(true);
        tex.wrapMode = TextureWrapMode.Repeat; tex.anisoLevel = 4;
        texCache[name] = tex; return tex;
    }
    static Texture2D PatternTex(string name, System.Func<int, int, Color> fn, int size = 256)
    {
        if (texCache.TryGetValue(name, out var t)) return t;
        var tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) px[y * size + x] = fn(x, y);
        tex.SetPixels(px); tex.Apply(true);
        tex.wrapMode = TextureWrapMode.Repeat; tex.anisoLevel = 4;
        texCache[name] = tex; return tex;
    }
    // PBR sets generated offline (Blender/Python) in Resources/Textures:
    // <set>_albedo/_normal/_rough 1024px. TexMat auto-attaches normal +
    // metallic/smoothness (derived from roughness) when a set matches.
    static string PbrSetFor(string name)
    {
        string n = name.ToLowerInvariant();
        foreach (var s in new[] { "grass", "asphalt", "plaster", "roof", "wood", "brick", "concrete", "metal", "dirt", "leaves" })
            if (n.StartsWith(s)) return s;
        if (n.StartsWith("hill")) return "grass";
        if (n.StartsWith("crate") || n.StartsWith("bark")) return "wood";
        if (n.StartsWith("sand")) return "dirt";
        if (n.StartsWith("foliage") || n.StartsWith("leaf") || n.StartsWith("hedge") || n.StartsWith("bush")) return "grass";
        if (n.StartsWith("camo")) return "dirt";
        if (n.StartsWith("gunmetal") || n.StartsWith("steel")) return "metal";
        if (n.StartsWith("stone") || n.StartsWith("rock")) return "concrete";
        return null;
    }
    static Texture2D PbrTex(string set, string kind)
    {
        string key = "pbr:" + set + "_" + kind;
        if (texCache.TryGetValue(key, out var t)) return t;
        // Poly Haven CC0 2K sets first, procedural fallback second
        t = Resources.Load<Texture2D>("TexturesPH/" + set + "_" + kind);
        if (t == null) t = Resources.Load<Texture2D>("Textures/" + set + "_" + kind);
        if (t != null) { t.wrapMode = TextureWrapMode.Repeat; t.anisoLevel = 16; }
        texCache[key] = t; return t;
    }
    static Texture2D SmoothTex(string set, float metallic, float smoothScale = 0.35f)
    {
        string key = "smooth:" + set + metallic.ToString("F2") + smoothScale.ToString("F2");
        if (texCache.TryGetValue(key, out var t)) return t;
        var rough = PbrTex(set, "rough");
        if (rough == null) { texCache[key] = null; return null; }
        try
        {
            var px = rough.GetPixels32();
            int step = Mathf.Max(1, rough.width / 512);
            int ow = rough.width / step, oh = rough.height / step;
            var outPx = new Color32[ow * oh];
            for (int y = 0; y < oh; y++) for (int x = 0; x < ow; x++)
                outPx[y * ow + x] = new Color32((byte)(metallic * 255f), 0, 0,
                    (byte)((255 - px[(y * step) * rough.width + x * step].r) * smoothScale));
            t = new Texture2D(ow, oh, TextureFormat.RGBA32, true);
            t.SetPixels32(outPx); t.Apply(true);
            t.wrapMode = TextureWrapMode.Repeat; t.anisoLevel = 16;
        }
        catch (System.Exception) { t = null; }
        texCache[key] = t; return t;
    }
    static Material TexMat(string name, Texture2D tex, Color tint, float scaleX = 1f, float scaleY = 1f, float rough = 0.9f)
    {
        string key = $"t{name},{tint.r:F2},{tint.g:F2},{tint.b:F2},{scaleX:F1},{scaleY:F1}";
        if (matCache.TryGetValue(key, out var cached)) return cached;
        var m = new Material(FindShader("Standard", "Legacy Shaders/Diffuse"));
        string set = PbrSetFor(name);
        var albedo = set != null ? PbrTex(set, "albedo") : null;
        m.mainTexture = albedo != null ? albedo : tex;
        m.color = tint; m.mainTextureScale = new Vector2(scaleX, scaleY);
        if (set != null && m.HasProperty("_BumpMap"))
        {
            var normal = PbrTex(set, "normal");
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetTextureScale("_BumpMap", new Vector2(scaleX, scaleY));
                m.SetFloat("_BumpScale", set == "roof" || set == "brick" ? 1.2f : 0.9f);
                m.EnableKeyword("_NORMALMAP");
            }
            var smooth = SmoothTex(set, set == "metal" ? 0.85f : 0f, set == "metal" ? 1f : Mathf.Clamp01(1.15f - rough));
            if (smooth != null && m.HasProperty("_MetallicGlossMap"))
            {
                m.SetTexture("_MetallicGlossMap", smooth);
                m.SetTextureScale("_MetallicGlossMap", new Vector2(scaleX, scaleY));
                m.EnableKeyword("_METALLICGLOSSMAP");
            }
        }
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 1f - rough);
        if (m.HasProperty("_OcclusionStrength")) m.SetFloat("_OcclusionStrength", 1f);
        // close-up detail layer breaks tiling on ground/walls
        if ((set == "grass" || set == "dirt")
            && m.HasProperty("_DetailAlbedoMap"))
        {
            var det = PbrTex(set == "grass" ? "dirt" : "dirt", "albedo");
            if (det != null)
            {
                m.SetTexture("_DetailAlbedoMap", det);
                m.SetTextureScale("_DetailAlbedoMap", new Vector2(scaleX * 7f, scaleY * 7f));
                m.EnableKeyword("_DETAIL_MULX2");
            }
        }
        matCache[key] = m; return m;
    }
    // Alpha-cutout card material (foliage / grass / cloud billboards)
    static Material CardMat(string texName, Color tint, bool transparent = false)
    {
        string key = "card:" + texName + tint.r.ToString("F2") + tint.g.ToString("F2") + tint.b.ToString("F2") + transparent;
        if (matCache.TryGetValue(key, out var cached)) return cached;
        var m = new Material(FindShader("Standard", "Legacy Shaders/Diffuse"));
        var tex = Resources.Load<Texture2D>("TexturesPH/" + texName);
        if (tex != null) { tex.wrapMode = TextureWrapMode.Clamp; tex.anisoLevel = 8; }
        m.mainTexture = tex; m.color = tint;
        m.SetInt("_Cull", 0); // double sided
        if (transparent)
        {
            MakeTransparent(m, true); m.renderQueue = 2990;
            if (m.HasProperty("_EmissionColor"))
            { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", tint * 0.22f); }
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0f);
        }
        else
        {
            m.SetFloat("_Mode", 1f); // cutout
            m.SetFloat("_Cutoff", 0.42f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = 2450;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.08f);
        }
        matCache[key] = m; return m;
    }
    void QuadS(Vector3 pos, Vector2 size, Material mat, Vector3 euler = default)
        => BucketAdd(mat, PrimitiveType.Quad, pos, new Vector3(size.x, size.y, 1f), euler);
    // Leaf/grass cards: 4 planes, each with its own yaw, tilt, roll, size
    // and centre jitter -> irregular cluster, never a square billboard.
    void CrossCards(Vector3 pos, float w, float h, Material mat, float yaw)
    {
        for (int i = 0; i < 4; i++)
        {
            float sw = w * Random.Range(0.72f, 1.12f);
            float sh = h * Random.Range(0.70f, 1.10f);
            var off = new Vector3(Random.Range(-0.10f, 0.10f) * w,
                                  Random.Range(-0.08f, 0.10f) * h,
                                  Random.Range(-0.10f, 0.10f) * w);
            QuadS(pos + off, new Vector2(sw, sh), mat, new Vector3(
                Random.Range(-17f, 17f),
                yaw + i * 45f + Random.Range(-24f, 24f),
                Random.Range(-15f, 15f)));
        }
    }
    // One grass tuft: 3 tilted blade cards, varied size/colour/rotation.
    void GrassTuft(Vector3 p, float s, Material[] mats)
    {
        for (int i = 0; i < 3; i++)
        {
            float bw = s * Random.Range(0.85f, 1.55f);
            float bh = s * Random.Range(0.75f, 1.45f);
            var off = new Vector3(Random.Range(-0.35f, 0.35f) * s, 0,
                                  Random.Range(-0.35f, 0.35f) * s);
            QuadS(p + off + Vector3.up * bh * 0.46f, new Vector2(bw, bh),
                mats[Random.Range(0, mats.Length)], new Vector3(
                    Random.Range(-19f, 19f), Random.Range(0f, 180f),
                    Random.Range(-17f, 17f)));
        }
    }
    // Blender-model prefabs (Assets/Resources/Prefabs, built by BuildScript
    // from Assets/Models/*.fbx). Returns null when absent -> code fallback.
    GameObject SpawnPrefab(string name, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        var prefab = Resources.Load<GameObject>("Prefabs/" + name);
        if (prefab == null) return null;
        var go = Object.Instantiate(prefab, pos, rot, mapRoot);
        go.transform.localScale = scale;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true; }
        return go;
    }
    // Spawn prefab normalized to a target world size (Blender units vary):
    // scales uniformly by height, grounds the bounds bottom at pos.y.
    GameObject SpawnPrefabSized(string name, Vector3 pos, float rotY, float targetHeight)
    {
        var go = SpawnPrefab(name, pos, Quaternion.Euler(0, rotY, 0), Vector3.one);
        if (go == null) return null;
        var rends = go.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return go;
        var b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        float s = targetHeight / Mathf.Max(0.01f, b.size.y);
        go.transform.localScale = Vector3.one * s;
        // re-ground + re-center after scaling
        b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        go.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y, pos.z - b.center.z);
        return go;
    }
    // Static prop prefabs never move: mark them static so the player build
    // can batch them (fences/awnings/windows would otherwise be thousands
    // of individual draw calls). Pickups are NOT static (they spin/bob).
    void MarkStatic(GameObject go)
    {
        if (go == null) return;
        foreach (var tr in go.GetComponentsInChildren<Transform>(true))
            tr.gameObject.isStatic = true;
    }
    // Blender car paint: clone the shared paint material per car and tint it.
    void TintCar(Transform car, Color col)
    {
        foreach (var r in car.GetComponentsInChildren<Renderer>())
        {
            var sm = r.sharedMaterial;
            if (sm != null && sm.name.ToLowerInvariant().Contains("paint"))
            { var m = r.material; m.color = col; }
        }
    }
    Texture2D GrassTex() => NoiseTex("grass", new Color(0.19f, 0.39f, 0.15f), new Color(0.29f, 0.51f, 0.20f), 256, 3, 0.55f, 11);
    Texture2D SandTex() => NoiseTex("sand", new Color(0.86f, 0.72f, 0.45f), new Color(0.78f, 0.63f, 0.38f), 256, 3, 0.4f, 13);
    Texture2D DirtTex() => NoiseTex("dirt", new Color(0.62f, 0.5f, 0.34f), new Color(0.5f, 0.4f, 0.27f), 256, 4, 0.5f, 17);
    Texture2D AsphaltTex() => NoiseTex("asphalt", new Color(0.23f, 0.24f, 0.27f), new Color(0.32f, 0.33f, 0.36f), 256, 2, 0.45f, 19);
    Texture2D PlasterTex() => NoiseTex("plaster", new Color(0.96f, 0.93f, 0.88f), new Color(0.85f, 0.8f, 0.72f), 256, 6, 0.35f, 23);
    Texture2D WoodTex() => PatternTex("wood", (x, y) =>
    {
        int plank = y / 42; float grain = Mathf.Sin(x * 0.35f + plank * 7f) * 0.06f;
        var c = new Color(0.62f + grain, 0.45f + grain, 0.28f + grain);
        if (y % 42 < 3) c *= 0.65f; return c;
    });
    Texture2D RoofTex() => PatternTex("roof", (x, y) =>
    {
        int row = y / 32; int col = (x + (row % 2) * 16) / 32;
        float v = 0.85f + ((row * 31 + col * 17) % 10) * 0.03f;
        var c = new Color(0.72f * v, 0.32f * v, 0.2f * v);
        if (y % 32 < 4 || x % 32 < 3) c *= 0.7f; return c;
    });
    Texture2D BrickTex() => PatternTex("brick", (x, y) =>
    {
        int row = y / 24; int col = (x + (row % 2) * 32) / 64;
        float v = 0.85f + ((row * 13 + col * 29) % 10) * 0.035f;
        var c = new Color(0.68f * v, 0.36f * v, 0.28f * v);
        if (y % 24 < 3 || (x + (row % 2) * 32) % 64 < 3) c = new Color(0.82f, 0.78f, 0.7f);
        return c;
    });
    Texture2D FacadeTex(int variant) => PatternTex("facade" + variant, (x, y) =>
    {
        var rnd = new System.Random(variant * 1000 + (x / 32) * 37 + (y / 42) * 91);
        bool win = x % 32 >= 7 && x % 32 < 25 && y % 42 >= 9 && y % 42 < 33;
        if (!win) return new Color(0.16f, 0.18f, 0.24f);
        float r = (float)rnd.NextDouble();
        if (r < 0.45f) return new Color(1f, 0.8f, 0.45f);
        if (r < 0.6f) return new Color(0.55f, 0.9f, 1f);
        return new Color(0.1f, 0.16f, 0.26f);
    });
    Texture2D ConcreteTex() => NoiseTex("concrete", new Color(0.42f, 0.44f, 0.48f), new Color(0.34f, 0.36f, 0.4f), 256, 5, 0.4f, 29);
    Texture2D CamoTex() => PatternTex("camo", (x, y) =>
    {
        float n = Mathf.Sin(x * 0.09f + Mathf.Sin(y * 0.07f) * 3f) + Mathf.Cos(y * 0.11f + x * 0.03f);
        if (n > 0.9f) return new Color(0.3f, 0.42f, 0.24f);
        if (n < -0.9f) return new Color(0.42f, 0.38f, 0.26f);
        return new Color(0.36f, 0.44f, 0.3f);
    });

    // ================= geometry helpers =================
    static readonly Dictionary<PrimitiveType, Mesh> primMeshes = new Dictionary<PrimitiveType, Mesh>();
    static Mesh PrimMesh(PrimitiveType t)
    {
        if (primMeshes.TryGetValue(t, out var m)) return m;
        var tmp = GameObject.CreatePrimitive(t);
        m = tmp.GetComponent<MeshFilter>().sharedMesh;
        Object.Destroy(tmp); primMeshes[t] = m; return m;
    }
    static GameObject Box(string name, Vector3 pos, Vector3 size, Material mat, Transform parent = null, bool collide = false)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = PrimMesh(PrimitiveType.Cube);
        var r = go.AddComponent<MeshRenderer>(); r.material = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        go.transform.localScale = size;
        if (parent) { go.transform.SetParent(parent, false); go.transform.localPosition = pos; }
        else go.transform.position = pos;
        if (collide) { var c = go.AddComponent<BoxCollider>(); c.size = Vector3.one; }
        return go;
    }
    static GameObject Prim(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat,
        Transform parent = null, Vector3 euler = default)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = PrimMesh(type);
        var r = go.AddComponent<MeshRenderer>(); r.material = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(euler);
        if (parent) { go.transform.SetParent(parent, false); go.transform.localPosition = pos; }
        else go.transform.position = pos;
        return go;
    }
    // static-geometry buckets: thousands of boxes -> a few dozen draw calls
    Dictionary<Material, List<CombineInstance>> buckets = new Dictionary<Material, List<CombineInstance>>();
    void BucketAdd(Material mat, PrimitiveType type, Vector3 pos, Vector3 scale, Vector3 euler = default)
    {
        if (!buckets.TryGetValue(mat, out var list)) { list = new List<CombineInstance>(); buckets[mat] = list; }
        list.Add(new CombineInstance { mesh = PrimMesh(type),
            transform = Matrix4x4.TRS(pos, Quaternion.Euler(euler), scale) });
    }
    void BoxS(Vector3 pos, Vector3 size, Material mat, Vector3 euler = default, bool collide = false)
    {
        BucketAdd(mat, PrimitiveType.Cube, pos, size, euler);
        if (collide)
        {
            var go = new GameObject("Collider");
            go.transform.SetParent(mapRoot, false);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(euler);
            go.AddComponent<BoxCollider>().size = size;
        }
    }
    void CylS(Vector3 pos, float diameter, float height, Material mat, Vector3 euler = default)
        => BucketAdd(mat, PrimitiveType.Cylinder, pos, new Vector3(diameter, height / 2f, diameter), euler);
    void CylBetween(Vector3 a, Vector3 b, float diameter, Material mat)
    {
        var d = b - a; float len = d.magnitude; if (len < 0.01f) return;
        if (!buckets.TryGetValue(mat, out var list)) { list = new List<CombineInstance>(); buckets[mat] = list; }
        list.Add(new CombineInstance { mesh = PrimMesh(PrimitiveType.Cylinder),
            transform = Matrix4x4.TRS((a + b) / 2f,
                Quaternion.FromToRotation(Vector3.up, d / len),
                new Vector3(diameter, len / 2f, diameter)) });
    }
    void SphS(Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
        => BucketAdd(mat, PrimitiveType.Sphere, pos, scale, euler);
    void AddBoxCollider(Vector3 pos, Vector3 size, Vector3 euler = default, string name = "Collider")
    {
        var go = new GameObject(name); go.transform.SetParent(mapRoot, false);
        go.transform.position = pos; go.transform.rotation = Quaternion.Euler(euler);
        go.AddComponent<BoxCollider>().size = size;
    }
    void AddCapsuleCollider(Vector3 pos, float radius, float height, string name = "Collider")
    {
        var go = new GameObject(name); go.transform.SetParent(mapRoot, false);
        go.transform.position = pos;
        var c = go.AddComponent<CapsuleCollider>(); c.radius = radius; c.height = height;
    }
    // Push a character (circle radius r at feet pos) out of every static
    // obstacle. Bots move by teleport-steering, so this is their collision.
    Vector3 ResolveObstacles(Vector3 pos, float radius)
    {
        Vector3 center = pos + Vector3.up * 0.95f;
        for (int iter = 0; iter < 2; iter++)
        {
            bool moved = false;
            foreach (var col in obstacles)
            {
                if (col == null || !col.enabled) continue;
                if (col.bounds.SqrDistance(center) > 1.2f) continue;
                Vector3 closest = col.ClosestPoint(center);
                Vector3 delta = center - closest; delta.y = 0;
                float d = delta.magnitude;
                if (d > radius) continue;
                if (d < 0.001f)
                {
                    // centre inside the collider: push away from its centre
                    delta = center - col.bounds.center; delta.y = 0;
                    if (delta.sqrMagnitude < 0.001f) delta = Vector3.right;
                    delta = delta.normalized;
                    float push = radius + 0.35f;
                    pos += delta * push; center += delta * push; moved = true;
                }
                else
                {
                    Vector3 push = delta / d * (radius - d);
                    pos += push; center += push; moved = true;
                }
            }
            if (!moved) break;
        }
        return pos;
    }
    void FinishBuckets()
    {
        foreach (var kv in buckets)
        {
            if (kv.Value.Count == 0) continue;
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(kv.Value.ToArray(), true, true);
            var go = new GameObject("Static_" + kv.Key.name);
            go.transform.SetParent(mapRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.material = kv.Key;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            r.receiveShadows = true;
        }
        buckets.Clear();
    }
    // pitched roof prism (ridge along local X)
    GameObject RoofPrism(Vector3 pos, float w, float h, float d, Material mat, float rotY = 0f)
    {
        float hw = w / 2f, hd = d / 2f;
        Vector3 A = new Vector3(-hw, 0, -hd), B = new Vector3(hw, 0, -hd),
                C = new Vector3(hw, 0, hd), D = new Vector3(-hw, 0, hd),
                R1 = new Vector3(-hw, h, 0), R2 = new Vector3(hw, h, 0);
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 e)
        {
            int i = verts.Count;
            verts.AddRange(new[] { a, b, c, e });
            uvs.AddRange(new[] { new Vector2(0, 0), new Vector2(w / 2f, 0), new Vector2(w / 2f, 1.6f), new Vector2(0, 1.6f) });
            tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            int i = verts.Count; verts.AddRange(new[] { a, b, c });
            uvs.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 1) });
            tris.AddRange(new[] { i, i + 1, i + 2 });
        }
        Quad(B, A, R1, R2); Quad(D, C, R2, R1); Tri(A, D, R1); Tri(C, B, R2);
        var mesh = new Mesh();
        mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var go = new GameObject("Roof");
        go.transform.SetParent(mapRoot, false);
        go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, rotY, 0);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.material = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return go;
    }
    static System.Collections.Generic.Dictionary<string, Material> signMatCache =
        new System.Collections.Generic.Dictionary<string, Material>();
    GameObject Sign(string text, Vector3 pos, float rotY, float size, Color color)
    {
        var go = new GameObject("Sign");
        go.transform.SetParent(mapRoot, false);
        go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, rotY, 0);
        var tm = go.AddComponent<TextMesh>();
        tm.text = text; tm.fontSize = 64; tm.characterSize = size * 0.16f;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        tm.color = Color.white; tm.fontStyle = FontStyle.Bold;
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        tm.font = font;
        // Depth-tested sign material: the default font material uses
        // GUI/Text Shader (ZTest Always), so labels showed THROUGH walls
        // and roofs (КЛУБ/БАР/АРЕНА/ХВИЛЯ visible from the other side of
        // a tower). Custom/SignText colours the glyphs from _Color and the
        // atlas alpha (the atlas RGB is black, so Unlit/Transparent and
        // Legacy Transparent/Diffuse both render black, invisible glyphs)
        // with a normal depth test, so a sign is hidden by any geometry
        // between it and the camera. tm.color is white so the material
        // colour is the exact neon colour (shader multiplies both).
        string key = $"sign{color.r:F2},{color.g:F2},{color.b:F2}";
        if (!signMatCache.TryGetValue(key, out var smat))
        {
            var sh = FindShader("Custom/SignText");
            smat = sh != null ? new Material(sh) : new Material(font.material);
            smat.mainTexture = font.material.mainTexture;
            smat.color = color;
            smat.renderQueue = 3000;
            signMatCache[key] = smat;
        }
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = smat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // Opaque sign board behind the text (child of the sign, so it
        // follows the sign's lifetime): the label is now a poster/sign
        // mounted ON a surface, never bare floating text. The TextMesh
        // mesh faces local -Z, so the board sits at local +Z (the wall
        // side); the text plane (local z=0) stays 0.02 in front of it.
        // Board sized to the real glyph advance (measured ~0.76-0.81 x
        // size per Cyrillic char, plus padding) so the word never spills
        // past the board's edges; height leaves room above/below the caps.
        float w = text.Length * size * 0.85f + size * 0.7f;
        float h = size * 1.35f;
        var plaqueMat = Mat(new Color(0.07f, 0.08f, 0.11f), 0.6f, 0f, color * 0.22f);
        var plaque = Prim("SignPlaque", PrimitiveType.Cube, new Vector3(0, 0, 0.06f),
            new Vector3(w, h, 0.08f), plaqueMat, go.transform);
        plaque.GetComponent<MeshRenderer>().shadowCastingMode =
            UnityEngine.Rendering.ShadowCastingMode.Off;
        var edgeMat = Mat(color, 0.35f, 0f, color * 1.6f);
        foreach (float ey in new[] { h / 2f - 0.035f, -(h / 2f - 0.035f) })
        {
            var edge = Prim("SignEdge", PrimitiveType.Cube, new Vector3(0, ey, 0.06f),
                new Vector3(w, 0.07f, 0.09f), edgeMat, go.transform);
            edge.GetComponent<MeshRenderer>().shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        return go;
    }

    // ================= lifecycle =================
    void Start()
    {
        Application.targetFrameRate = 120;
        Input.simulateMouseWithTouches = false;
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        whiteTex = Texture2D.whiteTexture;
        for (int i = 0; i < 7; i++) ammo[i] = Weapons[i].Mag;
        BuildEnvironment();
        BuildMap(0);
        BuildPlayer();
        BuildFx();
        BuildBots(9);
        foreach (var b in bots) RespawnBot(b, true);
        RespawnPlayer(true);
        gunRoot.gameObject.SetActive(false);
        sensMul = PlayerPrefs.GetFloat("sens", 1f);
        nickname = PlayerPrefs.GetString("nickname", "Гравець");
        if (string.IsNullOrWhiteSpace(nickname)) nickname = "Гравець";
        invertY = PlayerPrefs.GetInt("invertY", 0) == 1;
        baseFov = PlayerPrefs.GetFloat("fov", 74f);
        qualityPreset = PlayerPrefs.GetInt("quality", 3);
        crosshairColorIdx = PlayerPrefs.GetInt("crosshair", 0);
        ApplyQuality();
        LoadBinds();
        BuildMenuUI();
        BuildHudUI();
        RefreshInventoryHud();
        Debug.Log("ARENA_START_OK menu=" + (menuCanvasGo != null) + " cam=" + (camT != null));
#if UNITY_STANDALONE && !UNITY_EDITOR
        StartCoroutine(PlaceWindowDelayed());
#endif
    }
    System.Collections.IEnumerator PlaceWindowDelayed()
    {
        yield return null; yield return null; yield return null;
        try
        {
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            int savedDisplay = PlayerPrefs.GetInt("display", 0);
            if (savedDisplay > 0)
            {
                var layout = new List<DisplayInfo>();
                Screen.GetDisplayLayout(layout);
                if (savedDisplay < layout.Count)
                {
                    var disp = layout[savedDisplay];
                    Screen.MoveMainWindowTo(disp, new Vector2Int(
                        Mathf.Max(0, (disp.width - 1280) / 2),
                        Mathf.Max(0, (disp.height - 720) / 2)));
                }
            }
            Debug.Log("ARENA_WINDOW_OK " + Screen.width + "x" + Screen.height);
        }
        catch (System.Exception e) { Debug.LogWarning("ARENA_WINDOW_SKIP " + e.Message); }
    }
    void BuildEnvironment()
    {
        var skyShader = FindShader("Skybox/Procedural", "Skybox/Cubemap");
        if (skyShader != null)
        {
            skyMat = new Material(skyShader);
            skyMat.SetFloat("_SunSize", 0.05f); skyMat.SetFloat("_AtmosphereThickness", 1.1f);
            RenderSettings.skybox = skyMat;
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
        // PC high-end quality (Sasha RTX 5070 Ti; phone limits dropped)
        QualitySettings.shadowDistance = 140f;
        QualitySettings.shadowCascade4Split = new Vector3(0.05f, 0.14f, 0.34f);
        QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
        QualitySettings.shadowCascades = 4;
        QualitySettings.shadowProjection = ShadowProjection.StableFit;
        QualitySettings.antiAliasing = 8;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
        QualitySettings.pixelLightCount = 8;
        QualitySettings.realtimeReflectionProbes = true;
        QualitySettings.softParticles = true;
        QualitySettings.lodBias = 2.5f;
        QualitySettings.maximumLODLevel = 0;
        QualitySettings.vSyncCount = 0;
        sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.55f;
        sun.shadowBias = 0.015f; sun.shadowNormalBias = 0.12f; sun.shadowNearPlane = 0.5f;
        // soft bounce fill opposite the sun: lifts shadows, gentler modelling
        // (kept as a field so ApplyEnvironment can retune it per map/day-night)
        fillLight = new GameObject("Fill").AddComponent<Light>();
        var fill = fillLight;
        fill.type = LightType.Directional; fill.shadows = LightShadows.None;
        fill.intensity = 0.3f; fill.color = new Color(0.8f, 0.87f, 1f);
        fill.transform.rotation = Quaternion.Euler(35f, 140f, 0f);
        ApplyEnvironment(0);
    }
    Material skyDayMat, skyDuskMat;
    Material HdriSky(string name, float exposure = 1.05f)
    {
        // Custom gradient sky: 3-stop gradient + sun disc/glow + cirrus +
        // dithering (no banding/flat color). HDRI cubemap still drives
        // ambient/reflections in ApplyEnvironment.
        var shader = Resources.Load<Shader>("Shaders/SkyGradient");
        if (shader != null)
        {
            var m = new Material(shader);
            bool dusk = name.Contains("dusk");
            if (dusk)
            {
                m.SetColor("_TopColor", new Color(0.05f, 0.08f, 0.28f));
                m.SetColor("_MidColor", new Color(0.22f, 0.20f, 0.48f));
                m.SetColor("_HorizonColor", new Color(0.92f, 0.45f, 0.35f));
                m.SetColor("_GroundColor", new Color(0.08f, 0.08f, 0.14f));
                m.SetColor("_SunColor", new Color(1f, 0.55f, 0.35f));
                m.SetVector("_SunDir", new Vector4(0.55f, 0.16f, -0.4f, 0));
                // dusk clouds stay dark mauve: bright white puffs against
                // the night sky read as streaks/artifacts
                m.SetColor("_CloudTint", new Color(0.42f, 0.38f, 0.55f));
                m.SetFloat("_Exposure", 0.95f);
            }
            else
            {
                m.SetColor("_TopColor", new Color(0.10f, 0.27f, 0.60f));
                m.SetColor("_MidColor", new Color(0.30f, 0.50f, 0.79f));
                m.SetColor("_HorizonColor", new Color(0.76f, 0.84f, 0.90f));
                m.SetColor("_GroundColor", new Color(0.52f, 0.58f, 0.55f));
                m.SetColor("_SunColor", new Color(1f, 0.92f, 0.74f));
                m.SetVector("_SunDir", new Vector4(-0.33f, 0.62f, -0.72f, 0));
                m.SetColor("_CloudTint", new Color(1f, 1f, 1f));
                m.SetFloat("_Exposure", 1.0f);
            }
            return m;
        }
        var cube = Resources.Load<Cubemap>("Sky/" + name);
        if (cube == null) return null;
        var mm = new Material(FindShader("Skybox/Cubemap", "Skybox/Procedural"));
        if (mm.HasProperty("_Tex")) mm.SetTexture("_Tex", cube);
        if (mm.HasProperty("_Exposure")) mm.SetFloat("_Exposure", exposure);
        return mm;
    }
    void ApplyEnvironment(int map)
    {
        if (skyDayMat == null) skyDayMat = HdriSky("sky_day");
        if (skyDuskMat == null) skyDuskMat = HdriSky("sky_dusk", 0.32f);
        if (map != 1) // sunny day (village arena + BR wilds)
        {
            if (skyDayMat != null)
            {
                RenderSettings.skybox = skyDayMat;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
                // soft style: stronger ambient lifts the shadows so nothing
                // goes harsh black; sun slightly gentler than before
                RenderSettings.ambientIntensity = 0.70f;
                RenderSettings.reflectionIntensity = 1.0f;
                var cube = Resources.Load<Cubemap>("Sky/sky_day");
                if (cube != null)
                {
                    RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                    RenderSettings.customReflectionTexture = cube;
                }
            }
            if (skyMat) { skyMat.SetColor("_SkyTint", new Color(0.18f, 0.35f, 0.55f)); // Manus #2E5A8C
                skyMat.SetColor("_GroundColor", new Color(0.72f, 0.82f, 0.88f)); skyMat.SetFloat("_Exposure", 1.15f); }
            RenderSettings.ambientSkyColor = new Color(0.48f, 0.64f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.72f, 0.73f, 0.64f);
            RenderSettings.ambientGroundColor = new Color(0.46f, 0.54f, 0.38f);
            RenderSettings.fogColor = new Color(0.72f, 0.79f, 0.85f); // soft #B8CAD9
            RenderSettings.fogStartDistance = 55f; RenderSettings.fogEndDistance = 260f;
            sun.intensity = 1.25f; sun.color = new Color(1f, 0.92f, 0.80f);
            sun.transform.rotation = Quaternion.Euler(38f, 25f, 0f);
            if (fillLight) { fillLight.intensity = 0.38f; fillLight.color = new Color(0.8f, 0.87f, 1f); }
        }
        else // neon night
        {
            if (skyDuskMat != null)
            {
                RenderSettings.skybox = skyDuskMat;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
                // night reads darker than day so the neon pops, but ambient
                // stays high enough that shadows stay soft, never crushed
                RenderSettings.ambientIntensity = 0.50f;
                // wet roofs mirror the neon harder at night
                RenderSettings.reflectionIntensity = 1.25f;
                var cube = Resources.Load<Cubemap>("Sky/sky_dusk");
                if (cube != null)
                {
                    RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                    RenderSettings.customReflectionTexture = cube;
                }
            }
            if (skyMat) { skyMat.SetColor("_SkyTint", new Color(0.05f, 0.08f, 0.22f));
                skyMat.SetColor("_GroundColor", new Color(0.03f, 0.03f, 0.08f)); skyMat.SetFloat("_Exposure", 0.7f); }
            RenderSettings.ambientSkyColor = new Color(0.22f, 0.3f, 0.55f);
            RenderSettings.ambientEquatorColor = new Color(0.25f, 0.2f, 0.4f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.08f, 0.14f);
            RenderSettings.fogColor = new Color(0.04f, 0.055f, 0.10f); // Manus #0A0E1A
            RenderSettings.fogStartDistance = 55f; RenderSettings.fogEndDistance = 200f;
            sun.intensity = 0.45f; sun.color = new Color(0.60f, 0.70f, 1f);
            sun.transform.rotation = Quaternion.Euler(55f, 30f, 0f);
            // faint cool moonlight bounce only — neon stays the night accent
            if (fillLight) { fillLight.intensity = 0.12f; fillLight.color = new Color(0.55f, 0.65f, 1f); }
        }
        if (ambientSrc)
        {
            var want = map == 1 ? clipAmbientNight : clipAmbientDay;
            if (want != null && ambientSrc.clip != want) { ambientSrc.clip = want; ambientSrc.Play(); }
            ambientSrc.volume = map == 1 ? 0.3f : 0.34f;
        }
        DynamicGI.UpdateEnvironment();
    }
    void BuildClouds(int count, float yBase, Color tint, float spread)
    {
        var cloudMat = CardMat("cloud_card", new Color(tint.r, tint.g, tint.b, 0.5f), true);
        var cloudShade = CardMat("cloud_card", new Color(tint.r * 0.82f, tint.g * 0.87f, tint.b * 0.95f, 0.55f), true);
        for (int i = 0; i < count; i++)
        {
            var root = new GameObject("Cloud").transform;
            root.SetParent(mapRoot, false);
            root.position = new Vector3(Random.Range(-spread, spread), yBase + Random.Range(-4f, 9f),
                Random.Range(-spread, spread));
            float baseS = Random.Range(36f, 60f);
            float cloudYaw = Random.Range(0f, 180f);
            // face the puffs north/south at build time (yaw ~0/60): zone
            // screenshots render before any Update ticks, so the build-time
            // orientation must already be sliver-free; UpdateAmbient then
            // billboards them per-frame during play.
            root.rotation = Quaternion.Euler(0f, -cloudYaw, 0f);
            for (int k = 0; k < 6; k++)
            {
                var puff = Prim("CloudCard", PrimitiveType.Quad,
                    new Vector3((k % 3 - 1) * baseS * 0.34f, Random.Range(-1f, 2f) - (k % 3 == 1 ? 0f : 1.2f), Random.Range(-3f, 3f)),
                    new Vector3(baseS, baseS * 0.30f, 1f),
                    k % 3 == 1 ? cloudMat : cloudShade, root,
                    new Vector3(0, cloudYaw + (k / 3) * 60f + Random.Range(-8f, 8f), 0));
                puff.GetComponent<MeshRenderer>().shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            clouds.Add(root); cloudSpeed.Add(Random.Range(0.7f, 1.6f)); cloudBaseYaw.Add(cloudYaw);
        }
    }
    void UpdateAmbient(float dt)
    {
        // billboard clouds toward the camera (cylindrical, Y only): a
        // cloud puff is a vertical quad, and near edge-on to the camera it
        // collapses into a thin bright vertical hairline in the sky. The
        // root yaw is set so the k<3 puffs face the camera and the k>=3
        // puffs sit 60° off — never a sliver, from any angle.
        float camYaw = camT ? camT.eulerAngles.y : 0f;
        for (int i = 0; i < clouds.Count; i++)
        {
            var c = clouds[i]; if (!c) continue;
            c.position += Vector3.right * cloudSpeed[i] * dt;
            if (c.position.x > 190f) c.position = new Vector3(-190f, c.position.y, c.position.z);
            if (i < cloudBaseYaw.Count) c.rotation = Quaternion.Euler(0f, camYaw - cloudBaseYaw[i], 0f);
        }
        foreach (var wm in waterMats)
            if (wm) wm.mainTextureOffset = new Vector2(Time.time * 0.03f, Time.time * 0.017f);
        float blink = (Mathf.Sin(Time.time * 2.6f) > 0.4f) ? 1f : 0.25f;
        foreach (var b in blinkers) if (b) b.localScale = Vector3.one * 0.42f * blink;
        for (int i = 0; i < cars.Count; i++)
        {
            var car = cars[i]; if (!car) continue;
            car.position += car.forward * (7f + i) * dt;
            if (Mathf.Abs(car.position.x) > 95f || Mathf.Abs(car.position.z) > 95f)
                car.position = new Vector3(-car.position.x * 0.95f, car.position.y, car.position.z);
        }
        foreach (var p in pickups)
        {
            if (!p.t) continue;
            bool ready = Time.time >= p.readyAt;
            p.t.gameObject.SetActive(ready);
            if (ready)
            {
                p.t.Rotate(0, 110f * dt, 0);
                p.t.position = p.home + Vector3.up * Mathf.Sin(Time.time * 2.4f + p.home.x) * 0.14f;
            }
        }
        foreach (var cp in capPoints)
        {
            if (cp.flag) cp.flag.localScale = new Vector3(1.5f, 0.9f + Mathf.Sin(Time.time * 5f + cp.pos.x) * 0.08f, 0.08f);
        }
    }

    // ================= map building =================
    void BuildMap(int map)
    {
        if (builtMap == map && mapRoot) return;
        if (mapRoot) Object.DestroyImmediate(mapRoot.gameObject);
        mapRoot = new GameObject("Map").transform;
        builtMap = map; mapId = map;
        spawns.Clear(); waypoints.Clear(); nodes.Clear(); areas.Clear();
        clouds.Clear(); cloudSpeed.Clear(); cloudBaseYaw.Clear(); blinkers.Clear(); cars.Clear();
        pickups.Clear(); capPoints.Clear(); graph = null;
        buckets.Clear();
        Random.InitState(map == 0 ? 12345 : map == 1 ? 67890 : 24680);
        waterMats.Clear();
        ApplyEnvironment(map);
        if (map == 0) BuildSandyMap(); else if (map == 1) BuildNeonMap(); else if (map == 3) BuildBombMap(); else BuildBrMap();
        FinishBuckets();
        obstacles.Clear();
        foreach (var col in mapRoot.GetComponentsInChildren<Collider>())
            if (!col.isTrigger && !(col is MeshCollider)) obstacles.Add(col);
        Debug.Log("ARENA_MAP_OK map=" + map + " colliders=" + obstacles.Count +
                  " spawns=" + spawns.Count + " waypoints=" + waypoints.Count);
        BuildPickupsAndPoints();
        BuildZoneVisual();
        // realtime reflection probe for wet roofs / glass / metal / water
        var probeGo = new GameObject("ReflectionProbe");
        probeGo.transform.SetParent(mapRoot, false);
        probeGo.transform.position = map == 1 ? new Vector3(0, 42, 0) : new Vector3(0, 12, 0);
        var probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
        probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.OnAwake;
        probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        probe.resolution = 512;
        probe.size = map == 1 ? new Vector3(140, 90, 140) : new Vector3(160, 70, 160);
        probe.intensity = map == 1 ? 1.3f : 1.0f;
        probe.RenderProbe();
    }
    void AddPickup(Vector3 pos, int kind)
    {
        // Detailed Blender prefabs first; the old primitive boxes/cylinders
        // (white medkit box, glowing cyan shield cylinder) are the fallback.
        if (kind == 0)
        {
            var mk = SpawnPrefab("Medkit", pos, Quaternion.identity, Vector3.one);
            if (mk != null)
            {
                pickups.Add(new Pickup { t = mk.transform, kind = kind, readyAt = 0, home = pos });
                return;
            }
        }
        else if (kind == 1)
        {
            var cell = SpawnPrefab("ShieldCell", pos, Quaternion.identity, Vector3.one);
            if (cell != null)
            {
                pickups.Add(new Pickup { t = cell.transform, kind = kind, readyAt = 0, home = pos });
                return;
            }
        }
        var root = new GameObject(kind == 0 ? "Medkit" : kind == 1 ? "ShieldCell" : "WeaponLoot").transform;
        root.SetParent(mapRoot, false); root.position = pos;
        if (kind == 0)
        {
            var white = Mat(Color.white, 0.6f);
            var red = Mat(new Color(0.9f, 0.15f, 0.15f), 0.5f, 0f, new Color(0.9f, 0.1f, 0.1f) * 0.8f);
            Box("MedBox", Vector3.zero, new Vector3(0.72f, 0.52f, 0.72f), white, root);
            Box("CrossV", Vector3.zero, new Vector3(0.24f, 0.56f, 0.76f), red, root);
            Box("CrossH", Vector3.zero, new Vector3(0.76f, 0.56f, 0.24f), red, root);
        }
        else if (kind >= 10)
        {
            int wi = kind - 10;
            var glowCols = new[] { new Color(0.9f, 0.8f, 0.3f), new Color(0.3f, 0.9f, 0.45f),
                new Color(0.95f, 0.5f, 0.2f), new Color(0.3f, 0.75f, 1f),
                new Color(0.85f, 0.35f, 0.95f), new Color(1f, 0.3f, 0.3f), new Color(0.9f, 0.9f, 0.9f) };
            var glow = Mat(glowCols[wi % 7], 0.35f, 0.1f, glowCols[wi % 7] * 1.5f);
            var darkM = Mat(new Color(0.16f, 0.17f, 0.19f), 0.4f, 0.7f);
            Box("LootCrate", new Vector3(0, -0.62f, 0), new Vector3(1.15f, 0.5f, 0.8f),
                TexMat("crate", WoodTex(), new Color(1.1f, 0.95f, 0.8f), 1, 1), root);
            Box("LootGunBody", Vector3.zero, new Vector3(0.1f, 0.16f, 0.95f), darkM, root);
            Prim("LootBarrel", PrimitiveType.Cylinder, new Vector3(0, 0.03f, 0.68f),
                new Vector3(0.055f, 0.24f, 0.055f), darkM, root, new Vector3(90f, 0, 0));
            Box("LootMag", new Vector3(0, -0.2f, 0.08f), new Vector3(0.08f, 0.28f, 0.14f), glow, root);
            Box("LootStock", new Vector3(0, -0.02f, -0.62f), new Vector3(0.09f, 0.18f, 0.32f), glow, root);
            Box("LootSight", new Vector3(0, 0.16f, 0), new Vector3(0.08f, 0.12f, 0.24f), darkM, root);
            Prim("LootRing", PrimitiveType.Cylinder, new Vector3(0, -0.85f, 0),
                new Vector3(2.2f, 0.05f, 2.2f), glow, root);
        }
        else
        {
            var blue = Mat(new Color(0.18f, 0.45f, 0.85f), 0.3f, 0.2f, new Color(0.12f, 0.4f, 0.8f) * 0.9f);
            Prim("Cell", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.44f, 0.34f, 0.44f), blue, root);
            Box("CellCore", Vector3.zero, new Vector3(0.16f, 0.78f, 0.16f),
                Mat(Color.white, 0.3f, 0f, new Color(0.7f, 0.9f, 1f) * 1.5f), root);
        }
        pickups.Add(new Pickup { t = root, kind = kind, readyAt = 0, home = pos });
    }
    void AddCapPoint(Vector3 pos, string letter)
    {
        var cp = new CapPoint { pos = pos, letter = letter };
        cp.root = new GameObject("CapPoint" + letter).transform;
        cp.root.SetParent(mapRoot, false);
        cp.ringMat = new Material(FindShader("Standard", "Unlit/Color"));
        cp.ringMat.color = new Color(0.9f, 0.9f, 0.9f, 0.4f); MakeTransparent(cp.ringMat, true);
        cp.ringMat.EnableKeyword("_EMISSION"); cp.ringMat.SetColor("_EmissionColor", Color.white * 0.7f);
        // detailed stone/metal platform instead of a plain white cylinder;
        // only a thin ownership-colour disc remains on top of it.
        var capBase = SpawnPrefab("CapBase", pos, Quaternion.identity, Vector3.one);
        if (capBase != null) { capBase.transform.SetParent(cp.root, true); MarkStatic(capBase); }
        var disc = Prim("CapDisc", PrimitiveType.Cylinder, pos + Vector3.up * 0.28f,
            new Vector3(9.2f, 0.05f, 9.2f), cp.ringMat, cp.root);
        disc.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var poleMat = Mat(new Color(0.25f, 0.27f, 0.3f), 0.4f, 0.6f);
        Prim("CapPole", PrimitiveType.Cylinder, pos + Vector3.up * 2.2f, new Vector3(0.16f, 2.2f, 0.16f), poleMat, cp.root);
        Prim("CapFinial", PrimitiveType.Sphere, pos + Vector3.up * 3.35f, Vector3.one * 0.22f,
            Mat(new Color(0.9f, 0.75f, 0.3f), 0.3f, 0.8f), cp.root);
        cp.flagMat = Mat(Color.white, 0.7f, 0f, Color.white * 0.5f);
        // flag material must be unique per point (color changes): clone
        cp.flagMat = new Material(cp.flagMat);
        cp.flag = Box("CapFlag", pos + new Vector3(0.8f, 3.9f, 0), new Vector3(1.5f, 0.9f, 0.08f), cp.flagMat, cp.root).transform;
        var signGo = Sign(letter, pos + Vector3.up * 5.6f, 0f, 2.6f, Color.white);
        signGo.transform.SetParent(cp.root, true);
        cp.root.gameObject.SetActive(false);
        capPoints.Add(cp);
    }
    void SetCapPointVisual(CapPoint cp)
    {
        Color c = cp.owner == 0 ? new Color(1f, 0.3f, 0.25f) : cp.owner == 1 ? new Color(0.3f, 0.55f, 1f) : Color.white;
        cp.ringMat.color = new Color(c.r, c.g, c.b, 0.42f);
        cp.ringMat.SetColor("_EmissionColor", c * 0.9f);
        cp.flagMat.color = c; cp.flagMat.SetColor("_EmissionColor", c * 0.6f);
    }
    void BuildZoneVisual()
    {
        var zm = new Material(FindShader("Standard", "Unlit/Color"));
        zm.color = new Color(0.35f, 0.8f, 1f, 0.16f); MakeTransparent(zm, true);
        zm.EnableKeyword("_EMISSION"); zm.SetColor("_EmissionColor", new Color(0.2f, 0.6f, 1f) * 0.8f);
        zoneWall = Prim("ZoneWall", PrimitiveType.Cylinder, Vector3.zero, Vector3.one, zm, mapRoot).transform;
        zoneWall.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        zoneWall.gameObject.SetActive(false);
        var ringGo = new GameObject("ZoneRing");
        ringGo.transform.SetParent(mapRoot, false);
        zoneRing = ringGo.AddComponent<LineRenderer>();
        zoneRing.positionCount = 49; zoneRing.loop = true;
        zoneRing.startWidth = 0.35f; zoneRing.endWidth = 0.35f;
        zoneRing.material = Mat(new Color(0.4f, 0.85f, 1f), 0.3f, 0f, new Color(0.2f, 0.7f, 1f) * 2f);
        zoneRing.gameObject.SetActive(false);
    }
    void BuildPickupsAndPoints()
    {
        if (mapId == 3)
        {
            foreach (var pp in new[] { new Vector3(0, 0.8f, -20), new Vector3(0, 0.8f, 20),
                     new Vector3(-14, 0.8f, 0), new Vector3(14, 0.8f, 0) }) AddPickup(pp, 0);
            foreach (var pp in new[] { new Vector3(-22, 0.8f, -20), new Vector3(8, 0.8f, 20) }) AddPickup(pp, 1);
        }
        else if (mapId == 2)
        {
            AddCapPoint(new Vector3(0, TerrainHeight(0, 0), 0), "A");
            AddCapPoint(new Vector3(-58, TerrainHeight(-58, 38), 38), "B");
            AddCapPoint(new Vector3(55, TerrainHeight(55, 52), 52), "C");
        }
        else if (mapId == 0)
        {
            foreach (var p in new[] { new Vector3(-8, 0.8f, -8), new Vector3(8, 0.8f, 8),
                     new Vector3(-24, 0.8f, 12), new Vector3(24, 0.8f, -12) }) AddPickup(p, 0);
            foreach (var p in new[] { new Vector3(8, 0.8f, -8), new Vector3(-8, 0.8f, 8),
                     new Vector3(0, 0.8f, -26), new Vector3(0, 0.8f, 26) }) AddPickup(p, 1);
            AddCapPoint(new Vector3(-21, 0, -21), "A");
            AddCapPoint(new Vector3(0, 0, 0), "B");
            AddCapPoint(new Vector3(21, 0, 21), "C");
        }
        else
        {
            // pickups/points sit on tower roofs (heights set in BuildNeonMap via nodes)
            AddPickup(nodes[0] + Vector3.up * 1f, 0);
            AddPickup(nodes[8] + Vector3.up * 1f, 0);
            AddPickup(nodes[2] + Vector3.up * 1f, 1);
            AddPickup(nodes[6] + Vector3.up * 1f, 1);
            AddPickup(nodes[4] + new Vector3(4, 1f, 4), 0);
            AddPickup(nodes[4] + new Vector3(-4, 1f, -4), 1);
            AddCapPoint(nodes[0], "A");
            AddCapPoint(nodes[4], "B");
            AddCapPoint(nodes[8], "C");
        }
        foreach (var cp in capPoints) SetCapPointVisual(cp);
    }

    // ================= CS-style enclosed bomb city (quality reference) =================
    void BuildBombMap()
    {
        // Enclosed 86x66 city: perimeter buildings/walls (cannot escape),
        // three lanes (A street z=-20, mid z=0, B street z=+20), sites A/B
        // on the defender (east) side, attackers spawn west. HDRI sky +
        // soft volumetric-looking cloud cards above the streets.
        var asphalt = TexMat("asphaltBomb", AsphaltTex(), new Color(0.34f, 0.36f, 0.41f), 24, 18, 0.82f);
        var concrete = TexMat("concreteBomb", ConcreteTex(), new Color(1.02f, 1.0f, 0.96f), 20, 16);
        var dirt = TexMat("dirtBomb", DirtTex(), new Color(0.95f, 0.88f, 0.78f), 18, 14);
        BoxS(new Vector3(0, -0.3f, 0), new Vector3(92, 0.6f, 72), asphalt, collide: true);
        // sidewalks + lane paint
        var walk = TexMat("plasterWalk", PlasterTex(), new Color(0.52f, 0.50f, 0.47f), 34, 1);
        foreach (float lz in new[] { -20f, 0f, 20f })
        {
            BoxS(new Vector3(0, 0.03f, lz - 5.6f), new Vector3(86, 0.1f, 2.2f), walk);
            BoxS(new Vector3(0, 0.03f, lz + 5.6f), new Vector3(86, 0.1f, 2.2f), walk);
            var paint = Mat(new Color(0.40f, 0.34f, 0.14f), 0.85f);
            for (int i = -8; i <= 8; i++)
                BoxS(new Vector3(i * 5f, 0.012f, lz), new Vector3(2.4f, 0.02f, 0.26f), paint);
            var cross = Mat(new Color(0.46f, 0.47f, 0.48f), 0.85f);
            for (int i = -2; i <= 2; i++)
                BoxS(new Vector3(-30f, 0.012f, lz + i * 1.7f), new Vector3(3.2f, 0.02f, 0.8f), cross);
        }
        // dirt / grime decals on streets
        var decalMat = CardMat("radial_alpha", new Color(0.16f, 0.13f, 0.10f, 0.68f), true);
        for (int i = 0; i < 150; i++)
        {
            float x = Random.Range(-40f, 40f);
            float z = new[] { -20f, 0f, 20f }[Random.Range(0, 3)] + Random.Range(-4.5f, 4.5f);
            float sc = Random.Range(3f, 9f);
            QuadS(new Vector3(x, 0.06f + i * 0.0004f, z), new Vector2(sc, sc * 0.7f), decalMat,
                new Vector3(90f, Random.Range(0f, 180f), 0));
        }

        var manhole = TexMat("metalManhole", ConcreteTex(), new Color(0.3f, 0.32f, 0.36f), 2, 2, 0.5f);
        foreach (float lz in new[] { -20f, 0f, 20f })
            for (int i = -3; i <= 3; i++)
            {
                CylS(new Vector3(i * 11f + 3f, 0.055f, lz + 2.2f), 1.15f, 0.05f, manhole);
                BoxS(new Vector3(i * 11f - 4f, 0.05f, lz - 4.4f), new Vector3(1.5f, 0.05f, 0.55f), manhole);
            }
        Material[] facades = {
            TexMat("plasterBombA", PlasterTex(), new Color(0.74f, 0.67f, 0.59f), 5, 6),
            TexMat("brickBomb", BrickTex(), new Color(0.95f, 0.89f, 0.85f), 2.2f, 2.6f),
            TexMat("plasterBombB", PlasterTex(), new Color(0.64f, 0.68f, 0.72f), 5, 6),
            TexMat("concreteBombB", ConcreteTex(), new Color(0.77f, 0.74f, 0.70f), 3, 4),
            TexMat("plasterBombC", PlasterTex(), new Color(0.74f, 0.64f, 0.57f), 5, 6),
            TexMat("brickBombB", BrickTex(), new Color(0.86f, 0.83f, 0.88f), 2.2f, 2.6f),
        };
        var roofMat = TexMat("roofBomb", RoofTex(), new Color(0.95f, 0.9f, 0.88f), 5, 5);
        var glassMat = Mat(new Color(0.05f, 0.09f, 0.14f), 0.07f, 0.9f);
        var glassTop = Mat(new Color(0.28f, 0.42f, 0.58f), 0.05f, 0.9f);
        var revealMat = Mat(new Color(0.10f, 0.10f, 0.11f), 0.9f);
        var glassWarm = Mat(new Color(0.55f, 0.38f, 0.18f), 0.35f, 0.1f, new Color(0.95f, 0.58f, 0.24f) * 0.30f);
        var trimMat = TexMat("plasterTrim", PlasterTex(), new Color(0.48f, 0.46f, 0.43f), 4, 1);
        var darkMetal = TexMat("metalBomb", ConcreteTex(), new Color(0.42f, 0.46f, 0.52f), 3, 3, 0.45f);
        var interiorWall = TexMat("plasterInterior", PlasterTex(), new Color(0.62f, 0.54f, 0.44f), 4, 2);
        var interiorFloor = TexMat("woodInterior", WoodTex(), new Color(0.60f, 0.48f, 0.36f), 5, 5);
        var interiorCeil = Mat(new Color(0.82f, 0.76f, 0.66f), 0.92f, 0f,
            new Color(0.58f, 0.50f, 0.38f) * 0.5f);
        var doorMat = TexMat("woodDoor", WoodTex(), new Color(0.52f, 0.36f, 0.22f), 1, 2);
        var windowGlass = Mat(new Color(0.20f, 0.40f, 0.58f, 0.68f), 0.06f, 0.2f,
            new Color(0.35f, 0.55f, 0.75f) * 0.12f);
        MakeTransparent(windowGlass, true); windowGlass.renderQueue = 3050;
        mapBound = 44f; fallDeathY = -30f;
        int bIdx = 0;
        void Building(float cx, float cz, float w, float d, float h, bool windows = true,
            bool enterable = false)
        {
            var facade = facades[bIdx % facades.Length]; bIdx++;
            if (!enterable)
                BoxS(new Vector3(cx, h / 2f, cz), new Vector3(w, h, d), facade, collide: true);
            else
            {
                // ground floor is a real room: walls with door openings on
                // BOTH street sides (enter one door, exit the other),
                // interior floor/walls/ceiling/light/furniture; solid
                // upper floors above the ceiling slab.
                const float ceilY = 3.3f, doorW = 1.7f, doorH = 2.55f, wallT = 0.38f;
                BoxS(new Vector3(cx, (ceilY + h) / 2f, cz),
                    new Vector3(w, h - ceilY, d), facade, collide: true);
                float segW = (w - doorW) / 2f;
                foreach (float side in new[] { -1f, 1f })
                {
                    float wz = cz + side * (d / 2f - wallT / 2f);
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        float segX = cx + sx * (doorW / 2f + segW / 2f);
                        BoxS(new Vector3(segX, ceilY / 2f, wz),
                            new Vector3(segW, ceilY, wallT), facade, collide: true);
                        BoxS(new Vector3(segX, ceilY / 2f, wz - side * (wallT / 2f + 0.05f)),
                            new Vector3(segW, ceilY, 0.07f), interiorWall);
                    }
                    BoxS(new Vector3(cx, (doorH + ceilY) / 2f, wz),
                        new Vector3(doorW, ceilY - doorH, wallT), facade, collide: true);
                    // door frame + threshold + open door leaf flat inside
                    foreach (float sx in new[] { -1f, 1f })
                        BoxS(new Vector3(cx + sx * (doorW / 2f + 0.07f), doorH / 2f,
                                cz + side * (d / 2f + 0.03f)),
                            new Vector3(0.16f, doorH + 0.1f, 0.22f), trimMat);
                    BoxS(new Vector3(cx, doorH + 0.08f, cz + side * (d / 2f + 0.03f)),
                        new Vector3(doorW + 0.3f, 0.18f, 0.22f), trimMat);
                    BoxS(new Vector3(cx, 0.045f, cz + side * (d / 2f + 0.35f)),
                        new Vector3(doorW + 0.5f, 0.09f, 1.1f), trimMat);
                    var leaf = SpawnPrefab("DoorUnit",
                        new Vector3(cx - doorW / 2f - 0.72f, 0.03f,
                            cz + side * (d / 2f - wallT - 0.10f)),
                        Quaternion.Euler(0, side > 0 ? 180f : 0f, 0), Vector3.one);
                    if (leaf != null) MarkStatic(leaf);
                    else
                        BoxS(new Vector3(cx - doorW / 2f - 0.72f, doorH / 2f,
                                cz + side * (d / 2f - wallT - 0.10f)),
                            new Vector3(1.45f, doorH - 0.08f, 0.07f), doorMat);
                    BoxS(new Vector3(cx - doorW / 2f - 1.32f, 1.05f,
                            cz + side * (d / 2f - wallT - 0.16f)),
                        new Vector3(0.16f, 0.07f, 0.07f),
                        Mat(new Color(0.9f, 0.75f, 0.3f), 0.3f, 0.8f));
                    // detailed striped awning (Blender prefab) over each door;
                    // the old 6 flat striped slabs floated ~3 m up with no
                    // brackets, valance or rods.
                    var awn = SpawnPrefab("Awning",
                        new Vector3(cx, doorH + 0.55f, cz + side * (d / 2f + 0.02f)),
                        Quaternion.Euler(0, side > 0 ? 0f : 180f, 0), Vector3.one);
                    if (awn != null) MarkStatic(awn);
                    else
                    {
                        for (int sl = 0; sl < 6; sl++)
                            BoxS(new Vector3(cx - (doorW + 1.1f) / 2f +
                                    (sl + 0.5f) * (doorW + 1.1f) / 6f,
                                    doorH + 0.42f, cz + side * (d / 2f + 0.55f)),
                                new Vector3((doorW + 1.1f) / 6f - 0.02f, 0.07f, 1.25f),
                                Mat(sl % 2 == 0 ? new Color(0.62f, 0.24f, 0.20f)
                                                : new Color(0.92f, 0.88f, 0.80f), 0.85f),
                                new Vector3(side * 16f, 0, 0));
                        foreach (float sx in new[] { -1f, 1f })
                            CylBetween(new Vector3(cx + sx * (doorW / 2f + 0.45f), doorH + 0.05f,
                                    cz + side * (d / 2f + 0.05f)),
                                new Vector3(cx + sx * (doorW / 2f + 0.45f), doorH + 0.30f,
                                    cz + side * (d / 2f + 1.05f)), 0.045f, darkMetal);
                    }
                    // ground windows beside the door (detailed prefab with
                    // shutters + flower box; old flat reveal/glass boxes kept
                    // only as fallback)
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        float wx = cx + sx * Mathf.Min(w * 0.33f, doorW / 2f + 1.55f);
                        if (Mathf.Abs(wx - cx) + 0.75f > w / 2f) continue;
                        float fz = cz + side * (d / 2f);
                        var wu = SpawnPrefab("WindowUnit", new Vector3(wx, 1.92f, fz + side * 0.02f),
                            Quaternion.Euler(0, side > 0 ? 0f : 180f, 0), Vector3.one);
                        if (wu != null) { MarkStatic(wu); continue; }
                        BoxS(new Vector3(wx, 1.92f, fz + side * 0.02f),
                            new Vector3(1.34f, 1.52f, 0.09f), revealMat);
                        BoxS(new Vector3(wx, 1.92f, fz + side * 0.055f),
                            new Vector3(1.16f, 1.34f, 0.05f), windowGlass);
                        BoxS(new Vector3(wx, 1.92f, fz + side * 0.09f),
                            new Vector3(0.06f, 1.34f, 0.06f), trimMat);
                        BoxS(new Vector3(wx, 1.92f, fz + side * 0.09f),
                            new Vector3(1.16f, 0.06f, 0.06f), trimMat);
                        BoxS(new Vector3(wx, 1.10f, fz + side * 0.14f),
                            new Vector3(1.45f, 0.13f, 0.3f), trimMat);
                    }
                }
                foreach (float side in new[] { -1f, 1f })
                {
                    float wx = cx + side * (w / 2f - wallT / 2f);
                    BoxS(new Vector3(wx, ceilY / 2f, cz),
                        new Vector3(wallT, ceilY, d - wallT * 2f), facade, collide: true);
                    BoxS(new Vector3(wx - side * (wallT / 2f + 0.05f), ceilY / 2f, cz),
                        new Vector3(0.07f, ceilY, d - wallT * 2f), interiorWall);
                }
                // interior floor / ceiling / beams / rug — ceiling slab is
                // inset 0.1 m from the wall faces: flush it was coplanar
                // with the wall and its bright emissive edge z-fought into
                // the white diagonal bands on the facades
                BoxS(new Vector3(cx, 0.06f, cz), new Vector3(w - 0.4f, 0.12f, d - 0.4f),
                    interiorFloor);
                BoxS(new Vector3(cx, ceilY + 0.06f, cz), new Vector3(w - 0.2f, 0.2f, d - 0.2f),
                    interiorCeil, collide: true);
                for (int bi = 0; bi < 4; bi++)
                    BoxS(new Vector3(cx, ceilY - 0.13f,
                            cz - d / 2f + (bi + 0.5f) * d / 4f),
                        new Vector3(w - 0.6f, 0.24f, 0.22f), interiorFloor);
                BoxS(new Vector3(cx + w * 0.22f, 0.135f, cz),
                    new Vector3(w * 0.34f, 0.03f, d * 0.55f),
                    TexMat("dirtRug", DirtTex(), new Color(0.48f, 0.20f, 0.18f), 3, 3));
                // warm interior light + hanging lamp
                var lampGo = new GameObject("InteriorLight");
                lampGo.transform.SetParent(mapRoot, false);
                lampGo.transform.position = new Vector3(cx, 2.75f, cz);
                var il = lampGo.AddComponent<Light>();
                il.type = LightType.Point; il.color = new Color(1f, 0.82f, 0.58f);
                // range hugs the room (half-diagonal ~0.62*max(w,d)): the old
                // 1.25x range leaked warm light through the walls onto the street
                il.range = Mathf.Max(w, d) * 0.8f; il.intensity = 0.95f;
                il.shadows = LightShadows.None;
                CylS(new Vector3(cx, 3.05f, cz), 0.05f, 0.5f, darkMetal);
                SphS(new Vector3(cx, 2.72f, cz), Vector3.one * 0.44f,
                    Mat(new Color(1f, 0.85f, 0.58f), 0.35f, 0f,
                        new Color(1f, 0.76f, 0.42f) * 2.6f));
                // furniture kept clear of the door-to-door corridor
                float tx = cx - w * 0.28f, tz = cz - d * 0.18f;
                BoxS(new Vector3(tx, 0.78f, tz), new Vector3(2.2f, 0.1f, 1.15f),
                    doorMat, collide: true);
                foreach (float lx in new[] { -0.95f, 0.95f })
                    foreach (float lz in new[] { -0.45f, 0.45f })
                        BoxS(new Vector3(tx + lx, 0.39f, tz + lz),
                            new Vector3(0.1f, 0.78f, 0.1f), doorMat);
                BoxS(new Vector3(tx + 0.4f, 0.95f, tz), new Vector3(0.55f, 0.24f, 0.4f),
                    Mat(new Color(0.25f, 0.45f, 0.72f), 0.7f));
                float kx = cx + w * 0.30f, kz = cz + d * 0.24f;
                BoxS(new Vector3(kx, 0.55f, kz), new Vector3(1.1f, 1.1f, 1.1f),
                    TexMat("crateInterior", WoodTex(), Color.white, 1, 1),
                    new Vector3(0, 14f, 0), collide: true);
                BoxS(new Vector3(kx - 0.15f, 1.5f, kz + 0.1f),
                    new Vector3(0.85f, 0.8f, 0.85f),
                    TexMat("crateInterior2", WoodTex(), new Color(1.05f, 0.92f, 0.8f), 1, 1),
                    new Vector3(0, -9f, 0), collide: true);
                // shelf with colourful boxes/books on the east wall
                float shx = cx + w / 2f - wallT - 0.32f;
                for (int sh = 0; sh < 3; sh++)
                {
                    BoxS(new Vector3(shx, 0.85f + sh * 0.72f, cz - d * 0.22f),
                        new Vector3(0.5f, 0.07f, 2.4f), doorMat);
                    for (int bk = 0; bk < 5; bk++)
                        BoxS(new Vector3(shx, 1.08f + sh * 0.72f,
                                cz - d * 0.22f - 0.95f + bk * 0.48f),
                            new Vector3(0.34f, 0.42f, 0.3f),
                            Mat(new Color(0.35f + bk * 0.13f, 0.42f, 0.72f - bk * 0.1f), 0.75f));
                }
                // poster on the west wall
                BoxS(new Vector3(cx - w / 2f + wallT + 0.06f, 1.95f, cz + d * 0.15f),
                    new Vector3(0.05f, 1.25f, 0.95f),
                    Mat(new Color(0.20f, 0.52f, 0.78f), 0.6f, 0f,
                        new Color(0.15f, 0.42f, 0.72f) * 0.45f));
            }
            // cornice + parapet + roof slab + rooftop boxes (AC units)
            BoxS(new Vector3(cx, h + 0.22f, cz), new Vector3(w + 0.7f, 0.45f, d + 0.7f), trimMat);
            BoxS(new Vector3(cx, h + 0.55f, cz), new Vector3(w - 0.6f, 0.3f, d - 0.6f), roofMat);
            int tileRows = Mathf.Max(3, Mathf.FloorToInt(d / 0.85f));
            for (int tr = 0; tr < tileRows; tr++)
            {
                float tz = cz - d / 2f + 0.7f + tr * ((d - 1.4f) / Mathf.Max(1, tileRows - 1));
                CylS(new Vector3(cx, h + 0.78f, tz), 0.34f, w - 1.1f, roofMat,
                    new Vector3(0, 0, 90f));
            }
            for (int i = 0; i < 3; i++)
                BoxS(new Vector3(cx + Random.Range(-w / 3f, w / 3f), h + 1.05f,
                        cz + Random.Range(-d / 3f, d / 3f)),
                    new Vector3(1.5f, 0.8f, 1.2f), darkMetal);
            // ground-floor plinth (split at doors when enterable)
            if (!enterable)
                BoxS(new Vector3(cx, 0.55f, cz), new Vector3(w + 0.35f, 1.1f, d + 0.35f), trimMat);
            else
            {
                float segW2 = (w - 1.7f) / 2f;
                foreach (float side in new[] { -1f, 1f })
                {
                    foreach (float sx in new[] { -1f, 1f })
                        BoxS(new Vector3(cx + sx * (0.85f + segW2 / 2f), 0.55f,
                                cz + side * (d / 2f + 0.06f)),
                            new Vector3(segW2 + 0.3f, 1.1f, 0.24f), trimMat);
                    BoxS(new Vector3(cx + side * (w / 2f + 0.06f), 0.55f, cz),
                        new Vector3(0.24f, 1.1f, d + 0.35f), trimMat);
                }
            }
            foreach (float px in new[] { -w / 2f, w / 2f })
                foreach (float pz in new[] { -d / 2f, d / 2f })
                    BoxS(new Vector3(cx + px, h / 2f, cz + pz), new Vector3(0.55f, h, 0.55f), trimMat);
            CylS(new Vector3(cx + w / 2f + 0.22f, h / 2f, cz - d / 2f + 0.8f), 0.17f, h, darkMetal);
            CylS(new Vector3(cx - w / 2f - 0.22f, h / 2f, cz + d / 2f - 0.8f), 0.17f, h, darkMetal);
            if (!windows) return;
            int floors = Mathf.Max(1, Mathf.FloorToInt((h - 3.4f) / 2.9f));
            int colsX = Mathf.Max(2, Mathf.FloorToInt(w / 2.6f));
            int colsZ = Mathf.Max(2, Mathf.FloorToInt(d / 2.6f));
            for (int f = 0; f < floors; f++)
            {
                float wy = 3.6f + f * 2.9f;
                // floor band trim: perimeter strips only (a solid slab would
                // slice through enterable ground-floor rooms)
                foreach (float bs in new[] { -1f, 1f })
                {
                    BoxS(new Vector3(cx, wy - 1.18f, cz + bs * (d / 2f + 0.07f)),
                        new Vector3(w + 0.28f, 0.2f, 0.28f), trimMat);
                    BoxS(new Vector3(cx + bs * (w / 2f + 0.07f), wy - 1.18f, cz),
                        new Vector3(0.28f, 0.2f, d + 0.28f), trimMat);
                }
                for (int i = 0; i < colsX; i++)
                {
                    float wx = cx - w / 2f + (i + 0.5f) * (w / colsX);
                    var gm = Random.value < 0.09f ? glassWarm : glassMat;
                    foreach (float fside in new[] { -1f, 1f })
                    {
                        float fz = cz + fside * (d / 2f);
                        BoxS(new Vector3(wx, wy, fz + fside * 0.02f), new Vector3(1.42f, 1.88f, 0.08f), revealMat);
                        BoxS(new Vector3(wx, wy - 0.42f, fz + fside * 0.045f), new Vector3(1.22f, 0.84f, 0.05f), gm);
                        BoxS(new Vector3(wx, wy + 0.42f, fz + fside * 0.045f), new Vector3(1.22f, 0.84f, 0.05f), gm == glassMat ? glassTop : gm);
                        BoxS(new Vector3(wx - 0.68f, wy, fz + fside * 0.09f), new Vector3(0.13f, 1.92f, 0.16f), trimMat);
                        BoxS(new Vector3(wx + 0.68f, wy, fz + fside * 0.09f), new Vector3(0.13f, 1.92f, 0.16f), trimMat);
                        BoxS(new Vector3(wx, wy + 0.92f, fz + fside * 0.09f), new Vector3(1.5f, 0.14f, 0.16f), trimMat);
                        BoxS(new Vector3(wx, wy, fz + fside * 0.08f), new Vector3(0.06f, 1.68f, 0.06f), revealMat);
                        BoxS(new Vector3(wx, wy, fz + fside * 0.08f), new Vector3(1.22f, 0.06f, 0.06f), revealMat);
                        BoxS(new Vector3(wx, wy - 1.02f, fz + fside * 0.14f), new Vector3(1.55f, 0.15f, 0.3f), trimMat);
                        if (Random.value < 0.3f) // facade AC unit under window
                            BoxS(new Vector3(wx + 0.55f, wy - 1.35f, fz + fside * 0.32f),
                                new Vector3(0.85f, 0.55f, 0.5f), darkMetal);
                    }
                }
                for (int i = 0; i < colsZ; i++)
                {
                    float wz = cz - d / 2f + (i + 0.5f) * (d / colsZ);
                    var gm = Random.value < 0.09f ? glassWarm : glassMat;
                    foreach (float fside in new[] { -1f, 1f })
                    {
                        float fx = cx + fside * (w / 2f);
                        BoxS(new Vector3(fx + fside * 0.02f, wy, wz), new Vector3(0.08f, 1.88f, 1.42f), revealMat);
                        BoxS(new Vector3(fx + fside * 0.045f, wy - 0.42f, wz), new Vector3(0.05f, 0.84f, 1.22f), gm);
                        BoxS(new Vector3(fx + fside * 0.045f, wy + 0.42f, wz), new Vector3(0.05f, 0.84f, 1.22f), gm == glassMat ? glassTop : gm);
                        BoxS(new Vector3(fx + fside * 0.09f, wy, wz - 0.68f), new Vector3(0.16f, 1.92f, 0.13f), trimMat);
                        BoxS(new Vector3(fx + fside * 0.09f, wy, wz + 0.68f), new Vector3(0.16f, 1.92f, 0.13f), trimMat);
                        BoxS(new Vector3(fx + fside * 0.09f, wy + 0.92f, wz), new Vector3(0.16f, 0.14f, 1.5f), trimMat);
                        BoxS(new Vector3(fx + fside * 0.08f, wy, wz), new Vector3(0.06f, 1.68f, 0.06f), revealMat);
                        BoxS(new Vector3(fx + fside * 0.08f, wy, wz), new Vector3(0.06f, 0.06f, 1.22f), revealMat);
                        BoxS(new Vector3(fx + fside * 0.14f, wy - 1.02f, wz), new Vector3(0.3f, 0.15f, 1.55f), trimMat);
                    }
                }
            }
            // shop glass band (solid buildings only; enterable get doors)
            if (enterable) return;
            foreach (float sside in new[] { -1f, 1f })
            {
                BoxS(new Vector3(cx, 1.5f, cz + sside * (d / 2f + 0.02f)), new Vector3(w * 0.64f, 1.78f, 0.08f), revealMat);
                BoxS(new Vector3(cx, 1.18f, cz + sside * (d / 2f + 0.05f)), new Vector3(w * 0.62f, 1.05f, 0.05f), glassMat);
                BoxS(new Vector3(cx, 2.02f, cz + sside * (d / 2f + 0.05f)), new Vector3(w * 0.62f, 0.62f, 0.05f), glassTop);
                BoxS(new Vector3(cx, 2.42f, cz + sside * (d / 2f + 0.16f)), new Vector3(w * 0.66f, 0.16f, 0.34f), trimMat);
                // entrance steps with nosing strips
                for (int st = 0; st < 3; st++)
                {
                    float sy = 0.42f - st * 0.14f;
                    BoxS(new Vector3(cx, sy / 2f, cz + sside * (d / 2f + 0.28f + st * 0.34f)),
                        new Vector3(3.2f, sy, 0.36f), trimMat);
                    BoxS(new Vector3(cx, sy + 0.012f, cz + sside * (d / 2f + 0.28f + st * 0.34f + 0.15f)),
                        new Vector3(3.2f, 0.025f, 0.06f), revealMat);
                }
            }
            for (int mi = -2; mi <= 2; mi++)
            {
                BoxS(new Vector3(cx + mi * w * 0.14f, 1.5f, cz - d / 2f - 0.12f),
                    new Vector3(0.14f, 1.8f, 0.1f), trimMat);
                BoxS(new Vector3(cx + mi * w * 0.14f, 1.5f, cz + d / 2f + 0.12f),
                    new Vector3(0.14f, 1.8f, 0.1f), trimMat);
            }
        }

        // perimeter: tall buildings all around -> enclosed, sky+clouds above
        for (int i = 0; i < 7; i++)
        {
            float x = -39f + i * 13f;
            Building(x, -37.5f, 12.4f, 9f, Random.Range(15f, 23f));
            Building(x, 37.5f, 12.4f, 9f, Random.Range(15f, 23f));
        }
        for (int i = 0; i < 5; i++)
        {
            float z = -26f + i * 13f;
            Building(-47.5f, z, 9f, 12.4f, Random.Range(15f, 22f));
            Building(47.5f, z, 9f, 12.4f, Random.Range(15f, 22f));
        }
        // invisible-ish high walls guarantee no escape even between buildings
        var wallMat = TexMat("brickWallBomb", BrickTex(), new Color(0.88f, 0.82f, 0.76f), 16, 2);
        BoxS(new Vector3(0, 5f, -32.6f), new Vector3(88, 10f, 1.2f), wallMat, collide: true);
        BoxS(new Vector3(0, 5f, 32.6f), new Vector3(88, 10f, 1.2f), wallMat, collide: true);
        BoxS(new Vector3(-42.6f, 5f, 0), new Vector3(1.2f, 10f, 66), wallMat, collide: true);
        BoxS(new Vector3(42.6f, 5f, 0), new Vector3(1.2f, 10f, 66), wallMat, collide: true);
        // tall invisible perimeter colliders: enclosed medium city, no escape
        // even by jumping/stacking (corners overlap, height 34m)
        AddBoxCollider(new Vector3(0, 17f, -33.4f), new Vector3(90, 34f, 1.6f), default, "PerimeterCol");
        AddBoxCollider(new Vector3(0, 17f, 33.4f), new Vector3(90, 34f, 1.6f), default, "PerimeterCol");
        AddBoxCollider(new Vector3(-43.4f, 17f, 0), new Vector3(1.6f, 34f, 68), default, "PerimeterCol");
        AddBoxCollider(new Vector3(43.4f, 17f, 0), new Vector3(1.6f, 34f, 68), default, "PerimeterCol");

        // inner blocks between lanes (leave cross streets at x=-14, 2, 16)
        Building(-24f, -10f, 15f, 9f, 13f, enterable: true);
        Building(-4f, -10f, 11f, 9f, 16f, enterable: true);
        Building(10f, -10f, 7f, 9f, 11f, enterable: true);
        Building(-24f, 10f, 15f, 9f, 15f, enterable: true);
        Building(-4f, 10f, 11f, 9f, 12f, enterable: true);
        Building(10f, 10f, 7f, 9f, 17f, enterable: true);
        // mid-lane cover buildings (offset, mid stays passable)
        Building(-16f, -3.4f, 8f, 4.6f, 8f, enterable: true);
        Building(6f, 3.4f, 9f, 4.6f, 9f, enterable: true);
        // site back buildings
        Building(34f, -20f, 10f, 11f, 14f, enterable: true);
        Building(34f, 20f, 10f, 11f, 14f, enterable: true);

        // crates / barrels / sandbags cover (PH CC0 props + code)
        void Cover(float x, float z, float ry)
        {
            var crate = SpawnPrefabSized("PHCrate", new Vector3(x, 0, z), ry, 1.25f);
            if (crate == null)
                BoxS(new Vector3(x, 0.62f, z), new Vector3(1.25f, 1.25f, 1.25f),
                    TexMat("crateBomb", WoodTex(), Color.white, 1, 1), new Vector3(0, ry, 0), collide: true);
            else AddBoxCollider(new Vector3(x, 0.62f, z), new Vector3(1.3f, 1.25f, 1.3f), new Vector3(0, ry, 0));
        }
        void BarrelAt(float x, float z)
        {
            var b = SpawnPrefabSized("PHBarrel", new Vector3(x, 0, z), Random.Range(0, 360), 1.05f);
            if (b == null)
                CylS(new Vector3(x, 0.52f, z), 0.72f, 1.05f,
                    Mat(new Color(0.75f, 0.3f, 0.22f), 0.55f, 0.4f));
            AddCapsuleCollider(new Vector3(x, 0.55f, z), 0.42f, 1.1f);
        }
        foreach (var site in BombSites)
        {
            Cover(site.x - 2.5f, site.z - 2.5f, 12f); Cover(site.x - 2.5f, site.z + 2.5f, -8f);
            Cover(site.x + 2.8f, site.z, 30f);
            BoxS(new Vector3(site.x, 0.65f, site.z - 4.6f), new Vector3(3.4f, 1.3f, 1.1f),
                TexMat("crateBomb2", WoodTex(), new Color(1.05f, 0.95f, 0.85f), 2, 1), collide: true);
            BoxS(new Vector3(site.x, 1.55f, site.z - 4.6f), new Vector3(2.4f, 0.55f, 0.95f),
                TexMat("crateBomb3", WoodTex(), Color.white, 2, 1), collide: true);
            BarrelAt(site.x + 3.4f, site.z - 3.6f); BarrelAt(site.x - 4.2f, site.z + 3.8f);
            // site ring + letter sign + flag pole
            var ringCol = site.z < 0 ? new Color(1f, 0.42f, 0.3f) : new Color(0.35f, 0.65f, 1f);
            var ringMat = Mat(new Color(ringCol.r, ringCol.g, ringCol.b, 0.32f), 0.4f, 0f, ringCol * 0.7f);
            MakeTransparent(ringMat, true);
            Prim("SiteRing", PrimitiveType.Cylinder, site + Vector3.up * 0.05f,
                new Vector3(12f, 0.05f, 12f), ringMat, mapRoot)
                .GetComponent<MeshRenderer>().shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            CylS(site + new Vector3(5.2f, 3.4f, 5.2f), 0.16f, 6.8f, darkMetal);
            BoxS(site + new Vector3(5.2f, 6.3f, 4.3f), new Vector3(0.08f, 1.1f, 1.9f), ringMat);
        }
        foreach (var c in new[] {
            new Vector2(-30,-16), new Vector2(-18,-23), new Vector2(-6,-16.5f), new Vector2(8,-23),
            new Vector2(-30,16), new Vector2(-18,23), new Vector2(-6,16.5f), new Vector2(8,23),
            new Vector2(-26,3), new Vector2(-8,-3), new Vector2(14,3), new Vector2(20,-8),
            new Vector2(20,8), new Vector2(-36,-8), new Vector2(-36,8) })
            Cover(c.x, c.y, Random.Range(0, 60));
        foreach (var c in new[] {
            new Vector2(-12,-24), new Vector2(2,-15.5f), new Vector2(16,-24.5f),
            new Vector2(-12,24), new Vector2(2,15.5f), new Vector2(16,24.5f),
            new Vector2(-20,0), new Vector2(12,-1), new Vector2(30,0) })
            BarrelAt(c.x, c.y);

        // parked cars (sharp detailed code models)
        void Car(float x, float z, float ry, Color col)
        {
            // Blender car (Car.fbx): body, glass cabin + visible interior,
            // wheels, lights, mirrors, grille, bumpers. The code model
            // below is only a fallback if the prefab is missing.
            var prefabCar = SpawnPrefab("Car", new Vector3(x, 0, z),
                Quaternion.Euler(0, ry, 0), Vector3.one);
            if (prefabCar != null)
            {
                prefabCar.name = "Car";
                TintCar(prefabCar.transform, col);
                AddBoxCollider(new Vector3(x, 0.75f, z), new Vector3(2.15f, 1.55f, 4.7f),
                    new Vector3(0, ry, 0));
                return;
            }
            var root = new GameObject("Car").transform;
            root.SetParent(mapRoot, false); root.position = new Vector3(x, 0, z);
            root.rotation = Quaternion.Euler(0, ry, 0);
            var body = TexMat("metalCar" + col.GetHashCode(), ConcreteTex(), col * 1.35f, 2, 2, 0.3f);
            Box("CarBody", new Vector3(0, 0.55f, 0), new Vector3(1.85f, 0.62f, 4.4f), body, root);
            Box("CarCabin", new Vector3(0, 1.12f, -0.25f), new Vector3(1.65f, 0.58f, 2.2f), glassMat, root);
            Box("CarRoof", new Vector3(0, 1.44f, -0.25f), new Vector3(1.7f, 0.09f, 2.3f), body, root);
            Box("CarHood", new Vector3(0, 0.82f, 1.65f), new Vector3(1.78f, 0.14f, 1.15f), body, root);
            foreach (float sx in new[] { -0.88f, 0.88f })
                foreach (float sz in new[] { -1.45f, 1.45f })
                {
                    Prim("Wheel", PrimitiveType.Cylinder, new Vector3(sx, 0.36f, sz),
                        new Vector3(0.72f, 0.16f, 0.72f), Mat(new Color(0.08f, 0.08f, 0.09f), 0.9f),
                        root, new Vector3(0, 0, 90f));
                    Prim("Hubcap", PrimitiveType.Cylinder, new Vector3(sx * 1.02f, 0.36f, sz),
                        new Vector3(0.4f, 0.17f, 0.4f), darkMetal, root, new Vector3(0, 0, 90f));
                }
            foreach (float sx in new[] { -0.62f, 0.62f })
            {
                Box("Headlight", new Vector3(sx, 0.62f, 2.21f), new Vector3(0.42f, 0.2f, 0.06f),
                    Mat(new Color(1f, 0.92f, 0.65f), 0.25f, 0f, new Color(1f, 0.88f, 0.55f) * 1.6f), root);
                Box("Taillight", new Vector3(sx, 0.66f, -2.21f), new Vector3(0.42f, 0.18f, 0.06f),
                    Mat(new Color(0.85f, 0.15f, 0.15f), 0.3f, 0f, new Color(0.9f, 0.1f, 0.1f) * 1.2f), root);
            }
            Box("BumperF", new Vector3(0, 0.38f, 2.28f), new Vector3(1.9f, 0.3f, 0.18f),
                Mat(new Color(0.14f, 0.15f, 0.17f), 0.6f, 0.3f), root);
            Box("BumperR", new Vector3(0, 0.38f, -2.28f), new Vector3(1.9f, 0.3f, 0.18f),
                Mat(new Color(0.14f, 0.15f, 0.17f), 0.6f, 0.3f), root);
            foreach (float sx in new[] { -1f, 1f })
            {
                Box("Mirror", new Vector3(sx * 1.02f, 1.18f, 0.72f), new Vector3(0.22f, 0.16f, 0.1f), body, root);
                Box("DoorLine", new Vector3(sx * 0.935f, 0.72f, 0.1f), new Vector3(0.02f, 0.62f, 0.05f),
                    Mat(new Color(0.1f, 0.1f, 0.11f), 0.7f), root);
                Box("DoorHandle", new Vector3(sx * 0.94f, 0.92f, -0.25f), new Vector3(0.03f, 0.06f, 0.3f),
                    darkMetal, root);
                Box("SideSkirt", new Vector3(sx * 0.9f, 0.28f, 0), new Vector3(0.1f, 0.24f, 3.4f),
                    Mat(new Color(0.14f, 0.15f, 0.17f), 0.6f, 0.3f), root);
            }
            Box("Grille", new Vector3(0, 0.55f, 2.22f), new Vector3(1.1f, 0.34f, 0.06f),
                Mat(new Color(0.1f, 0.11f, 0.13f), 0.4f, 0.7f), root);
            AddBoxCollider(new Vector3(x, 0.75f, z), new Vector3(1.9f, 1.5f, 4.45f),
                new Vector3(0, ry, 0));
        }
        Car(-20f, -22.8f, 90f, new Color(0.85f, 0.35f, 0.22f));
        Car(2f, 22.8f, 90f, new Color(0.2f, 0.5f, 0.85f));
        Car(-2f, -3.2f, 90f, new Color(0.92f, 0.78f, 0.25f));
        Car(18f, 17.2f, 90f, new Color(0.35f, 0.75f, 0.45f));

        // street lamps + planters with grass cards + small trees
        var lampGlow = Mat(new Color(0.95f, 0.8f, 0.55f), 0.35f, 0f, new Color(1f, 0.78f, 0.42f) * 1.15f);
        foreach (float lz in new[] { -20f, 0f, 20f })
            for (int i = -3; i <= 3; i++)
            {
                float x = i * 12f + (lz == 0 ? 6f : 0f);
                float side = (i % 2 == 0) ? -5.4f : 5.4f;
                var lampPos = new Vector3(x, 0, lz + side);
                var lamp = SpawnPrefabSized("LampPost", lampPos, side > 0 ? 180f : 0f, 5.2f);
                if (lamp != null) MarkStatic(lamp);
                else
                {
                    CylS(new Vector3(x, 2.6f, lz + side), 0.16f, 5.2f, darkMetal);
                    BoxS(new Vector3(x, 5.25f, lz + side * 0.82f), new Vector3(0.14f, 0.14f, 1.6f), darkMetal);
                    SphS(new Vector3(x, 5.15f, lz + side * 0.68f), Vector3.one * 0.3f, lampGlow);
                }
                AddCapsuleCollider(new Vector3(x, 2.6f, lz + side), 0.22f, 5.2f);
            }
        // roadwork barriers at lane chokepoints, benches on sidewalks,
        // street signs at the cross streets
        foreach (var bp in new[] { (new Vector3(-13, 0, 8), 15f), (new Vector3(16, 0, -6), -30f),
                 (new Vector3(-20, 0, 17), 75f) })
        {
            var bar = SpawnPrefab("Barrier", bp.Item1, Quaternion.Euler(0, bp.Item2, 0), Vector3.one);
            if (bar != null)
            {
                MarkStatic(bar);
                AddBoxCollider(bp.Item1 + Vector3.up * 0.55f, new Vector3(2.1f, 1.1f, 1.0f),
                    new Vector3(0, bp.Item2, 0), "BarrierCol");
            }
        }
        foreach (var bp in new[] { (new Vector3(-2, 0, -25.2f), 0f), (new Vector3(24, 0, 25.2f), 180f) })
        {
            var bench = SpawnPrefab("Bench", bp.Item1, Quaternion.Euler(0, bp.Item2, 0), Vector3.one);
            if (bench != null)
            {
                MarkStatic(bench);
                AddBoxCollider(bp.Item1 + Vector3.up * 0.55f, new Vector3(2.1f, 1.1f, 0.85f),
                    new Vector3(0, bp.Item2, 0), "BenchCol");
            }
        }
        foreach (var sg in new[] { (new Vector3(-14, 0, -17), 90f), (new Vector3(16, 0, 17), -90f) })
        {
            var sgn = SpawnPrefab("StreetSign", sg.Item1, Quaternion.Euler(0, sg.Item2, 0), Vector3.one);
            if (sgn != null)
            {
                MarkStatic(sgn);
                AddCapsuleCollider(sg.Item1 + Vector3.up * 1.6f, 0.12f, 3.2f, "SignCol");
            }
        }
        var grassCard = CardMat("grass_card", new Color(0.20f, 0.30f, 0.18f));
        var leafCard = CardMat("foliage_card", new Color(0.18f, 0.28f, 0.18f));
        var trunkMat = TexMat("barkBomb", WoodTex(), new Color(0.62f, 0.5f, 0.4f), 2, 3);
        void Planter(float x, float z)
        {
            BoxS(new Vector3(x, 0.32f, z), new Vector3(2.6f, 0.64f, 1.2f), trimMat, collide: true);
            BoxS(new Vector3(x, 0.68f, z), new Vector3(2.45f, 0.12f, 1.05f), dirt);
            for (int i = 0; i < 48; i++)
                CrossCards(new Vector3(x + Random.Range(-1.1f, 1.1f), 0.92f,
                        z + Random.Range(-0.4f, 0.4f)),
                    Random.Range(0.4f, 0.62f), Random.Range(0.3f, 0.48f), grassCard,
                    Random.Range(0f, 180f));
            CylBetween(new Vector3(x, 0.5f, z), new Vector3(x, 2.9f, z), 0.52f, trunkMat);
            for (int br = 0; br < 5; br++)
            {
                float ba = br / 5f * Mathf.PI * 2f + Random.Range(-0.3f, 0.3f);
                var bend = new Vector3(x + Mathf.Cos(ba) * 1.15f, 3.9f + Random.Range(-0.3f, 0.5f),
                    z + Mathf.Sin(ba) * 1.15f);
                CylBetween(new Vector3(x, 2.7f, z), bend, 0.20f, trunkMat);
                CrossCards(bend, Random.Range(2.0f, 2.6f), Random.Range(1.8f, 2.3f),
                    leafCard, Random.Range(0f, 180f));
            }
            for (int i = 0; i < 8; i++)
                CrossCards(new Vector3(x + Random.Range(-0.9f, 0.9f), 3.6f + Random.Range(-0.5f, 0.8f),
                        z + Random.Range(-0.9f, 0.9f)),
                    Random.Range(1.9f, 2.7f), Random.Range(1.7f, 2.4f), leafCard,
                    Random.Range(0f, 180f));
            AddCapsuleCollider(new Vector3(x, 1.4f, z), 0.3f, 2.8f);
        }
        foreach (var pp in new[] {
            new Vector2(-34,-14.8f), new Vector2(-10,-25.2f), new Vector2(16,-16.5f),
            new Vector2(-34,14.8f), new Vector2(-10,25.2f), new Vector2(16,16.5f),
            new Vector2(-30,-4.0f), new Vector2(-2,6.6f), new Vector2(24,-5.2f), new Vector2(24,5.2f) })
            Planter(pp.x, pp.y);

        // clouds above enclosed streets (soft, layered, detailed)
        BuildClouds(9, 58f, Color.white, 110f);
        BuildClouds(6, 76f, new Color(0.96f, 0.98f, 1f), 150f);

        // spawns: attackers west, defenders east (near sites)
        foreach (float z in new[] { -18f, -9f, 0f, 9f, 18f, -14f, 14f, -4f, 4f, 0f })
            spawns.Add(new Vector3(-38f, 0.1f, z));
        foreach (float z in new[] { -20f, 20f, -14f, 14f, 0f, -24f, 24f, -8f, 8f, 0f })
            spawns.Add(new Vector3(38f, 0.1f, z));
        // waypoints along lanes + cross streets
        foreach (float lz in new[] { -20f, 0f, 20f })
            foreach (float x in new[] { -36f, -24f, -14f, -4f, 6f, 16f, 25f, 34f })
                waypoints.Add(new Vector3(x, 0, lz));
        foreach (float x in new[] { -14f, 2f, 16f })
            foreach (float z in new[] { -20f, -10f, 0f, 10f, 20f })
                waypoints.Add(new Vector3(x, 0, z));
        fallDeathY = -30f;
    }

    // ================= bomb mode logic =================
    void StartBombRound(bool first)
    {
        bombPlanted = false; bombSite = -1; plantProgress = 0; defuseProgress = 0;
        roundEndAt = -1; timer = 100f;
        if (bombVisual) { Object.Destroy(bombVisual.gameObject); bombVisual = null; }
        // respawn everyone at team spawns (attackers west / defenders east)
        var atk = new List<int>(); var def = new List<int>();
        for (int i = 0; i < spawns.Count; i++) (spawns[i].x < 0 ? atk : def).Add(i);
        int ai = 0, di = 0;
        RespawnPlayer(true, (playerTeam == 0 ? atk[ai++ % atk.Count] : def[di++ % def.Count]));
        foreach (var b in bots)
            RespawnBot(b, true, b.team == 0 ? atk[ai++ % atk.Count] : def[di++ % def.Count]);
        for (int i = 0; i < 7; i++) ammo[i] = Weapons[i].Mag;
        weapon = 1; UpdateGunVisibility();
        roundBanner = "";
        Killfeed($"Раунд {bombRound}: " + (playerTeam == 0
            ? "ти в атаці — заклади бомбу на A або B (F)"
            : "ти в захисті — не дай закласти бомбу, знешкодь її (F)"));
        Debug.Log($"ARENA_BOMB_ROUND round={bombRound} score={roundScore[0]}:{roundScore[1]}");
    }
    int AliveTeam(int team)
    {
        int n = (playerTeam == team && playerRespawnAt < 0) ? 1 : 0;
        foreach (var b in bots) if (b.team == team && b.alive) n++;
        return n;
    }
    void CheckBombElimination()
    {
        if (mode != Mode.Bomb || roundEndAt > 0 || matchOver) return;
        if (AliveTeam(1) <= 0) EndBombRound(0, "Захист знищено — атака бере раунд!");
        else if (AliveTeam(0) <= 0 && !bombPlanted)
            EndBombRound(1, "Атаку знищено — захист бере раунд!");
    }
    void EndBombRound(int winnerTeam, string reason)
    {
        if (roundEndAt > 0 || matchOver) return;
        roundScore[winnerTeam]++;
        roundBanner = (winnerTeam == playerTeam ? "РАУНД ТВІЙ! " : "Раунд суперника. ") + reason;
        Killfeed(roundBanner + $"  Рахунок {roundScore[0]}:{roundScore[1]}");
        PlaySound(winnerTeam == playerTeam ? clipKill : clipHurt, 0.8f);
        Debug.Log($"ARENA_BOMB_ROUND_END winner={winnerTeam} score={roundScore[0]}:{roundScore[1]}");
        if (roundScore[0] >= 5 || roundScore[1] >= 5)
        {
            EndMatch(roundScore[playerTeam] >= 5,
                $"Бомба A/B: фінальний рахунок {roundScore[0]}:{roundScore[1]}");
            return;
        }
        bombRound++;
        roundEndAt = Time.time + 4f;
    }
    void PlantBomb(Vector3 pos, int site, string who)
    {
        if (bombPlanted) return;
        bombPlanted = true; bombPos = pos; bombSite = site; timer = 35f;
        plantProgress = 0;
        bombVisual = new GameObject("Bomb").transform;
        bombVisual.SetParent(mapRoot, false); bombVisual.position = pos;
        Box("BombBody", new Vector3(0, 0.22f, 0), new Vector3(0.62f, 0.4f, 0.45f),
            Mat(new Color(0.16f, 0.17f, 0.19f), 0.45f, 0.6f), bombVisual);
        Box("BombScreen", new Vector3(0, 0.34f, 0.24f), new Vector3(0.4f, 0.18f, 0.04f),
            Mat(new Color(0.9f, 0.2f, 0.15f), 0.3f, 0f, new Color(1f, 0.15f, 0.1f) * 2f), bombVisual);
        foreach (float cx in new[] { -0.16f, 0.16f })
            Prim("BombCharge", PrimitiveType.Cylinder, new Vector3(cx, 0.5f, 0),
                new Vector3(0.16f, 0.16f, 0.16f),
                Mat(new Color(0.85f, 0.62f, 0.2f), 0.6f), bombVisual, new Vector3(90f, 0, 0));
        bombLightT = Prim("BombLight", PrimitiveType.Sphere, new Vector3(0, 0.62f, 0),
            Vector3.one * 0.13f,
            Mat(new Color(1f, 0.2f, 0.15f), 0.3f, 0f, new Color(1f, 0.1f, 0.05f) * 3f),
            bombVisual).transform;
        var bl = bombVisual.gameObject.AddComponent<Light>();
        bl.type = LightType.Point; bl.color = new Color(1f, 0.3f, 0.2f);
        bl.range = 7f; bl.intensity = 1.2f;
        Killfeed($"💣 {who} заклав бомбу на {(site == 0 ? "A" : "B")}! Вибух за 35 секунд!");
        PlaySound(clipZone, 0.9f);
        Debug.Log($"ARENA_BOMB_PLANTED site={site} by={who}");
    }
    void ExplodeBomb()
    {
        SpawnBurst(bombPos + Vector3.up * 1.2f, 0, 60, 7f, 0.22f, 0.6f);
        SpawnBurst(bombPos + Vector3.up * 1.2f, 1, 40, 5.5f, 0.18f, 0.5f);
        PlaySound(clipShots[2], 1f);
        if (bombVisual) { Object.Destroy(bombVisual.gameObject); bombVisual = null; }
        EndBombRound(0, "💥 Бомба вибухнула — атака бере раунд!");
    }
    string BombPrompt()
    {
        if (mode != Mode.Bomb || matchOver || roundEndAt > 0 || playerRespawnAt > 0) return "";
        if (!bombPlanted && playerTeam == 0)
        {
            for (int i = 0; i < 2; i++)
                if (HorizDist(playerT.position, BombSites[i]) < 6f)
                    return "Тримай " + BindKeyName(binds[B_INTERACT]) + " — закласти бомбу на " + (i == 0 ? "A" : "B");
            return "Йди на точку A або B і тримай " + BindKeyName(binds[B_INTERACT]) + ", щоб закласти бомбу";
        }
        if (bombPlanted && playerTeam == 1)
        {
            if (HorizDist(playerT.position, bombPos) < 3.2f)
                return "Тримай " + BindKeyName(binds[B_INTERACT]) + " — знешкодити бомбу!";
            return $"💣 Бомба на {(bombSite == 0 ? "A" : "B")} — біжи знешкоджувати! {Mathf.CeilToInt(timer)}с";
        }
        if (bombPlanted && playerTeam == 0)
            return $"💣 Бомба закладена на {(bombSite == 0 ? "A" : "B")} — захищай її! {Mathf.CeilToInt(timer)}с";
        return "Не дай атаці закласти бомбу на A або B";
    }
    void UpdateBomb(float dt)
    {
        if (roundEndAt > 0 || matchOver) return;
        // player plant / defuse channel (hold F, standing)
        bool holdingF = BindHeld(B_INTERACT) && playerRespawnAt < 0;
        if (!bombPlanted && playerTeam == 0)
        {
            int site = -1;
            for (int i = 0; i < 2; i++)
                if (HorizDist(playerT.position, BombSites[i]) < 6f) site = i;
            if (holdingF && site >= 0)
            {
                plantProgress += dt;
                if (plantProgress >= 3f)
                    PlantBomb(new Vector3(playerT.position.x, 0.05f, playerT.position.z), site, "Ти");
            }
            else plantProgress = Mathf.Max(0f, plantProgress - dt * 2f);
        }
        if (bombPlanted && playerTeam == 1)
        {
            if (holdingF && HorizDist(playerT.position, bombPos) < 3.2f)
            {
                defuseProgress += dt;
                if (defuseProgress >= 5f)
                {
                    defuseProgress = 0;
                    if (bombVisual) { Object.Destroy(bombVisual.gameObject); bombVisual = null; }
                    EndBombRound(1, "✂️ Ти знешкодив бомбу — захист бере раунд!");
                    return;
                }
            }
            else defuseProgress = Mathf.Max(0f, defuseProgress - dt * 2f);
        }
        // bot plant: attacker bot standing on a site plants
        if (!bombPlanted)
            foreach (var b in bots)
            {
                if (!b.alive || b.team != 0) continue;
                for (int i = 0; i < 2; i++)
                    if (HorizDist(b.t.position, BombSites[i]) < 4.5f)
                    { PlantBomb(new Vector3(b.t.position.x, 0.05f, b.t.position.z), i, b.name); break; }
                if (bombPlanted) break;
            }
        // bot defuse: defender bot at the bomb channels (tracked on bot.seed timer via defuseProgressBot)
        if (bombPlanted)
        {
            bool anyDefusing = false;
            foreach (var b in bots)
                if (b.alive && b.team == 1 && HorizDist(b.t.position, bombPos) < 3f)
                    anyDefusing = true;
            if (anyDefusing)
            {
                defuseProgressBot += dt;
                if (defuseProgressBot >= 6f)
                {
                    defuseProgressBot = 0;
                    if (bombVisual) { Object.Destroy(bombVisual.gameObject); bombVisual = null; }
                    EndBombRound(1, "✂️ Захисник знешкодив бомбу — захист бере раунд!");
                    return;
                }
            }
            else defuseProgressBot = Mathf.Max(0f, defuseProgressBot - dt);
            // beeping light, faster as timer runs out
            if (Time.time >= bombBeepAt)
            {
                bombBeepAt = Time.time + Mathf.Clamp(timer / 35f, 0.18f, 1f);
                PlaySound(clipClick, 0.55f, 0f,
                    Mathf.Clamp((bombPos.x - playerT.position.x) / 30f, -0.8f, 0.8f));
                if (bombLightT) bombLightT.localScale = Vector3.one * 0.2f;
            }
            else if (bombLightT)
                bombLightT.localScale = Vector3.Lerp(bombLightT.localScale, Vector3.one * 0.12f, dt * 8f);
        }
        CheckBombElimination();
    }
    float defuseProgressBot;

    // ---------- sandy village arena ----------
    void BuildSandyMap()
    {
        mapBound = 38f; fallDeathY = -6f;
        var grass = TexMat("grass", GrassTex(), new Color(0.58f, 0.68f, 0.52f), 110, 110);
        var grassInner = TexMat("grassIn", GrassTex(), new Color(0.60f, 0.70f, 0.54f), 30, 30);
        var sand = TexMat("sand", SandTex(), Color.white, 10, 10);
        var dirt = TexMat("dirt", DirtTex(), Color.white, 8, 8);
        var asphalt = TexMat("asphalt", AsphaltTex(), new Color(0.34f, 0.36f, 0.41f), 3, 30);
        var asphaltX = TexMat("asphaltX", AsphaltTex(), new Color(0.34f, 0.36f, 0.41f), 30, 3);
        // rolling green hills all around (friend-screenshot look)
        var hillMats = new[] {
            TexMat("hill1", GrassTex(), new Color(0.50f, 0.62f, 0.46f), 14, 14),
            TexMat("hill2", GrassTex(), new Color(0.44f, 0.60f, 0.44f), 14, 14),
            TexMat("hill3", GrassTex(), new Color(0.55f, 0.66f, 0.50f), 14, 14) };
        BoxS(new Vector3(0, -1.2f, 0), new Vector3(420, 2, 420), grass);
        for (int i = 0; i < 46; i++)
        {
            float a = i / 46f * Mathf.PI * 2f + Random.Range(-0.06f, 0.06f);
            float dist = Random.Range(66f, 145f);
            float w = Random.Range(48f, 95f), h = Random.Range(20f, 42f);
            SphS(new Vector3(Mathf.Cos(a) * dist, -h * 0.16f, Mathf.Sin(a) * dist),
                new Vector3(w, h, w * Random.Range(0.6f, 0.9f)), hillMats[i % 3],
                new Vector3(0, Random.Range(0, 180f), 0));
        }
        // arena ground: village green + sandy plaza + roads
        BoxS(new Vector3(0, -0.25f, 0), new Vector3(78, 0.5f, 78), grassInner, default, true);
        BoxS(new Vector3(0, 0.03f, 0), new Vector3(19, 0.06f, 19), sand);
        BoxS(new Vector3(0, 0.04f, 0), new Vector3(7.5f, 0.08f, 78), asphalt);
        BoxS(new Vector3(0, 0.045f, 0), new Vector3(78, 0.08f, 7.5f), asphaltX);
        var dashMat = Mat(new Color(0.44f, 0.38f, 0.20f), 0.85f);
        var curbMat = TexMat("plasterCurb", PlasterTex(), new Color(0.44f, 0.44f, 0.42f), 6, 1, 0.9f);
        for (float d = -36f; d <= 36f; d += 4f)
        {
            if (Mathf.Abs(d) > 5f)
            {
                BoxS(new Vector3(0, 0.095f, d), new Vector3(0.28f, 0.02f, 1.9f), dashMat);
                BoxS(new Vector3(d, 0.095f, 0), new Vector3(1.9f, 0.02f, 0.28f), dashMat);
            }
            BoxS(new Vector3(-4.1f, 0.09f, d), new Vector3(0.5f, 0.12f, 3.9f), curbMat);
            BoxS(new Vector3(4.1f, 0.09f, d), new Vector3(0.5f, 0.12f, 3.9f), curbMat);
            BoxS(new Vector3(d, 0.09f, -4.1f), new Vector3(3.9f, 0.12f, 0.5f), curbMat);
            BoxS(new Vector3(d, 0.09f, 4.1f), new Vector3(3.9f, 0.12f, 0.5f), curbMat);
        }
        // dirt paths to houses
        foreach (var p in new[] { new Vector3(-13, 0, -13), new Vector3(13, 0, -13),
                 new Vector3(-13, 0, 13), new Vector3(13, 0, 13) })
            BoxS(new Vector3(p.x * 0.62f, 0.035f, p.z * 0.62f), new Vector3(2.2f, 0.05f, 15f), dirt,
                new Vector3(0, Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg, 0));

        // ground wear decals: dirt patches, road stains, puddle sheen
        var dirtDecal = CardMat("radial_alpha", new Color(0.32f, 0.26f, 0.17f, 0.55f), true);
        var stainDecal = CardMat("radial_alpha", new Color(0.08f, 0.08f, 0.09f, 0.5f), true);
        var grassDecal = CardMat("radial_alpha", new Color(0.16f, 0.3f, 0.12f, 0.45f), true);
        for (int i = 0; i < 130; i++)
        {
            var dp = new Vector3(Random.Range(-36f, 36f), 0.055f, Random.Range(-36f, 36f));
            float ds = Random.Range(2.5f, 7f);
            QuadS(dp, new Vector2(ds, ds), i % 3 == 0 ? grassDecal : dirtDecal,
                new Vector3(90f, Random.Range(0f, 180f), 0));
        }
        for (int i = 0; i < 46; i++)
        {
            bool onX = i % 2 == 0;
            var dp = onX ? new Vector3(Random.Range(-35f, 35f), 0.095f, Random.Range(-3f, 3f))
                         : new Vector3(Random.Range(-3f, 3f), 0.095f, Random.Range(-35f, 35f));
            float ds = Random.Range(1.2f, 3.4f);
            QuadS(dp, new Vector2(ds, ds * Random.Range(0.5f, 1f)), stainDecal,
                new Vector3(90f, Random.Range(0f, 180f), 0));
        }
        BuildVillageHouses();
        BuildVillageProps();
        BuildTreesAndNature();
        BuildPhProps();
        BuildClouds(15, 52f, Color.white, 150f);
        // sun disc glow sprite-ish sphere
        SphS(new Vector3(-120, 95, -80), Vector3.one * 14f,
            Mat(new Color(1f, 0.95f, 0.75f), 1f, 0f, new Color(1f, 0.9f, 0.6f) * 2.2f));

        spawns.AddRange(new[] {
            new Vector3(-33, 0.2f, -33), new Vector3(33, 0.2f, -33), new Vector3(-33, 0.2f, 33),
            new Vector3(33, 0.2f, 33), new Vector3(0, 0.2f, -33), new Vector3(0, 0.2f, 33),
            new Vector3(-33, 0.2f, 0), new Vector3(33, 0.2f, 0), new Vector3(-20, 0.2f, -30),
            new Vector3(20, 0.2f, 30), new Vector3(-30, 0.2f, 20), new Vector3(30, 0.2f, -20),
            new Vector3(-12, 0.2f, -33), new Vector3(12, 0.2f, 33), new Vector3(-33, 0.2f, -12),
            new Vector3(33, 0.2f, 12), new Vector3(24, 0.2f, -30), new Vector3(-24, 0.2f, 30),
            new Vector3(-30, 0.2f, -24), new Vector3(30, 0.2f, 24) });
        waypoints.AddRange(new[] {
            new Vector3(0, 0, 0), new Vector3(0, 0, -20), new Vector3(0, 0, 20),
            new Vector3(-20, 0, 0), new Vector3(20, 0, 0), new Vector3(-21, 0, -21),
            new Vector3(21, 0, -21), new Vector3(-21, 0, 21), new Vector3(21, 0, 21),
            new Vector3(-12, 0, -26), new Vector3(12, 0, 26), new Vector3(-26, 0, 12),
            new Vector3(26, 0, -12), new Vector3(-30, 0, -30), new Vector3(30, 0, 30) });
    }
    void BuildVillageHouses()
    {
        var wallCols = new[] {
            new Color(1f, 0.82f, 0.62f), new Color(0.72f, 0.86f, 0.98f), new Color(0.98f, 0.92f, 0.68f),
            new Color(0.78f, 0.92f, 0.72f), new Color(0.98f, 0.76f, 0.78f), new Color(0.85f, 0.8f, 0.98f),
            new Color(1f, 0.9f, 0.78f), new Color(0.7f, 0.92f, 0.88f) };
        var roofMat = TexMat("roof", RoofTex(), Color.white, 1, 1);
        var roofMat2 = TexMat("roof2", RoofTex(), new Color(0.75f, 0.8f, 1f), 1, 1);
        var brick = TexMat("brick", BrickTex(), Color.white, 2, 2);
        var wood = TexMat("wood", WoodTex(), Color.white, 1, 1);
        var trim = Mat(new Color(0.97f, 0.95f, 0.9f), 0.7f);
        var glass = Mat(new Color(0.08f, 0.16f, 0.24f), 0.07f, 0.9f);
        var stone = TexMat("stone", ConcreteTex(), new Color(0.9f, 0.88f, 0.82f), 3, 1);
        var houses = new[] {
            (new Vector3(-16, 0, -16), 9f, 7.5f, 4.6f, 0f), (new Vector3(16, 0, -16), 8.5f, 7f, 4.2f, 0f),
            (new Vector3(-16, 0, 16), 8.5f, 7f, 4.4f, 0f), (new Vector3(16, 0, 16), 9f, 7.5f, 4.8f, 0f),
            (new Vector3(-27, 0, -27), 8f, 7f, 4f, 25f), (new Vector3(27, 0, -27), 8f, 7f, 4.2f, -25f),
            (new Vector3(-27, 0, 27), 8f, 7f, 4.2f, -25f), (new Vector3(27, 0, 27), 8f, 7f, 4f, 25f) };
        var interiorWallS = TexMat("plasterInteriorS", PlasterTex(), new Color(0.78f, 0.68f, 0.55f), 3, 2);
        var interiorFloorS = TexMat("woodInteriorS", WoodTex(), new Color(0.62f, 0.50f, 0.38f), 4, 4);
        var windowGlassS = Mat(new Color(0.20f, 0.40f, 0.58f, 0.68f), 0.06f, 0.2f,
            new Color(0.35f, 0.55f, 0.75f) * 0.35f);
        MakeTransparent(windowGlassS, true); windowGlassS.renderQueue = 3050;
        // dark room backing behind the glass: the old solid near-white trim
        // slab sat behind the transparent pane, so every window read as a
        // flat pale/white rectangle. Glass now looks into a dark interior.
        var windowBackS = Mat(new Color(0.05f, 0.09f, 0.14f), 0.07f, 0.9f);
        for (int i = 0; i < houses.Length; i++)
        {
            var (p, w, d, h, rot) = houses[i];
            var wall = TexMat("plaster" + i, PlasterTex(), wallCols[i], 3, 2);
            var e = new Vector3(0, rot, 0);
            float face = p.z <= 0 ? 1f : -1f;
            Vector3 F(Vector3 local) => p + Quaternion.Euler(e) * local;
            // Enterable house: real walls with a door opening on BOTH long
            // sides (in one door, out the other), interior room + light.
            const float ceilY = 3.05f, doorW = 1.55f, doorH = 2.42f, wallT = 0.34f;
            float segW = (w - doorW) / 2f;
            foreach (float side in new[] { -1f, 1f })
            {
                float wz = side * (d / 2f - wallT / 2f);
                foreach (float sx in new[] { -1f, 1f })
                {
                    float segX = sx * (doorW / 2f + segW / 2f);
                    BoxS(F(new Vector3(segX, h / 2f, wz)), new Vector3(segW, h, wallT), wall, e, true);
                    BoxS(F(new Vector3(segX, ceilY / 2f, wz - side * (wallT / 2f + 0.05f))),
                        new Vector3(segW, ceilY, 0.07f), interiorWallS, e);
                }
                BoxS(F(new Vector3(0, (doorH + h) / 2f, wz)),
                    new Vector3(doorW, h - doorH, wallT), wall, e, true);
                // door frame, threshold, open leaf flat against inside wall
                foreach (float sx in new[] { -1f, 1f })
                    BoxS(F(new Vector3(sx * (doorW / 2f + 0.06f), doorH / 2f,
                            side * (d / 2f + 0.03f))),
                        new Vector3(0.15f, doorH + 0.08f, 0.2f), trim, e);
                BoxS(F(new Vector3(0, doorH + 0.07f, side * (d / 2f + 0.03f))),
                    new Vector3(doorW + 0.28f, 0.16f, 0.2f), trim, e);
                BoxS(F(new Vector3(0, 0.04f, side * (d / 2f + 0.32f))),
                    new Vector3(doorW + 0.5f, 0.08f, 1.0f), stone, e);
                BoxS(F(new Vector3(-doorW / 2f - 0.68f, doorH / 2f,
                        side * (d / 2f - wallT - 0.10f))),
                    new Vector3(1.36f, doorH - 0.06f, 0.07f), wood, e);
                BoxS(F(new Vector3(-doorW / 2f - 1.24f, 1.02f,
                        side * (d / 2f - wallT - 0.16f))),
                    new Vector3(0.15f, 0.07f, 0.07f),
                    Mat(new Color(0.9f, 0.75f, 0.3f), 0.3f, 0.8f), e);
            }
            foreach (float side in new[] { -1f, 1f })
            {
                float wx = side * (w / 2f - wallT / 2f);
                BoxS(F(new Vector3(wx, h / 2f, 0)), new Vector3(wallT, h, d - wallT * 2f), wall, e, true);
                BoxS(F(new Vector3(wx - side * (wallT / 2f + 0.05f), ceilY / 2f, 0)),
                    new Vector3(0.07f, ceilY, d - wallT * 2f), interiorWallS, e);
            }
            // stone base split at doors, floor, ceiling, beams
            foreach (float side in new[] { -1f, 1f })
                foreach (float sx in new[] { -1f, 1f })
                    BoxS(F(new Vector3(sx * (doorW / 2f + segW / 2f), 0.32f,
                            side * (d / 2f + 0.05f))),
                        new Vector3(segW + 0.25f, 0.64f, 0.22f), stone, e);
            BoxS(F(new Vector3(0, 0.06f, 0)), new Vector3(w - 0.35f, 0.12f, d - 0.35f),
                interiorFloorS, e);
            // ceiling slab inset from the wall faces (was flush: its bright
            // edge z-fought with the wall into a white band around the house)
            BoxS(F(new Vector3(0, ceilY + 0.06f, 0)), new Vector3(w - 0.2f, 0.2f, d - 0.2f),
                Mat(new Color(0.84f, 0.78f, 0.68f), 0.92f, 0f,
                    new Color(0.52f, 0.44f, 0.32f) * 0.62f), e, true);
            // Gable prism under the roof: same pitch as the roof, inset just
            // inside it, so the eave band between wall top and roof slope is
            // closed. The old attic box (d-1.9 deep) left a slit under the
            // overhang you could see sky through — the roof read as a slab
            // floating above the house. The prism's slopes sit 0.15 m below
            // the roof slopes and its edges embed in the wall band, so no
            // see-through and no poke-through. Shaded a touch darker than
            // the wall (×0.78): the slope faces the sun and would otherwise
            // blow out to a flat white band under the roof.
            var gableMat = TexMat("gable" + i, PlasterTex(), wallCols[i] * 0.78f, 3, 2);
            var gable = RoofPrism(p + Vector3.up * h, w - 0.35f, 2.35f, d - 0.35f,
                gableMat, rot);
            gable.name = "RoofGable";
            for (int bi = 0; bi < 3; bi++)
                BoxS(F(new Vector3(0, ceilY - 0.12f, -d / 2f + (bi + 0.5f) * d / 3f)),
                    new Vector3(w - 0.5f, 0.22f, 0.2f), wood, e);
            BoxS(F(new Vector3(w * 0.2f, 0.135f, 0)), new Vector3(w * 0.32f, 0.03f, d * 0.5f),
                TexMat("dirtRugS", DirtTex(), new Color(0.46f, 0.22f, 0.30f), 3, 3), e);
            // warm interior light + hanging lamp
            var lampGo = new GameObject("InteriorLight");
            lampGo.transform.SetParent(mapRoot, false);
            lampGo.transform.position = F(new Vector3(0, 2.55f, 0));
            var il = lampGo.AddComponent<Light>();
            il.type = LightType.Point; il.color = new Color(1f, 0.83f, 0.60f);
            // room half-diagonal is ~5.9 m: 7.5 m covers the room without
            // spilling warm light through the walls onto the street
            il.range = 7.5f; il.intensity = 0.9f; il.shadows = LightShadows.None;
            CylS(F(new Vector3(0, 2.82f, 0)), 0.05f, 0.45f, wood);
            SphS(F(new Vector3(0, 2.56f, 0)), Vector3.one * 0.32f,
                Mat(new Color(1f, 0.86f, 0.60f), 0.35f, 0f,
                    new Color(1f, 0.78f, 0.44f) * 1.9f));
            // furniture clear of the door corridor: table, bed, crates
            float tx = -w * 0.27f, tz = -d * 0.16f;
            BoxS(F(new Vector3(tx, 0.76f, tz)), new Vector3(2.0f, 0.1f, 1.05f), wood, e, true);
            foreach (float lx in new[] { -0.85f, 0.85f })
                foreach (float lz in new[] { -0.4f, 0.4f })
                    BoxS(F(new Vector3(tx + lx, 0.38f, tz + lz)),
                        new Vector3(0.1f, 0.76f, 0.1f), wood, e);
            BoxS(F(new Vector3(w * 0.30f, 0.42f, d * 0.22f)),
                new Vector3(1.15f, 0.5f, 2.2f), Mat(new Color(0.32f, 0.48f, 0.72f), 0.9f), e, true);
            BoxS(F(new Vector3(w * 0.30f, 0.72f, d * 0.22f - 0.8f)),
                new Vector3(0.85f, 0.18f, 0.55f), trim, e);
            BoxS(F(new Vector3(w * 0.32f, 0.5f, -d * 0.28f)),
                new Vector3(1.0f, 1.0f, 1.0f),
                TexMat("crateHouse", WoodTex(), Color.white, 1, 1), e, true);
            BoxS(F(new Vector3(-w / 2f + wallT + 0.06f, 1.9f, d * 0.14f)),
                new Vector3(0.05f, 1.15f, 0.9f),
                Mat(new Color(0.78f, 0.42f, 0.20f), 0.6f, 0f,
                    new Color(0.72f, 0.36f, 0.14f) * 0.45f), e);
            RoofPrism(p + Vector3.up * h, w + 1.1f, 2.5f, d + 1.1f,
                i % 2 == 0 ? roofMat : roofMat2, rot);
            Vector3 chimLocal = new Vector3(w * 0.28f, h + 2.2f, 0);
            BoxS(p + Quaternion.Euler(e) * chimLocal, new Vector3(0.8f, 2.2f, 0.8f), brick, e);
            BoxS(p + Quaternion.Euler(e) * (chimLocal + Vector3.up * 1.15f),
                new Vector3(1f, 0.25f, 1f), stone, e);
            // porch on the facing side
            BoxS(F(new Vector3(0, 0.12f, face * (d / 2f + 0.7f))),
                new Vector3(2.2f, 0.24f, 1.4f), stone, e);
            BoxS(F(new Vector3(0, 2.78f, face * (d / 2f + 0.65f))),
                new Vector3(2.6f, 0.16f, 1.5f),
                i % 2 == 0 ? roofMat : roofMat2, e + new Vector3(face * 14f, 0, 0));
            foreach (float px in new[] { -1.1f, 1.1f })
                CylS(F(new Vector3(px, 1.35f, face * (d / 2f + 1.25f))), 0.16f, 2.7f, wood);
            // windows with frames + shutters + flower boxes, both long sides
            var shutter = Mat(wallCols[(i + 3) % wallCols.Length] * 0.75f, 0.8f);
            var flower = Mat(new Color(0.9f, 0.35f, 0.55f), 0.7f, 0f,
                new Color(0.6f, 0.15f, 0.3f) * 0.4f);
            foreach (float side in new[] { face, -face })
            foreach (float wx in new[] { -w * 0.3f, w * 0.3f })
            {
                // dark backing + glass + frame strips only (no solid slab)
                BoxS(F(new Vector3(wx, 2.05f, side * (d / 2f + 0.04f))),
                    new Vector3(1.25f, 1.15f, 0.06f), windowBackS, e);
                BoxS(F(new Vector3(wx, 2.05f, side * (d / 2f + 0.11f))),
                    new Vector3(1.25f, 1.15f, 0.08f), windowGlassS, e);
                BoxS(F(new Vector3(wx, 2.05f, side * (d / 2f + 0.16f))),
                    new Vector3(0.08f, 1.15f, 0.05f), trim, e);
                foreach (float fy in new[] { 2.05f - 0.615f, 2.05f + 0.615f })
                    BoxS(F(new Vector3(wx, fy, side * (d / 2f + 0.13f))),
                        new Vector3(1.45f, 0.13f, 0.06f), trim, e);
                foreach (float fx in new[] { wx - 0.66f, wx + 0.66f })
                    BoxS(F(new Vector3(fx, 2.05f, side * (d / 2f + 0.13f))),
                        new Vector3(0.13f, 1.35f, 0.06f), trim, e);
                BoxS(F(new Vector3(wx - 0.95f, 2.05f, side * (d / 2f + 0.07f))),
                    new Vector3(0.42f, 1.3f, 0.07f), shutter, e);
                BoxS(F(new Vector3(wx + 0.95f, 2.05f, side * (d / 2f + 0.07f))),
                    new Vector3(0.42f, 1.3f, 0.07f), shutter, e);
                BoxS(F(new Vector3(wx, 1.28f, side * (d / 2f + 0.22f))),
                    new Vector3(1.4f, 0.28f, 0.34f), flower, e);
            }
            foreach (float side in new[] { -1f, 1f })
            {
                BoxS(F(new Vector3(side * (w / 2f + 0.04f), 2.05f, 0)),
                    new Vector3(0.06f, 1.1f, 1.2f), windowBackS, e);
                BoxS(F(new Vector3(side * (w / 2f + 0.11f), 2.05f, 0)),
                    new Vector3(0.08f, 1.1f, 1.2f), windowGlassS, e);
                foreach (float fy in new[] { 2.05f - 0.615f, 2.05f + 0.615f })
                    BoxS(F(new Vector3(side * (w / 2f + 0.13f), fy, 0)),
                        new Vector3(0.06f, 0.13f, 1.4f), trim, e);
                foreach (float fz in new[] { -0.635f, 0.635f })
                    BoxS(F(new Vector3(side * (w / 2f + 0.13f), 2.05f, fz)),
                        new Vector3(0.06f, 1.3f, 0.13f), trim, e);
            }
        }
        // arena entrance arch + sign over plaza north road
        var archWood = TexMat("wood", WoodTex(), new Color(1.1f, 0.95f, 0.8f), 1, 3);
        BoxS(new Vector3(-4.6f, 2.6f, -30f), new Vector3(0.7f, 5.2f, 0.7f), archWood, default, true);
        BoxS(new Vector3(4.6f, 2.6f, -30f), new Vector3(0.7f, 5.2f, 0.7f), archWood, default, true);
        BoxS(new Vector3(0, 5.5f, -30f), new Vector3(10.4f, 0.8f, 0.8f), archWood);
        // arch sign boards sit ON the beam faces (beam faces at z=-30.4 /
        // -29.6), not inside the beam and not floating above it
        Sign("АРЕНА", new Vector3(0, 6.3f, -29.52f), 180f, 1.8f, new Color(1f, 0.85f, 0.3f));
        Sign("АРЕНА", new Vector3(0, 6.3f, -30.48f), 0f, 1.8f, new Color(1f, 0.85f, 0.3f));
    }
    void BuildVillageProps()
    {
        var wood = TexMat("wood", WoodTex(), Color.white, 1, 1);
        var woodDark = TexMat("woodD", WoodTex(), new Color(0.75f, 0.65f, 0.55f), 1, 1);
        var crateMat = TexMat("crate", WoodTex(), new Color(1.15f, 1f, 0.8f), 1, 1);
        var stone = TexMat("stone", ConcreteTex(), new Color(0.9f, 0.88f, 0.82f), 2, 1);
        var metal = Mat(new Color(0.45f, 0.5f, 0.55f), 0.35f, 0.7f);
        // crates & barrels as cover
        var cratePos = new[] {
            new Vector3(-7, 0, -14), new Vector3(7, 0, -14), new Vector3(-7, 0, 14), new Vector3(7, 0, 14),
            new Vector3(-14, 0, -7), new Vector3(14, 0, 7), new Vector3(-14, 0, 7), new Vector3(14, 0, -7),
            new Vector3(-24, 0, -10), new Vector3(24, 0, 10), new Vector3(-10, 0, 24), new Vector3(10, 0, -24) };
        for (int i = 0; i < cratePos.Length; i++)
        {
            float rot = (i * 37) % 50 - 25;
            if (SpawnPrefabSized("Crate", cratePos[i], rot, 1.3f) != null)
            {
                var cgo = new GameObject("CrateCol"); cgo.transform.SetParent(mapRoot, false);
                cgo.transform.position = cratePos[i] + Vector3.up * 0.65f;
                cgo.transform.rotation = Quaternion.Euler(0, rot, 0);
                cgo.AddComponent<BoxCollider>().size = new Vector3(1.3f, 1.3f, 1.3f);
            }
            else
            {
                BoxS(cratePos[i] + Vector3.up * 0.65f, new Vector3(1.3f, 1.3f, 1.3f), crateMat,
                    new Vector3(0, rot, 0), true);
                BoxS(cratePos[i] + Vector3.up * 0.65f, new Vector3(1.38f, 0.18f, 1.38f), woodDark, new Vector3(0, rot, 0));
            }
            if (i % 3 == 0)
                BoxS(cratePos[i] + new Vector3(0.25f, 1.85f, 0.1f), new Vector3(1.05f, 1.05f, 1.05f), crateMat,
                    new Vector3(0, rot + 18f, 0), true);
            if (i % 2 == 0)
            {
                var bp = cratePos[i] + new Vector3(1.5f, 0, 0.6f);
                if (SpawnPrefabSized("Barrel", bp, i * 40f, 1.1f) == null)
                {
                    CylS(bp + Vector3.up * 0.55f, 0.85f, 1.1f, wood);
                    CylS(bp + Vector3.up * 0.85f, 0.9f, 0.12f, metal);
                    CylS(bp + Vector3.up * 0.25f, 0.9f, 0.12f, metal);
                }
                var colGo = new GameObject("BarrelCol"); colGo.transform.SetParent(mapRoot, false);
                colGo.transform.position = bp + Vector3.up * 0.55f;
                var cc = colGo.AddComponent<CapsuleCollider>(); cc.radius = 0.45f; cc.height = 1.1f;
            }
        }
        // hay bales
        var hay = Mat(new Color(0.92f, 0.78f, 0.38f), 1f);
        foreach (var p in new[] { new Vector3(-22, 0, 6), new Vector3(22, 0, -6), new Vector3(6, 0, 22) })
        {
            CylS(p + Vector3.up * 0.85f, 1.7f, 1.3f, hay, new Vector3(0, 0, 90f));
            var colGo = new GameObject("HayCol"); colGo.transform.SetParent(mapRoot, false);
            colGo.transform.position = p + Vector3.up * 0.85f;
            colGo.AddComponent<SphereCollider>().radius = 0.85f;
        }
        // plaza fountain (offset from capture point B): detailed tiered
        // Blender fountain; old stacked cylinders kept only as fallback.
        var fp = new Vector3(11, 0, 11);
        var fount = SpawnPrefab("Fountain", fp, Quaternion.identity, Vector3.one);
        if (fount != null) MarkStatic(fount);
        else
        {
            CylS(fp + Vector3.up * 0.45f, 4.6f, 0.9f, stone);
            var fountainWater = TexMat("waterFountain", NoiseTex("waterN",
                new Color(0.16f, 0.42f, 0.72f), new Color(0.35f, 0.65f, 0.92f), 256, 3, 0.6f, 31),
                Color.white, 2, 2, 0.05f);
            waterMats.Add(fountainWater);
            CylS(fp + Vector3.up * 0.82f, 4.1f, 0.18f, fountainWater);
            CylS(fp + Vector3.up * 1.5f, 0.7f, 2.2f, stone);
            CylS(fp + Vector3.up * 2.7f, 1.9f, 0.35f, stone);
            SphS(fp + Vector3.up * 3.3f, Vector3.one * 0.55f,
                Mat(new Color(0.5f, 0.8f, 1f), 0.1f, 0f, new Color(0.3f, 0.6f, 1f) * 0.8f));
        }
        var fCol = new GameObject("FountainCol"); fCol.transform.SetParent(mapRoot, false);
        fCol.transform.position = fp + Vector3.up * 0.6f;
        var fc = fCol.AddComponent<CapsuleCollider>(); fc.radius = 2.3f; fc.height = 1.4f;
        // lamp posts along roads
        var lampGlow = Mat(new Color(1f, 0.9f, 0.6f), 0.4f, 0f, new Color(1f, 0.85f, 0.5f) * 1.2f);
        foreach (float d in new[] { -28f, -14f, 14f, 28f })
        foreach (var lp in new[] { new Vector3(-5.2f, 0, d), new Vector3(5.2f, 0, -d),
                 new Vector3(d, 0, 5.2f), new Vector3(-d, 0, -5.2f) })
        {
            if (SpawnPrefabSized("LampPost", lp, Mathf.Atan2(-lp.x, -lp.z) * Mathf.Rad2Deg, 4.7f) == null)
            {
                CylS(lp + Vector3.up * 2.1f, 0.18f, 4.2f, metal);
                SphS(lp + Vector3.up * 4.35f, Vector3.one * 0.5f, lampGlow);
                CylS(lp + Vector3.up * 4.65f, 0.85f, 0.3f, metal);
            }
            // prefab lamp already has its bulb at the arm end
            AddCapsuleCollider(lp + Vector3.up * 1.6f, 0.34f, 3.2f, "LampCol");
        }
        // perimeter wooden fence + invisible boundary walls (gaps visually at roads, walls keep players in)
        if (Resources.Load<GameObject>("Prefabs/Fence") != null)
        {
            // detailed 2.6 m prefab sections, one per post interval;
            // road crossings stay open where the roads leave the village.
            foreach (float side in new[] { -37.5f, 37.5f })
                for (float d = -37f; d < 37f; d += 2.6f)
                {
                    float mid = d + 1.3f;
                    if (Mathf.Abs(mid) < 6.3f) continue; // road crossing
                    var f1 = SpawnPrefab("Fence", new Vector3(mid, 0, side),
                        Quaternion.identity, Vector3.one);
                    if (f1 != null) MarkStatic(f1);
                    AddBoxCollider(new Vector3(mid, 0.65f, side), new Vector3(2.6f, 1.3f, 0.2f),
                        default, "FenceCol");
                    var f2 = SpawnPrefab("Fence", new Vector3(side, 0, mid),
                        Quaternion.Euler(0, 90f, 0), Vector3.one);
                    if (f2 != null) MarkStatic(f2);
                    AddBoxCollider(new Vector3(side, 0.65f, mid), new Vector3(0.2f, 1.3f, 2.6f),
                        default, "FenceCol");
                }
        }
        else
        {
            for (float d = -37f; d <= 37f; d += 2.6f)
            {
                foreach (var fp2 in new[] { new Vector3(d, 0, -37.5f), new Vector3(d, 0, 37.5f),
                         new Vector3(-37.5f, 0, d), new Vector3(37.5f, 0, d) })
                {
                    if (Mathf.Abs(fp2.x) < 5f && Mathf.Abs(fp2.z) > 37f) continue;
                    if (Mathf.Abs(fp2.z) < 5f && Mathf.Abs(fp2.x) > 37f) continue;
                    BoxS(fp2 + Vector3.up * 0.65f, new Vector3(0.22f, 1.3f, 0.22f), woodDark);
                }
            }
            foreach (float y in new[] { 0.55f, 1.05f })
            {
                BoxS(new Vector3(-21, y, -37.5f), new Vector3(32, 0.16f, 0.1f), wood, default, y > 1f);
                BoxS(new Vector3(21, y, -37.5f), new Vector3(32, 0.16f, 0.1f), wood, default, y > 1f);
                BoxS(new Vector3(-21, y, 37.5f), new Vector3(32, 0.16f, 0.1f), wood, default, y > 1f);
                BoxS(new Vector3(21, y, 37.5f), new Vector3(32, 0.16f, 0.1f), wood, default, y > 1f);
                BoxS(new Vector3(-37.5f, y, -21), new Vector3(0.1f, 0.16f, 32), wood, default, y > 1f);
                BoxS(new Vector3(-37.5f, y, 21), new Vector3(0.1f, 0.16f, 32), wood, default, y > 1f);
                BoxS(new Vector3(37.5f, y, -21), new Vector3(0.1f, 0.16f, 32), wood, default, y > 1f);
                BoxS(new Vector3(37.5f, y, 21), new Vector3(0.1f, 0.16f, 32), wood, default, y > 1f);
            }
        }
        // invisible bounds
        foreach (var (pos, size) in new[] {
            (new Vector3(0, 3, -38.2f), new Vector3(78, 6, 1)), (new Vector3(0, 3, 38.2f), new Vector3(78, 6, 1)),
            (new Vector3(-38.2f, 3, 0), new Vector3(1, 6, 78)), (new Vector3(38.2f, 3, 0), new Vector3(1, 6, 78)) })
        {
            var go = new GameObject("Bound"); go.transform.SetParent(mapRoot, false);
            go.transform.position = pos; go.AddComponent<BoxCollider>().size = size;
        }
        // benches + market stalls near plaza
        foreach (var bp in new[] { new Vector3(-8, 0, -11), new Vector3(8, 0, 11), new Vector3(-11, 0, 8) })
        {
            float brot = Mathf.Atan2(-bp.x, -bp.z) * Mathf.Rad2Deg;
            var bench = SpawnPrefab("Bench", bp, Quaternion.Euler(0, brot, 0), Vector3.one);
            if (bench != null) MarkStatic(bench);
            else
            {
                BoxS(bp + Vector3.up * 0.5f, new Vector3(2.4f, 0.16f, 0.7f), wood);
                BoxS(bp + new Vector3(0, 0.95f, -0.32f), new Vector3(2.4f, 0.7f, 0.12f), wood);
                BoxS(bp + new Vector3(-1f, 0.25f, 0), new Vector3(0.16f, 0.5f, 0.6f), metal);
                BoxS(bp + new Vector3(1f, 0.25f, 0), new Vector3(0.16f, 0.5f, 0.6f), metal);
            }
            AddBoxCollider(bp + Vector3.up * 0.55f, new Vector3(2.5f, 1.1f, 0.85f), default, "BenchCol");
        }
        var awningCols = new[] { new Color(0.9f, 0.35f, 0.3f), new Color(0.25f, 0.65f, 0.85f) };
        for (int i = 0; i < 2; i++)
        {
            var sp = i == 0 ? new Vector3(-11, 0, -11) : new Vector3(11, 0, -11);
            BoxS(sp + Vector3.up * 0.6f, new Vector3(3.4f, 1.2f, 1.6f), wood, default, true);
            foreach (float px in new[] { -1.6f, 1.6f }) foreach (float pz in new[] { -0.9f, 0.9f })
                CylS(sp + new Vector3(px, 1.5f, pz), 0.14f, 3f, woodDark);
            float srot = Mathf.Atan2(-sp.x, -sp.z) * Mathf.Rad2Deg;
            var sawn = SpawnPrefab("Awning", sp + Vector3.up * 3.05f,
                Quaternion.Euler(0, srot, 0), new Vector3(4f / 2.8f, 1f, 1f));
            if (sawn != null) MarkStatic(sawn);
            else
                BoxS(sp + Vector3.up * 3.15f, new Vector3(4f, 0.14f, 2.6f), Mat(awningCols[i], 0.8f),
                    new Vector3(10f, 0, 0));
            foreach (float px in new[] { -1.6f, 1.6f }) foreach (float pz in new[] { -0.9f, 0.9f })
                AddCapsuleCollider(sp + new Vector3(px, 1.5f, pz), 0.16f, 3f, "StallPostCol");
            for (int k = 0; k < 5; k++)
                SphS(sp + new Vector3(-1.3f + k * 0.65f, 1.45f, 0), Vector3.one * 0.42f,
                    Mat(new Color(0.95f, 0.55f + k * 0.07f, 0.2f), 0.6f));
        }
        // street signs at the plaza road crossings
        foreach (var sg in new[] { (new Vector3(5.2f, 0, 14f), 180f), (new Vector3(-5.2f, 0, -14f), 0f) })
        {
            var sgn = SpawnPrefab("StreetSign", sg.Item1, Quaternion.Euler(0, sg.Item2, 0), Vector3.one);
            if (sgn != null)
            {
                MarkStatic(sgn);
                AddCapsuleCollider(sg.Item1 + Vector3.up * 1.6f, 0.12f, 3.2f, "SignCol");
            }
        }
    }
    void BuildTreesAndNature()
    {
        var trunkMat = TexMat("bark", WoodTex(), new Color(0.42f, 0.34f, 0.26f), 2, 3);
        var leafMats = new[] {
            TexMat("leaves1", GrassTex(), new Color(0.42f, 0.56f, 0.38f), 3, 3),
            TexMat("leaves2", GrassTex(), new Color(0.52f, 0.64f, 0.42f), 3, 3),
            TexMat("leaves3", GrassTex(), new Color(0.46f, 0.60f, 0.44f), 3, 3) };
        var pineMat = TexMat("leavesPine", GrassTex(), new Color(0.34f, 0.50f, 0.36f), 3, 3);
        var foliageCard = CardMat("foliage_card", new Color(0.17f, 0.27f, 0.17f));
        var foliageDark = CardMat("foliage_dark", new Color(0.15f, 0.25f, 0.17f));
        var houseCenters = new[] {
            new Vector2(-16, -16), new Vector2(16, -16), new Vector2(-16, 16), new Vector2(16, 16),
            new Vector2(-27, -27), new Vector2(27, -27), new Vector2(-27, 27), new Vector2(27, 27) };
        bool ClearOfVillage(Vector3 p, float margin)
        {
            if (Mathf.Abs(p.x) < 6.5f || Mathf.Abs(p.z) < 6.5f) return false; // roads
            if (Mathf.Abs(p.x) < 11f && Mathf.Abs(p.z) < 11f) return false;   // plaza
            // fountain basin (11,11) + palms at (±7.5,±7.5): crowns reach ~2.5 m
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(11f, 11f)) < 6.5f) return false;
            foreach (var pp in new[] { new Vector2(-8.5f, 8.5f), new Vector2(8.5f, -8.5f) })
                if (Vector2.Distance(new Vector2(p.x, p.z), pp) < 4f) return false;
            foreach (var hc in houseCenters)
                if (Vector2.Distance(new Vector2(p.x, p.z), hc) < margin) return false;
            return true;
        }
        void Tree(Vector3 p, float scale, bool pine, bool collide)
        {
            // Massive realistic tree: thick tapered trunk, root flare,
            // real branches, dense leaf-card clusters at branch ends
            // (no Minecraft sphere canopy). Far forest keeps it cheaper.
            bool near = collide || p.magnitude < 92f;
            float trunkH = (pine ? 3.4f : 2.9f) * scale;
            float lean = Random.Range(-2.5f, 2.5f);
            var top = p + new Vector3(lean * 0.04f * scale, trunkH, Random.Range(-0.15f, 0.15f) * scale);
            int segs = near ? 4 : 2;
            for (int i = 0; i < segs; i++)
            {
                var a = Vector3.Lerp(p - Vector3.up * 0.3f, top, i / (float)segs);
                var b = Vector3.Lerp(p - Vector3.up * 0.3f, top, (i + 1) / (float)segs);
                float dia = Mathf.Lerp(0.95f, 0.42f, i / (float)segs) * scale;
                CylBetween(a, b, dia, trunkMat);
            }
            if (near) // root flare
                for (int i = 0; i < 5; i++)
                {
                    float a = i / 5f * Mathf.PI * 2f + Random.Range(-0.3f, 0.3f);
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    CylBetween(p + Vector3.up * 0.55f * scale,
                        p + dir * 0.85f * scale - Vector3.up * 0.15f, 0.30f * scale, trunkMat);
                }
            var cardMats = new[] { foliageCard, foliageDark,
                CardMat("foliage_card", new Color(0.21f, 0.30f, 0.16f)) };
            if (pine)
            {
                int layers = near ? 5 : 3;
                for (int k = 0; k < layers; k++)
                {
                    float t = k / (float)Mathf.Max(1, layers - 1);
                    float w = Mathf.Lerp(4.6f, 1.7f, t) * scale;
                    var c = top + Vector3.up * (0.5f + k * 1.05f) * scale;
                    SphS(c + new Vector3(Random.Range(-0.16f, 0.16f) * scale, 0,
                            Random.Range(-0.16f, 0.16f) * scale),
                        new Vector3(w * Random.Range(0.62f, 0.78f), 1.05f * scale,
                            w * Random.Range(0.62f, 0.78f)), pineMat,
                        new Vector3(Random.Range(-6f, 6f), Random.Range(0f, 180f),
                            Random.Range(-6f, 6f)));
                    if (near)
                        for (int j = 0; j < 6; j++)
                        {
                            float a = j * Mathf.PI / 3f + k * 0.7f;
                            CrossCards(c + new Vector3(Mathf.Cos(a), -0.12f, Mathf.Sin(a)) * w * 0.34f,
                                w * 0.62f, 1.5f * scale, foliageDark, Random.Range(0f, 90f));
                        }
                }
            }
            else
            {
                int branches = near ? 7 : 4;
                var crownC = top + Vector3.up * 1.9f * scale;
                SphS(crownC, new Vector3(Random.Range(2.0f, 2.5f),
                        Random.Range(1.7f, 2.1f), Random.Range(2.0f, 2.5f)) * scale,
                    leafMats[Random.Range(0, leafMats.Length)],
                    new Vector3(Random.Range(-9f, 9f), Random.Range(0f, 180f),
                        Random.Range(-9f, 9f)));
                for (int i = 0; i < branches; i++)
                {
                    float a = i / (float)branches * Mathf.PI * 2f + Random.Range(-0.35f, 0.35f);
                    float reach = Random.Range(1.7f, 2.6f) * scale;
                    var end = top + new Vector3(Mathf.Cos(a) * reach,
                        Random.Range(1.2f, 2.5f) * scale, Mathf.Sin(a) * reach);
                    var mid = Vector3.Lerp(top, end, 0.55f) + Vector3.up * 0.25f * scale;
                    CylBetween(top - Vector3.up * 0.3f * scale, mid, 0.34f * scale, trunkMat);
                    CylBetween(mid, end, 0.18f * scale, trunkMat);
                    if (near)
                    {
                        CrossCards(end, Random.Range(3.0f, 3.9f) * scale,
                            Random.Range(2.1f, 2.8f) * scale,
                            cardMats[i % cardMats.Length], Random.Range(0f, 90f));
                        CrossCards(Vector3.Lerp(mid, end, 0.6f) + Vector3.up * 0.4f * scale,
                            2.1f * scale, 1.8f * scale,
                            cardMats[(i + 1) % cardMats.Length], Random.Range(0f, 90f));
                    }
                }
                if (near)
                {
                    CrossCards(crownC + Vector3.up * 1.1f * scale, 3.8f * scale, 3.0f * scale,
                        foliageCard, Random.Range(0f, 90f));
                    CrossCards(crownC - Vector3.up * 0.7f * scale, 4.2f * scale, 2.6f * scale,
                        foliageDark, Random.Range(0f, 90f));
                }
                else
                    CrossCards(crownC, 5.2f * scale, 4.2f * scale, foliageCard, Random.Range(0f, 90f));
            }
            if (collide)
            {
                var go = new GameObject("TreeCol"); go.transform.SetParent(mapRoot, false);
                go.transform.position = p + Vector3.up * 1.4f;
                var cc = go.AddComponent<CapsuleCollider>(); cc.radius = 0.48f * scale; cc.height = 2.8f;
            }
        }
        // inside arena: gardens / street trees (with collision) — margin
        // 11 keeps crowns (reach ~4 m at scale 1.55) clear of roofs/walls
        int placed = 0, guard = 0;
        while (placed < 46 && guard++ < 900)
        {
            var p = new Vector3(Random.Range(-35f, 35f), 0, Random.Range(-35f, 35f));
            if (!ClearOfVillage(p, 11f)) continue;
            Tree(p, Random.Range(1.05f, 1.55f), Random.value < 0.3f, true);
            placed++;
        }
        // palms near plaza corners (sandy-arena heritage) — diagonal pair
        // only: the four-corner layout put a palm right in front of the
        // plaza camera and its crown over the house roofs (was ±12, then
        // ±7.5: trunk filled the fountain shot). Now 4+ m clear of every
        // house corner, with a tighter crown so no leaf can reach a roof.
        foreach (var pp in new[] { new Vector3(-8.5f, 0, 8.5f), new Vector3(8.5f, 0, -8.5f),
                 new Vector3(-31, 0, 6), new Vector3(31, 0, -6) })
        {
            CylS(pp + Vector3.up * 2.6f, 0.45f, 5.2f, trunkMat, new Vector3(4f, 0, 3f));
            for (int k = 0; k < 6; k++)
            {
                float a = k * 60f;
                var dir = Quaternion.Euler(0, a, 0) * Vector3.right;
                SphS(pp + Vector3.up * (5.45f - 0.35f) + dir * 1.05f,
                    new Vector3(Random.Range(2.0f, 2.6f), 0.26f, Random.Range(0.55f, 0.85f)),
                    leafMats[Random.Range(0, leafMats.Length)],
                    new Vector3(Random.Range(-14f, 4f), -a + Random.Range(-9f, 9f),
                        Random.Range(-10f, 10f)));
            }
            var go = new GameObject("PalmCol"); go.transform.SetParent(mapRoot, false);
            go.transform.position = pp + Vector3.up * 1.6f;
            var cc = go.AddComponent<CapsuleCollider>(); cc.radius = 0.4f; cc.height = 3.2f;
        }
        // outside: dense forest on the hills (combined, no collision)
        for (int i = 0; i < 520; i++)
        {
            float a = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(46f, 150f);
            var p = new Vector3(Mathf.Cos(a) * dist, 0, Mathf.Sin(a) * dist);
            p.y = Mathf.Max(0f, (dist - 55f) * 0.09f) + Random.Range(-0.5f, 1.5f);
            Tree(p, Random.Range(1.1f, 2.1f), Random.value < 0.45f, false);
        }
        // grass tufts + flowers + rocks inside
        var tuftMats = new[] { Mat(new Color(0.17f, 0.36f, 0.16f), 1f), Mat(new Color(0.24f, 0.44f, 0.19f), 1f),
            Mat(new Color(0.33f, 0.48f, 0.21f), 1f) };
        var grassMats = new[] {
            CardMat("grass_card", new Color(0.17f, 0.28f, 0.15f)),
            CardMat("grass_card", new Color(0.23f, 0.33f, 0.16f)),
            CardMat("grass_card", new Color(0.29f, 0.36f, 0.17f)),
            CardMat("grass_card", new Color(0.20f, 0.30f, 0.20f)),
            CardMat("grass_card", new Color(0.33f, 0.38f, 0.19f)) };
        for (int i = 0; i < 14000; i++)
        {
            var p = new Vector3(Random.Range(-37f, 37f), 0, Random.Range(-37f, 37f));
            if (Mathf.Abs(p.x) < 4.6f || Mathf.Abs(p.z) < 4.6f) continue;
            bool inHouse = false;
            foreach (var hc in houseCenters)
                if (Mathf.Abs(p.x - hc.x) < 5.6f && Mathf.Abs(p.z - hc.y) < 5.0f)
                { inHouse = true; break; }
            if (inHouse) continue;
            GrassTuft(p, Random.Range(0.15f, 0.36f), grassMats);
        }
        var flowerMats = new[] {
            Mat(new Color(0.95f, 0.4f, 0.6f), 0.7f, 0f, new Color(0.5f, 0.1f, 0.25f) * 0.5f),
            Mat(new Color(0.98f, 0.85f, 0.3f), 0.7f, 0f, new Color(0.5f, 0.4f, 0.05f) * 0.5f),
            Mat(Color.white, 0.7f) };
        for (int i = 0; i < 650; i++)
        {
            var p = new Vector3(Random.Range(-36f, 36f), 0, Random.Range(-36f, 36f));
            if (Mathf.Abs(p.x) < 5f || Mathf.Abs(p.z) < 5f) continue;
            bool inHouseF = false;
            foreach (var hc in houseCenters)
                if (Mathf.Abs(p.x - hc.x) < 5.6f && Mathf.Abs(p.z - hc.y) < 5.0f)
                { inHouseF = true; break; }
            if (inHouseF) continue;
            SphS(p + Vector3.up * 0.26f, Vector3.one * Random.Range(0.14f, 0.24f), flowerMats[i % 3]);
            CylS(p + Vector3.up * 0.15f, 0.06f, 0.3f, tuftMats[0]);
        }
        var rockMat = TexMat("rock", ConcreteTex(), new Color(0.75f, 0.74f, 0.72f), 1, 1);
        for (int i = 0; i < 46; i++)
        {
            var p = new Vector3(Random.Range(-36f, 36f), 0, Random.Range(-36f, 36f));
            if (Mathf.Abs(p.x) < 5.5f || Mathf.Abs(p.z) < 5.5f) continue;
            // rocks must not sit inside houses or the fountain basin
            bool inHouseR = false;
            foreach (var hc in houseCenters)
                if (Mathf.Abs(p.x - hc.x) < 5.6f && Mathf.Abs(p.z - hc.y) < 5.0f)
                { inHouseR = true; break; }
            if (inHouseR) continue;
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(11f, 11f)) < 4f) continue;
            float s = Random.Range(0.4f, 1.25f);
            SphS(p + Vector3.up * s * 0.32f, new Vector3(s, s * 0.72f, s * 0.85f), rockMat,
                new Vector3(Random.Range(-14f, 14f), Random.Range(0, 180f), Random.Range(-14f, 14f)));
            if (s > 0.75f)
            {
                var rgo = new GameObject("RockCol"); rgo.transform.SetParent(mapRoot, false);
                rgo.transform.position = p + Vector3.up * s * 0.3f;
                rgo.AddComponent<SphereCollider>().radius = s * 0.42f;
            }
        }
        // hedges + flower beds + dirt wear at house bases (Manus dirt decals)
        var hedgeMat = TexMat("hedge", GrassTex(), new Color(0.44f, 0.58f, 0.40f), 3, 1);
        var dirtMat = TexMat("dirtBase", DirtTex(), new Color(0.8f, 0.72f, 0.6f), 3, 3);
        foreach (var hc in houseCenters)
        {
            CylS(new Vector3(hc.x, 0.04f, hc.y), 13.5f, 0.07f, dirtMat);
            for (int hi = 0; hi < 4; hi++)
            {
                float a = hi * Mathf.PI / 2f + 0.4f;
                var hp = new Vector3(hc.x + Mathf.Cos(a) * 7.4f, 0, hc.y + Mathf.Sin(a) * 6.6f);
                if (Mathf.Abs(hp.x) > 35f || Mathf.Abs(hp.z) > 35f) continue;
                SphS(hp + Vector3.up * 0.40f,
                    new Vector3(Random.Range(1.9f, 2.5f), Random.Range(0.6f, 0.85f),
                        Random.Range(0.85f, 1.15f)), hedgeMat,
                    new Vector3(Random.Range(-7f, 7f), -a * Mathf.Rad2Deg + Random.Range(-14f, 14f),
                        Random.Range(-7f, 7f)));
                for (int hk = 0; hk < 3; hk++)
                    CrossCards(hp + new Vector3(Random.Range(-0.8f, 0.8f),
                            0.80f + Random.Range(-0.10f, 0.25f), Random.Range(-0.35f, 0.35f)),
                        Random.Range(2.2f, 2.9f), Random.Range(1.35f, 1.7f),
                        hk % 2 == 0 ? foliageCard : foliageDark, Random.Range(0f, 90f));
                AddCapsuleCollider(hp + Vector3.up * 0.55f, 0.75f, 1.1f, "HedgeCol");
            }
        }
        // bushes by houses — kept 7.5–9.5 m out so foliage cards cannot
        // reach through a wall or roof edge
        for (int i = 0; i < 40; i++)
        {
            var hc = houseCenters[i % houseCenters.Length];
            float a = Random.Range(0f, Mathf.PI * 2f);
            var p = new Vector3(hc.x + Mathf.Cos(a) * Random.Range(7.5f, 9.5f), 0,
                hc.y + Mathf.Sin(a) * Random.Range(7f, 9f));
            if (Mathf.Abs(p.x) > 36f || Mathf.Abs(p.z) > 36f) continue;
            float s = Random.Range(1f, 1.7f);
            SphS(p + Vector3.up * s * 0.42f,
                new Vector3(s * Random.Range(0.85f, 1.2f), s * Random.Range(0.65f, 0.95f),
                    s * Random.Range(0.85f, 1.2f)), leafMats[i % leafMats.Length],
                new Vector3(Random.Range(-10f, 10f), Random.Range(0f, 180f), Random.Range(-10f, 10f)));
            CrossCards(p + Vector3.up * s * 0.55f, s * 1.55f, s * 1.15f,
                foliageCard, Random.Range(0f, 90f));
            CrossCards(p + Vector3.up * s * 0.72f, s * 1.15f, s * 0.9f,
                foliageDark, Random.Range(0f, 90f));
            AddCapsuleCollider(p + Vector3.up * 0.5f, s * 0.34f, 1f, "BushCol");
        }
    }

    void BuildPhProps()
    {
        // Poly Haven CC0 realistic props (2K textures)
        var spots = new[] {
            new Vector3(-6.5f,0,-18), new Vector3(6.8f,0,-14), new Vector3(-18,0,6.5f),
            new Vector3(18,0,-6.5f), new Vector3(-6.5f,0,20), new Vector3(7,0,24),
            new Vector3(-24,0,-6.8f), new Vector3(24,0,6.8f), new Vector3(18,0,4),
            new Vector3(-18,0,-4) };
        for (int i = 0; i < spots.Length; i++)
        {
            var p = spots[i];
            if (i % 3 == 0)
            {
                SpawnPrefabSized("PHBarrel", p, Random.Range(0f,360f), 0.92f);
                SpawnPrefabSized("PHBarrel", p + new Vector3(0.75f,0,0.3f), Random.Range(0f,360f), 0.92f);
                AddCapsuleCollider(p + Vector3.up*0.45f, 0.42f, 0.95f, "BarrelCol");
            }
            else if (i % 3 == 1)
            {
                SpawnPrefabSized("PHCrate", p, Random.Range(0f,360f), 0.95f);
                AddBoxCollider(p + Vector3.up*0.45f, new Vector3(1.1f,0.95f,1.1f), default, "CrateCol");
            }
            else
            {
                SpawnPrefabSized("PHRock", p, Random.Range(0f,360f), 1.15f);
                AddCapsuleCollider(p + Vector3.up*0.4f, 0.65f, 0.9f, "RockCol");
            }
        }
        for (int i = 0; i < 10; i++)
        {
            var p = new Vector3(Random.Range(-35f,35f), 0, Random.Range(-35f,35f));
            if (Mathf.Abs(p.x) < 5.5f || Mathf.Abs(p.z) < 5.5f) continue;
            SpawnPrefabSized("PHShrub", p, Random.Range(0f,360f), Random.Range(0.4f,0.65f));
        }
    }

    // ---------- neon rooftops ----------
    void BuildNeonMap()
    {
        mapBound = 42f; fallDeathY = 4f;
        var concrete = TexMat("concrete", ConcreteTex(), new Color(0.62f, 0.66f, 0.74f), 4, 4);
        var roofMat = TexMat("metalRoof", ConcreteTex(), new Color(0.30f, 0.34f, 0.42f), 5, 5, 0.18f); // wet neon
        var darkMetal = Mat(new Color(0.16f, 0.18f, 0.24f), 0.45f, 0.6f);
        var wood = TexMat("wood", WoodTex(), new Color(0.9f, 0.8f, 0.7f), 1, 4);
        var neonCols = new[] {
            new Color(0f, 0.9f, 1f), new Color(1f, 0f, 0.67f), // Manus cyan/magenta new Color(1f, 0.6f, 0.15f),
            new Color(0.55f, 0.35f, 1f), new Color(0.3f, 1f, 0.55f), new Color(1f, 0.3f, 0.3f) };
        Material NeonMat(Color c) => Mat(c, 0.25f, 0f, c * 3.6f);

        // streets far below
        BoxS(new Vector3(0, -0.6f, 0), new Vector3(340, 1, 340),
            TexMat("asphaltN", AsphaltTex(), new Color(0.55f, 0.58f, 0.7f), 40, 40));
        var streetGlow = NeonMat(new Color(0.2f, 0.7f, 0.9f));
        for (float d = -81f; d <= 81f; d += 27f)
        {
            BoxS(new Vector3(d + 13.5f, 0.02f, 0), new Vector3(0.35f, 0.05f, 190), streetGlow);
            BoxS(new Vector3(0, 0.02f, d + 13.5f), new Vector3(190, 0.05f, 0.35f), streetGlow);
        }
        // distant city silhouette ring
        for (int i = 0; i < 70; i++)
        {
            float a = i / 70f * Mathf.PI * 2f + Random.Range(-0.03f, 0.03f);
            float dist = Random.Range(95f, 165f);
            float h = Random.Range(22f, 62f), w = Random.Range(13f, 24f);
            var p = new Vector3(Mathf.Cos(a) * dist, h / 2f, Mathf.Sin(a) * dist);
            BoxS(p, new Vector3(w, h, w),
                TexMat("facadeFar" + (i % 3), FacadeTex(i % 3), new Color(0.55f, 0.6f, 0.75f), 2, Mathf.Max(2f, h / 9f)),
                new Vector3(0, Random.Range(0, 90f), 0));
            if (i % 3 == 0)
                BoxS(p + Vector3.up * (h / 2f + 0.4f), new Vector3(w + 0.4f, 0.5f, w + 0.4f),
                    NeonMat(neonCols[i % neonCols.Length]));
        }
        // stars + moon
        var starMat = Mat(Color.white, 1f, 0f, Color.white * 1.6f);
        for (int i = 0; i < 240; i++)
        {
            float a = Random.Range(0f, Mathf.PI * 2f), el = Random.Range(0.25f, 1.35f);
            var p = new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el)) * 230f;
            SphS(p, Vector3.one * Random.Range(0.5f, 1.1f), starMat);
        }
        SphS(new Vector3(120, 130, -150), Vector3.one * 17f,
            Mat(new Color(0.92f, 0.95f, 1f), 1f, 0f, new Color(0.8f, 0.85f, 1f) * 1.5f));
        var puddle = CardMat("radial_alpha", new Color(0.25f, 0.5f, 0.75f, 0.4f), true);
        for (int i = 0; i < 90; i++)
        {
            float ds = Random.Range(3f, 9f);
            QuadS(new Vector3(Random.Range(-80f, 80f), 0.06f, Random.Range(-80f, 80f)),
                new Vector2(ds, ds * 0.6f), puddle, new Vector3(90f, Random.Range(0f, 180f), 0));
        }
        BuildClouds(10, 78f, new Color(0.4f, 0.45f, 0.65f), 170f);

        // 9 towers, 3x3
        float[,] heights = { { 22f, 26f, 20f }, { 28f, 33f, 24f }, { 21f, 25f, 29f } };
        float[,] sizes = { { 18f, 17f, 18f }, { 17f, 19f, 17f }, { 18f, 17f, 18f } };
        var centers = new Vector3[9]; var hs = new float[9]; var ss = new float[9];
        string[] signWords = { "НЕОН", "ГОТЕЛЬ", "АРЕНА", "КАФЕ", "КЛУБ", "БАР", "СИНТ", "ХВИЛЯ", "ДАХ" };
        for (int gx = 0; gx < 3; gx++) for (int gz = 0; gz < 3; gz++)
        {
            int idx = gz * 3 + gx;
            float cx = (gx - 1) * 27f, cz = (gz - 1) * 27f;
            float h = heights[gz, gx], s = sizes[gz, gx];
            centers[idx] = new Vector3(cx, h, cz); hs[idx] = h; ss[idx] = s;
            var facade = TexMat("facadeT" + idx, FacadeTex(idx % 4),
                new Color(0.9f, 0.92f, 1f), 3, Mathf.Max(3f, h / 7f));
            BoxS(new Vector3(cx, h / 2f, cz), new Vector3(s, h, s), facade, default, true);
            BoxS(new Vector3(cx, h + 0.18f, cz), new Vector3(s + 0.5f, 0.36f, s + 0.5f), roofMat);
            areas.Add(new Area { x0 = cx - s / 2f - 0.25f, x1 = cx + s / 2f + 0.25f,
                z0 = cz - s / 2f - 0.25f, z1 = cz + s / 2f + 0.25f, h = h + 0.36f });
            centers[idx] = new Vector3(cx, h + 0.36f, cz);
            // parapet + neon roof edge
            var neon = NeonMat(neonCols[idx % neonCols.Length]);
            float e = s / 2f + 0.1f, py = h + 0.75f;
            // parapets COLLIDE, with gaps where bridges/planks connect
            void Parapet(bool alongX, float fixedCoord, bool hasBridge, float cornerGapSign)
            {
                float half = s / 2f + 0.25f;
                var segs = new System.Collections.Generic.List<(float, float)>();
                if (hasBridge) { segs.Add((-half, -1.95f)); segs.Add((1.95f, half)); }
                else segs.Add((-half, half));
                if (cornerGapSign != 0)
                    for (int si = 0; si < segs.Count; si++)
                    {
                        var sg = segs[si];
                        if (cornerGapSign > 0 && sg.Item2 > half - 2.4f) sg.Item2 = half - 2.4f;
                        if (cornerGapSign < 0 && sg.Item1 < -half + 2.4f) sg.Item1 = -half + 2.4f;
                        segs[si] = sg;
                    }
                foreach (var sg in segs)
                {
                    float len = sg.Item2 - sg.Item1;
                    if (len < 0.4f) continue;
                    float midC = (sg.Item1 + sg.Item2) / 2f;
                    if (alongX)
                        BoxS(new Vector3(cx + midC, py, fixedCoord), new Vector3(len, 0.85f, 0.35f), concrete, default, true);
                    else
                        BoxS(new Vector3(fixedCoord, py, cz + midC), new Vector3(0.35f, 0.85f, len), concrete, default, true);
                }
            }
            bool cornerTower = gx != 1 && gz != 1;
            float cgx = cornerTower ? (gx == 0 ? 1f : -1f) : 0f;
            float cgz = cornerTower ? (gz == 0 ? 1f : -1f) : 0f;
            Parapet(true, cz - e, gz > 0, cgx);
            Parapet(true, cz + e, gz < 2, cgx);
            Parapet(false, cx - e, gx > 0, cgz);
            Parapet(false, cx + e, gx < 2, cgz);
            BoxS(new Vector3(cx, py + 0.5f, cz - e), new Vector3(s + 0.6f, 0.16f, 0.42f), neon);
            BoxS(new Vector3(cx, py + 0.5f, cz + e), new Vector3(s + 0.6f, 0.16f, 0.42f), neon);
            BoxS(new Vector3(cx - e, py + 0.5f, cz), new Vector3(0.42f, 0.16f, s + 0.6f), neon);
            BoxS(new Vector3(cx + e, py + 0.5f, cz), new Vector3(0.42f, 0.16f, s + 0.6f), neon);
            // vertical neon sign strip + word on outer face
            float outX = gx == 0 ? -1f : gx == 2 ? 1f : 0f;
            float outZ = gz == 0 ? -1f : gz == 2 ? 1f : (gx == 1 ? 1f : 0f);
            if (outX != 0f)
            {
                // neon strip flush on the facade (back edge inside the wall)
                // and the word board mounted just in front of it — no gap
                // for the text to float in, and the board's back sits on
                // the strip face.
                BoxS(new Vector3(cx + outX * (s / 2f + 0.12f), h - 4.5f, cz), new Vector3(0.3f, 8f, 1.1f), neon);
                Sign(signWords[idx], new Vector3(cx + outX * (s / 2f + 0.32f), h - 2.2f, cz),
                    outX > 0 ? -90f : 90f, 2.0f, neonCols[idx % neonCols.Length]);
            }
            else if (outZ != 0f)
            {
                BoxS(new Vector3(cx, h - 4.5f, cz + outZ * (s / 2f + 0.12f)), new Vector3(1.1f, 8f, 0.3f), neon);
                Sign(signWords[idx], new Vector3(cx, h - 2.2f, cz + outZ * (s / 2f + 0.32f)),
                    outZ > 0 ? 180f : 0f, 2.0f, neonCols[idx % neonCols.Length]);
            }
            // roof props: AC units, vents, crates, antenna with blinker
            for (int k = 0; k < 3; k++)
            {
                var ap = new Vector3(cx + Random.Range(-s / 3f, s / 3f), 0, cz + Random.Range(-s / 3f, s / 3f));
                if (Vector2.Distance(new Vector2(ap.x, ap.z), new Vector2(cx, cz)) < 3.4f) ap.x += 4.5f;
                float ah = Random.Range(0.9f, 1.5f);
                BoxS(ap + Vector3.up * (h + 0.36f + ah / 2f), new Vector3(1.9f, ah, 1.4f), darkMetal,
                    new Vector3(0, Random.Range(0, 90f), 0), true);
                CylS(ap + Vector3.up * (h + 0.36f + ah + 0.22f), 0.95f, 0.45f, concrete);
            }
            var crateP = new Vector3(cx + (idx % 2 == 0 ? -5.5f : 5.5f), h + 0.36f, cz + (idx % 3 - 1) * 5f);
            BoxS(crateP + Vector3.up * 0.65f, new Vector3(1.3f, 1.3f, 1.3f),
                TexMat("crate", WoodTex(), new Color(0.85f, 0.8f, 0.9f), 1, 1),
                new Vector3(0, idx * 23f, 0), true);
            var antP = new Vector3(cx - s / 2f + 1.6f, h + 0.36f, cz - s / 2f + 1.6f);
            CylS(antP + Vector3.up * 2.6f, 0.14f, 5.2f, darkMetal);
            AddCapsuleCollider(antP + Vector3.up * 1.4f, 0.3f, 2.8f, "AntennaCol");
            BoxS(antP + Vector3.up * 4.2f, new Vector3(1.7f, 0.1f, 0.1f), darkMetal);
            var blink = Prim("Blink", PrimitiveType.Sphere, antP + Vector3.up * 5.35f,
                Vector3.one * 0.42f, NeonMat(new Color(1f, 0.2f, 0.2f)), mapRoot).transform;
            blinkers.Add(blink);
            // helipad ring on center tower
            if (idx == 4)
            {
                for (int k = 0; k < 20; k++)
                {
                    float a = k / 20f * Mathf.PI * 2f;
                    BoxS(new Vector3(cx + Mathf.Cos(a) * 5.6f, h + 0.42f, cz + Mathf.Sin(a) * 5.6f),
                        new Vector3(1.7f, 0.08f, 0.4f), NeonMat(new Color(1f, 0.85f, 0.25f)),
                        new Vector3(0, -a * Mathf.Rad2Deg, 0));
                }
                // board stands ON the roof: raised so its bottom edge
                // clears the roof slab instead of clipping through it
                Sign("H", new Vector3(cx, h + 1.9f, cz), 0f, 3f, new Color(1f, 0.85f, 0.25f));
            }
        }
        // bridges between orthogonal neighbours + diagonal planks
        nodes.AddRange(centers);
        var edges = new List<(int, int, bool)>();
        for (int gz = 0; gz < 3; gz++) for (int gx = 0; gx < 3; gx++)
        {
            int idx = gz * 3 + gx;
            if (gx < 2) edges.Add((idx, idx + 1, false));
            if (gz < 2) edges.Add((idx, idx + 3, false));
        }
        edges.Add((0, 4, true)); edges.Add((2, 4, true)); edges.Add((6, 4, true)); edges.Add((8, 4, true));
        var adj = new List<HashSet<int>>();
        void EnsureNode(int n) { while (adj.Count <= n) adj.Add(new HashSet<int>()); }
        for (int i = 0; i < 9; i++) EnsureNode(i);
        int bridgeIdx = 0;
        foreach (var (a, b, plank) in edges)
        {
            Vector3 ca = centers[a], cb = centers[b];
            Vector3 dirH = new Vector3(cb.x - ca.x, 0, cb.z - ca.z).normalized;
            Vector3 pa = ca + dirH * (ss[a] / 2f - 0.4f);
            Vector3 pb = cb - dirH * (ss[b] / 2f - 0.4f);
            float len = Vector3.Distance(new Vector3(pa.x, 0, pa.z), new Vector3(pb.x, 0, pb.z));
            float dh = pb.y - pa.y;
            float yawDeg = Mathf.Atan2(dirH.x, dirH.z) * Mathf.Rad2Deg;
            float pitchDeg = -Mathf.Atan2(dh, len) * Mathf.Rad2Deg;
            var mid = (pa + pb) / 2f;
            float width = plank ? 1.55f : 3.1f;
            var deckMat = plank ? wood : darkMetal;
            BoxS(mid + Vector3.down * 0.18f, new Vector3(width, 0.36f, len + 1.2f), deckMat,
                new Vector3(pitchDeg, yawDeg, 0), true);
            areas.Add(new Area { bridge = true, a = new Vector2(pa.x, pa.z), b = new Vector2(pb.x, pb.z),
                width = width, ha = pa.y, hb = pb.y });
            var neon = NeonMat(neonCols[bridgeIdx % neonCols.Length]);
            Vector3 perp = new Vector3(dirH.z, 0, -dirH.x);
            if (!plank)
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    // bridge rails COLLIDE as one solid side wall per side
                    BoxS(mid + perp * side * (width / 2f - 0.08f) + Vector3.up * 0.55f,
                        new Vector3(0.14f, 0.14f, len + 1f), neon, new Vector3(pitchDeg, yawDeg, 0));
                    BoxS(mid + perp * side * (width / 2f - 0.08f) + Vector3.up * 1.05f,
                        new Vector3(0.1f, 0.1f, len + 1f), darkMetal, new Vector3(pitchDeg, yawDeg, 0));
                    AddBoxCollider(mid + perp * side * (width / 2f - 0.08f) + Vector3.up * 0.55f,
                        new Vector3(0.22f, 1.25f, len + 1f), new Vector3(pitchDeg, yawDeg, 0), "RailCol");
                    for (float t = 0.08f; t < 1f; t += 0.16f)
                    {
                        var pp = Vector3.Lerp(pa, pb, t) + perp * side * (width / 2f - 0.08f);
                        CylS(pp + Vector3.up * 0.52f, 0.09f, 1.05f, darkMetal);
                    }
                }
            }
            else
            {
                BoxS(mid + Vector3.up * 0.06f, new Vector3(0.22f, 0.06f, len), neon,
                    new Vector3(pitchDeg, yawDeg, 0));
                for (float t = 0.1f; t < 0.95f; t += 0.14f)
                    BoxS(Vector3.Lerp(pa, pb, t) + Vector3.up * 0.05f,
                        new Vector3(width + 0.15f, 0.09f, 0.32f), wood, new Vector3(pitchDeg, yawDeg, 0));
                foreach (float side in new[] { -1f, 1f })
                    BoxS(mid + perp * side * (width / 2f - 0.05f) - Vector3.up * 0.28f,
                        new Vector3(0.16f, 0.55f, len + 1f), darkMetal, new Vector3(pitchDeg, yawDeg, 0));
            }
            int nodeIdx = nodes.Count;
            nodes.Add(mid + Vector3.up * 0.1f);
            EnsureNode(nodeIdx);
            adj[a].Add(nodeIdx); adj[nodeIdx].Add(a);
            adj[b].Add(nodeIdx); adj[nodeIdx].Add(b);
            bridgeIdx++;
        }
        graph = new List<int>[adj.Count];
        for (int i = 0; i < adj.Count; i++) graph[i] = new List<int>(adj[i]);
        waypoints.AddRange(nodes);
        // colored point lights (few, for neon glow on roofs)
        var lightCols = new[] { new Color(0.2f, 0.85f, 1f), new Color(1f, 0.3f, 0.85f),
            new Color(1f, 0.6f, 0.2f), new Color(0.5f, 0.4f, 1f) };
        for (int i = 0; i < 4; i++)
        {
            var l = new GameObject("NeonLight").AddComponent<Light>();
            l.transform.SetParent(mapRoot, false);
            l.transform.position = centers[i * 2] + Vector3.up * 13f;
            l.type = LightType.Point; l.color = lightCols[i];
            // accent glow on the roofs: a touch stronger, tighter range so
            // the colour stays on its own tower instead of washing the map
            l.intensity = 10f; l.range = 30f; l.shadows = LightShadows.None;
        }
        // moving cars below
        var carCols = new[] { new Color(0.9f, 0.3f, 0.3f), new Color(0.3f, 0.6f, 0.95f),
            new Color(0.95f, 0.85f, 0.3f), new Color(0.85f, 0.85f, 0.9f) };
        for (int i = 0; i < 8; i++)
        {
            bool alongX = i % 2 == 0;
            float lane = (i / 2 - 1.5f) * 27f + 13.5f;
            Vector3 carPos = alongX ? new Vector3(Random.Range(-70f, 70f), 0f, lane)
                                    : new Vector3(lane, 0f, Random.Range(-70f, 70f));
            Quaternion carRot = Quaternion.Euler(0, alongX ? 90f : 0f, 0);
            Transform car;
            var prefabCar = SpawnPrefab("Car", carPos, carRot, Vector3.one);
            if (prefabCar != null)
            {
                car = prefabCar.transform; car.name = "Car";
                TintCar(car, carCols[i % 4]);
                // neon glow strips proud of the bumpers (visible from rooftops)
                Box("Headlights", new Vector3(0, 0.62f, 2.32f), new Vector3(1.6f, 0.3f, 0.1f),
                    NeonMat(new Color(1f, 0.95f, 0.7f)), car);
                Box("Taillights", new Vector3(0, 0.62f, -2.32f), new Vector3(1.6f, 0.3f, 0.1f),
                    NeonMat(new Color(1f, 0.2f, 0.2f)), car);
            }
            else
            {
                car = new GameObject("Car").transform;
                car.SetParent(mapRoot, false);
                car.position = carPos + Vector3.up * 0.55f;
                car.rotation = carRot;
                Box("CarBody", Vector3.zero, new Vector3(1.9f, 0.65f, 4.3f), Mat(carCols[i % 4], 0.35f, 0.4f), car);
                Box("CarCab", new Vector3(0, 0.55f, -0.2f), new Vector3(1.7f, 0.6f, 2.1f),
                    Mat(new Color(0.12f, 0.16f, 0.24f), 0.2f, 0.5f), car);
                Box("Headlights", new Vector3(0, 0.05f, 2.18f), new Vector3(1.6f, 0.3f, 0.1f),
                    NeonMat(new Color(1f, 0.95f, 0.7f)), car);
                Box("Taillights", new Vector3(0, 0.05f, -2.18f), new Vector3(1.6f, 0.3f, 0.1f),
                    NeonMat(new Color(1f, 0.2f, 0.2f)), car);
            }
            cars.Add(car);
        }
        // spawns: tower centers + offsets
        for (int i = 0; i < 9; i++)
        {
            spawns.Add(centers[i] + new Vector3(3.5f, 0.2f, 3.5f));
            spawns.Add(centers[i] + new Vector3(-3.5f, 0.2f, -3.5f));
            spawns.Add(centers[i] + new Vector3(-3.5f, 0.2f, 3.5f));
        }
    }
    float GroundHeightAt(Vector3 p)
    {
        if (mapId == 0) return 0f;
        if (mapId == 2) return TerrainHeight(p.x, p.z);
        float best = -999f;
        foreach (var a in areas)
        {
            if (!a.bridge)
            {
                if (p.x >= a.x0 && p.x <= a.x1 && p.z >= a.z0 && p.z <= a.z1) best = Mathf.Max(best, a.h);
            }
            else
            {
                Vector2 q = new Vector2(p.x, p.z), ab = a.b - a.a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a.a, ab) / ab.sqrMagnitude);
                Vector2 closest = a.a + ab * t;
                if (Vector2.Distance(q, closest) <= a.width / 2f + 0.25f)
                    best = Mathf.Max(best, Mathf.Lerp(a.ha, a.hb, t));
            }
        }
        return best;
    }
    int NearestNode(Vector3 p)
    {
        int best = 0; float bd = 1e18f;
        for (int i = 0; i < nodes.Count; i++)
        {
            float d = (nodes[i] - p).sqrMagnitude;
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }
    // BFS: next node index on path from->to, or -1 if same/unreachable
    int PathNext(int from, int to)
    {
        if (graph == null || from == to) return -1;
        var prev = new Dictionary<int, int> { [from] = -1 };
        var queue = new Queue<int>(); queue.Enqueue(from);
        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            if (cur == to) break;
            foreach (int nb in graph[cur])
                if (!prev.ContainsKey(nb)) { prev[nb] = cur; queue.Enqueue(nb); }
        }
        if (!prev.ContainsKey(to)) return -1;
        int step = to;
        while (prev[step] != from && prev[step] != -1) step = prev[step];
        return step;
    }

    // ================= characters =================
    Transform BuildSoldier(Color body, Color accent, string name, Bot bot)
    {
        // Detailed stylized-realistic soldier, 1.84 m proportions:
        // face + beard, helmet w/ rails+NVG, plate carrier w/ pouches,
        // radio+antenna, backpack, belt+holster, segmented arms holding
        // rifle, legs w/ knee pads + boots. Animated leg/arm swing.
        var root = new GameObject(name).transform;
        var camo = TexMat("camo" + name, CamoTex(), body, 3, 3);
        var accMat = TexMat("dirtAcc" + name, DirtTex(), accent, 2, 2, 0.85f);
        var skin = Mat(new Color(0.9f, 0.68f, 0.52f), 0.62f);
        var dark = Mat(new Color(0.15f, 0.16f, 0.18f), 0.5f, 0.45f);
        var boot = Mat(new Color(0.2f, 0.16f, 0.12f), 0.88f);
        var gloveM = TexMat("dirtGloveBot", DirtTex(), new Color(0.4f, 0.46f, 0.36f), 2, 2, 0.92f);
        var hairM = Mat(new Color(0.24f, 0.17f, 0.11f), 0.9f);
        Transform Leg(float x, string n)
        {
            var leg = new GameObject(n).transform;
            leg.SetParent(root, false); leg.localPosition = new Vector3(x, 0.92f, 0);
            Prim("Thigh", PrimitiveType.Capsule, new Vector3(0, -0.24f, 0),
                new Vector3(0.21f, 0.26f, 0.23f), camo, leg);
            Prim("CargoPocket", PrimitiveType.Sphere, new Vector3(x > 0 ? 0.1f : -0.1f, -0.3f, 0.02f),
                new Vector3(0.1f, 0.16f, 0.16f), accMat, leg);
            Prim("KneePad", PrimitiveType.Sphere, new Vector3(0, -0.48f, 0.09f),
                new Vector3(0.19f, 0.2f, 0.13f), dark, leg);
            Prim("Shin", PrimitiveType.Capsule, new Vector3(0, -0.66f, -0.01f),
                new Vector3(0.17f, 0.22f, 0.19f), camo, leg);
            Box("Boot", new Vector3(0, -0.87f, 0.05f), new Vector3(0.19f, 0.13f, 0.34f), boot, leg);
            Prim("BootToe", PrimitiveType.Sphere, new Vector3(0, -0.89f, 0.21f),
                new Vector3(0.18f, 0.11f, 0.16f), boot, leg);
            Box("Sole", new Vector3(0, -0.925f, 0.06f), new Vector3(0.2f, 0.035f, 0.38f), dark, leg);
            return leg;
        }
        bot.legL = Leg(-0.13f, "LegL"); bot.legR = Leg(0.13f, "LegR");
        // hips + belt + holster + dump pouch
        Prim("Hips", PrimitiveType.Capsule, new Vector3(0, 0.98f, 0),
            new Vector3(0.44f, 0.16f, 0.32f), camo, root, new Vector3(0, 0, 90f));
        CylS2(root, new Vector3(0, 1.06f, 0), 0.46f, 0.09f, dark);
        Box("BeltBuckle", new Vector3(0, 1.06f, 0.2f), new Vector3(0.12f, 0.07f, 0.04f),
            Mat(new Color(0.6f, 0.62f, 0.65f), 0.35f, 0.8f), root);
        Box("Holster", new Vector3(0.26f, 0.88f, 0.02f), new Vector3(0.1f, 0.26f, 0.16f), dark, root);
        Prim("DumpPouch", PrimitiveType.Sphere, new Vector3(-0.27f, 0.92f, -0.05f),
            new Vector3(0.16f, 0.2f, 0.18f), accMat, root);
        // torso: tapered chest + plate carrier
        Prim("Torso", PrimitiveType.Capsule, new Vector3(0, 1.32f, 0),
            new Vector3(0.5f, 0.34f, 0.36f), camo, root);
        Prim("Chest", PrimitiveType.Sphere, new Vector3(0, 1.44f, 0.03f),
            new Vector3(0.52f, 0.44f, 0.38f), camo, root);
        Box("PlateFront", new Vector3(0, 1.38f, 0.19f), new Vector3(0.42f, 0.48f, 0.1f), accMat, root);
        Box("PlateBack", new Vector3(0, 1.38f, -0.19f), new Vector3(0.42f, 0.48f, 0.1f), accMat, root);
        for (int i = -1; i <= 1; i++)
        {
            Box("MagPouch", new Vector3(i * 0.14f, 1.22f, 0.27f), new Vector3(0.12f, 0.2f, 0.07f), dark, root);
            Box("MagTop", new Vector3(i * 0.14f, 1.34f, 0.27f), new Vector3(0.09f, 0.05f, 0.05f),
                Mat(new Color(0.45f, 0.47f, 0.5f), 0.4f, 0.7f), root);
        }
        Box("Radio", new Vector3(-0.2f, 1.52f, 0.24f), new Vector3(0.1f, 0.16f, 0.06f), dark, root);
        Prim("Antenna", PrimitiveType.Cylinder, new Vector3(-0.23f, 1.78f, 0.24f),
            new Vector3(0.012f, 0.18f, 0.012f), dark, root);
        Prim("MedPouch", PrimitiveType.Sphere, new Vector3(0.24f, 1.18f, 0.18f),
            new Vector3(0.14f, 0.16f, 0.12f),
            Mat(new Color(0.85f, 0.3f, 0.28f), 0.7f), root);
        // backpack with straps + bedroll
        Prim("Backpack", PrimitiveType.Capsule, new Vector3(0, 1.36f, -0.3f),
            new Vector3(0.42f, 0.32f, 0.24f), accMat, root);
        Prim("Bedroll", PrimitiveType.Capsule, new Vector3(0, 1.62f, -0.3f),
            new Vector3(0.4f, 0.1f, 0.18f), camo, root, new Vector3(0, 0, 90f));
        Box("StrapL", new Vector3(-0.16f, 1.5f, 0.2f), new Vector3(0.09f, 0.34f, 0.04f), dark, root);
        Box("StrapR", new Vector3(0.16f, 1.5f, 0.2f), new Vector3(0.09f, 0.34f, 0.04f), dark, root);
        // shoulders
        Prim("ShoulderL", PrimitiveType.Sphere, new Vector3(-0.33f, 1.56f, 0),
            new Vector3(0.24f, 0.22f, 0.28f), accMat, root);
        Prim("ShoulderR", PrimitiveType.Sphere, new Vector3(0.33f, 1.56f, 0),
            new Vector3(0.24f, 0.22f, 0.28f), accMat, root);
        // neck + head + face
        Prim("Neck", PrimitiveType.Cylinder, new Vector3(0, 1.66f, 0),
            new Vector3(0.15f, 0.07f, 0.15f), skin, root);
        Prim("Head", PrimitiveType.Sphere, new Vector3(0, 1.8f, 0),
            new Vector3(0.29f, 0.35f, 0.31f), skin, root);
        Prim("Jaw", PrimitiveType.Sphere, new Vector3(0, 1.7f, 0.04f),
            new Vector3(0.23f, 0.18f, 0.24f), skin, root);
        Prim("Beard", PrimitiveType.Sphere, new Vector3(0, 1.67f, 0.09f),
            new Vector3(0.22f, 0.15f, 0.18f), hairM, root);
        Prim("Nose", PrimitiveType.Sphere, new Vector3(0, 1.79f, 0.16f),
            new Vector3(0.055f, 0.075f, 0.06f), skin, root);
        foreach (float ex in new[] { -0.065f, 0.065f })
        {
            Prim("Eye", PrimitiveType.Sphere, new Vector3(ex, 1.84f, 0.145f),
                Vector3.one * 0.032f, Mat(new Color(0.08f, 0.06f, 0.05f), 0.3f), root);
            Box("Brow", new Vector3(ex, 1.885f, 0.15f), new Vector3(0.07f, 0.018f, 0.02f), hairM, root);
            Prim("Ear", PrimitiveType.Sphere, new Vector3(ex * 2.3f, 1.8f, 0),
                new Vector3(0.04f, 0.07f, 0.05f), skin, root);
            // headset cups
            Prim("Headset", PrimitiveType.Cylinder, new Vector3(ex * 2.45f, 1.82f, 0),
                new Vector3(0.11f, 0.035f, 0.11f), dark, root, new Vector3(0, 0, 90f));
        }
        Box("Mouth", new Vector3(0, 1.725f, 0.155f), new Vector3(0.07f, 0.016f, 0.02f),
            Mat(new Color(0.55f, 0.32f, 0.28f), 0.7f), root);
        // helmet: shell + brim + rails + NVG mount + light + goggles up
        Prim("Helmet", PrimitiveType.Sphere, new Vector3(0, 1.9f, -0.02f),
            new Vector3(0.4f, 0.32f, 0.42f), accMat, root);
        CylS2(root, new Vector3(0, 1.855f, 0), 0.45f, 0.05f, accMat);
        Box("NvgMount", new Vector3(0, 1.94f, 0.2f), new Vector3(0.09f, 0.07f, 0.06f), dark, root);
        foreach (float rx in new[] { -0.2f, 0.2f })
            Box("HelmetRail", new Vector3(rx, 1.9f, 0), new Vector3(0.04f, 0.06f, 0.3f), dark, root);
        Prim("HelmetLight", PrimitiveType.Sphere, new Vector3(0.17f, 1.93f, 0.14f),
            Vector3.one * 0.055f, Mat(new Color(1f, 0.9f, 0.6f), 0.3f, 0f, new Color(1f, 0.85f, 0.45f) * 1.6f), root);
        Box("GogglesUp", new Vector3(0, 1.93f, 0.17f), new Vector3(0.3f, 0.09f, 0.06f),
            Mat(new Color(0.08f, 0.2f, 0.32f), 0.12f, 0.6f, new Color(0.1f, 0.45f, 0.7f) * 0.9f), root);
        // arms bent holding rifle: upper + forearm + gloved hand w/ fingers
        Transform Arm(float x, float rz, string n, bool left)
        {
            var arm = new GameObject(n).transform;
            arm.SetParent(root, false); arm.localPosition = new Vector3(x, 1.54f, 0.04f);
            arm.localRotation = Quaternion.Euler(-52f, 0, rz);
            Prim("UpperArm", PrimitiveType.Capsule, new Vector3(0, -0.19f, 0),
                new Vector3(0.18f, 0.22f, 0.2f), camo, arm);
            Prim("ElbowPad", PrimitiveType.Sphere, new Vector3(0, -0.38f, -0.03f),
                Vector3.one * 0.16f, dark, arm);
            var fore = new GameObject("Fore").transform;
            fore.SetParent(arm, false); fore.localPosition = new Vector3(0, -0.4f, 0);
            fore.localRotation = Quaternion.Euler(left ? -38f : -18f, 0, left ? -14f : 8f);
            Prim("Forearm", PrimitiveType.Capsule, new Vector3(0, -0.17f, 0),
                new Vector3(0.15f, 0.19f, 0.17f), camo, fore);
            Prim("Hand", PrimitiveType.Sphere, new Vector3(0, -0.38f, 0.02f),
                new Vector3(0.13f, 0.15f, 0.16f), gloveM, fore);
            for (int f = 0; f < 4; f++)
                Prim("Finger", PrimitiveType.Capsule,
                    new Vector3(-0.045f + f * 0.03f, -0.45f, 0.07f),
                    new Vector3(0.026f, 0.035f, 0.026f), gloveM, fore,
                    new Vector3(55f, 0, 0));
            return arm;
        }
        bot.armL = Arm(-0.36f, 18f, "ArmL", true); bot.armR = Arm(0.36f, -12f, "ArmR", false);
        var gun = new GameObject("BotGun").transform;
        gun.SetParent(root, false); gun.localPosition = new Vector3(0.14f, 1.42f, 0.4f);
        Box("Receiver", Vector3.zero, new Vector3(0.08f, 0.13f, 0.58f), dark, gun);
        Prim("Handguard", PrimitiveType.Cylinder, new Vector3(0, 0.01f, 0.36f),
            new Vector3(0.1f, 0.16f, 0.1f), accMat, gun, new Vector3(90f, 0, 0));
        Prim("Barrel", PrimitiveType.Cylinder, new Vector3(0, 0.03f, 0.6f),
            new Vector3(0.045f, 0.15f, 0.045f), Mat(new Color(0.55f, 0.6f, 0.65f), 0.3f, 0.85f), gun,
            new Vector3(90f, 0, 0));
        Prim("MuzzleBrake", PrimitiveType.Cylinder, new Vector3(0, 0.03f, 0.74f),
            new Vector3(0.065f, 0.05f, 0.065f), dark, gun, new Vector3(90f, 0, 0));
        Box("Mag", new Vector3(0, -0.18f, 0.04f), new Vector3(0.065f, 0.27f, 0.12f), dark, gun)
            .transform.localRotation = Quaternion.Euler(-14f, 0, 0);
        Box("Grip", new Vector3(0, -0.13f, -0.16f), new Vector3(0.06f, 0.16f, 0.09f), dark, gun)
            .transform.localRotation = Quaternion.Euler(18f, 0, 0);
        Box("Stock", new Vector3(0, -0.01f, -0.4f), new Vector3(0.07f, 0.14f, 0.24f), accMat, gun);
        Box("Sight", new Vector3(0, 0.13f, 0.02f), new Vector3(0.06f, 0.09f, 0.18f), dark, gun);
        Prim("SightLens", PrimitiveType.Cylinder, new Vector3(0, 0.13f, 0.12f),
            new Vector3(0.05f, 0.01f, 0.05f),
            Mat(new Color(0.1f, 0.3f, 0.45f), 0.1f, 0.5f, new Color(0.1f, 0.4f, 0.6f)), gun,
            new Vector3(90f, 0, 0));
        Box("AccentStripe", new Vector3(0, 0.02f, 0.26f), new Vector3(0.09f, 0.04f, 0.26f),
            Mat(accent, 0.4f, 0f, accent * 0.9f), gun);
        bot.gun = gun;
        bot.muzzle = new GameObject("Muzzle").transform;
        bot.muzzle.SetParent(gun, false); bot.muzzle.localPosition = new Vector3(0, 0.03f, 0.8f);
        bot.marker = Box("Marker", new Vector3(0, 2.22f, 0), Vector3.one * 0.17f,
            Mat(accent, 0.4f, 0f, accent * 1.4f), root).transform;
        bot.marker.localRotation = Quaternion.Euler(0, 45f, 45f);
        var col = root.gameObject.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0, 0.95f, 0); col.height = 1.9f; col.radius = 0.38f;
        bot.col = col;
        return root;
    }
    static void CylS2(Transform parent, Vector3 pos, float diameter, float height, Material mat)
        => Prim("Cyl", PrimitiveType.Cylinder, pos, new Vector3(diameter, height / 2f, diameter), mat, parent);
    static readonly Color[] BotPalette = {
        new Color(0.94f, 0.39f, 0.29f), new Color(0.3f, 0.6f, 0.95f), new Color(0.55f, 0.85f, 0.35f),
        new Color(0.95f, 0.75f, 0.25f), new Color(0.75f, 0.45f, 0.95f), new Color(0.25f, 0.85f, 0.8f),
        new Color(0.95f, 0.55f, 0.75f), new Color(0.95f, 0.6f, 0.25f) };
    static readonly string[] BotNames = {
        "Єгор", "Богдан", "Марко", "Тимофій", "Данило", "Артем", "Максим", "Владислав",
        "Назар", "Остап", "Захар", "Роман", "Ілля", "Кирило", "Денис", "Андрій",
        "Сергій", "Павло", "Юрій" };
    void BuildBots(int count)
    {
        foreach (var b in bots) if (b.t) Object.DestroyImmediate(b.t.gameObject);
        bots.Clear();
        bool teamMode = mode == Mode.Teams || mode == Mode.Capture || mode == Mode.Bomb;
        int[] teamCount = { playerTeam == 0 ? 1 : 0, playerTeam == 1 ? 1 : 0 };
        for (int i = 0; i < count; i++)
        {
            var bot = new Bot { name = BotNames[i % BotNames.Length], seed = i * 1.37f + 0.5f };
            if (teamMode)
            {
                bot.team = teamCount[0] <= teamCount[1] ? 0 : 1;
                teamCount[bot.team]++;
            }
            Color body, accent;
            if (teamMode)
            {
                body = bot.team == 0 ? new Color(0.85f, 0.32f, 0.28f) : new Color(0.28f, 0.5f, 0.92f);
                accent = bot.team == 0 ? new Color(0.6f, 0.16f, 0.14f) : new Color(0.14f, 0.3f, 0.68f);
            }
            else { body = BotPalette[i % BotPalette.Length]; accent = body * 0.72f; }
            bot.t = BuildSoldier(body, accent, "Bot" + i, bot);
            bot.dest = waypoints.Count > 0 ? waypoints[i % waypoints.Count] : Vector3.zero;
            bots.Add(bot);
        }
    }

    // ================= player + viewmodels =================
    void BuildPlayer()
    {
        var go = new GameObject("Player");
        playerT = go.transform;
        playerCC = go.AddComponent<CharacterController>();
        playerCC.height = 1.8f; playerCC.radius = 0.38f; playerCC.center = new Vector3(0, 0.9f, 0);
        playerCC.stepOffset = 0.4f; playerCC.slopeLimit = 55f;
        playerCC.skinWidth = 0.03f; playerCC.minMoveDistance = 0f;
        var camGo = new GameObject("Camera");
        camGo.transform.SetParent(playerT, false);
        camGo.transform.localPosition = new Vector3(0, 1.62f, 0);
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 74f; cam.nearClipPlane = 0.04f; cam.farClipPlane = 420f;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.backgroundColor = new Color(0.35f, 0.65f, 0.95f);
        cam.allowHDR = true; cam.allowMSAA = true;
        cam.renderingPath = RenderingPath.DeferredShading;
        var post = camGo.AddComponent<PostFx>(); postFx = post;
        // soft grade: no crushed contrast, gentle bloom, light AO
        post.threshold = 0.85f; post.bloom = 0.65f;
        post.saturation = 0.94f; post.contrast = 0.96f;
        post.exposure = 1.0f; post.vignette = 0.35f; post.aoStrength = 0.55f;
        var vmLightGo = new GameObject("ViewmodelLight");
        vmLightGo.transform.SetParent(camGo.transform, false);
        vmLightGo.transform.localPosition = new Vector3(0.25f, 0.28f, -0.05f);
        var vmLight = vmLightGo.AddComponent<Light>();
        vmLight.type = LightType.Point; vmLight.range = 1.6f; vmLight.intensity = 0.55f;
        vmLight.color = new Color(1f, 0.94f, 0.85f); vmLight.shadows = LightShadows.None;
        camGo.AddComponent<AudioListener>();
        camT = camGo.transform;
        BuildViewmodels();
    }
    void BuildViewmodels()
    {
        gunRoot = new GameObject("GunRoot").transform;
        gunRoot.SetParent(camT, false);
        gunRoot.localPosition = HipPos; gunRoot.localScale = Vector3.one * 0.58f;
        var dark = TexMat("gunmetal", AsphaltTex(), new Color(0.42f, 0.45f, 0.5f), 2, 2, 0.42f);
        var dark2 = Mat(new Color(0.2f, 0.22f, 0.26f), 0.5f, 0.35f);
        var steel = TexMat("steel", AsphaltTex(), new Color(1.1f, 1.15f, 1.2f), 2, 2, 0.28f);
        var accent = Mat(new Color(0.32f, 0.36f, 0.24f), 0.6f, 0.15f); // muted olive
        var orange = Mat(new Color(0.95f, 0.52f, 0.2f), 0.55f);
        var woodVm = TexMat("gunmetalVm", WoodTex(), new Color(0.4f, 0.44f, 0.48f), 2, 2, 0.45f);
        var skin = Mat(new Color(0.95f, 0.76f, 0.6f), 0.65f);
        var sleeve = TexMat("camoVm", CamoTex(), new Color(0.46f, 0.54f, 0.38f), 4, 4);
        var lens = Mat(new Color(0.35f, 0.62f, 0.80f, 0.30f), 0.05f, 0.1f,
            new Color(0.10f, 0.32f, 0.48f) * 0.55f);
        MakeTransparent(lens, true); lens.renderQueue = 3150;
        var opticGlass = Mat(new Color(0.55f, 0.82f, 0.95f, 0.16f), 0.04f, 0.1f,
            new Color(0.18f, 0.45f, 0.62f) * 0.5f);
        MakeTransparent(opticGlass, true); opticGlass.renderQueue = 3160;
        var reticleMat = Mat(new Color(1f, 0.16f, 0.10f), 0.3f, 0f,
            new Color(1f, 0.10f, 0.05f) * 3.2f);

        Transform Root(int idx, string n)
        {
            if (gunModels[idx]) return gunModels[idx];
            var r = new GameObject(n).transform; r.SetParent(gunRoot, false);
            gunModels[idx] = r; return r;
        }
        var glove = Mat(new Color(0.23f, 0.27f, 0.2f), 0.85f);
        var gloveDark = Mat(new Color(0.16f, 0.18f, 0.15f), 0.9f);
        // Gloved hand wrapped AROUND the grip axis (x=0 plane): rounded palm
        // capsule + 4 finger capsules curling over the front + thumb. No
        // sideways offsets -> hands look straight, not crooked.
        void Hand(Transform parent, Vector3 pos, bool left)
        {
            // Realistic tactical glove: fabric-textured palm + back plate,
            // 4 fingers x 3 phalanges curling around the grip, knuckle
            // armor pads, thumb with 2 segments, wrist strap, tapered
            // camo sleeve with cuff. Grip axis = local Z through pos.
            float side = left ? 1f : -1f;
            var gloveFab = TexMat("dirtGlove", DirtTex(), new Color(0.34f, 0.40f, 0.30f), 4, 4, 0.95f);
            var armor = Mat(new Color(0.13f, 0.14f, 0.13f), 0.55f, 0.25f);
            var skinM = Mat(new Color(0.92f, 0.68f, 0.52f), 0.6f);
            // palm: rounded, tilted along grip
            Prim("Palm", PrimitiveType.Capsule, pos + new Vector3(side * 0.012f, -0.012f, -0.01f),
                new Vector3(0.088f, 0.052f, 0.105f), gloveFab, parent, new Vector3(68f, 0, side * 6f));
            // back-of-hand plate
            Prim("HandPlate", PrimitiveType.Sphere, pos + new Vector3(side * 0.038f, 0.018f, -0.012f),
                new Vector3(0.055f, 0.075f, 0.1f), gloveFab, parent, new Vector3(20f, 0, 0));
            // fingers: arc around grip, 3 segments each, lengths vary
            float[] fingerLen = { 0.92f, 1.0f, 0.95f, 0.78f };
            for (int f = 0; f < 4; f++)
            {
                float z = -0.052f + f * 0.034f;
                float L = fingerLen[f];
                // segment angles around grip (deg, 0 = side, curling to front)
                float[] angs = { 18f, 62f, 108f };
                float[] rads = { 0.052f, 0.05f, 0.044f };
                for (int seg = 0; seg < 3; seg++)
                {
                    float a = angs[seg] * Mathf.Deg2Rad;
                    var fp = pos + new Vector3(
                        side * Mathf.Cos(a) * rads[seg],
                        -0.01f - Mathf.Sin(a) * rads[seg] * 0.82f,
                        z + seg * 0.004f);
                    float thick = 0.027f - seg * 0.0035f;
                    Prim("Finger", PrimitiveType.Capsule, fp,
                        new Vector3(thick, 0.03f * L, thick),
                        seg == 2 ? gloveFab : gloveFab, parent,
                        new Vector3(0, 0, side * (angs[seg] + 90f)));
                    // joint sphere
                    Prim("Joint", PrimitiveType.Sphere, fp + new Vector3(0, 0.012f, 0),
                        Vector3.one * (thick * 1.02f), gloveFab, parent);
                }
                // knuckle armor pad
                Prim("KnucklePad", PrimitiveType.Sphere,
                    pos + new Vector3(side * 0.052f, 0.02f, z),
                    new Vector3(0.026f, 0.03f, 0.03f), armor, parent);
            }
            // thumb: 2 segments across the other side, skin tip
            Prim("ThumbBase", PrimitiveType.Capsule,
                pos + new Vector3(-side * 0.04f, 0.012f, 0.035f),
                new Vector3(0.03f, 0.04f, 0.03f), gloveFab, parent,
                new Vector3(-38f, 0, -side * 30f));
            Prim("ThumbTip", PrimitiveType.Capsule,
                pos + new Vector3(-side * 0.028f, 0.045f, 0.058f),
                new Vector3(0.026f, 0.032f, 0.026f), skinM, parent,
                new Vector3(-55f, 0, -side * 18f));
            // fingernails + glove seams (high detail)
            for (int f = 0; f < 4; f++)
            {
                float z = -0.052f + f * 0.034f;
                Prim("Nail", PrimitiveType.Sphere,
                    pos + new Vector3(side * 0.018f, -0.052f, z + 0.008f),
                    new Vector3(0.02f, 0.008f, 0.024f),
                    Mat(new Color(0.92f, 0.78f, 0.68f), 0.35f), parent);
                Prim("GloveSeam", PrimitiveType.Cylinder,
                    pos + new Vector3(side * 0.052f, -0.005f, z),
                    new Vector3(0.03f, 0.004f, 0.03f), armor, parent,
                    new Vector3(0, 0, 90f));
            }
            // wrist watch on left hand
            if (left)
            {
                Prim("Watch", PrimitiveType.Cylinder,
                    pos + new Vector3(-0.055f, -0.075f, -0.055f),
                    new Vector3(0.055f, 0.018f, 0.055f), armor, parent,
                    new Vector3(35f, 0, 25f));
                Prim("WatchFace", PrimitiveType.Cylinder,
                    pos + new Vector3(-0.062f, -0.068f, -0.055f),
                    new Vector3(0.042f, 0.02f, 0.042f),
                    Mat(new Color(0.15f, 0.45f, 0.65f), 0.15f, 0.4f,
                        new Color(0.2f, 0.6f, 0.9f) * 0.8f), parent,
                    new Vector3(35f, 0, 25f));
            }
            // wrist + strap
            var armDir = left ? new Vector3(-0.38f, -0.52f, -1f) : new Vector3(0.32f, -0.58f, -1f);
            var wristPos = pos + armDir.normalized * 0.085f + new Vector3(0, -0.015f, 0);
            Prim("Wrist", PrimitiveType.Capsule, wristPos,
                new Vector3(0.072f, 0.05f, 0.072f), gloveFab, parent)
                .transform.localRotation = Quaternion.FromToRotation(Vector3.up, armDir.normalized);
            Prim("Strap", PrimitiveType.Cylinder, pos + armDir.normalized * 0.105f,
                new Vector3(0.082f, 0.022f, 0.082f), armor, parent)
                .transform.localRotation = Quaternion.FromToRotation(Vector3.up, armDir.normalized);
            // tapered sleeve: two segments, camo fabric, cuff ring
            var sleeve1 = Prim("Sleeve", PrimitiveType.Capsule,
                pos + armDir.normalized * 0.19f + new Vector3(0, -0.02f, 0),
                new Vector3(0.070f, 0.11f, 0.070f), sleeve, parent);
            sleeve1.transform.localRotation = Quaternion.FromToRotation(Vector3.up, armDir.normalized);
            var sleeve2 = Prim("Sleeve2", PrimitiveType.Capsule,
                pos + armDir.normalized * 0.34f + new Vector3(0, -0.035f, 0),
                new Vector3(0.084f, 0.15f, 0.084f), sleeve, parent);
            sleeve2.transform.localRotation = Quaternion.FromToRotation(Vector3.up, armDir.normalized);
            // upper arm continuing past the frame edge to the body
            var upperDir = (armDir + new Vector3(side * -0.55f, -0.55f, -0.4f)).normalized;
            var upper = Prim("UpperArm", PrimitiveType.Capsule,
                pos + armDir.normalized * 0.44f + upperDir * 0.16f + new Vector3(0, -0.05f, 0),
                new Vector3(0.105f, 0.20f, 0.105f), sleeve, parent);
            upper.transform.localRotation = Quaternion.FromToRotation(Vector3.up, upperDir);
            Prim("ShoulderPad", PrimitiveType.Sphere,
                pos + armDir.normalized * 0.44f + upperDir * 0.34f + new Vector3(0, -0.02f, 0),
                new Vector3(0.13f, 0.11f, 0.13f), armor, parent);
            Prim("Cuff", PrimitiveType.Cylinder, pos + armDir.normalized * 0.135f,
                new Vector3(0.09f, 0.028f, 0.09f), gloveDark, parent)
                .transform.localRotation = Quaternion.FromToRotation(Vector3.up, armDir.normalized);
            for (int fi = 0; fi < 4; fi++)
            {
                var fold = Prim("SleeveFold", PrimitiveType.Cylinder,
                    pos + armDir.normalized * (0.17f + fi * 0.07f) + new Vector3(0, -0.02f - fi * 0.008f, 0),
                    new Vector3(0.074f + fi * 0.004f, 0.012f, 0.074f + fi * 0.004f),
                    gloveDark, parent);
                fold.transform.localRotation =
                    Quaternion.FromToRotation(Vector3.up, armDir.normalized);
            }
        }
        void Barrel(Transform p, Vector3 pos, float len, float dia, Material m = null)
            => Prim("Barrel", PrimitiveType.Cylinder, pos, new Vector3(dia, len / 2f, dia), m ?? steel, p,
                new Vector3(90f, 0, 0));
        void Rail(Transform p, Vector3 pos, float len)
        {
            Box("Rail", pos, new Vector3(0.045f, 0.025f, len), dark2, p);
            for (float z = -len / 2f + 0.03f; z < len / 2f; z += 0.055f)
                Box("RailSlot", pos + new Vector3(0, 0.018f, z), new Vector3(0.055f, 0.018f, 0.028f), dark, p);
        }
        void SightPost(Transform p, float y, float z, bool ring = false)
        {
            Box("SightPost", new Vector3(0, y, z), new Vector3(0.016f, 0.07f, 0.016f), dark, p);
            Box("SightTip", new Vector3(0, y + 0.045f, z), new Vector3(0.012f, 0.025f, 0.012f),
                Mat(new Color(1f, 0.35f, 0.2f), 0.4f, 0f, new Color(1f, 0.25f, 0.1f)), p);
            if (ring)
            {
                Box("RingL", new Vector3(-0.035f, y + 0.02f, z), new Vector3(0.014f, 0.09f, 0.014f), dark, p);
                Box("RingR", new Vector3(0.035f, y + 0.02f, z), new Vector3(0.014f, 0.09f, 0.014f), dark, p);
                Box("RingT", new Vector3(0, y + 0.065f, z), new Vector3(0.085f, 0.014f, 0.014f), dark, p);
            }
        }
        void MuzzleAt(int idx, Transform p, Vector3 pos)
        {
            muzzleT[idx] = new GameObject("Muzzle").transform;
            muzzleT[idx].SetParent(p, false); muzzleT[idx].localPosition = pos;
        }
        void MagAt(int idx, Transform p, Vector3 pos, Vector3 size, float tilt, Material m = null)
        {
            var mag = Box("Mag", pos, size, m ?? dark, p);
            mag.transform.localRotation = Quaternion.Euler(tilt, 0, 0);
            magT[idx] = mag.transform; magHome[idx] = pos;
            Box("MagRib", pos + new Vector3(0, -size.y * 0.18f, 0.012f),
                new Vector3(size.x + 0.012f, 0.03f, size.z * 0.8f), dark2, p)
                .transform.localRotation = Quaternion.Euler(tilt, 0, 0);
        }


        // See-through optic: ring housing (front+rear) + transparent lens
        // discs + glowing reticle. Replaces the solid Blender tube that
        // blocked the ADS view. centre/radius/len in weapon-root units.
        void AddOpticGlass(Transform parent, Vector3 centre, float radius, float len)
        {
            float R = Mathf.Max(0.02f, radius);
            foreach (float zoff in new[] { -len / 2f, len / 2f })
                for (int seg = 0; seg < 16; seg++)
                {
                    float a = seg / 16f * Mathf.PI * 2f;
                    var segGo = Box("OpticRing",
                        centre + new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R, zoff),
                        new Vector3(0.014f, 2f * Mathf.PI * R / 16f * 1.25f, len * 0.22f),
                        dark2, parent);
                    segGo.transform.localRotation = Quaternion.Euler(0, 0, a * Mathf.Rad2Deg - 90f);
                    segGo.GetComponent<MeshRenderer>().shadowCastingMode =
                        UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            foreach (float a in new[] { 0f, 90f, 180f, 270f })
            {
                float ar = a * Mathf.Deg2Rad;
                Box("OpticRail", centre + new Vector3(Mathf.Cos(ar) * R, Mathf.Sin(ar) * R, 0),
                    new Vector3(0.012f, 0.012f, len), dark2, parent);
            }
            foreach (float zoff in new[] { -len / 2f + 0.008f, len / 2f - 0.008f })
            {
                var disc = Prim("OpticGlass", PrimitiveType.Cylinder,
                    centre + new Vector3(0, 0, zoff),
                    new Vector3(R * 1.86f, 0.0035f, R * 1.86f), opticGlass, parent,
                    new Vector3(90f, 0, 0));
                disc.GetComponent<MeshRenderer>().shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // reticle: centre dot + cross, on the rear lens plane
            Prim("ReticleDot", PrimitiveType.Sphere,
                centre + new Vector3(0, 0, -len / 2f + 0.016f),
                Vector3.one * Mathf.Max(0.006f, R * 0.16f), reticleMat, parent);
            Box("ReticleH", centre + new Vector3(0, 0, -len / 2f + 0.016f),
                new Vector3(R * 1.55f, 0.0032f, 0.0032f), reticleMat, parent);
            Box("ReticleV", centre + new Vector3(0, 0, -len / 2f + 0.016f),
                new Vector3(0.0032f, R * 1.55f, 0.0032f), reticleMat, parent);
        }

        // ---- Blender weapons (all 7): barrel -Y in Blender -> +Z in Unity,
        // sight line / grip / muzzle coordinates known exactly per weapon.
        // Code-built models below remain as fallback if a prefab is missing.
        var prefabOk = new bool[7];
        var wpTable = new[] {
            // name, targetLen, sightZ, gripY, gripZ, foreY, foreZ, muzzleY, muzzleZ
            ("Pistol", 0.34f, 0.098f, 0.045f, -0.095f, 0.0f, -0.11f, -0.18f, 0.045f),
            ("Rifle", 0.92f, 0.165f, 0.095f, -0.105f, -0.235f, -0.02f, -0.53f, 0.01f),
            ("Shotgun", 0.98f, 0.095f, 0.20f, -0.10f, -0.30f, -0.02f, -0.66f, 0.055f),
            ("Smg", 0.78f, 0.125f, 0.13f, -0.10f, -0.16f, -0.085f, -0.46f, 0.02f),
            ("Sniper", 1.28f, 0.145f, 0.16f, -0.10f, -0.30f, -0.04f, -0.92f, 0.025f),
            ("Mg", 1.08f, 0.155f, 0.20f, -0.11f, -0.30f, -0.08f, -0.80f, 0.04f),
            ("Knife", 0.44f, 0.03f, 0.10f, 0.0f, 999f, 0f, -0.32f, 0.01f),
        };
        for (int wi = 0; wi < 7; wi++)
        {
            var wt = wpTable[wi];
            var prefab = Resources.Load<GameObject>("Prefabs/" + wt.Item1);
            if (prefab == null) { Debug.LogWarning("ARENA_WEAPON_PREFAB_MISSING " + wt.Item1); continue; }
            var rootW = Root(wi, wt.Item1 + "VM");
            var rg = Object.Instantiate(prefab, rootW);
            rg.transform.localPosition = new Vector3(0, 0, 0.03f);
            rg.transform.localRotation = Quaternion.identity;
            rg.transform.localScale = Vector3.one;
            var rends = rg.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) continue;
            var b = rends[0].bounds;
            for (int ri = 1; ri < rends.Length; ri++) b.Encapsulate(rends[ri].bounds);
            float localLen = Mathf.Max(b.size.x, b.size.y, b.size.z) / 0.58f;
            float k = wt.Item2 / Mathf.Max(0.01f, localLen);
            rg.transform.localScale = Vector3.one * k;
            foreach (var r in rends)
            { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
            sightY[wi] = wt.Item3 * k;
            Hand(rootW, new Vector3(0, wt.Item5 * k, -wt.Item4 * k + 0.03f), false);
            if (wt.Item6 < 900f)
                Hand(rootW, new Vector3(0, wt.Item7 * k, -wt.Item6 * k + 0.03f), true);
            MuzzleAt(wi, rootW, new Vector3(0, wt.Item9 * k, -wt.Item8 * k + 0.03f));
            foreach (var tr in rg.GetComponentsInChildren<Transform>())
                if (tr.name.StartsWith("Magazine"))
                { magT[wi] = tr; magHome[wi] = tr.localPosition; break; }
            // transparent optic glass (rifle/SMG/sniper/MG have Blender optics)
            Transform opticTube = null;
            foreach (var tr in rg.GetComponentsInChildren<Transform>())
            {
                if (tr.name.StartsWith("OpticTube")) opticTube = tr;
                if (tr.name.StartsWith("OpticTube") || tr.name.StartsWith("OpticBell") ||
                    tr.name.StartsWith("OpticLens") || tr.name == "RedDot")
                    tr.gameObject.SetActive(false);
            }
            if (opticTube != null)
            {
                var rendsT = opticTube.GetComponentsInChildren<Renderer>(true);
                if (rendsT.Length > 0)
                {
                    var tb = rendsT[0].bounds;
                    for (int ri = 1; ri < rendsT.Length; ri++) tb.Encapsulate(rendsT[ri].bounds);
                    Vector3 centre = rootW.InverseTransformPoint(tb.center);
                    centre.y = sightY[wi];
                    float inv = 1f / Mathf.Max(0.01f, gunRoot.localScale.x);
                    AddOpticGlass(rootW, centre,
                        Mathf.Max(tb.size.x, tb.size.y) * 0.5f * inv * 1.12f,
                        Mathf.Max(0.07f, tb.size.z * inv));
                    Debug.Log($"ARENA_OPTIC {wt.Item1} centre={centre} r={tb.size.x * 0.5f * inv:F3}");
                }
            }
            else if (wi == 0) // pistol: mini reflex sight with glass
            {
                Box("ReflexMount", new Vector3(0, sightY[wi] - 0.028f, -0.03f),
                    new Vector3(0.04f, 0.03f, 0.07f), dark2, rootW);
                AddOpticGlass(rootW, new Vector3(0, sightY[wi] + 0.012f, -0.03f), 0.030f, 0.055f);
            }
            prefabOk[wi] = true;
            Debug.Log($"ARENA_WEAPON_OK {wt.Item1} k={k:F2} sightY={sightY[wi]:F3} mag={(magT[wi] != null)}");
        }

        // ---- 0 pistol ----
        var p0 = Root(0, "PistolVM"); if (!prefabOk[0]) { sightY[0] = 0.105f;
        Box("Slide", new Vector3(0, 0.055f, 0.1f), new Vector3(0.055f, 0.075f, 0.36f), dark, p0);
        Box("SlideStripe", new Vector3(0, 0.075f, 0.1f), new Vector3(0.06f, 0.02f, 0.3f), accent, p0);
        for (int i = 0; i < 4; i++)
            Box("Serration", new Vector3(0, 0.055f, -0.055f + i * 0.03f), new Vector3(0.062f, 0.06f, 0.012f), dark2, p0);
        Box("Frame", new Vector3(0, -0.005f, 0.08f), new Vector3(0.05f, 0.05f, 0.3f), dark2, p0);
        Barrel(p0, new Vector3(0, 0.05f, 0.3f), 0.06f, 0.035f);
        Box("Grip", new Vector3(0, -0.11f, -0.03f), new Vector3(0.055f, 0.21f, 0.095f), dark2, p0)
            .transform.localRotation = Quaternion.Euler(15f, 0, 0);
        Box("TriggerGuard", new Vector3(0, -0.055f, 0.075f), new Vector3(0.02f, 0.07f, 0.11f), dark, p0);
        SightPost(p0, 0.1f, 0.26f);
        Box("RearSight", new Vector3(0, 0.105f, -0.06f), new Vector3(0.05f, 0.035f, 0.03f), dark, p0);
        MagAt(0, p0, new Vector3(0, -0.225f, -0.065f), new Vector3(0.05f, 0.07f, 0.085f), 15f, accent);
        Hand(p0, new Vector3(0, -0.11f, -0.035f), false);
        Hand(p0, new Vector3(-0.015f, -0.13f, 0.02f), true);
        MuzzleAt(0, p0, new Vector3(0, 0.055f, 0.36f));

        }

        // ---- 1 rifle ----
        var p1 = Root(1, "RifleVM"); if (!prefabOk[1]) { sightY[1] = 0.155f;
        Box("Receiver", new Vector3(0, 0.03f, 0.02f), new Vector3(0.075f, 0.12f, 0.52f), dark, p1);
        Box("EjectionPort", new Vector3(0.04f, 0.05f, 0.08f), new Vector3(0.012f, 0.045f, 0.13f), steel, p1);
        Rail(p1, new Vector3(0, 0.105f, 0.1f), 0.62f);
        Box("Handguard", new Vector3(0, 0.025f, 0.36f), new Vector3(0.085f, 0.1f, 0.34f), accent, p1);
        for (int i = 0; i < 5; i++)
            Box("Vent", new Vector3(0, 0.025f, 0.24f + i * 0.065f), new Vector3(0.092f, 0.04f, 0.03f), dark, p1);
        Barrel(p1, new Vector3(0, 0.045f, 0.62f), 0.3f, 0.042f);
        Box("MuzzleBrake", new Vector3(0, 0.045f, 0.78f), new Vector3(0.065f, 0.065f, 0.09f), dark2, p1);
        Box("GasBlock", new Vector3(0, 0.075f, 0.52f), new Vector3(0.05f, 0.09f, 0.06f), dark, p1);
        SightPost(p1, 0.13f, 0.52f, true);
        // red-dot sight
        Box("OpticMount", new Vector3(0, 0.13f, -0.02f), new Vector3(0.04f, 0.05f, 0.1f), dark, p1);
        Box("OpticTop", new Vector3(0, 0.212f, -0.02f), new Vector3(0.06f, 0.016f, 0.13f), dark2, p1);
        Box("OpticBottom", new Vector3(0, 0.14f, -0.02f), new Vector3(0.06f, 0.014f, 0.13f), dark2, p1);
        Box("OpticSideL", new Vector3(-0.028f, 0.176f, -0.02f), new Vector3(0.008f, 0.06f, 0.13f), dark2, p1);
        Box("OpticSideR", new Vector3(0.028f, 0.176f, -0.02f), new Vector3(0.008f, 0.06f, 0.13f), dark2, p1);
        Prim("OpticGlass", PrimitiveType.Cylinder, new Vector3(0, 0.176f, 0.02f),
            new Vector3(0.052f, 0.004f, 0.052f), opticGlass, p1, new Vector3(90f, 0, 0));
        Prim("OpticGlass", PrimitiveType.Cylinder, new Vector3(0, 0.176f, -0.06f),
            new Vector3(0.052f, 0.004f, 0.052f), opticGlass, p1, new Vector3(90f, 0, 0));
        Prim("ReticleDot", PrimitiveType.Sphere, new Vector3(0, 0.176f, -0.05f),
            Vector3.one * 0.008f, reticleMat, p1);
        Box("ReticleH", new Vector3(0, 0.176f, -0.05f),
            new Vector3(0.042f, 0.003f, 0.003f), reticleMat, p1);
        Box("ReticleV", new Vector3(0, 0.176f, -0.05f),
            new Vector3(0.003f, 0.042f, 0.003f), reticleMat, p1);
        sightY[1] = 0.176f;
        MagAt(1, p1, new Vector3(0, -0.17f, 0.1f), new Vector3(0.06f, 0.27f, 0.11f), -13f);
        Box("MagCurve", new Vector3(0, -0.3f, 0.14f), new Vector3(0.058f, 0.1f, 0.1f), dark, p1)
            .transform.localRotation = Quaternion.Euler(-26f, 0, 0);
        Box("Grip", new Vector3(0, -0.11f, -0.14f), new Vector3(0.055f, 0.17f, 0.08f), dark2, p1)
            .transform.localRotation = Quaternion.Euler(18f, 0, 0);
        Box("TriggerGuard", new Vector3(0, -0.06f, -0.03f), new Vector3(0.02f, 0.07f, 0.14f), dark, p1);
        Box("Stock", new Vector3(0, 0.015f, -0.38f), new Vector3(0.065f, 0.13f, 0.26f), dark2, p1);
        Box("StockPad", new Vector3(0, 0.01f, -0.52f), new Vector3(0.07f, 0.17f, 0.05f), dark, p1);
        Box("CheekRest", new Vector3(0, 0.095f, -0.36f), new Vector3(0.07f, 0.04f, 0.2f), accent, p1);
        Box("ChargingHandle", new Vector3(0, 0.085f, -0.27f), new Vector3(0.09f, 0.03f, 0.05f), steel, p1);
        Hand(p1, new Vector3(0, -0.12f, -0.15f), false);
        Hand(p1, new Vector3(0, -0.045f, 0.38f), true);
        MuzzleAt(1, p1, new Vector3(0, 0.045f, 0.85f));
        }

        // ---- 2 shotgun ----
        var p2 = Root(2, "ShotgunVM"); if (!prefabOk[2]) { sightY[2] = 0.115f;
        Box("Receiver", new Vector3(0, 0.03f, -0.02f), new Vector3(0.085f, 0.13f, 0.42f), dark, p2);
        Barrel(p2, new Vector3(0, 0.06f, 0.42f), 0.62f, 0.062f, dark2);
        Barrel(p2, new Vector3(0, -0.015f, 0.38f), 0.52f, 0.045f, steel);
        Box("Pump", new Vector3(0, -0.01f, 0.3f), new Vector3(0.095f, 0.1f, 0.24f), woodVm, p2);
        for (int i = 0; i < 4; i++)
            Box("PumpRib", new Vector3(0, -0.01f, 0.21f + i * 0.06f), new Vector3(0.102f, 0.07f, 0.025f), dark2, p2);
        SightPost(p2, 0.105f, 0.68f);
        Box("Stock", new Vector3(0, -0.01f, -0.38f), new Vector3(0.075f, 0.16f, 0.32f), woodVm, p2)
            .transform.localRotation = Quaternion.Euler(6f, 0, 0);
        Box("Grip", new Vector3(0, -0.12f, -0.16f), new Vector3(0.06f, 0.16f, 0.085f), woodVm, p2)
            .transform.localRotation = Quaternion.Euler(20f, 0, 0);
        for (int i = 0; i < 4; i++) // shells on side saddle
            Prim("Shell", PrimitiveType.Cylinder, new Vector3(0.055f, -0.02f, -0.14f + i * 0.07f),
                new Vector3(0.032f, 0.045f, 0.032f), Mat(new Color(0.9f, 0.25f, 0.2f), 0.5f), p2);
        MagAt(2, p2, new Vector3(0, -0.09f, 0.02f), new Vector3(0.05f, 0.06f, 0.12f), 0f, orange);
        Hand(p2, new Vector3(0, -0.13f, -0.17f), false);
        Hand(p2, new Vector3(0, -0.06f, 0.3f), true);
        MuzzleAt(2, p2, new Vector3(0, 0.06f, 0.76f));

        }

        // ---- 3 SMG ----
        var p3 = Root(3, "SmgVM"); if (!prefabOk[3]) { sightY[3] = 0.14f;
        Box("Receiver", new Vector3(0, 0.03f, 0.02f), new Vector3(0.07f, 0.13f, 0.44f), dark2, p3);
        Box("SidePanel", new Vector3(0.038f, 0.03f, 0.05f), new Vector3(0.012f, 0.09f, 0.3f), accent, p3);
        Rail(p3, new Vector3(0, 0.11f, 0.05f), 0.42f);
        Barrel(p3, new Vector3(0, 0.045f, 0.36f), 0.26f, 0.075f, dark); // suppressor
        Box("SuppressorRing", new Vector3(0, 0.045f, 0.48f), new Vector3(0.085f, 0.085f, 0.04f), accent, p3);
        SightPost(p3, 0.125f, 0.22f, true);
        Box("RearSight", new Vector3(0, 0.14f, -0.14f), new Vector3(0.055f, 0.05f, 0.04f), dark, p3);
        MagAt(3, p3, new Vector3(0, -0.2f, 0.02f), new Vector3(0.055f, 0.3f, 0.09f), 4f);
        Box("Foregrip", new Vector3(0, -0.09f, 0.2f), new Vector3(0.05f, 0.14f, 0.06f), dark, p3)
            .transform.localRotation = Quaternion.Euler(12f, 0, 0);
        Box("Grip", new Vector3(0, -0.11f, -0.13f), new Vector3(0.055f, 0.16f, 0.08f), dark, p3)
            .transform.localRotation = Quaternion.Euler(16f, 0, 0);
        Box("Stock", new Vector3(0, 0.04f, -0.32f), new Vector3(0.045f, 0.07f, 0.24f), dark, p3);
        Box("StockPad", new Vector3(0, 0.02f, -0.45f), new Vector3(0.055f, 0.15f, 0.045f), dark2, p3);
        Hand(p3, new Vector3(0, -0.12f, -0.14f), false);
        Hand(p3, new Vector3(0, -0.11f, 0.2f), true);
        MuzzleAt(3, p3, new Vector3(0, 0.045f, 0.52f));

        }

        // ---- 4 sniper ----
        var p4 = Root(4, "SniperVM"); if (!prefabOk[4]) { sightY[4] = 0.19f;
        Box("Receiver", new Vector3(0, 0.03f, -0.02f), new Vector3(0.075f, 0.12f, 0.5f), dark, p4);
        Barrel(p4, new Vector3(0, 0.045f, 0.62f), 0.85f, 0.05f, dark2);
        Box("MuzzleBrake", new Vector3(0, 0.045f, 1.06f), new Vector3(0.085f, 0.085f, 0.13f), dark, p4);
        Box("Handguard", new Vector3(0, 0.02f, 0.32f), new Vector3(0.08f, 0.09f, 0.36f), dark2, p4);
        Rail(p4, new Vector3(0, 0.1f, 0.05f), 0.55f);
        // scope
        Box("ScopeMountF", new Vector3(0, 0.135f, 0.12f), new Vector3(0.04f, 0.06f, 0.05f), dark, p4);
        Box("ScopeMountR", new Vector3(0, 0.135f, -0.14f), new Vector3(0.04f, 0.06f, 0.05f), dark, p4);
        Prim("ScopeTube", PrimitiveType.Cylinder, new Vector3(0, 0.19f, -0.01f),
            new Vector3(0.065f, 0.21f, 0.065f), dark, p4, new Vector3(90f, 0, 0));
        Prim("ScopeBell", PrimitiveType.Cylinder, new Vector3(0, 0.19f, 0.2f),
            new Vector3(0.095f, 0.06f, 0.095f), dark2, p4, new Vector3(90f, 0, 0));
        Prim("ScopeLens", PrimitiveType.Cylinder, new Vector3(0, 0.19f, 0.265f),
            new Vector3(0.08f, 0.008f, 0.08f), lens, p4, new Vector3(90f, 0, 0));
        Prim("ScopeTurret", PrimitiveType.Cylinder, new Vector3(0, 0.26f, -0.01f),
            new Vector3(0.055f, 0.035f, 0.055f), dark2, p4);
        MagAt(4, p4, new Vector3(0, -0.14f, 0.06f), new Vector3(0.06f, 0.2f, 0.11f), -8f);
        Box("Grip", new Vector3(0, -0.11f, -0.16f), new Vector3(0.055f, 0.17f, 0.08f), dark2, p4)
            .transform.localRotation = Quaternion.Euler(20f, 0, 0);
        Box("Stock", new Vector3(0, 0.0f, -0.42f), new Vector3(0.07f, 0.15f, 0.34f), dark2, p4);
        Box("CheekRest", new Vector3(0, 0.095f, -0.4f), new Vector3(0.075f, 0.045f, 0.24f), accent, p4);
        Box("BoltHandle", new Vector3(0.07f, 0.05f, -0.18f), new Vector3(0.09f, 0.025f, 0.025f), steel, p4);
        Prim("BoltKnob", PrimitiveType.Sphere, new Vector3(0.12f, 0.05f, -0.18f),
            Vector3.one * 0.045f, dark, p4);
        // bipod
        foreach (float sx in new[] { -1f, 1f })
            Box("BipodLeg", new Vector3(sx * 0.09f, -0.16f, 0.44f), new Vector3(0.025f, 0.34f, 0.025f), dark, p4)
                .transform.localRotation = Quaternion.Euler(-14f, 0, sx * 24f);
        Hand(p4, new Vector3(0, -0.12f, -0.17f), false);
        Hand(p4, new Vector3(0, -0.04f, 0.34f), true);
        MuzzleAt(4, p4, new Vector3(0, 0.045f, 1.15f));

        }

        // ---- 5 machine gun ----
        var p5 = Root(5, "MgVM"); if (!prefabOk[5]) { sightY[5] = 0.16f;
        Box("Receiver", new Vector3(0, 0.04f, 0.02f), new Vector3(0.095f, 0.16f, 0.58f), dark, p5);
        Rail(p5, new Vector3(0, 0.135f, 0.05f), 0.55f);
        Box("Handguard", new Vector3(0, 0.03f, 0.4f), new Vector3(0.1f, 0.12f, 0.34f), dark2, p5);
        Barrel(p5, new Vector3(0, 0.055f, 0.72f), 0.42f, 0.055f);
        Box("MuzzleBrake", new Vector3(0, 0.055f, 0.94f), new Vector3(0.08f, 0.08f, 0.1f), dark2, p5);
        SightPost(p5, 0.15f, 0.55f, true);
        Box("RearSight", new Vector3(0, 0.16f, -0.18f), new Vector3(0.06f, 0.06f, 0.05f), dark, p5);
        Box("CarryHandle", new Vector3(0, 0.19f, 0.18f), new Vector3(0.04f, 0.035f, 0.24f), dark2, p5);
        MagAt(5, p5, new Vector3(0, -0.2f, 0.12f), new Vector3(0.17f, 0.24f, 0.2f), 0f, dark2); // ammo box
        for (int i = 0; i < 5; i++) // belt links
            Box("Belt", new Vector3(0.07f, -0.06f - i * 0.035f, 0.12f), new Vector3(0.05f, 0.03f, 0.09f),
                Mat(new Color(0.9f, 0.72f, 0.3f), 0.35f, 0.8f), p5);
        Box("Grip", new Vector3(0, -0.12f, -0.18f), new Vector3(0.06f, 0.18f, 0.085f), dark2, p5)
            .transform.localRotation = Quaternion.Euler(18f, 0, 0);
        Box("Stock", new Vector3(0, 0.02f, -0.42f), new Vector3(0.075f, 0.15f, 0.28f), dark2, p5);
        Box("StockPad", new Vector3(0, 0.01f, -0.58f), new Vector3(0.08f, 0.19f, 0.05f), dark, p5);
        foreach (float sx in new[] { -1f, 1f })
            Box("BipodLeg", new Vector3(sx * 0.1f, -0.15f, 0.52f), new Vector3(0.028f, 0.32f, 0.028f), dark, p5)
                .transform.localRotation = Quaternion.Euler(-10f, 0, sx * 26f);
        Hand(p5, new Vector3(0, -0.13f, -0.19f), false);
        Hand(p5, new Vector3(0, -0.05f, 0.42f), true);
        MuzzleAt(5, p5, new Vector3(0, 0.055f, 1.02f));

        }

        // ---- 6 knife ----
        var p6 = Root(6, "KnifeVM"); if (!prefabOk[6]) { sightY[6] = 0.05f;
        Box("Blade", new Vector3(0, 0.03f, 0.24f), new Vector3(0.014f, 0.075f, 0.36f), steel, p6);
        Box("BladeEdge", new Vector3(0, -0.012f, 0.24f), new Vector3(0.016f, 0.018f, 0.36f),
            Mat(Color.white, 0.15f, 0.9f), p6);
        Box("Tip", new Vector3(0, 0.05f, 0.46f), new Vector3(0.014f, 0.045f, 0.09f), steel, p6)
            .transform.localRotation = Quaternion.Euler(-28f, 0, 0);
        Box("Fuller", new Vector3(0.009f, 0.045f, 0.24f), new Vector3(0.004f, 0.02f, 0.3f), dark2, p6);
        Box("Guard", new Vector3(0, 0.01f, 0.05f), new Vector3(0.09f, 0.025f, 0.035f),
            Mat(new Color(0.85f, 0.68f, 0.3f), 0.3f, 0.85f), p6);
        Box("Handle", new Vector3(0, 0f, -0.05f), new Vector3(0.045f, 0.06f, 0.18f), orange, p6);
        for (int i = 0; i < 3; i++)
            Box("HandleRing", new Vector3(0, 0f, -0.11f + i * 0.055f), new Vector3(0.052f, 0.068f, 0.018f), dark, p6);
        MagAt(6, p6, new Vector3(0, -0.06f, -0.16f), new Vector3(0.03f, 0.03f, 0.03f), 0f, dark);
        Hand(p6, new Vector3(0, -0.015f, -0.05f), false);
        p6.localRotation = Quaternion.Euler(0, -7f, 0); // slight cant at hip, blade axis stays true
        MuzzleAt(6, p6, new Vector3(0, 0.03f, 0.5f));

        }

        // muzzle flash (re-parented to current muzzle on shot)
        flashT = new GameObject("MuzzleFlash").transform;
        var flashMat = Mat(new Color(1f, 0.75f, 0.25f), 0.2f, 0f, new Color(1f, 0.6f, 0.15f) * 3.2f);
        var flashCore = Mat(Color.white, 0.2f, 0f, new Color(1f, 0.9f, 0.6f) * 3.5f);
        Box("FlashA", new Vector3(0, 0, 0.09f), new Vector3(0.02f, 0.3f, 0.24f), flashMat, flashT);
        Box("FlashB", new Vector3(0, 0, 0.09f), new Vector3(0.3f, 0.02f, 0.24f), flashMat, flashT);
        Box("FlashC", new Vector3(0, 0, 0.12f), new Vector3(0.13f, 0.13f, 0.3f), flashCore, flashT)
            .transform.localRotation = Quaternion.Euler(0, 0, 45f);
        flashLight = flashT.gameObject.AddComponent<Light>();
        flashLight.type = LightType.Point; flashLight.color = new Color(1f, 0.72f, 0.35f);
        flashLight.range = 9f; flashLight.intensity = 0f;
        flashT.gameObject.SetActive(false);
        UpdateGunVisibility();
    }
    static readonly Vector3 HipPos = new Vector3(0.20f, -0.20f, 0.62f);
    void UpdateGunVisibility()
    {
        for (int i = 0; i < 7; i++) if (gunModels[i]) gunModels[i].gameObject.SetActive(i == weapon);
    }
    void SetWeapon(int idx)
    {
        if (mode == Mode.GunRace && !inMenu) idx = GunRaceTiers[Mathf.Min(playerTier, GunRaceTiers.Length - 1)];
        if (mode == Mode.BattleRoyale && !inMenu && !ownedWeapons[Mathf.Clamp(idx, 0, 6)])
        { Killfeed("Цю зброю треба знайти на карті!"); return; }
        if (idx == weapon && !inMenu) { UpdateGunVisibility(); return; }
        weapon = Mathf.Clamp(idx, 0, 6);
        reloadEndsAt = -1; switchAt = Time.time;
        UpdateGunVisibility();
    }

    // ================= fx: tracers, particles, audio =================
    void BuildFx()
    {
        var tracerMat = Mat(new Color(1f, 0.85f, 0.35f), 0.2f, 0f, new Color(1f, 0.7f, 0.2f) * 2.4f);
        for (int i = 0; i < 20; i++)
        {
            var go = new GameObject("Tracer");
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2; lr.startWidth = 0.035f; lr.endWidth = 0.012f;
            lr.material = tracerMat; lr.enabled = false;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tracers.Add(new Tracer { lr = lr });
        }
        particleMats = new[] {
            Mat(new Color(1f, 0.65f, 0.2f), 0.4f, 0f, new Color(1f, 0.5f, 0.1f) * 1.8f),   // 0 sparks
            Mat(new Color(0.85f, 0.18f, 0.15f), 0.6f),                                     // 1 hit
            Mat(new Color(0.75f, 0.72f, 0.65f), 1f),                                       // 2 dust
            Mat(new Color(0.35f, 0.75f, 1f), 0.3f, 0f, new Color(0.2f, 0.6f, 1f) * 1.8f), // 3 shield
            Mat(new Color(0.4f, 0.95f, 0.45f), 0.4f, 0f, new Color(0.2f, 0.8f, 0.25f) * 1.2f), // 4 heal
            Mat(new Color(0.9f, 0.72f, 0.3f), 0.35f, 0.8f),                                // 5 brass
        };
        for (int i = 0; i < 180; i++)
        {
            var go = Box("Particle", Vector3.zero, Vector3.one * 0.06f, particleMats[0]);
            go.SetActive(false);
            particles.Add(new Particle { t = go.transform });
        }
        BuildAudio();
    }
    void ShowTracer(Vector3 a, Vector3 b)
    {
        var tr = tracers[tracerIdx]; tracerIdx = (tracerIdx + 1) % tracers.Count;
        tr.lr.SetPosition(0, a); tr.lr.SetPosition(1, b);
        tr.lr.enabled = true; tr.until = Time.time + 0.07f;
    }
    void SpawnBurst(Vector3 pos, int matIdx, int count, float speed, float size = 0.07f, float up = 1.6f)
    {
        for (int i = 0; i < count; i++)
        {
            var p = particles[particleIdx]; particleIdx = (particleIdx + 1) % particles.Count;
            p.t.gameObject.SetActive(true);
            p.t.position = pos;
            p.t.GetComponent<MeshRenderer>().material = particleMats[matIdx];
            p.vel = Random.insideUnitSphere * speed + Vector3.up * up;
            p.maxLife = p.life = Random.Range(0.3f, 0.75f);
            p.size = size * Random.Range(0.6f, 1.5f);
            p.t.localScale = Vector3.one * p.size;
            p.t.rotation = Random.rotation;
        }
    }
    void UpdateFx(float dt)
    {
        foreach (var tr in tracers) if (tr.lr.enabled && Time.time > tr.until) tr.lr.enabled = false;
        foreach (var p in particles)
        {
            if (p.life <= 0) continue;
            p.life -= dt;
            if (p.life <= 0) { p.t.gameObject.SetActive(false); continue; }
            p.vel += Vector3.down * 9f * dt;
            p.t.position += p.vel * dt;
            p.t.localScale = Vector3.one * p.size * Mathf.Clamp01(p.life / p.maxLife);
        }
        if (flashT && flashT.gameObject.activeSelf && Time.time > flashUntil)
        { flashT.gameObject.SetActive(false); flashLight.intensity = 0f; }
    }
    AudioClip MakeClip(string name, float seconds, System.Func<float, float> fn)
    {
        int n = Mathf.RoundToInt(44100 * seconds);
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(fn(i / 44100f), -1f, 1f);
        var clip = AudioClip.Create(name, n, 1, 44100, false);
        clip.SetData(data, 0); return clip;
    }
    void BuildAudio()
    {
        // Rich procedural audio (all clips generated in code -> nothing to
        // strip from the player build). Per-weapon shots, reload, footsteps,
        // hits, death, UI clicks, ambient birds/wind, zone warning.
        var rnd = new System.Random(42);
        double Noise() => rnd.NextDouble() * 2 - 1;
        clipShots[0] = MakeClip("shot-pistol", 0.18f, t =>
            (float)Noise() * Mathf.Exp(-t * 42f) * 0.8f +
            Mathf.Sin(t * 2f * Mathf.PI * 160f) * Mathf.Exp(-t * 34f) * 0.5f);
        clipShots[1] = MakeClip("shot-rifle", 0.16f, t =>
            (float)Noise() * Mathf.Exp(-t * 38f) * 0.75f +
            Mathf.Sin(t * 2f * Mathf.PI * 95f) * Mathf.Exp(-t * 30f) * 0.55f);
        clipShots[2] = MakeClip("shot-shotgun", 0.42f, t =>
            (float)Noise() * Mathf.Exp(-t * 13f) * 0.95f +
            Mathf.Sin(t * 2f * Mathf.PI * 58f) * Mathf.Exp(-t * 12f) * 0.85f);
        clipShots[3] = MakeClip("shot-smg", 0.11f, t =>
            (float)Noise() * Mathf.Exp(-t * 55f) * 0.65f +
            Mathf.Sin(t * 2f * Mathf.PI * 190f) * Mathf.Exp(-t * 45f) * 0.4f);
        clipShots[4] = MakeClip("shot-sniper", 0.55f, t =>
            (float)Noise() * Mathf.Exp(-t * 15f) * 0.9f +
            Mathf.Sin(t * 2f * Mathf.PI * 55f) * Mathf.Exp(-t * 10f) * 0.9f +
            Mathf.Sin(t * 2f * Mathf.PI * 880f) * Mathf.Exp(-t * 22f) * 0.12f);
        clipShots[5] = MakeClip("shot-mg", 0.14f, t =>
            (float)Noise() * Mathf.Exp(-t * 34f) * 0.8f +
            Mathf.Sin(t * 2f * Mathf.PI * 78f) * Mathf.Exp(-t * 26f) * 0.65f);
        clipShots[6] = MakeClip("knife-whoosh", 0.22f, t =>
            (float)Noise() * Mathf.Sin(Mathf.Clamp01(t / 0.22f) * Mathf.PI) * 0.35f *
            (0.4f + t * 3f));
        clipShot = clipShots[1]; clipSniper = clipShots[4];
        clipHit = MakeClip("hit", 0.09f, t => Mathf.Sin(t * 2f * Mathf.PI * 1250f) * Mathf.Exp(-t * 45f) * 0.4f);
        clipKill = MakeClip("kill", 0.28f, t =>
            Mathf.Sin(t * 2f * Mathf.PI * (t < 0.13f ? 880f : 1320f)) * Mathf.Exp(-t * 9f) * 0.42f);
        clipPickup = MakeClip("pickup", 0.22f, t =>
            Mathf.Sin(t * 2f * Mathf.PI * (620f + t * 1600f)) * Mathf.Exp(-t * 10f) * 0.4f);
        clipHurt = MakeClip("hurt", 0.18f, t =>
            Mathf.Sin(t * 2f * Mathf.PI * 140f) * Mathf.Exp(-t * 20f) * 0.65f);
        clipDeath = MakeClip("death", 0.6f, t =>
            Mathf.Sin(t * 2f * Mathf.PI * (320f - t * 380f)) * Mathf.Exp(-t * 5f) * 0.6f +
            (float)Noise() * Mathf.Exp(-t * 9f) * 0.25f);
        clipReload = MakeClip("reload", 0.34f, t =>
            ((t > 0.02f && t < 0.06f) || (t > 0.16f && t < 0.20f) || (t > 0.28f && t < 0.32f))
                ? (float)Noise() * 0.4f : 0f);
        clipClick = MakeClip("ui-click", 0.07f, t =>
            Mathf.Sin(t * 2f * Mathf.PI * 980f) * Mathf.Exp(-t * 70f) * 0.45f);
        clipStep = MakeClip("footstep", 0.13f, t =>
            (float)Noise() * Mathf.Exp(-t * 30f) * 0.32f +
            Mathf.Sin(t * 2f * Mathf.PI * 85f) * Mathf.Exp(-t * 26f) * 0.3f);
        clipJump = MakeClip("jump", 0.16f, t =>
            Mathf.Sin(t * 2f * Mathf.PI * (300f + t * 900f)) * Mathf.Exp(-t * 16f) * 0.22f);
        clipZone = MakeClip("zone-warning", 0.5f, t =>
            Mathf.Sin(t * 2f * Mathf.PI * (t < 0.22f ? 740f : 554f)) *
            Mathf.Sin(Mathf.Clamp01(t / 0.5f) * Mathf.PI) * 0.42f);
        // ambient loop: soft wind (slow filtered noise) + occasional birds
        float lp = 0f;
        var chirps = new System.Random(7);
        var chirpAt = new float[14]; var chirpF = new float[14];
        for (int i = 0; i < 14; i++) { chirpAt[i] = (float)chirps.NextDouble() * 11.4f; chirpF[i] = 2200f + (float)chirps.NextDouble() * 1600f; }
        clipAmbient = MakeClip("ambient", 12f, t =>
        {
            lp += ((float)Noise() - lp) * 0.012f;
            float wind = lp * (0.55f + 0.45f * Mathf.Sin(t * 2f * Mathf.PI * 0.07f)) * 0.9f;
            float bird = 0f;
            for (int i = 0; i < 14; i++)
            {
                float dt2 = t - chirpAt[i];
                if (dt2 > 0f && dt2 < 0.32f)
                    bird += Mathf.Sin(dt2 * 2f * Mathf.PI * (chirpF[i] + Mathf.Sin(dt2 * 40f) * 500f)) *
                            Mathf.Sin(dt2 / 0.32f * Mathf.PI) * 0.07f;
            }
            // loop crossfade
            float fade = Mathf.Clamp01(Mathf.Min(t, 12f - t) / 0.8f);
            return (wind + bird) * fade;
        });
        // Layered WAV sounds (Resources/Sounds, synthesized offline with
        // crack+body+tail+reverb, loudness-normalized) override code clips.
        AudioClip LoadSnd(string n) => Resources.Load<AudioClip>("Sounds/" + n);
        string[] shotNames = { "shot_pistol", "shot_rifle", "shot_shotgun", "shot_smg",
                               "shot_sniper", "shot_mg", "knife" };
        int wavCount = 0;
        for (int i = 0; i < 7; i++)
        { var c = LoadSnd(shotNames[i]); if (c != null) { clipShots[i] = c; wavCount++; } }
        void Override(ref AudioClip field, string n)
        { var c = LoadSnd(n); if (c != null) { field = c; wavCount++; } }
        Override(ref clipHit, "hit"); Override(ref clipKill, "headshot");
        Override(ref clipPickup, "pickup"); Override(ref clipHurt, "hurt");
        Override(ref clipDeath, "death"); Override(ref clipReload, "reload_end");
        Override(ref clipClick, "ui_click"); Override(ref clipZone, "zone_warn");
        Override(ref clipJump, "jump");
        clipStepGrass = LoadSnd("footstep_grass"); clipStepAsphalt = LoadSnd("footstep_asphalt");
        clipLand = LoadSnd("land");
        clipAmbientDay = LoadSnd("ambient_day"); clipAmbientNight = LoadSnd("ambient_night");
        if (clipAmbientDay != null) { clipAmbient = clipAmbientDay; wavCount++; }
        clipShot = clipShots[1]; clipSniper = clipShots[4];
        Debug.Log("ARENA_WAV_SOUNDS loaded=" + wavCount);
        audioPool = new AudioSource[16];
        for (int i = 0; i < audioPool.Length; i++)
        {
            audioPool[i] = camT.gameObject.AddComponent<AudioSource>();
            audioPool[i].playOnAwake = false; audioPool[i].spatialBlend = 0f;
            audioPool[i].priority = 64;
        }
        ambientSrc = camT.gameObject.AddComponent<AudioSource>();
        ambientSrc.clip = clipAmbient; ambientSrc.loop = true;
        ambientSrc.volume = 0.34f; ambientSrc.spatialBlend = 0f; ambientSrc.priority = 200;
        ambientSrc.Play();
        masterVol = PlayerPrefs.GetFloat("volume", 0.9f);
        AudioListener.volume = masterVol;
        int clipCount = 0;
        foreach (var c in clipShots) if (c != null && c.length > 0.05f) clipCount++;
        Debug.Log($"ARENA_AUDIO clips={clipCount + 9} sources={audioPool.Length + 1} " +
                  $"listener={(camT.GetComponent<AudioListener>() != null)} volume={masterVol:0.00} ambientPlaying={ambientSrc.isPlaying}");
    }
    void PlaySound(AudioClip clip, float volume = 0.7f, float pitchVar = 0.06f, float pan = 0f)
    {
        if (clip == null || audioPool == null) return;
        var src = audioPool[audioIdx]; audioIdx = (audioIdx + 1) % audioPool.Length;
        src.clip = clip; src.volume = Mathf.Clamp01(volume);
        src.panStereo = Mathf.Clamp(pan, -0.85f, 0.85f);
        src.pitch = 1f + Random.Range(-pitchVar, pitchVar);
        src.Play();
    }

    // ================= match flow =================
    public void DebugStart(int map, int modeIdx, int botCount, int team)
    {
        menuMap = map; menuMode = (Mode)modeIdx; menuBots = botCount; menuTeam = team;
        StartMatchFromMenu();
    }
    void StartMatchFromMenu()
    {
        mode = menuMode; playerTeam = menuTeam;
        if (mode == Mode.BattleRoyale) menuMap = 2; // BR only on the big map
        if (mode == Mode.Bomb) menuMap = 3; // bomb only on the enclosed city
        BuildMap(menuMap);
        BuildBots(Mathf.RoundToInt(menuBots));
        teamScore = new int[2]; captureScore = new float[2];
        playerFrags = 0; playerDeaths = 0; playerTier = 0;
        matchElapsed = 0f; matchOver = false; paused = false; goldenFrag = false;
        timer = mode == Mode.BattleRoyale ? 360f : mode == Mode.Bomb ? 100f : 300f;
        foreach (var cp in capPoints) { cp.owner = -1; cp.progress = 0; SetCapPointVisual(cp);
            if (cp.root) cp.root.gameObject.SetActive(mode == Mode.Capture); }
        foreach (var p in pickups) p.readyAt = 0;
        // zone timeline centers drift toward map middle
        zoneCenters[0] = Vector2.zero;
        float drift = mapId == 2 ? 34f : 9f;
        for (int i = 1; i < 6; i++)
            zoneCenters[i] = new Vector2(Random.Range(-drift, drift), Random.Range(-drift, drift)) * (1f - i * 0.13f);
        zoneCenter = zoneFrom = zoneTo = zoneCenters[0];
        zoneRadius = ZoneRadiiFor(mapId)[0];
        bool br = mode == Mode.BattleRoyale;
        if (zoneWall) zoneWall.gameObject.SetActive(br);
        if (zoneRing) zoneRing.gameObject.SetActive(br);
        // spread spawns for BR / race so nobody stacks
        var order = new List<int>();
        for (int i = 0; i < spawns.Count; i++) order.Add(i);
        for (int i = order.Count - 1; i > 0; i--)
        { int j = Random.Range(0, i + 1); (order[i], order[j]) = (order[j], order[i]); }
        RespawnPlayer(true, order[0]);
        for (int i = 0; i < bots.Count; i++)
        {
            bots[i].frags = 0; bots[i].deaths = 0; bots[i].tier = 0;
            RespawnBot(bots[i], true, order[(i + 1) % order.Count]);
        }
        for (int i = 0; i < 7; i++) ownedWeapons[i] = mode != Mode.BattleRoyale;
        if (mode == Mode.BattleRoyale) { ownedWeapons[0] = true; ownedWeapons[KnifeIdx] = true; }
        weapon = mode == Mode.GunRace ? GunRaceTiers[0] : mode == Mode.BattleRoyale ? 0 : 1;
        for (int i = 0; i < 7; i++) ammo[i] = Weapons[i].Mag;
        UpdateGunVisibility();
        if (mode == Mode.Bomb)
        {
            roundScore = new int[2]; bombRound = 1;
            StartBombRound(true);
        }
        inMenu = false;
        if (menuCanvasGo) menuCanvasGo.SetActive(false);
        RefreshInventoryHud();
        gunRoot.gameObject.SetActive(true);
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        Killfeed(ModeNames[(int)mode] + " • " + MapNames[mapId]);
    }
    void ReturnToMenu()
    {
        inMenu = true; matchOver = false; paused = false;
        if (zoneWall) zoneWall.gameObject.SetActive(false);
        if (zoneRing) zoneRing.gameObject.SetActive(false);
        gunRoot.gameObject.SetActive(false);
        BuildMenuUI();
        if (menuCanvasGo) menuCanvasGo.SetActive(true);
        RefreshInventoryHud();
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }
    Vector3 PickSpawn(bool forPlayer, int team, int fixedIdx = -1)
    {
        if (fixedIdx >= 0 && fixedIdx < spawns.Count) return spawns[fixedIdx];
        bool teamMode = mode == Mode.Teams || mode == Mode.Capture || mode == Mode.Bomb;
        Vector3 best = spawns[0]; float bestScore = -1e9f;
        for (int tries = 0; tries < 14; tries++)
        {
            var s = spawns[Random.Range(0, spawns.Count)];
            float score = Random.Range(0f, 8f);
            if (teamMode)
            {
                // red spawns west, blue east (sandy); neon: west/east towers
                float side = team == 0 ? -s.x : s.x;
                score += side * 1.6f;
            }
            float nearestEnemy = 1e9f;
            foreach (var b in bots)
            {
                if (!b.alive) continue;
                if (teamMode && b.team == team) continue;
                nearestEnemy = Mathf.Min(nearestEnemy, Vector3.Distance(s, b.t.position));
            }
            if (!forPlayer && playerRespawnAt < 0 && !(teamMode && playerTeam == team))
                nearestEnemy = Mathf.Min(nearestEnemy, Vector3.Distance(s, playerT.position));
            score += Mathf.Min(nearestEnemy, 34f);
            if (score > bestScore) { bestScore = score; best = s; }
        }
        return best;
    }
    void RespawnPlayer(bool first = false, int fixedIdx = -1)
    {
        playerHP = MaxHP; playerShield = MaxShield; playerRespawnAt = -1;
        playerInvulnUntil = Time.time + InvulnTime; playerLastHurtAt = -99;
        for (int i = 0; i < 7; i++) ammo[i] = Weapons[i].Mag;
        reloadEndsAt = -1;
        if (mode == Mode.GunRace) { weapon = GunRaceTiers[Mathf.Min(playerTier, GunRaceTiers.Length - 1)]; UpdateGunVisibility(); }
        var s = PickSpawn(true, playerTeam, fixedIdx);
        playerCC.enabled = false; playerT.position = s + Vector3.up * 0.15f; playerCC.enabled = true;
        yaw = Mathf.Atan2(-s.x, -s.z) * Mathf.Rad2Deg; pitch = 0; velY = 0;
    }
    void RespawnBot(Bot b, bool first = false, int fixedIdx = -1)
    {
        b.hp = MaxHP; b.shield = MaxShield; b.respawnAt = -1; b.alive = true;
        b.invulnUntil = Time.time + InvulnTime; b.lastHurtAt = -99; b.seeSince = -1; b.burst = 0;
        b.t.gameObject.SetActive(true);
        if (b.col) b.col.enabled = true;
        b.t.rotation = Quaternion.identity;
        var s = PickSpawn(false, b.team, fixedIdx);
        b.t.position = s;
        b.t.rotation = Quaternion.Euler(0, Mathf.Atan2(-s.x, -s.z) * Mathf.Rad2Deg, 0);
        b.dest = waypoints.Count > 0 ? waypoints[Random.Range(0, waypoints.Count)] : Vector3.zero;
    }
    void Killfeed(string s) { killfeed = s; killfeedUntil = Time.time + 3.2f; }
    int AliveCount()
    {
        int n = playerRespawnAt < 0 ? 1 : 0;
        foreach (var b in bots) if (b.alive) n++;
        return n;
    }
    int BestBotFrags() { int m = 0; foreach (var b in bots) m = Mathf.Max(m, b.frags); return m; }
    Bot BestBot() { Bot best = null; foreach (var b in bots) if (best == null || b.frags > best.frags) best = b; return best; }

    void OnKill(Bot attackerBot, bool attackerIsPlayer, string victimName, bool head)
    {
        if (attackerIsPlayer)
        {
            playerFrags++;
            hitmarkKill = true; hitmarkUntil = Time.time + 0.35f;
            PlaySound(clipKill, 0.55f);
            Killfeed(head ? "Хедшот! Ти вбив " + victimName : "Ти вбив " + victimName + "!");
            if (mode == Mode.Teams) teamScore[playerTeam]++;
            if (mode == Mode.GunRace) AdvanceTier(null);
        }
        else if (attackerBot != null)
        {
            attackerBot.frags++;
            Killfeed(attackerBot.name + " вбив " + victimName);
            if (mode == Mode.Teams && attackerBot.team >= 0) teamScore[attackerBot.team]++;
            if (mode == Mode.GunRace) AdvanceTier(attackerBot);
        }
        CheckEnd();
    }
    void AdvanceTier(Bot bot)
    {
        if (bot == null)
        {
            playerTier++;
            if (playerTier >= GunRaceTiers.Length) { EndMatch(true, "Ти пройшов усю гонку зброї!"); return; }
            weapon = GunRaceTiers[playerTier];
            ammo[weapon] = Weapons[weapon].Mag;
            UpdateGunVisibility(); switchAt = Time.time;
            Killfeed("Нова зброя: " + Weapons[weapon].Name + " (" + (playerTier + 1) + "/" + GunRaceTiers.Length + ")");
        }
        else
        {
            bot.tier++;
            if (bot.tier >= GunRaceTiers.Length)
                EndMatch(false, bot.name + " першим пройшов гонку зброї.");
        }
    }
    void DamageBot(Bot b, int dmg, bool head, Bot attacker, Vector3 hitPoint, bool environmental = false)
    {
        if (!b.alive || Time.time < b.invulnUntil || matchOver || inMenu) return;
        bool friendly = (mode == Mode.Teams || mode == Mode.Capture || mode == Mode.Bomb) &&
            ((attacker == null && b.team == playerTeam) || (attacker != null && attacker.team == b.team));
        if (friendly) { SpawnBurst(hitPoint, 2, 3, 1.2f, 0.05f); return; }
        b.lastHurtAt = Time.time;
        int absorbed = Mathf.Min(b.shield, dmg);
        b.shield -= absorbed; b.hp -= dmg - absorbed;
        SpawnBurst(hitPoint, absorbed > 0 ? 3 : 1, head ? 14 : 9, 2.6f, 0.075f);
        if (attacker == null) { hitmarkKill = false; hitmarkUntil = Time.time + 0.22f; PlaySound(clipHit, 0.4f); }
        if (b.hp <= 0)
        {
            b.hp = 0; b.alive = false; b.deaths++;
            PlaySound(clipDeath, Mathf.Clamp01(1.1f - Vector3.Distance(b.t.position, playerT.position) / 45f) * 0.6f);
            SpawnBurst(b.t.position + Vector3.up * 1.3f, 1, 26, 3.6f, 0.09f);
            SpawnBurst(b.t.position + Vector3.up * 1.3f, 0, 12, 3f, 0.07f);
            // corpse falls, collider off
            if (b.col) b.col.enabled = false;
            b.t.rotation = Quaternion.Euler(-88f, b.t.eulerAngles.y, 0);
            b.t.position = new Vector3(b.t.position.x, GroundHeightAt(b.t.position) + 0.35f, b.t.position.z);
            if (environmental)
            {
                b.respawnAt = (mode == Mode.BattleRoyale || mode == Mode.Bomb) ? -1 : Time.time + RespawnDelay;
                Killfeed(b.name + " загинув у зоні. Живих: " + AliveCount());
                CheckEnd();
            }
            else if (mode == Mode.BattleRoyale)
            {
                b.respawnAt = -1;
                OnKill(attacker, attacker == null, b.name, head);
                if (!matchOver) Killfeed(killfeed + " • Живих: " + AliveCount());
            }
            else
            {
                b.respawnAt = mode == Mode.Bomb ? -1 : Time.time + RespawnDelay;
                OnKill(attacker, attacker == null, b.name, head);
            }
        }
    }
    void DamagePlayer(int dmg, Bot attacker = null, bool bypassShield = false)
    {
        if (playerRespawnAt > 0 || Time.time < playerInvulnUntil || matchOver || inMenu) return;
        if (attacker != null) { playerLastAttacker = attacker; playerLastAttackerAt = Time.time; }
        playerLastHurtAt = Time.time;
        int absorbed = bypassShield ? 0 : Mathf.Min(playerShield, dmg);
        playerShield -= absorbed; playerHP -= dmg - absorbed;
        hurtFlashUntil = Time.time + 0.28f;
        PlaySound(clipHurt, 0.5f);
        if (playerHP <= 0)
        {
            playerHP = 0; playerDeaths++;
            PlaySound(clipDeath, 0.8f);
            SpawnBurst(playerT.position + Vector3.up * 1.3f, 1, 24, 3.4f, 0.09f);
            if (mode == Mode.BattleRoyale)
            {
                playerRespawnAt = float.MaxValue;
                if (attacker != null) OnKill(attacker, false, "тебе", false);
                if (!matchOver)
                    EndMatch(false, "Ти загинув. Живих лишилось: " + AliveCount() + ".");
            }
            else
            {
                playerRespawnAt = mode == Mode.Bomb ? float.MaxValue : Time.time + RespawnDelay;
                if (attacker != null) OnKill(attacker, false, "тебе", false);
                else { Killfeed("Ти загинув!"); CheckEnd(); }
            }
        }
    }
    void CheckEnd()
    {
        if (matchOver) return;
        switch (mode)
        {
            case Mode.Race:
                if (playerFrags >= 20) EndMatch(true, "20 фрагів — ти найшвидший!");
                else if (BestBotFrags() >= 20) EndMatch(false, BestBot().name + " набрав 20 фрагів.");
                else if (goldenFrag && playerFrags > BestBotFrags()) EndMatch(true, "Золотий фраг твій!");
                else if (goldenFrag && BestBotFrags() > playerFrags) EndMatch(false, "Золотий фраг — " + BestBot().name + ".");
                break;
            case Mode.Teams:
                if (teamScore[playerTeam] >= 20) EndMatch(true, "Твоя команда набрала 20!");
                else if (teamScore[1 - playerTeam] >= 20) EndMatch(false, "Команда суперника набрала 20.");
                break;
            case Mode.Capture:
                if (captureScore[playerTeam] >= 100f) EndMatch(true, "Твоя команда набрала 100 очок!");
                else if (captureScore[1 - playerTeam] >= 100f) EndMatch(false, "Суперник набрав 100 очок.");
                break;
            case Mode.Bomb:
                CheckBombElimination();
                break;
            case Mode.BattleRoyale:
                if (AliveCount() <= 1 && playerRespawnAt < 0)
                    EndMatch(true, "Останній живий! Перемога в Battle Royale!");
                else if (AliveCount() <= 1 && playerRespawnAt > 0)
                {
                    var winner = bots.Find(b => b.alive);
                    EndMatch(false, "Переміг " + (winner != null ? winner.name : "бот") + ".");
                }
                break;
        }
    }
    void EndByTimer()
    {
        switch (mode)
        {
            case Mode.Race:
                if (playerFrags > BestBotFrags()) EndMatch(true, "Час вийшов — ти попереду!");
                else if (BestBotFrags() > playerFrags) EndMatch(false, "Час вийшов. Переміг " + BestBot().name + ".");
                else { timer = 30f; goldenFrag = true; Killfeed("Нічия! Золотий фраг: наступний фраг перемагає!"); }
                break;
            case Mode.Teams:
                EndMatch(teamScore[playerTeam] > teamScore[1 - playerTeam],
                    teamScore[playerTeam] == teamScore[1 - playerTeam] ? "Нічия команд!" : "Час вийшов.");
                break;
            case Mode.GunRace:
            {
                int bestTier = 0; foreach (var b in bots) bestTier = Mathf.Max(bestTier, b.tier);
                EndMatch(playerTier > bestTier, playerTier == bestTier ? "Нічия у гонці зброї!" : "Час вийшов.");
                break;
            }
            case Mode.Capture:
                EndMatch(captureScore[playerTeam] > captureScore[1 - playerTeam],
                    captureScore[playerTeam] == captureScore[1 - playerTeam] ? "Нічия!" : "Час вийшов.");
                break;
            case Mode.BattleRoyale:
                EndMatch(playerRespawnAt < 0, "Час вийшов.");
                break;
            case Mode.Bomb:
                if (bombPlanted) ExplodeBomb();
                else EndBombRound(1, "Час раунду вийшов — захисники втримали місто!");
                break;
        }
    }
    void EndMatch(bool won, string reason)
    {
        if (matchOver) return;
        matchOver = true; endAt = Time.time;
        if (won)
        {
            int coins = PlayerPrefs.GetInt("coins", 0) + 15;
            PlayerPrefs.SetInt("coins", coins); PlayerPrefs.Save();
        }
        endText = (won ? "ПЕРЕМОГА!\n" : "ПОРАЗКА\n") + reason;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        PlaySound(won ? clipKill : clipHurt, 0.8f);
    }

    // ================= shooting =================
    void Shoot()
    {
        var w = Weapons[weapon];
        if (Time.time < nextShotAt || reloadEndsAt > 0 || matchOver || playerRespawnAt > 0 || paused) return;
        if (weapon != KnifeIdx && ammo[weapon] <= 0) { StartReload(); return; }
        nextShotAt = Time.time + w.Interval;
        if (weapon != KnifeIdx) ammo[weapon]--;
        gunKick = Mathf.Min(1.6f, gunKick + w.Kick);
        if (weapon == KnifeIdx) knifeSwing = 1f;
        // recoil pitch is applied AFTER the pellets fly (below), so the shot
        // goes exactly through the crosshair at the moment of the click
        PlaySound(clipShots[weapon], weapon == KnifeIdx ? 0.65f : 1f, 0.03f);
        // muzzle flash + shell
        if (weapon != KnifeIdx && muzzleT[weapon])
        {
            flashT.SetParent(muzzleT[weapon], false);
            flashT.localPosition = Vector3.zero;
            flashT.localRotation = Quaternion.Euler(0, 0, Random.Range(0f, 180f));
            float fs = weapon == 2 || weapon == 4 ? 1.7f : weapon == 3 ? 0.7f : 1.05f;
            flashT.localScale = Vector3.one * fs * Random.Range(0.85f, 1.2f);
            flashT.gameObject.SetActive(true);
            flashLight.intensity = 26f;
            flashUntil = Time.time + 0.055f;
            var shellPos = gunRoot.TransformPoint(new Vector3(0.09f, 0.05f, 0.05f));
            SpawnBurst(shellPos, 5, 1, 0.4f, 0.035f, 1.2f);
        }
        float spread = w.Spread * Mathf.Lerp(1f, 0.08f, adsAmt);
        if (!playerCC.isGrounded) spread *= 1.7f;
        for (int pellet = 0; pellet < w.Pellets; pellet++)
        {
            Vector3 dir = camT.forward;
            if (spread > 0.01f)
            {
                float a = Random.Range(0f, Mathf.PI * 2f);
                float r = Mathf.Sqrt(Random.value) * spread * Mathf.Deg2Rad;
                dir = camT.TransformDirection(new Vector3(Mathf.Cos(a) * Mathf.Sin(r),
                    Mathf.Sin(a) * Mathf.Sin(r), Mathf.Cos(r))).normalized;
            }
            Vector3 origin = camT.position;
            Vector3 end = origin + dir * w.Range;
            if (Physics.Raycast(origin, dir, out RaycastHit hit, w.Range))
            {
                end = hit.point;
                Bot hitBot = null;
                foreach (var b in bots)
                    if (b.alive && (hit.transform == b.t || hit.transform.IsChildOf(b.t))) { hitBot = b; break; }
                if (hitBot != null)
                {
                    bool head = hit.point.y - hitBot.t.position.y > 1.68f;
                    int dmg = head ? w.HeadDamage : w.Damage;
                    if (weapon == KnifeIdx)
                    {
                        Vector3 toPlayer = (playerT.position - hitBot.t.position).normalized;
                        if (Vector3.Dot(hitBot.t.forward, toPlayer) < -0.45f) dmg = 100; // backstab
                    }
                    DamageBot(hitBot, dmg, head, null, hit.point);
                }
                else SpawnBurst(hit.point, mapId == 1 ? 0 : 2, 6, 1.8f, 0.055f, 0.8f);
            }
            if (weapon != KnifeIdx && muzzleT[weapon])
                ShowTracer(muzzleT[weapon].position, end);
        }
        pitch = Mathf.Clamp(pitch - w.Kick * 0.55f * (1f - adsAmt * 0.5f), -80f, 80f);
        if (weapon != KnifeIdx && ammo[weapon] == 0) StartReload();
    }
    void StartReload()
    {
        if (weapon == KnifeIdx || reloadEndsAt > 0 || ammo[weapon] >= Weapons[weapon].Mag) return;
        reloadDur = Weapons[weapon].Reload;
        reloadEndsAt = Time.time + reloadDur;
        PlaySound(clipReload, 0.9f);
    }

    // ================= input =================
    Rect FireRect => new Rect(Screen.width - 200, Screen.height - 220, 160, 160);
    Rect JumpRect => new Rect(Screen.width - 160, Screen.height - 390, 115, 115);
    Rect WeaponRect => new Rect(Screen.width - 350, Screen.height - 350, 125, 125);
    Rect ReloadRect => new Rect(Screen.width - 350, Screen.height - 190, 115, 115);
    Rect AdsRect => new Rect(Screen.width - 520, Screen.height - 300, 115, 115);
    bool InRectGUI(Rect r, Vector2 screenPos)
        => r.Contains(new Vector2(screenPos.x, Screen.height - screenPos.y));
    void HandleTouch()
    {
        touchFire = false;
        foreach (var t in Input.touches)
        {
            if (t.phase == TouchPhase.Began)
            {
                if (matchOver && Time.time > endAt + 0.6f) { StartMatchFromMenu(); return; }
                if (InRectGUI(FireRect, t.position)) { }
                else if (InRectGUI(JumpRect, t.position)) { if (playerCC.isGrounded) velY = 7.4f; }
                else if (InRectGUI(ReloadRect, t.position)) StartReload();
                else if (InRectGUI(AdsRect, t.position)) touchAds = !touchAds;
                else if (InRectGUI(WeaponRect, t.position)) { weaponBtnDownAt = Time.time; weaponBtnStart = t.position; }
                else if (t.position.x < Screen.width * 0.45f && joyId == -1)
                { joyId = t.fingerId; joyOrigin = t.position; joyVec = Vector2.zero; }
                else if (lookId == -1) { lookId = t.fingerId; lookLast = t.position; }
            }
            else if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary)
            {
                if (t.fingerId == joyId)
                {
                    joyVec = (t.position - joyOrigin) / (Screen.height * 0.16f);
                    if (joyVec.magnitude > 1f) joyVec = joyVec.normalized;
                }
                else if (t.fingerId == lookId)
                {
                    var d = t.position - lookLast; lookLast = t.position;
                    float sens = 0.22f * Mathf.Lerp(1f, 0.45f, adsAmt);
                    yaw += d.x * sens; pitch = Mathf.Clamp(pitch - d.y * sens, -80f, 80f);
                }
            }
            else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
            {
                if (t.fingerId == joyId) { joyId = -1; joyVec = Vector2.zero; }
                if (t.fingerId == lookId) lookId = -1;
                if (weaponBtnDownAt > 0)
                {
                    var d = t.position - weaponBtnStart;
                    if (wheelOpen)
                    {
                        if (d.y > 40) SetWeapon((weapon + 6) % 7);
                        else if (d.x != 0 || d.y < -40) SetWeapon((weapon + 1) % 7);
                    }
                    else if (InRectGUI(WeaponRect, t.position)) SetWeapon((weapon + 1) % 7);
                    weaponBtnDownAt = -1; wheelOpen = false;
                }
            }
            if (InRectGUI(FireRect, t.position) && t.phase != TouchPhase.Ended) touchFire = true;
        }
        if (weaponBtnDownAt > 0 && Time.time - weaponBtnDownAt > 0.25f) wheelOpen = true;
    }

    // ================= main update =================
    void Update()
    {
        float dt = Time.deltaTime;
        if (Input.GetKeyDown(KeyCode.F11))
        {
            if (Screen.fullScreen) Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            else { var d = Screen.mainWindowDisplayInfo;
                Screen.SetResolution(d.width, d.height, FullScreenMode.FullScreenWindow); }
        }
        UpdateAmbient(dt);
        UpdateFx(dt);
        if (CaptureBindKey()) { RefreshInventoryHud(); return; }
        if (inMenu)
        {
            if (Input.GetKeyDown(KeyCode.Escape) && keybindPanelGo && keybindPanelGo.activeSelf)
                keybindPanelGo.SetActive(false);
            else if (Input.GetKeyDown(KeyCode.Escape) && settingsPanelGo && settingsPanelGo.activeSelf)
                settingsPanelGo.SetActive(false);
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            // slow cinematic orbit behind the menu
            menuOrbit += dt * 0.055f;
            float radius = mapId == 0 ? 46f : mapId == 1 ? 60f : mapId == 3 ? 58f : 105f;
            float height = mapId == 0 ? 21f : mapId == 1 ? 50f : mapId == 3 ? 34f : 62f;
            var center = mapId == 1 ? new Vector3(0, 24f, 0) : Vector3.zero;
            playerT.position = center + new Vector3(Mathf.Cos(menuOrbit) * radius, height - center.y,
                Mathf.Sin(menuOrbit) * radius);
            yaw = Mathf.Atan2(center.x - playerT.position.x, center.z - playerT.position.z) * Mathf.Rad2Deg;
            pitch = mapId == 1 ? 17f : 20f;
            playerT.rotation = Quaternion.Euler(0, yaw, 0);
            camT.localRotation = Quaternion.Euler(pitch, 0, 0);
            camT.GetComponent<Camera>().fieldOfView = 62f;
            return;
        }
        if (BindDown(B_MENU)) { ReturnToMenu(); return; }
        if (BindDown(B_PAUSE) && !matchOver)
        {
            paused = !paused;
            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = paused;
        }
        if (paused) return;
        if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (matchOver)
        {
            if ((Input.GetKeyDown(KeyCode.Return) ||
                 (Input.GetMouseButtonDown(0) && Time.time > endAt + 0.6f)))
            { StartMatchFromMenu(); return; }
            return;
        }
        matchElapsed += dt;
        if (mode == Mode.Bomb && roundEndAt > 0)
        {
            if (Time.time >= roundEndAt) { roundEndAt = -1; StartBombRound(false); }
        }
        else
        {
            timer -= dt;
            if (timer <= 0) { timer = 0; EndByTimer(); if (matchOver) return; }
        }
        if (mode == Mode.Bomb) UpdateBomb(dt);
        HandleTouch();

        // movement input
        Vector2 move = joyVec;
        if (BindHeld(B_FWD)) move.y += 1;
        if (BindHeld(B_BACK)) move.y -= 1;
        if (BindHeld(B_LEFT)) move.x -= 1;
        if (BindHeld(B_RIGHT)) move.x += 1;
        if (move.magnitude > 1f) move = move.normalized;
        bool sprint = BindHeld(B_SPRINT) && move.y > 0.3f && adsAmt < 0.3f;
        if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
        { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        adsHeld = (Cursor.lockState == CursorLockMode.Locked && Input.GetMouseButton(1)) || touchAds;
        adsAmt = Mathf.MoveTowards(adsAmt, adsHeld && playerRespawnAt < 0 ? 1f : 0f, dt * 7f);
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            float sens = 2.2f * sensMul * Mathf.Lerp(1f, Weapons[weapon].AdsFov / baseFov, adsAmt);
            yaw += Input.GetAxis("Mouse X") * sens;
            pitch = Mathf.Clamp(pitch + (invertY ? 1f : -1f) * Input.GetAxis("Mouse Y") * sens, -80f, 80f);
        }
        if (BindDown(B_JUMP) && playerCC.isGrounded && playerRespawnAt < 0) { velY = 7.4f; PlaySound(clipJump, 0.5f); }
        if (BindDown(B_RELOAD)) StartReload();
        for (int i = 0; i < 7; i++)
            if (Input.GetKeyDown(KeyCode.Alpha1 + i)) SetWeapon(i);
        if (BindDown(B_PREV)) CycleWeapon(-1);
        if (BindDown(B_NEXT)) CycleWeapon(1);
        float scroll = Input.mouseScrollDelta.y;
        if (scroll > 0.01f) CycleWeapon(1);
        else if (scroll < -0.01f) CycleWeapon(-1);
        bool wantFire = touchFire || (Cursor.lockState == CursorLockMode.Locked &&
            (Weapons[weapon].Auto ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0)));
        if (touchFire && !Weapons[weapon].Auto && Time.time < nextShotAt) wantFire = false;
        if (wantFire) Shoot();
        if (reloadEndsAt > 0 && Time.time >= reloadEndsAt)
        { ammo[weapon] = Weapons[weapon].Mag; reloadEndsAt = -1; }

        // player body
        if (playerRespawnAt > 0)
        {
            if (mode != Mode.BattleRoyale && mode != Mode.Bomb && Time.time >= playerRespawnAt) RespawnPlayer();
            camT.localPosition = Vector3.Lerp(camT.localPosition, new Vector3(0, 0.55f, 0), dt * 4f);
        }
        else
        {
            camT.localPosition = Vector3.Lerp(camT.localPosition, new Vector3(0, 1.62f, 0), dt * 8f);
            playerT.rotation = Quaternion.Euler(0, yaw, 0);
            camT.localRotation = Quaternion.Euler(pitch, 0, 0);
            float speed = (sprint ? 8.4f : 6.3f) * Mathf.Lerp(1f, 0.55f, adsAmt);
            Vector3 wish = (playerT.right * move.x + playerT.forward * move.y) * speed;
            velY += Physics.gravity.y * dt;
            if (playerCC.isGrounded && velY < 0) velY = -1.6f;
            wish.y = velY;
            int subSteps = Mathf.Clamp(Mathf.CeilToInt(wish.magnitude * dt / 0.12f), 1, 6);
            for (int si = 0; si < subSteps; si++) playerCC.Move(wish * dt / subSteps);
            if (mapId == 3) // enclosed bomb city: hard clamp, cannot escape
            {
                var pp = playerT.position;
                pp.x = Mathf.Clamp(pp.x, -41.9f, 41.9f);
                pp.z = Mathf.Clamp(pp.z, -31.9f, 31.9f);
                playerT.position = pp;
            }
            if (move.magnitude > 0.1f && playerCC.isGrounded)
            {
                gunBobPhase += dt * (sprint ? 12f : 9f);
                stepTimer -= dt * (sprint ? 1.45f : 1f);
                if (stepTimer <= 0f)
                {
                    stepTimer = 0.38f; stepAlt = !stepAlt;
                    bool onRoad = mapId == 1 || Mathf.Abs(playerT.position.x) < 4.2f ||
                                  Mathf.Abs(playerT.position.z) < 4.2f;
                    var stepClip = onRoad && clipStepAsphalt != null ? clipStepAsphalt
                        : clipStepGrass != null ? clipStepGrass : clipStep;
                    PlaySound(stepClip, sprint ? 0.75f : 0.55f, 0.12f, stepAlt ? -0.12f : 0.12f);
                }
            }
            if (mapId == 2 && playerT.position.y < TerrainHeight(playerT.position.x, playerT.position.z) - 3f)
            {
                playerCC.enabled = false;
                playerT.position = new Vector3(playerT.position.x,
                    TerrainHeight(playerT.position.x, playerT.position.z) + 1f, playerT.position.z);
                playerCC.enabled = true; velY = 0;
            }
            // fall death (neon rooftops: fall = death + frag to last attacker)
            if (playerT.position.y < fallDeathY)
            {
                var attacker = Time.time - playerLastAttackerAt < 6f ? playerLastAttacker : null;
                playerInvulnUntil = 0;
                DamagePlayer(1000, attacker, true);
                if (mode != Mode.BattleRoyale && playerRespawnAt > 0)
                    Killfeed(attacker != null ? "Ти впав! Фраг — " + attacker.name : "Ти впав з даху!");
            }
            // shield regen
            if (Time.time - playerLastHurtAt > 5f && playerShield < MaxShield)
                playerShield = Mathf.Min(MaxShield, playerShield + Mathf.RoundToInt(14f * dt) + (Random.value < 14f * dt % 1f ? 1 : 0));
        }
        // camera FOV + viewmodel pose
        var cam = camT.GetComponent<Camera>();
        float targetFov = Mathf.Lerp(sprint ? baseFov + 4f : baseFov, Weapons[weapon].AdsFov, adsAmt);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, dt * 11f);
        gunKick = Mathf.Lerp(gunKick, 0f, dt * 9f);
        knifeSwing = Mathf.Lerp(knifeSwing, 0f, dt * 7f);
        float raise = Mathf.Clamp01((Time.time - switchAt) / 0.28f);
        float reloadDip = 0f;
        if (reloadEndsAt > 0)
        {
            float rp = 1f - (reloadEndsAt - Time.time) / reloadDur;
            reloadDip = Mathf.Sin(Mathf.Clamp01(rp) * Mathf.PI);
            if (magT[weapon]) magT[weapon].localPosition = magHome[weapon] +
                Vector3.down * 0.16f * Mathf.Sin(Mathf.Clamp01(rp * 1.15f) * Mathf.PI);
        }
        else if (magT[weapon]) magT[weapon].localPosition = magHome[weapon];
        Vector3 adsPos = new Vector3(0f, -sightY[weapon] * 0.58f, 0.64f); // sight tip == screen centre
        Vector3 hipPos = HipPos + new Vector3(
            Mathf.Sin(gunBobPhase * 0.5f) * 0.008f,
            Mathf.Sin(gunBobPhase) * 0.013f + gunKick * 0.022f - (1f - raise) * 0.24f - reloadDip * 0.07f,
            -gunKick * 0.075f);
        gunRoot.localPosition = Vector3.Lerp(hipPos, adsPos + Vector3.back * gunKick * 0.05f, adsAmt);
        gunRoot.localRotation = Quaternion.Euler(
            gunKick * -6.5f + reloadDip * 26f - (1f - raise) * 42f,
            knifeSwing * -55f, knifeSwing * 18f + reloadDip * 12f);
        bool scoped = weapon == 4 && adsAmt > 0.82f;
        gunRoot.gameObject.SetActive(!scoped && playerRespawnAt < 0);
        // pull the viewmodel back near walls so it never clips through them
        if (Physics.Raycast(camT.position, camT.forward, out RaycastHit wallHit, 1.0f) &&
            wallHit.transform != playerT && !IsBotTransform(wallHit.transform))
            gunRoot.localPosition += Vector3.back * (1.0f - wallHit.distance) * 0.55f;

        RefreshInventoryHud();
        foreach (var b in bots) UpdateBot(b, dt);
        UpdateModeLogic(dt);
        UpdatePickups();
    }
    void UpdatePickups()
    {
        foreach (var p in pickups)
        {
            if (Time.time < p.readyAt) continue;
            if (playerRespawnAt < 0 && Vector3.Distance(p.t.position, playerT.position + Vector3.up) < 1.5f)
            {
                if (p.kind == 0 && playerHP < MaxHP)
                {
                    playerHP = Mathf.Min(MaxHP, playerHP + 45);
                    p.readyAt = Time.time + 16f; PlaySound(clipPickup, 0.6f);
                    SpawnBurst(playerT.position + Vector3.up * 1.2f, 4, 14, 1.6f, 0.06f);
                    Killfeed("+45 здоров'я");
                }
                else if (p.kind >= 10)
                {
                    int wi = p.kind - 10;
                    ownedWeapons[wi] = true;
                    ammo[wi] = Weapons[wi].Mag;
                    p.readyAt = Time.time + 45f; PlaySound(clipPickup, 0.75f);
                    SpawnBurst(playerT.position + Vector3.up * 1.2f, 4, 16, 1.8f, 0.06f);
                    Killfeed("Знайдено: " + Weapons[wi].Name + "!");
                    weapon = wi; switchAt = Time.time; UpdateGunVisibility();
                }
                else if (p.kind == 1 && playerShield < MaxShield)
                {
                    playerShield = MaxShield;
                    p.readyAt = Time.time + 16f; PlaySound(clipPickup, 0.6f);
                    SpawnBurst(playerT.position + Vector3.up * 1.2f, 3, 14, 1.6f, 0.06f);
                    Killfeed("Щит відновлено: 50");
                }
            }
        }
    }
    void UpdateModeLogic(float dt)
    {
        if (mode == Mode.Capture)
        {
            foreach (var cp in capPoints)
            {
                int[] present = { 0, 0 };
                if (playerRespawnAt < 0 && HorizDist(playerT.position, cp.pos) < 5.2f &&
                    Mathf.Abs(playerT.position.y - cp.pos.y) < 4.5f) present[playerTeam]++;
                foreach (var b in bots)
                    if (b.alive && HorizDist(b.t.position, cp.pos) < 5.2f &&
                        Mathf.Abs(b.t.position.y - cp.pos.y) < 4.5f) present[b.team]++;
                int before = cp.owner;
                if (present[0] > 0 && present[1] == 0)
                    cp.progress = Mathf.Clamp(cp.progress - dt * 13f * Mathf.Min(present[0], 3), -100f, 100f);
                else if (present[1] > 0 && present[0] == 0)
                    cp.progress = Mathf.Clamp(cp.progress + dt * 13f * Mathf.Min(present[1], 3), -100f, 100f);
                if (cp.progress <= -100f) cp.owner = 0;
                else if (cp.progress >= 100f) cp.owner = 1;
                else if ((cp.owner == 0 && cp.progress > -35f) || (cp.owner == 1 && cp.progress < 35f))
                    cp.owner = -1;
                if (cp.owner != before)
                {
                    SetCapPointVisual(cp);
                    if (cp.owner >= 0)
                        Killfeed("Точка " + cp.letter + " — " + (cp.owner == 0 ? "червоні" : "сині") + "!");
                }
                if (cp.owner >= 0) captureScore[cp.owner] += dt * 1.1f;
            }
            CheckEnd();
        }
        else if (mode == Mode.BattleRoyale)
        {
            // zone timeline: wait/shrink phases
            float t = matchElapsed;
            float[] starts = { 0f, 30f, 85f, 135f, 180f, 220f };
            float[] shrinks = { 30f, 25f, 22f, 20f, 18f, 999f };
            int phase = 0;
            for (int i = 0; i < 6; i++) if (t >= starts[i]) phase = i;
            float into = t - starts[phase];
            float k = phase >= 5 ? 1f : Mathf.Clamp01(into / shrinks[phase]);
            k = k * k * (3f - 2f * k);
            var radii = ZoneRadiiFor(mapId);
            if (phase == 0) { zoneRadius = radii[0]; zoneCenter = zoneCenters[0]; }
            else
            {
                zoneRadius = Mathf.Lerp(radii[phase - 1], radii[phase], k);
                zoneCenter = Vector2.Lerp(zoneCenters[phase - 1], zoneCenters[phase], k);
            }
            float groundY = mapId == 1 ? 26f : 0f;
            if (zoneWall)
            {
                float wallH = mapId == 2 ? 34f : 22f;
                zoneWall.position = new Vector3(zoneCenter.x, groundY + wallH * 0.72f, zoneCenter.y);
                zoneWall.localScale = new Vector3(zoneRadius * 2f, wallH, zoneRadius * 2f);
            }
            if (zoneRing)
            {
                for (int i = 0; i < 49; i++)
                {
                    float a = i / 48f * Mathf.PI * 2f;
                    var rp = new Vector3(zoneCenter.x + Mathf.Cos(a) * zoneRadius, 0,
                        zoneCenter.y + Mathf.Sin(a) * zoneRadius);
                    rp.y = Mathf.Max(GroundHeightAt(rp), mapId == 1 ? 12f : -2f) + 0.6f;
                    zoneRing.SetPosition(i, rp);
                }
            }
            zoneDmgTick += dt;
            if (zoneDmgTick >= 1f)
            {
                zoneDmgTick = 0f;
                int dmg = new[] { 2, 4, 7, 11, 16, 24 }[Mathf.Min(phase, 5)];
                if (playerRespawnAt < 0 &&
                    Vector2.Distance(new Vector2(playerT.position.x, playerT.position.z), zoneCenter) > zoneRadius)
                { DamagePlayer(dmg, null, true); PlaySound(clipZone, 0.8f);
                  Killfeed("Ти поза зоною! Біжи до кола!"); }
                foreach (var b in bots)
                    if (b.alive && Vector2.Distance(new Vector2(b.t.position.x, b.t.position.z), zoneCenter) > zoneRadius)
                        DamageBot(b, dmg, false, null, b.t.position + Vector3.up * 1.3f, true);
            }
            CheckEnd();
        }
    }
    static float HorizDist(Vector3 a, Vector3 b)
        => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    // ================= bot AI =================
    void UpdateBot(Bot bot, float dt)
    {
        if (!bot.alive)
        {
            if (mode != Mode.BattleRoyale && mode != Mode.Bomb && bot.respawnAt > 0 && Time.time >= bot.respawnAt)
                RespawnBot(bot);
            return;
        }
        if (Time.time - bot.lastHurtAt > 5f && bot.shield < MaxShield)
        {
            bot.shieldRegen += dt * 14f;
            int add = Mathf.FloorToInt(bot.shieldRegen);
            if (add > 0) { bot.shield = Mathf.Min(MaxShield, bot.shield + add); bot.shieldRegen -= add; }
        }
        bool teamMode = mode == Mode.Teams || mode == Mode.Capture || mode == Mode.Bomb;
        // pick target: nearest visible-ish enemy (not teammate)
        Transform targetT = null; Bot targetBot = null; float bestDist = 1e9f;
        if (playerRespawnAt < 0 && !(teamMode && playerTeam == bot.team))
        {
            float d = Vector3.Distance(bot.t.position, playerT.position);
            if (d < bestDist) { bestDist = d; targetT = playerT; }
        }
        foreach (var o in bots)
        {
            if (o == bot || !o.alive) continue;
            if (teamMode && o.team == bot.team) continue;
            float d = Vector3.Distance(bot.t.position, o.t.position);
            if (d < bestDist) { bestDist = d; targetT = o.t; targetBot = o; }
        }
        bool sees = false;
        if (targetT != null && bestDist < 46f)
        {
            Vector3 eye = bot.t.position + Vector3.up * 1.72f;
            Vector3 aimP = targetT.position + Vector3.up * 1.3f;
            if (Physics.Raycast(eye, (aimP - eye).normalized, out RaycastHit h, bestDist + 1.5f))
                sees = h.transform == targetT || h.transform.IsChildOf(targetT);
            else sees = bestDist < 20f;
        }
        if (sees && bot.seeSince < 0) bot.seeSince = Time.time;
        if (!sees) bot.seeSince = -1f;

        Vector3 dest;
        bool combatMove = false;
        if (sees && targetT != null)
        {
            dest = targetT.position; combatMove = true;
            // shooting with reaction delay + bursts
            if (Time.time - bot.seeSince > 0.35f && Time.time >= bot.nextShot && Time.time >= bot.invulnUntil)
            {
                if (bot.burst > 0)
                {
                    bot.burst--;
                    var bw = mode == Mode.GunRace ? Weapons[GunRaceTiers[Mathf.Min(bot.tier, 6)]] : Weapons[1];
                    bot.nextShot = Time.time + Mathf.Max(0.09f, bw.Interval * 1.25f);
                    float hitChance = Mathf.Clamp(0.44f - bestDist * 0.009f, 0.08f, 0.42f);
                    if (targetBot == null && adsAmt > 0.5f) hitChance *= 0.8f;
                    bool willHit = Random.value < hitChance;
                    Vector3 aim = targetT.position + Vector3.up * 1.3f +
                        Random.insideUnitSphere * (willHit ? 0.18f : 1.25f);
                    if (bot.muzzle) ShowTracer(bot.muzzle.position, aim);
                    SpawnBurst(bot.muzzle.position, 0, 2, 0.8f, 0.05f, 0.2f);
                    float vol = Mathf.Clamp01(1f - bestDist / 60f) * 0.55f;
                    if (vol > 0.03f)
                    {
                        int bwIdx = mode == Mode.GunRace ? GunRaceTiers[Mathf.Min(bot.tier, 6)] : 1;
                        Vector3 toBot = (bot.t.position - playerT.position).normalized;
                        float pan = Vector3.Dot(playerT.right, toBot);
                        PlaySound(clipShots[bwIdx], vol, 0.08f, pan);
                    }
                    if (willHit)
                    {
                        int dmg = mode == Mode.GunRace
                            ? Mathf.Clamp(Mathf.RoundToInt(bw.Damage * 0.55f), 4, 34)
                            : Random.Range(6, 11);
                        if (targetBot != null) DamageBot(targetBot, dmg, false, bot, aim);
                        else DamagePlayer(dmg, bot);
                    }
                }
                else { bot.burst = Random.Range(3, 8); bot.nextShot = Time.time + Random.Range(0.65f, 1.35f); }
            }
        }
        else
        {
            // objective / roaming destination, re-thought periodically
            if (Time.time >= bot.nextThink || HorizDist(bot.t.position, bot.dest) < 2.2f)
            {
                bot.nextThink = Time.time + Random.Range(2.5f, 4.5f);
                bot.dest = ChooseBotDest(bot, targetT);
            }
            dest = bot.dest;
        }
        // steering
        Vector3 toDest = dest - bot.t.position; toDest.y = 0;
        float distDest = toDest.magnitude;
        Vector3 moveDir = Vector3.zero;
        if (combatMove)
        {
            Vector3 flat = toDest.normalized;
            bot.t.rotation = Quaternion.Slerp(bot.t.rotation,
                Quaternion.LookRotation(flat), dt * 9f);
            float ideal = mode == Mode.GunRace && GunRaceTiers[Mathf.Min(bot.tier, 6)] == KnifeIdx ? 1.6f : 11f;
            if (distDest > ideal + 3f) moveDir = flat;
            else if (distDest < ideal - 4f) moveDir = -flat;
            else moveDir = bot.t.right * Mathf.Sin(Time.time * 0.85f + bot.seed * 7f);
            if (ideal < 3f && distDest < 2.1f && Time.time >= bot.nextShot)
            { bot.nextShot = Time.time + 0.55f; // knife bot
                if (targetBot != null) DamageBot(targetBot, 40, false, bot, targetT.position + Vector3.up * 1.3f);
                else DamagePlayer(40, bot); }
        }
        else if (distDest > 0.6f)
        {
            Vector3 steerTarget = dest;
            if (mapId == 1 && graph != null)
            {
                int fromNode = NearestNode(bot.t.position);
                int toNode = NearestNode(dest);
                int next = PathNext(fromNode, toNode);
                if (next >= 0 && HorizDist(bot.t.position, nodes[fromNode]) > 2.4f &&
                    GroundHeightAt(bot.t.position) > -100f &&
                    HorizDist(bot.t.position, nodes[next]) > HorizDist(nodes[fromNode], nodes[next]))
                    steerTarget = nodes[fromNode];
                else if (next >= 0) steerTarget = nodes[next];
            }
            Vector3 flat = steerTarget - bot.t.position; flat.y = 0;
            if (flat.magnitude > 0.4f)
            {
                moveDir = flat.normalized;
                bot.t.rotation = Quaternion.Slerp(bot.t.rotation,
                    Quaternion.LookRotation(moveDir), dt * 6f);
            }
        }
        // separation
        foreach (var o in bots)
        {
            if (o == bot || !o.alive) continue;
            Vector3 away = bot.t.position - o.t.position; away.y = 0;
            if (away.magnitude > 0.01f && away.magnitude < 1.7f)
                moveDir += away.normalized * 0.7f;
        }
        if (moveDir.sqrMagnitude > 0.001f)
        {
            moveDir = moveDir.normalized;
            // obstacle probe (ignore characters)
            Vector3 probe = bot.t.position + Vector3.up * 1f;
            if (Physics.Raycast(probe, moveDir, out RaycastHit ph, 1.7f) &&
                ph.transform != playerT && !IsBotTransform(ph.transform))
            {
                float side = Mathf.Sin(bot.seed * 13f) > 0 ? 55f : -55f;
                moveDir = Quaternion.Euler(0, side, 0) * moveDir;
            }
            float speed = combatMove ? 4.4f : 5f;
            Vector3 np = bot.t.position + moveDir * speed * dt;
            if (mapId == 0 || mapId == 3)
            {
                float bx = mapId == 3 ? 40.5f : 36.8f, bz = mapId == 3 ? 30.5f : 36.8f;
                np.x = Mathf.Clamp(np.x, -bx, bx);
                np.z = Mathf.Clamp(np.z, -bz, bz);
                np.y = 0f;
            }
            else if (mapId == 2)
            {
                np.x = Mathf.Clamp(np.x, -mapBound, mapBound);
                np.z = Mathf.Clamp(np.z, -mapBound, mapBound);
                np.y = TerrainHeight(np.x, np.z);
            }
            else
            {
                float gh = GroundHeightAt(np);
                if (gh < -100f)
                {
                    // fall guard: try angled moves, else head to nearest node
                    bool ok = false;
                    foreach (float ang in new[] { 40f, -40f, 80f, -80f, 130f, -130f })
                    {
                        Vector3 alt = bot.t.position + Quaternion.Euler(0, ang, 0) * moveDir * speed * dt;
                        float agh = GroundHeightAt(alt);
                        if (agh > -100f) { np = alt; gh = agh; ok = true; break; }
                    }
                    if (!ok)
                    {
                        var nodePos = nodes[NearestNode(bot.t.position)];
                        Vector3 back = nodePos - bot.t.position; back.y = 0;
                        np = bot.t.position + back.normalized * speed * dt;
                        gh = GroundHeightAt(np);
                        if (gh < -100f) { np = bot.t.position; gh = GroundHeightAt(np); }
                    }
                }
                np.y = Mathf.Lerp(bot.t.position.y, gh, dt * 14f);
            }
            np = ResolveObstacles(np, 0.44f); // bots cannot clip houses/trees/props
            Vector3 fromPlayer = np - playerT.position; fromPlayer.y = 0;
            if (fromPlayer.magnitude > 0.01f && fromPlayer.magnitude < 0.95f &&
                Mathf.Abs(np.y - playerT.position.y) < 2f)
                np += fromPlayer.normalized * (0.95f - fromPlayer.magnitude);
            bot.walkPhase += dt * 10f;
            bot.t.position = np + Vector3.up * Mathf.Abs(Mathf.Sin(bot.walkPhase)) * 0.045f;
            float swing = Mathf.Sin(bot.walkPhase) * 34f;
            if (bot.legL) bot.legL.localRotation = Quaternion.Euler(swing, 0, 0);
            if (bot.legR) bot.legR.localRotation = Quaternion.Euler(-swing, 0, 0);
            float armBob = Mathf.Sin(bot.walkPhase) * 5f;
            if (bot.armL) bot.armL.localRotation = Quaternion.Euler(-52f + armBob, 0, 18f);
            if (bot.armR) bot.armR.localRotation = Quaternion.Euler(-52f - armBob, 0, -12f);
            if (bot.gun) bot.gun.localPosition = new Vector3(0.14f,
                1.42f + Mathf.Abs(Mathf.Sin(bot.walkPhase)) * 0.03f, 0.4f);
        }
        else
        {
            if (bot.legL) bot.legL.localRotation = Quaternion.identity;
            if (bot.legR) bot.legR.localRotation = Quaternion.identity;
        }
        if (bot.marker) bot.marker.Rotate(0, 140f * dt, 0, Space.World);
        // bot pickup use
        foreach (var p in pickups)
        {
            if (Time.time < p.readyAt) continue;
            if (Vector3.Distance(p.t.position, bot.t.position + Vector3.up) < 1.4f)
            {
                if (p.kind == 0 && bot.hp < 65) { bot.hp = Mathf.Min(MaxHP, bot.hp + 45); p.readyAt = Time.time + 16f; }
                else if (p.kind == 1 && bot.shield < 20) { bot.shield = MaxShield; p.readyAt = Time.time + 16f; }
            }
        }
    }
    bool IsBotTransform(Transform t)
    {
        foreach (var b in bots) if (t == b.t || t.IsChildOf(b.t)) return true;
        return false;
    }
    Vector3 ChooseBotDest(Bot bot, Transform targetT)
    {
        if (mode == Mode.Bomb)
        {
            if (bombPlanted)
                return bot.team == 1 ? bombPos + new Vector3(1.5f, 0, 0)
                                     : bombPos + new Vector3(-6f, 0, (bot.seed > 5f ? 5f : -5f));
            if (bot.team == 0) // attackers push a site (split A/B)
                return BombSites[(int)(bot.seed * 10f) % 2] + new Vector3(-3f, 0, 0);
            // defenders guard sites / mid
            int slot = (int)(bot.seed * 10f) % 3;
            return slot == 2 ? new Vector3(12f, 0, 0)
                             : BombSites[slot] + new Vector3(4f, 0, slot == 0 ? 4f : -4f);
        }
        if (mode == Mode.BattleRoyale)
        {
            Vector2 bp = new Vector2(bot.t.position.x, bot.t.position.z);
            if (Vector2.Distance(bp, zoneCenter) > zoneRadius * 0.82f)
            {
                var c = zoneCenter + Random.insideUnitCircle * zoneRadius * 0.45f;
                return new Vector3(c.x, GroundHeightAt(new Vector3(c.x, 0, c.y)), c.y);
            }
        }
        if (mode == Mode.Capture && capPoints.Count == 3)
        {
            // go to nearest point not owned by my team; sometimes defend
            CapPoint best = null; float bd = 1e9f;
            foreach (var cp in capPoints)
            {
                float d = HorizDist(bot.t.position, cp.pos) + Random.Range(0f, 14f);
                if (cp.owner == bot.team) d += 26f;
                if (d < bd) { bd = d; best = cp; }
            }
            return best.pos + new Vector3(Random.Range(-2.5f, 2.5f), 0, Random.Range(-2.5f, 2.5f));
        }
        if (bot.hp < 45)
        {
            Pickup best = null; float bd = 1e9f;
            foreach (var p in pickups)
                if (p.kind == 0 && Time.time >= p.readyAt)
                { float d = Vector3.Distance(bot.t.position, p.t.position); if (d < bd) { bd = d; best = p; } }
            if (best != null && bd < 42f) return best.t.position;
        }
        if (targetT != null && Random.value < 0.55f) return targetT.position;
        return waypoints[Random.Range(0, waypoints.Count)];
    }

    // ================= HUD =================
    void EnsureStyles()
    {
        if (bigStyle != null) return;
        bigStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        midStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        smallStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
        btnStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        tinyStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
    }
    void DrawBox(Rect r, Color c)
    {
        var old = GUI.color; GUI.color = c;
        GUI.DrawTexture(r, whiteTex); GUI.color = old;
    }
    void DrawCircleBtn(Rect r, string label, Color c, float s)
    {
        DrawBox(r, new Color(c.r, c.g, c.b, 0.5f));
        btnStyle.fontSize = Mathf.RoundToInt(25 * s);
        btnStyle.normal.textColor = Color.white;
        GUI.Label(r, label, btnStyle);
    }
    string ScoreLine()
    {
        if (mode == Mode.Bomb)
            return $"<color=#ff8a70>Атака {roundScore[0]}</color>  •  Раунд {bombRound}  •  <color=#7db4ff>{roundScore[1]} Захист</color>" +
                   (bombPlanted ? "  •  <color=#ffd23e>💣 " + Mathf.CeilToInt(timer) + "с</color>" : "");
        switch (mode)
        {
            case Mode.Race: return $"ВИ {playerFrags} / 20  •  лідер {BestBotFrags()}";
            case Mode.Teams:
                return $"<color=#ff6b5e>ЧЕРВОНІ {teamScore[0]}</color>  :  <color=#6ba8ff>{teamScore[1]} СИНІ</color>  •  до 20";
            case Mode.GunRace:
                return $"Зброя {playerTier + 1}/{GunRaceTiers.Length}: {Weapons[weapon].Name}";
            case Mode.Capture:
                return $"<color=#ff6b5e>ЧЕРВОНІ {(int)captureScore[0]}</color>  :  <color=#6ba8ff>{(int)captureScore[1]} СИНІ</color>  •  до 100";
            case Mode.BattleRoyale:
                return $"Живих: {AliveCount()}  •  вбивств: {playerFrags}";
            default: return "";
        }
    }
    void OnGUI()
    {
        EnsureStyles();
        float s = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        if (inMenu) return;
        bigStyle.fontSize = Mathf.RoundToInt(30 * s);
        midStyle.fontSize = Mathf.RoundToInt(21 * s);
        smallStyle.fontSize = Mathf.RoundToInt(19 * s);
        tinyStyle.fontSize = Mathf.RoundToInt(15 * s);
        float cx = Screen.width / 2f, cy = Screen.height / 2f;

        if (Time.time < hurtFlashUntil) DrawBox(new Rect(0, 0, Screen.width, Screen.height), new Color(1, 0, 0, 0.24f));
        if (playerHP <= 30 && playerRespawnAt < 0)
            DrawBox(new Rect(0, 0, Screen.width, Screen.height),
                new Color(0.7f, 0, 0, 0.1f + 0.07f * Mathf.Sin(Time.time * 5f)));

        // top score bar + timer + compass
        var bar = new Rect(cx - 330 * s, 10 * s, 660 * s, 82 * s);
        DrawBox(bar, new Color(0.04f, 0.08f, 0.13f, 0.78f));
        bigStyle.normal.textColor = Color.white;
        bigStyle.richText = true;
        GUI.Label(new Rect(bar.x, bar.y + 2 * s, bar.width, 46 * s), ScoreLine(), bigStyle);
        int t = Mathf.Max(0, Mathf.CeilToInt(timer));
        midStyle.normal.textColor = new Color(0.82f, 0.94f, 1f);
        GUI.Label(new Rect(bar.x, bar.y + 46 * s, bar.width, 34 * s),
            $"{t / 60}:{t % 60:00} • {ModeNames[(int)mode]} • {MapNames[mapId]}", midStyle);
        DrawCompass(s);

        DrawMinimap(s);

        // capture point chips under minimap
        if (mode == Mode.Capture)
        {
            float chipY = 232 * s;
            for (int i = 0; i < capPoints.Count; i++)
            {
                var cp = capPoints[i];
                Color c = cp.owner == 0 ? new Color(0.9f, 0.28f, 0.24f, 0.9f)
                    : cp.owner == 1 ? new Color(0.28f, 0.52f, 0.95f, 0.9f) : new Color(0.35f, 0.38f, 0.42f, 0.9f);
                var r = new Rect((18 + i * 64) * s, chipY, 56 * s, 44 * s);
                DrawBox(r, c);
                midStyle.normal.textColor = Color.white;
                GUI.Label(r, cp.letter, midStyle);
                float frac = Mathf.Abs(cp.progress) / 100f;
                DrawBox(new Rect(r.x, r.y + r.height, r.width * frac, 6 * s),
                    cp.progress < 0 ? new Color(1f, 0.4f, 0.35f) : new Color(0.4f, 0.65f, 1f));
            }
        }
        if (mode == Mode.BattleRoyale && playerRespawnAt < 0 &&
            Vector2.Distance(new Vector2(playerT.position.x, playerT.position.z), zoneCenter) > zoneRadius)
        {
            bigStyle.normal.textColor = new Color(1f, 0.45f, 0.3f);
            GUI.Label(new Rect(0, 108 * s, Screen.width, 50 * s), "ПОЗА ЗОНОЮ! Біжи до синього кола!", bigStyle);
        }

        // HP + shield bottom-left
        float hx = 24 * s, hy = Screen.height - 196 * s;
        smallStyle.normal.textColor = Color.white;
        GUI.Label(new Rect(hx, hy - 38 * s, 360 * s, 34 * s),
            playerRespawnAt > 0 ? "Ти загинув…" : $"Здоров'я {Mathf.Max(0, playerHP)}   Щит {playerShield}", smallStyle);
        DrawBox(new Rect(hx, hy, 320 * s, 24 * s), new Color(0, 0, 0, 0.6f));
        DrawBox(new Rect(hx + 2 * s, hy + 2 * s, 316 * s * Mathf.Clamp01(playerHP / 100f), 20 * s),
            playerHP > 30 ? new Color(0.35f, 0.9f, 0.45f, 0.95f) : new Color(0.95f, 0.35f, 0.25f, 0.95f));
        DrawBox(new Rect(hx, hy + 30 * s, 320 * s, 18 * s), new Color(0, 0, 0, 0.6f));
        DrawBox(new Rect(hx + 2 * s, hy + 32 * s, 316 * s * Mathf.Clamp01(playerShield / (float)MaxShield), 14 * s),
            new Color(0.35f, 0.72f, 1f, 0.95f));
        if (Time.time < playerInvulnUntil && playerRespawnAt < 0)
            GUI.Label(new Rect(hx, hy - 74 * s, 380 * s, 32 * s), "Недоторканність", smallStyle);

        // ammo / weapon bottom-right
        var ammoRect = new Rect(Screen.width - 372 * s, Screen.height - 196 * s, 348 * s, 104 * s);
        DrawBox(ammoRect, new Color(0.04f, 0.08f, 0.13f, 0.75f));
        midStyle.normal.textColor = Color.white;
        string ammoText = weapon == KnifeIdx ? "—" : $"{ammo[weapon]} / ∞";
        if (reloadEndsAt > 0) ammoText = "Перезарядка…";
        bigStyle.normal.textColor = Color.white;
        GUI.Label(new Rect(ammoRect.x, ammoRect.y + 4 * s, ammoRect.width, 52 * s), ammoText, bigStyle);
        GUI.Label(new Rect(ammoRect.x, ammoRect.y + 56 * s, ammoRect.width, 42 * s),
            Weapons[weapon].Name + (adsAmt > 0.5f ? " • приціл" : ""), midStyle);

        // crosshair / scope / hitmarker
        bool scoped = weapon == 4 && adsAmt > 0.82f;
        if (scoped) DrawScope(s);
        else if (playerRespawnAt < 0)
        {
            float gap = Mathf.Lerp(13f, 4f, adsAmt) * s, len = 11 * s, th = 3 * s;
            var outline = new Color(0, 0, 0, 0.75f);
            DrawBox(new Rect(cx - gap - len - 1.5f * s, cy - th / 2 - 1.5f * s, len + 3 * s, th + 3 * s), outline);
            DrawBox(new Rect(cx + gap - 1.5f * s, cy - th / 2 - 1.5f * s, len + 3 * s, th + 3 * s), outline);
            DrawBox(new Rect(cx - th / 2 - 1.5f * s, cy - gap - len - 1.5f * s, th + 3 * s, len + 3 * s), outline);
            DrawBox(new Rect(cx - th / 2 - 1.5f * s, cy + gap - 1.5f * s, th + 3 * s, len + 3 * s), outline);
            var cc = CrosshairColors[Mathf.Clamp(crosshairColorIdx, 0, 4)]; cc.a = 0.95f;
            DrawBox(new Rect(cx - gap - len, cy - th / 2, len, th), cc);
            DrawBox(new Rect(cx + gap, cy - th / 2, len, th), cc);
            DrawBox(new Rect(cx - th / 2, cy - gap - len, th, len), cc);
            DrawBox(new Rect(cx - th / 2, cy + gap, th, len), cc);
            DrawBox(new Rect(cx - 1.5f * s, cy - 1.5f * s, 3 * s, 3 * s), new Color(1f, 0.4f, 0.3f, 0.95f));
        }
        if (Time.time < hitmarkUntil)
        {
            var hc = hitmarkKill ? new Color(1f, 0.3f, 0.2f, 0.95f) : new Color(1f, 0.9f, 0.4f, 0.9f);
            float o = 12 * s, l = 12 * s, th = 3.5f * s;
            DrawBox(new Rect(cx - o - l, cy - o - th, l, th), hc);
            DrawBox(new Rect(cx + o, cy - o - th, l, th), hc);
            DrawBox(new Rect(cx - o - l, cy + o, l, th), hc);
            DrawBox(new Rect(cx + o, cy + o, l, th), hc);
        }
        if (mode == Mode.Bomb)
        {
            if (!string.IsNullOrEmpty(roundBanner) && roundEndAt > 0)
            {
                bigStyle.normal.textColor = new Color(1f, 0.88f, 0.4f);
                GUI.Label(new Rect(0, cy - 150 * s, Screen.width, 80 * s), roundBanner, bigStyle);
            }
            string prompt = BombPrompt();
            if (!string.IsNullOrEmpty(prompt))
            {
                midStyle.normal.textColor = Color.white;
                var pr = new Rect(cx - 330 * s, cy + 90 * s, 660 * s, 46 * s);
                DrawBox(pr, new Color(0.04f, 0.08f, 0.13f, 0.8f));
                GUI.Label(pr, prompt, midStyle);
                float frac = Mathf.Max(plantProgress / 3f, defuseProgress / 5f);
                if (frac > 0.01f)
                {
                    DrawBox(new Rect(cx - 220 * s, cy + 142 * s, 440 * s, 16 * s), new Color(0,0,0,0.65f));
                    DrawBox(new Rect(cx - 218 * s, cy + 144 * s, 436 * s * Mathf.Clamp01(frac), 12 * s),
                        new Color(1f, 0.78f, 0.25f, 0.95f));
                }
            }
            if (playerRespawnAt > 0 && !matchOver)
            {
                midStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(0, cy - 90 * s, Screen.width, 46 * s),
                    "Ти загинув у цьому раунді — дивись за командою", midStyle);
            }
        }
        // killfeed
        if (Time.time < killfeedUntil)
        {
            midStyle.normal.textColor = new Color(1f, 0.9f, 0.45f);
            GUI.Label(new Rect(0, 132 * s, Screen.width, 44 * s), killfeed, midStyle);
        }
        // touch controls only on mobile
        if (Application.isMobilePlatform)
        {
            DrawCircleBtn(FireRect, "Вогонь", new Color(0.95f, 0.35f, 0.2f), s);
            DrawCircleBtn(JumpRect, "Стрибок", new Color(0.2f, 0.6f, 0.9f), s);
            DrawCircleBtn(WeaponRect, "Зброя", new Color(0.55f, 0.4f, 0.95f), s);
            DrawCircleBtn(ReloadRect, "Заряд", new Color(0.45f, 0.45f, 0.5f), s);
            DrawCircleBtn(AdsRect, touchAds ? "Приціл ✓" : "Приціл", new Color(0.2f, 0.75f, 0.6f), s);
            if (joyId != -1)
            {
                var o = new Vector2(joyOrigin.x, Screen.height - joyOrigin.y);
                DrawBox(new Rect(o.x - 80 * s, o.y - 80 * s, 160 * s, 160 * s), new Color(1, 1, 1, 0.16f));
                var knob = o + new Vector2(joyVec.x, -joyVec.y) * 55 * s;
                DrawBox(new Rect(knob.x - 38 * s, knob.y - 38 * s, 76 * s, 76 * s), new Color(1, 1, 1, 0.42f));
            }
            else
            {
                var o = new Vector2(150 * s, Screen.height - 210 * s);
                DrawBox(new Rect(o.x - 80 * s, o.y - 80 * s, 160 * s, 160 * s), new Color(1, 1, 1, 0.1f));
                DrawBox(new Rect(o.x - 38 * s, o.y - 38 * s, 76 * s, 76 * s), new Color(1, 1, 1, 0.28f));
            }
            if (wheelOpen)
            {
                DrawBox(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.4f));
                bigStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(0, cy - 60 * s, Screen.width, 60 * s),
                    "Свайп вгору/вниз — інша зброя, відпусти щоб обрати", bigStyle);
            }
        }
        if (playerRespawnAt > 0 && !matchOver && mode != Mode.BattleRoyale && mode != Mode.Bomb)
        {
            bigStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(0, cy - 60 * s, Screen.width, 70 * s),
                $"Відродження за {Mathf.CeilToInt(playerRespawnAt - Time.time)}…", bigStyle);
        }
        if (BindHeld(B_SCORE)) DrawScoreboard(s);
        if (paused)
        {
            DrawBox(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.55f));
            bigStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(0, cy - 70 * s, Screen.width, 70 * s), "ПАУЗА", bigStyle);
            midStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(0, cy + 10 * s, Screen.width, 46 * s),
                BindKeyName(binds[B_PAUSE]) + " — продовжити • " + BindKeyName(binds[B_MENU]) + " — у меню", midStyle);
        }
        if (matchOver)
        {
            DrawBox(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.55f));
            bigStyle.fontSize = Mathf.RoundToInt(42 * s);
            bigStyle.normal.textColor = new Color(1f, 0.85f, 0.3f);
            GUI.Label(new Rect(0, cy - 170 * s, Screen.width, 170 * s), endText, bigStyle);
            midStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(0, cy + 20 * s, Screen.width, 48 * s),
                $"Твої вбивства: {playerFrags} • смертей: {playerDeaths}", midStyle);
            GUI.Label(new Rect(0, cy + 76 * s, Screen.width, 48 * s),
                "Enter / клік — грати ще • " + BindKeyName(binds[B_MENU]) + " — у меню", midStyle);
        }
    }
    void DrawCompass(float s)
    {
        float w = 420 * s, x0 = Screen.width / 2f - w / 2f, y0 = 98 * s;
        DrawBox(new Rect(x0, y0, w, 30 * s), new Color(0.04f, 0.08f, 0.13f, 0.6f));
        string[] dirs = { "Пд", "ПдЗх", "Зх", "ПнЗх", "Пн", "ПнСх", "Сх", "ПдСх" };
        // yaw 0 = +Z (south on minimap), 90 = +X (east)
        tinyStyle.normal.textColor = Color.white;
        for (int i = 0; i < 8; i++)
        {
            float dirYaw = i * 45f;
            float diff = Mathf.DeltaAngle(yaw, dirYaw);
            if (Mathf.Abs(diff) > 62f) continue;
            float x = Screen.width / 2f + diff / 62f * (w / 2f);
            GUI.Label(new Rect(x - 34 * s, y0, 68 * s, 30 * s), dirs[i], tinyStyle);
        }
        DrawBox(new Rect(Screen.width / 2f - 2 * s, y0, 4 * s, 30 * s), new Color(1f, 0.85f, 0.3f, 0.9f));
    }
    void DrawScope(float s)
    {
        float cx = Screen.width / 2f, cy = Screen.height / 2f;
        float r = Screen.height * 0.42f;
        var black = new Color(0, 0, 0, 0.97f);
        DrawBox(new Rect(0, 0, cx - r, Screen.height), black);
        DrawBox(new Rect(cx + r, 0, Screen.width - cx - r, Screen.height), black);
        DrawBox(new Rect(cx - r, 0, r * 2, cy - r), black);
        DrawBox(new Rect(cx - r, cy + r, r * 2, Screen.height - cy - r), black);
        for (int i = 0; i < 36; i++)
        {
            float a = i / 36f * Mathf.PI * 2f;
            float px = cx + Mathf.Cos(a) * r, py = cy + Mathf.Sin(a) * r;
            DrawBox(new Rect(px - 14 * s, py - 14 * s, 28 * s, 28 * s), black);
        }
        DrawBox(new Rect(cx - r, cy - 1.5f * s, r * 2, 3 * s), new Color(0, 0, 0, 0.85f));
        DrawBox(new Rect(cx - 1.5f * s, cy - r, 3 * s, r * 2), new Color(0, 0, 0, 0.85f));
        DrawBox(new Rect(cx - 3 * s, cy - 3 * s, 6 * s, 6 * s), new Color(1f, 0.3f, 0.2f, 0.95f));
    }
    void DrawMinimap(float s)
    {
        float size = 196 * s, x0 = 18 * s, y0 = 18 * s;
        DrawBox(new Rect(x0 - 4 * s, y0 - 4 * s, size + 8 * s, size + 8 * s), new Color(0.05f, 0.09f, 0.14f, 0.85f));
        DrawBox(new Rect(x0, y0, size, size),
            mapId == 1 ? new Color(0.1f, 0.12f, 0.24f, 0.9f) : new Color(0.24f, 0.45f, 0.22f, 0.88f));
        Vector2 ToMap(Vector3 wp)
        {
            float mx = Mathf.Clamp01(wp.x / (mapBound * 2f) + 0.5f);
            float mz = Mathf.Clamp01(wp.z / (mapBound * 2f) + 0.5f);
            return new Vector2(x0 + mx * size, y0 + mz * size);
        }
        if (mapId == 0)
        {
            var road = new Color(0.3f, 0.3f, 0.33f, 0.9f);
            DrawBox(new Rect(x0 + size / 2f - 5 * s, y0, 10 * s, size), road);
            DrawBox(new Rect(x0, y0 + size / 2f - 5 * s, size, 10 * s), road);
            foreach (var hc in new[] { new Vector3(-16, 0, -16), new Vector3(16, 0, -16),
                     new Vector3(-16, 0, 16), new Vector3(16, 0, 16), new Vector3(-27, 0, -27),
                     new Vector3(27, 0, -27), new Vector3(-27, 0, 27), new Vector3(27, 0, 27) })
            {
                var mp = ToMap(hc);
                DrawBox(new Rect(mp.x - 11 * s, mp.y - 9 * s, 22 * s, 18 * s), new Color(0.85f, 0.72f, 0.55f, 0.95f));
            }
        }
        else if (mapId == 2)
        {
            var road = new Color(0.32f, 0.32f, 0.35f, 0.9f);
            DrawBox(new Rect(x0 + size / 2f - 3 * s, y0, 6 * s, size), road);
            DrawBox(new Rect(x0, y0 + size / 2f - 3 * s, size, 6 * s), road);
            var lake = ToMap(new Vector3(48, 0, -42));
            DrawBox(new Rect(lake.x - 17 * s, lake.y - 17 * s, 34 * s, 34 * s),
                new Color(0.25f, 0.55f, 0.9f, 0.95f));
            foreach (var poi in new[] { new Vector3(0, 0, 0), new Vector3(-58, 0, 38),
                     new Vector3(55, 0, 52), new Vector3(-20, 0, -70) })
            {
                var mp = ToMap(poi);
                DrawBox(new Rect(mp.x - 9 * s, mp.y - 7 * s, 18 * s, 14 * s),
                    new Color(0.88f, 0.74f, 0.55f, 0.95f));
            }
        }
        else
        {
            for (int gx = -1; gx <= 1; gx++) for (int gz = -1; gz <= 1; gz++)
            {
                var mp = ToMap(new Vector3(gx * 27f, 0, gz * 27f));
                DrawBox(new Rect(mp.x - 20 * s, mp.y - 20 * s, 40 * s, 40 * s),
                    new Color(0.32f, 0.38f, 0.55f, 0.95f));
            }
        }
        // zone
        if (mode == Mode.BattleRoyale)
        {
            var c = ToMap(new Vector3(zoneCenter.x, 0, zoneCenter.y));
            float r = zoneRadius / (mapBound * 2f) * size;
            for (int i = 0; i < 40; i++)
            {
                float a = i / 40f * Mathf.PI * 2f;
                DrawBox(new Rect(c.x + Mathf.Cos(a) * r - 3 * s, c.y + Mathf.Sin(a) * r - 3 * s, 6 * s, 6 * s),
                    new Color(0.4f, 0.85f, 1f, 0.95f));
            }
        }
        // capture points
        if (mode == Mode.Capture)
            foreach (var cp in capPoints)
            {
                var mp = ToMap(cp.pos);
                Color c = cp.owner == 0 ? new Color(1f, 0.35f, 0.3f)
                    : cp.owner == 1 ? new Color(0.4f, 0.65f, 1f) : Color.white;
                DrawBox(new Rect(mp.x - 13 * s, mp.y - 13 * s, 26 * s, 26 * s), c);
                tinyStyle.normal.textColor = Color.black;
                GUI.Label(new Rect(mp.x - 13 * s, mp.y - 13 * s, 26 * s, 26 * s), cp.letter, tinyStyle);
            }
        // pickups
        foreach (var p in pickups)
        {
            if (Time.time < p.readyAt) continue;
            var mp = ToMap(p.t.position);
            DrawBox(new Rect(mp.x - 4 * s, mp.y - 4 * s, 8 * s, 8 * s),
                p.kind >= 10 ? new Color(1f, 0.8f, 0.3f, 0.95f)
                : p.kind == 0 ? new Color(0.45f, 0.95f, 0.5f, 0.9f) : new Color(0.45f, 0.75f, 1f, 0.9f));
        }
        // bots
        bool teamMode = mode == Mode.Teams || mode == Mode.Capture || mode == Mode.Bomb;
        foreach (var b in bots)
        {
            if (!b.alive) continue;
            var mp = ToMap(b.t.position);
            Color c = teamMode && b.team == playerTeam
                ? new Color(0.45f, 0.95f, 0.6f) : new Color(1f, 0.35f, 0.3f);
            DrawBox(new Rect(mp.x - 5.5f * s, mp.y - 5.5f * s, 11 * s, 11 * s), c);
        }
        // player arrow
        if (playerRespawnAt < 0)
        {
            var mp = ToMap(playerT.position);
            Vector2 fwd = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
            for (int i = 0; i < 4; i++)
            {
                var pp = mp + fwd * i * 6f * s;
                float sz = (13f - i * 2.4f) * s;
                DrawBox(new Rect(pp.x - sz / 2, pp.y - sz / 2, sz, sz), Color.white);
            }
        }
        tinyStyle.normal.textColor = new Color(1, 1, 1, 0.85f);
        GUI.Label(new Rect(x0, y0 + size - 26 * s, size, 24 * s), "Пн ↑", tinyStyle);
    }
    void DrawScoreboard(float s)
    {
        var rows = new List<(string name, int kills, int deaths, int team, string extra, bool isPlayer)>();
        string pExtra = mode == Mode.GunRace ? Weapons[GunRaceTiers[Mathf.Min(playerTier, 6)]].Name
            : mode == Mode.BattleRoyale ? (playerRespawnAt < 0 ? "живий" : "мертвий") : "";
        rows.Add(("ВИ (" + nickname + ")", playerFrags, playerDeaths, playerTeam, pExtra, true));
        foreach (var b in bots)
        {
            string extra = mode == Mode.GunRace ? Weapons[GunRaceTiers[Mathf.Min(b.tier, 6)]].Name
                : mode == Mode.BattleRoyale ? (b.alive ? "живий" : "мертвий") : "";
            rows.Add((b.name, b.frags, b.deaths, b.team, extra, false));
        }
        rows.Sort((a, b) => b.kills != a.kills ? b.kills.CompareTo(a.kills) : a.deaths.CompareTo(b.deaths));
        int cols = rows.Count > 11 ? 2 : 1;
        int perCol = Mathf.CeilToInt(rows.Count / (float)cols);
        float colW = 470 * s, w = colW * cols + 36 * s, h = (86 + perCol * 40) * s;
        var r = new Rect(Screen.width / 2f - w / 2, Screen.height / 2f - h / 2, w, h);
        DrawBox(r, new Color(0.04f, 0.08f, 0.13f, 0.92f));
        midStyle.fontSize = Mathf.RoundToInt(24 * s);
        midStyle.normal.textColor = new Color(1f, 0.85f, 0.3f);
        GUI.Label(new Rect(r.x, r.y + 10 * s, w, 44 * s),
            "ТАБЛИЦЯ • " + ModeNames[(int)mode], midStyle);
        smallStyle.fontSize = Mathf.RoundToInt(19 * s);
        for (int i = 0; i < rows.Count; i++)
        {
            int col = i / perCol, row = i % perCol;
            var item = rows[i];
            smallStyle.normal.textColor = item.isPlayer ? new Color(0.55f, 1f, 0.62f)
                : item.team == 0 && (mode == Mode.Teams || mode == Mode.Capture) ? new Color(1f, 0.62f, 0.58f)
                : item.team == 1 && (mode == Mode.Teams || mode == Mode.Capture) ? new Color(0.62f, 0.78f, 1f)
                : Color.white;
            GUI.Label(new Rect(r.x + 24 * s + col * colW, r.y + (64 + row * 40) * s, colW - 30 * s, 38 * s),
                $"{i + 1}. {item.name} — {item.kills} вб. / {item.deaths} см." +
                (item.extra != "" ? " • " + item.extra : ""), smallStyle);
        }
    }

    // ================= menu (uGUI) =================
    static Text MakeText(Transform parent, string text, int size, Color color, float height,
        FontStyle style = FontStyle.Bold)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.lineSpacing = 1.12f;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var le = go.AddComponent<LayoutElement>();
        le.preferredHeight = height; le.minHeight = height;
        return t;
    }
    static Transform MakeRow(Transform parent, float height)
    {
        var go = new GameObject("Row", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var le = go.AddComponent<LayoutElement>();
        le.preferredHeight = height; le.minHeight = height;
        var hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 14; hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true; hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;
        return go.transform;
    }
    Button MakeButton(Transform parent, string text, int fontSize, Color bg,
        System.Action onClick, List<Image> group = null)
    {
        var go = new GameObject("Button", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>(); img.color = bg;
        var btn = go.AddComponent<Button>(); btn.targetGraphic = img;
        var colors = btn.colors;
        colors.highlightedColor = bg * 1.35f; colors.pressedColor = bg * 0.75f;
        colors.colorMultiplier = 1f;
        btn.colors = colors;
        var label = MakeText(go.transform, text, fontSize, Color.white, 10);
        var rt = label.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(6, 2); rt.offsetMax = new Vector2(-6, -2);
        Object.DestroyImmediate(label.GetComponent<LayoutElement>());
        btn.onClick.AddListener(() => { PlaySound(clipClick, 0.5f); onClick(); });
        if (group != null) group.Add(img);
        return btn;
    }
    // ================= hub menu (uGUI) =================
    static RectTransform RectT(Transform parent, Vector2 amin, Vector2 amax, Vector2 omin, Vector2 omax)
    {
        var go = new GameObject("UI", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = amin; rt.anchorMax = amax; rt.offsetMin = omin; rt.offsetMax = omax;
        return rt;
    }
    static Image Panel(Transform parent, Vector2 amin, Vector2 amax, Vector2 omin, Vector2 omax, Color c)
    {
        var rt = RectT(parent, amin, amax, omin, omax);
        var img = rt.gameObject.AddComponent<Image>(); img.color = c;
        img.raycastTarget = false;
        return img;
    }
    static Text Label(Transform parent, string text, int size, Color color,
        Vector2 amin, Vector2 amax, Vector2 omin, Vector2 omax,
        TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold)
    {
        var rt = RectT(parent, amin, amax, omin, omax);
        var t = rt.gameObject.AddComponent<Text>();
        t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style;
        t.alignment = align; t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.lineSpacing = 1.1f;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.raycastTarget = false;
        return t;
    }
    Button Btn(Transform parent, string text, int fontSize, Color bg,
        Vector2 amin, Vector2 amax, Vector2 omin, Vector2 omax,
        System.Action onClick, List<Image> group = null)
    {
        var rt = RectT(parent, amin, amax, omin, omax);
        var img = rt.gameObject.AddComponent<Image>(); img.color = bg;
        var btn = rt.gameObject.AddComponent<Button>(); btn.targetGraphic = img;
        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f);
        colors.pressedColor = new Color(0.72f, 0.72f, 0.72f);
        colors.selectedColor = Color.white;
        colors.colorMultiplier = 1f;
        btn.colors = colors;
        if (!string.IsNullOrEmpty(text))
            Label(rt, text, fontSize, Color.white, Vector2.zero, Vector2.one,
                new Vector2(10, 4), new Vector2(-10, -4));
        btn.onClick.AddListener(() => { PlaySound(clipClick, 0.5f); onClick(); });
        if (group != null) group.Add(img);
        return btn;
    }
    static Sprite MakeIconSprite(System.Func<float, float, Color> fn)
    {
        const int S = 128;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var px = new Color[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            px[y * S + x] = fn((x - S / 2f) / (S / 2f), (y - S / 2f) / (S / 2f));
        tex.SetPixels(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
    }
    static Sprite GearSprite() => MakeIconSprite((x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y);
        float a = Mathf.Atan2(y, x);
        float teeth = 0.78f + 0.22f * Mathf.Sign(Mathf.Sin(a * 8f));
        bool body = r < 0.62f * teeth + 0.18f && r > 0.30f;
        bool hub = r <= 0.30f && r > 0.16f;
        return (body || hub) ? new Color(0.92f, 0.95f, 1f, 1f) : Color.clear;
    });
    static Sprite CoinSprite() => MakeIconSprite((x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y);
        if (r > 0.92f) return Color.clear;
        if (r > 0.78f) return new Color(0.85f, 0.58f, 0.08f, 1f);
        if (r > 0.62f) return new Color(1f, 0.78f, 0.18f, 1f);
        return new Color(1f, 0.86f, 0.32f, 1f);
    });
    static Sprite CircleSprite(Color c) => MakeIconSprite((x, y) =>
        Mathf.Sqrt(x * x + y * y) < 0.94f ? c : Color.clear);

    static readonly string[] QualityNames = { "Низька", "Середня", "Висока", "Ультра" };
    static readonly float[] QualityRenderScale = { 0.85f, 1.0f, 1.25f, 1.5f };
    // Beauty first (Sasha, RTX 5070 Ti): supersampling render scale + FXAA +
    // sharpen instead of DLSS, long soft shadows, full-res textures.
    void ApplyQuality()
    {
        qualityPreset = Mathf.Clamp(qualityPreset, 0, 3);
        float rs = QualityRenderScale[qualityPreset];
        try { ScalableBufferManager.ResizeBuffers(rs, rs); } catch (System.Exception) { }
        QualitySettings.shadowDistance = qualityPreset >= 3 ? 150f : qualityPreset == 2 ? 115f : 85f;
        QualitySettings.shadowCascade4Split = new Vector3(0.05f, 0.14f, 0.34f);
        QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
        QualitySettings.shadowCascades = 4;
        QualitySettings.antiAliasing = 8;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
        QualitySettings.pixelLightCount = 8;
        QualitySettings.lodBias = 3f;
        QualitySettings.globalTextureMipmapLimit = 0;
        if (postFx) { postFx.fxaa = false; postFx.sharpen = qualityPreset >= 2 ? 0.55f : 0.4f; }
        PlayerPrefs.SetInt("quality", qualityPreset); PlayerPrefs.Save();
        Debug.Log("ARENA_QUALITY preset=" + QualityNames[qualityPreset] + " renderScale=" + rs);
    }
    void RefreshMenuSelection()
    {
        var sel = new Color(0.10f, 0.62f, 0.48f, 0.97f);
        var norm = new Color(0.13f, 0.20f, 0.30f, 0.92f);
        var mapBase = new[] {
            new Color(0.16f, 0.34f, 0.24f, 0.94f), new Color(0.24f, 0.18f, 0.42f, 0.94f),
            new Color(0.36f, 0.30f, 0.14f, 0.94f), new Color(0.42f, 0.24f, 0.16f, 0.94f) };
        for (int i = 0; i < mapBtnImgs.Count; i++)
            mapBtnImgs[i].color = i == menuMap ? sel : mapBase[Mathf.Min(i, 3)];
        for (int i = 0; i < modeBtnImgs.Count; i++) modeBtnImgs[i].color = i == (int)menuMode ? sel : norm;
        for (int i = 0; i < teamBtnImgs.Count; i++)
            teamBtnImgs[i].color = i == menuTeam
                ? (i == 0 ? new Color(0.82f, 0.30f, 0.25f, 0.97f) : new Color(0.25f, 0.50f, 0.92f, 0.97f))
                : norm;
        if (botsLabel) botsLabel.text = $"Ботів: {(int)menuBots}  •  гравців: {(int)menuBots + 1}";
        if (profileLabel) profileLabel.text = nickname + "\n<size=17>Рівень 1</size>";
        if (avatarLetter) avatarLetter.text = nickname.Length > 0 ? nickname.Substring(0, 1).ToUpper() : "Г";
        if (charNameLabel) charNameLabel.text = nickname + " • боєць";
        if (invertLabel) invertLabel.text = "Інверсія миші Y: " + (invertY ? "увімкнено" : "вимкнено") + "  (натисни)";
        if (coinsLabel) coinsLabel.text = PlayerPrefs.GetInt("coins", 0).ToString();
        if (qualityLabel) qualityLabel.text =
            $"Якість: {QualityNames[qualityPreset]}  •  масштаб {QualityRenderScale[qualityPreset]:0.00}×";
        if (sensLabel) sensLabel.text = $"Чутливість миші: {sensMul:0.00}";
        if (fovLabel) fovLabel.text = $"Поле зору (FOV): {baseFov:0}°";
        if (volumeLabel) volumeLabel.text = $"Гучність: {masterVol * 100f:0}%";
        if (crosshairLabel) crosshairLabel.text =
            $"Колір прицілу: {CrosshairNames[Mathf.Clamp(crosshairColorIdx, 0, 4)]}  (натисни)";
    }
    void SelectMode(int idx)
    {
        menuMode = (Mode)idx;
        if (menuMode == Mode.BattleRoyale)
        {
            if (botsSlider) botsSlider.value = 19;
            menuBots = 19;
            if (menuMap != 2) { menuMap = 2; BuildMap(2); foreach (var b in bots) RespawnBot(b, true); }
        }
        else if (menuMode == Mode.Bomb)
        {
            if (menuMap != 3) { menuMap = 3; BuildMap(3); foreach (var b in bots) RespawnBot(b, true); }
        }
        else if (menuMap == 2 || menuMap == 3)
        {
            menuMap = 0; BuildMap(0); foreach (var b in bots) RespawnBot(b, true);
        }
        RefreshMenuSelection();
    }
    void SelectMap(int idx)
    {
        menuMap = idx;
        if (idx == 2)
        {
            menuMode = Mode.BattleRoyale;
            if (botsSlider) botsSlider.value = 19;
            menuBots = 19;
        }
        else if (idx == 3) menuMode = Mode.Bomb;
        else if (menuMode == Mode.BattleRoyale || menuMode == Mode.Bomb) menuMode = Mode.Race;
        BuildMap(idx);
        foreach (var b in bots) RespawnBot(b, true);
        RefreshMenuSelection();
    }
    // picture card helper: preview image + gradient label strip
    void CardPicture(Transform parent, string preview, Vector2 amin, Vector2 amax,
        Vector2 omin, Vector2 omax)
    {
        var tex = Resources.Load<Texture2D>("Previews/" + preview);
        if (tex == null) return;
        var rt = RectT(parent, amin, amax, omin, omax);
        var raw = rt.gameObject.AddComponent<RawImage>();
        raw.texture = tex; raw.raycastTarget = false;
        // dark gradient at bottom for label readability
        var gr = RectT(rt, new Vector2(0, 0), new Vector2(1, 0.42f), Vector2.zero, Vector2.zero);
        var gImg = gr.gameObject.AddComponent<Image>();
        gImg.color = new Color(0.02f, 0.05f, 0.09f, 0.72f); gImg.raycastTarget = false;
    }
    Slider MakeSlider(Transform parent, Vector2 amin, Vector2 amax, Vector2 omin, Vector2 omax,
        float min, float max, float val, bool whole, System.Action<float> onChange)
    {
        var rt = RectT(parent, amin, amax, omin, omax);
        var slider = rt.gameObject.AddComponent<Slider>();
        slider.minValue = min; slider.maxValue = max; slider.wholeNumbers = whole; slider.value = val;
        var bgRt = RectT(rt, new Vector2(0, 0.36f), new Vector2(1, 0.64f), Vector2.zero, Vector2.zero);
        bgRt.gameObject.AddComponent<Image>().color = new Color(0.22f, 0.30f, 0.40f, 1f);
        var faRt = RectT(rt, new Vector2(0, 0.36f), new Vector2(1, 0.64f),
            new Vector2(8, 0), new Vector2(-8, 0));
        var fillRt = RectT(faRt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        fillRt.gameObject.AddComponent<Image>().color = new Color(0.25f, 0.85f, 0.60f, 1f);
        var haRt = RectT(rt, Vector2.zero, Vector2.one, new Vector2(20, 0), new Vector2(-20, 0));
        var handleRt = RectT(haRt, new Vector2(0, 0), new Vector2(0, 1),
            new Vector2(-19, 6), new Vector2(19, -6));
        var hImg = handleRt.gameObject.AddComponent<Image>(); hImg.color = Color.white;
        slider.fillRect = fillRt; slider.handleRect = handleRt; slider.targetGraphic = hImg;
        slider.direction = Slider.Direction.LeftToRight;
        slider.onValueChanged.AddListener(v => onChange(v));
        return slider;
    }
    void SetNickname(string v)
    {
        v = (v ?? "").Trim();
        if (v.Length > 16) v = v.Substring(0, 16);
        nickname = string.IsNullOrEmpty(v) ? "Гравець" : v;
        PlayerPrefs.SetString("nickname", nickname); PlayerPrefs.Save();
        if (nickField && nickField.text != nickname) nickField.text = nickname;
        if (nickFieldSettings && nickFieldSettings.text != nickname)
            nickFieldSettings.text = nickname;
        RefreshMenuSelection();
        Debug.Log("ARENA_NICKNAME " + nickname);
    }
    InputField MakeNickField(Transform parent, Vector2 amin, Vector2 amax,
        Vector2 omin, Vector2 omax)
    {
        var rt = RectT(parent, amin, amax, omin, omax);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = new Color(0.10f, 0.16f, 0.24f, 0.97f);
        var field = rt.gameObject.AddComponent<InputField>();
        field.targetGraphic = img; field.characterLimit = 16;
        var textRt = RectT(rt, Vector2.zero, Vector2.one, new Vector2(10, 2), new Vector2(-10, -2));
        var text = textRt.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 20; text.color = Color.white; text.fontStyle = FontStyle.Bold;
        text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false;
        var phRt = RectT(rt, Vector2.zero, Vector2.one, new Vector2(10, 2), new Vector2(-10, -2));
        var ph = phRt.gameObject.AddComponent<Text>();
        ph.font = text.font; ph.fontSize = 18; ph.fontStyle = FontStyle.Italic;
        ph.color = new Color(0.65f, 0.75f, 0.88f); ph.text = "Твій нік…";
        ph.alignment = TextAnchor.MiddleLeft; ph.raycastTarget = false;
        field.textComponent = text; field.placeholder = ph;
        field.text = nickname;
        field.onEndEdit.AddListener(SetNickname);
        return field;
    }

    // bottom inventory bar: all 7 slots, current highlighted, next marked
    void BuildHudUI()
    {
        if (hudCanvasGo) return;
        hudCanvasGo = new GameObject("HudCanvas");
        var canvas = hudCanvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var scaler = hudCanvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        var root = hudCanvasGo.transform;
        invSlotImgs = new Image[7]; invStripImgs = new Image[7]; invSlotTexts = new Text[7];
        float slotW = 168f, slotH = 92f, gap = 10f;
        float total = slotW * 7 + gap * 6;
        for (int i = 0; i < 7; i++)
        {
            float x0 = -total / 2f + i * (slotW + gap);
            var slot = Panel(root, new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                new Vector2(x0, 18), new Vector2(x0 + slotW, 18 + slotH),
                new Color(0.05f, 0.09f, 0.15f, 0.82f));
            invSlotImgs[i] = slot;
            invStripImgs[i] = Panel(slot.transform, new Vector2(0, 1), Vector2.one,
                new Vector2(0, -10), Vector2.zero, new Color(0.35f, 0.45f, 0.58f, 0.9f));
            invSlotTexts[i] = Label(slot.transform, "", 20, Color.white,
                Vector2.zero, Vector2.one, new Vector2(6, 2), new Vector2(-6, -12));
        }
        Label(root, "колесо миші / 1–7 — зброя", 16, new Color(0.82f, 0.90f, 1f, 0.85f),
            new Vector2(0.5f, 0), new Vector2(0.5f, 0),
            new Vector2(-total / 2f, 112), new Vector2(total / 2f, 138),
            TextAnchor.MiddleCenter, FontStyle.Normal);
        hudCanvasGo.SetActive(false);
    }
    // keybind panel: click a key, press new key; X clears; reset defaults
    void BuildKeybindPanel(Transform root)
    {
        keybindPanelGo = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-620, -452), new Vector2(620, 452),
            new Color(0.04f, 0.08f, 0.14f, 0.98f)).gameObject;
        keybindPanelGo.name = "KeybindPanel";
        var kp = keybindPanelGo.transform;
        Label(kp, "⌨  Керування — клавіші", 36, Color.white,
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -92), new Vector2(-36, -24),
            TextAnchor.MiddleLeft);
        bindHintLabel = Label(kp, "", 21, new Color(0.80f, 0.90f, 1f),
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -138), new Vector2(-36, -96),
            TextAnchor.MiddleLeft, FontStyle.Normal);
        bindLabels = new Text[BindNames.Length];
        for (int i = 0; i < BindNames.Length; i++)
        {
            int idx = i;
            int col = i / 7, row = i % 7;
            float x0 = col == 0 ? 36f : 648f;
            float top = 156f + row * 82f;
            Label(kp, BindNames[i], 24, Color.white,
                new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(x0, -(top + 62)), new Vector2(x0 + 252, -top),
                TextAnchor.MiddleLeft);
            var btn = Btn(kp, "", 24, new Color(0.13f, 0.22f, 0.34f, 0.98f),
                new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(x0 + 258, -(top + 62)), new Vector2(x0 + 452, -top),
                () => { listeningBind = idx; RefreshBindLabels(); });
            bindLabels[i] = Label(btn.transform, "", 24, new Color(1f, 0.88f, 0.45f),
                Vector2.zero, Vector2.one, new Vector2(6, 2), new Vector2(-6, -2));
            Btn(kp, "✕", 24, new Color(0.42f, 0.16f, 0.16f, 0.98f),
                new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(x0 + 460, -(top + 62)), new Vector2(x0 + 536, -top),
                () => SetBind(idx, KeyCode.None));
        }
        Btn(kp, "Скинути до стандартних", 26, new Color(0.16f, 0.24f, 0.36f, 0.98f),
            new Vector2(0, 0), new Vector2(0, 0), new Vector2(36, 28), new Vector2(560, 104),
            () => ResetBinds());
        Btn(kp, "Готово", 29, new Color(0.12f, 0.66f, 0.42f, 0.98f),
            new Vector2(1, 0), new Vector2(1, 0), new Vector2(-420, 28), new Vector2(-36, 104),
            () => { listeningBind = -1; RefreshBindLabels(); keybindPanelGo.SetActive(false); });
        keybindPanelGo.SetActive(false);
        RefreshBindLabels();
    }
    void BuildMenuUI()
    {
        if (menuCanvasGo) { menuCanvasGo.SetActive(inMenu); RefreshMenuSelection(); return; }
        if (!FindFirstObjectByType<EventSystem>())
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }
        menuCanvasGo = new GameObject("MenuCanvas");
        var canvas = menuCanvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = menuCanvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        menuCanvasGo.AddComponent<GraphicRaycaster>();
        var root = menuCanvasGo.transform;
        var panelCol = new Color(0.05f, 0.09f, 0.15f, 0.86f);
        var accent = new Color(0.45f, 0.95f, 0.55f, 1f);

        Panel(root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
            new Color(0.02f, 0.05f, 0.09f, 0.42f));
        // ---- top bar: title | profile + coins | gear ----
        Panel(root, new Vector2(0, 1), Vector2.one, new Vector2(0, -104), Vector2.zero, panelCol);
        Panel(root, new Vector2(0, 1), Vector2.one, new Vector2(0, -108), new Vector2(0, -104), accent);
        Label(root, "АРЕНА", 45, new Color(1f, 0.85f, 0.30f),
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -96), new Vector2(420, -8),
            TextAnchor.MiddleLeft);
        Label(root, "шутер • бомба A/B • BR", 14, new Color(0.80f, 0.92f, 1f),
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(252, -96), new Vector2(640, -8),
            TextAnchor.MiddleLeft, FontStyle.Normal);
        var avatarRt = RectT(root, new Vector2(1, 1), new Vector2(1, 1),
            new Vector2(-560, -92), new Vector2(-484, -16));
        var avatarImg = avatarRt.gameObject.AddComponent<Image>();
        avatarImg.sprite = CircleSprite(new Color(0.10f, 0.62f, 0.52f, 1f));
        avatarImg.raycastTarget = false;
        avatarLetter = Label(avatarRt, "Г", 22, Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        profileLabel = Label(root, "", 26, Color.white,
            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-468, -96), new Vector2(-300, -8),
            TextAnchor.MiddleLeft);
        var coinRt = RectT(root, new Vector2(1, 1), new Vector2(1, 1),
            new Vector2(-296, -84), new Vector2(-240, -28));
        var coinImg = coinRt.gameObject.AddComponent<Image>();
        coinImg.sprite = CoinSprite(); coinImg.raycastTarget = false;
        coinsLabel = Label(root, "0", 29, new Color(1f, 0.85f, 0.35f),
            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-232, -96), new Vector2(-140, -8),
            TextAnchor.MiddleLeft);
        // gear button (icon, not a word)
        var gearBtn = Btn(root, "", 29, new Color(0.13f, 0.20f, 0.30f, 0.95f),
            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-116, -96), new Vector2(-24, -12),
            () => { if (settingsPanelGo) settingsPanelGo.SetActive(!settingsPanelGo.activeSelf); });
        var gearIconRt = RectT(gearBtn.transform, Vector2.zero, Vector2.one,
            new Vector2(16, 10), new Vector2(-16, -10));
        var gearImg = gearIconRt.gameObject.AddComponent<Image>();
        gearImg.sprite = GearSprite(); gearImg.raycastTarget = false;

        // nickname input (saved, shown in hub + scoreboard)
        nickField = MakeNickField(root, new Vector2(1, 1), new Vector2(1, 1),
            new Vector2(-560, -138), new Vector2(-300, -104));
        Label(root, "Нік:", 17, new Color(0.8f, 0.92f, 1f),
            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-612, -138), new Vector2(-562, -104),
            TextAnchor.MiddleRight);
        // ---- left panel: modes ----
        var left = Panel(root, new Vector2(0, 0), new Vector2(0, 1),
            new Vector2(20, 28), new Vector2(528, -132), panelCol).transform;
        var ModeShortDesc = new[] { "Перший до 20 фрагів", "Червоні проти синіх",
            "Вбивство = нова зброя", "Точки A, B, C до 100",
            "Лут, зона, 20 гравців", "💣 A/B, раунди до 5" };
        var ModePreviews = new[] { "mode_race", "mode_teams", "mode_gunrace",
            "mode_capture", "mode_br", "mode_bomb" };
        Label(left, "ОБЕРИ БІЙ", 30, accent, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(17, -78), new Vector2(-24, -14), TextAnchor.MiddleLeft);
        for (int i = 0; i < 6; i++)
        {
            int idx = i;
            float top = 88 + i * 96;
            var card = Btn(left, "", 26, Color.white,
                new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(14, -(top + 86)), new Vector2(-20, -top),
                () => SelectMode(idx), modeBtnImgs);
            CardPicture(card.transform, ModePreviews[idx],
                new Vector2(0, 0), new Vector2(0.34f, 1), new Vector2(5, 5), new Vector2(-2, -5));
            Label(card.transform, $"{ModeNames[idx]}\n<size=17>{ModeShortDesc[idx]}</size>", 24,
                Color.white, new Vector2(0.35f, 0), new Vector2(1, 1),
                new Vector2(8, 4), new Vector2(-8, -4), TextAnchor.MiddleLeft);
        }
        Label(left, "WASD — рух • миша — огляд\nЛКМ — вогонь • ПКМ — приціл\nколесо / 1–7 — зброя • Shift — біг\nклавіші можна змінити:\n⚙ Налаштування → Керування",
            17, new Color(0.78f, 0.88f, 0.96f), new Vector2(0, 0), new Vector2(1, 0),
            new Vector2(17, 12), new Vector2(-24, 152), TextAnchor.MiddleLeft, FontStyle.Normal);

        // ---- right area: maps + match setup + play ----
        var right = RectT(root, new Vector2(0, 0), Vector2.one,
            new Vector2(556, 28), new Vector2(-28, -132));
        Label(right, "КАРТА", 30, accent, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(4, -64), new Vector2(0, -6), TextAnchor.MiddleLeft);
        var mapDesc = new[] {
            "Село, будинки, вулиці, фонтан",
            "Дахи хмарочосів, мости й неон",
            "Велика BR-карта: ліс, село, лут",
            "💣 Закрите місто, точки A і B" };
        var mapPreviews = new[] { "map_sandy", "map_neon", "map_br", "map_bomb" };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            float x0 = i * 0.2535f;
            var card = Btn(right, "", 30, Color.white,
                new Vector2(x0, 1), new Vector2(x0 + 0.242f, 1),
                new Vector2(0, -300), new Vector2(0, -76),
                () => SelectMap(idx), mapBtnImgs);
            CardPicture(card.transform, mapPreviews[idx],
                Vector2.zero, Vector2.one, new Vector2(5, 5), new Vector2(-5, -5));
            Label(card.transform, $"{MapNames[idx]}\n<size=18>{mapDesc[idx]}</size>", 26,
                Color.white, new Vector2(0, 0), new Vector2(1, 0.42f),
                new Vector2(10, 2), new Vector2(-10, -2), TextAnchor.MiddleCenter);
        }
        // character + weapon preview strip under maps
        var charPanel = Panel(right, new Vector2(0, 1), new Vector2(0.242f, 1),
            new Vector2(0, -486), new Vector2(0, -316), panelCol).transform;
        CardPicture(charPanel, "character", Vector2.zero, Vector2.one,
            new Vector2(5, 5), new Vector2(-5, -5));
        charNameLabel = Label(charPanel, "Гравець • боєць", 15, Color.white,
            new Vector2(0, 0), new Vector2(1, 0.3f), new Vector2(6, 2), new Vector2(-6, -2));
        // bots + team panels
        var botsPanel = Panel(right, new Vector2(0.2535f, 1), new Vector2(0.62f, 1),
            new Vector2(0, -486), new Vector2(0, -316), panelCol).transform;
        botsLabel = Label(botsPanel, "", 29, Color.white, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(17, -74), new Vector2(-24, -12), TextAnchor.MiddleLeft);
        botsSlider = MakeSlider(botsPanel, new Vector2(0, 0), new Vector2(1, 0),
            new Vector2(20, 22), new Vector2(-28, 86), 1, 14, menuBots, true,
            v => { menuBots = v; RefreshMenuSelection(); });
        var teamPanel = Panel(right, new Vector2(0.632f, 1), new Vector2(1, 1),
            new Vector2(0, -486), new Vector2(0, -316), panelCol).transform;
        Label(teamPanel, "Твоя команда (бомба: атака / захист)", 23, Color.white, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(17, -70), new Vector2(-24, -12), TextAnchor.MiddleLeft);
        Btn(teamPanel, "🔴 Червоні\n<size=18>атака</size>", 24, Color.white, new Vector2(0, 0), new Vector2(0.49f, 0),
            new Vector2(14, 24), new Vector2(-6, 96), () => { menuTeam = 0; RefreshMenuSelection(); }, teamBtnImgs);
        Btn(teamPanel, "🔵 Сині\n<size=18>захист</size>", 24, Color.white, new Vector2(0.51f, 0), new Vector2(1, 0),
            new Vector2(6, 24), new Vector2(-20, 96), () => { menuTeam = 1; RefreshMenuSelection(); }, teamBtnImgs);
        // play + online
        Btn(right, "▶  ГРАТИ", 42, new Color(0.12f, 0.66f, 0.42f, 0.98f),
            new Vector2(0, 1), new Vector2(0.66f, 1),
            new Vector2(0, -646), new Vector2(0, -514), StartMatchFromMenu);
        Btn(right, "Онлайн — скоро", 26, new Color(0.16f, 0.24f, 0.36f, 0.94f),
            new Vector2(0.685f, 1), new Vector2(1, 1),
            new Vector2(0, -646), new Vector2(0, -514),
            () => { if (menuNote) menuNote.text = "Онлайн із кімнатами й лобі — наступна фаза. Поки грай проти ботів!"; });
        menuNote = Label(right, "Обери режим і карту — і в бій. 💣 Бомба A/B: тримай F на точці, щоб закласти/знешкодити.",
            22, new Color(0.84f, 0.92f, 1f), new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(4, -726), new Vector2(0, -660), TextAnchor.MiddleLeft, FontStyle.Normal);

        // ---- settings panel (gear) ----
        settingsPanelGo = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-400, -472), new Vector2(400, 472),
            new Color(0.05f, 0.09f, 0.15f, 0.97f)).gameObject;
        settingsPanelGo.name = "SettingsPanel";
        var sp = settingsPanelGo.transform;
        var spGearRt = RectT(sp, new Vector2(0, 1), new Vector2(0, 1),
            new Vector2(20, -84), new Vector2(84, -24));
        var spGear = spGearRt.gameObject.AddComponent<Image>();
        spGear.sprite = GearSprite(); spGear.raycastTarget = false;
        Label(sp, "Налаштування", 33, Color.white, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(104, -88), new Vector2(-28, -20), TextAnchor.MiddleLeft);
        qualityLabel = null;
        var qBtn = Btn(sp, "", 25, new Color(0.13f, 0.20f, 0.30f, 0.97f),
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(26, -160), new Vector2(-36, -100),
            () => { qualityPreset = (qualityPreset + 1) % 4; ApplyQuality(); RefreshMenuSelection(); });
        qualityLabel = Label(qBtn.transform, "", 25, Color.white, Vector2.zero, Vector2.one,
            new Vector2(16, 4), new Vector2(-16, -4));
        Label(sp, "Масштаб рендера >1× = суперсемплінг (якісний AA замість DLSS)",
            18, new Color(0.75f, 0.85f, 0.95f), new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(26, -196), new Vector2(-36, -164), TextAnchor.MiddleCenter, FontStyle.Normal);
        sensLabel = Label(sp, "", 23, Color.white, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(26, -238), new Vector2(-36, -200), TextAnchor.MiddleLeft);
        MakeSlider(sp, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(26, -288), new Vector2(-36, -242), 0.4f, 2.2f, sensMul, false,
            v => { sensMul = v; PlayerPrefs.SetFloat("sens", v); PlayerPrefs.Save(); RefreshMenuSelection(); });
        fovLabel = Label(sp, "", 23, Color.white, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(26, -330), new Vector2(-36, -292), TextAnchor.MiddleLeft);
        MakeSlider(sp, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(26, -380), new Vector2(-36, -334), 65f, 90f, baseFov, true,
            v => { baseFov = v; PlayerPrefs.SetFloat("fov", v); PlayerPrefs.Save(); RefreshMenuSelection(); });
        volumeLabel = Label(sp, "", 23, Color.white, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(26, -422), new Vector2(-36, -384), TextAnchor.MiddleLeft);
        MakeSlider(sp, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(26, -472), new Vector2(-36, -426), 0f, 1f, masterVol, false,
            v => { masterVol = v; AudioListener.volume = v;
                   PlayerPrefs.SetFloat("volume", v); PlayerPrefs.Save(); RefreshMenuSelection(); });
        var chBtn = Btn(sp, "", 23, new Color(0.13f, 0.20f, 0.30f, 0.97f),
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(26, -534), new Vector2(-36, -482),
            () => { crosshairColorIdx = (crosshairColorIdx + 1) % CrosshairNames.Length;
                    PlayerPrefs.SetInt("crosshair", crosshairColorIdx); PlayerPrefs.Save();
                    RefreshMenuSelection(); });
        crosshairLabel = Label(chBtn.transform, "", 23, Color.white, Vector2.zero, Vector2.one,
            new Vector2(16, 4), new Vector2(-16, -4));
        Label(sp, "Нікнейм", 21, accent, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(36, -572), new Vector2(-36, -540), TextAnchor.MiddleLeft);
        nickFieldSettings = MakeNickField(sp, new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(36, -620), new Vector2(-36, -576));
        var invBtn = Btn(sp, "", 23, new Color(0.13f, 0.20f, 0.30f, 0.97f),
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -682), new Vector2(-36, -632),
            () => { invertY = !invertY; PlayerPrefs.SetInt("invertY", invertY ? 1 : 0);
                    PlayerPrefs.Save(); RefreshMenuSelection(); });
        invertLabel = Label(invBtn.transform, "", 23, Color.white, Vector2.zero, Vector2.one,
            new Vector2(16, 4), new Vector2(-16, -4));
        var monBtn = Btn(sp, "", 23, new Color(0.13f, 0.20f, 0.30f, 0.97f),
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -744), new Vector2(-36, -694),
            () => CycleMonitor());
        monitorLabel = Label(monBtn.transform, "", 23, Color.white, Vector2.zero, Vector2.one,
            new Vector2(16, 4), new Vector2(-16, -4));
        UpdateMonitorLabel();
        Btn(sp, "⌨  Керування — змінити клавіші", 25, new Color(0.10f, 0.42f, 0.52f, 0.98f),
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -812), new Vector2(-36, -756),
            () => { if (keybindPanelGo) { keybindPanelGo.SetActive(true); RefreshBindLabels(); } });
        Btn(sp, "Готово", 28, new Color(0.12f, 0.66f, 0.42f, 0.98f),
            new Vector2(0.3f, 0), new Vector2(0.7f, 0), new Vector2(0, 24), new Vector2(0, 96),
            () => settingsPanelGo.SetActive(false));
        settingsPanelGo.SetActive(false);
        BuildKeybindPanel(root);
        RefreshMenuSelection();
        menuCanvasGo.SetActive(inMenu);
    }
    void UpdateMonitorLabel()
    {
        var layout = new List<DisplayInfo>();
        Screen.GetDisplayLayout(layout);
        int count = Mathf.Max(1, layout.Count);
        int cur = Mathf.Clamp(PlayerPrefs.GetInt("display", 0), 0, count - 1);
        if (monitorLabel) monitorLabel.text = $"Монітор: {cur + 1} / {count}  (натисни)";
    }
    void CycleMonitor()
    {
        var layout = new List<DisplayInfo>();
        Screen.GetDisplayLayout(layout);
        int count = Mathf.Max(1, layout.Count);
        int next = (PlayerPrefs.GetInt("display", 0) + 1) % count;
        PlayerPrefs.SetInt("display", next); PlayerPrefs.Save();
        if (layout.Count > next)
        {
            var d = layout[next];
            Screen.MoveMainWindowTo(d, new Vector2Int(
                Mathf.Max(0, (d.width - 1280) / 2), Mathf.Max(0, (d.height - 720) / 2)));
        }
        UpdateMonitorLabel();
    }
    // ================= BR map: Дикі землі (large) =================
    float TerrainHeight(float x, float z)
    {
        float h = 3.1f * Mathf.Sin(x * 0.018f + 1.7f) * Mathf.Cos(z * 0.015f - 0.6f)
                + 1.9f * Mathf.Sin(x * 0.043f + 0.4f) * Mathf.Sin(z * 0.038f + 2.1f)
                + 0.8f * Mathf.Sin(x * 0.11f) * Mathf.Cos(z * 0.09f);
        float d = Mathf.Sqrt(x * x + z * z);
        if (d > 88f) h += Mathf.Min(16f, (d - 88f) * 0.32f); // rising rim hills
        // lake basin
        float lakeD = Vector2.Distance(new Vector2(x, z), new Vector2(48f, -42f));
        if (lakeD < 26f) h = Mathf.Lerp(-2.4f, h, Mathf.SmoothStep(0f, 1f, (lakeD - 13f) / 13f));
        // flattened pads: main village, farm, hilltop fort
        h = FlattenPad(h, x, z, 0f, 0f, 36f, 0.5f);
        h = FlattenPad(h, x, z, -58f, 38f, 24f, 1.8f);
        h = FlattenPad(h, x, z, 55f, 52f, 20f, 6.5f);
        h = FlattenPad(h, x, z, -20f, -70f, 16f, 2.6f);
        return h;
    }
    static float FlattenPad(float h, float x, float z, float cx, float cz, float r, float target)
    {
        float d = Vector2.Distance(new Vector2(x, z), new Vector2(cx, cz));
        if (d >= r) return h;
        float t = Mathf.SmoothStep(0f, 1f, d / r);
        return Mathf.Lerp(target, h, t * t);
    }
    void BuildBrMap()
    {
        mapBound = 112f; fallDeathY = -30f;
        var grass = TexMat("grassBr", GrassTex(), new Color(0.56f, 0.66f, 0.52f), 90, 90);
        var dirt = TexMat("dirtBr", DirtTex(), Color.white, 6, 6);
        var sand = TexMat("sandBr", SandTex(), Color.white, 8, 8);
        var asphalt = TexMat("asphaltBr", AsphaltTex(), Color.white, 2, 30);
        var stone = TexMat("stoneBr", ConcreteTex(), new Color(0.88f, 0.86f, 0.8f), 3, 1);
        var wood = TexMat("woodBr", WoodTex(), Color.white, 1, 1);
        var woodDark = TexMat("woodBrD", WoodTex(), new Color(0.72f, 0.62f, 0.52f), 1, 1);
        // --- terrain mesh ---
        const int SEG = 112; const float SIZE = 236f;
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        for (int iz = 0; iz <= SEG; iz++) for (int ix = 0; ix <= SEG; ix++)
        {
            float x = -SIZE / 2f + SIZE * ix / SEG, z = -SIZE / 2f + SIZE * iz / SEG;
            verts.Add(new Vector3(x, TerrainHeight(x, z), z));
            uvs.Add(new Vector2(ix / (float)SEG, iz / (float)SEG));
        }
        for (int iz = 0; iz < SEG; iz++) for (int ix = 0; ix < SEG; ix++)
        {
            int a = iz * (SEG + 1) + ix, b = a + 1, c = a + SEG + 1, d2 = c + 1;
            tris.AddRange(new[] { a, c, b, b, c, d2 });
        }
        var terrainMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        terrainMesh.SetVertices(verts); terrainMesh.SetUVs(0, uvs); terrainMesh.SetTriangles(tris, 0);
        terrainMesh.RecalculateNormals(); terrainMesh.RecalculateBounds();
        var terrainGo = new GameObject("Terrain");
        terrainGo.transform.SetParent(mapRoot, false);
        terrainGo.AddComponent<MeshFilter>().sharedMesh = terrainMesh;
        var tr = terrainGo.AddComponent<MeshRenderer>(); tr.material = grass;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; tr.receiveShadows = true;
        terrainGo.AddComponent<MeshCollider>().sharedMesh = terrainMesh;
        // backdrop mountains + distant hills
        var mountMats = new[] {
            TexMat("hillBr1", GrassTex(), new Color(0.55f, 0.72f, 0.5f), 10, 10),
            TexMat("hillBr2", GrassTex(), new Color(0.45f, 0.62f, 0.48f), 10, 10) };
        var snowMat = Mat(new Color(0.92f, 0.95f, 0.98f), 0.9f);
        for (int i = 0; i < 42; i++)
        {
            float a = i / 42f * Mathf.PI * 2f + Random.Range(-0.04f, 0.04f);
            float dist = Random.Range(158f, 215f);
            float w = Random.Range(55f, 95f), h = Random.Range(26f, 52f);
            var mp = new Vector3(Mathf.Cos(a) * dist, -h * 0.18f, Mathf.Sin(a) * dist);
            SphS(mp, new Vector3(w, h, w * 0.75f), mountMats[i % 2], new Vector3(0, Random.Range(0, 180f), 0));
            if (h > 40f) SphS(mp + Vector3.up * h * 0.34f, new Vector3(w * 0.34f, h * 0.3f, w * 0.26f), snowMat);
        }
        // --- roads (ribbons conforming to terrain) ---
        void Road(Vector2 from, Vector2 to, float width, Material mat)
        {
            var rv = new List<Vector3>(); var ru = new List<Vector2>(); var rt2 = new List<int>();
            int steps = Mathf.Max(8, Mathf.RoundToInt(Vector2.Distance(from, to) / 4f));
            Vector2 dir = (to - from).normalized; Vector2 perp = new Vector2(dir.y, -dir.x);
            for (int i = 0; i <= steps; i++)
            {
                Vector2 c = Vector2.Lerp(from, to, i / (float)steps);
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector2 q = c + perp * side * width / 2f;
                    rv.Add(new Vector3(q.x, TerrainHeight(q.x, q.y) + 0.09f, q.y));
                    ru.Add(new Vector2(side * 0.5f + 0.5f, i * 0.5f));
                }
                if (i < steps)
                {
                    int a = i * 2;
                    rt2.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
                }
            }
            var m = new Mesh(); m.SetVertices(rv); m.SetUVs(0, ru); m.SetTriangles(rt2, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            var go = new GameObject("Road"); go.transform.SetParent(mapRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.material = mat; r.receiveShadows = true;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Road(new Vector2(0, -112), new Vector2(0, 112), 7.2f, asphalt);
        Road(new Vector2(-112, 0), new Vector2(112, 0), 7.2f, asphalt);
        Road(new Vector2(0, 14), new Vector2(-58, 38), 5.2f, dirt);
        Road(new Vector2(10, 10), new Vector2(55, 52), 5.2f, dirt);
        Road(new Vector2(8, -8), new Vector2(44, -38), 4.6f, dirt);
        // --- lake ---
        var lakePos = new Vector3(48, 0, -42);
        CylS(lakePos + Vector3.up * -1.05f, 43f, 0.3f, sand);
        var lakeWater = TexMat("waterLake", NoiseTex("waterN",
            new Color(0.13f, 0.38f, 0.68f), new Color(0.32f, 0.62f, 0.9f), 256, 3, 0.6f, 31),
            Color.white, 5, 5, 0.04f);
        waterMats.Add(lakeWater);
        CylS(lakePos + Vector3.up * -0.72f, 38f, 0.22f, lakeWater);
        // --- houses (prefabs + real-footprint colliders) ---
        void BrHouse(Vector3 p, float rot, float targetH, int variant)
        {
            p.y = TerrainHeight(p.x, p.z) - 0.05f;
            var go = SpawnPrefabSized(variant % 2 == 0 ? "HouseA" : "HouseB", p, rot, targetH);
            if (go != null)
            {
                var rends = go.GetComponentsInChildren<Renderer>();
                var hb = rends[0].bounds;
                for (int ri = 1; ri < rends.Length; ri++) hb.Encapsulate(rends[ri].bounds);
                AddBoxCollider(new Vector3(hb.center.x, p.y + targetH * 0.34f, hb.center.z),
                    new Vector3(hb.size.x * 0.94f, targetH * 0.68f, hb.size.z * 0.94f),
                    new Vector3(0, rot, 0), "HouseCol");
                CylS(new Vector3(p.x, p.y + 0.05f, p.z), Mathf.Max(hb.size.x, hb.size.z) * 1.25f, 0.08f, dirt);
            }
            else BoxS(p + Vector3.up * 2.2f, new Vector3(8, 4.4f, 7), stone, new Vector3(0, rot, 0), true);
        }
        var villageHouses = new[] {
            (new Vector3(-15, 0, -14), 12f), (new Vector3(15, 0, -15), -10f),
            (new Vector3(-16, 0, 15), 168f), (new Vector3(16, 0, 14), 192f),
            (new Vector3(-27, 0, -4), 88f), (new Vector3(27, 0, 5), -92f),
            (new Vector3(-9, 0, -27), 4f), (new Vector3(10, 0, 27), 178f),
            (new Vector3(-28, 0, 24), 140f), (new Vector3(28, 0, -25), -38f) };
        for (int i = 0; i < villageHouses.Length; i++)
            BrHouse(villageHouses[i].Item1, villageHouses[i].Item2, 7.2f, i);
        var farmHouses = new[] {
            (new Vector3(-66, 0, 32), 70f), (new Vector3(-50, 0, 44), 235f),
            (new Vector3(-62, 0, 48), 160f), (new Vector3(-48, 0, 30), -60f) };
        for (int i = 0; i < farmHouses.Length; i++)
            BrHouse(farmHouses[i].Item1, farmHouses[i].Item2, 6.8f, i + 1);
        BrHouse(new Vector3(62, 0, 58), -130f, 6.6f, 0);
        BrHouse(new Vector3(-26, 0, -76), 30f, 6.8f, 1);
        // plaza well + market stalls + lamps in village
        var wellP = new Vector3(7, TerrainHeight(7, 7), 7);
        CylS(wellP + Vector3.up * 0.55f, 2.6f, 1.1f, stone);
        CylS(wellP + Vector3.up * 0.95f, 2.1f, 0.15f, lakeWater);
        AddCapsuleCollider(wellP + Vector3.up * 0.6f, 1.35f, 1.3f, "WellCol");
        foreach (float px in new[] { -1.2f, 1.2f })
            CylS(wellP + new Vector3(px, 1.6f, 0), 0.16f, 3.2f, woodDark);
        BoxS(wellP + Vector3.up * 3.35f, new Vector3(3.4f, 0.16f, 2.4f),
            TexMat("roofBr", RoofTex(), Color.white, 1, 1), new Vector3(12f, 0, 0));
        foreach (var lp in new[] { new Vector3(-5.4f, 0, -20), new Vector3(5.4f, 0, 20),
                 new Vector3(-20, 0, 5.4f), new Vector3(20, 0, -5.4f),
                 new Vector3(-52, 0, 36), new Vector3(48, 0, 46) })
        {
            var lpp = new Vector3(lp.x, TerrainHeight(lp.x, lp.z), lp.z);
            SpawnPrefabSized("LampPost", lpp, Mathf.Atan2(-lp.x, -lp.z) * Mathf.Rad2Deg, 4.7f);
            AddCapsuleCollider(lpp + Vector3.up * 1.6f, 0.34f, 3.2f, "LampCol");
        }
        // bench by the well + street sign at the village crossroads
        var wellBenchP = new Vector3(10.5f, TerrainHeight(10.5f, 10.5f), 10.5f);
        var wbench = SpawnPrefab("Bench", wellBenchP,
            Quaternion.Euler(0, Mathf.Atan2(-10.5f, -10.5f) * Mathf.Rad2Deg, 0), Vector3.one);
        if (wbench != null)
        {
            MarkStatic(wbench);
            AddBoxCollider(wellBenchP + Vector3.up * 0.55f, new Vector3(2.1f, 1.1f, 0.85f),
                new Vector3(0, 45f, 0), "BenchCol");
        }
        var crossP = new Vector3(0, TerrainHeight(0, 0), 0);
        var csign = SpawnPrefab("StreetSign", crossP + new Vector3(4.5f, 0, 4.5f),
            Quaternion.Euler(0, 45f, 0), Vector3.one);
        if (csign != null)
        {
            MarkStatic(csign);
            AddCapsuleCollider(crossP + new Vector3(4.5f, 1.6f, 4.5f), 0.12f, 3.2f, "SignCol");
        }
        // crates / barrels / hay cover at POIs
        void Cover(Vector3 p, int i)
        {
            p.y = TerrainHeight(p.x, p.z);
            float rot = (i * 37) % 50 - 25;
            if (SpawnPrefabSized("Crate", p, rot, 1.3f) != null)
                AddBoxCollider(p + Vector3.up * 0.65f, new Vector3(1.3f, 1.3f, 1.3f),
                    new Vector3(0, rot, 0), "CrateCol");
            if (i % 2 == 0)
            {
                var bp = p + new Vector3(1.6f, 0, 0.7f);
                bp.y = TerrainHeight(bp.x, bp.z);
                SpawnPrefabSized("Barrel", bp, i * 40f, 1.1f);
                AddCapsuleCollider(bp + Vector3.up * 0.55f, 0.45f, 1.1f, "BarrelCol");
            }
        }
        var coverPts = new[] {
            new Vector3(-7, 0, -9), new Vector3(8, 0, 9), new Vector3(-21, 0, 8),
            new Vector3(21, 0, -8), new Vector3(-56, 0, 34), new Vector3(-64, 0, 42),
            new Vector3(52, 0, 48), new Vector3(58, 0, 55), new Vector3(40, 0, -30),
            new Vector3(-18, 0, -66), new Vector3(0, 0, -52), new Vector3(0, 0, 58),
            new Vector3(-72, 0, -30), new Vector3(74, 0, 18), new Vector3(-34, 0, 72) };
        for (int i = 0; i < coverPts.Length; i++) Cover(coverPts[i], i);
        var hay = Mat(new Color(0.88f, 0.74f, 0.36f), 1f);
        foreach (var hp in new[] { new Vector3(-54, 0, 40), new Vector3(-70, 0, 44),
                 new Vector3(30, 0, 66), new Vector3(-44, 0, -58) })
        {
            var hpp = new Vector3(hp.x, TerrainHeight(hp.x, hp.z), hp.z);
            CylS(hpp + Vector3.up * 0.85f, 1.7f, 1.3f, hay, new Vector3(0, 0, 90f));
            var hgo = new GameObject("HayCol"); hgo.transform.SetParent(mapRoot, false);
            hgo.transform.position = hpp + Vector3.up * 0.85f;
            hgo.AddComponent<SphereCollider>().radius = 0.85f;
        }
        // hilltop fort: sandbag walls + crates + flag
        var fort = new Vector3(55, TerrainHeight(55, 52), 52);
        var sandbag = Mat(new Color(0.62f, 0.58f, 0.44f), 1f);
        foreach (var (off, size) in new[] {
            (new Vector3(0, 0.55f, -6), new Vector3(13, 1.1f, 0.9f)),
            (new Vector3(0, 0.55f, 6), new Vector3(13, 1.1f, 0.9f)),
            (new Vector3(-6, 0.55f, 0), new Vector3(0.9f, 1.1f, 13)),
            (new Vector3(6, 0.55f, 0), new Vector3(0.9f, 1.1f, 13)) })
            BoxS(fort + off, size, sandbag, default, true);
        CylS(fort + Vector3.up * 3.4f, 0.14f, 6.8f, woodDark);
        BoxS(fort + new Vector3(0.95f, 6.1f, 0), new Vector3(1.9f, 1.1f, 0.08f),
            Mat(new Color(0.25f, 0.55f, 0.95f), 0.7f, 0f, new Color(0.1f, 0.3f, 0.7f) * 0.6f));
        BoxS(fort + new Vector3(0.95f, 5.55f, 0), new Vector3(1.9f, 0.55f, 0.08f),
            Mat(new Color(0.95f, 0.8f, 0.25f), 0.7f, 0f, new Color(0.6f, 0.45f, 0.08f) * 0.6f));
        // windmill landmark
        var wm = new Vector3(-20, TerrainHeight(-20, -70), -70);
        CylS(wm + Vector3.up * 4.2f, 3.4f, 8.4f, stone);
        SphS(wm + Vector3.up * 9.2f, new Vector3(3.6f, 2.4f, 3.6f),
            TexMat("roofBr2", RoofTex(), Color.white, 2, 1));
        AddCapsuleCollider(wm + Vector3.up * 3f, 1.8f, 6f, "WindmillCol");
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f + 24f;
            var dirv = Quaternion.Euler(0, 0, a) * Vector3.up;
            BoxS(wm + new Vector3(0, 8.6f, 2.0f) + dirv * 2.6f, new Vector3(0.9f, 5.2f, 0.1f),
                wood, new Vector3(0, 0, a));
        }
        // --- forest (bucket trees + colliders) + rocks + bushes ---
        var trunkMat = TexMat("barkBr", WoodTex(), new Color(0.62f, 0.52f, 0.42f), 1, 3);
        var leafMats = new[] {
            Mat(new Color(0.16f, 0.40f, 0.18f), 1f), Mat(new Color(0.24f, 0.50f, 0.22f), 1f),
            Mat(new Color(0.13f, 0.34f, 0.22f), 1f), Mat(new Color(0.36f, 0.56f, 0.26f), 1f) };
        var pineMat = Mat(new Color(0.12f, 0.36f, 0.22f), 1f);
        bool ClearOfPoi(Vector3 p)
        {
            if (Mathf.Abs(p.x) < 7f || Mathf.Abs(p.z) < 7f) return false;
            if (Vector2.Distance(new Vector2(p.x, p.z), Vector2.zero) < 38f) return false;
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(-58, 38)) < 26f) return false;
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(55, 52)) < 18f) return false;
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(48, -42)) < 27f) return false;
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(-20, -70)) < 14f) return false;
            return true;
        }
        int trees = 0, guard = 0;
        while (trees < 430 && guard++ < 6000)
        {
            var p = new Vector3(Random.Range(-108f, 108f), 0, Random.Range(-108f, 108f));
            if (!ClearOfPoi(p)) continue;
            p.y = TerrainHeight(p.x, p.z) - 0.15f;
            float sc = Random.Range(0.95f, 1.65f);
            bool pine = Random.value < 0.42f;
            if (trees % 9 == 0) // some detailed prefab trees near POIs
            {
                var tgo = SpawnPrefabSized(pine ? "PineTree" : "BroadTree", p,
                    Random.Range(0f, 360f), (pine ? 7.4f : 6.4f) * sc);
                if (tgo != null)
                {
                    AddCapsuleCollider(p + Vector3.up * 1.5f, 0.42f * sc, 3f, "TreeCol");
                    trees++; continue;
                }
            }
            float trunkH = (pine ? 2.8f : 2.4f) * sc;
            CylS(p + Vector3.up * trunkH / 2f, 0.46f * sc, trunkH, trunkMat,
                new Vector3(Random.Range(-2.5f, 2.5f), 0, Random.Range(-2.5f, 2.5f)));
            if (pine)
                for (int k = 0; k < 4; k++)
                {
                    float w = (3.6f - k * 0.8f) * sc;
                    SphS(p + Vector3.up * (trunkH + 0.6f * sc + k * 1.15f * sc),
                        new Vector3(w, 2.2f * sc, w), k % 2 == 0 ? pineMat : leafMats[2]);
                }
            else
            {
                var lm = leafMats[Random.Range(0, leafMats.Length)];
                SphS(p + Vector3.up * (trunkH + 1.6f * sc), new Vector3(3.8f, 3.2f, 3.8f) * sc, lm);
                SphS(p + new Vector3(1.2f * sc, trunkH + 2.4f * sc, 0.5f * sc),
                    new Vector3(2.6f, 2.3f, 2.6f) * sc, leafMats[Random.Range(0, leafMats.Length)]);
                SphS(p + new Vector3(-1.3f * sc, trunkH + 2.2f * sc, -0.6f * sc),
                    new Vector3(2.4f, 2.1f, 2.4f) * sc, lm);
            }
            AddCapsuleCollider(p + Vector3.up * 1.5f, 0.42f * sc, 3f, "TreeCol");
            trees++;
        }
        var rockMat = TexMat("rockBr", ConcreteTex(), new Color(0.72f, 0.71f, 0.69f), 1, 1);
        for (int i = 0; i < 110; i++)
        {
            var p = new Vector3(Random.Range(-106f, 106f), 0, Random.Range(-106f, 106f));
            if (Mathf.Abs(p.x) < 6f || Mathf.Abs(p.z) < 6f) continue;
            p.y = TerrainHeight(p.x, p.z);
            float sc = Random.Range(0.5f, 1.9f);
            SphS(p + Vector3.up * sc * 0.3f, new Vector3(sc, sc * 0.72f, sc * 0.85f), rockMat,
                new Vector3(Random.Range(-14f, 14f), Random.Range(0, 180f), Random.Range(-14f, 14f)));
            if (sc > 0.85f)
            {
                var rgo = new GameObject("RockCol"); rgo.transform.SetParent(mapRoot, false);
                rgo.transform.position = p + Vector3.up * sc * 0.28f;
                rgo.AddComponent<SphereCollider>().radius = sc * 0.44f;
            }
        }
        for (int i = 0; i < 220; i++)
        {
            var p = new Vector3(Random.Range(-106f, 106f), 0, Random.Range(-106f, 106f));
            if (Mathf.Abs(p.x) < 6f || Mathf.Abs(p.z) < 6f) continue;
            p.y = TerrainHeight(p.x, p.z);
            float sc = Random.Range(0.9f, 1.8f);
            SphS(p + Vector3.up * sc * 0.42f, new Vector3(sc, sc * 0.8f, sc), leafMats[i % leafMats.Length]);
            if (i % 2 == 0) AddCapsuleCollider(p + Vector3.up * 0.5f, sc * 0.34f, 1f, "BushCol");
        }
        // grass tufts + flowers
        var grassMatsBr = new[] {
            CardMat("grass_card", new Color(0.17f, 0.28f, 0.15f)),
            CardMat("grass_card", new Color(0.24f, 0.34f, 0.16f)),
            CardMat("grass_card", new Color(0.30f, 0.37f, 0.18f)),
            CardMat("grass_card", new Color(0.20f, 0.31f, 0.21f)) };
        for (int i = 0; i < 11000; i++)
        {
            var p = new Vector3(Random.Range(-108f, 108f), 0, Random.Range(-108f, 108f));
            if (Mathf.Abs(p.x) < 4.4f || Mathf.Abs(p.z) < 4.4f) continue;
            p.y = TerrainHeight(p.x, p.z);
            if (p.y < -0.8f) continue;
            GrassTuft(p, Random.Range(0.20f, 0.44f), grassMatsBr);
        }
        var flowerMats = new[] {
            Mat(new Color(0.92f, 0.42f, 0.6f), 0.7f), Mat(new Color(0.96f, 0.82f, 0.3f), 0.7f),
            Mat(new Color(0.92f, 0.92f, 0.88f), 0.7f) };
        for (int i = 0; i < 700; i++)
        {
            var p = new Vector3(Random.Range(-100f, 100f), 0, Random.Range(-100f, 100f));
            if (Mathf.Abs(p.x) < 5f || Mathf.Abs(p.z) < 5f) continue;
            p.y = TerrainHeight(p.x, p.z);
            SphS(p + Vector3.up * 0.28f, Vector3.one * Random.Range(0.15f, 0.26f), flowerMats[i % 3]);
        }
        BuildClouds(18, 64f, Color.white, 190f);
        SphS(new Vector3(-170, 120, -110), Vector3.one * 18f,
            Mat(new Color(1f, 0.94f, 0.78f), 1f, 0f, new Color(1f, 0.88f, 0.58f) * 2.2f));
        // perimeter walls
        foreach (var (pos, size) in new[] {
            (new Vector3(0, 14, -114f), new Vector3(232, 40, 2)), (new Vector3(0, 14, 114f), new Vector3(232, 40, 2)),
            (new Vector3(-114f, 14, 0), new Vector3(2, 40, 232)), (new Vector3(114f, 14, 0), new Vector3(2, 40, 232)) })
            AddBoxCollider(pos, size, default, "Bound");
        // --- loot: weapons / medkits / shield cells at POIs ---
        void Loot(Vector3 p, int kind)
        {
            p.y = TerrainHeight(p.x, p.z) + 0.85f;
            AddPickup(p, kind);
        }
        // kind 10+weaponIdx = weapon loot
        Loot(new Vector3(0, 0, -6), 11); Loot(new Vector3(-12, 0, 10), 12);
        Loot(new Vector3(13, 0, -10), 13); Loot(new Vector3(24, 0, 16), 11);
        Loot(new Vector3(-24, 0, -18), 14); Loot(new Vector3(4, 0, 24), 12);
        Loot(new Vector3(-58, 0, 38), 11); Loot(new Vector3(-64, 0, 36), 12);
        Loot(new Vector3(-52, 0, 44), 13);
        Loot(new Vector3(55, 0, 52), 14); Loot(new Vector3(58, 0, 49), 15);
        Loot(new Vector3(-20, 0, -64), 14); Loot(new Vector3(44, 0, -34), 13);
        Loot(new Vector3(0, 0, -58), 11); Loot(new Vector3(-80, 0, -60), 12);
        Loot(new Vector3(82, 0, 66), 11); Loot(new Vector3(-84, 0, 78), 13);
        Loot(new Vector3(70, 0, -78), 10);
        foreach (var p in new[] {
            new Vector3(6, 0, -14), new Vector3(-18, 0, 4), new Vector3(18, 0, 20),
            new Vector3(-60, 0, 30), new Vector3(50, 0, 56), new Vector3(-14, 0, -60),
            new Vector3(38, 0, -28), new Vector3(0, 0, 44), new Vector3(-44, 0, 66),
            new Vector3(66, 0, -20) }) Loot(p, 0);
        foreach (var p in new[] {
            new Vector3(-6, 0, 14), new Vector3(20, 0, -18), new Vector3(-26, 0, -26),
            new Vector3(-54, 0, 42), new Vector3(60, 0, 54), new Vector3(-24, 0, -74),
            new Vector3(52, 0, -36), new Vector3(-38, 0, -20), new Vector3(30, 0, 78),
            new Vector3(-78, 0, 10) }) Loot(p, 1);
        // spawns + waypoints
        var spawnPts = new[] {
            new Vector3(-90, 0, -90), new Vector3(90, 0, -90), new Vector3(-90, 0, 90),
            new Vector3(90, 0, 90), new Vector3(0, 0, -96), new Vector3(0, 0, 96),
            new Vector3(-96, 0, 0), new Vector3(96, 0, 0), new Vector3(-58, 0, 24),
            new Vector3(66, 0, 40), new Vector3(-34, 0, -84), new Vector3(34, 0, 84),
            new Vector3(-84, 0, -34), new Vector3(84, 0, 34), new Vector3(-44, 0, 84),
            new Vector3(44, 0, -84), new Vector3(-20, 0, 44), new Vector3(20, 0, -44),
            new Vector3(-70, 0, 70), new Vector3(70, 0, -70), new Vector3(12, 0, -70),
            new Vector3(-12, 0, 70), new Vector3(78, 0, -8), new Vector3(-78, 0, 8) };
        foreach (var sp in spawnPts)
            spawns.Add(new Vector3(sp.x, TerrainHeight(sp.x, sp.z) + 0.25f, sp.z));
        var wpPts = new[] {
            new Vector3(0, 0, 0), new Vector3(-58, 0, 38), new Vector3(55, 0, 52),
            new Vector3(-20, 0, -70), new Vector3(40, 0, -30), new Vector3(0, 0, -58),
            new Vector3(0, 0, 58), new Vector3(-58, 0, 0), new Vector3(58, 0, 0),
            new Vector3(-70, 0, -60), new Vector3(70, 0, 70), new Vector3(-70, 0, 70),
            new Vector3(70, 0, -70), new Vector3(-30, 0, 30), new Vector3(30, 0, -30),
            new Vector3(30, 0, 30), new Vector3(-30, 0, -30) };
        foreach (var wp in wpPts)
            waypoints.Add(new Vector3(wp.x, TerrainHeight(wp.x, wp.z), wp.z));
        Debug.Log($"ARENA_BR_OK trees={trees} loot={pickups.Count}");
    }

}
