// A player's first evenings in the profile: this game's own keys, which the Godot game does not have. A profile holds each of them
// only once it says something; what other players see of a profile (a card, a look) is taken by name, so none of these goes there.
//   "lesson_done"   the led first round was won or left: PLAY goes straight to its match
//   "day"           TODAY's task and the week's days with a match (DayBoard.cs)
//   "first_win"     when the first match was won (unix seconds); a profile that had wins before it was kept has none
//   "clock_off"     how far this phone's date is from the server's, while it is wrong (DayBoard.cs)
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Save
{
    public sealed partial class GameState
    {
        internal const string LESSON_KEY = "lesson_done", FIRST_WIN_KEY = "first_win";

        static readonly string[] FIRSTS = { LESSON_KEY, DAY_KEY, FIRST_WIN_KEY, CLOCK_KEY };

        /// When the first match was won (unix seconds), 0 when nobody wrote it down.
        public long FirstWin() => Count(Profile.Get(FIRST_WIN_KEY), UNIX_MAX);

        /// The match that is being recorded is the first one won: its day, and a word for the results page. Like TODAY's counting it
        /// starts in this game's lobby (the block "day" is there), so a profile of the Godot game keeps the keys it has.
        void KeepFirstWin(GDict result)
        {
            if (FirstWin() > 0 || !(Profile.Get(DAY_KEY) is GDict))
                return;
            Profile[FIRST_WIN_KEY] = UnixNow();
            result["first_win"] = true;
        }

        /// PLAY's first match is the led one: nothing played yet, and the lesson neither won nor left.
        public bool LessonDue() => IntOr(Profile.Get("matches"), 0) == 0 && !Flag(Profile.Get(LESSON_KEY));

        /// The lesson was won, skipped or left: it never comes by itself again. Saved at once (nobody moves then).
        public void FinishLesson()
        {
            if (Flag(Profile.Get(LESSON_KEY)))
                return;
            Profile[LESSON_KEY] = true;
            SaveProfile();
        }

        // A saved profile's own keys go into Profile before the rest of it does (CleanFirsts looks at them last).
        void TakeFirsts(GDict data)
        {
            foreach (string key in FIRSTS)
            {
                if (!data.Has(key))
                    continue;
                Profile[key] = data[key];
                data.Erase(key);
            }
        }

        static void CleanFirsts(GDict p)
        {
            if (!Flag(p.Get(LESSON_KEY)))
                p.Erase(LESSON_KEY);
            long won = Count(p.Get(FIRST_WIN_KEY), UNIX_MAX);
            if (won > 0)
                p[FIRST_WIN_KEY] = won;
            else
                p.Erase(FIRST_WIN_KEY);
            CleanDay(p);
        }
    }
}
