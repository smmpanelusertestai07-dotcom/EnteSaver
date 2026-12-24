// speed lane, tests only: a phone made of numbers. Its screen shows a picture only at a whole refresh, its processor and its
// graphics chip need given times for one, it is slow in a match's first seconds and may get hot; the frame-rate governor runs on it
// as in a match, and what the player would see is counted.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.Game.Tests.World
{
    /// <summary>The phone's numbers, all of a fight's pictures. Play() plays a match on it.</summary>
    public sealed class ModelPhone : IDisposable
    {
        public string Name = "";
        /// <summary>The screen's refreshes a second, and the pictures a second the frame rate setting asks for.</summary>
        public double Hz = 60.0, Asked = 60.0;
        /// <summary>The processor's ms for a picture, the same at every level.</summary>
        public double Main = 10.0;
        /// <summary>The graphics chip's ms for a picture of each level at its full size, and the part of it that stays however small the 3D
        /// picture is.</summary>
        public double[] Chip = { 8.0, 14.0, 20.0, 26.0 };
        public double[] Stays = { 0.6, 0.5, 0.4, 0.3 };
        /// <summary>What the driver tells of the chip's time: all of it, a part, nothing (0).</summary>
        public double Told = 1.0;
        /// <summary>Each picture's work is off by so much (one standard deviation), and slowly rises and falls by twice that.</summary>
        public double Noise = 0.05;
        /// <summary>Another run of the same match: other noise, and what the fights cost swells and falls at other moments.</summary>
        public int Run;
        /// <summary>A match's first seconds: everything takes so much longer.</summary>
        public double SlowFor = 10.0, SlowBy = 1.4;
        /// <summary>From this second on the phone is hot: within a minute everything takes so much longer.</summary>
        public double HotAt = double.PositiveInfinity, HotBy = 1.0;
        /// <summary>What each fight's pictures cost, of the usual, over and over: some fights are fought in a corner, some in the open.</summary>
        public double[] FightsCost = { 1.0 };
        /// <summary>Held at so many pictures a second from outside the game (0: it is not), from and to these seconds.</summary>
        public double Held, HeldFrom, HeldTo = double.PositiveInfinity;
        /// <summary>The chip clocks itself down until it is busy for seven tenths of the time, and takes its full clock again when it gets more to
        /// do or a picture comes late: the times it tells are then longer than its work.</summary>
        public bool ClocksItselfDown;
        /// <summary>What the picture takes longer in which the 3D size or the graphics level changes (ms).</summary>
        public double ANewSize = 70.0, ANewLevel = 350.0;
        /// <summary>From this second on the screen runs at another rate.</summary>
        public double HzFrom = double.PositiveInfinity, HzThen = 60.0;
        /// <summary>The player opens the pause menu at this second of the match (0: never).</summary>
        public double PausedAt;
        /// <summary>The screen's short side, and what the phone says of itself.</summary>
        public int Side = 720, MemoryMb = 3700;
        public string Gpu = "Mali-G52 MC2";

        const int PREP = 0, FIGHT = 1, BREAK = 3;
        const double PICK_S = 15.0, NEXT_S = 5.0;    // the weapon pick before the first fight, and the wait before the others
        const int TOLD_LATE = 4;                 // the frame timers tell a picture so many later

        /// <summary>What the player saw.</summary>
        public sealed class Seen
        {
            public string Phone = "";
            public double Seconds, FightSeconds, SizeOfFights;
            public int Pictures, FightPictures, Late, Over50;
            /// <summary>Changes of the 3D size in each fight, and between them.</summary>
            public readonly List<int> SizesInFights = new List<int>();
            public int SizesBetween;
            /// <summary>... and how many of them made the picture bigger.</summary>
            public int Bigger;
            /// <summary>The graphics levels one after the other, the fights before each new one, and the lines that said so.</summary>
            public readonly List<int> Levels = new List<int>(), NewLevelAfter = new List<int>();
            public readonly List<string> Said = new List<string>();
            /// <summary>Everything that changed: "12.3 s fight 1: 100 -> 70 %".</summary>
            public readonly List<string> Events = new List<string>();
            /// <summary>Pictures a second of each fight.</summary>
            public readonly List<double> Rates = new List<double>();
            public double LastSize = 1.0;

            public double Rate => FightPictures / FightSeconds;
            public double LateShare => (double)Late / Math.Max(FightPictures, 1);
            public double MeanSize => SizeOfFights / FightSeconds;
            public int SizesInAll => SizesInFights.Sum();

            public override string ToString() => string.Format(CultureInfo.InvariantCulture,
                "{0,5:0.0} a second, {1,4:0.0} % late, {2,3} over 50 ms, size {3:0.00}, changes in fights {4}, between {5}, levels {6}",
                Rate, LateShare * 100.0, Over50, MeanSize, SizesInFights.Count == 0 ? "-" : string.Join("+", SizesInFights), SizesBetween,
                string.Join(" > ", Levels.Select(l => GameState.GRAPHICS_NAMES[l])));

            public string Story()
            {
                var s = new StringBuilder(Phone).Append(": ").Append(this).AppendLine();
                s.Append("    fights: ").AppendLine(string.Join(" ", Rates.Select(r => r.ToString("0.0", CultureInfo.InvariantCulture))));
                foreach (string e in Events)
                    s.Append("    ").AppendLine(e);
                return s.ToString();
            }
        }

        readonly PerfGovernor.TimingSource timingBefore = PerfGovernor.LatestTiming;
        readonly Func<int> sideBefore = GraphicsLevels.ShortSide;
        readonly List<GameObject> made = new List<GameObject>();
        readonly FrameTiming[] told = new FrameTiming[TOLD_LATE + 1];
        ulong frames;
        uint dice;
        double clock = 1.0, busy = 0.7, shownBefore; // the chip's clock, of its full one, and how much of the time it was busy of late

        public PerfGovernor Governor { get; private set; }
        /// <summary>The app's settings and its AUTO graphics: the same for every match until the phone is a new one.</summary>
        public GameState Game { get; private set; }
        AutoGraphics auto;
        bool newLevel;

        public void Dispose()
        {
            PerfGovernor.LatestTiming = timingBefore;
            GraphicsLevels.ShortSide = sideBefore;
            GraphicsLevels.Scale3D = 1f;
            ThisPhone.AskTheDevice();
            foreach (GameObject go in made)
                UnityEngine.Object.DestroyImmediate(go);
            made.Clear();
        }

        /// <summary>One match of `seconds`: the weapon pick, a fight, the break, and so on; `fights` are their lengths, over and over; none: one
        /// fight without an end, against the target dummy. `level`: the graphics level, picked by hand.</summary>
        public Seen Play(int level, double seconds, params double[] fights)
        {
            bool dummy = fights.Length == 0;
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => MemoryMb;
            ThisPhone.Gpu = () => Gpu;
            GraphicsLevels.ShortSide = () => Side;
            var seen = new Seen { Phone = Name };
            Game ??= AutoGraphicsTests.NewGame();
            auto ??= new AutoGraphics(Game, () => newLevel = true);
            Game.Settings["graphics_auto"] = false;
            Game.Settings["graphics"] = (long)level;
            var go = new GameObject("ModelPhone");
            made.Add(go);
            PerfGovernor g = Governor = go.AddComponent<PerfGovernor>();
            newLevel = false;
            g.Auto = auto;
            g.Say = (line, why) => seen.Said.Add(line + " | " + why);
            g.ResetLevel(ArenaLookRules.Scale3D(level, Side));
            PerfGovernor.LatestTiming = (out FrameTiming t) =>
            {
                t = told[(frames + 1) % (ulong)told.Length];
                return frames > TOLD_LATE;
            };
            seen.Levels.Add(level);
            frames = 0;
            if (dice == 0)
                dice = 2463534242u + 7919u * (uint)Run;
            (clock, busy, shownBefore) = (1.0, 0.7, 0.0);
            int phase = PREP, fight = 0;
            double left = PICK_S, extra = 0.0, size = 1.0, fightT = 0.0, usual = 0.0;
            int fightPictures = 0;
            for (double t = 0.0; t < seconds;)
            {
                if (t >= HzFrom)
                    (Hz, HzFrom) = (HzThen, double.PositiveInfinity);
                double frame = Picture(t, level, size, phase, extra, phase == FIGHT ? FightsCost[(fight - 1) % FightsCost.Length] : 1.0);
                extra = 0.0;
                t += frame;
                left -= frame;
                seen.Pictures++;
                if (phase == FIGHT)
                {
                    fightPictures++;
                    fightT += frame;
                    seen.SizeOfFights += frame * size;
                    usual = usual <= 0.0 ? frame : usual + (frame - usual) * 0.05;
                    if (frame > usual + 0.6 / Hz)
                        seen.Late++;
                    if (frame > 0.0505)
                        seen.Over50++;
                }
                g.Process(frame, phase, (int)Asked, Hz);
                bool paused = PausedAt > 0.0 && t >= PausedAt && t - frame < PausedAt;
                if (paused)
                    g.WhilePaused(dummy);
                if (newLevel)
                {
                    newLevel = false;
                    int to = g.Auto.Graphics;
                    seen.Events.Add(When(t, phase, fight) + (paused ? "paused, " : "") + GameState.GRAPHICS_NAMES[level] + " -> " + GameState.GRAPHICS_NAMES[to]);
                    seen.Levels.Add(level = to);
                    seen.NewLevelAfter.Add(fight);
                    g.ResetLevel(ArenaLookRules.Scale3D(level, Side));
                    extra += ANewLevel;
                    size = 1.0;
                }
                double now = Math.Min(g.Scale / g.Ceiling, 1.0);
                if (Math.Abs(now - size) > 0.001)
                {
                    seen.Events.Add(When(t, phase, fight) + (paused ? "paused, " : "") + Percent(size) + " -> " + Percent(now) + " %");
                    if (phase == FIGHT && !paused)
                        seen.SizesInFights[seen.SizesInFights.Count - 1]++;
                    else
                        seen.SizesBetween++;
                    if (now > size)
                        seen.Bigger++;
                    extra += ANewSize;
                    size = now;
                }
                if (left > 0.0)
                    continue;
                if (phase == PREP)
                {
                    phase = FIGHT;
                    left = dummy ? double.PositiveInfinity : fights[fight % fights.Length];
                    fight++;
                    seen.SizesInFights.Add(0);
                    fightT = usual = 0.0;
                    fightPictures = 0;
                }
                else if (phase == FIGHT)
                {
                    phase = BREAK;
                    left = RoundRules.BREAK_S;
                    EndOfAFight();
                }
                else
                {
                    phase = PREP;
                    left = NEXT_S;
                }
            }
            if (phase == FIGHT)
                EndOfAFight();
            seen.Seconds = seconds;
            seen.LastSize = size;
            return seen;

            void EndOfAFight()
            {
                seen.Rates.Add(fightPictures / Math.Max(fightT, 0.001));
                seen.FightPictures += fightPictures;
                seen.FightSeconds += fightT;
            }
        }

        static string When(double t, int phase, int fight) => string.Format(CultureInfo.InvariantCulture, "{0,6:0.0} s {1} {2}: ", t,
            phase == FIGHT ? "fight" : phase == BREAK ? "break after" : "pick after", fight);

        static string Percent(double size) => (size * 100.0).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>The next picture: what it costs, how long it is shown (s), and what the frame timers will tell of it.</summary>
        double Picture(double t, int level, double size, int phase, double extraMs, double by)
        {
            double tick = 1000.0 / Hz;
            double slow = t < SlowFor ? SlowBy : 1.0;
            double hot = t < HotAt ? 1.0 : 1.0 + (HotBy - 1.0) * Math.Min((t - HotAt) / 60.0, 1.0);
            double scene = (phase == FIGHT ? 1.0 + 2.0 * Noise * Math.Sin((t + 2.6 * Run) / 5.0) : phase == BREAK ? 0.6 : 0.9) * slow * hot * by;
            double main = Main * scene * (1.0 + Noise * Normal());
            double chip = Chip[level] * (Stays[level] + (1.0 - Stays[level]) * size * size) * scene * (1.0 + Noise * Normal()) / clock;
            double shown = Math.Max(Math.Ceiling(Math.Max(main, chip) / tick - 1e-9), PictureBeat.Asked(1000.0 / Math.Min(Asked, Hz), tick)) * tick;
            if (Held > 0.0 && t >= HeldFrom && t < HeldTo)
                shown = Math.Max(shown, 1000.0 / Held);
            shown += Math.Ceiling(extraMs / tick - 1e-9) * tick;
            if (ClocksItselfDown)
            {
                busy += 0.2 * (chip / shown - busy);
                clock = busy > 0.85 || shown > shownBefore + tick * 0.5 ? 1.0 : busy < 0.65 ? Math.Max(clock * busy / 0.7, 0.3) : clock;
                shownBefore = shown;
            }
            frames++;
            told[frames % (ulong)told.Length] = new FrameTiming
            {
                frameStartTimestamp = frames, cpuFrameTime = shown, cpuMainThreadFrameTime = main,
                cpuMainThreadPresentWaitTime = Math.Max(shown - main, 0.0), cpuRenderThreadFrameTime = main * 0.3,
                gpuFrameTime = chip * Told,
            };
            return shown / 1000.0;
        }

        // a number of the normal distribution, cut at three; the same ones in every run and on every computer
        double Normal()
        {
            double sum = 0.0;
            for (int i = 0; i < 12; i++)
            {
                dice ^= dice << 13;
                dice ^= dice >> 17;
                dice ^= dice << 5;
                sum += dice / 4294967296.0;
            }
            return Math.Max(-3.0, Math.Min(3.0, sum - 6.0));
        }
    }
}
