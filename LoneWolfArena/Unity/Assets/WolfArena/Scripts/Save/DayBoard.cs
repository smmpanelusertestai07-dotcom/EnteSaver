// TODAY (this game's own; the Godot game has none): one thing to do while playing, the same for everybody on one day, and the days of
// the week on which a match was played to its end. What it gives are level points, by itself: there is nothing to claim. A day
// without a match takes nothing away. The board begins on the day the lobby first shows it.
//   the profile's block "day": {day, task, have, seen, week, mask, full}
//     day    the day it stands on (DayOf: days since 1970 in India's time), task its task's id, have how far it is
//     seen   the modes played on it (PLAY 2 MODES), joined with commas
//     week   the week of `mask` (WeekOf: Monday to Sunday), mask its days with a match (bit 0 Monday)
//     full   the last week that gave its points
// The day comes from the server's clock once it has answered, else from the phone's; a clock put back brings no new task.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Save
{
    /// One day's task: its id in the profile, what the lobby says, and how much of it is all of it.
    public readonly struct DayTask
    {
        public readonly string Id, Words;
        public readonly long Goal;

        public DayTask(string id, string words, long goal)
        {
            Id = id;
            Words = words;
            Goal = goal;
        }
    }

    /// The board as the lobby shows it.
    public readonly struct DayView
    {
        public readonly DayTask Task;
        public readonly long Have;
        /// The week's days with a match (bit 0 Monday), and today's place among them (0 Monday).
        public readonly int Mask, Today;

        public DayView(DayTask task, long have, int mask, int today)
        {
            Task = task;
            Have = have;
            Mask = mask;
            Today = today;
        }

        public bool Done => Have >= Task.Goal;
        public int Days => DayBoard.DaysIn(Mask);
        public bool Played(int day) => (Mask & (1 << day)) != 0;
    }

    public static class DayBoard
    {
        /// What a finished task gives, and what the week gives once, on its fourth day with a match.
        public const long TASK_XP = 150, WEEK_XP = 500;
        public const int WEEK_GOAL = 4, WEEK = 7;
        const long IST_S = 19800, DAY_S = 86400;

        /// The first day's task, for everybody who sees the board for the first time.
        public static readonly DayTask FIRST = new DayTask("round", "WIN 1 ROUND", 1);

        /// The other days', in their order (TaskOf).
        public static readonly IReadOnlyList<DayTask> TASKS = Array.AsReadOnly(new[]
        {
            new DayTask("matches", "FINISH 2 MATCHES", 2), new DayTask("kills", "GET 5 KILLS", 5), new DayTask("modes", "PLAY 2 MODES", 2),
            new DayTask("damage", "DEAL 600 DAMAGE", 600), new DayTask("rounds", "WIN 3 ROUNDS", 3), new DayTask("heads", "HIT 2 HEADSHOTS", 2),
            new DayTask("friend", "PLAY WITH A FRIEND", 1),
        });

        /// The day of `unix` (seconds) in India's time.
        public static long DayOf(long unix) => Floor(unix + IST_S, DAY_S);

        /// The week of a day, from Monday on, and the day's place in it (0 Monday). (1 January 1970 was a Thursday.)
        public static long WeekOf(long day) => Floor(day + 3, WEEK);
        public static int PlaceOf(long day) => (int)(day + 3 - WeekOf(day) * WEEK);

        /// The task of `day`: everybody's the same, on a week's day another one each week. PLAY WITH A FRIEND is the next one's turn for
        /// a player who has none.
        public static DayTask TaskOf(long day, bool friends)
        {
            long n = day + Floor(day, WEEK);
            DayTask t = TASKS[(int)(n - Floor(n, TASKS.Count) * TASKS.Count)];
            return t.Id == "friend" && !friends ? TASKS[0] : t;
        }

        /// The task named `id`, or null.
        public static DayTask? Named(string id)
        {
            if (id == FIRST.Id)
                return FIRST;
            for (int i = 0; i < TASKS.Count; i++)
                if (TASKS[i].Id == id)
                    return TASKS[i];
            return null;
        }

        public static int DaysIn(int mask)
        {
            int n = 0;
            for (int i = 0; i < WEEK; i++)
                n += (mask >> i) & 1;
            return n;
        }

        static long Floor(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    }

    public sealed partial class GameState
    {
        internal const string DAY_KEY = "day";
        /// The farthest day a profile may name (year 2200): a wrong clock's still, no broken file's.
        internal const long DAY_MAX = 84006;

        /// How far the server's clock was from this phone's when it last answered (seconds): a phone whose date is wrong starts on the right
        /// day also without a network. Not there while the two agree to CLOCK_OFF_MIN.
        internal const string CLOCK_KEY = "clock_off";
        const long CLOCK_OFF_MIN = 300, CLOCK_OFF_MAX = DAY_MAX * 86400;
        long? serverClock;

        /// The server's clock against this phone's (seconds), once it has answered in this run; null: it has not.
        public long? ServerClock
        {
            get => serverClock;
            set
            {
                serverClock = value;
                if (!(value is long off))
                    return;
                if (Math.Abs(off) < CLOCK_OFF_MIN)
                    Profile?.Erase(CLOCK_KEY);
                else if (Profile != null && Math.Abs(off) <= CLOCK_OFF_MAX)
                    Profile[CLOCK_KEY] = off;
            }
        }

        /// The board now. A new day's task is there at once (kept with the next save: it is worked out again otherwise).
        public DayView Today()
        {
            GDict b = DayNow();
            return new DayView(DayBoard.Named(AsText(b["task"])) ?? DayBoard.FIRST, IntOr(b["have"], 0), (int)IntOr(b["mask"], 0),
                DayBoard.PlaceOf(IntOr(b["day"], 0)));
        }

        // The clock's seconds as they are: the lobby asks twice a second, and UnixNow makes an object of them each time.
        long NowS() => clock != null ? (long)clock.UnixTime : DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // The profile's block, on today. A day that begins before the server has said what day it is, is a guess (GUESS) until a match
        // counts on it; the block it took the place of is kept in it (BEFORE), and comes back when the guess was a day too late.
        const string GUESS = "guess", BEFORE = "before";

        GDict DayNow()
        {
            GDict p = Profile;
            bool known = serverClock != null;
            long today = DayBoard.DayOf(NowS() + (serverClock ?? IntOr(p.Get(CLOCK_KEY), 0))), week = DayBoard.WeekOf(today);
            if (!(p.Get(DAY_KEY) is GDict b))
            {
                b = Dict("day", today, "task", DayBoard.FIRST.Id, "have", 0L, "seen", "", "week", week, "mask", 0L, "full", -1L);
                if (!known)
                    b[GUESS] = true;
                p[DAY_KEY] = b;
                return b;
            }
            long day = IntOr(b["day"], 0);
            if (today == day)
            {
                if (known)
                    Sure(b);
                return b;
            }
            if (today < day && !known)
                return b;                           // (a phone's clock put back: the later day stands)
            if (today < day && b.Has(GUESS))
            {
                if (b.Get(BEFORE) is GDict before)
                {
                    p[DAY_KEY] = before;
                    return DayNow();
                }
                b["day"] = today;                   // (his very first day: it begins on the true one)
                b["week"] = week;
                Sure(b);
                return b;
            }
            if (known)
                Sure(b);
            else if (!b.Has(GUESS))
            {
                GDict old = b;
                b = old.Duplicate(true);
                b[GUESS] = true;
                b[BEFORE] = old;
                p[DAY_KEY] = b;
            }
            if (week != IntOr(b["week"], 0))
            {
                b["week"] = week;
                b["mask"] = 0L;
            }
            if (today > day)
            {
                b["task"] = DayBoard.TaskOf(today, p.Get("friends") is GDict friends && friends.Count > 0).Id;
                b["have"] = 0L;
                b["seen"] = "";
            }
            else
            {
                // the server says that the phone's date had run ahead: back on the true day, which gives nothing a second time
                b["have"] = (DayBoard.Named(AsText(b["task"])) ?? DayBoard.FIRST).Goal;
                b["full"] = week;
            }
            b["day"] = today;
            return b;
        }

        static void Sure(GDict b)
        {
            b.Erase(GUESS);
            b.Erase(BEFORE);
        }

        // A match played to its end counts for today (RecordMatch, before it saves), once the player has seen the board:
        // result["day_xp"] and ["week_xp"] say what it gave, ["today"] how far the task came ("words", "before", "have", "goal")
        // and on how many days of this week there was a match ("days").
        void CountDay(GDict result)
        {
            GDict p = Profile;
            if (!(p.Get(DAY_KEY) is GDict))
                return;
            GDict b = DayNow();
            Sure(b);
            DayTask task = DayBoard.Named(AsText(b["task"])) ?? DayBoard.FIRST;
            long before = IntOr(b["have"], 0), have = before;
            if (have < task.Goal)
            {
                have = Math.Min(have + DayGain(task.Id, result, b), task.Goal);
                b["have"] = have;
                if (have >= task.Goal)
                    DayGives(p, result, "day_xp", DayBoard.TASK_XP);
            }
            int mask = (int)IntOr(b["mask"], 0), bit = 1 << DayBoard.PlaceOf(IntOr(b["day"], 0));
            int days = DayBoard.DaysIn(mask | bit);
            result["today"] = Dict("words", task.Words, "before", before, "have", have, "goal", task.Goal, "days", (long)days);
            if ((mask & bit) != 0)
                return;
            b["mask"] = (long)(mask | bit);
            long week = IntOr(b["week"], 0);
            if (days < DayBoard.WEEK_GOAL || IntOr(b["full"], -1) == week)
                return;
            b["full"] = week;
            DayGives(p, result, "week_xp", DayBoard.WEEK_XP);
        }

        static void DayGives(GDict p, GDict result, string key, long xp)
        {
            p["xp"] = IntOr(p.Get("xp"), 0) + xp;
            result[key] = xp;
        }

        // How far this match brings the task `id`.
        long DayGain(string id, GDict result, GDict b)
        {
            switch (id)
            {
                case "matches":
                    return 1;
                case "kills":
                    return Count(result.Get("kills"));
                case "damage":
                    return Count(result.Get("damage"));
                case "heads":
                    return Count(result.Get("headshots"));
                case "round":
                case "rounds":
                    return Count(result.Get("score_player")) + (AsText(result.Get("mode_id")) == BAY_MODE && GV.Truthy(result.Get("won", false)) ? 1 : 0);
                case "friend":
                    return PlayedWithAFriend(result) ? 1 : 0;
                case "modes":
                    string mode = AsText(result.Get("mode_id", DEFAULT_MODE)), seen = AsText(b["seen"]);
                    if (!IsRecordMode(mode) || Array.IndexOf(seen.Split(','), mode) >= 0)
                        return 0;
                    b["seen"] = seen.Length == 0 ? mode : seen + "," + mode;
                    return 1;
            }
            return 0;
        }

        // Against him or beside him: the opponent, or a row of the team match's table.
        bool PlayedWithAFriend(GDict result)
        {
            if (IsFriend(result.Get("enemy_id") as string))
                return true;
            if (ArrayOf(result.Get("rows")) is System.Collections.IList rows)
                foreach (object o in rows)
                    if (o is GDict row && IsFriend(row.Get("id") as string))
                        return true;
            return false;
        }

        // The block of a saved profile: as it was, or none (a new one then begins).
        static void CleanDay(GDict p)
        {
            object off = p.Get(CLOCK_KEY);
            if (off == null || !GV.IsNum(off) || Math.Abs(GV.Int(off)) < CLOCK_OFF_MIN || Math.Abs(GV.Int(off)) > CLOCK_OFF_MAX)
                p.Erase(CLOCK_KEY);
            else
                p[CLOCK_KEY] = GV.Int(off);
            if (!p.Has(DAY_KEY))
                return;
            if (!(CleanBlock(p.Get(DAY_KEY) as GDict) is GDict b))
            {
                p.Erase(DAY_KEY);
                return;
            }
            if (((GDict)p[DAY_KEY]).Get(GUESS) is bool guess && guess)
            {
                b[GUESS] = true;
                if (CleanBlock(((GDict)p[DAY_KEY]).Get(BEFORE) as GDict) is GDict before)
                    b[BEFORE] = before;
            }
            p[DAY_KEY] = b;
        }

        static GDict CleanBlock(GDict b)
        {
            if (b == null || !GV.IsNum(b.Get("day")) || !(b.Get("task") is string id) || !(DayBoard.Named(id) is DayTask task))
                return null;
            long day = Count(b.Get("day"), DAY_MAX), week = DayBoard.WeekOf(day);
            var seen = new List<string>();
            foreach (string mode in AsText(b.Get("seen")).Split(','))
                if (IsRecordMode(mode) && !seen.Contains(mode))
                    seen.Add(mode);
            return Dict("day", day, "task", id, "have", Count(b.Get("have"), task.Goal), "seen", string.Join(",", seen), "week", week,
                "mask", GV.IsNum(b.Get("week")) && GV.Int(b.Get("week")) == week ? Count(b.Get("mask"), (1 << DayBoard.WEEK) - 1) : 0L,
                "full", GV.IsNum(b.Get("full")) ? GMath.Clampi(GV.Int(b.Get("full")), -1, week) : -1L);
        }
    }
}
