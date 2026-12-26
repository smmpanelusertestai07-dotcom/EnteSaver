// HUD (hud lane): scripts/hud.gd (main), the in-match HUD, laid out by HudLayout (the player's saved layout, the HUD
// editor's): the arena's calls (IHud) and its state, the frame's work (_process), the touch controls (HUD.Touch.cs:
// the floating stick, the look area, FIRE, SCOPE, JUMP, CROUCH, PRONE, SPRINT, the items, RELOAD, SWITCH, free look,
// CHANGE GUN, the gear, the weapon panel) through the TouchRouter, and their drawing (HUD.Draw.cs) on a Canvas2D.
// What changes by itself has a canvas of its own (HUD.Draw.cs' Parts), each painted only when its drawing changed.
// The hits and the match's marks (HUD.Hits.cs, hud_hits.gd's fixed look), the info widgets (HUD.Info.cs: crosshair,
// scope, hit marker, damage numbers, HP block, kill feed, score bar, prep, break, result and round bands, banners,
// cards, tips) and the minimap (HudMinimap.cs) draw over the controls as hud.gd's _draw; over them DUO / SQUAD's layer
// (HudTeam.cs: hud_team.gd), the online layer (HudNet.cs: hud_net.gd, nothing offline) and the weapon pick and the
// scoreboard (HudPanels.cs: hud_panels.gd), each on its own canvas; in the HUD editor its preview (HUD.Draw.cs).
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
            ["jump"] = "v_chevron",
        };
        static readonly Dictionary<string, double> GLYPH_SCALE = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["fire_r"] = 0.72, ["fire_l"] = 0.72, ["scope"] = 0.58, ["jump"] = 0.72, ["crouch"] = 0.72, ["prone"] = 0.84,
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
        /// A line of the feed in DUO / SQUAD, and one of the player's own: what he did himself, or who beat him.
        public const double FEED_LIFE = 3.5, FEED_LIFE_MINE = 5.0;
        public const double ROUND_BANNER_TIME = 1.9;
        public const double KILL_BANNER_TIME = 2.3;
        public const double KILL_X_TIME = 0.45;
        /// The weapon panel's rounds are marigold from this share of a magazine down.
        public const double LOW_MAG = 0.25;
        public const double SPRINT_PUSH = 1.0;       // joystick deflection (in ring radii) that counts as past the ring
        public const double SPRINT_HOLD = 0.12;      // seconds past the ring before the sprint locks
        public const double JOY_ZONE_X = 0.4;        // floating joystick: the left 40 % of the screen
        public const double FIRE_TRAVEL = 1.25;      // how far a held FIRE button follows the finger (x its radius)
        public const double FIRE_HALO = 0.42;        // FIRE's drag area past its disc (x its radius; HudDraw.FIRE_HALO - 1)
        public const double FIRE_GROW = HudDraw.FIRE_BAND;   // FIRE held: its disc drawn this much larger
        public const double FIRE_GROW_S = 0.08;      // ... eased in over this long, and back as long on release
        public const double FEED_LIFE_SOLO = 3.5;    // the 1 vs 1's lines stay a short while (team lines FEED_LIFE)
        public static readonly double[] FEED_Y = { 0.822, 0.779, 0.736 };   // DUO / SQUAD: over the medkit's and the frag's buttons
        public const double FEED_Y_SOLO = 0.767;     // the 1 vs 1's line: the reference's place, over the bottom row
        public const double FEED_Y_SOLO2 = 0.80;     // ... and a second line at the same time stacks under it
        public const string FEED_FONT = "semi", FEED_VERB_FONT = "bold";      // the names' weight, and the verb's between them: it is read first
        static readonly Dictionary<string, Color> FEED_VERB_COLORS = new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            ["KNOCKED"] = UiKit.TEXT, ["REVIVED"] = new Color(0.45f, 0.9f, 0.5f),
            ["LEFT"] = new Color(0.7f, 0.72f, 0.76f),
        };
        /// hud_team.gd's text colours: the player's team, the other team.
        public static readonly Color BLUE_TEXT = new Color(0.55f, 0.82f, 1.0f);
        public static readonly Color ORANGE_TEXT = new Color(1.0f, 0.68f, 0.45f);
        /// hud_team.gd's KNOCKED red and OUT / LEFT grey.
        public static readonly Color KNOCK_RED = new Color(0.95f, 0.24f, 0.2f);
        public static readonly Color OUT_GREY = new Color(0.55f, 0.56f, 0.6f);
        /// The same two as letters on a dark plate, where the marks' own tones are too dark to be read.
        public static readonly Color KNOCK_WORD = new Color(1.0f, 0.62f, 0.56f);
        public static readonly Color OUT_WORD = new Color(0.74f, 0.75f, 0.79f);
        /// An opponent who went down by itself: what out_banner says took them out.
        static readonly Dictionary<string, string> OUT_LINES = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["zone"] = "TAKEN BY THE FLOOD", ["fall"] = "DOWN FROM A FALL", ["self"] = "HIT BY THEIR OWN FRAG",
        };
        static readonly Dictionary<string, string> OUT_ICONS = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["zone"] = "v_zone", ["fall"] = "v_skull", ["self"] = "item_grenade",
        };

        // ------------------------------------------------------------------ state

        HudPlayer player;
        IArenaView arena;
        GDict layout = new GDict();
        GameState game;
        bool editorMode;
        string selectedId = "";
        Rect editorPanel;
        bool matchOver;
        int feedLines = 3;
        bool visible = true;
        Vector2 size = new Vector2(UiRoot.VIEWPORT_WIDTH, UiRoot.VIEWPORT_HEIGHT);

        TouchRouter router;
        UIDocument doc;
        Canvas2D canvas;                    // the HUD itself: the parent of all of it; it draws only the editor's preview
        Canvas2D[] partCanvases;            // Parts' canvases
        HudMinimap minimap;
        PrizeBanner prize;                  // a PAID CUSTOM match's prize (hud.gd _ready: PrizeBanner.attach(self)); hidden otherwise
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
            /// Text and Sub in capitals, as drawn (made once).
            public string TextUpper, SubUpper;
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
            /// Sub in capitals, as drawn (made once).
            public string SubUpper;
        }

        /// _kill_banner: the elimination badge (Word over the name of the man beaten), the KNOCKED plate, an out_banner's plate
        /// or, Beaten, who beat the player in a DUO / SQUAD.
        public struct KillBadge
        {
            /// The seconds it still stands, and how long it stands in all.
            public double T, Life;
            public string Name, Cause, Word;
            public bool Head, Knock, Beaten;
            /// DOUBLE 2, TRIPLE 3 (and more), else 0: the strokes under its plate.
            public int Streak;
            /// Name in capitals, as drawn (made once).
            public string NameUpper;
        }

        CenterText center = new CenterText { Text = "", Sub = "", Dur = 1.0, Col = Color.white, Size = 96, TextUpper = "", SubUpper = "" };
        bool wasUp = true;                 // the player was in the round in the last frame
        RoundBand roundBanner = new RoundBand { Round = 1, Area = "", Sub = "" };
        BreakState breakState;
        string lastSub = "";                           // the line under the next round's number, and that round
        int lastSubRound = -1;
        double roundClock = -1.0;                      // the fight's clock as last seen (below 0: none this round)
        ResultState result;
        KillBadge killBanner = new KillBadge { Name = "", Cause = "", Word = "", NameUpper = "" };
        int streakRound = -1, streakN;
        int beatenRound = -1;                          // the round in which it was told who beat the player
        string beatenBy = "";                          // who, for the badge's place: it waits beatenT s for the card (TickFall)
        bool beatenHead;
        double beatenT;
        const double BEATEN_WAIT_S = 0.3;

        /// One line of the kill feed (add_kill_feed's dictionary), its text parts made once.
        public sealed class FeedLine
        {
            public string Killer, Victim, Weapon, Icon, Verb;
            public bool Head, Mine, Team, KillerAlly, VictimAlly;
            public double T, Life;
            /// The members' numbers of the player's team (0: not of it, or not known), before their names.
            public int KillerN, VictimN;
            /// The line as drawn (hud.gd _draw_kill_feed's parts): killer, verb, victim and the gun in brackets.
            public TextPart[] Parts;
        }

        readonly List<FeedLine> killFeed = new List<FeedLine>(4);

        /// The weapon pick and the scoreboard (hud_panels.gd), drawn over everything else.
        readonly HudPanels panels = new HudPanels();
        VisualElement panelsElement;
        IUiFonts uiFonts;

        /// DUO / SQUAD's layer (hud_team.gd): made by Bind for a team arena (HudTeam.Wanted), null in a 1 vs 1.
        HudTeam team;

        /// The network layer (hud_net.gd): made by Bind for every match (it shows nothing offline), and by the HUD
        /// editor as its preview (AttachNetPreview).
        HudNet netLayer;

        /// The emotes' button and its wheel (HudEmotes.cs; Unity only): null before Bind.
        HudEmotes emotes;
        IHudNetLink netLink;
        bool uiMarked;

        // ------------------------------------------------------------------ making it

        /// The match's HUD under `parent` (arena.gd: the HUD layer): fingers from `source` (the screen's, and the mouse
        /// as one more as Godot's emulate_touch_from_mouse, when null), drawn on its own UI document unless `withCanvas`
        /// is false (the EditMode tests: no fonts, nothing drawn), with `fonts` (the app's registered IUiFonts when
        /// null, as every scene's UI; with none registered it draws nothing).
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
            panels.Bind(this, arena);
            if (layout.IsEmpty())
                ReloadLayout();
            if (!withCanvas)
                return;
            if (fonts == null && !Services.TryGet(out fonts))
            {
                // A scene loaded without the app's start (a test): the HUD drives the player but draws nothing.
                Debug.LogWarning("WolfArena: the HUD has no fonts (no IUiFonts registered: the app's start registers them); it draws nothing");
                return;
            }
            var icons = new List<string>(GLYPHS.Values);
            icons.AddRange(GLYPH_FALLBACK.Values);
            icons.AddRange(EXTRA_ICONS);
            icons.AddRange(HudKit.Icons());
            HudDraw.PreloadIcons(icons);
            doc = UiRoot.Create(this, fonts, "HUD UI");
            canvas = Canvas2D.ForMatch(fonts, "Hud", ci =>
            {
                if (editorMode)
                    DrawOn(ci);
            });
            doc.rootVisualElement.Add(canvas);
            canvas.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            AddParts(fonts);
            // The minimap: Godot's child control of the HUD, drawn over it and hidden with it.
            minimap = new HudMinimap(fonts);
            minimap.Bind(this, arena);
            canvas.Add(minimap.Element);
            prize = PrizeBanner.Attach(canvas);     // (hud.gd _ready: between the minimap and the panels)
            // The panels over the minimap (Godot's child controls in this order: the minimap, then the panels).
            panelsElement = panels.MakeElement(fonts);
            canvas.Add(panelsElement);
            uiFonts = fonts;
            AddLayerElements();
            size = ScreenCanvas();
            UpdateSafeArea();
            PlaceMinimap();
        }

        /// A canvas for each of Parts, as large as the HUD, one over the other, all made here: none comes or goes in a fight (one
        /// that has nothing to show draws nothing).
        void AddParts(IUiFonts fonts)
        {
            partCanvases = Array.ConvertAll(Parts, p => Canvas2D.ForMatch(fonts, "Hud " + p.Name, ci =>
            {
                if (!editorMode)
                    p.Draw(ci);
            }));
            foreach (Canvas2D c in partCanvases)
                canvas.Add(c);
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
            DetachNet();
            DisconnectPlayer();
            router?.Dispose();
            router = null;
            minimap?.Dispose();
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
                QueueRedraws();                // (what went on while it was hidden)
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
        internal bool SettingOn(string key, bool fallback) => TryGetSetting(Game, key, out object v) ? GV.Truthy(v) : fallback;

        /// int(Game.settings.get(key, fallback))
        long SettingInt(string key, long fallback) => TryGetSetting(Game, key, out object v) ? GV.Int(v) : fallback;

        /// HudMinimap.turns(): the minimap turns with the view (the setting minimap_turns; true unless NORTH UP).
        internal bool MinimapTurns => SettingOn("minimap_turns", true);

        /// The minimap (null without a canvas).
        public HudMinimap Minimap => minimap;

        // ------------------------------------------------------------------ arena -> HUD (IHud)

        public event Action PausePressed;

        public bool MatchOver
        {
            get => matchOver;
            set
            {
                matchOver = value;
                if (value)
                    tipsTime = 0.0;        // (the round is decided: its hints go with it)
            }
        }

        /// Lines the kill feed keeps: three in DUO / SQUAD (and a HUD never bound), two in the 1 vs 1.
        public int FeedLines
        {
            get => feedLines;
            set => feedLines = value;
        }

        /// Where a fighter finds what he wears (the big map): the level of his helmet (0) and of his vest (1), 0 for none; a hand with
        /// nothing in it is NO GUN there, no pick that is waited for. Null: everybody has the whole armour.
        public Func<int, int> Wears { get; set; }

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
            PlaceMinimap();
        }

        // hud.gd _place_minimap: the minimap at its layout rect (HudLayout.MinimapRect) with its opacity.
        void PlaceMinimap()
        {
            if (minimap == null || !(layout.Get("minimap") is GDict w))
                return;
            minimap.Place(R(HudLayout.MinimapRect(w, Vs)), Opacity(w));
            minimap.Shown = !GunPage;
        }

        /// hud.gd bind(p, a): the player and the arena the HUD shows and drives, the player's hits and damage, the
        /// network layer (HudNet: the ping chip, chat and voice online, nothing offline) and in DUO / SQUAD the team
        /// layer (HudTeam).
        public void Bind(IPlayerControls p, IArenaView a)
        {
            DisconnectPlayer();
            player = p != null ? new HudPlayer(p) : null;
            arena = a;
            if (p != null)
                ConnectPlayer(p);
            minimap?.Bind(this, a);
            panels.Bind(this, a);
            // The ping chip, chat and voice in an online (or LOCAL) match; nothing offline (HudNet.attach). DUO / SQUAD:
            // teammates, ally tags, knocked markers, REVIVE, spectating (HudTeam.attach). Both are asked about a finger
            // before the HUD (the network layer first) and drawn over the minimap and under the panels (the team layer
            // under the network layer's buttons and chat panel).
            DetachNet();
            DetachTeam();
            repickRefused = false;
            netLayer = new HudNet(this, NetLink, a != null && a.Online);
            if (HudTeam.Wanted(a))
            {
                team = new HudTeam(this, (ITeamArenaView)a);
                router?.AddFirst(team);
            }
            router?.AddFirst(netLayer);
            DetachEmotes();
            if (p != null)
            {
                emotes = new HudEmotes(this, p);
                router?.AddFirst(emotes);
            }
            AddLayerElements();
            feedLines = HasTeam ? 3 : 2;
        }

        /// The team's and the network layer's elements under the panels, in that order (made once there are fonts).
        void AddLayerElements()
        {
            if (canvas == null || uiFonts == null)
                return;
            if (team != null && team.Element == null)
                canvas.Insert(PanelsIndex(), team.MakeElement(uiFonts));
            if (netLayer != null && netLayer.Element == null)
                canvas.Insert(PanelsIndex(), netLayer.MakeElement(uiFonts));
            if (emotes != null && emotes.Element == null)
                canvas.Insert(PanelsIndex(), emotes.MakeElement(uiFonts));
        }

        int PanelsIndex()
        {
            int at = panelsElement != null ? canvas.IndexOf(panelsElement) : -1;
            return at >= 0 ? at : canvas.childCount;
        }

        void DetachNet()
        {
            if (netLayer == null)
                return;
            router?.Remove(netLayer);
            netLayer.Detach();
            netLayer.Element?.RemoveFromHierarchy();
            netLayer = null;
        }

        void DetachEmotes()
        {
            if (emotes == null)
                return;
            router?.Remove(emotes);
            emotes.Element?.RemoveFromHierarchy();
            emotes = null;
        }

        /// The emotes' button (null before Bind).
        public HudEmotes EmoteButton => emotes;

        /// The HUD editor's HudNet.attach(hud, true, true): every network button drawn at its place (TALK with PUSH TO
        /// TALK on), no touches, no service.
        public HudNet AttachNetPreview()
        {
            DetachNet();
            netLayer = new HudNet(this, null, true, true);
            DetachEmotes();
            emotes = new HudEmotes(this, null);      // (it goes along with QUICK CHAT)
            AddLayerElements();
            return netLayer;
        }

        /// The network layer (HudNet; null before Bind).
        public HudNet Net => netLayer;

        /// Game.session as the HUD reads it (the registered IHudNetLink when not set; null: no session).
        public IHudNetLink NetLink
        {
            get => netLink ?? (Services.TryGet<IHudNetLink>(out var l) ? l : null);
            set => netLink = value;
        }

        void DetachTeam()
        {
            if (team == null)
                return;
            router?.Remove(team);
            team.Element?.RemoveFromHierarchy();
            team = null;
        }

        /// DUO / SQUAD's team layer (HudTeam).
        bool HasTeam => team != null;

        /// The team layer (null in a 1 vs 1).
        public HudTeam Team => team;

        /// HudTeam.wanted(a): a HUD bound to `a` gets the team layer: a team arena with more than one player a team.
        public static bool TeamWanted(IArenaView a) => HudTeam.Wanted(a);

        /// hud.gd show_center: during the prep the HUD draws its own block, so the arena's words are not repeated on it.
        public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "")
        {
            if (arena != null && arena.Phase == 0)
                return;
            center = new CenterText
            {
                Text = text ?? "", Sub = sub ?? "", T = seconds, Dur = Math.Max(seconds, 0.01), Col = color ?? Color.white,
                Size = fsize, TextUpper = GStr.ToUpper(text ?? ""), SubUpper = GStr.ToUpper(sub ?? ""),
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
            lastSub = sub ?? "";
            lastSubRound = nextRound;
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
            result = new ResultState
            {
                On = true, Age = -Math.Max(d, 0.0), Title = title ?? "", Sub = sub ?? "", SubUpper = GStr.ToUpper(sub ?? ""),
            };
        }

        public string ResultTitle() => result.On && result.Age >= 0.0 ? result.Title : "";

        public bool ResultWon() => result.On && result.Title.StartsWith("VICTORY", StringComparison.Ordinal);

        /// Whether the controls and the weapon panel are drawn: through the fight, and in the break for a player still
        /// standing. A fallen one gets them back with the next prep: until then the cards of who beat him and of whom he
        /// watches stand in their places. Never at the match's end.
        public bool ControlsShown()
        {
            if (!matchOver)
                return true;
            return player != null && player.Alive && ResultTitle() == "" && BreakStep() != "";
        }

        /// The weapon pick panel (HudPanels.open_pick); a 1 vs 1 passes the guns that rest.
        public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
            IReadOnlyDictionary<string, int> cooldown = null)
        {
            panels.OpenPick(options, preselect, seconds, onPick, Round(), cooldown, "", LastRound());
        }

        /// The side that does not pick: a strip in the top middle (HudPanels.OpenPick's `watch`) that says `picker` is picking;
        /// Process closes it once the arena's PickedWeapon is set or the prep is over.
        public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker)
        {
            panels.OpenPick(options, "", seconds, null, Round(), null, string.IsNullOrEmpty(picker) ? "THE OTHER PLAYER" : picker, LastRound());
        }

        /// This player's gun page is open (his pick, CHANGE GUN): it has the screen. The fight's buttons, the gun's panel, the small map
        /// with what stands under it and the online match's buttons are neither drawn nor pressed under it, or its edges would cut them;
        /// the stick, the gear and the ping beside it stay.
        internal bool GunPage => panels.PageOpen;

        /// The player moved FIRE to the left half of the screen (the HUD's editor): the thumb that presses stands there.
        public bool LeftHanded => !layout.IsEmpty() && HudLayout.Center(W("fire_r"), Vs).x < size.x * 0.5f;

        int Round() => arena != null ? arena.RoundIndex : 1;

        /// _last_round: the match's last round for the pick header's pair of rounds (0 against the target dummy, and for
        /// an arena without last_round).
        int LastRound()
        {
            if (arena == null || arena.Practice || !(arena is ILastRound a))
                return 0;
            return a.LastRound();
        }

        public void CloseWeaponPick()
        {
            panels.ClosePick();
        }

        /// The weapon panel while the round's gun is being picked: "" when it is not, "picking" while the other side
        /// picks (or nothing is chosen yet), else the gun this player's open pick has chosen.
        public string WeaponPicking()
        {
            if (player == null || editorMode || !player.AwaitingPick)
                return "";
            if (panels.PickOpen && !panels.Watching && HudKit.Has(panels.PickChoice))
                return panels.PickChoice;
            return "picking";
        }

        /// verb: what the line says instead of ELIMINATED / HEADSHOT ("LEFT": killer is then the one who left).
        public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine,
            string verb = "")
        {
            double life = feedLines <= 2 ? FEED_LIFE_SOLO : mine ? FEED_LIFE_MINE : FEED_LIFE;
            var k = new FeedLine
            {
                Killer = killer ?? "", Victim = victim ?? "", Weapon = weaponName ?? "", Icon = weaponIcon ?? "",
                Head = headshot, Mine = mine, T = life, Life = life, Verb = verb ?? "",
            };
            k.Parts = FeedParts(k, mine ? new Color(0.75f, 0.9f, 1.0f) : Color.white,
                headshot ? HudDraw.FEED_HEAD : HudDraw.FEED_ELIM, Color.white, SettingOn("kill_feed_full", true));
            killFeed.Insert(0, k);
            while (killFeed.Count > feedLines)
                killFeed.RemoveAt(killFeed.Count - 1);
        }

        /// hud.gd _draw_kill_feed's parts: the verb in sentence case and its colour between the two names, then the gun.
        /// `full` false (KILL MESSAGES: SHORT): an elimination is the two names with a sign in the verb's colour, and no line names the gun.
        static TextPart[] FeedParts(FeedLine k, Color killerCol, Color verbCol, Color victimCol, bool full)
        {
            bool gun = full && k.Weapon != "";
            var parts = new TextPart[gun ? 4 : 3];
            parts[0] = new TextPart(k.Killer + "  ", killerCol);
            parts[1] = new TextPart((full || k.Verb != "" ? FeedVerb(k.Verb, k.Head) : ">") + "  ", verbCol);
            parts[2] = new TextPart(k.Victim, victimCol);
            if (gun)
                parts[3] = new TextPart("  (" + k.Weapon + ")", new Color(1f, 1f, 1f, 0.82f));
            return parts;
        }

        /// A feed line's verb as drawn: sentence case ("Eliminated", "Headshot", "Knocked"); `verb` "" is the plain
        /// elimination.
        public static string FeedVerb(string verb, bool head)
        {
            string v = !string.IsNullOrEmpty(verb) ? verb : (head ? "HEADSHOT" : "ELIMINATED");
            return GStr.ToUpper(v.Substring(0, 1)) + GStr.ToLower(v.Substring(1));
        }

        /// The 1 vs 1's feed line `i` (0 = newest) of `n` on screen, as a fraction of the height: one line at
        /// FEED_Y_SOLO; with two, the older stays there and the newer stacks under it (FEED_Y_SOLO2).
        public static double SoloFeedY(int i, int n)
        {
            if (n <= 1)
                return FEED_Y_SOLO;
            return i == 0 ? FEED_Y_SOLO2 : FEED_Y_SOLO;
        }

        /// A name's colour in the team kill feed: the player's team blue, the other orange (HudTeam's text colours).
        public static Color SideColor(bool ally) => ally ? BLUE_TEXT : ORANGE_TEXT;

        /// DUO / SQUAD: a kill feed line with each side in its colour.
        public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName,
            string weaponIcon, bool headshot, bool mine, string verb = "")
        {
            if (verb == "REVIVED" || verb == "LEFT")
                weaponName = "";
            if (weaponName == "" && victim != "" && verb != "REVIVED")
                killer = Cause(killer);
            AddKillFeed(killer, victim, weaponName, weaponIcon, headshot, mine, verb);
            if (killFeed.Count == 0)
                return;
            FeedLine k = killFeed[0];
            k.Team = true;
            k.KillerAlly = killerAlly;
            k.VictimAlly = victimAlly;
            Color verbCol = FEED_VERB_COLORS.TryGetValue(k.Verb, out Color vc) ? vc : headshot ? HudDraw.FEED_HEAD : HudDraw.FEED_ELIM;
            k.Parts = FeedParts(k, SideColor(killerAlly), verbCol, SideColor(victimAlly), SettingOn("kill_feed_full", true));
            // The player's own fall, once a round (a mate may have the same name): the badge's place tells who did it, where no
            // card does (TickFall).
            if (k.Verb == "" && !killerAlly && victimAlly && arena != null && beatenRound != arena.RoundIndex && player != null &&
                !player.Alive && player.Fighter is IFighterView me && string.Equals(me.DisplayName, victim, StringComparison.Ordinal))
            {
                beatenRound = arena.RoundIndex;
                k.T = k.Life = FEED_LIFE;
                (beatenBy, beatenHead, beatenT) = (killer, headshot, BEATEN_WAIT_S);
            }
        }

        /// Whom the newest team line is about: each of the player's team gets his number before his name, as over his head and in
        /// the list (by the fighter himself: two may have one name).
        public void FeedFighters(IFighterView killer, IFighterView victim)
        {
            if (team == null || killFeed.Count == 0)
                return;
            killFeed[0].KillerN = team.Badge(killer);
            killFeed[0].VictimN = team.Badge(victim);
        }

        /// What did it where nobody did, in the words of the 1 vs 1's card: the arena's line has the cause in the killer's place.
        static string Cause(string line)
        {
            switch (line)
            {
                case "ZONE": return "THE FLOOD";
                case "FALL": return "A FALL";
                case "SELF": return "YOUR OWN FRAG";
                default: return line;
            }
        }

        /// The kill feed's lines now, newest first.
        public IReadOnlyList<FeedLine> KillFeed => killFeed;

        public void KnockBanner(string victimName)
        {
            SetKillBanner(KILL_BANNER_TIME * 0.8, victimName, false, "", true, "");
            netLayer?.Knocked();
        }

        public void KillBanner(string victimName, bool headshot)
        {
            int r = arena != null ? arena.RoundIndex : 0;
            streakN = streakRound == r ? streakN + 1 : 1;
            streakRound = r;
            if (SettingOn("kill_badges", true))
            {
                // Two in one moment (the last one who stood falls, and who lay there goes with him): the first one's badge stays,
                // his name and how he fell; only its word rises.
                bool same = streakN > 1 && BannerKind() == "kill" && killBanner.Life - killBanner.T <= BadgePop.SAME_S;
                if (same)
                    killBanner.Word = StreakWord(streakN, HasTeam, killBanner.Head);
                else
                    SetKillBanner(HasTeam ? BadgePop.TEAM_LIFE : KILL_BANNER_TIME, victimName, headshot, "", false, StreakWord(streakN, HasTeam, headshot));
                killBanner.Streak = HasTeam && streakN >= 2 ? Math.Min(streakN, 3) : 0;
            }
            if (arena == null || killXT >= KILL_X_TIME)
                return;                                // (the hit that beat him has just put the X on him)
            IReadOnlyList<IFighterView> fighters = arena.Fighters;
            IFighterView him = null;
            for (int i = 0; i < fighters.Count; i++)
            {
                IFighterView f = fighters[i];
                // (two may have one name: it is never the player himself, and one who is down before one who stands)
                if (f != null && f != player?.Fighter && string.Equals(f.DisplayName, victimName, StringComparison.Ordinal) && (him == null || !f.Alive))
                    him = f;
            }
            if (him == null)
                return;
            killXPos = HudFighters.Chest(him);
            killXT = KILL_X_TIME;
        }

        /// The badge's word for the player's `n`th kill this round: DOUBLE / TRIPLE in DUO / SQUAD (and that it was a headshot),
        /// else HEADSHOT or ELIMINATED.
        public static string StreakWord(int n, bool teams, bool headshot)
        {
            if (teams && n >= 3)
                return headshot ? "TRIPLE + HEADSHOT" : "TRIPLE";
            if (teams && n == 2)
                return headshot ? "DOUBLE + HEADSHOT" : "DOUBLE";
            return headshot ? "HEADSHOT" : "ELIMINATED";
        }

        public void OutBanner(string victimName, string cause)
        {
            if (cause != null && OUT_LINES.ContainsKey(cause))
                SetKillBanner(KILL_BANNER_TIME, victimName, false, cause, false, "");
        }

        void SetKillBanner(double t, string name, bool head, string cause, bool knock, string word, bool beaten = false)
        {
            killBanner = new KillBadge
            {
                T = t, Life = t, Name = name ?? "", Head = head, Cause = cause, Knock = knock, Word = word, Beaten = beaten,
                NameUpper = GStr.ToUpper(name ?? ""),
            };
        }

        /// The player's own fall in a team's round: its card (DrawFallCard) tells who did it; the badge's place says it only where
        /// no card has come BEATEN_WAIT_S after the kill's line.
        void TickFall(double real)
        {
            bool fallen = HasTeam && player != null && !player.Alive;
            bool card = fallen && arena?.EliminatedBy != null && !arena.EliminatedBy.IsEmpty();
            fallAge = card ? Math.Min(fallAge + real, 10.0) : 0.0;
            if (beatenT <= 0.0)
                return;
            beatenT -= real;
            if (beatenT <= 0.0 && fallen && !card)
                SetKillBanner(KILL_BANNER_TIME, beatenBy, beatenHead, "", false, BEATEN_BY, beaten: true);
        }

        /// The word over the name of who beat the player (DUO / SQUAD, without a card; the 1 vs 1 has its own: DrawEliminatedBy).
        public const string BEATEN_BY = "TAKEN DOWN BY";

        /// What the banner in the elimination badge's place shows now: "", "knock", "beaten", "kill" or an out_banner's cause.
        public string BannerKind()
        {
            if (killBanner.T <= 0.0)
                return "";
            if (killBanner.Knock)
                return "knock";
            if (killBanner.Beaten)
                return "beaten";
            return killBanner.Cause != "" ? killBanner.Cause : "kill";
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

        /// What the hit marker shows now: "kill", "head", "body" or "" (none).
        public string HitKind()
        {
            if (killMarkT > 0.0)
                return "kill";
            if (hitT > 0.0)
                return hitHead ? "head" : "body";
            return "";
        }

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

        /// ADD FRIEND on the SPECTATING card for the player watched (`who`): "add" (can be sent), "sent" (a request is
        /// waiting), "friends" (they already are), or "" (no button: a bot, a match without internet, a blocked player;
        /// also with no session to send the request through).
        public string SpectateFriendState(IFighterView who)
        {
            if (arena == null || who == null)
                return "";
            string id = arena.WatchedPlayerId(who) ?? "";
            GameState g = Game;
            if (id.Length == 0 || (g != null && g.IsBlocked(id)))
                return "";
            if (g != null && g.IsFriend(id))
                return "friends";
            IHudNetLink l = NetLink;
            if (l == null)
                return "";
            return l.FriendAsked(id) ? "sent" : "add";
        }

        /// A tap on the SPECTATING card's ADD FRIEND: the friend request goes to the player watched.
        public bool SpectateAddFriend()
        {
            IFighterView who = player?.SpectatingNow();
            if (SpectateFriendState(who) != "add")
                return false;
            bool ok = NetLink.RequestFriend(arena.WatchedPlayerId(who));
            canvas?.QueueRedraw();
            return ok;
        }

        /// What the HUD shows now (the checks read it; drawn with the rest of hud.gd's drawing).
        public CenterText Center => center;
        public RoundBand RoundBanner => roundBanner;
        public BreakState Break => breakState;
        public ResultState Result => result;
        public KillBadge Badge => killBanner;
        /// The red X of the player's last kill: where, and how long it stays.
        public Vector3 KillXPos => killXPos;
        public double KillXTime => killXT;

        /// The weapon pick and the scoreboard.
        public HudPanels Panels => panels;

        /// The scoreboard is open (HudPanels.board_open).
        public bool BoardOpen => panels.BoardOpen;

        /// The weapon pick is open (HudPanels.pick_open) and what it has chosen.
        public bool PickOpen => panels.PickOpen;
        public string PickChoice => panels.PickChoice;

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
            prize?.Follow(delta, size, (float)HudLayout.Unit(Vs));   // (prize_banner.gd _process, its own node's: shown only in its paid match)
            if (editorMode)
            {
                PlaceMinimap();
                team?.Tick(delta);         // (it draws nothing in the editor: redrawn blank)
                netLayer?.Tick(delta);     // (the editor's preview)
                emotes?.Tick(real);
                QueueRedraws();
                return;
            }
            if (player != null)
                UpdateMovement(delta);
            TickPressed(real);
            TickJump();
            fireK = GMath.MoveToward(fireK, heldFireR ? 1.0 : 0.0, real / FIRE_GROW_S);
            TickDown(real);
            TickHits(delta, real);
            TickCross(real);
            TickMen(real);
            killXT = Math.Max(killXT - real, 0.0);
            killMarkT = Math.Max(killMarkT - real, 0.0);
            if (arena != null && arena.Phase <= 1)
                roundClock = arena.Phase == 1 ? arena.StageLeft() : -1.0;
            center.T = Math.Max(center.T - real, 0.0);
            TickPlates(real);
            bool up = player == null || player.Alive;
            if (wasUp && !up && string.IsNullOrEmpty(center.Sub))
                center.T = 0.0;            // (the fight's words would stand over his own fall; what has a second line is about the match)
            wasUp = up;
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
            TickFall(real);
            TickTips(real);
            for (int i = killFeed.Count - 1; i >= 0; i--)
            {
                killFeed[i].T -= real;
                if (killFeed[i].T <= 0.0)
                    killFeed.RemoveAt(i);
            }
            panels.Tick(delta, real);
            team?.Tick(delta);
            netLayer?.Tick(delta);
            emotes?.Tick(real);
            if (panels.Watching && arena != null && (!string.IsNullOrEmpty(arena.PickedWeapon) || arena.Phase != 0))
                panels.ClosePick();            // the pick watched arrived (or the prep is over)
            if (panels.BoardOpen)
                SetBoardAvoid();
            PlaceMinimap();
            if (!uiMarked && player != null && size.y >= 240f && canvas != null && canvas.panel != null)
            {
                // Where FIRE and the joystick are on screen, for the on-device CI test (logged once).
                uiMarked = true;
                GameMarks.MarkUi("fire", canvas, V(HudLayout.Center(W("fire_r"), Vs)));
                GameMarks.MarkUi("joystick", canvas, V(HudLayout.Center(W("joystick"), Vs)));
            }
            minimap?.Step(real);                   // (a HUD without a canvas has no map of its own)
            StepSight(real);
            QueueRedraws();
        }

        /// Every canvas of the HUD asks for a redraw, as hud.gd's _process does in every frame. They are painted only where
        /// something changed (Canvas2D.OnlyWhenChanged: handing one picture's points and texts to UI Toolkit costs a phone more
        /// than the rest of the match's frame), and all of them are asked in one place, so that none is forgotten. A hidden HUD
        /// asks for nothing: it asks when it is shown again (Visible).
        void QueueRedraws()
        {
            if (canvas == null || !visible)
                return;
            canvas.QueueRedraw();
            for (int i = 0; i < partCanvases.Length; i++)
                partCanvases[i].QueueRedraw();
            minimap.QueueRedraw();
            team?.QueueRedraw();
            netLayer?.QueueRedraw();
            emotes?.QueueRedraw();
            panels.QueueRedraw();
        }

        /// Everything the HUD shows is painted anew, changed or not.
        public void Repaint() => doc?.rootVisualElement?.Query<Canvas2D>().ForEach(c => c.Repaint());

        // Back from another app: what the graphics memory held meanwhile is not the HUD's to know.
        void OnApplicationPause(bool paused)
        {
            if (!paused)
                Repaint();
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
            {
                HudLayout.Inset = g;
                PlaceMinimap();
            }
        }

        // ------------------------------------------------------------------ helpers

        GVec2 Vs => new GVec2(size.x, size.y);

        GDict W(string id) => layout.Get(id) as GDict ?? (GDict)HudLayout.DEFAULTS[id];

        /// The layout's widget `id` (its defaults where the layout has none): the team layer's places.
        internal GDict Widget(string id) => W(id);

        /// The setting show_fps: the FPS line under the minimap's zone strip.
        internal bool ShowFps => SettingOn("show_fps", false);

        /// A widget's opacity: its layout entry's "o", solid without one. (Every widget asks in every frame: a default given
        /// to Get would be a number boxed anew each time.)
        internal static double Opacity(GDict w) => w.TryGetValue("o", out object o) ? GV.Float(o) : 1.0;

        static Vector2 V(GVec2 g) => new Vector2(g.x, g.y);

        static GVec2 G(Vector2 v) => new GVec2(v.x, v.y);

        static Rect R(GRect2 r) => new Rect(r.position.x, r.position.y, r.size.x, r.size.y);

        static GVec2 End(GRect2 r) => r.position + r.size;

        static GVec2 Mid(GRect2 r) => r.position + r.size * 0.5f;

        /// Color(col, a): `col` with its alpha replaced.
        static Color A(Color col, double a) => new Color(col.r, col.g, col.b, (float)a);
    }
}
