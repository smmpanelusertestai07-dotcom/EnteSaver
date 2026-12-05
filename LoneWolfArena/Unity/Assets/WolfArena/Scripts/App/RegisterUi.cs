// The ui lane's step of AppRoot.Start() (AppRoot.cs: each lane adds its own App/Register<Lane>.cs).
using WolfArena.UI;

namespace WolfArena.App
{
    public static partial class AppRoot
    {
        /// IUiFonts (UiServices); SceneFlow (ISceneFlow) and the keyboard lift join here as they are ported.
        static partial void RegisterUi()
        {
            UiServices.Register();
        }
    }
}
