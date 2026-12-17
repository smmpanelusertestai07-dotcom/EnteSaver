// The mobile lane's step of AppRoot.Start() (AppRoot.cs: each lane adds its own App/Register<Lane>.cs), right after
// the platform's (it needs IClock and ILog) and before every step that may listen: the phone's life for the whole run
// (IPhoneLife: the app paused and back with the time away, the focus, the network, a phone call, the heat, low memory,
// a new audio device) and its controls (IPhoneControls: keep the screen on while a part of the game waits, open the
// game's page in Android's settings, whether Android wants a permission's reason first). App/Mobile/PhoneHost.cs
// (ServeTheApp registers both; a test that resets the services and starts the app again gets a new host).
using WolfArena.Core;

namespace WolfArena.App
{
    public static partial class AppRoot
    {
        static partial void RegisterMobile()
        {
            Services.TryGet(out IClock clock);
            Services.TryGet(out ILog log);
            PhoneHost.Ensure(clock ?? new Clock(), log).ServeTheApp();
        }
    }
}
