// PlayMode tests of the way onto the big map: the map made in parts is the map made at once, the page over it rises and never goes
// back, the player's seconds begin when it is gone, and BACK on the way leaves nothing behind.
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.Bay;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class BayLoadTests
    {
        sealed class Flow : ISceneFlow
        {
            public int Lobby;
            public void GotoLogin() { }
            public void GotoLobby() => Lobby++;
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneNames.Arena;
        }

        GameState game;
        ISceneFlow flow;
        Flow asked;

        [OneTimeSetUp]
        public void Fonts()
        {
            if (!Services.TryGet<IUiFonts>(out _))
                UiServices.Register();                           // (as the app's start: no page is drawn without them)
            Services.TryGet(out game);
            Services.TryGet(out flow);
            var own = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            own.LoadAll();
            Services.Register<GameState>(own);
            Services.Register<ISceneFlow>(asked = new Flow());
        }

        [OneTimeTearDown]
        public void Back()
        {
            if (game == null)
            {
                Services.Reset();                                // (none was in before: the tests' reset, as the neighbours)
                return;
            }
            Services.Register<GameState>(game);
            if (flow != null)
                Services.Register<ISceneFlow>(flow);
        }

        [UnityTearDown]
        public IEnumerator Away()
        {
            BayEntry.InParts = null;
            BayStart.Wanted = false;
            Loading.CoverAll = false;
            Loading.ForgetTheCardForTests();
            Time.timeScale = 1f;
            Scene empty = SceneManager.CreateScene("After the way in " + Time.frameCount), was = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(empty);
            yield return SceneManager.UnloadSceneAsync(was);
        }

        // each child of the map: its name, its corners and its room
        static List<string> All(BayWorld w)
        {
            var all = new List<string>();
            foreach (MeshFilter f in w.Root.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null)
                    all.Add(f.name + " " + f.sharedMesh.vertexCount + " " + f.sharedMesh.bounds.center.ToString("F2") + " " + f.sharedMesh.bounds.size.ToString("F2"));
            foreach (MeshCollider c in w.Root.GetComponentsInChildren<MeshCollider>(true))
                all.Add(c.name + " body " + c.sharedMesh.vertexCount);
            return all;
        }

        [UnityTest]
        public IEnumerator MadeInPartsTheMapIsTheMapMadeAtOnce()
        {
            var at = new GameObject("At once");
            var whole = new BayWorld();
            whole.Build(at.transform);
            List<string> want = All(whole);
            (int, int, int) sums = (whole.Pieces, whole.Triangles, whole.Corners);
            whole.Dispose();
            Object.Destroy(at);
            yield return null;

            at = new GameObject("In parts");
            var parts = new BayWorld();
            float was = 0f;
            var took = new List<double>();
            var clock = new Stopwatch();
            using (IEnumerator<float> all = parts.Parts(at.transform).GetEnumerator())
                for (int i = 0; ; i++)
                {
                    clock.Restart();
                    if (!all.MoveNext())
                        break;
                    took.Add(clock.Elapsed.TotalMilliseconds);
                    Assert.That(all.Current, Is.InRange(was, 1f), "how much is done goes back at part " + i);
                    was = all.Current;
                    if (i % 8 == 7)
                        yield return null;                       // (nothing it holds on to may be gone with a picture)
                }
            Assert.AreEqual(sums, (parts.Pieces, parts.Triangles, parts.Corners));
            Assert.AreEqual(want, All(parts));
            Assert.Greater(took.Count, 80, "so few parts: each is long");
            took.Sort();
            double sum = 0.0;
            took.ForEach(t => sum += t);
            UnityEngine.Debug.Log("the map in " + took.Count + " parts, " + (int)sum + " ms, the longest five " + string.Join(" ", took.GetRange(took.Count - 5, 5).ConvertAll(t => ((int)t).ToString())));
            parts.Dispose();
            Object.Destroy(at);
        }

        IEnumerator Open()
        {
            BayEntry.InParts = true;
            BayStart.Wanted = true;
            Loading.ForgetTheCardForTests();
            Loading.CoverAll = true;                             // (as in the app: the page of every match)
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            for (int i = 0; i < 10 && Object.FindFirstObjectByType<BayEntry>()?.Cover == null; i++)
                yield return null;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ThePageRisesUntilTheMatchCanBePlayedAndHisSecondsBeginThen()
        {
            yield return Open();
            var entry = Object.FindFirstObjectByType<BayEntry>();
            Assert.IsNotNull(entry.Cover, "nothing lies over the scene while the map is made");
            double was = 0.0, making = 0.0;
            int moved = 0;
            for (double end = Time.realtimeSinceStartupAsDouble + 200.0; !entry.Ready && Time.realtimeSinceStartupAsDouble < end;)
            {
                if (entry.Cover != null)
                {
                    double shown = entry.Cover.Page.Progress;
                    Assert.GreaterOrEqual(shown, was, "the water of the page falls");
                    moved += shown > was ? 1 : 0;
                    was = shown;
                    if (entry.Match != null && entry.Match.Made < 1f)
                        making = shown;
                    Assert.AreEqual(0f, Time.timeScale, "somebody falls while there is no ground, or before he is seen");
                }
                yield return null;
            }
            Assert.IsTrue(entry.Ready, "the match never begins");
            Assert.Greater(moved, 20, "the page stood still");
            Assert.That(making, Is.InRange(0.7, 0.86), "the page's water does not go with what is made");
            Assert.Greater(was, 0.8, "the page went long before its water was high");
            Assert.IsNull(entry.Cover);
            BayMatch match = entry.Match;
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsTrue(match.enabled && match.Choosing, "nobody asks him where he lands");
            Assert.Greater(match.ChoiceLeft, BayMatch.CHOICE_S - 1.0, "his seconds ran under the page");
            Assert.AreEqual(0.0, match.Clock);
            Assert.AreEqual(BayTown.MEN, match.AliveCount);
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsNull(GameObject.Find("MatchCover"), "the page lies over the match");
            Assert.Less(match.ChoiceLeft, BayMatch.CHOICE_S, "his seconds never run");
            UnityEngine.Debug.Log("the way in: " + entry.WayIn.ToString("F1") + " s, " + match.PartsMade + " parts, the longest " + (int)match.LongestPart + " ms");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator BackOnTheWayInLeavesNothingBehind()
        {
            yield return Open();
            var entry = Object.FindFirstObjectByType<BayEntry>();
            for (double end = Time.realtimeSinceStartupAsDouble + 100.0; (entry.Match == null || entry.Match.Made < 0.5f) && Time.realtimeSinceStartupAsDouble < end;)
                yield return null;
            Assert.IsNotNull(entry.Match);
            Assert.Less(entry.Match.Made, 1f);
            int lobby = asked.Lobby;
            entry.Back();
            Assert.AreEqual(lobby + 1, asked.Lobby, "BACK does not lead to the lobby");
            Assert.AreEqual(1f, Time.timeScale);
            yield return null;
            yield return null;
            Assert.IsNull(Object.FindFirstObjectByType<BayMatch>());
            Assert.IsNull(GameObject.Find("Monsoon Bay"), "half a map is left");
            Assert.IsNotNull(entry.Cover, "the page goes before the lobby is there");
            Assert.IsFalse(entry.Ready);
            entry.Back();
            Assert.AreEqual(lobby + 1, asked.Lobby, "a second BACK asks for the lobby again");
        }
    }
}
