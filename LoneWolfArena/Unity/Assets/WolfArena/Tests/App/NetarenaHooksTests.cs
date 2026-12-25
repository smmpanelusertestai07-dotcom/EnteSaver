// netarena lane, tests only: Assets/WolfArena/Tests/App/NetarenaHooksTests.cs (PlayMode, WolfArena.App.Tests).
// NetarenaHooks.Attach as TeamArenaNetEntry calls it, on an OnlineMatch still searching for a seat (its asks kept here,
// never answered: nothing leaves the machine) with the game's GameState over files in memory:
// - the player's controls, the match's view and the screens over the match on the match's object, wired to each other
//   and to the match's session; team_match's mode_id as the view's mode; the pause menu's QUIT MATCH question from the
//   view (online, counted or not);
// - the match's HUD (NewHud) made under the scene's entry and bound to the controls and the view, the stand-in controls
//   then muted (their switch stays on); no HUD: the stand-in controls stay on;
// - nothing without an entry or a match;
// - the match's session for the HUD (OnlineNetView) registered where the HUD looks Game.session up and pointed at the
//   match attached (no session before the WELCOME, nor once the match's scene is gone); the match's talk (OnlineTalk) on
//   the match, the session's talk and the match's PlayerIdOf (no talk room here: cloud.gd's answers out of a session);
//   the other fighters' puppets (OnlineFighters) on the match;
// - and with the room's word put into the session's view by hand (a client with no socket): round 1's fight counts the
//   match once in the profile (game.gd count_match), QUIT MATCH's record puts it in HISTORY as LEFT once (record_left),
//   a phone that joined in the fight counts and records nothing, the pick is kept as last_pick (its file is written when
//   the round is over, the app goes away or the match is left) and the next panel opens on it; the progress marks in the log.
// The pause menu itself (flow's PauseMenu in OnlineScreens' UI document) is opened here once, over the cover: UI's
// PauseMenuTests cover the menu (and its hiding of PauseMenu.MatchHud), TeamArenaNetSceneTests the online scene on the local
// match stack; here OnlineScreens holds the match's HUD for it (Hud). The session's voice is NetVoice.hub()
// (HudNetRules.Hub()).
// pmatch: the cover over the join (OnlineCurtain, OnlineScreens.Cover) as Attach wires it: the match card's picture, LOADING..., the game's HUD
// hidden under it and the gun page waiting, gone by itself with the room's first words and the player's body; the pause menu
// (Back in the match) takes it away first, and the HUD is there after the menu. (Its rule: OnlineCurtainTests.)
// sp-net: a match rejoined after the app was closed: the lobby's hand-off for each mode (OnlineMatch.OpenResume: the
// seat's own team_match, once; PLAY AGAIN searches anew), the handed seat played (BeginResumed: written again with its
// note, counted as it was, the view's note kept with it at each fight and round end), a seat in another room lost, a
// rejoin whose seat never came lost as CONNECTION LOST with a LEFT and never a new search; NetarenaRejoinTests below the
// lobby's REJOINING MATCH..., TeamArenaNetRejoinTests the scene opened by it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class NetarenaHooksTests
    {
        GameObject entryGo, matchGo;
        OnlineMatch match;
        OnlineControls stand;
        GameState game;
        MemoryStore files;
        LinesLog log;
        MatchHud hud;
        double tick;
        readonly List<GDict> asks = new List<GDict>();
        readonly MatchRoomMessage msg = new MatchRoomMessage();

        [SetUp]
        public void AMatchSearchingForASeat()
        {
            FileJobs.AtOnce = true;             // (the seat's time in the file when Touch comes back: the stores here have no lock)
            Services.Reset();
            files = new MemoryStore();
            log = new LinesLog();
            game = new GameState(files, new StillClock(), null, log);
            game.LoadAll();
            Services.Register<GameState>(game);
            entryGo = new GameObject("Team arena net entry (test)");
            matchGo = new GameObject("Online match (test)");
            match = matchGo.AddComponent<OnlineMatch>();
            asks.Clear();
            match.Begin(new MatchSearch((body, done) => asks.Add(body)), new NoNet(), (int)MatchMode.Duo, false);
            Assert.That(match.Session, Is.Not.Null);
            Assert.That(asks.Count, Is.EqualTo(1), "the seat asked for (never answered here)");
            stand = matchGo.AddComponent<OnlineControls>();
            stand.Session = match.Session;
            hud = new MatchHud();
            tick = 0;
        }

        [TearDown]
        public void NothingLeft()
        {
            FileJobs.Wait();
            FileJobs.AtOnce = false;
            NetarenaHooks.NewHud = null;
            if (matchGo != null)
                UnityEngine.Object.DestroyImmediate(matchGo);
            if (entryGo != null)
                UnityEngine.Object.DestroyImmediate(entryGo);
            Services.Reset();
        }

        OnlineArenaView Attach() => NetarenaHooks.Attach(entryGo.transform, match, stand, null, null);

        // ------------------------------------------------------------------ sp-net: a match rejoined after the app was closed

        internal const string Room = "q-0123456789abcdef01234567";
        internal const string OtherRoom = "q-fedcba9876543210fedcba98";

        /// wa-api's seat answer for `room` (its numbers doubles, as ServerApi hands them over).
        internal static ServerReply SeatReply(string room, int mode)
        {
            var data = new GDict();
            data["ok"] = true;
            data["room"] = room;
            data["slot"] = 1.0;
            data["team"] = 0.0;
            data["mode"] = (double)mode;
            data["url"] = "wss://wa-match.example/v1/match/" + room;
            data["ticket"] = "t.t";
            return new ServerReply { Ok = true, Data = data, Err = "", Code = 200 };
        }

        /// A search seated at once in `room` (its asks into `bodies` when given; {leave: true} is never answered).
        internal static MatchSearch SeatedSearch(int mode, string room, List<GDict> bodies = null)
        {
            var s = new MatchSearch((body, done) =>
            {
                bodies?.Add(body);
                if (!GV.Truthy(body.Get("leave", false)))
                    done(SeatReply(room, mode));
            });
            s.Quick(mode, MatchProtocol.Proto, MatchProtocol.Numbers);
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Seated));
            return s;
        }

        /// cloud.gd note_match's note of a counted DUO at 2 rounds to 1 against RIVAL, round 4 to play.
        internal static GDict CountedNote() =>
            MatchResume.NoteOf(true, 2, 1, "LONE WOLF · DUO", "duo", 4, "RIVAL", "0123456789abcdef0123456789abcdef");

        // ROUND with its scores and last winner (the Round helper keeps them as they were)
        void ScoredRound(MatchView v, MatchPhase phase, int round, uint start, uint end, uint fightStart, byte mine, byte theirs,
            byte lastWinner)
        {
            msg.Clear();
            msg.Type = RoomMsg.Round;
            msg.Round.Phase = (byte)phase;
            msg.Round.Round = (byte)round;
            msg.Round.PhaseStart = start;
            msg.Round.PhaseEnd = end;
            msg.Round.Teams = 2;
            msg.Round.Scores[0] = mine;
            msg.Round.Scores[1] = theirs;
            msg.Round.LastWinner = lastWinner;
            msg.Round.Flags = RoundFlags.Zone;
            msg.Round.Gun = MatchProtocol.None;
            msg.Round.Picker = MatchProtocol.None;
            msg.Round.ZoneStartR = MatchQuant.ZoneR16(40);
            msg.Round.Stage2 = 90;
            msg.Round.FightStart = fightStart;
            Assert.That(v.OnMessage(msg, 0), Is.True);
        }

        [Test]
        public void TheLobbysRejoinHandsTheSeatToTheSceneAsSoloDuoOrSquadOnceAndPlayAgainSearchesAnew()
        {
            try
            {
                var cases = new[]
                {
                    ((int)MatchMode.Solo, 1L, "solo"), ((int)MatchMode.Duo, 2L, "duo"), ((int)MatchMode.Squad, 4L, "squad"),
                };
                foreach (var (mode, size, id) in cases)
                {
                    MatchSearch seated = SeatedSearch(mode, Room);
                    var seat = new MatchResumeSeat { Room = Room, Q = seated.Q, Slot = 1, Mode = mode, T = 1L };
                    var flow = new ArenaFlow();
                    OnlineMatch.OpenResume(game, flow, seated, seat);
                    Assert.That(flow.Arenas, Is.EqualTo(1), "goto_arena: the TeamArenaNet scene (" + id + ")");
                    GDict tm = game.TeamMatch;
                    Assert.That(GV.Int(tm.Get("size")), Is.EqualTo(size), "game.gd team_match of the seat's mode, not a DUO");
                    Assert.That(tm.Get("mode_id"), Is.EqualTo(id));
                    Assert.That(GV.Truthy(tm.Get("online")), Is.True);
                    Assert.That(OnlineMatch.ResumeAsked(tm), Is.True, "the scene plays the handed seat, never a new search");
                    Assert.That(Searches.TakeSeated(), Is.SameAs(seated), "the seated search handed on");
                    Assert.That(OnlineMatch.TakeResume(), Is.SameAs(seat), "with the saved seat");
                    Assert.That(OnlineMatch.TakeResume(), Is.Null, "once");
                    tm.Erase(OnlineMatch.RESUME_KEY);           // (the scene's, once it took them: TeamArenaNetEntry)
                    Assert.That(OnlineMatch.ResumeAsked(tm), Is.False, "PLAY AGAIN after it searches anew ...");
                    Assert.That(Searches.ModeFor(tm), Is.EqualTo(mode), "... for the same mode");
                }
                Assert.That(OnlineMatch.ResumeAsked(null), Is.False);
                Assert.That(() => OnlineMatch.OpenResume(game, new ArenaFlow(), null, new MatchResumeSeat()), Throws.ArgumentNullException);
            }
            finally
            {
                OnlineMatch.ResetResumeForTests();
                Searches.TakeSeated();
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ACupsMatchFoundAgainAfterTheAppWasClosedIsStillTheCups(bool cup)
        {
            var seatFiles = new MemoryStore();
            MatchSearch seated = SeatedSearch((int)MatchMode.Duo, Room, new List<GDict>());
            GDict ask = seated.Fields;
            if (cup)
                ask["cup"] = true;
            Assert.That(MatchResume.Save(seatFiles, seated.Seat, seated.Q, ask, 4992000L, MatchProtocol.Numbers, CountedNote()), Is.True);
            var go = new GameObject("Online match (a cup's, found again)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = seatFiles;
                m.UnixMs = () => 5000000L;
                Assert.That(m.BeginResumed(seated, new ConnectingNet(), MatchResume.Load(seatFiles), false), Is.True);
                game.TeamMatch = Searches.SeatMatch(seated.Seat);
                NetarenaHooks.NewHud = _ => hud;
                NetarenaHooks.Attach(entryGo.transform, m, null, null, null);
                Assert.That(NetarenaHooks.Stake(), Is.EqualTo(cup ? MatchStake.Cup : MatchStake.None));
                Assert.That(CupsHooks.Played, Is.EqualTo(cup ? CupsHooks.FOUND : ""));
            }
            finally
            {
                CupsHooks.Played = "";
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ARejoinPlaysTheHandedSeatCountedAsItWasAndKeepsItsNoteWithTheSeat()
        {
            var seatFiles = new MemoryStore();
            var bodies = new List<GDict>();
            MatchSearch seated = SeatedSearch((int)MatchMode.Duo, Room, bodies);
            // the seat as the closed app kept it 8 s ago: counted, 2 rounds to 1 (cloud.gd note_match)
            Assert.That(MatchResume.Save(seatFiles, seated.Seat, seated.Q, seated.Fields, 4992000L, MatchProtocol.Numbers, CountedNote()),
                Is.True);
            Assert.That(seatFiles.Exists(MatchResume.PATH), Is.True);
            MatchResumeSeat saved = MatchResume.Load(seatFiles);
            var go = new GameObject("Online match (rejoin test)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = seatFiles;
                m.UnixMs = () => 5000000L;
                Assert.That(m.BeginResumed(null, new ConnectingNet(), saved, false), Is.False, "no seated search: nothing");
                Assert.That(m.BeginResumed(seated, new ConnectingNet(), null, false), Is.False, "no saved seat: nothing");
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Idle));
                Assert.That(m.BeginResumed(seated, new ConnectingNet(), saved, false), Is.True);
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Joining), "the seat's socket under way");
                Assert.That(m.Resumed, Is.SameAs(saved));
                Assert.That(bodies.Count, Is.EqualTo(1), "no ask of its own: the lobby's seat");
                MatchResumeSeat kept = MatchResume.Load(seatFiles);
                Assert.That(kept.T, Is.EqualTo(5000000L), "the seat written again as it came");
                Assert.That(kept.Counted, Is.True, "with its note");

                // the match's view: counted as it was (arena.gd _net_setup), the saved score until the room's ROUND
                game.TeamMatch = Searches.SeatMatch(seated.Seat);
                NetarenaHooks.NewHud = _ => hud;
                OnlineArenaView arena = NetarenaHooks.Attach(entryGo.transform, m, null, null, null);
                arena.TickClock = () => tick;
                Assert.That(arena.Resumed, Is.SameAs(saved));
                Assert.That(arena.Counted, Is.True);
                Assert.That((arena.ScorePlayer, arena.ScoreBot), Is.EqualTo((2, 1)));
                Assert.That(log.Lines, Has.Member("[LoneWolf] online match rejoined after a restart"));

                // the room's word: back in round 4's fight at 2 to 1 (counted once, on the phone that began it), the note
                // kept with the seat; round 4 won: 3 to 1, round 5 to play
                MatchView v = arena.View;
                Assert.That(v, Is.SameAs(m.Session.Client.View));
                DuoRoom(v);
                tick = 900;
                ScoredRound(v, MatchPhase.Fight, 4, 600, 600 + 110 * 60, 600, 2, 1, 0);
                Assert.That(Matches(), Is.EqualTo(0L), "not counted again");
                GDict note = MatchResume.Load(seatFiles).Note;
                Assert.That(GV.Truthy(note.Get(MatchResume.NOTE_COUNTED)), Is.True);
                Assert.That(GV.Int(note.Get(MatchResume.NOTE_ROUND)), Is.EqualTo(4L));
                Assert.That((GV.Int(note.Get(MatchResume.NOTE_MINE)), GV.Int(note.Get(MatchResume.NOTE_THEIRS))), Is.EqualTo((2L, 1L)));
                Assert.That(note.Get(MatchResume.NOTE_MODE_ID), Is.EqualTo("duo"));
                tick = 2000;
                ScoredRound(v, MatchPhase.Break, 4, 2000, 2300, 600, 3, 1, 0);
                note = MatchResume.Load(seatFiles).Note;
                Assert.That(GV.Int(note.Get(MatchResume.NOTE_ROUND)), Is.EqualTo(5L), "arena.gd _end_round: the round to play on");
                Assert.That((GV.Int(note.Get(MatchResume.NOTE_MINE)), GV.Int(note.Get(MatchResume.NOTE_THEIRS))), Is.EqualTo((3L, 1L)));
                Assert.That(saved.Note, Is.Not.Null.And.Count.GreaterThan(0));
                Assert.That(GV.Int(saved.Note.Get(MatchResume.NOTE_MINE)), Is.EqualTo(3L), "the saved seat's note too");

                // QUIT MATCH: LEFT from the room's word (its WELCOME came), not the note's; the file goes
                ((OnlineScreens)arena.Screens).RecordLeft();
                Assert.That(History().Count, Is.EqualTo(1));
                Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"));
                Assert.That(GV.Int(game.LastResult.Get("score_player")), Is.EqualTo(3L));
                m.Quit();
                Assert.That(seatFiles.Exists(MatchResume.PATH), Is.False, "out for good: no way back after a restart either");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        /// The app goes to the background on a phone whose storage takes its time: the seat's time is in the file when the match
        /// has been told (Android may close a paused app at any moment), though a match's times are written beside the picture.
        [Test]
        public void TheSeatsTimeIsInTheFileBeforeTheAppIsPaused()
        {
            var store = new MemoryStore();
            var go = new GameObject("Online match (pause test)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = new SlowStore(store, 60);
                long now = 5000000L;
                m.UnixMs = () => now;
                Assert.That(m.BeginSeated(SeatedSearch((int)MatchMode.Duo, Room), new ConnectingNet(), false), Is.True);
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Joining));
                Assert.That(FileTime(store), Is.EqualTo(5000000L), "the seat as it came");
                FileJobs.AtOnce = false;
                now = 5003000L;
                go.SendMessage("OnApplicationPause", true);
                Assert.That(FileTime(store), Is.EqualTo(5003000L));
                now = 5060000L;
                go.SendMessage("OnApplicationPause", false);
                Assert.That(FileTime(store), Is.EqualTo(5003000L), "back again: the match's own times go on");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // the time in the seat's file as it is now (MatchResume.Load would wait for one still on its way)
        static long FileTime(MemoryStore store) => GV.Int(((GDict)GodotJson.ParseString(store.ReadText(MatchResume.PATH))).Get("t"));

        [Test]
        public void ARejoinSeatedInAnotherRoomIsLostAndItsFileGoes()
        {
            var seatFiles = new MemoryStore();
            MatchSearch first = SeatedSearch((int)MatchMode.Duo, Room);
            MatchResume.Save(seatFiles, first.Seat, first.Q, first.Fields, 4990000L, MatchProtocol.Numbers, CountedNote());
            Assert.That(seatFiles.Exists(MatchResume.PATH), Is.True, "a seat on disk to lose");
            MatchResumeSeat saved = MatchResume.Load(seatFiles);
            var bodies = new List<GDict>();
            MatchSearch elsewhere = SeatedSearch((int)MatchMode.Duo, OtherRoom, bodies);
            var go = new GameObject("Online match (rejoin elsewhere test)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = seatFiles;
                m.UnixMs = () => 5000000L;
                Assert.That(m.BeginResumed(elsewhere, new ConnectingNet(), saved, false), Is.True);
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Failed));
                Assert.That(m.Err, Is.EqualTo("rejoin_gone"));
                Assert.That(m.RejoinLost, Is.True);
                Assert.That(GV.Truthy(bodies[bodies.Count - 1].Get("leave", false)), Is.True, "the other room's seat given up");
                Assert.That(seatFiles.Exists(MatchResume.PATH), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ARejoinWhoseSeatNeverCameIsConnectionLostAndALeftNeverANewSearch()
        {
            var seatFiles = new MemoryStore();
            MatchSearch first = SeatedSearch((int)MatchMode.Duo, Room);
            MatchResume.Save(seatFiles, first.Seat, first.Q, first.Fields, 4990000L, MatchProtocol.Numbers, CountedNote());
            Assert.That(seatFiles.Exists(MatchResume.PATH), Is.True);
            MatchResumeSeat saved = MatchResume.Load(seatFiles);
            var go = new GameObject("Online match (rejoin lost test)");
            OnlineEnd.MatchNotice = new List<object>();
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = seatFiles;
                var done = new List<OnlineMatchState>();
                m.Done += x => done.Add(x.State);
                m.ResumeLost("rejoin_late", saved);
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Failed));
                Assert.That(m.Err, Is.EqualTo("rejoin_late"));
                Assert.That(m.RejoinLost, Is.True);
                Assert.That(m.Search, Is.Null, "never a new search");
                Assert.That(seatFiles.Exists(MatchResume.PATH), Is.False, "the seat's file goes");
                Assert.That(() => m.ResumeLost("rejoin_late", saved), Throws.InvalidOperationException, "one match");

                game.TeamMatch = Searches.SeatMatch(first.Seat);
                NetarenaHooks.NewHud = _ => hud;
                OnlineArenaView arena = NetarenaHooks.Attach(entryGo.transform, m, null, null, null);
                Assert.That(arena.Counted, Is.True, "counted as its note says");
                var end = go.GetComponent<OnlineEnd>();
                bool back = false;
                end.Back = () => back = true;
                m.Step(0.016);
                Assert.That(done, Is.Empty, "the end is OnlineEnd's (HoldEnd)");
                end.Step(0.016);
                Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Lost), "CONNECTION LOST, never NO SEAT's quiet way back");
                Assert.That(hud.Words, Has.Some.Contains("CONNECTION LOST"));
                Assert.That(History().Count, Is.EqualTo(1), "cloud.gd _record_resume_left: a counted match counts as LEFT");
                Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"));
                Assert.That(game.LastResult.Get("enemy"), Is.EqualTo("RIVAL"));
                Assert.That(GV.Int(game.LastResult.Get("score_player")), Is.EqualTo(2L), "the note's score");
                Assert.That(OnlineEnd.MatchNotice, Is.EqualTo(new List<object>
                {
                    "CONNECTION LOST", "The match could not be rejoined in time: it counts as LEFT (a defeat).",
                }), "the lobby's notice: cloud.gd rejoin_notice");
                ((OnlineScreens)arena.Screens).RecordLeft();
                Assert.That(History().Count, Is.EqualTo(1), "once");
                end.Step(OnlineEnd.CALLED_OFF_S + 0.1);
                Assert.That(back, Is.True, "back to the lobby after the words");
            }
            finally
            {
                OnlineEnd.MatchNotice = new List<object>();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AndroidBackOpensThePauseMenuInTheMatchAndLeavesOnlyBeforeIt()
        {
            // arena.gd _notification: in the match the pause menu (its QUIT MATCH asks first), also while the line is lost
            Assert.That(NetarenaHooks.BackOf(OnlineMatchState.Playing, false, true), Is.EqualTo(NetarenaHooks.BackWay.Pause));
            Assert.That(NetarenaHooks.BackOf(OnlineMatchState.Over, false, true), Is.EqualTo(NetarenaHooks.BackWay.Pause),
                "the line lost, the way back open: RECONNECTING... under the menu");
            Assert.That(NetarenaHooks.BackOf(OnlineMatchState.Playing, false, false), Is.EqualTo(NetarenaHooks.BackWay.Leave),
                "no pause menu to open: out");
            // before the match: out of the search; over for good: the results' own back, the scene goes back by itself
            Assert.That(NetarenaHooks.BackOf(OnlineMatchState.Searching, false, true), Is.EqualTo(NetarenaHooks.BackWay.Leave));
            Assert.That(NetarenaHooks.BackOf(OnlineMatchState.Joining, false, true), Is.EqualTo(NetarenaHooks.BackWay.Leave));
            Assert.That(NetarenaHooks.BackOf(OnlineMatchState.Over, true, true), Is.EqualTo(NetarenaHooks.BackWay.Nothing));
            Assert.That(NetarenaHooks.BackOf(OnlineMatchState.Failed, true, true), Is.EqualTo(NetarenaHooks.BackWay.Nothing));
            Assert.That(NetarenaHooks.BackOf(OnlineMatchState.Idle, false, true), Is.EqualTo(NetarenaHooks.BackWay.Nothing));

            // the match still searching for a seat: back leaves it
            OnlineArenaView arena = Attach();
            Assert.That(arena.Screens, Is.Not.Null, "the pause menu's screens are there");
            NetarenaHooks.Back(match, arena);
            Assert.That(match.Left, Is.True);
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over));
            NetarenaHooks.Back(match, arena);
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over), "nothing more once it is over");
        }

        // the session's client and view (no socket: not a match url), the view bound to it, the room's tick the test's
        MatchView Joined(OnlineArenaView arena)
        {
            Assert.That(match.Session.Begin(new NoNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
            match.Session.enabled = false;
            arena.TickClock = () => tick;
            arena.Bind();
            Assert.That(arena.View, Is.SameAs(match.Session.Client.View));
            return arena.View;
        }

        void DuoRoom(MatchView v)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)MatchMode.Duo,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 4,
                Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100,
                GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(v.OnWelcome(in w, 0), Is.True);
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            string[] names = { "WOLF", "MATE", "FOE1", "FOE2" };
            for (int i = 0; i < names.Length; i++)
                msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
                {
                    Slot = (byte)i, Team = (byte)(i / 2), Flags = RosterFlags.Connected, Name = names[i], Outfit = "default",
                };
            Assert.That(v.OnMessage(msg, 0), Is.True);
        }

        void Round(MatchView v, MatchPhase phase, int round, uint start, uint end, uint fightStart = 0)
        {
            msg.Clear();
            msg.Type = RoomMsg.Round;
            msg.Round.Phase = (byte)phase;
            msg.Round.Round = (byte)round;
            msg.Round.PhaseStart = start;
            msg.Round.PhaseEnd = end;
            msg.Round.Teams = 2;
            msg.Round.LastWinner = MatchProtocol.None;
            msg.Round.Flags = RoundFlags.Zone;
            msg.Round.Gun = MatchProtocol.None;
            msg.Round.Picker = MatchProtocol.None;
            msg.Round.ZoneStartR = MatchQuant.ZoneR16(40);
            msg.Round.Stage2 = 90;
            msg.Round.FightStart = fightStart;
            Assert.That(v.OnMessage(msg, 0), Is.True);
        }

        long Matches() => GV.Int(game.Profile.Get("matches", 0L));

        long ModeMatches(string mode) => GV.Int(((GDict)((GDict)game.Profile.Get("modes")).Get(mode)).Get("matches", 0L));

        System.Collections.IList History() => (System.Collections.IList)game.Profile.Get("history");

        // ------------------------------------------------------------------ the wiring

        [Test]
        public void AttachPutsTheControlsTheViewAndTheScreensOnTheMatch()
        {
            game.TeamMatch = new GDict { { "size", 4L }, { "online", true }, { "mode_id", "squad" } };
            Transform madeUnder = null;
            NetarenaHooks.NewHud = t =>
            {
                madeUnder = t;
                return hud;
            };
            OnlineArenaView arena = Attach();
            Assert.That(arena, Is.Not.Null);
            Assert.That(arena.gameObject, Is.SameAs(matchGo));
            var controls = matchGo.GetComponent<MatchControls>();
            Assert.That(controls, Is.Not.Null);
            Assert.That(controls.Session, Is.SameAs(match.Session));
            Assert.That(controls.Switch, Is.SameAs(stand), "the stand-in controls' switch is the controls' too");
            Assert.That(controls.Arena, Is.SameAs(arena));
            Assert.That(arena.Session, Is.SameAs(match.Session));
            Assert.That(arena.Controls, Is.SameAs(controls));
            Assert.That(arena.ModeId, Is.EqualTo("squad"), "team_match's mode_id");
            Assert.That(arena.Mode, Is.EqualTo("squad"));

            var screens = matchGo.GetComponent<OnlineScreens>();
            Assert.That(screens, Is.Not.Null);
            Assert.That(arena.Screens, Is.SameAs(screens));
            Assert.That(screens.Entry, Is.SameAs(entryGo.transform));
            Assert.That(screens.PauseOpen, Is.False);
            Assert.That(screens.Menu, Is.Null, "made the first time the pause opens");
            screens.ClosePause();
            screens.Back();
            screens.AppPaused();
            Assert.That(screens.PauseOpen, Is.False, "nothing open: nothing to close, go back from or save");
            PauseMenu.QuitState q = screens.State();
            Assert.That(q.Mode, Is.EqualTo("squad"));
            Assert.That(q.Online, Is.True);
            Assert.That(q.Practice, Is.False);
            Assert.That(q.Counted, Is.False, "nothing counted before round 1's fight");
            Assert.That(q.Stake, Is.EqualTo(MatchStake.None), "no cup's match, no paid room's");
            CupsHooks.Played = "ccccccccccccccc1";
            Assert.That(screens.State().Stake, Is.EqualTo(MatchStake.Cup), "started from a cup's page");
            CupsHooks.Played = "";

            Assert.That(madeUnder, Is.SameAs(entryGo.transform), "the HUD under the scene's entry");
            Assert.That(arena.Hud, Is.SameAs(hud));
            Assert.That(screens.Hud(), Is.SameAs(hud), "the HUD the pause menu hides while it is open (_hide_match_hud)");
            Assert.That(hud.Binds, Is.EqualTo(1));
            Assert.That(hud.BoundControls, Is.SameAs(controls), "the HUD drives the player through the controls");
            Assert.That(hud.BoundArena, Is.SameAs(arena));
            Assert.That(stand.Session, Is.Null, "the stand-in controls muted");
            Assert.That(stand.enabled, Is.True, "their switch stays on");
        }

        [Test]
        public void WithNoHudTheStandInControlsStayOn()
        {
            NetarenaHooks.NewHud = _ => null;
            OnlineArenaView arena = Attach();
            Assert.That(arena.Hud, Is.Null);
            Assert.That(matchGo.GetComponent<OnlineScreens>().Hud(), Is.Null, "no HUD for the pause menu to hide");
            Assert.That(stand.Session, Is.SameAs(match.Session));
            Assert.That(arena.ModeId, Is.EqualTo(""), "no team_match: the room's mode");
            Assert.That(arena.View, Is.Null, "no seat yet: no client");
        }

        [Test]
        public void TheMatchsSessionForTheHudIsRegisteredAndPointedAtTheMatch()
        {
            NetarenaHooks.NewHud = _ => null;
            OnlineArenaView arena = Attach();
            Assert.That(Services.TryGet(out IHudNetLink link), Is.True, "where the HUD looks Game.session up");
            Assert.That(link, Is.SameAs(NetarenaHooks.Net));
            Assert.That(NetarenaHooks.Net.Arena, Is.SameAs(arena), "pointed at the match attached");
            WolfArena.Net.Protocol.NetVoice hubWas = WolfArena.Net.Protocol.NetVoice.Hub;
            try
            {
                WolfArena.Net.Protocol.NetVoice.Hub = null;
                Assert.That(link.Voice, Is.Null, "no voice hub: the HUD's no-voice look");
                WolfArena.Net.Protocol.NetVoice.Hub = new WolfArena.Net.Protocol.NetVoice(game, null, new StillClock(), log, null);
                Assert.That(link.Voice, Is.Not.Null, "NetVoice.hub(): the app's voice");
                Assert.That(link.Voice, Is.SameAs(HudNetRules.Hub()));
            }
            finally
            {
                WolfArena.Net.Protocol.NetVoice.Hub = hubWas;
            }
            Assert.That(link.InSession, Is.False, "no seat yet: no WELCOME");
            DuoRoom(Joined(arena));
            Assert.That(link.InSession, Is.True);
            Assert.That(link.SessionMulti, Is.True, "a DUO");
            Assert.That(link.SessionRoster.Count, Is.EqualTo(4));
            var talk = matchGo.GetComponent<OnlineTalk>();
            Assert.That(talk, Is.Not.Null, "the match's talk on the match");
            Assert.That(NetarenaHooks.Net.Talk, Is.SameAs(talk), "the session's talk");
            Assert.That(talk.Arena, Is.SameAs(arena));
            Assert.That(talk.Net, Is.SameAs(NetarenaHooks.Net));
            Assert.That(talk.ServerRoom(), Is.EqualTo(""), "no seat: no server room to key the talk room with");
            Assert.That(arena.PlayerIdOf(1), Is.EqualTo(""), "the match's PlayerIdOf: the talk's (no id heard)");
            talk.Step();
            Assert.That(talk.InSession, Is.False, "no talk room (none registered: the Cloud's is TODO(lan))");
            Assert.That(link.SendChat("hello"), Is.EqualTo(OnlineNetView.OFF), "cloud.gd's answer out of a session");
            UnityEngine.Object.DestroyImmediate(matchGo);
            matchGo = null;
            Assert.That(link.InSession, Is.False, "the match's scene gone: no session");
            Assert.That(NetarenaHooks.Net.Talk, Is.Null, "nor its talk");
        }

        [Test]
        public void NothingWithoutAnEntryOrAMatch()
        {
            NetarenaHooks.NewHud = _ => hud;
            Assert.That(NetarenaHooks.Attach(null, match, stand, null, null), Is.Null);
            Assert.That(NetarenaHooks.Attach(entryGo.transform, null, stand, null, null), Is.Null);
            Assert.That(matchGo.GetComponent<MatchControls>(), Is.Null);
            Assert.That(matchGo.GetComponent<OnlineArenaView>(), Is.Null);
            Assert.That(matchGo.GetComponent<OnlineScreens>(), Is.Null);
            Assert.That(matchGo.GetComponent<OnlineFighters>(), Is.Null);
            Assert.That(hud.Binds, Is.EqualTo(0));
            Assert.That(stand.Session, Is.SameAs(match.Session));
        }

        [Test]
        public void TheMatchsEffectsAreWarmedUpOnceAsItIsAttached()
        {
            // team_arena_net.gd extends TeamArena, which extends arena.gd: its _ready's Effects.warm_up(self) runs for an
            // online match too, so the first shot, impact, hit spark or shield hit there compiles no shader in the fight
            Action<Component> saved = Arena.WarmUpEffects;
            var warmed = new List<Component>();
            try
            {
                Arena.WarmUpEffects = ctx => warmed.Add(ctx);
                OnlineArenaView arena = Attach();
                Assert.That(warmed.Count, Is.EqualTo(1), "once");
                Assert.That(warmed[0], Is.SameAs(arena), "on the match's view, in the match's scene");
                Assert.That(NetarenaHooks.Attach(null, match, stand, null, null), Is.Null);
                Assert.That(warmed.Count, Is.EqualTo(1), "nothing attached: nothing warmed");
            }
            finally
            {
                Arena.WarmUpEffects = saved;
            }
        }

        [Test]
        public void TheOtherFightersPuppetsGoOnTheMatch()
        {
            NetarenaHooks.NewHud = _ => null;
            OnlineArenaView arena = Attach();
            var fighters = matchGo.GetComponent<OnlineFighters>();
            Assert.That(fighters, Is.Not.Null, "every fighter's model (OnlineFighters: a CharacterModel each, the player's own too)");
            Assert.That(fighters.Arena, Is.SameAs(arena));
        }

        // ------------------------------------------------------------------ the match counted, left, picked

        [Test]
        public void RoundOnesFightCountsTheMatchOnceAndQuitMatchRecordsItLeft()
        {
            game.TeamMatch = new GDict { { "size", 2L }, { "online", true }, { "mode_id", "duo" } };
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            var screens = (OnlineScreens)arena.Screens;
            MatchView v = Joined(arena);
            DuoRoom(v);
            Round(v, MatchPhase.Lobby, 0, 0, 0);
            Round(v, MatchPhase.Prep, 1, 0, 600);
            Assert.That(Matches(), Is.EqualTo(0L), "the PREP counts nothing");
            tick = 600;
            Round(v, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(arena.Counted, Is.True);
            Assert.That(screens.State().Counted, Is.True, "QUIT MATCH now asks about a counted match");
            Assert.That(Matches(), Is.EqualTo(1L), "count_match: the totals");
            Assert.That(ModeMatches("duo"), Is.EqualTo(1L), "and the mode's numbers");
            tick = 700;
            Round(v, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(Matches(), Is.EqualTo(1L), "once");

            screens.RecordLeft();
            Assert.That(GV.Truthy(game.LastResult.Get("left", false)), Is.True, "QUIT MATCH: LEFT");
            Assert.That(game.LastResult.Get("mode_id"), Is.EqualTo("duo"));
            Assert.That(GV.Truthy(game.LastResult.Get("team", false)), Is.True);
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"));
            screens.RecordLeft();
            Assert.That(History().Count, Is.EqualTo(1), "recorded once");
            Assert.That(log.Lines, Has.Member("[LoneWolf] prep started"));
            Assert.That(log.Lines, Has.Member("[LoneWolf] match started"));
            Assert.That(log.Lines, Has.Member("[LoneWolf] match left"));
        }

        [Test]
        public void APhoneThatJoinedInTheFightCountsTheMatchItPlays()
        {
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            var screens = (OnlineScreens)arena.Screens;
            MatchView v = Joined(arena);
            DuoRoom(v);
            tick = 900;
            Round(v, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(arena.Counted, Is.True, "its first fight, whichever way it came into it");
            Assert.That(Matches(), Is.EqualTo(1L));
            screens.RecordLeft();
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"));
            Assert.That(log.Lines, Has.Member("[LoneWolf] match left"));
        }

        [Test]
        public void APickSavesLastPickAndThePanelOpensOnIt()
        {
            game.Settings["last_pick"] = "sks";
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            MatchView v = Joined(arena);
            DuoRoom(v);
            Round(v, MatchPhase.Lobby, 0, 0, 0);
            Round(v, MatchPhase.Prep, 1, 0, 600);
            Assert.That(hud.Opened, Is.EqualTo(new[] { "sks" }), "the panel on the player's last pick");
            int told = 0;
            game.SettingsChanged += () => told++;
            hud.Pick("smg");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("smg"));
            Assert.That(arena.PickedWeapon, Is.EqualTo("smg"), "the pick sent this PREP");
            Round(v, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(PickAtTheNextStart(), Is.Not.EqualTo("smg"), "no settings written as the fight begins (KeptPick)");
            Round(v, MatchPhase.Break, 1, 2000, 2300, 600);
            Assert.That(PickAtTheNextStart(), Is.EqualTo("smg"), "everyone stands still: written");
            Assert.That(told, Is.Zero, "no other setting changed: nobody is told");
        }

        [Test]
        public void AnAppThatGoesAwayInTheRoundHasThePickInItsFile()
        {
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            MatchView v = Joined(arena);
            DuoRoom(v);
            Round(v, MatchPhase.Prep, 1, 0, 600);
            hud.Pick("smg");
            Assert.That(PickAtTheNextStart(), Is.Not.EqualTo("smg"));
            arena.AppPaused();
            Assert.That(PickAtTheNextStart(), Is.EqualTo("smg"));
        }

        [Test]
        public void AMatchLeftInItsRoundHasThePickInTheFile()
        {
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            MatchView v = Joined(arena);
            DuoRoom(v);
            Round(v, MatchPhase.Prep, 1, 0, 600);
            hud.Pick("smg");
            UnityEngine.Object.DestroyImmediate(matchGo);
            Assert.That(PickAtTheNextStart(), Is.EqualTo("smg"));
        }

        // the gun the pick panel stands on after the app's next start
        string PickAtTheNextStart()
        {
            var next = new GameState(files, new StillClock(), null, log);
            next.LoadAll();
            return GV.Str(next.Settings.Get("last_pick"));
        }

        // ------------------------------------------------------------------ the other side by its id (_match_result's enemy_id)

        const string RivalId = "0123456789abcdef0123456789abcdef";
        const string MateId = "11111111111111111111111111111111";
        const string Foe1Id = "22222222222222222222222222222222";
        const string Foe2Id = "33333333333333333333333333333333";

        static readonly GDict SoloMatch = new GDict { { "size", 1L }, { "online", true }, { "mode_id", "solo" } };
        static readonly GDict DuoMatch = new GDict { { "size", 2L }, { "online", true }, { "mode_id", "duo" } };

        void SoloRoom(MatchView v)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)MatchMode.Solo,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 2,
                Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100,
                GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(v.OnWelcome(in w, 0), Is.True);
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
            {
                Slot = 0, Team = 0, Flags = RosterFlags.Connected, Name = "WOLF", Outfit = "default",
            };
            msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
            {
                Slot = 1, Team = 1, Flags = RosterFlags.Connected, Name = "RIVAL", Outfit = "default",
            };
            Assert.That(v.OnMessage(msg, 0), Is.True);
        }

        // round 1's fight on the room (the 1 vs 1's or the DUO's): the match counted, then the ids the match's talk heard
        // on the seats (OnlineTalk.IdOf, as NetarenaHooks wires them) the test's
        OnlineArenaView Counted(bool solo, Func<int, string> ids)
        {
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            MatchView v = Joined(arena);
            if (solo)
                SoloRoom(v);
            else
                DuoRoom(v);
            Round(v, MatchPhase.Prep, 1, 0, 600);
            tick = 600;
            Round(v, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(arena.Counted, Is.True);
            arena.PlayerIdOf = ids;
            return arena;
        }

        System.Collections.IList Recent() => (System.Collections.IList)game.Profile.Get("recent");

        [Test]
        public void TheOneVsOnesOpponentsIdIsHistorysIdAndJoinsRecent()
        {
            game.TeamMatch = SoloMatch.Duplicate();
            OnlineArenaView arena = Counted(true, slot => slot == 1 ? RivalId : "");
            Assert.That(arena.Mode, Is.EqualTo("lonewolf"));
            ((OnlineScreens)arena.Screens).RecordLeft();
            Assert.That(game.LastResult.Get("enemy_id"), Is.EqualTo(RivalId), "arena.gd _match_result: enemy_id = _enemy_id");
            var h = (GDict)History()[0];
            Assert.That(h.Get("enemy"), Is.EqualTo("RIVAL"));
            Assert.That(h.Get("id"), Is.EqualTo(RivalId), "game.gd record_match: HISTORY's id");
            Assert.That(Recent().Count, Is.EqualTo(1), "RECENT grows");
            Assert.That(((GDict)Recent()[0]).Get("id"), Is.EqualTo(RivalId));
            Assert.That(((GDict)Recent()[0]).Get("name"), Is.EqualTo("RIVAL"));
        }

        [Test]
        public void AnIdTheGameDoesNotTakeForAPlayersNamesNobody()
        {
            game.TeamMatch = SoloMatch.Duplicate();
            OnlineArenaView arena = Counted(true, slot => slot == 1 ? "id-of-rival" : "");
            ((OnlineScreens)arena.Screens).RecordLeft();
            Assert.That(((GDict)History()[0]).Get("id"), Is.EqualTo(""), "Game.is_player_id: not one");
            Assert.That(Recent().Count, Is.EqualTo(0), "no RECENT without an id");
        }

        [Test]
        public void ATeamMatchNamesTheOtherTeamsLastPlayerWhoseIdIsKnown()
        {
            game.TeamMatch = DuoMatch.Duplicate();
            OnlineArenaView arena = Counted(false, slot => slot == 1 ? MateId : slot == 2 ? Foe1Id : slot == 3 ? Foe2Id : "");
            ((OnlineScreens)arena.Screens).RecordLeft();
            var h = (GDict)History()[0];
            Assert.That(h.Get("enemy"), Is.EqualTo("FOE2"), "team_arena.gd's vs: the other team's last player, by name");
            Assert.That(h.Get("id"), Is.EqualTo(Foe2Id));
            Assert.That(((GDict)Recent()[0]).Get("id"), Is.EqualTo(Foe2Id));
            Assert.That(((GDict)Recent()[0]).Get("name"), Is.EqualTo("FOE2"));
        }

        [Test]
        public void ATeamMatchWithOnlyOneOtherTeamIdNamesThatPlayer()
        {
            game.TeamMatch = DuoMatch.Duplicate();
            OnlineArenaView arena = Counted(false, slot => slot == 1 ? MateId : slot == 2 ? Foe1Id : slot == 3 ? "not-an-id" : "");
            ((OnlineScreens)arena.Screens).RecordLeft();
            var h = (GDict)History()[0];
            Assert.That(h.Get("enemy"), Is.EqualTo("FOE1"));
            Assert.That(h.Get("id"), Is.EqualTo(Foe1Id));
        }

        [Test]
        public void ATeamMatchWithNoOtherTeamIdOrACoopOneIsTheOrangeTeam()
        {
            game.TeamMatch = DuoMatch.Duplicate();
            OnlineArenaView arena = Counted(false, slot => slot == 1 ? MateId : "");
            ((OnlineScreens)arena.Screens).RecordLeft();
            var h = (GDict)History()[0];
            Assert.That(h.Get("enemy"), Is.EqualTo(OnlineArenaView.ENEMY_TEAM_NAME), "the mate's id names nobody");
            Assert.That(h.Get("id"), Is.EqualTo(""));
            Assert.That(Recent().Count, Is.EqualTo(0));

            game.TeamMatch["coop"] = true;
            arena.PlayerIdOf = slot => slot == 2 ? Foe1Id : "";
            GDict r = arena.MatchResult(false, 0L, 0L);
            Assert.That(r.Get("enemy"), Is.EqualTo(OnlineArenaView.ENEMY_TEAM_NAME), "team_arena.gd's vs: not a co-op match");
            Assert.That(r.Get("enemy_id"), Is.EqualTo(""));
        }

        // flow's ResultsScreen as OnlineScreens.ShowResults opens it: Setup, then TakeServerRematch
        ResultsScreen ServerResults(GDict r, LeavingRematch rematch, Action playAgain)
        {
            var s = new ResultsScreen();
            new UnityEngine.UIElements.VisualElement().Add(s);
            s.Setup(r, null, new Vector2(1280f, 720f));
            s.TakeServerRematch(rematch, false, playAgain);
            return s;
        }

        [Test]
        public void TheOneVsOnesResultsOnTheServerOfferPlayAgainAndAddFriendNotRematch()
        {
            game.TeamMatch = SoloMatch.Duplicate();
            OnlineArenaView arena = Counted(true, slot => slot == 1 ? RivalId : "");
            GDict r = arena.MatchResult(true, 160L, 120L);
            var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            var heroes = ResultsScreen.HeroFactory;
            ResultsScreen.HeroFactory = () => null;
            try
            {
                var plain = new ResultsScreen();
                new UnityEngine.UIElements.VisualElement().Add(plain);
                plain.Setup(r, null, new Vector2(1280f, 720f));
                Assert.That(plain.IsOnline, Is.True, "results_screen.gd's _online: a 1 vs 1 against a player id");
                Assert.That(plain.RematchButton, Is.Not.Null, "the P2P band before TakeServerRematch");

                var rematch = new LeavingRematch();
                int again = 0;
                ResultsScreen s = ServerResults(r, rematch, () => again++);
                Assert.That(s.IsOnline, Is.False, "no session to ask the other phone over");
                Assert.That(s.RematchButton, Is.Null);
                Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(s, "Rematch"), Is.Null, "REMATCH out of the band");
                Assert.That(s.PlayAgainButton, Is.Not.Null, "PLAY AGAIN in its place");
                Assert.That(s.PlayAgainButton.name, Is.EqualTo("PlayAgain"));
                Assert.That(s.FriendButton, Is.Not.Null, "results_screen.gd's ADD FRIEND stays");
                Assert.That(s.FriendButton.name, Is.EqualTo("AddFriend"));
                Assert.That(s.StatusLabel.text, Is.EqualTo(""));
                s.PlayAgainButton.EmitPressed();
                Assert.That(rematch.Leaves, Is.EqualTo(1), "the old room left first");
                Assert.That(again, Is.EqualTo(1), "then the next match's search");
            }
            finally
            {
                ResultsScreen.HeroFactory = heroes;
                fonts.Dispose();
            }
        }

        // RESULT 0x89 of the match's room: `winner`'s side, why
        void RoomResult(MatchView v, int winner, ResultReason reason)
        {
            msg.Clear();
            msg.Type = RoomMsg.Result;
            msg.Result.Winner = (byte)winner;
            msg.Result.Reason = (byte)reason;
            msg.Result.Tick = (uint)tick;
            Assert.That(v.OnMessage(msg, 0), Is.True);
        }

        /// REMATCH over a match on the match server as Attach wires it: asked of the player the match's talk room heard on the
        /// other seat, once the room decided the 1 vs 1; the results have it in PLAY AGAIN's place, and the rematch's match
        /// (its seat handed over by the search side) is the match scene again. (The two phones' whole way there:
        /// UI.Tests' ResultsRematchTests and RematchStackTests.)
        [Test]
        public void AOneVsOneDecidedInItsRoomOffersRematch_AndItsMatchIsTheMatchSceneAgain()
        {
            var flow = new ArenaFlow();
            Services.Register<ISceneFlow>(flow);
            game.TeamMatch = SoloMatch.Duplicate();
            OnlineArenaView arena = Counted(true, slot => slot == 1 ? RivalId : "");
            var screens = (OnlineScreens)arena.Screens;
            var rematch = (OnlineRematch)screens.Rematch;
            Assert.That(rematch.IdOf.Target, Is.SameAs(matchGo.GetComponent<OnlineTalk>()), "the ids the match's talk room hears");
            rematch.IdOf = slot => slot == 1 ? RivalId : "";
            Assert.That(rematch.Hosted(), Is.True, "team 0");
            Assert.That(rematch.CanAsk, Is.False, "not before the RESULT");
            RoomResult(arena.View, 0, ResultReason.RoundsWon);
            Assert.That(rematch.CanAsk, Is.True);
            var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            var heroes = ResultsScreen.HeroFactory;
            ResultsScreen.HeroFactory = () => null;
            try
            {
                screens.ShowResults(arena.MatchResult(true, 160L, 120L), null);
                ResultsScreen s = screens.ResultsView;
                Assert.That(s.RematchButton, Is.Not.Null, "_build_online");
                Assert.That(s.RematchButton.name, Is.EqualTo("Rematch"));
                Assert.That(s.PlayAgainButton, Is.Null, "REMATCH in PLAY AGAIN's place");
                Assert.That(s.StatusLabel.text, Is.EqualTo(""));
                screens.Process(0.016);                     // (no Cloud here: nothing to hear)
                game.TeamMatch["vs"] = "RIVAL";             // (Searches.SeatMatch, as the search side leaves it)
                s.LoadRematch();
                Assert.That(match.Left, Is.True, "the old match left");
                TheCardThenTheArena(screens, flow, "VS RIVAL");
                Assert.That(game.TeamMatch.Get("size"), Is.EqualTo(1L), "game.gd's team_match kept");
            }
            finally
            {
                ResultsScreen.HeroFactory = heroes;
                fonts.Dispose();
            }
        }

        /// results_screen.gd _seed and sides_for on the match server: the number of the match from its seat's room id (as Godot's
        /// match_seed makes it: Goldens/UI/results_sides.json), the player's side from its seat.
        [Test]
        public void TheResultsKnowTheMatchsNumberAndTheirSideFromTheSeat()
        {
            game.TeamMatch = SoloMatch.Duplicate();
            NetarenaHooks.NewHud = _ => hud;
            var go = new GameObject("Online match (sides test)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = new MemoryStore();
                m.UnixMs = () => 5000000L;
                Assert.That(m.BeginSeated(SeatedSearch((int)MatchMode.Solo, Room), new ConnectingNet(), false), Is.True);
                OnlineArenaView arena = NetarenaHooks.Attach(entryGo.transform, m, null, null, null);
                var server = (IServerRematch)((OnlineScreens)arena.Screens).Rematch;
                Assert.That(server.MatchSeed("sides"), Is.EqualTo(-8049385198975388452L));
                Assert.That(server.Side, Is.EqualTo(-1), "no WELCOME yet");
                SoloRoom(m.Session.Client.View);
                Assert.That(server.Side, Is.EqualTo(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // the match card over the results (Loading.start_match) with the chip `vs`, up for its time, then the match scene, once
        static void TheCardThenTheArena(OnlineScreens screens, ArenaFlow flow, string vs)
        {
            ResultsScreen s = screens.ResultsView;
            Assert.That(s.Find("MatchLoading"), Is.Not.Null, "the match card");
            var chips = new List<string>();
            UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(s.Find("MatchChips")).ForEach(l => chips.Add(l.text));
            Assert.That(chips, Has.Member("1 VS 1 ONLINE"));
            Assert.That(chips, Has.Member(vs));
            for (int i = 0; i < 11; i++)
                screens.Process(0.1);
            Assert.That(flow.Arenas, Is.EqualTo(0), "the card is up MATCH_MIN_S");
            for (int i = 0; i < 5; i++)
                screens.Process(0.1);
            Assert.That(flow.Arenas, Is.EqualTo(1), "then the match scene");
            Assert.That(flow.Lobbies, Is.EqualTo(0));
        }

        /// PLAY AGAIN alone (nobody to ask, no group): the old room left, then the lobby at once, whose own START is to go for the
        /// mode just played (NetarenaAgain: NetarenaAgainTests): no match card, and never the match's scene without a seat.
        [TestCase((int)MatchMode.Solo, 1)]
        [TestCase((int)MatchMode.Duo, 2)]
        [TestCase((int)MatchMode.Squad, 4)]
        public void PlayAgainGoesBackToTheLobbyAndAsksForItsStart(int mode, int size)
        {
            var flow = new ArenaFlow();
            Services.Register<ISceneFlow>(flow);
            game.TeamMatch = (mode == (int)MatchMode.Solo ? SoloMatch : DuoMatch).Duplicate();
            game.TeamMatch["size"] = (long)size;
            NetarenaHooks.NewHud = _ => hud;
            var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            var heroes = ResultsScreen.HeroFactory;
            ResultsScreen.HeroFactory = () => null;
            var go = new GameObject("Online match (play again test)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = new MemoryStore();
                m.UnixMs = () => 5000000L;
                Assert.That(m.BeginSeated(SeatedSearch(mode, Room), new ConnectingNet(), false), Is.True);
                OnlineArenaView arena = NetarenaHooks.Attach(entryGo.transform, m, null, null, null);
                var screens = (OnlineScreens)arena.Screens;
                Assert.That(NetarenaAgain.Size, Is.EqualTo(0), "nothing asked for yet");
                screens.ShowResults(new GDict { { "won", true }, { "mode_id", "lonewolf" } }, null);
                ResultsScreen s = screens.ResultsView;
                s.PlayAgainButton.EmitPressed();
                Assert.That(m.Left, Is.True, "the old room left at once");
                Assert.That(flow.Lobbies, Is.EqualTo(1), "the lobby");
                Assert.That(flow.Arenas, Is.EqualTo(0), "not the empty yard");
                Assert.That(s.Find("MatchLoading"), Is.Null, "no card of a match nobody found yet");
                Assert.That(NetarenaAgain.Size, Is.EqualTo(size), "its START goes for what was played");
                Assert.That(game.TeamMatch.Count, Is.EqualTo(0), "team_match cleared as a lobby opens");
                for (int i = 0; i < 20; i++)
                    screens.Process(0.1);
                Assert.That(flow.Lobbies + flow.Arenas, Is.EqualTo(1), "once");
            }
            finally
            {
                NetarenaAgain.Forget();
                UnityEngine.Object.DestroyImmediate(go);
                ResultsScreen.HeroFactory = heroes;
                fonts.Dispose();
            }
        }

        /// The match's scene with no seat handed to it searches itself: in the player's outfit, as the lobby's searches do.
        [Test]
        public void TheScenesOwnSearchAsksInThePlayersOutfit()
        {
            Assert.That(asks[0].Get("outfit"), Is.EqualTo("default"), "a new player's");
            game.Profile["bundle"] = "desert";
            var go = new GameObject("Online match (outfit test)");
            try
            {
                var bodies = new List<GDict>();
                go.AddComponent<OnlineMatch>().Begin(new MatchSearch((body, done) => bodies.Add(body)), new NoNet(), (int)MatchMode.Squad, false);
                Assert.That(bodies.Count, Is.EqualTo(1));
                Assert.That(bodies[0].Get("mode"), Is.EqualTo((long)MatchMode.Squad));
                Assert.That(bodies[0].Get("outfit"), Is.EqualTo(Searches.Outfit(game)), "what the lobby's search sends");
                Assert.That(bodies[0].Get("outfit"), Is.EqualTo("desert"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AVoidMatchATeamMatchAndAnUnknownPlayerHaveNobodyToAsk()
        {
            game.TeamMatch = SoloMatch.Duplicate();
            OnlineArenaView arena = Counted(true, slot => "");
            var rematch = (OnlineRematch)((OnlineScreens)arena.Screens).Rematch;
            RoomResult(arena.View, MatchProtocol.None, ResultReason.Void);
            rematch.IdOf = slot => slot == 1 ? RivalId : "";
            Assert.That(rematch.CanAsk, Is.False, "called off: no result");
            RoomResult(arena.View, 0, ResultReason.RoundsWon);
            Assert.That(new OnlineRematch(null) { ViewOf = () => arena.View, IdOf = slot => "" }.CanAsk, Is.False, "no id on the other seat");
        }

        [Test]
        public void ATeamMatchHasNobodyToAskForARematch()
        {
            game.TeamMatch = DuoMatch.Duplicate();
            OnlineArenaView arena = Counted(false, slot => slot == 3 ? Foe2Id : "");
            RoomResult(arena.View, 0, ResultReason.RoundsWon);
            var rematch = (OnlineRematch)((OnlineScreens)arena.Screens).Rematch;
            rematch.IdOf = slot => slot == 3 ? Foe2Id : "";
            Assert.That(rematch.CanAsk, Is.False);
            Assert.That(rematch.AskRematch(true), Is.False);
        }

        [Test]
        public void ATeamMatchsResultsOnTheServerOfferAddFriendForTheOtherTeamsPlayer()
        {
            game.TeamMatch = DuoMatch.Duplicate();
            OnlineArenaView arena = Counted(false, slot => slot == 3 ? Foe2Id : "");
            GDict r = arena.MatchResult(true, 160L, 120L);
            var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            var heroes = ResultsScreen.HeroFactory;
            ResultsScreen.HeroFactory = () => null;
            try
            {
                ResultsScreen s = ServerResults(r, new LeavingRematch(), () => { });
                Assert.That(s.RematchButton, Is.Null);
                Assert.That(s.FriendButton, Is.Not.Null, "_build_team_online: ADD FRIEND for the other team's player");
                Assert.That(s.PlayAgainButton, Is.Not.Null);
                Assert.That(s.PlayAgainButton.name, Is.EqualTo("PlayAgain"));
            }
            finally
            {
                ResultsScreen.HeroFactory = heroes;
                fonts.Dispose();
            }
        }

        /// REPORT after a DUO on the match server (pmatch lane; new in Unity): each other player of it whose account the match's talk heard,
        /// the teammate too, from his own row of the results the match itself opens; the sheet is for him and for this match, by the
        /// room of its seat.
        [Test]
        public void EveryOtherPlayerOfATeamMatchIsReportedFromItsResults()
        {
            game.TeamMatch = DuoMatch.Duplicate();
            NetarenaHooks.NewHud = _ => hud;
            var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            var heroes = ResultsScreen.HeroFactory;
            ResultsScreen.HeroFactory = () => null;
            ReportHooks.ResetForTests();
            var go = new GameObject("Online match (report test)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = new MemoryStore();
                m.UnixMs = () => 5000000L;
                Assert.That(m.BeginSeated(SeatedSearch((int)MatchMode.Duo, Room), new ConnectingNet(), false), Is.True);
                m.Session.enabled = false;
                OnlineArenaView arena = NetarenaHooks.Attach(entryGo.transform, m, null, null, null);
                MatchView v = m.Session.Client.View;
                DuoRoom(v);
                Assert.That(arena.PlayerIdOf.Target, Is.SameAs(go.GetComponent<OnlineTalk>()), "the ids the match's talk room hears");
                arena.PlayerIdOf = slot => slot == 1 ? MateId : slot == 2 ? Foe1Id : "";      // (FOE2's phone never came to the talk room)
                RoomResult(v, 0, ResultReason.RoundsWon);
                arena.ShowResults();
                ResultsScreen s = ((OnlineScreens)arena.Screens).ResultsView;
                Assert.That(s, Is.Not.Null);
                Assert.That(s.Result.Get(ResultsScreen.MATCH_ROOM_KEY), Is.EqualTo(Room), "the seat's room");
                string[] ids = { "", MateId, Foe1Id, "" }, names = { "WOLF", "MATE", "FOE1", "FOE2" };
                for (int i = 0; i < ids.Length; i++)
                {
                    var report = s.Q("TeamRow_" + i).Q<UiButton>("Report");
                    Assert.That(report != null, Is.EqualTo(ids[i].Length > 0), names[i]);
                    if (report == null)
                        continue;
                    report.EmitPressed();
                    ReportTarget t = ReportHooks.Current.Target;
                    Assert.That((t.Id, t.Name, t.Ctx, t.CtxId), Is.EqualTo((ids[i], names[i], ReportRules.CTX_MATCH, Room)));
                }
            }
            finally
            {
                ReportHooks.ResetForTests();
                UnityEngine.Object.DestroyImmediate(go);
                ResultsScreen.HeroFactory = heroes;
                fonts.Dispose();
            }
        }

        /// results_screen.gd _hide_match_hud over a match on the match server, which has no Arena behind the results: the HUD
        /// OnlineScreens holds goes away under them (the app's own hook, on the game's HUD).
        [Test]
        public void TheResultsHideTheHudOfAnOnlineMatch()
        {
            var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            var heroes = ResultsScreen.HeroFactory;
            var showHud = PauseMenu.ShowHud;
            ResultsScreen.HeroFactory = () => null;
            PauseMenu.ShowHud = (h, on) => ((WolfArena.UI.Hud.HUD)h).Visible = on;       // (as SmalluiHooks.Install sets it)
            try
            {
                var real = WolfArena.UI.Hud.HUD.Create(matchGo.transform, new ScriptedTouchSource(), false);
                var screens = matchGo.AddComponent<OnlineScreens>();
                screens.Hud = () => real;
                Assert.That(real.Visible, Is.True);
                screens.ShowResults(new GDict { { "won", true }, { "mode_id", "lonewolf" } }, null);
                Assert.That(screens.ResultsView.Page, Is.EqualTo(1));
                Assert.That(real.Visible, Is.False, "neither the HUD nor the end's banner under the results");
                Assert.That(real.MatchOver, Is.True);
            }
            finally
            {
                PauseMenu.ShowHud = showHud;
                ResultsScreen.HeroFactory = heroes;
                fonts.Dispose();
            }
        }

        // ------------------------------------------------------------------ the cover over the join

        // a DUO seated in its room whose socket is still being made, attached with the app's fonts and the game's own HUD, hidden
        // and shown as the app does it (SmalluiHooks.Install); the capsules are the bodies
        // (`before`: with the match known, before its scene opens)
        void OnACoveredJoin(Action<OnlineMatch, OnlineArenaView, OnlineScreens, WolfArena.UI.Hud.HUD> check, Action before = null)
        {
            var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            var showHud = PauseMenu.ShowHud;
            var hudShown = PauseMenu.HudShown;
            PauseMenu.ShowHud = (h, on) => ((WolfArena.UI.Hud.HUD)h).Visible = on;
            PauseMenu.HudShown = h => ((WolfArena.UI.Hud.HUD)h).Visible;
            OnlineFighters.NewModel = null;
            game.TeamMatch = DuoMatch.Duplicate();
            before?.Invoke();
            WolfArena.UI.Hud.HUD real = null;
            NetarenaHooks.NewHud = t => real = WolfArena.UI.Hud.HUD.Create(t, new ScriptedTouchSource(), false);
            var go = new GameObject("Online match (cover test)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = new MemoryStore();
                m.UnixMs = () => 5000000L;
                Assert.That(m.BeginSeated(SeatedSearch((int)MatchMode.Duo, Room), new ConnectingNet(), false), Is.True);
                OnlineArenaView arena = NetarenaHooks.Attach(entryGo.transform, m, null, null, null);
                arena.TickClock = () => tick;
                check(m, arena, (OnlineScreens)arena.Screens, real);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                OnlineFighters.ResetSeams();
                PauseMenu.ShowHud = showHud;
                PauseMenu.HudShown = hudShown;
                fonts.Dispose();
            }
        }

        // the room's first words in the match's view, by hand: WELCOME, ROSTER, round 1's PREP and YOUR STATE
        void FirstWords(OnlineMatch m)
        {
            MatchClient client = m.Session.Client;
            DuoRoom(client.View);
            Round(client.View, MatchPhase.Prep, 1, 0, 600);
            var snap = new MatchSnapshot
            {
                Tick = 2, Phase = (byte)MatchPhase.Prep,
                Me = new MatchMe { Flags = MeFlags.Alive | MeFlags.OnFloor, Hp = MatchQuant.Hp10(200), Partner = MatchProtocol.None },
            };
            Assert.That(client.View.OnSnapshot(snap, 0), Is.True);
            client.Own.OnSnapshot(in client.View.Me, 0);
        }

        static void CoverFrames(OnlineMatch m, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                m.GetComponent<OnlineFighters>().Step(0.016f);
                m.GetComponent<OnlineCurtain>().Step(0.016);
            }
        }

        [Test]
        public void TheJoinIsUnderADarkCoverOverTheHudUntilTheMatchCanBeSeen()
        {
            OnACoveredJoin((m, arena, screens, real) =>
            {
                VisualElement cover = screens.CoverView;
                Assert.That(cover, Is.Not.Null, "up as the scene opens: in its first picture already");
                Assert.That(cover.name, Is.EqualTo(OnlineScreens.COVER));
                Assert.That(cover.parent.IndexOf(cover), Is.EqualTo(0), "under the match's own pages");
                Assert.That(cover.pickingMode, Is.EqualTo(PickingMode.Position), "it takes every tap");
                Assert.That(((UiColorRect)cover).Color.a, Is.EqualTo(1f), "nothing of the match through it");
                Assert.That(((UiColorRect)cover).Color.grayscale, Is.LessThan(0.1f), "dark");
                Assert.That(cover.Q<Label>("ProgressStatus").text, Is.EqualTo("LOADING"));
                Assert.That(cover.Q("TeachTitle").Q<Label>().text, Is.EqualTo(Loading.TOPICS["rounds"].title), "no card before it: the first lesson");
                Label percent = cover.Q<Label>("ProgressPct");
                Assert.That(real.Visible, Is.False, "the HUD is under it: it draws nothing and takes no finger");

                CoverFrames(m, 20);
                screens.Process(0.5);
                Assert.That(percent.text, Is.EqualTo("60%"), "the scene is there");
                Assert.That(screens.CoverView, Is.SameAs(cover), "the room has said nothing yet");
                FirstWords(m);
                Assert.That(real.PickOpen, Is.False, "round 1's gun page waits");
                CoverFrames(m, 1);
                screens.Process(0.5);
                Assert.That(percent.text, Is.EqualTo("85%"), "its words are read");
                Assert.That(screens.CoverView, Is.SameAs(cover), "the player's body drawn once: not yet");
                CoverFrames(m, 1);
                Assert.That(screens.CoverView, Is.Null, "gone by itself");
                Assert.That(cover.pickingMode, Is.EqualTo(PickingMode.Ignore), "touches are free at once");
                screens.Process(CoverFade.SECONDS * 0.5);
                Assert.That(cover.style.opacity.value, Is.EqualTo(0.5f).Within(1e-3f), "its picture fades");
                screens.Process(CoverFade.SECONDS * 0.6);
                Assert.That(cover.parent, Is.Null);
                Assert.That(real.Visible, Is.True, "the HUD with the match");
                Assert.That(real.PickOpen, Is.True, "and the gun page now");
            });
        }

        /// The page the player saw until the scene changed stands in the match's scene as it was, word for word, over the same picture:
        /// one loading page, not two.
        [Test]
        public void TheCoverIsTheMatchCardsPageAndItsPercentGoesOn()
        {
            Loading card = null;
            OnACoveredJoin((m, arena, screens, real) =>
            {
                VisualElement cover = screens.CoverView;
                var page = cover.Q<Loading>();
                Assert.That(page, Is.Not.Null);
                Assert.That(cover.Q(OnlineScreens.COVER_WORDS), Is.Null, "no second LOADING...");
                Assert.That(Words(page), Is.EqualTo(Words(card)), "the lesson, the tip, the match, the percent");
                Assert.That(Kinds(page), Is.EqualTo(Kinds(card)), "and nothing else on it");
                Assert.That(page.Art != null && page.Art.Texture != null, Is.True, "not a bare dark page");
                Assert.That(page.Art.Texture, Is.SameAs(card.Art.Texture), "the card's own copy, made once: nothing is made at the change");
                int was = Percent(page);
                Assert.That(was, Is.InRange(50, 60), "the card's part of the way");
                screens.Process(0.016);
                Assert.That(Percent(page), Is.InRange(was, 60), "on from there");

                FirstWords(m);
                int most = 0;
                for (int i = 0; i < 2 && screens.CoverView != null; i++)
                {
                    CoverFrames(m, 1);
                    screens.Process(0.1);
                    Assert.That(Percent(page), Is.GreaterThanOrEqualTo(Math.Max(most, was)), "never back");
                    most = Percent(page);
                }
                Assert.That(most, Is.InRange(61, 95));
                Assert.That(screens.CoverView, Is.Null);
                screens.Process(CoverFade.SECONDS);
                Assert.That(cover.parent, Is.Null, "gone with the cover");
            }, () =>
            {
                card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
                for (int i = 0; i < 70; i++)
                    card.Process(1.0 / 60.0);
            });
        }

        static List<string> Words(VisualElement page) => page.Query<Label>().ToList().ConvertAll(l => l.name + ": " + l.text);

        static List<string> Kinds(VisualElement page) => page.Query<VisualElement>().ToList().ConvertAll(e => e.GetType().Name + " " + e.name);

        static int Percent(Loading page) => int.Parse(page.Pct.text.TrimEnd('%'), CultureInfo.InvariantCulture);

        [Test]
        public void ThePauseMenuNeverOpensUnderTheCoverAndTheHudIsThereAfterIt()
        {
            OnACoveredJoin((m, arena, screens, real) =>
            {
                // Back before the WELCOME: out of the match, and the cover stays until the scene goes
                Assert.That(NetarenaHooks.BackOf(m.State, m.OverForGood, true), Is.EqualTo(NetarenaHooks.BackWay.Leave));
                FirstWords(m);
                m.Step(0.016);
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Playing));
                Assert.That(screens.CoverView, Is.Not.Null, "(the body not drawn yet)");
                NetarenaHooks.Back(m, arena);
                Assert.That(screens.PauseOpen, Is.True, "Back in the match: the pause menu");
                Assert.That(screens.CoverView, Is.Null, "over the match, not under the cover");
                Assert.That(real.Visible, Is.False, "the menu's own rule: no HUD behind it");
                screens.ClosePause();
                for (int i = 0; i < 20 && screens.Menu != null; i++)
                    screens.Process(0.1);
                Assert.That(screens.Menu, Is.Null);
                Assert.That(real.Visible, Is.True, "and the HUD is back with the match");
                CoverFrames(m, 5);
                Assert.That(screens.CoverView, Is.Null, "no cover any more");
            });
        }

        // the scene's own search: nothing of the seat yet
        void OnACoveredSearch(Action<OnlineMatch, OnlineScreens, WolfArena.UI.Hud.HUD, Action<ServerReply>> check)
        {
            var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            var showHud = PauseMenu.ShowHud;
            PauseMenu.ShowHud = (h, on) => ((WolfArena.UI.Hud.HUD)h).Visible = on;
            game.TeamMatch = DuoMatch.Duplicate();
            WolfArena.UI.Hud.HUD real = null;
            NetarenaHooks.NewHud = t => real = WolfArena.UI.Hud.HUD.Create(t, new ScriptedTouchSource(), false);
            var go = new GameObject("Online match (search test)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = new MemoryStore();
                m.UnixMs = () => 5000000L;
                Action<ServerReply> answer = null;
                m.Begin(new MatchSearch((body, done) =>
                {
                    if (!GV.Truthy(body.Get("leave", false)))
                        answer = done;
                }), new ConnectingNet(), (int)MatchMode.Duo, false);
                OnlineArenaView arena = NetarenaHooks.Attach(entryGo.transform, m, null, null, null);
                check(m, (OnlineScreens)arena.Screens, real, r => answer(r));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                PauseMenu.ShowHud = showHud;
                fonts.Dispose();
            }
        }

        [Test]
        public void TheScenesOwnSearchShowsMatchingTheTimeAndAnXAndThenTheJoin()
        {
            OnACoveredSearch((m, screens, real, answer) =>
            {
                VisualElement cover = screens.CoverView;
                Assert.That(cover, Is.Not.Null, "never the empty yard");
                Assert.That(real.Visible, Is.False, "no HUD of a match that is not there");
                Assert.That(cover.Q<Label>(OnlineScreens.COVER_WORDS).text, Is.EqualTo("MATCHING..."));
                Assert.That(cover.Q<Label>("SearchTimer").text, Is.EqualTo("0:00"));
                Assert.That(cover.Q<Label>("SearchLine").text, Is.EqualTo("CONNECTING..."), "the match server has not answered yet");
                Assert.That(UiLayout.IsVisible(cover.Q<UiButton>("SearchCancel")), Is.True);
                answer(new ServerReply { Ok = true, Data = new GDict { { "wait", true }, { "waiting", 1L } } });
                for (int i = 0; i < 25; i++)
                    screens.Process(0.1);
                Assert.That(cover.Q<Label>("SearchTimer").text, Is.EqualTo("0:02"), "it counts");
                Assert.That(cover.Q<Label>("SearchLine").text, Is.EqualTo(LobbyRules.SEARCHING), "as in the lobby");
                m.GetComponent<OnlineCurtain>().Step(60);
                Assert.That(screens.CoverView, Is.SameAs(cover), "as long as the search goes on");

                // the seat: the same cover, now the join's
                m.Step(MatchSearch.RETRY_MAX_S);            // (the search's next ask)
                answer(SeatReply(Room, (int)MatchMode.Duo));
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Joining));
                m.GetComponent<OnlineCurtain>().Step(0.016);
                Assert.That(screens.CoverView, Is.SameAs(cover), "without a gap");
                Assert.That(cover.Q<Label>(OnlineScreens.COVER_WORDS).text, Is.EqualTo("LOADING..."));
                Assert.That(cover.Q<UiButton>("SearchCancel"), Is.Null, "the search is over");
                Assert.That(real.Visible, Is.False);
            });
        }

        [Test]
        public void TheXOfTheScenesOwnSearchLeavesIt()
        {
            OnACoveredSearch((m, screens, real, answer) =>
            {
                screens.CoverView.Q<UiButton>("SearchCancel").EmitPressed();
                Assert.That(m.Left, Is.True);
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Over), "out of the queue: the scene goes back at once (TeamArenaNetEntry)");
                m.GetComponent<OnlineCurtain>().Step(0.016);
                Assert.That(screens.CoverView, Is.Not.Null, "covered until then");
                Assert.That(screens.CoverView.Q<UiButton>("SearchCancel"), Is.Null);
            });
        }

        [Test]
        public void ASearchThatEndsWithoutASeatIsSeenAndSaidByTheHud()
        {
            OnACoveredSearch((m, screens, real, answer) =>
            {
                answer(new ServerReply { Ok = false, Err = "nobody" });
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Failed));
                m.GetComponent<OnlineCurtain>().Step(0.016);
                Assert.That(screens.CoverView, Is.Null);
                Assert.That(real.Visible, Is.True, "its words come from OnlineEnd: NetarenaEndTests");
            });
        }

        [Test]
        public void WithoutTheAppsFontsNoCoverIsDrawnAndTheGunPageDoesNotWait()
        {
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            var screens = (OnlineScreens)arena.Screens;
            screens.Cover(OnlineCover.Loading);
            Assert.That(screens.CoverView, Is.Null);
            screens.Cover(OnlineCover.None);
            Assert.That(screens.CoverView, Is.Null);
        }

        // ------------------------------------------------------------------ the fakes

        /// The results' way to the next match on the match server (OnlineRematch's part ResultsScreen calls): LeaveSession
        /// counted, nobody to ask.
        internal sealed class LeavingRematch : IMatchRematch
        {
            public int Leaves;
            public bool Hosted() => true;
            public bool AskRematch(bool takes) => false;
            public void LeaveSession() => Leaves++;
            public event Action RematchAsked { add { } remove { } }
            public bool RematchWanted => false;
            public bool RematchTheyTake => false;
        }

        /// The match's HUD as the hooks and the view use it here: its binding, the pick panel (Pick: a gun chosen on it), the
        /// words over the match (Words: "ShowCenter <text>|<sub>", "ShowResult <title>|<sub>"; NetarenaEndTests' too).
        internal sealed class MatchHud : IHud
        {
            public int Binds;
            public readonly List<string> Words = new List<string>();
            public IPlayerControls BoundControls;
            public IArenaView BoundArena;
            public readonly List<string> Opened = new List<string>();
            Action<string> onPick;
            string picking = "";

            public event Action PausePressed;

            public void Press() => PausePressed?.Invoke();

            public void Pick(string id)
            {
                Action<string> cb = onPick;
                onPick = null;
                picking = "";
                cb?.Invoke(id);
            }

            public void Bind(IPlayerControls player, IArenaView arena)
            {
                Binds++;
                BoundControls = player;
                BoundArena = arena;
            }

            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null)
            {
                Opened.Add(preselect);
                this.onPick = onPick;
                picking = "pick";
            }

            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) => picking = "watch";

            public void CloseWeaponPick()
            {
                onPick = null;
                picking = "";
            }

            public string WeaponPicking() => picking;
            public void ReloadLayout() { }
            public void ReleaseAll() { }
            public bool ControlsShown() => true;
            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "") =>
                Words.Add("ShowCenter " + text + "|" + sub);
            public void ShowRoundBanner(int roundIndex, string area, string sub = "") { }
            public void SkipRoundBanner() { }
            public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") { }
            public string BreakStep() => "";
            public int BreakScore(bool mine) => 0;
            public void ShowResult(string title, string sub = "", float delay = -1f) => Words.Add("ShowResult " + title + "|" + sub);
            public string ResultTitle() => "";
            public bool ResultWon() => false;
            public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "") { }
            public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName,
                string weaponIcon, bool headshot, bool mine, string verb = "") { }
            public void KnockBanner(string victimName) { }
            public void KillBanner(string victimName, bool headshot) { }
            public void OutBanner(string victimName, string cause) { }
            public string BannerKind() => "";
            public void ConfirmKill(Vector3 pos) { }
            public void Reveal(IFighterView f, float seconds = 2.5f) { }
            public void ShotHeard(IFighterView f) { }
            public void GunAlert(IFighterView f) { }
            public void Footstep(IFighterView f) { }
            public bool OnScreen(Vector3 p) => true;
            public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) { }
            public float ButtonDistance(Vector2 pos) => 999f;
            public float FireScale() => 1f;
            public string HitKind() => "";
            public Rect ScoreRect() => default;
            public string SpectateFriendState(IFighterView who) => "";
            public bool SpectateAddFriend() => false;
            public bool MatchOver { get; set; }
            public float TipsTime { get; set; }
            public int FeedLines { get; set; }
            public bool EditorMode { get; set; }
            public string SelectedId { get; set; } = "";
            public GDict Layout { get; } = new GDict();
            public Rect EditorPanel { get; set; }
        }

        /// The scene flow's goto_arena counted (nothing loads).
        internal sealed class ArenaFlow : ISceneFlow
        {
            public int Arenas, Lobbies;
            public void GotoLogin() { }
            public void GotoLobby() => Lobbies++;
            public void GotoArena() => Arenas++;
            public void GotoHudEditor() { }
            public string Current => SceneNames.Lobby;
        }

        /// Sockets that are made and stay connecting (nothing leaves the machine): a seat's match is Joining.
        internal sealed class ConnectingNet : INetFactory
        {
            public IWebSocketPeer NewWebSocket() => new ConnectingPeer();
            public IUdpPeer NewUdp() => throw new InvalidOperationException("WolfArena: no UDP in this test");
        }

        internal sealed class ConnectingPeer : IWebSocketPeer
        {
            public string[] SupportedProtocols { get; set; }
            public string[] HandshakeHeaders { get; set; }
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; }
            public int OutboundBufferSize { get; set; }
            public int MaxQueuedPackets { get; set; }
            public int ConnectToUrl(string url) => 0;
            public void Poll() { }
            public WsState GetReadyState() => WsState.Connecting;
            public int GetAvailablePacketCount() => 0;
            public byte[] GetPacket() => null;
            public int Send(byte[] data) => 0;
            public int GetCurrentOutboundBufferedAmount() => 0;
            public void Close(int code = 1000, string reason = "") { }
            public int GetCloseCode() => -1;
            public string GetCloseReason() => "";
            public string GetSelectedProtocol() => "";
            public int GetHandshakeStatus() => 0;
        }

        /// No sockets: the session's client is made with a url no socket is opened for.
        sealed class NoNet : INetFactory
        {
            public IWebSocketPeer NewWebSocket() => throw new InvalidOperationException("WolfArena: no sockets in this test");
            public IUdpPeer NewUdp() => throw new InvalidOperationException("WolfArena: no sockets in this test");
        }

        /// user:// in memory.
        internal sealed class MemoryStore : IFileStore
        {
            readonly Dictionary<string, string> text = new Dictionary<string, string>(StringComparer.Ordinal);

            public string Root => "memory";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => text.ContainsKey(userPath);
            public string ReadText(string userPath) => text.TryGetValue(userPath, out string t) ? t : null;

            public byte[] ReadBytes(string userPath) =>
                text.TryGetValue(userPath, out string t) ? System.Text.Encoding.UTF8.GetBytes(t) : null;

            public bool WriteText(string userPath, string t)
            {
                if (t == null)
                    return false;
                text[userPath] = t;
                return true;
            }

            public bool WriteBytes(string userPath, byte[] data) =>
                data != null && WriteText(userPath, System.Text.Encoding.UTF8.GetString(data));

            public bool Rename(string fromUserPath, string toUserPath)
            {
                if (!text.TryGetValue(fromUserPath, out string t))
                    return false;
                text.Remove(fromUserPath);
                text[toUserPath] = t;
                return true;
            }

            public bool Remove(string userPath) => text.Remove(userPath);
            public string[] List(string userDirPath) => Array.Empty<string>();
        }

        internal sealed class StillClock : IClock
        {
            public long TicksMs => 1000;
            public long TicksUs => 1000000;
            public double UnixTime => 1.7e9;
            public long UnixMs => 1700000000000L;
        }

        /// The log's printed lines, as printed.
        internal sealed class LinesLog : ILog
        {
            public readonly List<string> Lines = new List<string>();
            public void Print(string line) => Lines.Add(line);
            public void Warn(string line) => Lines.Add("warn: " + line);
            public void Error(string line) => Lines.Add("error: " + line);
        }
    }

    /// <summary>
    /// sp-net, PlayMode: the lobby's way back into the online match a closed app was in (NetarenaRejoin over MatchRejoin)
    /// on a lobby built for a 1280 x 720 canvas (Lobby.Ready, no scene), with the seat's file in memory, the searches'
    /// asks kept here and answered by hand (nothing leaves the machine) and App's Pump stepped by hand:
    /// - a seat in time: REJOINING MATCH... at once (lobby_friends.gd _show_rejoin: its line, LEAVE MATCH) and the saved
    ///   q asked; the same room's seat opens the match's scene on it (OnlineMatch.OpenResume), the popup closed;
    /// - another room's seat, or a new search: the popup closed, CONNECTION LOST with the rejoin's words, a counted match
    ///   LEFT; LEAVE MATCH and Android back: given up, a counted match LEFT, no notice;
    /// - no seat, or too late: no popup, nothing asked (a counted one too late recorded as LEFT); no server to ask: the
    ///   file waits;
    /// - a popup open as the lobby comes (a first start's name) goes first, and one that replaced the rejoin's gives it
    ///   back; lost behind one, its notice once that one closes.
    /// </summary>
    public class NetarenaRejoinTests
    {
        const long Now = 5000000L;

        UiFonts fonts;
        NetarenaHooksTests.MemoryStore files;
        GameState game;
        NetarenaHooksTests.ArenaFlow flow;
        readonly List<GDict> asks = new List<GDict>();
        readonly List<Action<ServerReply>> answers = new List<Action<ServerReply>>();

        [SetUp]
        public void ALobbysServicesWithTheSeatsFileInMemory()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            NetarenaRejoin.ResetForTests();
            OnlineMatch.ResetResumeForTests();
            Searches.TakeSeated();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "rounds";
            fonts = new UiFonts();
            files = new NetarenaHooksTests.MemoryStore();
            game = new GameState(files, new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            foreach (var pair in GameState.DEFAULT_SETTINGS)
                game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS)
                game.Settings[pair.Key] = pair.Value;
            game.Profile["name"] = "NEO WOLF 7";
            game.Profile["name_set"] = true;
            flow = new NetarenaHooksTests.ArenaFlow();
            Services.Register<IUiFonts>(fonts);
            Services.Register<GameState>(game);
            Services.Register<IFileStore>(files);
            Services.Register<ISceneFlow>(flow);
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            asks.Clear();
            answers.Clear();
            NetarenaRejoin.Install();
            NetarenaRejoin.NewSearch = () => new MatchSearch((body, done) =>
            {
                asks.Add(body);
                answers.Add(done);
            });
            NetarenaRejoin.UnixMs = () => Now;
        }

        [TearDown]
        public void NothingLeft()
        {
            NetarenaRejoin.ResetForTests();
            OnlineMatch.ResetResumeForTests();
            Searches.TakeSeated();
            LobbyHooks.ResetForTests();
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "";
            Services.Reset();
            fonts.Dispose();
        }

        // the seat the closed app kept `agoMs` before now: a DUO in NetarenaHooksTests.Room, counted or not
        void SeatOnDisk(long agoMs, bool counted)
        {
            MatchSearch s = NetarenaHooksTests.SeatedSearch((int)MatchMode.Duo, NetarenaHooksTests.Room);
            Assert.That(MatchResume.Save(files, s.Seat, s.Q, s.Fields, Now - agoMs, MatchProtocol.Numbers,
                counted ? NetarenaHooksTests.CountedNote() : null), Is.True);
        }

        static Lobby NewLobby()
        {
            var l = new Lobby();
            l.Ready(new Vector2(1280f, 720f));
            return l;
        }

        // one frame of App's Pump for the rejoin
        static void Frame() => NetarenaRejoin.Step(1.0 / 60);

        static string TitleOf(VisualElement modal) => modal?.Q<Label>("Title")?.text;

        static ServerReply WaitReply()
        {
            var data = new GDict { { "ok", true }, { "wait", true }, { "retry_ms", 2000.0 }, { "waiting", 3.0 } };
            return new ServerReply { Ok = true, Data = data, Err = "", Code = 200 };
        }

        System.Collections.IList History() => (System.Collections.IList)game.Profile.Get("history");

        [Test]
        public void ASeatInTimeIsAskedForAtOnceUnderRejoiningMatchAndTheSameRoomsSeatOpensItsScene()
        {
            SeatOnDisk(10000L, true);
            MatchResumeSeat seat = MatchResume.Load(files);
            Lobby l = NewLobby();
            Assert.That(asks, Is.Empty, "not before App's Pump runs once the lobby's controls are up");
            Frame();
            Assert.That(asks.Count, Is.EqualTo(1), "cloud.gd try_resume: asked at once");
            Assert.That(asks[0].Get("q"), Is.EqualTo(seat.Q), "the saved q: wa-api's same seat with a fresh ticket");
            Assert.That(GV.Int(asks[0].Get("mode")), Is.EqualTo((long)MatchMode.Duo), "with the saved fields");
            VisualElement popup = l.Dialogs.Modal;
            Assert.That(popup, Is.Not.Null);
            Assert.That(popup.name, Is.EqualTo(NetarenaRejoin.MODAL));
            Assert.That(NetarenaRejoin.Popup, Is.SameAs(popup));
            Assert.That(TitleOf(popup), Is.EqualTo("REJOINING MATCH..."));
            Assert.That(popup.Q<Label>("RejoinText").text, Is.EqualTo("Your team match is still on. Taking you back to it."));
            var leave = popup.Q<UiButton>(NetarenaRejoin.LEAVE_BUTTON);
            Assert.That(leave, Is.Not.Null, "LEAVE MATCH");
            Assert.That(leave.text, Is.EqualTo("LEAVE MATCH"), "ui.gd button: the caption is the button's own text");
            Frame();
            Assert.That(l.Dialogs.Modal, Is.SameAs(popup), "still asking");

            answers[0](NetarenaHooksTests.SeatReply(NetarenaHooksTests.Room, (int)MatchMode.Duo));
            Frame();
            Assert.That(flow.Arenas, Is.EqualTo(1), "the match's scene opened on it (goto_arena)");
            Assert.That(l.Dialogs.Modal, Is.Null, "the popup closes as the match loads");
            Assert.That(NetarenaRejoin.Current, Is.Null);
            Assert.That(OnlineMatch.ResumeAsked(game.TeamMatch), Is.True);
            Assert.That(game.TeamMatch.Get("mode_id"), Is.EqualTo("duo"));
            MatchSearch handed = Searches.TakeSeated();
            Assert.That(handed, Is.Not.Null, "the seated search handed to the scene");
            Assert.That(handed.Seat.Room, Is.EqualTo(NetarenaHooksTests.Room));
            Assert.That(OnlineMatch.TakeResume().Q, Is.EqualTo(seat.Q), "with the saved seat");
            Assert.That(files.Exists(MatchResume.PATH), Is.True, "the seat stays for the scene");
            Assert.That(History().Count, Is.EqualTo(0));
            Frame();
            Assert.That(flow.Arenas, Is.EqualTo(1), "once");
            Assert.That(asks.Count, Is.EqualTo(1), "nothing more asked");
        }

        [Test]
        public void ASeatInAnotherRoomOrANewSearchClosesThePopupAndSaysConnectionLost()
        {
            SeatOnDisk(5000L, true);
            Lobby l = NewLobby();
            Frame();
            answers[0](NetarenaHooksTests.SeatReply(NetarenaHooksTests.OtherRoom, (int)MatchMode.Duo));
            Frame();
            Assert.That(flow.Arenas, Is.EqualTo(0), "no match to go back to");
            Assert.That(GV.Truthy(asks[1].Get("leave", false)), Is.True, "{leave: true}: the other room's seat given up");
            VisualElement notice = l.Dialogs.Modal;
            Assert.That(notice, Is.Not.Null);
            Assert.That(notice.name, Is.Not.EqualTo(NetarenaRejoin.MODAL), "the popup closed");
            Assert.That(TitleOf(notice), Is.EqualTo("CONNECTION LOST"));
            Assert.That(notice.Q<Label>("NoticeText").text,
                Is.EqualTo("The match could not be rejoined in time: it counts as LEFT (a defeat)."));
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"), "cloud.gd _record_resume_left");
            Assert.That(NetarenaRejoin.Current, Is.Null);

            // the next start's lobby, a match not counted: wa-api queued a new search ("wait"): nothing counted
            l.Dialogs.CloseModal();
            SeatOnDisk(5000L, false);
            Lobby next = NewLobby();
            Frame();
            Assert.That(next.Dialogs.Modal.name, Is.EqualTo(NetarenaRejoin.MODAL));
            answers[2](WaitReply());
            Frame();
            Assert.That(GV.Truthy(asks[3].Get("leave", false)), Is.True, "out of the queue");
            Assert.That(TitleOf(next.Dialogs.Modal), Is.EqualTo("CONNECTION LOST"));
            Assert.That(next.Dialogs.Modal.Q<Label>("NoticeText").text,
                Is.EqualTo("The match could not be rejoined in time. Nothing was counted."));
            Assert.That(History().Count, Is.EqualTo(1), "nothing more recorded");
        }

        [Test]
        public void LeaveMatchAndAndroidBackGiveTheRejoinUpWithoutANotice()
        {
            SeatOnDisk(5000L, true);
            Lobby l = NewLobby();
            Frame();
            l.Dialogs.Modal.Q<UiButton>(NetarenaRejoin.LEAVE_BUTTON).EmitPressed();
            Assert.That(l.Dialogs.Modal, Is.Null, "the popup closed, no notice");
            Assert.That(GV.Truthy(asks[1].Get("leave", false)), Is.True, "{leave: true}: out of the seat");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"), "as QUIT MATCH: the other side wins");
            answers[0](NetarenaHooksTests.SeatReply(NetarenaHooksTests.Room, (int)MatchMode.Duo));
            Frame();
            Assert.That(flow.Arenas, Is.EqualTo(0), "an answer still out changes nothing");
            Assert.That(l.Dialogs.Modal, Is.Null);

            // Android back (and the popup's X) is LEAVE MATCH too; a match not counted records nothing
            SeatOnDisk(5000L, false);
            Lobby next = NewLobby();
            Frame();
            Assert.That(next.Dialogs.Modal.name, Is.EqualTo(NetarenaRejoin.MODAL));
            next.Dialogs.Back();
            Assert.That(next.Dialogs.Modal, Is.Null);
            Assert.That(GV.Truthy(asks[3].Get("leave", false)), Is.True);
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(NetarenaRejoin.Current, Is.Null);
        }

        [Test]
        public void NoPopupWithoutASeatInTimeAndATooLateCountedOneIsLeft()
        {
            Lobby first = NewLobby();
            Frame();
            Assert.That(asks, Is.Empty, "no seat on disk: nothing asked");
            Assert.That(first.Dialogs.Modal, Is.Null);

            SeatOnDisk(MatchResume.WINDOW_MS, true);
            Lobby late = NewLobby();
            Frame();
            Assert.That(asks, Is.Empty, "cloud.gd try_resume: too late, nothing asked");
            Assert.That(late.Dialogs.Modal, Is.Null, "no popup, no notice");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"), "_record_resume_left");

            // no server to ask (no ServerApi registered): the file waits for a lobby that can ask
            NetarenaRejoin.NewSearch = null;
            SeatOnDisk(1000L, false);
            Lobby without = NewLobby();
            Frame();
            Assert.That(without.Dialogs.Modal, Is.Null);
            Assert.That(files.Exists(MatchResume.PATH), Is.True);
        }

        [Test]
        public void APopupOpenAsTheLobbyComesGoesFirstAndOneThatReplacesTheRejoinsGivesItBack()
        {
            game.Profile["name_set"] = false;           // a first start: the lobby asks for a name first
            SeatOnDisk(5000L, false);
            Lobby l = NewLobby();
            VisualElement nameEditor = l.Dialogs.Modal;
            Assert.That(nameEditor, Is.Not.Null, "the name editor of a first start");
            Frame();
            Assert.That(asks.Count, Is.EqualTo(1), "the rejoin asks all the same");
            Assert.That(l.Dialogs.Modal, Is.SameAs(nameEditor), "the popup open stays");
            l.Dialogs.CloseModal();
            Frame();
            Assert.That(l.Dialogs.Modal.name, Is.EqualTo(NetarenaRejoin.MODAL), "REJOINING MATCH... once it closed");

            l.Dialogs.Notice("A NOTICE", "Something else to say.");
            Frame();
            Assert.That(TitleOf(l.Dialogs.Modal), Is.EqualTo("A NOTICE"), "a popup that replaced it stays");
            l.Dialogs.CloseModal();
            Frame();
            Assert.That(l.Dialogs.Modal.name, Is.EqualTo(NetarenaRejoin.MODAL), "and gives it back");

            // lost behind another popup: CONNECTION LOST once that one closes
            l.Dialogs.Notice("A NOTICE", "Something else to say.");
            answers[0](WaitReply());
            Frame();
            Assert.That(TitleOf(l.Dialogs.Modal), Is.EqualTo("A NOTICE"));
            l.Dialogs.CloseModal();
            Frame();
            Assert.That(TitleOf(l.Dialogs.Modal), Is.EqualTo("CONNECTION LOST"));
            Assert.That(NetarenaRejoin.Current, Is.Null);
        }
    }

    /// <summary>
    /// sp-net, PlayMode: the TeamArenaNet scene opened by the lobby's way back (OnlineMatch.OpenResume through the app's
    /// own scene flow), with the app's services as stand-ins that send nothing (ServerApi without HTTP, sockets that stay
    /// connecting, the HUD a fake): the scene plays the handed seat (BeginResumed: no ask of its own; counted as its note
    /// says; game.gd's team_match no longer asks a rejoin, so PLAY AGAIN searches anew), and a scene opened for a rejoin
    /// without its seat never searches anew (the reviewer's R1): CONNECTION LOST, a counted match LEFT, the rejoin's notice.
    /// </summary>
    public class TeamArenaNetRejoinTests
    {
        NetarenaHooksTests.MemoryStore files;
        GameState game;
        ArenaOnly flow;

        /// The app's scene flow for the arena only (the lobby and the rest written down, never loaded).
        sealed class ArenaOnly : ISceneFlow
        {
            readonly SceneFlow real = new SceneFlow();
            public readonly List<string> Calls = new List<string>();
            public void GotoLogin() => Calls.Add("login");
            public void GotoLobby() => Calls.Add("lobby");
            public void GotoArena()
            {
                Calls.Add("arena");
                real.GotoArena();
            }
            public void GotoHudEditor() => Calls.Add("hud editor");
            public string Current => real.Current;
        }

        /// A phone with an identity that signs nothing (nothing is sent here).
        sealed class StillCloud : ICloudLink
        {
            public string MyId => "0123456789abcdef0123456789abcdef";
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => null;
        }

        [SetUp]
        public void TheAppsServicesSendingNothing()
        {
            Services.Reset();
            OnlineMatch.ResetResumeForTests();
            Searches.TakeSeated();
            OnlineEnd.MatchNotice = new List<object>();
            var log = new NetarenaHooksTests.LinesLog();
            files = new NetarenaHooksTests.MemoryStore();
            game = new GameState(files, new NetarenaHooksTests.StillClock(), null, log);
            game.LoadAll();
            flow = new ArenaOnly();
            Services.Register<GameState>(game);
            Services.Register<IFileStore>(files);
            Services.Register<ISceneFlow>(flow);
            Services.Register(new ServerApi(null, new NetarenaHooksTests.StillClock(), files, game, log) { Cloud = new StillCloud() });
            Services.Register<INetFactory>(new NetarenaHooksTests.ConnectingNet());
            NetarenaHooks.NewHud = _ => new NetarenaHooksTests.MatchHud();
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            Scene s = SceneManager.GetSceneByName(SceneNames.TeamArenaNet);
            if (s.IsValid() && s.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TeamArenaNetRejoinTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(s);
            }
            NetarenaHooks.NewHud = null;
            OnlineEnd.MatchNotice = new List<object>();
            OnlineMatch.ResetResumeForTests();
            Searches.TakeSeated();
            Services.Reset();
        }

        static long UnixNow() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        static IEnumerator Until(Func<bool> done, string what, float seconds = 20f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), what);
                yield return null;
            }
        }

        // the seat the closed app kept 6 s ago (counted, 2 rounds to 1), from a search seated in NetarenaHooksTests.Room
        MatchSearch SeatOnDisk(List<GDict> bodies = null)
        {
            MatchSearch seated = NetarenaHooksTests.SeatedSearch((int)MatchMode.Duo, NetarenaHooksTests.Room, bodies);
            Assert.That(MatchResume.Save(files, seated.Seat, seated.Q, seated.Fields, UnixNow() - 6000L, MatchProtocol.Numbers,
                NetarenaHooksTests.CountedNote()), Is.True);
            return seated;
        }

        [UnityTest]
        public IEnumerator TheLobbysRejoinOpensTheMatchsSceneOnTheHandedSeat()
        {
            var bodies = new List<GDict>();
            MatchSearch seated = SeatOnDisk(bodies);
            MatchResumeSeat saved = MatchResume.Load(files);
            OnlineMatch.OpenResume(game, flow, seated, saved);
            TeamArenaNetEntry entry = null;
            yield return Until(() => (entry = UnityEngine.Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && entry.Match != null,
                "TeamArenaNetEntry begins the rejoined match");
            OnlineMatch m = entry.Match;
            Assert.That(m.Resumed, Is.SameAs(saved), "BeginResumed: the handed seat");
            Assert.That(m.Search, Is.SameAs(seated));
            Assert.That(m.State, Is.EqualTo(OnlineMatchState.Joining), "its socket under way");
            Assert.That(bodies.Count, Is.EqualTo(1), "no search of its own");
            Assert.That(OnlineMatch.ResumeAsked(game.TeamMatch), Is.False, "PLAY AGAIN after it searches anew");
            Assert.That(game.TeamMatch.Get("mode_id"), Is.EqualTo("duo"));
            Assert.That(m.GetComponent<OnlineArenaView>().Counted, Is.True, "counted as its note says");
            Assert.That(MatchResume.Load(files).Counted, Is.True, "the seat kept on disk with its note");
        }

        [UnityTest]
        public IEnumerator ASceneOpenedForARejoinWithoutItsSeatIsConnectionLostNeverANewSearch()
        {
            MatchSearch seated = SeatOnDisk();
            GDict tm = Searches.SeatMatch(seated.Seat);
            tm[OnlineMatch.RESUME_KEY] = true;          // (nothing handed: its seat never came in time)
            game.TeamMatch = tm;
            flow.GotoArena();
            TeamArenaNetEntry entry = null;
            yield return Until(() => (entry = UnityEngine.Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && entry.Match != null,
                "TeamArenaNetEntry opens");
            OnlineMatch m = entry.Match;
            Assert.That(m.State, Is.EqualTo(OnlineMatchState.Failed));
            Assert.That(m.Err, Is.EqualTo("rejoin_late"));
            Assert.That(m.Search, Is.Null, "never a new quick search");
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "the seat's file goes");
            Assert.That(OnlineMatch.ResumeAsked(game.TeamMatch), Is.False);
            var end = m.GetComponent<OnlineEnd>();
            yield return Until(() => end.Kind != OnlineEndKind.None, "the end known");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Lost), "CONNECTION LOST");
            var history = (System.Collections.IList)game.Profile.Get("history");
            Assert.That(history.Count, Is.EqualTo(1));
            Assert.That(((GDict)history[0]).Get("result"), Is.EqualTo("left"), "a counted match counts as LEFT");
            Assert.That(OnlineEnd.MatchNotice, Is.EqualTo(new List<object>
            {
                "CONNECTION LOST", "The match could not be rejoined in time: it counts as LEFT (a defeat).",
            }));
        }
    }
}
