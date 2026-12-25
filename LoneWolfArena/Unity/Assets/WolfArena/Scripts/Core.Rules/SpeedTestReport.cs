// The speed test's texts (App/SpeedTest; SpeedTestRules has the steps and the rules): the result page's table, the phone's
// facts, the words of the verdict, and the same as lines for the log, each with SPEEDTEST in front so that one search
// finds them all. Numbers are written alike in every language of the phone.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WolfArena.Core.Rules
{
    /// <summary>What the page says of the phone. Numbers: -1 (or NaN) for what it does not tell; texts: "".</summary>
    public sealed class SpeedPhone
    {
        public string Model = "", Android = "", Chip = "", GraphicsChip = "", Interface = "", Build = "";
        public int Cores = -1;
        /// <summary>MB: the phone's memory and what of it is free, the app's as Android counts it (PSS), what the engine has
        /// allocated and what the graphics driver holds for it.</summary>
        public double MemoryMb = -1.0, FreeMb = -1.0, AppMb = -1.0, EngineMb = -1.0, DriverMb = -1.0;
        public bool MemoryLow;
        public int Width, Height;
        public double Hz = -1.0;
        /// <summary>The pictures a second the test let the game draw at most.</summary>
        public double LimitFps = -1.0;
        /// <summary>Android's word for the phone's heat (0 none .. 6 shutting down) when the test began and when it ended.</summary>
        public int HeatBefore = -1, HeatAfter = -1;

        public SpeedMemory Memory => new SpeedMemory { TotalMb = MemoryMb, FreeMb = FreeMb, AppMb = AppMb, Low = MemoryLow };
    }

    /// <summary>The speed test's texts (see the file's head).</summary>
    public static class SpeedTestReport
    {
        /// <summary>The word in front of every line of the log.</summary>
        public const string TAG = "SPEEDTEST";

        /// <summary>The table's columns: the step, pictures a second, a picture's mean ms, the slowest one's, how many took
        /// longer than 50 ms, how many a second are missing, the processor's main and drawing part, the graphics chip, collections of
        /// garbage.</summary>
        public static readonly IReadOnlyList<string> COLUMNS = Array.AsReadOnly(new[]
        {
            "STEP", "FPS", "MS", "SLOWEST", "OVER 50", "MISSED", "CPU", "DRAW", "GPU", "GARBAGE",
        });

        /// <summary>A step's cells, in COLUMNS' order; "-" for what the phone does not tell.</summary>
        public static string[] Cells(in SpeedRow r) => new[]
        {
            r.Name, One(r.Fps), One(r.Ms), Whole(r.WorstMs), Count(r.Long), One(r.Missed), One(r.Main), One(r.Draw), One(r.Gpu), Count(r.Garbage),
        };

        /// <summary>A step's line for the log: "SPEEDTEST 3/11 HIGH: fps 31.2 ms 32.1 slowest 88 over50 2 cpu 14.1 wait 16.0 draw
        /// 9.2 gpu 28.4 garbage 1 missed 0.5" (wait: the game's thread waited so long for the screen or the chip; missed: a second).</summary>
        public static string Line(in SpeedRow r, int number, int of) => TAG + " " + Count(number) + "/" + Count(of) + " " + r.Name
            + ": fps " + One(r.Fps) + " ms " + One(r.Ms) + " slowest " + Whole(r.WorstMs) + " over50 " + Count(r.Long)
            + " cpu " + One(r.Main) + " wait " + One(r.Wait) + " draw " + One(r.Draw) + " gpu " + One(r.Gpu) + " garbage " + Count(r.Garbage)
            + " missed " + One(r.Missed);

        public static string Word(SlowPart part)
        {
            switch (part)
            {
                case SlowPart.GraphicsChip: return "GRAPHICS CHIP";
                case SlowPart.Processor: return "PROCESSOR";
                case SlowPart.Hud: return "HUD";
                case SlowPart.Memory: return "MEMORY";
                default: return "NOTHING";
            }
        }

        public static string SlowLine(SlowPart part) => "SLOW PART: " + Word(part);

        public static string BestLine(int level) => "BEST LEVEL FOR THIS PHONE: " + SpeedTestRules.STEPS[level].Name;

        /// <summary>How running and firing went: "RUN AND FIRE: GOOD", or what was too much of it.</summary>
        public static string RunLine(in SpeedRow r) => "RUN AND FIRE: " + (SpeedTestRules.RunsWell(r) ? "GOOD"
            : One(r.Missed) + " PICTURES MISSING A SECOND, THE SLOWEST " + Whole(r.WorstMs) + " MS");

        /// <summary>What saves the most, the first three of it: "HELPS MOST: SUN SHADOW OFF -6.1 ms, HUD OFF -3.0 ms"; things that
        /// save less than half a ms are not named; "" when nothing is.</summary>
        public static string HelpsLine(IReadOnlyList<SpeedRow> rows, double limit)
        {
            var text = new StringBuilder();
            var told = new bool[rows.Count];
            for (int n = 0; n < 3; n++)
            {
                int most = -1;
                for (int i = SpeedTestRules.NO_HUD; i < SpeedTestRules.Standing(rows); i++)
                {
                    if (!told[i] && (most < 0 || SpeedTestRules.Saved(rows, i, limit) > SpeedTestRules.Saved(rows, most, limit)))
                        most = i;
                }
                if (most < 0 || SpeedTestRules.Saved(rows, most, limit) < 0.5)
                    break;
                told[most] = true;
                text.Append(n == 0 ? "HELPS MOST: " : ", ").Append(rows[most].Name).Append(" -")
                    .Append(One(SpeedTestRules.Saved(rows, most, limit))).Append(" ms");
            }
            return text.ToString();
        }

        /// <summary>The phone's facts, each a name and what it is.</summary>
        public static List<(string name, string value)> Facts(SpeedPhone p) => new List<(string, string)>
        {
            ("PHONE", Text(p.Model)),
            ("ANDROID", Text(p.Android)),
            ("CHIP", Text(p.Chip) + (p.Cores > 0 ? ", " + Count(p.Cores) + " cores" : "")),
            ("GRAPHICS", Text(p.GraphicsChip) + (string.IsNullOrEmpty(p.Interface) ? "" : ", " + p.Interface)),
            ("MEMORY", Mb(p.MemoryMb) + ", free " + Mb(p.FreeMb) + (p.MemoryLow ? " (SHORT)" : "")),
            ("THIS APP", Mb(p.AppMb) + ", engine " + Mb(p.EngineMb) + ", driver " + Mb(p.DriverMb)),
            ("SCREEN", Count(p.Width) + " x " + Count(p.Height) + ", " + (p.Hz > 0.0 ? Whole(p.Hz) + " Hz" : "-")
                + (p.LimitFps > 0.0 ? ", limit " + Whole(p.LimitFps) + " FPS" : "")),
            ("HEAT", Heat(p.HeatBefore) + (p.HeatAfter != p.HeatBefore ? ", after the test " + Heat(p.HeatAfter) : "")),
            ("BUILD", Text(p.Build)),
        };

        /// <summary>The big map on one level, and whether it runs as it should.</summary>
        public static string BayLine(in SpeedRow r) => TAG + " " + r.Name + ": " + (SpeedTestRules.BayWell(r) ? "GOOD" : "TOO SLOW") + ", main " + One(r.Main)
            + " ms, graphics chip " + One(r.Gpu) + " ms, slowest picture " + Whole(r.WorstMs) + " ms, " + One(r.Fps) + " a second, garbage " + Count(r.Garbage);

        /// <summary>Everything as the log gets it, a line a fact and a step, the words at the end.</summary>
        public static List<string> Lines(SpeedPhone phone, IReadOnlyList<SpeedRow> rows, IReadOnlyList<SpeedRow> bay = null)
        {
            var lines = new List<string>();
            foreach ((string name, string value) in Facts(phone))
                lines.Add(TAG + " " + name + ": " + value);
            for (int i = 0; i < rows.Count; i++)
                lines.Add(Line(rows[i], i + 1, rows.Count));
            lines.Add(TAG + " " + SlowLine(SpeedTestRules.Slow(rows, phone.LimitFps, phone.Memory)));
            lines.Add(TAG + " " + BestLine(SpeedTestRules.BestLevel(rows, phone.LimitFps)));
            string helps = HelpsLine(rows, phone.LimitFps);
            if (helps.Length > 0)
                lines.Add(TAG + " " + helps);
            if (rows.Count > SpeedTestRules.RUN)
                lines.Add(TAG + " " + RunLine(rows[SpeedTestRules.RUN]));
            for (int i = 0; bay != null && i < bay.Count; i++)
                lines.Add(BayLine(bay[i]));
            return lines;
        }

        /// <summary>PowerManager.getCurrentThermalStatus() in words (THERMAL_STATUS_NONE 0 .. _SHUTDOWN 6).</summary>
        public static string Heat(int status)
        {
            switch (status)
            {
                case 0: return "cool";
                case 1: return "warm";
                case 2: return "hot";
                case 3: return "very hot";
                case 4: return "critical";
                case 5: return "emergency";
                case 6: return "shutting down";
                default: return "-";
            }
        }

        static bool Known(double x) => !double.IsNaN(x) && !double.IsInfinity(x) && x >= 0.0;
        static string Text(string s) => string.IsNullOrEmpty(s) ? "-" : s;
        static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>"31.2", "88": a number with one digit after the point and one without; "-" for an unknown one.</summary>
        public static string One(double x) => Known(x) ? x.ToString("0.0", CultureInfo.InvariantCulture) : "-";
        public static string Whole(double x) => Known(x) ? x.ToString("0", CultureInfo.InvariantCulture) : "-";
        static string Mb(double x) => Known(x) ? Whole(x) + " MB" : "-";
    }
}
