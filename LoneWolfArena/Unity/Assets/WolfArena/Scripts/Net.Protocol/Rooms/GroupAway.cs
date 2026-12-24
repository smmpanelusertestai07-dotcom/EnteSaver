// Assets/WolfArena/Scripts/Net.Protocol/Rooms/GroupAway.cs, assembly WolfArena.Net.Protocol (engine-free). The port's own, not in
// the Godot game: Tools/ported_from/gap_away.txt.
// THE HOST GOES TO ANOTHER APP. Whoever makes a room or a team taps SHARE, sends the code to friends in another app and stays
// there for a while. His phone runs no frame of the game meanwhile and answers nobody. So
// - he says so as he goes ("gaway", signed as his other words are), and the others keep his place for HOLD_MS; a member who
//   goes says it too (Cloud.Groups.cs: OnGroup, TickGroup; Cloud.Connection.cs: PauseChanged);
// - whoever comes back counts the others' silence from then on, not from before (Cloud.Groups.cs: CameBack);
// - whoever types the code meanwhile goes on asking for WAIT_MS (Cloud.Connection.cs: TickRoom; Cloud.GroupCode.cs: TickCode).
// Here stand the times and what a Cloud remembers of it. Every time is the tick clock's (IClock.TicksMs): the wall clock is the
// player's to set, and says nothing about who is there.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// What one Cloud knows of phones that are in another app: its group's members, itself, and how long its own joins ask.
    internal sealed class GroupAway
    {
        /// The word itself, in the group's room: {"k": "gaway"}. A phone that does not know it passes it over.
        internal const string KIND = "gaway";

        /// How long the place of one who said it is kept (3 minutes). A phone that says nothing has the group's own time
        /// (Cloud.GroupTimeoutMs).
        internal const long HOLD_MS = 180000;

        /// No frame with a relay for longer than this: this phone itself was away (its app, or its line).
        internal const long GAP_MS = 2000;

        // ---- a join that hears nothing

        /// It goes on asking for this long (3 minutes) ...
        internal const long WAIT_MS = 180000;
        /// ... every ASK_S, once LATE_MS are over every LATE_ASK_S.
        internal const double ASK_S = 2.0;
        internal const double LATE_ASK_S = 3.0;
        internal const long LATE_MS = 20000;
        /// After this long its page says why perhaps nobody answers.
        internal const long QUIET_MS = 10000;

        /// The pause to the next ask of a join that has heard nothing for `silent` ms.
        internal static double AskS(long silent) => silent > LATE_MS ? LATE_ASK_S : ASK_S;

        // ---------------------------------------------------------------- who is in another app

        struct Mark
        {
            internal long Ms;           // when the word came; -1: he has been heard since
            internal long Number;       // the number of the message that said it: the same one again says nothing new
        }

        readonly Dictionary<string, Mark> marks = new Dictionary<string, Mark>(StringComparer.Ordinal);

        /// Whether the player `id` of the group said that he goes, and has said nothing since.
        internal bool Is(string id) => marks.Count > 0 && marks.TryGetValue(id, out Mark m) && m.Ms >= 0;

        /// Whether his place is kept for him now.
        internal bool Holds(string id, long now) => marks.Count > 0 && marks.TryGetValue(id, out Mark m) && m.Ms >= 0 && now - m.Ms <= HOLD_MS;

        /// Whether the message `number` of `id` is not one that said it before.
        internal bool IsNews(string id, long number) => !marks.TryGetValue(id, out Mark m) || number > m.Number;

        /// `id` said it, in the message `number`.
        internal void Went(string id, long now, long number) => marks[id] = new Mark { Ms = now, Number = number };

        /// `id` is heard again (or gone from the group): true when he counted as away until now.
        internal bool Back(string id)
        {
            if (!Is(id))
                return false;
            marks[id] = new Mark { Ms = -1, Number = marks[id].Number };
            return true;
        }

        /// The group is over.
        internal void Clear() => marks.Clear();

        // ---------------------------------------------------------------- this phone itself

        long lastMs = -1;

        /// Every frame with a relay (now: the tick clock): how long there was none before it when that was longer than GAP_MS,
        /// else 0.
        internal long Gap(long now)
        {
            long gap = lastMs < 0 ? 0 : now - lastMs;
            lastMs = now;
            return gap > GAP_MS ? gap : 0;
        }
    }
}
