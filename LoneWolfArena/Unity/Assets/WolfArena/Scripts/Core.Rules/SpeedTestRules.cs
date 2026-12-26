// The speed test of a test build (App/SpeedTest; never in a release build, no Godot source), its engine-free half: the
// steps it walks through, where the view looks in each, how a step's pictures are counted, and the plain rules that say
// which part of the phone is slow and which graphics level suits it. The texts of the result page and of the log are
// SpeedTestReport's. (A "picture" is a frame: the page and the log are read by people who are not programmers.)
using System;
using System.Collections.Generic;

namespace WolfArena.Core.Rules
{
    /// <summary>What a step of the speed test takes away from the picture.</summary>
    public enum SpeedOff
    {
        Nothing,
        Hud,
        SunShadow,
        Glow,
        EdgeSmoothing,
        ExtraLamps,
        HalfSize,
        Fighters,
    }

    /// <summary>What is slow on the phone, as the result page says it.</summary>
    public enum SlowPart
    {
        Nothing,
        GraphicsChip,
        Processor,
        Hud,
        Memory,
    }

    /// <summary>What the player does in the step that runs and fires (SpeedTestRules.ACTS).</summary>
    public enum SpeedAct
    {
        Fire,
        Stop,
        Reload,
        SideGun,
        Gun,
        TakeGrenade,
        Throw,
        Wall,
    }

    /// <summary>One step: a graphics level (LOW 0 .. EXTREME 3) and at most one thing off; in the last one the player runs.</summary>
    public readonly struct SpeedStep
    {
        public readonly string Name;
        public readonly int Level;
        public readonly SpeedOff Off;
        /// <summary>The player runs his way round the hall and does what a fight has (ACTS), measured for RUN_S; in the others he stands
        /// and looks about.</summary>
        public readonly bool Run;

        public SpeedStep(string name, int level, SpeedOff off = SpeedOff.Nothing, bool run = false)
        {
            Name = name;
            Level = level;
            Off = off;
            Run = run;
        }

        /// <summary>So long the step is measured (s).</summary>
        public double Seconds => Run ? SpeedTestRules.RUN_S : SpeedTestRules.MEASURE_S;
    }

    /// <summary>What was measured in a step. NaN: the phone does not tell.</summary>
    public struct SpeedRow
    {
        public string Name;
        /// <summary>Pictures a second (mean), a picture's mean ms, the slowest picture's ms, and how many took longer than
        /// SpeedTestRules.LONG_MS.</summary>
        public double Fps, Ms, WorstMs;
        public int Long;
        /// <summary>Pictures a second that came later than LATE beats of the screen: there one was missing.</summary>
        public double Missed;
        /// <summary>The middle values: the processor's main part, its drawing part, the graphics chip (ms of work: the wait
        /// for the screen is not in them), and that wait of the main part.</summary>
        public double Main, Draw, Gpu, Wait;
        /// <summary>Collections of garbage.</summary>
        public int Garbage;
    }

    /// <summary>The phone's memory in MB (-1: not known) and its own word that it is short of it.</summary>
    public struct SpeedMemory
    {
        public double TotalMb, FreeMb, AppMb;
        public bool Low;
    }

    /// <summary>The speed test's steps and rules (see the file's head).</summary>
    public static class SpeedTestRules
    {
        /// <summary>A step: so long to settle (the new level's shaders and textures come in, late answers of the step before
        /// go by), then measured.</summary>
        public const double SETTLE_S = 1.5;
        public const double MEASURE_S = 4.0;
        /// <summary>The step that runs and fires is measured for so long.</summary>
        public const double RUN_S = 12.0;

        /// <summary>A picture longer than this is felt as a hang (ms).</summary>
        public const double LONG_MS = 50.0;
        /// <summary>A picture later than so many beats of the screen: one is missing.</summary>
        public const double LATE = 1.5;
        /// <summary>What the step that runs and fires should keep: at most so many pictures missing a second, none longer than so many ms.</summary>
        public const double RUN_MISSED = 0.5, RUN_WORST_MS = 80.0;

        /// <summary>The directions the view looks in, in every step the same.</summary>
        public const int VIEWS = 8;

        /// <summary>The rows the rules read: LOW's, HIGH's (from which one thing after another is taken away) and those without
        /// the HUD and at half the 3D size.</summary>
        public const int LOW = 0, HIGH = 2, EXTREME = 3, NO_HUD = 4, HALF_SIZE = 9;
        /// <summary>The row of the step that runs and fires, the last one. The rules for the slow part and the best level read the ones
        /// before it, in which the view is the same.</summary>
        public const int RUN = 11;

        public static readonly IReadOnlyList<SpeedStep> STEPS = Array.AsReadOnly(new[]
        {
            new SpeedStep("LOW", 0),
            new SpeedStep("MEDIUM", 1),
            new SpeedStep("HIGH", 2),
            new SpeedStep("EXTREME", 3),
            new SpeedStep("HUD OFF", 2, SpeedOff.Hud),
            new SpeedStep("SUN SHADOW OFF", 2, SpeedOff.SunShadow),
            new SpeedStep("GLOW OFF", 2, SpeedOff.Glow),
            new SpeedStep("EDGE SMOOTHING OFF", 2, SpeedOff.EdgeSmoothing),
            new SpeedStep("EXTRA LAMPS OFF", 2, SpeedOff.ExtraLamps),
            new SpeedStep("3D SIZE HALF", 2, SpeedOff.HalfSize),
            new SpeedStep("FIGHTERS HIDDEN", 2, SpeedOff.Fighters),
            new SpeedStep("MEDIUM, RUN AND FIRE", 1, SpeedOff.Nothing, true),
        });

        /// <summary>What the player does on the way, each once, at these seconds of the measured part: one magazine, its reload, the other
        /// gun and back, a grenade, a wall.</summary>
        public static readonly IReadOnlyList<(double At, SpeedAct Act)> ACTS = Array.AsReadOnly(new[]
        {
            (0.5, SpeedAct.Fire), (4.5, SpeedAct.Stop), (4.6, SpeedAct.Reload), (7.4, SpeedAct.SideGun), (8.4, SpeedAct.Gun),
            (9.2, SpeedAct.TakeGrenade), (9.8, SpeedAct.Throw), (10.8, SpeedAct.Wall),
        });

        /// <summary>His way round the hall: so many places on a ring of so many metres about its middle; how fast he turns to where he runs
        /// (rad a second), and how near a corner of the way counts as reached (m).</summary>
        public const int RUN_PLACES = 8;
        public const double RUN_REACH = 7.0, RUN_TURN = 3.5, RUN_NEAR = 0.7;

        // ------------------------------------------------------------------ the big map, after the steps

        /// <summary>The big map's levels, in a row each: at each of its places the view goes round once in BAY_S; a new level has
        /// BAY_CALM_S first.</summary>
        public static readonly IReadOnlyList<string> BAY_LEVELS = Array.AsReadOnly(new[] { "BIG MAP LOW", "BIG MAP MEDIUM", "BIG MAP HIGH" });
        public const double BAY_S = 10.0, BAY_CALM_S = 5.0;
        /// <summary>What a picture of the big map may take of the processor's main part and of the graphics chip (ms); none may hang.</summary>
        public const double BAY_MAIN_MS = 12.0, BAY_GPU_MS = 8.0;

        /// <summary>The big map runs as it should (a part the phone does not tell counts as good).</summary>
        public static bool BayWell(in SpeedRow row) => !(row.Main > BAY_MAIN_MS) && !(row.Gpu > BAY_GPU_MS) && row.WorstMs <= LONG_MS;

        /// <summary>The big map's time (s) with so many places.</summary>
        public static double BayWhole(int places) => BAY_LEVELS.Count * (BAY_CALM_S + (places - 1) * SETTLE_S + places * BAY_S);

        /// <summary>All the steps' time (s).</summary>
        public static double Whole()
        {
            double s = 0.0;
            foreach (SpeedStep step in STEPS)
                s += SETTLE_S + step.Seconds;
            return s;
        }

        /// <summary>How far he turns in `delta` s towards a way that is `off` rad beside where he looks.</summary>
        public static double Turn(double off, double delta) =>
            Math.Max(-RUN_TURN * delta, Math.Min(RUN_TURN * delta, Math.IEEERemainder(off, GMath.TAU)));

        /// <summary>The step that runs and fires went as it should.</summary>
        public static bool RunsWell(in SpeedRow row) => row.Missed <= RUN_MISSED && row.WorstMs <= RUN_WORST_MS;

        /// <summary>The direction the view looks in `t` seconds into a step (0 .. VIEWS - 1): all of them once while it
        /// settles, all of them once again while it is measured.</summary>
        public static int View(double t)
        {
            double part = t < SETTLE_S ? t / SETTLE_S : (t - SETTLE_S) / MEASURE_S;
            return Math.Max(0, Math.Min((int)Math.Floor(part * VIEWS), VIEWS - 1));
        }

        /// <summary>The player's aim_yaw for direction `k` (an eighth of a turn each, Godot radians).</summary>
        public static double Yaw(int k) => k * GMath.TAU / VIEWS;

        // ------------------------------------------------------------------ the rules

        /// <summary>The pictures a second that feel smooth on a screen (or under a limit) of `limit` a second, and those that
        /// can still be played with.</summary>
        public static double Smooth(double limit) => Math.Min(54.0, 0.9 * Limit(limit));
        public static double Playable(double limit) => Math.Min(40.0, 0.9 * Limit(limit));

        static double Limit(double limit) => limit > 0.0 ? limit : 60.0;

        /// <summary>A memory this small beside the phone's own, or an app this large in it, is short (parts of the whole).</summary>
        public const double FREE_SHORT = 0.08;
        public const double APP_LARGE = 0.2;

        /// <summary>
        /// The level to play on: the highest that is smooth; when none is, the highest up to HIGH that can be played with;
        /// else LOW.
        /// </summary>
        public static int BestLevel(IReadOnlyList<SpeedRow> rows, double limit)
        {
            for (int g = EXTREME; g > LOW; g--)
            {
                if (rows[g].Fps >= Smooth(limit))
                    return g;
            }
            if (rows[LOW].Fps >= Smooth(limit))
                return LOW;
            for (int g = HIGH; g > LOW; g--)
            {
                if (rows[g].Fps >= Playable(limit))
                    return g;
            }
            return LOW;
        }

        /// <summary>
        /// What is slow, by HIGH's row and what the steps after it saved:
        ///  - MEMORY: the phone is short of it (or garbage is collected in every step) and pictures hang although the rate is
        ///    good;
        ///  - NOTHING: HIGH is smooth, and hardly a picture hangs;
        ///  - HUD: without it a quarter of the work of the processor's main part is gone, more than anything else saves, and
        ///    no other part of the phone works longer than that one (where no part is told: a quarter of the picture's time);
        ///  - GRAPHICS CHIP: at half the 3D size the pictures come faster, or the chip works longer on a picture than either
        ///    part of the processor; where the phone does not tell its work, LOW makes the pictures come faster;
        ///  - PROCESSOR: everything else.
        /// </summary>
        public static SlowPart Slow(IReadOnlyList<SpeedRow> rows, double limit, in SpeedMemory memory)
        {
            double hangs = Hangs(rows);
            if (hangs >= 1.0 && (Short(memory) || Garbage(rows) >= Standing(rows)))
                return SlowPart.Memory;
            SpeedRow high = rows[HIGH];
            if (high.Fps >= Smooth(limit))
                return hangs >= 1.0 ? SlowPart.Processor : SlowPart.Nothing;
            if (HudIsSlow(rows, limit))
                return SlowPart.Hud;
            double cpu = Longer(high.Main, high.Draw);
            // (first what really happens: a drawing thread that waits for the chip can look as busy as the chip)
            if (rows[HALF_SIZE].Ms <= 0.85 * high.Ms)
                return SlowPart.GraphicsChip;
            if (high.Gpu > 0.0)
                return high.Gpu >= cpu || double.IsNaN(cpu) ? SlowPart.GraphicsChip : SlowPart.Processor;
            if (cpu >= 0.75 * high.Ms)
                return SlowPart.Processor;
            return rows[LOW].Ms <= 0.8 * high.Ms ? SlowPart.GraphicsChip : SlowPart.Processor;
        }

        // (0.9: two parts that take about as long are both the longest)
        static bool HudIsSlow(IReadOnlyList<SpeedRow> rows, double limit)
        {
            if (Most(rows, limit) != NO_HUD)
                return false;
            SpeedRow high = rows[HIGH];
            if (ByParts(rows, limit) && high.Main > 0.0)
                return Won(high.Main, rows[NO_HUD].Main) >= 0.25 * high.Main && high.Main >= 0.9 * Work(high);
            return Saved(rows, NO_HUD, limit) >= 0.25 * high.Ms;
        }

        /// <summary>Whether the memory is short: the phone says so, too little of it is free, or the app takes too much.</summary>
        public static bool Short(in SpeedMemory m) => m.Low
            || (m.TotalMb > 0.0 && m.FreeMb >= 0.0 && m.FreeMb < FREE_SHORT * m.TotalMb)
            || (m.TotalMb > 0.0 && m.AppMb > APP_LARGE * m.TotalMb);

        /// <summary>The hanging pictures of a step (mean) that its rate does not explain: only of the steps whose pictures come
        /// at 30 a second or faster.</summary>
        public static double Hangs(IReadOnlyList<SpeedRow> rows)
        {
            int n = 0, hangs = 0;
            for (int i = 0; i < Standing(rows); i++)
            {
                if (rows[i].Fps < 29.0)
                    continue;
                n++;
                hangs += rows[i].Long;
            }
            return n > 0 ? (double)hangs / n : 0.0;
        }

        /// <summary>The rows of the steps in which he stands: all before RUN.</summary>
        public static int Standing(IReadOnlyList<SpeedRow> rows) => Math.Min(rows.Count, RUN);

        static int Garbage(IReadOnlyList<SpeedRow> rows)
        {
            int n = 0;
            for (int i = 0; i < Standing(rows); i++)
                n += rows[i].Garbage;
            return n;
        }

        /// <summary>
        /// Whether what a step saves is read from its parts and not from its pictures' time: where the phone tells the
        /// graphics chip's work, and where HIGH already comes at the screen's rate (a picture's time then shows no saving).
        /// </summary>
        public static bool ByParts(IReadOnlyList<SpeedRow> rows, double limit) =>
            rows[HIGH].Gpu > 0.0 || rows[HIGH].Fps >= 0.93 * Limit(limit);

        /// <summary>
        /// The ms of work that go when step `i`'s thing is off, against HIGH's picture (never below 0). ByParts: the most that
        /// one part of the phone wins (its main part, its drawing part or its graphics chip: also where another one works as
        /// long, so that the picture itself hardly comes faster); a phone that tells no part: the picture's time.
        /// </summary>
        public static double Saved(IReadOnlyList<SpeedRow> rows, int i, double limit)
        {
            SpeedRow high = rows[HIGH], row = rows[i];
            if (ByParts(rows, limit) && Work(high) > 0.0)
                return Math.Max(Won(high.Main, row.Main), Math.Max(Won(high.Draw, row.Draw), Won(high.Gpu, row.Gpu)));
            return Won(high.Ms, row.Ms);
        }

        /// <summary>What a part wins (0: it takes longer, or one of the two times is not known).</summary>
        static double Won(double before, double after) => before > after ? before - after : 0.0;

        /// <summary>The time of the part that works the longest on a picture (NaN: the phone tells none).</summary>
        static double Work(in SpeedRow row) => Longer(Longer(row.Main, row.Draw), row.Gpu);

        /// <summary>The step after EXTREME whose missing thing saves the most (the first of equal ones).</summary>
        public static int Most(IReadOnlyList<SpeedRow> rows, double limit)
        {
            int most = NO_HUD;
            for (int i = NO_HUD + 1; i < Standing(rows); i++)
            {
                if (Saved(rows, i, limit) > Saved(rows, most, limit))
                    most = i;
            }
            return most;
        }

        /// <summary>The longer of two times, of which either may be unknown (NaN).</summary>
        static double Longer(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b);
    }

    /// <summary>
    /// A step's pictures as they come (nothing is allocated for one). A picture's time is known when the next one begins; its
    /// parts (the processor's, the graphics chip's) come some pictures later, or never.
    /// </summary>
    public sealed class SpeedMeter
    {
        /// <summary>The most answers about a picture's parts kept in a step (240 a second for longer than one takes).</summary>
        public const int MOST = 1200;

        readonly double[] mains, draws, gpus, waits;
        int mainN, drawN, gpuN, waitN;
        double seconds, worst, late;
        int frames, longs, missed, garbage0;

        public int Frames => frames;

        public SpeedMeter(int most = MOST)
        {
            mains = new double[most];
            draws = new double[most];
            gpus = new double[most];
            waits = new double[most];
        }

        /// <summary>A new step; `garbage`: the collections so far (GC.CollectionCount); `limit`: the pictures a second that the screen and
        /// the game's own cap let through.</summary>
        public void Begin(int garbage, double limit = 60.0)
        {
            mainN = drawN = gpuN = waitN = frames = longs = missed = 0;
            seconds = worst = 0.0;
            late = SpeedTestRules.LATE / (limit > 0.0 ? limit : 60.0);
            garbage0 = garbage;
        }

        /// <summary>A picture that took `s` seconds.</summary>
        public void Picture(double s)
        {
            if (double.IsNaN(s) || s <= 0.0)
                return;
            frames++;
            seconds += s;
            if (s > worst)
                worst = s;
            if (s * 1000.0 > SpeedTestRules.LONG_MS)
                longs++;
            if (s > late)
                missed++;
        }

        /// <summary>A picture's parts in ms (0 or less, or NaN: that part is not known), and the main part's wait for the
        /// screen (known with that part, and then 0 is one).</summary>
        public void Parts(double main, double draw, double gpu, double wait = 0.0)
        {
            Keep(mains, ref mainN, main);
            Keep(draws, ref drawN, draw);
            Keep(gpus, ref gpuN, gpu);
            if (main > 0.0 && wait >= 0.0 && waitN < waits.Length)
                waits[waitN++] = wait;
        }

        static void Keep(double[] to, ref int n, double ms)
        {
            if (ms > 0.0 && n < to.Length)
                to[n++] = ms;
        }

        /// <summary>The step's row. It sorts what it kept: once, at the step's end.</summary>
        public SpeedRow Row(string name, int garbage) => new SpeedRow
        {
            Name = name,
            Fps = seconds > 0.0 ? frames / seconds : 0.0,
            Ms = frames > 0 ? seconds * 1000.0 / frames : 0.0,
            WorstMs = worst * 1000.0,
            Long = longs,
            Missed = seconds > 0.0 ? missed / seconds : 0.0,
            Main = Median(mains, mainN),
            Draw = Median(draws, drawN),
            Gpu = Median(gpus, gpuN),
            Wait = Median(waits, waitN),
            Garbage = Math.Max(0, garbage - garbage0),
        };

        /// <summary>The middle value of the first `n` of `values` (they get sorted): of two middle ones the mean; NaN of
        /// none.</summary>
        public static double Median(double[] values, int n)
        {
            if (n <= 0)
                return double.NaN;
            Array.Sort(values, 0, n);
            return n % 2 == 1 ? values[n / 2] : (values[n / 2 - 1] + values[n / 2]) / 2.0;
        }
    }
}
