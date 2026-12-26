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

        /// .. in a room with an entry fee that its player paid or takes (a minute and a half): the friend who waits there has coins in it.
        /// The room's own 20 minutes on the game's server go on meanwhile, and out of the room every fee comes back once, as ever.
        internal const long FEE_HOLD_MS = 90000;

        /// No frame with a relay for longer than this: this phone itself was away (its app, or its line).
        internal const long GAP_MS = 2000;

        /// Who is not heard for this long after this phone had no line itself (one slow beat and a little) is shown as away.
        internal const long SILENT_MS = 13000;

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

        const int SHUT_MAX = 16;
        readonly List<string> shut = new List<string>();

        /// The room or team of the code `code` does not let this phone in again: the room is closed, or its host put this player out.
        /// A join there is answered by nobody, and not because somebody is in another app: it has the short wait it always had.
        internal void Shut(string code)
        {
            if (string.IsNullOrEmpty(code) || shut.Contains(code))
                return;
            if (shut.Count >= SHUT_MAX)
                shut.RemoveAt(0);
            shut.Add(code);
        }

        internal bool IsShut(string code) => shut.Contains(code);

        /// It let this phone in after all (an invite, the room open again after its match).
        internal void LetIn(string code) => shut.Remove(code);

        /// Whether this phone's player paid an entry fee for the room of this ID (null: nobody says it). Such a room keeps a place for
        /// FEE_HOLD_MS, and its join the wait it had: what becomes of the fee is the server's word.
        internal Func<string, bool> FeePaid;

        /// The room kept for after its match (Cloud.RoomKeep) had an entry fee; and the room this phone came back to had one (RoomResume),
        /// which its page says once (Cloud.RoomWasPaid).
        internal bool KeptPaid, WasPaid;

        // ---------------------------------------------------------------- who is in another app

        struct Mark
        {
            internal long Ms;           // when the word came; -1: he has been heard since
            internal long Number;       // the number of the message that said it: the same one again says nothing new
            internal long LobbyMs;      // since when he is in the lobby again without a word here (0: he is not)
        }

        readonly Dictionary<string, Mark> marks = new Dictionary<string, Mark>(StringComparer.Ordinal);

        /// Whether the player `id` of the group said that he goes, and has said nothing since.
        internal bool Is(string id) => marks.Count > 0 && marks.TryGetValue(id, out Mark m) && m.Ms >= 0;

        /// Whether his place is kept for him now. `lobby`: when he was heard in the lobby last (-1: he is not there). Who is heard there
        /// after his word plays again, and had he still had this group, he would have spoken here first: Android ended his game while he
        /// was away, and the group with it. He has the group's own time (`own`) from there. `hold`: HOLD_MS or FEE_HOLD_MS.
        internal bool Holds(string id, long now, long lobby, long own, long hold)
        {
            if (marks.Count == 0 || !marks.TryGetValue(id, out Mark m) || m.Ms < 0 || now - m.Ms > hold)
                return false;
            long since = lobby <= m.Ms ? 0 : m.LobbyMs != 0 ? m.LobbyMs : now;
            if (since != m.LobbyMs)
            {
                m.LobbyMs = since;
                marks[id] = m;
            }
            return since == 0 || now - since <= own;
        }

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

        /// The group's list is another one now: who is not in it any more is not away either.
        internal void KeepOnly(Func<string, bool> there)
        {
            if (marks.Count == 0)
                return;
            foreach (string id in new List<string>(marks.Keys))
            {
                if (!there(id))
                    Back(id);
            }
        }

        /// The group is over.
        internal void Clear()
        {
            marks.Clear();
            missedMs = -1;
            guesses = 0;
        }

        // ---------------------------------------------------------------- this phone itself

        long lastMs = -1;
        object lastLine;
        long missedMs = -1;

        /// Every frame with a relay (now: the tick clock, line: the link to it): whether this phone was away before it, that is
        /// without a frame for longer than GAP_MS or with another line than now; `gap`: for how long, `missed`: what was said in
        /// that time never reaches it (the line it was said on is gone).
        internal bool WasAway(long now, object line, out long gap, out bool missed)
        {
            gap = lastMs < 0 ? 0 : now - lastMs;
            missed = lastLine != null && !ReferenceEquals(line, lastLine);
            lastMs = now;
            lastLine = line;
            return gap > GAP_MS || missed;
        }

        /// This phone has a line again since `now`: what was said since its last one never reached it.
        internal void Missed(long now) => missedMs = now;

        /// Whether `id`, heard last at `heard`, may have said that he goes while this phone had no line: nobody says it again, so his
        /// silence since then is taken for that word, for as long as if it had come with the new line.
        internal bool MayBe(string id, long heard, long now, long hold) =>
            missedMs >= 0 && heard <= missedMs && now - missedMs <= hold && !Is(id);

        /// .. and he is silent for longer by now than one who is there.
        internal bool Shown(long now) => now - missedMs > SILENT_MS;

        const long LOOK_MS = 500;
        long lookMs;
        int guesses;

        /// Whether it is time to look who may be away: twice a second, as long as somebody can be.
        internal bool LookDue(long now)
        {
            if (missedMs < 0 || now < lookMs || (now - missedMs > HOLD_MS && guesses == 0))
                return false;
            lookMs = now + LOOK_MS;
            return true;
        }

        /// Who may be now (a bit for each place of the group's list): whether they are others than at the last look.
        internal bool Guess(int who)
        {
            bool changed = who != guesses;
            guesses = who;
            return changed;
        }
    }
}
