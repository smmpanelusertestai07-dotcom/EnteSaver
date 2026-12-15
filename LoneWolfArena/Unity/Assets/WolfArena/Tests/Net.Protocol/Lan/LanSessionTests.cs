// The lan lane, STEP 3: LanSession, game.gd's Game.session = lan as the arena reads it (the duelnet lane's ISession by its
// names), engine-free over two Lans paired on the local network in memory (LanFakes): every member is its Lan's Cloud's,
// events added to it are the Cloud's own (so the arena listening there is the Cloud's arena listening), and what the
// LAN changes is kept (Local, no resume after a restart, the LOCAL tag). Its members are checked by name against
// ISession's, which the Game side's LanArenaSession (TODO(duelnet)) then only declares.
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    public class LanSessionTests
    {
        FakeClock clock;
        RecordingLog log;
        FakeNetwork net;
        Lan host, guest;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            clock = new FakeClock { TicksUs = 100_000_000 };
            log = new RecordingLog();
            net = new FakeNetwork();
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        Lan Phone(string ip, string key, string name)
        {
            var files = new MemoryFileStore();
            var game = new GameState(files, clock, null, log);
            game.Profile["name"] = name;
            var lan = new Lan(new FakeLanNet(net, ip), clock, files, game, null, log, null);
            lan.Ready();
            lan.Cloud.UseKey(LanGolden.Key(key));
            return lan;
        }

        void Frame()
        {
            clock.TicksUs += 16_000;
            host.Process(0.016);
            guest.Process(0.016);
        }

        bool Until(Func<bool> done, double seconds)
        {
            for (int i = 0; i < (int)Math.Ceiling(seconds / 0.016) && !done(); i++)
                Frame();
            return done();
        }

        void Paired()
        {
            host = Phone("192.168.1.10", "key1_private", "NORTH WOLF");
            guest = Phone("192.168.1.20", "key2_private", "SOUTH WOLF");
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 3.0), Is.True);
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Assert.That(Until(() => host.Cloud.InSession && guest.Cloud.InSession, 5.0), Is.True);
        }

        [Test]
        public void TheSessionIsItsLansCloud()
        {
            Paired();
            var hs = new LanSession(host);
            var gs = new LanSession(guest);
            Assert.That(hs.Lan, Is.SameAs(host));
            Assert.That(hs.InSession && gs.InSession, Is.True);
            Assert.That(hs.IsHost, Is.True);
            Assert.That(gs.IsHost, Is.False);
            Assert.That(hs.Local && gs.Local, Is.True, "Game.local_match()");
            Assert.That(hs.MyId, Is.EqualTo(host.Cloud.MyId));
            Assert.That(hs.Opponent, Is.SameAs(host.Cloud.Opponent));
            Assert.That(GV.Str(gs.Opponent.Get("name")), Is.EqualTo("NORTH WOLF"));
            Assert.That(hs.Queue, Is.SameAs(host.Cloud.Queue));
            Assert.That(hs.Resumed, Is.False);
            Assert.That(hs.ResumeNote, Is.SameAs(host.Cloud.ResumeNote));
            Assert.That(hs.RejoinNotice, Is.SameAs(host.Cloud.RejoinNotice));
            Assert.That(hs.StateInterval, Is.EqualTo(0.05), "20 states a second");
            Assert.That(hs.LastStateSentMs, Is.EqualTo(host.Cloud.LastStateSentMs));
            Assert.That(hs.RelayRtt, Is.EqualTo(-1), "no relay in a local match");
            Assert.That(hs.ResumeAllowed(), Is.False, "a local match is not entered again after a restart");
            Assert.That(hs.LinkTag(), Is.EqualTo("LOCAL"));
            Assert.That(hs.AppPaused(), Is.False);
            Assert.That(hs.Rejoining(), Is.False);
            Assert.That(hs.MatchSeed("zone"), Is.EqualTo(gs.MatchSeed("zone")), "both phones get the same seed");
            Assert.That(hs.SendChat("hi"), Is.EqualTo("OFF"), "TODO(STEP 4): the match room's talk");
            Assert.That(hs.SendQuick(1), Is.EqualTo("OFF"));
            Assert.That(hs.SendSticker(1), Is.EqualTo("OFF"));
        }

        [Test]
        public void TheMatchTrafficGoesThroughTheSession()
        {
            Paired();
            var hs = new LanSession(host);
            var gs = new LanSession(guest);
            var hostEvents = new List<string>();
            var guestEvents = new List<string>();
            var guestStates = new List<float[]>();
            Action<string, List<object>> onHost = (k, d) => hostEvents.Add(k + " " + GodotJson.Stringify(d));
            hs.EventReceived += onHost;
            gs.EventReceived += (k, d) => guestEvents.Add(k + " " + GodotJson.Stringify(d));
            gs.StateReceived += guestStates.Add;
            float[] at = { 1.5f, 0f, -12.25f, 0.5f, 3.14159f, 100f, 1f, 0f, 0f, 0f };
            Assert.That(hs.SendState(at), Is.True);
            hs.SendEvent("hit", new List<object> { 25.5, "head" });
            gs.SendEvent("ready");
            for (int i = 0; i < 6; i++)
                Frame();
            Assert.That(guestStates.Count, Is.EqualTo(1), "the host's state on the guest");
            Assert.That(guestEvents, Is.EqualTo(new[] { "hit [25.5,\"head\"]" }));
            Assert.That(hostEvents, Is.EqualTo(new[] { "ready []" }), "send_event(kind): data []");
            // An event the arena stopped listening to is no longer its (the Cloud's own handler list).
            hs.EventReceived -= onHost;
            gs.SendEvent("ready");
            for (int i = 0; i < 6; i++)
                Frame();
            Assert.That(hostEvents.Count, Is.EqualTo(1));
            Assert.That(hs.MatchPing(), Is.EqualTo(host.Cloud.MatchPing()));
            Assert.That(hs.PeerRtt, Is.EqualTo(host.Cloud.PeerRtt));
        }

        [Test]
        public void EndingTheSessionIsLeftOnTheOtherPhone()
        {
            Paired();
            var hs = new LanSession(host);
            var gs = new LanSession(guest);
            var hostEnded = new List<string>();
            var guestEnded = new List<string>();
            hs.SessionEnded += hostEnded.Add;
            gs.SessionEnded += guestEnded.Add;
            hs.EndSession();
            Assert.That(hostEnded, Is.EqualTo(new[] { "left" }), "end_session(): \"left\"");
            Assert.That(hs.InSession, Is.False);
            Assert.That(hs.LastEndReason, Is.EqualTo("left"));
            Assert.That(Until(() => guestEnded.Count > 0, 2.0), Is.True);
            Assert.That(guestEnded, Is.EqualTo(new[] { "left" }));
            Assert.That(gs.InSession, Is.False);
        }

        [Test]
        public void ItHasEveryMemberOfTheArenasSession()
        {
            // duelnet's ISession (Game/Arena/ISession.cs on its branch): name -> what it is, its signature.
            var expected = new Dictionary<string, string>
            {
                ["InSession"] = "Boolean", ["IsHost"] = "Boolean", ["Local"] = "Boolean", ["MyId"] = "String",
                ["Opponent"] = "GDict", ["Queue"] = "List`1", ["Resumed"] = "Boolean", ["ResumeNote"] = "GDict",
                ["LastEndReason"] = "String", ["RejoinNotice"] = "List`1", ["StateInterval"] = "Double",
                ["LastStateSentMs"] = "Int64", ["PeerRtt"] = "Int64", ["RelayRtt"] = "Int64",
            };
            Type t = typeof(LanSession);
            foreach (KeyValuePair<string, string> p in expected)
            {
                PropertyInfo pi = t.GetProperty(p.Key, BindingFlags.Public | BindingFlags.Instance);
                Assert.That(pi, Is.Not.Null, p.Key);
                Assert.That(pi.PropertyType.Name, Is.EqualTo(p.Value), p.Key);
                Assert.That(pi.CanRead, Is.True, p.Key);
            }
            foreach (string e in new[] { "EventReceived", "StateReceived", "SessionEnded", "PeerAwayChanged", "ChatFrom", "StickerFrom" })
                Assert.That(t.GetEvent(e, BindingFlags.Public | BindingFlags.Instance), Is.Not.Null, e);
            Assert.That(t.GetEvent("EventReceived").EventHandlerType, Is.EqualTo(typeof(Action<string, List<object>>)));
            Assert.That(t.GetEvent("StateReceived").EventHandlerType, Is.EqualTo(typeof(Action<float[]>)));
            Assert.That(t.GetEvent("SessionEnded").EventHandlerType, Is.EqualTo(typeof(Action<string>)));
            Assert.That(t.GetEvent("PeerAwayChanged").EventHandlerType, Is.EqualTo(typeof(Action<string, bool>)));
            Assert.That(t.GetEvent("ChatFrom").EventHandlerType, Is.EqualTo(typeof(Action<string, string, bool>)));
            Assert.That(t.GetEvent("StickerFrom").EventHandlerType, Is.EqualTo(typeof(Action<long, string>)));
            var methods = new Dictionary<string, Type[]>
            {
                ["SendEvent"] = new[] { typeof(string), typeof(List<object>) },
                ["SendState"] = new[] { typeof(float[]) },
                ["EndSession"] = new[] { typeof(string) },
                ["Rejoining"] = Type.EmptyTypes,
                ["Rejoined"] = Type.EmptyTypes,
                ["MatchSeed"] = new[] { typeof(string) },
                ["NoteMatch"] = new[] { typeof(bool), typeof(long), typeof(long), typeof(string), typeof(long), typeof(string), typeof(string) },
                ["MatchRecorded"] = Type.EmptyTypes,
                ["AppPaused"] = Type.EmptyTypes,
                ["ResumeAllowed"] = Type.EmptyTypes,
                ["MatchPing"] = Type.EmptyTypes,
                ["LinkTag"] = Type.EmptyTypes,
                ["SendChat"] = new[] { typeof(string), typeof(bool) },
                ["SendQuick"] = new[] { typeof(long), typeof(bool) },
                ["SendSticker"] = new[] { typeof(long) },
            };
            foreach (KeyValuePair<string, Type[]> m in methods)
                Assert.That(t.GetMethod(m.Key, BindingFlags.Public | BindingFlags.Instance, null, m.Value, null), Is.Not.Null, m.Key);
            Assert.That(t.IsSealed, Is.False, "the Game side's LanArenaSession derives from it");
            Assert.Throws<ArgumentNullException>(() => new LanSession(null));
        }
    }
}
