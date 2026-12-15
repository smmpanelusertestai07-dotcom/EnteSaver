// netarena lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineEndTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// The end of an online match on the match server: the rules with no engine in them, and the match view's show of the
// room's RESULT on a session whose view hears the test (OnlineArenaViewTests' way and fakes: WELCOME, ROSTER, ROUND and
// RESULT put into its MatchView by hand, the room's tick the test's):
// - OnlineEnd.KindOf, what ended a match over for good, as OnlineEnd.cs's head lists the ends (a RESULT before
//   anything, then the player's leaving, no seat, the room's KICKs, every other end the line lost), and BanWord;
// - OnlineMatch.LineLost and TicketRefused: the socket's ends that leave the way back open, the refusals a fresh ticket
//   answers;
// - OnlineArenaView.XpFor (arena.gd _final_result, team_arena.gd's for a team) and FinOk (team_arena_net.gd fin_from's
//   checks);
// - OnlineRematch: PLAY AGAIN on a new ticket (nobody to ask, the old room left once), ModeOf's SOLO for a 1 vs 1;
// - the deciding round's band and sting with the RESULT, not with its ROUND (arena.gd _end_round: VICTORY!, DEFEAT
//   ELIMINATED by <name>, TIME UP: HIGHER HP WINS; team_arena.gd's TIME UP: YOUR TEAM HAS MORE HP), once;
// - the other side's leaving: OPPONENT LEFT / YOU WIN (the 1 vs 1's VICTORY! too, its sting only when the remote dies
//   of it: up and not in a BREAK), a forfeit win in the result; this side's leaving, the other side's before the first
//   fight (OnlineEnd's words) and a VOID say nothing here;
// - the room's numbers in the result and the tables (a row fin_from's checks refuse keeps the phone's own count), the
//   XP of the decided match;
// - INTEGRITY CHECK FAILED (_on_tampered): the match does not count (no XP, no win), its results after
//   RESULTS_DELAY_VOID_S;
// - the results opened once, with the decided result.
// Nothing here leaves the machine.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineEndTests
    {
        double now, tick;
        MatchSession session;
        OnlineArenaView arena;
        OnlineArenaViewTests.ArenaHud hud;
        OnlineArenaViewTests.PauseScreens screens;
        OnlineArenaViewTests.HeardAudio audio;
        readonly MatchRoomMessage msg = new MatchRoomMessage();

        [SetUp]
        public void AViewOnASessionThatHearsTheTest()
        {
            Services.Reset();                       // no GameState: nothing counted or saved here
            audio = new OnlineArenaViewTests.HeardAudio();
            Services.Register<IAudio>(audio);
            now = 0;
            tick = 0;
            var go = new GameObject("Online end (test)");
            session = go.AddComponent<MatchSession>();
            session.Clock = () => now;
            Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
            session.enabled = false;
            var controls = go.AddComponent<MatchControls>();
            controls.Session = session;
            arena = go.AddComponent<OnlineArenaView>();
            arena.enabled = false;
            arena.Session = session;
            arena.Controls = controls;
            arena.TickClock = () => tick;
            controls.Arena = arena;
            screens = new OnlineArenaViewTests.PauseScreens();
            arena.Screens = screens;
            hud = new OnlineArenaViewTests.ArenaHud();
            arena.BindHud(hud);
            arena.Bind();
        }

        [TearDown]
        public void NothingLeft()
        {
            if (session != null)
                UnityEngine.Object.DestroyImmediate(session.gameObject);
            foreach (EffectsRunner r in UnityEngine.Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                UnityEngine.Object.DestroyImmediate(r.gameObject);
            }
            Services.Reset();
        }

        // ------------------------------------------------------------------ the room's word, by hand

        MatchView View => session.Client.View;

        void Welcome(MatchMode mode)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)mode,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 8,
                Tick = 0, NextSeq = 0, Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100,
                Jump = 100, GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(View.OnWelcome(in w, now), Is.True);
        }

        void Roster(params (int slot, int team, string name)[] players)
        {
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            foreach ((int slot, int team, string name) in players)
                msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
                {
                    Slot = (byte)slot, Team = (byte)team, Flags = RosterFlags.Connected, Name = name, Outfit = "default",
                };
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        void Solo()
        {
            Welcome(MatchMode.Solo);
            Roster((0, 0, "WOLF"), (1, 1, "RIVAL"));
        }

        void Duo()
        {
            Welcome(MatchMode.Duo);
            Roster((0, 0, "WOLF"), (1, 0, "MATE"), (2, 1, "FOE1"), (3, 1, "FOE2"));
        }

        void Round(MatchPhase phase, int round, uint start, uint end, byte winner = MatchProtocol.None, int score0 = 0, int score1 = 0,
            uint fightStart = 0)
        {
            msg.Clear();
            msg.Type = RoomMsg.Round;
            MatchRound r = msg.Round;
            r.Phase = (byte)phase;
            r.Round = (byte)round;
            r.PhaseStart = start;
            r.PhaseEnd = end;
            r.Teams = 2;
            r.Scores[0] = (byte)score0;
            r.Scores[1] = (byte)score1;
            r.LastWinner = winner;
            r.Flags = RoundFlags.Zone;
            r.Gun = MatchProtocol.None;
            r.Picker = MatchProtocol.None;
            r.PickMask = 0;
            r.ZoneStartR = MatchQuant.ZoneR16(40);
            r.Stage2 = 90;
            r.FightStart = fightStart;
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        // round 1 from the lobby to its fight (PREP 0 .. 600, the fight from 600 for 110 s): the match counted here
        void ToRoundOnesFight()
        {
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, fightStart: 600);
            Assert.That(arena.Counted, Is.True, "round 1's fight seen from its PREP: counted");
        }

        static MatchResultPlayer Row(int slot, int team, int kills = 0, int deaths = 0, int damage = 0, int headshots = 0, byte flags = 0) =>
            new MatchResultPlayer
            {
                Slot = (byte)slot, Team = (byte)team, Kills = (byte)kills, Deaths = (byte)deaths, Damage = (ushort)damage,
                Headshots = (byte)headshots, Flags = flags,
            };

        // RESULT 0x89: the room's end of the match (MatchView.Ended: the view's TellEnded)
        void Result(byte winner, ResultReason reason, params MatchResultPlayer[] rows)
        {
            msg.Clear();
            msg.Type = RoomMsg.Result;
            msg.Result.Winner = winner;
            msg.Result.Reason = (byte)reason;
            msg.Result.Tick = (uint)tick;
            msg.Result.Count = rows.Length;
            for (int i = 0; i < rows.Length; i++)
                msg.Result.Players[i] = rows[i];
            Assert.That(View.OnMessage(msg, now), Is.True);
            Assert.That(View.HasEnded, Is.True);
        }

        static int Count(List<string> lines, string line)
        {
            int n = 0;
            foreach (string l in lines)
            {
                if (l == line)
                    n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ the rules

        [Test]
        public void KindOfSaysWhatEndedAMatchOverForGood()
        {
            const MatchSocketEnd K = MatchSocketEnd.Kicked;
            Assert.That(OnlineEnd.KindOf(false, false, true, ResultReason.RoundsWon, MatchSocketEnd.Over, MatchKick.None, true), Is.EqualTo(OnlineEndKind.Result));
            Assert.That(OnlineEnd.KindOf(false, false, true, ResultReason.OtherSideLeft, MatchSocketEnd.Over, MatchKick.None, true), Is.EqualTo(OnlineEndKind.Result));
            Assert.That(OnlineEnd.KindOf(false, false, true, ResultReason.OtherSideLeft, MatchSocketEnd.Over, MatchKick.None, false), Is.EqualTo(OnlineEndKind.OtherLeft),
                "the other side left before the first fight began here: team_arena_net.gd's OPPONENT LEFT, THE MATCH DID NOT START");
            Assert.That(OnlineEnd.KindOf(true, false, true, ResultReason.OtherSideLeft, MatchSocketEnd.Closed, MatchKick.None, false), Is.EqualTo(OnlineEndKind.Left));
            Assert.That(OnlineEnd.KindOf(false, false, true, ResultReason.Void, MatchSocketEnd.Over, MatchKick.None, true), Is.EqualTo(OnlineEndKind.CalledOff));
            Assert.That(OnlineEnd.KindOf(false, false, true, ResultReason.Void, MatchSocketEnd.Over, MatchKick.None, false), Is.EqualTo(OnlineEndKind.CalledOff));
            Assert.That(OnlineEnd.KindOf(true, false, true, ResultReason.RoundsWon, MatchSocketEnd.Closed, MatchKick.None, true), Is.EqualTo(OnlineEndKind.Result),
                "a RESULT read before anything (the results' own LOBBY leaves after it)");
            Assert.That(OnlineEnd.KindOf(true, false, false, ResultReason.RoundsWon, MatchSocketEnd.Closed, MatchKick.None, true), Is.EqualTo(OnlineEndKind.Left));
            Assert.That(OnlineEnd.KindOf(false, true, false, ResultReason.RoundsWon, MatchSocketEnd.None, MatchKick.None, false), Is.EqualTo(OnlineEndKind.NoSeat));
            Assert.That(OnlineEnd.KindOf(false, false, false, ResultReason.RoundsWon, K, MatchKick.Restarted, true), Is.EqualTo(OnlineEndKind.CalledOff),
                "KICK RESTARTED: a restart that could not resume");
            Assert.That(OnlineEnd.KindOf(false, false, false, ResultReason.RoundsWon, K, MatchKick.BadVersion, false), Is.EqualTo(OnlineEndKind.Update));
            Assert.That(OnlineEnd.KindOf(false, false, false, ResultReason.RoundsWon, K, MatchKick.BadNumbers, false), Is.EqualTo(OnlineEndKind.Update));
            foreach (MatchKick ban in new[] { MatchKick.BadMessage, MatchKick.TooBig, MatchKick.Flood, MatchKick.Impossible })
                Assert.That(OnlineEnd.KindOf(false, false, false, ResultReason.RoundsWon, K, ban, true), Is.EqualTo(OnlineEndKind.Banned), ban.ToString());
            Assert.That(OnlineEnd.KindOf(false, false, false, ResultReason.RoundsWon, K, MatchKick.RoomFull, false), Is.EqualTo(OnlineEndKind.RoomFull));
            Assert.That(OnlineEnd.KindOf(false, false, false, ResultReason.RoundsWon, K, MatchKick.RoomClosed, false), Is.EqualTo(OnlineEndKind.RoomClosed));
            Assert.That(OnlineEnd.KindOf(false, false, false, ResultReason.RoundsWon, K, MatchKick.RoomClosed, true), Is.EqualTo(OnlineEndKind.Lost),
                "a counted match's room closed on the way back: the line lost for good");
            foreach (MatchKick lost in new[] { MatchKick.Replaced, MatchKick.Left, MatchKick.Idle, MatchKick.TicketUsed, MatchKick.BadTicket })
                Assert.That(OnlineEnd.KindOf(false, false, false, ResultReason.RoundsWon, K, lost, true), Is.EqualTo(OnlineEndKind.Lost), lost.ToString());
            foreach (MatchSocketEnd end in new[] { MatchSocketEnd.Dropped, MatchSocketEnd.Restart, MatchSocketEnd.Unreachable, MatchSocketEnd.Over })
                Assert.That(OnlineEnd.KindOf(false, false, false, ResultReason.RoundsWon, end, MatchKick.None, true), Is.EqualTo(OnlineEndKind.Lost), end.ToString());
        }

        [Test]
        public void ABanningKickIsSaidByItsProtocolWord()
        {
            Assert.That(OnlineEnd.BanWord(MatchKick.BadMessage), Is.EqualTo("bad message"));
            Assert.That(OnlineEnd.BanWord(MatchKick.TooBig), Is.EqualTo("too big"));
            Assert.That(OnlineEnd.BanWord(MatchKick.Flood), Is.EqualTo("flood"));
            Assert.That(OnlineEnd.BanWord(MatchKick.Impossible), Is.EqualTo("impossible"));
            Assert.That(OnlineEnd.BanWord(MatchKick.Idle), Is.EqualTo("kick"));
        }

        [Test]
        public void TheLineIsLostOnEveryEndTheRoomHoldsTheSlotFor()
        {
            foreach (MatchSocketEnd end in new[] { MatchSocketEnd.Dropped, MatchSocketEnd.Restart, MatchSocketEnd.Unreachable, MatchSocketEnd.Over, MatchSocketEnd.Closed })
                Assert.That(OnlineMatch.LineLost(end, MatchKick.None), Is.True, end.ToString());
            Assert.That(OnlineMatch.LineLost(MatchSocketEnd.Kicked, MatchKick.Idle), Is.True, "KICK IDLE: the room heard nothing");
            Assert.That(OnlineMatch.LineLost(MatchSocketEnd.Kicked, MatchKick.NoHello), Is.True);
            foreach (MatchKick k in new[] { MatchKick.Replaced, MatchKick.Left, MatchKick.RoomClosed, MatchKick.Restarted, MatchKick.Flood, MatchKick.TicketUsed })
                Assert.That(OnlineMatch.LineLost(MatchSocketEnd.Kicked, k), Is.False, k.ToString());
            Assert.That(OnlineMatch.LineLost(MatchSocketEnd.None, MatchKick.None), Is.False);
            foreach (MatchKick k in new[] { MatchKick.BadTicket, MatchKick.TicketExpired, MatchKick.TicketUsed })
                Assert.That(OnlineMatch.TicketRefused(MatchSocketEnd.Kicked, k), Is.True, k.ToString());
            Assert.That(OnlineMatch.TicketRefused(MatchSocketEnd.Kicked, MatchKick.RoomFull), Is.False);
            Assert.That(OnlineMatch.TicketRefused(MatchSocketEnd.Dropped, MatchKick.None), Is.False);
            Assert.That(OnlineMatch.REJOIN_WINDOW_MS, Is.EqualTo(MatchProtocol.ReconnectMs), "the room's 30 s");
        }

        [Test]
        public void TheXpIsArenaGdsForTheOneVsOneAndTeamArenaGdsForATeam()
        {
            // 40, 120 a win, damage / 4 (at most 250), 8 a headshot (at most 25), 30 a kill (at most 2 x 5 - 1)
            Assert.That(OnlineArenaView.XpFor(false, true, 12, 3, 0, 0, 2000, 30), Is.EqualTo(40 + 120 + 250 + 25 * 8 + 9 * 30));
            Assert.That(OnlineArenaView.XpFor(false, false, 2, 3, 5, 5, 103, 1), Is.EqualTo(40 + 25 + 8 + 2 * 30), "no knocks nor revives in a 1 vs 1");
            // a team's: 30 a kill (at most 4 a round played), 15 a knock, 20 a revive
            Assert.That(OnlineArenaView.XpFor(true, false, 10, 2, 3, 2, 100, 1), Is.EqualTo(40 + 25 + 8 + 8 * 30 + 3 * 15 + 2 * 20));
            Assert.That(OnlineArenaView.XpFor(true, true, 3, 1, 0, 0, 412, 2), Is.EqualTo(40 + 120 + 103 + 16 + 90));
        }

        [Test]
        public void FinFromsChecksRefuseNumbersNoMatchCanHave()
        {
            Assert.That(OnlineArenaView.FinOk(0, 0, 0, 0, 0, 0, 0, 0), Is.True);
            Assert.That(OnlineArenaView.FinOk(72, 72, 72, 100000, 50, 100, 60, 9), Is.True, "8 a round of the longest match, 9 deaths");
            Assert.That(OnlineArenaView.FinOk(73, 0, 0, 0, 0, 0, 0, 0), Is.False);
            Assert.That(OnlineArenaView.FinOk(0, 73, 0, 0, 0, 0, 0, 0), Is.False);
            Assert.That(OnlineArenaView.FinOk(0, 0, 73, 0, 0, 0, 0, 0), Is.False);
            Assert.That(OnlineArenaView.FinOk(0, 0, 0, 0, 0, 0, 0, 10), Is.False, "deaths: at most MAX_ROUNDS");
            Assert.That(OnlineArenaView.FinOk(0, 0, 0, 0, 0, 4, 5, 0), Is.False, "hits within shots");
            Assert.That(OnlineArenaView.FinOk(0, 0, 0, 100001, 0, 0, 0, 0), Is.False);
            Assert.That(OnlineArenaView.FinOk(-1, 0, 0, 0, 0, 0, 0, 0), Is.False);
        }

        [Test]
        public void PlayAgainOnTheServerAsksNobodyAndLeavesTheOldRoomOnce()
        {
            var r = new OnlineRematch(null);
            Assert.That(r.Hosted(), Is.True);
            Assert.That(r.AskRematch(true), Is.False, "nobody to tell");
            Assert.That(r.RematchWanted, Is.False);
            Assert.That(r.RematchTheyTake, Is.True);
            Assert.That(r.Together, Is.False, "TODO(matchmake): no group search yet");
            Action asked = () => Assert.Fail("nobody asks for a rematch on the server");
            r.RematchAsked += asked;
            r.RematchAsked -= asked;
            Assert.That(r.SessionLeft, Is.False);
            r.LeaveSession();
            r.LeaveSession();
            Assert.That(r.SessionLeft, Is.True);
            Assert.That(OnlineRematch.ModeOf(new GDict { { "size", 1L }, { "online", true } }), Is.EqualTo((int)MatchMode.Solo), "a 1 vs 1: SOLO");
            Assert.That(OnlineRematch.ModeOf(new GDict { { "size", 2L } }), Is.EqualTo((int)MatchMode.Duo));
            Assert.That(OnlineRematch.ModeOf(new GDict { { "size", 4L } }), Is.EqualTo((int)MatchMode.Squad));
            Assert.That(OnlineRematch.ModeOf(null), Is.EqualTo((int)MatchMode.Duo));
        }

        // ------------------------------------------------------------------ the RESULT's show

        [Test]
        public void TheDecidingRoundsBandAndStingComeWithTheResultOnce()
        {
            Solo();
            ToRoundOnesFight();
            tick = 900;
            Round(MatchPhase.End, 1, 900, 1500, winner: 0, score0: 5, fightStart: 600);
            Assert.That(audio.Calls, Has.No.Member("Play victory_sting 0"), "the END's ROUND: the RESULT decides the band and the sting");
            Assert.That(hud.MatchOver, Is.True, "the HUD lets go at the END");
            Result(0, ResultReason.RoundsWon, Row(0, 0, kills: 5), Row(1, 1, deaths: 5));
            Assert.That(hud.Words, Has.Member("ShowResult VICTORY!|5  -  0"), "_show_match_end");
            Assert.That(Count(audio.Calls, "Play victory_sting 0"), Is.EqualTo(1));
            int words = hud.Words.Count;
            arena.TellEnded(in View.End);
            Assert.That(hud.Words.Count, Is.EqualTo(words), "once");
            Assert.That(Count(audio.Calls, "Play victory_sting 0"), Is.EqualTo(1));
        }

        [Test]
        public void ThePlayerDownInTheDecidingRoundIsDefeatEliminatedByTheOpponent()
        {
            Solo();
            ToRoundOnesFight();
            arena.TellDown(new MatchDown { Victim = 0, By = 1, Weapon = 5, Flags = DownFlags.Out });
            tick = 900;
            Round(MatchPhase.End, 1, 900, 1500, winner: 1, score1: 5, fightStart: 600);
            Result(1, ResultReason.RoundsWon, Row(0, 0, deaths: 5), Row(1, 1, kills: 5));
            Assert.That(hud.Words, Has.Member("ShowResult DEFEAT|ELIMINATED by RIVAL    0  -  5"), "arena.gd _end_round with _how_down");
            Assert.That(Count(audio.Calls, "Play defeat_sting 0"), Is.EqualTo(1));
            GDict r = arena.FinalResult();
            Assert.That(r.Get("won"), Is.EqualTo(false));
            Assert.That(r.Get("opponent_left"), Is.EqualTo(false));
        }

        [Test]
        public void AFightRunOutOfTimeIsTimeUpWithWhoHasMoreHp()
        {
            Solo();
            ToRoundOnesFight();
            tick = 600 + 110 * 60;
            Round(MatchPhase.End, 1, 600 + 110 * 60, 600 + 120 * 60, winner: 0, score0: 5, score1: 4, fightStart: 600);
            Result(0, ResultReason.RoundsWon);
            Assert.That(hud.Words, Has.Member("ShowResult TIME UP|HIGHER HP WINS: WOLF    5  -  4"), "arena.gd's TIME UP: both still up");
        }

        [Test]
        public void ATeamsFightRunOutOfTimeSaysWhichTeamHasMoreHp()
        {
            Duo();
            ToRoundOnesFight();
            tick = 600 + 110 * 60;
            Round(MatchPhase.End, 1, 600 + 110 * 60, 600 + 120 * 60, winner: 0, score0: 1, fightStart: 600);
            Result(0, ResultReason.RoundsWon);
            Assert.That(hud.Words, Has.Member("ShowResult TIME UP|YOUR TEAM HAS MORE HP    1  -  0"), "team_arena.gd's TIME UP");
            Assert.That(Count(audio.Calls, "Play victory_sting 0"), Is.EqualTo(1));
        }

        [Test]
        public void TheOtherSideLeavingIsAForfeitWinOpponentLeftYouWin()
        {
            Solo();
            ToRoundOnesFight();
            Result(0, ResultReason.OtherSideLeft, Row(0, 0), Row(1, 1, flags: ResultFlags.Left));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|YOU WIN"), "arena.gd _on_net_ended's forfeit");
            Assert.That(hud.Words, Has.Member("ShowResult VICTORY!|0  -  0"), "the 1 vs 1's remote dies of it: _end_round's VICTORY!");
            Assert.That(Count(audio.Calls, "Play victory_sting 0"), Is.EqualTo(1));
            GDict r = arena.FinalResult();
            Assert.That(r.Get("won"), Is.EqualTo(true));
            Assert.That(r.Get("opponent_left"), Is.EqualTo(true), "a forfeit win (HISTORY: VICTORY, OPPONENT LEFT)");
            Assert.That(r.Get("mode_id"), Is.EqualTo("lonewolf"), "a SOLO room is the 1 vs 1's mode");
        }

        [Test]
        public void AForfeitPlaysItsStingOnlyWhenTheRemoteDiesOfIt()
        {
            // arena.gd _on_net_ended: the remote up and out of a BREAK dies of it (_end_round(player): the sting); in a
            // BREAK, or down already, _end_round(null): VICTORY! with no sting. The room's END ROUND comes first.
            Solo();
            ToRoundOnesFight();
            tick = 1200;
            Round(MatchPhase.Break, 1, 1200, 1500, winner: 0, score0: 1, fightStart: 600);
            Assert.That(Count(audio.Calls, "Play victory_sting 0"), Is.EqualTo(1), "round 1's own");
            Round(MatchPhase.End, 1, 1300, 1900, winner: 0, score0: 1, fightStart: 600);
            Result(0, ResultReason.OtherSideLeft, Row(0, 0), Row(1, 1, flags: ResultFlags.Left));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|YOU WIN"));
            Assert.That(hud.Words, Has.Member("ShowResult VICTORY!|1  -  0"));
            Assert.That(Count(audio.Calls, "Play victory_sting 0"), Is.EqualTo(1), "in a BREAK: none for the forfeit");

            NothingLeft();
            AViewOnASessionThatHearsTheTest();
            Solo();
            ToRoundOnesFight();
            tick = 900;
            arena.TellDown(new MatchDown { Victim = 1, By = 0, Weapon = 0, Flags = DownFlags.Out, Mine = true });
            Round(MatchPhase.End, 1, 900, 1500, fightStart: 600);
            Result(0, ResultReason.OtherSideLeft, Row(0, 0, kills: 1), Row(1, 1, deaths: 1, flags: ResultFlags.Left));
            Assert.That(hud.Words, Has.Member("ShowResult VICTORY!|0  -  0"));
            Assert.That(Count(audio.Calls, "Play victory_sting 0"), Is.EqualTo(0), "the remote down already: no sting");
            Assert.That(arena.FinalResult().Get("opponent_left"), Is.EqualTo(true));

            NothingLeft();
            AViewOnASessionThatHearsTheTest();
            Solo();
            ToRoundOnesFight();
            tick = 1200;
            Round(MatchPhase.Break, 1, 1200, 1500, winner: 0, score0: 1, fightStart: 600);
            tick = 1500;
            Round(MatchPhase.Prep, 2, 1500, 2100, winner: 0, score0: 1);
            Round(MatchPhase.End, 2, 1600, 2200, winner: 0, score0: 1);
            Result(0, ResultReason.OtherSideLeft, Row(0, 0), Row(1, 1, flags: ResultFlags.Left));
            Assert.That(Count(audio.Calls, "Play victory_sting 0"), Is.EqualTo(2), "up in the next PREP: the remote dies of it");
        }

        [Test]
        public void TheOtherSideLeavingBeforeTheFirstFightSaysNothingHereAndWinsNothing()
        {
            Solo();
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 900);
            tick = 300;
            Assert.That(arena.Counted, Is.False, "round 1's PREP: not counted yet");
            int words = hud.Words.Count;
            Result(0, ResultReason.OtherSideLeft, Row(0, 0), Row(1, 1, flags: ResultFlags.Left));
            Assert.That(hud.Words.Count, Is.EqualTo(words), "OPPONENT LEFT / THE MATCH DID NOT START is OnlineEnd's");
            Assert.That(Count(audio.Calls, "Play victory_sting 0"), Is.EqualTo(0));
            GDict r = arena.FinalResult();
            Assert.That(r.Get("opponent_left"), Is.EqualTo(false), "no forfeit win: the match never began here");
            Assert.That(r.Get("xp"), Is.EqualTo(0L));
            Assert.That(arena.OtherSideName, Is.EqualTo("RIVAL"), "team_arena_net.gd's who: the opponent");
        }

        [Test]
        public void ATeamsForfeitWinSaysOpponentLeftAndThisSidesLeavingSaysNothing()
        {
            Duo();
            ToRoundOnesFight();
            Result(0, ResultReason.OtherSideLeft, Row(0, 0), Row(1, 0), Row(2, 1, flags: ResultFlags.Left), Row(3, 1, flags: ResultFlags.Left));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|YOU WIN"));
            Assert.That(hud.Words.Exists(w => w.StartsWith("ShowResult ", StringComparison.Ordinal)), Is.False, "no 1 vs 1 band in a team match");

            NothingLeft();
            AViewOnASessionThatHearsTheTest();
            Duo();
            ToRoundOnesFight();
            Result(1, ResultReason.OtherSideLeft, Row(0, 0, flags: ResultFlags.Left), Row(1, 0, flags: ResultFlags.Left));
            Assert.That(hud.Words.Exists(w => w.Contains("OPPONENT LEFT") || w.StartsWith("ShowResult ", StringComparison.Ordinal)), Is.False,
                "this side left: nothing to show it");
            Assert.That(arena.FinalResult().Get("opponent_left"), Is.EqualTo(false));
        }

        [Test]
        public void AVoidSaysNothingHereAndDecidesNothing()
        {
            Solo();
            ToRoundOnesFight();
            int words = hud.Words.Count;
            tick = 900;
            Round(MatchPhase.Void, 1, 900, 0, fightStart: 600);
            Result(MatchProtocol.None, ResultReason.Void);
            Assert.That(hud.Words.Count, Is.EqualTo(words), "MATCH CALLED OFF is OnlineEnd's");
            Assert.That(hud.MatchOver, Is.True);
            GDict r = arena.FinalResult();
            Assert.That(r.Get("won"), Is.EqualTo(false));
            Assert.That(r.Get("draw"), Is.EqualTo(false), "a VOID is no DRAW");
        }

        [Test]
        public void TheRoomsNumbersGoIntoTheResultAndTheTables()
        {
            Duo();
            ToRoundOnesFight();
            Result(0, ResultReason.RoundsWon,
                Row(0, 0, kills: 3, deaths: 1, damage: 412, headshots: 2),
                Row(1, 0, kills: 1, deaths: 99, damage: 90),                    // deaths over MAX_ROUNDS: fin_from refuses it
                Row(2, 1, kills: 1, deaths: 2, damage: 150, flags: ResultFlags.Left),
                Row(3, 1, deaths: 1));
            GDict mine = arena.MatchResult(false, 0L, 0L);
            Assert.That(mine.Get("kills"), Is.EqualTo(3L), "the room's");
            Assert.That(mine.Get("deaths"), Is.EqualTo(1L));
            Assert.That(mine.Get("damage"), Is.EqualTo(412L));
            Assert.That(mine.Get("headshots"), Is.EqualTo(2L));
            var bySlot = new Dictionary<long, GDict>();
            foreach (GDict row in arena.ScoreboardRows())
                bySlot[GV.Int(row.Get("slot"))] = row;
            Assert.That(bySlot[2].Get("status"), Is.EqualTo("left"), "RESULT's left flag");
            Assert.That(bySlot[2].Get("kills"), Is.EqualTo(1L));
            Assert.That(bySlot[2].Get("damage"), Is.EqualTo(150L), "everyone's damage once the room's numbers are in");
            Assert.That(bySlot[1].Get("deaths"), Is.EqualTo(0L), "a row fin_from refuses: the phone's own count");
            Assert.That(bySlot[1].Get("damage"), Is.EqualTo(0L));
            GDict r = arena.FinalResult();
            Assert.That(r.Get("won"), Is.EqualTo(true));
            Assert.That(r.Get("xp"), Is.EqualTo(OnlineArenaView.XpFor(true, true, 3, 1, 0, 0, 412, 2)));
            Assert.That(arena.ResultShown, Is.True);
        }

        [Test]
        public void IntegrityCheckFailedMakesTheMatchCountForNothing()
        {
            Solo();
            ToRoundOnesFight();
            Assert.That(arena.ResultsDelay(), Is.EqualTo(2.5 + 1.6).Within(1e-9),
                "results_delay: RoundRules.results_at of a band not won (MATCH_BAND_AT + RESULTS_LOSS_AFTER)");
            arena.Invalidate("flood");
            Assert.That(hud.Words, Has.Member("ShowCenter INTEGRITY CHECK FAILED|this match will not count (flood)"));
            Assert.That(arena.Invalid, Is.True);
            Assert.That(arena.ResultsDelay(), Is.EqualTo(Arena.RESULTS_DELAY_VOID_S));
            GDict r = arena.FinalResult();
            Assert.That(r.Get("invalid"), Is.EqualTo(true));
            Assert.That(r.Get("xp"), Is.EqualTo(0L), "no XP for a match that does not count");
            Assert.That(r.Get("won"), Is.EqualTo(false));
        }

        [Test]
        public void TheResultsOpenOnceWithTheDecidedResult()
        {
            Solo();
            ToRoundOnesFight();
            Result(0, ResultReason.RoundsWon, Row(0, 0, kills: 5, damage: 800));
            Assert.That(arena.ResultsOpen, Is.False);
            arena.ShowResults();
            arena.ShowResults();
            Assert.That(screens.Results.Count, Is.EqualTo(1), "_show_results once");
            Assert.That(arena.ResultsOpen, Is.True);
            GDict r = screens.Results[0];
            Assert.That(r, Is.SameAs(arena.Result));
            Assert.That(r.Get("won"), Is.EqualTo(true));
            Assert.That(r.Get("kills"), Is.EqualTo(5L));
            Assert.That(r.Get("damage"), Is.EqualTo(800L));
            Assert.That(GV.Int(r.Get("xp")), Is.GreaterThan(0L));
            arena.RecordLeft();
            Assert.That(arena.Result, Is.SameAs(r), "QUIT afterwards records nothing more");
        }
    }
}
