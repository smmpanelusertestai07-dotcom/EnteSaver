// The mobile lane (sp-mobile): Assets/WolfArena/Scripts/Core/Mobile/PhoneLife.cs. Engine-free. What the phone tells the
// game about the app's life, as one clean stream every part of the game can listen to (Services: IPhoneLife): the app
// sent to the background and back (with how long it was away, on a clock that counts the phone's sleep and never jumps
// with a changed wall clock), the focus, the network, a phone call, the audio route (a headset in or out), the phone's
// heat and its memory running low. The engine half (App/Mobile/PhoneHost.cs) feeds it from Unity's messages and
// Android's services; this half keeps each event once: Unity can say "resumed" at start, "paused" twice (onPause, then
// onStop), or the same focus twice, and a listener that reconnects or reloads on each one would do it twice.
// The online match's reconnect and rejoin are lane sp-net's: it listens here (WentAway, CameBack, NetChanged).
// Tests: Tests/Core/Mobile/PhoneLifeTests.cs.
using System;

namespace WolfArena.Core
{
    /// <summary>How long the app was in the background, as the phone's clocks tell it.</summary>
    public struct PhoneAway
    {
        /// <summary>The best answer, in ms: the clock since boot where the phone has one (Android's
        /// SystemClock.elapsedRealtime: counts deep sleep, never jumps), else the wall clock when it moved forward
        /// by a believable amount, else the game's monotonic clock (which stands still while the phone sleeps).</summary>
        public long Ms;
        /// <summary>The game's monotonic clock (IClock.TicksMs) across the stay.</summary>
        public long MonotonicMs;
        /// <summary>The wall clock (IClock.UnixMs) across the stay: a changed clock or time zone shows here, so it is
        /// never trusted alone (the server's time decides rewards and timers).</summary>
        public long WallMs;
        /// <summary>The clock since boot across the stay (-1 where the phone has none).</summary>
        public long SinceBootMs;
    }

    /// <summary>
    /// The phone's network as the game sees it. Kind: Unity's Application.internetReachability (none, mobile data,
    /// Wi-Fi or a local network). The rest from Android's ConnectivityManager where it answers (as "nothing wrong"
    /// where it does not): Android saw the network reach the internet (VALIDATED: for the logs and the online code;
    /// some networks block Android's own check and still reach the game's server, so it never makes the game say
    /// "offline" alone), a sign-in page holds it (CAPTIVE_PORTAL), it is metered, and Android's Data Saver limits
    /// this app's data in the background.
    /// </summary>
    public struct NetSample : IEquatable<NetSample>
    {
        public NetKind Kind;
        public bool Validated;
        public bool CaptivePortal;
        public bool Metered;
        public bool DataSaver;

        /// <summary>The internet may be reached: a network is up and no sign-in page holds it (the game's own calls
        /// tell the rest).</summary>
        public bool Online => Kind != NetKind.None && !CaptivePortal;

        /// <summary>A network up and, as far as the phone tells, fine.</summary>
        public static NetSample Up(NetKind kind) => new NetSample { Kind = kind, Validated = true };

        public static readonly NetSample Offline = new NetSample { Kind = NetKind.None };

        public bool Equals(NetSample o) => Kind == o.Kind && Validated == o.Validated && CaptivePortal == o.CaptivePortal
            && Metered == o.Metered && DataSaver == o.DataSaver;

        public override bool Equals(object obj) => obj is NetSample o && Equals(o);

        public override int GetHashCode() => (int)Kind | (Validated ? 4 : 0) | (CaptivePortal ? 8 : 0) | (Metered ? 16 : 0)
            | (DataSaver ? 32 : 0);

        /// <summary>One word each, for the log: "wifi validated", "mobile metered data-saver", "none".</summary>
        public override string ToString()
        {
            string s = Kind == NetKind.Wifi ? "wifi" : Kind == NetKind.Mobile ? "mobile" : "none";
            if (Kind == NetKind.None)
                return s;
            return s + (Validated ? " validated" : " not-validated") + (CaptivePortal ? " captive-portal" : "")
                + (Metered ? " metered" : "") + (DataSaver ? " data-saver" : "");
        }
    }

    /// <summary>Unity's NetworkReachability, by what it means for the player.</summary>
    public enum NetKind
    {
        None = 0,      // NotReachable: airplane mode, no signal, Wi-Fi and data off
        Mobile = 1,    // ReachableViaCarrierDataNetwork
        Wifi = 2,      // ReachableViaLocalAreaNetwork (Wi-Fi, Ethernet)
    }

    /// <summary>
    /// The app's life on the phone, each event once (see the file's head). Registered by App's RegisterMobile; parts of
    /// the game subscribe and never call the inputs.
    /// </summary>
    public interface IPhoneLife
    {
        /// <summary>The app is in the background (Unity's OnApplicationPause(true); Godot's APPLICATION_PAUSED).</summary>
        bool Paused { get; }
        /// <summary>The app's window has the focus (the notification shade, a system dialog, a call's screen take it).</summary>
        bool Focused { get; }
        /// <summary>How many times the app came back from the background in this run.</summary>
        int Resumes { get; }
        /// <summary>The last stay in the background (zero before the first).</summary>
        PhoneAway LastAway { get; }
        /// <summary>The network now (NetSample.Up(Wifi) until the phone said otherwise).</summary>
        NetSample Net { get; }
        /// <summary>A phone call rings or is on (Android's audio mode: RINGTONE or IN_CALL).</summary>
        bool InCall { get; }
        /// <summary>Android's thermal status (PowerManager: 0 none, 1 light, 2 moderate, 3 severe, 4 critical,
        /// 5 emergency, 6 shutdown); 0 where the phone does not tell (before Android 10).</summary>
        int Thermal { get; }

        event Action WentAway;
        event Action<PhoneAway> CameBack;
        event Action<bool> FocusChanged;
        /// <summary>The network changed: (before, now).</summary>
        event Action<NetSample, NetSample> NetChanged;
        event Action<bool> CallChanged;
        /// <summary>The audio output or input changed (a wired or Bluetooth headset came or went): sounds that should
        /// play are started again and a running microphone is opened again.</summary>
        event Action AudioRouteChanged;
        /// <summary>The thermal status changed: (before, now).</summary>
        event Action<int, int> ThermalChanged;
        /// <summary>Android asked the app to free memory (onTrimMemory, onLowMemory: Unity's Application.lowMemory).</summary>
        event Action LowMemory;
    }

    /// <summary>
    /// What a page says while no answer comes. NO INTERNET is true only when the phone itself has no network; with one it is our
    /// server that does not answer, and the player need not look for a fault at home (nor write to SUPPORT about it).
    /// </summary>
    public static class NoAnswer
    {
        public const string NO_INTERNET = "NO INTERNET";
        public const string NO_SERVER = "SERVER NOT REACHABLE";

        /// <summary>A line that begins with NO INTERNET, as this phone knows it; any other line, and a phone that does not tell,
        /// as it is.</summary>
        public static string Line(string line) =>
            line != null && line.StartsWith(NO_INTERNET, StringComparison.Ordinal) && Services.TryGet(out IPhoneLife phone) && phone.Net.Online
                ? NO_SERVER + line.Substring(NO_INTERNET.Length) : line;
    }

    /// <summary>
    /// What a part of the game may ask of the phone (Services: IPhoneControls, registered by App's RegisterMobile; the
    /// engine half is App/Mobile/PhoneHost.cs).
    /// </summary>
    public interface IPhoneControls
    {
        /// <summary>
        /// Keeps the screen on while `who` holds it (a menu that waits for others without a touch: a search, a room's
        /// countdown), whatever ScreenAwake says; KeepScreenOn(who, false) lets go. The same `who` holds once.
        /// </summary>
        void KeepScreenOn(object who, bool on);

        /// <summary>
        /// Opens the game's page in the phone's settings (Android's App info: its permissions, its storage), where
        /// the player allows the microphone after "Don't ask again". False where it could not open (the Editor).
        /// </summary>
        bool OpenAppSettings();

        /// <summary>
        /// Android 6+: the system would show its question for the permission again and suggests a word first
        /// (shouldShowRequestPermissionRationale). After a refusal, false means "Don't ask again" (or Android 11's
        /// second refusal): only the phone's settings can allow it now (OpenAppSettings). False off Android.
        /// </summary>
        bool ShouldExplain(string permission);
    }

    /// <summary>
    /// IPhoneLife's state: the engine half calls the inputs (SetPaused, SetFocused, SetNet, SetCall, SetThermal,
    /// AudioRoute, MemoryLow) with what the phone said; each event fires once per real change, and a listener that
    /// throws is logged while the others still hear it.
    /// </summary>
    public sealed class PhoneLife : IPhoneLife
    {
        /// <summary>A wall clock that moved more than this across a stay was changed meanwhile (or the stay was days).</summary>
        public const long WALL_MAX_MS = 7L * 24 * 3600 * 1000;

        readonly IClock clock;
        readonly Func<long> sinceBootMs;
        readonly ILog log;
        long pausedTicksMs;
        long pausedUnixMs;
        long pausedBootMs = -1;

        /// <param name="clock">The game's clocks (IClock: monotonic ticks and the wall clock).</param>
        /// <param name="sinceBootMs">The phone's clock since boot in ms (Android's elapsedRealtime), or null; a call that
        /// throws or answers below 0 counts as none.</param>
        /// <param name="log">For the listeners that throw (and nothing else).</param>
        public PhoneLife(IClock clock, Func<long> sinceBootMs = null, ILog log = null)
        {
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.sinceBootMs = sinceBootMs;
            this.log = log;
        }

        public bool Paused { get; private set; }
        public bool Focused { get; private set; } = true;
        public int Resumes { get; private set; }
        public PhoneAway LastAway { get; private set; }
        public NetSample Net { get; private set; } = NetSample.Up(NetKind.Wifi);
        public bool InCall { get; private set; }
        public int Thermal { get; private set; }

        public event Action WentAway;
        public event Action<PhoneAway> CameBack;
        public event Action<bool> FocusChanged;
        public event Action<NetSample, NetSample> NetChanged;
        public event Action<bool> CallChanged;
        public event Action AudioRouteChanged;
        public event Action<int, int> ThermalChanged;
        public event Action LowMemory;

        /// <summary>Unity's OnApplicationPause. The first "resumed" of a run (Unity sends one as the app starts), a
        /// second "paused" (onPause, then onStop) and a second "resumed" change nothing. True when it was a change.</summary>
        public bool SetPaused(bool paused)
        {
            if (paused == Paused)
                return false;
            Paused = paused;
            if (paused)
            {
                pausedTicksMs = clock.TicksMs;
                pausedUnixMs = clock.UnixMs;
                pausedBootMs = BootMs();
                Raise(WentAway, "WentAway");
                return true;
            }
            LastAway = Away(clock.TicksMs - pausedTicksMs, clock.UnixMs - pausedUnixMs, pausedBootMs, BootMs());
            Resumes++;
            var back = CameBack;
            if (back != null)
            {
                foreach (Action<PhoneAway> listener in back.GetInvocationList())
                {
                    try
                    {
                        listener(LastAway);
                    }
                    catch (Exception e)
                    {
                        log?.Error("[Phone] a CameBack listener failed: " + e);
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// The time away from what the clocks moved by: the clock since boot where both reads have it (it counts the
        /// phone's sleep and never jumps), else the wall clock when it moved forward by less than WALL_MAX_MS and by
        /// no less than the monotonic clock (a clock set back, or forward by days, is not believed), else the
        /// monotonic clock (never below 0).
        /// </summary>
        public static PhoneAway Away(long monotonicMs, long wallMs, long bootBeforeMs, long bootNowMs)
        {
            var away = new PhoneAway
            {
                MonotonicMs = Math.Max(0L, monotonicMs),
                WallMs = wallMs,
                SinceBootMs = bootBeforeMs >= 0 && bootNowMs >= bootBeforeMs ? bootNowMs - bootBeforeMs : -1,
            };
            if (away.SinceBootMs >= 0)
                away.Ms = away.SinceBootMs;
            else if (wallMs >= away.MonotonicMs && wallMs < WALL_MAX_MS)
                away.Ms = wallMs;
            else
                away.Ms = away.MonotonicMs;
            return away;
        }

        /// <summary>Unity's OnApplicationFocus; the same focus twice changes nothing. True when it was a change.</summary>
        public bool SetFocused(bool focused)
        {
            if (focused == Focused)
                return false;
            Focused = focused;
            var changed = FocusChanged;
            if (changed != null)
            {
                foreach (Action<bool> listener in changed.GetInvocationList())
                {
                    try
                    {
                        listener(focused);
                    }
                    catch (Exception e)
                    {
                        log?.Error("[Phone] a FocusChanged listener failed: " + e);
                    }
                }
            }
            return true;
        }

        /// <summary>A new reading of the network; NetChanged fires when it differs from the last. True when it did.</summary>
        public bool SetNet(NetSample now)
        {
            NetSample before = Net;
            if (before.Equals(now))
                return false;
            Net = now;
            var changed = NetChanged;
            if (changed != null)
            {
                foreach (Action<NetSample, NetSample> listener in changed.GetInvocationList())
                {
                    try
                    {
                        listener(before, now);
                    }
                    catch (Exception e)
                    {
                        log?.Error("[Phone] a NetChanged listener failed: " + e);
                    }
                }
            }
            return true;
        }

        /// <summary>A phone call rings or is on (true) or is over (false). True when it was a change.</summary>
        public bool SetCall(bool inCall)
        {
            if (inCall == InCall)
                return false;
            InCall = inCall;
            var changed = CallChanged;
            if (changed != null)
            {
                foreach (Action<bool> listener in changed.GetInvocationList())
                {
                    try
                    {
                        listener(inCall);
                    }
                    catch (Exception e)
                    {
                        log?.Error("[Phone] a CallChanged listener failed: " + e);
                    }
                }
            }
            return true;
        }

        /// <summary>A new thermal status (clamped to 0..6). True when it was a change.</summary>
        public bool SetThermal(int status)
        {
            status = Math.Max(0, Math.Min(6, status));
            int before = Thermal;
            if (status == before)
                return false;
            Thermal = status;
            var changed = ThermalChanged;
            if (changed != null)
            {
                foreach (Action<int, int> listener in changed.GetInvocationList())
                {
                    try
                    {
                        listener(before, status);
                    }
                    catch (Exception e)
                    {
                        log?.Error("[Phone] a ThermalChanged listener failed: " + e);
                    }
                }
            }
            return true;
        }

        /// <summary>The audio output or input changed (Unity's AudioSettings.OnAudioConfigurationChanged with a new
        /// device).</summary>
        public void AudioRoute() => Raise(AudioRouteChanged, "AudioRouteChanged");

        /// <summary>Android asked for memory (Unity's Application.lowMemory).</summary>
        public void MemoryLow() => Raise(LowMemory, "LowMemory");

        void Raise(Action action, string what)
        {
            if (action == null)
                return;
            foreach (Action listener in action.GetInvocationList())
            {
                try
                {
                    listener();
                }
                catch (Exception e)
                {
                    log?.Error("[Phone] a " + what + " listener failed: " + e);
                }
            }
        }

        long BootMs()
        {
            if (sinceBootMs == null)
                return -1;
            try
            {
                long ms = sinceBootMs();
                return ms >= 0 ? ms : -1;
            }
            catch (Exception)
            {
                return -1;
            }
        }
    }
}
