using NUnit.Framework;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the app's half of "what this phone could not keep" (Core's StorageGate; Tools/ported_from/gap_keep.txt):
    /// the scene flow, made before any page is on the screen, has the server's client follow it, so BUY and the paid rooms
    /// are shut with one plain line. The rules themselves are engine-free: Tests/Net.Protocol/Relay/CloudIdentityTests
    /// (the key), Tests/Server/ServerStorageTests (what is shut), Tests/Core/Mobile/PhonePolicyTests (the line).
    /// </summary>
    public class KeepAccountTests
    {
        string dir;
        TestLines log;
        ServerApi api;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            StorageGate.ResetForTests();
            GameScenes.PendingNotice = null;
            dir = PlatformTestKit.NewFolder();
            log = new TestLines();
            api = new ServerApi(null, new StillClock(), new FileStore(dir), null, log);
            Services.Register(api);
        }

        [TearDown]
        public void Restore()
        {
            Services.Reset();
            StorageGate.ResetForTests();
            GameScenes.PendingNotice = null;
            GameScenes.SceneIn = null;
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
    }
}
