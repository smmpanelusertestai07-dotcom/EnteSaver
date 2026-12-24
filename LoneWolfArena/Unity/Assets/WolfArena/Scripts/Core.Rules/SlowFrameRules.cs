// A test build's watch over long pictures (frames), its engine-free half (App/SpeedTest/SlowFrames is the engine's; never
// in a release build, no Godot source): which pictures are told, how the engine's late answer about a picture's parts finds
// it, and the line the log gets. In a normal picture nothing is allocated; a line is made only for a picture that has
// already hung, and for so many of a match at most.
using System;
using System.Globalization;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// <summary>The watch over long pictures (see the file's head).</summary>
    public sealed class SlowFrameRules
    {
        /// <summary>The word in front of its lines in the log.</summary>
        public const string TAG = "SLOWFRAME";

        /// <summary>The most lines of a match (and of the time between two).</summary>
        public const int MOST_LINES = 60;

        /// <summary>The pictures a line waits for the answer about its parts (the engine has it some pictures later); then it
        /// is told without them.</summary>
        public const int WAIT = 8;

        /// <summary>The long pictures that can wait at once (more in WAIT pictures: the oldest is told as it is).</summary>
        public const int PENDING = 4;

        struct Slow
        {
            public bool On;
            public double Ms, At, NoCore, Main, Wait, Draw, Gpu;
            public double Off;          // how far the answer it has is from its ms (none yet: infinity)
            public int Marks, Garbage, Waited;
            public string Phase, Scene;
        }

        readonly Slow[] slow = new Slow[PENDING];
        readonly StringBuilder text = new StringBuilder(256);
        readonly int[] seen = new int[FrameMarks.Count];     // in how many of the match's pictures each mark was set
        int pictures, longs;
        int left = MOST_LINES;
        int next;               // where the next one goes: the oldest

        /// <summary>The lines this match may still have.</summary>
        public int Left => left;

        /// <summary>A match begins, or is over: its own MOST_LINES from here on.</summary>
        public void Begin()
        {
            left = MOST_LINES;
            pictures = longs = 0;
            Array.Clear(seen, 0, seen.Length);
        }

        /// <summary>A picture of the match, of `ms`, with its `marks`: counted for Sum.</summary>
        public void Count(double ms, int marks)
        {
            pictures++;
            if (Told(ms, false))
                longs++;
            for (int i = 0; i < seen.Length && marks != 0; i++, marks >>= 1)
                seen[i] += marks & 1;
        }

        /// <summary>
        /// The line at a match's end: its pictures, how many of them were long (also those that got no line), and in what part
        /// of all of them each mark was set: a mark that is in many pictures is in many long ones by chance alone. null: no
        /// picture was counted.
        /// </summary>
        public string Sum(string scene)
        {
            if (pictures == 0)
                return null;
            text.Clear();
            text.Append(TAG).Append(" sum ").Append(scene).Append(": ").Append(pictures.ToString(CultureInfo.InvariantCulture))
                .Append(" pictures, ").Append(longs.ToString(CultureInfo.InvariantCulture)).Append(" over 50 ms; marks in all pictures:");
            bool any = false;
            for (int i = 0; i < seen.Length; i++)
            {
                if (seen[i] == 0)
                    continue;
                text.Append(any ? ", " : " ").Append(FrameMarks.Name(i)).Append(' ')
                    .Append(SpeedTestReport.One(100.0 * seen[i] / pictures)).Append(" %");
                any = true;
            }
            if (!any)
                text.Append(" -");
            return text.ToString();
        }

        /// <summary>The line after Sum's: how much memory the app has at a match's end (MB; "-": the phone does not tell), so that
        /// one match can be compared with the next.</summary>
        public static string Memory(string scene, SpeedPhone p) => TAG + " memory " + scene + ": app " + SpeedTestReport.Whole(p.AppMb)
            + ", engine " + SpeedTestReport.Whole(p.EngineMb) + ", driver " + SpeedTestReport.Whole(p.DriverMb)
            + ", free " + SpeedTestReport.Whole(p.FreeMb) + " of " + SpeedTestReport.Whole(p.MemoryMb) + " MB" + (p.MemoryLow ? " (SHORT)" : "");

        /// <summary>
        /// How many ms a thread has been ready to work so far while the phone had no core free for it, from the first `length`
        /// bytes of the kernel's line about the thread (App/SpeedTest/CoreWait): three whole numbers, its ns at work, these ns,
        /// its turns. Below 0: it is no such line.
        /// </summary>
        public static double NoCore(byte[] line, int length)
        {
            int at = 0;
            return Number(line, length, ref at) >= 0.0 && at < length && line[at++] == ' ' ? Number(line, length, ref at) / 1e6 : -1.0;
        }

        // The whole number that begins at `at`, which moves behind it; below 0: none does.
        static double Number(byte[] line, int length, ref int at)
        {
            int from = at;
            double n = 0.0;
            for (; at < length && line[at] >= '0' && line[at] <= '9'; at++)
                n = 10.0 * n + (line[at] - '0');
            return at > from ? n : -1.0;
        }

        /// <summary>Whether a picture of `ms` is told: longer than a hang is felt, not while something loads.</summary>
        public static bool Told(double ms, bool loading) => ms > SpeedTestRules.LONG_MS && !loading;

        /// <summary>
        /// A long picture (Told): `marks` what else happened in it (FrameMarks), `garbage` how many collections, `phase` and
        /// `at` the match's phase and the seconds since its fight began (below 0: not in a match), `scene` the scene, `noCore`
        /// the ms of it in which the game's thread was ready and the phone had no core free for it (NoCore; its line names them
        /// where there are any). Returns the line of one that had to make room for it, else null.
        /// </summary>
        public string Long(double ms, int marks, int garbage, string phase, double at, string scene, double noCore = 0.0)
        {
            string line = slow[next].On ? Tell(next) : null;
            slow[next] = new Slow
            {
                On = true, Ms = ms, Marks = marks, Garbage = garbage, Phase = phase ?? "", At = at, Scene = scene ?? "", NoCore = noCore,
                Main = double.NaN, Wait = double.NaN, Draw = double.NaN, Gpu = double.NaN, Off = double.PositiveInfinity,
            };
            next = (next + 1) % PENDING;
            return line;
        }

        /// <summary>
        /// The engine's answer about a picture that took `total` ms: its parts (the processor's main and drawing part, the
        /// graphics chip; 0 or NaN: not known) and how long the main part waited for the screen. It belongs to the waiting
        /// picture it is closest to: as long (within a twentieth, or 3 ms) it is that one's, whose line is returned; nearly as
        /// long (within a quarter, or 8 ms) it is kept, for when no closer one comes (the engine measures a picture from
        /// another point of it than the watch). Other pictures' answers are passed by: null.
        /// </summary>
        public string Parts(double total, double main, double draw, double gpu, double wait = 0.0)
        {
            if (!(total > 0.0))
                return null;
            int of = -1;
            double off = double.PositiveInfinity;
            for (int n = 0; n < PENDING; n++)
            {
                int i = (next + n) % PENDING;
                double far = Math.Abs(slow[i].Ms - total);
                if (!slow[i].On || far > Math.Max(8.0, 0.25 * slow[i].Ms) || far >= slow[i].Off || far >= off)
                    continue;
                of = i;
                off = far;
            }
            if (of < 0)
                return null;
            slow[of].Main = main;
            slow[of].Wait = wait;
            slow[of].Draw = draw;
            slow[of].Gpu = gpu;
            slow[of].Off = off;
            return off <= Math.Max(3.0, 0.05 * slow[of].Ms) ? Tell(of) : null;
        }

        /// <summary>One more picture went by: the line of one that has waited WAIT of them (with the closest answer, if any), else
        /// null.</summary>
        public string Step()
        {
            string line = null;
            for (int n = 0; n < PENDING; n++)
            {
                int i = (next + n) % PENDING;
                if (slow[i].On && ++slow[i].Waited >= WAIT && line == null)
                    line = Tell(i);
            }
            return line;
        }

        // The line of the i-th, which goes; null once the match has had its lines.
        string Tell(int i)
        {
            Slow s = slow[i];
            slow[i] = default;
            if (left <= 0)
                return null;
            left--;
            text.Clear();
            text.Append(TAG).Append(' ').Append(SpeedTestReport.Whole(s.Ms)).Append(" ms: cpu ").Append(Part(s.Main))
                .Append(" wait ").Append(SpeedTestReport.One(s.Wait)).Append(" draw ").Append(Part(s.Draw))
                .Append(" gpu ").Append(Part(s.Gpu));
            if (s.NoCore >= 1.0)
                text.Append(", no core ").Append(SpeedTestReport.Whole(s.NoCore));
            text.Append(", garbage ").Append(s.Garbage.ToString(CultureInfo.InvariantCulture)).Append(", ");
            if (s.At >= 0.0)
                text.Append(s.Phase).Append(' ').Append(SpeedTestReport.One(s.At)).Append(" s, ");
            text.Append(s.Scene).Append(", with ");
            FrameMarks.Write(s.Marks, text);
            if (left == 0)
                text.Append(" (the last line of this match)");
            return text.ToString();
        }

        static string Part(double ms) => ms > 0.0 ? SpeedTestReport.One(ms) : "-";
    }
}
