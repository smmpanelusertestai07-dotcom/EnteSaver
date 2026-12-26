// The mobile lane (sp-mobile): Assets/WolfArena/Scripts/App/Mobile/PhoneHost.cs. The engine half of the phone's life
// (Core's PhoneLife): one object for the app's whole run, made by AppRoot's RegisterMobile, that hears Unity's messages
// (pause, focus, low memory, a new audio device, a new scene) and asks Android (AndroidPhone) every second or few for the
// network, a phone call and the heat, and feeds PhoneLife, which tells every listener once. What the game does about
// them by itself, here:
//  - the screen: never sleeps in a match, its loading or the boot; in a menu while the player touched it lately, the
//    lobby waits for others (a search, a room, a group, START's loading: Lobby.BusyForInvites; HOST or JOIN of PLAY
//    WITHOUT INTERNET; asked once a second) or a part of the game holds it (Core's ScreenAwake; a hold's end counts as
//    a touch; the Godot game keeps it on always: Bootstrap.ScreenSleepTimeout);
//  - a phone call ringing or on: the game's sound pauses (AudioListener.pause), the voice chat's microphone stops as in
//    the background (NetVoice: APPLICATION_PAUSED), and a match does what it does when the app goes to the background
//    (Arena.AppPaused: offline the pause menu; online the controls let go and the match runs on); all back after it;
//  - a headset in or out: the music and ambience that should play go on (Audio.RouteChanged), so do the voice chat's
//    players of the talkers (UnityVoiceIo.RouteChanged), and a running microphone opens again on the new device
//    (NetVoice.RestartInput, as after the focus came back);
//  - the phone too hot: the graphics down to the next level that draws less on this phone, with a line for the player (Core's
//    HeatSteps, AutoGraphics.LevelUnder; the level as SETTINGS sets it: lane sp-fixnow's AUTO stops, as a pick there stops it);
//  - memory low, at most every 30 s (Core's MemoryTrim): what the scene that is up does not use is let go of (in a match
//    the lobby's pictures and music; in a menu the HUD's icons, the fight's sounds and the pictures of every page that is
//    closed again; the outfits nobody wears: UiKit.ForgetPictures, Audio.LetGo, CharacterModel.ForgetOutfits), then the
//    unused assets swept and the garbage collected: what is on the screen stays. Never a full sweep in a fight, where it
//    would be a hitch: it waits for the round's end, the pause menu or the next scene. A phone with 4 GB of memory or less,
//    or one that was short of it once, does not wait for a warning: as a scene comes it lets go
//    of what the one before it used, with a sweep in the new scene's first frame, and of that one's sounds a moment later.
//    From Android 14 on a running app is not warned at all: so the phone is asked for its memory every 10 s, on another
//    thread, and when it is short that counts as a warning, at most once a minute (Core's MemoryWatch).
//    Nothing of it while the game starts: the boot screen's files are loading then, and a sweep would throw them away;
//  - the storage full: a line for the player when a save failed (FileStore.WriteFailed), or at the start or a resume,
//    while the files folder has less than 32 MB free (Core's DiskWatch; the saves themselves stay whole);
//  - the network: a line when the internet went or came back, or a sign-in page holds the Wi-Fi, from what the player
//    last read (Core's NetNotes): a state the game started in, or that came in a match, is told at the next menu;
//    every change in the log. The online match's reconnect is lane sp-net's: it listens to IPhoneLife;
//  - the player's lines (the network's, the heat's, the storage's) show in the login and the lobby only, one at a time
//    (Core's PhoneLines): in the lobby as its own notice (SocialLobby.Toast, with its other notices and asks), else on
//    the app's plate (PhoneNotice); a match's screen stays clear, its lines wait for the next menu, and so do the
//    lines that come while the lobby's START loads a match (its card covers the lobby);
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
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.UI;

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
        /// <summary>How long a line holds its place before the next may show: the lobby notice's slide, stay and fade
        /// (lobby_net.gd toast: 0.22 s, TOAST_S, 0.3 s).</summary>
        public const double LINE_S = PhoneNotice.SLIDE_S + PhoneNotice.SHOW_S + PhoneNotice.FADE_S;
        /// <summary>How long a new lobby has to put its notices up (its social screens come on its first frames) before
        /// a line shows on the app's plate instead.</summary>
        public const double LOBBY_READY_S = 1.0;
        /// <summary>The lobby notice's icons for the network's lines and the others (the Godot game's v_online, v_info).</summary>
        public const string NET_ICON = "v_online";
        public const string INFO_ICON = "v_info";

        /// <summary>A phone with this much memory (MB, as the system counts it: a "4 GB" phone has 3500 to 3900) or less is short of it.</summary>
        public const int SMALL_PHONE_MB = PhoneHolds.MIDDLE_MB;
        /// <summary>How often a sweep that waits for a fight's end looks whether it is over (seconds).</summary>
        public const double SWEEP_CHECK_S = 0.5;
        /// <summary>How long after a scene came a phone short of memory lets go of the sounds of the one before (seconds):
        /// the new scene has stopped its music by then, and its last sounds have rung out.</summary>
        public const double SOUNDS_S = 3.0;

        /// <summary>The app's one host (null before RegisterMobile, and after ResetForTests).</summary>
        public static PhoneHost Current { get; private set; }

        /// <summary>Tests: what Unity says of the network (Application.internetReachability).</summary>
        public static Func<NetworkReachability> Reachability = () => Application.internetReachability;

        /// <summary>Tests: a finger or a key is down this frame (the old Input: both input systems are on).</summary>
        public static Func<bool> Touching = () => Input.touchCount > 0 || Input.anyKeyDown;

        /// <summary>Tests: the lobby waits for others without a touch (asked once a second in the Lobby scene).</summary>
        public static Func<bool> LobbyWaits = () => Current != null && Current.LobbyBusy();

        /// <summary>Tests: the lobby's START loads a match (asked in the Lobby scene while a line is due: the line waits).</summary>
        public static Func<bool> LobbyLoading = () => Current != null && Current.LobbyLoadsMatch();

        /// <summary>
        /// The lobby's own notice (lobby_net.gd toast) with (text, caption, icon): true when the lobby's notices are up and
        /// took it (SocialIntegration's screens of the lobby: SocialLobby.Toast). Tests stand in for it.
        /// </summary>
        public static Func<string, string, string, bool> LobbyToast = ToLobbyNotices;

        /// <summary>Tests: the phone's memory in MB.</summary>
        public static Func<int> MemoryMb = () => SystemInfo.systemMemorySize;

        /// <summary>Tests: a fight is running (asked only while a sweep waits).</summary>
        public static Func<bool> Fighting = () => Current != null && Current.InFight();

        static readonly object LobbyHold = new object();     // the hold the lobby's waits take (KeepScreenOn)

        readonly HashSet<object> holds = new HashSet<object>();
        readonly HeatSteps heat = new HeatSteps();
        readonly HeatCap heatCap = new HeatCap();
        readonly MemoryTrim trim = new MemoryTrim();
        readonly MemoryWatch memory = new MemoryWatch();
        readonly DiskWatch disk = new DiskWatch();
        int writeFailures;        // FileStore.WriteFailed (any thread) ...
        int seenFailures;         // ... and how many of them Step has looked at
        string failedPath;
        bool diskAsk = true;      // look at the free space on the next frame (the start, a resume)
        double now;
        double lastTouch;
        double netT, callT, heatT, memoryT;
        bool memorySaid;          // the log has the phone's first answer about its memory
        bool listening;
        bool served;              // the app's IPhoneLife (ServeTheApp)
        bool powerSave;
        bool shortOfMemory;       // a warning came: from then on as a small phone (SMALL_PHONE_MB)
        bool sceneDue;            // the scene that came has its first frame to come: a phone short of memory sweeps in it
        double soundsT;           // the last scene's sounds go in this many seconds (0: they stay)
        bool sweepDue;            // a low-memory sweep waits for the fight's end ...
        double sweepT;            // ... and looks again in this many seconds
        bool callPaused;          // the sound and the voice were paused for a call
        bool lobbyWaited;         // LobbyHold is taken
        LobbyEntry lobby;         // the Lobby scene's entry, found once per scene
        IClock clock;             // what Ensure made it with
        ILog log;
        readonly List<string> lines = new List<string>();     // the lines that wait for a menu, oldest first, each once
        NetSample told = NetSample.Up(NetKind.Wifi);          // the network as the player last read about it (a start: fine)
        double sceneFor;          // seconds since the scene came
        double lineLeft;          // seconds the line on the screen still holds its place
        string cutLine, cutText, cutCaption;                  // the line PhoneLines.Split last cut (no new strings a frame)

        public PhoneLife Life { get; private set; }
        public IPhoneCalls Calls { get; private set; }

        /// <summary>The active scene's name, as the screen's rule reads it.</summary>
        public string SceneName { get; private set; } = "";

        /// <summary>The screen kept on (SleepTimeout.NeverSleep) as last applied; false: the phone's own timeout.</summary>
        public bool ScreenKeptOn { get; private set; } = true;

        /// <summary>What the host last gave Screen.sleepTimeout (the Editor keeps no value of its own: tests read this).</summary>
        public static int SleepTimeoutSet { get; private set; } = Bootstrap.ScreenSleepTimeout;

        /// <summary>The last line the player was shown (the lobby's notice or the app's plate; tests read it).</summary>
        public string LastNote { get; private set; }

        /// <summary>The lines waiting for their turn or for a menu (tests).</summary>
        public int LinesWaiting => lines.Count;

        /// <summary>
        /// AppRoot's RegisterMobile: the host, its PhoneLife on `clock` and the phone's calls (`calls` null: Android's,
        /// AndroidPhone). A second call with the same clock and log (and no other phone) gives the same host; with others
        /// (the app started again on new services: tests) the old host goes and a new one hears the phone, as
        /// DataAppEvents.Attach takes a new start's services, so no listener keeps an earlier start's clock.
        /// </summary>
        public static PhoneHost Ensure(IClock clock, ILog log, IPhoneCalls calls = null)
        {
            if (Current != null)
            {
                if (Current.clock == clock && Current.log == log && (calls == null || calls == Current.Calls))
                    return Current;
                Drop();
            }
            var go = new GameObject(ObjectName);
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            var host = go.AddComponent<PhoneHost>();
            host.clock = clock;
            host.log = log;
            host.Calls = calls ?? new AndroidPhone(log);
            host.Life = new PhoneLife(clock, host.Calls.SinceBootMs, log);
            host.SceneName = SceneManager.GetActiveScene().name ?? "";
            host.Listen();
            host.ApplyScreen(true);
            host.CheckNet();
            Current = host;
            return host;
        }

        /// <summary>Tests only: the host goes (its listeners with it; a call's silence let go), the plate too, and the
        /// screen's rule is the Godot game's again.</summary>
        public static void ResetForTests()
        {
            Drop();
            PhoneNotice.ResetForTests();
            SetSleepTimeout(Bootstrap.ScreenSleepTimeout);
        }

        /// <summary>
        /// RegisterMobile: the host serves the app (its PhoneLife as IPhoneLife, itself as IPhoneControls). Once Services
        /// no longer hold that PhoneLife (Services.Reset: tests only, a test that starts the app again), the host goes by
        /// itself at its next frame or message from Unity (LeftOver), so no earlier start's host hears a later test's
        /// files, scenes or phone. (AppRoot.ResetForTests is the foundation lane's: it stays as it is.)
        /// </summary>
        public void ServeTheApp()
        {
            Services.Register<IPhoneLife>(Life);
            Services.Register<IPhoneControls>(this);
            served = true;
        }

        /// <summary>The host served an app that was reset (ServeTheApp): it goes now (true). Main thread only.</summary>
        bool LeftOver()
        {
            if (!served || (Services.TryGet(out IPhoneLife life) && ReferenceEquals(life, Life)))
                return false;
            served = false;
            if (Current == this)
            {
                Drop();                   // (its object goes, its listeners and a call's silence with it)
                PhoneNotice.Hide();
                SetSleepTimeout(Bootstrap.ScreenSleepTimeout);
            }
            else
            {
                Unlisten();               // (another host took its place: Ensure dropped it already)
                if (Application.isPlaying)
                    Destroy(gameObject);
                else
                    DestroyImmediate(gameObject);
            }
            return true;
        }

        /// <summary>The host goes at once: it hears nothing more, and the game's sound is no longer held for a call.</summary>
        static void Drop()
        {
            PhoneHost host = Current;
            Current = null;
            if (host == null)
                return;
            host.Unlisten();
            if (host.callPaused)
            {
                host.callPaused = false;
                AudioListener.pause = false;
            }
            if (Application.isPlaying)
                Destroy(host.gameObject);
            else
                DestroyImmediate(host.gameObject);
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
            if (Life != null && !LeftOver())
                Life.SetPaused(paused);
        }

        void OnApplicationFocus(bool focused)
        {
            if (Life != null && !LeftOver() && Life.SetFocused(focused))
                Say("focus " + (focused ? "back" : "lost"));
        }

        void OnLowMemory()
        {
            if (!LeftOver())
                Life?.MemoryLow();
        }

        void OnAudioConfiguration(bool deviceWasChanged)
        {
            if (deviceWasChanged && !LeftOver())
                Life?.AudioRoute();
        }

        void OnSceneChanged(Scene from, Scene to)
        {
            if (!LeftOver())
                EnterScene(to.name);
        }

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
            if (!DebugOverlay.IsMatchScene(SceneName))
                MatchLeft();
            UiKit.NewScene();
            CoinsFrame.For(null);         // (the COINS page's frame is the last lobby's: it would keep that whole lobby in memory)
            int mb = MemoryMb();
            sceneDue = (shortOfMemory || (mb > 0 && mb <= SMALL_PHONE_MB)) && !Starting();
            if (sceneDue)
                LetGoOfPictures(false);
            soundsT = sceneDue ? SOUNDS_S : 0.0;
            sweepDue = false;
            lastTouch = now;              // a new screen counts as the player's
            sceneFor = 0.0;
            lineLeft = 0.0;               // a line went with its scene (the lobby's notice with the lobby) ...
            PhoneNotice.Hide();           // ... and the plate's: a match's screen stays clear
            lobby = null;
            if (lobbyWaited && SceneName != SceneNames.Lobby)
            {
                lobbyWaited = false;
                holds.Remove(LobbyHold);
            }
            ApplyScreen(ScreenAwake.KeepOn(SceneName, 0.0, holds.Count));
            ShowLines();                  // (what waited for a menu; the lobby's notices come on its first frames)
        }

        // ---------------------------------------------------------------- the frame

        void Update()
        {
            if (Life == null || LeftOver())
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
            sceneFor += dt;
            lineLeft -= dt;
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
                FrameMarks.Set(FrameMarks.Call);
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
            memoryT -= dt;
            if (memoryT <= 0.0)
            {
                memoryT = MemoryWatch.CHECK_S;
                FrameMarks.Set(FrameMarks.Memory);
                Calls.AskMemory();
            }
            if (Calls.MemoryTold(out PhoneMemory told))
                CheckMemory(told);
            if (sceneDue)
            {
                // (the scene has started: its fighters are dressed, its screens hold their pictures. Unity's own sweep of a
                // scene change comes too early for what the scene before used: the map's pictures and the HUD's icons stayed)
                sceneDue = false;
                LetGoOfOutfits();
                Sweep();
            }
            if (soundsT > 0.0 && (soundsT -= dt) <= 0.0)
                LetGoOfSounds();
            if (sweepDue)
            {
                sweepT -= dt;
                if (sweepT <= 0.0)
                    SweepOutOfTheFight();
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
            ShowLines();
        }

        void CheckNet()
        {
            FrameMarks.Set(FrameMarks.Network);
            Life.SetNet(Calls.Net(KindOf(Reachability())));
        }

        /// <summary>Unity's reachability as the game's network kinds.</summary>
        public static NetKind KindOf(NetworkReachability r) =>
            r == NetworkReachability.ReachableViaLocalAreaNetwork ? NetKind.Wifi
            : r == NetworkReachability.ReachableViaCarrierDataNetwork ? NetKind.Mobile : NetKind.None;

        void CheckHeat(double dt)
        {
            FrameMarks.Set(FrameMarks.Heat);
            int status = Calls.ThermalStatus();
            Life.SetThermal(status);
            bool saver = Calls.PowerSave();
            if (saver != powerSave)
            {
                powerSave = saver;
                Say("battery saver " + (saver ? "on" : "off"));
            }
            if (SpeedTest.Measuring || !Services.TryGet(out GameState game))      // (the speed test's levels are not the player's)
                return;
            int level = (int)GV.Int(game.Settings.Get("graphics", 1L));
            int to = heat.Check(dt, status, level);
            if (to >= 0)
                StepGraphics(game, to);
            if (heatCap.Check(dt, status, level, DebugOverlay.IsMatchScene(SceneName)) && !Fighting())
            {
                heatCap.Begin();
                Say("too hot on LOW: at most " + HeatCap.FPS.ToString(CultureInfo.InvariantCulture) + " pictures a second until this match ends");
            }
            HoldRate();
        }

        // The cap stands while its match does (a save of the settings sets the player's own rate again: DataServices.ApplySettings).
        void HoldRate()
        {
            if (heatCap.On && (Application.targetFrameRate <= 0 || Application.targetFrameRate > HeatCap.FPS))
                Application.targetFrameRate = HeatCap.FPS;
        }

        // A capped match is left: the player's own rate, and the line for the lobby.
        void MatchLeft()
        {
            if (!heatCap.Leave())
                return;
            if (Services.TryGet(out GameState game))
                DataServices.ApplySettings(game);
            Note(HeatCap.NOTE);
        }

        /// <summary>The phone's answer about its memory: short, it counts as the warning that Android 14 and later do not send a
        /// running app. The first answer and each such one are in the log, with what the question cost.</summary>
        void CheckMemory(PhoneMemory told)
        {
            bool warns = memory.Check(now, told);
            if (warns || !memorySaid)
            {
                memorySaid = true;
                Say("memory: " + Mb(told.Free) + " MB free, " + (told.Low ? "short by the phone's own word" : told.Short ? "short" : "enough")
                    + " (short is under " + Mb(PhoneMemory.NEAR * told.Limit) + " MB; asked on another thread in "
                    + told.Ms.ToString("0.00", CultureInfo.InvariantCulture) + " ms)");
            }
            if (warns)
                Life.MemoryLow();
        }

        /// <summary>The graphics level `level`, or one further down where that one would draw the same, as SETTINGS sets it (AUTO stops;
        /// saved; the scenes apply it at once) and the player's line.</summary>
        void StepGraphics(GameState game, int level)
        {
            if (Services.TryGet(out AutoGraphics auto))
            {
                level = Math.Min(level, auto.LevelUnder());
                auto.StopAutoGraphics();
            }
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
            netT = 0.0;                   // the network, a call, the heat and the memory may have changed meanwhile: ask now
            callT = 0.0;
            heatT = 0.0;
            memoryT = 0.0;
            heat.Forget();
            heatCap.Forget();
            diskAsk = true;
        }

        void OnNetChanged(NetSample before, NetSample now_)
        {
            Say("network " + before + " -> " + now_);
            ShowLines();                  // (in a menu at once; elsewhere at the next menu, from what the player last read)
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
            int sounds = Services.TryGet(out Audio audio) ? audio.RouteChanged() : 0;
            VoiceAppEvents events = NetHost.VoiceEvents;
            UnityVoiceIo io = events != null ? events.Io : null;
            int voices = io != null ? io.RouteChanged() : 0;
            NetVoice voice = NetHost.Voice;
            bool mic = voice != null && voice.Capturing;
            if (mic)
                voice.RestartInput();
            Say("audio device changed; started again: sounds " + sounds.ToString(CultureInfo.InvariantCulture) + ", voices "
                + voices.ToString(CultureInfo.InvariantCulture) + (mic ? ", the microphone" : ""));
        }

        void OnThermalChanged(int before, int now_) => Say("thermal " + before + " -> " + now_);

        /// <summary>The lobby waits for others: PLAY WITHOUT INTERNET's HOST or JOIN, from the tap until the two phones have
        /// paired (its page stops with the screen: the host's game would be gone while his friend still types the code), or
        /// Lobby.BusyForInvites (a room hosted, joined or open, a group, a search, a match, START's loading); before the Cloud is
        /// made (which BusyForInvites counts as busy), a search or START's loading only; false before its screen is
        /// built.</summary>
        bool LobbyBusy()
        {
            WolfArena.UI.Lobby view = LobbyView();
            if (view == null || view.StartButton == null)
                return false;
            Lan lan = LanHooks.Lan;
            if (lan != null && (lan.Role.Length != 0 || lan.GettingReady() || lan.PairedWith().Length != 0))
                return true;
            if (Services.TryGet(out Cloud cloud) && cloud != null)
                return view.BusyForInvites();
            return WolfArena.UI.Lobby.SearchKind().Length != 0 || view.StartButton.Disabled;
        }

        /// <summary>The lobby's START loads a match (Lobby.LoadMatch: START greyed, lobby.start_btn.disabled, as the
        /// social screens' SocialEnv.Loading reads it; its match card up, Lobby.Match); false before its screen is built.</summary>
        bool LobbyLoadsMatch()
        {
            WolfArena.UI.Lobby view = LobbyView();
            return view != null && (view.Match != null || (view.StartButton != null && view.StartButton.Disabled));
        }

        /// <summary>The Lobby scene's screen (its entry found once per scene); null before it is built.</summary>
        WolfArena.UI.Lobby LobbyView()
        {
            if (lobby == null)
                lobby = FindAnyObjectByType<LobbyEntry>();
            return lobby != null ? lobby.View : null;
        }

        /// <summary>The phone is short of memory (Unity's Application.lowMemory, or CheckMemory): what the scene that is up does not use goes.</summary>
        void OnMemoryLow()
        {
            if (!trim.Ask(now))
                return;
            shortOfMemory = true;
            if (Starting())
            {
                Say("memory low: the game starts, what it does not use goes with the next scene");
                return;
            }
            int pictures = LetGoOfPictures(!Audio.MatchScene(SceneName));
            int sounds = LetGoOfSounds(), outfits = LetGoOfOutfits();
            Say("memory low: let go of " + pictures.ToString(CultureInfo.InvariantCulture) + " pictures, "
                + sounds.ToString(CultureInfo.InvariantCulture) + " sounds and " + outfits.ToString(CultureInfo.InvariantCulture)
                + " outfits not in use");
            sweepDue = true;
            SweepOutOfTheFight();
        }

        /// <summary>The bootstrap's or the boot screen's scene is up: there is no scene before it to let go of, and nothing holds
        /// the files of the boot that have come in until all have (BootLoads.Finish): swept, each would be loaded once more, on
        /// the main thread and all in one frame.</summary>
        bool Starting() => SceneName == SceneNames.Bootstrap || SceneName == SceneNames.Loading;

        /// <summary>The pictures of the scenes before this one leave the interface's caches, `itsOwn` too when asked (a match
        /// keeps its own: one that it shows again would be loaded in the fight). The login's pictures of the profile are made
        /// of them: made again when they show. How many left.</summary>
        static int LetGoOfPictures(bool itsOwn)
        {
            WolfArena.UI.Login.ForgetPictures();
            return UiKit.ForgetPictures(itsOwn);
        }

        /// <summary>The sounds that the scene that is up does not play give up their data (no sweep is needed); how many did.</summary>
        static int LetGoOfSounds() => Services.TryGet(out Audio audio) ? audio.LetGo() : 0;

        /// <summary>The outfits that nobody wears now go (how many did), and with them the boot's hold on the pictures of the
        /// one that the player wore at the start: while it is worn its models hold them.</summary>
        static int LetGoOfOutfits()
        {
            var boot = FindAnyObjectByType<LoadingCache>(FindObjectsInactive.Include);
            if (boot != null)
                boot.Kept.RemoveAll(asset => asset is Texture2D);
            return CharacterModel.ForgetOutfits();
        }

        /// <summary>The unused assets freed and the garbage collected: now, or once no fight is running (looked at every
        /// SWEEP_CHECK_S): on a weak phone the sweep holds the picture still for a moment.</summary>
        void SweepOutOfTheFight()
        {
            sweepT = SWEEP_CHECK_S;
            if (Fighting())
                return;
            sweepDue = false;
            Say("memory low: unused assets freed");
            Sweep();
        }

        static void Sweep()
        {
            FrameMarks.Set(FrameMarks.Sweep);
            Resources.UnloadUnusedAssets();
            GC.Collect();
        }

        /// <summary>A round is being fought and its time goes on (not behind the pause menu of a match on this phone).</summary>
        bool InFight()
        {
            if (!Audio.MatchScene(SceneName))
                return false;
            var arena = FindAnyObjectByType<Arena>();
            if (arena != null)
                return arena.Phase == ArenaPhase.Fight && !arena.Paused;
            var online = FindAnyObjectByType<OnlineArenaView>();
            return online != null && online.Phase == (int)ArenaPhase.Fight;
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

        /// <summary>A line for the player (the heat's, the storage's): it waits its turn, and for a menu (once in the queue).</summary>
        void Note(string line)
        {
            if (string.IsNullOrEmpty(line))
                return;
            if (!lines.Contains(line))
                lines.Add(line);
            ShowLines();
        }

        /// <summary>
        /// The next line, where and when one may show (Core's PhoneLines: the login or the lobby; one at a time, LINE_S
        /// each): first the network's, from what the player last read to what it is now (a state that came and went
        /// meanwhile says nothing), then the others in turn. Per frame it allocates nothing.
        /// </summary>
        void ShowLines()
        {
            if (lineLeft > 0.0 || Life == null || !PhoneLines.ShowIn(SceneName))
                return;
            NetSample net = Life.Net;
            string netLine = NetNotes.For(told, net);
            if (netLine == null)
                told = net;               // nothing the player need read: the next change counts from here
            string line = netLine ?? (lines.Count > 0 ? lines[0] : null);
            if (line == null || !PhoneLines.ShowIn(SceneName, SceneName == SceneNames.Lobby && LobbyLoading())
                || !Tell(line, netLine != null ? NET_ICON : INFO_ICON))
                return;                   // (START's match loading: the line stays for the next menu)
            if (netLine != null)
                told = net;
            else
                lines.RemoveAt(0);
            lineLeft = LINE_S;
        }

        /// <summary>The line on the screen: in the lobby as its own notice once they are up (or, after LOBBY_READY_S
        /// without them, the plate); elsewhere on the plate. False while a new lobby's notices may still come.</summary>
        bool Tell(string line, string icon)
        {
            if (SceneName == SceneNames.Lobby)
            {
                if (!ReferenceEquals(line, cutLine))
                {
                    PhoneLines.Split(line, out cutText, out cutCaption);
                    cutLine = line;
                }
                bool took = false, failed = false;
                try
                {
                    took = LobbyToast(cutText, cutCaption, icon);
                }
                catch (Exception e)
                {
                    failed = true;            // (the plate at once, and one warning)
                    Debug.LogWarning("WolfArena: phone line: the lobby's notice failed: " + e.Message);
                }
                if (took)
                {
                    LastNote = line;
                    Say("line (the lobby's notice): " + line);
                    return true;
                }
                if (!failed && sceneFor < LOBBY_READY_S)
                    return false;
            }
            LastNote = line;
            PhoneNotice.Show(line);
            Say("line: " + line);
            return true;
        }

        /// <summary>LobbyToast's own: the lobby's notice over the lobby SocialIntegration's screens are on (lobby_net.gd
        /// toast(lobby, text, caption, on_tap, icon): a tap closes it), under the lobby's asks: lobby_net.gd's AskLayer
        /// (layer 21) is over its NoticeLayer (layer 20), so a line never covers an ask's ACCEPT and DECLINE (the
        /// port's layers go to the front as they are used: the asks' is put back on top).</summary>
        public static bool ToLobbyNotices(string text, string caption, string icon)
        {
            SocialLobby notices = SocialIntegration.Current;
            if (notices == null)
                return false;
            notices.Toast(text, caption, () => { }, icon);
            AsksOverNotices(notices.Dialogs != null ? notices.Dialogs.Root : null);
            return true;
        }

        /// <summary>SocialGroup.AskToast's layer (lobby_net.gd ask_toast's AskLayer).</summary>
        public const string AskLayerName = "AskLayer";

        /// <summary>The lobby's asks (the AskLayer under `root`, when there is one) back over its notices.</summary>
        public static void AsksOverNotices(UnityEngine.UIElements.VisualElement root)
        {
            if (root != null)
                UiKit.Child(root, AskLayerName)?.BringToFront();
        }

        void Say(string what) => Debug.Log("WolfArena: phone " + what);

        static string Seconds(long ms) => (ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);

        static string Mb(long bytes) => (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);
    }
}
