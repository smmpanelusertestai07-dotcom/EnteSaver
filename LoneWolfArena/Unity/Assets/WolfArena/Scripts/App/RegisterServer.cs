// The server lane's step of AppRoot.Start() (AppRoot.cs: each lane adds its own App/Register<Lane>.cs): the game's
// HTTP (UnityHttp as IHttp), Godot's autoload "Server" (scripts/server_api.gd at the pin 19eeff1: ServerApi as itself
// and as IServerLink), both in App's Pump, ServerApi's Process first, and the game's DeviceRestore
// (scripts/device_restore.gd) as itself and as IRestoreLink, which RegisterNet gives to Cloud (Cloud.Restore). The
// work is Net/Http/ServerHost.cs's.
using WolfArena.Net;

namespace WolfArena.App
{
    public static partial class AppRoot
    {
        static partial void RegisterServer() => ServerHost.Register(Pump.Add, Pump.Remove);
    }
}
