using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the mobile lane's PhoneHost (App/Mobile/PhoneHost.cs) on a phone of the test's own (IPhoneCalls), its
    /// frames stepped by hand: the screen's rule per scene, a phone call (in a match too), the heat, the network's and
    /// the other lines (where, when and one at a time; the lobby's own notice), low memory (told and asked), a resume, a new audio device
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
            public PhoneMemory? Memory;                 // null: a phone that does not answer
            public int MemoryAsked;
            int memoryIn;                               // the answer comes in the frame after the question
            public int SettingsOpened;
            public readonly List<string> Asked = new List<string>();

            public long SinceBootMs() => Boot;
            public NetSample Net(NetKind kind) => NetNow;
            public int AudioMode() => Mode;
            public int ThermalStatus() => Thermal;
            public bool PowerSave() => Saver;
            public long FreeBytes() => Free;

            public void AskMemory()
            {
                MemoryAsked++;
                memoryIn = 2;
            }

            public bool MemoryTold(out PhoneMemory memory)
            {
                memory = Memory ?? default;
                return memoryIn > 0 && --memoryIn == 0 && Memory.HasValue;
            }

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
        bool loading;
        Func<bool> touching;
        Func<bool> lobbyWaits;
        Func<bool> lobbyLoading;
        Func<bool> fighting;
        Func<int> memoryMb;
        Action<Component> warmUpEffects;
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
            lobbyLoading = PhoneHost.LobbyLoading;
            lobbyToast = PhoneHost.LobbyToast;
            fighting = PhoneHost.Fighting;
            memoryMb = PhoneHost.MemoryMb;
            PhoneHost.MemoryMb = () => 5600;                         // a "6 GB" phone
            // a match's warm-up camera draws for 0.6 s, in the tests after it too: none here, and those that other tests left stand still
            warmUpEffects = Arena.WarmUpEffects;
            Arena.WarmUpEffects = ctx => { };
            foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (c.name == "WarmUpCamera")
                    c.enabled = false;
            UiKit.NewScene();
            Login.ForgetPictures();
            UiKit.ForgetPictures();
            CharacterModel.ForgetOutfits();
            touch = false;
            waiting = false;
            loading = false;
            PhoneHost.Touching = () => touch;
            PhoneHost.LobbyWaits = () => waiting;
            PhoneHost.LobbyLoading = () => loading;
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
            PhoneHost.LobbyLoading = lobbyLoading;
            PhoneHost.LobbyToast = lobbyToast;
            PhoneHost.Fighting = fighting;
            PhoneHost.MemoryMb = memoryMb;
            Arena.WarmUpEffects = warmUpEffects;
            onTheScreen = null;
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

        /// On LOW there is no level left to take: from the match's next break on it runs at 30 pictures a second, and the lobby says so.
        [Test]
        public void AHotPhoneOnLowRunsTheRestOfTheMatchAtThirtyAndTheMenuSaysSo()
        {
            int rate = Application.targetFrameRate;
            GameState game = GameWithGraphics(0);
            game.Settings["fps"] = 60L;
            Application.targetFrameRate = 60;
            bool fight = true;
            PhoneHost.Fighting = () => fight;
            try
            {
                host.EnterScene(SceneNames.Arena);
                phone.Thermal = HeatSteps.SEVERE;
                for (int i = 0; i < 4; i++)
                    host.Step(PhoneHost.HEAT_CHECK_S);
                Assert.That(Application.targetFrameRate, Is.EqualTo(60), "never in the middle of a fight");
                fight = false;
                host.Step(PhoneHost.HEAT_CHECK_S);
                Assert.That(Application.targetFrameRate, Is.EqualTo(HeatCap.FPS), "the round is over");
                fight = true;
                DataServices.ApplySettings(game);                    // (a save of the settings in the match)
                host.Step(PhoneHost.HEAT_CHECK_S);
                Assert.That(Application.targetFrameRate, Is.EqualTo(HeatCap.FPS), "it stands for the rest of the match");
                Assert.That(host.LastNote, Is.Null, "nothing over the match's HUD");
                Assert.That(GV.Int(game.Settings.Get("fps")), Is.EqualTo(60L), "the player's own row stays as he set it");
                phone.Thermal = 0;
                host.EnterScene(SceneNames.Login);
                Assert.That(Application.targetFrameRate, Is.EqualTo(60), "the player's own rate again");
                Assert.That(host.LastNote, Is.EqualTo(HeatCap.NOTE));
                host.EnterScene(SceneNames.Arena);
                host.Step(PhoneHost.HEAT_CHECK_S);
                Assert.That(Application.targetFrameRate, Is.EqualTo(60), "the next match is as always");
            }
            finally
            {
                Application.targetFrameRate = rate;
            }
        }

        /// A level that would draw the same on this phone (EXTREME and HIGH on a small screen without the big shadow) cools nothing: the
        /// step goes past it.
        [Test]
        public void AHotPhoneSkipsALevelThatWouldDrawTheSame([Values(3, 2, 1)] int from)
        {
            GameState game = GameWithGraphics(from);
            Services.Register(new AutoGraphics(game));
            Func<int> shortSide = GraphicsLevels.ShortSide;
            GraphicsLevels.ShortSide = () => 720;
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => 5600;
            ThisPhone.Gpu = () => "Mali-G57 MC2";
            ThisPhone.Chip = () => "";
            try
            {
                host.EnterScene(SceneNames.Login);
                phone.Thermal = HeatSteps.SEVERE;
                host.Step(PhoneHost.HEAT_CHECK_S);
                host.Step(PhoneHost.HEAT_CHECK_S);
                int to = from >= 2 ? 1 : 0;
                Assert.That(GV.Int(game.Settings.Get("graphics")), Is.EqualTo((long)to));
                Assert.That(host.LastNote, Is.EqualTo(HeatSteps.HOT_NOTE + GameState.GRAPHICS_NAMES[to]), "the line names the level it is now");
                Assert.That(GV.Truthy(game.Settings.Get("graphics_auto")), Is.False);
            }
            finally
            {
                GraphicsLevels.ShortSide = shortSide;
                ThisPhone.AskTheDevice();
            }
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
            var root = new VisualElement();
            var asks = new VisualElement { name = PhoneHost.AskLayerName };
            var notices = new VisualElement { name = "NoticeLayer" };
            root.Add(asks);
            root.Add(new VisualElement { name = "Popup" });
            root.Add(notices);                     // (SocialKit.Toast: its layer brought to the front)
            PhoneHost.AsksOverNotices(root);
            Assert.That(root.IndexOf(asks), Is.EqualTo(root.childCount - 1), "the asks on top");
            Assert.That(root.IndexOf(notices), Is.LessThan(root.IndexOf(asks)));
            Assert.DoesNotThrow(() => PhoneHost.AsksOverNotices(new VisualElement()), "no asks: nothing");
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

        /// <summary>The reviewer's case (round 3): while the lobby's START loads a match (its card over the lobby, the arena
        /// next), a line that is due neither goes to the lobby's notices nor to the plate: it waits, and shows in the next
        /// menu (PhoneHostLobbyTests: the same with the real lobby's START).</summary>
        [Test]
        public void ALineThatComesWhileStartLoadsAMatchWaitsForTheNextMenu()
        {
            var told = new List<string>();
            PhoneHost.LobbyToast = (text, caption, icon) =>
            {
                told.Add(text + " | " + icon);
                return true;
            };
            PhoneLines.Split(DiskWatch.FULL_NOTE, out string full, out _);
            host.EnterScene(SceneNames.Lobby);
            host.Step(PhoneHost.LOBBY_READY_S);
            loading = true;                        // START pressed: the match card over the lobby
            phone.NetNow = NetSample.Offline;
            phone.Free = 1024;
            host.Life.SetPaused(true);             // (a resume: the storage looked at again)
            host.Life.SetPaused(false);
            host.Step(PhoneHost.NET_CHECK_S);
            Assert.That(host.Life.Net.Online, Is.False, "the phone's state is known at once");
            host.Step(PhoneHost.LOBBY_READY_S + PhoneHost.LINE_S * 2.0);
            Assert.That(told, Is.Empty, "no lobby notice under the match card");
            Assert.That(PhoneNotice.Shown, Is.Null, "nor the app's plate");
            Assert.That(host.LastNote, Is.Null);
            Assert.That(host.LinesWaiting, Is.EqualTo(1), "the storage's line kept");
            Assert.That(lines.FindAll(l => l.StartsWith("WolfArena: phone line", StringComparison.Ordinal)), Is.Empty);

            loading = false;                       // (the arena failed to come: back in a new lobby)
            host.EnterScene(SceneNames.Lobby);
            Assert.That(told, Is.EqualTo(new[] { NetNotes.OFFLINE + " | " + PhoneHost.NET_ICON }), "the next lobby: the network's first");
            host.Step(PhoneHost.LINE_S);
            Assert.That(told, Is.EqualTo(new[] { NetNotes.OFFLINE + " | " + PhoneHost.NET_ICON, full + " | " + PhoneHost.INFO_ICON }));
            Assert.That(host.LinesWaiting, Is.Zero);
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

        const long MB = 1024 * 1024;

        /// <summary>From Android 14 on the phone tells a running app nothing when memory is short, and then closes it: so it is asked every
        /// ten seconds, and a phone that is short is a warning to everybody who hears those.</summary>
        [Test]
        public void APhoneShortOfMemoryThatSaysNothingIsAskedAndCountsAsAWarning()
        {
            int warned = 0;
            host.Life.LowMemory += () => warned++;
            host.EnterScene(SceneNames.Lobby);
            phone.Memory = new PhoneMemory(900 * MB, 216 * MB, false, 0.42);
            host.Step(0.1);
            Assert.That(phone.MemoryAsked, Is.EqualTo(1), "as the game starts");
            for (int i = 0; i < 598; i++)
                host.Step(0.1);
            Assert.That(phone.MemoryAsked, Is.EqualTo(6), "in a minute");
            Assert.That(warned, Is.Zero, "enough is free");
            Assert.That(Said("memory: 900.0 MB free, enough (short is under 432.0 MB; asked on another thread in 0.42 ms)"), Is.EqualTo(1), "the first answer is in the log, the others are not");
            Assert.That(lines.FindAll(l => l.StartsWith("WolfArena: phone memory", StringComparison.Ordinal)), Has.Count.EqualTo(1));

            phone.Memory = new PhoneMemory(400 * MB, 216 * MB, false, 1.5);
            for (int i = 0; i < 102; i++)
                host.Step(0.1);
            Assert.That(warned, Is.EqualTo(1), "within ten seconds");
            Assert.That(Said("memory: 400.0 MB free, short (short is under 432.0 MB; asked on another thread in 1.50 ms)"), Is.EqualTo(1));
            Assert.That(Said("memory low: unused assets freed"), Is.EqualTo(1), "what the lobby does not use goes, as after the phone's own warning");
            for (int i = 0; i < 480; i++)
                host.Step(0.1);
            Assert.That(warned, Is.EqualTo(1), "not again in the same minute");
            for (int i = 0; i < 160; i++)
                host.Step(0.1);
            Assert.That(warned, Is.EqualTo(2), "still short a minute later");
            Assert.That(Said("memory low: unused assets freed"), Is.EqualTo(2));
        }

        /// <summary>The phone's own word is enough; back from the background it is asked at once; one that does not answer is no worse off.</summary>
        [Test]
        public void ThePhonesOwnWordCountsAndAResumeAsksAtOnce()
        {
            int warned = 0;
            host.Life.LowMemory += () => warned++;
            host.EnterScene(SceneNames.Lobby);
            for (int i = 0; i < 300; i++)
                host.Step(0.1);
            Assert.That(phone.MemoryAsked, Is.EqualTo(3).Within(1), "it is asked ...");
            Assert.That(warned, Is.Zero, "... and does not answer");
            Assert.That(lines.FindAll(l => l.StartsWith("WolfArena: phone memory", StringComparison.Ordinal)), Is.Empty);

            int asked = phone.MemoryAsked;
            phone.Memory = new PhoneMemory(2000 * MB, 216 * MB, true, 0.3);
            host.Life.SetPaused(true);
            host.Life.SetPaused(false);
            host.Step(0.1);
            Assert.That(phone.MemoryAsked, Is.EqualTo(asked + 1), "other apps took memory meanwhile");
            Assert.That(warned, Is.Zero, "the answer is not there in the same frame: nobody waits for it");
            host.Step(0.1);
            Assert.That(warned, Is.EqualTo(1));
            Assert.That(Said("memory: 2000.0 MB free, short by the phone's own word (short is under 432.0 MB; asked on another thread in 0.30 ms)"), Is.EqualTo(1));
        }

        /// <summary>Whether a picture (by the name a screen or the HUD asks for) is in memory; asking loads nothing.</summary>
        static bool InMemory(string picture)
        {
            string name = Path.GetFileNameWithoutExtension(picture);
            return Resources.FindObjectsOfTypeAll<Texture2D>().Any(t => t.name == name);
        }

        /// <summary>Pictures of the screens' pages, icons of the HUD's.</summary>
        static readonly string[] PAGES =
        {
            "banners/banner_3.png", "banners/banner_5.png", "banners/banner_12.png", "avatars/howler.png", "avatars/toxic.png",
            "avatars/visor.png", "avatars/feral.png", "bundle_blaze.png",
        };
        static readonly string[] ICONS = { "v_skull", "v_splat", "v_zone", "v_mag", "v_helmet", "v_scope_on" };

        /// <summary>The first `count` of these pictures that are not in memory: a closed screen of another test may still hold one.</summary>
        static List<string> NotInMemory(int count, string[] names)
        {
            List<string> free = names.Where(n => !InMemory(n)).Take(count).ToList();
            Assert.That(free, Has.Count.EqualTo(count), "of " + string.Join(", ", names));
            return free;
        }

        static IEnumerator UntilSwept(string name)
        {
            float until = Time.realtimeSinceStartup + 10f;
            while (InMemory(name) && Time.realtimeSinceStartup < until)
                yield return null;
        }

        /// <summary>What a screen holds (as the game's panels do: a field is a root for the sweep, a local is not).</summary>
        static VisualElement onTheScreen;

        /// <summary>Low memory: what the scene that is up does not use goes: in a match the lobby's pictures and its music,
        /// in the lobby the HUD's icons, a match's sounds and the pictures of the pages that are closed; what it uses stays,
        /// and what went comes back when it is asked for.</summary>
        [UnityTest]
        public IEnumerator LowMemoryLetsGoOfWhatTheSceneThatIsUpDoesNotUse()
        {
            yield return Resources.UnloadUnusedAssets();
            List<string> free = NotInMemory(2, PAGES);
            string card = free[0], page = free[1], icon = NotInMemory(1, ICONS)[0];
            Audio audio = Audio.CreateForTests();
            Services.Register(audio);
            try
            {
                host.EnterScene(SceneNames.Lobby);
                audio.EnterScene(SceneNames.Lobby);
                UiKit.Texture(card);
                HudDraw.Tex(icon);
                audio.PlayMusic("lobby_music");
                AudioClip music = audio.MusicPlayer.clip;
                host.EnterScene(SceneNames.Arena);
                audio.EnterScene(SceneNames.Arena);
                audio.StopMusic();
                int ready = audio.StereoCopies;
                Assert.That(ready, Is.GreaterThan(0));
                HudDraw.Tex(icon);              // (the match's HUD has it too)
                host.Life.MemoryLow();
                Assert.That(Said("memory low: let go of 1 pictures, 1 sounds and 0 outfits not in use"), Is.EqualTo(1));
                Assert.That(Said("memory low: unused assets freed"), Is.EqualTo(1));
                yield return UntilSwept(card);
                Assert.That(InMemory(card), Is.False, "the lobby's picture");
                Assert.That(InMemory(icon), Is.True, "the HUD's icon stays");
                Assert.That(music.loadState, Is.EqualTo(AudioDataLoadState.Unloaded), "the lobby's music");
                Assert.That(audio.StereoCopies, Is.EqualTo(ready), "the match's sounds stay");

                host.EnterScene(SceneNames.Lobby);
                audio.EnterScene(SceneNames.Lobby);
                Assert.That(UiKit.Texture(card) != null, Is.True, "there again as the lobby asks for it");
                audio.PlayMusic("lobby_music");
                Assert.That(music.loadState, Is.EqualTo(AudioDataLoadState.Loaded), "and the music");
                yield return null;
                HudDraw.Tex(icon);
                host.EnterScene(SceneNames.Lobby);
                onTheScreen = new VisualElement();
                onTheScreen.style.backgroundImage = UiKit.Texture(card);
                UiKit.Texture(page);            // (a page that has closed again)
                host.Step(MemoryTrim.GAP_S);
                host.Life.MemoryLow();
                Assert.That(audio.StereoCopies, Is.Zero, "in the lobby the match's sounds go ...");
                Assert.That(music.loadState, Is.EqualTo(AudioDataLoadState.Loaded), "... and its music stays");
                yield return UntilSwept(page);
                Assert.That(InMemory(icon), Is.False, "with the HUD's icons");
                Assert.That(InMemory(page), Is.False, "and the pictures of a page that is closed");
                Assert.That(InMemory(card), Is.True, "what is on the screen stays");
                Assert.That(UiKit.Texture(card), Is.SameAs(onTheScreen.style.backgroundImage.value.texture));
            }
            finally
            {
                Audio.ResetForTests();
            }
        }

        /// <summary>A full sweep holds a weak phone's picture still for a moment: never in a fight.</summary>
        [Test]
        public void TheSweepWaitsForTheFightsEnd()
        {
            bool fight = true;
            int asked = 0;
            PhoneHost.Fighting = () =>
            {
                asked++;
                return fight;
            };
            host.EnterScene(SceneNames.Arena);
            for (int i = 0; i < 60; i++)
                host.Step(1.0 / 60.0);
            Assert.That(asked, Is.Zero, "nothing waits: nobody looks");
            host.Life.MemoryLow();
            for (int i = 0; i < 600; i++)
                host.Step(1.0 / 60.0);
            Assert.That(Said("memory low: unused assets freed"), Is.Zero, "10 s of a fight");
            Assert.That(asked, Is.InRange(19, 22), "looked at twice a second");
            fight = false;
            host.Step(PhoneHost.SWEEP_CHECK_S);
            Assert.That(Said("memory low: unused assets freed"), Is.EqualTo(1), "the round is over");
            host.Step(PhoneHost.SWEEP_CHECK_S);
            Assert.That(Said("memory low: unused assets freed"), Is.EqualTo(1), "once");

            // a match left in the middle of a fight: the sweep in the next scene's first frame is this one too
            fight = true;
            host.Step(MemoryTrim.GAP_S);
            host.Life.MemoryLow();
            host.EnterScene(SceneNames.Lobby);
            fight = false;
            host.Step(PhoneHost.SWEEP_CHECK_S);
            Assert.That(Said("memory low: unused assets freed"), Is.EqualTo(1));
        }

        /// <summary>A lobby that has closed goes with all that it shows: the popups its COINS page opened in do not keep it.</summary>
        [Test]
        public void ALobbyThatClosedIsNotKeptByItsPopups()
        {
            IPopupFrame lobbys = CoinsFrame.For(new VisualElement());
            Assert.That(CoinsFrame.Current, Is.SameAs(lobbys));
            host.EnterScene(SceneNames.Arena);
            Assert.That(CoinsFrame.Current, Is.Not.SameAs(lobbys));
            Assert.That(CoinsPage.Back(), Is.False, "no popup is open");
        }

        [Test]
        public void AFightIsARoundWhoseTimeGoesOn()
        {
            float scale3D = GraphicsLevels.Scale3D;
            GameWithGraphics(1);
            var root = new GameObject("PhoneHostTests arena");
            var camera = new GameObject("PhoneHostTests camera", typeof(Camera)).GetComponent<Camera>();
            try
            {
                Arena arena = Arena.Create(root.transform, new GreyboxMap(), camera);
                arena.Screens = new CountingScreens();
                host.EnterScene(SceneNames.Arena);
                Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
                Assert.That(PhoneHost.Fighting(), Is.False, "the preparation");
                arena.PrepLeft = 0.0;
                arena.Tick(1.0 / 60.0);
                Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
                Assert.That(PhoneHost.Fighting(), Is.True, "the round");
                arena.OpenPause();
                Assert.That(arena.Paused, Is.True);
                Assert.That(PhoneHost.Fighting(), Is.False, "behind the pause menu the time stands still");
            }
            finally
            {
                Time.timeScale = 1f;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    Object.DestroyImmediate(r.sharedMaterial);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(camera.gameObject);
                GraphicsLevels.Scale3D = scale3D;
            }
        }

        /// <summary>A phone with 4 GB or less, or any that was short of memory once, does not keep a scene's pictures into
        /// the next: they are gone from memory with its first frame; one with more keeps them, as the Godot game's caches do.</summary>
        [UnityTest]
        public IEnumerator APhoneShortOfMemoryLetsGoOfEachScenesPictures([Values(1850, 2800, 3700, 5600)] int mb)
        {
            PhoneHost.MemoryMb = () => mb;
            bool small = mb < 5000;
            yield return Resources.UnloadUnusedAssets();
            string card = NotInMemory(1, PAGES)[0], icon = NotInMemory(1, ICONS)[0];
            host.EnterScene(SceneNames.Lobby);
            UiKit.Texture(card);
            host.Step(1.0 / 60.0);
            yield return null;
            yield return null;
            Assert.That(InMemory(card), Is.True, "the scene's own stays through its first frame");
            host.EnterScene(SceneNames.Arena);
            HudDraw.Tex(icon);                  // (the scene's start)
            host.Step(1.0 / 60.0);
            if (small)
                yield return UntilSwept(card);
            else
                yield return null;
            Assert.That(InMemory(card), Is.EqualTo(!small), mb + " MB: the lobby's picture in a match");
            Assert.That(UiKit.ForgetPictures(), Is.EqualTo(small ? 0 : 1), "what is left to let go of");
            Assert.That(InMemory(icon), Is.True, "the match's own");

            host.Life.MemoryLow();                              // (from here on every phone)
            HudDraw.Tex(icon);
            host.EnterScene(SceneNames.Lobby);
            host.Step(1.0 / 60.0);
            yield return UntilSwept(icon);
            Assert.That(InMemory(icon), Is.False, "the match's picture in the lobby");
        }

        static HashSet<string> SoundsInMemory() => new HashSet<string>(Resources.FindObjectsOfTypeAll<AudioClip>().Select(c => c.name));

        /// <summary>The boot screen asks for the game's files at once and nothing holds one of them before all are in
        /// (BootLoads.Finish): a sweep meanwhile throws away what has come, and the boot loads it all again on the main thread,
        /// the screen frozen. A phone short of memory, or one that warns meanwhile, sweeps as the next scene comes.</summary>
        [UnityTest]
        public IEnumerator TheBootsFilesStayWhileTheyLoad([Values(false, true)] bool warned)
        {
            Audio.ResetForTests();                              // (what another test's match and boot left in memory)
            foreach (LoadingCache held in Resources.FindObjectsOfTypeAll<LoadingCache>())
                Object.DestroyImmediate(held.gameObject);
            yield return Resources.UnloadUnusedAssets();
            HashSet<string> before = SoundsInMemory();
            List<string> sounds = BootLoads.SOUNDS.Where(s => !before.Contains(s)).ToList();
            Assert.That(sounds, Has.Count.GreaterThan(4), "sounds that nobody holds");
            string art = NotInMemory(1, PAGES)[0];
            PhoneHost.MemoryMb = () => warned ? 5600 : 2800;
            var boot = new BootLoads();
            try
            {
                host.EnterScene(SceneNames.Loading);
                UiKit.Texture(art);
                boot.Start();                                   // (LoadingEntry's start, before the host's first frame)
                host.Step(1.0 / 60.0);
                if (warned)
                    host.Life.MemoryLow();
                // asked for after a sweep would have been: in only once the sweep is over (looked at, a request loads its file)
                ResourceRequest last = Resources.LoadAsync<Texture2D>("Art/UI/logo");
                float until = Time.realtimeSinceStartup + 30f;
                while (!last.isDone && Time.realtimeSinceStartup < until)
                    yield return null;
                yield return null;
                yield return null;
                Assert.That(sounds.Except(SoundsInMemory()), Is.Empty, "loaded, and gone before the boot could take them");
                Assert.That(boot.Poll(), Is.EqualTo(1.0));
                boot.Finish(out int kept, out int pending);
                Assert.That(pending, Is.Zero);
                Assert.That(kept, Is.GreaterThan(sounds.Count), "the sounds, the models");
                Assert.That(InMemory(art), Is.True);

                host.EnterScene(SceneNames.Login);
                host.Step(1.0 / 60.0);
                yield return UntilSwept(art);
                Assert.That(InMemory(art), Is.False, "the boot's own picture goes as the next scene comes");
                Assert.That(sounds.Except(SoundsInMemory()), Is.Empty, "what the boot took stays");
            }
            finally
            {
                Object.DestroyImmediate(LoadingCache.Holder().gameObject);
            }
        }

        /// <summary>The outfits that nobody wears in the next scene as well, and its sounds a moment later.</summary>
        [Test]
        public void APhoneShortOfMemoryLetsGoOfEachScenesSoundsAndOutfits([Values(2800, 3700, 5600)] int mb)
        {
            PhoneHost.MemoryMb = () => mb;
            bool small = mb < 5000;
            Audio audio = Audio.CreateForTests();
            Services.Register(audio);
            var stage = new GameObject("PhoneHostTests stage");
            int others = CharacterModel.Outfits;                // (worn by a model that another test left)
            LoadingCache boot = LoadingCache.Holder();
            try
            {
                // what the boot loaded ahead and keeps for the game's life (BootLoads.Files): a sound for all of them, the outfit's pictures
                boot.Kept.Add(Resources.Load<Object>("Audio/ui_click"));
                foreach (string file in CharacterModel.WornFiles("neon", 1))
                    boot.Kept.Add(Resources.Load<Object>(file));
                int kept = boot.Kept.Count;
                Assert.That(kept, Is.GreaterThan(8));
                CharacterModel hero = CharacterModel.Create(stage.transform, "neon");
                host.EnterScene(SceneNames.Lobby);
                audio.EnterScene(SceneNames.Lobby);
                audio.PlayMusic("lobby_music");
                AudioClip music = audio.MusicPlayer.clip;
                Assert.That(music.loadState, Is.EqualTo(AudioDataLoadState.Loaded));
                host.EnterScene(SceneNames.TeamArena);
                audio.EnterScene(SceneNames.TeamArena);
                audio.StopMusic();                              // (ArenaSetup.Begin)
                hero.ApplyBundle("desert");                     // (the match's fighters: nobody wears the lobby's outfit)
                Mesh desert = hero.BodyRenderer.sharedMesh;
                int ready = audio.StereoCopies;
                Assert.That(ready, Is.GreaterThan(0));
                Assert.That(CharacterModel.Outfits, Is.EqualTo(others + 2));
                Assert.That(boot.Kept, Has.Count.EqualTo(kept));
                host.Step(0.1);
                Assert.That(boot.Kept, Has.Count.EqualTo(small ? 1 : kept), mb + " MB: the boot's hold on the pictures of the outfit worn at the start");
                Assert.That(CharacterModel.Outfits, Is.EqualTo(others + (small ? 1 : 2)), mb + " MB: the lobby's outfit in a match");
                Assert.That(hero.BodyRenderer.sharedMesh, Is.SameAs(desert), "the one that is worn stays");
                host.Step(PhoneHost.SOUNDS_S - 0.2);
                Assert.That(music.loadState, Is.EqualTo(AudioDataLoadState.Loaded), "the music not at once");
                host.Step(0.2);
                Assert.That(music.loadState, Is.EqualTo(small ? AudioDataLoadState.Unloaded : AudioDataLoadState.Loaded), mb + " MB: the lobby's music in a match");
                Assert.That(audio.StereoCopies, Is.EqualTo(ready), "the match's sounds are the scene's own");
                host.EnterScene(SceneNames.Lobby);
                audio.EnterScene(SceneNames.Lobby);
                host.Step(PhoneHost.SOUNDS_S + 0.1);
                Assert.That(audio.StereoCopies, Is.EqualTo(small ? 0 : ready), mb + " MB: a match's sounds in the lobby");
            }
            finally
            {
                Object.DestroyImmediate(stage);
                Object.DestroyImmediate(boot.gameObject);
                Audio.ResetForTests();
            }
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

        /// <summary>The reviewer's case: a test that starts the app again (new services) gets a new host; the old one
        /// hears nothing more (no stray line from a later test's failed save). Round 3: a host that served the app
        /// (RegisterMobile: ServeTheApp) goes by itself at its next frame once the services were reset (the foundation
        /// lane's AppRoot.ResetForTests is left as it is); a test's own host, never the app's, stays.</summary>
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

            Services.Reset();
            yield return null;
            Assert.That(PhoneHost.Current, Is.SameAs(host), "a test's own host (never the app's) stays");

            host.ServeTheApp();                        // (as RegisterMobile)
            Assert.That(Services.Get<IPhoneLife>(), Is.SameAs(host.Life));
            Assert.That(Services.Get<IPhoneControls>(), Is.SameAs(host));
            yield return null;
            Assert.That(PhoneHost.Current, Is.SameAs(host), "the app's host");

            host.EnterScene(SceneNames.Lobby);
            host.Step(ScreenAwake.MENU_IDLE_S * 2.0);
            Assert.That(PhoneHost.SleepTimeoutSet, Is.EqualTo(SleepTimeout.SystemSetting));
            Services.Reset();                          // a test starts the app again
            folder = PlatformTestKit.NewFolder();
            var files = new FileStore(folder, new TestLines());
            Directory.CreateDirectory(Path.Combine(folder, "settings.json" + FileStore.WRITING));   // the write throws
            phone.Free = 1024;
            Assert.That(files.WriteText("user://settings.json", "{}"), Is.False, "a later test's failed save");
            yield return null;
            Assert.That(PhoneHost.Current, Is.Null, "the reset app's host went by itself");
            Assert.That(PhoneHost.SleepTimeoutSet, Is.EqualTo(Bootstrap.ScreenSleepTimeout), "the Godot game's screen rule again");
            Assert.That(lines.FindAll(l => l.StartsWith("WolfArena: phone storage", StringComparison.Ordinal)), Is.Empty,
                "no stray line from the old host");
            yield return null;
            Assert.That(host == null, Is.True, "its object went");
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
    /// (settings_panel.gd _notification APPLICATION_PAUSED), not SAVE_DELAY_S later; a line that comes while START loads
    /// a match waits for the next lobby; and, with the app's own social screens over the lobby (SocialIntegration, over
    /// a Cloud whose relay is never asked), a line is the lobby's own notice under its asks (the production LobbyToast).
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

        /// <summary>A game server that never answered (the Cloud's login waits for it: no relay link is ever opened).</summary>
        sealed class NoServer : IServerLink
        {
            public bool HelloOk => false;
            public bool Closed => false;
            public bool AccountBlocked => false;
            public bool Full => false;
            public long ServerOffset => 0;
            public void Hello() { }
        }

        Func<Transform, ICharacterModel> heroWas;
        Func<string, string, string, bool> lobbyToast;
        // The app's hooks SocialIntegration.Install sets, as the test found them (put back after each test).
        Action<WolfArena.UI.Lobby> backInLobby;
        Action<WolfArena.UI.Lobby, string> openFriends;
        Action<WolfArena.UI.Lobby> openProfile;
        Action<WolfArena.UI.Lobby, string, string, Action, string, float> pillToast;
        IRoomsLink roomsLink;
        PhoneHostTests.TestPhone phone;
        PhoneHostTests.TestClock clock;
        PhoneHost host;
        GameState game;
        LobbyEntry entry;
        string folder;

        static void ResetTheServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            PhoneHost.ResetForTests();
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
            backInLobby = LobbyHooks.BackInLobby;
            openFriends = LobbyHooks.OpenFriends;
            openProfile = LobbyHooks.OpenProfile;
            pillToast = PillFx.Toast;
            roomsLink = RoomsHooks.Link;
            UiServices.Register();
            Services.Register<ISceneFlow>(new StayFlow());
            folder = PlatformTestKit.NewFolder();
            clock = new PhoneHostTests.TestClock();
            game = new GameState(new FileStore(folder, new TestLines()), clock, null, null);
            game.LoadAll();                        // (a running game's: its settings writable, a new install's)
            Services.Register(game);
            lobbyToast = PhoneHost.LobbyToast;
            PhoneHost.LobbyToast = (text, caption, icon) => false;
            phone = new PhoneHostTests.TestPhone();
            host = PhoneHost.Ensure(clock, null, phone);
            entry = null;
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
            SocialIntegration.ResetForTests();
            LanHooks.ResetForTests();
            NetHost.ResetForTests();
            LobbyHooks.BackInLobby = backInLobby;
            LobbyHooks.OpenFriends = openFriends;
            LobbyHooks.OpenProfile = openProfile;
            PillFx.Toast = pillToast;
            RoomsHooks.Link = roomsLink;
            ResetTheServices();
            PhoneHost.LobbyToast = lobbyToast;
            PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        /// <summary>The Lobby scene (again: a new lobby in place of the one there), until LobbyEntry built its screen.</summary>
        IEnumerator LoadTheLobby()
        {
            LobbyEntry before = entry;
            yield return SceneManager.LoadSceneAsync(SceneNames.Lobby, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<LobbyEntry>();
                if (entry != null && entry != before && entry.View != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "LobbyEntry builds the lobby");
                yield return null;
            }
            Assert.That(host.SceneName, Is.EqualTo(SceneNames.Lobby), "the host heard the scene come");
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
            yield return LoadTheLobby();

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

        /// <summary>A field of the Lan's (or its Cloud's) that only its own code writes.</summary>
        static void Put(object of, string field, string value)
        {
            FieldInfo f = of.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(f, Is.Not.Null, field);
            f.SetValue(of, value);
        }

        /// <summary>PLAY WITHOUT INTERNET: a host waits until his friend has typed the code, and the page closes with the screen, so
        /// the game would be gone while the friend still types. HOST and JOIN hold the screen on from the tap to the match (the
        /// Lan's own words for where it is; no socket is opened here), and let it go as they end. (The invites do not count them:
        /// lobby_coins.gd busy_for_invites asks the online Cloud alone.)</summary>
        [UnityTest]
        public IEnumerator AHostWhoWaitsForHisFriendKeepsHisScreenOn()
        {
            Services.Register<ILog>(new TestLines());          // what LanHooks.LanService takes
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(new FileStore(folder, new TestLines()));
            Services.Register<IServerLink>(new NoServer());
            yield return LoadTheLobby();
            Assert.That(PhoneHost.LobbyWaits(), Is.False, "nobody asked for the Lan yet");
            Lan lan = LanHooks.LanService();
            Assert.That(PhoneHost.LobbyWaits(), Is.False, "PLAY WITHOUT INTERNET was opened: neither HOST nor JOIN yet");
            Put(lan, "Want", "host");
            Assert.That(PhoneHost.LobbyWaits(), Is.True, "HOST: this phone's key is being made");
            Put(lan, "Want", "");
            lan.Role = "host";
            Assert.That(PhoneHost.LobbyWaits(), Is.True, "HOST: the code is on the screen");
            Assert.That(entry.View.BusyForInvites(), Is.True, "(without the Cloud the lobby takes no invite anyway)");
            lan.Role = "join";
            Assert.That(PhoneHost.LobbyWaits(), Is.True, "JOIN: it looks for the host");
            lan.Role = "";
            Put(lan.Cloud, "Room", "lan");
            lan.Cloud.Opponent["name"] = "ANN";
            Assert.That(PhoneHost.LobbyWaits(), Is.True, "the two phones pair: the host's player is asked first");
            Put(lan.Cloud, "Room", "");
            Assert.That(PhoneHost.LobbyWaits(), Is.False);

            lan.Role = "host";
            host.Step(PhoneHost.CALL_CHECK_S);
            host.Step(ScreenAwake.MENU_IDLE_S * 2.0);
            Assert.That(host.ScreenKeptOn, Is.True, "ten minutes without a touch: the host's screen is on");
            lan.Role = "";                                     // CANCEL, or the page closed
            host.Step(PhoneHost.CALL_CHECK_S);
            host.Step(ScreenAwake.MENU_IDLE_S + 1.0);
            Assert.That(host.ScreenKeptOn, Is.False, "then a menu left alone");
        }

        /// <summary>The reviewer's case (round 3): START pressed in the real lobby (Lobby.LoadMatch: START greyed, the match
        /// card over the lobby, the arena next) holds the lines back: no lobby notice under the card, no plate, nothing
        /// taken from the queue; the next lobby shows them, the network's first.</summary>
        [UnityTest]
        public IEnumerator ALineWaitsWhileTheLobbysStartLoadsAMatchAndShowsInTheNextLobby()
        {
            var told = new List<string>();
            PhoneHost.LobbyToast = (text, caption, icon) =>
            {
                told.Add(text + " | " + icon);
                return true;
            };
            PhoneLines.Split(DiskWatch.FULL_NOTE, out string full, out _);
            yield return LoadTheLobby();
            host.Step(PhoneHost.LOBBY_READY_S);
            Assert.That(told, Is.Empty, "nothing to tell yet");

            entry.View.LoadMatch();                // START: the match card over the lobby (StayFlow: no arena comes)
            Assert.That(entry.View.Match, Is.Not.Null);
            Assert.That(entry.View.StartButton.Disabled, Is.True);
            phone.NetNow = NetSample.Offline;      // the internet goes ...
            phone.Free = 1024;                     // ... and the storage is full (looked at again on a resume)
            host.Life.SetPaused(true);
            host.Life.SetPaused(false);
            host.Step(PhoneHost.NET_CHECK_S);
            Assert.That(host.Life.Net.Online, Is.False);
            yield return null;
            host.Step(PhoneHost.LINE_S * 2.0);
            yield return null;
            Assert.That(told, Is.Empty, "no lobby notice under START's match card");
            Assert.That(PhoneNotice.Shown, Is.Null, "nor the app's plate");
            Assert.That(host.LastNote, Is.Null);
            Assert.That(host.LinesWaiting, Is.EqualTo(1), "the storage's line kept for the next menu");

            yield return LoadTheLobby();           // the next lobby: START not pressed there
            host.Step(PhoneHost.LINE_S);
            host.Step(PhoneHost.LINE_S);
            Assert.That(told, Is.EqualTo(new[] { NetNotes.OFFLINE + " | " + PhoneHost.NET_ICON, full + " | " + PhoneHost.INFO_ICON }),
                "both, the network's first, each once");
            Assert.That(host.LinesWaiting, Is.Zero);
            Assert.That(host.LastNote, Is.EqualTo(DiskWatch.FULL_NOTE));
        }

        /// <summary>
        /// The reviewer's case (round 3): the production path of a lobby line. The app's own social screens come with the
        /// real lobby (SocialIntegration, as the app installs it before the first scene, run by App's Pump, over a Cloud
        /// whose relay is never asked: the game server never answered) and PhoneHost.LobbyToast is the production one
        /// (ToLobbyNotices). An ask came first (SocialGroup.AskToast: its AskLayer); the phone goes offline: the line is the
        /// lobby's own notice (LobbyToast in its NoticeLayer, the social screens' slot, its text and caption) and the ask
        /// stays over it, also after the lobby's frame put its own layers on top.
        /// </summary>
        [UnityTest]
        public IEnumerator TheLineIsTheLobbysOwnNoticeUnderTheLobbysAsks()
        {
            PhoneHost.LobbyToast = PhoneHost.ToLobbyNotices;
            var log = new TestLines();
            Services.Register<ILog>(log);          // what NetHost.CloudService takes (AppRoot's earlier steps make them)
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(new FileStore(folder, log));
            Services.Register<IServerLink>(new NoServer());
            Services.Register<INetFactory>(new NetFactory());
            SocialIntegration.Install();
            Pump.Ensure();
            yield return LoadTheLobby();
            float until = Time.realtimeSinceStartup + 10f;
            while (SocialIntegration.Current == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the lobby's social screens come");
                yield return null;
            }
            SocialLobby social = SocialIntegration.Current;
            VisualElement root = social.Dialogs.Root;
            Assert.That(root, Is.SameAs(entry.View), "on the lobby itself");
            host.Step(PhoneHost.LOBBY_READY_S);
            Assert.That(root.Q<UiButton>("LobbyToast"), Is.Null, "nothing to tell yet");

            social.Group.AskToast("WOLF WANTS TO JOIN", 30.0, null, null);
            phone.NetNow = NetSample.Offline;
            host.Step(PhoneHost.NET_CHECK_S);
            var toast = root.Q<UiButton>("LobbyToast");
            Assert.That(toast, Is.Not.Null, "the lobby's own notice");
            Assert.That(toast.Q<Label>("ToastText").text, Is.EqualTo(NetNotes.OFFLINE));
            Assert.That(toast.Q<Label>("ToastCaption").text, Is.EqualTo(NetNotes.STILL_WORKS));
            Assert.That(social.ToastSlot.Button, Is.SameAs(toast), "the social screens' slot: it slides, stays and fades as theirs");
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.NO_INTERNET));
            Assert.That(PhoneNotice.Shown, Is.Null, "not the app's plate");
            VisualElement notices = UiKit.Child(root, "NoticeLayer");
            VisualElement asks = UiKit.Child(root, PhoneHost.AskLayerName);
            Assert.That(notices, Is.Not.Null);
            Assert.That(asks, Is.Not.Null);
            Assert.That(toast.parent, Is.SameAs(notices));
            Assert.That(root.IndexOf(asks), Is.GreaterThan(root.IndexOf(notices)), "the ask over the line");
            yield return null;                     // the lobby's frame: its search layer and match card back on top
            yield return null;
            Assert.That(root.IndexOf(asks), Is.GreaterThan(root.IndexOf(notices)), "still, after the lobby's frames");
            Assert.That(asks.Q<UiButton>("AskAccept"), Is.Not.Null, "the ask's ACCEPT ...");
            Assert.That(asks.Q<UiButton>("AskDecline"), Is.Not.Null, "... and DECLINE");
        }
    }
}
