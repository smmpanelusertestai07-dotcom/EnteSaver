// The ui lane's step of AppRoot.Start() (AppRoot.cs: each lane adds its own App/Register<Lane>.cs).
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.App
{
    public static partial class AppRoot
    {
        /// IUiFonts (UiServices), the scene flow (SceneFlow: game.gd's goto_*; with it the bootstrap hands over to the
        /// Loading scene) and the autoload Keyboard (scripts/keyboard_lift.gd: the typing bar on the phone's keyboard,
        /// over every scene for the app's life; its _process is a Pump step, run while it processes). DELETE MY DATA's
        /// waits are a Pump step too (settings_account.gd run_delete awaits the SceneTree's timers, which outlive the
        /// settings panel and its scene: SettingsAccount.Step).
        static partial void RegisterUi()
        {
            UiServices.Register();
            Loading.CoverAll = true;                    // (the loading page stands over every match's scene: MatchCover)
            Services.Register<ISceneFlow>(new SceneFlow());
            KeyboardLift.Ensure();
            Pump.Add(KeyboardLift.Step);
            Pump.Add(SettingsAccount.Step);
        }
    }
}
