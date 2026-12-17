// netarena lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineNetViewTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// OnlineNetView, hud_net.gd's session side on the match server (the HUD's IHudNetLink), over an OnlineArenaView whose
// MatchSession's client hears the room's word from the test (WELCOME and ROSTER put into its MatchView by hand; a PING
// and its PONG put into its clock), with no Cloud (a phone without one: no id of its own, no friend requests). As
// cloud.gd and hud_net.gd read the session:
// - no session without a match or before its WELCOME; a DUO / SQUAD is session_multi, the 1 vs 1 is not;
// - session_roster as cloud.gd's dictionaries {"id", "name", "team"} (the others' ids from PlayerIdOf, "" while not
//   known), made again on a ROSTER (or a new PlayerIdOf) only; the 1 vs 1's opponent {"id", "name", "bundle"};
// - match_ping the clock's round trip (-1 before the first), no link tag (the state goes through the room);
// - with no talk (no OnlineTalk: OnlineTalkTests has the talk) cloud.gd's answers out of a session: every send "OFF", no
//   voice mates, no markers, no voice; what is heard goes to the HUD;
// - RECONNECTING... as Rejoin says; friend requests need the Cloud; the watched opponent's id (arena.gd
//   watched_player_id) needs PlayerIdOf's id and the game's word that it is one.
// Nothing here leaves the machine (no socket: the room's word is the test's).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineNetViewTests
    {
        const int On = RosterFlags.Connected;

        double now;
        MatchSession session;
        OnlineArenaView arena;
        OnlineNetView net;
        readonly MatchRoomMessage msg = new MatchRoomMessage();

        [SetUp]
        public void ASessionOverAMatchThatHearsTheTest()
        {
            Services.Reset();                       // no Cloud: a phone without one
            now = 1000;
            var go = new GameObject("Online net view (test)");
            session = go.AddComponent<MatchSession>();
            session.Clock = () => now;
            Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
            session.enabled = false;
            arena = go.AddComponent<OnlineArenaView>();
            arena.enabled = false;
            arena.Session = session;
            arena.TickClock = () => 0;
            arena.Bind();
            net = new OnlineNetView { Arena = arena };
        }

        [TearDown]
        public void NothingLeft()
        {
            if (session != null)
                UnityEngine.Object.DestroyImmediate(session.gameObject);
            Services.Reset();
        }

        // ------------------------------------------------------------------ the room's word, by hand

        MatchView View => session.Client.View;

        MatchWelcome Welcome(MatchMode mode)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)mode,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 8,
                Tick = 0, NextSeq = 0, Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100,
                Jump = 100, GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(View.OnWelcome(in w, now), Is.True);
            return w;
        }

        void RosterOf(params (int slot, int team, string name, string outfit)[] players)
        {
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            foreach ((int slot, int team, string name, string outfit) in players)
                msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
                {
                    Slot = (byte)slot, Team = (byte)team, Flags = On, Name = name, Outfit = outfit,
                };
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        void Duo(string mate = "MATE")
        {
            Welcome(MatchMode.Duo);
            RosterOf((0, 0, "WOLF", "default"), (1, 0, mate, "default"), (2, 1, "FOE1", "default"), (3, 1, "FOE2", "default"));
        }

        // ------------------------------------------------------------------ the session

        [Test]
        public void NoSessionWithoutAMatchOrBeforeItsWelcome()
        {
            var none = new OnlineNetView();
            Assert.That(none.InSession, Is.False);
            Assert.That(none.SessionMulti, Is.False);
            Assert.That(none.SessionRoster.Count, Is.EqualTo(0));
            Assert.That(none.Opponent.Count, Is.EqualTo(0));
            Assert.That(none.MatchPing(), Is.EqualTo(-1L));
            Assert.That(net.InSession, Is.False, "no WELCOME yet");
            Assert.That(net.SessionRoster.Count, Is.EqualTo(0));
            Duo();
            Assert.That(net.InSession, Is.True);
            Assert.That(net.SessionMulti, Is.True, "a DUO: all-human, a roster");
            net.Arena = null;
            Assert.That(net.InSession, Is.False, "the match's scene gone: no session");
            Assert.That(net.SessionRoster.Count, Is.EqualTo(0));
        }

        [Test]
        public void TheRosterIsCloudGdsDictionariesMadeAgainOnARosterOnly()
        {
            Duo();
            IReadOnlyList<GDict> roster = net.SessionRoster;
            Assert.That(roster.Count, Is.EqualTo(4));
            Assert.That(roster[0].Get("name"), Is.EqualTo("WOLF"));
            Assert.That(roster[0].Get("id"), Is.EqualTo(""), "this phone's id: the Cloud's (none here)");
            Assert.That(roster[0].Get("team"), Is.EqualTo(0L));
            Assert.That(roster[2].Get("name"), Is.EqualTo("FOE1"));
            Assert.That(roster[2].Get("team"), Is.EqualTo(1L));
            Assert.That(roster[2].Get("id"), Is.EqualTo(""), "the room never says another player's id");
            Assert.That(net.Opponent.Count, Is.EqualTo(0), "a team match has no opponent");
            GDict first = roster[0];
            Assert.That(net.SessionRoster[0], Is.SameAs(first), "nothing changed: not made again");

            arena.PlayerIdOf = slot => slot == 2 ? "id-of-foe1" : "";
            Assert.That(net.SessionRoster[2].Get("id"), Is.EqualTo("id-of-foe1"), "where the others' ids come from changed");
            Assert.That(net.SessionRoster[1].Get("id"), Is.EqualTo(""));

            RosterOf((0, 0, "WOLF", "default"), (1, 0, "BUDDY", "default"), (2, 1, "FOE1", "default"), (3, 1, "FOE2", "default"));
            Assert.That(net.SessionRoster[1].Get("name"), Is.EqualTo("BUDDY"), "a ROSTER: made again");
            Assert.That(net.SessionRoster[0], Is.Not.SameAs(first));
        }

        [Test]
        public void TheOneVsOnesOpponentIsTheOtherPlayer()
        {
            Welcome(MatchMode.Solo);
            RosterOf((0, 0, "WOLF", "default"), (1, 1, "RIVAL", "fox"));
            Assert.That(net.InSession, Is.True);
            Assert.That(net.SessionMulti, Is.False, "the 1 vs 1 session");
            GDict opponent = net.Opponent;
            Assert.That(opponent.Get("name"), Is.EqualTo("RIVAL"));
            Assert.That(opponent.Get("bundle"), Is.EqualTo("fox"), "its outfit");
            Assert.That(opponent.Get("id"), Is.EqualTo(""));
            Assert.That(net.SessionRoster.Count, Is.EqualTo(2));
        }

        [Test]
        public void ThePingIsTheClocksRoundTripAndThereIsNoLinkTag()
        {
            MatchWelcome w = Welcome(MatchMode.Duo);
            Assert.That(net.MatchPing(), Is.EqualTo(-1L), "before the first round trip");
            MatchClock clock = session.Client.Clock;
            Assert.That(clock.OnWelcome(in w, now), Is.True);
            Assert.That(clock.TryPing(now, out uint phone), Is.True, "a socket's first PING goes at once");
            now += 80;
            Assert.That(clock.OnPong(phone, 10, now), Is.True);
            Assert.That(net.MatchPing(), Is.EqualTo(80L), "the room's round trip, ms");
            Assert.That(net.LinkTag(), Is.EqualTo(""), "through the room: neither DIRECT nor RELAY");
        }

        // ------------------------------------------------------------------ no talk, rejoining, friends

        [Test]
        public void WithNoTalkEverySendIsOffAndWhatIsHeardGoesToTheHud()
        {
            Duo();
            Assert.That(net.SendChat("hello"), Is.EqualTo(OnlineNetView.OFF));
            Assert.That(net.SendChat("hello", true), Is.EqualTo(OnlineNetView.OFF));
            Assert.That(net.SendQuick(3), Is.EqualTo(OnlineNetView.OFF));
            Assert.That(net.SendSticker(2), Is.EqualTo(OnlineNetView.OFF));
            Assert.That(net.SendMarker(Vector3.one), Is.EqualTo(OnlineNetView.OFF));
            Assert.That(net.VoiceMate("someone"), Is.False);
            Assert.That(net.VoiceMates(), Is.EqualTo(0L));
            Assert.That(net.TeamLineMates(), Is.EqualTo((0L, 0L)));
            Assert.That(net.Voice, Is.SameAs(HudNetRules.Hub()), "NetVoice.hub(): the app's voice (null while it has none: the HUD's no-voice look)");
            var markers = new List<KeyValuePair<string, Vector3>> { new KeyValuePair<string, Vector3>("x", Vector3.zero) };
            net.LiveMarkers(markers);
            Assert.That(markers, Is.Empty, "no markers");

            var heard = new List<string>();
            net.ChatFrom += (text, from, team) => heard.Add(text + "|" + from + "|" + (team ? "team" : "all"));
            net.StickerFrom += (id, from) => heard.Add("sticker " + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + from);
            net.HearChat("gg", "id-a", true);
            net.HearSticker(4, "id-b");
            Assert.That(heard, Is.EqualTo(new[] { "gg|id-a|team", "sticker 4|id-b" }));
        }

        [Test]
        public void RejoiningIsTheReconnectsWord()
        {
            Assert.That(net.Rejoining(), Is.False, "no reconnect: never");
            bool rejoining = true;
            net.Rejoin = () => rejoining;
            Assert.That(net.Rejoining(), Is.True);
            rejoining = false;
            Assert.That(net.Rejoining(), Is.False);
        }

        [Test]
        public void FriendRequestsNeedTheCloud()
        {
            Duo();
            Assert.That(net.MyId, Is.EqualTo(""), "no Cloud: no id");
            Assert.That(net.FriendAsked("id-of-foe1"), Is.False);
            Assert.That(net.RequestFriend("id-of-foe1"), Is.False, "nothing goes out");
            Assert.That(net.RequestFriend(""), Is.False);
        }

        [Test]
        public void TheWatchedOpponentsIdNeedsAnIdAndTheGamesWordOnIt()
        {
            Welcome(MatchMode.Solo);
            RosterOf((0, 0, "WOLF", "default"), (1, 1, "RIVAL", "default"));
            Assert.That(arena.WatchedPlayerId(arena.Bot), Is.EqualTo(""), "the room never says it");
            arena.PlayerIdOf = slot => slot == 1 ? "id-of-rival" : "";
            Assert.That(arena.WatchedPlayerId(arena.Bot), Is.EqualTo(""),
                "no GameState here: not an id the game knows as one (arena.gd: Game.is_player_id)");
            Assert.That(arena.WatchedPlayerId(arena.Player), Is.EqualTo(""), "only the opponent watched");
            Assert.That(arena.WatchedPlayerId(null), Is.EqualTo(""));
        }
    }
}
