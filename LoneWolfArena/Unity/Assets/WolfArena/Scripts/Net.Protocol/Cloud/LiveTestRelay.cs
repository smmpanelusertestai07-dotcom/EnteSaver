// sp-release: Assets/WolfArena/Scripts/Net.Protocol/Cloud/LiveTestRelay.cs, assembly WolfArena.Net.Protocol (engine-free).
// THE LIVE-TEST BUILD'S RELAY (plan S28; the Server assembly's LiveTestBuild holds that build's other rules). Not in Godot
// (Tools/ported_from/unity_only.txt). The one marked test APK (ServerConfig.LiveTest) is to log in to the live relay
// (Cloud.RELAY_URL) so that its test phones can play each other: the match server's room code of an accepted challenge
// (DUEL 1 VS 1) and of a group's DUEL or own match goes from phone to phone over the relay (Cloud.MatchCodes.cs).
// These rules are for THE LIVE RELAY GATE in that build alone (LiveRelayGate, Cloud.Connection.cs), to hold every link
// it opens. NOT WIRED: nothing uses this file yet. NetHost.MakeCloud builds the gate with ServerConfig.LiveWrites alone,
// which stays false in the live-test build too, so that build's gate opens no link to the live relay. The rules:
//   - a link opens only while this phone's account (the Cloud's MyId) is one of the build's test accounts
//     (LiveTestBuild.Accounts), and its CONNECT goes only with such an account as its user name: else nothing is sent
//     and the link closes, so the Cloud stays offline;
//   - A LOBBY OF ITS OWN: the lobby's announces go to TEST_LOBBY and are heard from there. The Cloud still says and
//     hears LOBBY (the gate turns the one topic into the other both ways), so a player's game never lists a test phone
//     and a test phone never lists a player (only a player its lobby lists can be challenged: Cloud.ChallengeTarget);
//   - what it says (Outgoing): an inbox message (u/<to>) or a friend letter (fr, fa, fm/<to>/<me>) only to a test
//     account; in a challenge's sealed match room (r/) and a group's (g/: only its members hold the keys); an ask for a
//     group or room code (gc/, c/: only the phone that holds that code reads it, and its answer comes back through the
//     inbox); the delete of a stored letter or card of its own. Nothing else: no player card in the public directory
//     (p/), no public room card (rm/), nothing of the quick match (mm/), nothing kept on the relay but letters to test
//     accounts;
//   - what it hears (Incoming): from test accounts only (an inbox message's or an ask's "from", a lobby announce's
//     "id", a letter's sender, a card's owner); the sealed rooms as they come; nothing of the players' lobby or the
//     quick match.
// So a test phone and a player's phone never meet: nothing one says reaches the other's screens, and no match's code
// goes between them. The gate reads every packet whole (MQTT 3.1.1 as Cloud.Mqtt.cs makes them and the relay's mqtt.js
// reads them; what the relay sends is put together again across WebSocket messages, as Cloud.Parse does); a message
// it cannot read goes nowhere. Each kind of refusal is said once in the log.
// Tests: none in the tree yet (no Tests/Net.Protocol/Relay/LiveTestRelayTests.cs).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// <summary>The live-test build's relay rules (the file's head); a Link for each WebSocket the gate makes.</summary>
    public sealed class LiveTestRelay
    {
        /// <summary>The lobby's topic as the Cloud says and hears it (cloud.gd's).</summary>
        public const string LOBBY = Cloud.ROOT + "/lobby";

        /// <summary>The live-test builds' own lobby on the relay: a topic class anyone may say and hear and the relay
        /// never keeps (server/relay/src/mqtt.js maySubscribe, mayPublish), which no player's game listens to.</summary>
        public const string TEST_LOBBY = Cloud.ROOT + "/livetest/lobby";

        const string LINE = "[LoneWolf] relay (live-test build): ";

        readonly Func<string, bool> isTestAccount;
        readonly Func<string> account;
        readonly ILog log;
        readonly HashSet<string> said = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>isTestAccount: LiveTestBuild.IsTestAccount; account: this phone's account (the Cloud's MyId, "" none
        /// yet); log: the refusals' lines.</summary>
        public LiveTestRelay(Func<string, bool> isTestAccount, Func<string> account, ILog log)
        {
            this.isTestAccount = isTestAccount ?? throw new ArgumentNullException(nameof(isTestAccount));
            this.account = account ?? throw new ArgumentNullException(nameof(account));
            this.log = log;
        }

        /// <summary>Whether `id` is one of the build's test accounts.</summary>
        public bool IsTestAccount(string id) => !string.IsNullOrEmpty(id) && isTestAccount(id);

        /// <summary>Whether this phone may log in to a relay now: its account is one of the build's test accounts.</summary>
        public bool AccountMayLogIn() => IsTestAccount(account());

        /// <summary>Whether the gate may open a WebSocket to `url`: the live relay (Cloud.RELAY_URL) or a test relay
        /// (LiveRelayGate.IsTestRelay), and only while AccountMayLogIn.</summary>
        public bool MayOpen(string url) => (url == Cloud.RELAY_URL || LiveRelayGate.IsTestRelay(url)) && AccountMayLogIn();

        /// <summary>
        /// The topic a PUBLISH of this phone's goes to ("" it is not sent): `topic` as the Cloud says it, retained or
        /// not, its payload empty or not (a retained empty one deletes what the relay keeps there), `me` the account
        /// its link signed in as. The lobby goes to TEST_LOBBY; the rest goes as it is or not at all (the file's head).
        /// </summary>
        public string Outgoing(string topic, bool retain, bool empty, string me)
        {
            if (topic == LOBBY)
                return retain ? "" : TEST_LOBBY;
            string[] s = Levels(topic);
            if (s == null || !IsTestAccount(me))
                return "";
            bool delete = retain && empty;
            switch (s[0])
            {
                case "u":                                   // u/<to>: an inbox message
                    return !retain && s.Length == 2 && IsTestAccount(s[1]) ? topic : "";
                case "fr":                                  // fr|fa|fm/<to>/<from>: a letter the relay keeps for <to>
                case "fa":
                case "fm":
                    if (s.Length != 3)
                        return "";
                    if (delete)
                        return s[1] == me || s[2] == me ? topic : "";
                    return s[2] == me && IsTestAccount(s[1]) ? topic : "";
                case "r":                                   // r/<room>: a challenge's sealed match room
                case "gc":                                  // gc/<2 digits>: an ask for a group code
                case "c":                                   // c/<code>: an ask for a room code
                    return !retain && s.Length == 2 ? topic : "";
                case "g":                                   // g/<gid>, g/<gid>/v: a group's sealed room and its voice
                    return !retain && (s.Length == 2 || (s.Length == 3 && s[2] == "v")) ? topic : "";
                case "p":                                   // p/<me>, rm/<me>: only the delete of its own card
                case "rm":
                    return delete && s.Length == 2 && s[1] == me ? topic : "";
                default:                                    // mm/ (the quick match) and anything else
                    return "";
            }
        }

        /// <summary>
        /// The topic the Cloud hears a PUBLISH from the relay on ("" it is not heard): `topic` as the relay sent it, with
        /// its payload. TEST_LOBBY's announces are heard as LOBBY's; only what comes from a test account is heard, and
        /// the sealed rooms as they come (the file's head).
        /// </summary>
        public string Incoming(string topic, byte[] payload)
        {
            if (topic == TEST_LOBBY)
                return FromTestAccount(payload, "id") ? LOBBY : "";
            string[] s = Levels(topic);
            if (s == null)
                return "";
            switch (s[0])
            {
                case "u":                                   // an inbox message, an ask for a code: its "from"
                case "gc":
                case "c":
                    return s.Length == 2 && FromTestAccount(payload, "from") ? topic : "";
                case "fr":                                  // <class>/<me>/<from>: a letter, by its sender
                case "fa":
                case "fm":
                    return s.Length == 3 && IsTestAccount(s[2]) ? topic : "";
                case "p":                                   // p/<id>, rm/<id>: a card, by its owner
                case "rm":
                    return s.Length == 2 && IsTestAccount(s[1]) ? topic : "";
                case "r":                                   // the sealed rooms, as they come
                case "g":
                    return topic;
                default:                                    // the players' lobby, mm/, anything else
                    return "";
            }
        }

        /// <summary>A new WebSocket's packets through the rules (the gate makes one for each).</summary>
        public Link NewLink() => new Link(this);

        /// <summary>The gate refused to open a link (MayOpen): said once in the log.</summary>
        internal void SayRefused() =>
            Say("open", "this phone's account is not one of the build's test accounts: no login to the relay (" + Cloud.RELAY_URL
                        + "), its link is taken as one that cannot open");

        void Say(string kind, string line)
        {
            if (said.Add(kind))
                log?.Print(LINE + line);
        }

        bool FromTestAccount(byte[] payload, string key)
        {
            if (payload == null || payload.Length == 0)
                return false;
            if (!GodotJson.TryParse(GStr.FromUtf8(payload), out object data, out _, out _) || !(data is GDict d))
                return false;
            return d.Get(key) is string id && IsTestAccount(id);
        }

        // the levels of a topic after ROOT ("lonewolfarena/v1/u/<id>": "u", "<id>"); null for one not under ROOT or with
        // an empty level
        static string[] Levels(string topic)
        {
            if (topic == null || !topic.StartsWith(Cloud.ROOT + "/", StringComparison.Ordinal))
                return null;
            string[] s = topic.Substring(Cloud.ROOT.Length + 1).Split('/');
            foreach (string level in s)
            {
                if (level.Length == 0)
                    return null;
            }
            return s;
        }

        // the class of a topic for the log: its first level after ROOT, or "another root"
        static string ClassOf(string topic)
        {
            string[] s = Levels(topic);
            return s != null ? s[0] : "another root";
        }

        /// <summary>
        /// One WebSocket's packets through the rules: what goes to the relay (Outbound: the gate's Send) and what the
        /// Cloud hears of what the relay sends (Inbound: the gate's GetPacket).
        /// </summary>
        public sealed class Link
        {
            readonly LiveTestRelay rules;
            readonly List<byte> rx = new List<byte>();
            long skip;

            internal Link(LiveTestRelay rules) => this.rules = rules;

            /// <summary>The account its CONNECT signed in as ("" before one went).</summary>
            public string Me { get; private set; } = "";

            /// <summary>Its CONNECT was not one of a test account: nothing more goes out on it, and the gate closes it.</summary>
            public bool Refused { get; private set; }

            /// <summary>
            /// The message as it goes to the relay: its packets that the rules let through, in their order, the lobby's
            /// topic and filter turned into TEST_LOBBY; empty: nothing goes. A CONNECT goes first, once, and only as a
            /// test account (else Refused); before it nothing goes. A message the rules cannot read whole goes nowhere.
            /// </summary>
            public byte[] Outbound(byte[] message)
            {
                if (Refused || message == null || message.Length == 0)
                    return Array.Empty<byte>();
                var output = new List<byte>(message.Length);
                int at = 0;
                while (at < message.Length)
                {
                    if (Header(message, at, out long length, out int start) <= 0 || length > message.Length - at - start)
                    {
                        rules.Say("unreadable out", "a message it could not read whole is not sent");
                        return Array.Empty<byte>();
                    }
                    int end = at + start + (int)length;
                    byte[] kept = OutPacket(Slice(message, at, end), start);
                    at = end;
                    if (Refused)
                        return Array.Empty<byte>();
                    if (kept != null)
                        output.AddRange(kept);
                }
                return output.ToArray();
            }

            /// <summary>
            /// What the Cloud hears of a message from the relay: the packets that came whole so far (a part of one waits
            /// here for the rest, as Cloud.Parse waits), each PUBLISH only as the rules let it through (TEST_LOBBY's as
            /// LOBBY's), any other packet (CONNACK, SUBACK, UNSUBACK, PINGRESP) as it came. A packet longer than
            /// Cloud.MAX_PACKET_IN is dropped as its bytes come (Cloud.Parse drops it too); a length that does not end
            /// within 4 bytes drops everything that came.
            /// </summary>
            public byte[] Inbound(byte[] message)
            {
                if (message == null || message.Length == 0)
                    return Array.Empty<byte>();
                int from = 0;
                if (skip > 0)
                {
                    from = (int)Math.Min(skip, message.Length);
                    skip -= from;
                }
                for (int i = from; i < message.Length; i++)
                    rx.Add(message[i]);
                var output = new List<byte>();
                while (rx.Count >= 2)
                {
                    int whole = Header(rx, 0, out long length, out int start);
                    if (whole < 0)
                    {
                        rx.Clear();
                        rules.Say("unreadable in", "what the relay sent could not be read: dropped");
                        break;
                    }
                    if (whole == 0)
                        break;
                    if (length > Cloud.MAX_PACKET_IN)
                    {
                        long all = start + length;
                        int now = (int)Math.Min(all, rx.Count);
                        rx.RemoveRange(0, now);
                        skip = all - now;
                        continue;
                    }
                    if (rx.Count < start + length)
                        break;
                    byte[] packet = rx.GetRange(0, start + (int)length).ToArray();
                    rx.RemoveRange(0, packet.Length);
                    byte[] kept = InPacket(packet, start);
                    if (kept != null)
                        output.AddRange(kept);
                }
                return output.ToArray();
            }

            // one whole packet of this phone's as it goes (null: not at all); `start`: where its rest begins
            byte[] OutPacket(byte[] p, int start)
            {
                switch (p[0] & 0xF0)
                {
                    case 0x10:                                  // CONNECT: once, as a test account
                    {
                        if (Me != "")
                            return null;                        // (a second one: the relay would close the link)
                        string user = ConnectUser(p, start);
                        if (!rules.IsTestAccount(user))
                        {
                            Refused = true;
                            rules.Say("connect", "a login as an account that is not one of the build's test accounts is not "
                                                 + "sent, and the link closes");
                            return null;
                        }
                        Me = user;
                        return p;
                    }
                    case 0x30:                                  // PUBLISH: as Outgoing says
                    {
                        if (Me == "" || !ReadPublish(p, start, out string topic, out int topicEnd, out int payloadAt))
                            return null;
                        string to = rules.Outgoing(topic, (p[0] & 0x01) != 0, payloadAt == p.Length, Me);
                        if (to == "")
                        {
                            rules.Say("out " + ClassOf(topic), "nothing is said on " + ClassOf(topic)
                                + "/ but to the build's own test accounts, its sealed rooms and the asks for a code");
                            return null;
                        }
                        return to == topic ? p : WithTopic(p, topicEnd, to);
                    }
                    case 0x80:                                  // SUBSCRIBE, UNSUBSCRIBE: the lobby's filter is TEST_LOBBY
                    case 0xA0:
                        return Me == "" ? null : WithFilters(p, start, (p[0] & 0xF0) == 0x80);
                    case 0xC0:                                  // PINGREQ, DISCONNECT
                    case 0xE0:
                        return p;
                    default:
                        return null;
                }
            }

            // one whole packet from the relay as the Cloud hears it (null: not at all)
            byte[] InPacket(byte[] p, int start)
            {
                if ((p[0] & 0xF0) != 0x30)
                    return p;
                if (!ReadPublish(p, start, out string topic, out int topicEnd, out int payloadAt))
                    return null;
                string heard = rules.Incoming(topic, Slice(p, payloadAt, p.Length));
                if (heard == "")
                {
                    rules.Say("in " + ClassOf(topic), "nothing on " + ClassOf(topic)
                        + "/ is heard but from the build's own test accounts and in its sealed rooms");
                    return null;
                }
                return heard == topic ? p : WithTopic(p, topicEnd, heard);
            }

            // 1: a whole fixed header at `at` (`length`: the rest's, which starts `start` bytes after `at`); 0: not
            // whole yet; -1: a length that does not end within 4 bytes (malformed)
            static int Header(IList<byte> b, int at, out long length, out int start)
            {
                length = 0;
                start = 0;
                long mult = 1;
                for (int i = at + 1; i < b.Count && i <= at + 4; i++)
                {
                    int x = b[i];
                    length += (x & 0x7F) * mult;
                    mult *= 128;
                    if ((x & 0x80) == 0)
                    {
                        start = i + 1 - at;
                        return 1;
                    }
                }
                return b.Count > at + 4 ? -1 : 0;
            }

            // an MQTT string at `at` (its 2-byte length, high first, then its UTF-8), `at` moved past it
            static bool ReadStr(byte[] p, ref int at, out string s)
            {
                s = "";
                if (at + 2 > p.Length)
                    return false;
                int n = (p[at] << 8) | p[at + 1];
                if (at + 2 + n > p.Length)
                    return false;
                s = GStr.FromUtf8(Slice(p, at + 2, at + 2 + n));
                at += 2 + n;
                return true;
            }

            // a CONNECT's user name ("" none or unreadable): after the protocol's name, its level, flags and keep-alive
            // and the client id, when the flags say there is one (MQTT 3.1.1, 3.1)
            static string ConnectUser(byte[] p, int start)
            {
                int at = start;
                if (!ReadStr(p, ref at, out _) || at + 4 > p.Length)
                    return "";
                int flags = p[at + 1];
                at += 4;
                if (!ReadStr(p, ref at, out _) || (flags & 0x80) == 0)
                    return "";
                return ReadStr(p, ref at, out string user) ? user : "";
            }

            // a PUBLISH's topic, where it ends and where its payload starts (after a packet id when its QoS has one)
            static bool ReadPublish(byte[] p, int start, out string topic, out int topicEnd, out int payloadAt)
            {
                int at = start;
                topicEnd = 0;
                payloadAt = 0;
                if (!ReadStr(p, ref at, out topic))
                    return false;
                topicEnd = at;
                payloadAt = at + ((p[0] & 0x06) != 0 ? 2 : 0);
                return payloadAt <= p.Length;
            }

            // the PUBLISH `p` on `topic`: its first byte, the topic, then all that followed the old one
            static byte[] WithTopic(byte[] p, int topicEnd, string topic)
            {
                byte[] t = Cloud.Str(topic);
                var body = new byte[t.Length + p.Length - topicEnd];
                Buffer.BlockCopy(t, 0, body, 0, t.Length);
                Buffer.BlockCopy(p, topicEnd, body, t.Length, p.Length - topicEnd);
                return Cloud.Packet(p[0], body);
            }

            // a SUBSCRIBE (each filter and its QoS) or UNSUBSCRIBE (each filter) with LOBBY's filter as TEST_LOBBY
            // (null: unreadable)
            static byte[] WithFilters(byte[] p, int start, bool subscribe)
            {
                if (start + 2 > p.Length)
                    return null;
                var body = new List<byte>(p.Length + 16) { p[start], p[start + 1] };     // the packet id
                int at = start + 2;
                bool changed = false;
                while (at < p.Length)
                {
                    if (!ReadStr(p, ref at, out string filter))
                        return null;
                    string sent = filter == LOBBY ? TEST_LOBBY : filter;
                    changed |= sent != filter;
                    body.AddRange(Cloud.Str(sent));
                    if (subscribe)
                    {
                        if (at >= p.Length)
                            return null;
                        body.Add(p[at]);                        // the QoS asked for
                        at++;
                    }
                }
                return changed ? Cloud.Packet(p[0], body.ToArray()) : p;
            }

            static byte[] Slice(byte[] b, int from, int to)
            {
                var s = new byte[to - from];
                Buffer.BlockCopy(b, from, s, 0, s.Length);
                return s;
            }
        }
    }
}
