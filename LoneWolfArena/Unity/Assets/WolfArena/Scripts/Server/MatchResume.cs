// sp-net lane: Assets/WolfArena/Scripts/Server/MatchResume.cs, assembly WolfArena.Server (engine-free).
// The seat of an online match kept on disk, so that an app the phone's system closed (a call, low memory) or that
// crashed comes back to its match when it opens again (design/MATCH_SERVER.txt RECONNECT: "The phone keeps the room's
// url, its ticket and its q on disk until RESULT ... within those 30 s: with the same ticket, or with a fresh one wa-api
// gives for the same q (a seat is kept 45 min)"), as scripts/cloud.gd kept the relay's session in its resume file
// (_save_resume, resume_left_ms, try_resume, clear_resume, match_recorded).
// The ticket itself is never written (MatchSearch's rule: a secret for its 120 s, only in the seat): the way back asks
// wa-api again with the saved q and the search's own fields (MatchSearch.Resume), which gives the same seat with a fresh
// ticket while it keeps it.
//
// HOW IT IS USED (OnlineMatch; the lobby's REJOIN):
//   Save(files, seat, q, fields, nowMs)   a seat came: the file written (atomically: a .tmp, then renamed)
//   Touch(files, nowMs)                   the phone is in the match now (while it plays, and as the app goes to the
//                                         background): the file's t
//   Offer(files, nowMs)                   at start: the seat to offer REJOIN for, while the room still holds the slot
//                                         (WINDOW_MS since t: RECONNECT's 30 s); a file too late, of another version or
//                                         unreadable is removed (cloud.gd try_resume: too late, the file goes)
//   Clear(files)                          the match is over for good (its RESULT, the player left, the way back given
//                                         up): the file goes
// The file: user://match_seat.json, {v, room, slot, team, mode, url, q, ask, t}. Nothing here logs.
using System;
using WolfArena.Core;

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
    }

    /// The online match's seat on disk (see the file's head).
    public static class MatchResume
    {
        public const string PATH = "user://match_seat.json";
        public const int V = 1;
        /// The room holds a dropped slot this long (RECONNECT: 30 s; MatchProtocol.ReconnectMs, which Server cannot see).
        public const long WINDOW_MS = 30000;
        /// The least time left for REJOIN to be offered: a press must still reach the room in time.
        public const long OFFER_MIN_MS = 3000;

        /// A seat came (`q` the search's, `fields` its other fields): the file, true when written.
        public static bool Save(IFileStore files, MatchSeat seat, string q, GDict fields, long nowMs)
        {
            if (files == null || seat == null || !MatchSearch.IsRoomId(seat.Room) || !MatchSearch.IsQ(q))
                return false;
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
            return Write(files, d);
        }

        /// The phone is in the match now: the file's t (false without a file).
        public static bool Touch(IFileStore files, long nowMs)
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
            };
            if (d.Get("ask") is GDict ask)
                s.Ask = ask;
            if (!MatchSearch.IsRoomId(s.Room) || !MatchSearch.IsQ(s.Q) || s.Slot < 0 || s.Mode <= 0 || s.T <= 0)
                return null;
            return s;
        }

        /// cloud.gd resume_left_ms: how long the phone may still take to come back (ms; <= 0: too late).
        public static long LeftMs(MatchResumeSeat seat, long nowMs) => seat == null ? 0 : WINDOW_MS - (nowMs - seat.T);

        /// At start (cloud.gd try_resume): the seat to offer REJOIN for, or null; a file that cannot be one goes.
        public static MatchResumeSeat Offer(IFileStore files, long nowMs)
        {
            if (files == null || !files.Exists(PATH))
                return null;
            MatchResumeSeat s = Load(files);
            if (s == null || LeftMs(s, nowMs) < OFFER_MIN_MS || s.T > nowMs + WINDOW_MS)
            {
                Clear(files);               // (too late, unreadable, or a clock that went back: never a rejoin then)
                return null;
            }
            return s;
        }

        /// The match is over for good: the file goes.
        public static void Clear(IFileStore files)
        {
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
}
