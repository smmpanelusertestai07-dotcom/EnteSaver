// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/MemRelay.cs (NUnit; dotnet and Unity).
// A relay in memory for phones that talk through it (CloudRoomFlowTests): each phone is a whole Cloud on its own
// GameState and FakeWebSocketPeer, all on one clock, run frame by frame. What a phone sends goes to the relay as the
// frame ends, and what the relay sends arrives for the phones' next frames, as MQTT 3.1.1 has it and the game's relay
// does: a CONNACK 0 for each CONNECT, a PINGRESP for each PINGREQ, a SUBACK / UNSUBACK for each SUBSCRIBE /
// UNSUBSCRIBE (the filters "+" and "#"), every PUBLISH to each phone with a filter for its topic (its sender too),
// the last retained message of a topic kept (an empty one deletes it) and handed to a new SUBSCRIBE. The relay's own
// rules (who may publish where, its rates) are the relay lane's checks (CloudMqttNodeTests): not here. A phone can be
// stopped (its frames do not run: the app killed or the phone away) and its link cut; its player can go to another app and
// come back (Leave, Return), with a relay that ends a silent line (SilentS), links that open by themselves (Opens) and a wall
// clock of its own (Phone.WallS).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    internal sealed class MemRelay
    {
        internal readonly FakeClock Clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
        internal readonly List<Phone> Phones = new List<Phone>();
        readonly Dictionary<string, byte[]> kept = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        readonly long ticks0;
        readonly long unix0;
        /// Called before each phone's frame (null: nothing): a test whose phones have screens of their own makes that
        /// phone's services the game's here (one process, one game's services, more than one phone).
        internal Action<Phone> Turn;

        /// The line of a phone that has not run for this long is ended, s (0: never): an app in the background says nothing, not
        /// even that it is there. What had come for it and was not read is gone with the line, as on a phone.
        internal double SilentS;

        /// A link that a phone asks for is open with its next frame (false: the test opens it).
        internal bool Opens;

        internal MemRelay()
        {
            ticks0 = Clock.TicksUs;
            unix0 = Clock.UnixMs;
        }

        /// One phone on the relay: its Cloud, GameState and link, the filters the relay holds for it and what the
        /// relay handed it (topic, payload), in order.
        internal sealed class Phone
        {
            internal readonly string Name;
            internal readonly FakeNetFactory Net = new FakeNetFactory();
            internal readonly MemoryFileStore Files = new MemoryFileStore();
            internal readonly RecordingLog Log = new RecordingLog();
            internal readonly GameState Game;
            internal readonly Cloud C;
            internal readonly List<string> Filters = new List<string>();
            internal readonly List<(string topic, byte[] payload)> Heard = new List<(string, byte[])>();
            internal readonly List<(string topic, byte[] payload, bool retain)> Said = new List<(string, byte[], bool)>();
            internal bool Stopped;              // its frames do not run (the app is away)
            internal int Seen;                  // its WebSocket messages the relay has read
            internal double WallS;              // how far its own wall clock is off (its player set it), s
            internal long RanMs;                // the tick time of its last frame

            internal Phone(string name, int key, string profileName, FakeClock clock)
            {
                Name = name;
                Game = new GameState(Files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, Log), Log);
                Game.LoadAll();
                if (profileName != null)
                    Game.Profile["name"] = profileName;
                C = new Cloud(Net, clock, Files, Game, new FakeServerLink { HelloOk = true }, Log);
                C.randf = () => 0.5;
                if (key != NO_KEY)
                    C.UseKey(key > 0 ? RelayGolden.Key(key) : GCrypto.GenerateRsa(2048));
            }

            internal string Id => C.MyId;

            /// Its link now (the last socket its Cloud made; null before StartLobby).
            internal FakeWebSocketPeer Ws => Net.Last;

            /// What it published on `topic` (as the relay read it), each payload as JSON reads it.
            internal List<GDict> SaidOn(string topic)
            {
                var found = new List<GDict>();
                foreach ((string t, byte[] payload, bool _) in Said)
                {
                    if (t == topic)
                        found.Add(GodotJson.ParseString(GStr.FromUtf8(payload)) as GDict ?? new GDict());
                }
                return found;
            }

            /// What the relay handed it on `topic`, each payload as JSON reads it.
            internal List<GDict> HeardOn(string topic)
            {
                var found = new List<GDict>();
                foreach ((string t, byte[] payload) in Heard)
                {
                    if (t == topic)
                        found.Add(GodotJson.ParseString(GStr.FromUtf8(payload)) as GDict ?? new GDict());
                }
                return found;
            }
        }

        /// A phone the game was just put on: no key yet (its Cloud makes one when it is asked: PrepareIdentity).
        internal const int NO_KEY = -1;

        /// A phone with the golden key `key` (0: a key made for it, as a phone makes its own; it takes a second; NO_KEY:
        /// none) and the player's name (null: as a new install has it).
        internal Phone Add(string name, int key, string profileName)
        {
            var p = new Phone(name, key, profileName, Clock);
            Phones.Add(p);
            return p;
        }

        /// Every phone's lobby starts (start_lobby: the server's hello answered, so its link opens at once), its link
        /// opens and the relay takes it: frames until all are online, what each one listens to asked for.
        internal void Online()
        {
            foreach (Phone p in Phones)
            {
                p.C.StartLobby();
                p.Ws.State = WsState.Open;
            }
            Until(() => Phones.TrueForAll(p => p.C.Connected), 0.016, 60);
            Run(0.5);
        }

        /// One frame: the clock moves on by delta (the wall clock with it, on whole ms), each phone that runs has its
        /// _process(delta), and the relay takes what it sent.
        internal void Frame(double delta = 0.016)
        {
            Clock.TicksUs += (long)Math.Round(delta * 1000000.0);
            foreach (Phone p in Phones)
            {
                if (p.Stopped)
                {
                    if (SilentS > 0.0 && p.Ws?.State == WsState.Open && Clock.TicksMs - p.RanMs >= SilentS * 1000.0)
                        Cut(p);
                    continue;
                }
                p.RanMs = Clock.TicksMs;
                Hold(p);
                if (Opens && p.Ws?.State == WsState.Connecting)
                    p.Ws.State = WsState.Open;
                p.C.Process(delta);
                Carry(p);
            }
            SetWall(0.0);
        }

        /// The wall clock as it goes (ticks0 was unix0), `off` seconds from it.
        void SetWall(double off) => Clock.UnixTime = (unix0 + (Clock.TicksUs - ticks0) / 1000) / 1000.0 + off;

        /// `p` is the phone at work: its screens' services, its wall clock.
        void Hold(Phone p)
        {
            SetWall(p.WallS);
            Turn?.Invoke(p);
        }

        /// The player of `p` goes to another app: the game hears it (PauseChanged), what it says in that moment goes out, and
        /// from then on its frames do not run.
        internal void Leave(Phone p)
        {
            Hold(p);
            p.RanMs = Clock.TicksMs;
            p.C.PauseChanged(true);
            Carry(p);
            p.Stopped = true;
            SetWall(0.0);
        }

        /// The player of `p` is back in the game: its frames run again.
        internal void Return(Phone p)
        {
            Hold(p);
            p.Stopped = false;
            p.C.PauseChanged(false);
            SetWall(0.0);
        }

        /// Frames of `delta` for `seconds`.
        internal void Run(double seconds, double delta = 0.016)
        {
            int n = (int)Math.Ceiling(seconds / delta);
            for (int i = 0; i < n; i++)
                Frame(delta);
        }

        /// Frames of `delta` until `done`, at most `most` of them (the test fails past that); how many it took.
        internal int Until(Func<bool> done, double delta, int most)
        {
            for (int n = 1; n <= most; n++)
            {
                Frame(delta);
                if (done())
                    return n;
            }
            Assert.Fail("not after " + most.ToString(CultureInfo.InvariantCulture) + " frames of "
                + delta.ToString(CultureInfo.InvariantCulture) + " s");
            return -1;
        }

        /// The relay cuts a phone's link (the network went away): it hears nothing more on it.
        internal void Cut(Phone p)
        {
            p.Filters.Clear();
            p.Ws?.ClosedBy(-1);
        }

        void Carry(Phone p)
        {
            FakeWebSocketPeer ws = p.Ws;
            if (ws == null)
                return;
            if (p.Seen > ws.Sent.Count)
                p.Seen = 0;                     // (a new socket: its messages from the first)
            for (; p.Seen < ws.Sent.Count; p.Seen++)
            {
                foreach (byte[] packet in Mqtt.Split(ws.Sent[p.Seen]))
                    Take(p, ws, packet);
            }
        }

        void Take(Phone p, FakeWebSocketPeer ws, byte[] packet)
        {
            switch (packet[0] & 0xF0)
            {
                case 0x10:                      // CONNECT: taken
                    p.Filters.Clear();
                    ws.Arrive(RelayLimits.ConnackOk);
                    break;
                case 0xC0:                      // PINGREQ
                    ws.Arrive(RelayLimits.Pingresp);
                    break;
                case 0x80:                      // SUBSCRIBE: its filters, then what is kept for them
                {
                    int o = Body(packet);
                    int pid = (packet[o] << 8) | packet[o + 1];
                    o += 2;
                    var added = new List<string>();
                    while (o < packet.Length)
                    {
                        string filter = Text(packet, ref o);
                        o += 1;                 // (the QoS asked for)
                        if (!p.Filters.Contains(filter))
                            p.Filters.Add(filter);
                        added.Add(filter);
                    }
                    var ack = new List<byte> { 0x90, (byte)(2 + added.Count), (byte)(pid >> 8), (byte)(pid & 0xFF) };
                    foreach (string _ in added)
                        ack.Add(0x00);
                    ws.Arrive(ack.ToArray());
                    foreach (KeyValuePair<string, byte[]> k in kept)
                    {
                        foreach (string filter in added)
                        {
                            if (Matches(filter, k.Key))
                            {
                                Hand(p, ws, k.Key, k.Value, true);
                                break;
                            }
                        }
                    }
                    break;
                }
                case 0xA0:                      // UNSUBSCRIBE
                {
                    int o = Body(packet);
                    int pid = (packet[o] << 8) | packet[o + 1];
                    o += 2;
                    while (o < packet.Length)
                        p.Filters.Remove(Text(packet, ref o));
                    ws.Arrive(new byte[] { 0xB0, 0x02, (byte)(pid >> 8), (byte)(pid & 0xFF) });
                    break;
                }
                case 0x30:                      // PUBLISH: to every phone listening (its sender too), kept if retained
                {
                    if (!LobbyPhone.ReadPublish(packet, out string topic, out byte[] payload))
                        break;
                    bool retain = (packet[0] & 0x01) != 0;
                    p.Said.Add((topic, payload, retain));
                    if (retain)
                    {
                        if (payload.Length == 0)
                            kept.Remove(topic);
                        else
                            kept[topic] = payload;
                    }
                    foreach (Phone to in Phones)
                    {
                        FakeWebSocketPeer tws = to.Ws;
                        if (tws == null || tws.State != WsState.Open)
                            continue;
                        foreach (string filter in to.Filters)
                        {
                            if (Matches(filter, topic))
                            {
                                Hand(to, tws, topic, payload, false);
                                break;
                            }
                        }
                    }
                    break;
                }
                case 0xE0:                      // DISCONNECT
                    p.Filters.Clear();
                    break;
            }
        }

        static void Hand(Phone to, FakeWebSocketPeer ws, string topic, byte[] payload, bool isKept)
        {
            to.Heard.Add((topic, payload));
            ws.Arrive(RelayLimits.Publish(topic, payload, isKept));
        }

        /// MQTT 3.1.1's topic filter match: "+" one level, "#" (last) this level and every one under it.
        internal static bool Matches(string filter, string topic)
        {
            string[] f = filter.Split('/');
            string[] t = topic.Split('/');
            for (int i = 0; i < f.Length; i++)
            {
                if (f[i] == "#")
                    return true;
                if (i >= t.Length)
                    return false;
                if (f[i] != "+" && f[i] != t[i])
                    return false;
            }
            return f.Length == t.Length;
        }

        /// Where a packet's variable header starts (after its first byte and its length).
        static int Body(byte[] p)
        {
            int i = 1;
            while ((p[i++] & 0x80) != 0)
            {
            }
            return i;
        }

        static string Text(byte[] p, ref int o)
        {
            int n = (p[o] << 8) | p[o + 1];
            string s = Encoding.UTF8.GetString(p, o + 2, n);
            o += 2 + n;
            return s;
        }
    }
}
