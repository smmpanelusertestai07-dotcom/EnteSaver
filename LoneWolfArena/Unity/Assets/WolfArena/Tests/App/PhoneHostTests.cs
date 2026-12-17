using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Net;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the mobile lane's PhoneHost (App/Mobile/PhoneHost.cs) on a phone of the test's own (IPhoneCalls), its
    /// frames stepped by hand: the screen's rule per scene, a phone call (in a match too), the heat, the network's and
    /// the other lines (where, when and one at a time; the lobby's own notice), low memory, a resume, a new audio device
    /// (the music, the ambience and the voice chat's talkers play on), a new start's host, and PhoneNotice's slide, stay
    /// and fade. PhoneHostLobbyTests below: the background with the Lobby scene loaded.
    /// </summary>
    public class PhoneHostTests
    {
        internal sealed class TestPhone : IPhoneCalls
        {
            public long Boot = 5_000;
            public NetSample NetNow = NetSample.Up(NetKind.Wifi);
            public int Mode;
            public int Thermal;
            public bool Saver;
            public long Free = -1;
            public int SettingsOpened;
            public readonly List<string> Asked = new List<string>();

            public long SinceBootMs() => Boot;
            public NetSample Net(NetKind kind) => NetNow;
            public int AudioMode() => Mode;
            public int ThermalStatus() => Thermal;
            public bool PowerSave() => Saver;
            public long FreeBytes() => Free;

            public bool OpenAppSettings()
            {
                SettingsOpened++;
                return true;
            }

            public bool ShouldExplain(string permission)
            {
                Asked.Add(permission);
                return true;
            }
        }

        internal sealed class TestClock : IClock
        {
            public long TicksMs { get; set; } = 1_000;
            public long TicksUs => TicksMs * 1000;
            public double UnixTime => UnixMs / 1000.0;
            public long UnixMs { get; set; } = 1_700_000_000_000;
        }

        /// <summary>A match's screens that count the background's call (arena.gd _notification PAUSED).</summary>
        sealed class CountingScreens : IMatchScreens
        {
            public int AppPausedCalls;
            public bool PauseOpen => false;
            public void ShowResults(GDict result, Arena arena) { }
            public void OpenPause(Arena arena, Action closed) { }
            public void ClosePause() { }
            public void AppPaused() => AppPausedCalls++;
            public void Back() { }
        }

        TestPhone phone;
        TestClock clock;
        PhoneHost host;
        bool touch;
        bool waiting;
        Func<bool> touching;
        Func<bool> lobbyWaits;
        Func<NetworkReachability> reachability;
        Func<string, string, string, bool> lobbyToast;
        string folder;
        readonly List<string> lines = new List<string>();

        [SetUp]
        public void Fresh()
        {
            PhoneHost.ResetForTests();
            Services.Reset();
            touching = PhoneHost.Touching;
            reachability = PhoneHost.Reachability;
            lobbyWaits = PhoneHost.LobbyWaits;
            lobbyToast = PhoneHost.LobbyToast;
            touch = false;
            waiting = false;
            PhoneHost.Touching = () => touch;
            PhoneHost.LobbyWaits = () => waiting;
            PhoneHost.Reachability = () => NetworkReachability.ReachableViaLocalAreaNetwork;
            PhoneHost.LobbyToast = (text, caption, icon) => false;   // a lobby without its notices (a test's own say)
            AudioListener.pause = false;
            phone = new TestPhone();
            clock = new TestClock();
            host = PhoneHost.Ensure(clock, null, phone);
            lines.Clear();
            Application.logMessageReceived += Heard;
        }

        [TearDown]
        public void Forget()
        {
            Application.logMessageReceived -= Heard;
            PhoneHost.ResetForTests();
            PhoneHost.Touching = touching;
            PhoneHost.Reachability = reachability;
            PhoneHost.LobbyWaits = lobbyWaits;
            PhoneHost.LobbyToast = lobbyToast;
            AudioListener.pause = false;
            Services.Reset();
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        void Heard(string line, string stack, LogType type) => lines.Add(line);

        int Said(string what) => lines.FindAll(l => l == "WolfArena: phone " + what).Count;

        [Test]
        public void TheScreenStaysOnInAMatchAndSleepsInAMenuLeftAlone()
        {
            host.EnterScene(SceneNames.Arena);
            host.Step(ScreenAwake.MENU_IDLE_S + 60.0);
            Assert.That(host.ScreenKeptOn, Is.True, "a match never sleeps (the Godot game's keep_screen_on)");
            Assert.That(PhoneHost.SleepTimeoutSet, Is.EqualTo(SleepTimeout.NeverSleep));

            host.EnterScene(SceneNames.Lobby);
            host.Step(ScreenAwake.MENU_IDLE_S - 1.0);
            Assert.That(host.ScreenKeptOn, Is.True, "the lobby, touched lately");
            host.Step(2.0);
            Assert.That(host.ScreenKeptOn, Is.False, "the lobby left alone");
            Assert.That(PhoneHost.SleepTimeoutSet, Is.EqualTo(SleepTimeout.SystemSetting), "the phone's own screen timeout");
            Assert.That(Said("screen sleeps as the phone's setting (a menu left alone)"), Is.EqualTo(1));

            touch = true;
            host.Step(0.1);
            touch = false;
            Assert.That(host.ScreenKeptOn, Is.True, "a touch keeps it on again");
            Assert.That(PhoneHost.SleepTimeoutSet, Is.EqualTo(SleepTimeout.NeverSleep));
        }

        [Test]
        public void APartOfTheGameHoldsTheScreenOnInAMenu()
        {
            host.EnterScene(SceneNames.Lobby);
            var search = new object();
            host.KeepScreenOn(search, true);
            host.KeepScreenOn(null, true);
            host.Step(ScreenAwake.MENU_IDLE_S * 2.0);
            Assert.That(host.ScreenKeptOn, Is.True, "a search waits: the screen stays on");
            host.KeepScreenOn(search, false);
            Assert.That(host.ScreenKeptOn, Is.True, "let go: the wait's end shows something new, as a new screen");
            host.Step(ScreenAwake.MENU_IDLE_S + 1.0);
            Assert.That(host.ScreenKeptOn, Is.False, "then left alone: the phone's own timeout");
            host.KeepScreenOn(search, false);
            Assert.That(host.ScreenKeptOn, Is.False, "a second let-go changes nothing");
        }

        [Test]
        public void TheLobbyWaitingForOthersHoldsTheScreenOn()
        {
            host.EnterScene(SceneNames.Lobby);
            waiting = true;                         // a search, a room, a group, START's loading
            host.Step(PhoneHost.CALL_CHECK_S);
            host.Step(ScreenAwake.MENU_IDLE_S * 2.0);
            Assert.That(host.ScreenKeptOn, Is.True, "the lobby waits for others: the screen stays on");
            Assert.That(Said("the lobby waits for others: screen held on"), Is.EqualTo(1));

            waiting = false;
            host.Step(PhoneHost.CALL_CHECK_S);
            Assert.That(Said("the lobby waits no more"), Is.EqualTo(1));
            Assert.That(host.ScreenKeptOn, Is.True, "the wait's end counts as a touch");
            host.Step(ScreenAwake.MENU_IDLE_S + 1.0);
            Assert.That(host.ScreenKeptOn, Is.False, "then left alone");

            waiting = true;
            host.Step(PhoneHost.CALL_CHECK_S);
            Assert.That(host.ScreenKeptOn, Is.True, "a new wait");
            host.EnterScene(SceneNames.Arena);      // the match found: the wait goes with the lobby
            host.EnterScene(SceneNames.Lobby);
            waiting = false;
            host.Step(ScreenAwake.MENU_IDLE_S + 1.0);
            Assert.That(host.ScreenKeptOn, Is.False, "back in the lobby, no wait and no touch: no hold left over");
            Assert.That(Said("the lobby waits no more"), Is.EqualTo(1), "the scene change let go without a line");
        }

        [Test]
        public void ACallPausesTheGameSoundAndBringsItBack()
        {
            phone.Mode = PhoneCall.MODE_RINGTONE;
            host.Step(PhoneHost.CALL_CHECK_S);
            Assert.That(host.Life.InCall, Is.True);
            Assert.That(AudioListener.pause, Is.True, "ringing: the game is silent");

            phone.Mode = PhoneCall.MODE_IN_CALL;
            host.Step(PhoneHost.CALL_CHECK_S);
            Assert.That(AudioListener.pause, Is.True, "on the call");

            phone.Mode = 0;
            host.Step(PhoneHost.CALL_CHECK_S * 0.5);
            Assert.That(AudioListener.pause, Is.True, "asked once a second");
            host.Step(PhoneHost.CALL_CHECK_S * 0.5);
            Assert.That(host.Life.InCall, Is.False);
            Assert.That(AudioListener.pause, Is.False, "the call is over: the sound is back");
            Assert.That(Said("call: game sound paused"), Is.EqualTo(1));
            Assert.That(Said("call over: game sound back"), Is.EqualTo(1));
        }

        [Test]
        public void TheGameStaysSilentThroughACallAfterTheBackground()
        {
            phone.Mode = PhoneCall.MODE_IN_CALL;
            host.Step(PhoneHost.CALL_CHECK_S);
            Assert.That(AudioListener.pause, Is.True);
            host.Life.SetPaused(true);                 // the call's screen over the game, then back to the game
            host.Life.SetPaused(false);
            AudioListener.pause = false;               // (anything that turned the sound on meanwhile)
            host.Step(0.01);
            Assert.That(host.Life.InCall, Is.True);
            Assert.That(AudioListener.pause, Is.True, "still in the call: silent again on the first frame back");
            phone.Mode = 0;
            host.Step(PhoneHost.CALL_CHECK_S);
            Assert.That(AudioListener.pause, Is.False, "the call is over");
        }

        /// <summary>The reviewer's case: a call in a match does what the background does (arena.gd _notification PAUSED:
        /// offline the pause menu, an open pause menu's settings written), once a call.</summary>
        [Test]
        public void ACallInAMatchDoesWhatTheBackgroundDoesOnce()
        {
            float scale3D = GraphicsLevels.Scale3D;
            GameWithGraphics(1);                       // (a running game's settings)
            var root = new GameObject("PhoneHostTests arena");
            var camera = new GameObject("PhoneHostTests camera", typeof(Camera)).GetComponent<Camera>();
            try
            {
                Arena arena = Arena.Create(root.transform, new GreyboxMap(), camera);
                var screens = new CountingScreens();
                arena.Screens = screens;
                host.EnterScene(SceneNames.Arena);
                phone.Mode = PhoneCall.MODE_RINGTONE;
                host.Step(PhoneHost.CALL_CHECK_S);
                Assert.That(screens.AppPausedCalls, Is.EqualTo(1), "ringing: the match as in the background");
                phone.Mode = PhoneCall.MODE_IN_CALL;
                host.Step(PhoneHost.CALL_CHECK_S);
                Assert.That(screens.AppPausedCalls, Is.EqualTo(1), "once a call");
                phone.Mode = 0;
                host.Step(PhoneHost.CALL_CHECK_S);
                Assert.That(screens.AppPausedCalls, Is.EqualTo(1), "the call's end pauses nothing");
                Assert.That(AudioListener.pause, Is.False);
            }
            finally
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    Object.DestroyImmediate(r.sharedMaterial);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(camera.gameObject);
                GraphicsLevels.Scale3D = scale3D;
            }
        }

        [Test]
        public void AHotPhoneLowersTheGraphicsOneStepAndSaysSoInTheNextMenu()
        {
            GameState game = GameWithGraphics(3);
            host.EnterScene(SceneNames.Arena);
            phone.Thermal = HeatSteps.SEVERE;
            host.Step(PhoneHost.HEAT_CHECK_S);
            Assert.That(GV.Int(game.Settings.Get("graphics")), Is.EqualTo(3L), "the first hot reading starts the hold");
            host.Step(PhoneHost.HEAT_CHECK_S);
            Assert.That(GV.Int(game.Settings.Get("graphics")), Is.EqualTo(2L), "hot for 5 s: EXTREME to HIGH");
            Assert.That(GV.Truthy(game.Settings.Get("graphics_auto")), Is.False, "a step is a pick: AUTO stops");
            Assert.That(Said("too hot: graphics HIGH"), Is.EqualTo(1));
            Assert.That(host.LastNote, Is.Null, "nothing over the match's HUD");
            Assert.That(PhoneNotice.Shown, Is.Null);
            Assert.That(host.LinesWaiting, Is.EqualTo(1), "the line waits for the next menu");

            host.Step(PhoneHost.HEAT_CHECK_S);
            Assert.That(GV.Int(game.Settings.Get("graphics")), Is.EqualTo(2L), "the next step waits its gap");
            phone.Thermal = 0;
            host.Step(HeatSteps.STEP_GAP_S * 2.0);
            Assert.That(GV.Int(game.Settings.Get("graphics")), Is.EqualTo(2L), "cool: nothing goes back up by itself");

            host.EnterScene(SceneNames.Login);
            Assert.That(host.LastNote, Is.EqualTo(HeatSteps.HOT_NOTE + "HIGH"), "the login shows it at once");
            Assert.That(PhoneNotice.Shown, Is.EqualTo(HeatSteps.HOT_NOTE + "HIGH"));
            Assert.That(host.LinesWaiting, Is.Zero);
        }

        [Test]
        public void TheNetworkLineShowsInAMenuOnly()
        {
            host.EnterScene(SceneNames.Lobby);
            phone.NetNow = NetSample.Offline;
            host.Step(PhoneHost.NET_CHECK_S);
            Assert.That(host.Life.Net.Online, Is.False);
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.NO_INTERNET), "a lobby without its notices: the app's plate");
            Assert.That(PhoneNotice.Shown, Is.EqualTo(NetNotes.NO_INTERNET));

            host.EnterScene(SceneNames.Arena);
            Assert.That(PhoneNotice.Shown, Is.Null, "the plate goes with its scene: the match's screen stays clear");
            phone.NetNow = NetSample.Up(NetKind.Mobile);
            host.Step(PhoneHost.NET_CHECK_S);
            Assert.That(host.Life.Net.Kind, Is.EqualTo(NetKind.Mobile), "the match hears it (lane sp-net's panel shows it)");
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.NO_INTERNET), "no line over a match");
            Assert.That(PhoneNotice.Shown, Is.Null);
            Assert.That(Said("network none -> mobile validated"), Is.EqualTo(1));

            host.EnterScene(SceneNames.Login);
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.BACK), "what came in the match: told in the next menu");
            Assert.That(PhoneNotice.Shown, Is.EqualTo(NetNotes.BACK));
        }

        /// <summary>The reviewer's case: the phone offline (or on a Wi-Fi that needs a sign-in) before the game started
        /// is told in the first menu, not only on a change while one is up.</summary>
        [Test]
        public void AStartOfflineOrBehindASignInIsToldInTheFirstMenu()
        {
            PhoneHost.ResetForTests();
            phone.NetNow = NetSample.Offline;
            host = PhoneHost.Ensure(clock, null, phone);   // the boot (AppRoot's RegisterMobile)
            Assert.That(host.Life.Net.Online, Is.False);
            host.EnterScene(SceneNames.Bootstrap);
            host.Step(0.5);
            host.EnterScene(SceneNames.Loading);
            host.Step(0.5);
            Assert.That(host.LastNote, Is.Null, "the boot and LOADING show nothing");
            host.EnterScene(SceneNames.Lobby);
            host.Step(PhoneHost.LOBBY_READY_S * 0.5);
            Assert.That(host.LastNote, Is.Null, "a new lobby's notices may still come");
            host.Step(PhoneHost.LOBBY_READY_S * 0.5);
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.NO_INTERNET), "then the app's plate");
            Assert.That(PhoneNotice.Shown, Is.EqualTo(NetNotes.NO_INTERNET));
            Assert.That(Said("line: " + NetNotes.NO_INTERNET), Is.EqualTo(1));

            PhoneHost.ResetForTests();
            phone.NetNow = new NetSample { Kind = NetKind.Wifi, CaptivePortal = true };
            host = PhoneHost.Ensure(clock, null, phone);
            host.EnterScene(SceneNames.Login);
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.SIGN_IN), "the login: at once");
            Assert.That(PhoneNotice.Shown, Is.EqualTo(NetNotes.SIGN_IN));
        }

        [Test]
        public void ANetworkThatWentAndCameBackInAMatchSaysNothing()
        {
            host.EnterScene(SceneNames.Arena);
            phone.NetNow = NetSample.Offline;
            host.Step(PhoneHost.NET_CHECK_S);
            phone.NetNow = NetSample.Up(NetKind.Wifi);
            host.Step(PhoneHost.NET_CHECK_S);
            Assert.That(Said("network wifi validated -> none"), Is.EqualTo(1), "every change in the log");
            Assert.That(Said("network none -> wifi validated"), Is.EqualTo(1));
            host.EnterScene(SceneNames.Lobby);
            host.Step(PhoneHost.LOBBY_READY_S + 0.1);
            Assert.That(host.LastNote, Is.Null, "the player missed nothing");
            Assert.That(host.LinesWaiting, Is.Zero);
        }

        /// <summary>The reviewer's case: in the lobby a line is one of the lobby's own notices (its slot, under its asks,
        /// and a tap on it closes it), never a plate over them.</summary>
        [Test]
        public void InTheLobbyALineIsTheLobbysOwnNotice()
        {
            var told = new List<string>();
            PhoneHost.LobbyToast = (text, caption, icon) =>
            {
                told.Add(text + " | " + caption + " | " + icon);
                return true;
            };
            host.EnterScene(SceneNames.Lobby);
            phone.NetNow = NetSample.Offline;
            host.Step(0.1);
            Assert.That(told, Is.EqualTo(new[] { NetNotes.OFFLINE + " | " + NetNotes.STILL_WORKS + " | " + PhoneHost.NET_ICON }),
                "its own notice at once: the text, the caption, the network's icon");
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.NO_INTERNET));
            Assert.That(PhoneNotice.Shown, Is.Null, "not the app's plate");
            Assert.That(Said("line (the lobby's notice): " + NetNotes.NO_INTERNET), Is.EqualTo(1));
        }

        /// <summary>lobby_net.gd: the asks' layer (21) over the notices' (20); the port's layers go to the front as they
        /// are used, so after a line's notice the asks are put back on top (their ACCEPT and DECLINE never under it).</summary>
        [Test]
        public void TheLobbysAsksStayOverALinesNotice()
        {
            var root = new UnityEngine.UIElements.VisualElement();
            var asks = new UnityEngine.UIElements.VisualElement { name = PhoneHost.AskLayerName };
            var notices = new UnityEngine.UIElements.VisualElement { name = "NoticeLayer" };
            root.Add(asks);
            root.Add(new UnityEngine.UIElements.VisualElement { name = "Popup" });
            root.Add(notices);                     // (SocialKit.Toast: its layer brought to the front)
            PhoneHost.AsksOverNotices(root);
            Assert.That(root.IndexOf(asks), Is.EqualTo(root.childCount - 1), "the asks on top");
            Assert.That(root.IndexOf(notices), Is.LessThan(root.IndexOf(asks)));
            Assert.DoesNotThrow(() => PhoneHost.AsksOverNotices(new UnityEngine.UIElements.VisualElement()), "no asks: nothing");
            Assert.DoesNotThrow(() => PhoneHost.AsksOverNotices(null));
        }

        [Test]
        public void TheLinesComeOneAtATimeTheNetworksFirst()
        {
            var told = new List<string>();
            PhoneHost.LobbyToast = (text, caption, icon) =>
            {
                told.Add(text + " | " + icon);
                return true;
            };
            PhoneLines.Split(DiskWatch.FULL_NOTE, out string full, out _);
            phone.Free = 1024;                     // the storage full at the start ...
            phone.NetNow = NetSample.Offline;      // ... and no internet
            host.EnterScene(SceneNames.Lobby);
            host.Step(0.1);
            Assert.That(told, Is.EqualTo(new[] { NetNotes.OFFLINE + " | " + PhoneHost.NET_ICON }), "the network's first");
            Assert.That(host.LinesWaiting, Is.EqualTo(1), "the storage's waits its turn");
            host.Step(PhoneHost.LINE_S - 0.3);
            Assert.That(told.Count, Is.EqualTo(1), "one at a time: the notice's slide, stay and fade");
            host.Step(0.3);
            Assert.That(told, Is.EqualTo(new[] { NetNotes.OFFLINE + " | " + PhoneHost.NET_ICON, full + " | " + PhoneHost.INFO_ICON }));
            Assert.That(host.LinesWaiting, Is.Zero);
            Assert.That(host.LastNote, Is.EqualTo(DiskWatch.FULL_NOTE));
        }

        [Test]
        public void ALobbyNoticeThatFailsLeavesTheLineToThePlateAtOnce()
        {
            PhoneHost.LobbyToast = (text, caption, icon) => throw new InvalidOperationException("no panel");
            LogAssert.Expect(LogType.Warning, "WolfArena: phone line: the lobby's notice failed: no panel");
            host.EnterScene(SceneNames.Lobby);
            phone.NetNow = NetSample.Offline;
            host.Step(0.1);
            Assert.That(PhoneNotice.Shown, Is.EqualTo(NetNotes.NO_INTERNET), "the app's plate, without waiting for the notices");
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.NO_INTERNET));
        }

        [Test]
        public void AResumeAsksThePhoneAgainAtOnceAndCountsTheTimeAway()
        {
            host.Step(0.1);
            host.Life.SetPaused(true);
            phone.Boot += 90_000;
            clock.TicksMs += 2_000;                // Unity's clock stopped in a deep sleep
            phone.NetNow = NetSample.Offline;
            host.Life.SetPaused(false);
            Assert.That(host.Life.LastAway.Ms, Is.EqualTo(90_000L), "the phone's clock since boot counts the sleep");
            host.Step(0.01);
            Assert.That(host.Life.Net.Online, Is.False, "asked on the first frame back, not 2 s later");
            Assert.That(Said("app resumed after 90.0 s (monotonic 2.0 s, wall 0.0 s)"), Is.EqualTo(1));
        }

        [Test]
        public void AFullPhoneIsToldWhenASaveFailsAndAtAResume()
        {
            host.EnterScene(SceneNames.Login);
            phone.Free = 1L << 30;
            host.Step(0.1);
            Assert.That(host.LastNote, Is.Null, "the start's look: space enough");

            folder = PlatformTestKit.NewFolder();
            var files = new FileStore(folder, new TestLines());
            Directory.CreateDirectory(Path.Combine(folder, "settings.json" + FileStore.WRITING));   // the write throws
            phone.Free = 1024;
            Assert.That(files.WriteText("user://settings.json", "{}"), Is.False);
            host.Step(0.1);
            Assert.That(host.LastNote, Is.EqualTo(DiskWatch.FULL_NOTE));
            Assert.That(PhoneNotice.Shown, Is.EqualTo(DiskWatch.FULL_NOTE));
            Assert.That(Said("storage: a save could not be written (user://settings.json); 0.0 MB free"), Is.EqualTo(1));

            Assert.That(files.WriteText("user://settings.json", "{}"), Is.False);
            host.Step(0.1);
            Assert.That(Said("storage: a save could not be written (user://settings.json); 0.0 MB free"), Is.EqualTo(2));
            Assert.That(lines.FindAll(l => l.StartsWith("WolfArena: phone storage", StringComparison.Ordinal)).Count,
                Is.EqualTo(2), "the line once in DiskWatch's gap");

            host.Step(DiskWatch.GAP_S);
            host.Life.SetPaused(true);
            host.Life.SetPaused(false);
            host.Step(0.1);
            Assert.That(Said("storage: 0.0 MB free"), Is.EqualTo(1), "a resume looks again");
        }

        [Test]
        public void MemoryIsFreedAtMostOnceInTheGap()
        {
            host.Life.MemoryLow();
            host.Life.MemoryLow();
            Assert.That(Said("memory low: unused assets freed"), Is.EqualTo(1));
            host.Step(MemoryTrim.GAP_S);
            host.Life.MemoryLow();
            Assert.That(Said("memory low: unused assets freed"), Is.EqualTo(2));
        }

        /// <summary>The reviewer's case (Audio.RouteChanged had no test): Unity starts its audio again on a new device
        /// with every source stopped; the music and the ambience the game wants play on, what it stopped does not.</summary>
        [Test]
        public void ANewAudioDevicePlaysTheMusicAndTheAmbienceThatShouldPlay()
        {
            NetHost.ResetForTests();                   // (no voice chat here: the next test has its players)
            var playing = new HashSet<AudioSource>();
            Audio.IsPlaying = s => s != null && playing.Contains(s);
            Audio audio = Audio.CreateForTests();
            try
            {
                Services.Register(audio);
                audio.PlayMusic("lobby_music");
                audio.PlayAmbience("match_ambience");
                host.Life.AudioRoute();                // (every source stopped: none in `playing`)
                Assert.That(Said("audio device changed; started again: sounds 2, voices 0"), Is.EqualTo(1));

                playing.Add(audio.MusicPlayer);
                playing.Add(audio.AmbiencePlayer);
                Assert.That(audio.RouteChanged(), Is.Zero, "both play: nothing to start");
                playing.Clear();
                audio.StopMusic();
                Assert.That(audio.RouteChanged(), Is.EqualTo(1), "the ambience only: the game stopped the music");
                audio.StopAmbience();
                audio.Play("ui_click");
                Assert.That(audio.RouteChanged(), Is.Zero, "nothing wanted; a one-shot is not played again");
            }
            finally
            {
                audio.Shutdown();
                Object.DestroyImmediate(audio.gameObject);
                Audio.IsPlaying = Audio.DefaultIsPlaying;
            }
        }

        /// <summary>The reviewer's case: a new audio device stops the voice chat's players too; a talker's plays on with
        /// the words waiting in it (NetVoice's feed drains its queue again, its quiet-free can come), the MIC TEST's
        /// player (never started) stays as it is.</summary>
        [Test]
        public void ANewAudioDevicePlaysTheVoiceChatsTalkersOn()
        {
            NetHost.ResetForTests();
            Services.Register<ILog>(new TestLines());
            Services.Register<IClock>(clock);
            GameWithGraphics(1);                       // (NetVoice's settings)
            try
            {
                NetHost.VoiceService();
                UnityVoiceIo io = NetHost.VoiceEvents.Io;
                var talker = (UnityVoicePlayer)io.NewPlayer();
                Assert.That(talker.Play(), Is.True);
                talker.Source.Stop();                  // (stopped first: the audio thread reads nothing meanwhile)
                long empty = talker.FramesAvailable;
                var words = new float[4000];           // half a second at 8 kHz
                for (int i = 0; i < words.Length; i++)
                    words[i] = 0.25f;
                talker.Push(words, words.Length);
                Assert.That(talker.FramesAvailable, Is.LessThan(empty), "the talker's words wait in its ring");

                host.Life.AudioRoute();                // what Unity does: the new device, every source stopped
                Assert.That(Said("audio device changed; started again: sounds 0, voices 1"), Is.EqualTo(1),
                    "the talker's player only (the MIC TEST's was never started)");
                Assert.That(talker.FramesAvailable, Is.LessThan(empty), "its words kept (a new play would empty its ring)");
            }
            finally
            {
                NetHost.ResetForTests();
            }
        }

        [Test]
        public void TheControlsAskThePhone()
        {
            Assert.That(host.OpenAppSettings(), Is.True);
            Assert.That(phone.SettingsOpened, Is.EqualTo(1));
            Assert.That(host.ShouldExplain("android.permission.RECORD_AUDIO"), Is.True);
            Assert.That(phone.Asked, Is.EqualTo(new[] { "android.permission.RECORD_AUDIO" }));
            Assert.That(PhoneHost.Ensure(clock, null, phone), Is.SameAs(host), "one host for the app's run");
            Assert.That(PhoneHost.Ensure(clock, null), Is.SameAs(host), "(no phone given: the one it has)");
        }

        /// <summary>The reviewer's case: a test that starts the app again (AppRoot.ResetForTests, new services) gets a
        /// new host; the old one hears nothing more (no stray line from a later test's failed save).</summary>
        [UnityTest]
        public IEnumerator ANewStartGetsANewHostAndTheOldOneHearsNothing()
        {
            PhoneHost old = host;
            host = PhoneHost.Ensure(new TestClock(), null, phone);
            Assert.That(host, Is.Not.SameAs(old), "another clock: a new start's host");
            Assert.That(PhoneHost.Current, Is.SameAs(host));
            old.Life.SetPaused(true);
            Assert.That(Said("app paused"), Is.Zero, "the old host listens no more");
            host.Life.SetPaused(true);
            Assert.That(Said("app paused"), Is.EqualTo(1));
            host.Life.SetPaused(false);
            yield return null;
            Assert.That(old == null, Is.True, "its object went");

            AppRoot.ResetForTests();
            Assert.That(PhoneHost.Current, Is.Null, "the app's start again: the phone's host with it");
            yield return null;
            Assert.That(host == null, Is.True);
        }

        [Test]
        public void TheNoticeSlidesInStaysAndFades()
        {
            PhoneNotice.Show("ONE");
            PhoneNotice.Show("TWO");
            Assert.That(PhoneNotice.Shown, Is.EqualTo("TWO"), "a newer line takes the place");
            Assert.That(PhoneNotice.PlateTop, Is.EqualTo(-PhoneNotice.HEIGHT - 8f).Within(0.01f), "above the screen");
            PhoneNotice.Step(PhoneNotice.SLIDE_S);
            Assert.That(PhoneNotice.PlateTop, Is.EqualTo(PhoneNotice.TOP).Within(0.01f));
            Assert.That(PhoneNotice.Alpha, Is.EqualTo(1f));
            PhoneNotice.Step(PhoneNotice.SHOW_S + PhoneNotice.FADE_S * 0.5f);
            Assert.That(PhoneNotice.Alpha, Is.EqualTo(0.5f).Within(0.02f), "half faded");
            PhoneNotice.Step(PhoneNotice.FADE_S);
            Assert.That(PhoneNotice.Shown, Is.Null, "gone");
            PhoneNotice.Show("");
            Assert.That(PhoneNotice.Shown, Is.Null, "an empty line shows nothing");
            PhoneNotice.Show("THREE");
            PhoneNotice.Hide();
            Assert.That(PhoneNotice.Shown, Is.Null, "its scene went: the line with it");
        }

        [Test]
        public void TheResetPutsTheGodotGamesScreenRuleBack()
        {
            host.EnterScene(SceneNames.Lobby);
            host.Step(ScreenAwake.MENU_IDLE_S * 2.0);
            Assert.That(PhoneHost.SleepTimeoutSet, Is.EqualTo(SleepTimeout.SystemSetting));
            PhoneHost.ResetForTests();
            Assert.That(PhoneHost.Current, Is.Null);
            Assert.That(PhoneHost.SleepTimeoutSet, Is.EqualTo(Bootstrap.ScreenSleepTimeout));
        }

        GameState GameWithGraphics(int level)
        {
            folder = PlatformTestKit.NewFolder();
            var game = new GameState(new FileStore(folder, new TestLines()), clock, null, null);
            game.ResetSettings();
            game.Settings["graphics"] = (long)level;
            game.Settings["graphics_auto"] = true;
            Services.Register(game);
            return game;
        }
    }

    /// <summary>
    /// PlayMode: PhoneHost with the Lobby scene loaded (as LobbySceneTests load it: the tests' services only, here with a
    /// GameState on a folder of the test's own): the app going to the background writes the lobby's open SETTINGS at once
    /// (settings_panel.gd _notification APPLICATION_PAUSED), not SAVE_DELAY_S later.
    /// </summary>
    public class PhoneHostLobbyTests
    {
        sealed class StayFlow : ISceneFlow
        {
            public void GotoLogin() { }
            public void GotoLobby() { }
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneManager.GetActiveScene().name;
        }

        Func<Transform, ICharacterModel> heroWas;
        Func<string, string, string, bool> lobbyToast;
        PhoneHost host;
        GameState game;
        string folder;

        static void ResetTheServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();               // (the phone's host with it)
            Pump.ResetForTests();
            LobbyStage.NewHero = null;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            GraphicsLevels.Scale3D = 1f;
        }

        [OneTimeSetUp]
        public void KeepTheHeroHook() => heroWas = LobbyStage.NewHero;

        [OneTimeTearDown]
        public void PutBackTheHeroHook() => LobbyStage.NewHero = heroWas;

        [SetUp]
        public void TheTestsServicesAndAHost()
        {
            ResetTheServices();
            UiServices.Register();
            Services.Register<ISceneFlow>(new StayFlow());
            folder = PlatformTestKit.NewFolder();
            game = new GameState(new FileStore(folder, new TestLines()), new PhoneHostTests.TestClock(), null, null);
            game.LoadAll();                        // (a running game's: its settings writable, a new install's)
            Services.Register(game);
            lobbyToast = PhoneHost.LobbyToast;
            PhoneHost.LobbyToast = (text, caption, icon) => false;
            host = PhoneHost.Ensure(new PhoneHostTests.TestClock(), null, new PhoneHostTests.TestPhone());
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            var lobby = SceneManager.GetSceneByName(SceneNames.Lobby);
            if (lobby.IsValid() && lobby.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("PhoneHostLobbyTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(lobby);
            }
            ResetTheServices();
            PhoneHost.LobbyToast = lobbyToast;
            PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        long SavedMusic()
        {
            string path = Path.Combine(folder, "settings.json");
            if (!File.Exists(path))
                return -1L;
            var saved = GodotJson.ParseString(File.ReadAllText(path, new UTF8Encoding(false))) as GDict;
            return saved != null ? GV.Int(saved.Get("vol_music", -1L)) : -1L;
        }

        [UnityTest]
        public IEnumerator TheBackgroundWritesTheLobbysOpenSettingsAtOnce()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Lobby, LoadSceneMode.Single);
            LobbyEntry entry = null;
            float until = Time.realtimeSinceStartup + 10f;
            while (entry == null || entry.View == null)
            {
                entry = Object.FindAnyObjectByType<LobbyEntry>();
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "LobbyEntry builds the lobby");
                yield return null;
            }
            Assert.That(host.SceneName, Is.EqualTo(SceneNames.Lobby), "the host heard the scene come");

            game.Settings["vol_music"] = 17L;      // a change only in the game's memory ...
            host.Life.SetPaused(true);
            host.Life.SetPaused(false);
            Assert.That(SavedMusic(), Is.Not.EqualTo(17L), "... stays there while no SETTINGS panel is open");

            entry.View.OpenSettings();
            Assert.That(entry.View.FindSettings(), Is.Not.Null);
            Assert.That(SavedMusic(), Is.Not.EqualTo(17L), "(opening it writes nothing)");
            host.Life.SetPaused(true);
            Assert.That(SavedMusic(), Is.EqualTo(17L), "the open panel's settings written as the app goes away");
            host.Life.SetPaused(false);
            yield return null;
        }
    }
}
