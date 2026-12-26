using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// The page GUNS in the Lobby scene: every gun's own shape and pictures are read and stand in one picture, filmed only while
    /// the page is open; closed, nothing of it is left. (Its words, numbers and buttons: GunsPageTests.)
    /// </summary>
    public class GunsSceneTests
    {
        sealed class NoFlow : ISceneFlow
        {
            public void GotoLogin() { }
            public void GotoLobby() { }
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneManager.GetActiveScene().name;
        }

        static void ResetTheServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Game.World.GraphicsLevels.Scale3D = 1f;
        }

        LobbyEntry entry;

        [SetUp]
        public void OnlyTheTestsServices()
        {
            ResetTheServices();
            UiServices.Register();
            Services.Register<ISceneFlow>(new NoFlow());
            entry = null;
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            var lobby = SceneManager.GetSceneByName(SceneNames.Lobby);
            if (lobby.IsValid() && lobby.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("GunsSceneTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(lobby);
            }
            ResetTheServices();
        }

        IEnumerator LoadTheLobby()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Lobby, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while ((entry = Object.FindAnyObjectByType<LobbyEntry>()) == null || entry.View == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "LobbyEntry builds the lobby");
                yield return null;
            }
        }

        static bool Drawn => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        [UnityTest]
        public IEnumerator EveryGunStandsInThePictureAndNothingIsLeftOfItAfterwards()
        {
            yield return LoadTheLobby();
            Lobby view = entry.View;
            view.OpenGuns();
            GunsPage page = GunsPage.Of(view);
            foreach (string id in Weapons.GunIds())
            {
                page.Show(id);
                for (int k = 0; k < 10 && page.View.Gun != id; k++)
                    yield return null;
                Assert.That(page.View.Gun, Is.EqualTo(id), "read within a few frames");
                yield return null;
                if (!Drawn)
                    continue;
                GameObject stage = GameObject.Find("GunView");
                Assert.That(stage, Is.Not.Null);
                foreach (MeshFilter f in stage.GetComponentsInChildren<MeshFilter>())
                {
                    if (f.name == "Ground")
                        continue;
                    Assert.That(f.sharedMesh, Is.Not.Null, id);
                    Assert.That(f.sharedMesh.GetIndexCount(0) / 3, Is.InRange(400, 6000), id + ": a gun of its own, light enough");
                    Material m = f.GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(m.shader.isSupported, Is.True);
                    Assert.That(m.GetTexture("_Base").width, Is.EqualTo(1024), id + ": its colours");
                    Assert.That(m.GetTexture("_Mask").width, Is.EqualTo(512), id + ": how rough it is");
                }
                Assert.That(page.View.Film.width, Is.EqualTo(GunView.FILM_W));
                Assert.That(page.View.Eye.targetTexture, Is.SameAs(page.View.Film), "into its own picture, never the screen");
            }
            double was = page.View.Turn.Yaw;
            yield return null;
            yield return null;
            Assert.That(page.View.Turn.Yaw, Is.Not.EqualTo(was), "it turns with the lobby's frames");
            RenderTexture film = page.View.Film;
            view.GoBack();
            yield return new WaitForSecondsRealtime(LobbyDialogs.PAGE_FADE_S * 3f);
            yield return null;
            Assert.That(GunsPage.Of(view), Is.Null);
            Assert.That(GameObject.Find("GunView"), Is.Null, "its stage is gone");
            Assert.That(film == null, Is.True, "and its picture");
        }
    }
}
