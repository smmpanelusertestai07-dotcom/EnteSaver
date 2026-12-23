// KICK in a paid room (Tools/ported_from/gap_money.txt KICK IN A PAID ROOM). In Godot the host's KICK is the relay room's alone; here
// it is the paid room's on the game's server too:
//   KickPaid    the host's: POST /v1/t/<tid>/kick {id}, again every KICK_GAP_S until an answer comes (the same call twice changes
//               nothing); the player's fee goes back and its place is free. It ends with the room's START (a player left out of its
//               roster gets the fee back) and with the room.
//   FetchRoll   who paid for the room this phone hosts, by id and name (GET /v1/t/<tid>): its page names those who are not in the
//               room, each with KICK
//   PutOut      this phone's account is out of its paid room without having left it: the lobby's poll names no paid room any more,
//               and the room itself says why (removed by the host, or closed). A room that has started is never asked.
// The frames between allocate nothing.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// A KICK with no answer goes again after this long, seconds.
        public const double KICK_GAP_S = 3.0;
        public const string REMOVED_FMT = "THE HOST REMOVED YOU FROM ROOM %s. YOUR ENTRY FEE IS BACK.";
        public const string ROOM_OFF_FMT = "ROOM %s IS CLOSED. YOUR ENTRY FEE IS BACK.";
        /// .. to its host, whose own fee is taken at his START only.
        public const string MY_ROOM_OFF_FMT = "ROOM %s IS CLOSED. EVERY ENTRY FEE IS BACK.";

        /// One KICK until its answer is in.
        sealed class KickOut
        {
            public string Tid, Id;
            public bool Out;                         // its call is under way
            public double Wait;                      // .. else until the next, seconds
        }

        readonly List<KickOut> kicks = new List<KickOut>();
        bool stillInAsk;                             // the lobby names no paid room, this phone is in one: the room is asked

        /// This phone's account is out of its paid room (Paid is let go already): the room's ID and why, the words for the player.
        public event Action<string, string> PutOut;

        /// This phone hosts a paid room that has not started.
        bool HostsOpen() => !Paid.IsEmpty() && !Flag(Paid, "started") && TextAt(Paid, "role") == "host";

        public void KickPaid(string id)
        {
            if (string.IsNullOrEmpty(id) || !HostsOpen() || (Cloud != null && id == Cloud.MyId) || KickOn(id))
                return;
            var k = new KickOut { Tid = PaidTid(), Id = id };
            kicks.Add(k);
            SendKick(k);
        }

        /// Whether the KICK of the player `id` still waits for its answer.
        public bool KickOn(string id)
        {
            foreach (KickOut k in kicks)
                if (k.Id == id && k.Tid == PaidTid())
                    return true;
            return false;
        }

        void SendKick(KickOut k)
        {
            k.Out = true;
            Request("POST", "/v1/t/" + k.Tid + "/kick", new GDict { ["id"] = k.Id }, r =>
            {
                k.Out = false;
                if (!r.Ok && Unheard(r))
                    k.Wait = KICK_GAP_S;
                else
                    kicks.Remove(k);
            }, true);
        }

        /// Each frame (Process): a KICK with no answer again; none for a room that has started or that this phone hosts no more.
        void FollowKicks(double delta)
        {
            for (int i = kicks.Count - 1; i >= 0; i--)
            {
                KickOut k = kicks[i];
                if (k.Out)
                    continue;
                if (!HostsOpen() || k.Tid != PaidTid())
                {
                    kicks.RemoveAt(i);
                    continue;
                }
                k.Wait -= delta;
                if (k.Wait <= 0.0)
                    SendKick(k);
            }
        }

        /// The players who hold a place in the open paid room this phone hosts, but its own: done(true, [{"id", "name"}]) in the
        /// order they came; done(false, null) with no answer or no such room.
        public void FetchRoll(Action<bool, List<GDict>> done)
        {
            if (!HostsOpen())
            {
                done?.Invoke(false, null);
                return;
            }
            string tid = PaidTid();
            Request("GET", "/v1/t/" + GStr.UriEncode(tid), null, r =>
            {
                if (!r.Ok || PaidTid() != tid || !(r.Data.Get("players") is List<object> players))
                {
                    done?.Invoke(false, null);
                    return;
                }
                string me = Cloud != null ? Cloud.MyId : "";
                var roll = new List<GDict>();
                foreach (object o in players)
                {
                    if (!(o is GDict p) || !Has(PLACE_STATES, TextAt(p, "st") ?? ""))
                        continue;
                    string id = TextAt(p, "id") ?? "";
                    if (id == "" || id == me)
                        continue;
                    string name = Names().CleanName(TextAt(p, "name") ?? "");
                    roll.Add(new GDict { ["id"] = id, ["name"] = name != "" ? name : "PLAYER" });
                }
                done?.Invoke(true, roll);
            });
        }

        /// The server's word on the paid room this account is in (SetActive), "" while this phone is in one that has not started.
        void StillInSaid(string tid) => stillInAsk = tid == "" && !Paid.IsEmpty() && !Flag(Paid, "started") && paidOut == 0;

        void FollowStillIn()
        {
            if (!stillInAsk)
                return;
            stillInAsk = false;
            string tid = PaidTid();
            if (tid != "" && !Flag(Paid, "started"))
                AskStillIn(tid);
        }

        /// (A function of its own: what the answer needs is made for a call, not in every frame.)
        void AskStillIn(string tid)
        {
            Request("GET", "/v1/t/" + GStr.UriEncode(tid), null, r =>
            {
                if (!r.Ok || PaidTid() != tid || Flag(Paid, "started") || !(r.Data.Get("t") is GDict t) || !(r.Data.Get("me") is GDict me))
                    return;
                string state = TextAt(t, "state");
                if (TextAt(me, "st") != "refunded" || (state != "open" && state != "refunded"))
                    return;
                string code = TextAt(Paid, "code") ?? "";
                string closedFmt = TextAt(Paid, "role") == "host" ? MY_ROOM_OFF_FMT : ROOM_OFF_FMT;
                Paid = new GDict();
                PaidChanged?.Invoke();
                PutOut?.Invoke(code, GStr.Format(state == "open" ? REMOVED_FMT : closedFmt, code));
            });
        }
    }
}
