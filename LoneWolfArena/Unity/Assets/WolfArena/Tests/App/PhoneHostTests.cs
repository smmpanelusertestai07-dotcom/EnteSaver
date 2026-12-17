using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the mobile lane's PhoneHost (App/Mobile/PhoneHost.cs) on a phone of the test's own (IPhoneCalls), its
    /// frames stepped by hand: the screen's rule per scene, a phone call, the heat, the network's line, low memory, a
    /// resume, and PhoneNotice's slide, stay and fade.
    /// </summary>
    public class PhoneHostTests
    {
        sealed class TestPhone : IPhoneCalls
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

        sealed class TestClock : IClock
        {
            public long TicksMs { get; set; } = 1_000;
            public long TicksUs => TicksMs * 1000;
            public double UnixTime => UnixMs / 1000.0;
            public long UnixMs { get; set; } = 1_700_000_000_000;
        }

        TestPhone phone;
        TestClock clock;
        PhoneHost host;
        bool touch;
        bool waiting;
        Func<bool> touching;
        Func<bool> lobbyWaits;
        Func<NetworkReachability> reachability;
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
            touch = false;
            waiting = false;
            PhoneHost.Touching = () => touch;
            PhoneHost.LobbyWaits = () => waiting;
            PhoneHost.Reachability = () => NetworkReachability.ReachableViaLocalAreaNetwork;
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

        [Test]
        public void AHotPhoneLowersTheGraphicsOneStepAndSaysSo()
        {
            GameState game = GameWithGraphics(3);
            phone.Thermal = HeatSteps.SEVERE;
            host.Step(PhoneHost.HEAT_CHECK_S);
            Assert.That(GV.Int(game.Settings.Get("graphics")), Is.EqualTo(3L), "the first hot reading starts the hold");
            host.Step(PhoneHost.HEAT_CHECK_S);
            Assert.That(GV.Int(game.Settings.Get("graphics")), Is.EqualTo(2L), "hot for 5 s: EXTREME to HIGH");
            Assert.That(GV.Truthy(game.Settings.Get("graphics_auto")), Is.False, "a step is a pick: AUTO stops");
            Assert.That(host.LastNote, Is.EqualTo(HeatSteps.HOT_NOTE + "HIGH"));
            Assert.That(PhoneNotice.Shown, Is.EqualTo(HeatSteps.HOT_NOTE + "HIGH"));

            host.Step(PhoneHost.HEAT_CHECK_S);
            Assert.That(GV.Int(game.Settings.Get("graphics")), Is.EqualTo(2L), "the next step waits its gap");
            phone.Thermal = 0;
            host.Step(HeatSteps.STEP_GAP_S * 2.0);
            Assert.That(GV.Int(game.Settings.Get("graphics")), Is.EqualTo(2L), "cool: nothing goes back up by itself");
        }

        [Test]
        public void TheNetworkLineShowsInAMenuOnly()
        {
            host.EnterScene(SceneNames.Lobby);
            phone.NetNow = NetSample.Offline;
            host.Step(PhoneHost.NET_CHECK_S);
            Assert.That(host.Life.Net.Online, Is.False);
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.NO_INTERNET));
            Assert.That(PhoneNotice.Shown, Is.EqualTo(NetNotes.NO_INTERNET));

            host.EnterScene(SceneNames.Arena);
            phone.NetNow = NetSample.Up(NetKind.Mobile);
            host.Step(PhoneHost.NET_CHECK_S);
            Assert.That(host.Life.Net.Kind, Is.EqualTo(NetKind.Mobile), "the match hears it (lane sp-net's panel shows it)");
            Assert.That(host.LastNote, Is.EqualTo(NetNotes.NO_INTERNET), "no line over a match");
            Assert.That(Said("network none -> mobile validated"), Is.EqualTo(1));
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

        [Test]
        public void TheControlsAskThePhone()
        {
            Assert.That(host.OpenAppSettings(), Is.True);
            Assert.That(phone.SettingsOpened, Is.EqualTo(1));
            Assert.That(host.ShouldExplain("android.permission.RECORD_AUDIO"), Is.True);
            Assert.That(phone.Asked, Is.EqualTo(new[] { "android.permission.RECORD_AUDIO" }));
            Assert.That(PhoneHost.Ensure(clock, null, new TestPhone()), Is.SameAs(host), "one host for the app");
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
}
