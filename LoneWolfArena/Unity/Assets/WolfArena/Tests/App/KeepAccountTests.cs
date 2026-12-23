using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Server;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the app's half of "what this phone could not keep" (Core's StorageGate; Tools/ported_from/gap_keep.txt):
    /// the scene flow, made before any page is on the screen, has the server's client follow it, so BUY and the paid rooms
    /// are shut with one plain line; and a start that could not copy the old game's files, which saves nothing, says so in
    /// a popup over the first lobby. The rules themselves are engine-free: Tests/Net.Protocol/Relay/CloudIdentityTests
    /// (the key), Tests/Server/ServerStorageTests (what is shut), Tests/Core/Mobile/PhonePolicyTests (the line), and
    /// SnapshotTests (the copy).
    /// </summary>
    public class KeepAccountTests
    {
        string dir;
        TestLines log;
        ServerApi api;
        LobbyEntry entry;
        Func<Transform, ICharacterModel> heroWas;

        static void ResetTheApp()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            StorageGate.ResetForTests();
            GameScenes.PendingNotice = null;
            GameScenes.SceneIn = null;
            FileStore.SnapshotCopyHookForTests = null;
        }

        [SetUp]
        public void Fresh()
        {
            ResetTheApp();
            heroWas = LobbyStage.NewHero;
            LobbyStage.NewHero = null;
            dir = PlatformTestKit.NewFolder();
            log = new TestLines();
            api = new ServerApi(null, new StillClock(), new FileStore(dir), null, log);
            Services.Register(api);
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Scene lobby = SceneManager.GetSceneByName(SceneNames.Lobby);
            if (lobby.IsValid() && lobby.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("KeepAccountTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(lobby);
            }
            LobbyStage.NewHero = heroWas;
            ResetTheApp();
            PlatformTestKit.RemoveFolder(dir);
        }

        [Test]
        public void TheSceneFlowShutsTheMoneyPartsWhileTheKeyIsNotOnTheDisk()
        {
            var flow = new SceneFlow();
            Assert.That(flow, Is.Not.Null);
            Assert.That(api.ClosedWhy("buy"), Is.EqualTo(""));
            StorageGate.SetKey(StorageGate.FULL);
            foreach (string part in new[] { "buy", "paid", "withdraw" })
                Assert.That(api.ClosedWhy(part), Is.EqualTo("STORAGE IS FULL: FREE SOME SPACE"), part);
            StorageGate.SetKey("");
            Assert.That(api.ClosedWhy("buy"), Is.EqualTo(""), "open again once the key is kept");
        }

        // the scene flow's way to the lobby, until its screen is built
        IEnumerator ToTheLobby(SceneFlow flow)
        {
            LobbyEntry before = entry;
            flow.GotoLobby();
            float until = Time.realtimeSinceStartup + 30f;
            do
            {
                yield return null;
                entry = Object.FindAnyObjectByType<LobbyEntry>();
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the lobby is built");
            }
            while (entry == null || entry == before || entry.View == null);
        }

        int Said(string text) => entry.View.Query<Label>().ToList().Count(l => l.text == text);

        [UnityTest]
        public IEnumerator AFirstCopyThatCannotBeMadeIsSaidInAPopupOverTheLobbyOnceARun()
        {
            // A Godot phone with a full storage: nothing is saved in this start, and nobody said so.
            const string saved = "{\n\t\"_sig\": \"ab\",\n\t\"name\": \"OLD WOLF\"\n}";
            PlatformTestKit.Put(dir, "profile.json", saved);
            FileStore.SnapshotCopyHookForTests = path => throw new IOException("No space left on device");
            FileStore store = FileStore.OpenForGame(dir, 46, new StillClock(), log);
            Assert.That(store.WriteText("user://profile.json", "{}"), Is.False, "nothing is written in this start");
            UiServices.Register();
            var flow = new SceneFlow();
            Services.Register<ISceneFlow>(flow);
            yield return ToTheLobby(flow);
            Assert.That(Said("NOTHING IS SAVED NOW"), Is.EqualTo(1), "the popup's title");
            Assert.That(Said("Your saved game could not be copied, so nothing you do now is saved. Nothing is lost: all you had is as it was. "
                + "Free some space on this phone, then close the game and start it again."), Is.EqualTo(1));
            foreach (string part in new[] { "buy", "paid", "withdraw" })
                Assert.That(api.ClosedWhy(part), Is.EqualTo(StorageGate.NOT_COPIED), part);
            yield return ToTheLobby(flow);
            Assert.That(Said("NOTHING IS SAVED NOW"), Is.EqualTo(0), "once a run");
            Assert.That(File.ReadAllText(Path.Combine(dir, "profile.json")), Is.EqualTo(saved), "what the player had is as it was");
        }

        [Test]
        public void AMatchsOwnNoticeIsSaidFirst()
        {
            StorageGate.SetCopy(StorageGate.NOT_COPIED);
            var flow = new SceneFlow();
            GameScenes.PendingNotice = ("LONE WOLF DUO", ServerApi.CLOSED_TEXT);
            flow.SayNotCopied();
            Assert.That(GameScenes.TakePendingNotice(), Is.EqualTo(("LONE WOLF DUO", ServerApi.CLOSED_TEXT)));
            flow.SayNotCopied();
            Assert.That(GameScenes.TakePendingNotice(), Is.EqualTo((SceneFlow.NOT_COPIED_TITLE, SceneFlow.NOT_COPIED_TEXT)), "the lobby after it");
            flow.SayNotCopied();
            Assert.That(GameScenes.TakePendingNotice(), Is.Null, "once a run");
        }
    }
}
