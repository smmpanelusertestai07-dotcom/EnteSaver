// Relay lane, STEP 2e: Assets/WolfArena/Scripts/Net/Transport/NetFactory.cs. The game's INetFactory: what cloud.gd's
// WebSocketPeer.new() and lan.gd's / net_direct.gd's PacketPeerUDP.new() make. RegisterNet registers it (NetHost); the
// Cloud gets it through the LiveRelayGate (PLAN 2.6: no login to the live relay while ServerConfig.LiveWrites is off).
// A socket of another protocol (the match server's, the unet lane's) is the same UnityWebSocketPeer: it asks for no
// subprotocol unless SupportedProtocols names one, as Godot's WebSocketPeer.
using WolfArena.Core;

namespace WolfArena.Net
{
    /// <summary>Makes the game's sockets: UnityWebSocketPeer and UnityUdpPeer.</summary>
    public sealed class NetFactory : INetFactory
    {
        public IWebSocketPeer NewWebSocket() => new UnityWebSocketPeer();

        public IUdpPeer NewUdp() => new UnityUdpPeer();
    }
}
