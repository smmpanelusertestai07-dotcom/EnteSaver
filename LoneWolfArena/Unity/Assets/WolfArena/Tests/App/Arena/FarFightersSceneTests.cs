// Looks lane, PlayMode: what the far fighters' simpler meshes (CharacterModel.Detail.cs) take off a SQUAD frame, measured in
// the game's own scene: a SQUAD training match with the seven others standing before the player's camera in two rows (the
// spots of the Godot game's tests/perf_bodies.gd), in the outfits with a body of their own and in the old ones, on LOW,
// MEDIUM and HIGH, each with the simpler meshes off and on, in a window as wide as that bench's and in a phone's (the wider
// the picture, the nearer a simpler mesh must wait). The triangles and vertices are the fighters' own meshes' (every run
// counts them, uwrun test's Editor without a renderer too); with a renderer also the frame's draw calls and triangles,
// every pass in, which stay under a limit (the speed lane, 24 Dec). FAR lines in the test's output.
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class FarFightersSceneTests
    {
        static readonly string[] Levels = { "LOW", "MEDIUM", "HIGH" };
        // the places are those of the bench, laid out for a view of 68 degrees; the view is 60 now, and so much farther away a
        // fighter is as tall in the picture as he was there (tan 34 / tan 30)
        const double FARTHER = 1.17;
        static readonly (int w, int h)[] Windows = { (1560, 720), (2400, 1080) };
        static readonly string[] Bodies = { "wolf", "blaze", "phantom", "strike" }, People = { "w_jugnu", "w_koel", "m_garaj", "m_cheel" },
            Outfits = { "default", "desert", "neon", "shadow", "royal" };

        // the most a picture of such a fight may take on LOW, MEDIUM and HIGH, its shadows in it (what its pieces may take:
        // PictureBudgetTests). The old outfits are made of parts, so they need more draws
        static readonly long[] BodiesDraws = { 100, 150, 180 }, BodiesTriangles = { 210000, 345000, 500000 };
        static readonly long[] OutfitsDraws = { 150, 265, 285 }, OutfitsTriangles = { 230000, 385000, 425000 };

        Func<Transform, IHud> hudBefore;
        string folder;

        [SetUp]
        public void NoHud()
        {
            hudBefore = ArenaEntry.NewHud;
            ArenaEntry.NewHud = null;
            ResetServices();
        }

        static void ResetServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            var arena = SceneManager.GetSceneByName(SceneNames.TeamArena);      // (its eight fighters wear what the next tests count)
            if (arena.IsValid() && arena.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("FarFightersSceneTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(arena);
            }
            CharacterModel.DetailEnabled = true;
            ArenaEntry.NewHud = hudBefore;
            ResetServices();
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        /// What the seven others' meshes hold: their triangles (an outfit's hull left out) and the vertices the CPU skins.
        struct Cost
        {
            public long Triangles, Vertices, FrameTriangles, FrameDraws;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ASquadsFarFightersAreDrawnWithFewerTriangles()
        {
            folder = PlatformTestKit.NewFolder();
            var game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();
            Services.Register(game);
            game.TeamMatch = TeamRules.OfflineMatch(4, "training", 0, "ME", "wolf");
            yield return SceneManager.LoadSceneAsync(SceneNames.TeamArena, LoadSceneMode.Single);
            TeamArenaEntry entry;
            float until = Time.realtimeSinceStartup + 30f;
            while ((entry = Object.FindAnyObjectByType<TeamArenaEntry>()) == null || entry.Arena == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the team arena is built");
                yield return null;
            }
            Arena arena = entry.Arena;
            arena.PrepLeft = 0.05;
            until = Time.realtimeSinceStartup + 30f;
            while (arena.Phase != ArenaPhase.Fight)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the fight starts");
                yield return new WaitForFixedUpdate();
            }
            Assert.That(arena.Fighters, Has.Count.EqualTo(8));
            Player player = arena.Player;
            player.HoldFire = true;
            player.Invulnerable = true;
            player.ResetForRound(GodotSpace.ToUnity(arena.ClosestNavPoint(new GVec3(0f, 0f, 5.2f))), 0.0);
            var others = new List<Bot>();
            for (int s = 1; s < 8; s++)
            {
                var bot = (Bot)arena.SlotFighter(s);
                bot.Frozen = true;
                bot.HoldFire = true;
                bot.Invulnerable = true;
                int i = s - 1, row = i < 4 ? 0 : 1, col = i % 4;
                bot.Place(GodotSpace.ToUnity(arena.ClosestNavPoint(new GVec3((float)(-2.4 + col * 1.6 + row * 0.8), 0f, (float)(5.2 - (4.5 + row * 3.0) * FARTHER)))));
                bot.AimYaw = Math.PI;
                others.Add(bot);
            }
            yield return Frames(20);
            AssertOwnShaders("the match");
            // the map's sun got the filter of its shadow from SunShadow, which the game's start put in place (map_builder.gd
            // apply_quality; URP's component by name: this assembly does not know URP)
            Component sun = arena.Map.Sun.GetComponent("UniversalAdditionalLightData");
            Assert.That(sun, Is.Not.Null, "the sun's shadow has a filter of its own");
            Assert.That(sun.GetType().GetProperty("softShadowQuality").GetValue(sun).ToString(), Is.EqualTo("Low"), "the filter on MEDIUM");
            bool drawn = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            foreach ((int w, int h) in Windows)
            {
                var window = new RenderTexture(w, h, 24);
                player.Camera.targetTexture = window;
                yield return Measure(game, arena, others, w + "x" + h, drawn);
                player.Camera.targetTexture = null;
                Object.Destroy(window);
            }
        }

        static IEnumerator Measure(GameState game, Arena arena, List<Bot> others, string window, bool drawn)
        {
            using (var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            using (var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count"))
            {
                Cost[] bodies = new Cost[Levels.Length], whole = new Cost[Levels.Length];
                foreach (string[] set in new[] { Bodies, People, Outfits })
                {
                    for (int i = 0; i < others.Count; i++)
                        Model(others[i]).ApplyBundle(set[i % set.Length]);
                    for (int g = 0; g < Levels.Length; g++)
                    {
                        game.Settings["graphics"] = (long)g;
                        arena.ApplyGraphics();
                        var cost = new Cost[2];
                        for (int on = 0; on < 2; on++)
                        {
                            CharacterModel.DetailEnabled = on == 1;
                            yield return Frames(drawn ? 12 : 4);
                            foreach (Bot b in others)
                            {
                                Mesh mesh = Model(b).BodyRenderer.sharedMesh;
                                cost[on].Vertices += mesh.vertexCount;
                                for (int s = 0; s < Math.Max(1, mesh.subMeshCount - 1); s++)
                                    cost[on].Triangles += mesh.GetIndexCount(s) / 3;
                            }
                            cost[on].FrameDraws = draws.LastValue;
                            cost[on].FrameTriangles = triangles.LastValue;
                            Assert.That(Model(arena.Player).Detail, Is.Zero, "the player's own model is never simplified");
                        }
                        string name = window + ", " + (set == Bodies ? "bodies" : set == People ? "our own people" : "outfits") + " on " + Levels[g];
                        string line = "FAR " + name + ": the seven others' triangles " + cost[0].Triangles + " -> " + cost[1].Triangles
                            + ", vertices to skin " + cost[0].Vertices + " -> " + cost[1].Vertices
                            + (drawn ? "; the frame's triangles " + cost[0].FrameTriangles + " -> " + cost[1].FrameTriangles
                                + ", draw calls " + cost[0].FrameDraws + " -> " + cost[1].FrameDraws : "");
                        TestContext.WriteLine(line);
                        if (drawn)
                        {
                            Assert.That(cost[1].FrameDraws, Is.LessThanOrEqualTo((set == Outfits ? OutfitsDraws : BodiesDraws)[g]),
                                name + ": the draws of a picture: more than a cheap phone's processor has time for");
                            Assert.That(cost[1].FrameTriangles, Is.LessThanOrEqualTo((set == Outfits ? OutfitsTriangles : BodiesTriangles)[g]),
                                name + ": the triangles of a picture: more than a cheap graphics chip has time for");
                        }
                        // (on HIGH in the wide window the second row stands too near for anybody's simpler mesh but NIGHT ALPHA's:
                        // our own people are drawn whole there, like the other three of the first bodies)
                        bool some = set != People || g < 2 || window == Windows[0].w + "x" + Windows[0].h;
                        Assert.That(cost[1].Triangles, Is.LessThan(some ? cost[0].Triangles * (g < 2 ? 0.7 : 1.0) : cost[0].Triangles + 1), name);
                        Assert.That(cost[1].Vertices, Is.LessThan(some ? cost[0].Vertices * (g < 2 ? 0.8 : 1.0) : cost[0].Vertices + 1), name + ": vertices");
                        if (set == Bodies)
                            (whole[g], bodies[g]) = (cost[0], cost[1]);
                        if (set != People)
                            continue;
                        // seven of our own people beside seven of the four first bodies (each of those is once or twice there)
                        // (on HIGH a simpler mesh waits farther away, at each body's own distance: which one stands before its line in the
                        // second row is chance. What the whole picture may have there is held above)
                        Assert.That(cost[1].Triangles, Is.LessThanOrEqualTo((some ? bodies : whole)[g].Triangles * (g < 2 ? 1.08 : 1.2)), name + ": the first bodies' triangles");
                        Assert.That(cost[1].Vertices, Is.LessThanOrEqualTo(bodies[g].Vertices * 1.08), name + ": the first bodies' vertices");
                        Assert.That(cost[1].FrameDraws, Is.LessThanOrEqualTo(bodies[g].FrameDraws), name + ": the first bodies' draw calls");
                    }
                }
            }
        }

        /// Whatever the 3D world is drawn with is a shader of the game's own: those write into the glow's buffer (GlowPassTests
        /// looks at each of them), one of Unity's would shine four times too bright there.
        internal static void AssertOwnShaders(string where)
        {
            var strange = new List<string>();
            int seen = 0;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled || r.gameObject.layer == LayerMask.NameToLayer("UI"))
                    continue;
                foreach (Material m in r.sharedMaterials)
                {
                    seen++;
                    if (m == null || !m.shader.name.StartsWith("WolfArena/", StringComparison.Ordinal))
                        strange.Add(r.name + ": " + (m == null ? "no material" : m.name + ", " + m.shader.name));
                }
            }
            Assert.That(strange, Is.Empty, where + ": " + string.Join("; ", strange));
            Assert.That(seen, Is.GreaterThan(20), where + ": its renderers");
        }

        static CharacterModel Model(FighterBase f) => f.GetComponentInChildren<CharacterModel>(true);

        static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
                yield return null;
        }
    }
}
