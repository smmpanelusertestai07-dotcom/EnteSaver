// A paid room this phone does not know of (Tools/ported_from/gap_money.txt A PAID ROOM THIS PHONE DOES NOT KNOW). /v1/lobby and
// /v1/me say which paid room this account is in ("active"). This phone may have none: the answer to its CREATE or JOIN was lost
// on the way, or the app was ended before its /leave went. The fee then lies in a room nobody here can play, and every other
// paid room answers "busy" until that one's own time is over. Godot waits for that; here the phone leaves it: a player's fee
// comes back, a host's room is called off with every fee. A room that has started refuses it (409 "state": its match goes on, or
// is being settled) and is left alone.
// Only while the lobby is on screen and nothing of this phone's own is on: no challenge (Paid), no CREATE, JOIN, /leave or
// /cancel on its way, no custom room or join in the Cloud, no search or ticket for a match, no session. Once for each time the
// server names the room. The frames between allocate nothing.
using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        const long NO_TICKET = long.MinValue;
        /// A search for a match (or a room's ticket) counts as on this long after its last ask: its longest wait and a little.
        const long TICKET_ON_MS = (long)(MatchSearch.RETRY_MAX_S * 1000.0) + 5000;

        string stray = "";                           // the paid room the server named last, this phone in none ("" none)
        string strayNo = "";                         // .. one the server does not let go of: its match goes on
        int paidOut;                                 // a CREATE or JOIN of a paid room whose answer is not in
        long ticketMs = NO_TICKET;                   // the last ask for a seat in a match, ticks

        /// The server's word on the paid room this account is in (SetActive): one this phone does not know is to be left.
        void StraySaid(string tid) => stray = Paid.IsEmpty() ? tid : "";

        /// A CREATE or JOIN goes out, or its answer `r` is in: "busy" for this phone, which is in no paid room as far as it knows,
        /// asks the lobby at once which one the server means.
        void PaidAsked() => paidOut++;

        void PaidAnswered(ServerReply r)
        {
            paidOut--;
            if (!r.Ok && r.Err == "busy" && Paid.IsEmpty())
                PollT = 0.0;
        }

        /// One ask for a seat in a match (MatchSearch: POST /v1/match/ticket); {leave: true} ends the asking.
        internal void AskTicket(GDict body, Action<ServerReply> done)
        {
            ticketMs = body != null && GV.Truthy(body.Get("leave", false)) ? NO_TICKET : clock.TicksMs;
            Request("POST", MatchSearch.TICKET_PATH, body, done);
        }

        /// Each frame of the lobby on screen (Process): the paid room the server named and this phone does not know is left. No
        /// answer: the next poll names it again.
        void FollowStray()
        {
            if (stray == "" || paidOut > 0 || off != null || !Paid.IsEmpty() || !HelloOk)
                return;
            ICloudLink cloud = Cloud;
            if (cloud == null || cloud.InSession() || cloud.SessionMulti || !string.IsNullOrEmpty(cloud.RoomTid) || !string.IsNullOrEmpty(cloud.JoiningCode()))
                return;
            if (ticketMs != NO_TICKET && clock.TicksMs - ticketMs < TICKET_ON_MS)
                return;
            string tid = stray;
            stray = "";
            if (tid != strayNo)
                LeaveStray(tid);
        }

        void LeaveStray(string tid)
        {
            Request("POST", "/v1/t/" + tid + "/leave", new GDict(), r =>
            {
                if (r.Ok)
                {
                    TakeCoins(r.Data);
                    if (ActiveTid == tid)
                        SetActive("");
                }
                else if (!Unheard(r))
                    strayNo = tid;
            }, true);
        }
    }
}
