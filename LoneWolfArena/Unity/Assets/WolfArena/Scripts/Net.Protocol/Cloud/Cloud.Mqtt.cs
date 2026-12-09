// Relay lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Mqtt.cs, ported from scripts/cloud.gd at the Godot
// pin 19eeff1 (Tools/ported_from/relay.txt), its section "MQTT 3.1.1 (QoS 0)" (cloud.gd 1158-1623).
// STEP 2c ported what the connection (Cloud.Connection.cs) needs to log in: _str and _packet (a packet's bytes),
// _send_packet and _wire_open (a packet into the queue while the WebSocket is open), _send_connect and
// connect_packet (the CONNECT, its password made with the time on the game's server's clock: IServerLink's
// ServerOffset), relay_text and relay_password (the login: the text every call to the game's server signs, for
// "RELAY /mqtt" with no body, signed with the player's key) and echo_overdue (a dead link). STEP 2d ports the rest
// of the section (the pace and _flush, the parser, PUBLISH / SUBSCRIBE / UNSUBSCRIBE / PINGREQ / DISCONNECT, the
// subscriptions); until then its functions the connection calls are stubs at the end of Cloud.cs.
// Held to Godot's login (Goldens/Relay/relay_login.txt: relay_text, relay_password with Godot's test keys) and to
// relay_unit.gd's _login by CloudConnectionTests; THE NODE CHECK (Goldens/Relay/check_relay_login.mjs) gives the
// CONNECT this code sent to the relay's own parser and login (with the server's verifySig over relayText).
// The C# differences: Crypto.new().generate_random_bytes is GCrypto's (static); _sign_with (the password's
// signature, cloud.gd 3071) is Cloud.Identity.cs's, taken by name as the identity's other names were.
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- MQTT 3.1.1 (QoS 0) (cloud.gd 1158-1623)

        /// (_str) An MQTT string: its UTF-8 bytes after their count (2 bytes, high first).
        internal static byte[] Str(string s)
        {
            byte[] b = GStr.Utf8(s);
            var output = new byte[2 + b.Length];
            output[0] = (byte)((b.Length >> 8) & 0xFF);
            output[1] = (byte)(b.Length & 0xFF);
            Buffer.BlockCopy(b, 0, output, 2, b.Length);
            return output;
        }

        /// (_packet) A packet: its first byte, the length of the rest (7 bits a byte, the low ones first, the top
        /// bit set while more follow), the rest.
        internal static byte[] Packet(long header, byte[] body)
        {
            var output = new List<byte>(body.Length + 5) { (byte)header };
            long n = body.Length;
            while (true)
            {
                long b = n % 128;
                n = n / 128;
                if (n > 0)
                    b |= 0x80;
                output.Add((byte)b);
                if (n == 0)
                    break;
            }
            output.AddRange(body);
            return output.ToArray();
        }

        /// (_send_packet) A packet for the relay: it waits for the end of the frame (_flush, called once,
        /// deferred), where everything the frame made goes out as one WebSocket message at the pace the relay
        /// allows. A state or a hit so still leaves in the frame it was made in.
        internal void SendPacket(byte[] p)
        {
            if (!WireOpen() || OutQ.Count >= SEND_QUEUE_MAX)
                return;
            OutQ.Add(p);
            if (!FlushDue)
            {
                FlushDue = true;
                CallDeferred(() => Flush());
            }
        }

        /// (_wire_open) Whether the WebSocket is open (tests: a spy says so without one).
        internal bool WireOpen() => Ws != null && Ws.GetReadyState() == WsState.Open;

        /// (_send_connect) The CONNECT: MQTT 3.1.1, a clean session, no keep-alive of MQTT's own (0: the
        /// WebSocket's pings keep the link, HEARTBEAT_S), the login (relay_password) with the time on the
        /// server's clock.
        internal void SendConnect()
        {
            // A client id of its own for every connection (MQTT allows 23 characters): an id anyone could work
            // out would let anyone who logs in throw this player off where a relay keeps one link per id.
            SendPacket(ConnectPacket("lw" + GStr.HexEncode(GCrypto.GenerateRandomBytes(10)), MyId,
                RelayPassword(UnixMs() + server.ServerOffset, Key)));
            SentConnect = true;
        }

        public static byte[] ConnectPacket(string clientId, string user, string password)
        {
            var body = new List<byte>(64 + password.Length);
            body.AddRange(Str("MQTT"));
            body.AddRange(new byte[] { 4, (byte)CONNECT_FLAGS, 0, 0 });     // level 4, the flags, keep-alive 0
            body.AddRange(Str(clientId));
            body.AddRange(Str(user));
            body.AddRange(Str(password));
            return Packet(0x10, body.ToArray());
        }

        /// What the relay's login signs (server/relay/src/hub.js relayText): the text every call to the
        /// game's server signs (ServerApi.signed_text) for "RELAY /mqtt" with an empty body.
        public static string RelayText(long ts) =>
            "WA1\nRELAY\n" + RELAY_PATH + "\n" + ts.ToString(CultureInfo.InvariantCulture) + "\n" + GStr.Sha256Text("");

        /// The CONNECT's password: "<ts>.<signature>", the base64 RSA signature (as every message this phone
        /// signs) of relay_text(ts) with `key`; ts in unix ms, on the server's clock.
        public static string RelayPassword(long ts, CryptoKey key) =>
            ts.ToString(CultureInfo.InvariantCulture) + "." + SignWith(key, RelayText(ts));

        /// Whether a message of this phone's is overdue (the link is dead): its own announce on its way back
        /// since echo_ms (echo_ts not 0), or a PINGREQ since pingreq_ms (not 0), ECHO_WAIT_MS ago or more.
        public static bool EchoOverdue(long now, long echoTs, long echoMs, long pingreqMs) =>
            (echoTs != 0 && now - echoMs >= ECHO_WAIT_MS) || (pingreqMs != 0 && now - pingreqMs >= ECHO_WAIT_MS);
    }
}
