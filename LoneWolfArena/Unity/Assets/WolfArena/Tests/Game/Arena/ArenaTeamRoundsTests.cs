using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The team arena's rounds, referee and results (unity/squad STEP 3: scripts/team_arena.gd offline, Arena.TeamRounds.cs)
    /// on the greybox, from TeamRules.OfflineMatch as Game.team_match: a fighter down while a teammate is UP is the
    /// referee's KNOCKED (the knocker's "knocks", the feed's KNOCKED line, the player's KNOCKED banner); the last one UP down
    /// takes its knocked teammates out with it (each the kill of its knocker), the round settles DEATH_SETTLE_S and goes to
    /// the other team (the score, the break's bands, everyone frozen, the sting); the next round stands everyone up in their
    /// alcoves (a slot that left stays out); a finished revive stands the teammate up with REVIVE_HP (the reviver's
    /// "revives"); a bleed-out is the knocker's kill, or "BLED OUT" with nobody to credit; the time-out goes to the team with
    /// more HP UP (level: a draw round); the round goal ends the match (VICTORY!, the victory camera) and its results reach
    /// the screens and the profile with the team's keys and rows (XP by the team's formula); QUIT MATCH records LEFT with the
    /// team's keys and freezes every fighter; the decisions are taken for this round only; the team's senses; the kill feed's
    /// lines (team_offline_check.gd's zone and bleed-out lines among them). EditMode: the arena's ticks driven by hand.
    /// </summary>
    public class ArenaTeamRoundsTests
    {
        static readonly double Dt = FighterMotion.Dt;

        GameObject parent;
        Camera camera;
        MatchAudio audio;
        MatchLog log;
        GameState game;
        TeamFeedHud hud;
        TeamScreens screens;
        float scale3D;
        Func<double> keepClock;

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            keepClock = FighterBase.Clock;
            FighterBase.Clock = () => 100.0;
            audio = new MatchAudio();
            log = new MatchLog();
            game = new GameState(new EmptyFiles(), null, null, log);
            game.LoadAll();
            Services.Register<IAudio>(audio);
            Services.Register(game);
            hud = new TeamFeedHud();
            screens = new TeamScreens();
            parent = new GameObject("ArenaTeamRoundsTests");
            camera = new GameObject("ArenaTeamRoundsTests camera", typeof(Camera)).GetComponent<Camera>();
            Time.timeScale = 1f;
        }

        [TearDown]
        public void RemoveTheScene()
        {
            Time.timeScale = 1f;
            foreach (Arena a in parent.GetComponentsInChildren<Arena>(true))
            {
                if (a.Map is IDisposable map)
                    map.Dispose();
                a.ZoneWall?.Dispose();
            }
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            foreach (var r in parent.GetComponentsInChildren<Renderer>(true))
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            NavMesh.RemoveAllNavMeshData();
            FighterBase.Clock = keepClock;
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;
        }

        Arena NewTeam(int playersATeam)
        {
            Arena a = Arena.CreateTeam(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera,
                TeamRules.OfflineMatch(playersATeam, "training", 1, "ME", "neon"), hud);
            a.Screens = screens;
            return a;
        }

        static void TickFor(Arena a, double seconds)
        {
            int n = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < n; i++)
                a.Tick(Dt);
        }

        // the prep's end now: the next tick starts the fight (round 1's counts the match)
        static void ToTheFight(Arena a)
        {
            a.PrepLeft = Dt * 0.5;
            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "the fight");
        }

        // a team down: the first tick starts DEATH_SETTLE_S, at its end the referee decides the round
        static void Settle(Arena a) => TickFor(a, Dt + TeamRules.DEATH_SETTLE_S + 3 * Dt);

        static bool Frozen(FighterBase f) => f is Player p ? p.Frozen : ((Bot)f).Frozen;

        static string NameOf(FighterBase f) => ((IFighterView)f).DisplayName;

        static string N(int i) => i.ToString(CultureInfo.InvariantCulture);

        bool Marked(string what) => log.Lines.Contains("[LoneWolf] " + what);

        // `f` moved `metres` from the player along the arena's X (Unity space; both stay in team 0's alcove)
        static void NextToPlayer(Arena a, Bot f, float metres) =>
            f.Place(a.Player.transform.localPosition + new Vector3(metres, 0f, 0f));

        [Test]
        public void AKnockWithAMateUpIsTheRefereesKnock()
        {
            Arena a = NewTeam(2);
            ToTheFight(a);
            Player p = a.Player;
            var mate = (Bot)a.SlotFighter(1);
            var foe = (Bot)a.SlotFighter(2);
            mate.Knock(foe, true);
            Assert.That(a.Referee.Status[1], Is.EqualTo(TeamReferee.KNOCKED), "the referee's KNOCKED");
            Assert.That(a.StatusOf(mate), Is.EqualTo("knocked"));
            Assert.That(mate.IsAlive, Is.True);
            Assert.That(mate.KnockedBy, Is.SameAs(foe));
            Assert.That(foe.Knocks, Is.EqualTo(1), "the knocker's stats \"knocks\"");
            Assert.That(a.SlotStats(2)["knocks"], Is.EqualTo(1L));
            FeedLine line = hud.Lines[0];
            Assert.That(line.Killer, Is.EqualTo(NameOf(foe)));
            Assert.That(line.KillerAlly, Is.False);
            Assert.That(line.Victim, Is.EqualTo(NameOf(mate)));
            Assert.That(line.VictimAlly, Is.True);
            Assert.That(line.Weapon, Is.EqualTo(foe.Weapon().Def.Name), "the knocker's weapon in hand");
            Assert.That(line.Icon, Is.EqualTo(foe.Weapon().Def.Icon));
            Assert.That(line.Headshot, Is.True);
            Assert.That(line.Mine, Is.False);
            Assert.That(line.Verb, Is.EqualTo("KNOCKED"));
            Assert.That(hud.Calls.Exists(c => c.StartsWith("KnockBanner", StringComparison.Ordinal)), Is.False, "not the player's");
            Assert.That(Marked("knocked: slot 1"), Is.True);

            foe.Knock(p);
            Assert.That(p.Knocks, Is.EqualTo(1));
            Assert.That(hud.Calls, Does.Contain("KnockBanner " + NameOf(foe)), "the player's knock: the KNOCKED banner");
            Assert.That(hud.Lines[0].Killer, Is.EqualTo("ME"));
            Assert.That(hud.Lines[0].KillerAlly, Is.True);
            Assert.That(hud.Lines[0].Mine, Is.True);
            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "a teammate UP on each side: the round goes on");
            Assert.That(a.Referee.Winner(), Is.EqualTo(-1L));
            Assert.That(mate.Deaths + foe.Deaths, Is.EqualTo(0), "nobody out");
        }

        [Test]
        public void TheLastOneUpDownTakesItsKnockedMatesOutAndTheRoundSettles()
        {
            Arena a = NewTeam(2);
            ToTheFight(a);
            Player p = a.Player;
            FighterBase mate = a.SlotFighter(1), foe = a.SlotFighter(2), foe2 = a.SlotFighter(3);
            foe.Knock(p);
            foe2.Knock(mate, true);
            Assert.That(foe.IsAlive || foe2.IsAlive, Is.False, "the team wiped: its knocked one goes out too");
            Assert.That(a.StatusOf(foe), Is.EqualTo("out"));
            Assert.That(a.StatusOf(foe2), Is.EqualTo("out"));
            Assert.That(mate.Stats.Kills, Is.EqualTo(1), "the last one's: the one who downed it");
            Assert.That(p.Stats.Kills, Is.EqualTo(1), "the knocked one's: its knocker");
            Assert.That(p.Knocks, Is.EqualTo(1));
            Assert.That(mate.Knocks, Is.EqualTo(0), "the last one UP goes straight out (no knock)");
            Assert.That(foe.Deaths, Is.EqualTo(1));
            Assert.That(foe2.Deaths, Is.EqualTo(1));
            Assert.That(a.SlotStats(3)["deaths"], Is.EqualTo(1L));
            Assert.That(a.Deaths, Is.EqualTo(0), "the player's _deaths");
            Assert.That(hud.Calls, Does.Contain("KillBanner " + NameOf(foe) + "|body"), "the player's kill");
            Assert.That(hud.Lines[0].Victim, Is.EqualTo(NameOf(foe)));
            Assert.That(hud.Lines[0].Killer, Is.EqualTo("ME"));
            Assert.That(hud.Lines[0].Verb, Is.EqualTo(""));
            Assert.That(hud.Lines[1].Victim, Is.EqualTo(NameOf(foe2)));
            Assert.That(hud.Lines[1].Killer, Is.EqualTo(NameOf(mate)));
            Assert.That(hud.Lines[1].Headshot, Is.True);
            Assert.That(hud.Lines[2].Verb, Is.EqualTo("KNOCKED"));
            Assert.That(Marked("out: slot 3") && Marked("out: slot 2"), Is.True);
            Assert.That(a.Referee.Winner(), Is.EqualTo(0L));

            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "DEATH_SETTLE_S for the other team's last one");
            Settle(a);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(a.TeamScore, Is.EqualTo(new[] { 1, 0 }));
            Assert.That(a.ScorePlayer, Is.EqualTo(1), "score mirrors team_score");
            Assert.That(a.ScoreBot, Is.EqualTo(0));
            Assert.That(a.RoundsToWin, Is.EqualTo(TeamRules.TEAM_ROUNDS_TO_WIN));
            Assert.That(hud.Calls, Does.Contain("ShowBreak ROUND WON|1|0|1|2|" + a.MapName + "|" + a.RoundSub(2)));
            Assert.That(hud.Calls, Does.Contain("MatchOver true"));
            Assert.That(hud.Calls, Does.Contain("ReleaseAll"));
            TickFor(a, 0.6);
            Assert.That(audio.Calls, Does.Contain("Play knock -3"), "the player knocked one down");
            Assert.That(audio.Calls, Does.Contain("Play round_won -2.5"), "a round's own sound");
            Assert.That(audio.Calls.Exists(c => c.Contains("_sting")), Is.False, "the sting is the match's");
            for (int s = 0; s < 4; s++)
            {
                FighterBase f = a.SlotFighter(s);
                Assert.That(Frozen(f), Is.True, "slot " + N(s) + " frozen");
                Assert.That(f.RoundOver, Is.True, "slot " + N(s) + ": no shot, no damage after the decision");
            }
            Assert.That(Marked("round over"), Is.True);
            Assert.That(screens.Calls, Does.Contain("ClosePause"), "an open pause menu closes");
        }

        /// <summary>Not Godot's, which saves all settings with the pick (KeptPick).</summary>
        [Test]
        public void ThePlayersPickIsWrittenOnceItsRoundIsOver()
        {
            var files = new KeptFiles();
            game = new GameState(files, null, null, log);
            game.LoadAll();
            Services.Register(game);
            Arena a = NewTeam(2);
            int before = files.Written(GameState.SETTINGS_PATH), told = 0;
            game.SettingsChanged += () => told++;
            a.OnTeamWeaponPicked("sg");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("sg"), "kept at once");
            ToTheFight(a);
            Assert.That(files.Written(GameState.SETTINGS_PATH), Is.EqualTo(before), "no settings written as the fight begins");
            a.SlotFighter(2).Knock(a.Player);
            a.SlotFighter(3).Knock(a.Player);
            Settle(a);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(files.Written(GameState.SETTINGS_PATH), Is.EqualTo(before + 1), "everyone stands still: written");
            Assert.That(told, Is.Zero, "no other setting changed: nobody is told");
            var next = new GameState(files, null, null, log);
            next.LoadAll();
            Assert.That(next.Settings["last_pick"], Is.EqualTo("sg"), "the panel stands on it after the app's next start");
        }

        [Test]
        public void ASquadsRoundGoesOnUntilItsLastOneUpIsDown()
        {
            Arena a = NewTeam(4);
            ToTheFight(a);
            FighterBase a1 = a.SlotFighter(1);
            IReadOnlyList<FighterBase> foes = a.Members(1);
            for (int i = 1; i < 4; i++)
                foes[i].Knock(a1);
            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "three knocked, one UP: the round goes on");
            Assert.That(a.Referee.Winner(), Is.EqualTo(-1L));
            for (int i = 1; i < 4; i++)
                Assert.That(foes[i].Knocked && foes[i].IsAlive, Is.True, "knocked with a teammate UP");
            foes[0].Knock(a1);
            for (int i = 0; i < 4; i++)
                Assert.That(foes[i].IsAlive, Is.False, "the team wiped");
            Assert.That(a1.Stats.Kills, Is.EqualTo(4), "the last one's and its three knocks'");
            Assert.That(a1.Knocks, Is.EqualTo(3));
            Settle(a);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(a.TeamScore, Is.EqualTo(new[] { 1, 0 }));
        }

        [Test]
        public void TheNextRoundStandsEveryoneUpInTheirAlcoves()
        {
            Arena a = NewTeam(2);
            var start = new Vector3[4];
            for (int s = 0; s < 4; s++)
                start[s] = a.SlotFighter(s).transform.localPosition;
            ToTheFight(a);
            Player p = a.Player;
            var mate = (Bot)a.SlotFighter(1);
            FighterBase foe = a.SlotFighter(2), foe2 = a.SlotFighter(3);
            mate.Knock(foe);
            foe.Knock(p);
            foe2.Knock(p);
            Settle(a);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(mate.Knocked && mate.IsAlive, Is.True, "a teammate knocked at the round's end stays down");
            hud.Calls.Clear();
            TickFor(a, Arena.BREAK_TIME + 2 * Dt);
            Assert.That(a.RoundIndex, Is.EqualTo(2));
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(a.TeamScore, Is.EqualTo(new[] { 1, 0 }), "the score carries over");
            Assert.That(a.ScorePlayer, Is.EqualTo(1));
            for (int s = 0; s < 4; s++)
            {
                FighterBase f = a.SlotFighter(s);
                Assert.That(f.IsAlive && !f.Knocked, Is.True, "slot " + N(s) + " up again");
                Assert.That(f.HpValue, Is.EqualTo(f.HpMax), "full HP");
                Assert.That(f.RoundOver, Is.False);
                Assert.That(a.StatusOf(f), Is.EqualTo("up"));
                Assert.That(a.Referee.Status[s], Is.EqualTo(TeamReferee.UP));
                Assert.That(Vector3.Distance(f.transform.localPosition, start[s]), Is.LessThan(1e-3f), "slot " + N(s) + " in its alcove");
            }
            Assert.That(p.Stance, Is.EqualTo((int)MotionStance.Stand));
            Assert.That(mate.Motion.Stance, Is.EqualTo(MotionStance.Stand), "the knocked one standing");
            Assert.That(Frozen(p), Is.False, "the prep: the player free");
            Assert.That(((Bot)mate).Waiting && mate.HoldFire, Is.True, "the bots wait for the doors");
            Assert.That(hud.Calls, Does.Contain("MatchOver false"));
            Assert.That(Marked("round 2"), Is.True);
            Assert.That(foe.Deaths, Is.EqualTo(1), "the stats carry over");
        }

        [Test]
        public void TheWinnersDanceGoesOnUntilTheResultsOpen()
        {
            game.Profile["victory_emote"] = "dhol";
            Arena a = NewTeam(2);
            a.SetRoundsToWin(1);
            ToTheFight(a);
            Player p = a.Player;
            a.SlotFighter(2).Knock(p);
            a.SlotFighter(3).Knock(p);
            Settle(a);
            Assert.That(a.Winner, Is.SameAs(p));
            Assert.That(p.WinsWithEmote, Is.True);
            for (int i = 0; i < 180 && p.Emote == Emotes.None; i++)
                p.Tick();
            Assert.That(p.Emote, Is.EqualTo(Emotes.Dhol), "his own, not the cheer");
            TickFor(a, a.ResultsDelay() - Dt - TeamRules.DEATH_SETTLE_S - 6 * Dt);
            Assert.That(a.ResultsOpen, Is.False);
            Assert.That(p.Emote, Is.EqualTo(Emotes.Dhol), "as long as he is seen");
            TickFor(a, TeamRules.DEATH_SETTLE_S + 12 * Dt);
            Assert.That(a.ResultsOpen, Is.True);
            Assert.That(p.Emote, Is.EqualTo(Emotes.None), "the results cover him");
        }

        [Test]
        public void TheRoundGoalEndsTheMatchWithItsResults()
        {
            Arena a = NewTeam(2);
            a.SetRoundsToWin(1);
            ToTheFight(a);
            Assert.That(a.Counted, Is.True, "round 1's fight counts the match");
            Player p = a.Player;
            FighterBase foe = a.SlotFighter(2), foe2 = a.SlotFighter(3);
            foe.Knock(p);
            foe2.Knock(p);
            Settle(a);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End));
            Assert.That(a.Draw, Is.False);
            Assert.That(a.Winner, Is.SameAs(p));
            Assert.That(p.VictoryCam, Is.True, "the winner still UP: the victory camera");
            Assert.That(Marked("match over: won"), Is.True);
            Assert.That(hud.Calls, Does.Contain("ShowResult VICTORY!|1  -  0|-1"));
            Assert.That(audio.Calls.Exists(c => c.Contains("_sting")), Is.False, "the sting's chord waits for the golden word");
            TickFor(a, RoundRules.VICTORY_WORD_AT - RoundSounds.STING_CHORD);
            Assert.That(audio.Calls.FindAll(c => c == "Play victory_sting 0"), Has.Count.EqualTo(1));

            TickFor(a, a.ResultsDelay() + 3 * Dt);
            Assert.That(audio.Calls.FindAll(c => c.Contains("_sting")), Has.Count.EqualTo(1), "once");
            Assert.That(audio.Calls.Exists(c => c.Contains("round_")), Is.False, "the round that decides the match has no sound of its own");
            Assert.That(a.ResultsOpen, Is.True);
            Assert.That(a.ResultShown, Is.True);
            Assert.That(screens.Shown, Is.SameAs(a.Result), "IMatchScreens.ShowResults");
            Assert.That(game.LastResult, Is.SameAs(a.Result), "GameState.RecordMatch");
            GDict r = a.Result;
            Assert.That(r["team"], Is.EqualTo(true));
            Assert.That(r["team_size"], Is.EqualTo(2L));
            Assert.That(r["won"], Is.EqualTo(true));
            Assert.That(r["draw"], Is.EqualTo(false));
            Assert.That(r["score_player"], Is.EqualTo(1L));
            Assert.That(r["score_bot"], Is.EqualTo(0L));
            Assert.That(r["kills"], Is.EqualTo(2L));
            Assert.That(r["knocks"], Is.EqualTo(1L));
            Assert.That(r["revives"], Is.EqualTo(0L));
            Assert.That(r["deaths"], Is.EqualTo(0L));
            Assert.That(r["bots"], Is.EqualTo(3L));
            Assert.That(r["mode_id"], Is.EqualTo("training"));
            Assert.That(r["enemy"], Is.EqualTo(TeamRules.ENEMY_TEAM_NAME));
            Assert.That(r["enemy_id"], Is.EqualTo(""));
            // 40 + 120 a win + 30 a kill (at most 4 a round) + 15 a knock + 20 a revive + damage / 4 + 8 a headshot
            Assert.That(r["xp"], Is.EqualTo(40L + 120L + 2L * 30L + 1L * 15L));
            Assert.That(r.Keys().IndexOf("team"), Is.GreaterThan(r.Keys().IndexOf("opponent_left")), "the 1 vs 1's keys first");
            var rows = (List<object>)r["rows"];
            Assert.That(rows, Has.Count.EqualTo(4));
            var me = (GDict)rows[0];
            // (bundle is not Godot's: the look each one wears, for the team that stands on the page after the match)
            Assert.That(me.Keys(), Is.EqualTo(new[] { "name", "me", "alive", "hp", "kills", "damage", "headshots", "accuracy", "rounds",
                "weapon", "team", "ally", "slot", "status", "knocks", "revives", "bot", "deaths", "bundle" }));
            Assert.That(me["name"], Is.EqualTo("ME"));
            Assert.That(me["me"], Is.EqualTo(true));
            Assert.That(me["alive"], Is.EqualTo(true));
            Assert.That(me["hp"], Is.EqualTo(GMath.Roundi(p.Hp)));
            Assert.That(me["kills"], Is.EqualTo(2L));
            Assert.That(me["rounds"], Is.EqualTo(1L));
            Assert.That(me["weapon"], Is.EqualTo(p.Gun().Def.Name));
            Assert.That(me["team"], Is.EqualTo(0L));
            Assert.That(me["ally"], Is.EqualTo(true));
            Assert.That(me["slot"], Is.EqualTo(0L));
            Assert.That(me["status"], Is.EqualTo("up"));
            Assert.That(me["knocks"], Is.EqualTo(1L));
            Assert.That(me["bot"], Is.EqualTo(false));
            var mateRow = (GDict)rows[1];
            Assert.That(mateRow["slot"], Is.EqualTo(1L));
            Assert.That(mateRow["bot"], Is.EqualTo(true));
            Assert.That(mateRow["ally"], Is.EqualTo(true));
            var foeRow = (GDict)rows[2];
            Assert.That(foeRow["slot"], Is.EqualTo(2L));
            Assert.That(foeRow["ally"], Is.EqualTo(false));
            Assert.That(foeRow["team"], Is.EqualTo(1L));
            Assert.That(foeRow["alive"], Is.EqualTo(false));
            Assert.That(foeRow["hp"], Is.EqualTo(0L));
            Assert.That(foeRow["status"], Is.EqualTo("out"));
            Assert.That(foeRow["deaths"], Is.EqualTo(1L));
            Assert.That(foeRow["rounds"], Is.EqualTo(0L));
            Assert.That(((GDict)rows[3])["slot"], Is.EqualTo(3L));
            Assert.That(a.ScoreboardRows(), Has.Count.EqualTo(4), "the in-match scoreboard: the team's rows");
            Assert.That(screens.Calls, Does.Contain("ShowResults"));
        }

        [Test]
        public void TheTimeOutGoesToTheTeamWithMoreHpUp()
        {
            Arena a = NewTeam(2);
            a.SetRoundsToWin(1);
            ToTheFight(a);
            FighterBase foe = a.SlotFighter(2);
            foe.Knock(a.Player);            // its HP counts 0: the other team has one fighter UP, mine two
            a.RunClockOutForTests();
            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End), "decided at the time-out (first to 1)");
            Assert.That(a.TeamScore, Is.EqualTo(new[] { 1, 0 }));
            Assert.That(Marked("time up"), Is.True);
            Assert.That(hud.Calls, Does.Contain("ShowResult TIME UP|YOUR TEAM HAS MORE HP    1  -  0|0"));
            Assert.That(foe.IsAlive && foe.Knocked, Is.True, "nobody goes out at the time-out");
        }

        [Test]
        public void ALevelTimeOutIsADrawRound()
        {
            Arena a = NewTeam(2);
            ToTheFight(a);
            a.RunClockOutForTests();
            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break), "first to TEAM_ROUNDS_TO_WIN: a break");
            Assert.That(a.TeamScore, Is.EqualTo(new[] { 0, 0 }));
            Assert.That(hud.Calls, Does.Contain("ShowBreak DRAW|0|0|0|2|" + a.MapName + "|" + a.RoundSub(2)));
            TickFor(a, 0.6);
            Assert.That(audio.Calls, Does.Contain("Play round_lost -6"), "a draw: the lost round's bell, softly");
            Assert.That(audio.Calls.Exists(c => c.Contains("_sting")), Is.False, "no sting for a draw");
        }

        [Test]
        public void AFinishedReviveStandsTheMateUpWithReviveHp()
        {
            Arena a = NewTeam(2);
            ToTheFight(a);
            Player p = a.Player;
            var mate = (Bot)a.SlotFighter(1);
            FighterBase foe = a.SlotFighter(2);
            audio.Calls.Clear();
            mate.Knock(foe);
            Assert.That(audio.Calls.FindAll(c => c.Contains("down")), Is.EqualTo(new[] { "Play mate_down -5" }), "a mate's call");
            NextToPlayer(a, mate, 1.5f);
            Assert.That(a.StartRevive(p, mate), Is.True);
            TickFor(a, TeamRules.REVIVE_S + 2 * Dt);
            Assert.That(audio.Calls.FindAll(c => c == "Play revived -4"), Has.Count.EqualTo(1), "for the one who helped");
            Assert.That(mate.Knocked, Is.False, "up again");
            Assert.That(mate.HpValue, Is.EqualTo(TeamRules.REVIVE_HP));
            Assert.That(a.StatusOf(mate), Is.EqualTo("up"));
            Assert.That(a.Referee.Status[1], Is.EqualTo(TeamReferee.UP));
            Assert.That(p.Revives, Is.EqualTo(1), "the reviver's stats \"revives\"");
            Assert.That(p.Reviving, Is.Null);
            FeedLine line = hud.Lines[0];
            Assert.That(line.Verb, Is.EqualTo("REVIVED"));
            Assert.That(line.Killer, Is.EqualTo("ME"));
            Assert.That(line.Victim, Is.EqualTo(NameOf(mate)));
            Assert.That(line.KillerAlly && line.VictimAlly && line.Mine, Is.True);
            Assert.That(Marked("revived: slot 1"), Is.True);
            int lines = hud.Lines.Count;
            a.RefereeRevive(0, 1);
            Assert.That(hud.Lines, Has.Count.EqualTo(lines), "a revive of a fighter UP: no word");
            Assert.That(p.Revives, Is.EqualTo(1));
        }

        /// The player's own fall has its own sound, an enemy's fall that is not his has none, and who leaves hears no sting.
        [Test]
        public void HisOwnFallIsHeardAnEnemysIsNotAndWhoLeavesHearsNoSting()
        {
            Arena a = NewTeam(2);
            a.SetRoundsToWin(1);
            ToTheFight(a);
            Player p = a.Player;
            FighterBase mate = a.SlotFighter(1), foe = a.SlotFighter(2), foe2 = a.SlotFighter(3);
            audio.Calls.Clear();
            foe.Knock(mate);
            Assert.That(audio.Calls.Exists(c => c.Contains("down") || c.Contains("knock")), Is.False, "a mate's knock: his own feed line");
            p.Knock(foe2);
            Assert.That(audio.Calls.FindAll(c => c.Contains("down")), Is.EqualTo(new[] { "Play down_self -2" }));
            a.RefereeRevive(1, 0);
            Assert.That(audio.Calls.FindAll(c => c == "Play revived -4"), Has.Count.EqualTo(1), "helped up by a mate");
            foe2.Knock(p);
            Settle(a);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End));
            a.HoldForLeave();
            TickFor(a, 6.0);
            Assert.That(audio.Calls.Exists(c => c.Contains("_sting")), Is.False);
        }

        [Test]
        public void ABleedOutIsTheKnockersKillOrNobodys()
        {
            Arena a = NewTeam(2);
            ToTheFight(a);
            var mate = (Bot)a.SlotFighter(1);
            var foe = (Bot)a.SlotFighter(2);
            var foe2 = (Bot)a.SlotFighter(3);
            mate.Knock(foe);
            mate.KnockHp = 0.001;
            mate.Tick();
            Assert.That(mate.IsAlive, Is.False, "bled out: the referee's out");
            Assert.That(mate.LastHitCause, Is.EqualTo("bleed"));
            Assert.That(foe.Stats.Kills, Is.EqualTo(1), "the knocker's kill");
            Assert.That(mate.Deaths, Is.EqualTo(1));
            Assert.That(hud.Lines[0].Killer, Is.EqualTo(NameOf(foe)));
            Assert.That(hud.Lines[0].Victim, Is.EqualTo(NameOf(mate)));
            Assert.That(hud.Lines[0].Verb, Is.EqualTo(""));

            foe2.Knock(null);               // the zone: nobody's knock
            Assert.That(hud.Lines[0].Killer, Is.EqualTo("ZONE"));
            Assert.That(hud.Lines[0].Victim, Is.EqualTo(NameOf(foe2)));
            Assert.That(hud.Lines[0].Weapon, Is.EqualTo(""), "the zone names no gun");
            Assert.That(hud.Lines[0].Verb, Is.EqualTo("KNOCKED"));
            foe2.KnockHp = 0.001;
            foe2.Tick();
            Assert.That(foe2.IsAlive, Is.False);
            Assert.That(hud.Lines[0].Killer, Is.EqualTo(NameOf(foe2)), "<name> BLED OUT");
            Assert.That(hud.Lines[0].Victim, Is.EqualTo(""));
            Assert.That(hud.Lines[0].Verb, Is.EqualTo("BLED OUT"));
            Assert.That(a.Player.Stats.Kills + foe.Stats.Kills, Is.EqualTo(1), "nobody's kill");
        }

        /// The player's card of a team's round: who took him down and who finished him, each with the damage since the row before.
        [Test]
        public void TheCardOfAFallHasItsTwoRows()
        {
            Arena a = NewTeam(2);
            ToTheFight(a);
            Player p = a.Player;
            var foe = (Bot)a.SlotFighter(2);
            var foe2 = (Bot)a.SlotFighter(3);
            Assert.That(a.EliminatedBy.IsEmpty(), Is.True);
            p.TakeDamage(5.0, "limb", foe2, foe2.Position, "gun");
            double scratch = p.RoundTaken[foe2];
            for (int i = 0; i < 50 && !p.Knocked; i++)
                p.TakeDamage(40.0, "body", foe, foe.Position, "gun");
            Assert.That(a.EliminatedBy.IsEmpty(), Is.True, "down is not out");
            for (int i = 0; i < 50 && p.IsAlive; i++)
                p.TakeDamage(40.0, "body", foe2, foe2.Position, "gun");
            Assert.That(p.IsAlive, Is.False);
            GDict fall = a.EliminatedBy;
            Assert.That(fall.Get("name"), Is.EqualTo(NameOf(foe2)));
            Assert.That(fall.Get("damage"), Is.EqualTo((long)TeamRules.KNOCK_HP), "all he had while he was down");
            var knock = (GDict)fall.Get("knock");
            Assert.That(knock.Get("name"), Is.EqualTo(NameOf(foe)));
            Assert.That(knock.Get("damage"), Is.EqualTo(GMath.Roundi(FighterRules.MAX_HP - scratch)));
        }

        [Test]
        public void TheFeedReadsEachWayDown()
        {
            Arena a = NewTeam(2);
            Player p = a.Player;
            FighterBase mate = a.SlotFighter(1), foe2 = a.SlotFighter(3);
            a.Feed(null, foe2, "zone", false, "KNOCKED");
            AssertLine(hud.Lines[0], "ZONE", false, NameOf(foe2), false, "", "", false, false, "KNOCKED");
            a.Feed(null, foe2, "bleed", false, "");
            AssertLine(hud.Lines[0], NameOf(foe2), false, "", false, "", "", false, false, "BLED OUT");
            a.Feed(p, foe2, "bleed", false, "");
            AssertLine(hud.Lines[0], "ME", true, NameOf(foe2), false, p.Weapon().Def.Name, p.Weapon().Def.Icon, false, true, "");
            a.Feed(p, foe2, "frag", true, "");
            AssertLine(hud.Lines[0], "ME", true, NameOf(foe2), false, "FRAG", "item_grenade", true, true, "");
            a.Feed(foe2, foe2, "self", false, "KNOCKED");
            AssertLine(hud.Lines[0], NameOf(foe2), false, NameOf(foe2), false, "FRAG", "item_grenade", false, false, "KNOCKED");
            a.Feed(null, mate, "left", false, "");
            AssertLine(hud.Lines[0], NameOf(mate), true, "", false, "", "", false, false, "LEFT");
            int lines = hud.Lines.Count;
            a.Feed(p, null, "gun", false, "");
            Assert.That(hud.Lines, Has.Count.EqualTo(lines), "no victim: no line");
        }

        static void AssertLine(FeedLine l, string killer, bool killerAlly, string victim, bool victimAlly, string weapon, string icon,
            bool headshot, bool mine, string verb)
        {
            Assert.That(l.Killer, Is.EqualTo(killer), "killer");
            Assert.That(l.KillerAlly, Is.EqualTo(killerAlly), "killer's ally");
            Assert.That(l.Victim, Is.EqualTo(victim), "victim");
            Assert.That(l.VictimAlly, Is.EqualTo(victimAlly), "victim's ally");
            Assert.That(l.Weapon, Is.EqualTo(weapon), "weapon");
            Assert.That(l.Icon, Is.EqualTo(icon), "icon");
            Assert.That(l.Headshot, Is.EqualTo(headshot), "headshot");
            Assert.That(l.Mine, Is.EqualTo(mine), "mine");
            Assert.That(l.Verb, Is.EqualTo(verb), "verb");
        }

        [Test]
        public void ASlotThatLeftIsOutNowAndEveryRoundAfter()
        {
            Arena a = NewTeam(2);
            ToTheFight(a);
            Player p = a.Player;
            FighterBase foe = a.SlotFighter(2), foe2 = a.SlotFighter(3);
            a.RefereeLeave(3);
            Assert.That(foe2.IsAlive, Is.False);
            Assert.That(foe2.LastHitCause, Is.EqualTo("left"));
            Assert.That(a.StatusOf(foe2), Is.EqualTo("left"));
            Assert.That(hud.Lines[0].Killer, Is.EqualTo(NameOf(foe2)));
            Assert.That(hud.Lines[0].Verb, Is.EqualTo("LEFT"));
            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "its teammate still UP");
            foe.Knock(p);
            Assert.That(foe.IsAlive, Is.False, "the last one UP: out");
            Settle(a);
            TickFor(a, Arena.BREAK_TIME + 2 * Dt);
            Assert.That(a.RoundIndex, Is.EqualTo(2));
            Assert.That(foe.IsAlive, Is.True, "back for the next round");
            Assert.That(foe2.IsAlive, Is.False, "the one who left stays out");
            Assert.That(a.StatusOf(foe2), Is.EqualTo("left"));
            Assert.That(a.Referee.Status[3], Is.EqualTo(TeamReferee.OUT));
        }

        [Test]
        public void QuitMatchRecordsATeamMatchAsLeft()
        {
            Arena a = NewTeam(2);
            ToTheFight(a);
            a.RecordLeft();
            GDict r = game.LastResult;
            Assert.That(r["left"], Is.EqualTo(true));
            Assert.That(r["team"], Is.EqualTo(true));
            Assert.That(r["team_size"], Is.EqualTo(2L));
            Assert.That(r["won"], Is.EqualTo(false));
            Assert.That(r["xp"], Is.EqualTo(0L));
            Assert.That(r["enemy"], Is.EqualTo(TeamRules.ENEMY_TEAM_NAME));
            Assert.That((List<object>)r["rows"], Has.Count.EqualTo(4));
            Assert.That(a.ResultShown, Is.True);
            a.HoldForLeave();
            for (int s = 0; s < 4; s++)
            {
                Assert.That(Frozen(a.SlotFighter(s)), Is.True, "slot " + N(s) + " frozen");
                Assert.That(a.SlotFighter(s).RoundOver, Is.True);
            }
        }

        [Test]
        public void QuitInTheLastMomentOfThePrepCountsNothing()
        {
            Arena a = NewTeam(2);
            a.PrepLeft = 0.1;
            a.RecordLeft();
            a.HoldForLeave();
            TickFor(a, 1.0);                // (the lobby loads)
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep), "no fight begins behind the page");
            Assert.That(a.Counted, Is.False);
            Assert.That(GV.Int(game.Profile.Get("matches", 0L)), Is.EqualTo(0L), "nothing counted, as the page said");
        }

        [Test]
        public void TheDecisionsAreTakenForThisRoundOnly()
        {
            Arena a = NewTeam(2);
            a.ApplyDecision("rend", new List<object> { 1L, 0L, 1L, 0L, false });
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep), "no round's end in the prep");
            Assert.That(a.TeamScore, Is.EqualTo(new[] { 0, 0 }));
            ToTheFight(a);
            a.ApplyDecision("rend", new List<object> { 2L, 0L, 1L, 0L, false });
            a.ApplyDecision("rend", new List<object> { 1L, 0L });
            a.ApplyDecision("round", new List<object> { 1L, 0L, 0L });
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "another round's word, a short one, no later round");
            string before = a.PickedBySlot[1];             // (the bot's own pick: the fight's start made it)
            string other = Weapons.PICKABLE[0] == before ? Weapons.PICKABLE[1] : Weapons.PICKABLE[0];
            a.ApplyDecision("pick", new List<object> { 1L, other, 5L });
            Assert.That(a.PickedBySlot[1], Is.EqualTo(before), "a pick of another round");
            a.ApplyDecision("pick", new List<object> { 1L, other, 1L });
            Assert.That(a.PickedBySlot[1], Is.EqualTo(other), "this round's pick");
            a.ApplyDecision("ko", new List<object> { 1L, 2L });
            a.ApplyDecision("ko", new List<object> { 7L, 2L, false, "gun" });
            a.ApplyDecision("rv", new List<object> { 1L });
            a.ApplyDecision("nope", new List<object>());
            Assert.That(a.SlotFighter(1).Knocked, Is.False, "nothing applied");
            FighterBase mate = a.SlotFighter(1);
            a.ApplyDecision("el", new List<object> { 1L, 1L, false, "self" });
            Assert.That(mate.IsAlive, Is.False, "out by its own frag");
            Assert.That(mate.LastHitCause, Is.EqualTo("self"));
            Assert.That(mate.Stats.Kills, Is.EqualTo(0), "nobody's kill");
            Assert.That(hud.Lines[0].Killer, Is.EqualTo("SELF"), "(by itself: nobody; the cause in its place)");
            a.ApplyDecision("rend", new List<object> { 1L, 1L, 0L, 1L, false });
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break), "this round's word");
            Assert.That(a.TeamScore, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(a.ScoreBot, Is.EqualTo(1));
            Assert.That(hud.Calls, Does.Contain("ShowBreak ROUND LOST|0|1|-1|2|" + a.MapName + "|" + a.RoundSub(2)));
            TickFor(a, 0.6);
            Assert.That(audio.Calls, Does.Contain("Play round_lost -2.5"));
            a.ApplyDecision("round", new List<object> { 3L, 2L, 1L });
            Assert.That(a.RoundIndex, Is.EqualTo(3), "a later round's word");
            Assert.That(a.TeamScore, Is.EqualTo(new[] { 2, 1 }));
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(mate.IsAlive, Is.True);
        }

        [Test]
        public void TheScoreboardIsMyTeamFirstThenTheOther()
        {
            Arena a = NewTeam(4);
            a.FinalStats[5] = new GDict { { "kills", 3L }, { "shots", 4L }, { "hits", 1L }, { "damage", 10.6 }, { "knocks", 2L } };
            IReadOnlyList<GDict> rows = a.ScoreboardRows();
            Assert.That(rows, Has.Count.EqualTo(8));
            for (int i = 0; i < 8; i++)
            {
                Assert.That(rows[i]["slot"], Is.EqualTo((long)i), "slot order, me first");
                Assert.That(rows[i]["ally"], Is.EqualTo(i < 4));
                Assert.That(rows[i]["team"], Is.EqualTo(i < 4 ? 0L : 1L));
                Assert.That(rows[i]["me"], Is.EqualTo(i == 0));
                Assert.That(rows[i]["bot"], Is.EqualTo(i != 0));
                Assert.That(rows[i].Has("hp_max"), Is.False, "the 1 vs 1's keys but hp_max");
            }
            GDict sent = rows[5];
            Assert.That(sent["kills"], Is.EqualTo(3L), "what the other phone sent");
            Assert.That(sent["accuracy"], Is.EqualTo(25L));
            Assert.That(sent["damage"], Is.EqualTo(11L));
            Assert.That(sent["knocks"], Is.EqualTo(2L));
            Assert.That(sent["deaths"], Is.EqualTo(0L));
            Assert.That(rows[1]["accuracy"], Is.EqualTo(0L), "no shot: 0");
        }

        [Test]
        public void TheTeamsSensesShowTheOtherTeamOnly()
        {
            Arena a = NewTeam(2);
            FighterBase mate = a.SlotFighter(1), foe = a.SlotFighter(2);
            hud.Calls.Clear();
            Assert.That(a.TeamOnGunshot(foe), Is.True);
            Assert.That(hud.Calls, Is.EqualTo(new[] { "Reveal", "ShotHeard" }), "the other team's shot: shown and marked");
            hud.Calls.Clear();
            Assert.That(a.TeamOnGunshot(mate), Is.True);
            Assert.That(a.TeamOnFootstep(a.Player), Is.True);
            Assert.That(hud.Calls, Does.Not.Contain("Reveal"), "a teammate's shot or step: nothing shown");
            Assert.That(a.TeamOnFootstep(foe), Is.True);
            Assert.That(hud.Calls, Does.Contain("Reveal"));
            Assert.That(hud.Calls, Does.Contain("Footstep"));
            Assert.That(a.TeamIsEnemy(foe), Is.True);
            Assert.That(a.TeamIsEnemy(mate), Is.False);
            Assert.That(a.TeamIsEnemy(a.Player), Is.False);
            Assert.That(a.TeamIsEnemy(null), Is.False);
            // fighter.gd perform_shot's arena.on_gunshot(self): the fighters' own shots come here (TeamSpawnFighters)
            hud.Calls.Clear();
            Assert.That(FireUp((Bot)mate), Is.True, "the teammate's shot went off");
            Assert.That(hud.Calls, Does.Not.Contain("Reveal"), "a teammate's own shot: nothing shown");
            Assert.That(FireUp((Bot)foe), Is.True, "the enemy's shot went off");
            Assert.That(hud.Calls, Does.Contain("Reveal"));
            Assert.That(hud.Calls, Does.Contain("ShotHeard"), "an enemy's own shot: shown and marked");
        }

        /// A bot hears the other team alone. A shot or a step of its own side is no enemy: it would run at its own mates, throw its frag at
        /// them, and leave one who is knocked lying while another runs past.
        [Test]
        public void ABotHearsTheOtherTeamOnly([Values] bool shot)
        {
            Arena a = NewTeam(4);
            foreach (int slot in new[] { 1, 5 })
            {
                var b = (Bot)a.SlotFighter(slot);
                b.Frozen = false;                   // (its doors are open: behind them it hears nobody, Bot.Wait.cs)
                for (int by = 0; by < 8; by++)
                {
                    if (by == slot)
                        continue;
                    FighterBase f = a.SlotFighter(by);
                    b.Place(f.transform.position + new Vector3(3f, 0f, 0f));
                    b.HasInfo = false;
                    b.LastSeenTime = -999.0;
                    Assert.That(shot ? a.TeamOnGunshot(f) : a.TeamOnFootstep(f), Is.True);
                    bool foe = by / 4 != slot / 4;
                    Assert.That(b.HasInfo, Is.EqualTo(foe), "slot " + slot + " and one of slot " + by + ", three metres off");
                    Assert.That(b.LastSeenTime, foe ? Is.GreaterThan(-999.0) : Is.EqualTo(-999.0), "when it saw an enemy last");
                }
            }
        }

        // A shot of the bot's gun straight up from its eyes (it meets nobody)
        static bool FireUp(Bot b)
        {
            b.HoldFire = false;
            b.Weapon().Cooldown = 0.0;
            return b.PerformShot(b.EyePosition(), Vector3.up);
        }

        [Test]
        public void TheOneVsOneKeepsItsOwnSensesAndRows()
        {
            var one = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, false);
            Assert.That(one.TeamOnGunshot(one.Bot), Is.False, "the 1 vs 1's own");
            Assert.That(one.TeamOnFootstep(one.Bot), Is.False);
            Assert.That(one.TeamScore, Is.EqualTo(new[] { 0, 0 }));
            IReadOnlyList<GDict> rows = one.ScoreboardRows();
            Assert.That(rows, Has.Count.EqualTo(2), "you, then the opponent");
            Assert.That(rows[0].Has("hp_max") && !rows[0].Has("team"), Is.True, "the 1 vs 1's rows");
        }

        // arena.gd _ready, which team_arena.gd's runs with super(): what the integrity check found before this match counts
        // for it too (Guard says each reason once a session), whatever the match's size.
        [Test]
        public void TheCheckBeforeAMatchIsTheSameForEveryTeamSize([Values(1, 2, 4)] int playersATeam,
            [Values("signature", "speed", "memory")] string reason)
        {
            var guard = new Guard("test", "dev", null, null, log);
            Services.Register(guard);
            guard.Flag(reason);                         // (before the match)
            object xp = game.Profile.Get("xp", 0L);
            int history = ((System.Collections.IList)game.Profile["history"]).Count;
            Arena a;
            if (playersATeam == 1)
            {
                a = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, false);
                a.Screens = screens;
            }
            else
            {
                a = NewTeam(playersATeam);
            }
            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End), "the match ends as it starts");
            Assert.That(a.Invalid, Is.True);
            Assert.That(hud.Calls.FindAll(c => c.StartsWith("ShowCenter INTEGRITY CHECK FAILED|3|60|", StringComparison.Ordinal)),
                Is.EqualTo(new[] { "ShowCenter INTEGRITY CHECK FAILED|3|60|this match will not count (" + reason + ")" }), "said once, as Godot says it");
            foreach (IFighterView f in a.Fighters)
                Assert.That(Frozen((FighterBase)f), Is.True, "everyone stands still");
            TickFor(a, Arena.RESULTS_DELAY_VOID_S + 0.1);
            Assert.That(screens.Calls.FindAll(c => c == "ShowResults"), Has.Count.EqualTo(1), "the results after RESULTS_DELAY_VOID_S");
            Assert.That(screens.Shown["invalid"], Is.EqualTo(true));
            Assert.That(screens.Shown["won"], Is.EqualTo(false));
            Assert.That(screens.Shown["xp"], Is.EqualTo(0L));
            Assert.That(game.Profile.Get("xp", 0L), Is.EqualTo(xp), "no XP");
            Assert.That(((System.Collections.IList)game.Profile["history"]).Count, Is.EqualTo(history), "nothing in the profile");
        }

        [Test]
        public void ACleanMatchStartsItsPrepForEveryTeamSize([Values(1, 2, 4)] int playersATeam)
        {
            var guard = new Guard("test", "dev", null, null, log);
            Services.Register(guard);
            guard.Flag("save");                         // (a profile that was changed: its own rule, not the match's)
            Arena a = playersATeam == 1
                ? Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, false)
                : NewTeam(playersATeam);
            TickFor(a, 0.1);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(a.Invalid, Is.False);
        }

        // ---------------------------------------------------------------- fakes

        /// <summary>One AddTeamFeed line.</summary>
        sealed class FeedLine
        {
            public string Killer, Victim, Weapon, Icon, Verb;
            public bool KillerAlly, VictimAlly, Headshot, Mine;
        }

        /// <summary>MatchHud with each team feed line kept (newest first, as hud.gd's _kill_feed).</summary>
        sealed class TeamFeedHud : IHud
        {
            readonly MatchHud inner = new MatchHud();
            public readonly List<FeedLine> Lines = new List<FeedLine>();
            public List<string> Calls => inner.Calls;

            public event Action PausePressed { add { } remove { } }
            public void Bind(IPlayerControls player, IArenaView arena) => inner.Bind(player, arena);
            public void ReloadLayout() => inner.ReloadLayout();
            public void ReleaseAll() => inner.ReleaseAll();
            public bool ControlsShown() => inner.ControlsShown();
            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "") =>
                inner.ShowCenter(text, seconds, color, fsize, sub);
            public void ShowRoundBanner(int roundIndex, string area, string sub = "") => inner.ShowRoundBanner(roundIndex, area, sub);
            public void SkipRoundBanner() => inner.SkipRoundBanner();
            public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") =>
                inner.ShowBreak(title, mine, theirs, won, nextRound, area, sub);
            public string BreakStep() => inner.BreakStep();
            public int BreakScore(bool mine) => inner.BreakScore(mine);
            public void ShowResult(string title, string sub = "", float delay = -1f) => inner.ShowResult(title, sub, delay);
            public string ResultTitle() => inner.ResultTitle();
            public bool ResultWon() => inner.ResultWon();
            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) =>
                inner.OpenWeaponPick(options, preselect, seconds, onPick, cooldown, strip);
            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) =>
                inner.WatchWeaponPick(options, seconds, picker, cooldown, strip);
            public void CloseWeaponPick() => inner.CloseWeaponPick();
            public string WeaponPicking() => inner.WeaponPicking();
            public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine,
                string verb = "") => inner.AddKillFeed(killer, victim, weaponName, weaponIcon, headshot, mine, verb);

            public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName,
                string weaponIcon, bool headshot, bool mine, string verb = "")
            {
                Lines.Insert(0, new FeedLine
                {
                    Killer = killer, KillerAlly = killerAlly, Victim = victim, VictimAlly = victimAlly, Weapon = weaponName,
                    Icon = weaponIcon, Headshot = headshot, Mine = mine, Verb = verb,
                });
                inner.AddTeamFeed(killer, killerAlly, victim, victimAlly, weaponName, weaponIcon, headshot, mine, verb);
            }

            public (IFighterView by, IFighterView victim) Who;
            public void FeedFighters(IFighterView killer, IFighterView victim) => Who = (killer, victim);

            public void KnockBanner(string victimName) => inner.KnockBanner(victimName);
            public void KillBanner(string victimName, bool headshot) => inner.KillBanner(victimName, headshot);
            public void OutBanner(string victimName, string cause) => inner.OutBanner(victimName, cause);
            public string BannerKind() => inner.BannerKind();
            public void ConfirmKill(Vector3 pos) => inner.ConfirmKill(pos);
            public void Reveal(IFighterView f, float seconds = 2.5f) => inner.Reveal(f, seconds);
            public void ShotHeard(IFighterView f) => inner.ShotHeard(f);
            public void GunAlert(IFighterView f) => inner.GunAlert(f);
            public void Footstep(IFighterView f) => inner.Footstep(f);
            public bool OnScreen(Vector3 p) => inner.OnScreen(p);
            public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) => inner.AddDamageDir(fromPos, amount, attacker);
            public float ButtonDistance(Vector2 pos) => inner.ButtonDistance(pos);
            public float FireScale() => inner.FireScale();
            public string HitKind() => inner.HitKind();
            public Rect ScoreRect() => inner.ScoreRect();
            public string SpectateFriendState(IFighterView who) => inner.SpectateFriendState(who);
            public bool SpectateAddFriend() => inner.SpectateAddFriend();

            public bool MatchOver
            {
                get => inner.MatchOver;
                set => inner.MatchOver = value;
            }

            public float TipsTime
            {
                get => inner.TipsTime;
                set => inner.TipsTime = value;
            }

            public int FeedLines
            {
                get => inner.FeedLines;
                set => inner.FeedLines = value;
            }

            public bool EditorMode
            {
                get => inner.EditorMode;
                set => inner.EditorMode = value;
            }

            public string SelectedId
            {
                get => inner.SelectedId;
                set => inner.SelectedId = value;
            }

            public GDict Layout => inner.Layout;

            public Rect EditorPanel
            {
                get => inner.EditorPanel;
                set => inner.EditorPanel = value;
            }
        }

        /// <summary>The results and the pause menu over the match: each call kept, the results shown.</summary>
        sealed class TeamScreens : IMatchScreens
        {
            public readonly List<string> Calls = new List<string>();
            public GDict Shown;
            Action closed;

            public bool PauseOpen { get; private set; }

            public void ShowResults(GDict result, Arena arena)
            {
                Shown = result;
                Calls.Add("ShowResults");
            }

            public void OpenPause(Arena arena, Action whenClosed)
            {
                PauseOpen = true;
                closed = whenClosed;
                Calls.Add("OpenPause");
            }

            public void ClosePause()
            {
                Calls.Add("ClosePause");
                if (!PauseOpen)
                    return;
                PauseOpen = false;
                closed?.Invoke();
            }

            public void AppPaused() => Calls.Add("AppPaused");
            public void Back() => Calls.Add("Back");
        }
    }
}
