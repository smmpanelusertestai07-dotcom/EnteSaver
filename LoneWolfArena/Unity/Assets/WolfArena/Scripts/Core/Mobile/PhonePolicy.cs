// The mobile lane (sp-mobile): Assets/WolfArena/Scripts/Core/Mobile/PhonePolicy.cs. Engine-free. The rules the engine
// half (App/Mobile/PhoneHost.cs) follows when the phone tells it something: when the screen may sleep, what counts as a
// phone call, when the phone is too hot and the graphics step down, when it is short of memory and how often some is
// freed, what the player reads about the network, and what he reads (and what stays shut) while the phone cannot keep
// his account. Unity-only work
// (no Godot source: Tools/ported_from/unity_only.txt, "the phone's life"; gap_keep.txt for StorageGate).
// Tests: Tests/Core/Mobile/PhonePolicyTests.cs.
using System;

namespace WolfArena.Core
{
    /// <summary>
    /// When the screen may sleep. The Godot game keeps it on for its whole run (Godot's keep_screen_on, Bootstrap's
    /// ScreenSleepTimeout); so does this, but for a phone left alone in a menu: the screen stays on in every match, its
    /// loading, the boot, and in a menu while the player touched it in the last MENU_IDLE_S seconds (a search for a
    /// match, a room, a group or PLAY WITHOUT INTERNET waiting for others keeps going while the player looks; a part
    /// of the game that must keep the screen on without a touch takes a hold). After that the phone's own screen
    /// timeout applies, so a phone forgotten in the lobby goes dark and sleeps as the player set it.
    /// </summary>
    public static class ScreenAwake
    {
        /// <summary>A menu left this long without a touch lets the phone's screen timeout apply.</summary>
        public const double MENU_IDLE_S = 300.0;

        /// <summary>The scenes where the player waits in menus (the rest are the boot, loading and matches).</summary>
        public static bool IsMenu(string scene) =>
            scene == SceneNames.Login || scene == SceneNames.Lobby || scene == SceneNames.HudEditor;

        /// <summary>
        /// True: the screen never sleeps (Unity's SleepTimeout.NeverSleep); false: the phone's own timeout
        /// (SleepTimeout.SystemSetting). An unknown scene (null too) keeps it on, as the Godot game.
        /// </summary>
        public static bool KeepOn(string scene, double secondsSinceTouch, int holds)
        {
            if (holds > 0 || !IsMenu(scene))
                return true;
            return secondsSinceTouch < MENU_IDLE_S;
        }
    }

    /// <summary>
    /// A phone call, from Android's audio mode (AudioManager.getMode(): 0 NORMAL, 1 RINGTONE, 2 IN_CALL,
    /// 3 IN_COMMUNICATION, 4 CALL_SCREENING, 5 CALL_REDIRECT, 6 COMMUNICATION_REDIRECT). The game's own voice chat
    /// never changes the mode; a call app's internet call (IN_COMMUNICATION) holds the microphone but leaves the
    /// player's game sound alone, as on other games.
    /// </summary>
    public static class PhoneCall
    {
        public const int MODE_RINGTONE = 1;
        public const int MODE_IN_CALL = 2;
        public const int MODE_CALL_SCREENING = 4;
        public const int MODE_CALL_REDIRECT = 5;

        /// <summary>A telephone call rings, is screened or redirected, or is on: the game's sound and microphone stop.</summary>
        public static bool IsCall(int audioMode) =>
            audioMode == MODE_RINGTONE || audioMode == MODE_IN_CALL || audioMode == MODE_CALL_SCREENING
            || audioMode == MODE_CALL_REDIRECT;
    }

    /// <summary>
    /// The phone too hot (Android 10+: PowerManager.getCurrentThermalStatus): at SEVERE or worse for HOT_HOLD_S the
    /// graphics level steps down once (never below LOW, never up by itself) and the player reads why; the next step
    /// waits STEP_GAP_S, so a phone that stays hot ends on LOW, one step at a time. The hold counts from the first hot
    /// reading (the time before it is not known to be hot: the first reading after a start or a resume never steps).
    /// </summary>
    public sealed class HeatSteps
    {
        /// <summary>PowerManager.THERMAL_STATUS_SEVERE: Android's "the device is about to throttle hard".</summary>
        public const int SEVERE = 3;
        public const double HOT_HOLD_S = 5.0;
        public const double STEP_GAP_S = 120.0;
        /// <summary>The player's line (Unity-only text; the level's name from GameState.GRAPHICS_NAMES).</summary>
        public const string HOT_NOTE = "THE PHONE IS HOT - GRAPHICS LOWERED TO ";

        double hotFor;
        bool hot;                         // the last reading was hot
        double sinceStep = STEP_GAP_S;

        /// <summary>How many steps were taken in this run.</summary>
        public int Steps { get; private set; }

        /// <summary>
        /// One check, `dt` seconds after the last, with the thermal status now and the graphics level now (0 LOW ..
        /// 3 EXTREME): the level to set, or -1 for none.
        /// </summary>
        public int Check(double dt, int thermal, int level)
        {
            if (!(dt >= 0.0) || double.IsInfinity(dt))
                dt = 0.0;                 // a bad time counts as none
            sinceStep += dt;
            if (thermal < SEVERE)
            {
                hot = false;
                hotFor = 0.0;
                return -1;
            }
            if (hot)
                hotFor += dt;
            else
                hot = true;               // the hold starts now
            if (hotFor < HOT_HOLD_S || sinceStep < STEP_GAP_S || level <= 0)
                return -1;
            sinceStep = 0.0;
            Steps++;
            return Math.Min(level, 3) - 1;
        }

        /// <summary>The app was away (the heat meanwhile is not known): the next hot reading starts a new hold.</summary>
        public void Forget()
        {
            hot = false;
            hotFor = 0.0;
        }
    }

    /// <summary>
    /// The phone too hot on LOW, where HeatSteps has no level left to take: SEVERE or worse for HeatSteps.HOT_HOLD_S there, and the match
    /// goes on at FPS pictures a second, from its next break (never in the middle of a fight) until it is left. The rate is the player's
    /// own again then, and the lobby says once why it was slower.
    /// </summary>
    public sealed class HeatCap
    {
        public const int FPS = 30;
        /// <summary>The player's line in the lobby (Unity-only text).</summary>
        public const string NOTE = "THE PHONE WAS HOT - YOUR MATCH RAN AT 30 FPS";

        double hotFor;
        bool hot;                         // the last reading was hot, on LOW

        /// <summary>This match runs at FPS.</summary>
        public bool On { get; private set; }

        /// <summary>One check, `dt` seconds after the last, with the thermal status and the graphics level now and whether a match is on the
        /// screen: true while the cap is due (Begin: as soon as nobody fights).</summary>
        public bool Check(double dt, int thermal, int level, bool match)
        {
            if (On || !match)
                return false;
            if (thermal < HeatSteps.SEVERE || level > 0)
            {
                Forget();
                return false;
            }
            if (hot && dt > 0.0 && !double.IsInfinity(dt))
                hotFor += dt;
            hot = true;                   // (the hold starts with the first hot reading)
            return hotFor >= HeatSteps.HOT_HOLD_S;
        }

        /// <summary>The cap begins.</summary>
        public void Begin() => On = true;

        /// <summary>The match is left: whether it was capped (then the rate goes back and the line is due).</summary>
        public bool Leave()
        {
            bool was = On;
            On = false;
            Forget();
            return was;
        }

        /// <summary>The app was away: the next hot reading starts a new hold.</summary>
        public void Forget()
        {
            hot = false;
            hotFor = 0.0;
        }
    }

    /// <summary>
    /// What this phone could not keep although the account hangs on it, and the one plain line that says so (Unity only:
    /// Tools/ported_from/gap_keep.txt; the Godot game goes on and says nothing): the player's key that is not on the disk
    /// (Cloud.Identity tells it), or the first copy of the old game's files that could not be made, so that this run
    /// writes nothing (App's FileStore tells it). While there is one the game says the line, and nothing that takes coins
    /// or money opens: the server's client shuts BUY, WITHDRAW and the paid rooms with it (ServerApi.FollowStorage). Told
    /// and read on the main thread.
    /// </summary>
    public static class StorageGate
    {
        /// <summary>The key could not be put on the disk: it is tried again every RETRY_S.</summary>
        public const string FULL = "STORAGE IS FULL: FREE SOME SPACE";
        /// <summary>The first copy could not be made: only a start of the game makes it.</summary>
        public const string NOT_COPIED = "NOTHING IS SAVED NOW: FREE SOME SPACE, THEN START THE GAME AGAIN";
        /// <summary>How long a key that could not be kept waits for its next try (seconds).</summary>
        public const double RETRY_S = 5.0;

        static string key = "", copy = "";

        /// <summary>Why the player's key is not kept ("" it is, or none was made yet).</summary>
        public static string Key => key;

        /// <summary>Why the first copy of the old game's files is not there ("" it is).</summary>
        public static string Copy => copy;

        /// <summary>The line ("" nothing is wrong): the copy's first, as with it no key is written either.</summary>
        public static string Why => copy.Length != 0 ? copy : key;

        /// <summary>Whether the line is about the phone's storage (the player's own to put right: DiskWatch says it).</summary>
        public static bool Full => Why == FULL || Why == NOT_COPIED;

        /// <summary>Why changed.</summary>
        public static event Action Changed;

        public static void SetKey(string why) => Set(ref key, why);

        public static void SetCopy(string why) => Set(ref copy, why);

        static void Set(ref string what, string why)
        {
            string before = Why;
            what = why ?? "";
            if (Why != before)
                Changed?.Invoke();
        }

        /// <summary>Tests only: nothing is wrong and nobody listens.</summary>
        public static void ResetForTests()
        {
            Changed = null;
            key = copy = "";
        }
    }

    /// <summary>
    /// The phone's storage full. The Godot game says nothing then, and its saves stay whole (game.gd write_json's .tmp
    /// and .bak, ported in GameState.WriteJson); here the player also reads why nothing is saved: when a save failed,
    /// or the game started or came back, while the space the game may use is under LOW_BYTES, FULL_NOTE, at most once
    /// in GAP_S. While StorageGate has a line about the storage that line shows instead, whatever the phone says of its
    /// space (a write it refused is as bad), and again every MUST_GAP_S.
    /// </summary>
    public sealed class DiskWatch
    {
        public const long LOW_BYTES = 32L * 1024 * 1024;
        public const double GAP_S = 300.0;
        public const double MUST_GAP_S = 30.0;
        /// <summary>The player's line (Unity-only text).</summary>
        public const string FULL_NOTE = "PHONE STORAGE FULL - FREE SOME SPACE SO THE GAME CAN SAVE";

        double last = double.NegativeInfinity;

        /// <summary>The space free now (`freeBytes`; below 0: not known) at `now` seconds: the line to show, or null.</summary>
        public string Check(double now, long freeBytes)
        {
            bool must = StorageGate.Full;
            if (!must && (freeBytes < 0 || freeBytes >= LOW_BYTES))
                return null;
            if (now - last < (must ? MUST_GAP_S : GAP_S))
                return null;
            last = now;
            return must ? StorageGate.Why : FULL_NOTE;
        }
    }

    /// <summary>
    /// Freeing memory when Android asks (onTrimMemory: Unity's Application.lowMemory comes often on a 3 GB phone): the
    /// unused assets are let go and the garbage collected at most once in GAP_S, so the frames that follow a warning
    /// stay smooth.
    /// </summary>
    public sealed class MemoryTrim
    {
        public const double GAP_S = 30.0;

        double last = double.NegativeInfinity;

        /// <summary>A warning at `now` seconds (any clock that only goes forward): true when memory is freed now.</summary>
        public bool Ask(double now)
        {
            if (now - last < GAP_S)
                return false;
            last = now;
            return true;
        }
    }

    /// <summary>The phone's memory, as Android's ActivityManager.getMemoryInfo() tells it (bytes).</summary>
    public readonly struct PhoneMemory
    {
        /// <summary>Less than this many times the limit is short: the phone is about to close apps.</summary>
        public const int NEAR = 2;

        /// <summary>What apps can still get (availMem).</summary>
        public readonly long Free;
        /// <summary>With less free than this the phone takes memory back by closing apps (threshold); 0: not known.</summary>
        public readonly long Limit;
        /// <summary>The phone says itself that it is short (lowMemory).</summary>
        public readonly bool Low;
        /// <summary>What the question cost where it was asked (milliseconds), for the log.</summary>
        public readonly double Ms;

        public PhoneMemory(long free, long limit, bool low, double ms = 0.0)
        {
            Free = free;
            Limit = limit;
            Low = low;
            Ms = ms;
        }

        public bool Short => Low || (Limit > 0 && Free >= 0 && Free < NEAR * Limit);
    }

    /// <summary>
    /// A phone short of memory that says nothing: from Android 14 on a running app gets no warning (onTrimMemory's RUNNING levels are
    /// not sent any more), so Unity's Application.lowMemory stays silent until the phone closes the game. The phone is asked instead,
    /// every CHECK_S, and one that is short counts as a warning: at once, then again after GAP_S at the earliest. While it stays
    /// short, each further one waits twice as long as the one before it (MAX_GAP_S at most): the first let go of what there
    /// was, and every sweep holds a weak phone's picture still for a moment.
    /// </summary>
    public sealed class MemoryWatch
    {
        public const double CHECK_S = 10.0;
        public const double GAP_S = 60.0;
        public const double MAX_GAP_S = 480.0;

        double last = double.NegativeInfinity;      // the last warning, and how long the next one waits
        double wait = GAP_S;
        bool still;                                 // the phone has been short since then

        /// <summary>The phone's answer at `now` seconds (a clock that only goes forward): true when it counts as a warning now.</summary>
        public bool Check(double now, PhoneMemory memory)
        {
            if (!memory.Short)
            {
                wait = GAP_S;
                still = false;
                return false;
            }
            if (now - last < wait)
                return false;
            wait = still ? Math.Min(2.0 * wait, MAX_GAP_S) : GAP_S;
            still = true;
            last = now;
            return true;
        }
    }

    /// <summary>
    /// What the player reads when the network changes in a menu (the matches show their own: lane sp-net's net panel).
    /// The Godot game's words where it has them (lobby_net.gd's "YOU ARE OFFLINE"), but for STILL_WORKS: Not as Godot
    /// (OWNER CHANGE 15 Dec; Tools/ported_from/unity_only.txt).
    /// </summary>
    public static class NetNotes
    {
        /// <summary>server_api.gd UPDATE_OFFLINE as ServerApi.UPDATE_OFFLINE has it, Not as Godot (OWNER CHANGE 15 Dec):
        /// PLAY WITHOUT INTERNET is hidden while LobbyRules.LAN_SHOWN is off, so not Godot's "PRACTICE AND PLAY WITHOUT
        /// INTERNET STILL WORK." but TRAINING, the lobby's own word; Godot's words again once the LAN shows.</summary>
        public const string STILL_WORKS = "TRAINING STILL WORKS.";
        /// <summary>lobby_net.gd _refresh_status (the player's own line while the relay is away).</summary>
        public const string OFFLINE = "YOU ARE OFFLINE";
        public const string NO_INTERNET = OFFLINE + " - " + STILL_WORKS;
        public const string SIGN_IN = "THIS WI-FI NEEDS A SIGN-IN - OPEN THE PHONE'S WI-FI SETTINGS";
        public const string BACK = "BACK ONLINE";

        /// <summary>The line for a change from `before` to `now`, or null when the player need not read one (a switch
        /// between Wi-Fi and mobile data that stays online, a metered or Data Saver change).</summary>
        public static string For(NetSample before, NetSample now)
        {
            if (now.Kind != NetKind.None && now.CaptivePortal && !before.CaptivePortal)
                return SIGN_IN;
            if (before.Online == now.Online)
                return null;
            return now.Online ? BACK : NO_INTERNET;
        }
    }

    /// <summary>
    /// Where and how the player reads the phone's lines (NetNotes, HeatSteps.HOT_NOTE, DiskWatch.FULL_NOTE): in the
    /// login and the lobby only. A line that comes in a match, its loading, the boot or the HUD editor waits for the next
    /// of those, so nothing covers a match's HUD (its score bar, banners and controls fill the top and the middle); so
    /// does a line that comes while the lobby's START loads a match (its match card covers the lobby, the arena comes
    /// next). In the lobby it is one of the lobby's own notices (lobby_net.gd toast: a text and, smaller on the right, a
    /// caption), so it takes its turn with the lobby's other notices and its asks.
    /// </summary>
    public static class PhoneLines
    {
        /// <summary>The scenes where a line shows (the rest keep it for the next of these).</summary>
        public static bool ShowIn(string scene) => scene == SceneNames.Login || scene == SceneNames.Lobby;

        /// <summary>A line may show now in `scene`: one of ShowIn's, and no match loading over it (`matchLoading`: the
        /// lobby's START pressed, its match card up; the lobby's social notices wait then too, SocialEnv.Loading).</summary>
        public static bool ShowIn(string scene, bool matchLoading) => !matchLoading && ShowIn(scene);

        /// <summary>A line as the lobby's notice shows it: the words before its first " - " and, as the caption, the rest
        /// (a line without one: all text, no caption).</summary>
        public static void Split(string line, out string text, out string caption)
        {
            line ??= "";
            int at = line.IndexOf(" - ", StringComparison.Ordinal);
            if (at < 0)
            {
                text = line;
                caption = "";
                return;
            }
            text = line.Substring(0, at);
            caption = line.Substring(at + 3);
        }
    }

    /// <summary>
    /// A retry schedule that waits longer after each failure: FIRST_S, then twice that, up to MAX_S, each with up to
    /// JITTER of itself added (from the caller's random number), so phones that lost the network together do not all
    /// knock at once. A success, or the network coming back, starts it again.
    /// </summary>
    public sealed class Backoff
    {
        public const double FIRST_S = 1.0;
        public const double MAX_S = 30.0;
        public const double JITTER = 0.25;

        public int Failures { get; private set; }

        /// <summary>The wait before the next try, after one more failure; `random01` is 0 to 1 (0: no jitter).</summary>
        public double Fail(double random01 = 0.0)
        {
            double wait = FIRST_S * Math.Pow(2.0, Math.Min(Failures, 30));
            Failures++;
            if (wait > MAX_S)
                wait = MAX_S;
            if (double.IsNaN(random01) || random01 < 0.0)
                random01 = 0.0;
            return wait * (1.0 + JITTER * Math.Min(1.0, random01));
        }

        /// <summary>A success, or the network came back: the next failure waits FIRST_S again.</summary>
        public void Reset() => Failures = 0;
    }
}
