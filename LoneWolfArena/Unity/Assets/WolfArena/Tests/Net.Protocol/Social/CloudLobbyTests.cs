// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudLobbyTests.cs (NUnit; dotnet and Unity).
// STEP 2a, Cloud.Lobby.cs (cloud.gd 1623-2019 and the inbox's budgets 5330-5398 at the pin 19eeff1), held to the
// Godot tests of the lobby: tests/relay_unit.gd _presence and _junk_senders (its inbox half), net_security_unit.gd
// _lobby_announce, _older_builds (its announce half), _floods and _inbox_classes (their budget halves), and
// group_lobby_unit.gd _presence (its Cloud half); the friend-request halves of _older_builds and _inbox_classes came
// with STEP 2c (Cloud.Cards.cs: the signed requests), what they do through the challenge (invite, answer, the
// challenge shown or declined) with STEP 2d (Cloud.QuickMatch.cs). What they do through rooms, groups and the GROUP
// CODE (STEP 3) and the lobby's screens (LobbyDialogs.quit_steps, LobbyFriends.presence_tag, LobbyTeam.invite_rows:
// STEP 4) comes with those steps. The
// phones are Godot's test keys 1 to 3 (RelayGolden.Key: the GDScript makes keys for its phones), each
// with its own GameState, on the clock they share, "connected" on an open FakeWebSocketPeer with no relay behind it:
// what a phone publishes waits in its queue (or went on the wire), and LobbyPhone reads it back. Not
// [Category("Golden")]: the keys are only the phones' identities, no value is checked against a golden.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    /// A phone in the lobby as the Godot tests make one (relay_unit.gd's Spy, net_security_unit.gd's _phone).
    internal sealed class LobbyPhone
    {
        internal readonly MemoryFileStore Files;
        internal readonly RecordingLog Log = new RecordingLog();
        internal readonly FakeWebSocketPeer Ws = new FakeWebSocketPeer { State = WsState.Open };
        internal readonly GameState Game;
        internal readonly Cloud C;

        /// Golden test key `key` (1 to 3), on `clock`; lobby: _want_lobby (relay_unit.gd's phones; the security
        /// cases' are only connected). saves (the default): its GameState has a Guard and starts as the game's does
        /// (game.gd _ready's loads: LoadAll) over no files: a new install's settings and profile, writable as on a
        /// first run, so Game.save_profile() writes user://profile.json into the phone's own MemoryFileStore (Godot's
        /// tests run with Game.autotest, which writes nothing, over a profile that is never read-only; the
        /// Cloud.Friends tests also check that what must survive a restart is saved). A test with files to read
        /// calls LoadAll again over them, as CloudTeamsTests.ATeamInviteCarriesOnlyWhatTheProfileMayShare does.
        /// saves false: no Guard and no LoadAll, so the profile stays read-only (GameState fails closed), which Cloud
        /// takes for the carry-over window (Cloud.Friends.cs's top: friend requests are neither made nor answered,
        /// nor taken off the relay). restartOn: the app started again on another phone's files (the same key, the
        /// same Guard): its GameState reads them as the game does at start (LoadAll), the profile writable or
        /// read-only as they make it.
        internal LobbyPhone(FakeClock clock, int key, bool lobby = true, bool saves = true, MemoryFileStore restartOn = null)
        {
            Files = restartOn ?? new MemoryFileStore();
            Game = new GameState(Files, clock, saves ? new Guard("0123456789abcdef", "", new List<string>(), clock, Log) : null, Log);
            if (saves || restartOn != null)
                Game.LoadAll();
            C = new Cloud(new FakeNetFactory(), clock, Files, Game, new FakeServerLink(), Log);
            C.randf = () => 0.5;
            C.UseKey(RelayGolden.Key(key));
            C.Ws = Ws;
            C.Connected = true;
            C.WantLobby = lobby;
        }

        internal string Id => C.MyId;

        /// What it published on `topic` so far (on the wire, then waiting in its queue), each payload as JSON reads it.
        internal List<GDict> Published(string topic)
        {
            var all = new List<byte[]>();
            foreach (byte[] msg in Ws.Sent)
                all.AddRange(Mqtt.Split(msg));
            all.AddRange(C.OutQ);
            var found = new List<GDict>();
            foreach (byte[] p in all)
            {
                if (ReadPublish(p, out string t, out byte[] payload) && t == topic)
                    found.Add(GodotJson.ParseString(GStr.FromUtf8(payload)) as GDict ?? new GDict());
            }
            return found;
        }

        /// What it published on `topic` so far (on the wire, then waiting in its queue): each payload as it went, with
        /// its retain flag (a retained empty payload deletes the relay's kept copy).
        internal List<(bool retained, byte[] payload)> Writes(string topic)
        {
            var all = new List<byte[]>();
            foreach (byte[] msg in Ws.Sent)
                all.AddRange(Mqtt.Split(msg));
            all.AddRange(C.OutQ);
            var found = new List<(bool, byte[])>();
            foreach (byte[] p in all)
            {
                if (ReadPublish(p, out string t, out byte[] payload) && t == topic)
                    found.Add(((p[0] & 0x01) != 0, payload));
            }
            return found;
        }

        /// Every PUBLISH it sent so far, in order (on the wire, then waiting in its queue): its topic, retain flag and
        /// payload (run_tests.gd's RecordingCloud.published, relay_unit.gd's raw).
        internal List<(string topic, bool retained, byte[] payload)> AllWrites()
        {
            var found = new List<(string, bool, byte[])>();
            foreach (byte[] p in Packets())
            {
                if (ReadPublish(p, out string t, out byte[] payload))
                    found.Add((t, (p[0] & 0x01) != 0, payload));
            }
            return found;
        }

        /// The payload of the last PUBLISH it sent, on any topic, as JSON reads it ({} when none: team_net_unit.gd's
        /// RecordingCloud.last()).
        internal GDict Last()
        {
            List<(string topic, bool retained, byte[] payload)> all = AllWrites();
            return all.Count == 0 ? new GDict() : GodotJson.ParseString(GStr.FromUtf8(all[all.Count - 1].payload)) as GDict ?? new GDict();
        }

        /// Every packet it sent so far, in order: on the wire, then waiting in its queue (run_tests.gd's packets).
        internal List<byte[]> Packets()
        {
            var all = new List<byte[]>();
            foreach (byte[] msg in Ws.Sent)
                all.AddRange(Mqtt.Split(msg));
            all.AddRange(C.OutQ);
            return all;
        }

        /// The PUBLISH packets it sent so far, on any topic.
        internal int PublishCount()
        {
            int n = 0;
            foreach (byte[] msg in Ws.Sent)
            {
                foreach (byte[] p in Mqtt.Split(msg))
                    n += (p[0] & 0xF0) == 0x30 ? 1 : 0;
            }
            foreach (byte[] p in C.OutQ)
                n += (p[0] & 0xF0) == 0x30 ? 1 : 0;
            return n;
        }

        /// The lobby messages of kind `kind` said so far (relay_unit.gd's lobby(kind)).
        internal List<GDict> Lobby(string kind = "hi")
        {
            var found = new List<GDict>();
            foreach (GDict d in Published(Cloud.ROOT + "/lobby"))
            {
                if (GV.Str(d.Get("t", "")) == kind)
                    found.Add(d);
            }
            return found;
        }

        /// said.clear()
        internal void Forget()
        {
            C.OutQ.Clear();
            Ws.Sent.Clear();
        }

        /// A PUBLISH packet's topic and payload (QoS 0: no packet id).
        internal static bool ReadPublish(byte[] p, out string topic, out byte[] payload)
        {
            topic = null;
            payload = null;
            if ((p[0] & 0xF0) != 0x30)
                return false;
            int i = 1;
            while ((p[i++] & 0x80) != 0)
            {
            }
            int n = (p[i] << 8) | p[i + 1];
            topic = Encoding.UTF8.GetString(p, i + 2, n);
            int at = i + 2 + n;
            payload = new byte[p.Length - at];
            Buffer.BlockCopy(p, at, payload, 0, payload.Length);
            return true;
        }
    }

    public class CloudLobbyTests
    {
        const string Stranger = "0123456789abcdef0123456789abcdef";

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static FakeClock NewClock() => new FakeClock { TicksUs = 1000L * 1000 * 1000 };

        /// net_security_unit.gd _hear: `me` hears an announce and runs `frames` frames of signature checks.
        static void Hear(LobbyPhone me, GDict hi, int frames = 1)
        {
            me.C.OnLobby(hi);
            for (int i = 0; i < frames; i++)
                me.C.TickHellos();
        }

        static GDict Peer(LobbyPhone p, string id) => (GDict)p.C.Peers[id];

        static GDict Listed(long seen) =>
            new GDict { { "name", "X" }, { "bundle", "default" }, { "pk", "" }, { "seen", seen }, { "ts", 0L } };

        static string Repeat(string s, int n)
        {
            var b = new StringBuilder();
            for (int i = 0; i < n; i++)
                b.Append(s);
            return b.ToString();
        }

        // ---------------------------------------------------------------- relay_unit.gd _presence

        [Test]
        public void Presence_RelayUnit()
        {
            FakeClock clock = NewClock();
            var a = new LobbyPhone(clock, 1);
            a.Game.Profile["name"] = "LONEWOLF";
            long now = 10000000;
            a.C.LobbyHeardMs = now - 10 * Cloud.PEER_TIMEOUT_MS;
            a.C.AnnounceSoon(0.0);
            a.C.TickPresence(0.016, now);
            Assert.That(a.Lobby().Count, Is.EqualTo(1), "coming online: an announce at once");
            for (int i = 0; i < 600; i++)
                a.C.TickPresence(1.0, now + 1000 * (i + 1));
            Assert.That(a.Lobby().Count, Is.EqualTo(1), "alone in the lobby: nothing more in 10 minutes");
            now += 600000;
            a.Forget();
            a.C.Peers[Stranger] = Listed(now);
            for (int i = 0; i < 600; i++)
                a.C.TickPresence(1.0, now + 1000 * (i + 1));
            Assert.That(a.Lobby().Count, Is.InRange(9, 11), "with another player in the lobby: one announce a minute");
            a.C.Peers.Clear();

            // A newcomer's signed announce: answered within ANNOUNCE_REPLY_S.
            var b = new LobbyPhone(clock, 2);
            GDict hb = b.C.HelloMsg();
            a.Forget();
            a.C.AnnounceT = Cloud.PRESENCE_S;
            a.C.OnLobby(hb);
            a.C.TickHellos();
            a.C.TickPresence(0.0, now);          // (the same frame: Cloud.Process)
            Assert.That(a.C.Peers.Has(b.Id) && a.C.AnnounceT <= Cloud.ANNOUNCE_REPLY_S, Is.True, "a newcomer is listed and answered soon");
            a.C.TickPresence(Cloud.ANNOUNCE_REPLY_S, now);
            Assert.That(a.Lobby().Count, Is.EqualTo(1), "... within ANNOUNCE_REPLY_S");

            // The own announce's echo times the relay's round trip.
            GDict mine = a.Lobby()[0];
            a.C.RelayRtt = -1;
            a.C.EchoTs = GV.Int(mine["ts"]);
            a.C.EchoMs = clock.TicksMs - 80;
            a.C.OnLobby(mine);
            Assert.That(a.C.RelayRtt, Is.InRange(80, 1999), "this phone's own announce back from the relay times relay_rtt");
            Assert.That(a.C.EchoTs, Is.EqualTo(0));

            // A match beginning: at once. A new name: CARD_CHANGE_S later (a run of taps, one announce).
            a.Forget();
            a.C.InSession = true;
            a.C.TickPresence(0.016, now);
            Assert.That(a.Lobby().Count == 1 && a.Lobby()[0].Get("im") is bool im && im, Is.True, "a match begins: friends see IN A MATCH at once");
            a.C.InSession = false;
            a.C.TickPresence(0.016, now);
            a.Forget();
            a.Game.Profile["name"] = "LONEWOLF2";
            a.C.TickPresence(0.016, now);
            int soon = a.Lobby().Count;
            a.C.TickPresence(Cloud.CARD_CHANGE_S, now);
            Assert.That(soon, Is.EqualTo(0), "a new name waits CARD_CHANGE_S");
            Assert.That(a.Lobby().Count == 1 && GV.Str(a.Lobby()[0]["name"]) == "LONEWOLF2", Is.True, "a new name goes out CARD_CHANGE_S later");

            // A signed bye takes the player off the list; one signed by another key, or an old one, does not.
            b.C.SayBye();
            List<GDict> byes = b.Lobby("bye");
            GDict bye = byes[byes.Count - 1];
            Assert.That(bye.Count == 4 && bye.Has("id") && bye.Has("ts") && bye.Has("sig"), Is.True, "a bye carries the ID, its time and its signature only");
            GDict forged = bye.Duplicate();
            forged["sig"] = Cloud.SignWith(RelayGolden.Key(1), Cloud.ByeText(b.Id, GV.Int(bye["ts"])));
            a.C.OnLobby(forged);
            a.C.TickHellos();
            Assert.That(a.C.Peers.Has(b.Id), Is.True, "a bye signed with another key changes nothing");
            GDict old = bye.Duplicate();
            old["ts"] = GV.Int(hb["ts"]) - 1;
            old["sig"] = Cloud.SignWith(RelayGolden.Key(2), Cloud.ByeText(b.Id, GV.Int(old["ts"])));
            a.C.OnLobby(old);
            a.C.TickHellos();
            Assert.That(a.C.Peers.Has(b.Id), Is.True, "a bye older than the player's last announce changes nothing");
            a.C.OnLobby(bye);
            a.C.TickHellos();
            Assert.That(a.C.Peers.Has(b.Id), Is.False, "the player's own bye takes it off the list at once");

            // A phone whose app was killed (no bye) comes back within PEER_TIMEOUT_MS: the others still list
            // it, and it lists nobody. Its announce says so ("nw") and is answered; a phone that lists anyone
            // says nothing of it; one player cannot make the lobby answer it more often than every NW_REPLY_S.
            bool aAlone = a.C.HelloMsg().Has("nw");
            a.C.Peers[Repeat("cd", 16)] = Listed(now);
            Assert.That(hb.Get("nw") is bool nw0 && nw0 && aAlone && !a.C.HelloMsg().Has("nw"), Is.True,
                "an announce says nw only while its phone lists nobody");
            a.Forget();
            a.C.AnnounceDue = false;
            a.C.AnnounceT = Cloud.PRESENCE_S;
            a.C.Buckets.Erase("hi-reply");
            a.C.OnLobby(b.C.HelloMsg());         // (b, new to a again after its bye)
            a.C.TickHellos();
            a.C.TickPresence(0.0, now);
            a.C.TickPresence(Cloud.ANNOUNCE_REPLY_S, now);
            Assert.That(a.C.Peers.Has(b.Id) && a.Lobby().Count == 1, Is.True, "b listed again and answered");
            a.Forget();
            a.C.Buckets.Erase("hi-reply");
            b.C.Peers.Clear();                   // (b's app killed and started again: it lists nobody)
            a.C.OnLobby(b.C.HelloMsg());
            a.C.TickHellos();
            a.C.TickPresence(0.0, now);
            bool answered = a.C.AnnounceT <= Cloud.ANNOUNCE_REPLY_S;
            a.C.TickPresence(Cloud.ANNOUNCE_REPLY_S, now);
            Assert.That(answered && a.Lobby().Count == 1, Is.True, "a listed player back with an empty list (nw) is answered within ANNOUNCE_REPLY_S");
            a.Forget();
            a.C.Buckets.Erase("hi-reply");
            a.C.OnLobby(b.C.HelloMsg());
            a.C.TickHellos();
            a.C.TickPresence(0.0, now);
            Assert.That(!a.C.ReplyOwed && a.C.AnnounceT > Cloud.ANNOUNCE_REPLY_S, Is.True, "... once every NW_REPLY_S at most");
            b.C.Peers[a.Id] = Listed(now);
            GDict listing = b.C.HelloMsg();
            b.C.Peers.Clear();
            a.C.Buckets.Erase("nw" + b.Id);
            a.C.OnLobby(listing);
            a.C.TickHellos();
            a.C.TickPresence(0.0, now);
            Assert.That(!listing.Has("nw") && !a.C.ReplyOwed && a.C.AnnounceT > Cloud.ANNOUNCE_REPLY_S, Is.True,
                "a listed player that lists anyone is not answered");

            // Newcomers faster than the reply budget (REPLY_BURST at once, REPLY_RATE a second): the one it
            // cannot pay now is owed and answered as soon as the budget allows.
            var third = new LobbyPhone(clock, 3);
            a.Forget();
            a.C.Buckets["hi-reply"] = new List<object> { 0.0, clock.TicksMs };     // (two replies just went)
            a.C.OnLobby(third.C.HelloMsg());
            a.C.TickHellos();
            a.C.TickPresence(0.0, now);
            Assert.That(a.C.Peers.Has(third.Id) && a.C.ReplyOwed && a.C.AnnounceT > Cloud.ANNOUNCE_REPLY_S, Is.True,
                "a newcomer past the reply budget is owed its answer");
            a.C.Buckets["hi-reply"] = new List<object> { 0.0, clock.TicksMs - (long)(1000.0 / Cloud.REPLY_RATE) };   // (the budget's next reply)
            a.C.TickPresence(0.0, now);
            a.C.TickPresence(Cloud.ANNOUNCE_REPLY_S, now);
            Assert.That(!a.C.ReplyOwed && a.Lobby().Count == 1, Is.True, "... and answered as soon as the budget allows");

            // Idle in the lobby: at most about 2 messages a minute (PRESENCE_S; the WebSocket's pings are free).
            Assert.That(60.0 / Cloud.PRESENCE_S <= 2.0 && Cloud.HEARTBEAT_S >= 15.0 && Cloud.PEER_TIMEOUT_MS > 2 * (long)(Cloud.PRESENCE_S * 1000.0),
                Is.True, "an idle phone announces at most twice a minute; a player is dropped only after two announces lost");
        }

        [Test]
        public void AnOwedReplyGoesTheFrameItsBudgetCanPayAndNoFrameBeforeWritesIt()
        {
            // [C#] _tick_presence asks the reply budget every frame while a reply is owed (_presence's last case,
            // above): the frames that cannot pay yet leave the bucket as it is (per frame allocates nothing:
            // BucketCanPay), and the reply goes the first frame the budget has one (1 / REPLY_RATE s later).
            FakeClock clock = NewClock();
            var a = new LobbyPhone(clock, 1);
            a.C.AnnouncedWho = a.C.WhoKey();     // (its last announce said this look)
            a.C.AnnounceT = Cloud.PRESENCE_S;
            var spent = new List<object> { 0.0, clock.TicksMs };     // (REPLY_BURST replies just went)
            a.C.Buckets["hi-reply"] = spent;
            a.C.ReplyOwed = true;
            long frames = 0;
            while (a.C.ReplyOwed && frames < 1000)
            {
                clock.TicksUs += 16000;
                a.C.TickPresence(0.016, clock.TicksMs);
                frames += 1;
                if (a.C.ReplyOwed)
                    Assert.That(a.C.Buckets["hi-reply"], Is.SameAs(spent), "frame " + frames + ": a budget that cannot pay is not written");
            }
            Assert.That(frames * 16, Is.EqualTo((long)(1000.0 / Cloud.REPLY_RATE)), "the reply goes the frame its budget has one");
            Assert.That(a.C.AnnounceDue && a.C.AnnounceT <= Cloud.ANNOUNCE_REPLY_S, Is.True, "... due within ANNOUNCE_REPLY_S");
            Assert.That(GV.Float(((List<object>)a.C.Buckets["hi-reply"])[0]), Is.LessThan(1.0), "... and paid for");
        }

        [Test]
        public void SayGoodbyePutsTheSignedByeOnTheWireAtOnce()
        {
            // relay_unit.gd _presence's QUIT (LobbyDialogs.quit_steps calls say_goodbye before the app quits): the
            // bye is on the wire when it returns, not waiting for the next frame's flush.
            FakeClock clock = NewClock();
            var b = new LobbyPhone(clock, 2);
            b.C.SayGoodbye();
            Assert.That(b.C.OutQ, Is.Empty, "nothing left waiting");
            Assert.That(b.Lobby("bye").Count, Is.EqualTo(1), "QUIT says the signed bye before the app quits");
            GDict bye = b.Lobby("bye")[0];
            Assert.That(Cloud.VerifySigned(b.C.PkPem, Cloud.ByeText(b.Id, GV.Int(bye["ts"])), GV.Str(bye["sig"])), Is.True);
            b.Forget();
            b.C.WantLobby = false;
            b.C.SayGoodbye();
            Assert.That(b.PublishCount(), Is.EqualTo(0), "out of the lobby: no bye");
        }

        // ---------------------------------------------------------------- net_security_unit.gd _lobby_announce

        [Test]
        public void LobbyAnnounce_NetSecurityUnit()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var real = new LobbyPhone(clock, 2, lobby: false);
            var friend = new LobbyPhone(clock, 3, lobby: false);
            long now = clock.UnixMs;
            // 1. Forty made-up players, then a real one.
            for (int i = 0; i < 40; i++)
            {
                string[] f = NetSecurityUnitTests.Fake("ghost" + i);
                string ghost = "GHOST" + i;
                Hear(me, new GDict { { "t", "hi" }, { "id", f[0] }, { "pk", f[1] }, { "name", ghost }, { "bundle", "default" } });
                Hear(me, new GDict { { "t", "hi" }, { "id", f[0] }, { "pk", f[1] }, { "name", ghost }, { "bundle", "default" }, { "ts", now }, { "sig", "AAAA" } });
            }
            Assert.That(me.C.Peers.IsEmpty(), Is.True, "made-up lobby announces list nobody");
            GDict hi = real.C.HelloMsg();
            Assert.That(hi.Has("sig") && hi.Has("ts") && Cloud.VerifySigned(GV.Str(hi["pk"]),
                Cloud.HelloText(real.Id, GV.Str(hi["name"]), GV.Str(hi["bundle"]), false, GV.Int(hi["ts"])), GV.Str(hi["sig"])), Is.True,
                "a lobby announce is signed by its sender's key, with its time");
            Hear(me, hi);
            Assert.That(me.C.Peers.Has(real.Id) && me.C.Invite(real.Id), Is.True, "the real player is listed and can be challenged");
            me.C.CancelInvite(false);

            // 2. A signature of another key, a changed name, a changed flag: not this player's announce.
            GDict forged = real.C.HelloMsg();    // (signed by the real player's key, over the friend's id and key)
            forged["id"] = friend.Id;
            forged["pk"] = friend.C.PkPem;
            Hear(me, forged);
            Assert.That(me.C.Peers.Has(friend.Id), Is.False, "an announce signed by another key lists nobody");
            GDict renamed = real.C.HelloMsg();
            renamed["name"] = "ADMIN";
            Hear(me, renamed);
            Assert.That(GV.Str(Peer(me, real.Id)["name"]), Is.Not.EqualTo("ADMIN"), "a signed announce with another name put in is not taken");
            GDict flagged = real.C.HelloMsg();
            flagged["im"] = true;
            Hear(me, flagged);
            Assert.That(me.C.PeerInMatch(real.Id), Is.False, "nor one with the IN A MATCH flag put in");

            // 3. Played again: the same announce refreshes nothing, an older one neither; one from another
            // day is refused before any signature check.
            GDict first = real.C.HelloMsg();
            Hear(me, first);
            Peer(me, real.Id)["seen"] = 5L;
            Hear(me, first);
            Hear(me, hi);
            Assert.That(GV.Int(Peer(me, real.Id)["seen"]), Is.EqualTo(5), "an announce played again does not keep a player listed");
            long oldTs = now - Cloud.HELLO_WINDOW_MS - 5000;
            GDict oldOne = real.C.HelloMsg();
            oldOne["ts"] = oldTs;
            oldOne["sig"] = real.C.Sign(Cloud.HelloText(real.Id, GV.Str(oldOne["name"]), GV.Str(oldOne["bundle"]), false, oldTs));
            me.C.Peers.Erase(real.Id);
            me.C.OnLobby(oldOne);
            Assert.That(me.C.HiNew.Count == 0 && me.C.HiKnown.Count == 0, Is.True, "an announce recorded long ago is refused before its signature is looked at");
            oldOne["ts"] = now;
            Hear(me, oldOne);
            Assert.That(me.C.Peers.Has(real.Id), Is.False, "and its time cannot be changed");
            Hear(me, real.C.HelloMsg());
            Assert.That(me.C.Peers.Has(real.Id), Is.True, "the player's next announce lists them again");

            // 4. A flood of well-formed made-up announces: a few signature checks a frame, a bounded queue,
            // and the real player still gets in.
            me.C.Peers.Clear();
            string junkSig = Repeat("A", 344);
            for (int i = 0; i < 500; i++)
            {
                string[] f = NetSecurityUnitTests.Fake("flood" + i);
                me.C.OnLobby(new GDict { { "t", "hi" }, { "id", f[0] }, { "pk", f[1] }, { "name", "F" }, { "bundle", "default" }, { "ts", now }, { "sig", junkSig } });
            }
            Assert.That(me.C.HiNew.Count == Cloud.HELLO_QUEUE_MAX && me.C.HiKnown.Count == 0, Is.True, "a flood of announces waits in a bounded queue");
            me.C.TickHellos();
            Assert.That(me.C.HiNew.Count, Is.EqualTo(Cloud.HELLO_QUEUE_MAX - Cloud.HELLO_PER_FRAME), "a frame checks only a few signatures");
            me.Game.AddFriend(friend.Id, "BESTIE");
            me.C.OnLobby(friend.C.HelloMsg());
            Assert.That(me.C.HiKnown.Count, Is.EqualTo(1), "a friend's announce does not wait behind strangers'");
            me.C.TickHellos();
            Assert.That(me.C.Peers.Has(friend.Id), Is.True, "a friend is listed in the middle of a flood");
            for (int i = 0; i < 40; i++)
                me.C.TickHellos();
            Assert.That(me.C.HiNew.Count == 0 && me.C.Peers.Count == 1, Is.True, "the flood lists nobody");

            // 5. The places: strangers share MAX_PEERS, a friend always fits, a player with a signed card
            // takes an unknown one's place, an unknown one waits for a free place.
            me.C.Peers.Clear();
            for (int i = 0; i < Cloud.MAX_PEERS; i++)
            {
                string id = Repeat(i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture), 16);
                me.C.Peers[id] = new GDict { { "name", "S" + i }, { "bundle", "default" }, { "pk", "" }, { "seen", clock.TicksMs + i }, { "im", false } };
            }
            Hear(me, real.C.HelloMsg());
            Assert.That(!me.C.Peers.Has(real.Id) && me.C.Peers.Count == Cloud.MAX_PEERS, Is.True, "a full list takes no further stranger");
            me.C.Peers.Erase(friend.Id);
            Hear(me, friend.C.HelloMsg());
            Assert.That(me.C.Peers.Has(friend.Id) && me.C.Peers.Count == Cloud.MAX_PEERS + 1, Is.True, "a friend is listed on top of a full list");
            me.C.Directory[real.Id] = new GDict { { "name", "REAL" }, { "ts", 1L } };
            Hear(me, real.C.HelloMsg());
            Assert.That(me.C.Peers.Has(real.Id) && !me.C.Peers.Has(Repeat("00", 16)) && me.C.Peers.Count == Cloud.MAX_PEERS + 1, Is.True,
                "a player this phone holds a card of takes the place of the unknown one heard longest ago");
            me.C.Directory.Clear();

            // 6. What an older build sends (no signature) is not listed, and what this one sends an older
            // build reads as before (the fields it knows are unchanged).
            me.C.Peers.Clear();
            GDict oldBuild = real.C.HelloMsg();
            oldBuild.Erase("sig");
            oldBuild.Erase("ts");
            Hear(me, oldBuild);
            Assert.That(me.C.Peers.Has(real.Id), Is.False, "an announce without a signature (an older build's) is not listed");
            hi = real.C.HelloMsg();
            Assert.That(GV.Str(hi["t"]) == "hi" && GV.Str(hi["id"]) == GStr.Left(GStr.Sha256Text(GV.Str(hi["pk"])), 32) && hi.Has("name") && hi.Has("bundle"),
                Is.True, "an older build finds the fields it reads in a signed announce");
        }

        // ---------------------------------------------------------------- net_security_unit.gd _older_builds

        [Test]
        public void OlderBuilds_NetSecurityUnit()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var old = new LobbyPhone(clock, 2, lobby: false);
            GDict hi = old.C.HelloMsg();
            hi.Erase("ts");
            hi.Erase("sig");
            Hear(me, hi);
            Assert.That(!me.C.Peers.Has(old.Id) && !me.C.Invite(old.Id), Is.True, "an older build's announce is not listed here (no challenge to it from here)");
            Hear(old, me.C.HelloMsg());
            int shown = 0;
            me.C.Invited += _ => shown++;
            Assert.That(old.C.Invite(me.Id), Is.True, "the older phone challenges this one");
            me.C.OnInbox(old.Published(Cloud.ROOT + "/u/" + me.Id).Last());
            Assert.That(shown == 1 && GV.Str(me.C.Incoming.Get("id", "")) == old.Id, Is.True, "its challenge is shown here though it is not listed");
            me.Forget();
            me.C.Answer(true);
            List<GDict> acc = me.Published(Cloud.ROOT + "/u/" + old.Id);
            Assert.That(acc.Count == 1 && GV.Str(acc[0].Get("t", "")) == "acc", Is.True, "and ACCEPT answers it at once");
            me.C.LeaveRoom();
            me.C.OnInbox(new GDict { { "t", "frq" }, { "from", old.Id }, { "name", "OLD" }, { "pk", old.C.PkPem } });
            Assert.That(me.C.FriendRequests.Has(old.Id), Is.False, "an older build's unsigned straight friend request is not listed");
            GDict kept = old.C.WaitingMsg("frq", me.Id);
            me.C.OnPublish(Cloud.ROOT + "/fr/" + me.Id + "/" + old.Id, GStr.Utf8(GodotJson.Stringify(kept)), true);
            Assert.That(me.C.FriendRequests.Has(old.Id), Is.True, "its signed copy waiting on the relay is: the request arrives");
            me.C.FriendRequests.Clear();
            // A FRIEND on an older build is listed from its unsigned announce, under the name saved here (not
            // the one it says); once its announces came signed, an unsigned one in its name lists nobody (a
            // recorded one played again).
            me.Game.Profile["friends"] = new GDict { { old.Id, new GDict { { "name", "OLDPAL" } } } };
            GDict says = hi.Duplicate();
            says["name"] = "ADMIN";
            int changed = 0;
            me.C.PeersChanged += () => changed++;
            Hear(me, says);
            Assert.That(me.C.Peers.Has(old.Id) && GV.Str(Peer(me, old.Id)["name"]) == "OLDPAL", Is.True,
                "a friend on an older build is listed from its unsigned announce, under the name saved here");
            Assert.That(GV.Int(Peer(me, old.Id)["ts"]), Is.EqualTo(0), "with no time: any signed announce of it is newer");
            Assert.That(changed, Is.EqualTo(1));
            Assert.That(me.C.Invite(old.Id), Is.True, "and can be challenged from here");
            me.C.CancelInvite(false);
            Hear(me, old.C.HelloMsg());
            Assert.That(me.C.HelloSigners.Has(old.Id), Is.True, "its signed announce came");
            me.C.Peers.Erase(old.Id);
            Hear(me, says);
            Assert.That(me.C.Peers.Has(old.Id), Is.False, "once a friend's announce came signed, an unsigned one in its name lists nobody");
        }

        // ---------------------------------------------------------------- group_lobby_unit.gd _presence

        [Test]
        public void Presence_GroupLobbyUnit()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1);
            var other = new LobbyPhone(clock, 2);
            GDict hi = other.C.HelloMsg();
            Assert.That(!hi.Has("im") && GV.Str(hi.Get("t", "")) == "hi", Is.True, "in the lobby the announce carries no IN A MATCH flag");
            other.C.InSession = true;
            hi = other.C.HelloMsg();
            // (eight fields: the six of before, and the announce's time and signature; and "nw" while this
            // phone lists nobody, the lobby's own flag)
            List<string> fields = hi.Keys();
            fields.Remove("nw");
            Assert.That(hi.Get("im") is bool im && im && fields.Count == 8 && hi.Get("nw", true) is bool nw && nw, Is.True,
                "in a match the announce says so (\"im\"), and nothing of the session");
            other.C.InSession = false;
            int changed = 0;
            me.C.PeersChanged += () => changed++;
            me.C.OnLobby(other.C.HelloMsg());
            me.C.TickHellos();
            Assert.That(me.C.Peers.Has(other.Id) && !me.C.PeerInMatch(other.Id) && changed == 1, Is.True, "a player in the lobby reads ONLINE");
            other.C.SessionMulti = true;
            me.C.OnLobby(other.C.HelloMsg());
            me.C.TickHellos();
            Assert.That(me.C.PeerInMatch(other.Id) && changed == 2, Is.True, "their announce from a match: IN A MATCH, the lists redraw");
            other.C.SessionMulti = false;
            me.C.OnLobby(other.C.HelloMsg());
            me.C.TickHellos();
            Assert.That(!me.C.PeerInMatch(other.Id) && changed == 3, Is.True, "back in the lobby (no flag): ONLINE again");
            GDict odd = other.C.HelloMsg();
            odd["im"] = "yes";
            me.C.OnLobby(odd);
            me.C.TickHellos();
            Assert.That(me.C.PeerInMatch(other.Id), Is.False, "a flag that is not a plain true reads as in the lobby");
            Assert.That(changed, Is.EqualTo(3), "a refreshed announce that changes nothing redraws nothing");
        }

        // ---------------------------------------------------------------- relay_unit.gd _junk_senders (the inbox)

        [Test]
        public void JunkSendersAreNeverAnswered_RelayUnit()
        {
            // Every inbox kind from senders that are not ids: not read at all (no budget spent, nothing said).
            FakeClock clock = NewClock();
            var c = new LobbyPhone(clock, 1);
            var o = new LobbyPhone(clock, 2);
            string[] kinds = { "inv", "tinv", "ginv", "gmatch", "gacc", "gin", "gno", "gwait", "can", "dec", "acc", "frq", "fra", "rin", "rno", "rwait", "rend" };
            string a31 = Repeat("a", 31);
            object[] junk =
            {
                "#", "+", a31 + "+", a31 + "#", "#" + a31, "+" + a31, "-" + a31, Repeat("AB", 16), "a/b", Repeat("ab", 15) + "/#",
                Repeat("ab", 16) + "/#", "", "abc", 12345L, null, new List<object> { "x" }, c.Id,
            };
            int fed = 0;
            foreach (object from in junk)
            {
                foreach (string k in kinds)
                {
                    c.C.Buckets.Clear();
                    c.C.InboxBudget = 8.0;
                    c.C.OnInbox(new GDict
                    {
                        { "t", k }, { "from", from }, { "sec", GStr.Base64(new byte[] { 1, 2, 3 }) }, { "pk", o.C.PkPem }, { "name", "X" },
                        { "mac", Repeat("00", 32) }, { "code", c.C.RoomCode }, { "gid", Repeat("ab", 16) }, { "roster", new List<object>() },
                        { "sig", "x" },
                    });
                    fed++;
                    Assert.That(c.C.Buckets.IsEmpty() && c.C.InboxBudget == 8.0, Is.True, "a junk sender's \"" + k + "\" spends no budget");
                }
            }
            Assert.That(fed, Is.EqualTo(junk.Length * kinds.Length));
            Assert.That(c.PublishCount(), Is.EqualTo(0), "a sender that is not an id (or this phone's own id) is never answered");
            Assert.That(c.C.Incoming.IsEmpty() && c.C.Peers.IsEmpty(), Is.True);
            // ... while a real id is read, and its unproven challenge declined at once (_dec_blind).
            c.C.OnInbox(new GDict { { "t", "inv" }, { "from", o.Id }, { "sec", GStr.Base64(new byte[] { 1, 2, 3 }) }, { "pk", o.C.PkPem }, { "name", "X" } });
            List<GDict> answer = c.Published(Cloud.ROOT + "/u/" + o.Id);
            Assert.That(c.C.Buckets.Has("in-ci") && c.PublishCount() == 1 && answer.Count == 1 && GV.Str(answer[0].Get("t", "")) == "dec", Is.True,
                "a real id's challenge is read and answered");
        }

        // ---------------------------------------------------------------- net_security_unit.gd _floods

        [Test]
        public void Floods_NetSecurityUnit()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var real = new LobbyPhone(clock, 2, lobby: false);
            Hear(me, real.C.HelloMsg());
            Hear(real, me.C.HelloMsg());
            Assert.That(me.C.Invite(real.Id), Is.True, "a challenge goes out");
            real.C.OnInbox(me.Published(Cloud.ROOT + "/u/" + real.Id).Last());
            real.C.Answer(false);
            GDict dec = real.Published(Cloud.ROOT + "/u/" + me.Id).Last();
            // The inbox under a flood: 200 made-up messages, the budget is gone.
            for (int i = 0; i < 200; i++)
                me.C.OnInbox(new GDict { { "t", "inv" }, { "from", NetSecurityUnitTests.Fake("flood" + (i % 4))[0] }, { "sec", "AAAA" } });
            Assert.That(GV.Float(((List<object>)me.C.Buckets.Get("in-ci", new List<object> { 9.0 }))[0]), Is.LessThan(1.0),
                "a flood of challenges uses up the challenges' budget (Cloud.INBOX_CLASS)");
            bool answered = false;
            me.C.InviteAnswered += (yes, who) => answered = true;
            me.C.OnInbox(dec);
            Assert.That(answered && me.C.Outgoing.IsEmpty(), Is.True, "the answer this phone waits for is still heard");
            // The table of budgets stays bounded.
            for (int i = 0; i < 3000; i++)
                me.C.Bucket("x" + i, 1.0, 2.0);
            Assert.That(me.C.Buckets.Count, Is.LessThanOrEqualTo(Cloud.BUCKETS_MAX), "the table of budgets is bounded");
            // A packet whose length says 300 kB comes in pieces and is dropped as it comes (CloudMqttTests); the
            // announce after it is read and lists its player.
            me.C.Rx.AddRange(RelayLimits.Publish(Cloud.ROOT + "/lobby", new byte[0], sayLength: 300000));
            me.C.Parse();
            for (int i = 0; i < 3; i++)
            {
                me.C.Rx.AddRange(new byte[100000]);
                me.C.Parse();
            }
            me.C.Peers.Clear();
            me.C.Rx.AddRange(RelayLimits.Publish(Cloud.ROOT + "/lobby", GStr.Utf8(GodotJson.Stringify(real.C.HelloMsg()))));
            me.C.Parse();
            me.C.TickHellos();
            Assert.That(me.C.Peers.Has(real.Id), Is.True, "an oversized packet is dropped, the next one is read");
        }

        // ---------------------------------------------------------------- net_security_unit.gd _inbox_classes

        [Test]
        public void InboxClasses_NetSecurityUnit()
        {
            // A friend has a budget of its own, and the rest share one per class, so a flood only drops made-up
            // messages of its own class.
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var pal = new LobbyPhone(clock, 2, lobby: false);
            var stranger = new LobbyPhone(clock, 3, lobby: false);
            Hear(me, pal.C.HelloMsg());
            Hear(pal, me.C.HelloMsg());
            Hear(stranger, me.C.HelloMsg());
            me.Game.Profile["friends"] = new GDict { { pal.Id, new GDict { { "name", "PAL" }, { "t", 0L } } } };
            var shown = new List<string>();
            me.C.Invited += who => shown.Add(who);       // (a lobby listens: the popup)
            for (int i = 0; i < 200; i++)
                me.C.OnInbox(new GDict { { "t", "inv" }, { "from", NetSecurityUnitTests.Fake("cflood" + (i % 4))[0] }, { "sec", "AAAA" } });
            int decs = 0;
            foreach (byte[] p in me.Packets())
            {
                if (LobbyPhone.ReadPublish(p, out string t, out _) && t.StartsWith(Cloud.ROOT + "/u/", StringComparison.Ordinal))
                    decs++;
            }
            me.Forget();
            Assert.That(decs, Is.LessThanOrEqualTo(7), "made-up challenges are answered at most their budget's worth (" + decs + " of 200; 6 at once)");
            Assert.That(pal.C.Invite(me.Id), Is.True, "a friend's challenge goes out");
            me.C.OnInbox(pal.Published(Cloud.ROOT + "/u/" + me.Id).Last());
            Assert.That(shown.Count == 1 && GV.Str(me.C.Incoming.Get("id", "")) == pal.Id, Is.True, "a friend's challenge is heard through a flood of made-up ones");
            me.C.Answer(false);
            me.Forget();
            Assert.That(stranger.C.RequestFriend(me.Id), Is.True, "a stranger's friend request goes out");
            foreach (GDict d in stranger.Published(Cloud.ROOT + "/u/" + me.Id))
                me.C.OnInbox(d);
            Assert.That(me.C.FriendRequests.Has(stranger.Id), Is.True, "a friend request is heard through a flood of made-up challenges");
            me.C.FriendRequests.Clear();
            // The other way round: a flood of made-up friend requests leaves a stranger's challenge heard.
            for (int i = 0; i < 200; i++)
            {
                string[] f = NetSecurityUnitTests.Fake("rflood" + (i % 4));
                me.C.OnInbox(new GDict { { "t", "frq" }, { "from", f[0] }, { "to", me.Id }, { "name", "X" }, { "pk", f[1] }, { "ts", 0L }, { "sig", "AAAA" } });
            }
            me.C.Buckets.Erase("in-ci");         // (a few seconds after the first flood: the challenges' budget is full again)
            Assert.That(me.C.InboxTake("frq", stranger.Id), Is.False, "the friend requests' budget is gone");
            Hear(me, stranger.C.HelloMsg());
            stranger.Forget();
            Assert.That(stranger.C.Invite(me.Id), Is.True, "a stranger's challenge goes out");
            me.C.OnInbox(stranger.Published(Cloud.ROOT + "/u/" + me.Id).Last());
            Assert.That(shown.Count == 2 && GV.Str(me.C.Incoming.Get("id", "")) == stranger.Id, Is.True,
                "a stranger's challenge is heard through a flood of made-up friend requests");
            me.C.Answer(false);
        }

        [Test]
        public void TheInboxBudgetsCountAsGodotsDo()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            string pal = NetSecurityUnitTests.Fake("pal")[0];
            string nobody = NetSecurityUnitTests.Fake("nobody")[0];
            me.Game.Profile["friends"] = new GDict { { pal, new GDict { { "name", "PAL" } } } };
            // a class: INBOX_CLASS_BURST at once, then INBOX_CLASS_RATE a second
            int taken = 0;
            for (int i = 0; i < 50; i++)
                taken += me.C.InboxTake("ginv", NetSecurityUnitTests.Fake("g" + (i % 7))[0]) ? 1 : 0;
            Assert.That(taken, Is.EqualTo((int)Cloud.INBOX_CLASS_BURST["in-ci"]), "challenges and invites: 6 at once");
            for (int i = 0; i < 50; i++)
                taken += me.C.InboxTake("fra", nobody) ? 1 : 0;
            Assert.That(taken, Is.EqualTo(6 + (int)Cloud.INBOX_CLASS_BURST["in-cf"]), "friend requests and answers: 12 at once");
            clock.TicksUs += 500L * 1000;
            Assert.That(me.C.InboxTake("tinv", nobody), Is.True, "half a second later: one more (INBOX_CLASS_RATE 2 a second)");
            Assert.That(me.C.InboxTake("tinv", nobody), Is.False);
            // a friend: its own INBOX_OWN_BURST first, then the class's (spent here)
            taken = 0;
            for (int i = 0; i < 10; i++)
                taken += me.C.InboxTake("inv", pal) ? 1 : 0;
            Assert.That(taken, Is.EqualTo((int)Cloud.INBOX_OWN_BURST), "a friend's own budget");
            // the rest: the shared InboxBudget, one each
            me.C.InboxBudget = 2.0;
            Assert.That(me.C.InboxTake("can", nobody) && me.C.InboxTake("chat", nobody), Is.True);
            Assert.That(me.C.InboxTake("can", nobody), Is.False, "the shared budget spent");
            Assert.That(me.C.InboxBudget, Is.EqualTo(0.0));
            Assert.That(me.C.InboxTake("can", pal), Is.False, "a friend's own budget spent too: it shares the rest's");
        }

        [Test]
        public void TheAnswerThisPhoneWaitsForHasABudgetOfItsOwn()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            string asked = NetSecurityUnitTests.Fake("asked")[0];
            string other = NetSecurityUnitTests.Fake("other")[0];
            Assert.That(me.C.InboxWaited("acc", asked), Is.False, "no challenge out: nothing waited for");
            me.C.Outgoing = new GDict { { "id", asked } };
            Assert.That(me.C.InboxWaited("acc", asked) && me.C.InboxWaited("dec", asked), Is.True, "the challenged player's answer");
            Assert.That(me.C.InboxWaited("acc", other) || me.C.InboxWaited("inv", asked) || me.C.InboxWaited("can", asked), Is.False,
                "nobody else's, and no other kind");
            int taken = 2;
            for (int i = 0; i < 30; i++)
                taken += me.C.InboxWaited("dec", asked) ? 1 : 0;
            Assert.That(taken, Is.EqualTo(20), "within a wide budget of its own (20 at once)");
            Assert.That(me.C.InboxTake("dec", asked), Is.True, "beyond it the answer shares the rest's budget");
            // the join by code
            me.C.CodeState = "asking";
            Assert.That(me.C.InboxWaited("gin", other), Is.False, "no join by code under way");
            me.C.Cjoin = new GDict { { "code", "1234567890" } };
            Assert.That(me.C.InboxWaited("gin", other) && me.C.InboxWaited("gno", other) && me.C.InboxWaited("gwait", other), Is.True);
            me.C.CodeState = "waiting";
            Assert.That(me.C.InboxWaited("gin", other), Is.True);
            me.C.CodeState = "in";
            Assert.That(me.C.InboxWaited("gin", other), Is.False, "joined: no answer waited for");
            // the join of a custom room: its host's, or any host's while none is tied to it
            me.C.JoinState = "asking";
            me.C.Join = new GDict { { "code", "123456" } };
            Assert.That(me.C.InboxWaited("rin", other) && me.C.InboxWaited("rwait", asked), Is.True, "no host yet: any host's answer");
            me.C.Join["host"] = asked;
            Assert.That(me.C.InboxWaited("rno", asked) && me.C.InboxWaited("rend", asked) && !me.C.InboxWaited("rin", other), Is.True, "the host's own");
            me.C.JoinState = "in";
            Assert.That(me.C.InboxWaited("rin", asked), Is.True);
            me.C.JoinState = "wrong";
            Assert.That(me.C.InboxWaited("rin", asked), Is.False, "the join is over");
        }

        // ---------------------------------------------------------------- _bucket, _peer_rank, the texts

        [Test]
        public void ABucketGivesItsBurstThenItsRate()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            Assert.That(me.C.Bucket("k", 2.0, 3.0) && me.C.Bucket("k", 2.0, 3.0) && me.C.Bucket("k", 2.0, 3.0), Is.True, "a new key: its burst");
            Assert.That(me.C.Bucket("k", 2.0, 3.0), Is.False);
            clock.TicksUs += 250L * 1000;
            Assert.That(me.C.Bucket("k", 2.0, 3.0), Is.False, "half a token");
            clock.TicksUs += 250L * 1000;
            Assert.That(me.C.Bucket("k", 2.0, 3.0), Is.True, "a refused one keeps what it had: the second half makes a token");
            Assert.That(me.C.Bucket("k", 2.0, 3.0), Is.False);
            clock.TicksUs += 60L * 1000 * 1000;
            int n = 0;
            while (me.C.Bucket("k", 2.0, 3.0))
                n++;
            Assert.That(n, Is.EqualTo(3), "never more than its burst");
            var b = (List<object>)me.C.Buckets["k"];
            Assert.That(b[0] is double && b[1] is long && (long)b[1] == clock.TicksMs, Is.True, "[tokens, ms] as Godot keeps them");
        }

        [Test]
        public void TheTableOfBucketsForgetsTheIdleOnesFirstThenAll()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            for (int i = 0; i < Cloud.BUCKETS_MAX / 2; i++)
                me.C.Bucket("old" + i, 1.0, 1.0);
            clock.TicksUs += 40000L * 1000;
            for (int i = 0; i < Cloud.BUCKETS_MAX / 2; i++)
                me.C.Bucket("new" + i, 1.0, 1.0);
            Assert.That(me.C.Buckets.Count, Is.EqualTo(Cloud.BUCKETS_MAX));
            Assert.That(me.C.Bucket("new0", 1.0, 1.0), Is.False, "a key in the full table is no new key");
            Assert.That(me.C.Buckets.Count, Is.EqualTo(Cloud.BUCKETS_MAX));
            clock.TicksUs += 30000L * 1000;
            Assert.That(me.C.Bucket("next", 1.0, 1.0), Is.True);
            Assert.That(me.C.Buckets.Count, Is.EqualTo(Cloud.BUCKETS_MAX / 2 + 1), "a new key: the buckets idle a minute are forgotten");
            Assert.That(me.C.Buckets.Has("old0") || !me.C.Buckets.Has("new0"), Is.False);
            for (int i = me.C.Buckets.Count; i < Cloud.BUCKETS_MAX; i++)
                me.C.Bucket("more" + i, 1.0, 1.0);
            Assert.That(me.C.Bucket("last", 1.0, 1.0), Is.True);
            Assert.That(me.C.Buckets.Count, Is.EqualTo(1), "none idle: all of them are forgotten");
            Assert.That(me.C.Bucket("new0", 1.0, 1.0), Is.True, "a forgotten sender gets its burst again");
        }

        [Test]
        public void APlayersRankIsWhatThisPhoneKnowsOfThem()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            string id = NetSecurityUnitTests.Fake("rank")[0];
            Assert.That(me.C.PeerRank(id), Is.EqualTo(0), "nobody yet");
            me.C.Directory[id] = new GDict();
            Assert.That(me.C.PeerRank(id), Is.EqualTo(1), "a signed card held");
            me.C.Directory.Clear();
            me.C.QuickSeen[id] = 1L;
            Assert.That(me.C.PeerRank(id), Is.EqualTo(1), "heard searching");
            me.C.QuickSeen.Clear();
            me.Game.Profile["recent"] = new List<object> { "x", new GDict { { "id", Stranger } }, new GDict { { "id", id } } };
            Assert.That(me.C.PeerRank(id), Is.EqualTo(2), "a recent opponent");
            me.Game.Profile["recent"] = new List<object>();
            ((GDict)me.Game.Profile["friend_out"])[id] = new GDict { { "name", "X" } };
            Assert.That(me.C.PeerRank(id), Is.EqualTo(2), "asked to be friends");
            ((GDict)me.Game.Profile["friend_out"]).Erase(id);
            me.Game.AddFriend(id, "PAL");
            Assert.That(me.C.PeerRank(id), Is.EqualTo(2), "a friend");
        }

        [Test]
        public void TheSignedTextsAndThePresenceRule()
        {
            Assert.That(Cloud.HelloText("ab12", "WOLF", "neon", true, 1764950400123), Is.EqualTo("hi|ab12|WOLF|neon|1|1764950400123"));
            Assert.That(Cloud.HelloText("ab12", "WOLF", "neon", false, 5), Is.EqualTo("hi|ab12|WOLF|neon|0|5"));
            Assert.That(Cloud.ByeText("ab12", 7), Is.EqualTo("bye|ab12|7"));
            Assert.That(Cloud.PresenceNeeded(1, 1000000000), Is.True, "anyone listed");
            Assert.That(Cloud.PresenceNeeded(0, Cloud.PEER_TIMEOUT_MS - 1), Is.True, "anyone heard lately");
            Assert.That(Cloud.PresenceNeeded(0, Cloud.PEER_TIMEOUT_MS), Is.False, "alone");
        }

        [Test]
        public void TheAnnounceIsSignedAndEachOneIsLater()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1);
            me.Game.Profile["name"] = "ACE";
            me.Game.Profile["bundle"] = "neon";
            GDict a = me.C.HelloMsg();
            GDict b = me.C.HelloMsg();
            Assert.That(GV.Int(a["ts"]), Is.EqualTo(clock.UnixMs), "its time: the wall clock in ms");
            Assert.That(GV.Int(b["ts"]), Is.EqualTo(clock.UnixMs + 1), "each one later than the last");
            Assert.That(GV.Str(a["name"]) == "ACE" && GV.Str(a["bundle"]) == "neon" && GV.Str(a["pk"]) == me.C.PkPem && GV.Str(a["id"]) == me.Id, Is.True);
            Assert.That(Cloud.VerifySigned(me.C.PkPem, Cloud.HelloText(me.Id, "ACE", "neon", false, GV.Int(b["ts"])), GV.Str(b["sig"])), Is.True);
            me.C.Peers[Stranger] = Listed(clock.TicksMs);
            Assert.That(me.C.HelloMsg().Has("nw"), Is.False);
            // the bye shares the clock: later than the last announce
            me.C.SayBye();
            Assert.That(GV.Int(me.Lobby("bye")[0]["ts"]), Is.EqualTo(clock.UnixMs + 3));
        }

        /// [C#] What the lobby announce says of this phone, and signs, is GameState.ProfileToShare()'s (the data lane's
        /// carry-over rule 1; Cloud.Lobby.cs's top): a profile that did not verify never leaves the phone, whatever this
        /// run changed in it: its name goes as a new install's profile would hold it (cleaned), its outfit is a new
        /// install's. The announce goes to the whole lobby, every PRESENCE_S. (The challenge: CloudQuickMatchTests; the
        /// team invite: CloudTeamsTests; the card and the friend request: CloudCardsTests.)
        [Test]
        public void AnAnnounceCarriesOnlyWhatTheProfileMayShare()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1);
            me.Files.Files[GameState.PROFILE_PATH] = GStr.Utf8("{\"name\": \"OLD TIMER\", \"bundle\": \"default\", \"_sig\": \"0000\"}");
            me.Game.LoadAll();
            Assert.That(me.Game.ProfileVerified, Is.False, "(the edited file did not verify)");
            me.Game.Profile["name"] = " old timer ";      // (the profile holds these now; what may leave the phone is cleaned)
            me.Game.Profile["bundle"] = "edited";
            GDict shared = me.Game.ProfileToShare();
            Assert.That(GV.Str(shared["name"]) == "OLD TIMER" && GV.Str(shared["bundle"]) == "default", Is.True, "(what may leave the phone)");
            GDict hi = me.C.HelloMsg();
            Assert.That(GV.Str(hi["name"]) == "OLD TIMER" && GV.Str(hi["bundle"]) == "default", Is.True,
                "the announce carries the name as it may leave the phone and a new install's outfit: " + GodotJson.Stringify(hi));
            Assert.That(Cloud.VerifySigned(me.C.PkPem, Cloud.HelloText(me.Id, "OLD TIMER", "default", false, GV.Int(hi["ts"])), GV.Str(hi["sig"])),
                Is.True, "... and signs them");
            me.Forget();
            me.C.AnnounceSoon(0.0);
            me.C.TickPresence(0.016, clock.TicksMs);
            List<GDict> said = me.Lobby();
            Assert.That(said.Count == 1 && GV.Str(said[0]["name"]) == "OLD TIMER" && GV.Str(said[0]["bundle"]) == "default", Is.True,
                "the announce on the wire is the same: " + (said.Count > 0 ? GodotJson.Stringify(said[0]) : "none"));
            var other = new LobbyPhone(clock, 2, lobby: false);
            Hear(other, said[0]);
            Assert.That(other.C.Peers.Has(me.Id) && GV.Str(Peer(other, me.Id)["name"]) == "OLD TIMER" && GV.Str(Peer(other, me.Id)["bundle"]) == "default",
                Is.True, "the others list it so (its signature checks out over what it carries)");
        }

        [Test]
        public void APhoneThatListsAPlayerAlreadyTakesOnlyANewerAnnounce()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var other = new LobbyPhone(clock, 2, lobby: false);
            GDict first = other.C.HelloMsg();
            GDict second = other.C.HelloMsg();
            me.C.OnLobby(second);
            me.C.OnLobby(first);                 // (both wait: the first is not checked yet)
            Assert.That(me.C.HiNew.Count, Is.EqualTo(2));
            me.C.TickHellos();
            Assert.That(GV.Int(Peer(me, other.Id)["ts"]), Is.EqualTo(GV.Int(second["ts"])), "the older one, checked later, changes nothing");
            Assert.That(GV.Int(Peer(me, other.Id)["seen"]), Is.EqualTo(clock.TicksMs));
            Assert.That(GV.Str(Peer(me, other.Id)["bundle"]), Is.EqualTo("default"));
            GDict odd = other.C.HelloMsg();
            odd["bundle"] = "no-such-outfit";
            odd["sig"] = other.C.Sign(Cloud.HelloText(other.Id, GV.Str(odd["name"]), "no-such-outfit", false, GV.Int(odd["ts"])));
            Hear(me, odd);
            Assert.That(GV.Str(Peer(me, other.Id)["bundle"]), Is.EqualTo("default"), "an outfit this build does not have shows as the first one");
        }

        [Test]
        public void ACloudWithoutAGameStateTakesNoPartInTheLobby()
        {
            // [C#] The relay lane's own tests make a Cloud without a GameState (they run the link, not the game): it
            // never announces, says no bye and reads no announce and no inbox message. The game's Cloud has one.
            FakeClock clock = NewClock();
            var other = new LobbyPhone(clock, 2);
            var ws = new FakeWebSocketPeer { State = WsState.Open };
            var c = new Cloud(new FakeNetFactory(), clock, new MemoryFileStore(), null, new FakeServerLink(), new RecordingLog());
            c.UseKey(RelayGolden.Key(1));
            c.Ws = ws;
            c.Connected = true;
            c.WantLobby = true;
            c.AnnounceSoon(0.0);
            c.TickPresence(0.016, clock.TicksMs);
            c.SayBye();
            c.OnLobby(other.C.HelloMsg());
            c.TickHellos();
            c.OnInbox(new GDict { { "t", "can" }, { "from", other.Id } });
            c.SayGoodbye();
            int publishes = 0;
            foreach (byte[] msg in ws.Sent)
            {
                foreach (byte[] p in Mqtt.Split(msg))
                    publishes += (p[0] & 0xF0) == 0x30 ? 1 : 0;
            }
            foreach (byte[] p in c.OutQ)
                publishes += (p[0] & 0xF0) == 0x30 ? 1 : 0;
            Assert.That(publishes, Is.EqualTo(0), "no announce, no bye");
            Assert.That(c.Peers.IsEmpty() && c.HiNew.Count == 0 && c.HiKnown.Count == 0 && c.Buckets.IsEmpty() && c.InboxBudget == 8.0, Is.True,
                "nothing read");
        }
    }
}
