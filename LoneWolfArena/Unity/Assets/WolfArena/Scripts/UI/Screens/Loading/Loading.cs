using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/loading.gd (pin 19eeff1), class Loading: the BOOT screen, the Godot game's main scene, built in code
    /// by the Loading scene's entry (App LoadingEntry). loading.gd: "BOOT: on launch the studio mark (IntroSting)
    /// plays on top; then this screen is cut in (no fade): ONE static key art (assets/ui/keyart_clean.jpg, a soft
    /// dark vignette over its foot), the logo small in the top-right corner (make_logo / place_logo: about 18 % of
    /// the width) and a hair-thin progress line near the bottom (draw_line_bar: a 4 px fill on an 8 px hatched
    /// track, 86 % of the width, 4.5 % above the bottom edge, a spark at its head) with one line of small white caps
    /// centred over it (boot_text): LOADING... while the bar is still empty, then the percent, then the last status
    /// sentence once the files are in. No tips and no version here (the version is on the login screen, the tips on
    /// the match card). Meanwhile the heavy resources (character + animation GLBs, the props the arena and the
    /// fighters use, every sound) load on worker threads [...] Then a cut to Game.goto_login() (the guest login, or
    /// the lobby). It never hangs: after TIMEOUT_S it moves on anyway [...] The screen's own times (LOADING_S,
    /// VISIBLE_MIN, STATUS_S) count from when the mark is gone [...] The percent never runs backwards
    /// (step_progress) and never reads 100 % (pct_text: the screen is cut away when the load is complete)."
    /// The loads are IBootLoads (BootLoads: Resources.LoadAsync, kept by the LoadingCache); the way on is
    /// ISceneFlow.GotoLogin (App's SceneFlow: game.gd goto_login); the studio mark is IntroSting (intro_sting.gd),
    /// over the screen from its start, run in the screen's frame. Not here yet: the MATCH card (Loading.start_match,
    /// _build_match, TeachCard, _process_match: the lobby's way into a match, ported with the lobby's mode dialogs).
    /// Game.autotest (automated runs of the Godot editor binary) has no Unity counterpart: the boot always runs (the
    /// UI tests skip the mark as Godot's automated runs do: IntroSting.AutomatedRun). The port's own addition (PLAN
    /// 2.5b): while GameState.Unreadable has a line (a Godot file this build could not read, kept read-only), the
    /// carry-over error (CarryOverNotice) is over the screen from its start (under the studio mark while it plays),
    /// or from when the load is complete for a line that came during the boot, and the cut waits until the player
    /// has closed it.
    /// </summary>
    public sealed class Loading : VisualElement
    {
        public const double TIMEOUT_S = 12.0;
        public const double LOADING_S = 0.3;           // boot: LOADING... with the bar empty, once the mark is gone
        public const double VISIBLE_MIN = 1.0;         // boot: the bar's time floor (the screen is seen at least this long)
        public const double STATUS_S = 0.3;            // boot: the last status sentence before the cut
        public const string LAST_STATUS = "PREPARING THE ARENA...";
        public const double MATCH_MIN_S = 1.2;
        public const double MATCH_MAX_S = 6.0;

        /// <summary>Prop GLBs loaded at boot. forklift and tank have no GLB yet (the map builds them from boxes and
        /// the loader skips missing files).</summary>
        public static readonly ReadOnlyCollection<string> PROPS = Array.AsReadOnly(new[]
        {
            "container", "container_40", "container_open", "crate", "wall_bay", "wall_column", "rollup_door",
            "roof_truss", "lamp_tube", "barrel", "pallet", "bollard", "fire_cabinet", "forklift", "tank",
            "weapon_ar", "weapon_smg", "weapon_sg", "weapon_pistol", "weapon_sniper", "medkit", "grenade", "shield_wall",
        });

        /// <summary>The match card's tips (one under its progress line, in capitals).</summary>
        public static readonly ReadOnlyCollection<string> TIPS = Array.AsReadOnly(new[]
        {
            "Hold FIRE and drag to keep aiming while you shoot.",
            "Headshots hit 2 to 4 times harder, legs take less. Aim for the head.",
            "A medkit heals 75 HP over 4 seconds. Firing cancels it.",
            "One tap on WALL puts up a shield wall. Tap the frag, then FIRE to throw it.",
            "Put up a shield wall, then heal behind it.",
            "Push the joystick past the ring to sprint.",
            "Pick the gun in the prep: a 1 VS 1 shares it (15 s), DUO and SQUAD pick their own (10 s).",
            "In a 1 VS 1 a gun picked for two rounds rests for the 4 rounds after.",
            "Magazine empty up close? SWITCH to the WREN 9 sidearm: quicker than a reload.",
            "The first 20 seconds the zone covers the hall; then it closes until the clock runs out. Stay inside.",
            "Crouch or go prone to make yourself a smaller target.",
            "A frag does up to 150 damage after a 3-second fuse. A vest stops a third of it.",
        });

        // The progress line: x from BAR_X over BAR_W of the width, its centre BAR_Y down (boot); on the match card a
        // little higher and shorter (MATCH_BAR_Y, MATCH_BAR_W) with the percent right of its end, the status over it
        // and the tip under it.
        public const double BAR_X = 0.07;
        public const double BAR_W = 0.86;
        public const double BAR_Y = 0.955;
        public const double MATCH_BAR_Y = 0.913;
        public const double MATCH_BAR_W = 0.826;
        public const double TRACK = 8.0;               // the hatched track's height (px)
        public const double FILL = 4.0;                // the fill's height (px)
        public const double SHOWN_MAX = 0.99;          // the line and the percent stop short of full: the screen is cut away
        public const double BOOT_RATE = 10.0;          // boot: how fast the shown progress follows its goal (1/s)
        public const double BOOT_DONE = 0.97;          // boot: the shown progress at which the load counts as complete
        // The logo in the top-right corner (boot, match card, login): its width a share of the screen's, at most
        // LOGO_MAX_H of the height, LOGO_RIGHT from the right edge, LOGO_TOP from the top.
        public const double LOGO_W = 0.18;
        public const double LOGO_MAX_H = 0.12;
        public const double LOGO_RIGHT = 0.06;
        public const double LOGO_TOP = 0.022;

        /// <summary>static var hold_for_test: screenshot tours set this to keep the boot screen up (no way on).</summary>
        public static bool HoldForTest;

        /// <summary>"boot" (the boot screen); "match" is the match card's, not ported yet.</summary>
        public string Mode = "boot";
        /// <summary>The shown progress, 0..1 (smoothed, never goes back).</summary>
        public double Progress;
        public bool Done;

        /// <summary>IntroSting.playing(self): whether the studio mark still plays over the screen (its times wait for
        /// it). Null: the screen's own mark (IntroSting.Playing); tests put a timeline's model of the mark here.</summary>
        public Func<bool> MarkPlaying;

        double target;
        double t;
        double visT;                  // boot: seconds shown (the mark gone)
        double doneAt;                // boot: visT when the load was complete
        bool leaving;
        long startMs;
        double drawnFrac = -1.0;
        IBootLoads loads;
        CarryOverNotice notice;       // the carry-over error over the screen (null: none open)
        IntroSting sting;             // the studio mark (null: none, an automated run)
        VisualElement content;        // everything but the art, kept clear of a camera cutout
        Canvas2D bar;
        Label text;                   // boot: the one line over the bar

        /// <summary>The key art (null without its picture).</summary>
        public UiTextureRect Art { get; private set; }

        /// <summary>The progress line (drawn by DrawLineBar).</summary>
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

        /// <summary>
        /// loading.gd _ready for the boot screen: full screen, taking the touches (mouse_filter STOP), "[LoneWolf]
        /// boot screen", the screen built for a canvas of `viewport` (get_viewport_rect().size: UiRoot.CanvasSize),
        /// the studio mark on top (IntroSting.play_over: the loads below run under it), then the loads started
        /// (`bootLoads`; none: nothing to wait for). The carry-over error goes over the screen, under the mark, when
        /// GameState.Unreadable has a line.
        /// </summary>
        public void Ready(IBootLoads bootLoads, Vector2 viewport)
        {
            UiKit.FullRect(this);
            pickingMode = PickingMode.Position;
            startMs = UiTime.TicksMs;
            if (Mode != "boot")
                throw new NotSupportedException("loading.gd's match card is not ported yet (mode " + Mode + ")");
            Mark("boot screen");
            BuildBoot(viewport);
            sting = IntroSting.PlayOver(this);      // the studio mark on top: the loads below run under it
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

        /// <summary>_backdrop: the key art over the whole screen (cover), static and sharp at boot; a light shade at
        /// the top (the logo) and a soft dark vignette over the foot (the progress line). (The match card's blurred
        /// art comes with the card.)</summary>
        void Backdrop()
        {
            var bg = new UiColorRect { Color = new Color(0.06f, 0.05f, 0.08f) };
            UiKit.FullRect(bg);
            Add(bg);
            var tex = UiKit.Texture("keyart_clean.jpg");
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
                (0.86f, new Color(0f, 0f, 0f, 0f)), (1f, new Color(0f, 0f, 0f, 0.7f)),
            });
            UiKit.FullRect(shade);
            Add(shade);
        }

        /// <summary>make_logo: the logo for the top-right corner (place_logo), or null without the picture.</summary>
        public static UiTextureRect MakeLogo(string nodeName, Vector2 vs)
        {
            var tex = UiKit.Texture("logo.png");
            if (tex == null)
                return null;
            var lg = new UiTextureRect { name = nodeName };
            lg.Texture = tex;
            // expand_mode IGNORE_SIZE, STRETCH_KEEP_ASPECT; texture_filter LINEAR_WITH_MIPMAPS: the copy's mipmaps (UiImport)
            lg.StretchMode = UiTextureRect.STRETCH_KEEP_ASPECT;
            lg.pickingMode = PickingMode.Ignore;
            PlaceLogo(lg, vs);
            return lg;
        }

        /// <summary>place_logo: puts the logo small in the top-right corner of a `vs` screen: LOGO_W of its width (at
        /// most LOGO_MAX_H of its height), LOGO_RIGHT from the right edge, LOGO_TOP from the top. The offsets are
        /// Godot's (float32, each a whole pixel).</summary>
        public static void PlaceLogo(UiTextureRect lg, Vector2 vs)
        {
            double aspect = 3.4;
            if (lg.Texture != null && lg.Texture.height > 0)
                aspect = (double)lg.Texture.width / lg.Texture.height;
            double w = Math.Min(vs.x * LOGO_W, vs.y * LOGO_MAX_H * aspect);
            float right = (float)-Round(vs.x * LOGO_RIGHT);
            float left = (float)(right - Round(w));
            float top = (float)Round(vs.y * LOGO_TOP);
            float bottom = (float)(top + Round(w / aspect));
            UiKit.Anchor(lg, 1f, 0f, 1f, 0f, left, top, right, bottom);
        }

        void BuildBoot(Vector2 viewport)
        {
            Backdrop();
            content = ContentLayer();
            var lg = MakeLogo("BootLogo", viewport);
            if (lg != null)
                content.Add(lg);
            BuildLine(BAR_Y, BAR_W);
            text = SmallCaps("LOADING...", "ProgressText", 0.2f, 0.8f, (float)BAR_Y, -34f, -10f);
            text.style.unityTextAlign = TextAnchor.MiddleCenter;   // horizontal_alignment CENTER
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

        /// <summary>_small_caps: a line of small white caps with a soft dark shadow (the loading screens' text) in the
        /// content layer: from `left` to `right` of the width, `top` .. `bottom` px about `y` of the height, in the
        /// middle of that height (vertical_alignment CENTER), one line cut at the label's edge with an ellipsis
        /// (clip_text, OVERRUN_TRIM_ELLIPSIS).</summary>
        Label SmallCaps(string s, string nodeName, float left, float right, float y, float top, float bottom, int px = 16)
        {
            var l = UiKit.Shadowed(UiKit.Label(s, px, UiKit.TEXT, "heavy"), new Vector2(0f, 1f), new Color(0f, 0f, 0f, 0.8f));
            l.name = nodeName;
            UiKit.Anchor(l, left, y, right, y, 0f, top, 0f, bottom);
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.style.overflow = Overflow.Hidden;
            l.style.textOverflow = TextOverflow.Ellipsis;
            l.pickingMode = PickingMode.Ignore;
            content.Add(l);
            return l;
        }

        /// <summary>_build_line: the progress line, `w` of the width from BAR_X, its centre `y` down, drawn by
        /// draw_line_bar with the shown fraction (touches pass through it).</summary>
        void BuildLine(double y, double w)
        {
            bar = new Canvas2D { name = "ProgressLine", pickingMode = PickingMode.Ignore };
            UiKit.Anchor(bar, (float)BAR_X, (float)y, (float)(BAR_X + w), (float)y, 0f, (float)(-TRACK * 0.5), 0f, (float)(TRACK * 0.5));
            bar.Draw += ci =>
            {
                drawnFrac = Math.Min(Progress, SHOWN_MAX);
                DrawLineBar(ci, ci.Size, drawnFrac);
            };
            content.Add(bar);
        }

        static readonly List<Vector2> Hatch = new List<Vector2>(1024);

        /// <summary>draw_line_bar: the line in `ci` (`s`: the track): a near-black track with fine diagonal hatching,
        /// the fill FILL px tall through its middle in the accent yellow with a lighter top edge, and at the fill's
        /// head a small bright spark with a few short ticks trailing it. (GDScript's numbers are doubles, the
        /// vectors and colours float32: computed so, cast where Godot stores them.)</summary>
        public static void DrawLineBar(ICanvas2D ci, Vector2 s, double frac)
        {
            ci.DrawRect(new Rect(0f, 0f, s.x, s.y), new Color(0.07f, 0.07f, 0.08f, 0.9f));
            Hatch.Clear();
            double x = 0.0;
            while (x + s.y <= s.x)
            {
                Hatch.Add(new Vector2((float)x, s.y));
                Hatch.Add(new Vector2((float)(x + s.y), 0f));
                x += 4.0;
            }
            if (Hatch.Count >= 2)
                ci.DrawMultiline(Hatch, new Color(1f, 1f, 1f, 0.07f), 1f);
            double w = s.x * (frac < 0.0 ? 0.0 : frac > 1.0 ? 1.0 : frac);
            if (w < 1.0)
                return;
            double y0 = (s.y - FILL) * 0.5;
            ci.DrawRect(new Rect(0f, (float)y0, (float)w, (float)FILL), UiKit.ACCENT);
            ci.DrawRect(new Rect(0f, (float)y0, (float)w, 1f), new Color(1f, 0.88f, 0.5f, 0.95f));
            var head = new Vector2((float)w, (float)(s.y * 0.5));
            ci.DrawCircle(head, 8f, new Color(1f, 0.78f, 0.3f, 0.2f));
            ci.DrawCircle(head, 2.5f, new Color(1f, 0.97f, 0.86f));
            for (int i = 0; i < 3; i++)
            {
                double tx = w - 5.0 - i * 5.0;
                if (tx <= 1.0)
                    break;
                var c = new Color(1f, 0.9f, 0.6f, (float)(0.6 - i * 0.16));
                ci.DrawLine(new Vector2((float)tx, (float)(y0 - 3.0)), new Vector2((float)tx, (float)(y0 - 1.0)), c, 1f);
                ci.DrawLine(new Vector2((float)(tx - 2.5), (float)(y0 + FILL + 1.0)), new Vector2((float)(tx - 2.5), (float)(y0 + FILL + 3.0)), c, 1f);
            }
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
        /// it fill by VISIBLE_MIN at the earliest.</summary>
        public static double BootStep(double shown, double target, double visT, double delta)
        {
            double floorP = Clamp01((visT - LOADING_S) / (VISIBLE_MIN - LOADING_S));
            return StepProgress(shown, Math.Min(target, floorP), delta, BOOT_RATE);
        }

        /// <summary>boot_complete: whether the boot load counts as complete: every file in, the screen seen
        /// VISIBLE_MIN and the bar all but full.</summary>
        public static bool BootComplete(double shown, double target, double visT)
        {
            return target >= 1.0 && visT >= VISIBLE_MIN && shown >= BOOT_DONE;
        }

        /// <summary>boot_text: the boot screen's one line over the bar: LOADING... while the bar is still empty (the
        /// first LOADING_S shown), then the percent, then the last status sentence once the files are in.</summary>
        public static string BootText(double visT, double shown, bool complete)
        {
            if (complete)
                return LAST_STATUS;
            if (visT < LOADING_S || shown < 0.01)
                return "LOADING...";
            return PctText(shown);
        }

        static double Clamp01(double v) => v < 0.0 ? 0.0 : v > 1.0 ? 1.0 : v;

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
            ProcessBoot(delta);
            if (Math.Min(Progress, SHOWN_MAX) != drawnFrac)
                bar.QueueRedraw();
            sting?.Process(delta);
        }

        /// <summary>_process_boot: the boot screen's own time runs from when the mark is gone: LOADING... with the
        /// bar empty for LOADING_S, then the real progress with a time floor (seen at least VISIBLE_MIN), the percent
        /// over the bar; once the files are in, the last status sentence for STATUS_S, then a cut to the login (or
        /// the lobby). The loads themselves run from the start, under the mark too. TIMEOUT_S counts real time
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
                Progress = BootStep(Progress, target, visT, delta);
                if (BootComplete(Progress, target, visT))
                {
                    Done = true;
                    doneAt = visT;
                    FinishBoot();
                    ShowCarryOverNotice();      // a line that came during the boot
                }
                else if ((UiTime.TicksMs - startMs) / 1000.0 > TIMEOUT_S)   // real time: never hangs
                {
                    Done = true;
                    doneAt = visT;
                    Mark("boot timeout");
                    FinishBoot();
                    ShowCarryOverNotice();
                }
            }
            string line = BootText(visT, Progress, Done);
            if (!string.Equals(text.text, line, StringComparison.Ordinal))
                text.text = line;
            if (Done && !leaving && !HoldForTest && !markOn && notice == null && visT - doneAt >= STATUS_S)
            {
                leaving = true;
                // A cut: the next screen's first frame is drawn on the project's near-black clear colour.
                if (Services.TryGet<ISceneFlow>(out var flow))
                    flow.GotoLogin();
                else
                    Debug.LogError("WolfArena: the boot screen is done, but no scene flow is registered (ISceneFlow): it stays");
            }
        }

        /// <summary>_finish_boot: every finished file into the cache that outlives the screen; files still loading
        /// (only after a timeout) are left to it. Audio.stream needs no call: the sounds stay loaded in the cache,
        /// so a Resources.Load of one by name finds it in memory. Not here yet, both the world lane's:
        /// CharacterModel.extra_animations (character_model.gd waits for the hero lane, PLAN 0.2) and the arena's
        /// shader warm-up that _finish_boot starts under the root (shader_warmup.gd, the world lane's STEP 3: it
        /// gets its hook here when it is ported).</summary>
        void FinishBoot()
        {
            int kept = 0, pending = 0;
            loads?.Finish(out kept, out pending);
            if (pending == 0)
                Mark(GStr.Format("boot loaded %d files in %.1fs", (long)kept, t));
            else
                Mark(GStr.Format("boot timeout: %d files still loading", (long)pending));
        }

        /// <summary>game.gd mark(): "[LoneWolf] <what>" once per run (the emulator test reads these from the log):
        /// GameMarks.Mark, the marks every screen shares.</summary>
        internal static void Mark(string what) => GameMarks.Mark(what);

        /// <summary>Tests only: the marks already logged are forgotten (game.gd's _marks of a new run).</summary>
        public static void ResetMarksForTests() => GameMarks.ResetForTests();
    }
}
