using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Shop;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;

namespace WolfArena.Game.Online.Tests
{
    /// <summary>GUN COUNTER in an online match: the view is the counter's page's table (IShopTable), with what the room told.</summary>
    public class OnlineShopTests
    {
        double tick;
        MatchSession session;
        OnlineArenaView arena;
        readonly MatchRoomMessage msg = new MatchRoomMessage();
        MatchView View => session.Client.View;

        [SetUp]
        public void AViewOnASessionThatHearsTheTest()
        {
            Services.Reset();
            tick = 0;
            var go = new GameObject("Online counter (test)");
            session = go.AddComponent<MatchSession>();
            session.Clock = () => 0.0;
            session.Begin(new LoopbackNet(), "", "");       // (no socket: the room's word comes from the test)
            session.enabled = false;
            arena = go.AddComponent<OnlineArenaView>();
            arena.enabled = false;
            arena.Session = session;
            arena.TickClock = () => tick;
            arena.Bind();
        }

        [TearDown]
        public void NothingLeft()
        {
            if (session != null)
                Object.DestroyImmediate(session.gameObject);
            Services.Reset();
        }

        void Welcome(GunMode guns)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 2, Team = 0, Mode = (byte)MatchMode.Squad,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 8,
                Rounds = 4, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100,
                GunMode = (byte)guns, Gun = MatchProtocol.None,
            };
            Assert.That(View.OnWelcome(in w, 0.0), Is.True);
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            for (int s = 0; s < 8; s++)
                msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer {
                    Slot = (byte)s, Team = (byte)(s % 2), Flags = RosterFlags.Connected, Name = "P" + s, Outfit = "default" };
            Assert.That(View.OnMessage(msg, 0.0), Is.True);
        }

        void Round(MatchPhase phase, int round, uint start, uint end)
        {
            msg.Clear();
            msg.Type = RoomMsg.Round;
            MatchRound r = msg.Round;
            r.Phase = (byte)phase;
            r.Round = (byte)round;
            r.PhaseStart = start;
            r.PhaseEnd = end;
            r.Teams = 2;
            r.LastWinner = r.Gun = r.Picker = MatchProtocol.None;
            Assert.That(View.OnMessage(msg, 0.0), Is.True);
        }

        void Told(int points, byte gun, byte flags = 0)
        {
            msg.Clear();
            msg.Type = RoomMsg.Shop;
            msg.Shop.GotRound = 2000;
            msg.Shop.GotKills = 400;
            for (int s = 0; s < 8; s += 2)
                msg.Shop.Men[msg.Shop.Count++] = new MatchShopMan {
                    Slot = (byte)s, Points = (ushort)points, Gun = gun, GunOld = 255, GunPaid = 2000, Vest = 2 + 4 * 1, VestPaid = 600, Flags = flags };
            Assert.That(View.OnMessage(msg, 0.0), Is.True);
        }

        [Test]
        public void TheCounterIsTheOneTheRoomTells()
        {
            int came = 0;
            arena.CounterCame = () => came++;
            Welcome(GunMode.Counter);
            Assert.That(arena.ModeName, Is.EqualTo("GUN COUNTER"), "on the board and in the list of matches, as offline");
            Assert.That(arena.Shop, Is.Null, "no word of it yet");
            Assert.That(arena.ShopOpen, Is.False);
            Round(MatchPhase.Prep, 2, 0, 720);
            Told(2900, 6, ShopFlags.Helmet | ShopFlags.HelmetPaid | ShopFlags.Kits);
            Told(2400, 6, ShopFlags.Helmet | ShopFlags.HelmetPaid | ShopFlags.Kits | ShopFlags.Bags);
            Assert.That(came, Is.EqualTo(1), "its page is hung up once");
            Assert.That(arena.ShopOpen, Is.True);
            Assert.That(arena.ShopRound, Is.EqualTo(2));
            Assert.That(arena.ShopName(4), Is.EqualTo("P4"));
            tick = 120;
            Assert.That(arena.ShopLeft, Is.EqualTo(10.0).Within(0.05));
            ShopMan me = arena.Shop.Man(arena.ShopMe);
            Assert.That((me.Points, me.Gun, me.GunPaid, me.Vest, me.VestOld), Is.EqualTo((2400, 6, 2000, 2, 1)));
            Assert.That(me.Helmet && me.Kits && me.Bags && !me.Frag && !me.Ready, Is.True);
            Assert.That((me.GotRound, me.GotKills), Is.EqualTo((2000, 400)));
            Assert.That(arena.Shop.Man(1), Is.Null, "nothing of the other side");
            Assert.That(arena.Shop.Man(4).Points, Is.EqualTo(2400));
            Round(MatchPhase.Fight, 2, 720, 6000);
            Assert.That(arena.ShopOpen, Is.False, "the fight: it is closed");
        }

        [Test]
        public void ItWaitsBehindTheCoverAndTheRoomsWordCounts()
        {
            Welcome(GunMode.Counter);
            Round(MatchPhase.Prep, 1, 0, 720);
            Told(500, 255);
            arena.Covered = true;
            Assert.That(arena.ShopOpen, Is.False);
            arena.Covered = false;
            Assert.That(arena.ShopOpen, Is.True);
            arena.Shop.Order(arena.ShopMe, ShopRules.BAGS);     // (shown at once, but the room did not take it)
            arena.BindHud(new OnlineArenaViewTests.ArenaHud());
            var no = new MatchRefused { Code = MatchErrorCode.BadPick, About = ClientMsg.Pick };
            arena.TellRefused(in no);
            Assert.That(arena.Shop.Man(arena.ShopMe).Points, Is.EqualTo(500));
            Assert.That(arena.Shop.Man(arena.ShopMe).Bags, Is.False);
        }

        [Test]
        public void TheRoomsAnswerToAnOrderIsCountedOnce()
        {
            Welcome(GunMode.Counter);
            Round(MatchPhase.Prep, 2, 0, 720);
            Told(3000, 255);
            int yes = arena.ShopYes, no = arena.ShopNo;
            Told(3000, 255);
            Assert.That((arena.ShopYes, arena.ShopNo), Is.EqualTo((yes, no)), "a mate bought: his own line is as before");
            Told(1000, 7);
            Assert.That((arena.ShopYes, arena.ShopNo), Is.EqualTo((yes + 1, no)));
            arena.TellRefused(new MatchRefused { About = ClientMsg.Pick, Code = MatchErrorCode.BadPick });
            Assert.That((arena.ShopYes, arena.ShopNo), Is.EqualTo((yes + 1, no + 1)), "refused: never both");
        }

        [Test]
        public void ARoomWithoutOneHasNoTable()
        {
            Welcome(GunMode.Pick);
            Assert.That(arena.ModeName, Is.Not.EqualTo("GUN COUNTER"));
            Round(MatchPhase.Prep, 1, 0, 600);
            Assert.That(arena.Shop, Is.Null);
            Assert.That(arena.ShopOpen, Is.False);
        }
    }
}
