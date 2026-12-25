// Wardrobe lane, EditMode: the shader warm-up's fighters (Scripts/Game/World/ShaderWarmup.Fighters.cs: shader_warmup.gd on
// main 63d87e2, _ready's fighters and finish()'s part) and tests/bundle_unit.gd _warmup as the port has it: the bodies'
// maps let go instead of the skins' textures (the chars lane does not port the skins). Goldens/World/warmup_dump.json
// (the world lane's, pin 19eeff1) lists the fighters Godot built there for a ROOKIE profile; main adds WARM_OPEN_BODY's
// two after them. The world lane's ShaderWarmupTests run without a GameState: the stage alone.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;
using WolfArena.Save;
using ShaderWarmup = WolfArena.Game.World.ShaderWarmup;
using static WolfArena.Game.Tests.World.WorldJson;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests.World
{
    public class ShaderWarmupFightersTests
    {
        static Dictionary<string, object> golden;

        static Dictionary<string, object> Golden => golden ?? (golden = LoadObject("World", "warmup_dump.json"));

        readonly List<string> marks = new List<string>();
        Func<long> keepTicks;
        Action<string> keepMark;
        Action<Camera, RenderTexture> keepRender;
        List<Material> keepKept;
        Material keepSkybox;
        bool keepFog;
        Light keepSun;
        ShaderWarmup warm;
        GameObject parent;
        GameState game;

        [SetUp]
        public void SetUp()
        {
            keepTicks = ShaderWarmup.TicksMsec;
            keepMark = ShaderWarmup.Mark;
            keepRender = ShaderWarmup.Render;
            keepKept = new List<Material>(ShaderWarmup.Kept);
            ShaderWarmup.Kept.Clear();
            keepSkybox = RenderSettings.skybox;
            keepFog = RenderSettings.fog;
            keepSun = RenderSettings.sun;
            marks.Clear();
            ShaderWarmup.TicksMsec = () => 5000;
            ShaderWarmup.Mark = marks.Add;
            ShaderWarmup.Render = (cam, rt) => { };        // (the Editor has no GPU to draw with)
            Services.Reset();
            game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            game.LoadAll();
            Services.Register(game);
            parent = new GameObject("ShaderWarmupFightersTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (warm != null)
            {
                warm.Free();
                Object.DestroyImmediate(warm.gameObject);
            }
            warm = null;
            foreach (CharacterModel m in parent.GetComponentsInChildren<CharacterModel>(true))
                m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            DropKept();
            ShaderWarmup.Kept.AddRange(keepKept);
            ShaderWarmup.TicksMsec = keepTicks;
            ShaderWarmup.Mark = keepMark;
            ShaderWarmup.Render = keepRender;
            RenderSettings.skybox = keepSkybox;
            RenderSettings.fog = keepFog;
            RenderSettings.sun = keepSun;
            Services.Reset();
        }

        // what a warm-up kept, let go as ShaderWarmupTests does (the map's materials; a fighter's outfit, gun and outline
        // materials are the chars lane's caches, made again when one is found destroyed)
        static void DropKept()
        {
            foreach (Material m in ShaderWarmup.Kept)
                if (m != null && !AssetDatabase.Contains(m))
                    Object.DestroyImmediate(m);
            ShaderWarmup.Kept.Clear();
        }

        static Vector3 V(object v)
        {
            double[] n = Nums(v);
            return new Vector3((float)n[0], (float)n[1], (float)n[2]);
        }

        static void Near(Vector3 got, Vector3 want, string what) =>
            Assert.That((got - want).magnitude, Is.LessThan(1e-5f), what + ": " + got.ToString("F6") + ", want " + want.ToString("F6"));

        static bool IsBodyMaterial(Material m) =>
            m != null && m.name.StartsWith("M_" + CharacterModel.BodyPrefix, StringComparison.Ordinal);

        // a texture of a body's (assets/character/meshy: <body>_albedo, _normal, _orm, _glow)
        static bool IsBodyMap(Texture t)
        {
            if (t == null)
                return false;
            foreach (string body in new[] { "hero_75", "orange", "purple", "yellow" })
                if (t.name.StartsWith(body + "_", StringComparison.Ordinal))
                    return true;
            return false;
        }

        /// The warm-up behind a page that is seen (ShaderWarmup.Gentle.cs): after the hall's frame each fighter has one of his own, then
        /// the stage opens; the same ones at the same places.
        [Test]
        public void Gently_AFighterAFrame()
        {
            static List<string> Who(ShaderWarmup w)
            {
                var who = new List<string>();
                foreach (CharacterModel m in w.Models)
                    who.Add(m.Bundle + (m.Outlined ? " outlined " : " ") + m.transform.localPosition.ToString("F4"));
                return who;
            }

            warm = ShaderWarmup.Create();
            warm.Ready();
            List<string> atOnce = Who(warm);
            Assert.That(atOnce.Count, Is.GreaterThanOrEqualTo(4));
            warm.Free();
            Object.DestroyImmediate(warm.gameObject);
            warm = ShaderWarmup.CreateGently();
            warm.Tick();
            Assert.That((warm.Map != null, warm.Models.Count), Is.EqualTo((true, 0)), "the hall first");
            for (int i = 1; i <= atOnce.Count; i++)
            {
                warm.Tick();
                Assert.That((warm.Models.Count, warm.Camera == null), Is.EqualTo((i, true)), "frame " + i);
            }
            warm.Tick();
            Assert.That(warm.Camera != null && warm.Stage.gameObject.activeInHierarchy, Is.True, "then the stage opens");
            Assert.That(Who(warm), Is.EqualTo(atOnce));
        }

        /// _ready's fighters for a profile in each outfit: the player's twice (the enemy outlined), then NIGHT ALPHA's and
        /// BLAZE RUNNER's bodies twice each (the second outlined) but the one the player wears (bundle_info: an unknown id
        /// is ROOKIE's). At the golden's pin (19eeff1, before WARM_OPEN_BODY) Godot built the first four of a ROOKIE
        /// profile's. A player in a body of its own gets two in ROOKIE's pieces more: the cut-out brows and lashes, which no
        /// body has, are drawn by a program of their own here (MapMaterials.SetCutOut), and every match has them.
        [Test]
        public void TheFightersLooks_AreGodots()
        {
            Assert.AreEqual("default", Str(Obj(Golden["meta"])["profile_bundle"]));
            var godot = Arr(Golden["fighters"]).Select(f => (Str(Obj(f)["bundle"]), Bool(Obj(f)["outline"]))).ToList();
            List<(string bundle, bool outlined)> rookie = ShaderWarmup.FighterLooks("default");
            Assert.AreEqual(godot, rookie.Take(4).ToList(), "the golden's fighters (pin 19eeff1)");
            Assert.AreEqual(new[] { ("default", false), ("default", true), ("wolf", false), ("wolf", true), ("blaze", false),
                ("blaze", true) }, rookie);
            Assert.AreEqual(new[] { ("wolf", false), ("wolf", true), ("blaze", false), ("blaze", true), ("default", false),
                ("default", true) }, ShaderWarmup.FighterLooks(CharacterBundles.LEGENDARY_ID), "NIGHT ALPHA's own are the player's");
            Assert.AreEqual(new[] { ("blaze", false), ("blaze", true), ("wolf", false), ("wolf", true), ("default", false),
                ("default", true) }, ShaderWarmup.FighterLooks("blaze"));
            Assert.AreEqual(new[] { ("neon", false), ("neon", true), ("wolf", false), ("wolf", true), ("blaze", false),
                ("blaze", true) }, ShaderWarmup.FighterLooks("neon"));
            Assert.AreEqual(new[] { ("ghost", false), ("ghost", true), ("wolf", false), ("wolf", true), ("blaze", false),
                ("blaze", true) }, ShaderWarmup.FighterLooks("ghost"), "an unknown id: worn as it is, ROOKIE's for the rest");
            Assert.AreEqual("blaze", ShaderWarmup.WARM_OPEN_BODY);
            Assert.AreEqual("orange", CharacterBundles.Body(ShaderWarmup.WARM_OPEN_BODY), "BLAZE RUNNER's body");
            Assert.AreEqual("hero_75", CharacterBundles.Body(CharacterBundles.LEGENDARY_ID), "NIGHT ALPHA's body");
        }

        /// Their places on the golden's map: 3 m from spawn A (-23, 0, 0) towards the zone's centre, the enemy 0.8 m to the
        /// right of the camera at spawn A (looking along +X: its right is Godot's +Z), the others 0.8 m apart to its left.
        [Test]
        public void TheFightersPlaces_AreGodots()
        {
            Dictionary<string, object> map = Obj(Golden["map"]);
            Vector3 a = V(map["spawn_a"]), c = V(map["zone_center"]);
            Assert.AreEqual(new Vector3(-23f, 0f, 0f), a);
            Vector3[] p = ShaderWarmup.FighterPlaces(a, c, 6);
            Near(p[0], new Vector3(-20f, 0f, 0f), "the player's fighter");
            Near(p[1], new Vector3(-20f, 0f, 0.8f), "the enemy, to the camera's right");
            Near(p[2], new Vector3(-20f, 0f, -0.8f), "k 0");
            Near(p[3], new Vector3(-20f, 0f, -1.6f), "k 1");
            Near(p[4], new Vector3(-20f, 0f, -2.4f), "k 2");
            Near(p[5], new Vector3(-20f, 0f, -3.2f), "k 3");
            // anywhere: FIGHTER_AHEAD towards the centre (its height too), the gap along the camera's level right
            Vector3 s = new Vector3(5f, 2f, 9f), z = new Vector3(-1f, 0f, 1f);
            Vector3[] q = ShaderWarmup.FighterPlaces(s, z, 3);
            Near(q[0], s + (z - s).normalized * 3f, "ahead");
            Vector3 right = q[1] - q[0];
            Assert.That(right.magnitude, Is.EqualTo(0.8f).Within(1e-5f));
            Assert.That(right.y, Is.EqualTo(0f).Within(1e-6f), "level");
            Vector3 view = new Vector3(-1f, 1f, 1f) - new Vector3(5f, 3.6f, 9f);
            Assert.That(Vector3.Dot(right, view), Is.EqualTo(0f).Within(1e-4f), "across the view");
            Assert.That(Vector3.Cross(view, Vector3.up).normalized.x * right.x + Vector3.Cross(view, Vector3.up).normalized.z * right.z,
                Is.GreaterThan(0f), "the camera's right (Godot's x: forward x up)");
            Near(q[2], q[0] - right, "the first other, to the left");
        }

        /// With a GameState (the game's: the profile's outfit), _ready builds them on the stage: each the chars lane's
        /// CharacterModel in its outfit with the gun, outlined or not, under the stage at its place, unturned (Godot's -Z
        /// front is Unity's +Z), in front of the spawn camera; the stage stays a world of its own (they add no light and
        /// no collider).
        [Test]
        public void WithAGameState_TheFightersStandBeforeTheSpawnCamera()
        {
            game.Profile["bundle"] = "default";
            warm = ShaderWarmup.Create();
            warm.Ready();
            List<(string bundle, bool outlined)> looks = ShaderWarmup.FighterLooks("default");
            IReadOnlyList<CharacterModel> models = warm.Models;
            Assert.AreEqual(looks.Count, models.Count, "every fighter built (character.glb is in Resources)");
            Vector3[] places = ShaderWarmup.FighterPlaces(GodotVec.ToGodot(warm.Map.SpawnA), GodotVec.ToGodot(warm.Map.ZoneCenter),
                looks.Count);
            for (int i = 0; i < models.Count; i++)
            {
                CharacterModel m = models[i];
                string what = "fighter " + i + " (" + looks[i].bundle + ")";
                Assert.AreEqual(looks[i].bundle, m.Bundle, what);
                Assert.AreEqual(looks[i].outlined, m.Outlined, what + ": the enemy outline");
                Assert.That(m.Locomotion.ShowWeapon, Is.True, what + ": setup(bundle) shows the gun");
                Assert.That(m.transform.parent, Is.SameAs(warm.Stage), what + ": on the stage, as Godot's on the map's root");
                Near(m.transform.localPosition, GodotVec.ToUnity(places[i]), what);
                Assert.That(Quaternion.Angle(m.transform.localRotation, Quaternion.identity), Is.LessThan(1e-3f), what + ": unturned");
                Vector3 seen = warm.Camera.WorldToViewportPoint(m.transform.position + Vector3.up);
                Assert.That(seen.z, Is.GreaterThan(0f), what + ": in front of the spawn camera");
            }
            Vector3 hero = warm.Camera.WorldToViewportPoint(models[0].transform.position + Vector3.up);
            Assert.That(Mathf.Abs(hero.x - 0.5f), Is.LessThan(0.05f), "the player's fighter in the middle of the view");
            Assert.AreEqual("", models[0].BodyKey, "ROOKIE wears character.glb's outfit");
            Assert.AreEqual("hero_75", models[2].BodyKey, "NIGHT ALPHA's body");
            Assert.AreEqual("hero_75", models[3].BodyKey);
            Assert.AreEqual("orange", models[4].BodyKey, "BLAZE RUNNER's body (double-sided)");
            Assert.AreEqual(2, warm.Stage.GetComponentsInChildren<Light>(true).Length, "the map's Sun and Fill only");
            Assert.That(warm.Stage.GetComponentsInChildren<Collider>(true).Where(c => c.enabled), Is.Empty);
        }

        /// tests/bundle_unit.gd _warmup (the bodies for the skins): on LOW and HIGH, the player in ROOKIE or in NIGHT ALPHA,
        /// another NIGHT ALPHA fighter outside the warm-up keeps its body (its materials and maps) after finish(); the
        /// warm-up keeps no body material and no body map (the body no one else wears is let go: its materials
        /// destroyed), but the outfits', the guns' and the enemy outline's stay kept; the mark counts what is kept.
        [Test]
        public void Finish_LetsTheFightersBodiesGo_ButNotAnotherFightersBody()
        {
            foreach (var (graphics, bundle) in new[] { (0L, "default"), (2L, "default"), (0L, CharacterBundles.LEGENDARY_ID) })
            {
                string what = "graphics " + graphics + ", the player in " + bundle;
                game.Settings["graphics"] = graphics;
                game.Profile["bundle"] = bundle;
                DropKept();
                marks.Clear();
                warm = ShaderWarmup.Create();
                warm.Ready();
                CharacterModel other = CharacterModel.Create(parent.transform, CharacterBundles.LEGENDARY_ID, false);
                Assert.That(other, Is.Not.Null, what);
                List<CharacterModel> fighters = warm.Models.ToList();
                Assert.AreEqual(ShaderWarmup.FighterLooks(bundle).Count, fighters.Count, what);
                Material outline = CharacterModel.OutlineMaterial();
                var blaze = fighters.Where(m => m.BodyKey == "orange").SelectMany(m => m.BodyRenderer.sharedMaterials)
                    .Where(m => m != outline).Distinct().ToList();
                Assert.That(blaze, Is.Not.Empty, what + ": BLAZE RUNNER's body drawn");
                ShaderWarmup w = warm;
                w.Finish();
                Assert.IsTrue(w.Finished, what);
                Assert.IsTrue(warm == null, what + ": gone");
                warm = null;
                Assert.That(w.Models, Is.Empty, what + ": no fighter left");
                // another NIGHT ALPHA fighter keeps its body: its materials and their maps
                Assert.AreEqual("hero_75", other.BodyKey, what);
                foreach (Material m in other.BodyRenderer.sharedMaterials)
                {
                    Assert.That(m != null, what + ": the other fighter's body materials live on");
                    Assert.That(m.GetTexture("_BaseMap"), Is.Not.Null, what + ": the other fighter's body keeps its albedo map");
                }
                // the body no one else wears goes with the warm-up's fighters
                Assert.That(blaze.All(m => m == null), Is.True, what + ": BLAZE RUNNER's body materials let go");
                // nothing of the bodies kept; the outline and the outfits are
                foreach (Material m in ShaderWarmup.Kept)
                {
                    Assert.That(m != null, what + ": a kept material lives on");
                    Assert.That(IsBodyMaterial(m), Is.False, what + ": a body's material kept: " + m.name);
                    foreach (int id in m.GetTexturePropertyNameIDs())
                        Assert.That(IsBodyMap(m.GetTexture(id)), Is.False, what + ": a body's map kept on " + m.name);
                }
                Assert.That(ShaderWarmup.Kept, Does.Contain(outline), what + ": the enemy outline's hull");
                if (bundle == "default")
                    Assert.That(ShaderWarmup.Kept.Any(m => m.name.StartsWith("M_default_", StringComparison.Ordinal)), Is.True,
                        what + ": ROOKIE's outfit kept");
                Assert.AreEqual(ShaderWarmup.Kept.Count, ShaderWarmup.Kept.Distinct().Count(), what + ": each kept once");
                Assert.AreEqual(new[] { "shader warm-up: " + ShaderWarmup.Kept.Count + " materials in 0.0 s" }, marks, what);
                other.ReleaseGraph();
                Object.DestroyImmediate(other.gameObject);
            }
        }

        /// Without a GameState (the world lane's tests of the stage alone): no fighter, and what is kept is the map's
        /// (the golden's map_keys).
        [Test]
        public void WithoutAGameState_TheStageAlone()
        {
            using IDisposable row = GodotRow.Use();
            Services.Reset();
            warm = ShaderWarmup.Create();
            warm.Ready();
            Assert.That(warm.Models, Is.Empty);
            Assert.That(warm.Stage.GetComponentsInChildren<CharacterModel>(true), Is.Empty);
            ShaderWarmup w = warm;
            w.Finish();
            warm = null;
            List<string> want = Arr(Obj(Golden["kept"])["map_keys"]).Select(Str).ToList();
            Assert.AreEqual(want, ShaderWarmup.Kept.Select(m => m.name).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList());
        }

        /// A warm-up destroyed before it finished (the app quits during the boot; a stage that failed): its fighters go
        /// with the stage, their bodies taken off, nothing kept, no mark.
        [Test]
        public void Free_BeforeFinish_LetsTheFightersGo()
        {
            game.Profile["bundle"] = "default";
            warm = ShaderWarmup.Create();
            warm.Ready();
            List<CharacterModel> fighters = warm.Models.ToList();
            Assert.AreEqual(6, fighters.Count);
            Material outline = CharacterModel.OutlineMaterial();
            var bodies = fighters.Where(m => m.BodyKey.Length > 0).SelectMany(m => m.BodyRenderer.sharedMaterials)
                .Where(m => m != outline).Distinct().ToList();
            Assert.That(bodies, Is.Not.Empty);
            warm.Free();
            Assert.That(warm.Models, Is.Empty);
            Assert.That(fighters.All(m => m == null), Is.True, "the fighters are gone with the stage");
            Assert.That(bodies.All(m => m == null), Is.True, "their bodies taken off, the last wearers: let go");
            Assert.That(ShaderWarmup.Kept, Is.Empty);
            warm.Finish();
            Assert.That(marks, Is.Empty, "no mark");
        }
    }
}
