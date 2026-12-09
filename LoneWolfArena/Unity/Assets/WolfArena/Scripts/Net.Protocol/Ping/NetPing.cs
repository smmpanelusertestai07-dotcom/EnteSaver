// Relay lane: Assets/WolfArena/Scripts/Net.Protocol/Ping/NetPing.cs, assembly WolfArena.Net.Protocol (engine-free).
// Ported from the Godot game at the pin 19eeff1: scripts/net_ping.gd (Tools/ported_from/relay.txt), its engine-free
// half: the consts and color, bars, label, smooth and match_ms. Cloud's _rtt_sample (cloud.gd 1268, Cloud.Mqtt.cs:
// relay STEP 2d) smooths the relay's round trip with it, and the lobby's ping chip and the match HUD read their
// colour, bars and number from it. Its engine half (draw, wifi, lobby_chip and the Chip control: CanvasItem drawing
// with HudDraw's text) is the UI's: whoever ports the lobby's top bar and the HUD's ping draws them over these.
// [C#: roundi is Godot's (round half away from zero: Math.Round AwayFromZero, exact for the halves smooth makes)
// until the foundation lane's GMath.Roundi is on this branch (CATCH-UP foundation: then GMath.Roundi). Color is
// GColor (Core), 32-bit components as Godot's.]
// Held to Godot by NetPingTests (net_feature_check.gd's _ping, and Goldens/Relay/relay_mqtt.txt: make_relay_mqtt.gd
// prints these functions for a range of inputs and the colours' components).
using System;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// The "ping" players see, drawn as the reference shooter shows it: a wifi mark (a dot and three arcs) and the
    /// round trip as a plain number of milliseconds (no unit), in white below GOOD_MS, yellow below FAIR_MS, red
    /// from there on, grey "--" while offline or not measured yet; fewer arcs are lit as it gets worse (bars - 1).
    ///  - Lobby top bar (NetPing.Chip, right of the gear): the wifi mark alone (the number on a tap): the round trip
    ///    to the relay (Cloud.relay_rtt: this phone's own lobby announce back from the relay, or an MQTT PINGREQ
    ///    answered by its PINGRESP; while the chip is on screen it is measured again every Cloud.RTT_FRESH_MS, and a
    ///    tap measures it at once: Cloud.want_rtt).
    ///  - Match HUD (HudNet, top left beside the gear column): Cloud.match_ping, the round trip of the path the match
    ///    state takes: the direct path's own ping (NetDirect.rtt) while it is up, else the room ping through the
    ///    relay to the other phone and back (Cloud.peer_rtt), the relay's value until the first answer (match_ms); a
    ///    small DIRECT / RELAY tag says which. In a DUO / SQUAD against other players the host shows the slowest path
    ///    its state takes (its direct pairs, and the relay while any player's pair is down: DIRECT n/m).
    /// A new sample is averaged with the last value (smooth), so one late packet does not make the number jump
    /// about, while a lasting change shows within a few samples.
    public static class NetPing
    {
        public const long GOOD_MS = 100;
        public const long FAIR_MS = 200;
        public const long MAX_MS = 9999;
        public static readonly GColor WHITE = new GColor(0.96f, 0.96f, 0.96f);
        public static readonly GColor GREEN = new GColor(0.38f, 0.86f, 0.44f);   // (the DIRECT tag)
        public static readonly GColor YELLOW = new GColor(1.0f, 0.8f, 0.2f);
        public static readonly GColor RED = new GColor(0.95f, 0.3f, 0.24f);
        public static readonly GColor GREY = new GColor(0.6f, 0.6f, 0.62f);
        public static readonly GColor UNLIT = new GColor(1f, 1f, 1f, 0.2f);

        /// The colour of a round trip (ms < 0: offline or not measured yet).
        public static GColor Color(long ms)
        {
            if (ms < 0)
                return GREY;
            if (ms < GOOD_MS)
                return WHITE;
            if (ms < FAIR_MS)
                return YELLOW;
            return RED;
        }

        /// Lit signal bars, 0..4: 4 below GOOD_MS, 3 below FAIR_MS, 2 below 300 ms, 1 above, 0 offline.
        public static long Bars(long ms)
        {
            if (ms < 0)
                return 0;
            if (ms < GOOD_MS)
                return 4;
            if (ms < FAIR_MS)
                return 3;
            return ms < 300 ? 2 : 1;
        }

        /// The number shown: whole milliseconds, no unit (as the reference shows it), "--" when unknown.
        public static string Label(long ms) =>
            ms < 0 ? "--" : (ms < MAX_MS ? ms : MAX_MS).ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// The shown value after a new sample: the first sample as it is, then the mean of the last value and the
        /// sample (whole ms, 0..MAX_MS). A negative sample is ignored.
        public static long Smooth(long prev, long sample)
        {
            if (sample < 0)
                return prev;
            sample = sample < MAX_MS ? sample : MAX_MS;              // mini
            return prev < 0 ? sample : (long)Math.Round((prev + sample) * 0.5, MidpointRounding.AwayFromZero);   // roundi
        }

        /// What the match HUD shows: the round trip to the other phone once it answered, before that the relay's,
        /// offline (-1) when this phone has no relay.
        public static long MatchMs(long peerRtt, long relayRtt, bool connected)
        {
            if (!connected)
                return -1;
            return peerRtt >= 0 ? peerRtt : relayRtt;
        }
    }
}
