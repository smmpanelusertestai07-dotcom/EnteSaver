// The relay lane's step of AppRoot.Start() (AppRoot.cs: each lane adds its own App/Register<Lane>.cs): the game's
// sockets (NetFactory as INetFactory) and Godot's Game.cloud_service() (autoload/game.gd at the pin 19eeff1): the Cloud
// is made on first use (NetHost.CloudService) behind THE LIVE RELAY GATE, new Cloud(new LiveRelayGate(new NetFactory(),
// ServerConfig.LiveWrites, log), ...) (PLAN 2.6: no dev or test build logs in to the live relay), with DeviceRestore as
// its Restore once the server lane registers it, and its Process in App's Pump from then on. The work is
// Net/NetHost.cs's (NetHostTests hold this step to it: Tests/Net/Transport).
using WolfArena.Net;

namespace WolfArena.App
{
    public static partial class AppRoot
    {
        static partial void RegisterNet() => NetHost.Register(Pump.Add);
    }
}
