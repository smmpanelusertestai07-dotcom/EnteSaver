// World lane (lanes/world.txt STEP 3): scripts/perf_governor.gd at the pin 19eeff1, all of it. Godot's comments below
// say what it does and why; what is Unity's own is said where it is:
//  - the 3D scale it wants goes to GraphicsLevels.Scale3D (Godot: the viewport's scaling_3d_scale);
//  - the scene's round phase is read from the scene's IArenaView (Godot: get_parent().get("phase"));
//  - Godot's tree pause stops _process; the Unity game pauses with Time.timeScale = 0, so Update sits those frames out;
//  - the CPU and GPU time of a frame come from Unity's FrameTimingManager (Godot: the viewport's measured render time and
//    the process and physics times; ProjectSetup turns its player setting on); where it tells nothing (the setting off,
//    a driver without GPU timers) the busy time is 0, as Godot's where the driver does not tell, and AUTO then never
//    steps a level up;
//  - the screen's refresh rate is the phone's own, the one it runs at now (PhoneRate: what Godot's screen_get_refresh_rate
//    gives), asked every REFRESH_EVERY s, not every frame (a call into Java); Unity's own reading only where there is no
//    phone to ask: with Android's frame pacing on, that one can be half the screen's (ScreenRate);
//  - each pick of AUTO is one line in the log (PickLine): on a phone nothing else says which level is on, and why;
//  - frames held back from outside the game (HeldFromOutside: a battery saver, a 30 Hz screen mode, a heat limit) take
//    nothing off the picture: Godot's governor looks at the frame time alone, so on a phone held at 30 whose CPU and GPU
//    were busy for 12 of the 33 ms AUTO fell to LOW and the 3D resolution went down and up again for nothing, a slow frame
//    each time. A phone that really is too slow steps down as in Godot (Tools/ported_from/world.txt has the rule);
//  - FLOOR and STEP are shares of the level's own scale, not of the screen, and the 3D picture never gets fewer than
//    PictureSize.LEAST_LINES lines: a level's own scale is no fixed share of the screen any more (ArenaLookRules.Scale3D: a
//    most of lines), so with Godot's 0.6 of the screen a level of 0.5 could not get smaller at all, however slow the phone.
//    At a scale of 1 it is Godot's. A screen that changes its size (a phone that unfolds, two apps side by side) sets the
//    level's own scale again (FollowTheScreen);
//  - pictures that the processor makes late keep their size and their level: a smaller or simpler one would be as late
//    (Core.Rules SlowPictures.TheProcessorIsSlow);
//  - the rule that is on (KnowsTheBeat, ByTheBeat): a phone shows a picture only at a whole refresh of its screen, 60, 30 or 20
//    a second at 60 Hz, so Godot's small steps mostly change nothing one can see, are taken back and tried again, a slow frame
//    each. Here the size is worked out from the graphics chip's own time, one step to where the pictures come at the fastest
//    beat in reach (Core.Rules PictureBeat), at most once in a fight; bigger again only between two fights. Godot's rule stays
//    below it (Advance, StepDown), and its tests with it;
//  - a match whose pictures stay too slow with nothing left to draw smaller goes a graphics level down between two rounds and
//    says so (Core.Rules SlowPictures); AUTO picks no level the phone cannot hold (PhoneHolds.Most);
//  - Game.autotest, Game.auto_graphics_pending, Game.settings.graphics, auto_graphics_first_pass() and
//    finish_auto_graphics() are AutoGraphics' (game.gd's AUTO graphics block), the service AppRoot registers;
//  - reset() is ResetLevel (Reset is a message name of Unity's own) and _process's body after the clock is Process.
// GDScript floats are doubles: so is every number here but what Godot keeps in a PackedFloat32Array (the probe's
// frame and busy times: floats) and the 3D scale the view gets (a float in both engines).
// Tests: Tests/Game/World/PerfGovernorTests.cs (run_tests.gd _test_perf_governor), AutoGraphicsTests.cs (run_tests.gd
// _test_auto_graphics) and PerfGovernorHeldTests.cs (the frames held from outside).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Game.World
{
    /// Keeps the frame rate up on weak phones (the arena) and measures a phone for AUTO graphics (the
    /// lobby and the arena). A scene adds it with attach() whenever it applies a graphics level.
    ///
    /// Dynamic resolution (the arena): while the average frame time stays over the frame target x SLOW
    /// for SLOW_HOLD s, the 3D view renders STEP smaller (the viewport's scaling_3d_scale, upscaled
    /// bilinear: all the Compatibility renderer offers), down to FLOOR at the least (Lowest); after a stretch of
    /// frames on target it steps back up, never past the graphics level's own scale (the ceiling). The
    /// HUD is 2D: it keeps its full resolution. Hysteresis, so the picture does not pump:
    ///  - an average between FAST and SLOW x the target changes nothing;
    ///  - a step up waits RAISE_HOLD s on target, twice as long after each step up that had to be
    ///    undone within RAISE_TRIAL s (up to RAISE_MAX);
    ///  - a step down that did not make the frames shorter (HELPED: the CPU, not the GPU, holds them
    ///    back) is undone and lowering pauses for BLOCK s (doubling up to BLOCK_MAX).
    /// Nothing changes in the first ROUND_HOLD s of a round (PREP or FIGHT), for SETTLE s after a
    /// change, or while the game is paused; a frame over SKIP s (a load, a pause) is left out and a long
    /// one counts as HITCH x the target at most. The target is Engine.max_fps or the screen's refresh
    /// rate, whichever is lower (vsync never runs faster than the screen). (All of it Godot's rule: ByTheBeat is
    /// the one that is on.)
    ///
    /// AUTO graphics (Game.graphics_auto): device_level() is the first guess from the hardware; while
    /// Game.auto_graphics_pending the scene's governor measures PROBE_TIME s of frames (PROBE_MIN at
    /// least, or whatever 3 x PROBE_TIME s gave on a very slow phone) after a settle of PROBE_SETTLE s
    /// and PROBE_SETTLE_FRAMES frames (the first frames compile shaders), the dynamic resolution
    /// holding meanwhile, and hands refine_level()'s answer to Game.finish_auto_graphics().
    ///
    /// Automated runs (Game.autotest) keep the level and the scale fixed, so screenshots and budgets
    /// stay comparable; the unit tests drive advance() and the static helpers directly.
    public sealed class PerfGovernor : MonoBehaviour
    {
        public const double FLOOR = 0.6;               // of the level's own scale (Unity's own: in Godot of the screen) ...
        public const double STEP = PictureBeat.STEP;   // ... and so is a step (0.05)
        const double LEAST = 0.1;                      // no level's own scale is smaller (nor does URP draw one)
        public const double SLOW = 1.15;
        public const double SLOW_HOLD = 2.0;
        public const double FAST = 1.04;
        public const double RAISE_HOLD = 6.0;
        public const double RAISE_TRIAL = 8.0;
        public const double RAISE_MAX = 48.0;
        public const double HELPED = 0.98;
        public const double BLOCK = 20.0;
        public const double BLOCK_MAX = 120.0;
        public const double ROUND_HOLD = 1.0;
        public const double SETTLE = 0.75;
        public const double AVG_TAU = 0.5;             // s, time constant of the average frame time
        public const double HITCH = 4.0;
        public const double SKIP = 0.5;
        public const double PROBE_SETTLE = 1.0;
        public const int PROBE_SETTLE_FRAMES = 10;
        public const double PROBE_TIME = 3.0;
        public const int PROBE_MIN = 20;
        public const int REFINE_MIN = 5;               // frames refine_level() needs to tell anything
        public const int AUTO_MAX = SaveTables.AUTO_MAX;   // AUTO picks LOW..HIGH, never EXTREME (2; the settings' table)
        public const double REFRESH_EVERY = 2.0;       // s between two questions for the screen's refresh rate (Unity's own)
        // HeldFromOutside (Unity's own), a beat being the target or the screen's tick:
        public const double HELD_WHOLE = 0.1;          // the frames take a whole number of beats, this share of one off at most
        public const double HELD_EVEN = 0.25;          // an even frame: this share of a beat off the median at most
        public const double HELD_BUSY = 0.8;           // the work is clearly inside the target: this share of it at most ...
        public const double HELD_SPARE_MS = 3.0;       // ... and ms to spare (at 120 FPS a fifth is under 2 ms)
        public const double HELD_KNOWN_MS = 1.0;       // less than this is no answer: no phone's CPU or GPU makes a frame of 3D so fast
        public const double HELD_SHARE = 0.9;          // this share of the frames is even, of known work, and works in time
        public const int HELD_MIN = 10;                // frames it takes to tell
        const int HELD_FRAMES = 512;                   // a window's room: 3 s at 144 FPS
        // ByTheBeat (Unity's own):
        public const double WINDOW = 2.0;              // s of a fight's pictures that are looked at together
        public const double LATE_UNTOLD = 1.15;        // pictures this much over their beat are late where the GPU's time is not told
        public const double UNEVEN = 0.928;            // one picture in ten that needs more than 1 / this x the usual counts
        public const int FIRST_FIGHT = 2, LATER_FIGHTS = 1;    // changes of the size in one fight, at most ...
        public const double ONE_MORE = 150.0;          // ... and one more each so many s, longer than any fight but against the dummy
        public const int FEW_WINDOWS = 3;              // a fight with fewer says nothing about the next one
        public const int SOME_WINDOWS = 8;             // ... and so many in time at a slow beat ask for a faster one (16 s)
        public const int MISSES = 2;                   // a beat that a smaller picture did not reach twice is left alone (a run of the app)
        const int FIGHT_WINDOWS = 128;                 // four minutes of them (then the oldest are forgotten)
        /// Arena phases that start a round (Arena.Phase.PREP and FIGHT).
        public static readonly IReadOnlyList<int> ROUND_PHASES = Array.AsReadOnly(new[] { 0, 1 });

        /// The rule that knows the screen's beat is on (ByTheBeat); false: Godot's.
        public static bool KnowsTheBeat = true;

        /// Dynamic resolution on (the arena); off: AUTO's measuring only (the lobby).
        public bool Dynamic = true;
        /// The graphics level's own 3D scale: the governor never goes above it.
        public double Ceiling = 1.0;
        /// The smallest 3D scale the governor goes down to: FLOOR of the level's own, and no fewer lines than
        /// PictureSize.LEAST_LINES.
        public double Lowest { get; private set; } = FLOOR;
        /// The 3D scale wanted now (the viewport follows it).
        public double Scale = 1.0;
        /// Frame target in seconds (set every frame from the frame cap and the screen).
        public double TargetS = 1.0 / 60.0;
        /// game.gd's AUTO graphics (Game.autotest, auto_graphics_pending, ...): AppRoot's service, which attach() takes;
        /// none: no automated run and nothing to measure.
        public AutoGraphics Auto;

        double avg;                      // average frame time in s (0: no frame yet)
        double slowT;                    // s the average has been over target x SLOW
        double fastT;                    // s it has been on target (under target x FAST)
        double settleT;
        double raiseWait = RAISE_HOLD;
        double sinceRaise = double.PositiveInfinity;
        double stepAvg;                  // the average before the last step down (0: no verdict pending)
        double blockT;
        double blockLen = BLOCK;
        double roundT = double.PositiveInfinity;   // s since the round began
        int phase = -1;
        double lastS;                    // Godot's _last_us: the clock at the last frame (0: none yet)
        double refreshHz;                // the screen's refresh rate as last asked (ScreenRate) ...
        double phoneHz, unityHz;         // ... out of these two readings, the phone's and Unity's (0: not asked yet) ...
        double refreshT;                 // ... and s until it is asked again (Godot's rule)
        bool rateDue = true;             // ... or whether it is, at the next frame (ByTheBeat's)
        bool probing;
        double probeWait;
        int probeSkip;
        double probeT;
        readonly List<float> probeMs = new List<float>(512);
        readonly List<float> probeBusy = new List<float>(512);
        double tickMs;                   // ms between two refreshes of the screen (0: unknown)
        readonly float[] heldMs = new float[HELD_FRAMES];      // the frames of the window HeldFromOutside is asked about ...
        readonly float[] heldBusy = new float[HELD_FRAMES];    // ... and the work of each (0: not known) ...
        readonly float[] heldChip = new float[HELD_FRAMES];    // ... and the graphics chip's own (0: not known) ...
        readonly float[] heldMain = new float[HELD_FRAMES];    // ... and the processor's (0: not known)
        int heldCount;
        bool heldSaid;                   // the log has its line for this level
        bool processorSaid;              // ... and the one of a slow processor
        ulong timingStart;               // FrameTimingManager's last frame ...
        int timingAge;                   // ... and for how many frames it has been the last
        IArenaView view;                 // the scene's round phase (none in the lobby)
        readonly SlowPictures slow = new SlowPictures();      // this match's
        double breakT;                   // seconds into the break between two rounds
        // ByTheBeat's:
        double windowT;                  // s in the open window (its frames: heldMs ...)
        bool rateFresh;                  // the screen's rate was asked for this window
        int beats;                       // the refreshes a picture may take, by the last plan (0: what is asked for)
        int goal;                        // the beat that the picture is small for (0: it is at its full size)
        int fastest, misses;             // no faster beat than this is planned: it did not come (0: none did), and how often that was so
        int fights, changes;             // the fights at this level so far, and this one's changes of the size
        double fightT;                   // s of this fight
        bool between;                    // the time between two fights has not been used yet
        bool raised, enough;             // the last change between two fights was for more; one that a fight took back: no more of them
        int untoldFrom;                  // the GPU's time is not told, and the smallest size is tried: the beat before it (0: it is not)
        bool untoldFailed;               // ... it gave nothing
        readonly float[] fightChip = new float[FIGHT_WINDOWS];     // for each window of the fight: the GPU's ms at the full size ...
        readonly float[] fightMain = new float[FIGHT_WINDOWS];     // ... the processor's, and the beat the pictures came at
        readonly float[] fightBeats = new float[FIGHT_WINDOWS];
        int fightWindows, changedAt;     // the windows of this fight, and how many of them before its last change of the size
        bool pausedSeen;                 // this pause has had its look
        Func<int, double> own;           // the level's own 3D scale on a screen whose short side is so many pixels ...
        int shortSide;                   // ... and that short side as the level was set
        static readonly FrameTiming[] Timing = new FrameTiming[1];
        static readonly float[] Scratch = new float[HELD_FRAMES];

        /// The average frame time in s (0: no frame yet); run_tests.gd reads it as _avg.
        public double AverageFrame => avg;
        /// AUTO is measuring (a window is open).
        public bool Probing => probing;
        /// The frames the open window holds so far.
        public int ProbeCount => probeMs.Count;

        /// Says on the match's screen that its graphics level goes down: a line and a smaller one under it (null: nobody does).
        public Action<string, string> Say;

        const int PREP = 0, FIGHT = 1, BREAK = 3;             // IArenaView.Phase

        /// The scene's governor (added on the first call), reset for a graphics level whose own 3D scale
        /// is `level_scale` (the scene has just set the viewport to it). dyn = false: measuring only.
        public static PerfGovernor Attach(GameObject scene, double levelScale, bool dyn = true) =>
            Attach(scene, _ => levelScale, dyn);

        /// ... whose own 3D scale is `levelScale` of the screen's short side in pixels: asked again when the screen's size
        /// changes (FollowTheScreen).
        public static PerfGovernor Attach(GameObject scene, Func<int, double> levelScale, bool dyn = true)
        {
            Transform t = scene.transform.Find("PerfGovernor");
            PerfGovernor g = t != null ? t.GetComponent<PerfGovernor>() : null;
            if (g == null)
            {
                var go = new GameObject("PerfGovernor");
                go.transform.SetParent(scene.transform, false);
                g = go.AddComponent<PerfGovernor>();
            }
            if (g.Auto == null && Services.TryGet<AutoGraphics>(out AutoGraphics auto))
                g.Auto = auto;
            g.view = scene.GetComponent<IArenaView>();
            g.Dynamic = dyn;
            g.own = levelScale;
            g.ResetLevel(levelScale(GraphicsLevels.ShortSide()));
            return g;
        }

        /// perf_governor.gd reset(): starts over at a graphics level's own 3D scale (a level change also restarts a
        /// measurement).
        public void ResetLevel(double levelScale)
        {
            shortSide = GraphicsLevels.ShortSide();
            Ceiling = Clampf(levelScale, LEAST, 1.0);
            Lowest = PictureSize.Floor(Ceiling, FLOOR, STEP, shortSide);
            Scale = Ceiling;
            avg = 0.0;
            slowT = 0.0;
            fastT = 0.0;
            settleT = SETTLE;
            raiseWait = RAISE_HOLD;
            sinceRaise = double.PositiveInfinity;
            stepAvg = 0.0;
            blockT = 0.0;
            blockLen = BLOCK;
            refreshT = 0.0;
            rateDue = true;
            StartOver();
            heldCount = 0;
            heldSaid = false;
            processorSaid = false;
            slow.AnotherLevel();
            StopProbe();
        }

        /// The screen has another size than when the level was set: the level starts over at its own scale there. False: it has not.
        public bool FollowTheScreen()
        {
            int now = GraphicsLevels.ShortSide();
            if (own == null || now == shortSide || now <= 0)
                return false;
            ResetLevel(own(now));
            GraphicsLevels.Scale3D = (float)Scale;
            return true;
        }

        /// _exit_tree.
        void OnDisable()
        {
            StopProbe();
            if (phase == FIGHT)
                TheFightEnds();                  // (left in the middle of a fight)
            if (ReferenceEquals(lowers, this))
                lowers = null;                   // (left in the middle of a break)
        }

        /// _process. The real time between frames: Engine.time_scale (the checks speed matches up with it) does not
        /// change it.
        void Update()
        {
            FollowTheScreen();
            if (Time.timeScale == 0f)
            {
                WhilePaused(view != null && view.Practice);
                return;                  // paused: Godot's tree pause stops _process (the next frame then spans the pause)
            }
            double now = Time.realtimeSinceStartupAsDouble;
            double frame = lastS > 0.0 ? now - lastS : 0.0;
            lastS = now;
            Process(frame, view != null ? view.Phase : -1, FrameCap(), RefreshRate(frame));
        }

        /// DisplayServer.screen_get_refresh_rate(): the screen's refresh rate for a frame of `frame` s (Hz; 0 or less, or
        /// NaN: unknown), asked at the first frame after ResetLevel, after a pause, after a new size and before one
        /// (LookAtTheWindow); Godot's rule asks every REFRESH_EVERY s.
        public double RefreshRate(double frame)
        {
            refreshT -= frame;
            if (KnowsTheBeat ? !rateDue : refreshT > 0.0)
                return refreshHz;
            refreshT = REFRESH_EVERY;
            rateDue = false;
            FrameMarks.Set(FrameMarks.ScreenRate);
            phoneHz = PhoneRate();
            unityHz = Screen.currentResolution.refreshRateRatio.value;
            refreshHz = ScreenRate(phoneHz, unityHz);
            return refreshHz;
        }

        /// The phone's own reading of the rate its screen runs at now (0: no phone to ask).
        public static double PhoneRate()
        {
            if (!Services.TryGet<IPlatform>(out IPlatform platform))
                return 0.0;
            return platform is IScreenRateNow screen ? screen.ScreenRateNow : platform.ScreenRefreshRate;
        }

        /// The screen's refresh rate out of the phone's own reading (1 or less, or NaN: it does not tell) and Unity's. The
        /// phone's goes first: with Android's frame pacing on, Unity's can be the rate the frames are paced to. In the phone
        /// test of 21 Dec it was about 30 on a phone that says 60 (AUTO took 33 ms a frame for on time); the cause is not
        /// proven yet (App's FrameRateLog logs both readings). A target taken from that calls 30 FPS on time: AUTO then keeps
        /// a level too heavy for 60, the dynamic resolution never lowers, and the phone stays at 30.
        public static double ScreenRate(double phoneHz, double unityHz) => phoneHz > 1.0 ? phoneHz : unityHz;

        /// Engine.max_fps (0: no cap): Application.targetFrameRate, which Bootstrap and the settings' frame rate set. Unity's
        /// own default (-1) is the platform's rate: no cap on a desktop, 30 FPS on a phone (vSyncCount is 0 at every quality
        /// level: ProjectSetup).
        static int FrameCap()
        {
            int cap = Application.targetFrameRate;
            if (cap > 0)
                return cap;
            return Application.isMobilePlatform ? 30 : 0;
        }

        /// _process after the clock: a frame of `frame` s, the scene's round phase (-1: none), the frame cap
        /// (Engine.max_fps; 0 or less: none) and the screen's refresh rate (Hz; 0 or NaN: unknown).
        public void Process(double frame, int phase, int maxFps, double refresh)
        {
            if (Autotest() != "" || frame <= 0.0)
                return;
            TargetS = 1.0 / TargetFps(maxFps, refresh);
            double tick = refresh > 1.0 ? 1000.0 / refresh : 0.0;
            if (Math.Abs(tick - tickMs) > tick * 0.02)
                AnotherRate(tickMs, tick);
            tickMs = tick;
            double cpuMs, gpuMs;
            if (Auto != null && Auto.AutoGraphicsPending)
            {
                if (ShaderWarmup.Running != null)
                {
                    StopProbe();        // (frames that make a level's GPU programs say nothing about the phone: from the start after them)
                    return;
                }
                MeasureRenderTime(out cpuMs, out gpuMs);
                ProbeFrame(frame, cpuMs, gpuMs);
                return;
            }
            StopProbe();
            if (!Dynamic)
                return;
            MeasureRenderTime(out cpuMs, out gpuMs);
            if (phase != this.phase)
            {
                if (this.phase == FIGHT)
                    TheFightEnds();
                if (phase == FIGHT)
                    AFightBegins();
                this.phase = phase;
                if (IsRoundPhase(phase))
                    roundT = 0.0;
            }
            roundT += frame;
            double want = Advance(frame, roundT, cpuMs, gpuMs);
            if (!IsEqualApprox(GraphicsLevels.Scale3D, want))
                GraphicsLevels.Scale3D = (float)want;
            BetweenRounds(frame);
        }

        /// The level goes down in the break that is on: it has been said, and the picture or two that take long for it come while
        /// the screen with the scores is dark (HUD.BreakShade; in every other break the hall is seen behind them).
        public static bool LowersInThisBreak => lowers != null && lowers.phase == BREAK;

        static PerfGovernor lowers;

        /// The fight's pictures stayed too slow, whatever the 3D scale: between two rounds the match says so, then the level goes
        /// down, once a match (SlowPictures).
        void BetweenRounds(double frame)
        {
            if (phase != BREAK && ReferenceEquals(lowers, this))
                lowers = null;
            breakT = phase == BREAK ? breakT + frame : 0.0;
            SlowPictures.Act act = phase == BREAK ? slow.InTheBreak(breakT)
                : phase == PREP ? slow.BeforeTheRound() : SlowPictures.Act.Nothing;
            if (act == SlowPictures.Act.Nothing || Auto == null)
            {
                if (KnowsTheBeat && between && (phase == PREP || (phase == BREAK && breakT >= SlowPictures.LOWER_AT)))
                    BetweenFights();
                return;
            }
            string level = LevelName(Auto.Graphics), under = LevelName(Auto.LevelUnder());
            if (act == SlowPictures.Act.Say)
            {
                lowers = this;
                Say?.Invoke("GRAPHICS GO DOWN TO " + under, level + " IS TOO SLOW ON THIS PHONE");
                return;
            }
            Lower(level, under);
        }

        void Lower(string level, string under)
        {
            if (Guard.MarksLogged())
                Debug.Log("WolfArena: graphics " + level + " -> " + under + ": the pictures stayed too slow in a match");
            Auto.LowerForSlow();         // (the match sets its new level at once, and this governor starts over with it)
        }

        /// The pause menu lies over the match, whose time stands still: nobody aims, so the size may change as between two fights.
        /// Against the target dummy (`practice`) there is no other such time, so the level goes down here too where the pictures
        /// stayed too slow, and its line stands on the screen when the player comes back.
        public void WhilePaused(bool practice)
        {
            rateDue = true;
            if (!KnowsTheBeat || !Dynamic || Autotest() != "" || phase != FIGHT || pausedSeen)
                return;
            pausedSeen = true;
            if (practice && Auto != null && slow.WhilePaused())
            {
                string level = LevelName(Auto.Graphics), under = LevelName(Auto.LevelUnder());
                Lower(level, under);
                Say?.Invoke("GRAPHICS GO DOWN TO " + under, level + " IS TOO SLOW ON THIS PHONE");
                return;
            }
            BetweenFights();
            GraphicsLevels.Scale3D = (float)Scale;        // (behind the menu)
        }

        /// One frame that took `frame` s, `round_t` s into the round: updates the average and the timers
        /// and returns the 3D scale wanted now (also kept in `scale`). The CPU's and the GPU's part of it in ms (0: not
        /// known) are Unity's own: slow frames that are held from outside the game (HeldFromOutside) are no step down.
        public double Advance(double frame, double roundT, double cpuMs = 0.0, double gpuMs = 0.0)
        {
            if (frame > SKIP)
                rateDue = true;          // (the app was away, or loads: the screen may run at another rate now)
            if (frame <= 0.0 || frame > SKIP)
                return Scale;
            double f = Math.Min(frame, TargetS * HITCH);
            avg = avg <= 0.0 ? f : Lerpf(avg, f, 1.0 - Math.Exp(-f / AVG_TAU));
            if (KnowsTheBeat)
                return ByTheBeat(frame, f, roundT, cpuMs, gpuMs);
            sinceRaise += f;
            blockT = Math.Max(blockT - f, 0.0);
            if (settleT > 0.0 || roundT < ROUND_HOLD)
            {
                settleT = Math.Max(settleT - f, 0.0);
                slowT = 0.0;
                fastT = 0.0;
                return Scale;
            }
            if (avg > TargetS * SLOW)
            {
                fastT = 0.0;
                if (slowT <= 0.0)
                    heldCount = 0;               // the slow frames in a row, up to the step down
                slowT += f;
                Remember(frame, cpuMs, gpuMs);
                if (slowT >= SLOW_HOLD)
                {
                    slowT = 0.0;
                    heldCount = UpToTheRelease(heldMs, heldCount, TargetS * 1000.0);
                    if (HeldFromOutside(heldMs, heldBusy, heldCount, TargetS * 1000.0, tickMs))
                        StayHeld();
                    else
                        StepDown();
                }
            }
            else if (avg <= TargetS * FAST)
            {
                Fought(f, false);
                slowT = 0.0;
                stepAvg = 0.0;
                fastT += f;
                if (fastT >= raiseWait && Scale < Ceiling - 0.001)
                {
                    fastT = 0.0;
                    StepBy(1);
                    sinceRaise = 0.0;
                }
            }
            else
            {
                Fought(f, false);
                slowT = 0.0;
                fastT = 0.0;
                stepAvg = 0.0;
            }
            return Scale;
        }

        /// So many seconds of a fight for the count of its slow pictures.
        void Fought(double seconds, bool tooSlow)
        {
            if (phase == FIGHT)
                slow.Fought(seconds, tooSlow);
        }

        /// Frames stayed long: a step down, unless the last one did not shorten them (then the GPU is not
        /// what holds them back: that step is undone and lowering pauses). Unity's own: nor where the processor is the slow part, which
        /// a smaller picture does not help and a lower level neither.
        void StepDown()
        {
            double busyMs = MedianOf(heldBusy, heldCount), chipMs = MedianOf(heldChip, heldCount);
            bool processor = SlowPictures.TheProcessorIsSlow(busyMs, chipMs, TargetS);
            if (stepAvg > 0.0 && avg > stepAvg * HELPED)
            {
                stepAvg = 0.0;
                StepBy(1);
                blockT = blockLen;
                blockLen = Math.Min(blockLen * 2.0, BLOCK_MAX);
                return;
            }
            if (processor || blockT > 0.0 || Scale - Lowest < STEP * Ceiling * 0.5)
            {
                // nothing left to draw smaller, or it does not help
                if (processor)
                    SayTheProcessor(busyMs, chipMs);
                Fought(SLOW_HOLD, !processor && Auto != null && SlowPictures.TooSlow(Auto.Graphics, avg, TargetS));
                return;
            }
            if (sinceRaise < RAISE_TRIAL)
                raiseWait = Math.Min(raiseWait * 2.0, RAISE_MAX);      // that step up was one too many
            stepAvg = avg;
            StepBy(-1);
        }

        /// The size stays, as the processor is the slow part. A test build's log says it once for a level: "WolfArena: the 3D resolution
        /// stays at 100 %: median frame 50.0 ms, busy 45.0 ms, target 16.7 ms, the graphics chip only 20.0 ms".
        void SayTheProcessor(double busyMs, double chipMs)
        {
            if (!processorSaid && Guard.MarksLogged())
                Debug.Log(StaysText(busyMs) + ", the graphics chip only " + Ms(chipMs));
            processorSaid = true;
        }

        string StaysText(double busyMs) => "WolfArena: the 3D resolution stays at " + (Scale * 100.0).ToString("0", CultureInfo.InvariantCulture)
            + " %: " + FramesText(MedianOf(heldMs, heldCount), busyMs, TargetS * 1000.0);

        /// The 3D scale so many steps up: a whole number of steps below the level's own (small ones, one after the other, drift).
        void StepBy(int up)
        {
            double step = STEP * Ceiling;
            SetScale(Ceiling - (Math.Floor((Ceiling - Scale) / step + 0.5) - up) * step);
        }

        void SetScale(double s)
        {
            Scale = Snappedf(Clampf(s, Lowest, Ceiling), 0.001);
            settleT = SETTLE;
        }

        // ---------------------------------------------------------------- the screen's beat (Unity's own)

        /// A frame under the rule that knows the screen's beat (the class comment above is Godot's). A fight's frames are looked at in
        /// windows of WINDOW s; those of the weapon pick and of the break are not, what they draw is no fight's. In the window's words:
        ///  - in time: the average is no more than a twentieth over the beat of the last plan. Nothing changes; pictures that come
        ///    faster than planned set the beat. (A beat slower than the one asked for is looked at again after SOME_WINDOWS of them: a
        ///    fight may begin slowly.)
        ///  - held from outside the game: that beat is taken, nothing changes.
        ///  - late, and the GPU's time is told: one step to the size at which the fastest beat in reach comes (PictureBeat.Plan), or a
        ///    slower beat at the size there is. The processor's time is in the plan: where it needs two refreshes, the GPU has as long.
        ///  - late, and it is not told: the smallest size is tried, and taken back if the pictures come no beat faster.
        /// A fight makes the picture smaller LATER_FIGHTS times at the most, the first one at a level FIRST_FIGHT times. All else waits
        /// for the time between two fights, where nobody aims and a whole fight can be looked at (BetweenFights, After).
        double ByTheBeat(double frame, double f, double roundT, double cpuMs, double gpuMs)
        {
            bool fight = phase == FIGHT || phase < 0;            // (no phase: a unit test's own frames)
            pausedSeen = false;
            if (fight)
            {
                fightT += f;
                if (between && fights == 0 && phase == FIGHT)
                    BetweenFights();                             // the level changed in this fight: its size with it
            }
            if (settleT > 0.0 || roundT < ROUND_HOLD || !fight)
            {
                settleT = Math.Max(settleT - f, 0.0);
                NewWindow();
                return Scale;
            }
            Remember(frame, cpuMs, gpuMs);
            windowT += f;
            if (windowT >= WINDOW && heldCount >= HELD_MIN && LookAtTheWindow())
                NewWindow();
            return Scale;
        }

        /// What the open window says. False: before anything changes, the screen is asked for its rate (the next frame looks again).
        bool LookAtTheWindow()
        {
            double tick = Tick(), average = windowT * 1000.0 / heldCount;
            int asked = PictureBeat.Asked(TargetS * 1000.0, tick), shown = Math.Max(asked, PictureBeat.Shown(average, tick));
            beats = Math.Max(beats, asked);
            if (shown > beats && !rateFresh)
            {
                rateFresh = rateDue = true;
                return false;
            }
            double size = Scale / Ceiling, main = MedianOf(heldMain, heldCount), chip = ChipOfTheWindow();
            int w = fightWindows++ % FIGHT_WINDOWS;
            fightChip[w] = chip > 0.0 ? (float)PictureBeat.ChipAt(chip, size, 1.0, Stays()) : 0f;
            fightMain[w] = (float)main;
            Array.Copy(heldMs, Scratch, heldCount);
            fightBeats[w] = Math.Max(asked, PictureBeat.Shown(Smallest(heldCount, heldCount * 3 / 4), tick));
            bool processor = main > 0.0 && PictureBeat.Beats(main, tick, PictureBeat.MAIN_ROOM) >= shown;    // no level makes it faster
            if (shown <= beats)
            {
                beats = shown;
                untoldFrom = 0;
                if (shown > asked && AFasterBeat(size))
                {
                    Fought(WINDOW, false);
                    return true;
                }
            }
            else
            {
                bool held = HeldFromOutside(heldMs, heldBusy, heldCount, TargetS * 1000.0, tickMs);
                if (held)
                {
                    StayHeld();
                    beats = shown;
                }
                if (held || (chip > 0.0 ? ByTheChip(main, chip, size) : WithoutTheChip(average, shown, processor, size)))
                {
                    Fought(WINDOW, false);
                    return true;
                }
            }
            Fought(WINDOW, !processor && Auto != null && SlowPictures.TooSlow(Auto.Graphics, shown * tick / 1000.0, TargetS));
            return true;
        }

        /// In time at a slower beat than the one asked for, and that for SOME_WINDOWS: a fight may begin dearer or slower than it goes on.
        /// True: a smaller picture for a faster beat.
        bool AFasterBeat(double size)
        {
            if (fightWindows - changedAt < SOME_WINDOWS || !MayChange())
                return false;
            double chip = OfTheLast(SOME_WINDOWS, fightChip, 0.75);
            if (chip <= 0.0)
                return false;
            (int beats, double size) plan = PictureBeat.Plan(Tick(), TargetS * 1000.0, OfTheLast(SOME_WINDOWS, fightMain, 0.75), chip, 1.0,
                Lowest / Ceiling, Stays(), fastest);
            if (plan.beats >= beats || plan.size > size - A_BIT)
                return false;
            Smaller(plan.size, plan.beats);
            return true;
        }

        /// Late pictures whose cost is known. True: a smaller size is of help, now or, if this fight has had its changes, for the next.
        bool ByTheChip(double main, double chip, double size)
        {
            (int beats, double size) plan = PictureBeat.Plan(Tick(), TargetS * 1000.0, main, chip, size, Lowest / Ceiling, Stays(), fastest,
                size < 1.0 - A_BIT ? beats : 0);
            if (plan.size < size - A_BIT)
            {
                if (MayChange())
                    Smaller(plan.size, plan.beats);
                return true;
            }
            if (plan.beats > beats)
            {
                beats = plan.beats;                  // a slower beat, at the size there is
                if (SlowPictures.TheProcessorIsSlow(Math.Max(main, chip), chip, TargetS))
                    SayTheProcessor(main, chip);
            }
            return false;
        }

        /// Late pictures, and the driver tells nothing of the GPU (True as above). The smallest size at once: it says the most, and a
        /// first fight has two changes, down and, if it was for nothing, back. A size between comes between two fights.
        bool WithoutTheChip(double average, int shown, bool processor, double size)
        {
            if (average <= beats * Tick() * LATE_UNTOLD)
                return false;
            double least = Math.Max(Lowest / Ceiling, FLOOR);
            if (untoldFrom == 0 && !processor && !untoldFailed && size > least + A_BIT)
            {
                if (MayChange())
                {
                    untoldFrom = shown;
                    Smaller(least, beats);
                }
                return true;
            }
            if (untoldFrom > 0 && shown < untoldFrom)
                goal = shown;                        // it has won a beat, if not the one asked for
            else if (untoldFrom > 0 && MayChange())
            {
                GivenUp(goal);
                goal = untoldFrom = 0;
                beats = shown;
                Change(1.0, true);
                return true;
            }
            untoldFrom = 0;
            beats = shown;
            return false;
        }

        void Smaller(double size, int forBeats)
        {
            enough |= raised;                        // bigger after the last fight, too much in this one
            raised = false;
            beats = goal = forBeats;
            Change(size, true);
        }

        /// Between two fights (the dark screen with the scores, the weapon pick; the pause menu over the match) the size may change
        /// without anybody aiming, once. A match, or a level, begins as the last fight at that level left it.
        void BetweenFights()
        {
            between = false;
            Fight f;
            if (fights == 0 && fightWindows == 0)
            {
                f = Auto != null ? Auto.LastFights[TheLevel()] : default;
                if (f.side != shortSide || Math.Abs(f.tick - Tick()) > f.tick * 0.02)
                    return;                          // (none, or on another screen: folded, or at another rate)
                misses = f.misses;
                fastest = misses < MISSES ? 0 : f.fastest;
                untoldFailed = misses >= MISSES && f.untoldFailed;
            }
            else
                f = ThisFight();
            untoldFrom = 0;
            if (f.size <= 0.0)
                return;
            raised = false;
            (int beats, double size) next = After(f);
            beats = next.beats;
            goal = next.size < 1.0 - A_BIT ? beats : 0;
            if (Math.Abs(next.size - Scale / Ceiling) > A_BIT)
                Change(next.size, false);
        }

        /// The beat and the size of the next fight.
        ///  - The picture was small for a beat, and most of the fight did not come at it, or a quarter: smaller still, where the fight's
        ///    price says that this is all it takes.
        ///  - Else a beat that most of the fight did not come at is given up for this match, twice for good (MISSES): the picture is as
        ///    big as the next beat allows.
        ///  - The pictures came as planned. A faster beat may be in reach after all (the phone has cooled), or a bigger picture: a fifth
        ///    of the beat stays free then (CHIP_ROOM_TO_RISE), and one step alone is not worth it, but the last one. The first bigger
        ///    one that a fight has to take back is the last in this match.
        (int beats, double size) After(Fight f)
        {
            bool small = f.size < 1.0 - A_BIT, missed = small && f.beats > f.goal;
            if (f.windows < FEW_WINDOWS)
                return (small ? f.goal : f.beats, f.size);
            if (f.full <= 0.0)                       // (the GPU's time is not told)
            {
                if (missed)
                    GivenUp(f.goal);
                raised = small && !missed && !enough && f.late == 0;
                return (f.beats, missed ? 1.0 : !raised ? f.size : f.size < UNTOLD_BETWEEN - A_BIT ? UNTOLD_BETWEEN : 1.0);
            }
            double tick = Tick(), target = TargetS * 1000.0, least = Lowest / Ceiling, stays = Stays();
            (int beats, double size) plan = PictureBeat.Plan(tick, target, f.main, f.full, 1.0, least, stays, fastest, f.goal);
            if (small && plan.beats <= f.goal && plan.size < f.size - A_BIT && (missed || f.late * 4 > f.windows))
                return plan;
            if (missed)
            {
                GivenUp(f.goal);
                return PictureBeat.Plan(tick, target, f.main, f.full, 1.0, least, stays, fastest);
            }
            if (plan.beats < f.beats)
                return plan;
            double big = PictureBeat.Biggest(f.full, 1.0, least, stays, f.beats * tick * PictureBeat.CHIP_ROOM_TO_RISE);
            raised = !enough && (big > f.size + PictureBeat.STEP + A_BIT || (small && big > 1.0 - A_BIT));
            return (f.beats, raised ? big : f.size);
        }

        void GivenUp(int beat)
        {
            fastest = beat + 1;
            untoldFailed = true;
            misses++;
        }

        bool MayChange() => changes < (fights <= 1 ? FIRST_FIGHT : LATER_FIGHTS) + (int)(fightT / ONE_MORE);

        /// Another size, of the level's own. A test build's log has a line for it: "WolfArena: the 3D resolution goes from 100 to 70 %,
        /// for 60 pictures a second: median frame 33.3 ms, busy 20.1 ms, target 16.7 ms, the graphics chip 20.1 ms".
        void Change(double size, bool inTheFight)
        {
            double was = Scale;
            SetScale(Ceiling * size);
            if (inTheFight)
                changes++;
            changedAt = fightWindows;
            rateDue = true;
            if (Guard.MarksLogged())
                Debug.Log("WolfArena: the 3D resolution goes from " + Percent(was) + " to " + Percent(Scale) + " %"
                    + (inTheFight ? "" : " between two fights") + ", for "
                    + (1000.0 / (Math.Max(beats, 1) * Tick())).ToString("0", CultureInfo.InvariantCulture) + " pictures a second"
                    + (heldCount > 0 ? ": " + FramesText(MedianOf(heldMs, heldCount), MedianOf(heldBusy, heldCount), TargetS * 1000.0)
                        + ", the graphics chip " + Ms(MedianOf(heldChip, heldCount)) : ""));
            NewWindow();
        }

        void AFightBegins()
        {
            fights++;
            changes = fightWindows = changedAt = 0;
            fightT = 0.0;
            between = false;
            NewWindow();
        }

        void TheFightEnds()
        {
            between = true;
            if (fightWindows >= FEW_WINDOWS && Auto != null)
                Auto.LastFights[TheLevel()] = ThisFight();
        }

        /// What a fight leaves for the next one (AutoGraphics keeps the last of each level while the app runs).
        internal struct Fight
        {
            public double size;                  // the one it ended with (0: there was no fight) ...
            public int goal, beats, windows, late;   // ... the beat that is small for, the one that came, the windows at that size, those over `goal`
            public double full, main;            // ms of a picture: the GPU's at the level's full size (0: not told), the processor's
            public double tick;                  // ms between two refreshes of the screen, which all beats here count
            public int fastest, misses, side;
            public bool untoldFailed;
        }

        /// What this one says so far. The beat is what most windows came at (three in four of their pictures: 55 a second of 60 are not
        /// made an even 30); the prices are what three in four windows did not pass, all or those at this size, whichever says more.
        Fight ThisFight()
        {
            int all = Math.Min(fightWindows, FIGHT_WINDOWS), now = Math.Min(fightWindows - changedAt, FIGHT_WINDOWS);
            var f = new Fight
            {
                size = Scale / Ceiling, goal = goal, beats = Math.Max(beats, 1), windows = now, tick = Tick(), fastest = fastest,
                misses = misses, side = shortSide, untoldFailed = untoldFailed,
            };
            if (now < FEW_WINDOWS)
                return f;
            f.beats = (int)OfTheLast(now, fightBeats, 0.5);
            f.main = Math.Max(OfTheLast(all, fightMain, 0.75), OfTheLast(now, fightMain, 0.75));
            f.full = Math.Max(OfTheLast(all, fightChip, 0.75), OfTheLast(now, fightChip, 0.75));
            for (int i = 1; i <= now; i++)
                if (fightBeats[(fightWindows - i) % FIGHT_WINDOWS] > goal)
                    f.late++;
            return f;
        }

        // what `share` of the fight's last `count` windows do not pass, of those that know it (0: most of them do not)
        double OfTheLast(int count, float[] what, double share)
        {
            int known = 0;
            for (int i = 1; i <= count; i++)
            {
                float v = what[(fightWindows - i) % FIGHT_WINDOWS];
                if (v > 0f)
                    Scratch[known++] = v;
            }
            return known * 2 > count ? Smallest(known, Math.Min((int)(known * share), known - 1)) : 0.0;
        }

        /// The GPU's time for the window's frames, their median; more where one in ten needs clearly more than that (UNEVEN). 0: it is
        /// not told for most of them.
        double ChipOfTheWindow()
        {
            int known = 0;
            for (int i = 0; i < heldCount; i++)
                if (heldChip[i] > 0f && !float.IsInfinity(heldChip[i]))
                    Scratch[known++] = heldChip[i];
            if (known * 2 <= heldCount)
                return 0.0;
            return Math.Max(Smallest(known, known / 2), Smallest(known, Math.Min(known * 9 / 10, known - 1)) * UNEVEN);
        }

        // ms between two refreshes; a screen that does not tell counts as 60 Hz (TargetFps)
        double Tick() => tickMs > 0.0 ? tickMs : 1000.0 / 60.0;

        // the level that is drawn; the phone is asked what it holds only when another is picked
        int TheLevel()
        {
            int now = Clampi(Auto != null ? Auto.Graphics : 1, 0, 3);
            if (now != picked)
                (picked, drawn) = (now, ThisPhone.Draws(now));
            return drawn;
        }

        int picked = -1, drawn;

        double Stays() => PictureBeat.Stays(TheLevel());

        /// Another level, or a match that begins: nothing is known of its fights.
        void StartOver()
        {
            Forget();
            fights = changes = goal = 0;
            fightT = 0.0;
            between = true;
            raised = enough = false;
        }

        /// The screen runs at another rate (`was` and `now` ms between two refreshes; 0: it does not tell): what was found out counts
        /// refreshes. Only the time that a small picture is made for stays.
        void AnotherRate(double was, double now)
        {
            if (goal > 0 && was > 0.0 && now > 0.0)
                goal = Math.Max(1, (int)Math.Round(goal * was / now));
            Forget();
        }

        void Forget()
        {
            beats = fastest = misses = untoldFrom = 0;
            untoldFailed = false;
            fightWindows = changedAt = 0;
            NewWindow();
        }

        void NewWindow()
        {
            windowT = 0.0;
            heldCount = 0;
            rateFresh = false;
        }

        static string Percent(double scale) => (scale * 100.0).ToString("0", CultureInfo.InvariantCulture);

        const double A_BIT = 0.001;              // two sizes are not the same
        const double UNTOLD_BETWEEN = 0.80;      // the size between the smallest and the full one where the GPU's time is not told

        // ---------------------------------------------------------------- held from outside (Unity's own)

        /// A frame of the window: its length, and what its CPU and GPU were busy, the longer of the two and the GPU's own (0 unless
        /// both are known: HELD_KNOWN_MS).
        void Remember(double frame, double cpuMs, double gpuMs)
        {
            if (heldCount >= HELD_FRAMES)
                return;
            heldMs[heldCount] = (float)(frame * 1000.0);
            bool known = cpuMs >= HELD_KNOWN_MS && gpuMs >= HELD_KNOWN_MS;
            heldBusy[heldCount] = known ? (float)Math.Max(cpuMs, gpuMs) : 0f;
            heldChip[heldCount] = known ? (float)gpuMs : 0f;
            heldMain[heldCount] = cpuMs >= HELD_KNOWN_MS ? (float)cpuMs : 0f;
            heldCount++;
        }

        /// How many of the window's frames there are up to the moment the phone let go: without the ones on target at its end
        /// (nine in ten of these, or all but one). Only the average, up to a second behind the frames, still calls those slow;
        /// counted in, they make the window uneven, and about every second hold would end with a step down for nothing. (Real
        /// work that ends so is a step down as ever: the frames before the end tell.)
        static int UpToTheRelease(float[] frameMs, int count, double targetMs)
        {
            int end = count, onTarget = 0;
            for (int i = count - 1; i >= 0; i--)
                if (frameMs[i] <= targetMs * SLOW && ++onTarget >= (count - i) * HELD_SHARE - 1.0)
                    end = i;
            return end;
        }

        /// The frames are held from outside: their length says nothing about the scale, nor about the last step down. A test
        /// build's log says it once for a level: "WolfArena: the 3D resolution stays at 100 %: median frame 33.3 ms, busy
        /// 12.2 ms, target 16.7 ms, held from outside the game".
        void StayHeld()
        {
            stepAvg = 0.0;
            if (heldSaid)
                return;
            heldSaid = true;
            if (Guard.MarksLogged())
                Debug.Log(StaysText(MedianOf(heldBusy, heldCount)) + HELD);
        }

        /// Whether slow frames are held back from outside the game: a battery saver, a 30 Hz screen mode, a heat limit on the
        /// screen. Then a smaller or simpler picture makes them no shorter. All of it must hold for the window's `count`
        /// frames, `frameMs` long each, with the work `busyMs` (the longer of the CPU's and the GPU's; 0: not both known):
        ///  - the frames are long (their median over target x SLOW) and even: the median is a whole number of targets or of
        ///    the screen's ticks (`tickMs`; 0: unknown), and nine frames in ten are as long as it, a quarter of that beat
        ///    more or less. A phone at its limit misses some refreshes and not others.
        ///  - their work is known for nine in ten and clearly inside the target: its median at most HELD_BUSY of it with
        ///    HELD_SPARE_MS to spare, and nine in ten inside it. A driver without a GPU timer, a CPU or GPU that needs the
        ///    time, and a GPU that takes longer because it clocks itself down while it is held (nothing tells it from one
        ///    that is too weak) step down as in Godot.
        /// The work is told some frames late (FrameTimingManager), so only the window as a whole counts, never a frame with
        /// its own.
        public static bool HeldFromOutside(float[] frameMs, float[] busyMs, int count, double targetMs, double tickMs)
        {
            if (count < HELD_MIN || targetMs <= 0.0)
                return false;
            double median = MedianOf(frameMs, count);
            if (median <= targetMs * SLOW || !(Even(frameMs, count, median, targetMs) || Even(frameMs, count, median, tickMs)))
                return false;
            int known = 0;
            for (int i = 0; i < count; i++)
                if (busyMs[i] > 0f && !float.IsInfinity(busyMs[i]))
                    Scratch[known++] = busyMs[i];
            if (known < count * HELD_SHARE)
                return false;
            return Smallest(known, known / 2) <= Math.Min(targetMs * HELD_BUSY, targetMs - HELD_SPARE_MS)
                && Smallest(known, Math.Min((int)(known * HELD_SHARE), known - 1)) <= targetMs;
        }

        // the median is a whole number of beats, and HELD_SHARE of the frames are as long as it
        static bool Even(float[] frameMs, int count, double median, double beat)
        {
            if (beat <= 0.0)
                return false;
            if (Math.Abs(median - Math.Round(median / beat) * beat) > beat * HELD_WHOLE)
                return false;
            int even = 0;
            for (int i = 0; i < count; i++)
                if (Math.Abs(frameMs[i] - median) <= beat * HELD_EVEN)
                    even++;
            return even >= count * HELD_SHARE;
        }

        static double MedianOf(float[] values, int count)
        {
            if (count == 0)
                return 0.0;
            Array.Copy(values, Scratch, count);
            return Smallest(count, count / 2);
        }

        // the k-th smallest (0: the smallest) of Scratch's first `count` numbers, which it moves about: a quickselect, as a
        // match asks this every two seconds and Array.Sort of a part of an array leaves garbage
        static float Smallest(int count, int k)
        {
            int lo = 0, hi = count - 1;
            while (lo < hi)
            {
                float pivot = Scratch[(lo + hi) / 2];
                int i = lo, j = hi;
                while (i <= j)
                {
                    while (Scratch[i] < pivot)
                        i++;
                    while (Scratch[j] > pivot)
                        j--;
                    if (i > j)
                        break;
                    float kept = Scratch[i];
                    Scratch[i++] = Scratch[j];
                    Scratch[j--] = kept;
                }
                if (k > j && k < i)
                    break;                   // (between the two parts: equal to the pivot)
                if (k <= j)
                    hi = j;
                else
                    lo = i;
            }
            return Scratch[k];
        }

        /// `phase in ROUND_PHASES`.
        static bool IsRoundPhase(int phase)
        {
            for (int i = 0; i < ROUND_PHASES.Count; i++)
                if (ROUND_PHASES[i] == phase)
                    return true;
            return false;
        }

        /// Frames per second the game can show: the frame cap (0 = none) or the screen's refresh rate,
        /// whichever is lower; 60 when the screen does not say (NaN or 0 on some systems).
        public static double TargetFps(int maxFps, double refresh)
        {
            double hz = refresh > 1.0 ? refresh : 60.0;         // false for NaN too
            return maxFps > 0 ? Math.Min(maxFps, hz) : hz;
        }

        // ---------------------------------------------------------------- AUTO graphics

        /// A frame while AUTO measures: the settle (shaders, the scene's first frames), then the frame
        /// times (a long one counts as 1 s at most) and the time the CPU or the GPU was busy per frame (the
        /// driver reports the GPU's where it can; 0 where it cannot).
        public void ProbeFrame(double frame, double cpuMs, double gpuMs)
        {
            if (!probing)
            {
                probing = true;
                probeWait = PROBE_SETTLE;
                probeSkip = PROBE_SETTLE_FRAMES;
                probeT = 0.0;
                probeMs.Clear();
                probeBusy.Clear();
                heldCount = 0;
                return;
            }
            if (probeWait > 0.0 || probeSkip > 0)
            {
                probeWait -= frame;
                probeSkip -= 1;
                return;
            }
            probeT += frame;
            probeMs.Add((float)(Math.Min(frame, 1.0) * 1000.0));
            probeBusy.Add((float)(gpuMs > 0.0 ? Math.Max(cpuMs, gpuMs) : 0.0));
            Remember(frame, cpuMs, gpuMs);
            if ((probeT < PROBE_TIME || probeMs.Count < PROBE_MIN) && probeT < PROBE_TIME * 3.0)
                return;
            double busyMs = Median(probeBusy);
            int was = Auto != null ? Auto.Graphics : 1;
            bool held = HeldFromOutside(heldMs, heldBusy, heldCount, TargetS * 1000.0, tickMs);
            bool up = Auto == null || Auto.AutoGraphicsFirstPass();
            double chipMs = KnowsTheBeat ? ChipOfTheWindow() : 0.0;
            int level = KnowsTheBeat
                ? RefineByWork(was, probeMs, MedianOf(heldMain, heldCount), chipMs, TargetS * 1000.0, Tick(), up, held, ThisPhone.Most())
                : RefineLevel(was, probeMs, busyMs, TargetS * 1000.0, up, held, ThisPhone.Most());
            StopProbe();
            if (Auto == null)
                return;
            Debug.Log(PickLine(was, level, Median(probeMs), busyMs, TargetS * 1000.0, phoneHz, unityHz, held, chipMs));
            Auto.FinishAutoGraphics(level);
        }

        static float[] Sorted(IReadOnlyList<float> values)
        {
            var s = new float[values.Count];
            for (int i = 0; i < s.Length; i++)
                s[i] = values[i];
            Array.Sort(s);                     // floats: any sort gives Godot's order (equal values are the same value)
            return s;
        }

        static double Median(IReadOnlyList<float> values) => Sorted(values)[values.Count / 2];

        /// The log's line for AUTO's answer, everything RefineLevel went by but the slow tenth of the frames: "WolfArena:
        /// AUTO graphics picked MEDIUM (measured at HIGH): median frame 33.3 ms, busy 12.1 ms, target 16.7 ms, screen
        /// 60.00 Hz (Android), 30.00 Hz (Unity)" (busy "unknown" where the driver does not tell), and that the frames are
        /// held from outside the game, which takes no level down (HeldFromOutside).
        public static string PickLine(int measuredAt, int picked, double frameMs, double busyMs, double targetMs, double phoneHz,
            double unityHz, bool held = false, double chipMs = 0.0)
        {
            return "WolfArena: AUTO graphics picked " + LevelName(picked) + " (measured at " + LevelName(measuredAt)
                + "): " + FramesText(frameMs, busyMs, targetMs) + (chipMs > 0.0 ? ", the graphics chip " + Ms(chipMs) : "")
                + ", screen " + ScreenText(phoneHz, unityHz) + (held ? HELD : "");
        }

        const string HELD = ", held from outside the game";

        static string FramesText(double frameMs, double busyMs, double targetMs) =>
            "median frame " + Ms(frameMs) + ", busy " + (busyMs > 0.0 ? Ms(busyMs) : "unknown") + ", target " + Ms(targetMs);

        static string LevelName(int level) => GameState.GRAPHICS_NAMES[Clampi(level, 0, GameState.GRAPHICS_NAMES.Count - 1)];

        static string Ms(double ms) => ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms";

        /// The screen's rate in a line of the log, as the phone says it and as Unity does: "60.00 Hz (Android), 30.00 Hz
        /// (Unity)"; "unknown" for a reading that is not a number above 0 (also in the frame-rate line: App's FrameRateLog).
        public static string ScreenText(double phoneHz, double unityHz) => Hz(phoneHz) + " (Android), " + Hz(unityHz) + " (Unity)";

        static string Hz(double hz) =>
            hz > 0.0 && !double.IsInfinity(hz) ? hz.ToString("0.00", CultureInfo.InvariantCulture) + " Hz" : "unknown";

        void StopProbe()
        {
            if (!probing)
                return;
            probing = false;
        }

        /// What this frame's CPU and GPU were busy, in ms, as Godot's _probe_frame adds them up (the render time on the
        /// CPU with the process and physics time; the GPU's): FrameTimingManager's latest frame, the main thread's
        /// work without its wait for the screen (PictureBeat.MainWork), or the render thread's when that is longer (Unity renders on
        /// a thread of its own), and the GPU's. Both 0 when it has no frame to tell of, and once it has told the same one for
        /// TIMING_OLD frames (it tells each some frames late, but a timer that stands still tells nothing of these).
        void MeasureRenderTime(out double cpuMs, out double gpuMs)
        {
            cpuMs = 0.0;
            gpuMs = 0.0;
            if (!LatestTiming(out FrameTiming t))
                return;
            timingAge = t.frameStartTimestamp != 0 && t.frameStartTimestamp == timingStart ? timingAge + 1 : 0;
            timingStart = t.frameStartTimestamp;
            if (timingAge >= TIMING_OLD)
                return;
            cpuMs = Math.Max(PictureBeat.MainWork(t.cpuFrameTime, t.cpuMainThreadFrameTime, t.cpuMainThreadPresentWaitTime),
                t.cpuRenderThreadFrameTime);
            gpuMs = t.gpuFrameTime;
        }

        const int TIMING_OLD = 10;

        /// FrameTimingManager's latest frame; false: it has none. Tests put a phone's in.
        public delegate bool TimingSource(out FrameTiming timing);
        public static TimingSource LatestTiming = AskFrameTimingManager;

        static bool AskFrameTimingManager(out FrameTiming timing)
        {
            FrameTimingManager.CaptureFrameTimings();
            bool told = FrameTimingManager.GetLatestTimings(1, Timing) > 0;
            timing = told ? Timing[0] : default;
            return told;
        }

        /// AUTO's measuring step: the level after a measuring window at `level` (LOW..HIGH). frame_ms holds
        /// the window's frame times, busy_ms is the median time the CPU or the GPU was busy per frame (0:
        /// the driver does not tell), target_ms the frame target. A median frame over target x SLOW, or
        /// one frame in ten over twice the target, is a level down (two when the median is over 1.6 x the
        /// target); when going up is allowed, a window well inside the budget (busy under 45 % of the
        /// target, one frame in ten at most 1.25 x it) is a level up, never past HIGH.
        /// Unity's own: frames `held` from outside the game (HeldFromOutside) are no level down; the level stays. And no level up
        /// past `most`, what the phone can hold (PhoneHolds.Most): three seconds in the lobby do not tell.
        public static int RefineLevel(int level, IReadOnlyList<float> frameMs, double busyMs, double targetMs, bool allowUp = true,
            bool held = false, int most = AUTO_MAX)
        {
            int lv = Clampi(level, 0, AUTO_MAX);
            if (frameMs.Count < REFINE_MIN || targetMs <= 0.0 || held)
                return lv;
            float[] s = Sorted(frameMs);       // (as Godot's PackedFloat32Array.sort())
            double median = s[s.Length / 2];
            double p90 = s[Math.Min((int)(s.Length * 0.9), s.Length - 1)];
            if (median > targetMs * 1.6)
                return Math.Max(lv - 2, 0);
            if (median > targetMs * SLOW || p90 > targetMs * 2.0)
                return Math.Max(lv - 1, 0);
            if (allowUp && busyMs > 0.0 && busyMs < targetMs * 0.45 && p90 <= targetMs * 1.25)
                return Math.Max(lv, Math.Min(lv + 1, Math.Min(most, AUTO_MAX)));
            return lv;
        }

        /// AUTO's measuring step where the rule knows the screen's beat: it goes by what a picture costs the GPU at `level` (`chipMs`),
        /// not by how long it was shown: a picture of 17 ms is shown for 33, and so is one of 30. And not by what it costs the
        /// processor (`mainMs`), which is as much at every level: where that needs two refreshes (`tickMs`), the GPU has as long.
        ///  - LOW and MEDIUM may take what an even 30 a second leaves them; HIGH what the frame rate asked for does at 0.8 of its
        ///    size (the governor's part), or MEDIUM gives more. Over that: a level down, and two over 1.6 x it;
        ///  - a level up as in RefineLevel, by the GPU's time.
        /// The lobby it is measured in costs the GPU rather more than a match. Where its time is not told, the frames' length
        /// decides, a level for a refresh too many (the next measurement may take another), unless the processor explains it.
        public static int RefineByWork(int level, IReadOnlyList<float> frameMs, double mainMs, double chipMs, double targetMs, double tickMs,
            bool allowUp = true, bool held = false, int most = AUTO_MAX)
        {
            int lv = Clampi(level, 0, AUTO_MAX);
            if (frameMs.Count < REFINE_MIN || targetMs <= 0.0 || tickMs <= 0.0 || held)
                return lv;
            float[] s = Sorted(frameMs);
            double median = s[s.Length / 2], p90 = s[Math.Min((int)(s.Length * 0.9), s.Length - 1)];
            int main = mainMs > 0.0 ? PictureBeat.Beats(mainMs, tickMs, PictureBeat.MAIN_ROOM) : 0;
            double asked = PictureBeat.Asked(targetMs, tickMs) * tickMs, even = Math.Max(asked, 1000.0 / 30.0);
            if (chipMs <= 0.0)
            {
                if (median > even * SLOW && main < PictureBeat.Shown(median, tickMs))
                    return Math.Max(lv - 2, 0);
                return (median > asked * SLOW || p90 > asked * 2.0) && main < PictureBeat.Shown(median, tickMs) ? Math.Max(lv - 1, 0) : lv;
            }
            double leaves = Math.Max(even, main * tickMs) * PictureBeat.CHIP_ROOM;
            double may = lv < AUTO_MAX ? leaves
                : Math.Max(asked, main * tickMs) * PictureBeat.CHIP_ROOM / PictureBeat.ChipAt(1.0, 1.0, 0.8, PictureBeat.Stays(lv));
            if (chipMs > Math.Max(leaves, may) * 1.6)
                return Math.Max(lv - 2, 0);
            if (chipMs > may)
                return Math.Max(lv - 1, 0);
            if (allowUp && chipMs < asked * 0.45 && p90 <= asked * 1.25)
                return Math.Max(lv, Math.Min(lv + 1, Math.Min(most, AUTO_MAX)));
            return lv;
        }

        /// device_level() for this device, as game.gd start_auto_graphics asks it: the GPU's name
        /// (RenderingServer.get_video_adapter_name: SystemInfo.graphicsDeviceName), the logical cores, the physical
        /// memory in bytes (SystemInfo gives MiB), the screen's own pixel size and whether it is a phone
        /// (OS.has_feature("mobile")); Unity's own: the processor's name (ThisPhone.Chip).
        public static int ThisDeviceLevel()
        {
            Display d = Display.main;
            var screen = d != null ? new Vector2Int(d.systemWidth, d.systemHeight)
                : new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);
            return DeviceLevel(ThisPhone.Gpu(), ThisPhone.Cores(), ThisPhone.MemoryMb() * 1024L * 1024L, screen, ThisPhone.Mobile(),
                ThisPhone.Chip());
        }

        static readonly string[] SoftRenderers = { "llvmpipe", "softpipe", "swiftshader", "lavapipe", "software" };

        /// AUTO's first guess for a device, before anything is measured (LOW 0 .. HIGH 2). A software
        /// renderer gets LOW and a desktop HIGH (MEDIUM with 2 cores or fewer). A phone starts at MEDIUM,
        /// its GPU family moves it a level (gpu_tier: entry level down, flagship up), then 4 cores or
        /// fewer, under 3 GiB of memory and a screen of over 3.2 million pixels (unless the GPU is a
        /// flagship one) each take a level off. 0 for cores or memory means unknown. Unity's own: never more than the
        /// phone can hold (PhoneHolds.Most: MEDIUM up to 4.2 GB of memory, LOW under 3), and the processor's name `chip` for the
        /// GPU's class.
        public static int DeviceLevel(string gpu, int cores, long memory, Vector2Int screen, bool mobile, string chip = "")
        {
            string g = GStr.ToLower(gpu ?? "");
            foreach (string soft in SoftRenderers)
                if (g.Contains(soft))
                    return 0;
            if (!mobile)
                return cores > 2 || cores <= 0 ? AUTO_MAX : 1;
            int tier = GpuTier(g, chip);
            int level = 1 + tier;
            if (cores > 0 && cores <= 4)
                level -= 1;
            if (memory > 0 && memory < 3L * 1024 * 1024 * 1024)
                level -= 1;
            if ((long)screen.x * screen.y > 3200000 && tier < 1)
                level -= 1;
            return Clampi(Math.Min(level, PhoneHolds.Most((int)Math.Min(memory / (1024 * 1024), int.MaxValue), tier)), 0, AUTO_MAX);
        }

        static readonly Regex Adreno = new Regex("adreno[^0-9]*([0-9]{3})", RegexOptions.CultureInvariant);
        static readonly Regex MaliG = new Regex("mali-g([0-9]+)", RegexOptions.CultureInvariant);
        static readonly Regex UnisocT = new Regex(@"\bt([0-9]{3,4})\b", RegexOptions.CultureInvariant);

        /// A mobile GPU's class from the name the driver gives: 1 flagship, -1 entry level, 0 mid range or
        /// unknown. Adreno: the hundreds are the generation, the rest the class within it (6x0-6x14 and
        /// 7x0-7x09 entry, up to x29 mid, x30 and over flagship; 5xx and older entry, 530/540 mid). Mali:
        /// G31-G52 and the T/4xx series entry, G57-G72 and G6xx mid, G76-G78 and G7xx/G9xx flagship.
        /// Immortalis and Xclipse flagship, PowerVR entry. Unity's own: a G57 with one core (OneCore, by the processor's name `chip`;
        /// "": not known) is entry level too.
        public static int GpuTier(string gpu, string chip = "")
        {
            string g = GStr.ToLower(gpu ?? "");
            if (g.Contains("immortalis") || g.Contains("xclipse"))
                return 1;
            if (g.Contains("powervr"))
                return -1;
            Match m = Adreno.Match(g);
            if (m.Success)
            {
                long n = GStr.ToInt(m.Groups[1].Value);
                long gen = n / 100;
                long sub = n % 100;
                if (gen <= 5)
                    return sub >= 30 ? 0 : -1;
                if (sub < (gen == 6 ? 15 : 10))
                    return -1;
                return sub < 30 ? 0 : 1;
            }
            if (g.Contains("mali-t") || g.Contains("mali-4"))
                return -1;
            m = MaliG.Match(g);
            if (m.Success)
            {
                long n = GStr.ToInt(m.Groups[1].Value);
                if (n >= 100)
                {
                    long series = n / 100;
                    return series <= 5 ? -1 : (series == 6 ? 0 : 1);
                }
                return n <= 52 || (n == 57 && OneCore(chip)) ? -1 : (n < 76 ? 0 : 1);
            }
            return 0;
        }

        /// Whether a processor has one core of the Mali-G57 where others have two to five: Unisoc's cheap ones. Before Android 12 a phone
        /// tells its board's name instead, which begins with "ums" there. Those for 5G (T740 to T770, T820, T8100 to T9100) have more.
        static bool OneCore(string chip)
        {
            string c = GStr.ToLower(chip ?? "");
            if ((!c.Contains("unisoc") && !c.Contains("spreadtrum") && !c.StartsWith("ums", StringComparison.Ordinal)) || c.Contains("ums9620"))
                return false;
            Match m = UnisocT.Match(c);
            long n = m.Success ? GStr.ToInt(m.Groups[1].Value) : 0;
            return !((n >= 740 && n <= 770) || n == 820 || (n >= 8100 && n <= 9100));
        }

        // ---------------------------------------------------------------- Godot's maths (core/math/math_funcs.h)
        // Ported from the Godot Engine (Math::snapped, Math::is_equal_approx: core/math/math_funcs.h), MIT: Copyright (c)
        // 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur.
        // The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").

        string Autotest() => Auto != null ? Auto.Autotest : "";

        /// clampf / CLAMP.
        static double Clampf(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);

        static int Clampi(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);

        /// lerpf: from + (to - from) * weight.
        static double Lerpf(double from, double to, double weight) => from + (to - from) * weight;

        /// snappedf: floor(value / step + 0.5) * step.
        static double Snappedf(double value, double step) => step != 0.0 ? Math.Floor(value / step + 0.5) * step : value;

        /// is_equal_approx: equal within CMP_EPSILON (0.00001) times the first, at least CMP_EPSILON.
        static bool IsEqualApprox(double a, double b)
        {
            if (a == b)
                return true;
            double tolerance = 0.00001 * Math.Abs(a);
            if (tolerance < 0.00001)
                tolerance = 0.00001;
            return Math.Abs(a - b) < tolerance;
        }
    }
}
