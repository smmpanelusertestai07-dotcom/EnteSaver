// The smallui lane's hooks: what its screens give other lanes' screens, handed over before the first scene loads, so
// no lane's AppRoot step has to know of them. The lobby's HOW TO PLAY page and each mode's "?" (lobby_dialogs.gd:
// how_to_play adds HowToPlay.page(), mode_help(m) is ModeHelp.new(m) in its popup) take their content from
// LobbyHooks.HelpContent: HowToPlay.Page() for "", ModeHelp for a mode id.
// The effects (effects.gd, the world lane's Effects): eliminated()'s "ELIMINATED" tag is the UI assembly's
// (Effects.EliminatedTag: EliminatedTags.Show), and warm_up() shows the shield wall once (Effects.WarmUpExtra:
// ShieldWall.warm_up_node, the arena lane's).
// The licence notice (licences.gd: the Godot game's Game prints Licences.publish() at start): a player prints it to the
// system log once the first scene is loaded (Licences.cs; not in the Editor).
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.App
{
    public static class SmalluiHooks
    {
        /// <summary>LobbyHooks.HelpContent: the lobby's help for `mode` ("": HOW TO PLAY's page, else the mode's picture
        /// help, ModeHelp; an unknown mode shows LONE WOLF's, as ModeHelp.new does).</summary>
        public static VisualElement HelpContent(string mode)
            => string.IsNullOrEmpty(mode) ? HowToPlay.Page() : new ModeHelp(mode);

        /// <summary>Effects.WarmUpExtra: warm_up()'s shield wall (ShieldWall.warm_up_node(), parented by WarmUp).</summary>
        public static GameObject WarmUpWall() => ShieldWall.WarmUpNode(null);

        /// <summary>The hooks into the other lanes' code (Hook, before the first scene; tests).</summary>
        public static void Install()
        {
            Effects.WarmUpExtra = WarmUpWall;
            Effects.EliminatedTag = EliminatedTags.Show;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            Install();
            // TODO(lobby): LobbyHooks (Scripts/UI/Screens/Lobby/LobbyHooks.cs) comes with the lobby lane; once it is
            // merged, this line hands it the help:
            // LobbyHooks.HelpContent = HelpContent;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void PrintTheLicences()
        {
            if (!Application.isEditor)
                Licences.Publish();
        }
    }
}
