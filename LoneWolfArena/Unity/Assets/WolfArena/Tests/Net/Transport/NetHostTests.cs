// Relay lane, STEP 2e: App's RegisterNet step (Scripts/App/RegisterNet.cs) and what it sets up (Net/NetHost.cs): the
// game's sockets, and Godot's Game.cloud_service(): a Cloud made on first use with the game's services, behind THE LIVE
// RELAY GATE (PLAN 2.6). Above all: a Cloud made by RegisterNet never opens RELAY_URL while ServerConfig.LiveWrites is
// off (every dev and test build), however long it tries, and opens a test relay (LW_MQTT_URL) only. The sockets under
// the gate are the tests' own (RecordingNetFactory: each URL it is asked for is written down, nothing connects), so
// not even a broken gate could reach the live relay from here. App is above Net (Net.Tests cannot see it): AppRoot's
// step and App's Pump are reached by their names, as AppRoot.Start and the frame loop run them.
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.Net.Tests
{
    public class NetHostTests
    {
        const string TestRelay = "ws://127.0.0.1:47821/mqtt";
        static readonly string[] EnvNames = { "LW_MQTT_URL", "LW_NET_ROLE", "LW_AWAY_GRACE_MS" };

        readonly Dictionary<string, string> envBefore = new Dictionary<string, string>();
        FakeClock clock;
        RecordingLog log;
        MemoryFileStore files;
        FakeServerLink server;
        Cloud lobby;

        [SetUp]
        public void SetUp()
        {
            foreach (string n in EnvNames)
            {
                envBefore[n] = Environment.GetEnvironmentVariable(n);
                Environment.SetEnvironmentVariable(n, null);
            }
            ResetAll();
            clock = new FakeClock();
            log = new RecordingLog();
            files = new MemoryFileStore();
            server = new FakeServerLink();
            files.WriteBytes(Cloud.KeyPath(), NetGolden.SavedKeyFile(1));    // (a phone that has its key: it goes online at once)
            // What AppRoot's earlier steps register (RegisterPlatform, RegisterData, RegisterServer).
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(files);
            Services.Register(new GameState(files, clock, null, log));
            Services.Register<IServerLink>(server);
        }

        [TearDown]
        public void TearDown()
        {
            lobby?.StopLobby();
            lobby = null;
            ResetAll();
            foreach (KeyValuePair<string, string> e in envBefore)
                Environment.SetEnvironmentVariable(e.Key, e.Value);
            envBefore.Clear();
        }

        static void ResetAll()
        {
            NetHost.ResetForTests();
            Services.Reset();
            AppType("Pump").GetMethod("ResetForTests").Invoke(null, null);
        }

        static Type AppType(string name)
        {
            Type t = Type.GetType("WolfArena.App." + name + ", WolfArena.App");
            Assert.That(t, Is.Not.Null, "WolfArena.App." + name);
            return t;
        }

        /// <summary>AppRoot's RegisterNet step, as AppRoot.Start runs it.</summary>
        static void RegisterNet()
        {
            MethodInfo step = AppType("AppRoot").GetMethod("RegisterNet", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(step, Is.Not.Null, "App/RegisterNet.cs implements AppRoot.RegisterNet");
            step.Invoke(null, null);
        }

        static MethodInfo pumpStep;

        /// <summary>One frame of App's Pump (every step added to it, as Pump.Update runs them).</summary>
        static void PumpFrame(double delta)
        {
            pumpStep ??= AppType("Pump").GetMethod("StepForTests");
            pumpStep.Invoke(null, new object[] { delta });
        }

        /// <summary>Frames of `delta` for `seconds` of the game's time (the clock moves with them).</summary>
        void Frames(double seconds, double delta)
        {
            for (double t = 0.0; t < seconds; t += delta)
            {
                clock.TicksUs += (long)Math.Round(delta * 1000000.0);
                clock.UnixTime += delta;
                PumpFrame(delta);
            }
        }

        /// <summary>RegisterNet, then the sockets under the gate swapped for the tests' own; the game's Cloud, its lobby started.</summary>
        Cloud LobbyThroughRegisterNet(RecordingNetFactory sockets)
        {
            RegisterNet();
            Assert.That(Services.Get<INetFactory>(), Is.InstanceOf<NetFactory>(), "RegisterNet registered the game's sockets");
            Services.Register<INetFactory>(sockets);
            Cloud cloud = NetHost.CloudService();
            cloud.StartLobby();
            lobby = cloud;
            return cloud;
        }

        [Test]
        public void ACloudMadeByRegisterNetNeverOpensTheLiveRelayWhileLiveWritesAreOff()
        {
            Assert.That(ServerConfig.LiveWrites, Is.False, "a dev build: live writes off");
            // The live relay, as a dev APK (a player build) asks for it: named on purpose, since without LW_MQTT_URL
            // the Editor's relay is RelayConfig.DeadUrl. The sockets under the gate are the tests' own: nothing
            // connects.
            Environment.SetEnvironmentVariable("LW_MQTT_URL", Cloud.RELAY_URL);
            Assert.That(Cloud.RelayUrl(), Is.EqualTo(Cloud.RELAY_URL), "the Cloud asks for the live relay");
            var sockets = new RecordingNetFactory();
            Cloud cloud = LobbyThroughRegisterNet(sockets);
            Frames(15 * 60, 0.25);
            Assert.That(sockets.Sockets, Is.GreaterThan(3), "it kept trying: a new socket each time");
            Assert.That(sockets.Urls, Is.Empty, "no socket was asked to connect: " + string.Join(" ", sockets.Urls));
            Assert.That(cloud.Status, Is.Not.EqualTo("online"));
            Assert.That(log.With("live writes off in this build").Count, Is.EqualTo(1), "the gate says why, once");
        }

        [Test]
        public void ACloudMadeByRegisterNetConnectsToTheTestRelayOnly()
        {
            Environment.SetEnvironmentVariable("LW_MQTT_URL", TestRelay);
            var sockets = new RecordingNetFactory();
            LobbyThroughRegisterNet(sockets);
            Frames(60, 0.25);
            Assert.That(sockets.Urls, Is.Not.Empty, "the test relay is asked for");
            Assert.That(sockets.Urls, Is.All.EqualTo(TestRelay));
            Assert.That(log.With("live writes off in this build"), Is.Empty);
        }

        /// The owner's rule (local tests never touch the live servers): without LW_MQTT_URL the Editor's relay is
        /// RelayConfig.DeadUrl, the discard port of this machine. The gate lets it through (this machine: a test
        /// relay), so the Cloud made by RegisterNet asks its sockets for the dead port only, never RELAY_URL, and the
        /// gate has nothing to refuse.
        [Test]
        public void WithoutLwMqttUrlTheEditorsCloudAsksForTheDeadPortOnly()
        {
            Assert.That(Environment.GetEnvironmentVariable("LW_MQTT_URL"), Is.Null, "cleared for the test");
            Assert.That(RelayConfig.PlayerBuild, Is.False, "the Editor is no player build");
            Assert.That(Cloud.RelayUrl(), Is.EqualTo(RelayConfig.DeadUrl), "the Editor's relay without LW_MQTT_URL");
            var sockets = new RecordingNetFactory();
            Cloud cloud = LobbyThroughRegisterNet(sockets);
            Frames(60, 0.25);
            Assert.That(sockets.Urls, Is.Not.Empty, "the dead port is asked for");
            Assert.That(sockets.Urls, Is.All.EqualTo(RelayConfig.DeadUrl), "never the live relay: " + string.Join(" ", sockets.Urls));
            Assert.That(cloud.Status, Is.Not.EqualTo("online"));
            Assert.That(log.With("live writes off in this build"), Is.Empty, "nothing for the gate to refuse");
        }

        [Test]
        public void TheCloudIsMadeOnFirstUseWithTheGamesServicesAndRunsInThePump()
        {
            var restore = new FakeRestoreLink();
            Services.Register<IRestoreLink>(restore);
            var api = new ServerApi(new SilentHttp(), clock, files, Services.Get<GameState>(), log);
            Services.Register(api);
            RegisterNet();
            Assert.That(NetHost.Cloud, Is.Null, "nothing made at the start (Game.cloud_service(): on first use)");
            Assert.That(NetHost.Events, Is.Null);
            Assert.That(Services.TryGet(out Cloud _), Is.False, "Game.cloud is null until then");
            Cloud cloud = NetHost.CloudService();
            Assert.That(NetHost.CloudService(), Is.SameAs(cloud), "made once");
            Assert.That(NetHost.Cloud, Is.SameAs(cloud));
            Assert.That(Services.Get<Cloud>(), Is.SameAs(cloud));
            Assert.That(Services.Get<ICloudLink>(), Is.SameAs(cloud));
            Assert.That(cloud.Restore, Is.SameAs(restore), "DeviceRestore, as cloud.gd's restore");
            Assert.That(api.Cloud, Is.SameAs(cloud), "the server signs with it (server_api.gd _cloud(): Game.cloud)");
            Assert.That(NetHost.Events, Is.Not.Null, "the app's pause and resume reach it");
            Assert.That(NetHost.Events.gameObject.name, Is.EqualTo(NetHost.HostName));
            Assert.That(NetHost.Events.Cloud, Is.SameAs(cloud));
            bool ran = false;
            cloud.CallDeferred(() => ran = true);
            PumpFrame(0.016);
            Assert.That(ran, Is.True, "its Process runs in App's Pump, every frame");
            Assert.That(cloud.Status, Is.EqualTo(""), "nothing goes online until the game asks (start_lobby)");
        }

        [Test]
        public void WithoutDeviceRestoreTheCloudHasNoneAndAServerCloudGivenEarlierStays()
        {
            var earlier = new Cloud(new RecordingNetFactory(), clock, files, null, server, log);
            var api = new ServerApi(new SilentHttp(), clock, files, Services.Get<GameState>(), log) { Cloud = earlier };
            Services.Register(api);
            RegisterNet();
            Cloud cloud = NetHost.CloudService();
            Assert.That(cloud.Restore, Is.Null);
            Assert.That(api.Cloud, Is.SameAs(earlier), "(server_api.gd: its identity first)");
        }

        [Test]
        public void AServiceTheCloudNeedsThatIsNotThereIsAnErrorOfTheStart()
        {
            Services.Reset();
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(files);
            RegisterNet();
            Assert.That(() => NetHost.CloudService(), Throws.InvalidOperationException.With.Message.Contains("GameState"));
            Assert.That(NetHost.Cloud, Is.Null, "nothing half made");
            Assert.That(NetHost.Events, Is.Null);
        }

        /// <summary>Godot sends NOTIFICATION_APPLICATION_PAUSED / _RESUMED on Android and iOS only: not in the Editor.</summary>
        [Test]
        public void TheEditorsPauseDoesNotReachTheCloud()
        {
            RegisterNet();
            Cloud cloud = NetHost.CloudService();
            NetHost.Events.OnApplicationPause(true);
            Assert.That(cloud.PausedUnix, Is.EqualTo(0.0));
            cloud.PauseChanged(true);
            Assert.That(cloud.PausedUnix, Is.EqualTo(clock.UnixTime), "(a phone's pause: the Cloud's own call)");
        }

        // ---------------------------------------------------------------- the voice (STEP 3d): NetVoice.hub()

        [Test]
        public void TheVoiceHubIsMadeWithTheCloudAndRunsInThePumpAfterIt()
        {
            RegisterNet();
            Assert.That(NetHost.Voice, Is.Null, "nothing made at the start");
            Assert.That(NetVoice.Hub, Is.Null);
            Cloud cloud = NetHost.CloudService();
            NetVoice voice = NetHost.Voice;
            Assert.That(voice, Is.Not.Null, "cloud.gd _ready: NetVoice.hub()");
            Assert.That(NetVoice.Hub, Is.SameAs(voice));
            Assert.That(NetHost.VoiceService(), Is.SameAs(voice), "made once");
            Assert.That(NetHost.CloudService(), Is.SameAs(cloud));
            Assert.That(NetHost.Voice, Is.SameAs(voice), "the Cloud asked for again: the same hub");
            VoiceAppEvents events = NetHost.VoiceEvents;
            Assert.That(events.gameObject.name, Is.EqualTo(NetHost.VoiceHostName));
            Assert.That(events.Voice, Is.SameAs(voice));
            Assert.That(voice.OnAndroid, Is.False, "no IPlatform registered: not a phone");
            // Ready ran: the MIC TEST's player (ME), Unity's, under the voice's object.
            Assert.That(voice.Talkers.Count, Is.EqualTo(1));
            Assert.That(voice.Talkers[0].Id, Is.EqualTo(NetVoice.ME));
            var me = voice.Out as UnityVoicePlayer;
            Assert.That(me, Is.Not.Null);
            Assert.That(me.PlayerObject.transform.parent, Is.SameAs(events.transform));
            Assert.That(events.Io.Players, Is.EqualTo(new[] { me }));
            // Its Process runs in App's Pump: the MIC TEST with the test tone starts capturing in the next frame.
            bool tone = NetVoice.ToneSource;
            try
            {
                NetVoice.ToneSource = true;
                voice.TestLoop = true;
                Assert.That(voice.Capturing, Is.False);
                PumpFrame(0.016);
                Assert.That(voice.Capturing, Is.True, "its _process ran");
                voice.TestLoop = false;
                PumpFrame(0.016);
                Assert.That(voice.Capturing, Is.False);
            }
            finally
            {
                NetVoice.ToneSource = tone;
            }
        }

        [Test]
        public void TheVoiceHearsTheAppAndItsEndStopsTheMicrophone()
        {
            RegisterNet();
            NetVoice voice = NetHost.VoiceService();
            Assert.That(NetHost.Cloud, Is.Null, "the hub needs no Cloud (Game.cloud null: no channel)");
            Assert.That(voice.Channel(), Is.EqualTo(""));
            VoiceAppEvents events = NetHost.VoiceEvents;
            events.OnApplicationFocus(false);
            Assert.That(voice.FocusLost, Is.True, "NOTIFICATION_APPLICATION_FOCUS_OUT");
            events.OnApplicationPause(true);
            Assert.That(voice.Paused, Is.False, "the Editor's pause is not a phone's (Godot: Android and iOS only)");
            voice.Notification(NetVoice.AppEvent.Paused);
            Assert.That(voice.Paused, Is.True, "(a phone's pause: NetVoice's own call)");
            bool tone = NetVoice.ToneSource;
            try
            {
                NetVoice.ToneSource = true;
                voice.Notification(NetVoice.AppEvent.Resumed);
                voice.TestLoop = true;
                PumpFrame(0.016);
                Assert.That(voice.Capturing, Is.True);
                NetHost.ResetForTests();
                Assert.That(voice.Capturing, Is.False, "the hub out of the tree: the microphone stopped (_exit_tree)");
                Assert.That(NetVoice.Hub, Is.Null);
                Assert.That(NetHost.Voice, Is.Null);
                Assert.That(events == null, Is.True, "its object destroyed");
            }
            finally
            {
                NetVoice.ToneSource = tone;
            }
        }

        [Test]
        public void TheVoiceIsMadeWithTheGamesPlatformAndNeedsItsGameState()
        {
            Services.Register<IPlatform>(new AndroidPlatform());
            RegisterNet();
            NetVoice voice = NetHost.VoiceService();
            Assert.That(voice.OnAndroid, Is.True, "IPlatform.OsName: on_android");
            Assert.That(voice.MicAllowed(), Is.False, "RECORD_AUDIO not granted (IPlatform.MicGranted)");
            NetHost.ResetForTests();
            Services.Reset();
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Assert.That(() => NetHost.VoiceService(), Throws.InvalidOperationException.With.Message.Contains("GameState"));
            Assert.That(NetHost.Voice, Is.Null, "nothing half made");
            Assert.That(NetHost.VoiceEvents, Is.Null);
        }

        /// <summary>An Android phone without the microphone's permission (only what NetVoice reads of IPlatform).</summary>
        sealed class AndroidPlatform : IPlatform
        {
            public string OsName => "Android";
            public string UniqueId => "";
            public string Model => "";
            public bool HasFeature(string tag) => false;
            public void Vibrate(int ms) { }
            public int VirtualKeyboardHeight => 0;
            public string ClipboardGet() => "";
            public void ClipboardSet(string text) { }
            public void OpenUrl(string url) { }
            public float ScreenRefreshRate => 60f;
            public float[] SafeAreaInsets => new float[4];
            public bool MicGranted => false;
            public void RequestMic(Action<bool> done) { }
            public string SigningCheck(IList<byte[]> acceptedCertSha256) => "unknown (tests)";
            public string ArchitectureName => "arm64";
            public bool PerAppIds() => false;
        }
    }
}
