// WARDROBE's closer view (App/Scenes/LobbyStage.Closer.cs) on the lobby's own stage with the app's own hero: what of him is on
// the screen, measured on the vertices he wears, in each of the looks and on a short and a long screen; the way there and back.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class WardrobeCloserTests
    {
        const double FRAME = 1.0 / 60.0;

        /// <summary>The canvas is this high on every screen of a phone (px), and the page's title and X end this far down.</summary>
        const float CANVAS_H = 720f, TITLE_BOTTOM = 64f;

        Func<Transform, ICharacterModel> heroWas;
        float yawWas;
        Material skyWas;
        bool fogWas;
        AmbientMode ambientModeWas;
        Color ambientWas;
        SphericalHarmonicsL2 probeWas;
        GameObject parent;
        LobbyStage stage;
        LobbyWardrobeStage w;
        CharacterModel m;
        Camera cam;

        [SetUp]
        public void SetUp()
        {
            heroWas = LobbyStage.NewHero;
            yawWas = LobbyStage.HeroYaw;
            skyWas = RenderSettings.skybox;
            fogWas = RenderSettings.fog;
            ambientModeWas = RenderSettings.ambientMode;
            ambientWas = RenderSettings.ambientLight;
            probeWas = RenderSettings.ambientProbe;
            Services.Reset();
            LobbyStage.NewHero = IntegrationHooks.NewLobbyHero;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            parent = new GameObject("WardrobeCloserTests");
            var eye = new GameObject("Camera");
            eye.transform.SetParent(parent.transform, false);
            cam = eye.AddComponent<Camera>();
            cam.aspect = 16f / 9f;
            stage = LobbyStage.Build(parent.transform, cam, "default", 2, true);
            w = new LobbyWardrobeStage(stage);
            m = stage.Hero as CharacterModel;
            Assert.That(m, Is.Not.Null, "the app's own hero");
        }

        [TearDown]
        public void TearDown()
        {
            if (stage != null)
            {
                if (stage.Aura != null)
                {
                    var follow = stage.Aura.GetComponent<LobbyAuraQuality>();
                    if (follow != null)
                        follow.Stop();
                    stage.Aura.Release();
                }
                if (m != null)
                    m.ReleaseGraph();
                stage.Dispose();
            }
            stage = null;
            Object.DestroyImmediate(parent);
            RenderSettings.skybox = skyWas;
            RenderSettings.fog = fogWas;
            RenderSettings.ambientMode = ambientModeWas;
            RenderSettings.ambientLight = ambientWas;
            RenderSettings.ambientProbe = probeWas;
            LobbyStage.NewHero = heroWas;
            LobbyStage.HeroYaw = yawWas;
            Services.Reset();
        }

        void Stands(double seconds)
        {
            for (double t = 0.0; t < seconds; t += FRAME)
            {
                w.Step(FRAME);
                m.Animate((float)FRAME);
            }
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        /// <summary>The way to its end; how long it took (s) and how far the camera went in its first and its last frame.</summary>
        double Way(out float first, out float last)
        {
            double t = 0.0;
            first = last = -1f;
            while (stage.CameraMoving)
            {
                Vector3 was = cam.transform.position;
                stage.StepCamera(FRAME);
                last = Vector3.Distance(was, cam.transform.position);
                if (first < 0f)
                    first = last;
                t += FRAME;
                Assert.That(t, Is.LessThan(1.0));
            }
            return t;
        }

        /// <summary>What of him is on the screen, in canvas pixels from the left and from the top.</summary>
        Rect Drawn(float canvasW)
        {
            float left = float.MaxValue, right = float.MinValue, top = float.MaxValue, bottom = float.MinValue;
            foreach (Vector3 v in AuraSilhouette.Posed(m, new List<int>()))
            {
                Vector3 p = cam.WorldToViewportPoint(v);
                if (p.z <= 0f || p.y < 0f || p.y > 1f)
                    continue;
                left = Mathf.Min(left, p.x * canvasW);
                right = Mathf.Max(right, p.x * canvasW);
                top = Mathf.Min(top, (1f - p.y) * CANVAS_H);
                bottom = Mathf.Max(bottom, (1f - p.y) * CANVAS_H);
            }
            return Rect.MinMaxRect(left, top, right, bottom);
        }

        Transform Bone(string name)
        {
            foreach (Transform t in m.GetComponentsInChildren<Transform>(true))
                if (string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase))
                    return t;
            Assert.Fail("no bone " + name);
            return null;
        }

        [Test]
        public void HeadAndChestStandClearOfTheCardsAndTheTitleInEveryLook([Values(16f / 9f, 20f / 9f)] float aspect)
        {
            float canvasW = CANVAS_H * aspect;
            cam.aspect = aspect;
            w.MoveCamera(true);
            Way(out _, out _);
            w.MoveCloser(true);
            Way(out _, out _);
            foreach (LookInfo look in Looks.All)
            {
                w.Wear(look.Id);
                w.Stand(0.0);
                Stands(0.5);
                Rect at = Drawn(canvasW);
                string where = FormattableString.Invariant($"{look.Id} at {aspect:0.00}: {at.xMin:0}..{at.xMax:0} across, his top at {at.yMin:0} of {canvasW:0} x {CANVAS_H:0}");
                Debug.Log("CLOSER " + where);
                Assert.That(at.xMin, Is.GreaterThan(WardrobeRules.COL_RIGHT + 8f), where + ": clear of the cards");
                Assert.That(at.xMax, Is.LessThan(canvasW - 8f), where + ": whole across");
                Assert.That(at.yMin, Is.InRange(TITLE_BOTTOM, CANVAS_H * 0.27f), where + ": below the title, and near");
                // his face: a hand's width above the head's joint
                Vector3 face = cam.WorldToViewportPoint(Bone("head").position + new Vector3(0f, 0.08f, 0f));
                Assert.That(1f - face.y, Is.InRange(0.2f, 1f / 3f), where + ": his face in the upper third");
                Vector3 hips = cam.WorldToViewportPoint(Bone("pelvis").position);
                Assert.That(1f - hips.y, Is.GreaterThan(0.85f), where + ": from the belt up");
                // he looks down at himself in it as well, and stays clear of the cards
                w.LookAtHimself(0.0);
                Stands(0.7);
                Assert.That(Drawn(canvasW).xMin, Is.GreaterThan(WardrobeRules.COL_RIGHT), where + ": his look at himself");
            }
        }

        [Test]
        public void HisShoesStandWholeAndClearOfTheCardsAndTheButton([Values(16f / 9f, 20f / 9f)] float aspect)
        {
            float canvasW = CANVAS_H * aspect;
            cam.aspect = aspect;
            w.MoveCamera(true);
            Way(out _, out _);
            w.MoveCloser(true);
            Way(out _, out _);
            w.MoveToShoes();
            Assert.That((stage.CameraCloser, stage.CameraAtShoes), Is.EqualTo((false, true)));
            Assert.That(Way(out _, out _), Is.EqualTo(LobbyStage.CAM_MOVE_S).Within(1.5 * FRAME));
            foreach (string look in new[] { "default", "wolf", "w_koel" })
            {
                w.Wear(look);
                w.Stand(0.0);
                Stands(0.5);
                foreach (string bone in new[] { "ball_l", "ball_r", "calf_l", "calf_r" })
                {
                    Vector3 p = cam.WorldToViewportPoint(Bone(bone).position);
                    string where = FormattableString.Invariant($"{look}'s {bone} at {aspect:0.00}: {p.x * canvasW:0} across, {(1f - p.y) * CANVAS_H:0} down");
                    Debug.Log("SHOES " + where);
                    Assert.That(p.z, Is.GreaterThan(0f), where);
                    Assert.That(p.x * canvasW, Is.InRange(WardrobeRules.COL_RIGHT + 60f, canvasW + WardrobeRules.VIEW_OFFSETS.xMin), where + ": beside the cards and the magnifier");
                    Assert.That((1f - p.y) * CANVAS_H, Is.InRange(TITLE_BOTTOM + 20f, CANVAS_H + WardrobeRules.ROW_OFFSETS.yMin - 20f), where + ": over EQUIP");
                }
            }
            Vector3 there = cam.transform.position;
            stage.FollowViewport();
            Assert.That(Vector3.Distance(there, cam.transform.position), Is.LessThan(1e-4f), "the screen's size asked for again: he stays there");
            w.MoveCamera(false);
            Assert.That(stage.CameraAtShoes, Is.False);
            Way(out _, out _);
            w.MoveCamera(true);
            Way(out _, out _);
            Assert.That(cam.transform.position.y, Is.EqualTo(LobbyStage.CAM_WARD_Y).Within(1e-3f), "WARDROBE opened again: the whole of him");
        }

        [Test]
        public void TheWayThereAndBackIsShortAndEndsSoftly()
        {
            w.MoveCamera(true);
            Way(out _, out _);
            Vector3 whole = cam.transform.position;
            w.MoveCloser(true);
            Assert.That(stage.CameraCloser, Is.True);
            double took = Way(out float first, out float last);
            Assert.That(took, Is.EqualTo(LobbyStage.CAM_MOVE_S).Within(1.5 * FRAME));
            Assert.That(last, Is.LessThan(0.05f * first), "a soft end");
            Assert.That(Vector3.Distance(whole, cam.transform.position), Is.GreaterThan(1.5f), "nearer");
            Vector3 near = cam.transform.position;
            stage.FollowViewport();
            Assert.That(Vector3.Distance(near, cam.transform.position), Is.LessThan(1e-4f), "the screen's size asked for again: he stays as near");
            w.MoveCloser(false);
            Assert.That(stage.CameraCloser, Is.False);
            Way(out _, out _);
            Assert.That(Vector3.Distance(whole, cam.transform.position), Is.LessThan(1e-3f), "back at the whole of him");

            // turned round half way: from where it is
            w.MoveCloser(true);
            for (int i = 0; i < 8; i++)
                stage.StepCamera(FRAME);
            Vector3 there = cam.transform.position;
            w.MoveCloser(false);
            stage.StepCamera(FRAME);
            Assert.That(Vector3.Distance(there, cam.transform.position), Is.LessThan(0.2f), "no jump");
            Way(out _, out _);

            // home from the closer view, and WARDROBE opened again: the whole of him
            w.MoveCloser(true);
            Way(out _, out _);
            w.MoveCamera(false);
            Assert.That(stage.CameraCloser, Is.False);
            Way(out _, out _);
            w.MoveCamera(true);
            Way(out _, out _);
            Assert.That(Vector3.Distance(whole, cam.transform.position), Is.LessThan(1e-3f));
        }
    }
}
