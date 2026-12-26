// sp-e2e lane (Unity only: the Godot game has no counterpart): Assets/WolfArena/Scripts/UI/Screens/Search/LobbyOnline.Apps.cs,
// assembly WolfArena.UI. The lobby's half of MIXED APPS IN ONE GROUP (Net.Protocol/Cloud/Cloud.Apps.cs: a relay group can
// hold a phone of the Godot game, which never asks the match server for its place): a leader's START refuses while a
// member plays the Godot game (the group's DUO / SQUAD search and its own match: GroupStart; its DUEL: GroupDuel; a custom
// room's START: TicketStart; PLAY AGAIN TOGETHER presses the same START), naming that member, and a SOLO room's until its
// player's first word in the room says the game it plays; and a member that left a leader of the Godot game hears why once,
// in the lobby it is in (ANOTHER VERSION, as lobby_friends.gd _other_version says a player of another version:
// Cloud.TakeGroupNotice).
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    public sealed partial class LobbyOnline
    {
        /// room_start's words for a SOLO room without its player (Cloud.RoomStartWhy).
        const string WAITING_PLAYER = "WAITING FOR A PLAYER";

        /// START's refusal while a member of this phone's group plays the Godot game (Cloud.OtherAppMember: its name in
        /// GroupApps.OTHER_APP_MEMBER); "" when every member heard is this port's. For room_start a SOLO room has its player from
        /// the host's YES on (Cloud.RoomGuest), a moment before that player's first word in the room, which says the game it
        /// plays: until somebody is in the room beside its host, it has none here.
        public static string OtherApp(Cloud c)
        {
            if (c == null)
                return "";
            string who = c.OtherAppMember();
            if (who.Length != 0)
                return GStr.Format(GroupApps.OTHER_APP_MEMBER, who);
            return !c.RoomGuest.IsEmpty() && Members(c).Count < 2 ? WAITING_PLAYER : "";
        }

        // Every frame (Process): a member that left a leader of the Godot game (Cloud.HasGroupNotice) hears why once, in the
        // lobby served, while nothing is open over it and no match loads; then the notice is gone.
        void SayGroupNotice(Cloud c)
        {
            if (c == null || !c.HasGroupNotice() || lobby == null || matchLoading || lobby.StartDisabled)
                return;
            IPopupFrame d = lobby.Dialogs;
            if (d == null || d.Modal != null)
                return;
            d.Notice(GroupApps.OTHER_APP_TITLE, SocialTexts.InTeamWords(c.TakeGroupNotice()));
        }
    }
}
