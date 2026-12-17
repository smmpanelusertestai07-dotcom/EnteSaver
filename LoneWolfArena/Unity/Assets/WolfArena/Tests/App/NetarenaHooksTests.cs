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
//   a phone that joined in the fight counts and records nothing, the pick saves last_pick and the next panel opens on
//   it; the progress marks in the log.
// The pause menu itself (flow's PauseMenu in OnlineScreens' UI document) is not opened here: UI's PauseMenuTests cover
// the menu (and its hiding of PauseMenu.MatchHud), TeamArenaNetSceneTests the online scene on the local match stack;
// here OnlineScreens holds the match's HUD for it (Hud). The session's voice is NetVoice.hub() (HudNetRules.Hub()).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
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
            NetarenaHooks.NewHud = null;
            if (matchGo != null)
                UnityEngine.Object.DestroyImmediate(matchGo);
            if (entryGo != null)
                UnityEngine.Object.DestroyImmediate(entryGo);
            Services.Reset();
        }

        OnlineArenaView Attach() => NetarenaHooks.Attach(entryGo.transform, match, stand, null, null);

        [Test]
        public void AMatchBegunAgainFromTheSavedSeatAsksWithItsQAndGivesUpASeatInAnotherRoom()
        {
            var files = new MemoryStore();
            var seat = new MatchResumeSeat
            {
                Room = "q-old", Url = "wss://wa-match.example/v1/match/q-old", Q = "savedQ", Slot = 1, Team = 0, Mode = 3,
                T = 4990000L,
            };
            seat.Ask["mode"] = 3L;
            seat.Ask["proto"] = 1L;
            seat.Ask["numbers"] = 2L;
            // the lobby's REJOIN: team_match asks for it, and it is in time
            var tm = new GDict();
            tm["resume"] = true;
            Assert.That(OnlineMatch.ResumeOf(tm, files, 5000000L), Is.Null, "no seat on disk");
            Assert.That(OnlineMatch.ResumeOf(new GDict(), files, 5000000L), Is.Null, "a new search");

            var go = new GameObject("Online match (resume test)");
            try
            {
                var m = go.AddComponent<OnlineMatch>();
                m.SeatFiles = files;
                m.UnixMs = () => 5000000L;
                var bodies = new List<GDict>();
                var answers = new List<Action<ServerReply>>();
                m.BeginResume(new MatchSearch((body, done) => { bodies.Add(body); answers.Add(done); }), new NoNet(), seat, false);
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Searching));
                Assert.That(m.Resumed, Is.SameAs(seat));
                Assert.That(m.Mode, Is.EqualTo(3));
                Assert.That(bodies[0].Get("q"), Is.EqualTo("savedQ"), "the same q: wa-api's same seat, a fresh ticket");
                Assert.That(GV.Int(bodies[0].Get("mode")), Is.EqualTo(3));

                // wa-api gives a seat in another room: the old one is gone, the new one given up
                var data = new GDict();
                data["ok"] = true;
                data["room"] = "q-new";
                data["slot"] = 0.0;
                data["team"] = 0.0;
                data["mode"] = 3.0;
                data["url"] = "wss://wa-match.example/v1/match/q-new";
                data["ticket"] = "t.t";
                answers[0](new ServerReply { Ok = true, Data = data, Err = "", Code = 200 });
                Assert.That(m.State, Is.EqualTo(OnlineMatchState.Failed));
                Assert.That(m.Err, Is.EqualTo("rejoin_gone"));
                Assert.That(files.Exists(WolfArena.Server.MatchResume.PATH), Is.False);
            }
            finally
            {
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
        public void TheOtherFightersPuppetsGoOnTheMatch()
        {
            NetarenaHooks.NewHud = _ => null;
            OnlineArenaView arena = Attach();
            var fighters = matchGo.GetComponent<OnlineFighters>();
            Assert.That(fighters, Is.Not.Null, "the other fighters' models (the capsules stay until CharacterModel is in)");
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
        public void APhoneThatJoinedInTheFightCountsAndRecordsNothing()
        {
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            var screens = (OnlineScreens)arena.Screens;
            MatchView v = Joined(arena);
            DuoRoom(v);
            tick = 900;
            Round(v, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(arena.Counted, Is.False);
            Assert.That(Matches(), Is.EqualTo(0L));
            screens.RecordLeft();
            Assert.That(game.LastResult.Count, Is.EqualTo(0), "nothing recorded");
            Assert.That(History().Count, Is.EqualTo(0));
            Assert.That(log.Lines, Has.No.Member("[LoneWolf] match left"));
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
            hud.Pick("smg");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("smg"));
            Assert.That(files.ReadText(GameState.SETTINGS_PATH), Does.Contain("\"smg\""), "save_settings");
            Assert.That(arena.PickedWeapon, Is.EqualTo("smg"), "the pick sent this PREP");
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
}
