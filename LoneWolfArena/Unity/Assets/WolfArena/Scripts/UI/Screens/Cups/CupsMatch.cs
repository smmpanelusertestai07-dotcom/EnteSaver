// The door of a cup's match, new in Unity (no Godot source; design/CUPS.txt): the same door a room uses. The ticket asks for
// the seat with the match's own id, as a paid room's does with its challenge's (Search/RoomTickets.cs), the game's server gives
// the two seats once both players ask, and the lobby loads the match as from any room. The CUPS page starts and stops it
// (CupsPage.cs through ICupsLink) and hears why it ended.
using System;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomTicket
    {
        /// Of a cup's match (Cup).
        public const string CUP = "cup";

        /// A cup's match `gid` against `vs`: asked for during `leftS` seconds (until its players are too late, or until its end
        /// for one who dropped out), PAID_RETRY_S after a passing error at the latest.
        public void Cup(string gid, string vs, double leftS, string outfitId)
        {
            Begin(CUP, false, 0, 1, outfitId, vs);
            Tid = gid ?? "";
            Search.AskForS = Math.Max(leftS, MatchSearch.RETRY_S);
            Search.PassingMaxS = PAID_RETRY_S;
            Search.Start(CupBody(Tid, outfit));
        }

        /// A cup's ask: {tid, cup: true, proto, numbers, outfit?}.
        public static GDict CupBody(string gid, string outfit)
        {
            GDict b = PaidBody(gid, outfit);
            b["cup"] = true;
            return b;
        }

        /// Its seat belongs to a match that stands already (a paid room's, a cup's): it is never given back.
        bool Fixed => Kind == "paid" || Kind == CUP;
    }

    public sealed partial class LobbyOnline
    {
        /// The CUPS page's: a cup's match did not start after all (the search's err, the text for the player: "" for one that is
        /// over, which the page itself shows).
        public static Action<string, string> CupEnded;

        public const string CUP_GROUP = "LEAVE YOUR GROUP OR ROOM FIRST: THE CUP BRINGS ITS OWN PLAYERS.";

        /// The ticket of a cup's match (CupsPage's PLAY): "" when it goes, else why not. The searches stop (NewRoomTicket), a team
        /// or a room is left first by the player himself.
        public string StartCup(string gid, string vs, double leftS)
        {
            if (AtCup(gid))
                return "";
            Cloud c = cloudOf();
            if (lobby == null)
                return RoomTickets.NOT_READY;
            if (c != null && (InGroup(c) || c.InRoom()))
                return CUP_GROUP;
            if (RoomBusy() || matchLoading || (c != null && (c.InSession || c.SessionMulti)))
                return TeamSearch.STARTING_TEXT;
            RoomTicket t = NewRoomTicket();
            if (t == null)
                return ServerApi.CLOSED_TEXT;
            t.Cup(gid, vs, leftS, Searches.Outfit(Game));
            return "";
        }

        /// Whether this phone asks for its seat in the cup's match `gid` now.
        public bool AtCup(string gid) => RoomBusy() && room.Kind == RoomTicket.CUP && string.Equals(room.Tid, gid, StringComparison.Ordinal);

        /// The page went, or its STOP: the ask ends (the match stands until its players are too late).
        public void StopCup()
        {
            if (!RoomBusy() || room.Kind != RoomTicket.CUP)
                return;
            room.Stop();
            ForgetRoom();
        }

        // why it ended: an old version and a ban have their own windows (OnRoomFailed), the page says the rest
        static bool TellCup(RoomTicket t, string why)
        {
            if (t.Kind != RoomTicket.CUP)
                return false;
            CupEnded?.Invoke(t.Err, t.Err == "state" || t.Err == "late" ? "" : why);
            return true;
        }
    }
}
