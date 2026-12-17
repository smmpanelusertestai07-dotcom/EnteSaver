// The mobile lane (sp-mobile): Assets/WolfArena/Scripts/App/Mobile/PhoneHost.cs. The engine half of the phone's life
// (Core's PhoneLife): one object for the app's whole run, made by AppRoot's RegisterMobile, that hears Unity's messages
// (pause, focus, low memory, a new audio device, a new scene) and asks Android (AndroidPhone) every second or few for the
// network, a phone call and the heat, and feeds PhoneLife, which tells every listener once. What the game does about
// them by itself, here:
//  - the screen: never sleeps in a match, its loading or the boot; in a menu while the player touched it lately, the
//    lobby waits for others (a search, a room, a group, START's loading: Lobby.BusyForInvites, asked once a second) or
//    a part of the game holds it (Core's ScreenAwake; a hold's end counts as a touch; the Godot game keeps it on
//    always: Bootstrap.ScreenSleepTimeout);
//  - a phone call ringing or on: the game's sound pauses (AudioListener.pause), the voice chat's microphone stops as in
//    the background (NetVoice: APPLICATION_PAUSED), and a match does what it does when the app goes to the background
//    (Arena.AppPaused: offline the pause menu; online the controls let go and the match runs on); all back after it;
//  - a headset in or out: the music and ambience that should play go on (Audio.RouteChanged), a running microphone
//    opens again on the new device (NetVoice.RestartInput, as after the focus came back);
//  - the phone too hot: the graphics level one step down with a line for the player (Core's HeatSteps; the level as
//    SETTINGS sets it: lane sp-fixnow's AUTO stops, as a pick in SETTINGS stops it);
//  - memory low: the unused assets let go and the garbage collected, at most every 30 s (Core's MemoryTrim);
//  - the storage full: a line for the player when a save failed (FileStore.WriteFailed), or at the start or a resume,
//    while the files folder has less than 32 MB free (Core's DiskWatch; the saves themselves stay whole);
//  - the network: a line in the menus when the internet went or came back, or a sign-in page holds the Wi-Fi (Core's
//    NetNotes); every change in the log. The online match's reconnect is lane sp-net's: it listens to IPhoneLife;
//  - the background: the lobby's open SETTINGS panel writes the settings at once (a match's hears it from its arena).
// Every change goes to the log as one "WolfArena: phone ..." line (the device lab's script collects them:
// Tools/devicelab). Per frame it allocates nothing. Tests: Tests/App/PhoneHostTests.cs (PlayMode).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.App
{
    [DefaultExecutionOrder(-9000)]
    public sealed class PhoneHost : MonoBehaviour, IPhoneControls
    {
        public const string ObjectName = "WolfArena.Phone";
        /// <summary>How often the network, a call and the heat are asked (seconds).</summary>
        public const double NET_CHECK_S = 2.0;
        public const double CALL_CHECK_S = 1.0;
        public const double HEAT_CHECK_S = 5.0;

        /// <summary>The app's one host (null before RegisterMobile, and after ResetForTests).</summary>
        public static PhoneHost Current { get; private set; }

        /// <summary>Tests: what Unity says of the network (Application.internetReachability).</summary>
        public static Func<NetworkReachability> Reachability = () => Application.internetReachability;

        /// <summary>Tests: a finger or a key is down this frame (the old Input: both input systems are on).</summary>
        public static Func<bool> Touching = () => Input.touchCount > 0 || Input.anyKeyDown;

        /// <summary>Tests: the lobby waits for others without a touch (asked once a second in the Lobby scene).</summary>
        public static Func<bool> LobbyWaits = () => Current != null && Current.LobbyBusy();

        static readonly object LobbyHold = new object();     // the hold the lobby's waits take (KeepScreenOn)

        readonly HashSet<object> holds = new HashSet<object>();
        readonly HeatSteps heat = new HeatSteps();
        readonly MemoryTrim trim = new MemoryTrim();
        readonly DiskWatch disk = new DiskWatch();
        int writeFailures;        // FileStore.WriteFailed (any thread) ...
        int seenFailures;         // ... and how many of them Step has looked at
        string failedPath;
        bool diskAsk = true;      // look at the free space on the next frame (the start, a resume)
        double now;
        double lastTouch;
        double netT, callT, heatT;
        bool listening;
        bool powerSave;
        bool callPaused;          // the sound and the voice were paused for a call
        bool lobbyWaited;         // LobbyHold is taken
        LobbyEntry lobby;         // the Lobby scene's entry, found once per scene

        public PhoneLife Life { get; private set; }
        public IPhoneCalls Calls { get; private set; }

        /// <summary>The active scene's name, as the screen's rule reads it.</summary>
        public string SceneName { get; private set; } = "";

        /// <summary>The screen kept on (SleepTimeout.NeverSleep) as last applied; false: the phone's own timeout.</summary>
        public bool ScreenKeptOn { get; private set; } = true;

        /// <summary>What the host last gave Screen.sleepTimeout (the Editor keeps no value of its own: tests read this).</summary>
        public static int SleepTimeoutSet { get; private set; } = Bootstrap.ScreenSleepTimeout;

        /// <summary>The lines PhoneNotice showed (tests read the last).</summary>
        public string LastNote { get; private set; }

        /// <summary>
        /// AppRoot's RegisterMobile: the host, its PhoneLife on `clock` and the phone's calls (`calls` null: Android's,
        /// AndroidPhone). A second call gives the same host.
        /// </summary>
        public static PhoneHost Ensure(IClock clock, ILog log, IPhoneCalls calls = null)
        {
            if (Current != null)
                return Current;
            var go = new GameObject(ObjectName);
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            var host = go.AddComponent<PhoneHost>();
            host.Calls = calls ?? new AndroidPhone(log);
            host.Life = new PhoneLife(clock, host.Calls.SinceBootMs, log);
            host.SceneName = SceneManager.GetActiveScene().name ?? "";
            host.Listen();
            host.ApplyScreen(true);
            host.CheckNet();
            Current = host;
            return host;
        }

        /// <summary>Tests only: the host goes (its listeners with it), and the screen's rule is the Godot game's again.</summary>
        public static void ResetForTests()
        {
            if (Current != null)
            {
                Current.Unlisten();
                if (Application.isPlaying)
                    Destroy(Current.gameObject);
                else
                    DestroyImmediate(Current.gameObject);
            }
            Current = null;
            PhoneNotice.ResetForTests();
            SetSleepTimeout(Bootstrap.ScreenSleepTimeout);
        }

        void Listen()
        {
            if (listening)
                return;
            listening = true;
            Application.lowMemory += OnLowMemory;
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfiguration;
            SceneManager.activeSceneChanged += OnSceneChanged;
            Life.WentAway += OnWentAway;
            Life.CameBack += OnCameBack;
            Life.NetChanged += OnNetChanged;
            Life.CallChanged += OnCallChanged;
            Life.AudioRouteChanged += OnAudioRouteChanged;
            Life.ThermalChanged += OnThermalChanged;
            Life.LowMemory += OnMemoryLow;
            FileStore.WriteFailed += OnWriteFailed;
        }

        void Unlisten()
        {
            if (!listening)
                return;
            listening = false;
            Application.lowMemory -= OnLowMemory;
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfiguration;
            SceneManager.activeSceneChanged -= OnSceneChanged;
            Life.WentAway -= OnWentAway;
            Life.CameBack -= OnCameBack;
            Life.NetChanged -= OnNetChanged;
            Life.CallChanged -= OnCallChanged;
            Life.AudioRouteChanged -= OnAudioRouteChanged;
            Life.ThermalChanged -= OnThermalChanged;
            Life.LowMemory -= OnMemoryLow;
            FileStore.WriteFailed -= OnWriteFailed;
        }

        void OnDestroy()
        {
            Unlisten();
            if (Current == this)
                Current = null;
        }

        // ---------------------------------------------------------------- Unity's messages

        void OnApplicationPause(bool paused)
        {
            if (Life != null)
                Life.SetPaused(paused);
        }

        void OnApplicationFocus(bool focused)
        {
            if (Life != null && Life.SetFocused(focused))
                Say("focus " + (focused ? "back" : "lost"));
        }

        void OnLowMemory() => Life?.MemoryLow();

        void OnAudioConfiguration(bool deviceWasChanged)
        {
            if (deviceWasChanged)
                Life?.AudioRoute();
        }

        void OnSceneChanged(Scene from, Scene to) => EnterScene(to.name);

        // FileStore's thread: only counted here, looked at by the next frame.
        void OnWriteFailed(string userPath)
        {
            failedPath = userPath;
            Interlocked.Increment(ref writeFailures);
        }

        /// <summary>The scene `name` is the active one now (SceneManager.activeSceneChanged; tests call it directly).</summary>
        public void EnterScene(string name)
        {
            SceneName = name ?? "";
            lastTouch = now;              // a new screen counts as the player's
            lobby = null;
            if (lobbyWaited && SceneName != SceneNames.Lobby)
            {
                lobbyWaited = false;
                holds.Remove(LobbyHold);
            }
            ApplyScreen(ScreenAwake.KeepOn(SceneName, 0.0, holds.Count));
        }

        // ---------------------------------------------------------------- the frame

        void Update()
        {
            if (Life == null)
                return;
            double dt = Time.unscaledDeltaTime;
            if (dt < 0.0 || dt > 1.0)
                dt = dt < 0.0 ? 0.0 : 1.0;    // (a frame after the background is no stay of its own)
            Step(dt);
        }

        /// <summary>One frame of the host, `dt` seconds after the last (Update; tests call it directly).</summary>
        public void Step(double dt)
        {
            now += dt;
            PhoneNotice.Step(dt);         // (first: a line shown in this frame stays its whole time from now)
            if (Touching())
                lastTouch = now;
            bool keep = ScreenAwake.KeepOn(SceneName, now - lastTouch, holds.Count);
            if (keep != ScreenKeptOn)
                ApplyScreen(keep);
            netT -= dt;
            if (netT <= 0.0)
            {
                netT = NET_CHECK_S;
                CheckNet();
            }
            callT -= dt;
            if (callT <= 0.0)
            {
                callT = CALL_CHECK_S;
                Life.SetCall(PhoneCall.IsCall(Calls.AudioMode()));
                if (callPaused)
                    KeepCallQuiet();
                bool waits = SceneName == SceneNames.Lobby && LobbyWaits();
                if (waits != lobbyWaited)
                {
                    lobbyWaited = waits;
                    Say(waits ? "the lobby waits for others: screen held on" : "the lobby waits no more");
                    KeepScreenOn(LobbyHold, waits);
                }
            }
            heatT -= dt;
            if (heatT <= 0.0)
            {
                heatT = HEAT_CHECK_S;
                CheckHeat(HEAT_CHECK_S);
            }
            int failures = Volatile.Read(ref writeFailures);
            if (failures != seenFailures)
            {
                seenFailures = failures;
                diskAsk = false;
                CheckDisk("a save could not be written (" + failedPath + ")");
            }
            else if (diskAsk)
            {
                diskAsk = false;
                CheckDisk(null);
            }
        }

        void CheckNet() => Life.SetNet(Calls.Net(KindOf(Reachability())));

        /// <summary>Unity's reachability as the game's network kinds.</summary>
        public static NetKind KindOf(NetworkReachability r) =>
            r == NetworkReachability.ReachableViaLocalAreaNetwork ? NetKind.Wifi
            : r == NetworkReachability.ReachableViaCarrierDataNetwork ? NetKind.Mobile : NetKind.None;

        void CheckHeat(double dt)
        {
            int status = Calls.ThermalStatus();
            Life.SetThermal(status);
            bool saver = Calls.PowerSave();
            if (saver != powerSave)
            {
                powerSave = saver;
                Say("battery saver " + (saver ? "on" : "off"));
            }
            if (!Services.TryGet(out GameState game))
                return;
            int level = (int)GV.Int(game.Settings.Get("graphics", 1L));
            int to = heat.Check(dt, status, level);
            if (to >= 0)
                StepGraphics(game, to);
        }

        /// <summary>The graphics level `level` as SETTINGS sets it (AUTO stops; saved; the scenes apply it at once) and
        /// the player's line.</summary>
        void StepGraphics(GameState game, int level)
        {
            if (Services.TryGet(out AutoGraphics auto))
                auto.StopAutoGraphics();
            else
                game.Settings["graphics_auto"] = false;   // (AutoGraphics.StopAutoGraphics, before the world's step)
            game.Settings["graphics"] = (long)level;
            game.SaveSettings();
            string name = GameState.GRAPHICS_NAMES[Math.Max(0, Math.Min(level, GameState.GRAPHICS_NAMES.Count - 1))];
            Say("too hot: graphics " + name);
            Note(HeatSteps.HOT_NOTE + name);
        }

        // ---------------------------------------------------------------- what the game does

        /// <summary>The free space now; the player's line when it is too little (`why`: a failed save, said in the log).</summary>
        void CheckDisk(string why)
        {
            long free = Calls.FreeBytes();
            string space = free < 0 ? "free space not known" : Mb(free) + " MB free";
            if (why != null)
                Say("storage: " + why + "; " + space);
            string line = disk.Check(now, free);
            if (line == null)
                return;
            if (why == null)
                Say("storage: " + space);
            Note(line);
        }

        void OnWentAway()
        {
            Say("app paused");
            // settings_panel.gd _notification APPLICATION_PAUSED: an open SETTINGS panel writes the settings at once ("the
            // phone may end the app while it is in the background"), not SAVE_DELAY_S later. A match's panel hears it
            // through Arena.AppPaused (MatchScreens); the lobby's, which no scene object tells, here.
            var lobby = FindAnyObjectByType<LobbyEntry>();
            if (lobby != null && lobby.View != null)
                lobby.View.FindSettings()?.AppPaused();
        }

        void OnCameBack(PhoneAway away)
        {
            Say("app resumed after " + Seconds(away.Ms) + " s (monotonic " + Seconds(away.MonotonicMs) + " s, wall "
                + Seconds(away.WallMs) + " s)");
            lastTouch = now;              // back: the player is looking
            netT = 0.0;                   // the network, a call and the heat may have changed meanwhile: ask now
            callT = 0.0;
            heatT = 0.0;
            heat.Forget();
            diskAsk = true;
        }

        void OnNetChanged(NetSample before, NetSample now_)
        {
            Say("network " + before + " -> " + now_);
            string line = NetNotes.For(before, now_);
            if (line != null && ScreenAwake.IsMenu(SceneName))
                Note(line);
        }

        void OnCallChanged(bool inCall)
        {
            Say(inCall ? "call: game sound paused" : "call over: game sound back");
            if (inCall == callPaused)
                return;
            callPaused = inCall;
            AudioListener.pause = inCall;
            NetVoice voice = NetHost.Voice;
            if (voice != null && !Life.Paused)
                voice.Notification(inCall ? NetVoice.AppEvent.Paused : NetVoice.AppEvent.Resumed);
            if (!inCall)
                return;
            // A match does what it does when the app goes to the background (arena.gd _notification PAUSED).
            var arena = FindAnyObjectByType<Arena>();
            if (arena != null)
                arena.AppPaused();
            var online = FindAnyObjectByType<OnlineArenaView>();
            if (online != null)
                online.AppPaused();
        }

        /// <summary>
        /// Still in the call: the game stays silent and the microphone off, even after the game went to the background
        /// and came back during it (the voice chat's own resume turns its microphone on again; asked once a second).
        /// </summary>
        void KeepCallQuiet()
        {
            AudioListener.pause = true;
            NetVoice voice = NetHost.Voice;
            if (voice != null && voice.Capturing && !Life.Paused)
                voice.Notification(NetVoice.AppEvent.Paused);
        }

        void OnAudioRouteChanged()
        {
            Say("audio device changed");
            if (Services.TryGet(out Audio audio))
                audio.RouteChanged();
            NetVoice voice = NetHost.Voice;
            if (voice != null && voice.Capturing)
                voice.RestartInput();
        }

        void OnThermalChanged(int before, int now_) => Say("thermal " + before + " -> " + now_);

        /// <summary>The lobby waits for others (Lobby.BusyForInvites: a room hosted, joined or open, a group, a search,
        /// a match, START's loading); before the Cloud is made (which BusyForInvites counts as busy), a search or
        /// START's loading only; false before its screen is built.</summary>
        bool LobbyBusy()
        {
            if (lobby == null)
                lobby = FindAnyObjectByType<LobbyEntry>();
            WolfArena.UI.Lobby view = lobby != null ? lobby.View : null;
            if (view == null || view.StartButton == null)
                return false;
            if (Services.TryGet(out Cloud cloud) && cloud != null)
                return view.BusyForInvites();
            return WolfArena.UI.Lobby.SearchKind().Length != 0 || view.StartButton.Disabled;
        }

        void OnMemoryLow()
        {
            if (!trim.Ask(now))
                return;
            Say("memory low: unused assets freed");
            Resources.UnloadUnusedAssets();
            GC.Collect();
        }

        // ---------------------------------------------------------------- IPhoneControls

        public void KeepScreenOn(object who, bool on)
        {
            if (who == null)
                return;
            if (on)
                holds.Add(who);
            else if (holds.Remove(who))
                lastTouch = now;          // the wait's end shows the player something new: as a new screen
            bool keep = ScreenAwake.KeepOn(SceneName, now - lastTouch, holds.Count);
            if (keep != ScreenKeptOn)
                ApplyScreen(keep);
        }

        public bool OpenAppSettings() => Calls != null && Calls.OpenAppSettings();

        public bool ShouldExplain(string permission) => Calls != null && Calls.ShouldExplain(permission);

        // ---------------------------------------------------------------- helpers

        void ApplyScreen(bool keepOn)
        {
            bool changed = keepOn != ScreenKeptOn;
            ScreenKeptOn = keepOn;
            SetSleepTimeout(keepOn ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting);
            if (changed)
                Say(keepOn ? "screen kept on" : "screen sleeps as the phone's setting (a menu left alone)");
        }

        static void SetSleepTimeout(int timeout)
        {
            SleepTimeoutSet = timeout;
            Screen.sleepTimeout = timeout;
        }

        void Note(string line)
        {
            LastNote = line;
            PhoneNotice.Show(line);
        }

        void Say(string what) => Debug.Log("WolfArena: phone " + what);

        static string Seconds(long ms) => (ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);

        static string Mb(long bytes) => (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);
    }
}
