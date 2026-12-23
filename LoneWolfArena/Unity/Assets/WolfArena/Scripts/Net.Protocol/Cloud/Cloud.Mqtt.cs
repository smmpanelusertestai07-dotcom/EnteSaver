// Relay lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Mqtt.cs, ported from scripts/cloud.gd at the Godot
// pin 19eeff1 (Tools/ported_from/relay.txt), its whole section "MQTT 3.1.1 (QoS 0)" (cloud.gd 1158-1623), in its order:
// _str, _packet (a packet's bytes), _send_packet, _flush (the pace: SEND_RATE a second, SEND_BURST at once, a frame's
// packets as one WebSocket message of FLUSH_MAX bytes at most, a SUBSCRIBE last in its message, the PINGREQ that rides
// with the traffic every PROBE_MS), ends_message, is_pingreq, _wire_open, _wire, relay_stalled, _on_pingresp,
// pace_refill, _send_connect, connect_packet, relay_text, relay_password, echo_overdue, _send_ping, _rtt_sample,
// want_rtt, _next_pid, ok_topic (the relay's topic rule), is_id_text, is_room_code, _subscribe (MAX_SUBS),
// _unsubscribe, _publish, _publish_json, _parse (the parser: MAX_PACKET_IN dropped as it comes, MAX_MESSAGE),
// _on_connack (what a new link asks for again), waiting_filters, _rx_drop and _on_publish (which section a message is
// for). STEP 2c took the login half early (the CONNECT carries the time on the server's clock); STEP 2d the rest.
// Held to Godot by CloudMqttGoldenTests (Goldens/Relay/relay_mqtt.txt, make_relay_mqtt.gd: the packets' bytes, the
// pace's doubles, the flush's messages, the parser on whole, cut and broken streams, the topic rule on the checks'
// cases) and by CloudMqttTests (relay_unit.gd _pace, _topics, _junk_senders, the MQTT half of _refused and _stall;
// net_feature_check.gd's PINGRESP; net_security_unit.gd's oversized packet); THE NODE CHECK gives a whole session of
// this code (two phones: the logins, what they listen to, the lobby, a card, a request, a burst of 300 at the pace,
// a DISCONNECT) to the relay's own code (Goldens/Relay/check_relay_mqtt.mjs: hub.js's Hub on the relay's own test
// stand-ins takes every WebSocket message, grants every filter, answers every SUBSCRIBE, UNSUBSCRIBE and PINGREQ,
// passes every PUBLISH on and cuts no link: CloudMqttNodeTests).
// Kept as Godot has them (the goldens and the node check pin them):
//   a PINGREQ sent at tick 0 leaves _pingreq_ms 0, which means "none": its PINGRESP times nothing (never in the game:
//     the tick clock is past 0 long before a link opens);
//   stop_lobby's _flush(true) runs while _connected: a PINGREQ due then rides after the DISCONNECT, which the relay
//     never reads (it closes the link at the DISCONNECT: the node check's session ends so).
// The C# differences:
//   Crypto.new().generate_random_bytes is GCrypto's (static); _sign_with (the password's signature, cloud.gd 3071)
//     is Cloud.Identity.cs's, taken by name as the identity's other names were.
//   _rx is a List<byte> (Cloud.cs): slice(k) -> RemoveRange(0, k); a packet's body is copied out of it.
//   push_warning -> ILog.Warn with the same text; Time.get_ticks_msec() -> the IClock's TicksMs.
//   _flush.call_deferred() -> CallDeferred (Process runs it at the start of the next frame: Cloud.Connection.cs);
//     session_started.emit.call_deferred(is_host) passes is_host as it is now, as Godot binds it. So the port is one
//     frame later than Godot (whose message queue runs at the end of the very frame, after every node's _process):
//     a packet a scene script sends in frame N leaves in frame N+1, as do session_started and the flush's pace
//     clock, and packets sent before the next Process share its message. CATCH-UP foundation: an end-of-frame hook
//     (a late step of App's Pump) that runs Cloud's deferred calls makes it Godot's frame again.
//   get_slice("/", n) and trim_prefix are this file's (Slice): the foundation's GStr has neither yet.
//   publishTap (Cloud.cs, the port's own field: tests only, null in the game) is told what _on_publish is handed.
//   What the OWNER CHANGE of 5 Dec 22:40 takes off the phones (online matches go to the match server) is left out
//     where it stands, each with a line saying so: QUICK MATCH's search (seeking, _seek_topic, _on_seek) and gseek's
//     matchmaking (_mm, _mm_topic, _on_gseek): their guards are never true here (the social lane's FIELDLIST, P5);
//     their topics still end _on_publish there, as in Godot (no other section takes them).
//   The calls into later steps' functions (the social lane's lobby, friends, cards, chat, rooms, group code and
//     group; relay STEP 3d's _on_group_voice) go to the stubs at the end of Cloud.cs. The match room's topic
//     (_on_room: its own traffic, OWNER CHANGE) ends _on_publish there, taken by nobody.
//   Godot reads Game.profile.withdrawn on every CONNACK: here the GameState App gives (RegisterNet). The relay's
//     own tests make Cloud without one (null): no withdrawals are owed then. (A profile whose "withdrawn" is
//     missing or not a list stops Godot's _on_connack with a script error; Game's profile always has the list:
//     here such a profile owes nothing and the rest of the CONNACK still runs.)
// PER FRAME (AGENTS.txt: nothing allocated): _flush allocates one array per WebSocket message it puts on the wire
// (the message itself) and nothing while there is nothing to send; _parse allocates what Godot's does (a packet's
// body, a PUBLISH's topic and payload) and nothing while no packet came; ok_topic, is_id_text and is_room_code read
// their text in place.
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
        /// allows. A state or a hit so still leaves in the frame it was made in. [C#: not yet: the deferred _flush
        /// runs at the start of the next Process (App's Pump, before every scene script), so the packet leaves one
        /// frame later than in Godot, with what else is sent before that Process (the header: CATCH-UP foundation).]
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

        /// (_flush) Puts waiting packets on the wire, as many as the pace allows (SEND_RATE a second, SEND_BURST at
        /// once: under the relay's RATE_PER_S), in ONE WebSocket message (FLUSH_MAX bytes at most: the rest in the
        /// next; a SUBSCRIBE ends its message, ends_message). force: all of them now (the app going to sleep, the
        /// link closing). A message ends with a PINGREQ when one is due (PROBE_MS: relay_stalled).
        /// at: the time (ms) to count with (tests; default now).
        internal void Flush(bool force = false, long at = -1)
        {
            FlushDue = false;
            if (!WireOpen())
            {
                OutQ.Clear();
                return;
            }
            long now = at >= 0 ? at : clock.TicksMs;
            OutTokens = PaceRefill(OutTokens, now - OutMs);
            OutMs = now;
            while (OutQ.Count > 0 && (force || OutTokens >= 1.0))
            {
                // The message's packets: the first `taken` of the queue (Godot pops them one by one).
                int taken = 0;
                long size = 0;
                bool sub = false;
                while (taken < OutQ.Count && (force || OutTokens >= 1.0) && size < FLUSH_MAX)
                {
                    byte[] p = OutQ[taken];
                    taken += 1;
                    size += p.Length;
                    OutTokens -= 1.0;
                    WireN += 1;
                    if (IsPingreq(p))
                        ProbeN = WireN;              // (_send_ping's: its answer says all before it is there)
                    if (EndsMessage(p))
                    {
                        sub = true;
                        break;
                    }
                }
                bool probe = !sub && Connected && !ByeAfterFlush && PingreqMs == 0 && now - ProbeMs >= PROBE_MS;
                var msg = new byte[size + (probe ? 2 : 0)];
                int at0 = 0;
                for (int k = 0; k < taken; k++)
                {
                    byte[] p = OutQ[k];
                    Buffer.BlockCopy(p, 0, msg, at0, p.Length);
                    at0 += p.Length;
                }
                OutQ.RemoveRange(0, taken);
                if (probe)
                {
                    msg[at0] = 0xC0;
                    msg[at0 + 1] = 0x00;
                    OutTokens -= 1.0;
                    WireN += 1;
                    ProbeN = WireN;
                    PingreqMs = now;
                    ProbeMs = now;
                }
                Wire(msg);
            }
            if (OutQ.Count == 0 && ByeAfterFlush)
            {
                ByeAfterFlush = false;
                Ws.Close();                      // (DELETE MY DATA: everything said, the DISCONNECT last)
            }
        }

        /// Whether a packet is the last of the WebSocket message it goes out in: a SUBSCRIBE. The relay answers it
        /// and then sends the filter's retained messages, and a fault there would end its handling of the whole
        /// message: whatever came after the SUBSCRIBE in it would be lost. (The relay's first version looked
        /// retained messages up with a LIKE pattern, which SQLite there takes up to 50 bytes: once it kept any
        /// message it faulted on every filter longer than 49 bytes before its first wildcard, an inbox u/, the
        /// waiting fr / fa / fm, a match room r/, a group g/, this phone's own rm/<id>, and the waiting messages
        /// never came. The version with the topic rules, maySubscribe, reads them by key.)
        public static bool EndsMessage(byte[] p) => p.Length > 0 && p[0] == 0x82;

        public static bool IsPingreq(byte[] p) => p.Length == 2 && p[0] == 0xC0 && p[1] == 0;

        /// (_wire_open) Whether the WebSocket is open (tests: a spy says so without one).
        internal bool WireOpen() => Ws != null && Ws.GetReadyState() == WsState.Open;

        /// (_wire) One WebSocket message onto the wire now (tests: a spy keeps it).
        internal void Wire(byte[] msg)
        {
            Ws.Send(msg);
            Ws.Poll();
        }

        /// Whether the link holds what this phone sends: its PINGREQ unanswered STALL_MS (_flush, PROBE_MS).
        public bool RelayStalled(long now) => PingreqMs > 0 && now - PingreqMs >= STALL_MS;

        /// (_on_pingresp) The relay's PINGRESP: its round trip, and all this phone sent up to the PINGREQ is there.
        /// One that came STALL_MS or more after it ends a stall: the relay has just got at once everything sent
        /// since the last answer, which the pace counts as sent now (_out_tokens may go below 0: what waits goes
        /// later), so that second of the relay's stays under SEND_BURST + SEND_RATE.
        internal void OnPingresp(long now)
        {
            if (PingreqMs <= 0)
                return;
            long waited = now - PingreqMs;
            RttSample(waited);
            PingreqMs = 0;
            if (waited >= STALL_MS)
            {
                double room = SEND_BURST - (double)(WireN - HeardN);
                OutTokens = OutTokens < room ? OutTokens : room;     // minf
            }
            HeardN = ProbeN;
        }

        /// The pace's packets in hand after `elapsed_ms`: SEND_RATE more a second, SEND_BURST at most.
        public static double PaceRefill(double tokens, long elapsedMs)
        {
            double t = tokens + (double)(elapsedMs > 0 ? elapsedMs : 0) * SEND_RATE / 1000.0;
            return t < SEND_BURST ? t : SEND_BURST;                  // minf
        }

        /// (_send_connect) The CONNECT: MQTT 3.1.1, a clean session, no keep-alive of MQTT's own (0: the
        /// WebSocket's pings keep the link, HEARTBEAT_S), the login (relay_password) with the time on the
        /// server's clock.
        internal void SendConnect()
        {
            // A client id of its own for every connection (MQTT allows 23 characters): an id anyone could work
            // out would let anyone who logs in throw this player off where a relay keeps one link per id.
            // [C#: the password is the sign-in this link's request brought (Connect), not a second signature.]
            SendPacket(ConnectPacket("lw" + GStr.HexEncode(GCrypto.GenerateRandomBytes(10)), MyId, linkPass));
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

        /// What the request that opens the link brings (the port's own: server/relay/src/door.js reads it): the account, and
        /// the time and the signature of its CONNECT's password (relay_password), as header lines with the names that every
        /// call to the game's server has (ServerApi.SignedHeaders). Never in the address, and never in a log.
        public static string[] SignInHeaders(string id, string password)
        {
            int dot = password.IndexOf('.');
            return new[] { "X-WA-Id: " + id, "X-WA-Ts: " + password.Substring(0, dot), "X-WA-Sig: " + password.Substring(dot + 1) };
        }

        /// Whether a message of this phone's is overdue (the link is dead): its own announce on its way back
        /// since echo_ms (echo_ts not 0), or a PINGREQ since pingreq_ms (not 0), ECHO_WAIT_MS ago or more.
        public static bool EchoOverdue(long now, long echoTs, long echoMs, long pingreqMs) =>
            (echoTs != 0 && now - echoMs >= ECHO_WAIT_MS) || (pingreqMs != 0 && now - pingreqMs >= ECHO_WAIT_MS);

        /// (_send_ping) An MQTT PINGREQ: its PINGRESP times the relay's round trip.
        internal void SendPing(long now)
        {
            PingreqMs = now;
            SendPacket(new byte[] { 0xC0, 0x00 });
        }

        /// (_rtt_sample) A new sample of the relay's round trip (ms).
        internal void RttSample(long ms)
        {
            RelayRtt = NetPing.Smooth(RelayRtt, ms);
            RttMs = clock.TicksMs;
        }

        /// The lobby's ping chip is on screen (it asks every half second): its number is kept fresh
        /// (RTT_FRESH_MS). now: a tap on it: measured again unless that was just done.
        public void WantRtt(bool now = false)
        {
            long t = clock.TicksMs;
            RttWantMs = t;
            if (now && Connected && PingreqMs == 0 && t - RttMs > 5000)
                SendPing(t);
        }

        /// (_next_pid) The next packet id (1..65535, then 1 again), high byte first.
        internal byte[] NextPid()
        {
            Pid = Pid % 65535 + 1;
            return new[] { (byte)(Pid >> 8), (byte)(Pid & 0xFF) };
        }

        /// The relay's topic rule (server/relay/src/mqtt.js okTopic): a topic or filter under ROOT, at most
        /// TOPIC_MAX characters, no NUL; a topic has no wildcard; in a filter "+" is a whole level and "#"
        /// the whole last level. The relay closes the link on anything else, so _publish, _subscribe and
        /// _unsubscribe never send it: a topic made from another phone's text ("#", "+", a sign in an id)
        /// stays here. Reads the text in place (no allocation: it runs for every packet of a match).
        /// [C#: Godot counts code points (GStr.Length); "/", NUL, "+" and "#" are one UTF-16 unit each, and no
        /// half of a surrogate pair is one of them, so the rest reads the UTF-16 units as Godot reads the code
        /// points.]
        public static bool OkTopic(string t, bool filter = false)
        {
            if (t == null || GStr.Length(t) > TOPIC_MAX || !t.StartsWith(TOPIC_HEAD, StringComparison.Ordinal))
                return false;
            int level = 0;                           // where the level being read starts
            int n = t.Length;
            for (int i = 0; i < n; i++)
            {
                char c = t[i];
                if (c == '/')                        // the next level
                    level = i + 1;
                else if (c == '\0')
                    return false;
                else if (c == '+' || c == '#')       // only a whole level of a filter
                {
                    bool last = i == n - 1;
                    if (!filter || i != level || !(last || t[i + 1] == '/'))
                        return false;
                    if (c == '#' && !last)           // ("#" only as the last level)
                        return false;
                }
            }
            return true;
        }

        /// A player id as cloud.gd makes it (my_id: sha256_text's first 32 characters): exactly 32 of
        /// 0-9 a-f. Ids out of other phones' messages go into topics (u/<id>, fr/<to>/<from>...): this is
        /// the check (Game.is_player_id); String.is_valid_hex_number takes a sign and capitals.
        /// [C#: 32 UTF-16 units of 0-9 a-f are exactly 32 such code points.]
        public static bool IsIdText(string s)
        {
            if (s == null || s.Length != 32)
                return false;
            for (int i = 0; i < 32; i++)
            {
                char c = s[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                    return false;
            }
            return true;
        }

        /// A room code (CUSTOM ROOM, a public room's card): exactly 6 of 0-9 (String.is_valid_int takes
        /// "+12345" and "-12345", whose topic ROOT/c/+12345 the relay answers by closing the link).
        public static bool IsRoomCode(string code)
        {
            if (code == null || code.Length != 6)
                return false;
            for (int i = 0; i < 6; i++)
            {
                char c = code[i];
                if (c < '0' || c > '9')
                    return false;
            }
            return true;
        }

        /// (_subscribe) SUBSCRIBE (QoS 0). The relay keeps a link's subscriptions until UNSUBSCRIBE (MAX_SUBS at
        /// most: one more cuts the link), so every listening here ends with _unsubscribe; _subs counts them.
        internal void Subscribe(string topic)
        {
            if (!OkTopic(topic, true))
            {
                log?.Warn("Cloud: not a topic the relay takes: " + GStr.CEscape(GStr.Left(topic, 80)));
                return;
            }
            if (!Subs.Has(topic) && Subs.Count >= MAX_SUBS)
            {
                log?.Warn("Cloud: no more than " + MAX_SUBS.ToString(CultureInfo.InvariantCulture)
                          + " subscriptions on the relay: " + topic + " is not listened to");
                return;
            }
            if (Ws != null && Ws.GetReadyState() == WsState.Open)
                Subs[topic] = true;
            byte[] pid = NextPid();
            byte[] t = Str(topic);
            var body = new byte[2 + t.Length + 1];
            body[0] = pid[0];
            body[1] = pid[1];
            Buffer.BlockCopy(t, 0, body, 2, t.Length);
            body[body.Length - 1] = 0;               // (QoS 0)
            SendPacket(Packet(0x82, body));
        }

        /// (_unsubscribe)
        internal void Unsubscribe(string topic)
        {
            Subs.Erase(topic);
            if (!OkTopic(topic, true))
                return;
            byte[] pid = NextPid();
            byte[] t = Str(topic);
            var body = new byte[2 + t.Length];
            body[0] = pid[0];
            body[1] = pid[1];
            Buffer.BlockCopy(t, 0, body, 2, t.Length);
            SendPacket(Packet(0xA2, body));
        }

        /// (_publish) retain: the relay keeps the message for whoever subscribes later (an empty retained message
        /// deletes the kept one).
        internal void Publish(string topic, byte[] payload, bool retain = false)
        {
            if (!Connected)
                return;
            if (!OkTopic(topic))
            {
                log?.Warn("Cloud: not a topic the relay takes: " + GStr.CEscape(GStr.Left(topic, 80)));
                return;
            }
            byte[] t = Str(topic);
            var body = new byte[t.Length + payload.Length];
            Buffer.BlockCopy(t, 0, body, 0, t.Length);
            Buffer.BlockCopy(payload, 0, body, t.Length, payload.Length);
            SendPacket(Packet(retain ? 0x31 : 0x30, body));
        }

        /// (_publish_json) JSON.stringify(d) (GodotJson: Godot's text, its keys sorted) as UTF-8.
        internal void PublishJson(string topic, GDict d) => Publish(topic, GStr.Utf8(GodotJson.Stringify(d)));

        /// (_parse) The packets that came whole (Rx: what the WebSocket gave so far); a part of one waits for
        /// the rest. A packet longer than MAX_PACKET_IN is dropped as its bytes come (_rx_skip), a length that
        /// does not end in 4 bytes drops everything (malformed).
        internal void Parse()
        {
            if (RxSkip > 0 && !RxDrop())
                return;
            while (Rx.Count >= 2)
            {
                long mult = 1;
                long length = 0;
                int i = 1;
                bool complete = false;
                while (i < Rx.Count && i <= 4)
                {
                    int b = Rx[i];
                    length += (b & 0x7F) * mult;
                    mult *= 128;
                    i += 1;
                    if ((b & 0x80) == 0)
                    {
                        complete = true;
                        break;
                    }
                }
                if (!complete)
                {
                    if (i > 4)
                        Rx.Clear();            // malformed
                    return;
                }
                if (length > MAX_PACKET_IN)
                {
                    LastRxMs = clock.TicksMs;
                    RxSkip = i + length;
                    if (!RxDrop())
                        return;
                    continue;
                }
                if (Rx.Count < i + length)
                    return;
                int header = Rx[0];
                var body = new byte[length];
                Rx.CopyTo(i, body, 0, (int)length);
                Rx.RemoveRange(0, i + (int)length);
                LastRxMs = clock.TicksMs;      // any packet: the link is alive
                switch (header & 0xF0)
                {
                    case 0x20:                 // CONNACK
                        if (body.Length >= 2 && body[1] == 0)
                            OnConnack();
                        else
                        {
                            OnRefused();       // (the relay closes the link: nothing more comes on it)
                            return;
                        }
                        break;
                    case 0x30:                 // PUBLISH
                        if (body.Length < 2)
                            continue;
                        int tl = (body[0] << 8) | body[1];
                        if (body.Length < 2 + tl)
                            continue;
                        string topic = GStr.FromUtf8(Slice(body, 2, 2 + tl));
                        int start = 2 + tl + ((header & 0x06) != 0 ? 2 : 0);
                        byte[] payload = Slice(body, start, body.Length);
                        if (payload.Length <= MAX_MESSAGE)
                            OnPublish(topic, payload, (header & 0x01) != 0);
                        break;
                    case 0x90:                 // SUBACK [Unity only: Godot reads none]
                        if (body.Length >= 2)
                            OnSuback((body[0] << 8) | body[1]);
                        break;
                    case 0xD0:                 // PINGRESP: the relay's round trip, the link moves
                        OnPingresp(clock.TicksMs);
                        break;
                }
            }
        }

        /// (_on_connack) The relay took this phone (CONNACK 0). It holds nothing of an earlier link, so everything
        /// this phone listens to is asked for again here (a few WebSocket messages: _flush), and what it has to
        /// say on a new link goes out: the round trip at once (a PINGREQ), the lobby announce, its card when it
        /// changed or was never published this run (not at every connection: CARD_REFRESH_S).
        internal void OnConnack()
        {
            Connected = true;
            UpMs = clock.TicksMs;
            WantMs = -1;
            RelayRefused = "";
            Status = "online";
            Subs.Clear();
            SendPing(UpMs);                                   // the round trip shows at once
            Subscribe(ROOT + "/u/" + MyId);
            GvTopic = "";                                     // (the group's voice topic is listened to again)
            foreach (string f in WaitingFilters(MyId))
                Subscribe(f);                                 // friend requests, their answers, friends' chat (fr / fa / fm)
            if (game != null && game.Profile.Get("withdrawn") is List<object> withdrawn && withdrawn.Count > 0)
            {
                SendWithdrawals();                            // requests taken back while offline
                game.SaveProfile();
            }
            AskLinked();                                      // [Unity only] the one player's card asked for (Cloud.Cards.cs)
            if (!DirWants.IsEmpty())
                Subscribe(ROOT + "/p/+");
            if (!RoomsWants.IsEmpty())
            {
                ListenRooms();                                // public room cards, from nothing (scripts/net_rooms.gd)
                RoomsChanged?.Invoke();                       // (the open list follows at once: no row of before the break stays)
            }
            if (CardTs == 0 || CardKey(MyCard()) != CardSig)
                CardT = 0.0;                                  // this phone's card: never published this run, or changed
            RoomCardBack();                                   // a room card left by a killed app goes (NetRooms)
            if (WantLobby)
            {
                Subscribe(ROOT + "/lobby");
                AnnounceSoon(0.0);
            }
            // (if seeking: _subscribe(_seek_topic()): QUICK MATCH's search is not ported, OWNER CHANGE; seeking stays false)
            if (Room != "")
                Subscribe(ROOT + "/r/" + Room);
            TalkLinked();                                     // [sp-talk] a match's talk room: its claim and pair keys again
            if (ResumeEmit)
            {
                ResumeEmit = false;
                bool host = IsHost;
                CallDeferred(() => SessionStarted?.Invoke(host));     // (the lobby loads the arena)
            }
            if (!Grp.IsEmpty())
            {
                Subscribe(ROOT + "/g/" + GV.Str(Grp["gid"]));
                GrpBeatT = 0.0;                               // (the group hears this phone again at once; _grp.beat_t,
                                                              // which every _grp but {} has: the Cloud's field, Cloud.cs)
            }
            // (if not _mm.is_empty(): _subscribe(_mm_topic()): gseek's matchmaking is not ported, OWNER CHANGE; _mm stays {})
            if (RoomCode != "")
                Subscribe(ROOT + "/c/" + RoomCode);
            else if (AwayCode() != "")
                Subscribe(ROOT + "/c/" + AwayCode());
        }

        /// The filters that bring this phone what waits for it as retained messages: friend requests
        /// (fr/<id>/<from>), the answers to its own (fa/<id>/<from>) and friends' chat lines (fm/<id>/<from>).
        /// One per class: the relay takes a filter of one class at a time, and of these private classes only
        /// the phone's own (server/relay mqtt.js maySubscribe: any other filter gets SUBACK 0x80 and brings
        /// nothing).
        public static List<string> WaitingFilters(string id) =>
            new List<string> { ROOT + "/fr/" + id + "/+", ROOT + "/fa/" + id + "/+", ROOT + "/fm/" + id + "/+" };

        /// (_rx_drop) Drops what has come of an oversized packet (_rx_skip bytes still to go); true once it is gone.
        internal bool RxDrop()
        {
            int k = (int)(RxSkip < Rx.Count ? RxSkip : Rx.Count);
            Rx.RemoveRange(0, k);
            RxSkip -= k;
            return RxSkip == 0;
        }

        /// (_on_publish) kept: the relay's stored copy of a retained message, handed over for a new SUBSCRIBE
        /// (false: its sender published it just now).
        internal void OnPublish(string topic, byte[] payload, bool kept = false)
        {
            publishTap?.Invoke(topic, payload, kept);
            if (topic.StartsWith(ROOT + "/p/", StringComparison.Ordinal))
            {
                OnCard(topic, payload);
                return;
            }
            if (topic.StartsWith(ROOT + "/rm/", StringComparison.Ordinal))      // a public room's card (scripts/net_rooms.gd)
            {
                OnRoomCard(topic.Substring((ROOT + "/rm/").Length), payload, kept);
                return;
            }
            if (topic.StartsWith(ROOT + "/mm/g", StringComparison.Ordinal))
                return;     // (if not _mm.is_empty() and topic == _mm_topic(): _on_gseek(payload): gseek's matchmaking is not ported, OWNER CHANGE)
            if (topic.StartsWith(ROOT + "/gc/", StringComparison.Ordinal))
            {
                if (codeTopic != "" && topic == codeTopic)
                {
                    if (GodotJson.ParseString(GStr.FromUtf8(payload)) is GDict ca)
                        OnCodeAsk(ca);
                }
                return;
            }
            if (topic == SEEK_TOPIC || topic.StartsWith(ROOT + "/mm/t", StringComparison.Ordinal))
                return;     // (if topic == _seek_topic(): _on_seek(payload): QUICK MATCH's search is not ported, OWNER CHANGE)
            if (topic.StartsWith(ROOT + "/fm/" + MyId + "/", StringComparison.Ordinal))
            {
                if (payload.Length > 0)
                {
                    if (GodotJson.ParseString(GStr.FromUtf8(payload)) is GDict m)
                        OnFriendChat(Slice(topic, 4), m);
                }
                return;
            }
            if (topic.StartsWith(ROOT + "/fr/" + MyId + "/", StringComparison.Ordinal)
                || topic.StartsWith(ROOT + "/fa/" + MyId + "/", StringComparison.Ordinal))
            {
                if (payload.Length > 0)
                {
                    if (GodotJson.ParseString(GStr.FromUtf8(payload)) is GDict w)
                        OnWaiting(Slice(topic, 2) == "fr", Slice(topic, 4), w);
                }
                return;
            }
            if (topic == ROOT + "/lobby" || topic == ROOT + "/u/" + MyId)
            {
                // Any player can publish there: a lobby announcement needs its "id", an inbox message its "from".
                if (!GodotJson.TryParse(GStr.FromUtf8(payload), out object data, out _, out _) || !(data is GDict d))
                    return;
                if (topic == ROOT + "/lobby")
                {
                    if (d.Get("id") is string)
                        OnLobby(d);
                }
                else if (d.Get("from") is string)
                    OnInbox(d);
            }
            else if (Room != "" && topic == ROOT + "/r/" + Room)
            {
                // (_on_room(payload): the match room's own traffic is not ported, OWNER CHANGE; only the match server's
                // room code an accepted challenge's phone waits for: Cloud.MatchCodes.cs)
                OnMatchRoomCode(payload);
                if (InMatchTalk())
                    OnRoom(payload);                  // [sp-talk] a match's talk room (Cloud.MatchTalk.cs)
            }
            else if (!Grp.IsEmpty() && topic == ROOT + "/g/" + GV.Str(Grp["gid"]))
                OnGroup(payload);
            else if (GvTopic != "" && topic == GvTopic)
                OnGroupVoice(payload);
            else if (RoomCode != "" && topic == ROOT + "/c/" + RoomCode)
            {
                if (GodotJson.ParseString(GStr.FromUtf8(payload)) is GDict a)
                    OnRoomAsk(a);
            }
            else if (RoomCode == "" && AwayCode() != "" && topic == ROOT + "/c/" + AwayCode())
            {
                if (GodotJson.ParseString(GStr.FromUtf8(payload)) is GDict w)
                    OnRoomAskAway(w);
            }
        }

        /// PackedByteArray.slice(begin, end) for 0 <= begin, end: both clamped to the size, empty when begin is past
        /// end (Godot's Vector::slice).
        static byte[] Slice(byte[] b, int begin, int end)
        {
            int s = b.Length;
            int from = begin < s ? begin : s;
            int to = end < s ? end : s;
            if (from >= to)
                return Array.Empty<byte>();
            var output = new byte[to - from];
            Buffer.BlockCopy(b, from, output, 0, output.Length);
            return output;
        }

        /// String.get_slice("/", n) (n >= 0): the n-th piece of the text split at "/"; the whole text when it has
        /// no "/", "" past its last piece (Godot's String::get_slice). [C#: "/" is one UTF-16 unit and never half
        /// of a surrogate pair, so UTF-16 positions cut where Godot's code points do.]
        internal static string Slice(string s, int n)
        {
            if (string.IsNullOrEmpty(s) || n < 0)
                return "";
            if (s.IndexOf('/') < 0)
                return s;
            int from = 0;
            for (int i = 0; ; i++)
            {
                int pos = s.IndexOf('/', from);
                if (pos < 0)
                    pos = s.Length;
                if (i == n)
                    return s.Substring(from, pos - from);
                if (pos == s.Length)
                    return "";
                from = pos + 1;
            }
        }
    }
}
