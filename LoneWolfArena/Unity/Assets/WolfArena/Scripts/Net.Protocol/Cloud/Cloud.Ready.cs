// Who of a team in the lobby is ready to play, and the bell for one the others wait for (not in the Godot game).
// Everybody is ready who does not say otherwise: he comes into the team ready, and an app that knows none of this is ready too.
// A member who is not says so with each of his beats ("gbeat" with "rd" 0), the first at once; the leader's roster names those
// who are not ("groster" with "nr", their ids) to everybody. It holds nothing up: the leader may start all the same.
// The bell is one line to those it is for ("gbell" with "to", their ids), one in BELL_S seconds from a player. An app without
// it lets all three pass: no new protocol number. A custom room has none of it: its players sit in their places.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        internal const string BELL_KIND = "gbell";
        internal const double BELL_S = 10.0;

        /// A change of one's own word goes out so soon (s): two taps in a row are one line.
        internal const double READY_SOON_S = 0.15;

        /// The leader passes on at once so many changes a second of one member; the rest go with his next roster.
        const double READY_RATE = 1.0, READY_BURST = 4.0;

        string notReadyIn = "";         // the team this player is not ready in, by his own word ("": none)
        bool readyPaused;               // he is in the wardrobe, in the settings...: not ready until he is back
        long bellOutMs = -1;

        /// Member `id` of this phone's team rings: this player is waited for.
        public event Action<string> BellRung;

        bool InTeam() => !Group.IsEmpty() && !Grp.IsEmpty() && !InRoom() && !GV.Truthy(Grp.Get("joining", false));

        /// This player's own word: ready, as in every team he comes into, until he says no.
        public bool ReadyWord() => notReadyIn.Length == 0 || notReadyIn != GV.Str(Group.Get("gid", ""));

        /// He is ready now: his word, and nothing pauses it. The leader always is: he starts.
        public bool ReadyNow() => !InTeam() || GV.Str(Group.Get("leader", "")) == MyId || (ReadyWord() && !readyPaused);

        public void SetReady(bool on)
        {
            bool before = ReadyNow();
            notReadyIn = on ? "" : GV.Str(Group.Get("gid", ""));
            OwnReadyChanged(before);
        }

        /// He is on another page of the lobby (`on`), or back.
        public void PauseReady(bool on)
        {
            if (on == readyPaused)
                return;
            bool before = ReadyNow();
            readyPaused = on;
            OwnReadyChanged(before);
        }

        void OwnReadyChanged(bool before)
        {
            if (ReadyNow() == before)
                return;
            GrpBeatT = Math.Min(GrpBeatT, READY_SOON_S);
            GroupChanged?.Invoke();
        }

        // a member's beat: his "not ready" rides on it
        GDict Beat()
        {
            var beat = new GDict { { "k", "gbeat" } };
            if (!ReadyNow())
                beat["rd"] = 0L;
            return beat;
        }

        static bool SaysNotReady(object rd) => GV.IsNum(rd) && GV.Int(rd) == 0;

        // the leader heard member `f`'s beat
        void HeardBeat(string f, GDict d)
        {
            if (!InTeam() || !KeepReady(f, !SaysNotReady(d.Get("rd"))))
                return;
            GroupChanged?.Invoke();
            if (Bucket("rd" + f, READY_RATE, READY_BURST))
                GroupRoster();
        }

        // member `id`'s row in this phone's list; true: it was not so before
        bool KeepReady(string id, bool on)
        {
            foreach (object o in GroupList())
            {
                if (!(o is GDict m) || GV.Str(m.Get("id", "")) != id)
                    continue;
                if (on != m.Has("rd"))
                    return false;
                if (on)
                    m.Erase("rd");
                else
                    m["rd"] = 0L;
                return true;
            }
            return false;
        }

        // the ids of those who are not ready, for the roster (null: all are)
        List<object> NotReady()
        {
            List<object> ids = null;
            foreach (object o in GroupList())
                if (o is GDict m && m.Has("rd"))
                    (ids ??= new List<object>()).Add(GV.Str(m.Get("id", "")));
            return ids;
        }

        // ... and out of the leader's roster into the list that came with it
        static void TakeNotReady(object nr, List<object> members)
        {
            if (!(nr is List<object> ids))
                return;
            foreach (object o in members)
                if (o is GDict m && ids.Contains(GV.Str(m.Get("id", ""))))
                    m["rd"] = 0L;
        }

        /// Seconds until this player can ring again (0: now).
        public double BellIn() => bellOutMs < 0 ? 0.0 : Math.Max(0.0, BELL_S - (clock.TicksMs - bellOutMs) / 1000.0);

        /// The bell for these members of the team. "" when it went, else why not ("NO GROUP", "OFFLINE", "WAIT").
        public string RingBell(IReadOnlyList<string> ids)
        {
            var to = new List<object>();
            if (InTeam() && ids != null)
                foreach (string id in ids)
                    if (id != MyId && GroupHas(id))
                        to.Add(id);
            if (to.Count == 0)
                return "NO GROUP";
            if (!Connected)
                return "OFFLINE";
            if (BellIn() > 0.0)
                return "WAIT";
            bellOutMs = clock.TicksMs;
            GroupSend(new GDict { { "k", BELL_KIND }, { "to", to } });
            return "";
        }

        void OnBell(string f, GDict d)
        {
            if (f == MyId || !InTeam() || !(d.Get("to") is List<object> to) || !to.Contains(MyId) || Silenced(f)
                || !Bucket("bell" + f, 1.0 / BELL_S, 1.25))
                return;
            BellRung?.Invoke(f);
        }
    }
}
