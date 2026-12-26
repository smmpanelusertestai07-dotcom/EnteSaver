using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The round's flow of arena.gd (offline): the time-out (the higher HP wins, level within half a point is a draw), the
    /// elimination, the round's end (score, break or the match's end, the HUD's calls), the break and the next round, the
    /// match's end and its results (the delay, the result as the profile records it), QUIT MATCH's record (LEFT), the
    /// scoreboard rows and the pause. The fighters' HP, stats and last hit are the combat lane's: a fake IMatchCombat.
    /// </summary>
    public class ArenaRoundTests
    {
        GameObject parent;
        Camera camera;
        MatchAudio audio;
        MatchLog log;
        GameState game;
        MatchHud hud;
        FakeCombat combat;
        FakeScreens screens;
        float scale3D;
        readonly List<Arena> arenas = new List<Arena>();

        sealed class FakeCombat : IMatchCombat
        {
            public float PlayerHp = 200f, BotHp = 200f;
            public string LastHit = "gun";
            public readonly MatchStats PlayerStats = new MatchStats(), BotStats = new MatchStats();
            public double Taken;
            public int Victories;
            public string InHand;                      // the weapon in hand when not the gun (fists, sidearm)
            public readonly List<string> RoundOver = new List<string>();

            public float Hp(IFighterView f) => f.IsPlayer ? PlayerHp : BotHp;
            public float HpMax(IFighterView f) => 200f;
            public MatchStats Stats(IFighterView f) => f.IsPlayer ? PlayerStats : BotStats;
            public string LastHitCause(IFighterView f) => LastHit;
            public string GunName(IFighterView f) => f.IsPlayer ? "M4" : "AK";
            public string GunId(IFighterView f) => f.IsPlayer ? "m4" : "ak";
            public string GunIcon(IFighterView f) => "icon_" + GunId(f);
            public string WeaponName(IFighterView f) => InHand != null ? "FISTS" : GunName(f);
            public string WeaponId(IFighterView f) => InHand ?? GunId(f);
            public string WeaponIcon(IFighterView f) => "icon_" + WeaponId(f);
            public void SetRoundOver(IFighterView f, bool over) => RoundOver.Add((f.IsPlayer ? "player " : "bot ") + over);
            public double RoundTaken(IFighterView victim, IFighterView by) => Taken;
            public void PlayVictory(IFighterView f) => Victories++;
        }

        sealed class FakeScreens : IMatchScreens
        {
            public readonly List<string> Calls = new List<string>();
            public GDict Shown;
            public Action Closed;
            public bool PauseOpen { get; private set; }

            public void ShowResults(GDict result, Arena arena)
            {
                Shown = result;
                Calls.Add("ShowResults");
            }

            public void OpenPause(Arena arena, Action closed)
            {
                PauseOpen = true;
                Closed = closed;
                Calls.Add("OpenPause");
            }

            public void ClosePause()
            {
                Calls.Add("ClosePause");
                if (!PauseOpen) return;
                PauseOpen = false;
                Closed?.Invoke();
            }

            public void Back() => Calls.Add("Back");
            public void AppPaused() => Calls.Add("AppPaused");
        }

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            audio = new MatchAudio();
            log = new MatchLog();
            game = new GameState(new EmptyFiles(), null, null, log);
            game.LoadAll();             // (a running game's settings: the prep's pick saves last_pick)
            Services.Register<IAudio>(audio);
            Services.Register(game);
            hud = new MatchHud();
            combat = new FakeCombat();
            screens = new FakeScreens();
            parent = new GameObject("ArenaRoundTests");
            camera = new GameObject("ArenaRoundTests camera", typeof(Camera)).GetComponent<Camera>();
            Time.timeScale = 1f;
        }

        [TearDown]
        public void RemoveTheScene()
        {
            Time.timeScale = 1f;
            foreach (Arena a in arenas)
            {
                if (a.Map is IDisposable map)
                    map.Dispose();
                a.ZoneWall?.Dispose();
            }
            arenas.Clear();
            foreach (var r in parent.GetComponentsInChildren<Renderer>(true))
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            NavMesh.RemoveAllNavMeshData();
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;
        }

        System.Collections.IList History => (System.Collections.IList)game.Profile["history"];

        Arena NewArena(bool practice = false)
        {
            var a = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, practice);
            a.Combat = combat;
            a.Screens = screens;
            arenas.Add(a);
            return a;
        }

        // The arena into round 1's fight.
        Arena Fighting(bool practice = false)
        {
            var a = NewArena(practice);
            a.PrepLeft = 0.5 * FighterMotion.Dt;
            a.Tick(FighterMotion.Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight));
            hud.Calls.Clear();
            log.Lines.Clear();
            return a;
        }

        [Test]
        public void QuitInTheLastMomentOfThePrepCountsNothing()
        {
            Arena a = NewArena();
            a.PrepLeft = 0.1;
            a.RecordLeft();
            a.HoldForLeave();
            TickFor(a, 1.0);                // (the lobby loads)
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep), "no fight begins behind the page");
            Assert.That(a.Counted, Is.False);
            Assert.That(GV.Int(game.Profile.Get("matches", 0L)), Is.EqualTo(0L), "nothing counted, as the page said");
        }

        static void TickFor(Arena a, double seconds)
        {
            int n = (int)Math.Ceiling(seconds / FighterMotion.Dt);
            for (int i = 0; i < n; i++)
                a.Tick(FighterMotion.Dt);
        }

        // One round the player wins by the time-out, through its break into the next prep.
        static void WinRoundByTimeout(Arena a, bool intoNextRound)
        {
            a.Timeout(150.0, 100.0);
            if (intoNextRound)
            {
                TickFor(a, Arena.BREAK_TIME + 0.1);
                a.PrepLeft = 0.5 * FighterMotion.Dt;
                a.Tick(FighterMotion.Dt);
            }
        }

        [Test]
        public void TheTimeOutGivesTheRoundToTheHigherHp()
        {
            var a = Fighting();
            a.Timeout(150.0, 100.0);
            Assert.That(a.ScorePlayer, Is.EqualTo(1));
            Assert.That(a.ScoreBot, Is.Zero);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] time up", "[LoneWolf] round over" }));
            Assert.That(hud.Calls, Is.EqualTo(new[] { "MatchOver true", "ReleaseAll", "ShowBreak ROUND WON|1|0|1|2|" + a.MapName + "|" }));
            Assert.That(a.Player.Frozen && a.Bot.Frozen, Is.True, "_freeze_all");
            TickFor(a, 0.6);
            Assert.That(audio.Calls.Last(), Is.EqualTo("Play round_won -2.5"), "a round's own sound: the sting is the match's");
        }

        [Test]
        public void ALowerHpLosesTheRoundAndHpWithinHalfAPointIsADraw()
        {
            var a = Fighting();
            a.Timeout(100.0, 100.5);
            Assert.That(a.ScoreBot, Is.EqualTo(1));
            Assert.That(hud.Calls.Last(), Is.EqualTo("ShowBreak ROUND LOST|0|1|-1|2|" + a.MapName + "|"));
            TickFor(a, 0.6);
            Assert.That(audio.Calls.Last(), Is.EqualTo("Play round_lost -2.5"));
            var b = Fighting();
            hud.Calls.Clear();
            b.Timeout(100.0, 100.4);
            Assert.That(b.ScorePlayer + b.ScoreBot, Is.Zero, "a draw scores nobody");
            Assert.That(hud.Calls.Last(), Is.EqualTo("ShowBreak DRAW|0|0|0|2|" + b.MapName + "|"));
        }

        [Test]
        public void TheTimeOutReadsTheFightersHpAndIsNothingOutsideTheFight()
        {
            var a = NewArena();
            a.Timeout(150.0, 100.0);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep), "_timeout: only in a fight");
            Assert.That(a.ScorePlayer, Is.Zero);
            var b = Fighting();
            combat.PlayerHp = 20f;
            combat.BotHp = 90f;
            b.Timeout();
            Assert.That(b.ScoreBot, Is.EqualTo(1), "the fighters' own HP");
        }

        [Test]
        public void TheClockRunningOutEndsTheRound()
        {
            var a = Fighting();
            // (the zone's damage never takes the fighters down before the time-out: the fake's HP decide the round)
            a.Player.EndlessHp = true;
            a.Bot.EndlessHp = true;
            combat.PlayerHp = 120f;
            combat.BotHp = 80f;
            TickFor(a, a.RoundTime() + 0.2);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(a.ScorePlayer, Is.EqualTo(1));
        }

        [Test]
        public void AnEliminationGivesTheRoundToTheKillerWithTheKillFeedsLine()
        {
            var a = Fighting();
            combat.Taken = 61.6;
            a.OnFighterDied(a.Player, a.Bot, true);
            Assert.That(a.ScoreBot, Is.EqualTo(1));
            Assert.That(a.Deaths, Is.EqualTo(1));
            Assert.That(a.EliminatedBy["cause"], Is.EqualTo("gun"));
            Assert.That(a.EliminatedBy["name"], Is.EqualTo(a.Bot.DisplayName));
            Assert.That(a.EliminatedBy["gun"], Is.EqualTo("AK"));
            Assert.That(a.EliminatedBy["gun_id"], Is.EqualTo("ak"));
            Assert.That(a.EliminatedBy["damage"], Is.EqualTo(62L));
            Assert.That(hud.Calls[0], Is.EqualTo("AddKillFeed " + a.Bot.DisplayName + "|" + a.Player.DisplayName + "|"));
            Assert.That(log.Lines[0], Is.EqualTo("[LoneWolf] player eliminated"));
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            a.OnFighterDied(a.Bot, a.Player, false);       // a second death in the break: the feed only
            Assert.That(a.ScorePlayer, Is.Zero);
            Assert.That(a.ScoreBot, Is.EqualTo(1));
        }

        [Test]
        public void TheKillFeedAndEliminatedByNameTheWeaponInHandNotTheGun()
        {
            var a = Fighting();
            combat.InHand = "fists";
            a.OnFighterDied(a.Player, a.Bot, false);
            Assert.That(hud.Feed[0], Is.EqualTo(a.Bot.DisplayName + "|FISTS|icon_fists"), "arena.gd add_kill_feed: weapon()");
            Assert.That(a.EliminatedBy["gun"], Is.EqualTo("FISTS"));
            Assert.That(a.EliminatedBy["gun_id"], Is.EqualTo("fists"));
            Assert.That(a.ScoreboardRows()[1]["weapon"], Is.EqualTo("AK"), "the scoreboard keeps gun()");
        }

        [Test]
        public void ADecidedRoundHoldsFireUntilTheNextRound()
        {
            var a = Fighting();
            combat.RoundOver.Clear();
            a.Timeout(150.0, 100.0);
            Assert.That(combat.RoundOver, Is.EqualTo(new[] { "player True", "bot True" }), "_freeze_all: round_over");
            combat.RoundOver.Clear();
            TickFor(a, Arena.BREAK_TIME + 0.1);
            Assert.That(combat.RoundOver, Is.EqualTo(new[] { "player False", "bot False" }), "the next round clears it");
        }

        [Test]
        public void DamageTakenTruncatesLikeGodotsInt()
        {
            var a = Fighting();
            for (int r = 1; r < a.RoundsToWin; r++)
                WinRoundByTimeout(a, true);
            combat.PlayerStats.Taken = 49.6;
            a.OnFighterDied(a.Bot, a.Player, false);
            TickFor(a, RoundRules.RESULTS_WIN_AT + 0.5);
            Assert.That(screens.Shown["taken"], Is.EqualTo(49L), "int(st.taken), not roundi");
        }

        [Test]
        public void TheKillersBannerAndTheOutBanners()
        {
            var a = Fighting();
            a.OnFighterDied(a.Bot, a.Player, true);
            Assert.That(hud.Calls, Does.Contain("KillBanner " + a.Bot.DisplayName + "|head"));
            Assert.That(a.ScorePlayer, Is.EqualTo(1));
            var b = Fighting();
            hud.Calls.Clear();
            combat.LastHit = "zone";
            b.OnFighterDied(b.Bot, null, false);
            Assert.That(b.ScorePlayer, Is.EqualTo(1), "the survivor wins");
            Assert.That(hud.Calls[0], Is.EqualTo("AddKillFeed " + b.Bot.DisplayName + "||ELIMINATED"));
        }

        [Test]
        public void HowTheyWentDownIsWorded()
        {
            var a = NewArena();
            Assert.That(a.DeathCause(a.Player, a.Bot), Is.EqualTo("gun"));
            Assert.That(a.HowDown(a.Player, a.Bot), Is.EqualTo("by " + a.Bot.DisplayName));
            combat.LastHit = "frag";
            Assert.That(a.DeathCause(a.Player, a.Bot), Is.EqualTo("frag"));
            combat.LastHit = "zone";
            Assert.That(a.HowDown(a.Player, null), Is.EqualTo("in the flood"));
            combat.LastHit = "fall";
            Assert.That(a.HowDown(a.Player, null), Is.EqualTo("in a fall"));
            combat.LastHit = "self";
            Assert.That(a.HowDown(a.Player, a.Player), Is.EqualTo("by your own frag"));
            combat.LastHit = "";
            Assert.That(a.DeathCause(a.Player, a.Player), Is.EqualTo("self"));
            Assert.That(a.DeathCause(a.Player, null), Is.EqualTo("zone"));
        }

        [Test]
        public void TheBreakEndsInTheNextRoundsPrep()
        {
            var a = Fighting();
            WinRoundByTimeout(a, false);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            a.Player.transform.localPosition += new Vector3(5f, 0f, 0f);
            TickFor(a, Arena.BREAK_TIME - 0.5);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break), "the break lasts BREAK_TIME");
            hud.Calls.Clear();
            log.Lines.Clear();
            TickFor(a, 1.0);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(a.RoundIndex, Is.EqualTo(2));
            Assert.That(a.PrepLeft, Is.EqualTo(Arena.PREP_SHORT).Within(0.5), "the second round of a pick: the short prep");
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] round 2" }), "(\"prep started\" is marked once a run)");
            Assert.That(hud.Calls, Is.EqualTo(new[] { "MatchOver false" }));
            Assert.That(a.Player.Frozen, Is.False, "the player is free in the prep");
            Assert.That(a.Bot.Frozen, Is.True);
            Assert.That((a.Player.transform.localPosition - a.Map.SpawnA).magnitude, Is.LessThan(0.01f), "both back at their spawns");
            Assert.That(a.ScorePlayer, Is.EqualTo(1), "the score carries over");
        }

        [Test]
        public void TheBreakRunsToTheNextRoundsBandAndThePicksRoundsGetTheLongPrep()
        {
            var a = Fighting();
            WinRoundByTimeout(a, true);
            Assert.That(a.RoundIndex, Is.EqualTo(2));
            a.Timeout(150.0, 100.0);
            TickFor(a, Arena.BREAK_TIME + 0.05);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(a.RoundIndex, Is.EqualTo(3));
            Assert.That(a.PrepLeft, Is.EqualTo(Arena.PREP_TIME).Within(1.0), "round 3 opens the next pick pair");
        }

        [Test]
        public void TheMatchEndsWhenARoundGoalIsReached()
        {
            var a = Fighting();
            for (int r = 1; r < a.RoundsToWin; r++)
            {
                WinRoundByTimeout(a, true);
                Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight));
            }
            hud.Calls.Clear();
            log.Lines.Clear();
            combat.Victories = 0;
            a.Timeout(150.0, 100.0);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End));
            Assert.That(a.ScorePlayer, Is.EqualTo(a.RoundsToWin));
            Assert.That(a.Draw, Is.False);
            Assert.That(a.Winner, Is.SameAs(a.Player));
            Assert.That(combat.Victories, Is.EqualTo(1), "player.model.play_victory()");
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] match over: won" }), "(\"time up\" is marked once a run)");
            Assert.That(hud.Calls.Last(), Is.EqualTo("ShowResult TIME UP|HIGHER HP WINS: " + a.Player.DisplayName + "    5  -  0|0"));
        }

        [Test]
        public void ARoundWonByAKillEndsTheMatchWithVictory()
        {
            var a = Fighting();
            for (int r = 1; r < a.RoundsToWin; r++)
                WinRoundByTimeout(a, true);
            hud.Calls.Clear();
            a.OnFighterDied(a.Bot, a.Player, false);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End));
            Assert.That(hud.Calls, Does.Contain("ShowResult VICTORY!|5  -  0|-1"));
            Assert.That(hud.Calls, Does.Contain("KillBanner " + a.Bot.DisplayName + "|body"));
        }

        [Test]
        public void ALostMatchSaysDefeatAndADrawedOneDraw()
        {
            var a = Fighting();
            for (int r = 1; r < a.RoundsToWin; r++)
            {
                a.Timeout(10.0, 100.0);
                TickFor(a, Arena.BREAK_TIME + 0.1);
                a.PrepLeft = 0.5 * FighterMotion.Dt;
                a.Tick(FighterMotion.Dt);
            }
            hud.Calls.Clear();
            a.OnFighterDied(a.Player, a.Bot, false);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End));
            Assert.That(a.Winner, Is.SameAs(a.Bot));
            Assert.That(log.Lines.Last(), Is.EqualTo("[LoneWolf] match over: lost"));
        }

        [Test]
        public void RoundsThatKeepEndingInDrawsEndTheMatchAtTheLastRound()
        {
            var a = Fighting();
            for (int r = 1; r < Arena.MAX_ROUNDS; r++)
            {
                a.Timeout(100.0, 100.0);
                Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break), "round " + r);
                TickFor(a, Arena.BREAK_TIME + 0.1);
                a.PrepLeft = 0.5 * FighterMotion.Dt;
                a.Tick(FighterMotion.Dt);
            }
            Assert.That(a.RoundIndex, Is.EqualTo(Arena.MAX_ROUNDS));
            hud.Calls.Clear();
            a.Timeout(100.0, 100.0);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End));
            Assert.That(a.Draw, Is.True);
            Assert.That(a.Winner, Is.Null);
            Assert.That(log.Lines.Last(), Is.EqualTo("[LoneWolf] match over: draw"));
            Assert.That(hud.Calls.Last(), Is.EqualTo("ShowResult TIME UP|DRAW    0  -  0|0"));
        }

        [Test]
        public void TheDummyMatchEndsAtOnce()
        {
            var a = Fighting(true);
            a.EndRound(a.Player);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End), "practice is decided with its first round");
        }

        [Test]
        public void TheResultsOpenAfterTheDelayAndTheMatchIsRecordedOnce()
        {
            var a = Fighting();
            for (int r = 1; r < a.RoundsToWin; r++)
                WinRoundByTimeout(a, true);
            combat.PlayerStats.Kills = 5;
            combat.PlayerStats.Damage = 1000.4;
            combat.PlayerStats.Headshots = 2;
            combat.PlayerStats.Shots = 40;
            combat.PlayerStats.Hits = 10;
            combat.PlayerStats.Taken = 120.0;
            combat.PlayerHp = 77.6f;
            a.OnFighterDied(a.Bot, a.Player, false);
            hud.Won = true;
            Assert.That(a.ResultsDelay(), Is.EqualTo(RoundRules.RESULTS_WIN_AT), "a win: after its VICTORY! sequence");
            TickFor(a, RoundRules.RESULTS_WIN_AT - 0.1);
            Assert.That(screens.Calls, Does.Not.Contain("ShowResults"));
            Assert.That(History.Count, Is.Zero);
            TickFor(a, 0.3);
            Assert.That(screens.Calls.Count(c => c == "ShowResults"), Is.EqualTo(1));
            TickFor(a, 1.0);
            Assert.That(screens.Calls.Count(c => c == "ShowResults"), Is.EqualTo(1), "once");
            Assert.That(log.Lines.Last(), Is.EqualTo("[LoneWolf] results shown"));
            GDict r1 = screens.Shown;
            Assert.That(r1["won"], Is.EqualTo(true));
            Assert.That(r1["draw"], Is.EqualTo(false));
            Assert.That(r1["kills"], Is.EqualTo(5L));
            Assert.That(r1["damage"], Is.EqualTo(1000L));
            Assert.That(r1["headshots"], Is.EqualTo(2L));
            Assert.That((double)r1["accuracy"], Is.EqualTo(25.0));
            Assert.That(r1["xp"], Is.EqualTo(40L + 120L + 5L * 30L + 250L + 2L * 8L));
            Assert.That(r1["enemy"], Is.EqualTo(a.Bot.DisplayName));
            Assert.That(r1["mode"], Is.EqualTo("TRAINING GROUND"));
            Assert.That(r1["mode_id"], Is.EqualTo("training"));
            Assert.That(r1["map"], Is.EqualTo(a.MapName));
            Assert.That(r1["weapon"], Is.EqualTo("M4"));
            Assert.That(r1["score_player"], Is.EqualTo(5L));
            Assert.That(r1["score_bot"], Is.EqualTo(0L));
            Assert.That(r1["hp_left"], Is.EqualTo(78L));
            Assert.That(r1["difficulty"], Is.EqualTo("EASY"), "a new player's first match won: its bot was EASY");
            Assert.That(r1["taken"], Is.EqualTo(120L));
            Assert.That(r1["shots"], Is.EqualTo(40L));
            Assert.That(r1["hits"], Is.EqualTo(10L));
            Assert.That(r1["deaths"], Is.EqualTo(0L));
            Assert.That(r1["local"], Is.EqualTo(false));
            Assert.That(r1["opponent_left"], Is.EqualTo(false));
            Assert.That(History.Count, Is.EqualTo(1), "Game.record_match");
            Assert.That(GV.Int(game.Profile["wins"]), Is.EqualTo(1L));
            a.RecordLeft();
            a.AppPaused();
            Assert.That(History.Count, Is.EqualTo(1), "recorded once: not again as LEFT");
        }

        [Test]
        public void ALostMatchesResultsComeSoonerAndItWinsNothing()
        {
            var b = Fighting();
            for (int r = 1; r < b.RoundsToWin; r++)
            {
                b.Timeout(10.0, 100.0);
                TickFor(b, Arena.BREAK_TIME + 0.1);
                b.PrepLeft = 0.5 * FighterMotion.Dt;
                b.Tick(FighterMotion.Dt);
            }
            b.Timeout(10.0, 100.0);
            hud.Won = false;
            Assert.That(b.ResultsDelay(), Is.EqualTo(RoundRules.MATCH_BAND_AT + RoundRules.RESULTS_LOSS_AFTER));
            TickFor(b, 4.2);
            Assert.That(screens.Shown, Is.Not.Null);
            Assert.That(screens.Shown["won"], Is.EqualTo(false));
            Assert.That(screens.Shown["xp"], Is.EqualTo(40L), "a loss's XP: no win bonus");
            Assert.That(GV.Int(game.Profile["wins"]), Is.Zero);
            b.Invalid = true;
            Assert.That(b.ResultsDelay(), Is.EqualTo(Arena.RESULTS_DELAY_VOID_S), "a voided match");
        }

        [Test]
        public void ALeftMatchIsRecordedAsLeftOnce()
        {
            var a = Fighting();
            combat.PlayerStats.Kills = 1;
            WinRoundByTimeout(a, true);
            log.Lines.Clear();
            a.RecordLeft();
            Assert.That(History.Count, Is.EqualTo(1));
            var h = (GDict)History[0];
            Assert.That(h["result"], Is.EqualTo("left"));
            Assert.That(h["score"], Is.EqualTo(1L));
            Assert.That(GV.Int(game.Profile["wins"]), Is.Zero);
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] match left" }));
            a.RecordLeft();
            Assert.That(History.Count, Is.EqualTo(1), "once");
        }

        [Test]
        public void ADummyOrANotYetCountedMatchRecordsNothing()
        {
            var a = NewArena();
            a.RecordLeft();
            var d = Fighting(true);
            d.RecordLeft();
            Assert.That(History.Count, Is.Zero);
        }

        [Test]
        public void TheScoreboardHasYouFirstThenTheOpponent()
        {
            var a = Fighting();
            combat.PlayerStats.Kills = 2;
            combat.PlayerStats.Damage = 123.6;
            combat.PlayerStats.Headshots = 1;
            combat.PlayerStats.Shots = 8;
            combat.PlayerStats.Hits = 3;
            combat.PlayerHp = 40.4f;
            combat.BotStats.Kills = 1;
            WinRoundByTimeout(a, true);
            var rows = a.ScoreboardRows();
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(rows[0]["name"], Is.EqualTo(a.Player.DisplayName));
            Assert.That(rows[0]["me"], Is.EqualTo(true));
            Assert.That(rows[0]["alive"], Is.EqualTo(true));
            Assert.That(rows[0]["hp"], Is.EqualTo(40L));
            Assert.That(rows[0]["hp_max"], Is.EqualTo(200.0));
            Assert.That(rows[0]["kills"], Is.EqualTo(2L));
            Assert.That(rows[0]["damage"], Is.EqualTo(124L));
            Assert.That(rows[0]["headshots"], Is.EqualTo(1L));
            Assert.That(rows[0]["accuracy"], Is.EqualTo(38L));
            Assert.That(rows[0]["rounds"], Is.EqualTo(1L));
            Assert.That(rows[0]["weapon"], Is.EqualTo("M4"));
            Assert.That(rows[0]["deaths"], Is.Zero);
            Assert.That(rows[1]["me"], Is.EqualTo(false));
            Assert.That(rows[1]["kills"], Is.EqualTo(1L));
            Assert.That(rows[1]["accuracy"], Is.Zero, "no shots: 0 %");
            Assert.That(a.WatchedPlayerId(a.Bot), Is.EqualTo(""), "no friend request to a bot");
        }

        // ---------------------------------------------------------------- the pause

        [Test]
        public void ThePauseStopsTheMatchAndGivesItBack()
        {
            var a = Fighting();
            a.OpenPause();
            Assert.That(a.Paused, Is.True);
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(screens.Calls, Is.EqualTo(new[] { "OpenPause" }));
            Assert.That(hud.Calls, Is.EqualTo(new[] { "ReleaseAll" }));
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] pause opened" }));
            a.OpenPause();
            Assert.That(screens.Calls.Count, Is.EqualTo(1), "once");
            screens.ClosePause();
            Assert.That(a.Paused, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(log.Lines.Last(), Is.EqualTo("[LoneWolf] pause closed"));
        }

        [Test]
        public void TheRoundsEndClosesThePauseAndTheMatchsEndRefusesIt()
        {
            var a = Fighting();
            a.OpenPause();
            a.Timeout(150.0, 100.0);
            Assert.That(a.Paused, Is.False, "_end_round: close_pause()");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            var b = Fighting(true);
            b.EndRound(b.Player);
            screens.Calls.Clear();
            Assert.That(b.Phase, Is.EqualTo(ArenaPhase.End));
            b.OpenPause();
            Assert.That(b.Paused, Is.False, "open_pause: not at the match's end");
            Assert.That(screens.Calls, Is.Empty);
        }

        [Test]
        public void AndroidBackOpensThePauseAnOpenOneTakesIt()
        {
            var a = Fighting();
            a.GoBack();
            Assert.That(a.Paused, Is.True);
            a.GoBack();
            Assert.That(screens.Calls, Is.EqualTo(new[] { "OpenPause", "Back" }));
            screens.ClosePause();
            var d = Fighting(true);
            d.EndRound(d.Player);
            screens.Calls.Clear();
            d.GoBack();
            Assert.That(screens.Calls, Is.Empty, "no pause at the match's end");
        }

        [Test]
        public void TheAppGoingToTheBackgroundPausesAFightAndRecordsADecidedMatch()
        {
            var a = Fighting();
            a.AppPaused();
            Assert.That(a.Paused, Is.True, "NOTIFICATION_APPLICATION_PAUSED in a fight");
            screens.ClosePause();
            for (int r = 1; r < a.RoundsToWin; r++)
                WinRoundByTimeout(a, true);
            a.OnFighterDied(a.Bot, a.Player, false);
            Assert.That(History.Count, Is.Zero);
            a.AppPaused();
            Assert.That(History.Count, Is.EqualTo(1), "recorded before the results open");
            Assert.That(a.ResultShown, Is.True);
            Assert.That(a.ResultsOpen, Is.False);
            a.Tick(FighterMotion.Dt);
            Assert.That(History.Count, Is.EqualTo(1));
        }
    }
}
