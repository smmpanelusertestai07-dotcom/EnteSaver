// PROFILE's view of the hero (App/Scenes/LobbyStage.Profile.cs) on the lobby's own stage with the app's own hero: what of him is on the
// screen, measured on the vertices he wears, in each of the looks and on a short and a long screen; alone, there and home again.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class ProfileFigureStageTests
    {
        const double FRAME = 1.0 / 60.0;

        Func<Transform, ICharacterModel> heroWas;
        float yawWas;
        Material skyWas;
        bool fogWas;
        AmbientMode ambientModeWas;
        Color ambientWas;
        SphericalHarmonicsL2 probeWas;
        GameObject parent;
        LobbyStage stage;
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
            parent = new GameObject("ProfileFigureStageTests");
            var eye = new GameObject("Camera");
            eye.transform.SetParent(parent.transform, false);
            cam = eye.AddComponent<Camera>();
            cam.aspect = 16f / 9f;
            stage = LobbyStage.Build(parent.transform, cam, "default", 2, true);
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

        void Way()
        {
            for (int i = 0; stage.CameraMoving; i++)
            {
                stage.StepCamera(FRAME);
                Assert.That(i, Is.LessThan(60));
            }
        }

        /// <summary>The room PROFILE leaves him on a canvas `w` wide: from the end of CAREER's words to the name card (px).</summary>
        static (float left, float right) Room(float w)
        {
            float card = w - SocialTexts.MARGIN - Mathf.Clamp(Mathf.Round(w * 0.3f), 384f, 460f);
            return (SocialTexts.WORDS_LEFT + SocialTexts.WordsWidth(card), card);
        }

        [Test]
        public void TheWholeOfHimStandsBetweenTheWordsAndTheCardInEveryLook([Values(4f / 3f, 16f / 9f, 20f / 9f)] float aspect)
        {
            // the interface's canvas: 1280 x 720 at least, longer or higher as the screen is
            float w = Mathf.Max(1280f, 720f * aspect), h = Mathf.Max(720f, 1280f / aspect);
            var (left, right) = Room(w);
            cam.aspect = aspect;
            stage.ShowFigure((left + right) * 0.5 / w);
            Way();
            foreach (LookInfo look in Looks.All)
            {
                m.ApplyBundle(look.Id);
                m.PlayLobby(false);
                for (int i = 0; i < 30; i++)
                    m.Animate((float)FRAME);
                m.EvaluateGraph();
                m.UpdateSkeleton();
                float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                foreach (Vector3 v in AuraSilhouette.Posed(m, new List<int>()))
                {
                    Vector3 p = cam.WorldToViewportPoint(v);
                    x0 = Mathf.Min(x0, p.x * w);
                    x1 = Mathf.Max(x1, p.x * w);
                    y0 = Mathf.Min(y0, (1f - p.y) * h);
                    y1 = Mathf.Max(y1, (1f - p.y) * h);
                }
                string where = FormattableString.Invariant($"{look.Id} at {aspect:0.00}: {x0:0}..{x1:0} across, {y0:0}..{y1:0} down; his room {left:0}..{right:0}");
                Debug.Log("PROFILE " + where);
                Assert.That(x0, Is.GreaterThan(left), where);
                Assert.That(x1, Is.LessThan(right), where);
                Assert.That(y0, Is.InRange(40f, 200f), where + ": his head clear of the edge, and near");
                Assert.That(y1, Is.InRange(560f, h - 8f), where + ": he stands on the page");
            }
        }

        [Test]
        public void HeIsAloneThereAndTheRowStandsAgainAtHome()
        {
            Vector3 home = cam.transform.position;
            stage.ShowMembers(new List<(string id, int slot, string bundle)> { ("b", 0, "blaze") });
            stage.SyncLineup(true, false);
            stage.FrameMainView();
            Way();
            Vector3 row = cam.transform.position;
            Vector3 beside = stage.GroupView.transform.position;
            stage.ShowFigure(0.58);
            Way();
            Vector3 there = cam.transform.position;
            Assert.That(Vector3.Distance(there, row), Is.GreaterThan(0.3f));
            foreach (Renderer r in stage.GroupView.GetComponentsInChildren<Renderer>())
                Assert.That(r.bounds.max.y, Is.LessThan(-1f), r.name + " below the yard");
            foreach (Renderer r in stage.LineUp.GetComponentsInChildren<Renderer>())
                if (!r.transform.IsChildOf(stage.LineUp.transform.Find("Platform_0")))
                    Assert.That(r.bounds.max.y, Is.LessThan(-1f), r.transform.parent.name + " below the yard");

            // a friend goes meanwhile: the lobby frames its own view, and the page takes the camera back
            stage.ShowMembers(new List<(string id, int slot, string bundle)>());
            stage.FrameMainView();
            stage.ShowFigure(0.58);
            Way();
            Assert.That(Vector3.Distance(cam.transform.position, there), Is.LessThan(1e-3f));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++)
                stage.ShowFigure(0.58);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L), "bytes allocated by 10 frames of the page");

            stage.LeaveFigure();
            Way();
            Assert.That(Vector3.Distance(cam.transform.position, home), Is.LessThan(1e-3f), "home");
            Assert.That(Vector3.Distance(stage.GroupView.transform.position, beside), Is.LessThan(1e-4f));
        }

        [Test]
        public void TheAppsPageFindsTheStage()
        {
            ProfileHooks.Install();
            Assert.That(ProfileFigure.Of, Is.Not.Null);
            Assert.That(ProfileFigure.Of(new Lobby()), Is.Null, "a lobby that is on no scene has none");
        }
    }
}
