// sp-e2e lane (Unity only: the Godot game has no counterpart): Assets/WolfArena/Scripts/UI/Screens/Search/LobbyOnline.Apps.cs,
// assembly WolfArena.UI. The lobby's half of MIXED APPS IN ONE GROUP (Net.Protocol/Cloud/Cloud.Apps.cs: a relay group can
// hold a phone of the Godot game, which never asks the match server for its place): a leader's START refuses while a
// member plays the Godot game (the group's DUO / SQUAD search and its own match: GroupStart; its DUEL: GroupDuel; a custom
// room's START: TicketStart; PLAY AGAIN TOGETHER presses the same START), naming that member; and a member that left a
// leader of the Godot game hears why once, in the lobby it is in (ANOTHER VERSION, as lobby_friends.gd _other_version says
// a player of another version: Cloud.GroupNotice).
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    public sealed partial class LobbyOnline
    {
        /// START's refusal while a member of this phone's group plays the Godot game (Cloud.OtherAppMember: its name in
        /// Cloud.OTHER_APP_MEMBER); "" when every member heard is this port's.
        public static string OtherApp(Cloud c)
        {
            string who = c != null ? c.OtherAppMember() : "";
            return who.Length != 0 ? GStr.Format(Cloud.OTHER_APP_MEMBER, who) : "";
        }

        // Every frame (Process): a member that left a leader of the Godot game (Cloud.GroupNotice) hears why once, in the
        // lobby served, while nothing is open over it and no match loads; then the notice is gone.
        void SayGroupNotice(Cloud c)
        {
            if (c == null || c.GroupNotice.Length == 0 || lobby == null || matchLoading || lobby.StartDisabled)
                return;
            IPopupFrame d = lobby.Dialogs;
            if (d == null || d.Modal != null)
                return;
            string why = c.GroupNotice;
            c.GroupNotice = "";
            d.Notice(Cloud.OTHER_APP_TITLE, why);
        }
    }
}
