using System;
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
        /// PhoneVotes comes back at once when the start fails, or when the match is over (EndMatch).
        /// </summary>
        public static string StartMatch(ServerApi api, bool paid)
        {
            if (TicketStart == null)
                return "THE ONLINE MATCH IS NOT READY IN THIS BUILD";
            if (paid && api != null)
                api.PaidResult = new RefereeResult();
            string why = TicketStart();
            if (!string.IsNullOrEmpty(why) && api != null)
                api.PaidResult = new PhoneVotes();
            return why ?? "";
        }

        /// <summary>The match is over (back in the lobby): Godot's way again for the next paid match.</summary>
        public static void EndMatch(ServerApi api)
        {
            if (api != null)
                api.PaidResult = new PhoneVotes();
        }

        public static void ResetForTests()
        {
            Link = null;
            Server = null;
            TicketStart = null;
        }
    }
}
