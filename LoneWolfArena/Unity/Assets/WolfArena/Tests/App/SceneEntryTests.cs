using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.App;
using WolfArena.Core;

namespace WolfArena.App.Tests
{
    /// <summary>PlayMode: every scene but Bootstrap builds itself through the entry its lane registered.</summary>
    public class SceneEntryTests
    {
        const string Scene = SceneNames.Loading;
        Type laneEntry;   // the entry a lane registered for the scene (restored after each test)

        public sealed class ProbeEntry : MonoBehaviour
        {
            public bool AwakeRan;
            void Awake() => AwakeRan = true;
        }

        public sealed class OtherEntry : MonoBehaviour
        {
        }

        [SetUp]
        public void ForgetTheLanesEntry()
        {
            laneEntry = SceneEntry.EntryFor(Scene);
            SceneEntry.Unregister(Scene);
        }

        [TearDown]
        public void RestoreTheLanesEntry()
        {
            SceneEntry.Unregister(Scene);
            if (laneEntry != null)
                SceneEntry.Register(Scene, laneEntry);
        }

        [UnityTest]
        public IEnumerator TheRegisteredEntryBuildsTheScene()
        {
            SceneEntry.Register<ProbeEntry>(Scene);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var holder = UnityEngine.Object.FindAnyObjectByType<SceneEntry>();
            Assert.That(holder, Is.Not.Null, "ProjectSetup put a SceneEntry object in " + Scene);
            Assert.That(holder.gameObject.scene.name, Is.EqualTo(Scene));
            Assert.That(holder.Entry, Is.InstanceOf<ProbeEntry>());
            Assert.That(((ProbeEntry)holder.Entry).AwakeRan, Is.True);
            Assert.That(Camera.main, Is.Not.Null, "the scene has its Main Camera");
        }

        [UnityTest]
        public IEnumerator NothingRegisteredLeavesTheSceneEmpty()
        {
            LogAssert.Expect(LogType.Log, "WolfArena: scene " + Scene + " has no entry registered (SceneEntry.Register): it stays empty");
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var holder = UnityEngine.Object.FindAnyObjectByType<SceneEntry>();
            Assert.That(holder, Is.Not.Null);
            Assert.That(holder.Entry, Is.Null);
            Assert.That(holder.GetComponents<Component>(), Has.Length.EqualTo(2), "a Transform and the SceneEntry only");
        }

        [Test]
        public void ASceneHasOneEntry()
        {
            SceneEntry.Register<ProbeEntry>(Scene);
            Assert.DoesNotThrow(() => SceneEntry.Register<ProbeEntry>(Scene), "the same entry again changes nothing");
            Assert.That(SceneEntry.EntryFor(Scene), Is.EqualTo(typeof(ProbeEntry)));
            var error = Assert.Throws<InvalidOperationException>(() => SceneEntry.Register<OtherEntry>(Scene));
            StringAssert.Contains(Scene, error.Message);
            Assert.That(SceneEntry.EntryFor(Scene), Is.EqualTo(typeof(ProbeEntry)), "the first entry stays");
        }

        [Test]
        public void RegisterNeedsASceneAndAMonoBehaviour()
        {
            Assert.Throws<ArgumentException>(() => SceneEntry.Register<ProbeEntry>(""));
            Assert.Throws<ArgumentException>(() => SceneEntry.Register<ProbeEntry>(null));
            Assert.Throws<ArgumentException>(() => SceneEntry.Register(Scene, typeof(string)));
            Assert.That(SceneEntry.EntryFor(Scene), Is.Null);
            Assert.That(SceneEntry.EntryFor(null), Is.Null);
        }
    }
}
