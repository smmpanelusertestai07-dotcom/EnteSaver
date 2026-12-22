// rematch lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.MatchTalk.Rematch.cs, assembly WolfArena.Net.Protocol
// (engine-free).
// THE REMATCH IN A MATCH'S TALK ROOM (Cloud.MatchTalk.cs). In the Godot game the two phones of a match kept their session
// after its end, and REMATCH on one phone's results told the other over it. A match on the match server shares no session
// between the phones but its talk room, so the same words go there, by Godot's names and in its own form:
//   arena.gd ask_rematch              TalkAskRematch: the match event "rm" [whether this player takes the other's challenge],
//                                     {"k": "ev", "e": "rm", "d": [takes]} as send_event sends it. A Godot phone that heard it
//                                     in an all-human session would do nothing with it (team_arena_net.gd _on_net_event)
//   arena.gd _on_net_event "rm"       TalkEvent: taken once the match is over here (TalkMatchOver: Phase.END), and only from
//                                     a player of this match: everything OnMulti asks of a packet holds for it (sealed with
//                                     the room's keys, an id on a seat, that member's tag, not blocked, a new counter)
//   cloud.gd _multi_take "ev"         TalkEvent: an event's shape (its name a text, at most 16 plain values); every other
//                                     event is the match server's and nothing is done with it
//   cloud.gd _on_room "bye"           once the match is over: that player left the match's session (RematchRelay.Left). One
//                                     that came before this phone's RESULT is kept until then; a player who came back since
//                                     (its seat claimed again) has not left
//   cloud.gd grace_ms                 the player asked silent that long: it has left (RematchRelay.Left)
// WHAT IS NEW (Unity only). Godot's session was never quiet (a ping every PEER_PING_S), so an "rm" sent once and the other's
// silence were enough. A talk room is quiet, so while this phone waits it asks again every RematchRelay.AGAIN_MS (an ask that
// came before the other phone's RESULT, or was lost with a link, counts then), and the phone asked answers each one with
// Godot's keep-alive ("ka", at most one a second): the asker knows it is still there. A phone that leaves for the rematch also
// leaves the match server's room, whose ROSTER (LEFT) can reach the other phone before its "rm" or its "bye" do: both still
// count then (OnMulti), and one LEFT with no "bye" within BYE_WAIT_MS has left.
// Who does what with it: Game/Online/OnlineRematch.cs (the results' REMATCH). Cloud.cs's contract stays whole: no signal, const
// or var that cloud.gd lacks (CloudFieldsTests); the events are RematchRelay's, what is kept is in _multi.
// Per frame (TickTalkRematch, TalkIsOver) nothing is allocated but an ask as it goes out.
// Tests: CloudMatchRematchTests (two phones of a 1 vs 1 on MemRelay).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// The rematch asked for in a match's talk room (the file's head): what the Cloud heard, for OnlineRematch.
    public static class RematchRelay
    {
        /// arena.gd's match event.
        public const string EVENT = "rm";
        /// An ask goes again this often while it is not answered (ms).
        public const long AGAIN_MS = 2000;

        /// A player of this match wants the rematch (arena.gd rematch_asked): the Cloud, the player's id, whether it takes a
        /// challenge from this phone (arena.gd rematch_they_take). Again with every ask.
        public static event Action<Cloud, string, bool> Asked;
        /// A player of this match, over here, has left its session (its "bye"; or silent while this phone asked): the Cloud, the
        /// player's id.
        public static event Action<Cloud, string> Left;

        internal static void TellAsked(Cloud c, string id, bool takes) => Asked?.Invoke(c, id, takes);

        internal static void TellLeft(Cloud c, string id) => Left?.Invoke(c, id);

        public static void ResetForTests()
        {
            Asked = null;
            Left = null;
        }
    }

    public sealed partial class Cloud
    {
        /// Whether this talk room's match is over on this phone (TalkMatchOver).
        public bool TalkIsOver() => InMatchTalk() && Multi.Get("over") is bool over && over;

        /// The talk room's match is over on this phone (its RESULT is in: arena.gd's Phase.END): from now on a player's "rm" and
        /// "bye" count. A player whose "bye" came before has left.
        public void TalkMatchOver()
        {
            if (!InMatchTalk() || TalkIsOver())
                return;
            Multi["over"] = true;
            if (!(Multi.Get("byes") is GDict byes))
                return;
            Multi.Erase("byes");
            foreach (string id in new List<string>(byes.Keys()))
                RematchRelay.TellLeft(this, id);
        }

        /// (arena.gd ask_rematch) This player wants the rematch with player `id`; `takes`: he takes a challenge from that
        /// player. The ask goes now and again every AGAIN_MS until this phone leaves the room (TickTalkRematch). False: no
        /// session, or its match not over yet.
        public bool TalkAskRematch(string id, bool takes)
        {
            if (!InSession || !TalkIsOver() || string.IsNullOrEmpty(id))
                return false;
            if (Multi.Get("rm") is GDict)
                return true;                          // (asked already)
            long now = clock.TicksMs;
            var data = new List<object> { takes };
            Multi["rm"] = new GDict { ["id"] = id, ["d"] = data, ["t0"] = now, ["t"] = now };
            SendEvent(RematchRelay.EVENT, data);
            return true;
        }

        /// Whether this phone waits for the answer to its ask (TalkAskRematch).
        public bool TalkRematchAsked() => InMatchTalk() && Multi.Get("rm") is GDict;

        /// Every frame while this match's results wait, with the link to the relay or without it: the ask again, and the
        /// player asked gone (silent GraceMs(), or LEFT on the match server's ROSTER with no "bye" for BYE_WAIT_MS).
        public void TickTalkRematch()
        {
            if (!InSession || !InMatchTalk() || !(Multi.Get("rm") is GDict rm))
                return;
            long now = clock.TicksMs;
            string id = (string)rm["id"];
            long heard = Math.Max(GV.Int(rm["t0"]), GV.Int(((GDict)Multi["heard"]).Get(id, MatchTalkRoom.NoSlot)));
            bool gone = now - heard > GraceMs();
            if (!gone && ((GDict)Multi["left"]).Has(id))
            {
                if (!rm.Has("left_t"))
                    rm["left_t"] = now;
                gone = now - GV.Int(rm["left_t"]) > BYE_WAIT_MS;
            }
            if (gone)
            {
                Multi.Erase("rm");
                RematchRelay.TellLeft(this, id);
                return;
            }
            if (now - GV.Int(rm["t"]) < RematchRelay.AGAIN_MS)
                return;
            rm["t"] = now;
            SendEvent(RematchRelay.EVENT, (List<object>)rm["d"]);
        }

        /// (_multi_take's "ev", _on_net_event's "rm") A match event of member `f`, past OnMulti's tests (see the file's head).
        void TalkEvent(GDict d, string f)
        {
            if (!InSession || !(d.Get("e", "") is string ev))
                return;
            object given = d.Get("d");
            var data = given as List<object>;
            if ((given != null && data == null) || (data != null && data.Count > 16))
                return;
            int n = data != null ? data.Count : 0;
            for (int i = 0; i < n; i++)
            {
                if (!(data[i] is string || data[i] is bool || GV.IsNum(data[i])))
                    return;
            }
            if (ev == "bye")
            {
                if (TalkIsOver())
                {
                    RematchRelay.TellLeft(this, f);
                    return;
                }
                if (!(Multi.Get("byes") is GDict byes))
                {
                    byes = new GDict();
                    Multi["byes"] = byes;
                }
                byes[f] = true;                       // (its RESULT came first: this phone's own is on its way)
                return;
            }
            if (ev != RematchRelay.EVENT)
                return;
            if (Bucket("rmka" + f, 1.0, 2.0))
                RoomSend(new GDict { ["k"] = "ka" }); // (still here: see the file's head)
            if (TalkIsOver() && n <= 1)
                RematchRelay.TellAsked(this, f, !(n == 1 && data[0] is bool takes && !takes));
        }

        // a member's seat claimed again since its "bye": it is back in the room (an app restarted)
        void TalkBack(string id)
        {
            if (Multi.Get("byes") is GDict byes)
                byes.Erase(id);
        }
    }
}
