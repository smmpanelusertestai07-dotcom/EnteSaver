// The data lane's step of AppRoot.Start() for Godot's autoloads Guard and Game (AppRoot.cs: each lane adds its own
// App/Register<Lane>.cs).
namespace WolfArena.App
{
    public static partial class AppRoot
    {
        /// Guard and GameState (the Godot files loaded: quarantine, never overwrite), the speed check in the Pump, the
        /// APK check at the end of the first frame: App/Platform/DataServices.cs (Save/DataStart.cs without the engine).
        static partial void RegisterData()
        {
            DataServices.Register();
        }
    }
}
