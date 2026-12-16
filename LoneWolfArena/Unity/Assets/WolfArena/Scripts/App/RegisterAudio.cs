// The data lane's step of AppRoot.Start() for Godot's autoload Audio (AppRoot.cs: each lane adds its own
// App/Register<Lane>.cs).
using WolfArena.Game;

namespace WolfArena.App
{
    public static partial class AppRoot
    {
        /// IAudio: the app's one Audio (autoload/audio.gd), its buses set from the settings RegisterData loaded
        /// (Game/Audio/Audio.cs Register).
        static partial void RegisterAudio()
        {
            Audio.Register();
        }
    }
}
