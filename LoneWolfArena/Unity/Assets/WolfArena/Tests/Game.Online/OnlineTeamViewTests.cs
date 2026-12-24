// netarena lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineTeamViewTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// OnlineArenaView's team layer (OnlineTeamView: the HUD's ITeamArenaView, the spectating, the ROSTER's marks) on a
// MatchSession whose client hears the room's word from the test: WELCOME, ROSTER and ROUND put into its MatchView by hand,
// and SNAPSHOTs on time with YOUR STATE and the others the room sends (the drawing runs three snapshots behind them, so a
// state goes out five times before the view's frame reads it: OnlineFightersTests.SnapsAFrame), the room's tick the
// test's (TickClock); the HUD, the screens and the sounds as OnlineArenaViewTests' fakes write them down. As
// team_arena.gd, team_arena_net.gd and player.gd have them:
// - the team's size from the lobby's mode before the WELCOME and the room's after it; the teams' members in slot order
//   (the player too); no team leader on the match server;
// - status_of: up, knocked, out, left;
// - a player who LEFT: the feed's LEFT line and "<NAME> LEFT" once, in the fight; nothing on the first ROSTER of a view
//   nor at the match's END; out every round after; AWAY while the ROSTER says the line dropped (not connected, not left);
// - the revive: the candidate (in the FIGHT, within 2 m, not one another teammate revives), start_revive's checks and
//   REVIVE held with FIRE, the sight and the sprint let go, STOP, the room's revive time as the progress (the player's,
//   and a teammate's of the knocked player), another teammate's from the frame its REVIVING bit rose, REVIVE let go when
//   the room's revive ends or when the room never took it;
// - out of the round: the own fall for a moment, then the nearest teammate up, NEXT, the one who did it once no teammate
//   is up, nobody again at a new round's PREP; the 1 vs 1's rival; the eliminated view's camera (the own body, then cut
//   to the one watched);
// - a team frame allocating nothing;
// - [sp-voice] whose voice each fighter is for the team list's speaking indicators (ITeamVoiceIds): the ids the talk
//   heard on the seats, none for this phone's own fighter or a seat not heard, and none at all while no match talk
//   room is registered (through OnlineTalk as NetarenaHooks wires it).
// Nothing here leaves the machine (no socket: the room's word is the test's).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;
using WolfArena.Net.Protocol.Tests.Social;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineTeamViewTests
    {
        const double TickMs = 1000.0 / MatchProtocol.TickHz;
        const double Deg = Math.PI / 180.0;
        const ushort Up = OtherFlags.Seen | OtherFlags.OnFloor;
        const int On = RosterFlags.Connected;

        double now, tick;
        uint snapTick;
        MatchSession session;
        MatchControls controls;
        OnlineArenaView arena;
        OnlineArenaViewTests.ArenaHud hud;
        OnlineArenaViewTests.HeardAudio audio;
        MatchMe me;
        readonly OtherColliders walls = new OtherColliders();
        readonly List<MatchOther> others = new List<MatchOther>();
        readonly MatchRoomMessage msg = new MatchRoomMessage();
        readonly MatchSnapshot snap = new MatchSnapshot();

        [SetUp]
        public void ATeamMatchOnASessionThatHearsTheTest()
        {
            Services.Reset();                       // no GameState: a new install
            audio = new OnlineArenaViewTests.HeardAudio();
            Services.Register<IAudio>(audio);
            now = 0;
            tick = 0;
            snapTick = 0;
            me = Alive();
            others.Clear();
            var go = new GameObject("Online team view (test)");
            session = go.AddComponent<MatchSession>();
            session.Clock = () => now;
            // a client and its view, no socket (not a match url): the room's word comes from the test
            Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
            session.enabled = false;
            controls = go.AddComponent<MatchControls>();
            controls.Session = session;
            arena = go.AddComponent<OnlineArenaView>();
            arena.enabled = false;
            arena.Session = session;
            arena.Controls = controls;
            arena.TickClock = () => tick;
            controls.Arena = arena;
            arena.Screens = new OnlineArenaViewTests.PauseScreens();
            hud = new OnlineArenaViewTests.ArenaHud();
            arena.BindHud(hud);
            arena.Bind();
        }

        [TearDown]
        public void NothingLeft()
        {
            if (session != null)
                UnityEngine.Object.DestroyImmediate(session.gameObject);
            walls.PutBack();
            foreach (EffectsRunner r in UnityEngine.Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                UnityEngine.Object.DestroyImmediate(r.gameObject);
            }
            Services.Reset();
        }

        // ------------------------------------------------------------------ the room's word, by hand

        MatchView View => session.Client.View;

        void Welcome(MatchMode mode, byte you = 0, byte team = 0)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = you, Team = team, Mode = (byte)mode,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 8,
                Tick = 0, NextSeq = 0, Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100,
                Jump = 100, GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(View.OnWelcome(in w, now), Is.True);
        }

        // a ROSTER: each player's slot, team, name and RosterFlags
        void RosterOf(params (int slot, int team, string name, int flags)[] players)
        {
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            foreach ((int slot, int team, string name, int flags) in players)
                msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
                {
                    Slot = (byte)slot, Team = (byte)team, Flags = (byte)flags, Name = name, Outfit = "default",
                };
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        // a DUO: the player WOLF (slot 0) and MATE (1) on team 0, FOE1 (2) and FOE2 (3) on team 1; `mate` and `foe1` are
        // MATE's and FOE1's RosterFlags
        void Duo(int mate = On, int foe1 = On)
        {
            Welcome(MatchMode.Duo);
            DuoRoster(mate, foe1);
        }

        void DuoRoster(int mate = On, int foe1 = On) =>
            RosterOf((0, 0, "WOLF", On), (1, 0, "MATE", mate), (2, 1, "FOE1", foe1), (3, 1, "FOE2", On));

        // a SQUAD: WOLF, MATE, MATE2, MATE3 (slots 0-3, team 0) against FOE1..FOE4 (slots 4-7, team 1)
        void Squad()
        {
            Welcome(MatchMode.Squad);
            RosterOf((0, 0, "WOLF", On), (1, 0, "MATE", On), (2, 0, "MATE2", On), (3, 0, "MATE3", On),
                (4, 1, "FOE1", On), (5, 1, "FOE2", On), (6, 1, "FOE3", On), (7, 1, "FOE4", On));
        }

        void Solo()
        {
            Welcome(MatchMode.Solo);
            RosterOf((0, 0, "WOLF", On), (1, 1, "RIVAL", On));
        }

        void Round(MatchPhase phase, int round, uint start, uint end, uint fightStart = 0)
        {
            msg.Clear();
            msg.Type = RoomMsg.Round;
            MatchRound r = msg.Round;
            r.Phase = (byte)phase;
            r.Round = (byte)round;
            r.PhaseStart = start;
            r.PhaseEnd = end;
            r.Teams = 2;
            r.Scores[0] = 0;
            r.Scores[1] = 0;
            r.LastWinner = MatchProtocol.None;
            r.Flags = RoundFlags.Zone;
            r.Gun = MatchProtocol.None;
            r.Picker = MatchProtocol.None;
            r.PickMask = 0;
            r.ZoneStartR = MatchQuant.ZoneR16(40);
            r.Stage2 = 90;
            r.FightStart = fightStart;
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        // round 1 from the lobby to its fight (PREP 0 .. 600, the fight from 600), the room's tick at the fight's start
        void ToRoundOnesFight()
        {
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
        }

        // YOUR STATE: up at (x, z) with the room's full HP, reviving nobody
        static MatchMe Alive(float x = 0f, float z = 0f) => new MatchMe
        {
            X = x, Z = z, Flags = MeFlags.Alive | MeFlags.OnFloor, Hp = MatchQuant.Hp10(200), Partner = MatchProtocol.None,
        };

        // YOUR STATE: out of the round where it fell
        static MatchMe Gone(float x = 0f, float z = 0f) => new MatchMe { X = x, Z = z, Flags = MeFlags.OnFloor, Partner = MatchProtocol.None };

        // another fighter as a SNAPSHOT carries it (on the floor, seen), Godot space, radians
        static MatchOther O(int slot, double x, double z, ushort flags = Up, int hp = 200, double yaw = 0, double pitch = 0) =>
            new MatchOther
            {
                Slot = (byte)slot, X = MatchQuant.Pos16(x), Z = MatchQuant.Pos16(z), Yaw = MatchQuant.Yaw16(yaw),
                Pitch = MatchQuant.Pitch8(pitch), Flags = flags, Hp = (byte)hp,
            };

        // one SNAPSHOT on time (the room's interval after the last, so the drawing keeps its pace) with YOUR STATE `me` and
        // `others`, and the client's share of the phone's frame (its own fighter, the drawing)
        void Snap()
        {
            snapTick += 2;
            now += 2 * TickMs;
            snap.Clear();
            snap.Tick = snapTick;
            snap.Phase = (byte)MatchPhase.Fight;
            snap.Me = me;
            snap.OtherCount = others.Count;
            for (int i = 0; i < others.Count; i++)
                snap.Others[i] = others[i];
            Assert.That(View.OnSnapshot(snap, now), Is.True);
            session.Client.Own.OnSnapshot(in View.Me, now);
            View.Advance(now);
        }

        // what the room says now, as the view's next frame (of `delta` s) reads it: five snapshots of it (the drawing runs
        // three behind, between the second and the third of them: OnlineFightersTests.SnapsAFrame), then the frame
        void Show(float delta = 0.05f)
        {
            for (int i = 0; i < OnlineFightersTests.SnapsAFrame; i++)
                Snap();
            arena.Step(delta);
        }

        bool Held(ushort button) => (session.Wish.Held & button) != 0;

        // ------------------------------------------------------------------ the teams

        [Test]
        public void TheTeamsSizeIsTheLobbysModeUntilTheWelcomeThenTheRooms()
        {
            Assert.That(arena.TeamSize, Is.EqualTo(0), "no mode: no team layer");
            arena.ModeId = "duo";
            Assert.That(arena.TeamSize, Is.EqualTo(2), "team_match's mode, known before the match");
            arena.ModeId = "squad";
            Assert.That(arena.TeamSize, Is.EqualTo(4));
            Welcome(MatchMode.Duo);
            Assert.That(arena.TeamSize, Is.EqualTo(2), "the room's WELCOME");
            Assert.That(arena.MyTeam, Is.EqualTo(0));
        }

        [Test]
        public void TheOneVsOneIsATeamOfOne()
        {
            Solo();
            Assert.That(arena.TeamSize, Is.EqualTo(1), "no team layer");
        }

        [Test]
        public void TheMembersAreTheRostersTeamsInSlotOrderWithNoLeader()
        {
            Welcome(MatchMode.Duo, you: 1, team: 1);
            RosterOf((0, 0, "FOE1", On), (1, 1, "WOLF", On), (2, 1, "MATE", On), (3, 0, "FOE2", On));
            Assert.That(arena.MyTeam, Is.EqualTo(1));
            IReadOnlyList<IFighterView> mine = arena.Members(1);
            Assert.That(mine.Count, Is.EqualTo(2));
            Assert.That(mine[0], Is.SameAs(arena.Player), "the player too");
            Assert.That(mine[1].DisplayName, Is.EqualTo("MATE"));
            IReadOnlyList<IFighterView> theirs = arena.Members(0);
            Assert.That(theirs.Count, Is.EqualTo(2));
            Assert.That(theirs[0].DisplayName, Is.EqualTo("FOE1"));
            Assert.That(theirs[1].DisplayName, Is.EqualTo("FOE2"));
            Assert.That(arena.Members(2).Count, Is.EqualTo(0), "no such team");
            Assert.That(arena.TeamLeader(0), Is.Null, "nobody hosts on the match server");
            Assert.That(arena.TeamLeader(1), Is.Null);
        }

        [Test]
        public void TheLeaderIsTheLobbyGroupsOnThePlayersTeam()
        {
            Welcome(MatchMode.Squad, you: 1, team: 1);
            var group = (id: "", name: "", me: false);
            int asked = 0;
            arena.GroupLeader = () =>
            {
                asked++;
                return group;
            };
            group = ("id-mate", "MATE", false);
            RosterOf((0, 0, "FOE1", On), (1, 1, "WOLF", On), (2, 1, "MATE", On), (3, 0, "MATE", On), (4, 1, "OTHER", On));
            Assert.That(arena.TeamLeader(1), Is.SameAs(arena.FighterAt(2)), "team_leader: the group's leader, by its name on the ROSTER");
            Assert.That(arena.TeamLeader(0), Is.Null, "the other team's: no leader this phone knows");
            int before = asked;
            arena.TeamLeader(1);
            Assert.That(asked, Is.EqualTo(before), "looked up once a ROSTER");

            group = ("id-other", "MATE", false);
            arena.PlayerIdOf = slot => slot == 4 ? "id-other" : "";
            RosterOf((0, 0, "FOE1", On), (1, 1, "WOLF", On), (2, 1, "MATE", On), (4, 1, "OTHER", On));
            Assert.That(arena.TeamLeader(1), Is.SameAs(arena.FighterAt(4)), "the id the talk heard on a seat first");
            arena.PlayerIdOf = null;

            group = ("id-me", "", true);
            RosterOf((0, 0, "FOE1", On), (1, 1, "WOLF", On), (2, 1, "MATE", On));
            Assert.That(arena.TeamLeader(1), Is.SameAs(arena.Player), "the player leads the group");

            group = ("id-mate", "MATE", false);
            RosterOf((0, 0, "FOE1", On), (1, 1, "WOLF", On), (2, 1, "MATE", On), (4, 1, "MATE", On));
            Assert.That(arena.TeamLeader(1), Is.Null, "two of that name: no flag on a guess");
        }

        [Test]
        public void TheVoiceIdsAreTheIdsTheTalkHeardOnTheSeats()
        {
            Duo();
            IReadOnlyList<IFighterView> mine = arena.Members(0);
            IReadOnlyList<IFighterView> theirs = arena.Members(1);
            Assert.That(arena.VoiceIdOf(mine[1]), Is.EqualTo(""), "no talk yet: not known");
            string mate = new string('a', 32), foe = new string('b', 32);
            arena.PlayerIdOf = s => s == 1 ? mate : s == 2 ? foe : "";      // (NetarenaHooks: OnlineTalk.IdOf)
            Assert.That(mine[1].PlayerId, Is.EqualTo(""), "(the fighter view itself carries no player id)");
            Assert.That(arena.VoiceIdOf(mine[1]), Is.EqualTo(mate), "MATE's seat (slot 1): the id its talk heard");
            Assert.That(arena.VoiceIdOf(theirs[0]), Is.EqualTo(foe), "FOE1's (slot 2)");
            Assert.That(arena.VoiceIdOf(theirs[1]), Is.EqualTo(""), "a seat not heard yet");
            Assert.That(arena.VoiceIdOf(arena.Player), Is.EqualTo(""), "this phone's own: the HUD asks for it as ME");
            Assert.That(arena.VoiceIdOf(null), Is.EqualTo(""));
            ITeamVoiceIds ids = arena;
            Assert.That(ids.VoiceIdOf(mine[1]), Is.EqualTo(mate), "what the team HUD reads (HudTeam)");
        }

        /// [sp-voice] The whole way to a teammate's voice id, through the match's talk as NetarenaHooks wires it (the
        /// arena's PlayerIdOf is OnlineTalk.IdOf): the ids come only from the match's talk room (IMatchTalkRoom). With
        /// none registered no seat has one, so the team list's teammate rows and the voice popup's player rows stay dark;
        /// once a room heard a seat, the team list reads its id. [sp-talk: the game's room, the Cloud's, is
        /// TheSeatsIdsComeThroughTheCloudsTalkRoom's.]
        [Test]
        public void ATeammatesVoiceIdComesFromTheMatchTalkRoomOnly()
        {
            OnlineTalk talk = session.gameObject.AddComponent<OnlineTalk>();
            talk.enabled = false;                   // (its frames are the test's: Step)
            talk.Arena = arena;
            talk.ServerRoom = () => "q-0123456789abcdef01234567";
            arena.PlayerIdOf = talk.IdOf;
            Duo();
            IReadOnlyList<IFighterView> mine = arena.Members(0);
            ITeamVoiceIds ids = arena;
            talk.Step();
            Assert.That(talk.Room, Is.Null, "(no talk room registered)");
            Assert.That(ids.VoiceIdOf(mine[1]), Is.EqualTo(""), "no talk room: no id, so MATE's row cannot show MATE talking");

            string mate = new string('a', 32);
            var room = new SeatIdsRoom();
            room.Ids[1] = mate;
            talk.Room = room;
            talk.Step();
            Assert.That(room.InSession, Is.True, "(the talk room entered at the WELCOME)");
            Assert.That(ids.VoiceIdOf(mine[1]), Is.EqualTo(mate), "MATE's seat: the id the talk room heard");
            Assert.That(ids.VoiceIdOf(arena.Members(1)[0]), Is.EqualTo(""), "FOE1's seat: not heard yet");
            Assert.That(ids.VoiceIdOf(arena.Player), Is.EqualTo(""), "this phone's own: the HUD asks for it as ME");
        }

        /// [sp-talk] The whole way with the game's own talk room: OnlineTalk over CloudTalkRoom over this phone's Cloud, the
        /// other phones' Clouds in the same talk room over a relay in memory (MemRelay; TEST KEYS, no account uses them).
        /// Each phone claims its own seat; the ids the room heard reach the team list (VoiceIdOf: the teammate's row and
        /// voice popup row can light up), the opponent ids (KnownIdOf: watched_player_id, ADD FRIEND) and the results'
        /// enemy_id (REPORT, HISTORY's id, RECENT); a TEAM line of the teammate reaches the HUD's session.
        [Test]
        public void TheSeatsIdsComeThroughTheCloudsTalkRoom()
        {
            TalkPhones.Fresh();
            var relay = new MemRelay();
            MemRelay.Phone wolf = relay.Add("A", 1, "WOLF"), mate = relay.Add("M", 2, "MATE"), foe = relay.Add("F", 3, "FOE1");
            relay.Online();
            TalkPhones.UseGameOf(wolf);             // (game.gd is_player_id for KnownIdOf)
            const string server = "q-0123456789abcdef01234567";
            OnlineTalk talk = session.gameObject.AddComponent<OnlineTalk>();
            talk.enabled = false;                   // (its frames are the test's: Step)
            var net = new OnlineNetView { Arena = arena, Talk = talk };
            talk.Arena = arena;
            talk.Net = net;
            talk.ServerRoom = () => server;
            talk.Room = new CloudTalkRoom(() => wolf.C);
            arena.PlayerIdOf = talk.IdOf;
            Duo();
            var heard = new List<string>();
            net.ChatFrom += (text, from, team) => heard.Add(from + ":" + text + (team ? ":team" : ""));
            // the other phones' own OnlineTalk enters the same room: their seat marked as theirs
            TheirTalk(mate, server, 1);
            TheirTalk(foe, server, 2);
            ITeamVoiceIds ids = arena;
            IFighterView mateView = arena.Members(0)[1];
            relay.Until(() =>
            {
                talk.Step();
                return ids.VoiceIdOf(mateView) == mate.Id && arena.KnownIdOf(2) == foe.Id && mate.C.TeamLineMates().Takers == 1
                    && wolf.C.TeamLineMates().Takers == 1;
            }, 0.016, 900);
            Assert.That(talk.InSession && wolf.C.InMatchTalk(), Is.True, "this phone is in the match's talk room");
            Assert.That(ids.VoiceIdOf(mateView), Is.EqualTo(mate.Id), "MATE's row: the id its phone claimed");
            Assert.That(arena.KnownIdOf(2), Is.EqualTo(foe.Id), "FOE1's seat: its id for ADD FRIEND and REPORT");
            Assert.That(arena.KnownIdOf(3), Is.EqualTo(""), "FOE2's phone never came: no id");
            Assert.That(arena.KnownIdOf(0), Is.EqualTo(""), "(this phone's own seat is no opponent)");
            Assert.That(GV.Str(arena.MatchResult(false, 0, 0)["enemy_id"]), Is.EqualTo(foe.Id), "the results' enemy_id");
            // [pmatch] each other player's row of the results says his account, the result the match's room: REPORT is for exactly him
            Assert.That(arena.MatchResult(false, 0, 0).Get("match_room"), Is.EqualTo(""), "no room told");
            arena.RoomId = () => server;
            GDict result = arena.MatchResult(false, 0, 0);
            Assert.That(result.Get("match_room"), Is.EqualTo(server));
            var said = new List<string>();
            foreach (object row in (List<object>)result["rows"])
                said.Add(GV.Str(((GDict)row).Get("id", "says none")));
            Assert.That(said, Is.EqualTo(new[] { "", mate.Id, foe.Id, "" }), "the player's own row, MATE's, FOE1's, and FOE2's, whose phone never came");
            Assert.That(net.VoiceMate(mate.Id) && !net.VoiceMate(foe.Id), Is.True, "MATE is a teammate, FOE1 is not");
            Assert.That(net.VoiceMates(), Is.EqualTo(1));
            Assert.That(net.SessionRoster[1].Get("id"), Is.EqualTo(mate.Id), "the HUD's roster carries the heard ids");

            Assert.That(mate.C.SendChat("PUSH LEFT", true), Is.EqualTo(""));
            relay.Until(() =>
            {
                talk.Step();
                return heard.Count > 0;
            }, 0.016, 200);                         // (it may wait for MATE's pair key in this phone's hold)
            Assert.That(heard, Is.EqualTo(new[] { mate.Id + ":PUSH LEFT:team" }), "the teammate's TEAM line on this phone's HUD");

            talk.Leave();
            Assert.That(wolf.C.InSession || wolf.C.InMatchTalk(), Is.False, "out of the room for good with the match");
            Assert.That(talk.IdOf(1), Is.EqualTo(""));
            TalkPhones.Fresh();
        }

        // a phone's own match talk entering the room of `server` on seat `slot` of the DUO (Duo()'s seats)
        static void TheirTalk(MemRelay.Phone p, string server, long slot)
        {
            var seats = new List<object>();
            string[] names = { "WOLF", "MATE", "FOE1", "FOE2" };
            for (long s = 0; s < 4; s++)
            {
                seats.Add(new GDict
                {
                    { "slot", s }, { "id", "" }, { "name", names[s] }, { "bundle", "default" }, { "team", s < 2 ? 0L : 1L },
                    { "left", false }, { "me", s == slot },
                });
            }
            p.C.EnterMatchTalk(MatchTalkKeys.Room(server), MatchTalkKeys.Aes(server), MatchTalkKeys.Mac(server), 2, seats);
        }

        /// A match talk room that only enters and tells the ids it heard on the seats (the test's `Ids`).
        sealed class SeatIdsRoom : IMatchTalkRoom
        {
            public readonly Dictionary<long, string> Ids = new Dictionary<long, string>();
            bool inRoom;

            public void Enter(string room, byte[] aes, byte[] mac, long size, List<object> roster) => inRoom = true;
            public void Roster(List<object> roster) { }
            public void Leave() => inRoom = false;
            public bool InSession => inRoom;
            public string IdOf(long slot) => Ids.TryGetValue(slot, out string id) ? id : "";
            public string SendChat(string text, bool teamOnly = false) => "OFF";
            public string SendQuick(long id, bool teamOnly = false) => "OFF";
            public string SendSticker(long id) => "OFF";
            public string SendMarker(GVec3 pos) => "OFF";
            public void LiveMarkers(List<KeyValuePair<string, GVec3>> into) => into.Clear();
            public bool VoiceMate(string id) => false;
            public long VoiceMates() => 0;
            public (long Mates, long Takers) TeamLineMates() => (0, 0);
            public event Action<string, string, bool> ChatFrom { add { } remove { } }
            public event Action<long, string> StickerFrom { add { } remove { } }
        }

        [Test]
        public void StatusOfIsUpKnockedOutOrLeft()
        {
            Duo();
            ToRoundOnesFight();
            OnlineFighterView mate = arena.FighterAt(1);
            Assert.That(arena.StatusOf(mate), Is.EqualTo("up"));
            arena.TellDown(new MatchDown { Victim = 1, By = 2, Weapon = 0, Flags = DownFlags.Knocked });
            Assert.That(arena.StatusOf(mate), Is.EqualTo("knocked"));
            arena.TellDown(new MatchDown { Victim = 1, By = MatchProtocol.None, Weapon = MatchProtocol.DownByBleeding, Flags = DownFlags.Out });
            Assert.That(arena.StatusOf(mate), Is.EqualTo("out"));
            Assert.That(arena.StatusOf(null), Is.EqualTo("out"));
            DuoRoster(mate: RosterFlags.Left);
            Assert.That(arena.StatusOf(mate), Is.EqualTo("left"), "the ROSTER's left, whatever the round said");
        }

        // ------------------------------------------------------------------ the ROSTER's marks

        [Test]
        public void APlayerWhoLeftInTheFightIsSaidOnceAndStaysOut()
        {
            Duo();
            ToRoundOnesFight();
            hud.Calls.Clear();
            DuoRoster(mate: RosterFlags.Left);
            Assert.That(hud.Calls, Is.EqualTo(new[] { "AddTeamFeed MATE|1||0|||0|0|LEFT", "ShowCenter MATE LEFT|2|64" }),
                "team_arena_net.gd _on_member_left: out with the feed's LEFT line, and the centre's word");
            OnlineFighterView mate = arena.FighterAt(1);
            Assert.That(mate.Alive, Is.False);
            Assert.That(arena.StatusOf(mate), Is.EqualTo("left"));
            Assert.That(arena.Members(0), Has.Member(mate), "still on its team's list");
            hud.Calls.Clear();
            DuoRoster(mate: RosterFlags.Left);
            Assert.That(hud.Calls, Is.Empty, "said once");
            Round(MatchPhase.Prep, 2, 7200, 7800);
            Assert.That(mate.Alive, Is.False, "out every round after (_put_gone_down)");
            Assert.That(arena.FighterAt(2).Alive, Is.True, "everyone else in again");
        }

        [Test]
        public void AViewsFirstRosterAndTheMatchsEndSayNothing()
        {
            Duo(mate: RosterFlags.Left);
            Assert.That(hud.Calls, Has.No.Member("ShowCenter MATE LEFT|2|64"), "a phone that joins: who already left, without a word");
            Assert.That(hud.Calls, Has.No.Member("AddTeamFeed MATE|1||0|||0|0|LEFT"));
            Assert.That(arena.FighterAt(1).Alive, Is.False);
            Assert.That(arena.StatusOf(arena.FighterAt(1)), Is.EqualTo("left"));
            ToRoundOnesFight();
            Assert.That(arena.FighterAt(1).Alive, Is.False, "and out in the round");
            Round(MatchPhase.End, 1, 7200, 7800);
            hud.Calls.Clear();
            DuoRoster(mate: RosterFlags.Left, foe1: RosterFlags.Left);
            Assert.That(hud.Calls, Is.Empty, "the match's END: nobody is told");
            Assert.That(arena.FighterAt(2).Alive, Is.False, "out all the same");
        }

        [Test]
        public void APlayerWhoseLineDroppedIsAwayUntilBackOrGone()
        {
            Duo(foe1: 0);
            Assert.That(arena.FighterAt(2).Away, Is.True, "not connected, not left: the room holds its fighter");
            Assert.That(((IAwayFighterView)arena.FighterAt(2)).Away, Is.True, "the HUD's RECONNECTING... mark");
            Assert.That(arena.FighterAt(1).Away, Is.False);
            Assert.That(arena.StatusOf(arena.FighterAt(2)), Is.EqualTo("up"), "away is no status: it still stands");
            DuoRoster();
            Assert.That(arena.FighterAt(2).Away, Is.False, "back");
            DuoRoster(foe1: RosterFlags.Left);
            Assert.That(arena.FighterAt(2).Away, Is.False, "gone for good: LEFT, not away");
            RosterOf((0, 0, "WOLF", 0), (1, 0, "MATE", On), (2, 1, "FOE1", On), (3, 1, "FOE2", On));
            Assert.That(arena.FighterAt(0).Away, Is.False, "never the player's own");
        }

        [Test]
        public void WhoIsNotInTheRoomYetIsWaitedForAndNotCalledAway()
        {
            Duo(foe1: 0);
            Round(MatchPhase.Lobby, 0, 0, 0);
            Assert.That(arena.FighterAt(2).Away, Is.False, "he never was there: no RECONNECTING...");
            Assert.That(arena.PickNote, Is.EqualTo("WAITING FOR THE OTHER PLAYERS..."));
            Round(MatchPhase.Prep, 1, 0, 600);
            Assert.That(arena.FighterAt(2).Away, Is.True, "the room has his name: he was in, and his line dropped");
            Assert.That(arena.PickNote, Is.EqualTo(OnlineArenaView.TEAM_PICK_NOTE));
        }

        /// A team's match begins without a player who takes too long. The room has a place for him, and no name before he is in.
        [Test]
        public void WhoNeverCameDoesNotReconnect()
        {
            Welcome(MatchMode.Duo);
            FirstFoe("", 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            Assert.That(arena.FighterAt(2).Away, Is.False, "nobody has been there: no RECONNECTING...");
            FirstFoe("FOE1", On);
            Assert.That(arena.FighterAt(2).Away, Is.False, "in after all");
            FirstFoe("FOE1", 0);
            Assert.That(arena.FighterAt(2).Away, Is.True, "his line dropped");
        }

        [Test]
        public void WhoComesLastIntoATeamsMatchReadsNoWaiting()
        {
            const int ready = On | RosterFlags.Ready;
            Welcome(MatchMode.Duo);
            RosterOf((0, 0, "WOLF", On), (1, 0, "MATE", ready), (2, 1, "FOE1", RosterFlags.Left), (3, 1, "FOE2", ready));
            Round(MatchPhase.Lobby, 0, 0, 0);
            Assert.That(arena.PickNote, Is.EqualTo(""), "everybody else is in and ready, or has left");
            RosterOf((0, 0, "WOLF", On), (1, 0, "MATE", ready), (2, 1, "FOE1", RosterFlags.Left), (3, 1, "FOE2", On));
            Assert.That(arena.PickNote, Is.EqualTo("WAITING FOR THE OTHER PLAYERS..."), "FOE2's phone still loads");
        }

        void FirstFoe(string name, int flags) =>
            RosterOf((0, 0, "WOLF", On), (1, 0, "MATE", On), (2, 1, name, flags), (3, 1, "FOE2", On));

        // ------------------------------------------------------------------ the revive

        [Test]
        public void TheReviveCandidateIsTheKnockedTeammateInReachInTheFight()
        {
            Duo();
            others.Add(O(1, 1.5, 0, Up | OtherFlags.Knocked, hp: 80));
            others.Add(O(2, -10, 0));
            Show();
            OnlineFighterView mate = arena.FighterAt(1);
            Assert.That(mate.Knocked, Is.True, "the snapshot's KNOCKED");
            Assert.That(mate.KnockHp, Is.EqualTo(80f), "its hp: the knock hp while knocked");
            Assert.That(arena.ReviveCandidate(arena.Player), Is.Null, "not before the FIGHT");
            ToRoundOnesFight();
            Show();
            Assert.That(arena.ReviveCandidate(arena.Player), Is.SameAs(mate), "1.5 m away");
            Assert.That(arena.ReviveCandidate(mate), Is.Null, "a knocked fighter revives nobody");
            Assert.That(arena.ReviveCandidate(arena.FighterAt(2)), Is.Null, "nobody of FOE1's team is knocked");
            others[0] = O(1, 2.5, 0, Up | OtherFlags.Knocked, hp: 80);
            Show();
            Assert.That(arena.ReviveCandidate(arena.Player), Is.Null, "out of REVIVE_RANGE");
            Assert.That(arena.StartRevive(arena.Player, mate), Is.False, "nor can its revive start");
        }

        [Test]
        public void StartReviveHoldsReviveUntilStop()
        {
            Duo();
            ToRoundOnesFight();
            others.Add(O(1, 1.5, 0, Up | OtherFlags.Knocked, hp: 80));
            others.Add(O(2, -10, 0));
            Show();
            OnlineFighterView mate = arena.FighterAt(1), foe = arena.FighterAt(2);
            Assert.That(arena.StartRevive(mate, mate), Is.False, "the player's own revive only (runs_here)");
            Assert.That(arena.StartRevive(arena.Player, foe), Is.False, "not an enemy, nor one standing");
            Assert.That(Held(MatchButtons.Revive), Is.False);
            Assert.That(arena.StartRevive(arena.Player, mate), Is.True);
            Assert.That(Held(MatchButtons.Revive), Is.True, "REVIVE held");
            Assert.That(Held(MatchButtons.Fire) || Held(MatchButtons.Ads) || Held(MatchButtons.Sprint), Is.False,
                "FIRE let go, the sight and the sprint ended (start_revive)");
            arena.CancelRevive(mate);
            Assert.That(Held(MatchButtons.Revive), Is.True, "STOP is the player's own");
            arena.CancelRevive(arena.Player);
            Assert.That(Held(MatchButtons.Revive), Is.False, "STOP");
        }

        [Test]
        public void TheProgressIsTheRoomsReviveTimeAndReviveIsLetGoWhenItEnds()
        {
            Duo();
            ToRoundOnesFight();
            others.Add(O(1, 1.5, 0, Up | OtherFlags.Knocked, hp: 80));
            Show();
            OnlineFighterView mate = arena.FighterAt(1), wolf = arena.FighterAt(0);
            Assert.That(arena.ReviveProgress(mate), Is.EqualTo(-1f), "nobody revives it");
            Assert.That(arena.StartRevive(arena.Player, mate), Is.True);
            me.Revive = MatchQuant.Ms16(4.0);
            me.Partner = 1;
            Show();
            Assert.That(wolf.Reviving, Is.SameAs(mate), "YOUR STATE's partner");
            Assert.That(arena.ReviveProgress(mate), Is.EqualTo(0.2f).Within(1e-4f), "4 s of REVIVE_S left");
            me.Revive = MatchQuant.Ms16(1.0);
            Show();
            Assert.That(arena.ReviveProgress(mate), Is.EqualTo(0.8f).Within(1e-4f));
            Assert.That(Held(MatchButtons.Revive), Is.True, "held while the room revives");
            // done: the room's revive over, the teammate up
            me.Revive = 0;
            me.Partner = MatchProtocol.None;
            others[0] = O(1, 1.5, 0);
            Show();
            Assert.That(Held(MatchButtons.Revive), Is.False, "let go once the revive ended");
            Assert.That(wolf.Reviving, Is.Null);
            Assert.That(arena.ReviveProgress(mate), Is.EqualTo(-1f));
        }

        [Test]
        public void AReviveTheRoomNeverTookIsLetGo()
        {
            Duo();
            ToRoundOnesFight();
            others.Add(O(1, 1.5, 0, Up | OtherFlags.Knocked, hp: 80));
            Show();
            Assert.That(arena.StartRevive(arena.Player, arena.FighterAt(1)), Is.True);
            tick += OnlineArenaView.REVIVE_ASK_S * MatchProtocol.TickHz - 1;
            arena.Step(0.05f);
            Assert.That(Held(MatchButtons.Revive), Is.True, "the room has a moment to take it");
            tick += 1;
            arena.Step(0.05f);
            Assert.That(Held(MatchButtons.Revive), Is.False, "never taken: let go");
        }

        [Test]
        public void TheKnockedPlayersProgressIsYourStatesReviveTime()
        {
            Duo();
            ToRoundOnesFight();
            me.Flags = MeFlags.Alive | MeFlags.OnFloor | MeFlags.Knocked;
            me.KnockHp = MatchQuant.Hp10(70);
            me.Revive = MatchQuant.Ms16(2.5);
            me.Partner = 1;
            others.Add(O(1, 1, 0, Up | OtherFlags.Reviving));
            Show();
            OnlineFighterView wolf = arena.FighterAt(0);
            Assert.That(wolf.Knocked, Is.True);
            Assert.That(wolf.KnockHp, Is.EqualTo(70f).Within(1e-3f));
            Assert.That(arena.ReviveProgress(wolf), Is.EqualTo(0.5f).Within(1e-4f), "MATE revives the player: 2.5 s of 5 left");
            Assert.That(arena.FighterAt(1).Reviving, Is.SameAs(wolf), "whom MATE revives: its nearest knocked teammate");
            Assert.That(wolf.Reviving, Is.Null, "a knocked player revives nobody");
            Assert.That(arena.ReviveCandidate(wolf), Is.Null);
        }

        [Test]
        public void AnotherTeammatesReviveRunsFromItsRevivingBit()
        {
            Squad();
            ToRoundOnesFight();
            others.Add(O(1, 2.5, 0, Up | OtherFlags.Reviving));
            others.Add(O(2, 1.5, 0, Up | OtherFlags.Knocked, hp: 90));
            others.Add(O(3, 20, 0));
            Show();
            OnlineFighterView mate = arena.FighterAt(1), down = arena.FighterAt(2);
            Assert.That(mate.Reviving, Is.SameAs(down), "its nearest knocked teammate within REVIVE_CANCEL_M");
            Assert.That(arena.ReviveProgress(down), Is.EqualTo(0f).Within(1e-6f), "from the frame its bit rose");
            tick += 150;
            Assert.That(arena.ReviveProgress(down), Is.EqualTo(0.5f).Within(1e-4f), "2.5 s of REVIVE_S at the room's tick");
            Assert.That(arena.ReviveCandidate(arena.Player), Is.Null, "one another teammate revives is no candidate");
            Assert.That(arena.StartRevive(arena.Player, down), Is.False);
            others[0] = O(1, 2.5, 0);
            Show();
            Assert.That(mate.Reviving, Is.Null);
            Assert.That(arena.ReviveProgress(down), Is.EqualTo(-1f));
            Assert.That(arena.ReviveCandidate(arena.Player), Is.SameAs(down), "free again");
        }

        // ------------------------------------------------------------------ out of the round

        [Test]
        public void OutTheCameraFollowsTheNearestTeammateUpAfterAMomentThenNext()
        {
            Squad();
            ToRoundOnesFight();
            others.Add(O(1, 5, 0));
            others.Add(O(2, 10, 0));
            others.Add(O(3, 20, 0));
            others.Add(O(4, -8, 0));
            Show();
            Assert.That(arena.Spectated(), Is.Null, "up: the own view");
            arena.SpectateNext();
            Assert.That(arena.Spectated(), Is.Null, "NEXT is for one who is out");
            arena.TellDown(new MatchDown { Victim = 0, By = 4, Weapon = 0, Flags = DownFlags.Out });
            me = Gone();
            Show(0.5f);
            Assert.That(arena.Player.Alive, Is.False);
            Assert.That(arena.Spectated(), Is.Null, "the own fall first (SPECTATE_WAIT_S)");
            arena.Step(0.6f);
            Assert.That(arena.Spectated(), Is.SameAs(arena.FighterAt(1)), "the nearest teammate up");
            Assert.That(arena.SpectatingNow(), Is.SameAs(arena.FighterAt(1)), "player.gd spectating_now()");
            arena.SpectateNext();
            Assert.That(arena.Spectated(), Is.SameAs(arena.FighterAt(2)), "NEXT");
            arena.Step(0.05f);
            Assert.That(arena.Spectated(), Is.SameAs(arena.FighterAt(2)), "kept while it is up");
            arena.SpectateNext();
            Assert.That(arena.Spectated(), Is.SameAs(arena.FighterAt(3)));
            arena.SpectateNext();
            Assert.That(arena.Spectated(), Is.SameAs(arena.FighterAt(1)), "round again");

            // MATE knocked: the nearest teammate still up
            others[0] = O(1, 5, 0, Up | OtherFlags.Knocked, hp: 100);
            Show();
            Assert.That(arena.Spectated(), Is.SameAs(arena.FighterAt(2)), "a knocked teammate is not up");

            // every teammate down: the one who did it
            others[0] = O(1, 5, 0, Up | OtherFlags.Dead, hp: 0);
            others[1] = O(2, 10, 0, Up | OtherFlags.Dead, hp: 0);
            others[2] = O(3, 20, 0, Up | OtherFlags.Dead, hp: 0);
            Show();
            Assert.That(arena.Spectated(), Is.SameAs(arena.FighterAt(4)), "no teammate up: the one who took the player out");

            // a new round's PREP: nobody watched
            Round(MatchPhase.Prep, 2, 7200, 7800);
            Assert.That(arena.Spectated(), Is.Null, "reset_for_round");
        }

        [Test]
        public void TheOneVsOnesOutPlayerWatchesTheRival()
        {
            Solo();
            ToRoundOnesFight();
            others.Add(O(1, 6, 0));
            Show();
            arena.TellDown(new MatchDown { Victim = 0, By = 1, Weapon = 0, Flags = DownFlags.Out });
            me = Gone();
            Show(0.5f);
            Assert.That(arena.Spectated(), Is.Null, "the own fall first");
            arena.Step(0.6f);
            Assert.That(arena.Spectated(), Is.SameAs(arena.Bot), "player.gd die: the one who did it");
        }

        [Test]
        public void TheEliminatedViewIsTheOwnBodyThenCutToTheOneWatched()
        {
            walls.PutAside();                       // (this view stops at walls: nothing solid of another test's scene here)
            Duo();
            ToRoundOnesFight();
            others.Add(O(1, 4, 2, yaw: 1.0, pitch: 0.3));
            others.Add(O(2, -6, 0));
            Show();
            var cam = new GameObject("Eliminated view (test)").AddComponent<Camera>();
            try
            {
                arena.TellDown(new MatchDown { Victim = 0, By = 2, Weapon = 0, Flags = DownFlags.Out });
                me = Gone();
                Show(0.1f);
                Assert.That(arena.Spectated(), Is.Null, "still the own fall");
                float yaw = (float)session.Wish.Yaw;
                for (int i = 0; i < 200; i++)
                    arena.PlaceDeadView(cam, 0.05f);
                // down at the own body: 0.6 m up, the pitch eased to -38 deg, the arm out to 4.5 m, the yaw kept
                Quaternion view = PlayerCamera.ViewRotation(yaw, (float)(-38.0 * Deg));
                Vector3 at = PlayerCamera.CameraPosition(arena.Player.Position + Vector3.up * 0.6f, view, OnlineArenaView.DEAD_VIEW_DIST);
                Assert.That(Quaternion.Angle(cam.transform.rotation, view), Is.LessThan(0.01f));
                Assert.That(Vector3.Distance(cam.transform.position, at), Is.LessThan(1e-3f), cam.transform.position + " not " + at);

                // the wait over: cut at once to the teammate watched, behind its shoulder, its aim's yaw and 0.6 of its pitch
                arena.Step(1f);
                OnlineFighterView mate = arena.FighterAt(1);
                Assert.That(arena.Spectated(), Is.SameAs(mate));
                arena.PlaceDeadView(cam, 0.05f);
                double p = mate.AimPitchGodot * 0.6;
                p = p < -25.0 * Deg ? -25.0 * Deg : p > 15.0 * Deg ? 15.0 * Deg : p;
                view = PlayerCamera.ViewRotation(mate.AimYawGodot, (float)(p - 6.0 * Deg));
                at = PlayerCamera.CameraPosition(mate.Position + Vector3.up * (float)(mate.EyeHeight + 0.02), view, PlayerCamera.CAM_DIST);
                Assert.That(Quaternion.Angle(cam.transform.rotation, view), Is.LessThan(0.01f));
                Assert.That(Vector3.Distance(cam.transform.position, at), Is.LessThan(1e-3f), cam.transform.position + " not " + at);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cam.gameObject);
            }
        }

        // the scene's camera with the player's own view on it (OnlineCamera, as TeamArenaNetEntry puts it there), and nothing
        // solid in the world but what the test builds
        OnlineCamera AnEye()
        {
            walls.PutAside();
            var eye = session.gameObject.AddComponent<OnlineCamera>();
            eye.enabled = false;
            var view = new GameObject("view (test)", typeof(Camera));
            view.transform.SetParent(session.transform, false);
            eye.ViewCamera = view.GetComponent<Camera>();
            eye.Session = session;
            eye.Arena = arena;
            eye.Controls = controls;
            return eye;
        }

        // a box of the map (Unity space), under the match's object: gone with it
        GameObject Wall(Vector3 at, Vector3 size)
        {
            var box = new GameObject("wall (test)", typeof(BoxCollider)) { layer = Layers.World };
            box.transform.SetParent(session.transform, false);
            box.transform.position = at;
            box.GetComponent<BoxCollider>().size = size;
            Physics.SyncTransforms();
            return box;
        }

        // the view of a frame while out: the own view's LateUpdate (order 5), then the eliminated one's (10)
        void DrawOut(OnlineCamera eye, float delta = 0.05f)
        {
            eye.Step(delta);
            arena.PlaceDeadView(eye.ViewCamera, delta);
        }

        void PlayerOut()
        {
            arena.TellDown(new MatchDown { Victim = 0, By = 2, Weapon = 0, Flags = DownFlags.Out });
            me = Gone();
            Show(0.1f);
            Assert.That(arena.Player.Alive, Is.False);
            Assert.That(arena.Spectated(), Is.Null, "the own fall first");
        }

        [Test]
        public void AWallBehindTheFighterStopsTheEliminatedView()
        {
            Duo();
            ToRoundOnesFight();
            others.Add(O(1, 8, 0));                 // MATE, looking along Unity's +Z as the player does
            others.Add(O(2, -8, 20));
            Show();
            OnlineCamera eye = AnEye();
            Transform cam = eye.ViewCamera.transform;
            GameObject wall = Wall(new Vector3(4f, 3f, -1.5f), new Vector3(40f, 8f, 1f));      // its face 1 m behind them both
            eye.Step(0.05f);
            Assert.That(cam.position.z, Is.InRange(-1f, -0.6f), "up: the own view stops at the wall");
            PlayerOut();
            for (int i = 0; i < 60; i++)
            {
                DrawOut(eye);
                Assert.That(cam.position.z, Is.GreaterThan(-1f), "frame " + i + ": the own fall is seen from this side of the wall");
            }
            Assert.That(cam.position.z, Is.LessThan(-0.6f), "as far back as the wall lets it");
            arena.Step(1f);
            OnlineFighterView mate = arena.FighterAt(1);
            Assert.That(arena.Spectated(), Is.SameAs(mate));
            for (int i = 0; i < 60; i++)
            {
                DrawOut(eye);
                Assert.That(cam.position.z, Is.GreaterThan(-1f), "frame " + i + ": the teammate watched too");
                Assert.That(Physics.Linecast(mate.Position + Vector3.up * mate.EyeHeight, cam.position, Layers.CamMask), Is.False,
                    "frame " + i + ": nothing between the camera and the one watched");
            }
            Assert.That(cam.position.z, Is.LessThan(-0.6f));
            // the wall gone: the whole arm again
            UnityEngine.Object.DestroyImmediate(wall);
            Physics.SyncTransforms();
            for (int i = 0; i < 60; i++)
                DrawOut(eye);
            Quaternion view = PlayerCamera.ViewRotation(mate.AimYawGodot, (float)(-6.0 * Deg));
            Vector3 at = PlayerCamera.CameraPosition(mate.Position + Vector3.up * (float)(mate.EyeHeight + 0.02), view, PlayerCamera.CAM_DIST);
            Assert.That(Vector3.Distance(cam.position, at), Is.LessThan(0.01f), cam.position + " not " + at);
        }

        [Test]
        public void TheEliminatedViewBeginsWhereTheOwnViewWasAndANewRoundsStandsAtRest()
        {
            Duo();
            ToRoundOnesFight();
            me.Gun = 5;                             // the sniper
            others.Add(O(1, 8, 0));
            others.Add(O(2, -8, 20));
            Show();
            OnlineCamera eye = AnEye();
            Camera view = eye.ViewCamera;
            controls.ToggleAds();
            Assert.That(controls.IsScoped(), Is.True);
            for (int i = 0; i < 60; i++)
                eye.Step(0.05f);
            Assert.That(eye.Rig.SpringLength, Is.EqualTo(PlayerCamera.SCOPE_DIST).Within(1e-3f));
            float zoomed = view.fieldOfView;
            Assert.That(zoomed, Is.LessThan(30f), "in the scope");
            Vector3 was = view.transform.position;
            PlayerOut();
            controls.Step(1f / 60f);
            Assert.That(controls.IsScoped(), Is.False, "fighter.gd die: the sight is down");
            DrawOut(eye, 1f / 60f);
            Assert.That(Vector3.Distance(view.transform.position, was), Is.InRange(0.3f, 1.2f), "player.gd: the arm eases out of the scope");
            Assert.That(view.fieldOfView, Is.InRange(zoomed, 45f), "the zoom too");
            for (int i = 0; i < 100; i++)
                DrawOut(eye);
            Assert.That(view.fieldOfView, Is.EqualTo((float)PlayerCamera.HipFov).Within(0.01f));
            Assert.That(Vector3.Distance(view.transform.position, arena.Player.Position + Vector3.up * 0.6f),
                Is.EqualTo(Mathf.Sqrt(OnlineArenaView.DEAD_VIEW_DIST * OnlineArenaView.DEAD_VIEW_DIST + PlayerCamera.HIP_PIVOT.sqrMagnitude)).Within(0.01f));

            // the next round: up at its spawn, the own view there at once
            Round(MatchPhase.Prep, 2, 7200, 7800);
            me = Alive(12f, -9f);
            Show();
            eye.Step(1f / 60f);
            Quaternion turn = PlayerCamera.ViewRotation(session.Wish.Yaw, session.Wish.Pitch);
            Vector3 at = PlayerCamera.CameraPosition(arena.Player.Position + Vector3.up * PlayerCamera.CAM_HEIGHT, turn, PlayerCamera.CAM_DIST);
            Assert.That(Vector3.Distance(view.transform.position, at), Is.LessThan(0.03f), view.transform.position + " not " + at);
            // and out again there: from the own view as it is now, not from the last round's fall
            PlayerOut();
            Quaternion before = view.transform.rotation;
            DrawOut(eye, 1f / 60f);
            Assert.That(Quaternion.Angle(view.transform.rotation, before), Is.LessThan(3f), "the turn eases from the own view's");
        }

        [Test]
        public void AMatchComeBackToWhileOutShowsTheOwnFallAlongTheAimAtOnce()
        {
            Duo();
            ToRoundOnesFight();
            others.Add(O(1, 8, 0));
            others.Add(O(2, -8, 20));
            Show();
            session.Wish.Yaw = 2.0;
            PlayerOut();
            OnlineCamera eye = AnEye();             // (a new scene's: no frame of the own view was ever drawn on it)
            Transform cam = eye.ViewCamera.transform;
            DrawOut(eye, 1f / 60f);
            Assert.That(Quaternion.Angle(cam.rotation, PlayerCamera.ViewRotation(2.0, 0.0)), Is.LessThan(3f), "along the aim, turning down");
            Assert.That(Vector3.Distance(cam.position, arena.Player.Position + Vector3.up * PlayerCamera.CAM_HEIGHT),
                Is.InRange(PlayerCamera.CAM_DIST - 0.2f, OnlineArenaView.DEAD_VIEW_DIST), "behind the own body");
        }

        [Test]
        public void AOneVsOneWonWhileOutHoldsTheEliminatedViewsTurn()
        {
            Solo();
            ToRoundOnesFight();
            others.Add(O(1, 6, 9, yaw: 1.0));
            Show();
            OnlineCamera eye = AnEye();
            Transform cam = eye.ViewCamera.transform;
            eye.Step(0.05f);
            arena.TellDown(new MatchDown { Victim = 0, By = 1, Weapon = 0, Flags = DownFlags.Out });
            me = Gone();
            Show(0.1f);
            for (int i = 0; i < 4; i++)
                DrawOut(eye);                       // (0.2 s of the own fall: the view is turning down still)
            // the other side leaves: arena.gd _conclude, the match is won with the player out
            arena.TellEnded(new MatchEnded { Winner = 0, Reason = ResultReason.OtherSideLeft, Won = true });
            Assert.That(arena.VictoryCam, Is.True);
            Assert.That(arena.Player.Alive, Is.False);
            Quaternion held = cam.rotation;
            for (int i = 0; i < 60; i++)
                DrawOut(eye);
            Assert.That(Quaternion.Angle(cam.rotation, held), Is.LessThan(0.01f), "player.gd _process, victory_cam: the view stays as it was");
            Assert.That(Vector3.Distance(cam.position, arena.Player.Position + Vector3.up * 0.6f),
                Is.EqualTo(Mathf.Sqrt(OnlineArenaView.DEAD_VIEW_DIST * OnlineArenaView.DEAD_VIEW_DIST + PlayerCamera.HIP_PIVOT.sqrMagnitude)).Within(0.01f),
                "its arm eases on out");
        }

        // ------------------------------------------------------------------ a frame

        [Test]
        public void ATeamFrameAllocatesNothing()
        {
            Squad();
            ToRoundOnesFight();
            others.Add(O(1, 2.5, 0, Up | OtherFlags.Reviving));
            others.Add(O(2, 1.5, 0, Up | OtherFlags.Knocked, hp: 90));
            others.Add(O(3, 20, 0));
            others.Add(O(4, -8, 0));
            Show();
            arena.TellDown(new MatchDown { Victim = 0, By = 4, Weapon = 0, Flags = DownFlags.Out });
            me = Gone();
            Show(2f);
            var cam = new GameObject("Eliminated view (test)").AddComponent<Camera>();
            try
            {
                arena.Step(0.05f);
                arena.PlaceDeadView(cam, 0.05f);
                arena.SpectateNext();
                QuietFrame.AllocatesNothing(() =>
                {
                    tick += 1;
                    arena.Step(0.05f);
                    arena.PlaceDeadView(cam, 0.05f);
                    arena.ReviveProgress(arena.FighterAt(2));
                    arena.StatusOf(arena.FighterAt(1));
                    arena.SpectateNext();
                }, "a frame of a dead player who watches his team");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cam.gameObject);
            }
        }
    }
}
