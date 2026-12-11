// HUD (hud lane): scripts/hud.gd (main), the in-match HUD, laid out by HudLayout (the player's saved layout, the HUD
// editor's): the arena's calls (IHud) and its state, the frame's work (_process), the touch controls (HUD.Touch.cs:
// the floating stick, the look area, FIRE, SCOPE, JUMP, CROUCH, PRONE, SPRINT, the items, RELOAD, SWITCH, free look,
// CHANGE GUN, the gear, the weapon panel) through the TouchRouter, and their drawing (HUD.Draw.cs) on a Canvas2D.
// This port's first step: the layout, the controls and the weapon panel. The rest of hud.gd's drawing (crosshair,
// scope, hit feedback and damage numbers, HP block, kill feed, score bar, minimap, prep, break, result and round
// bands, banners, cards, tips) and its layers (hud_panels.gd, hud_team.gd, hud_net.gd, hud_hits.gd) come next: their
// state is kept here already, as the arena sets it.
// The frame as Godot's: the fingers in the frame's input phase (InputPhase: before the physics ticks, as _input),
// then Update (_process: the stick's move_dir and sprint for the next tick, the timers, a redraw).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD : MonoBehaviour, IHud
    {
        // ------------------------------------------------------------------ hud.gd's constants

        public static readonly string[] BUTTONS =
        {
            "fire_r", "fire_l", "scope", "jump", "crouch", "prone", "sprint", "medkit", "wall", "grenade", "freelook",
            "reload", "swap", "repick", "settings",
        };
        static readonly Dictionary<string, string> GLYPHS = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["fire_r"] = "v_fire", ["fire_l"] = "v_fire", ["scope"] = "v_scope", ["jump"] = "stance_jump",
            ["crouch"] = "stance_crouch", ["prone"] = "stance_prone", ["sprint"] = "stance_sprint", ["medkit"] = "v_medkit",
            ["wall"] = "v_wall", ["grenade"] = "item_grenade", ["settings"] = "v_settings", ["freelook"] = "v_eye",
            ["reload"] = "v_mag", ["swap"] = "v_fist", ["repick"] = "v_change_gun",
        };
        static readonly Dictionary<string, string> GLYPH_FALLBACK = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["prone"] = "v_prone", ["sprint"] = "v_sprint", ["jump"] = "v_chevron",
        };
        static readonly Dictionary<string, double> GLYPH_SCALE = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["fire_r"] = 0.54, ["fire_l"] = 0.54, ["scope"] = 0.58, ["jump"] = 0.72, ["crouch"] = 0.72, ["prone"] = 0.84,
            ["sprint"] = 0.72, ["medkit"] = 0.52, ["wall"] = 0.54, ["grenade"] = 0.62, ["settings"] = 0.56,
            ["freelook"] = 0.56, ["reload"] = 0.4, ["swap"] = 0.5, ["repick"] = 0.78,
        };
        /// (and every gun's own icon, HudKit.Icons())
        public static readonly string[] EXTRA_ICONS =
        {
            "v_fist", "v_mag", "v_headshot", "v_helmet", "v_vest", "v_zone", "badge_elim", "v_tick", "v_scope_on", "v_skull",
            "v_splat",
        };
        public const int LEFT_FIRE_OFF = 2;          // setting left_fire: 0 always, 1 while aiming, 2 off
        public const double FEED_LIFE = 6.0;
        public const double ROUND_BANNER_TIME = 1.9;
        public const double KILL_BANNER_TIME = 2.3;
        public const double KILL_X_TIME = 0.9;
        /// The weapon panel's magazine bar turns orange from this share of a magazine down.
        public const double LOW_MAG = 0.5;
        public static readonly Color AMMO_LOW = new Color(0.933f, 0.671f, 0.314f);
        public const double SPRINT_PUSH = 1.0;       // joystick deflection (in ring radii) that counts as past the ring
        public const double SPRINT_HOLD = 0.12;      // seconds past the ring before the sprint locks
        public const double JOY_ZONE_X = 0.4;        // floating joystick: the left 40 % of the screen
        public const double FIRE_TRAVEL = 1.25;      // how far a held FIRE button follows the finger (x its radius)
        public const double FIRE_HALO = 0.42;        // FIRE's dotted ring past its disc (x its radius; HudDraw.FIRE_HALO - 1)
        public const double FIRE_GROW = HudDraw.FIRE_BAND;   // FIRE held: its disc drawn this much larger
        public const double FIRE_GROW_S = 0.08;      // ... eased in over this long, and back as long on release
        public const double FEED_LIFE_SOLO = 3.5;    // the 1 vs 1's lines stay a short while (team lines FEED_LIFE)
        /// An opponent who went down by itself: what out_banner says took them out.
        static readonly Dictionary<string, string> OUT_LINES = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["zone"] = "CAUGHT IN THE ZONE", ["fall"] = "DOWN FROM A FALL", ["self"] = "HIT BY THEIR OWN FRAG",
        };
        /// hud_hits.gd KILL_T: the kill's marker at the crosshair.
        const double KILL_MARK_T = 0.5;

        // ------------------------------------------------------------------ state

        HudPlayer player;
        IArenaView arena;
        GDict layout = new GDict();
        GameState game;
        bool editorMode;
        string selectedId = "";
        Rect editorPanel;
        bool matchOver;
        double tipsTime;
        int feedLines = 3;
        bool visible = true;
        Vector2 size = new Vector2(UiRoot.VIEWPORT_WIDTH, UiRoot.VIEWPORT_HEIGHT);

        TouchRouter router;
        UIDocument doc;
        Canvas2D canvas;
        Action onInput;

        double time;
        double fireK;                    // FIRE's growth: 0 at rest .. 1 held (fire_scale)
        double killMarkT;
        Vector3 killXPos;
        double killXT;

        /// _center: the arena's words over the middle of the screen.
        public struct CenterText
        {
            public string Text, Sub;
            public double T, Dur;
            public Color Col;
            public int Size;
        }

        /// _round_banner: ROUND n and the area.
        public struct RoundBand
        {
            public double T;
            public int Round;
            public string Area, Sub;
        }

        /// _break: the break between rounds on screen (show_break); Age in s.
        public struct BreakState
        {
            public bool On;
            public double Age;
            public string Title, Area, Sub;
            public int Mine, Theirs, Won, Round;
        }

        /// _result: the match's end on the result band (show_result); Age in s, below 0 before it shows.
        public struct ResultState
        {
            public bool On;
            public double Age;
            public string Title, Sub;
        }

        /// _kill_banner: the elimination badge, the KNOCKED plate or an out_banner's plate.
        public struct KillBadge
        {
            public double T;
            public string Name, Cause, By, Word;
            public bool Head, Knock;
        }

        CenterText center = new CenterText { Text = "", Sub = "", Dur = 1.0, Col = Color.white, Size = 96 };
        RoundBand roundBanner = new RoundBand { Round = 1, Area = "", Sub = "" };
        BreakState breakState;
        ResultState result;
        KillBadge killBanner = new KillBadge { Name = "", Cause = "", By = "", Word = "" };
        int streakRound = -1, streakN;

        /// One line of the kill feed (add_kill_feed's dictionary).
        public sealed class FeedLine
        {
            public string Killer, Victim, Weapon, Icon, Verb;
            public bool Head, Mine, Team, KillerAlly, VictimAlly;
            public double T, Life;
        }

        readonly List<FeedLine> killFeed = new List<FeedLine>(4);

        // HudPanels' weapon pick and scoreboard, as far as the arena's calls go (the panels' drawing and taps come next)
        bool pickOpen, pickDone, boardOpen;
        string pickChoice = "", pickWatch = "";
        double pickLeft, pickTotal;
        Action<string> pickCallback;
        readonly List<string> pickOptions = new List<string>(16);
        readonly HashSet<string> pickCooldown = new HashSet<string>(StringComparer.Ordinal);

        // ------------------------------------------------------------------ making it

        /// The match's HUD under `parent` (arena.gd: the HUD layer): fingers from `source` (the screen's, and the mouse
        /// as one more as Godot's emulate_touch_from_mouse, when null), drawn on its own UI document unless `withCanvas`
        /// is false (the EditMode tests: no fonts, nothing drawn), with `fonts` (the app's registered IUiFonts when
        /// null, as every scene's UI).
        public static HUD Create(Transform parent, ITouchSource source = null, bool withCanvas = true, IUiFonts fonts = null)
        {
            var go = new GameObject("HUD");
            if (parent != null)
                go.transform.SetParent(parent, false);
            var hud = go.AddComponent<HUD>();
            hud.Init(source ?? new PointerTouchSource(), withCanvas, fonts);
            return hud;
        }

        // hud.gd _ready
        void Init(ITouchSource source, bool withCanvas, IUiFonts fonts)
        {
            router = new TouchRouter(source);
            router.Add(this);
            if (layout.IsEmpty())
                ReloadLayout();
            if (!withCanvas)
                return;
            var icons = new List<string>(GLYPHS.Values);
            icons.AddRange(GLYPH_FALLBACK.Values);
            icons.AddRange(EXTRA_ICONS);
            icons.AddRange(HudKit.Icons());
            HudDraw.PreloadIcons(icons);
            doc = UiRoot.Create(this, fonts, "HUD UI");
            canvas = new Canvas2D(fonts) { name = "Hud" };
            canvas.Draw += DrawOn;
            doc.rootVisualElement.Add(canvas);
            canvas.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            size = ScreenCanvas();
            UpdateSafeArea();
        }

        // The fingers in the frame's input phase (one delegate for the HUD's life).
        void OnEnable()
        {
            onInput ??= HandInput;
            InputPhase.Add(onInput);
        }

        void OnDisable()
        {
            InputPhase.Remove(onInput);
        }

        void OnDestroy()
        {
            router?.Dispose();
            router = null;
        }

        void HandInput()
        {
            if (router != null)
                PollTouches(CanvasSpace.OfScreen(Screen.width, Screen.height));
        }

        void Update()
        {
            Process(Time.deltaTime, Time.timeScale);
        }

        static Vector2 ScreenCanvas() => UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height));

        // ------------------------------------------------------------------ what it is drawn on and reads

        /// The fingers' router (the HUD is its last handler: HudNet and HudTeam go first).
        public TouchRouter Router => router;

        /// The HUD's size in canvas units (hud.gd size): the screen's canvas, set by the tests.
        public Vector2 Size
        {
            get => size;
            set => size = value;
        }

        /// is_visible_in_tree(): a hidden HUD (under the in-match menu, the results) draws nothing and takes no finger.
        public bool Visible
        {
            get => visible;
            set
            {
                visible = value;
                if (canvas != null)
                    canvas.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// The game's state the HUD reads (game.gd: the settings, the saved layout): the registered one when not set.
        public GameState Game
        {
            get => game ?? (Services.TryGet<GameState>(out var g) ? g : null);
            set => game = value;
        }

        /// The player bound (null before Bind).
        public HudPlayer Player => player;

        static bool TryGetSetting(GameState game, string key, out object value)
        {
            // game.gd's settings hold every DEFAULT_SETTINGS key: hud.gd's own fallbacks are for the rest.
            if (game != null && game.Settings.TryGetValue(key, out value))
                return true;
            return GameState.FIXED_SETTINGS.TryGetValue(key, out value) || GameState.DEFAULT_SETTINGS.TryGetValue(key, out value);
        }

        /// bool(Game.settings.get(key, fallback))
        bool SettingOn(string key, bool fallback) => TryGetSetting(Game, key, out object v) ? GV.Truthy(v) : fallback;

        /// int(Game.settings.get(key, fallback))
        long SettingInt(string key, long fallback) => TryGetSetting(Game, key, out object v) ? GV.Int(v) : fallback;

        // ------------------------------------------------------------------ arena -> HUD (IHud)

        public event Action PausePressed;

        public bool MatchOver
        {
            get => matchOver;
            set => matchOver = value;
        }

        public float TipsTime
        {
            get => (float)tipsTime;
            set => tipsTime = value;
        }

        /// Lines the kill feed keeps: three in DUO / SQUAD (and a HUD never bound), two in the 1 vs 1.
        public int FeedLines
        {
            get => feedLines;
            set => feedLines = value;
        }

        public bool EditorMode
        {
            get => editorMode;
            set => editorMode = value;
        }

        public string SelectedId
        {
            get => selectedId;
            set => selectedId = value ?? "";
        }

        /// The widgets' places (HudLayout.resolve's dictionary); the HUD editor edits it in place.
        public GDict Layout
        {
            get => layout;
            set => layout = value ?? new GDict();
        }

        /// The HUD editor's own panel (HudEditor keeps it up to date): widget labels keep off it.
        public Rect EditorPanel
        {
            get => editorPanel;
            set => editorPanel = value;
        }

        /// hud.gd reload_layout(): the player's saved layout (HudLayout.current()).
        public void ReloadLayout()
        {
            GameState g = Game;
            layout = HudLayout.Current(g != null ? g.HudLayout : new GDict());
        }

        /// hud.gd bind(p, a): the player and the arena the HUD shows and drives. (The hits, the damage, HudNet and
        /// HudTeam come with the feedback and the layers.)
        public void Bind(IPlayerControls p, IArenaView a)
        {
            player = p != null ? new HudPlayer(p) : null;
            arena = a;
            feedLines = HasTeam ? 3 : 2;
        }

        /// DUO / SQUAD's team layer (HudTeam): none until the team modes come.
        bool HasTeam => false;

        /// hud.gd show_center: during the prep the HUD draws its own block, so the arena's words are not repeated on it.
        public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "")
        {
            if (arena != null && arena.Phase == 0)
                return;
            center = new CenterText
            {
                Text = text ?? "", Sub = sub ?? "", T = seconds, Dur = Math.Max(seconds, 0.01), Col = color ?? Color.white,
                Size = fsize,
            };
        }

        public void ShowRoundBanner(int roundIndex, string area, string sub = "")
        {
            roundBanner = new RoundBand { T = ROUND_BANNER_TIME, Round = roundIndex, Area = area ?? "", Sub = sub ?? "" };
        }

        public void SkipRoundBanner()
        {
            roundBanner.T = 0.0;
        }

        public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "")
        {
            breakState = new BreakState
            {
                On = true, Age = 0.0, Title = title ?? "", Mine = mine, Theirs = theirs, Won = won, Round = nextRound,
                Area = area ?? "", Sub = sub ?? "",
            };
            roundBanner.T = 0.0;
        }

        /// The step of the break on screen ("" outside one): "beat", "result", "score", "band".
        public string BreakStep()
        {
            if (!breakState.On || arena == null || arena.Phase != 3)
                return "";
            string step = RoundRules.BreakStep(breakState.Age);
            return step == "done" ? "band" : step;
        }

        /// A score plate's number now: the old score until the break's tick, then the new one.
        public int BreakScore(bool mine)
        {
            if (!breakState.On)
                return 0;
            int after = mine ? breakState.Mine : breakState.Theirs;
            bool gained = breakState.Won == (mine ? 1 : -1);
            return (int)RoundRules.BreakScore(breakState.Age, gained ? after - 1 : after, after);
        }

        /// hud.gd show_result(title, sub, delay): `delay` -1 is RoundRules.BREAK_RESULT_AT (hud.gd's default).
        public void ShowResult(string title, string sub = "", float delay = -1f)
        {
            double d = delay == -1f ? RoundRules.BREAK_RESULT_AT : delay;
            result = new ResultState { On = true, Age = -Math.Max(d, 0.0), Title = title ?? "", Sub = sub ?? "" };
        }

        public string ResultTitle() => result.On && result.Age >= 0.0 ? result.Title : "";

        public bool ResultWon() => result.On && result.Title.StartsWith("VICTORY", StringComparison.Ordinal);

        /// Whether the controls and the weapon panel are drawn: through the fight; in the break for a player still
        /// standing, and for everyone from the next round's band; never at the match's end.
        public bool ControlsShown()
        {
            if (!matchOver)
                return true;
            if (player == null || ResultTitle() != "")
                return false;
            string step = BreakStep();
            if (step == "")
                return false;
            return player.Alive || step == "band";
        }

        /// The weapon pick (HudPanels.open_pick): the choice, and on_pick once when the time is up. (Its panel, its
        /// taps and SELECT come with the panels.)
        public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
            IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null)
        {
            OpenPick(options, preselect, seconds, onPick, cooldown, "");
        }

        public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
            IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null)
        {
            OpenPick(options, "", seconds, null, cooldown, string.IsNullOrEmpty(picker) ? "THE OTHER PLAYER" : picker);
        }

        void OpenPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
            IReadOnlyDictionary<string, int> cooldown, string watch)
        {
            pickOptions.Clear();
            if (options != null)
                pickOptions.AddRange(options);
            if (pickOptions.Count == 0)
                pickOptions.Add(HudKit.DEFAULT_PICK);
            pickCooldown.Clear();
            if (cooldown != null)
                foreach (var e in cooldown)
                    pickCooldown.Add(e.Key);
            pickWatch = watch;
            preselect ??= "";
            pickChoice = pickOptions.Contains(preselect) && !pickCooldown.Contains(preselect) ? preselect : pickOptions[0];
            if (pickCooldown.Contains(pickChoice))
            {
                foreach (string o in pickOptions)
                {
                    if (!pickCooldown.Contains(o))
                    {
                        pickChoice = o;
                        break;
                    }
                }
            }
            if (watch != "")
                pickChoice = "";
            pickTotal = Math.Max(seconds, 0.1);
            pickLeft = pickTotal;
            pickCallback = watch != "" ? null : onPick;
            pickDone = watch != "";
            pickOpen = true;
            boardOpen = false;
        }

        public void CloseWeaponPick()
        {
            pickDone = true;
            pickCallback = null;
            pickOpen = false;
            pickWatch = "";
        }

        bool PickWatching => pickOpen && pickWatch != "";

        // HudPanels.finish_pick: on_pick once, with the choice.
        void FinishPick()
        {
            if (pickDone)
                return;
            pickDone = true;
            pickOpen = false;
            var cb = pickCallback;
            pickCallback = null;
            cb?.Invoke(pickChoice);
        }

        /// The weapon panel while the round's gun is being picked: "" when it is not, "picking" while the other side
        /// picks (or nothing is chosen yet), else the gun this player's open pick has chosen.
        public string WeaponPicking()
        {
            if (player == null || editorMode || !player.AwaitingPick)
                return "";
            if (pickOpen && !PickWatching && HudKit.Has(pickChoice))
                return pickChoice;
            return "picking";
        }

        /// verb: what the line says instead of ELIMINATED / HEADSHOT ("LEFT": killer is then the one who left).
        public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine,
            string verb = "")
        {
            double life = feedLines > 2 ? FEED_LIFE : FEED_LIFE_SOLO;
            killFeed.Insert(0, new FeedLine
            {
                Killer = killer ?? "", Victim = victim ?? "", Weapon = weaponName ?? "", Icon = weaponIcon ?? "",
                Head = headshot, Mine = mine, T = life, Life = life, Verb = verb ?? "",
            });
            while (killFeed.Count > feedLines)
                killFeed.RemoveAt(killFeed.Count - 1);
        }

        /// DUO / SQUAD: a kill feed line with each side in its colour.
        public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName,
            string weaponIcon, bool headshot, bool mine, string verb = "")
        {
            if (verb == "REVIVED" || verb == "LEFT")
                weaponName = "";
            AddKillFeed(killer, victim, weaponName, weaponIcon, headshot, mine, verb);
            if (killFeed.Count == 0)
                return;
            FeedLine k = killFeed[0];
            k.Team = true;
            k.KillerAlly = killerAlly;
            k.VictimAlly = victimAlly;
        }

        /// The kill feed's lines now, newest first.
        public IReadOnlyList<FeedLine> KillFeed => killFeed;

        public void KnockBanner(string victimName)
        {
            SetKillBanner(KILL_BANNER_TIME * 0.8, victimName, false, "", true, "", "");
        }

        public void KillBanner(string victimName, bool headshot)
        {
            int r = arena != null ? arena.RoundIndex : 0;
            streakN = streakRound == r ? streakN + 1 : 1;
            streakRound = r;
            if (SettingOn("kill_badges", true))
                SetKillBanner(KILL_BANNER_TIME, victimName, headshot, "", false, player != null ? player.Controls.Fighter?.DisplayName ?? "" : "",
                    StreakWord(streakN, HasTeam, headshot));
        }

        /// The badge's word for the player's `n`th kill this round: DOUBLE / TRIPLE in DUO / SQUAD, else HEADSHOT or
        /// ELIMINATED.
        public static string StreakWord(int n, bool teams, bool headshot)
        {
            if (teams && n >= 3)
                return "TRIPLE";
            if (teams && n == 2)
                return "DOUBLE";
            return headshot ? "HEADSHOT" : "ELIMINATED";
        }

        public void OutBanner(string victimName, string cause)
        {
            if (cause != null && OUT_LINES.ContainsKey(cause))
                SetKillBanner(KILL_BANNER_TIME, victimName, false, cause, false, "", "");
        }

        void SetKillBanner(double t, string name, bool head, string cause, bool knock, string by, string word)
        {
            killBanner = new KillBadge { T = t, Name = name ?? "", Head = head, Cause = cause, Knock = knock, By = by, Word = word };
        }

        /// What the banner in the elimination badge's place shows now: "", "knock", "kill" or an out_banner's cause.
        public string BannerKind()
        {
            if (killBanner.T <= 0.0)
                return "";
            if (killBanner.Knock)
                return "knock";
            return killBanner.Cause != "" ? killBanner.Cause : "kill";
        }

        /// The player's own kill: the red X there and the kill's marker. (Its sound and buzz come with the feedback.)
        public void ConfirmKill(Vector3 pos)
        {
            killXPos = pos;
            killXT = KILL_X_TIME;
            killMarkT = KILL_MARK_T;
        }

        // The minimap's marks, the gunshot alerts and the damage directions come with the minimap and the feedback.
        public void Reveal(IFighterView f, float seconds = 2.5f)
        {
        }

        public void ShotHeard(IFighterView f)
        {
        }

        public void GunAlert(IFighterView f)
        {
        }

        public void Footstep(IFighterView f)
        {
        }

        public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker)
        {
        }

        /// Whether a world point is in the player's view now (in front of the camera, inside the screen).
        public bool OnScreen(Vector3 p)
        {
            Camera cam = player?.Camera;
            if (cam == null || !cam.isActiveAndEnabled)
                return false;
            Vector3 sp = cam.WorldToScreenPoint(p);
            if (sp.z < cam.nearClipPlane)
                return false;     // Camera3D.is_position_behind
            return sp.x >= 0f && sp.y >= 0f && sp.x < cam.pixelWidth && sp.y < cam.pixelHeight;
        }

        /// How much larger FIRE is drawn now: 1 at rest, FIRE_GROW while held, eased between.
        public float FireScale() => (float)FireGrowth();

        /// What the hit marker shows now: "kill", "head", "body" or "". (A hit's own marker, "head" and "body", comes
        /// with the hit feedback: HudHits and the player's hit_landed.)
        public string HitKind() => killMarkT > 0.0 ? "kill" : "";

        /// Area of the duel score bar at the top (a tap: the scoreboard).
        public Rect ScoreRect()
        {
            GRect2 r = ScoreRectG();
            return new Rect(r.position.x, r.position.y, r.size.x, r.size.y);
        }

        GRect2 ScoreRectG()
        {
            double u = HudLayout.Unit(Vs);
            return new GRect2((float)(size.x * 0.5 - 0.33 * u), 0f, (float)(0.66 * u), (float)(0.09 * u));
        }

        // The SPECTATING card's ADD FRIEND comes with the team layer and the cloud's friends.
        public string SpectateFriendState(IFighterView who) => "";

        public bool SpectateAddFriend() => false;

        /// What the HUD shows now (the checks read it; drawn with the rest of hud.gd's drawing).
        public CenterText Center => center;
        public RoundBand RoundBanner => roundBanner;
        public BreakState Break => breakState;
        public ResultState Result => result;
        public KillBadge Badge => killBanner;
        /// The red X of the player's last kill: where, and how long it stays.
        public Vector3 KillXPos => killXPos;
        public double KillXTime => killXT;

        /// The scoreboard is open (HudPanels.board_open; drawn with the panels).
        public bool BoardOpen => boardOpen;

        /// The weapon pick is open (HudPanels.pick_open) and what it has chosen.
        public bool PickOpen => pickOpen;
        public string PickChoice => pickChoice;

        // ------------------------------------------------------------------ the frame

        /// hud.gd _process(delta): the stick's move and sprint, the press highlights, FIRE's growth, the timers.
        /// `timeScale`: Engine.time_scale (Time.timeScale), which the HUD's own clock does not follow.
        public void Process(float delta, float timeScale = 1f)
        {
            double real = delta / Math.Max(timeScale, 0.01);
            if (canvas != null)
                size = ScreenCanvas();
            if (Math.Floor(time + real) != Math.Floor(time))
                UpdateSafeArea();
            time += real;
            if (editorMode)
            {
                canvas?.QueueRedraw();
                return;
            }
            if (player != null)
                UpdateMovement(delta);
            TickPressed(real);
            fireK = GMath.MoveToward(fireK, heldFireR ? 1.0 : 0.0, real / FIRE_GROW_S);
            killXT = Math.Max(killXT - real, 0.0);
            killMarkT = Math.Max(killMarkT - real, 0.0);
            center.T = Math.Max(center.T - real, 0.0);
            roundBanner.T = Math.Max(roundBanner.T - real, 0.0);
            if (breakState.On)
            {
                breakState.Age += real;
                if (arena == null || arena.Phase != 3)
                    breakState = default;      // (the prep began: the host's "round" may end it early)
            }
            if (result.On)
                result.Age += real;
            killBanner.T = Math.Max(killBanner.T - real, 0.0);
            tipsTime = Math.Max(tipsTime - real, 0.0);
            for (int i = killFeed.Count - 1; i >= 0; i--)
            {
                killFeed[i].T -= real;
                if (killFeed[i].T <= 0.0)
                    killFeed.RemoveAt(i);
            }
            // HudPanels.tick: the pick's timer runs on the game's time
            if (pickOpen && !pickDone)
            {
                pickLeft -= delta;
                if (pickLeft <= 0.0)
                {
                    pickLeft = 0.0;
                    FinishPick();
                }
            }
            else if (PickWatching)
            {
                pickLeft = Math.Max(pickLeft - delta, 0.0);
            }
            if (PickWatching && arena != null && (!string.IsNullOrEmpty(arena.PickedWeapon) || arena.Phase != 0))
                CloseWeaponPick();             // the pick watched arrived (or the prep is over)
            canvas?.QueueRedraw();
        }

        /// Keeps HudLayout.Inset at the screen's camera cutout (checked again every second: turning the phone over moves
        /// the cutout to the other side without a size change). Without a canvas (the tests) it is left alone.
        void UpdateSafeArea()
        {
            if (canvas == null)
                return;
            Vector2 m = UiKit.SafeMargins(canvas);
            var g = new GVec2(m.x, m.y);
            if (g != HudLayout.Inset)
                HudLayout.Inset = g;
        }

        // ------------------------------------------------------------------ helpers

        GVec2 Vs => new GVec2(size.x, size.y);

        GDict W(string id) => layout.Get(id) as GDict ?? (GDict)HudLayout.DEFAULTS[id];

        static double Opacity(GDict w) => GV.Float(w.Get("o", 1.0));

        static Vector2 V(GVec2 g) => new Vector2(g.x, g.y);

        static GVec2 G(Vector2 v) => new GVec2(v.x, v.y);

        static Rect R(GRect2 r) => new Rect(r.position.x, r.position.y, r.size.x, r.size.y);

        static GVec2 End(GRect2 r) => r.position + r.size;

        static GVec2 Mid(GRect2 r) => r.position + r.size * 0.5f;

        /// Color(col, a): `col` with its alpha replaced.
        static Color A(Color col, double a) => new Color(col.r, col.g, col.b, (float)a);
    }
}
