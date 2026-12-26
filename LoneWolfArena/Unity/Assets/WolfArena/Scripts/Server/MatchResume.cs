// sp-net lane: Assets/WolfArena/Scripts/Server/MatchResume.cs, assembly WolfArena.Server (engine-free).
// The seat of an online match kept on disk, so that an app the phone's system closed (a call, low memory) or that
// crashed comes back to its match when it opens again (design/MATCH_SERVER.txt RECONNECT: "The phone keeps the room's
// url, its ticket and its q on disk until RESULT ... within those 30 s: with the same ticket, or with a fresh one wa-api
// gives for the same q (a seat is kept 45 min)"), as scripts/cloud.gd kept the relay's session in its resume file
// (_save_resume, note_match, resume_left_ms, try_resume, _record_resume_left, clear_resume, match_recorded).
// The ticket itself is never written (MatchSearch's rule: a secret for its 120 s, only in the seat): the way back asks
// wa-api again with the saved q and the search's own fields (MatchSearch.Resume), which gives the same seat with a fresh
// ticket while it keeps it.
//
// HOW IT IS USED (OnlineMatch, OnlineArenaView's note; the lobby's way back: MatchRejoin below):
//   Save(files, seat, q, fields, nowMs, numbers, note)  a seat came: the file written (atomically: a .tmp, then
//                                         renamed), with this build's gun numbers (cloud.gd's "wv") and the match's note
//                                         (a seat played again keeps the note it had)
//   Note(files, note)                     cloud.gd note_match: the arena's note on the match, kept with the seat: counted
//                                         (its first fight began on this phone), the score (mine, theirs), the mode's name
//                                         and id, the round, the opponent's name and id (a LEFT recorded without the
//                                         arena needs them)
//   Touch(files, nowMs)                   the phone is in the match now (while it plays, and as the app goes to the
//                                         background): the file's t, written beside the picture (FileJobs). Every other
//                                         call here waits for a time still on its way first, so the file it reads, writes
//                                         or deletes is the one the last call left
//   Offer(files, nowMs, numbers, game)    cloud.gd try_resume's check at start: the seat to go back to, while the room
//                                         still holds the slot (WINDOW_MS since t: RECONNECT's 30 s; LeftMs above 0) and
//                                         it was played with this build's numbers; else the file goes, and a counted
//                                         match that came back too late counts as LEFT (RecordLeft); a file of another
//                                         version or unreadable goes too
//   RecordLeft(game, seat)                cloud.gd _record_resume_left: a counted match that was not rejoined goes into
//                                         the profile as LEFT (a defeat) with the note's score; once
//   Clear(files)                          the match is over for good (its RESULT, the player left, the way back given
//                                         up): the file goes
// The file: user://match_seat.json, {v, room, slot, team, mode, url, q, ask, t, wv, note}. Nothing here logs.
//
// MatchRejoin (below): the lobby's REJOINING MATCH... on the match server (cloud.gd try_resume, end_session's
// rejoin_notice for a session entered from the file whose arena was not up yet; lobby_friends.gd _show_rejoin,
// _on_net_ended): the search with the saved q and fields at once, the seat handed on when it is the same room's, else
// the match lost (CONNECTION LOST, the rejoin's words, a counted match LEFT), LEAVE MATCH.
using System;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server
{
    /// A seat read from the file (MatchResume.Load).
    public sealed class MatchResumeSeat
    {
        public string Room = "", Url = "", Q = "";
        public int Slot, Team, Mode;
        /// The search's fields besides q (a quick match's mode, proto, numbers ...): the way back asks with them.
        public GDict Ask = new GDict();
        /// The last time (unix ms) the phone was in the match.
        public long T;
        /// The gun numbers the match was played with (cloud.gd's "wv": Weapons.NUMBERS_V).
        public int Numbers;
        /// The match's note (cloud.gd note_match; MatchResume.Note's keys): {} until the match's view wrote one.
        public GDict Note = new GDict();

        /// The match was counted (its first fight began on this phone): a LEFT if it is not rejoined.
        public bool Counted => GV.Truthy(Note.Get(MatchResume.NOTE_COUNTED, false));

        /// The opponent's name in the note (the 1 vs 1's; "PLAYER" when the note has none, as cloud.gd's opponent).
        public string Enemy
        {
            get
            {
                string e = GV.Str(Note.Get(MatchResume.NOTE_ENEMY, ""));
                return e.Length > 0 ? e : "PLAYER";
            }
        }
    }

    /// The online match's seat on disk (see the file's head).
    public static class MatchResume
    {
        public const string PATH = "user://match_seat.json";
        public const int V = 2;
        /// The room holds a dropped slot this long (RECONNECT: 30 s; MatchProtocol.ReconnectMs, which Server cannot see).
        public const long WINDOW_MS = 30000;
        /// The note's keys (cloud.gd note_match's: counted, mine, theirs, mode, round, mode_id; the opponent besides, as
        /// cloud.gd's file kept it in "opp").
        public const string NOTE_COUNTED = "counted", NOTE_MINE = "mine", NOTE_THEIRS = "theirs", NOTE_MODE = "mode",
            NOTE_MODE_ID = "mode_id", NOTE_ROUND = "round", NOTE_ENEMY = "enemy", NOTE_ENEMY_ID = "enemy_id";

        /// cloud.gd note_match's note: whether the match was counted, the score (this phone's side's rounds, the best
        /// other side's), the mode's name and id, the round to play on, the opponent's name and account id ("" none).
        public static GDict NoteOf(bool counted, int mine, int theirs, string mode, string modeId, int round, string enemy, string enemyId)
        {
            var n = new GDict();
            n[NOTE_COUNTED] = counted;
            n[NOTE_MINE] = (long)mine;
            n[NOTE_THEIRS] = (long)theirs;
            n[NOTE_MODE] = mode ?? "";
            n[NOTE_MODE_ID] = modeId ?? "";
            n[NOTE_ROUND] = (long)round;
            n[NOTE_ENEMY] = enemy ?? "";
            n[NOTE_ENEMY_ID] = enemyId ?? "";
            return n;
        }

        /// A seat came (`q` the search's, `fields` its other fields; `numbers` this build's gun numbers, `note` the match's
        /// note so far: null none): the file, true when written.
        public static bool Save(IFileStore files, MatchSeat seat, string q, GDict fields, long nowMs, int numbers, GDict note = null)
        {
            if (files == null || seat == null || !MatchSearch.IsRoomId(seat.Room) || !MatchSearch.IsQ(q))
                return false;
            FileJobs.Wait();
            var d = new GDict();
            d["v"] = (long)V;
            d["room"] = seat.Room;
            d["slot"] = (long)seat.Slot;
            d["team"] = (long)seat.Team;
            d["mode"] = (long)seat.Mode;
            d["url"] = seat.Url ?? "";
            d["q"] = q;
            GDict ask = fields != null ? fields.Duplicate(true) : new GDict();
            ask.Erase("q");
            d["ask"] = ask;
            d["t"] = nowMs;
            d["wv"] = (long)numbers;
            d["note"] = note != null ? note.Duplicate(true) : new GDict();
            return Write(files, d);
        }

        /// cloud.gd note_match: the match's note in the file (false without a file).
        public static bool Note(IFileStore files, GDict note)
        {
            FileJobs.Wait();
            GDict d = Read(files);
            if (d == null || note == null)
                return false;
            d["note"] = note.Duplicate(true);
            return Write(files, d);
        }

        /// The phone is in the match now: the file's t, read, changed and written by the worker of FileJobs, since the match
        /// calls this again and again while it plays. True: given to it (false without a store; FileJobs.AtOnce: written, false
        /// without a file).
        public static bool Touch(IFileStore files, long nowMs) => files != null && FileJobs.Add(() => WriteTime(files, nowMs));

        static bool WriteTime(IFileStore files, long nowMs)
        {
            GDict d = Read(files);
            if (d == null)
                return false;
            d["t"] = nowMs;
            return Write(files, d);
        }

        /// The seat in the file (null: none, unreadable, another version, or not a seat).
        public static MatchResumeSeat Load(IFileStore files)
        {
            FileJobs.Wait();
            GDict d = Read(files);
            if (d == null || GV.Int(d.Get("v", 0L)) != V)
                return null;
            var s = new MatchResumeSeat
            {
                Room = GV.Str(d.Get("room", "")),
                Url = GV.Str(d.Get("url", "")),
                Q = GV.Str(d.Get("q", "")),
                Slot = (int)GV.Int(d.Get("slot", -1L)),
                Team = (int)GV.Int(d.Get("team", -1L)),
                Mode = (int)GV.Int(d.Get("mode", 0L)),
                T = GV.Int(d.Get("t", 0L)),
                Numbers = (int)GV.Int(d.Get("wv", 0L)),
            };
            if (d.Get("ask") is GDict ask)
                s.Ask = ask;
            if (d.Get("note") is GDict note)
                s.Note = note;
            if (!MatchSearch.IsRoomId(s.Room) || !MatchSearch.IsQ(s.Q) || s.Slot < 0 || s.Mode <= 0 || s.T <= 0)
                return null;
            return s;
        }

        /// cloud.gd resume_left_ms: how long the phone may still take to come back (ms; <= 0: too late).
        public static long LeftMs(MatchResumeSeat seat, long nowMs) => seat == null ? 0 : WINDOW_MS - (nowMs - seat.T);

        /// At start (cloud.gd try_resume): the seat to go back to, or null. A seat too late (LeftMs 0 or less, or a time
        /// ahead of the clock by more than the window: a clock that went back), or played with other gun numbers (cloud.gd
        /// same_numbers: an update installed during the match) goes, a counted one into `game`'s profile as LEFT
        /// (RecordLeft); a file that cannot be one goes too.
        public static MatchResumeSeat Offer(IFileStore files, long nowMs, int numbers, GameState game)
        {
            FileJobs.Wait();
            if (files == null || !files.Exists(PATH))
                return null;
            MatchResumeSeat s = Load(files);
            if (s == null)
            {
                Clear(files);               // (unreadable, another version: never a rejoin)
                return null;
            }
            if (LeftMs(s, nowMs) <= 0 || s.T > nowMs + WINDOW_MS || s.Numbers != numbers)
            {
                RecordLeft(game, s);
                Clear(files);
                return null;
            }
            return s;
        }

        /// cloud.gd _record_resume_left: a counted match that was not rejoined (too late, LEAVE MATCH, lost again before
        /// the match's scene was up) goes into `game`'s profile as LEFT, a defeat, with the note's score, mode and
        /// opponent (no kills, no XP); once (the seat's note is no longer counted after). True when recorded.
        public static bool RecordLeft(GameState game, MatchResumeSeat seat)
        {
            GDict r = LeftResult(seat);
            if (r == null)
                return false;
            seat.Note[NOTE_COUNTED] = false;
            if (game == null)
                return false;
            game.RecordMatch(r);
            return true;
        }

        /// _record_resume_left's record of a counted seat (null: not counted): LEFT, the note's score, mode and opponent.
        public static GDict LeftResult(MatchResumeSeat seat)
        {
            if (seat == null || !seat.Counted)
                return null;
            GDict n = seat.Note;
            string modeId = GV.Str(n.Get(NOTE_MODE_ID, ""));
            return new GDict
            {
                { "won", false }, { "draw", false }, { "left", true }, { "ended", false }, { "invalid", false },
                { "kills", 0L }, { "damage", 0L }, { "headshots", 0L }, { "accuracy", 0.0 }, { "time", 0.0 }, { "xp", 0L },
                { "enemy", seat.Enemy }, { "mode", GV.Str(n.Get(NOTE_MODE, "")) },
                { "mode_id", modeId.Length > 0 ? modeId : "lonewolf" }, { "map", "" }, { "weapon", "" },
                { "score_player", Math.Max(GV.Int(n.Get(NOTE_MINE, 0L)), 0L) },
                { "score_bot", Math.Max(GV.Int(n.Get(NOTE_THEIRS, 0L)), 0L) }, { "hp_left", 0L }, { "difficulty", "ONLINE" },
                { "taken", 0L }, { "shots", 0L }, { "hits", 0L }, { "deaths", 0L },
                { "enemy_id", GV.Str(n.Get(NOTE_ENEMY_ID, "")) }, { "local", false }, { "opponent_left", false },
            };
        }

        /// The match is over for good: the file goes, after a time still on its way (it would bring the file back).
        public static void Clear(IFileStore files)
        {
            FileJobs.Wait();
            if (files != null && files.Exists(PATH))
                files.Remove(PATH);
        }

        static GDict Read(IFileStore files)
        {
            if (files == null)
                return null;
            string text = files.ReadText(PATH);
            if (string.IsNullOrEmpty(text))
                return null;
            try
            {
                return GodotJson.ParseString(text) as GDict;
            }
            catch (Exception)
            {
                return null;                // (a broken file is no seat)
            }
        }

        static bool Write(IFileStore files, GDict d)
        {
            string tmp = PATH + ".tmp";
            if (!files.WriteText(tmp, GodotJson.Stringify(d)))
                return false;
            return files.Rename(tmp, PATH);
        }
    }

    /// Where the lobby's way back into a match is (MatchRejoin.State).
    public enum MatchRejoinState : byte
    {
        Asking = 1,             // REJOINING MATCH...: the saved q asked again
        Seated = 2,             // the same room's seat with a fresh ticket: the match's scene plays it
        Lost = 3,               // the old seat is gone (another room, a new search, the search failed, too late)
        Left = 4,               // LEAVE MATCH
    }

    /// The lobby's way back into the online match a closed app was in (see the file's head): Begin at the lobby's start
    /// (try_resume), then each frame Step; Seated hands the seat to the match's scene, Lost says why (Notice), Leave is
    /// LEAVE MATCH. Engine-free: the lobby's popup and the hand-off are the app's (NetarenaRejoin).
    public sealed class MatchRejoin
    {
        /// lobby_friends.gd _show_rejoin's title and its button.
        public const string TITLE = "REJOINING MATCH...";
        public const string LEAVE = "LEAVE MATCH";
        /// _show_rejoin's lines: a team match, the 1 vs 1 (the opponent's name).
        public const string TEAM_LINE = "Your team match is still on. Taking you back to it.";
        public const string SOLO_LINE = "Your match against %s is still on. Taking you back to it.";
        /// cloud.gd end_session's rejoin_notice for a rejoin lost before its arena was up.
        public const string LOST_TITLE = "CONNECTION LOST";
        public const string LOST_COUNTED = "The match could not be rejoined in time: it counts as LEFT (a defeat).";
        public const string LOST_NOT_COUNTED = "The match could not be rejoined in time. Nothing was counted.";

        readonly IFileStore files;
        readonly GameState game;

        MatchRejoin(IFileStore files, GameState game, MatchSearch search, MatchResumeSeat seat)
        {
            this.files = files;
            this.game = game;
            Search = search;
            Seat = seat;
        }

        /// The saved seat (its note: counted, the score, the opponent).
        public MatchResumeSeat Seat { get; }
        /// The search with the saved q and fields (Seated: its fresh seat).
        public MatchSearch Search { get; }
        public MatchRejoinState State { get; private set; } = MatchRejoinState.Asking;
        /// Why the way back was lost (Lost): "rejoin_gone" (another room, a new search), "rejoin_late" (the room's
        /// window passed), else the search's word.
        public string Why { get; private set; } = "";
        /// Lost's notice for the lobby (cloud.gd rejoin_notice: [title, text]); null for any other state.
        public string[] Notice { get; private set; }

        /// cloud.gd try_resume at the lobby's start (`numbers` this build's gun numbers): null when there is no seat to go
        /// back to (none, or too late: MatchResume.Offer, which records a counted one as LEFT); else the way back, asking
        /// at once through `search` with the saved q and fields.
        public static MatchRejoin Begin(IFileStore files, GameState game, MatchSearch search, long nowMs, int numbers)
        {
            if (search == null) throw new ArgumentNullException(nameof(search));
            MatchResumeSeat seat = MatchResume.Offer(files, nowMs, numbers, game);
            if (seat == null)
                return null;
            var r = new MatchRejoin(files, game, search, seat);
            search.Resume(seat.Ask, seat.Q);
            r.Check(nowMs);
            return r;
        }

        /// _show_rejoin's line: the team match's, or the 1 vs 1's with the opponent's name.
        public string Line => Seat.Mode == 1 ? GStr.Format(SOLO_LINE, Seat.Enemy) : TEAM_LINE;

        /// Each frame while Asking: the search's next ask, then its answer read (see Check).
        public void Step(double delta, long nowMs)
        {
            if (State != MatchRejoinState.Asking)
                return;
            Search.Process(delta);
            Check(nowMs);
        }

        // the search's answer: the same room's seat (Seated), another room's or a wait (a new search: the old seat is
        // gone), a failed search, or the room's window passed while asking (Lost)
        void Check(long nowMs)
        {
            if (State != MatchRejoinState.Asking)
                return;
            switch (Search.State)
            {
                case MatchSearchState.Seated:
                    if (Search.Seat != null && string.Equals(Search.Seat.Room, Seat.Room, StringComparison.Ordinal))
                    {
                        State = MatchRejoinState.Seated;
                        return;
                    }
                    Lose("rejoin_gone");
                    return;
                case MatchSearchState.Failed:
                    Lose(Search.Err.Length > 0 ? Search.Err : "rejoin_gone");
                    return;
                case MatchSearchState.Waiting:
                    if (Search.Err.Length == 0 && GV.Truthy(Search.Lobby.Get("wait", false)))
                    {
                        Lose("rejoin_gone");        // (wa-api no longer keeps the seat: a new search was queued)
                        return;
                    }
                    break;
                case MatchSearchState.Idle:
                    Lose("rejoin_gone");
                    return;
            }
            if (MatchResume.LeftMs(Seat, nowMs) <= 0)
                Lose("rejoin_late");
        }

        // end_session("connection lost") of a session entered from the file, before its arena: the search given up
        // (the seat with it), the file gone, a counted match LEFT, the rejoin's notice
        void Lose(string why)
        {
            Why = why;
            State = MatchRejoinState.Lost;
            bool counted = Seat.Counted;
            Search.Leave();
            MatchResume.RecordLeft(game, Seat);
            MatchResume.Clear(files);
            Notice = new[] { LOST_TITLE, counted ? LOST_COUNTED : LOST_NOT_COUNTED };
        }

        /// LEAVE MATCH (and the popup's back): end_session("left") before the arena: the search and the seat given up,
        /// the file gone, a counted match LEFT (the other side wins); no notice. Nothing once the seat was handed on.
        public void Leave()
        {
            if (State != MatchRejoinState.Asking)
                return;
            State = MatchRejoinState.Left;
            Search.Leave();
            MatchResume.RecordLeft(game, Seat);
            MatchResume.Clear(files);
        }
    }
}
