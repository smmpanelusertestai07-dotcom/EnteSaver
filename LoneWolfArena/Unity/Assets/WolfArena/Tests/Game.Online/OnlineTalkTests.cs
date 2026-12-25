// netarena lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineTalkTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// OnlineTalk, the talk of a match on the match server, with a stand-in for the Cloud's relay match room (IMatchTalkRoom;
// [sp-talk] the game's is CloudTalkRoom: the test's room keeps what it was told and answers as the test says), over an
// OnlineArenaView whose MatchSession's client hears the room's word from the test (WELCOME and ROSTER put into its
// MatchView by hand), and the HUD's session (OnlineNetView) on top. As cloud.gd and hud_net.gd run the talk in a match:
// - no room, or out of it: cloud.gd's answers out of a session (every send "OFF", no mates, no markers);
// - the room entered once, at the match's WELCOME and only with the seat's server room: its name and keys from the
//   server room's id (known answers: HMAC-SHA256 under the id), a team's size, the seats as session_roster's
//   dictionaries; the seats again on a ROSTER only (a seat LEFT for good);
// - the HUD's sends go to the room and its answers come back; markers both ways between Unity's space and Godot's,
//   into the HUD's own list; the mates and TEAM lines are the room's; what the room hears goes to the HUD;
// - the ids the room heard on the seats are the match's PlayerIdOf and the HUD's roster (made again when they change);
// - kept through a RECONNECT, another server room is another talk room, the way out and the scene's end leave it for good;
// - a frame allocates nothing.
// Nothing here leaves the machine (no socket, no relay: the rooms are the test's).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineTalkTests
    {
        const int On = RosterFlags.Connected;
        const string RoomA = "q-0123456789abcdef01234567";
        const string RoomB = "q-0123456789abcdef01234568";

        double now;
        string serverRoom;
        MatchSession session;
        OnlineArenaView arena;
        OnlineNetView net;
        OnlineTalk talk;
        TalkRoom room;
        readonly MatchRoomMessage msg = new MatchRoomMessage();

        [SetUp]
        public void ATalkOverAMatchThatHearsTheTest()
        {
            Services.Reset();                       // no Cloud, no room registered: the test's own
            now = 1000;
            serverRoom = "";
            var go = new GameObject("Online talk (test)");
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
            talk = go.AddComponent<OnlineTalk>();
            talk.enabled = false;                   // (its frames are the test's: Step)
            talk.Arena = arena;
            talk.Net = net;
            talk.ServerRoom = () => serverRoom;
            arena.PlayerIdOf = talk.IdOf;           // (as NetarenaHooks wires them)
            net.Talk = talk;
            room = new TalkRoom();
            talk.Room = room;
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

        void Welcome(MatchMode mode, int you = 0, int team = 0)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = (byte)you, Team = (byte)team,
                Mode = (byte)mode, Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2,
                InputBatch = 2, MaxPlayers = 8, Tick = 0, NextSeq = 0, Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone,
                Hp = 200, Speed = 100, Jump = 100, GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(View.OnWelcome(in w, now), Is.True);
        }

        void RosterOf(params (int slot, int team, string name, string outfit, byte flags)[] players)
        {
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            foreach ((int slot, int team, string name, string outfit, byte flags) in players)
                msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
                {
                    Slot = (byte)slot, Team = (byte)team, Flags = flags, Name = name, Outfit = outfit,
                };
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        void Duo(byte foe2 = On)
        {
            Welcome(MatchMode.Duo);
            RosterOf((0, 0, "WOLF", "default", On), (1, 0, "MATE", "fox", On), (2, 1, "FOE1", "default", On),
                (3, 1, "FOE2", "default", foe2));
        }

        static GDict Seat(TalkRoom r, int i) => (GDict)r.Seats[i];

        // ------------------------------------------------------------------ no room: out of a session

        [Test]
        public void NoRoomOrNoneEnteredAnswersAsCloudGdOutOfASession()
        {
            talk.Room = null;                       // none registered (the game's: CloudTalkRoom, [sp-talk])
            serverRoom = RoomA;
            Duo();
            talk.Step();
            Assert.That(talk.InSession, Is.False);
            Assert.That(talk.Entered, Is.EqualTo(""));
            AssertOff("no room");

            var none = new OnlineNetView { Arena = arena };
            Assert.That(none.SendChat("hello"), Is.EqualTo(OnlineNetView.OFF), "a session with no talk at all");
            Assert.That(none.VoiceMates(), Is.EqualTo(0L));

            talk.Room = room;                       // a room, but no seat's server room yet
            serverRoom = "";
            talk.Step();
            Assert.That(room.Enters, Is.EqualTo(0), "no server room: nothing to key the talk room with");
            AssertOff("no server room");
        }

        void AssertOff(string why)
        {
            Assert.That(net.SendChat("hello"), Is.EqualTo(OnlineNetView.OFF), why);
            Assert.That(net.SendChat("hello", true), Is.EqualTo(OnlineNetView.OFF), why);
            Assert.That(net.SendQuick(3), Is.EqualTo(OnlineNetView.OFF), why);
            Assert.That(net.SendQuick(NetChatTeamQuick, true), Is.EqualTo(OnlineNetView.OFF), why);
            Assert.That(net.SendSticker(2), Is.EqualTo(OnlineNetView.OFF), why);
            Assert.That(net.SendMarker(Vector3.one), Is.EqualTo(OnlineNetView.OFF), why);
            Assert.That(net.VoiceMate("id-of-mate"), Is.False, why);
            Assert.That(net.VoiceMates(), Is.EqualTo(0L), why);
            Assert.That(net.TeamLineMates(), Is.EqualTo((0L, 0L)), why);
            var markers = new List<KeyValuePair<string, Vector3>> { new KeyValuePair<string, Vector3>("x", Vector3.zero) };
            net.LiveMarkers(markers);
            Assert.That(markers, Is.Empty, why + ": no markers");
            Assert.That(room.Said, Is.Empty, why + ": nothing went to a room");
        }

        const long NetChatTeamQuick = 100;          // (a team phrase's id: NetChat.TEAM_BASE and up; the room decides)

        // ------------------------------------------------------------------ the room: entered once, its name and keys

        [Test]
        public void TheRoomIsEnteredOnceAtTheWelcomeWithTheServerRoomsNameAndKeys()
        {
            serverRoom = RoomA;
            talk.Step();
            Assert.That(room.Enters, Is.EqualTo(0), "no WELCOME yet");
            Duo();
            talk.Step();
            Assert.That(room.Enters, Is.EqualTo(1));
            Assert.That(talk.Entered, Is.EqualTo(RoomA));
            Assert.That(talk.InSession, Is.True);
            Assert.That(room.Name, Is.EqualTo("69a3110d6e319431fac8750a5a710400"),
                "HMAC-SHA256(id, \"talk room\")'s first 16 bytes in hex: the relay sees this, never the id");
            Assert.That(GStr.HexEncode(room.Aes), Is.EqualTo("db30ee802e3f8c08cdd4632b292b1a22f947fbd8e2f7916446eb2d0a83d9bb5a"));
            Assert.That(GStr.HexEncode(room.Mac), Is.EqualTo("9f71ad780b9aad42311638748b238621d20b686ce01338e82da47b11ff0adbb2"));
            Assert.That(room.Size, Is.EqualTo(2L), "a DUO's team");
            Assert.That(room.Seats.Count, Is.EqualTo(4));
            GDict me = Seat(room, 0), mate = Seat(room, 1), foe = Seat(room, 3);
            Assert.That(me.Get("slot"), Is.EqualTo(0L));
            Assert.That(me.Get("id"), Is.EqualTo(""), "this phone's id: the Cloud's (none here)");
            Assert.That(me.Get("name"), Is.EqualTo("WOLF"));
            Assert.That(me.Get("team"), Is.EqualTo(0L));
            Assert.That(mate.Get("bundle"), Is.EqualTo("fox"), "the seat's outfit");
            Assert.That(mate.Get("id"), Is.EqualTo(""), "nobody heard on it yet");
            Assert.That(foe.Get("slot"), Is.EqualTo(3L));
            Assert.That(foe.Get("team"), Is.EqualTo(1L));
            Assert.That(foe.Get("left"), Is.EqualTo(false));
            for (int i = 0; i < 5; i++)
                talk.Step();
            Assert.That(room.Enters, Is.EqualTo(1), "entered once");
            Assert.That(room.Rosters, Is.EqualTo(0), "no ROSTER since");
        }

        [Test]
        public void TheRoomIsEnteredOnlyOnceTheSeatsAreKnown()
        {
            // [sp-talk] the match server sends the ROSTER right after the WELCOME, but a frame can come between the two: the
            // talk room waits for the seats (entered with none, its pair keys' layout would have none: review R2-1)
            serverRoom = RoomA;
            Welcome(MatchMode.Duo);
            talk.Step();
            Assert.That(room.Enters, Is.EqualTo(0), "the WELCOME alone: no seats yet");
            Assert.That(talk.InSession, Is.False);
            AssertOff("before the seats");
            RosterOf((0, 0, "WOLF", "default", On), (1, 0, "MATE", "fox", On), (2, 1, "FOE1", "default", On),
                (3, 1, "FOE2", "default", On));
            talk.Step();
            Assert.That(room.Enters, Is.EqualTo(1), "the ROSTER came: entered");
            Assert.That(room.Seats.Count, Is.EqualTo(4), "with the match's four seats");
            Assert.That(Seat(room, 0).Get("me"), Is.EqualTo(true), "this phone's own seat marked");
            Assert.That(room.Rosters, Is.EqualTo(0), "the seats went with the entry");
        }

        [Test]
        public void TheKeysAreTheServerRoomIdsAndAnotherIdsAreOthers()
        {
            Assert.That(MatchTalkKeys.Room(RoomA), Is.EqualTo(MatchTalkKeys.Room(RoomA)));
            Assert.That(MatchTalkKeys.Room(RoomB), Is.EqualTo("6156dcf6c68bd16df470a1fa7de60722"));
            Assert.That(GStr.HexEncode(MatchTalkKeys.Aes(RoomB)), Is.EqualTo("c34075d2b8610137cb3fc0173fa1867f853321ac9e9560551449364dcb235c8c"));
            Assert.That(GStr.HexEncode(MatchTalkKeys.Mac(RoomB)), Is.EqualTo("64140708dbfac80a070416d42214c30007abd7a6e19395fe53b4cdc1bdeb5771"));
            Assert.That(MatchTalkKeys.Room(RoomA), Is.Not.EqualTo(MatchTalkKeys.Room(RoomB)));
            Assert.That(MatchTalkKeys.Room(RoomA), Does.Not.Contain("0123456789abcdef"), "not the id itself");
            Assert.That(MatchTalkKeys.Aes(RoomA).Length, Is.EqualTo(32));
            Assert.That(MatchTalkKeys.Mac(RoomA).Length, Is.EqualTo(32));
            Assert.That(MatchTalkKeys.Aes(RoomA), Is.Not.EqualTo(MatchTalkKeys.Mac(RoomA)));
            Assert.That(MatchTalkKeys.Room(""), Is.EqualTo(""));
            Assert.That(MatchTalkKeys.Room(null), Is.EqualTo(""));
            Assert.That(MatchTalkKeys.Aes(""), Is.Empty);
            Assert.That(MatchTalkKeys.Mac(null), Is.Empty);
        }

        [Test]
        public void AOneVsOneAndASquadTellTheirTeamsSize()
        {
            serverRoom = RoomA;
            Welcome(MatchMode.Solo);
            RosterOf((0, 0, "WOLF", "default", On), (1, 1, "RIVAL", "default", On));
            talk.Step();
            Assert.That(room.Size, Is.EqualTo(1L), "the 1 vs 1: the opponent is on the other team");
            talk.Leave();
            UnityEngine.Object.DestroyImmediate(talk);
            talk = session.gameObject.AddComponent<OnlineTalk>();
            talk.enabled = false;
            talk.Arena = arena;
            talk.ServerRoom = () => serverRoom;
            var squad = new TalkRoom();
            talk.Room = squad;
            Welcome(MatchMode.Squad, 2, 0);
            talk.Step();
            Assert.That(squad.Size, Is.EqualTo(4L));
        }

        [Test]
        public void TheSeatsGoAgainOnARosterOnlyWithASeatLeftForGood()
        {
            serverRoom = RoomA;
            Duo();
            talk.Step();
            Assert.That(room.Rosters, Is.EqualTo(0));
            List<object> first = room.Seats;
            Duo(On | RosterFlags.Left);
            talk.Step();
            Assert.That(room.Rosters, Is.EqualTo(1), "a ROSTER: the seats again");
            Assert.That(room.Seats, Is.Not.SameAs(first));
            Assert.That(Seat(room, 3).Get("left"), Is.EqualTo(true), "FOE2 left for good (_multi.left)");
            Assert.That(Seat(room, 2).Get("left"), Is.EqualTo(false));
            talk.Step();
            talk.Step();
            Assert.That(room.Rosters, Is.EqualTo(1), "nothing new");
        }

        // ------------------------------------------------------------------ the HUD's calls through the room

        [Test]
        public void TheHudsSendsGoToTheRoomAndItsAnswersComeBack()
        {
            serverRoom = RoomA;
            Duo();
            talk.Step();
            room.Answer = "";
            Assert.That(net.SendChat("gg wp"), Is.EqualTo(""), "it went out");
            Assert.That(net.SendChat("push B", true), Is.EqualTo(""));
            Assert.That(net.SendQuick(3), Is.EqualTo(""));
            Assert.That(net.SendQuick(NetChatTeamQuick, true), Is.EqualTo(""));
            Assert.That(net.SendSticker(2), Is.EqualTo(""));
            room.Answer = "WAIT";
            Assert.That(net.SendChat("again"), Is.EqualTo("WAIT"), "the room's rate: RATE_S");
            room.Answer = "NO TEAM";
            Assert.That(net.SendChat("anyone?", true), Is.EqualTo("NO TEAM"));
            Assert.That(room.Said, Is.EqualTo(new[]
            {
                "chat gg wp all", "chat push B team", "quick 3 all", "quick 100 team", "sticker 2", "chat again all",
                "chat anyone? team",
            }));
        }

        [Test]
        public void MarkersGoInGodotsSpaceAndComeBackInUnitysIntoTheHudsList()
        {
            serverRoom = RoomA;
            Duo();
            talk.Step();
            room.Answer = "";
            Assert.That(net.SendMarker(new Vector3(1f, 2f, 3f)), Is.EqualTo(""));
            Assert.That(room.Marked.x, Is.EqualTo(1f));
            Assert.That(room.Marked.y, Is.EqualTo(2f));
            Assert.That(room.Marked.z, Is.EqualTo(-3f), "Godot's z is Unity's, turned");
            room.Answer = "WAIT";
            Assert.That(net.SendMarker(Vector3.zero), Is.EqualTo("WAIT"), "the room's MARKER_EVERY_MS");

            room.Marks.Add(new KeyValuePair<string, GVec3>("id-of-mate", new GVec3(4f, 0.5f, -6f)));
            var into = new List<KeyValuePair<string, Vector3>> { new KeyValuePair<string, Vector3>("old", Vector3.one) };
            net.LiveMarkers(into);
            Assert.That(into.Count, Is.EqualTo(1), "cleared first");
            Assert.That(into[0].Key, Is.EqualTo("id-of-mate"));
            Assert.That(into[0].Value, Is.EqualTo(new Vector3(4f, 0.5f, 6f)));
            room.Marks.Clear();
            net.LiveMarkers(into);
            Assert.That(into, Is.Empty, "the markers gone (MARKER_MS)");
        }

        [Test]
        public void TheMatesAndTeamLinesAreTheRoomsAndWhatItHearsGoesToTheHud()
        {
            serverRoom = RoomA;
            Duo();
            talk.Step();
            room.Mates.Add("id-of-mate");
            room.Lines = (1, 1);
            Assert.That(net.VoiceMate("id-of-mate"), Is.True);
            Assert.That(net.VoiceMate("id-of-foe1"), Is.False, "the other team: never GROUP");
            Assert.That(net.VoiceMates(), Is.EqualTo(1L));
            Assert.That(net.TeamLineMates(), Is.EqualTo((1L, 1L)));

            var heard = new List<string>();
            net.ChatFrom += (text, from, team) => heard.Add(text + "|" + from + "|" + (team ? "team" : "all"));
            net.StickerFrom += (id, from) => heard.Add("sticker " + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + from);
            room.Say("nice", "id-of-foe1", false);
            room.Say("left side", "id-of-mate", true);
            room.Stick(4, "id-of-foe2");
            Assert.That(heard, Is.EqualTo(new[] { "nice|id-of-foe1|all", "left side|id-of-mate|team", "sticker 4|id-of-foe2" }));

            talk.Leave();
            room.Say("after", "id-of-foe1", false);
            Assert.That(heard.Count, Is.EqualTo(3), "out of the room: nothing more to the HUD");
        }

        [Test]
        public void AnEmoteGoesToTheRoomAndAnothersComesWithHisSeat()
        {
            var seen = new List<string>();
            talk.EmoteSeen += (slot, e) => seen.Add(slot + " " + e);
            Assert.That(talk.SendEmote(5), Is.EqualTo("OFF"), "out of a room");
            serverRoom = RoomA;
            Duo();
            talk.Step();
            room.Ids[2] = "id-of-foe1";
            talk.Step();
            Assert.That(talk.SendEmote(5), Is.EqualTo(""));
            room.Answer = "WAIT";
            Assert.That(talk.SendEmote(-1), Is.EqualTo("WAIT"));
            Assert.That(room.Said, Is.EqualTo(new[] { "emote 5", "emote -1" }));

            room.Emote(3, "id-of-foe1");
            room.Emote(-1, "id-of-foe1");
            room.Emote(2, "nobody-here");
            Assert.That(seen, Is.EqualTo(new[] { "2 3", "2 -1" }));
            talk.Leave();
            room.Emote(3, "id-of-foe1");
            Assert.That(seen.Count, Is.EqualTo(2), "out of the room: nothing more");
        }

        // ------------------------------------------------------------------ the ids heard on the seats

        [Test]
        public void TheIdsHeardOnTheSeatsAreTheMatchsAndTheHudsRoster()
        {
            serverRoom = RoomA;
            Duo();
            talk.Step();
            int version = talk.IdsVersion;
            Assert.That(net.SessionRoster[2].Get("id"), Is.EqualTo(""));
            GDict before = net.SessionRoster[2];
            room.Ids[2] = "id-of-foe1";
            room.Ids[0] = "someone-else";            // (this phone's own seat: always the Cloud's id, never the room's)
            talk.Step();
            Assert.That(talk.IdsVersion, Is.EqualTo(version + 1));
            Assert.That(talk.IdOf(2), Is.EqualTo("id-of-foe1"));
            Assert.That(arena.PlayerIdOf(2), Is.EqualTo("id-of-foe1"), "the match's PlayerIdOf");
            Assert.That(talk.IdOf(0), Is.EqualTo(""));
            Assert.That(talk.IdOf(-1), Is.EqualTo(""));
            Assert.That(talk.IdOf(999), Is.EqualTo(""));
            Assert.That(net.SessionRoster[2].Get("id"), Is.EqualTo("id-of-foe1"), "the HUD's roster made again");
            Assert.That(net.SessionRoster[2], Is.Not.SameAs(before));
            Assert.That(net.SessionRoster[0].Get("id"), Is.EqualTo(""), "this phone's: the Cloud's (none here)");
            GDict again = net.SessionRoster[2];
            talk.Step();
            Assert.That(talk.IdsVersion, Is.EqualTo(version + 1), "nothing new");
            Assert.That(net.SessionRoster[2], Is.SameAs(again));

            Duo(On | RosterFlags.Left);
            talk.Step();
            Assert.That(Seat(room, 2).Get("id"), Is.EqualTo("id-of-foe1"), "the seats again carry the ids heard");

            talk.Leave();
            Assert.That(talk.IdOf(2), Is.EqualTo(""), "out of the room: no ids");
            Assert.That(net.SessionRoster[2].Get("id"), Is.EqualTo(""));
        }

        [Test]
        public void ASeatsIdStaysOnceHeardAfterItsPlayerLeftTheRoom()
        {
            serverRoom = RoomA;
            Duo();
            room.Ids[3] = "id-of-foe2";
            talk.Step();
            int version = talk.IdsVersion;
            room.Ids.Remove(3);                     // (FOE2 left: the talk room no longer says its seat's id)
            Duo(On | RosterFlags.Left);
            talk.Step();
            Assert.That(talk.IdOf(3), Is.EqualTo("id-of-foe2"), "team_arena.gd's _enemy_id stays from _setup: the results' enemy_id");
            Assert.That(talk.IdsVersion, Is.EqualTo(version), "nothing new");
            Assert.That(Seat(room, 3).Get("id"), Is.EqualTo("id-of-foe2"), "the seats still carry it, marked left");
            room.Ids[3] = "id-of-another";
            talk.Step();
            Assert.That(talk.IdOf(3), Is.EqualTo("id-of-another"), "another id heard on the seat takes its place");
            Assert.That(talk.IdsVersion, Is.EqualTo(version + 1));
            talk.Leave();
            Assert.That(talk.IdOf(3), Is.EqualTo(""), "out of the room: no ids");
        }

        [Test]
        public void TheOneVsOnesOpponentIsNamedByTheIdHeard()
        {
            serverRoom = RoomA;
            Welcome(MatchMode.Solo);
            RosterOf((0, 0, "WOLF", "default", On), (1, 1, "RIVAL", "default", On));
            talk.Step();
            Assert.That(net.Opponent.Get("id"), Is.EqualTo(""));
            room.Ids[1] = "id-of-rival";
            talk.Step();
            Assert.That(net.Opponent.Get("id"), Is.EqualTo("id-of-rival"));
            Assert.That(net.Opponent.Get("name"), Is.EqualTo("RIVAL"));
        }

        // ------------------------------------------------------------------ a reconnect, another match, the way out

        [Test]
        public void TheRoomStaysThroughAReconnectAndAnotherServerRoomIsAnotherTalkRoom()
        {
            serverRoom = RoomA;
            Duo();
            talk.Step();
            View.Reset();                           // the line lost: a new socket, no WELCOME yet
            talk.Step();
            Assert.That(talk.InSession, Is.True, "the room stays while the match's line comes back");
            Duo();                                  // the new socket's WELCOME and ROSTER: the same server room
            talk.Step();
            Assert.That(room.Enters, Is.EqualTo(1), "not entered again");
            Assert.That(room.Leaves, Is.EqualTo(0));
            Assert.That(room.Rosters, Is.GreaterThanOrEqualTo(1), "the seats again");

            serverRoom = RoomB;                     // (never within one scene: another match's seat)
            talk.Step();
            Assert.That(room.Leaves, Is.EqualTo(1), "the old talk room left");
            Assert.That(room.Enters, Is.EqualTo(2));
            Assert.That(room.Name, Is.EqualTo(MatchTalkKeys.Room(RoomB)));
            Assert.That(talk.Entered, Is.EqualTo(RoomB));
        }

        [Test]
        public void TheWayOutLeavesTheRoomForGood()
        {
            serverRoom = RoomA;
            Duo();
            talk.Step();
            talk.Leave();
            Assert.That(room.Leaves, Is.EqualTo(1));
            Assert.That(talk.InSession, Is.False);
            Assert.That(talk.Entered, Is.EqualTo(""));
            room.Said.Clear();
            AssertOff("left");
            for (int i = 0; i < 3; i++)
                talk.Step();
            Assert.That(room.Enters, Is.EqualTo(1), "never in again in this scene (the match's WELCOME is still there)");
            talk.Leave();
            Assert.That(room.Leaves, Is.EqualTo(1), "once");
        }

        [Test]
        public void TheScenesEndLeavesTheRoomAndTheSessionHasNoTalk()
        {
            serverRoom = RoomA;
            Duo();
            talk.Step();
            UnityEngine.Object.DestroyImmediate(talk);
            Assert.That(room.Leaves, Is.EqualTo(1), "arena.gd's leave_session at _exit_tree");
            Assert.That(net.Talk, Is.Null);
            Assert.That(net.SendChat("hello"), Is.EqualTo(OnlineNetView.OFF));
        }

        [Test]
        public void TheRegisteredRoomIsTheOneUsedWhenNoneIsGiven()
        {
            var registered = new TalkRoom();
            Services.Register<IMatchTalkRoom>(registered);
            var go = new GameObject("Online talk, registered room (test)");
            try
            {
                var t = go.AddComponent<OnlineTalk>();
                t.enabled = false;
                t.Arena = arena;
                t.ServerRoom = () => RoomA;
                Assert.That(t.Room, Is.SameAs(registered), "the Cloud's, where the app registers it");
                Duo();
                t.Step();
                Assert.That(registered.Enters, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
            Assert.That(registered.Leaves, Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ a frame allocates nothing

        [Test]
        public void AFrameAllocatesNothing()
        {
            serverRoom = RoomA;
            Duo();
            talk.Step();
            room.Mates.Add("id-of-mate");
            room.Ids[1] = "id-of-mate";
            room.Marks.Add(new KeyValuePair<string, GVec3>("id-of-mate", new GVec3(1f, 0f, 1f)));
            var into = new List<KeyValuePair<string, Vector3>>(4);
            Action frame = () =>
            {
                talk.Step();
                net.LiveMarkers(into);
                if (net.VoiceMates() != 1 || net.TeamLineMates().Mates != 0 || !net.VoiceMate("id-of-mate"))
                    throw new InvalidOperationException();
                if (net.SessionRoster.Count != 4 || into.Count != 1)
                    throw new InvalidOperationException();
            };
            QuietFrame.AllocatesNothing(() => { for (int i = 0; i < 1000; i++) frame(); }, "1000 frames");
        }

        // ------------------------------------------------------------------ the stand-in room ([sp-talk] the game's: CloudTalkRoom)

        sealed class TalkRoom : IMatchTalkRoom
        {
            public int Enters, Rosters, Leaves;
            public string Name = "";
            public byte[] Aes = Array.Empty<byte>(), Mac = Array.Empty<byte>();
            public long Size;
            public List<object> Seats = new List<object>();
            public bool In;
            public string Answer = "";
            public readonly List<string> Said = new List<string>();
            public readonly Dictionary<long, string> Ids = new Dictionary<long, string>();
            public readonly List<KeyValuePair<string, GVec3>> Marks = new List<KeyValuePair<string, GVec3>>();
            public GVec3 Marked;
            public readonly HashSet<string> Mates = new HashSet<string>();
            public (long Mates, long Takers) Lines;

            public event Action<string, string, bool> ChatFrom;
            public event Action<long, string> StickerFrom;
            public event Action<int, string> EmoteFrom;

            public void Enter(string room, byte[] aes, byte[] mac, long size, List<object> roster)
            {
                Enters++;
                Name = room;
                Aes = aes;
                Mac = mac;
                Size = size;
                Seats = roster;
                In = true;
            }

            public void Roster(List<object> roster)
            {
                Rosters++;
                Seats = roster;
            }

            public void Leave()
            {
                Leaves++;
                In = false;
            }

            public bool InSession => In;

            public string IdOf(long slot) => In && Ids.TryGetValue(slot, out string id) ? id : "";

            public string SendChat(string text, bool teamOnly = false)
            {
                Said.Add("chat " + text + (teamOnly ? " team" : " all"));
                return Answer;
            }

            public string SendQuick(long id, bool teamOnly = false)
            {
                Said.Add("quick " + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + (teamOnly ? " team" : " all"));
                return Answer;
            }

            public string SendSticker(long id)
            {
                Said.Add("sticker " + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Answer;
            }

            public string SendEmote(long e)
            {
                Said.Add("emote " + e.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Answer;
            }

            public string SendMarker(GVec3 pos)
            {
                Marked = pos;
                return Answer;
            }

            public void LiveMarkers(List<KeyValuePair<string, GVec3>> into)
            {
                into.Clear();
                for (int i = 0; i < Marks.Count; i++)
                    into.Add(Marks[i]);
            }

            public bool VoiceMate(string id) => Mates.Contains(id);

            public long VoiceMates() => Mates.Count;

            public (long Mates, long Takers) TeamLineMates() => Lines;

            public void Say(string text, string from, bool team) => ChatFrom?.Invoke(text, from, team);

            public void Stick(long id, string from) => StickerFrom?.Invoke(id, from);

            public void Emote(int e, string from) => EmoteFrom?.Invoke(e, from);
        }
    }
}
