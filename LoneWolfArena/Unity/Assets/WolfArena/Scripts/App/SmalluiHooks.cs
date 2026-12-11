// The smallui lane's hooks: what its screens give other lanes' screens, handed over before the first scene loads, so
// no lane's AppRoot step has to know of them. The lobby's HOW TO PLAY page and each mode's "?" (lobby_dialogs.gd:
// how_to_play adds HowToPlay.page(), mode_help(m) is ModeHelp.new(m) in its popup) take their content from
// LobbyHooks.HelpContent: HowToPlay.Page() for "", ModeHelp for a mode id.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.UI;

namespace WolfArena.App
{
    public static class SmalluiHooks
    {
        /// <summary>LobbyHooks.HelpContent: the lobby's help for `mode` ("": HOW TO PLAY's page, else the mode's picture
        /// help, ModeHelp; an unknown mode shows LONE WOLF's, as ModeHelp.new does).</summary>
        public static VisualElement HelpContent(string mode)
            => string.IsNullOrEmpty(mode) ? HowToPlay.Page() : new ModeHelp(mode);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            // TODO(lobby): LobbyHooks (Scripts/UI/Screens/Lobby/LobbyHooks.cs) comes with the lobby lane; once it is
            // merged, this line hands it the help:
            // LobbyHooks.HelpContent = HelpContent;
        }
    }
}
