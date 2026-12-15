// The lan lane, STEP 2: App's LanHooks (Scripts/App/LanHooks.cs), Godot's Game.lan_service() and Game.local_match():
// the Lan made once, on first use, with the registered services (Ready() run: offline), its Process in App's Pump, the
// object that gives it the app's pause (a phone's only), and `online and session is Lan`. No socket is opened here (HOST
// and JOIN are LanLoopbackTests' and LanPlayTests'): the Lan is only made and asked. Android's multicast lock is none in
// the Editor.
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public class LanHooksTests
    {
        string folder;
        TestLines log;
        StillClock clock;
        FileStore files;
        GameState game;

        [SetUp]
        public void Fresh()
        {
            ResetAll();
            folder = PlatformTestKit.NewFolder();
            log = new TestLines();
            clock = new StillClock { TicksUs = 50_000_000 };
            files = new FileStore(folder, log);
            game = new GameState(files, clock, null, log);
            // What AppRoot's earlier steps register (RegisterPlatform, RegisterData, RegisterServer).
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(files);
            Services.Register(game);
            Services.Register<IServerLink>(new NoServer());
        }

        [TearDown]
        public void Forget()
        {
            ResetAll();
            PlatformTestKit.RemoveFolder(folder);
        }

        static void ResetAll()
        {
            LanHooks.ResetForTests();
            NetHost.ResetForTests();
            Services.Reset();
            Pump.ResetForTests();
        }

        /// <summary>App's Pump has a step of `lan` (its Process).</summary>
        static bool Pumped(Lan lan)
        {
            FieldInfo steps = typeof(Pump).GetField("Steps", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(steps, Is.Not.Null, "Pump keeps its steps in Steps");
            foreach (object s in (IEnumerable)steps.GetValue(null))
            {
                if (s is Action<double> step && ReferenceEquals(step.Target, lan))
                    return true;
            }
            return false;
        }

        [Test]
        public void TheLanIsMadeOnceOnFirstUseAndRuns()
        {
            Assert.That(LanHooks.Lan, Is.Null, "Game.lan: none before something asks");
            Assert.That(LanHooks.Events, Is.Null);
            Lan lan = LanHooks.LanService();
            Assert.That(lan, Is.Not.Null);
            Assert.That(LanHooks.LanService(), Is.SameAs(lan), "made once");
            Assert.That(LanHooks.Lan, Is.SameAs(lan));
            Assert.That(lan.Cloud.Status, Is.EqualTo("offline"), "its _ready ran");
            Assert.That(lan.Role, Is.EqualTo(""), "nothing open: HOST and JOIN are the tab's");
            Assert.That(Pumped(lan), Is.True, "its _process: a step of App's Pump");
            Pump.StepForTests(0.016);
            Assert.That(lan.Cloud.Status, Is.EqualTo("offline"));
            Assert.That(LanHooks.Events, Is.Not.Null);
            Assert.That(LanHooks.Events.gameObject.name, Is.EqualTo(LanHooks.HostName));
            Assert.That(LanHooks.Events.Lan, Is.SameAs(lan));
            Assert.That(NetHost.Cloud, Is.Null, "the online Cloud is asked only for a key (HOST or JOIN)");
        }

        [Test]
        public void TheAppsPauseReachesTheLanOnAPhoneOnly()
        {
            Lan lan = LanHooks.LanService();
            LanHooks.Events.OnApplicationPause(true);
            Assert.That(lan.Cloud.AppPaused(), Is.EqualTo(Application.isMobilePlatform),
                "cloud.gd _notification: Godot sends the pause on Android and iOS only");
            LanHooks.Events.OnApplicationPause(false);
            Assert.That(lan.Cloud.AppPaused(), Is.False);
        }

        [Test]
        public void ALocalMatchIsAnOnlineMatchWhoseSessionIsTheLan()
        {
            Lan lan = LanHooks.LanService();
            Assert.That(LanHooks.LocalMatch(), Is.False, "TODO(duelnet): no Game.online or Game.session yet");
            LanHooks.Online = () => true;
            LanHooks.Session = () => lan;
            Assert.That(LanHooks.LocalMatch(), Is.True, "online and session is Lan");
            LanHooks.Session = () => lan.Cloud;
            Assert.That(LanHooks.LocalMatch(), Is.True, "the Lan's Cloud is the Lan");
            LanHooks.Session = () => new Cloud(null, clock, files, game, null, log);
            Assert.That(LanHooks.LocalMatch(), Is.False, "an online match");
            LanHooks.Session = () => null;
            Assert.That(LanHooks.LocalMatch(), Is.False);
            LanHooks.Session = () => lan;
            LanHooks.Online = () => false;
            Assert.That(LanHooks.LocalMatch(), Is.False, "not online: no match against another phone");
            Assert.That(LanHooks.LocalMatch(true, lan.Cloud), Is.True);
            Assert.That(LanHooks.LocalMatch(false, lan.Cloud), Is.False);
        }

        [Test]
        public void ResetForTestsForgetsTheLanAndItsStep()
        {
            Lan lan = LanHooks.LanService();
            GameObject host = LanHooks.Events.gameObject;
            LanHooks.Online = () => true;
            LanHooks.ResetForTests();
            Assert.That(LanHooks.Lan, Is.Null);
            Assert.That(LanHooks.Events, Is.Null);
            Assert.That(host == null, Is.True, "its object is gone");
            Assert.That(Pumped(lan), Is.False, "its step left the Pump");
            Assert.That(LanHooks.Online, Is.Null);
            Assert.That(LanHooks.LanService(), Is.Not.SameAs(lan), "a new Lan next time");
        }

        [Test]
        public void ThereIsNoMulticastLockOffAPhone()
        {
            Assert.That(MulticastLock.Acquire(), Is.Null, "the Editor (Godot: OS.get_name() != \"Android\")");
            Assert.That(MulticastLock.TAG, Is.EqualTo("lonewolf"), "lan.gd's tag");
        }

        sealed class NoServer : IServerLink
        {
            public bool HelloOk => false;
            public bool Closed => false;
            public bool AccountBlocked => false;
            public bool Full => false;
            public long ServerOffset => 0;
            public void Hello() { }
        }
    }
}
