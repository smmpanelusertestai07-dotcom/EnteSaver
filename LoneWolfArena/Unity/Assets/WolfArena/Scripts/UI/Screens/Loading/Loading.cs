using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Bay;
using WolfArena.Core.Rules.Map;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/loading.gd (main), class Loading: the BOOT screen, the Godot game's main scene, built in code
    /// by the Loading scene's entry (App LoadingEntry). loading.gd: "BOOT: on launch the studio mark (IntroSting)
    /// plays on top; then this screen is cut in (no fade): ONE static key art (assets/ui/keyart_clean.jpg, a soft
    /// dark vignette over its foot), the logo [...]": small in the top-right corner there (make_logo / place_logo: about 18 % of
    /// the width), as on our match card; here large in the middle of the picture's sky, and on the login page too (MakeBigLogo). Also
    /// our own (Tools/ported_from/look.txt, THE LOGO, THE LOADING PAGE): the progress as water that rises at the
    /// picture's foot (DrawWater) with one line at the lower left over it (boot_text): LOADING... while the water still
    /// stands low, then the percent, with the files and on with the next page (Loading.Way.cs). "No tips and no version here
    /// (the version is on the login screen, the tips on
    /// the match card). Meanwhile the heavy resources (character + animation GLBs, the props the arena and the
    /// fighters use, every sound) load on worker threads [...] Then a cut to Game.goto_login() (the guest login, or
    /// the lobby). It never hangs: after TIMEOUT_S it moves on anyway [...] The screen's own times (LOADING_S,
    /// VISIBLE_MIN) count from when the mark is gone [...] The percent never runs backwards
    /// (step_progress) and never reads 100 % (pct_text: the screen is cut away when the load is complete)."
    /// The loads are IBootLoads (BootLoads: Resources.LoadAsync, kept by the LoadingCache); the way on is
    /// ISceneFlow.GotoLogin (App's SceneFlow: game.gd goto_login); the studio mark is IntroSting (intro_sting.gd),
    /// over the screen from its start, run in the screen's frame. The MATCH card (StartMatch, the lobby's way into a
    /// match): "Loading.start_match(host) puts the card on top of `host`, cut in: the key art dark and blurred
    /// (blurred_art)", over it the page in our own order (BuildMatch): at the lower left the arena's name, the match's own
    /// card (the mode, "TRAINING GROUND" or "LONE WOLF", with the match's chips, see match_info(), or for DUO / SQUAD
    /// team_info()) and the percent over the rising water, a tip at the right of it, above a teaching card (one of TOPICS
    /// drawn by us with dashed callouts) with its title. "It loads the arena scene [...] for at least MATCH_MIN_S, then
    /// Game.goto_arena()"
    /// (ISceneFlow.GotoArena; the arenas are built in code when their scene loads, so there is nothing to load ahead
    /// here: the card is up MATCH_MIN_S). The online match's session (Game.session: the opponent) is the online
    /// lane's (Loading.Session). Game.autotest (automated runs of the Godot editor binary) has no Unity counterpart: the boot always runs (the
    /// UI tests skip the mark as Godot's automated runs do: IntroSting.AutomatedRun). The port's own addition (PLAN
    /// 2.5b): while GameState.Unreadable has a line (a Godot file this build could not read, kept read-only), the
    /// carry-over error (CarryOverNotice) is over the screen from its start (under the studio mark while it plays),
    /// or from when the load is complete for a line that came during the boot, and the cut waits until the player
    /// has closed it.
    /// </summary>
    public sealed partial class Loading : VisualElement
    {
        public const double TIMEOUT_S = 12.0;
        public const double LOADING_S = 0.3;           // boot: LOADING... with the bar empty, once the mark is gone
        public const double VISIBLE_MIN = 0.8;         // boot: the bar's time floor (the screen is seen at least this long; Godot's 1.0)
        public const double MATCH_MIN_S = 1.2;
        public const double MATCH_MAX_S = 6.0;

        /// <summary>Prop GLBs loaded at boot, with every gun's own model (Weapons.models(): BootLoads.Files). forklift
        /// and tank have no GLB yet (the map builds them from boxes and the loader skips missing files). As on main
        /// (loading.gd 65f9cbc, sp-fixnow): the five guns the golden's pin listed here load as the guns' models.</summary>
        public static readonly ReadOnlyCollection<string> PROPS = Array.AsReadOnly(new[]
        {
            "container", "container_40", "container_open", "crate", "wall_bay", "wall_column", "rollup_door",
            "roof_truss", "lamp_tube", "barrel", "pallet", "bollard", "fire_cabinet", "forklift", "tank",
            "medkit", "grenade", "shield_wall",
        });

        // The progress is water at the page's foot (the game's own look: Tools/ported_from/look.txt, THE LOADING PAGE): it stands
        // WATER_LOW of the place over its bed high at the start and fills it at the end; the words' last line stands over it.
        public const double WATER_H = 0.12;            // the water's place, of the page's height
        public const float WATER_BED = 12f;            // px: its lowest part, always under water: a plain ground
        public const double WATER_LOW = 0.18;          // how high it stands over the bed at the start
        public const float EDGE_X = 48f;               // the words' left edge, and the tip's right one from the other side (px)
        public const float FOOT_DARK = 0.6f;           // from here down the picture grows dark, for the words
        const float INSIDE_W = 280f;                   // the match card's chips and sentence (px): its 304 with the frame around them
        public const double SHOWN_MAX = 0.99;          // the water and the percent stop short of full: the screen is cut away
        public const double BOOT_RATE = 10.0;          // boot: how fast the shown progress follows its goal (1/s)
        public const double BOOT_DONE = 0.97;          // boot: the shown progress at which the load counts as complete
        // The match card's logo in the top-right corner: its width a share of the screen's, at most LOGO_MAX_H of the
        // height, LOGO_RIGHT from the right edge, LOGO_TOP from the top.
        public const double LOGO_W = 0.18;
        public const double LOGO_MAX_H = 0.12;
        public const double LOGO_RIGHT = 0.06;
        public const double LOGO_TOP = 0.022;
        // The boot page and the login page are one picture, and the sky between its people is the logo's: in the middle,
        // BIG_TOP from the top, as large as BIG_W of the screen's width and BIG_H of its height let it be.
        public const double BIG_W = 0.32;
        public const double BIG_H = 0.26;
        public const double BIG_TOP = 0.022;

        /// <summary>static var hold_for_test: screenshot tours set this to keep the boot screen up (no way on).</summary>
        public static bool HoldForTest;

        /// <summary>_finish_boot's `root.add_child.call_deferred(ShaderWarmup.new())`: the arena's shader warm-up at the
        /// root (ShaderWarmup.Create: it outlives the boot screen's scene) in a run that draws (DisplayServer.get_name()
        /// != "headless": ShaderWarmup.CanRun) and plays (the Editor's edit mode runs none of its frames). Tests put
        /// theirs in.</summary>
        public static Action StartShaderWarmup = () =>
        {
            if (Application.isPlaying && WolfArena.Game.World.ShaderWarmup.CanRun)
                WolfArena.Game.World.ShaderWarmup.Create();
        };

        /// <summary>The match card's question in each of its frames: whether the arena finds the GPU programs of its graphics level.
        /// The boot made those of the level saved then; another one's (picked in SETTINGS, or by AUTO) are made here, not in the
        /// first fight, as soon as the card is on the screen (true: they may be started now; ShaderWarmup.Prepare). Nothing is
        /// made outside play or in an automated run. Tests put theirs in.</summary>
        public static Func<bool, bool> ArenaPrepared = start => !Application.isPlaying || IntroSting.AutomatedRun
            || (start ? WolfArena.Game.World.ShaderWarmup.Prepare() : WolfArena.Game.World.ShaderWarmup.IsPrepared());

        /// <summary>"boot" (the boot screen), "match" (the match card, StartMatch) or "cover" (the same page in the match's own scene,
        /// StartCover: Loading.Cover.cs).</summary>
        public string Mode = "boot";

        /// <summary>static var topic_for_test: the match card's topic (a key of TOPICS) instead of a random one.</summary>
        public static string TopicForTest = "";

        /// <summary>static var delay_for_test: the match card stays up at least this many real seconds.</summary>
        public static double DelayForTest;

        /// <summary>Game.session for the match card: the online lane's match session (the opponent's name; `local`: a
        /// match over the local network, Lan), or null when the match is on this phone. Null hook: none.</summary>
        public static Func<(string opponent, bool local)?> Session;

        /// <summary>TeamArena.TEAM_ROUNDS_TO_WIN (team_arena.gd): a DUO / SQUAD match is first to 4 rounds.</summary>
        public const int TEAM_ROUNDS_TO_WIN = 4;

        /// <summary>TOPICS: the match card's teaching topics, [title, line] (in Godot's key order).</summary>
        public static readonly ReadOnlyCollection<string> TOPIC_KEYS = Array.AsReadOnly(new[] { "zone", "wall", "rounds" });
        public static readonly ReadOnlyDictionary<string, (string title, string sub)> TOPICS =
            new ReadOnlyDictionary<string, (string title, string sub)>(new Dictionary<string, (string title, string sub)>(StringComparer.Ordinal)
            {
                { "zone", ("THE FLOOD", "Dry ground is safe, water hurts") },
                { "wall", ("SHIELD WALL", "Cover you carry with you") },
                { "rounds", ("ROUNDS", "How a match is won") },
            });

        /// <summary>The shown progress, 0..1 (smoothed, never goes back).</summary>
        public double Progress;
        public bool Done;

        /// <summary>Whether the studio mark plays over the boot screen first. Not in the app: the start's picture shows the same sign on
        /// the same ground, and this page follows it at once (Godot's start has the mark: 1.3 s).</summary>
        public static bool StudioMark;

        /// <summary>Boot: how long the screen is seen at least, in s.</summary>
        public double SeenAtLeast = VISIBLE_MIN;

        /// <summary>IntroSting.playing(self): whether the studio mark still plays over the screen (its times wait for
        /// it). Null: the screen's own mark (IntroSting.Playing); tests put a timeline's model of the mark here.</summary>
        public Func<bool> MarkPlaying;

        double target;
        double t;
        double visT;                  // boot: seconds shown (the mark gone)
        bool leaving;
        long startMs;
        double drawnFrac = -1.0;
        IBootLoads loads;
        CarryOverNotice notice;       // the carry-over error over the screen (null: none open)
        IntroSting sting;             // the studio mark (null: none, an automated run)
        VisualElement content;        // everything but the art, kept clear of a camera cutout
        Canvas2D bar;
        Label text;                   // boot: the one line over the bar
        Label pct;                    // match: the percent right of the line's end
        Label status;                 // match: LOADING <MODE> (CARGO CAGE)... over it
        Label tip;                    // match: the one tip line
        string topic = "";

        /// <summary>The key art (null without its picture).</summary>
        public UiTextureRect Art { get; private set; }

        /// <summary>The progress: the water at the page's foot (DrawWater).</summary>
        public Canvas2D Bar => bar;

        /// <summary>The one line over the bar.</summary>
        public Label Text => text;

        /// <summary>True once the screen has asked the scene flow for the next screen.</summary>
        public bool Leaving => leaving;

        /// <summary>The carry-over error open over the screen (null: none).</summary>
        public CarryOverNotice Notice => notice;

        /// <summary>The studio mark IntroSting.play_over put over the screen (null in an automated run); Done once it
        /// has gone.</summary>
        public IntroSting Sting => sting;

        /// <summary>The match card's percent (null at boot).</summary>
        public Label Pct => pct;

        /// <summary>The match card's status line (null at boot).</summary>
        public Label Status => status;

        /// <summary>The match card's tip line (null at boot).</summary>
        public Label Tip => tip;

        /// <summary>The match card's teaching topic (a key of TOPICS; "" at boot).</summary>
        public string Topic => topic;

        /// <summary>
        /// start_match: "Shows the match loading overlay above `host` and then starts the match": the card (Mode
        /// "match", node "MatchLoading") on top of `host`, built for a canvas of `viewport`, run by its host's frame
        /// (Process). Returns it.
        /// </summary>
        public static Loading StartMatch(VisualElement host, Vector2 viewport)
        {
            var l = new Loading { Mode = "match", name = "MatchLoading" };
            cardAt = Time.realtimeSinceStartupAsDouble;
            UiLayout.MarkCanvasLayer(l, 100);   // (Godot: a CanvasLayer of its own, layer 100, on `host`)
            host.Add(l);
            l.Ready(null, viewport);
            return l;
        }

        /// <summary>
        /// loading.gd _ready for the boot screen: full screen, taking the touches (mouse_filter STOP), "[LoneWolf]
        /// boot screen", the screen built for a canvas of `viewport` (get_viewport_rect().size: UiRoot.CanvasSize),
        /// (with StudioMark) the studio mark on top (IntroSting.play_over: the loads below run under it), then the loads started
        /// (`bootLoads`; none: nothing to wait for). The carry-over error goes over the screen, under the mark, when
        /// GameState.Unreadable has a line.
        /// </summary>
        public void Ready(IBootLoads bootLoads, Vector2 viewport)
        {
            UiKit.FullRect(this);
            pickingMode = PickingMode.Position;
            startMs = UiTime.TicksMs;
            if (Mode != "boot")
            {
                BuildMatch(viewport);       // (the arena is built when its scene loads: nothing to load ahead)
                return;
            }
            Mark("boot screen");
            BuildBoot(viewport);
            if (StudioMark)
                sting = IntroSting.PlayOver(this);  // the studio mark on top: the loads below run under it
            ShowCarryOverNotice();
            loads = bootLoads;
            loads?.Start();
            // (it comes in with a cut: no fade)
        }

        /// <summary>Android back (Godot's NOTIFICATION_WM_GO_BACK_REQUEST, which loading.gd does not handle:
        /// project.godot quit_on_go_back is off, so it does nothing there). While the studio mark plays it is the
        /// mark's (intro_sting.gd: it skips it after SKIP_AFTER), and the carry-over error under the mark, not seen
        /// yet, stays; after it, back closes the carry-over error, as back closes the lobby's popups.</summary>
        public void GoBack()
        {
            if (sting != null && IntroSting.Playing(this))
            {
                sting.GoBack();
                return;
            }
            notice?.Close();
        }

        /// <summary>PLAN 2.5b: the carry-over error over the screen for the lines of GameState.Unreadable no closed
        /// notice has listed (none: nothing). One at a time; lines that come while it is open get their own once it
        /// is closed, if the load is complete by then (before that, the load's end looks again).</summary>
        void ShowCarryOverNotice()
        {
            if (notice != null)
                return;
            notice = CarryOverNotice.ShowNew(this);
            if (notice == null)
                return;
            notice.Closed += OnNoticeClosed;
            // the mark's layer stays over the screen's own controls (Godot's CanvasLayer 90), the notice too
            if (sting != null && !sting.Done)
                sting.Layer.BringToFront();
        }

        void OnNoticeClosed()
        {
            notice = null;
            if (Done)
                ShowCarryOverNotice();
        }

        // ---------------------------------------------------------------- layout

        /// <summary>_backdrop: "The key art over the whole screen (cover), static: sharp at boot, blurred under the match
        /// card; a light shade at the top (the logo) and a soft dark vignette over the foot", from FOOT_DARK down: the words
        /// stand there.</summary>
        void Backdrop(bool blur)
        {
            var bg = new UiColorRect { Color = UiKit.PAGE_TOP };
            UiKit.FullRect(bg);
            Add(bg);
            var tex = blur ? BlurredArt() : UiKit.Texture("keyart_clean.jpg");
            if (tex != null)
            {
                // texture_filter LINEAR: the copy has no mipmaps and is filtered linearly (UiImport)
                Art = UiKit.Cover(tex);
                Art.name = "KeyArt";
                Add(Art);
            }
            var shade = UiKit.GradientRect(new[]
            {
                (0f, new Color(0f, 0f, 0f, 0.28f)), (0.14f, new Color(0f, 0f, 0f, 0f)),
                (FOOT_DARK, new Color(0f, 0f, 0f, 0f)), (1f, new Color(0f, 0f, 0f, 0.7f)),
            });
            UiKit.FullRect(shade);
            Add(shade);
        }

        static Texture2D blurred;

        /// <summary>blurred_art: "The key art blurred for the match card, made once: halved down to 160 px wide (each
        /// halving averages 2 x 2 pixels) and drawn back up with linear filtering. The sharp art when its pixels cannot
        /// be read back (a headless run)." (Halved on the GPU: bilinear blits at half size.)</summary>
        public static Texture2D BlurredArt()
        {
            if (blurred != null)
                return blurred;
            var tex = UiKit.Texture("keyart_clean.jpg");
            if (tex == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return tex;
            var before = RenderTexture.active;
            Texture src = tex;
            RenderTexture last = null;
            int w = tex.width, h = tex.height;
            while (w > 320)
            {
                w /= 2;
                h = Math.Max(h / 2, 1);
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
                rt.filterMode = FilterMode.Bilinear;
                Graphics.Blit(src, rt);
                if (last != null)
                    RenderTexture.ReleaseTemporary(last);
                last = rt;
                src = rt;
            }
            int fh = Math.Max((int)Math.Round(160.0 * h / w, MidpointRounding.AwayFromZero), 1);
            var fin = RenderTexture.GetTemporary(160, fh, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(src, fin);
            RenderTexture.active = fin;
            var img = new Texture2D(160, fh, TextureFormat.RGBA32, false)
            {
                name = "KeyArtBlurred",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            img.ReadPixels(new Rect(0f, 0f, 160f, fh), 0, 0, false);
            img.Apply(false, true);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(fin);
            if (last != null)
                RenderTexture.ReleaseTemporary(last);
            blurred = img;
            return blurred;
        }

        /// <summary>make_logo: the logo for the top-right corner (place_logo), or null without the picture.</summary>
        public static UiTextureRect MakeLogo(string nodeName, Vector2 vs) => MakeLogo(nodeName, vs, PlaceLogo);

        /// <summary>The logo of the boot page and of the login page (PlaceBigLogo), or null without the picture.</summary>
        public static UiTextureRect MakeBigLogo(string nodeName, Vector2 vs) => MakeLogo(nodeName, vs, PlaceBigLogo);

        static UiTextureRect MakeLogo(string nodeName, Vector2 vs, Action<UiTextureRect, Vector2> place)
        {
            var tex = UiKit.Texture("logo.png");
            if (tex == null)
                return null;
            var lg = new UiTextureRect { name = nodeName };
            lg.Texture = tex;
            // expand_mode IGNORE_SIZE, STRETCH_KEEP_ASPECT; texture_filter LINEAR_WITH_MIPMAPS: the copy's mipmaps (UiImport)
            lg.StretchMode = UiTextureRect.STRETCH_KEEP_ASPECT;
            lg.pickingMode = PickingMode.Ignore;
            place(lg, vs);
            return lg;
        }

        static double LogoAspect(UiTextureRect lg) =>
            lg.Texture != null && lg.Texture.height > 0 ? (double)lg.Texture.width / lg.Texture.height : 3.4;

        /// <summary>place_logo: puts the logo small in the top-right corner of a `vs` screen: LOGO_W of its width (at
        /// most LOGO_MAX_H of its height), LOGO_RIGHT from the right edge, LOGO_TOP from the top. The offsets are
        /// Godot's (float32, each a whole pixel).</summary>
        public static void PlaceLogo(UiTextureRect lg, Vector2 vs)
        {
            double aspect = LogoAspect(lg);
            double w = Math.Min(vs.x * LOGO_W, vs.y * LOGO_MAX_H * aspect);
            float right = (float)-Round(vs.x * LOGO_RIGHT);
            float left = (float)(right - Round(w));
            float top = (float)Round(vs.y * LOGO_TOP);
            float bottom = (float)(top + Round(w / aspect));
            UiKit.Anchor(lg, 1f, 0f, 1f, 0f, left, top, right, bottom);
        }

        /// <summary>Puts the logo in the middle of the sky of the boot page's picture on a `vs` screen: BIG_TOP from the top, BIG_W of
        /// its width at most and BIG_H of its height, whole pixels. A name on one line and one on two both fit.</summary>
        public static void PlaceBigLogo(UiTextureRect lg, Vector2 vs)
        {
            double aspect = LogoAspect(lg);
            double w = Round(Math.Min(vs.x * BIG_W, vs.y * BIG_H * aspect));
            double left = -Round(w / 2.0), top = Round(vs.y * BIG_TOP);
            UiKit.Anchor(lg, 0.5f, 0f, 0.5f, 0f, (float)left, (float)top, (float)(left + w), (float)(top + Round(w / aspect)));
        }

        void BuildBoot(Vector2 viewport)
        {
            Backdrop(false);
            var lg = MakeBigLogo("BootLogo", viewport);     // on the picture itself, not moved by a camera's cutout: the login page has it there too
            if (lg != null)
                Add(lg);
            BuildWater();
            content = ContentLayer();
            text = SmallCaps("LOADING...", "ProgressText", 0f, 0.6f, -54f, -8f, 30, EDGE_X);
        }

        /// <summary>_content_layer: everything but the art, kept clear of a camera cutout (the art runs on under it).</summary>
        VisualElement ContentLayer()
        {
            var c = new VisualElement { name = "Content", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(c);
            Add(c);
            UiKit.KeepClearOfCutout(c);
            return c;
        }

        /// <summary>_small_caps: a line of caps with a soft dark shadow (the loading screens' text) in the content layer: from
        /// `left` to `right` of the width (`leftPx`, `rightPx` from there), `top` .. `bottom` px from where the water's place begins,
        /// in the middle of that height (vertical_alignment CENTER), one line cut at the label's edge with an ellipsis (clip_text,
        /// OVERRUN_TRIM_ELLIPSIS).</summary>
        Label SmallCaps(string s, string nodeName, float left, float right, float top, float bottom, int px, float leftPx = 0f, float rightPx = 0f, string font = "heavy")
        {
            const float y = (float)(1.0 - WATER_H);
            var l = UiKit.Shadowed(UiKit.Label(s, px, UiKit.TEXT, font), new Vector2(0f, 1f), new Color(0f, 0f, 0f, 0.8f));
            l.name = nodeName;
            UiKit.Anchor(l, left, y, right, y, leftPx, top, rightPx, bottom);
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.style.overflow = Overflow.Hidden;
            l.style.textOverflow = TextOverflow.Ellipsis;
            l.pickingMode = PickingMode.Ignore;
            content.Add(l);
            return l;
        }

        /// <summary>What the match's page says (Page), from the game as it stands now: _build_match's own reading. `lesson`: the topic (""
        /// the one whose turn it is: Loading.Tips.cs); `bay`: MONSOON BAY's (Loading.Bay.cs).</summary>
        Page ReadPage(string lesson, bool bay = false)
        {
            var game = Services.TryGet<GameState>(out var g) ? g : null;
            var session = Session?.Invoke();
            bool online = game != null && game.Online && session != null;
            string opponent = online ? session.Value.opponent ?? "" : "";
            long difficulty = game != null ? game.BotLevel() : 1L;
            bool warmUp = LobbyHooks.Online is LobbyOnline side && side.Behind.CardUp();       // (WARM UP WITH A BOT's match: its bot's level)
            if (warmUp)
                difficulty = SearchBehind.BotLevel(difficulty);
            var tm = game != null ? game.TeamMatch : null;
            if (bay || BayStart.Wanted)
                return BayPage(tm, LobbyRules.Difficulty(game));
            bool team = tm != null && !tm.IsEmpty();
            // (a seat of the match server, Searches.SeatMatch: Game.team_match holds the 1 vs 1's too, {size 1, online}; the
            // Godot game's 1 vs 1 is no team_match, its card the duel's)
            bool seat = team && GV.Truthy(tm.Get("online", false));
            bool duel = seat && GV.Int(tm.Get("size", 2L)) == 1;
            long rounds = game != null ? game.RoundsToWin(online || duel) : GameState.ROUNDS_TO_WIN;
            if (duel)
            {
                team = false;
                opponent = GV.Str(tm.Get("vs", ""));         // (the other player's name where the lobby knows it)
            }
            else if (team)
                rounds = seat && game.RoomRules.Count > 0 ? game.RoundsToWin(true) : TeamRoundsToWin();   // (a room's own number)
            bool first = LessonStart.Asked && !online && !team;                // (the led first round)
            var info = first ? LessonInfo() : team ? TeamInfo(tm, rounds)
                : MatchInfo(online || duel, opponent.Length != 0 ? opponent : "PLAYER", game != null && game.Practice && !online && !duel,
                    difficulty, rounds, !duel && online && session.Value.local);
            string d0 = warmUp ? WARM_UP_DESC : GV.Str(info["desc"]);
            long n = Math.Max(0L, game != null ? GV.Int(game.Profile.Get("matches", 0L)) : 0L);
            if (lesson == "")
                lesson = LessonOf(n = TakeTurn(n));
            if (TOPICS.ContainsKey(TopicForTest ?? ""))
                lesson = TopicForTest;
            return new Page
            {
                Match = tm,
                Topic = lesson,
                Tip = TipOf(lesson, n),
                Arena = Halls.Name(warmUp || first ? Maps.First : GameMaps.ToPlay(game, tm)),
                Info = info,
                Desc = d0,
                Rounds = (int)rounds,
                Share = seat || CoverAll ? CARD_SHARE : 1.0,
            };
        }

        /// <summary>
        /// _build_match, in our own order (Tools/ported_from/look.txt, THE LOADING PAGE): over the key art, dark and blurred, at the
        /// lower left where the match is played (the arena's name), what is played (MatchCard: the mode, the chips, one line) and
        /// the percent, over the water that rises at the page's foot; ONE tip at the right of the percent, about what the diagram
        /// shows (the tips live here, not at boot). Above, at the left, the topic's title and its line, right of it a big diagram of it drawn by us
        /// with dashed callouts (TeachCard), the logo small at the top right.
        /// </summary>
        void BuildMatch(Vector2 viewport)
        {
            Backdrop(true);
            var shade = new UiColorRect { Color = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.5f) };   // the blurred art dark behind the diagram
            shade.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(shade);
            Add(shade);
            BuildWater();
            content = ContentLayer();
            page = Mode == COVER ? PageAgain() : (last = ReadPage(""));
            topic = page.Topic;
            // The topic's title and line, top left.
            var head = new UiBox(true) { name = "TeachHead", pickingMode = PickingMode.Ignore };
            head.Separation = 2;
            head.style.position = Position.Absolute;
            head.style.left = 48f;
            head.style.top = 40f;
            content.Add(head);
            var words = topic == BAY_TOPIC ? BAY_WORDS : TOPICS[topic];
            var title = UiKit.Section(words.title, 32);
            title.name = "TeachTitle";
            head.AddChild(title);
            var sub = UiKit.Label(words.sub, 19, UiKit.TEXT_DIM, "semi");
            sub.name = "TeachSub";
            head.AddChild(sub);
            // Where and what is played, at the lower left, its foot over the percent: the arena's name, the match's own card
            // (the mode, the chips, one line).
            var foot = new VisualElement { name = "MatchFoot", pickingMode = PickingMode.Ignore };
            UiKit.Anchor(foot, 0f, 0f, 0.4f, (float)(1.0 - WATER_H), EDGE_X, 0f, 0f, -58f);
            foot.style.justifyContent = Justify.FlexEnd;
            content.Add(foot);
            var place = new UiBox(true) { name = "MatchPlace", pickingMode = PickingMode.Ignore };
            place.Separation = 4;
            foot.Add(place);
            var arena = UiKit.Shadowed(UiKit.Label(page.Arena, 46, UiKit.TEXT, "heavy"), new Vector2(0f, 2f), new Color(0f, 0f, 0f, 0.7f));
            arena.name = "MatchArena";
            arena.style.whiteSpace = WhiteSpace.NoWrap;
            UiLayout.SetSizeFlagsHorizontal(arena, UiLayout.SIZE_SHRINK_BEGIN);        // (no wider than its words)
            place.AddChild(arena);
            var card = new UiPanel { name = "MatchCard" };
            card.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.86f), 10, 1,
                new Color(1f, 1f, 1f, 0.1f), 12f));
            UiLayout.SetCustomMinimumSize(card, new Vector2(300f, 0f));
            UiLayout.SetSizeFlagsHorizontal(card, UiLayout.SIZE_SHRINK_BEGIN);
            place.AddChild(card);
            var bv = new UiBox(true);
            bv.Separation = 4;
            card.AddChild(bv);
            var tRow = new UiBox(false);
            tRow.Separation = 10;
            var badge = UiKit.Label(GStr.Format(" %s ", GV.Str(page.Info["badge"])), 14, UiKit.INK, "heavy");
            badge.name = "MatchBadge";
            // (Godot: the label's own "normal" box; the kit's labels draw no cut corners
            // (UiKit.SetLabelStyle), so the box is a plate under the label, MatchBadgePlate)
            var plate = new UiPanel { name = "MatchBadgePlate", pickingMode = PickingMode.Ignore };
            plate.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiKit.ACCENT, 5, 0, Color.clear, 4f));
            UiLayout.SetSizeFlagsVertical(plate, UiLayout.SIZE_SHRINK_CENTER);
            plate.AddChild(badge);
            tRow.AddChild(plate);
            var modeL = UiKit.Label(GV.Str(page.Info["mode"]), 24, UiKit.AMBER, "heavy");
            modeL.name = "MatchMode";
            tRow.AddChild(modeL);
            bv.AddChild(tRow);
            // HFlowContainer: the chips in rows, 4 px apart. Both it and the sentence under it are INSIDE_W wide whatever they
            // hold, as Godot's are (an autowrap sentence asks for no more than its minimum, a flow for no more than its widest
            // chip); here either would widen the card until it holds them in one line, over the diagram.
            var chips = new VisualElement { name = "MatchChips", pickingMode = PickingMode.Ignore };
            chips.style.flexDirection = FlexDirection.Row;
            chips.style.flexWrap = Wrap.Wrap;
            chips.style.marginBottom = -4f;
            chips.style.width = INSIDE_W;
            foreach (var c in (List<object>)page.Info["chips"])
            {
                var cp = new UiPanel();
                cp.AddThemeStyleboxOverride("panel", UiKit.Chamfer(new Color(1f, 1f, 1f, 0.1f), 4, 0, Color.clear, 8f, new string[0]));
                cp.style.marginRight = 4f;
                cp.style.marginBottom = 4f;
                cp.AddChild(UiKit.Label(GV.Str(c), 14, UiKit.TEXT, "bold"));
                chips.Add(cp);
            }
            bv.AddChild(chips);
            string d0 = page.Desc;
            bool said = d0.StartsWith("NO PLAYER FOUND", StringComparison.Ordinal);    // the team search found nobody: said plainly
            var desc = UiKit.Label(d0, said ? 16 : 14, said ? UiKit.ACCENT_LINE : UiKit.TEXT_DIM, said ? "heavy" : "semi");
            desc.name = "MatchDesc";
            desc.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(desc, new Vector2(INSIDE_W, 0f));
            desc.style.width = INSIDE_W;
            bv.AddChild(desc);
            // The logo, top right.
            var lg = MakeLogo("MatchLogo", viewport);
            if (lg != null)
                content.Add(lg);
            // The diagram, clear of the words at the left (its labels stand out at both its sides).
            var teach = TeachCard.New(topic, page.Rounds);
            UiKit.Anchor(teach, 0.42f, 0.17f, 0.79f, 0.77f);
            content.Add(teach);
            // The last line over the water: the percent, LOADING beside it; one tip at the right, under the diagram.
            pct = SmallCaps(PctText(Progress), "ProgressPct", 0f, 0f, -54f, -8f, 38, EDGE_X, EDGE_X + 92f);
            status = SmallCaps(LOADING_TEXT, "ProgressStatus", 0f, 0f, -48f, -8f, 17, EDGE_X + 96f, EDGE_X + 220f);
            tip = SmallCaps(page.Tip, "ProgressTip", 0.42f, 1f, -52f, -8f, TIP_SIZE, 0f, -EDGE_X, "bold");
            tip.style.unityTextAlign = TextAnchor.MiddleRight;
        }

        /// <summary>The word beside the percent of a match's loading.</summary>
        public const string LOADING_TEXT = "LOADING";

        /// <summary>The match card's line of a warm-up (new in Unity: the search goes on behind it).</summary>
        public const string WARM_UP_DESC = "A warm-up: nothing counts, and the search goes on.";

        /// <summary>The water's place at the page's foot, WATER_H of its height and over its whole width (under a camera cutout too):
        /// the bed, deep water that never changes (a plain ground: a test build has its line of numbers there, App DebugOverlay),
        /// and over it what is drawn with the shown progress. Touches pass through both.</summary>
        void BuildWater()
        {
            var bed = new UiColorRect { name = "WaterBed", Color = UiColor.WithAlpha(WATER_DEEP, 1f), pickingMode = PickingMode.Ignore };
            UiKit.Anchor(bed, 0f, 1f, 1f, 1f, 0f, -WATER_BED - 1f, 0f, 0f);        // (1 px up under the drawn water: no gap between them)
            Add(bed);
            bar = new Canvas2D { name = "ProgressLine", pickingMode = PickingMode.Ignore };
            UiKit.Anchor(bar, 0f, (float)(1.0 - WATER_H), 1f, 1f, 0f, 0f, 0f, -WATER_BED);
            bar.Draw += ci =>
            {
                drawnFrac = Math.Min(Stand, SHOWN_MAX);
                DrawWater(ci, ci.Size, drawnFrac);
            };
            Add(bar);
        }

        const double CREST = 4.0;                      // px: how high a wave stands over the water's level
        static readonly List<Vector2> crest = new List<Vector2>(256), body = new List<Vector2>(258);
        static readonly List<Color> depth = new List<Color>(258);

        /// <summary>The water's colours: the wave behind, the one before it (the picture shows through both near the top), and both
        /// where it is deep, over the bed.</summary>
        public static readonly Color WATER_BEHIND = UiColor.WithAlpha(UiKit.ACCENT_EDGE, 0.6f), WATER = UiColor.WithAlpha(UiKit.ACCENT, 0.66f),
            WATER_DEEP = UiColor.WithAlpha(Color.Lerp(UiKit.ACCENT_EDGE, UiKit.PAGE_BOTTOM, 0.4f), 0.95f);

        /// <summary>The progress as water in `ci` (`s`: its place): a dark wave behind, the teal one before it with a light edge, both
        /// clear at the top and deep at the foot. The waves run along as the water rises; nothing else moves them, so the
        /// page draws only when the progress changed. Allocates nothing.</summary>
        public static void DrawWater(ICanvas2D ci, Vector2 s, double frac)
        {
            double y = WaterTop(s.y, frac);
            Wave(ci, s, y - CREST * 0.8, 420.0, 0.35 - frac, WATER_BEHIND);
            Wave(ci, s, y, 330.0, frac * 1.5, WATER);
            ci.DrawPolyline(crest, UiKit.ACCENT_LINE, 2f, true);
        }

        /// <summary>Where the water's level stands in a place `h` high at the progress `frac`: from the top, room for the waves
        /// left.</summary>
        public static double WaterTop(double h, double frac) => 2.0 * CREST + (h - 2.0 * CREST) * (1.0 - WATER_LOW) * (1.0 - Clamp01(frac));

        static void Wave(ICanvas2D ci, Vector2 s, double y, double length, double turns, Color color)
        {
            UiKit.WavePoints(crest, 0.0, s.x, y, CREST, length, turns);
            body.Clear();
            body.AddRange(crest);
            body.Add(s);
            body.Add(new Vector2(0f, s.y));
            depth.Clear();
            for (int i = 0; i < crest.Count; i++) depth.Add(color);
            depth.Add(WATER_DEEP);
            depth.Add(WATER_DEEP);
            ci.DrawPolygon(body, depth);
        }

        // ---------------------------------------------------------------- the numbers

        static readonly string[] Percents = MakePercents();

        static string[] MakePercents()
        {
            var p = new string[100];
            for (int i = 0; i < p.Length; i++)
                p[i] = GStr.Format("%d%%", (long)i);
            return p;
        }

        /// <summary>pct_text: a percentage as the loading screens show it: whole percent, at most 99 (the screen is
        /// cut away when the load is complete, so 100 % never sits on screen). The texts are made once.</summary>
        public static string PctText(double p)
        {
            double f = Math.Floor(p * 100.0 + 0.0001);
            return Percents[f < 0.0 || double.IsNaN(f) ? 0 : f > 99.0 ? 99 : (int)f];
        }

        /// <summary>step_progress: the shown progress one frame on: eased toward `goal`, never back.</summary>
        public static double StepProgress(double shown, double goal, double delta, double rate)
        {
            double weight = Math.Min(1.0, delta * rate);
            return Math.Max(shown, shown + (goal - shown) * weight);
        }

        /// <summary>boot_step: one frame of the boot screen's bar: the shown progress `shown` toward the loads'
        /// `target`, under a time floor that keeps the bar empty for LOADING_S of the `visT` seconds shown and lets
        /// it fill by VISIBLE_MIN (`least`) at the earliest.</summary>
        public static double BootStep(double shown, double target, double visT, double delta, double least = VISIBLE_MIN)
        {
            double floorP = Clamp01((visT - LOADING_S) / (least - LOADING_S));
            return StepProgress(shown, Math.Min(target, floorP), delta, BOOT_RATE);
        }

        /// <summary>boot_complete: whether the boot load counts as complete: every file in, the screen seen
        /// VISIBLE_MIN (`least`) and the bar all but full.</summary>
        public static bool BootComplete(double shown, double target, double visT, double least = VISIBLE_MIN)
        {
            return target >= 1.0 && visT >= least && shown >= BOOT_DONE;
        }

        /// <summary>boot_text: the boot screen's one line over the water: LOADING... while the water still stands low (the
        /// first LOADING_S shown), then the percent. (Godot's says a last sentence once the files are in: Loading.Way.cs.)</summary>
        public static string BootText(double visT, double shown)
        {
            if (visT < LOADING_S || shown < 0.01)
                return "LOADING...";
            return PctText(shown);
        }

        static double Clamp01(double v) => v < 0.0 ? 0.0 : v > 1.0 ? 1.0 : v;

        // ---------------------------------------------------------------- the match card's words

        static string ModeNameOf(string m) => GameState.MODE_NAMES[m];

        static string Level(long difficulty) =>
            GameState.DIFFICULTY_NAMES[(int)Math.Clamp(difficulty, 0L, GameState.DIFFICULTY_NAMES.Count - 1L)];

        /// <summary>match_info: "What the match card says about the match being loaded: {"mode", "badge", "chips",
        /// "desc"}. Online it is LONE WOLF (FIRST TO n, 1 VS 1 ONLINE, the opponent's name), else TRAINING GROUND
        /// against the bot (FIRST TO n, 1 VS BOT, its level) or the target dummy."</summary>
        public static GDict MatchInfo(bool online, string opponent, bool dummy, long difficulty, long rounds, bool local = false)
        {
            if (online)
                return new GDict
                {
                    ["mode"] = ModeNameOf("lonewolf"), ["badge"] = "1 VS 1",
                    ["chips"] = new List<object> { GStr.Format("FIRST TO %d", rounds), local ? "1 VS 1 LOCAL" : "1 VS 1 ONLINE", "VS " + opponent },
                    ["desc"] = "Win the duel before the flood closes in.",
                };
            if (dummy)
                return new GDict
                {
                    ["mode"] = ModeNameOf("training"), ["badge"] = "TRAINING",
                    ["chips"] = new List<object> { "TARGET DUMMY", "ENDLESS HP", "NO FLOOD" },
                    ["desc"] = "Practise your aim: the dummy never goes down.",
                };
            return new GDict
            {
                ["mode"] = ModeNameOf("training"), ["badge"] = "1 VS 1",
                ["chips"] = new List<object> { GStr.Format("FIRST TO %d", rounds), "1 VS BOT", "BOT: " + Level(difficulty) },
                ["desc"] = "Win the duel before the flood closes in.",
            };
        }

        /// <summary>The card of the led first round (this game's own).</summary>
        public static GDict LessonInfo() => new GDict
        {
            ["mode"] = "YOUR FIRST ROUND", ["badge"] = "LEARN",
            ["chips"] = new List<object> { "5 STEPS", "1 EASY BOT", "NOTHING COUNTS" },
            ["desc"] = "Learn the buttons, then win your first fight.",
        };

        /// <summary>team_rounds_to_win: "The rounds a DUO / SQUAD match is played to: TeamArena.TEAM_ROUNDS_TO_WIN, or
        /// LW_ROUNDS_TO_WIN in test runs of the editor binary (never an exported game)" (IPlatform's "template").</summary>
        public static int TeamRoundsToWin()
        {
            if (Services.TryGet<IPlatform>(out var platform) && !platform.HasFeature("template"))
            {
                string test = Environment.GetEnvironmentVariable("LW_ROUNDS_TO_WIN") ?? "";
                if (test.Length > 0)
                    return (int)Math.Max(GStr.ToInt(test), 1L);
            }
            return TEAM_ROUNDS_TO_WIN;
        }

        /// <summary>
        /// team_info: "What the match card says about a DUO / SQUAD match (`tm`: Game.team_match): "2 VS 2" / "4 VS 4",
        /// FIRST TO n, and who plays: "WITH &lt;NAME&gt; VS BOTS" (a TEAM INVITE), "VS &lt;NAME&gt;" (a player found by
        /// the team search), "VS BOTS" (on this phone: TRAINING GROUND, or a search that found nobody, which says so:
        /// "NO PLAYER FOUND: YOUR TEAM VS BOTS")." A match server's seat has no roster: "WITH &lt;NAME&gt;" and
        /// "VS &lt;NAME&gt;" of the players this phone knows (Searches.PlayersOf), "VS PLAYER" for strangers.
        /// </summary>
        public static GDict TeamInfo(GDict tm, long rounds)
        {
            long n = GV.Int(tm.Get("size", 2L));
            string word = n <= 2 ? "DUO" : "SQUAD";
            long mine = GV.Int(tm.Get("my_slot", 0L));
            long myTeam = 0;
            string mate = "", foe = "";
            long level = 1;
            var roster = tm.Get("roster", null) as List<object> ?? new List<object>();
            foreach (var e in roster)
                if (e is GDict d && GV.Int(d.Get("slot", -1L)) == mine)
                    myTeam = GV.Int(d.Get("team", 0L));
            foreach (var e in roster)
            {
                if (!(e is GDict d))
                    continue;
                if (GV.Truthy(d.Get("bot", true)))
                    level = GV.Int(d.Get("diff", 1L));
                else if (GV.Int(d.Get("slot", -1L)) != mine)
                {
                    if (GV.Int(d.Get("team", 0L)) == myTeam)
                        mate = GV.Str(d.Get("name", "PLAYER"));
                    else
                        foe = GV.Str(d.Get("name", "PLAYER"));
                }
            }
            bool online = GV.Truthy(tm.Get("online", false));
            bool training = string.Equals(GV.Str(tm.Get("mode_id", "")), "training", StringComparison.Ordinal);
            var chips = new List<object> { GStr.Format("FIRST TO %d", rounds), GStr.Format("%d VS %d", n, n) };
            bool counter = GV.Truthy(tm.Get("shop", false));             // (GUN COUNTER: Arena.Shop.cs)
            string desc = counter ? "Spend your points before every round. Who lives keeps gun and armour."
                : "Knock the other team down, revive your teammates, win the round together.";
            if (online && roster.Count == 0)
            {
                // (a seat of the match server: the names this phone knows; both sides are players, never WITH <NAME> VS BOTS)
                GDict known = Searches.PlayersOf(tm);
                string with = GV.Str(known.Get("with", "")), vs = GV.Str(known.Get("vs", ""));
                if (with.Length != 0)
                    chips.Add(GStr.Format("WITH %s", with));
                chips.Add(GStr.Format("VS %s", vs.Length != 0 ? vs : "PLAYER"));
            }
            else if (online && mate.Length != 0)
                chips.Add(GStr.Format("WITH %s VS BOTS", mate));
            else if (online)
                chips.Add(GStr.Format("VS %s", foe.Length != 0 ? foe : "PLAYER"));
            else
            {
                chips.Add("VS BOTS");
                chips.Add("BOT: " + Level(level));
                if (!training)
                    desc = "NO PLAYER FOUND: YOUR TEAM VS BOTS";
            }
            return new GDict
            {
                ["mode"] = counter ? "GUN COUNTER" : ModeNameOf(training ? "training" : "lonewolf"), ["badge"] = word,
                ["chips"] = chips, ["desc"] = desc,
            };
        }

        /// <summary>roundf: halves away from zero.</summary>
        static double Round(double v) => Math.Round(v, MidpointRounding.AwayFromZero);

        // ---------------------------------------------------------------- the frame

        /// <summary>_process: one frame of `delta` seconds (the frame's real time, as Godot's process delta at time
        /// scale 1), then the studio mark's own frame (Godot processes a parent before its children: the screen sees
        /// the mark gone the frame after it ended). Allocates nothing: the line is drawn again only when its fraction
        /// changed, the text set only when it changed.</summary>
        public void Process(double delta)
        {
            if (bar == null)
                return;
            t += delta;
            if (Held && (heldFor -= delta) <= 0.0)
                ShowPicture();
            if (Mode == "boot")
                ProcessBoot(delta);
            else if (Mode == COVER)
                ProcessCover(delta);
            else
                ProcessMatch(delta);
            if (Math.Min(Stand, SHOWN_MAX) != drawnFrac)
                bar.QueueRedraw();
            sting?.Process(delta);
        }

        int cardFrames;                 // the match card's frames so far (its picture is on the screen by the third)
        double heldFor;                 // how long its picture still waits (s)

        /// <summary>Whether the match card is up and loads, and takes every touch, but is not seen yet (HoldPicture).</summary>
        public bool Held => heldFor > 0.0;

        /// <summary>The match card's picture comes after `seconds` only, or as the match's scene is asked for if that is sooner; its time
        /// runs from now on, so nothing takes longer. The lobby stays in sight meanwhile: it says OPPONENT FOUND
        /// (Lobby.LoadMatch).</summary>
        public void HoldPicture(double seconds)
        {
            heldFor = seconds;
            if (Held)
                PictureSeen(false);
        }

        void ShowPicture()
        {
            heldFor = 0.0;
            cardAt = Time.realtimeSinceStartupAsDouble;
            PictureSeen(true);
        }

        // (the card itself has no look of its own: seen or not, it lies over the lobby and takes the touches)
        void PictureSeen(bool on)
        {
            for (int i = 0; i < childCount; i++)
                this[i].style.visibility = on ? StyleKeyword.Null : new StyleEnum<Visibility>(Visibility.Hidden);
        }

        /// <summary>_process_match: the line eased toward its goal (the card's time over MATCH_MIN_S, of which a match of the match
        /// server's is CARD_SHARE: its scene's cover goes on from there; the arena is
        /// built when its scene loads: it counts as loaded once its GPU programs are there, ArenaPrepared), the percent over it;
        /// once the card has been up
        /// MATCH_MIN_S (and DelayForTest real seconds), or MATCH_MAX_S of real time at the latest, "A cut to the arena:
        /// the card goes with the lobby's scene, its percent short of 100" (ISceneFlow.GotoArena).</summary>
        void ProcessMatch(double delta)
        {
            bool loaded = leaving || ArenaPrepared(!Held && ++cardFrames > 2);       // (the programs' long frame waits for the picture)
            double goal = Clamp01(t / MATCH_MIN_S) * (loaded ? 1.0 : 0.85) * page.Share;
            Follow(goal, delta);
            double realS = (UiTime.TicksMs - startMs) / 1000.0;
            if (!leaving && realS >= DelayForTest && ((loaded && t >= MATCH_MIN_S) || realS >= MATCH_MAX_S))
            {
                leaving = true;
                if (Held)
                    ShowPicture();
                if (Services.TryGet<ISceneFlow>(out var flow))
                    flow.GotoArena();
                else
                    Debug.LogError("WolfArena: the match card is done, but no scene flow is registered (ISceneFlow): it stays");
            }
        }

        /// <summary>_process_boot: the boot screen's own time runs from when the mark is gone: LOADING... with the
        /// bar empty for LOADING_S, then the real progress with a time floor (seen at least VISIBLE_MIN), the percent
        /// over the bar; once the files are in, the login (or the lobby) is on its way at once, and the percent goes on with it
        /// (GoOn). The loads themselves run from the start, under the mark too. TIMEOUT_S counts real time
        /// (Time.get_ticks_msec: UiTime), so it never hangs. (The port's carry-over error, while it is open, holds
        /// the cut: the player reads it and closes it first.)</summary>
        void ProcessBoot(double delta)
        {
            bool markOn = MarkPlaying != null ? MarkPlaying() : IntroSting.Playing(this);
            if (!markOn)
                visT += delta;
            if (!Done)
            {
                target = loads != null ? loads.Poll() : 1.0;   // _poll_boot (no files: all in)
                Progress = BootStep(Progress, target, visT, delta, SeenAtLeast);
                if (BootComplete(Progress, target, visT, SeenAtLeast))
                {
                    Done = true;
                    FinishBoot();
                    ShowCarryOverNotice();      // a line that came during the boot
                }
                else if ((UiTime.TicksMs - startMs) / 1000.0 > TIMEOUT_S)   // real time: never hangs
                {
                    Done = true;
                    Mark("boot timeout");
                    FinishBoot();
                    ShowCarryOverNotice();
                }
            }
            GoOn(delta);
            string line = BootText(visT, way);
            if (!string.Equals(text.text, line, StringComparison.Ordinal))
                text.text = line;
            if (Done && !leaving && !HoldForTest && !markOn && notice == null)
            {
                leaving = true;
                // A cut: the next screen's first frame is drawn on the start's own ground (Palette.ClearColor).
                if (Services.TryGet<ISceneFlow>(out var flow))
                {
                    wentOn = true;
                    flow.GotoLogin();
                }
                else
                    Debug.LogError("WolfArena: the boot screen is done, but no scene flow is registered (ISceneFlow): it stays");
            }
        }

        /// <summary>_finish_boot: every finished file into the cache that outlives the screen; files still loading
        /// (only after a timeout) are left to it. Godot's also gives each sound to Audio.stream, ready to play. Not here: the
        /// cache holds each sound's clip without its data (the import preloads none), nothing of it read or unpacked yet.
        /// Audio.Stream does that when a sound is first asked for, a menu's at its first play, a match's under its LOADING
        /// card (Audio.ReadyForMatch); one that the import keeps packed is unpacked as it plays.
        /// Then the arena's shader warm-up under the root (StartShaderWarmup, sp-fixnow, or as WarmUp has it), but not for a test that holds the
        /// screen or an automated run (Game.autotest: IntroSting.AutomatedRun). Not here yet:
        /// CharacterModel.extra_animations (character_model.gd waits for the hero lane, PLAN 0.2).</summary>
        void FinishBoot()
        {
            int kept = 0, pending = 0;
            loads?.Finish(out kept, out pending);
            if (pending == 0)
                Mark(GStr.Format("boot loaded %d files in %.1fs", (long)kept, t));
            else
                Mark(GStr.Format("boot timeout: %d files still loading", (long)pending));
            // "The arena's shaders compile now, under the boot screen, not in a match's first frames (an online match
            // waits for a loading phone only so long). Under the root: it outlives the boot."
            if (!HoldForTest && !IntroSting.AutomatedRun)
                (WarmUp ?? StartShaderWarmup)?.Invoke();
        }

        /// <summary>game.gd mark(): "[LoneWolf] <what>" once per run (the emulator test reads these from the log):
        /// GameMarks.Mark, the marks every screen shares.</summary>
        internal static void Mark(string what) => GameMarks.Mark(what);

        /// <summary>Tests only: the marks already logged are forgotten (game.gd's _marks of a new run).</summary>
        public static void ResetMarksForTests()
        {
            GameMarks.ResetForTests();
            wentOn = false;
        }

        /// <summary>
        /// TeachCard: "The teaching diagram (ours, drawn): ZONE the arena from above with the closing ring, SHIELD WALL
        /// a fighter crouched behind a wall with shots stopping on it, ROUNDS the score band; each with dashed teal
        /// callouts to short labels." In the game's own look (Tools/ported_from/look.txt): the wall, the fighter and the medkit
        /// are the signs of the match's own buttons, water stands round the ring. Drawn once (touches pass through it).
        /// </summary>
        public static partial class TeachCard
        {
            static readonly List<Vector2> dashes = new List<Vector2>(64);
            static readonly Vector2[] tri = new Vector2[3];
            const double CUT = 18.0;

            /// <summary>The diagram of `topic` (a key of TOPICS) on a canvas of its own (node "TeachCard"); ROUNDS shows
            /// `rounds` pips a side.</summary>
            public static Canvas2D New(string topic, int rounds)
            {
                var c = new Canvas2D { name = "TeachCard", pickingMode = PickingMode.Ignore };
                c.Draw += ci => Paint(ci, topic, rounds);
                return c;
            }

            /// <summary>_draw: the dark card, a house plate with a thin line round it, then the topic's drawing.</summary>
            public static void Paint(ICanvas2D ci, string topic, int rounds)
            {
                var r = new Rect(Vector2.zero, ci.Size);
                HudDraw.CutPlate(ci, r, CUT, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.88f));
                HudDraw.CutEdge(ci, r, CUT, UiColor.WithAlpha(UiKit.TEXT, 0.4f), 2.0);
                switch (topic)
                {
                    case "wall":
                        Wall(ci, r);
                        break;
                    case "rounds":
                        RoundsBand(ci, r, rounds);
                        break;
                    case BAY_TOPIC:
                        Places(ci, r);
                        break;
                    default:
                        Zone(ci, r);
                        break;
                }
            }

            static Vector2 FromAngle(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));

            /// <summary>CanvasItem.draw_dashed_line (aligned, not antialiased): dashes of `dash` px, as far apart, the
            /// first and the last at the ends.</summary>
            public static void DashedLine(ICanvas2D ci, Vector2 from, Vector2 to, Color color, float width, float dash)
            {
                float length = (to - from).magnitude;
                Vector2 step = dash * (to - from).normalized;
                if (length < dash || step == Vector2.zero)
                {
                    ci.DrawLine(from, to, color, width);
                    return;
                }
                int steps = Mathf.CeilToInt(length / dash);
                if (steps % 2 == 0)
                    steps--;
                Vector2 off = from + (to - from).normalized * (length - steps * dash) / 2f;
                dashes.Clear();
                for (int i = 0; i < steps; i += 2)
                {
                    dashes.Add(i == 0 ? from : off);
                    dashes.Add(i == steps - 1 ? to : off + step);
                    off += step * 2f;
                }
                ci.DrawMultiline(dashes, color, width);
            }

            static void Callout(ICanvas2D ci, Vector2 at, Vector2 to, string text)
            {
                DashedLine(ci, at, to, UiKit.ACCENT_LINE, 3f, 9f);
                ci.DrawCircle(at, 5f, UiKit.ACCENT_LINE);
                bool right = to.x >= at.x;
                HudDraw.Text(ci, text, to + new Vector2(right ? 8f : -8f, 0f), 18, UiKit.TEXT, right ? 0 : 2, 3, "heavy");
            }

            static readonly (float x, float y, float wide, float tall, Color c)[] Blocks =
            {
                (0.12f, 0.15f, 0.22f, 0.1f, new Color(0.588f, 0.408f, 0.353f)), (0.6f, 0.12f, 0.1f, 0.24f, new Color(0.42f, 0.498f, 0.439f)),
                (0.18f, 0.66f, 0.1f, 0.22f, new Color(0.561f, 0.502f, 0.412f)), (0.58f, 0.7f, 0.26f, 0.1f, new Color(0.333f, 0.412f, 0.361f)),
                (0.42f, 0.42f, 0.14f, 0.14f, new Color(0.812f, 0.769f, 0.671f)),
            };

            /// <summary>The hall's dry floor, the muddy water round it, and the foam on its edge.</summary>
            public static readonly Color FLOOR = new Color(0.180f, 0.216f, 0.220f), WATER = new Color32(0x6A, 0x5C, 0x3A, 0xFF), FOAM = new Color32(0xF3, 0xEB, 0xD8, 0xFF);
            const int WAVES = 13;
            static readonly List<Vector2> wave = new List<Vector2>(128);

            static void Zone(ICanvas2D ci, Rect r)
            {
                var c = r.center;
                float s = Mathf.Min(r.width, r.height);
                // the hall from above: water over its floor, a round of it dry; its containers stand in both
                var floorR = new Rect(c - new Vector2(s * 0.42f, s * 0.42f), new Vector2(s * 0.84f, s * 0.84f));
                var ringC = c + new Vector2(s * 0.05f, s * 0.03f);
                float ringR = s * 0.3f;
                ci.DrawRect(floorR, WATER);
                for (int i = 0; i < WAVES; i++)
                {
                    UiKit.WavePoints(wave, floorR.x, floorR.xMax, floorR.y + floorR.height * (i + 0.5f) / WAVES, 2.5, s * 0.14f, i * 0.37);
                    ci.DrawPolyline(wave, UiColor.WithAlpha(UiKit.TEXT, 0.22f), 1.5f, true);
                }
                ci.DrawCircle(ringC, ringR, FLOOR);
                foreach (var b in Blocks)
                    ci.DrawRect(new Rect(floorR.position + Vector2.Scale(new Vector2(b.x, b.y), floorR.size),
                        Vector2.Scale(new Vector2(b.wide, b.tall), floorR.size)), b.c);
                // the water's edge: a torn line of foam, streaks of it on the water behind; and where it closes to
                wave.Clear();
                for (int i = 0; i <= 96; i++)
                {
                    float a = Mathf.PI * 2f * (i % 96) / 96f;
                    wave.Add(ringC + FromAngle(a) * (ringR + s * (0.006f * Mathf.Sin(9f * a) + 0.005f * Mathf.Sin(17f * a + 1f))));
                }
                ci.DrawPolyline(wave, FOAM, 5f, true);
                for (int i = 0; i < 11; i++)
                {
                    float a = i * 0.58f;
                    ci.DrawArc(ringC, ringR + s * (0.026f + 0.011f * (i % 3)), a, a + 0.2f + 0.07f * (i % 4), 9, UiColor.WithAlpha(FOAM, 0.55f), 2.5f, true);
                }
                ci.DrawArc(ringC, ringR * 0.45f, 0f, Mathf.PI * 2f, 48, UiColor.WithAlpha(FOAM, 0.6f), 2f, true);
                for (int i = 0; i < 4; i++)
                {
                    float a = Mathf.PI * 2f * i / 4f + 0.6f;
                    var p0 = ringC + FromAngle(a) * ringR * 0.92f;
                    var p1 = ringC + FromAngle(a) * ringR * 0.55f;
                    ci.DrawLine(p0, p1, UiColor.WithAlpha(FOAM, 0.75f), 2f, true);
                    tri[0] = p1;
                    tri[1] = p1 + FromAngle(a + 2.6f) * 9f;
                    tri[2] = p1 + FromAngle(a - 2.6f) * 9f;
                    ci.DrawColoredPolygon(tri, UiColor.WithAlpha(FOAM, 0.75f));
                }
                Callout(ci, ringC + new Vector2(-ringR * 0.66f, ringR * 0.05f), new Vector2(r.x - 30f, r.y + r.height * 0.55f), "DRY GROUND");
                Callout(ci, ringC + FromAngle(-0.7f) * ringR, new Vector2(r.xMax + 30f, r.y + r.height * 0.18f), "IT CLOSES IN");
                Callout(ci, floorR.position + Vector2.Scale(floorR.size, new Vector2(0.92f, 0.92f)),
                    new Vector2(r.xMax + 30f, r.y + r.height * 0.82f), "WATER: YOU LOSE HP");
            }

            /// <summary>The signs on the wall's drawing, those of the match's own buttons, and the part of its (square) picture each
            /// one fills, in shares of it: they stand on the ground by it.</summary>
            public static readonly (string name, Rect part) BAGS = ("v_wall", Part(10, 33, 183, 159, 192)),
                LOW = ("stance_crouch", Part(32, 15, 224, 241, 256)), KIT = ("v_medkit", Part(21, 18, 171, 162, 192));

            static Rect Part(int x0, int y0, int x1, int y1, float side) => Rect.MinMaxRect(x0 / side, y0 / side, x1 / side, y1 / side);

            /// <summary>`sign` on the ground `g`, `high` px high, from `left` on, looking the other way when `turned`; where it is.</summary>
            static Rect Stand(ICanvas2D ci, (string name, Rect part) sign, float left, float g, float high, Color col, bool turned = false)
            {
                Rect part = sign.part;
                float side = high / part.height;
                var at = new Rect(left, g - high, side * part.width, high);
                Texture picture = HudDraw.Tex(sign.name);
                if (picture != null)                               // (a negative width: the picture mirrored, Godot's own rule)
                    ci.DrawTextureRect(picture, new Rect(at.x - side * (turned ? 1f - part.xMax : part.x), at.y - side * part.y, turned ? -side : side, side), col);
                return at;
            }

            static void Wall(ICanvas2D ci, Rect r)
            {
                float g = r.y + r.height * 0.84f, tall = Mathf.Min(r.width * 0.34f, r.height * 0.5f);
                ci.DrawRect(new Rect(r.x + 6f, g, r.width - 12f, r.yMax - g - 6f), UiKit.CARD);
                // from the left: a medkit, the fighter low behind the wall, the wall of sand bags
                Rect kit = Stand(ci, KIT, r.x + 18f, g, tall * 0.24f, HudDraw.HEAL_GREEN);
                Rect low = Stand(ci, LOW, kit.xMax + 10f, g, tall * 0.66f, HudDraw.BLUE, true);
                Rect wall = Stand(ci, BAGS, low.xMax + 6f, g, tall, UiKit.AMBER);
                // shots from the right stop on it, one at each of its lower rows
                for (int i = 0; i < 3; i++)
                {
                    float y = wall.y + wall.height * (0.47f + 0.22f * i);
                    DashedLine(ci, new Vector2(r.xMax - 16f, y - 10f + i * 6f), new Vector2(wall.xMax + 5f, y), HudDraw.ORANGE, 2.5f, 10f);
                    ci.DrawCircle(new Vector2(wall.xMax + 3f, y), 4f, UiKit.TEXT);
                }
                Callout(ci, new Vector2(wall.x + wall.width * 0.7f, wall.y + 6f), new Vector2(r.xMax + 30f, r.y + r.height * 0.16f), "SHIELD WALL");
                Callout(ci, new Vector2(kit.center.x, kit.y), new Vector2(r.x - 30f, r.y + r.height * 0.5f), "HEAL BEHIND IT");
                Callout(ci, new Vector2(wall.xMax + 3f, wall.y + wall.height * 0.91f), new Vector2(r.xMax + 30f, r.y + r.height * 0.88f), "SHOTS STOP HERE");
            }

            /// The strip at the top of a match, large: the clock, a drop for each round a side needs, the won ones full.
            static void RoundsBand(ICanvas2D ci, Rect r, int rounds)
            {
                var c = r.center;
                var band = new Rect(r.x + r.width * 0.06f, c.y - 44f, r.width * 0.88f, 88f);
                int n = Mathf.Clamp(rounds, 1, 9);
                HudDraw.StripPicture(ci, band, "1:05", Mathf.Min(n - 1, 3), Mathf.Min(n - 1, 2), n);
                var half = new Vector2(0f, (float)HudDraw.StripDropHeight(band, n) * 0.6f);
                Callout(ci, HudDraw.StripDrop(band, -1, 0, n) + half, new Vector2(r.x - 30f, r.y + r.height * 0.8f), "YOUR ROUNDS");
                Callout(ci, HudDraw.StripDrop(band, 1, 0, n) - half, new Vector2(r.xMax + 30f, r.y + r.height * 0.15f), "THEIRS");
                Callout(ci, HudDraw.StripDrop(band, 1, n - 1, n) + half, new Vector2(r.xMax + 30f, r.y + r.height * 0.86f),
                    GStr.Format("FIRST TO %d WINS", (long)n));
            }
        }
    }
}
