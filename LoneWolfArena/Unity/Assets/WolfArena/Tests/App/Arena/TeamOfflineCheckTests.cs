using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/squad STEP 3): tests/team_offline_check.gd, TRAINING GROUND DUO and SQUAD on this phone in the
    /// TeamArena scene, in the engine's own frame loop at Engine.time_scale 3 (the waits are real seconds, as autotest.gd's).
    /// A SQUAD scripted through its rules with the bots held still: an ally in the crosshair gets no assist and no red
    /// crosshair (an enemy there does); friendly fire takes nothing and a fighter's own frag still hurts; a knock comes
    /// before any elimination; the player revives a knocked bot teammate, which stands up with REVIVE_HP after REVIVE_S;
    /// the pause menu pauses this offline match; the player knocked has no gun, finished is out, and the camera then
    /// follows a teammate still UP; a bleed-out is the knocker's kill; three enemies knocked do not end the round, the
    /// last one UP down wipes their team, and a teammate knocked at the round's end stands up in the next round, played to
    /// 2-0; the results hold 8 rows and the profile counts the match as TRAINING. Then a DUO: the kill feed's zone and
    /// bleed-out lines read right; a bot revives its knocked teammate and the bots play it to its results (the brain
    /// lane's: ignored until it merges). No damage is ever taken from a teammate. LW_ROUNDS_TO_WIN=1 is SetRoundsToWin(1).
    /// The HUD is a recording one (ArenaEntry.NewHud): the player stands still unless the test moves it.
    /// </summary>
    public class TeamOfflineCheckTests
    {
        Func<Transform, IHud> hudBefore;
        string folder;
        GameState game;
        CheckHud hud;
        TeamArenaEntry entry;
        int knocks;
        int outsBeforeKnock;
        readonly List<string> allyHits = new List<string>();

        [SetUp]
        public void SetUp()
        {
            hudBefore = ArenaEntry.NewHud;
            hud = null;
            entry = null;
            ArenaEntry.NewHud = t => hud = new CheckHud();
            ResetServices();
            knocks = 0;
            outsBeforeKnock = 0;
            allyHits.Clear();
            folder = PlatformTestKit.NewFolder();
            game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();                 // (a running game's settings: the fight start's own pick saves last_pick)
            Services.Register(game);
        }

        // Services has no single Unregister: the tests' reset, as TeamArenaSceneTests' (the next AppRoot.Start registers again)
        static void ResetServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        [UnityTearDown]
        public IEnumerator PutBack()
        {
            Time.timeScale = 1f;
            if (entry != null)
                Object.Destroy(entry.gameObject);       // the match goes with its scene's entry (nothing plays on)
            entry = null;
            yield return null;
            ArenaEntry.NewHud = hudBefore;
            ResetServices();
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        // autotest.gd wait(s): real seconds
        static WaitForSecondsRealtime Wait(float seconds) => new WaitForSecondsRealtime(seconds);

        // autotest.gd wait_for_phase(arena, want, timeout)
        static IEnumerator WaitForPhase(Arena a, ArenaPhase want, float timeout)
        {
            float t = 0f;
            while (a.Phase != want && t < timeout)
            {
                yield return Wait(0.1f);
                t += 0.1f;
            }
        }

        static string NameOf(FighterBase f) => ((IFighterView)f).DisplayName;

        // _start(size): Game.team_match = offline_match(size, "training", 1); goto_arena; Engine.time_scale 3; the fight
        IEnumerator StartMatch(int size, Action<Arena> found)
        {
            game.TeamMatch = TeamRules.OfflineMatch(size, "training", 1, "ME", "default");
            Assert.That(GameScenes.ArenaScene(game.TeamMatch), Is.EqualTo(SceneNames.TeamArena), "game.gd arena_scene: a team match");
            yield return SceneManager.LoadSceneAsync(SceneNames.TeamArena, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<TeamArenaEntry>();
                if (entry != null && entry.Arena != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "TeamArenaEntry builds the team arena");
                yield return null;
            }
            Arena arena = entry.Arena;
            Assert.That(entry.Hud, Is.SameAs(hud), "the recording HUD is bound");
            arena.SetRoundsToWin(1);                    // LW_ROUNDS_TO_WIN=1
            Watch(arena);
            Time.timeScale = 3f;
            yield return WaitForPhase(arena, ArenaPhase.Fight, 40f);
            found(arena);
        }

        // fighter.gd's damaged(amount, from_pos, headshot, attacker) on any fighter: FighterBase's own delegate, which the
        // player hands out as its Damaged event and a bot does not hand out at all, so the test hooks it itself
        static readonly FieldInfo DamagedField =
            typeof(FighterBase).GetField("damaged", BindingFlags.Instance | BindingFlags.NonPublic);

        static void OnDamaged(FighterBase f, Action<float, Vector3, bool, IFighterView> hook)
        {
            Assert.That(DamagedField, Is.Not.Null, "FighterBase keeps fighter.gd's damaged in its `damaged` field");
            var was = (Action<float, Vector3, bool, IFighterView>)DamagedField.GetValue(f);
            DamagedField.SetValue(f, was + hook);
        }

        // _watch(arena): every fighter's damage from a teammate (any amount, the knock HP's too), the knocks, and anyone
        // out before the first knock
        void Watch(Arena arena)
        {
            for (int i = 0; i < arena.Fighters.Count; i++)
            {
                var f = (FighterBase)arena.Fighters[i];
                OnDamaged(f, (amount, from, head, attacker) =>
                {
                    if (attacker is FighterBase a && a != f && a.Team == f.Team && amount > 0f)
                        allyHits.Add(NameOf(f) + " took " + amount.ToString("0", CultureInfo.InvariantCulture) + " from teammate " + NameOf(a));
                });
                f.KnockedDown += (victim, killer, head) =>
                {
                    knocks++;
                    if (killer != null && killer != victim && killer.Team == victim.Team)
                        allyHits.Add(NameOf(victim) + " knocked by teammate " + NameOf(killer));
                };
                f.Died += (victim, killer, head) =>
                {
                    if (knocks == 0)
                        outsBeforeKnock++;
                    if (killer != null && killer != victim && killer.Team == victim.Team)
                        allyHits.Add(NameOf(victim) + " out by teammate " + NameOf(killer));
                };
            }
        }

        // _aim_at(p, point): the player's aim from its eyes at `point` (Unity space), in Godot's radians
        static void AimAt(Arena arena, Player p, Vector3 point)
        {
            GVec3 d = GodotSpace.ToGodot(arena.transform.InverseTransformDirection(point - p.EyePosition()).normalized);
            p.AimYaw = Math.Atan2(-d.x, -d.z);
            p.AimPitch = Math.Asin(Math.Max(-1.0, Math.Min(1.0, d.y)));
        }

        // Basis(Vector3.UP, yaw) * v (Godot space)
        static GVec3 Turn(double yaw, GVec3 v) =>
            new GVec3((float)(v.x * Math.Cos(yaw) + v.z * Math.Sin(yaw)), v.y, (float)(-v.x * Math.Sin(yaw) + v.z * Math.Cos(yaw)));

        static void FreezeBots(Arena arena)
        {
            for (int i = 0; i < arena.Fighters.Count; i++)
                if (arena.Fighters[i] is Bot b)
                    b.Frozen = true;
        }

        static bool Standing(FighterBase f) =>
            f is Player p ? p.Stance == (int)MotionStance.Stand : ((Bot)f).Motion.Stance == MotionStance.Stand;

        static GDict ModeCounts(GameState g, string mode) =>
            g.Profile.Get("modes") is GDict modes && modes.Get(mode) is GDict m ? m : new GDict();

        [UnityTest]
        public IEnumerator ASquadPlayedThroughItsRulesToTheResults()
        {
            Arena arena = null;
            yield return StartMatch(4, a => arena = a);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "TRAINING SQUAD reaches the fight");
            Player p = arena.Player;
            IReadOnlyList<FighterBase> mates = arena.Members(p.Team);
            IReadOnlyList<FighterBase> foes = arena.Members(1 - p.Team);
            Assert.That(arena.Fighters, Has.Count.EqualTo(8), "8 fighters");
            Assert.That(mates, Has.Count.EqualTo(4), "4 a team");
            Assert.That(foes, Has.Count.EqualTo(4));
            FreezeBots(arena);
            var a1 = (Bot)arena.SlotFighter(1);
            var e4 = (Bot)foes[0];

            // The crosshair: an ally there gets nothing, an enemy there gets the assist.
            double yaw = p.AimYaw;
            GVec3 spot = arena.ClosestNavPoint(GodotSpace.ToGodot(p.transform.localPosition) + Turn(yaw, new GVec3(0f, 0f, -1f)) * 7f);
            Vector3 eHome = e4.transform.localPosition;
            foreach (Bot who in new[] { a1, e4 })
            {
                who.Place(GodotSpace.ToUnity(spot));
                yield return Wait(0.1f);
                AimAt(arena, p, who.ChestPosition());
                yield return Wait(0.4f);
                AimAt(arena, p, who.ChestPosition());
                yield return Wait(0.2f);
                FighterBase tgt = p.AssistTarget;
                if (who == a1)
                {
                    Assert.That(tgt, Is.Null, "an ally in the crosshair got the aim assist");
                    Assert.That(p.CrosshairOnTarget, Is.False, "an ally in the crosshair got the red crosshair");
                }
                else
                {
                    Assert.That(tgt == e4 || p.CrosshairOnTarget, Is.True, "an enemy in the crosshair got no assist (the check itself is off)");
                }
                who.Place(who == e4 ? eHome
                    : p.transform.localPosition + GodotSpace.ToUnity(Turn(p.AimYaw, new GVec3(1.3f, 0f, 0f))));
            }
            yield return Wait(0.2f);

            // Friendly fire off, the own frag still hurts.
            Assert.That(a1.TakeDamage(50.0, "body", p, p.transform.position), Is.EqualTo(0.0), "friendly fire took HP");
            Assert.That(a1.Hp, Is.EqualTo((float)FighterRules.MAX_HP), "friendly fire took HP");
            Assert.That(p.TakeDamage(10.0, "body", p, p.transform.position, "frag"), Is.GreaterThan(0.0), "the player's own frag did not hurt");

            // A knock, then the player's revive.
            a1.TakeDamage(9999.0, "head", e4, e4.transform.position);
            yield return Wait(0.2f);
            Assert.That(a1.Knocked && a1.IsAlive, Is.True, "a teammate down with others UP is KNOCKED");
            Assert.That(arena.StatusOf(a1), Is.EqualTo("knocked"));
            Assert.That(e4.Knocks, Is.EqualTo(1), "the knock is " + NameOf(e4) + "'s");
            Assert.That(arena.ReviveCandidate(p), Is.SameAs(a1), "the knocked teammate next to the player is the revive candidate");
            Assert.That(arena.StartRevive(p, a1), Is.True, "the player starts the revive");
            float started = Time.realtimeSinceStartup;
            float t = 0f;
            while (a1.Knocked && t < 6f)
            {
                yield return Wait(0.1f);
                t += 0.1f;
            }
            float took = Time.realtimeSinceStartup - started;
            Assert.That(a1.Knocked, Is.False, "the revive stood the teammate up");
            Assert.That(a1.Hp, Is.EqualTo((float)TeamRules.REVIVE_HP), "with REVIVE_HP");
            Assert.That(p.Revives, Is.EqualTo(1), "the player's revive counted");
            Assert.That(took, Is.GreaterThanOrEqualTo((float)(TeamRules.REVIVE_S / 3.0 - 0.3)), "the revive is not quicker than REVIVE_S");

            // The pause menu pauses an offline match.
            arena.OpenPause();
            yield return Wait(0.3f);
            bool paused = arena.Paused && Time.timeScale == 0f;
            arena.ClosePause();
            yield return Wait(0.3f);
            Assert.That(paused, Is.True, "the pause menu pauses this offline match");
            Assert.That(arena.Paused, Is.False, "closed, it does not stay paused");
            Assert.That(Time.timeScale, Is.EqualTo(3f), "the time scale it had");

            // The player knocked (no gun), finished: out, the camera on a teammate still UP.
            p.TakeDamage(9999.0, "head", e4, e4.transform.position);
            p.SetFiring(true);
            bool fired = p.Firing;
            p.SetFiring(false);
            Assert.That(p.Knocked, Is.True, "the player down with teammates UP is knocked");
            Assert.That(fired, Is.False, "a knocked player can not fire");
            Assert.That(p.PerformShot(p.EyePosition(), Vector3.forward), Is.False, "a knocked player's shot does not go off");
            p.TakeDamage(9999.0, "head", e4, e4.transform.position);
            yield return Wait(0.8f);
            float until = Time.realtimeSinceStartup + 3f;
            while (arena.Spectated() == null && Time.realtimeSinceStartup < until)
                yield return null;
            FighterBase watched = arena.Spectated();
            Assert.That(p.IsAlive, Is.False, "finished: out");
            Assert.That(watched, Is.Not.Null, "once out, the camera follows a teammate");
            Assert.That(watched.Team == p.Team && watched.IsAlive && !watched.Knocked, Is.True, "a teammate still UP");

            // Three enemies knocked: the round goes on; the last one UP down wipes the team (a teammate knocked just
            // before stays down to the round's end: the next round stands it up).
            arena.SetRoundsToWin(2);
            var a2 = (Bot)arena.SlotFighter(2);
            a2.TakeDamage(9999.0, "head", e4, e4.transform.position);
            // Bleeding out (a3's knock HP nearly gone): out, the kill of the one who knocked it.
            var a3 = (Bot)arena.SlotFighter(3);
            int e4Kills = e4.Stats.Kills;
            a3.TakeDamage(9999.0, "head", e4, e4.transform.position);
            a3.KnockHp = 1.0;
            a3.Frozen = false;
            t = 0f;
            while (a3.IsAlive && t < 3f)
            {
                yield return Wait(0.05f);
                t += 0.05f;
            }
            Assert.That(a3.IsAlive, Is.False, "a knocked fighter bleeds out");
            Assert.That(a3.LastHitCause, Is.EqualTo("bleed"));
            Assert.That(e4.Stats.Kills, Is.EqualTo(e4Kills + 1), "as the knocker's kill");
            for (int i = 1; i < foes.Count; i++)
                foes[i].TakeDamage(9999.0, "head", a1, a1.transform.position);
            yield return Wait(0.3f);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "the round goes on while the other team has a fighter UP");
            for (int i = 1; i < foes.Count; i++)
                Assert.That(foes[i].Knocked, Is.True, "enemies down with a teammate UP are knocked");
            e4.TakeDamage(9999.0, "head", a1, a1.transform.position);
            yield return Wait(0.1f);
            for (int i = 0; i < foes.Count; i++)
                Assert.That(foes[i].IsAlive, Is.False, "the last one UP down wipes the team");
            Assert.That(a1.Stats.Kills, Is.EqualTo(4), NameOf(a1) + "'s kills");
            Assert.That(a1.Knocks, Is.EqualTo(3), NameOf(a1) + "'s knocks");
            t = 0f;
            while (arena.Phase == ArenaPhase.Fight && t < 3f)
            {
                yield return Wait(0.05f);
                t += 0.05f;
            }
            Assert.That(a2.Knocked, Is.True, "a teammate knocked at the round's end stays down");
            Assert.That(arena.TeamScore, Is.EqualTo(new[] { 1, 0 }), "round 1 goes to the player's team");
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Break));

            // Round 2: everyone back on their feet, then the other team wiped again.
            t = 0f;
            while (!(arena.Phase == ArenaPhase.Prep && arena.RoundIndex == 2) && t < 20f)
            {
                yield return Wait(0.2f);
                t += 0.2f;
            }
            Time.timeScale = 3f;                        // (_reset_round sets it back to 1)
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep), "round 2's prep");
            Assert.That(arena.RoundIndex, Is.EqualTo(2));
            for (int i = 0; i < arena.Fighters.Count; i++)
            {
                var f = (FighterBase)arena.Fighters[i];
                Assert.That(f.IsAlive && !f.Knocked, Is.True, NameOf(f) + " is up again");
                Assert.That(Standing(f), Is.True, NameOf(f) + " stands");
                Assert.That(f.Hp, Is.EqualTo((float)FighterRules.MAX_HP), NameOf(f) + " has full HP");
            }
            yield return WaitForPhase(arena, ArenaPhase.Fight, 30f);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "round 2's fight");
            FreezeBots(arena);
            for (int i = 1; i < foes.Count; i++)
                foes[i].TakeDamage(9999.0, "head", a1, a1.transform.position);
            e4.TakeDamage(9999.0, "head", a1, a1.transform.position);
            t = 0f;
            while (!arena.ResultShown && t < 20f)
            {
                yield return Wait(0.25f);
                t += 0.25f;
            }
            Time.timeScale = 1f;
            GDict r = game.LastResult;
            GDict training = ModeCounts(game, "training");
            Assert.That(arena.ResultShown, Is.True, "the SQUAD match ends in its results");
            Assert.That(GV.Truthy(r.Get("won", false)) && GV.Truthy(r.Get("team", false)), Is.True, "a win with team results");
            Assert.That(arena.TeamScore, Is.EqualTo(new[] { 2, 0 }), "2-0");
            Assert.That(r.Get("rows") as List<object>, Has.Count.EqualTo(8), "the results' rows");
            Assert.That(GV.Str(r.Get("mode_id", "")), Is.EqualTo("training"));
            Assert.That(GV.Int(training.Get("matches", 0L)), Is.EqualTo(1L), "the profile's TRAINING count");
            Assert.That(outsBeforeKnock, Is.EqualTo(0), "someone was out before any knock");
            Assert.That(allyHits, Is.Empty, "no damage from a teammate");
        }

        [UnityTest]
        public IEnumerator ADuosKillFeedReadsTheZoneAndTheBleedOut()
        {
            Arena arena = null;
            yield return StartMatch(2, a => arena = a);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "TRAINING DUO reaches the fight");
            Assert.That(arena.Fighters, Has.Count.EqualTo(4));
            FreezeBots(arena);
            IReadOnlyList<FighterBase> foes = arena.Members(1 - arena.Player.Team);
            // The kill feed with nobody to credit: the zone names no gun, a bleed-out reads "<name> BLED OUT"; a bleed-out
            // after a knock credits the knocker.
            arena.Feed(null, foes[1], "zone", false, "KNOCKED");
            FeedLine zone = hud.Lines[0];
            arena.Feed(null, foes[1], "bleed", false, "");
            FeedLine bleed = hud.Lines[0];
            arena.Feed(arena.Player, foes[1], "bleed", false, "");
            FeedLine credit = hud.Lines[0];
            Assert.That(zone.Killer, Is.EqualTo("ZONE"), "the zone's knock line names the zone");
            Assert.That(zone.Verb, Is.EqualTo("KNOCKED"));
            Assert.That(zone.Weapon, Is.EqualTo(""), "and no gun");
            Assert.That(bleed.Killer, Is.EqualTo(NameOf(foes[1])), "a bleed-out with no knocker reads <name> BLED OUT");
            Assert.That(bleed.Verb, Is.EqualTo("BLED OUT"));
            Assert.That(bleed.Victim, Is.EqualTo(""));
            Assert.That(credit.Killer, Is.EqualTo(NameOf(arena.Player)), "a bleed-out after a knock credits the knocker");
            Assert.That(credit.Victim, Is.EqualTo(NameOf(foes[1])));
            Assert.That(allyHits, Is.Empty, "no damage from a teammate");
        }

        // TODO(brain): the brain lane's Bot.Brain.cs (ulane/brain) has the bots' own play (Think); until it merges they
        // stand still, and this part of team_offline_check.gd waits for it.
        static bool BotsThink() =>
            typeof(Bot).GetMember("Think", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Length > 0;

        [UnityTest]
        public IEnumerator ADuoBotRevivesItsMateAndTheBotsPlayItToTheResults()
        {
            if (!BotsThink())
                Assert.Ignore("TODO(brain): a bot's revive and the bots' own play need the brain lane's Bot.Brain.cs");
            Arena arena = null;
            yield return StartMatch(2, a => arena = a);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "TRAINING DUO reaches the fight");
            // A bot revives its knocked teammate when no enemy is in sight (the others held still).
            IReadOnlyList<FighterBase> foes = arena.Members(1 - arena.Player.Team);
            FreezeBots(arena);
            foes[0].TakeDamage(9999.0, "head", arena.Player, arena.Player.transform.position);
            ((Bot)foes[1]).Frozen = false;
            float t = 0f;
            while (foes[0].Knocked && t < 8f)
            {
                yield return Wait(0.1f);
                t += 0.1f;
            }
            Assert.That(foes[0].Knocked, Is.False, "a bot revives its knocked teammate");
            Assert.That(foes[0].Hp, Is.EqualTo((float)TeamRules.REVIVE_HP), "with REVIVE_HP");
            Assert.That(foes[1].Revives, Is.EqualTo(1), "the bot's revive counted");
            // Then the bots play it to its end.
            for (int i = 0; i < arena.Fighters.Count; i++)
                if (arena.Fighters[i] is Bot b)
                    b.Frozen = false;
            t = 0f;
            while (!arena.ResultShown && t < 70f)
            {
                yield return Wait(0.5f);
                t += 0.5f;
            }
            Time.timeScale = 1f;
            Assert.That(arena.ResultShown, Is.True, "the DUO match plays to its results");
            Assert.That(game.LastResult.Get("rows") as List<object>, Has.Count.EqualTo(4), "the results' rows");
            Assert.That(GV.Int(game.Profile.Get("matches", 0L)), Is.EqualTo(1L), "the match counted (a fresh profile)");
            Assert.That(allyHits, Is.Empty, "no damage from a teammate");
        }

        // ---------------------------------------------------------------- fakes

        /// <summary>One AddTeamFeed line (hud.gd _kill_feed's entry).</summary>
        sealed class FeedLine
        {
            public string Killer, Victim, Weapon, Icon, Verb;
            public bool KillerAlly, VictimAlly, Headshot, Mine;
        }

        /// <summary>
        /// The match's HUD as this check reads it: the kill feed's lines (newest first, as hud.gd's _kill_feed) and the
        /// calls the arena makes; it drives nothing (the player stands still unless the test moves it).
        /// </summary>
        sealed class CheckHud : IHud
        {
            public readonly List<string> Calls = new List<string>();
            public readonly List<FeedLine> Lines = new List<FeedLine>();
            string resultTitle = "";

            public event Action PausePressed { add { } remove { } }

            public void Bind(IPlayerControls player, IArenaView arena) => Calls.Add("Bind");
            public void ReloadLayout() => Calls.Add("ReloadLayout");
            public void ReleaseAll() => Calls.Add("ReleaseAll");
            public bool ControlsShown() => true;
            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "") => Calls.Add("ShowCenter " + text);
            public void ShowRoundBanner(int roundIndex, string area, string sub = "") => Calls.Add("ShowRoundBanner");
            public void SkipRoundBanner() => Calls.Add("SkipRoundBanner");

            public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") =>
                Calls.Add("ShowBreak " + title);

            public string BreakStep() => "";
            public int BreakScore(bool mine) => 0;

            public void ShowResult(string title, string sub = "", float delay = -1f)
            {
                Calls.Add("ShowResult " + title);
                resultTitle = title;
            }

            public string ResultTitle() => resultTitle;
            public bool ResultWon() => false;

            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) => Calls.Add("OpenWeaponPick");

            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) => Calls.Add("WatchWeaponPick");

            public void CloseWeaponPick() => Calls.Add("CloseWeaponPick");
            public string WeaponPicking() => "";

            public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "") =>
                Calls.Add("AddKillFeed");

            public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName, string weaponIcon,
                bool headshot, bool mine, string verb = "")
            {
                Calls.Add("AddTeamFeed");
                Lines.Insert(0, new FeedLine
                {
                    Killer = killer, KillerAlly = killerAlly, Victim = victim, VictimAlly = victimAlly, Weapon = weaponName,
                    Icon = weaponIcon, Headshot = headshot, Mine = mine, Verb = verb,
                });
            }

            public void KnockBanner(string victimName) => Calls.Add("KnockBanner");
            public void KillBanner(string victimName, bool headshot) => Calls.Add("KillBanner");
            public void OutBanner(string victimName, string cause) => Calls.Add("OutBanner");
            public string BannerKind() => "";
            public void ConfirmKill(Vector3 pos) => Calls.Add("ConfirmKill");
            public void Reveal(IFighterView f, float seconds = 2.5f) => Calls.Add("Reveal");
            public void ShotHeard(IFighterView f) => Calls.Add("ShotHeard");
            public void GunAlert(IFighterView f) => Calls.Add("GunAlert");
            public void Footstep(IFighterView f) => Calls.Add("Footstep");
            public bool OnScreen(Vector3 p) => false;
            public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) => Calls.Add("AddDamageDir");
            public float ButtonDistance(Vector2 pos) => float.MaxValue;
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
    }
}
