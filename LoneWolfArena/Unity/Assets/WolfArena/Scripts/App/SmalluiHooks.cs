// The smallui lane's hooks: what its screens give other lanes' screens, handed over before the first scene loads, so
// no lane's AppRoot step has to know of them. The lobby's HOW TO PLAY page and each mode's "?" (lobby_dialogs.gd:
// how_to_play adds HowToPlay.page(), mode_help(m) is ModeHelp.new(m) in its popup) take their content from
// LobbyHooks.HelpContent: HowToPlay.Page() for "", ModeHelp for a mode id.
// The effects (effects.gd, the world lane's Effects): eliminated()'s "ELIMINATED" tag is the UI assembly's
// (Effects.EliminatedTag: EliminatedTags.Show), and warm_up() shows the shield wall once (Effects.WarmUpExtra:
// ShieldWall.warm_up_node, the arena lane's).
// The licence notice (licences.gd: the Godot game's Game prints Licences.publish() at start): a player prints it to the
// system log once the first scene is loaded (Licences.cs; not in the Editor).
// The custom HUD editor (hud_editor.gd: the HudEditor scene, and over a match the in-match menu's) shows the widgets on
// the HUD lane's HUD in its editor mode (HudEditor.NewHud), and the in-match menu hides the match's HUD while it is open
// (PauseMenu.HudShown, PauseMenu.ShowHud): their lines wait for that HUD (TODO(hud2), in Install).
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
            // TODO(hud2): the HUD (WolfArena.UI.Hud.HUD, hud.gd) is the HUD lane's; once it is merged in, these lines (with
            // `using WolfArena.UI.Hud;`) hand it to the HUD editor (HUD.new() with editor_mode, and HudNet.attach(hud,
            // true, true): an online match's buttons at their places) and give the in-match menu its visibility:
            // HudEditor.NewHud = parent =>
            // {
            //     var h = HUD.Create(parent);
            //     h.EditorMode = true;
            //     h.AttachNetPreview();
            //     return h;
            // };
            // PauseMenu.HudShown = h => h is HUD x && x.Visible;
            // PauseMenu.ShowHud = (h, on) => { if (h is HUD x) x.Visible = on; };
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
