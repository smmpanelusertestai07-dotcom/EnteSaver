using System;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The hooks the online and social lanes give the room screens (null: this build has none: the screens say so).</summary>
    public static class RoomsHooks
    {
        public static IRoomsLink Link;
        public static IRoomsServer Server;

        /// <summary>
        /// THE ONE TICKET HOOK. The online lane's ticket client starts a paid room's match here (the room's t-&lt;tid&gt; ticket) and answers
        /// "" when the match starts, else why it cannot (CANNOT START). This lane builds no second ticket client.
        /// </summary>
        public static Func<string> TicketStart;

        /// <summary>
        /// What IRoomsLink.RoomStart's implementation calls for a room match: a PAID room (`paid`) whose ticket the online client asked
        /// for is settled by the match server, so the phone sends no vote of its own (design/MATCH_SERVER.txt: RefereeResult);
        /// PhoneVotes comes back at once when the start fails, or when the match is over (EndMatch). G1 (the paid guard): the
        /// referee only when the server's paid challenge is this room's (ServerApi.PaidAlive with the room's tid); a start that
        /// failed can be tried again (the room page's START comes back), and the match that then starts is the challenge's
        /// (ServerApi.MatchStarting binds it).
        /// </summary>
        public static string StartMatch(ServerApi api, bool paid)
        {
            if (TicketStart == null)
                return "THE ONLINE MATCH IS NOT READY IN THIS BUILD";
            if (paid && OwnRoomsChallenge(api))                                                     // REFEREE
                api.PaidResult = new RefereeResult();                                               // REFEREE
            string why = TicketStart();
            if (!string.IsNullOrEmpty(why) && api != null)
                api.PaidResult = new PhoneVotes();                                                  // REFEREE
            return why ?? "";
        }

        /// <summary>The match is over (back in the lobby), or its ticket ended without it: Godot's way again for the next paid
        /// match, and (G1) no match bound to the paid challenge any more (ServerApi.UnbindPaid: no /beat, no result).</summary>
        public static void EndMatch(ServerApi api)
        {
            if (api == null)
                return;
            api.PaidResult = new PhoneVotes();                                                      // REFEREE
            api.UnbindPaid();                                                                       // REFEREE
        }

        /// <summary>G1: the server's paid challenge belongs to the room this phone is in (its host's room tid, or the room it
        /// joined), not to another room or to none.</summary>
        static bool OwnRoomsChallenge(ServerApi api)
        {
            ICloudLink cloud = api?.Cloud;                                                          // REFEREE
            return cloud != null && ServerApi.PaidAlive(api.Paid, cloud.RoomTid, cloud.JoiningCode(), cloud.JoinState);   // REFEREE
        }

        public static void ResetForTests()
        {
            Link = null;
            Server = null;
            TicketStart = null;
        }
    }
}
