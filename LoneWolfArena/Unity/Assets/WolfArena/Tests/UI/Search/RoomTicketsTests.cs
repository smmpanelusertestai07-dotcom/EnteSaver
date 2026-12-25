// matchmake lane, tests only: Assets/WolfArena/Tests/UI/Search/RoomTicketsTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/RoomTickets.cs and the group half of LobbyOnline.cs on a fake ticket desk (the local match stack's
// answers): the ticket bodies against design/MATCH_SERVER.txt TICKETS (quick {q, mode, proto, numbers, group?, outfit?},
// custom {q, proto, numbers, code, team?, rules?, start?, outfit?}, paid {q, proto, numbers, tid, outfit?}); a custom
// room's START (RoomsHooks.TicketStart: "new" with the rules, the code with the host's team, start once every player is
// in or after JOIN_S with both sides, else nobody: CANNOT START / BOTH TEAMS NEED A PLAYER, a SOLO room's DUEL
// CANCELLED); a paid room's {tid}; a room player's join; the group's DUEL (the leader's room; DUEL_NOT_TAKEN; CANNOT BE
// REACHED for a blocked player); an accepted challenge (DUEL CANCELLED); tests/group_lobby_check.gd's _start_and_search
// (a DUO group of 3 offline: OFFLINE; of 2: PLAYERS 2/4 in the tab with the group's accounts, search_found 3 shows 3/4,
// X stops it; a member's tab PLAYERS 5/8 with no X, its phone asking with the same accounts, once per search of its
// leader's); a room ticket stops the searches first (_mm_stop); only the room's host starts it, in a room; a group of 3
// pressing DUO after SQUAD (its own 2 VS 1) or SQUAD after DUO (a search: set_group_mode first) and the mode pick's
// rules; a DUEL that waits in its own lobby only; a second seat while a match loads (_match_loading); the group's match
// that did not start or is over back to idle (_multi_abort, _multi_reset). Nothing here talks to a network.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Map;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Tests
{
    public class RoomTicketsTests
    {
        const string CODE = "123456";
        TicketDesk desk;
        FakeLobby lobby;
        FakeAudio audio;
        GameState game;
        Cloud cloud;
        UiFonts fonts;
        LobbyOnline online;
        readonly List<string> codes = new List<string>();
        readonly List<string> ended = new List<string>();

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            BanNotice.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            audio = new FakeAudio();
            Services.Register<IAudio>(audio);
            game = SearchGame.Make();
            Services.Register(game);
            desk = new TicketDesk();
            lobby = new FakeLobby();
            cloud = null;
            online = new LobbyOnline(desk.NewSearch, () => cloud);
            RoomTickets.Online = online;
            codes.Clear();
            ended.Clear();
            RoomTickets.CodeReady += (kind, code) => codes.Add(kind + " " + code);
            RoomTickets.Ended += (kind, why) => ended.Add(kind + " | " + why);
        }

        [TearDown]
        public void TearDown()
        {
            BanNotice.ResetForTests();
            RoomTickets.ResetForTests();
            RoomsHooks.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Cloud NewCloud() => new Cloud(null, null, null, null, null, null);

        /// A group (or room) of team size `size` led by `leader`, this phone "a", the members a, b, c ... one for each of
        /// `teams` (its team), online. Each member is one as net_group.gd keeps it ({id, name, bundle, team, slot}): the
        /// leader's roster (Cloud's _roster_msg: NetGroup.PackMembers) carries every member's outfit.
        static void Group(Cloud c, string leader, long size, params long[] teams)
        {
            var members = new List<object>();
            for (int i = 0; i < teams.Length; i++)
            {
                var m = new GDict();
                m["id"] = ((char)('a' + i)).ToString();
                m["name"] = "PLAYER " + ((char)('A' + i)).ToString();
                m["bundle"] = "default";
                m["team"] = teams[i];
                m["slot"] = (long)i;
                members.Add(m);
            }
            var g = new GDict();
            g["gid"] = "g1";
            g["leader"] = leader;
            g["size"] = size;
            g["members"] = members;
            c.Group = g;
            c.MyId = "a";
            c.Status = "online";
        }

        /// A custom room's wait answer: {wait, retry_ms, code, owner, members: [{name, team, owner}]} (the first the
        /// owner).
        void RoomAnswer(string code, bool owner, params long[] teams)
        {
            var members = new List<object>();
            for (int i = 0; i < teams.Length; i++)
            {
                var m = new GDict();
                m["name"] = "P" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                m["team"] = teams[i];
                m["owner"] = i == 0;
                members.Add(m);
            }
            var d = new GDict();
            d["wait"] = true;
            d["retry_ms"] = 500L;
            d["code"] = code;
            d["owner"] = owner;
            d["members"] = members;
            desk.Answer(new ServerReply { Ok = true, Data = d });
        }

        static SortedSet<string> KeysOf(GDict d)
        {
            var keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> kv in d)
                keys.Add(kv.Key);
            return keys;
        }

        static void Keys(GDict ask, params string[] keys)
        {
            SortedSet<string> have = KeysOf(ask);
            if (have.Contains("q"))                     // [sp-e2e] an ask as sent says this port's app too (MatchSearch.APP_KEY),
            {                                           // and which maps this game has (MAPS_KEY)
                Assert.That(ask.Get(MatchSearch.APP_KEY), Is.EqualTo(MatchSearch.APP), "TICKETS: this port's app");
                have.Remove(MatchSearch.APP_KEY);
                Assert.That(ask.Get(MatchSearch.MAPS_KEY), Is.EqualTo(Maps.Ids), "TICKETS: the maps");
                have.Remove(MatchSearch.MAPS_KEY);
            }
            Assert.That(have, Is.EquivalentTo(keys), "TICKETS: the body's fields");
        }

        /// The members' teams in roster order.
        static long[] Teams(Cloud c)
        {
            var members = (List<object>)c.Group["members"];
            var teams = new long[members.Count];
            for (int i = 0; i < teams.Length; i++)
                teams[i] = GV.Int(((GDict)members[i]).Get("team", -1L));
            return teams;
        }

        bool StartAsked()
        {
            foreach (GDict a in desk.Asks)
                if (GV.Truthy(a.Get("start", false)))
                    return true;
            return false;
        }

        /// `frames` of 0.5 s, each open ask (not the START's) answered with the room as `teams` say.
        void Run(int frames, string code, params long[] teams)
        {
            for (int i = 0; i < frames; i++)
            {
                online.Process(0.5);
                if (desk.Open > 0 && !StartAsked())
                    RoomAnswer(code, true, teams);
            }
        }

        string Notice() => lobby.Find("NoticeText")?.text;

        // ------------------------------------------------------------------------------------- the bodies

        [Test]
        public void TheTicketBodiesAreTheMatchServersTickets()
        {
            GDict rules = RoomRules.Classic(2, "FRIDAY BRAWL");
            GDict first = RoomTicket.NewBody(rules, "wolf_red");
            Keys(first, "code", "numbers", "outfit", "proto", "rules");
            Assert.That(first["code"], Is.EqualTo("new"));
            Assert.That(first["rules"], Is.EqualTo(RoomRules.Text(rules)), "room_rules.gd text()");
            Assert.That(((string)first["rules"]).Length, Is.LessThanOrEqualTo(400), "wa-api's RULES_TEXT_MAX");
            Assert.That(first["proto"], Is.EqualTo((long)MatchProtocol.Proto));
            Assert.That(first["numbers"], Is.EqualTo((long)MatchProtocol.Numbers));
            Keys(RoomTicket.NewBody(new GDict(), ""), "code", "numbers", "proto");
            GDict join = RoomTicket.CodeBody(CODE, 1, false, "");
            Keys(join, "code", "numbers", "proto", "team");
            Assert.That(join["team"], Is.EqualTo(1L));
            GDict start = RoomTicket.CodeBody(CODE, 0, true, "wolf_red");
            Keys(start, "code", "numbers", "outfit", "proto", "start", "team");
            Assert.That(start["start"], Is.EqualTo(true));
            Keys(RoomTicket.CodeBody(CODE, -1, false, ""), "code", "numbers", "proto");
            Keys(RoomTicket.PaidBody("0123456789abcdef", ""), "numbers", "proto", "tid");
            Assert.That(RoomTicket.IsCode(CODE) && !RoomTicket.IsCode("12345") && !RoomTicket.IsCode("12a456") && !RoomTicket.IsCode("new")
                && !RoomTicket.IsCode(null), Is.True);
        }

        // ------------------------------------------------------------------------------------- a custom room's START

        [Test]
        public void ARoomsStartAsksNewThenItsCodeWithTheHostsTeamThenStartsWhenAllAreIn()
        {
            GDict rules = RoomRules.Classic(2, "FRIDAY BRAWL");
            cloud = NewCloud();
            Group(cloud, "a", 2, 1, 0, 0);          // (the host on ORANGE, two players on BLUE)
            cloud.RoomCode = "777777";
            cloud.RoomRules = rules;
            online.Attach(lobby);
            RoomsHooks.TicketStart = online.TicketStart;
            Assert.That(RoomsHooks.StartMatch(null, false), Is.EqualTo(""), "THE ONE TICKET HOOK");
            Keys(desk.Asks[0], "code", "numbers", "outfit", "proto", "q", "rules");
            Assert.That(desk.Asks[0]["code"], Is.EqualTo("new"));
            Assert.That(desk.Asks[0].Has("mode"), Is.False, "no mode in a custom room's ask");
            RoomAnswer(CODE, true, 0);
            online.Process(0.1);
            Assert.That(codes, Is.EqualTo(new[] { "room " + CODE }), "the code for the room's players (LobbyRoomStartTests: how it reaches them)");
            Keys(desk.Last, "code", "numbers", "outfit", "proto", "q", "team");
            Assert.That(desk.Last["code"], Is.EqualTo(CODE));
            Assert.That(desk.Last["team"], Is.EqualTo(1L), "the host's own team");
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(TeamSearch.STARTING_TEXT), "a match is starting");
            RoomAnswer(CODE, true, 1, 0);
            Run(2, CODE, 1, 0);
            Assert.That(StartAsked(), Is.False, "two of three: not yet");
            Run(1, CODE, 1, 0, 0);
            online.Process(0.1);
            Assert.That(StartAsked(), Is.True, "every player in, both sides: START");
            Keys(desk.Last, "code", "numbers", "outfit", "proto", "q", "start", "team");
            desk.Seat(2);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "the online match loads");
            Assert.That(game.TeamMatch.Get("size"), Is.EqualTo(2L));
            Assert.That(RoomRules.Text(game.RoomRules), Is.EqualTo(RoomRules.Text(rules)), "Game.room_rules: the room's");
            Assert.That(audio.Played, Does.Contain(("match_found", LobbyOnline.FOUND_DB)));
            Assert.That(Searches.TakeSeated(), Is.Not.Null, "the seat goes to the match scene");
            Assert.That(online.RoomBusy(), Is.False);
        }

        [Test]
        public void AfterJoinSTheRoomStartsWithThoseInWhenBothSidesHaveOne()
        {
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0, 1);
            cloud.RoomCode = "777777";
            online.Attach(lobby);
            Assert.That(online.TicketStart(), Is.EqualTo(""));
            Keys(desk.Asks[0], "code", "numbers", "outfit", "proto", "q");
            RoomAnswer(CODE, true, 0);
            online.Process(0.0);
            Run((int)(RoomTicket.JOIN_S / 0.5) - 1, CODE, 0, 1);
            Assert.That(StartAsked(), Is.False, "two of three: waited for the third");
            Run(2, CODE, 0, 1);
            Assert.That(StartAsked(), Is.True, "JOIN_S over: START with those in");
        }

        [Test]
        public void APlayerWhoLeftTheRoomIsNeitherWaitedForNorCounted()
        {
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0, 1, 1);
            cloud.RoomCode = "777777";
            online.Attach(lobby);
            Assert.That(online.TicketStart(), Is.EqualTo(""));
            RoomAnswer(CODE, true, 0);
            online.Process(0.0);
            Run(1, CODE, 0, 0, 1);
            online.Process(0.1);
            RoomTicket t = online.Room;
            Assert.That((t.Present, t.Expected), Is.EqualTo((3, 4)));
            t.Await(1, 2);                          // one of the three that are in leaves; the match server has it a moment longer
            Assert.That(t.Expected, Is.EqualTo(3));
            online.Process(0.1);
            Assert.That(StartAsked(), Is.False, "three there, but one of them left: the fourth is still waited for");
            Run(8, CODE, 0, 1);
            Assert.That(StartAsked(), Is.False);
            t.Await(1, 2);                          // (each frame says the same)
            Run(1, CODE, 0, 1, 1);
            online.Process(0.1);
            Assert.That(StartAsked(), Is.True, "all who stayed are in");
        }

        [Test]
        public void ARoomWithASideEmptyAtJoinSCannotStart()
        {
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0);
            cloud.RoomCode = "777777";
            online.Attach(lobby);
            online.TicketStart();
            RoomAnswer(CODE, true, 0);
            online.Process(0.0);
            Run((int)(RoomTicket.JOIN_S / 0.5) + 1, CODE, 0, 0);
            Assert.That(StartAsked(), Is.False);
            Assert.That(desk.Leaves, Is.EqualTo(1), "out of the room: it goes");
            Assert.That(lobby.Texts(), Does.Contain(RoomTickets.CANNOT_START));
            Assert.That(Notice(), Is.EqualTo(RoomTickets.BOTH_TEAMS));
            Assert.That(ended, Is.EqualTo(new[] { "room | " + RoomTickets.BOTH_TEAMS }), "TODO(rooms): the room page hears it");
            Assert.That(online.RoomBusy(), Is.False);
        }

        [Test]
        public void ASoloRoomsGuestWhoNeverCameCancelsTheDuel()
        {
            cloud = NewCloud();
            Group(cloud, "a", 1, 0, 1);
            cloud.RoomCode = "777777";
            var guest = (GDict)((List<object>)cloud.Group["members"])[1];
            guest["name"] = "NIGHTFOX";
            cloud.RoomGuest = guest;
            online.Attach(lobby);
            Assert.That(online.TicketStart(), Is.EqualTo(""));
            Assert.That(online.Room.Expected, Is.EqualTo(2), "the host and its guest");
            RoomAnswer(CODE, true, 0);
            online.Process(0.0);
            Assert.That(desk.Last["team"], Is.EqualTo(0L));
            Run((int)(RoomTicket.JOIN_S / 0.5) + 1, CODE, 0);
            Assert.That(StartAsked(), Is.False);
            Assert.That(lobby.Texts(), Does.Contain(RoomTickets.DUEL_CANCELLED), "_on_net_invite_failed");
            Assert.That(Notice(), Is.EqualTo("NIGHTFOX could not be reached: the duel did not start."));
            Assert.That(ended, Is.EqualTo(new[] { "room | NIGHTFOX could not be reached: the duel did not start." }));
        }

        [Test]
        public void APaidRoomsStartAsksItsTidNeverAFreeRoom()
        {
            cloud = NewCloud();
            Group(cloud, "a", 1, 0, 1);
            cloud.RoomCode = "777777";
            cloud.RoomTid = "0123456789abcdef";
            online.Attach(lobby);
            Assert.That(online.TicketStart(), Is.EqualTo(""));
            Keys(desk.Asks[0], "numbers", "outfit", "proto", "q", "tid");
            Assert.That(desk.Asks[0]["tid"], Is.EqualTo("0123456789abcdef"));
            desk.Fail("state");
            Assert.That(lobby.Texts(), Does.Contain(RoomTickets.CANNOT_START));
            Assert.That(Notice(), Is.EqualTo("THIS CHALLENGE IS CLOSED\nIF NOBODY PLAYED IT, EVERY ENTRY FEE COMES BACK BY ITSELF."), "the server decides");
            Assert.That(desk.Asks.FindAll(a => a.Has("code")), Is.Empty, "no free room in its place");
        }

        [Test]
        public void TicketStartsRefusals()
        {
            Assert.That(online.TicketStart(), Is.EqualTo(RoomTickets.NOT_READY), "no Cloud");
            cloud = NewCloud();
            Group(cloud, "a", 1, 0, 1);
            Assert.That(online.TicketStart(), Is.EqualTo(RoomTickets.NOT_READY), "no lobby to load the match (TODO(lobby): Attach)");
            online.Attach(lobby);
            Assert.That(online.TicketStart(), Is.EqualTo(RoomTickets.ONLY_HOST), "room_start: a leader whose group is no room");
            Assert.That(desk.Asks, Is.Empty);
            cloud.RoomCode = "777777";
            cloud.Group["leader"] = "b";
            Assert.That(online.TicketStart(), Is.EqualTo(RoomTickets.ONLY_HOST), "room_start: the host's START only");
            cloud.Group["leader"] = "a";
            cloud.InSession = true;
            Assert.That(online.TicketStart(), Is.EqualTo(TeamSearch.STARTING_TEXT));
            cloud.InSession = false;
            Assert.That(online.TicketStart(), Is.EqualTo(""));
            Assert.That(online.TicketStart(), Is.EqualTo(TeamSearch.STARTING_TEXT), "one at a time");
            var bare = new LobbyOnline(() => null, () => cloud);
            bare.Attach(lobby);
            Assert.That(bare.TicketStart(), Is.EqualTo(ServerApi.CLOSED_TEXT), "no server");
        }

        // ------------------------------------------------------------------------------------- a room's players

        [Test]
        public void ARoomsPlayerAsksWithTheCodeAndItsTeamAndNeverStarts()
        {
            cloud = NewCloud();
            Group(cloud, "b", 2, 0, 1);
            online.Attach(lobby);
            Assert.That(RoomTickets.Join("room", "65432"), Is.EqualTo("CODE NOT FOUND"));
            Assert.That(RoomTickets.Join("room", CODE, 1, "PLAYER B"), Is.EqualTo(""));
            Keys(desk.Asks[0], "code", "numbers", "outfit", "proto", "q", "team");
            Assert.That(desk.Asks[0]["team"], Is.EqualTo(1L));
            Assert.That(RoomTickets.Join("room", CODE, 1), Is.EqualTo(""), "the same code: the same ticket");
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
            RoomAnswer(CODE, false, 0, 1);
            Run(40, CODE, 0, 1);
            Assert.That(StartAsked(), Is.False, "only the owner starts");
            online.Process(0.5);
            Assert.That(desk.Open, Is.EqualTo(1));
            desk.Seat(2);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
        }

        [Test]
        public void ARoomsPlayerWhoseRoomWentEndsSilently()
        {
            cloud = NewCloud();
            Group(cloud, "b", 2, 1, 0);
            online.Attach(lobby);
            RoomTickets.Join("group", CODE);
            Assert.That(desk.Asks[0]["team"], Is.EqualTo(1L), "its place in the group");
            desk.Fail("code");
            Assert.That(lobby.Dialogs.Modal, Is.Null, "as _multi_abort: nothing said");
            Assert.That(ended, Is.EqualTo(new[] { "group | " }));
        }

        [Test]
        public void ABannedRoomPlayerSeesTheBanNoticeAndTheRoomHearsTheShortLine()
        {
            cloud = NewCloud();
            Group(cloud, "b", 2, 1, 0);
            online.Attach(lobby);
            RoomTickets.Join("group", CODE);
            var d = new GDict();
            d["until"] = 0L;
            d["level"] = 3L;
            d["reason"] = "tamper";
            desk.Fail("banned", d);
            BanNotice n = BanNotice.Current;
            Assert.That(n, Is.Not.Null, "the ban notice, also where a room's end is silent");
            Assert.That((n.UntilS, n.Level, n.Reason), Is.EqualTo((0L, 3L, "tamper")));
            Assert.That(lobby.Root.Q<BanNotice>(), Is.SameAs(n));
            Assert.That(lobby.Dialogs.Modal, Is.Null, "no second notice under it");
            Assert.That(ended, Is.EqualTo(new[] { "group | " + Searches.BannedText(0L) }), "the room's page: the short line");
        }

        // ------------------------------------------------------------------------------------- the DUEL, a challenge

        [Test]
        public void TheGroupsDuelIsTheLeadersRoomAndUntakenSaysSo()
        {
            cloud = NewCloud();
            Group(cloud, "a", 1, 0, 0);
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo(""));
            Keys(desk.Asks[0], "code", "numbers", "outfit", "proto", "q");
            Assert.That(online.DuelWaiting(), Is.True, "MATCHING... while it waits");
            RoomAnswer("222222", true, 0);
            online.Process(0.0);
            Assert.That(codes, Is.EqualTo(new[] { "duel 222222" }), "TODO(social): the \"gd\" challenge carries it");
            Assert.That(desk.Last["team"], Is.EqualTo(0L));
            Run((int)(RoomTicket.JOIN_S / 0.5) + 1, "222222", 0);
            Assert.That(online.DuelWaiting(), Is.False);
            Assert.That(lobby.Texts(), Does.Contain(LobbyOnline.DUEL_TITLE));
            Assert.That(Notice(), Is.EqualTo("PLAYER B did not take the duel: it did not start."));
        }

        [Test]
        public void TheGroupsDuelLoadsWhenTheOtherMemberCame()
        {
            cloud = NewCloud();
            Group(cloud, "a", 1, 0, 0);
            online.Start(lobby, "duel", 1);
            RoomAnswer("222222", true, 0);
            online.Process(0.0);
            Run(1, "222222", 0, 1);
            online.Process(0.0);
            Assert.That(StartAsked(), Is.True);
            desk.Seat(1);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            Assert.That(game.RoomRules.IsEmpty(), Is.True, "a duel's rules are none");
            Assert.That(online.DuelWaiting(), Is.False);
            Assert.That(lobby.Find("NoticeText"), Is.Null, "no notice: the match loads");
        }

        [Test]
        public void ADuelWithABlockedPlayerCannotReachIt()
        {
            cloud = NewCloud();
            Group(cloud, "a", 1, 0, 0);
            var blocked = new List<object>();
            var b = new GDict();
            b["id"] = "b";
            b["name"] = "PLAYER B";
            b["t"] = 0L;
            blocked.Add(b);
            game.Profile["blocked"] = blocked;
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo("PLAYER B CANNOT BE REACHED RIGHT NOW"));
            Assert.That(desk.Asks, Is.Empty);
        }

        [Test]
        public void AnAcceptedChallengeIsTheChallengersRoomAndANoShowCancelsTheDuel()
        {
            online.Attach(lobby);
            Assert.That(RoomTickets.Challenge("NIGHTFOX"), Is.EqualTo(""));
            Assert.That(desk.Asks[0]["code"], Is.EqualTo("new"));
            RoomAnswer("333333", true, 0);
            online.Process(0.0);
            Assert.That(codes, Is.EqualTo(new[] { "challenge 333333" }));
            Run((int)(RoomTicket.JOIN_S / 0.5) + 1, "333333", 0);
            Assert.That(lobby.Texts(), Does.Contain(RoomTickets.DUEL_CANCELLED));
            Assert.That(Notice(), Is.EqualTo("NIGHTFOX could not be reached: the duel did not start."));
            Assert.That(RoomTickets.Join("challenge", "444444", -1, "NIGHTFOX"), Is.EqualTo(""));
            Assert.That(desk.Last["team"], Is.EqualTo(1L), "the other side: team 1");
        }

        // ------------------------------------------------------------------------------------- a group's START

        [Test]
        public void ADuoGroupOfThreeOfflineSaysTheMatchNeedsTheInternet()
        {
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0, 1);
            cloud.Status = "connecting";
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(LobbyOnline.OFFLINE));
            cloud.Status = "online";
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""), "2 VS 1: the group's own match");
            Assert.That(desk.Asks[0]["code"], Is.EqualTo("new"));
            Assert.That(desk.Asks[0].Has("mode") || desk.Asks[0].Has("rules"), Is.False);
            Assert.That(online.Room.Expected, Is.EqualTo(3));
            Assert.That(online.SearchKind(), Is.EqualTo(""), "no search tab: the match is starting");
        }

        [Test]
        public void AMemberWithAnotherVersionIsNotWaitedFor()
        {
            // (cloud.gd _numbers_member: LEFT from the start)
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0, 1);
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""), "2 VS 1");
            RoomAnswer("222222", true, 0);
            online.Process(0.0);
            Assert.That(online.OtherVersion(new Cloud(null, null, null, null, null, null), "", "", "b", "PLAYER B"), Is.EqualTo(""), "another Cloud's");
            Assert.That(online.OtherVersion(cloud, "", "", "b", "PLAYER B"), Is.EqualTo(""), "the third player may still come");
            Assert.That(online.OtherVersion(cloud, "", "", "b", "PLAYER B"), Is.EqualTo(""), "(the code went again: said again)");
            Assert.That(online.Room.Expected, Is.EqualTo(2));
            Run(1, "222222", 0, 1);
            online.Process(0.0);
            Assert.That(StartAsked(), Is.True, "with those who play this version");
            desk.Seat(2);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            Assert.That(lobby.Dialogs.Modal, Is.Null);
        }

        const string ANOTHER = "PLAYER B plays another version of the game: the match did not start. Both players need the latest update.";

        [Test]
        public void WithNobodyToPlayAgainstTheEndSaysAnotherVersion()
        {
            // (numbers_clash with nobody left: lobby_friends.gd _other_version; here the third is on the leader's own side)
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 1, 0);
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""));
            RoomAnswer("333333", true, 0);
            online.Process(0.0);
            Assert.That(online.OtherVersion(cloud, "", "", "b", "PLAYER B"), Is.EqualTo(""));
            Run((int)(RoomTicket.JOIN_S / 0.5) + 1, "333333", 0, 0);
            Assert.That(lobby.Texts(), Does.Contain("ANOTHER VERSION"));
            Assert.That(Notice(), Is.EqualTo(ANOTHER));
        }

        [Test]
        public void ADuelWithAnotherVersionEndsAtOnceAndEachPhoneSaysItOnce()
        {
            cloud = NewCloud();
            Group(cloud, "a", 1, 0, 0);
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo(""));
            RoomAnswer("444444", true, 0);
            online.Process(0.0);
            Assert.That(online.OtherVersion(cloud, "", "", "b", "PLAYER B"), Is.EqualTo(ANOTHER));
            Assert.That(online.RoomBusy() || online.DuelWaiting(), Is.False);
            Assert.That(ended, Is.EqualTo(new[] { "duel | " + ANOTHER }));
            Assert.That(lobby.Texts(), Does.Contain("ANOTHER VERSION").And.Not.Contain(LobbyOnline.DUEL_TITLE));

            // The member's own phone: once a code.
            lobby.Dialogs.CloseModal();
            Assert.That(online.OtherVersion(cloud, "duel", "555555", "a", "PLAYER A"), Is.EqualTo(ANOTHER.Replace("PLAYER B", "PLAYER A")));
            Assert.That(lobby.Texts(), Does.Contain("ANOTHER VERSION"));
            Assert.That(online.OtherVersion(cloud, "duel", "555555", "a", "PLAYER A"), Is.EqualTo(""));
        }

        [Test]
        public void ADuoGroupOfTwoSearchesWithItsAccountsAndTheTabCountsIt()
        {
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0);
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""));
            Keys(desk.Asks[0], "group", "mode", "numbers", "outfit", "proto", "q");
            Assert.That(desk.Asks[0]["group"], Is.EqualTo(new List<object> { "a", "b" }), "the group's accounts");
            Assert.That(cloud.SearchNeeded, Is.EqualTo(4));
            Assert.That(lobby.Dialogs.Modal, Is.Null, "no popup");
            Assert.That(cloud.Group.Get("status"), Is.EqualTo("searching"), "the roster says it");
            online.SearchPlayers(out int found, out int needed);
            Assert.That((found, needed), Is.EqualTo((2, 4)), "PLAYERS 2/4");
            Assert.That(online.SearchKind(), Is.EqualTo("group"));
            Assert.That(string.Join(" ", lobby.Texts()), Does.Not.Contain("BOT"));
            cloud.SearchFound = 3;
            online.SearchPlayers(out found, out needed);
            Assert.That((found, needed), Is.EqualTo((3, 4)), "PLAYERS 3/4");
            online.CancelSearch();
            Assert.That(cloud.SearchNeeded, Is.EqualTo(0), "X: the search stops");
            Assert.That(cloud.Group.Get("status"), Is.EqualTo("idle"));
            Assert.That(desk.Leaves, Is.EqualTo(1));
        }

        [Test]
        public void ATeamWithTooManyPlayersSaysSo()
        {
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0, 0);
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo("A TEAM HAS MORE THAN 2 PLAYERS"));
            Assert.That(desk.Asks, Is.Empty);
        }

        [Test]
        public void AMembersPhoneFollowsItsLeadersSearchWithNoX()
        {
            cloud = NewCloud();
            Group(cloud, "b", 4, 0, 0);
            cloud.SearchFound = 5;
            cloud.SearchNeeded = 8;
            online.Process(0.1);
            Assert.That(desk.Asks, Is.Empty, "no lobby shown: nothing asked");
            online.Attach(lobby);
            online.Process(0.1);
            Keys(desk.Asks[0], "group", "mode", "numbers", "outfit", "proto", "q");
            Assert.That(desk.Asks[0]["mode"], Is.EqualTo((long)Searches.ModeOf(4)), "SQUAD");
            Assert.That(desk.Asks[0]["group"], Is.EqualTo(new List<object> { "a", "b" }));
            Assert.That(online.SearchKind(), Is.EqualTo("group"));
            online.SearchPlayers(out int found, out int needed);
            Assert.That((found, needed), Is.EqualTo((5, 8)), "the member's tab: PLAYERS 5/8");
            Assert.That(online.IsMember(), Is.True, "no X (the lobby hides it for a member)");
            online.CancelSearch();
            Assert.That(desk.Leaves, Is.EqualTo(0), "a member's search is the leader's");
            Assert.That(cloud.SearchNeeded, Is.EqualTo(8));
            cloud.SearchNeeded = 0;
            online.Process(0.1);
            Assert.That(desk.Leaves, Is.EqualTo(1), "the leader stopped: so does this phone");
            Assert.That(online.SearchKind(), Is.EqualTo(""));
        }

        [Test]
        public void AMembersSearchThatEndedWaitsForItsLeadersNextSearch()
        {
            cloud = NewCloud();
            Group(cloud, "b", 2, 0, 0);
            cloud.SearchNeeded = 4;
            online.Attach(lobby);
            online.Process(0.1);
            Assert.That(desk.Searches, Is.EqualTo(1));
            desk.Fail("group");
            for (int i = 0; i < 10; i++)
                online.Process(0.5);
            Assert.That(desk.Searches, Is.EqualTo(1), "refused: not asked again while the leader's search runs");
            Assert.That(cloud.SearchNeeded, Is.EqualTo(4), "the tab's numbers stay the leader's roster's");
            cloud.SearchNeeded = 0;
            online.Process(0.1);
            cloud.SearchNeeded = 4;
            online.Process(0.1);
            Assert.That(desk.Searches, Is.EqualTo(2), "the leader's next search: this phone follows it");
        }

        [Test]
        public void TheGroupsOwnMatchStopsItsSearchFirst()
        {
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0);
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""));
            Assert.That(desk.Asks[0].Has("group"), Is.True, "searching for the rest of the match");
            Group(cloud, "a", 2, 0, 1);             // (the leader put the other member on ORANGE)
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""), "both teams hold a player: the group's own match");
            Assert.That(desk.Leaves, Is.EqualTo(1), "out of the queue first (_mm_stop)");
            int leave = desk.Asks.FindIndex(a => a.Has("leave"));
            int made = desk.Asks.FindIndex(a => a.Has("code"));
            Assert.That(leave >= 0 && leave < made, Is.True, "the leave goes before the room's first ask");
            Assert.That(desk.Last["code"], Is.EqualTo("new"));
            Assert.That(cloud.SearchNeeded, Is.EqualTo(0), "PLAYERS n/N gone");
            Assert.That(online.SearchKind(), Is.EqualTo(""));
        }

        [Test]
        public void AGroupOfThreeAtSquadPressingDuoPlaysItsOwnTwoVsOne()
        {
            // (group_start: set_group_mode first, so the members stand on DUO's default sides before the plan)
            cloud = NewCloud();
            Group(cloud, "a", 4, 0, 0, 0);
            cloud.Group["mode"] = "lonewolf";
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""), "not A TEAM HAS MORE THAN 2 PLAYERS");
            Assert.That(cloud.Group.Get("size"), Is.EqualTo(2L), "the group's size is DUO now");
            Assert.That(Teams(cloud), Is.EqualTo(new[] { 0L, 0L, 1L }), "DUO's default sides: 2 VS 1");
            Assert.That(cloud.Group.Get("mode"), Is.EqualTo("lonewolf"));
            Assert.That(desk.Asks[0]["code"], Is.EqualTo("new"), "the group's own match");
            Assert.That(online.Room.Kind, Is.EqualTo("group"));
            Assert.That(online.Room.Size, Is.EqualTo(2));
            Assert.That(online.Room.Expected, Is.EqualTo(3));
            Assert.That(online.SearchKind(), Is.EqualTo(""));
        }

        [Test]
        public void AGroupOfThreeAtDuoPressingSquadSearchesForTheRest()
        {
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0, 1);
            Assert.That(online.Start(lobby, "team_search", 4), Is.EqualTo(""));
            Assert.That(cloud.Group.Get("size"), Is.EqualTo(4L));
            Assert.That(Teams(cloud), Is.EqualTo(new[] { 0L, 0L, 0L }), "SQUAD: everyone BLUE");
            Keys(desk.Asks[0], "group", "mode", "numbers", "outfit", "proto", "q");
            Assert.That(desk.Asks[0]["mode"], Is.EqualTo((long)Searches.ModeOf(4)), "a SQUAD search, no 2 VS 1 room");
            Assert.That(desk.Asks[0]["group"], Is.EqualTo(new List<object> { "a", "b", "c" }));
            Assert.That(cloud.SearchNeeded, Is.EqualTo(8));
            Assert.That(cloud.Group.Get("status"), Is.EqualTo("searching"));
            Assert.That(online.SearchKind(), Is.EqualTo("group"));
            Assert.That(online.RoomBusy(), Is.False);
        }

        [Test]
        public void TheLeadersModePickIsTheGroups()
        {
            online.SetGroupMode("lonewolf", 2, false);      // (no Cloud: nothing)
            cloud = NewCloud();
            online.SetGroupMode("lonewolf", 2, false);
            Assert.That(cloud.Group.IsEmpty(), Is.True, "no group: nothing");
            Group(cloud, "b", 2, 0, 0, 1);
            online.SetGroupMode("lonewolf", 4, false);
            Assert.That(cloud.Group.Get("size"), Is.EqualTo(2L), "a member's pick is not the group's");
            Assert.That(cloud.Group.Has("mode"), Is.False);
            Group(cloud, "a", 2, 0, 0, 1);
            online.SetGroupMode("lonewolf", 3, false);
            Assert.That(cloud.Group.Get("size"), Is.EqualTo(2L), "SOLO 1, DUO 2, SQUAD 4 only");
            online.SetGroupMode("a_mode_name_longer_than_sixteen", 4, false);
            Assert.That(cloud.Group.Get("mode"), Is.EqualTo("a_mode_name_long"), "mode.left(16)");
            Assert.That(cloud.Group.Get("size"), Is.EqualTo(4L));
            Assert.That(Teams(cloud), Is.EqualTo(new[] { 0L, 0L, 0L }));
            online.SetGroupMode("training", 4, true);
            Assert.That(cloud.Group.Get("duel"), Is.EqualTo(false), "DUEL is LONE WOLF SOLO's");
            online.SetGroupMode("lonewolf", 1, true);
            Assert.That(cloud.Group.Get("duel"), Is.EqualTo(true));
            Assert.That(cloud.Group.Get("size"), Is.EqualTo(1L));
            online.SetGroupMode("lonewolf", 1, false);
            Assert.That(cloud.Group.Get("duel"), Is.EqualTo(false));
        }

        [Test]
        public void ADuelWaitsInItsOwnLobbyOnly()
        {
            // (lobby.gd's _duel_with is one lobby's: the next lobby never says the DUEL of the one before did not start)
            cloud = NewCloud();
            Group(cloud, "a", 1, 0, 0);
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo(""));
            Assert.That(online.DuelWaiting(), Is.True);
            online.LobbyGone();
            Assert.That(desk.Leaves, Is.EqualTo(1), "its room left with the lobby");
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(online.DuelWaiting(), Is.False);
            Assert.That(next.Find("NoticeText"), Is.Null, "no DUEL notice over the new lobby");
            // a match that started another way while the DUEL waited: the lobby after it has no DUEL either
            Assert.That(online.Start(next, "duel", 1), Is.EqualTo(""));
            cloud.InSession = true;
            Assert.That(online.DuelWaiting(), Is.True);
            var after = new FakeLobby();
            online.Attach(after);
            cloud.InSession = false;
            Assert.That(online.DuelWaiting(), Is.False);
            Assert.That(after.Find("NoticeText"), Is.Null);
            Assert.That(next.Find("NoticeText"), Is.Null);
        }

        [Test]
        public void ASecondSeatWhileTheMatchLoadsIsGivenBack()
        {
            // (LobbyFriends._on_net_session: busy = _match_loading or ...: a team match's seat too, once one loads)
            cloud = NewCloud();
            Group(cloud, "b", 2, 0, 1);
            online.Attach(lobby);
            Assert.That(RoomTickets.Join("group", CODE), Is.EqualTo(""));
            MatchSearch first = online.Room.Search;
            desk.Seat((int)MatchMode.Duo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            GDict loading = game.TeamMatch;
            Assert.That(RoomTickets.Join("group", "654321"), Is.EqualTo(""), "(a late code)");
            desk.Seat((int)MatchMode.Squad);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "loaded once");
            Assert.That(desk.Leaves, Is.EqualTo(1), "the second seat given back");
            Assert.That(game.TeamMatch, Is.SameAs(loading), "the loading match's team match stays");
            Assert.That(Searches.TakeSeated(), Is.SameAs(first), "the match scene plays the first seat");
            Assert.That(online.RoomBusy(), Is.False);
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(RoomTickets.Join("group", "111111"), Is.EqualTo(""));
            desk.Seat((int)MatchMode.Duo);
            Assert.That(next.Loads, Is.EqualTo(new[] { true }), "a new lobby loads no match yet: it takes a seat");
        }

        [Test]
        public void TheGroupsMatchThatDidNotStartOrIsOverIsIdleAgain()
        {
            // (cloud.gd _multi_abort / _multi_reset: the group's "starting" / "in_match" back to "idle")
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 1);
            cloud.RoomCode = "777777";
            online.Attach(lobby);
            cloud.Group["status"] = "in_match";            // (the room's START: social's _group_launch_with)
            Assert.That(online.TicketStart(), Is.EqualTo(""));
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(cloud.Group.Get("status"), Is.EqualTo("in_match"), "its ticket still runs: the match is starting");
            desk.Fail("busy");
            Assert.That(cloud.Group.Get("status"), Is.EqualTo("idle"), "_multi_abort: it did not start");
            cloud.Group["status"] = "in_match";
            online.LobbyGone();
            online.Attach(lobby);
            Assert.That(cloud.Group.Get("status"), Is.EqualTo("idle"), "back in a lobby after the match: _multi_reset");
            cloud.Group["status"] = "searching";
            online.Attach(next);
            Assert.That(cloud.Group.Get("status"), Is.EqualTo("searching"), "a search is no match");
        }

        [Test]
        public void EveryFrameOfARoomTicketAllocatesNothing()
        {
            cloud = NewCloud();
            Group(cloud, "a", 2, 0, 0, 1);
            cloud.RoomCode = "777777";
            online.Attach(lobby);
            online.TicketStart();
            RoomAnswer(CODE, true, 0);
            online.Process(0.0);
            RoomAnswer(CODE, true, 0, 1);
            online.Process(0.0);
            QuietFrame.AllocatesNothing(() =>
            {
                online.Process(0.016);
                online.SearchKind();
                online.DuelWaiting();
            }, "a room ticket's frame");
        }
    }
}
