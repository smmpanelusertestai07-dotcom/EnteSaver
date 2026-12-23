// Wardrobe lane (STEP 2), EditMode: NIGHT ALPHA's aura (scripts/lobby_aura.gd on main, 63d87e2: Game/World/LobbyAura.cs)
// as tests/bundle_unit.gd checks it: _aura_parts (what it is made of, where its layers stand, LOW and VISUAL EFFECTS
// off, shown and hidden with the outfit, the line-up's wolf, the fire's two layers and the wolf that turns with his
// shoulder, the outline in STAND TALL only, no victory cheer under it), _lobby_stage's "lossless with mipmaps" (the
// import: Scripts/Editor/Import/AuraImport.cs), _wolf_art and _flames_art (the art read from its PNG, without the
// renderer), and the shader compiled for the phone. The stage's part (LobbyStage.DressStage: the podium's cyan, another
// outfit, worn again, the settings followed) is in Tests/App/LobbyAuraStageTests.cs; the outline against the hero
// himself (_aura_outline, tests/aura_silhouette.gd) in Tests/App/AuraSilhouetteTests.cs.
// Unity: Godot's _on_clip runs on the model's current_animation_changed; LobbyAura reads the playback's clip each frame
// (its Update, called here as the frame would), so "no script runs per frame" is: none without a playback to follow
// and no fade running, none while it is hidden (shown again, it takes the clip playing then), and the frame's read
// allocates nothing.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests.World
{
    public class LobbyAuraTests
    {
        /// <summary>The aura's art as Unity imports it (AuraImport.Folder; the files are the Godot game's
        /// assets/textures/aura_*.png as they are).</summary>
        const string ArtFolder = "Assets/WolfArena/Resources/Art/Aura/";

        /// <summary>lobby.gd MEMBER_SPOTS[0].x: the first member of the group's line-up, on the hero's right ([sp-lineup]
        /// the line-up's spots: LineupRules.MEMBER_SPOTS).</summary>
        static readonly float MEMBER_SPOT_X = WolfArena.Core.Rules.LineupRules.MEMBER_SPOTS[0].x;

        GameObject holder;
        LobbyAura aura;

        [SetUp]
        public void SetUp()
        {
            holder = new GameObject("LobbyAuraTests.Model");
        }

        [TearDown]
        public void TearDown()
        {
            if (aura != null)
                aura.Release();
            aura = null;
            Object.DestroyImmediate(holder);
        }

        static bool Cyan(Color c) => c.r < 0.5f && c.g > 0.75f && c.b > 0.9f;

        static Color ColorOf(Vector4 v) => new Color(v.x, v.y, v.z, v.w);

        static AuraLayer Layer(string name)
        {
            foreach (AuraLayer l in LobbyAura.LAYERS)
                if (string.Equals(l.Name, name, StringComparison.Ordinal))
                    return l;
            Assert.Fail("no layer " + name);
            return null;
        }

        // the quad's size as its mesh holds it (QuadMesh.size)
        static Vector2 MeshSize(MeshRenderer r)
        {
            Vector3[] v = r.GetComponent<MeshFilter>().sharedMesh.vertices;
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (Vector3 p in v)
            {
                x0 = Math.Min(x0, p.x);
                x1 = Math.Max(x1, p.x);
                y0 = Math.Min(y0, p.y);
                y1 = Math.Max(y1, p.y);
            }
            return new Vector2(x1 - x0, y1 - y0);
        }

        // the aura's frame (its Update), as the engine calls it: the outline follows the clip the playback plays
        static Action FrameOf(LobbyAura a) => (Action)Delegate.CreateDelegate(typeof(Action), a,
            typeof(LobbyAura).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic));

        // ---------------------------------------------------------------- _aura_parts

        [Test]
        public void ItIsTheFireTheWolfTheGlowAtHisFeetAndAHandfulOfEmbers()
        {
            aura = LobbyAura.Create(holder.transform);
            var meshes = new List<MeshRenderer>();
            foreach (Transform t in aura.transform)
                if (t.TryGetComponent(out MeshRenderer r))
                    meshes.Add(r);
            Assert.That(meshes, Has.Count.EqualTo(3), "the fire, the wolf and the glow at his feet");
            Assert.That(aura.transform.parent, Is.SameAs(holder.transform), "on his model");
            Assert.That(aura.Flames.name, Is.EqualTo("AuraFlames"));
            Assert.That(aura.Wolf.name, Is.EqualTo("AuraWolf"));
            Assert.That(aura.FootGlow.name, Is.EqualTo("FootGlow"));
            Assert.That(aura.Embers.name, Is.EqualTo("AuraEmbers"));
            Assert.That(aura.Embers.main.maxParticles, Is.LessThanOrEqualTo(12), "a handful of embers");
            Assert.That(aura.enabled, Is.False, "no script runs per frame (no clip to follow, no fade)");

            // one shader: added light over a dimmed background, depth-tested, with their art
            Material mat = aura.QuadMaterial(0), wm = aura.QuadMaterial(1);
            Assert.That(mat.shader, Is.SameAs(wm.shader));
            Assert.That(mat.shader.name, Is.EqualTo("WolfArena/Lobby Aura"));
            string code = File.ReadAllText(AssetDatabase.GetAssetPath(mat.shader), Encoding.UTF8);
            StringAssert.Contains("Blend One OneMinusSrcAlpha", code, "blend_premul_alpha");
            StringAssert.Contains("ZWrite Off", code, "depth_draw_never");
            StringAssert.DoesNotContain("ZTest Always", code, "depth-tested");
            Assert.That(mat.GetTexture("_Art"), Is.Not.Null, "the fire's art");
            Assert.That(wm.GetTexture("_Art"), Is.Not.Null, "the wolf's art");
            Assert.That(mat.GetTexture("_Art"), Is.Not.SameAs(wm.GetTexture("_Art")));
            Assert.That(aura.Flames.sharedMaterial, Is.SameAs(mat));
            Assert.That(aura.Wolf.sharedMaterial, Is.SameAs(wm));
            Assert.That(aura.Flames.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "cast_shadow off");

            // both pushed back along the line of sight, further than his body is deep, so he hides what is behind him
            Assert.That(mat.GetFloat("_Push"), Is.GreaterThan(0.3f), "the fire is drawn behind him");
            Assert.That(wm.GetFloat("_Push"), Is.GreaterThan(0.3f), "the wolf is drawn behind him");
            for (int i = 0; i < LobbyAura.LAYERS.Count; i++)
            {
                AuraLayer l = LobbyAura.LAYERS[i];
                Material m = aura.QuadMaterial(i);
                Assert.That(m.name, Is.EqualTo(l.Name));
                Assert.That((Vector2)m.GetVector("_Centre"), Is.EqualTo(l.Centre), l.Name + ": centre");
                Assert.That(new[] { m.GetFloat("_Strength"), m.GetFloat("_Rise"), m.GetFloat("_Wobble"), m.GetFloat("_Push"),
                    m.GetFloat("_Dim"), m.GetFloat("_Squash"), m.GetFloat("_Layered"), m.GetFloat("_Turn") },
                    Is.EqualTo(new[] { l.Strength, l.Rise, l.Wobble, l.Push, l.Dim, l.Squash, l.Layered, l.Turn }), l.Name);
                Assert.That(aura.QuadSize(i), Is.EqualTo(l.Size), l.Name + ": its quad");
            }
            Assert.That(MeshSize(aura.Flames), Is.EqualTo(Layer(LobbyAura.FlamesName).Size));
            Assert.That(MeshSize(aura.Wolf), Is.EqualTo(Layer(LobbyAura.WolfName).Size));
        }

        [Test]
        public void TheLayersStandWhereLobbyAuraGdHasThem()
        {
            // the fire covers him from his soles to over his head; it narrows side-on, the wolf does not
            AuraLayer fl = Layer(LobbyAura.FlamesName);
            Vector2 fsz = fl.Size, fc = fl.Centre;
            Assert.That(fc.x, Is.EqualTo(0f).Within(1e-6f), "the fire's quad on him");
            Assert.That(fc.y - fsz.y * 0.5f, Is.LessThanOrEqualTo(0f), "from his soles");
            Assert.That(fc.y + fsz.y * 0.5f, Is.GreaterThanOrEqualTo(2f), "to over his head");
            Assert.That(fsz.x, Is.GreaterThanOrEqualTo(1.2f));
            Assert.That(fl.Squash, Is.GreaterThan(0f), "it narrows as he turns");
            AuraLayer solo = Layer(LobbyAura.WolfName);
            Assert.That(solo.Squash, Is.EqualTo(0f), "the wolf does not");
            // the wolf right behind his left shoulder (the viewer's right), close to his head
            Vector2 ws = solo.Size, wc = solo.Centre;
            Assert.That(wc.x > 0.15f && wc.x - ws.x * 0.5f < 0.1f && wc.y > 1.4f && wc.y < 1.8f && ws.x > 0.45f && ws.x < 0.9f,
                Is.True, "the wolf by his left shoulder, close to his head (" + ws + " at " + wc + ")");
            // lobby_aura.gd's numbers
            Assert.That((fsz, fc, fl.Strength, fl.Rise, fl.Wobble, fl.Push, fl.Dim, fl.Layered, fl.Turn),
                Is.EqualTo((new Vector2(1.5f, 2.3f), new Vector2(0f, 1.11f), 1.3f, 0.34f, 0.03f, 0.45f, 0.8f, 1f, 0f)), "AuraFlames");
            Assert.That((ws, wc, solo.Strength, solo.Rise, solo.Wobble, solo.Push, solo.Dim, solo.Layered, solo.Turn),
                Is.EqualTo((new Vector2(0.7f, 0.7f), new Vector2(0.28f, 1.565f), 1.8f, 0.16f, 0.02f, 0.6f, 1f, 0f, 1f)), "AuraWolf");
            Assert.That(fl.Mask, Is.EqualTo("Art/Aura/aura_flames"));
            Assert.That(solo.Mask, Is.EqualTo("Art/Aura/aura_wolf"));
            Assert.That(LobbyAura.OUTLINE_FADE, Is.EqualTo(0.35f));
            Assert.That((LobbyAura.LINEUP_WOLF_SIZE, LobbyAura.LINEUP_WOLF_CENTRE),
                Is.EqualTo((new Vector2(0.6f, 0.6f), new Vector2(0.26f, 1.56f))), "LINEUP_WOLF");
        }

        [Test]
        public void ASoftCyanGlowLiesOnThePlatformRoundHisFeet()
        {
            aura = LobbyAura.Create(holder.transform);
            MeshRenderer foot = aura.FootGlow;
            Assert.That(foot.transform.localPosition.y, Is.LessThan(0.05f), "just over the platform");
            Material fm = aura.FootMaterial;
            Assert.That(fm.GetFloat("_DstBlend"), Is.EqualTo((float)BlendMode.One), "BLEND_MODE_ADD");
            Assert.That(fm.GetFloat("_SrcBlend"), Is.EqualTo((float)BlendMode.SrcAlpha), "alpha-blended, added");
            Color c = ColorOf(fm.GetVector("_BaseColor"));
            Assert.That(Cyan(c), Is.True, "cyan (" + c + ")");
            Assert.That(c, Is.EqualTo(LobbyAura.FOOT_GLOW_COLOR));
            Assert.That(MeshSize2(foot), Is.EqualTo(LobbyAura.FOOT_GLOW_SIZE), "FOOT_GLOW's size");
            Assert.That(foot.GetComponent<MeshFilter>().sharedMesh.normals[0], Is.EqualTo(Vector3.up), "facing up");
            // and the stage's colours it brings are cyan
            Assert.That(Cyan(LobbyAura.EDGE_COLOR) && Cyan(LobbyAura.POOL_COLOR) && Cyan(LobbyAura.RIM_COLOR), Is.True,
                "the podium's edge, its light pool and the warm rim light turn cyan");
        }

        // a flat plane's size (x, z)
        static Vector2 MeshSize2(MeshRenderer r)
        {
            Bounds b = r.GetComponent<MeshFilter>().sharedMesh.bounds;
            return new Vector2(b.size.x, b.size.z);
        }

        [Test]
        public void LowStillsItAndTheEmbersGoOut()
        {
            aura = LobbyAura.Create(holder.transform);
            Material mat = aura.QuadMaterial(0), wm = aura.QuadMaterial(1);
            aura.SetQuality(2, true);
            Assert.That(aura.Animated && aura.EmbersOn && mat.GetFloat("_Flow") == 1f && wm.GetFloat("_Flow") == 1f, Is.True,
                "MEDIUM up: it moves, embers rise");
            aura.SetQuality(0, true);
            Assert.That(aura.Animated, Is.False, "LOW");
            Assert.That(aura.EmbersOn, Is.False, "LOW: no embers");
            Assert.That((mat.GetFloat("_Flow"), wm.GetFloat("_Flow")), Is.EqualTo((0f, 0f)), "LOW: a still glow");
            Assert.That(aura.FootGlow.gameObject.activeSelf && aura.Flames.gameObject.activeSelf, Is.True, "still shown");
            aura.SetQuality(2, false);
            Assert.That(aura.Animated || aura.EmbersOn, Is.False, "VISUAL EFFECTS off: still too");
            aura.SetQuality(1, true);
            Assert.That(aura.Animated && aura.EmbersOn, Is.True, "MEDIUM");
            aura.SetQuality(3, true);
            Assert.That(aura.Animated && aura.EmbersOn && mat.GetFloat("_Flow") == 1f, Is.True, "ULTRA");
        }

        [Test]
        public void AnotherOutfitHidesItAndWornAgainItComesBack()
        {
            aura = LobbyAura.Create(holder.transform);
            aura.SetQuality(2, true);
            aura.SetShown(false);
            Assert.That(aura.Shown, Is.False);
            Assert.That(aura.Flames.gameObject.activeSelf || aura.Wolf.gameObject.activeSelf || aura.FootGlow.gameObject.activeSelf,
                Is.False, "the aura hidden");
            Assert.That(aura.EmbersOn, Is.False, "the embers stop while it is hidden");
            aura.SetQuality(0, true);
            aura.SetQuality(2, true);
            Assert.That(aura.EmbersOn, Is.False, "hidden: the quality brings no embers back");
            aura.SetShown(true);
            Assert.That(aura.Shown && aura.Flames.gameObject.activeSelf && aura.Wolf.gameObject.activeSelf
                && aura.FootGlow.gameObject.activeSelf && aura.EmbersOn, Is.True, "worn again: back, embers rising");
            aura.SetQuality(0, true);
            aura.SetShown(false);
            aura.SetShown(true);
            Assert.That(aura.EmbersOn, Is.False, "on LOW, shown again without embers");
        }

        [Test]
        public void TheLineUpDrawsTheWolfInClearOfTheMemberBesideHim()
        {
            aura = LobbyAura.Create(holder.transform);
            Material wm = aura.QuadMaterial(1);
            AuraLayer solo = Layer(LobbyAura.WolfName);
            Vector2 ws = solo.Size, wc = solo.Centre;
            aura.SetLineup(true);
            Vector2 wq = aura.QuadSize(1);
            Vector2 off = wm.GetVector("_Centre");
            Assert.That(wq.x < ws.x && off.x <= wc.x && off.x + wq.x * 0.5f < MEMBER_SPOT_X - 0.25f, Is.True,
                "the line-up: a smaller wolf by the hero's shoulder, clear of the member beside him (" + wq + ", " + off + ")");
            Assert.That(MeshSize(aura.Wolf), Is.EqualTo(LobbyAura.LINEUP_WOLF_SIZE), "its quad");
            Assert.That(off, Is.EqualTo(LobbyAura.LINEUP_WOLF_CENTRE));
            Assert.That(aura.QuadSize(0), Is.EqualTo(Layer(LobbyAura.FlamesName).Size), "the fire stays as it is");
            Assert.That(aura.Wolf.GetComponent<MeshFilter>().sharedMesh.bounds, Is.EqualTo(LobbyAura.CULL_BOUNDS),
                "still culled with the box that holds it");
            aura.SetLineup(false);
            Assert.That(aura.QuadSize(1), Is.EqualTo(ws), "alone: the wolf as before");
            Assert.That(MeshSize(aura.Wolf), Is.EqualTo(ws));
            Assert.That((Vector2)wm.GetVector("_Centre"), Is.EqualTo(wc));
        }

        [Test]
        public void TheFiresOutlineIsALayerOfItsOwnAndTheWolfTurnsWithHisShoulder()
        {
            aura = LobbyAura.Create(holder.transform);
            Material mat = aura.QuadMaterial(0), wm = aura.QuadMaterial(1);
            Shader s = mat.shader;
            foreach (string p in new[] { "_Layered", "_Outline", "_Turn", "_Squash", "_Push", "_Flow", "_Centre" })
                Assert.That(s.FindPropertyIndex(p), Is.GreaterThanOrEqualTo(0), "the shader's " + p);
            AuraLayer fl = Layer(LobbyAura.FlamesName), solo = Layer(LobbyAura.WolfName);
            Assert.That((fl.Layered, fl.Turn, solo.Layered, solo.Turn), Is.EqualTo((1f, 0f, 0f, 1f)));
            Assert.That((mat.GetFloat("_Layered"), mat.GetFloat("_Turn")), Is.EqualTo((1f, 0f)), "the fire: two layers");
            Assert.That((wm.GetFloat("_Layered"), wm.GetFloat("_Turn")), Is.EqualTo((0f, 1f)), "the wolf turns");
            Assert.That(mat.GetFloat("_Outline"), Is.EqualTo(1f), "the outline shown by default (no clip to follow)");
            Assert.That(aura.OutlineOn, Is.True);
        }

        [Test]
        public void TheOutlineShowsInStandTallOnly()
        {
            // the model's playback (CharacterModel.Playback) in the lobby: STAND TALL
            var clips = new CharacterClips { PoseChoice = CharacterClips.STANCE };
            var rng = new Pcg32(41UL);
            clips.PlayLobby(true, rng);
            aura = LobbyAura.Create(holder.transform, clips);
            Material mat = aura.QuadMaterial(0), wm = aura.QuadMaterial(1);
            Action frame = FrameOf(aura);
            Assert.That(aura.enabled, Is.True, "it follows the clip he plays");
            float Step()
            {
                frame();
                aura.StepFade(LobbyAura.OUTLINE_FADE + 0.1f);
                return mat.GetFloat("_Outline");
            }

            float inStance = Step();
            clips.PoseChoice = "lobby_hip";              // Game.lobby_pose_clip("lobby_hip")
            clips.PlayLobby(true, rng);
            float inIdle = Step();
            bool idleOn = aura.OutlineOn;
            clips.Play(CharacterClips.LobbyHip, 0.3);     // m.anim.play("lobby_hip", 0.3)
            frame();
            bool inGesture = aura.OutlineOn;
            clips.Play(CharacterClips.VictoryPose, 0.25); // m.play_victory("victory_pose")
            frame();
            bool inVictory = aura.OutlineOn;
            clips.PoseChoice = CharacterClips.STANCE;
            clips.PlayLobby(true, rng);
            float back = Step();
            Assert.That(inStance == 1f && inIdle == 0f && !idleOn && !inGesture && !inVictory && back == 1f && aura.OutlineOn,
                Is.True, $"the outline in STAND TALL only ({inStance:F1}, the idle {inIdle:F1}, back {back:F1})");
            Assert.That(wm.GetFloat("_Outline"), Is.EqualTo(1f), "the wolf has no outline layer: untouched");
            Assert.That(aura.Fading, Is.False);

            // the fade (tween_property over OUTLINE_FADE): linear from where it is; a fade to where it goes already
            // changes nothing
            aura.OnClip("lobby_hip");
            Assert.That(aura.Fading && !aura.OutlineOn, Is.True, "_on_clip: fading out");
            aura.StepFade(LobbyAura.OUTLINE_FADE * 0.5f);
            Assert.That(mat.GetFloat("_Outline"), Is.EqualTo(0.5f).Within(1e-5f), "half way");
            aura.OnClip("lobby_shift");
            aura.StepFade(0f);
            Assert.That(aura.Outline, Is.EqualTo(0.5f).Within(1e-5f), "still on its way out");
            aura.OnClip(CharacterClips.STANCE);
            Assert.That(aura.OutlineOn, Is.True);
            aura.StepFade(LobbyAura.OUTLINE_FADE * 0.5f);
            Assert.That(aura.Outline, Is.EqualTo(0.75f).Within(1e-5f), "back in from half way, over OUTLINE_FADE again");
            aura.StepFade(LobbyAura.OUTLINE_FADE * 0.5f);
            Assert.That(aura.Fading, Is.False);
            Assert.That(mat.GetFloat("_Outline"), Is.EqualTo(1f));

            // the frame's read allocates nothing (an int compared; a fade stepped)
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 20; i++)
                    frame();
            }, "20 frames from the start of another clip", () =>
            {
                clips.PoseChoice = CharacterClips.STANCE;
                clips.PlayLobby(true, rng);
                frame();
                aura.StepFade(LobbyAura.OUTLINE_FADE + 0.1f);
                clips.PoseChoice = "lobby_hip";
                clips.PlayLobby(true, rng);
            });

            // nothing to follow, no fade: it sleeps
            aura.StepFade(LobbyAura.OUTLINE_FADE + 0.1f);
            aura.Follow(null);
            Assert.That(aura.enabled, Is.False, "still no script per frame once nothing is left to follow");
        }

        [Test]
        public void HiddenItSleepsAndShownAgainItTakesTheClipPlayingThen()
        {
            // the model's playback in the lobby: STAND TALL, followed
            var clips = new CharacterClips { PoseChoice = CharacterClips.STANCE };
            var rng = new Pcg32(41UL);
            clips.PlayLobby(true, rng);
            aura = LobbyAura.Create(holder.transform, clips);
            Material mat = aura.QuadMaterial(0);
            Assert.That(aura.enabled && aura.OutlineOn, Is.True, "STAND TALL, followed");
            // another outfit on (set_shown(false)): no script per frame while it is hidden
            aura.SetShown(false);
            Assert.That(aura.enabled, Is.False, "hidden: asleep");
            clips.PoseChoice = "lobby_hip";              // Game.lobby_pose_clip("lobby_hip")
            clips.PlayLobby(true, rng);
            aura.SetShown(false);
            Assert.That(aura.enabled, Is.False, "hidden again: still asleep");
            Assert.That(aura.OutlineOn, Is.True, "nothing read while hidden");
            // worn again: the clip playing then, at once
            aura.SetShown(true);
            Assert.That(aura.enabled, Is.True, "shown: it follows again");
            Assert.That(aura.OutlineOn || aura.Fading, Is.False, "the hip's idle: no outline, no fade");
            Assert.That(mat.GetFloat("_Outline"), Is.EqualTo(0f));
            // shown while shown (each wear of the outfit): a fade running goes on
            aura.OnClip(CharacterClips.STANCE);
            Assert.That(aura.Fading && aura.OutlineOn, Is.True, "STAND TALL again: fading in");
            aura.SetShown(true);
            Assert.That(aura.Fading, Is.True, "the fade goes on");
            aura.StepFade(LobbyAura.OUTLINE_FADE + 0.1f);
            Assert.That(mat.GetFloat("_Outline"), Is.EqualTo(1f));
            // nothing to follow: a fade asked while hidden waits for it to show, and goes on then
            aura.Follow(null);
            aura.SetShown(false);
            aura.OnClip("lobby_shift");
            Assert.That(aura.Fading && !aura.enabled, Is.True, "a fade asked while hidden: asleep");
            aura.SetShown(true);
            Assert.That(aura.enabled, Is.True, "shown: the fade steps on");
            aura.StepFade(LobbyAura.OUTLINE_FADE + 0.1f);
            Assert.That(aura.enabled || aura.Fading, Is.False, "the fade done, nothing to follow: asleep");
            Assert.That(mat.GetFloat("_Outline"), Is.EqualTo(0f));
        }

        [Test]
        public void NoVictoryCheerUnderTheAura()
        {
            // the lobby's idle with gestures and the cheer (pose_choice ""), 300 frames of 0.5 s, the global generator
            // seeded 41 after play_lobby as bundle_unit's cheers() does
            int Cheers(bool hasAura)
            {
                var clips = new CharacterClips { PoseChoice = "" };
                clips.PlayLobby(true, Pcg32.Global);
                Pcg32.Global.Seed = 41UL;
                int n = 0;
                for (int k = 0; k < 300; k++)
                {
                    clips.ProcessLobby(0.5, Pcg32.Global, hasAura);
                    if (clips.Current == CharacterClips.Victory)
                        n++;
                }
                return n;
            }
            int withAura = Cheers(CharacterBundles.HasAura(CharacterBundles.LEGENDARY_ID));
            int without = Cheers(CharacterBundles.HasAura("neon"));
            Assert.That(withAura == 0 && without > 0, Is.True,
                $"no victory cheer in the lobby under the aura ({withAura} frames of it; {without} in NEON STRIKER)");
            Assert.That(CharacterBundles.HasAura(CharacterBundles.LEGENDARY_ID), Is.True, "NIGHT ALPHA has the aura (has_aura)");
            Assert.That(CharacterBundles.HasAura("neon") || CharacterBundles.HasAura("nobody_knows_this_one"), Is.False);
        }

        // ---------------------------------------------------------------- the art and its import

        [Test]
        public void TheArtIsLosslessWithMipmaps()
        {
            foreach (string name in new[] { "aura_flames", "aura_wolf", "aura_noise" })
            {
                var ti = AssetImporter.GetAtPath(ArtFolder + name + ".png") as TextureImporter;
                Assert.That(ti, Is.Not.Null, name);
                Assert.That(ti.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed), name + ": compress/mode=0");
                Assert.That(ti.GetPlatformTextureSettings("Android").overridden, Is.False, name + ": the phone's the same");
                Assert.That(ti.mipmapEnabled, Is.True, name + ": mipmaps/generate=true");
                Assert.That(ti.mipmapFilter, Is.EqualTo(TextureImporterMipFilter.BoxFilter), name);
                Assert.That(ti.ignoreMipmapLimit, Is.True, name + ": LOW keeps it whole");
                Assert.That(ti.sRGBTexture, Is.False, name + ": data (no source_color)");
                Assert.That(ti.filterMode, Is.EqualTo(FilterMode.Trilinear), name + ": filter_linear_mipmap");
                Assert.That(ti.wrapMode, Is.EqualTo(name == "aura_noise" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp),
                    name + ": repeat_enable for the noise, repeat_disable for the art");
                var tex = Resources.Load<Texture2D>("Art/Aura/" + name);
                Assert.That(tex, Is.Not.Null, name + ": loads by name");
                Assert.That(GraphicsFormatUtility.IsCompressedFormat(tex.graphicsFormat), Is.False, name + ": " + tex.graphicsFormat);
                Assert.That(tex.mipmapCount, Is.GreaterThan(1), name + ": its mipmaps");
            }
            var wolf = (TextureImporter)AssetImporter.GetAtPath(ArtFolder + "aura_wolf.png");
            var settings = new TextureImporterSettings();
            wolf.ReadTextureSettings(settings);
            Assert.That(wolf.textureType, Is.EqualTo(TextureImporterType.SingleChannel), "the grey picture: one channel (L8)");
            Assert.That(settings.singleChannelComponent, Is.EqualTo(TextureImporterSingleChannelComponent.Red));
            Assert.That(Resources.Load<Texture2D>("Art/Aura/aura_wolf").format, Is.EqualTo(TextureFormat.R8));
        }

        /// <summary>The light behind his left shoulder as Tools/look/make_pictures.py draws it (wave_of_light): a translucent
        /// wave (dim on average), clear of the quad's edges (no mipmap bleed). Measured where it stands beside him, in metres
        /// (his left is the viewer's right): it rises behind the shoulder and breaks outward above it, a bright crest over a
        /// dark hollow; nothing of it lies before his face, and it fades into the body's fire at the bottom.</summary>
        [Test]
        public void TheWaveBreaksAboveHisShoulderAndLeavesHisFaceClear()
        {
            Pic img = Pic.Load(ArtFolder + "aura_wolf.png");
            Assert.That((img.W, img.H), Is.EqualTo((512, 512)), "the wave's art: 512 x 512");
            AuraLayer l = Layer(LobbyAura.WolfName);
            double left = l.Centre.x - l.Size.x * 0.5, right = left + l.Size.x, top = l.Centre.y + l.Size.y * 0.5, foot = top - l.Size.y;
            // a box beside him (x to his left from his middle, y up from the floor): how bright on average, and its brightest
            (double mean, double most) Box(double x0, double x1, double y0, double y1)
            {
                int u0 = (int)Math.Round((x0 - left) / l.Size.x * 512), u1 = (int)Math.Round((x1 - left) / l.Size.x * 512);
                int v0 = (int)Math.Round((top - y1) / l.Size.y * 512), v1 = (int)Math.Round((top - y0) / l.Size.y * 512);
                double sum = 0.0, most = 0.0;
                for (int y = v0; y < v1; y++)
                    for (int x = u0; x < u1; x++)
                    {
                        double lum = img.Lum(x, y);
                        sum += lum;
                        most = Math.Max(most, lum);
                    }
                return (sum / ((u1 - u0) * (double)(v1 - v0)), most);
            }
            double mean = Box(left, right, foot, top).mean, ring = 0.0;
            for (int i = 0; i < 512; i++)
                foreach (int j in new[] { 0, 1, 510, 511 })
                    ring = Math.Max(ring, Math.Max(img.Lum(i, j), img.Lum(j, i)));
            Assert.That(mean > 0.1 && mean < 0.35, Is.True, $"the wave is translucent (mean {mean:F2})");
            Assert.That(ring, Is.LessThan(0.1), "it keeps clear of the quad's edges");
            Assert.That(Box(left, 0.09, 1.50, 1.78).most, Is.LessThan(0.1), "nothing before his face");
            Assert.That(Box(0.14, 0.31, 1.39, 1.53).mean, Is.GreaterThan(0.2), "it rises behind his shoulder");
            double crest = Box(0.30, 0.55, 1.67, 1.84).mean, hollow = Box(0.38, 0.45, 1.50, 1.61).mean;
            Assert.That(crest > 0.4 && hollow < 0.1, Is.True, $"a bright crest breaks over a dark hollow ({crest:F2}, {hollow:F2})");
            Assert.That(Box(right - 0.03, right, foot, top).mean, Is.LessThan(0.02), "its spray ends before the quad does: no straight cut");
            Assert.That(Box(left, right, foot, foot + 0.03).mean, Is.LessThan(0.25 * Box(left, right, 1.505, 1.64).mean), "it fades out at the bottom");
        }

        /// <summary>The fire round the hero as tools/media/make_aura.py draws it (_flames_art) on its quad (LAYERS'
        /// AuraFlames), as the lobby draws it in STAND TALL (the brighter of its two layers: the flames in red, the
        /// outline in green): brightest at his outline, rising on both sides past his shoulders, the flames alone too,
        /// not stopping at his waist, clear of the quad's edges, the outline's edge smooth down his shins.</summary>
        [Test]
        public void TheFireHugsHisOutlineAndRisesPastHisShoulders()
        {
            Pic src = Pic.Load(ArtFolder + "aura_flames.png");
            Assert.That((src.W, src.H), Is.EqualTo((256, 512)), "the fire's art: 256 x 512");
            AuraLayer l = Layer(LobbyAura.FlamesName);
            Vector2 sz = l.Size, c = l.Centre;
            double bottom = c.y - sz.y * 0.5;
            // the lit layer: max(r, g); the flames alone: r
            double Lit(int x, int y) => Math.Max(src.Red(x, y), src.Green(x, y));
            double At(double xm, double ym)
            {
                double u = Math.Min(Math.Max(xm / sz.x + 0.5, 0.0), 0.999);
                double v = Math.Min(Math.Max(1.0 - (ym - bottom) / sz.y, 0.0), 0.999);
                return Lit((int)(u * 256), (int)(v * 512));
            }
            Assert.That(At(-0.37, 1.17) > 0.5 && At(0.37, 1.17) > 0.5, Is.True, "the fire hugs his outline (just off his elbows)");
            double far = 0.0, leftUp = 0.0, rightUp = 0.0, low = 0.0, total = 0.0;
            int nFar = 0, nLeft = 0, nRight = 0;
            double flLeft = 0.0, flRight = 0.0, farLine = 0.0;
            for (int y = 0; y < 512; y += 2)
            {
                double ym = bottom + (1.0 - (y + 0.5) / 512.0) * sz.y;
                for (int x = 0; x < 256; x += 2)
                {
                    double xm = ((x + 0.5) / 256.0 - 0.5) * sz.x;
                    double i = Lit(x, y);
                    total += i;
                    if (ym < 1.0)
                        low += i;
                    if (ym >= 1.05 && ym < 1.3 && Math.Abs(xm) > 0.55 && Math.Abs(xm) < 0.7)
                    {
                        far += i;
                        nFar++;
                        farLine = Math.Max(farLine, src.Green(x, y));
                    }
                    if (ym >= 1.45 && ym < 1.85 && Math.Abs(xm) > 0.2 && Math.Abs(xm) < 0.5)
                    {
                        if (xm < 0.0)
                        {
                            leftUp += i;
                            flLeft += src.Red(x, y);
                            nLeft++;
                        }
                        else
                        {
                            rightUp += i;
                            flRight += src.Red(x, y);
                            nRight++;
                        }
                    }
                }
            }
            double near = (At(-0.37, 1.17) + At(0.37, 1.17)) * 0.5;
            double farMean = far / Math.Max(nFar, 1);
            Assert.That(near, Is.GreaterThan(3.0 * farMean), $"brightest at his outline ({near:F2} there, {farMean:F2} out at the sides)");
            double lu = leftUp / Math.Max(nLeft, 1), ru = rightUp / Math.Max(nRight, 1);
            Assert.That(lu > 0.15 && ru > 0.15, Is.True, $"tongues rise past his shoulders on both sides ({lu:F2}, {ru:F2})");
            double fl = flLeft / Math.Max(nLeft, 1), fr = flRight / Math.Max(nRight, 1);
            Assert.That(fl > 0.15 && fr > 0.15 && farLine < 0.05, Is.True,
                $"the flames alone rise past his shoulders too ({fl:F2}, {fr:F2}); the outline keeps to his outline");
            foreach (int side in new[] { -1, 1 })
            {
                var xs = new List<double>();
                for (int y = 0; y < 512; y++)
                {
                    double ym = bottom + (1.0 - (y + 0.5) / 512.0) * sz.y;
                    if (ym >= 0.15 && ym <= 0.6)
                        xs.Add(EdgeAt(src, y, (int)((0.18 * side / sz.x + 0.5) * 256.0), side));
                }
                double sq = 0.0;
                for (int k = 1; k < xs.Count - 1; k++)
                    sq += Math.Pow(xs[k + 1] - 2.0 * xs[k] + xs[k - 1], 2.0);
                double rms = Math.Sqrt(sq / Math.Max(xs.Count - 2, 1));
                Assert.That(xs.Count > 80 && rms < 0.25, Is.True,
                    $"the outline's edge runs smooth down his {(side < 0 ? "right" : "left")} shin (rms {rms:F2} texel)");
            }
            Assert.That(low, Is.LessThan(total * 0.7), $"the fire does not stop at his waist ({100.0 * low / Math.Max(total, 0.001):F0} % of its light under 1 m)");
            double ring = 0.0;
            for (int k = 0; k < 512; k++)
                foreach (int j in new[] { 0, 255 })
                    ring = Math.Max(ring, Lit(j, k));
            for (int k = 0; k < 256; k++)
                ring = Math.Max(ring, Lit(k, 0));
            Assert.That(ring, Is.LessThan(0.12), "the fire keeps clear of the quad's sides and top");
        }

        /// <summary>_edge_at: where the row's outline (the green), walking out from x_mid (texels, inside his leg) toward
        /// `dir`, first rises through halfway between its fill there and its peak at his edge (texels, to a fraction of
        /// one).</summary>
        static double EdgeAt(Pic img, int y, int xMid, int dir)
        {
            int w = img.W;
            double fill = img.Green(xMid, y);
            double peak = -1.0;
            int x = xMid;
            while (x > 0 && x < w - 1)
            {
                double g = img.Green(x, y);
                if (g > peak)
                    peak = g;
                else if (g < peak - 0.05)
                    break;
                x += dir;
            }
            double level = (fill + peak) * 0.5;
            x = xMid;
            while (x > 0 && x < w - 1)
            {
                double b = img.Green(x, y);
                if (b >= level)
                {
                    double a = img.Green(x - dir, y);
                    return (x - dir) + dir * (b != a ? (level - a) / (b - a) : 0.0);
                }
                x += dir;
            }
            return xMid;
        }

        // ---------------------------------------------------------------- the shader

        /// <summary>The aura's shader compiles for the phone's two APIs (GLES 3 and Vulkan, MapBuilderTests'
        /// WorldShaders_CompileForThePhone says why the vertex stage's compile checks both stages).</summary>
        [Test]
        public void TheShaderCompilesForThePhone()
        {
            Shader shader = MapMaterials.LoadShader(LobbyAura.ShaderName);
            Assert.That(shader, Is.Not.Null);
            var problems = new List<string>();
            if (ShaderUtil.ShaderHasError(shader))
                foreach (ShaderMessage m in ShaderUtil.GetShaderMessages(shader))
                    problems.Add(m.message);
            ShaderData data = ShaderUtil.GetShaderData(shader);
            int compiled = 0;
            for (int si = 0; si < data.SubshaderCount; si++)
            {
                ShaderData.Subshader sub = data.GetSubshader(si);
                for (int pi = 0; pi < sub.PassCount; pi++)
                {
                    ShaderData.Pass pass = sub.GetPass(pi);
                    foreach (ShaderCompilerPlatform platform in new[] { ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.Vulkan })
                    {
                        ShaderData.VariantCompileInfo info = pass.CompileVariant(ShaderType.Vertex, Array.Empty<string>(), platform,
                            BuildTarget.Android);
                        compiled++;
                        string what = "pass " + pass.Name + " " + platform;
                        if (!info.Success)
                            problems.Add(what + ": does not compile");
                        foreach (ShaderMessage m in info.Messages)
                            if (m.severity == ShaderCompilerMessageSeverity.Error)
                                problems.Add(what + ": " + m.message + " " + m.messageDetails + " (" + m.file + ":" + m.line + ")");
                        if (info.ShaderData == null || info.ShaderData.Length == 0)
                            problems.Add(what + ": no code");
                        else if (!BothStages(platform, info.ShaderData))
                            problems.Add(what + ": the program does not hold both stages");
                    }
                }
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            Assert.That(compiled, Is.EqualTo(2), "one pass, two APIs");
        }

        // GLES 3's GLSL text has an "#ifdef VERTEX" and an "#ifdef FRAGMENT" part; Vulkan's blob two SMOL-V modules
        static bool BothStages(ShaderCompilerPlatform platform, byte[] code)
        {
            string text = Encoding.ASCII.GetString(code);
            if (platform == ShaderCompilerPlatform.GLES3x)
                return text.Contains("#ifdef VERTEX") && text.Contains("#ifdef FRAGMENT");
            int modules = 0;
            for (int at = text.IndexOf("LOMS", StringComparison.Ordinal); at >= 0; at = text.IndexOf("LOMS", at + 4, StringComparison.Ordinal))
                modules++;
            return modules == 2;
        }

        /// <summary>
        /// A picture read from its PNG without the renderer (Godot's Image.load_png_from_buffer), its pixels counted as
        /// Godot's get_pixel(x, y) counts them (the top row first; Unity's LoadImage keeps the bottom row first). Lum is
        /// Godot's convert(FORMAT_L8): the mean of red, green and blue (a grey picture's one value).
        /// </summary>
        internal sealed class Pic
        {
            public int W, H;
            byte[] r, g, b;

            public static Pic Load(string assetPath)
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    Assert.That(tex.LoadImage(File.ReadAllBytes(assetPath)), Is.True, assetPath + " loads");
                    var pic = new Pic { W = tex.width, H = tex.height };
                    int n = pic.W * pic.H;
                    pic.r = new byte[n];
                    pic.g = new byte[n];
                    pic.b = new byte[n];
                    bool one = tex.format == TextureFormat.R8 || tex.format == TextureFormat.R16;
                    bool alpha = tex.format == TextureFormat.Alpha8;
                    Color32[] px = tex.GetPixels32();
                    for (int y = 0; y < pic.H; y++)
                        for (int x = 0; x < pic.W; x++)
                        {
                            Color32 c = px[(pic.H - 1 - y) * pic.W + x];
                            int i = y * pic.W + x;
                            if (one || alpha)
                            {
                                byte v = alpha ? c.a : c.r;
                                pic.r[i] = v;
                                pic.g[i] = v;
                                pic.b[i] = v;
                            }
                            else
                            {
                                pic.r[i] = c.r;
                                pic.g[i] = c.g;
                                pic.b[i] = c.b;
                            }
                        }
                    return pic;
                }
                finally
                {
                    Object.DestroyImmediate(tex);
                }
            }

            public double Red(int x, int y) => r[y * W + x] / 255f;
            public double Green(int x, int y) => g[y * W + x] / 255f;

            public double Lum(int x, int y)
            {
                int i = y * W + x;
                return (byte)((r[i] + g[i] + b[i]) / 3) / 255f;
            }
        }
    }
}
