// Brain lane: tests/rounds_check.gd (main b2353d6) in PlayMode, on the world lane's map in a scene of its own, in the
// engine's own frame loop: a counted match against the bot played to LW_ROUNDS_TO_WIN=2, then a second one quit with
// QUIT MATCH, over the app's own GameState in a folder of the test's own (a new profile), the in-match pause menu of
// the UI lane (MatchScreens), a scene flow that only writes down the way to the lobby, and a stand-in for the results
// screen (the match only has to open it).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (brain lane STEP 3): tests/rounds_check.gd. A match over several rounds against the bot (LW_ROUNDS_TO_WIN=2):
    /// each round ends with an elimination; the next one puts both back at their spawns with full HP, items, hit zones and
    /// the full kit (the gun in hand, the sidearm spent in round 1 refilled); the gun is picked every two rounds by
    /// alternating sides (round 3 is the bot's pick, and both hold that gun, never the one of rounds 1-2, which rests on its
    /// cooldown); each fight starts in stage 1 of the two-stage clock (00:20); the player's elimination in round 2 fills the
    /// ELIMINATED BY card (the bot, its gun, the 200 damage it dealt); the match ends at 2 wins with the right result, which
    /// the profile's HISTORY and CAREER hold as played (the app sent to the background before the results records it at
    /// once, and the results still open without counting it twice). Then a second match, quit with QUIT MATCH in round 2:
    /// HISTORY says LEFT (a defeat) with the round won before, CAREER counts it, no win. The preps run three times as fast
    /// (rounds_check.gd's Engine.time_scale 3.0, set again after each break: _next_round puts it back to 1).
    /// </summary>
    public class RoundsCheckSceneTests
    {
        const float PhaseWaitS = 90f;      // the longest wait for a phase (real seconds: a break is 10.5 s of real time)

        Scene scene;
        GameObject root;
        Camera camera;
        string folder;
        string roundsBefore;
        bool swapped;
        GameState gameBefore;
        ISceneFlow flowBefore;
        IPlatform platformBefore;
        readonly List<Arena> arenas = new List<Arena>();
        readonly List<string> lines = new List<string>();

        /// <summary>The app's scene flow as far as the match goes: QUIT MATCH's way to the lobby, written down.</summary>
        sealed class Flow : ISceneFlow
        {
            public int Lobby;
            public void GotoLogin() { }
            public void GotoLobby() => Lobby++;
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneNames.Arena;
        }

        static string N(double v, string format = "F0") => v.ToString(format, CultureInfo.InvariantCulture);

        [UnitySetUp]
        public IEnumerator MakeASceneOfItsOwn()
        {
            if (!Services.TryGet<IUiFonts>(out _))
                UiServices.Register();                   // (the pause menu's fonts, as the Bootstrap's services have them)
            scene = SceneManager.CreateScene("RoundsCheck " + Time.frameCount.ToString(CultureInfo.InvariantCulture));
            SceneManager.SetActiveScene(scene);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(other);     // (as a scene load would: nothing else in play)
            }
            NavMesh.RemoveAllNavMeshData();
            root = new GameObject("RoundsCheckSceneTests");
            camera = new GameObject("RoundsCheckSceneTests camera", typeof(Camera)).GetComponent<Camera>();
            roundsBefore = Environment.GetEnvironmentVariable("LW_ROUNDS_TO_WIN");
        }

        [UnityTearDown]
        public IEnumerator RemoveTheScene()
        {
            Time.timeScale = 1f;
            Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", roundsBefore);
            foreach (Arena a in arenas)
                if (a != null && a.Map is IDisposable map)
                    map.Dispose();
            arenas.Clear();
            Object.Destroy(root);
            Object.Destroy(camera.gameObject);
            yield return null;
            NavMesh.RemoveAllNavMeshData();
            if (swapped)
            {
                swapped = false;
                if (gameBefore != null && flowBefore != null && platformBefore != null)
                {
                    Services.Register(gameBefore);
                    Services.Register(flowBefore);
                    Services.Register(platformBefore);
                }
                else
                {
                    // Services has no single Unregister: the tests' reset (PLAN 2.2), as ArenaPracticeSceneTests does; the
                    // next AppRoot.Start registers again.
                    Services.Reset();
                    AppRoot.ResetForTests();
                    Pump.ResetForTests();
                }
            }
            PlatformTestKit.RemoveFolder(folder);
            folder = null;
            foreach (string line in lines)
                Debug.Log("WolfArena test: ROUNDS " + line);
            lines.Clear();
        }

        /// <summary>
        /// Game.goto_arena(): the TRAINING GROUND against the bot, counted (the scene's arena, built here: ArenaEntry still
        /// builds the dummy's), the pause menu and the results over it; the previous match's arena gone first.
        /// </summary>
        Arena NewMatch(List<int> results)
        {
            foreach (Arena a in arenas)
            {
                if (a == null)
                    continue;
                if (a.Map is IDisposable map)
                    map.Dispose();
                Object.Destroy(a.transform.parent.gameObject);
            }
            arenas.Clear();
            var holder = new GameObject("RoundsCheck match");
            holder.transform.SetParent(root.transform, false);
            Arena arena = Arena.Create(holder.transform, new MapBuilder(), camera, null, false);
            var screens = new MatchScreens(holder.transform);
            screens.Results = (result, by, layer, canvas) => results.Add(1);     // (the results screen: the UI lane's)
            arena.Screens = screens;
            arenas.Add(arena);
            return arena;
        }

        // at.wait_for_phase(arena, phase, s), the preps three times as fast
        static IEnumerator WaitForPhase(Arena arena, ArenaPhase phase)
        {
            float until = Time.realtimeSinceStartup + PhaseWaitS;
            while (arena.Phase != phase && Time.realtimeSinceStartup < until)
            {
                if (arena.Phase == ArenaPhase.Prep && !arena.Paused)
                    Time.timeScale = 3f;
                yield return null;
            }
        }

        static IList History(GameState game) => (IList)game.Profile["history"];

        // _last_match(): the profile's newest HISTORY entry ({} when there is none)
        static GDict LastMatch(GameState game)
        {
            IList h = History(game);
            return h.Count > 0 ? (GDict)h[0] : new GDict();
        }

        static long P(GameState game, string key) => GV.Int(game.Profile.Get(key, 0L));

        static string Text(GDict d, string key) => d.Get(key, "") is string s ? s : "";

        static long Num(GDict d, string key) => GV.Int(d.Get(key, 0L));

        Vector3 Local(Arena arena, Vector3 world) => arena.transform.InverseTransformPoint(world);

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator AMatchOverRoundsAndAMatchQuitInRoundTwoGoIntoTheProfileAsPlayed()
        {
            // the app's services as AppRoot registers them (RegisterPlatform, RegisterData), the profile a new one
            var log = new Log();
            folder = PlatformTestKit.NewFolder();
            Services.TryGet(out gameBefore);
            Services.TryGet(out flowBefore);
            Services.TryGet(out platformBefore);
            swapped = true;
            Services.Register<IPlatform>(Platform.ForThisApp(log));     // (the Editor is no exported game: LW_ROUNDS_TO_WIN counts)
            var game = new GameState(new FileStore(folder, log), null, null, log);
            game.LoadAll();
            Services.Register(game);
            var flow = new Flow();
            Services.Register<ISceneFlow>(flow);
            Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", "2");

            var results = new List<int>();
            Arena arena = NewMatch(results);
            Player p = arena.Player;
            Bot b = arena.Bot;
            Assert.That(arena.Practice, Is.False, "a counted match against the bot");
            Assert.That(arena.RoundsToWin, Is.EqualTo(2), "LW_ROUNDS_TO_WIN=2");
            Assert.That(P(game, "matches"), Is.Zero, "a new profile");
            Time.timeScale = 3f;
            string firstGun = "";
            // Round 1: the bot goes down; round 2: the player; round 3 (the bot's pick): the bot.
            for (int r = 1; r <= 3; r++)
            {
                yield return WaitForPhase(arena, ArenaPhase.Fight);
                Assert.That(arena.Phase == ArenaPhase.Fight && arena.RoundIndex == r, Is.True,
                    "round " + r + " started (phase " + arena.Phase + ", round " + arena.RoundIndex + ")");
                string gunP = p.Gun().Id, gunB = b.Gun().Id;
                lines.Add("round " + r + ": hp " + N(p.Hp) + " / " + N(b.Hp) + ", guns " + gunP + " / " + gunB + ", picked "
                    + arena.PickedWeapon + ", score " + arena.ScorePlayer + "-" + arena.ScoreBot);
                if (r > 1)
                {
                    Assert.That(p.Alive && b.Alive && p.Hp >= FighterRules.MAX_HP && b.Hp >= FighterRules.MAX_HP, Is.True,
                        "round " + r + ": the fighters were reset (alive " + p.Alive + "/" + b.Alive + ")");
                    Assert.That(p.Medkits == FighterRules.START_MEDKITS && p.Shields == FighterRules.START_SHIELDS
                        && b.Grenades == FighterRules.START_GRENADES, Is.True, "round " + r + ": the items were refilled");
                    Assert.That(Vector3.Distance(Local(arena, p.transform.position), arena.Map.SpawnA), Is.LessThanOrEqualTo(3f),
                        "round " + r + ": the player back at spawn A");
                    Assert.That(Vector3.Distance(Local(arena, b.transform.position), arena.Map.SpawnB), Is.LessThanOrEqualTo(4f),
                        "round " + r + ": the bot back at spawn B");
                    Assert.That(b.gameObject.layer, Is.EqualTo(Layers.Body), "round " + r + ": the bot's body");
                    foreach (FighterBase f in new FighterBase[] { p, b })
                    {
                        for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
                        {
                            HitZone z = f.ZoneAt(i);
                            Assert.That(z.gameObject.layer == Layers.Hitbox && z.GetComponent<Collider>().enabled, Is.True,
                                "round " + r + ": " + f.name + "'s hit zone " + z.Key + " back on");
                        }
                        WeaponState side = f.WeaponAt(Weapons.SIDE);
                        WeaponDef sideDef = Weapons.DEFS[Weapons.SIDEARM];
                        Assert.That(f.WeaponCount == 3 && f.Current == Weapons.GUN && side.Id == Weapons.SIDEARM
                            && side.Ammo == sideDef.Mag && side.Reserve == sideDef.Reserve, Is.True,
                            "round " + r + ": " + f.name + "'s kit was given back full (" + f.WeaponCount + " weapons, holding "
                            + f.Current + ", sidearm " + side.Ammo + "/" + side.Reserve + ")");
                    }
                }
                Assert.That(gunP, Is.EqualTo(gunB), "round " + r + ": both hold the round's gun");
                if (r == 3)
                    Assert.That(arena.PickedWeapon, Is.Not.Empty, "round 3: the bot picked the gun");
                if (r == 1)
                    firstGun = gunP;
                if (r == 3)
                    Assert.That(gunP, Is.Not.EqualTo(firstGun), "round 3: the bot picked " + gunP + ", which rests after rounds 1-2");
                Assert.That(arena.Stage(), Is.EqualTo(1), "round " + r + ": the fight starts in stage 1");
                string clock = HudDraw.TimeText(arena.StageLeft());
                Assert.That(clock == "00:20" || clock == "00:19", Is.True,
                    "round " + r + ": stage 1's clock at 00:20 (" + clock + ", " + N(arena.StageLeft(), "F1") + " s)");
                if (r == 1)
                {
                    p.SwitchWeapon(Weapons.SIDE);        // the sidearm partly spent: the next round refills it
                    p.WeaponAt(Weapons.SIDE).Ammo = 3;
                    b.SwitchWeapon(Weapons.FISTS);
                }
                yield return new WaitForSeconds(0.6f);
                FighterBase victim = r == 2 ? (FighterBase)p : b;
                FighterBase killer = r == 2 ? (FighterBase)b : p;
                victim.TakeDamage(9999.0, "head", killer, killer.transform.position);
                float until = Time.realtimeSinceStartup + 10f;
                while (arena.Phase == ArenaPhase.Fight && Time.realtimeSinceStartup < until)
                    yield return null;
                if (r == 2)
                {
                    GDict e = arena.EliminatedBy;
                    lines.Add("round 2: eliminated by " + Text(e, "name") + " (" + Text(e, "cause") + ", " + Text(e, "gun") + ", "
                        + Num(e, "damage") + ")");
                    Assert.That(Text(e, "cause"), Is.EqualTo("gun"), "ELIMINATED BY: a gun");
                    Assert.That(Text(e, "name"), Is.EqualTo(b.DisplayName), "ELIMINATED BY: the bot");
                    Assert.That(Num(e, "damage"), Is.EqualTo(200L), "ELIMINATED BY: the 200 damage it dealt");
                    Assert.That(Text(e, "gun"), Is.EqualTo(b.Gun().Def.Name), "ELIMINATED BY: its gun");
                }
            }

            // The app sent to the background in the wait before the results: the decided match is in the profile at once
            // (a phone that never comes back keeps the win); the results still open, once.
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.End), "the last round ended the match");
            arena.AppPaused();
            Assert.That(P(game, "matches") == 1 && P(game, "wins") == 1 && !arena.ResultsOpen
                && Text(LastMatch(game), "result") == "won", Is.True,
                "the match won was recorded when the app went to the background before its results");
            float resultsUntil = Time.realtimeSinceStartup + 30f;
            while (!arena.ResultsOpen && Time.realtimeSinceStartup < resultsUntil)
                yield return null;
            Time.timeScale = 1f;
            lines.Add("result: score " + arena.ScorePlayer + "-" + arena.ScoreBot + ", winner "
                + (ReferenceEquals(arena.Winner, p) ? "player" : "other") + ", won " + GV.Truthy(game.LastResult.Get("won", false)));
            Assert.That(arena.ResultsOpen, Is.True, "the results were shown");
            Assert.That(results.Count, Is.EqualTo(1), "once");
            Assert.That(arena.ScorePlayer == 2 && arena.ScoreBot == 1 && ReferenceEquals(arena.Winner, p)
                && GV.Truthy(game.LastResult.Get("won", false)), Is.True, "the match's result");

            // The profile: the match in HISTORY (once), and CAREER with the player's one death (round 2) and the numbers of
            // their stats (the kills here are scripted, not shot)
            long kills = p.Stats.Kills;
            GDict h = LastMatch(game);
            lines.Add("history: " + Text(h, "result") + " " + Num(h, "score") + "-" + Num(h, "enemy_score") + "; matches "
                + P(game, "matches") + ", wins " + P(game, "wins") + ", deaths " + P(game, "deaths") + ", rounds "
                + P(game, "rounds_won") + "-" + P(game, "rounds_lost"));
            Assert.That(History(game).Count, Is.EqualTo(1), "one HISTORY entry: the results did not count it again");
            Assert.That(Text(h, "result"), Is.EqualTo("won"));
            Assert.That(Text(h, "mode"), Is.EqualTo("training"));
            Assert.That(Text(h, "enemy"), Is.EqualTo(game.CleanName(b.DisplayName)));
            Assert.That(Text(h, "id"), Is.EqualTo(""));
            Assert.That(Num(h, "score"), Is.EqualTo(2L));
            Assert.That(Num(h, "enemy_score"), Is.EqualTo(1L));
            Assert.That(Num(h, "kills"), Is.EqualTo(kills));
            Assert.That(P(game, "matches") == 1 && P(game, "wins") == 1 && P(game, "deaths") == 1 && P(game, "kills") == kills
                && P(game, "rounds_won") == 2 && P(game, "rounds_lost") == 1, Is.True, "CAREER counts the match as played");

            // QUIT MATCH in round 2 of the next match (round 1 won).
            arena = NewMatch(results);
            p = arena.Player;
            b = arena.Bot;
            Assert.That(arena.RoundsToWin, Is.EqualTo(2));
            Time.timeScale = 3f;
            yield return WaitForPhase(arena, ArenaPhase.Fight);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "the second match's fight");
            yield return new WaitForSeconds(0.6f);
            b.TakeDamage(9999.0, "head", p, p.transform.position);
            float round2 = Time.realtimeSinceStartup + PhaseWaitS;
            while (!(arena.Phase == ArenaPhase.Fight && arena.RoundIndex == 2) && Time.realtimeSinceStartup < round2)
            {
                if (arena.Phase == ArenaPhase.Prep)
                    Time.timeScale = 3f;
                yield return null;
            }
            Time.timeScale = 1f;
            Assert.That(arena.RoundIndex, Is.EqualTo(2), "the second match reached round 2");
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            kills += p.Stats.Kills;
            arena.OpenPause();
            yield return new WaitForSecondsRealtime(0.3f);          // (the pause: the match stands still, Time.timeScale 0)
            var screens = (MatchScreens)arena.Screens;
            PauseMenu pm = screens.Menu;
            Assert.That(pm, Is.Not.Null, "the pause menu");
            Assert.That(pm.name, Is.EqualTo("PauseMenu"));
            var quit = pm.Q<UiButton>("Quit");
            Assert.That(quit, Is.Not.Null, "the in-match settings have QUIT MATCH");
            quit.EmitPressed();                                      // QUIT MATCH: a counted match asks first
            yield return new WaitForSecondsRealtime(0.3f);
            var quitOk = pm.Q<UiButton>("ConfirmOk");
            Assert.That(quitOk, Is.Not.Null, "QUIT MATCH against a bot asks first");
            Assert.That(flow.Lobby, Is.Zero, "nothing left before the answer");
            quitOk.EmitPressed();
            float lobbyUntil = Time.realtimeSinceStartup + 20f;
            while (flow.Lobby == 0 && Time.realtimeSinceStartup < lobbyUntil)
                yield return null;
            Assert.That(flow.Lobby, Is.EqualTo(1), "off to the lobby");
            h = LastMatch(game);
            lines.Add("after QUIT MATCH: " + Text(h, "result") + " " + Num(h, "score") + "-" + Num(h, "enemy_score") + "; matches "
                + P(game, "matches") + ", wins " + P(game, "wins"));
            Assert.That(Text(h, "result") == "left" && Num(h, "score") == 1 && Num(h, "enemy_score") == 0, Is.True,
                "a match left with QUIT MATCH is in HISTORY as LEFT");
            Assert.That(P(game, "matches") == 2 && P(game, "wins") == 1 && P(game, "kills") == kills && P(game, "rounds_won") == 3
                && History(game).Count == 2, Is.True, "CAREER and HISTORY agree about the match left");
        }
    }
}
