// The data lane's IPlatform (Core's contract): the OS and Android calls the Godot game makes (OS.*, Engine.*,
// DisplayServer.*, Input.vibrate_handheld and guard.gd's and device_restore.gd's Java calls), answered as Godot 4.7.2
// answers them: on a phone as its Android Java code does (org.godotengine.godot GodotIO, Godot, GodotNativeBridge
// and utils.PermissionsUtil, named at each member), in the Editor as its editor binary does on the desktop
// (Goldens/Save/platform.json, make_platform.gd). Platform holds Godot's rules; the calls under them are IOsCalls
// (OsCalls.cs: Unity's API, and JNI on a phone), so the tests give a stand-in for a phone.
// What decides the player's data (PLAN 2.5): UniqueId is the RAW Settings.Secure.ANDROID_ID (the profile signer's key,
// device_restore.gd's keys), never SystemInfo.deviceUniqueIdentifier; Model is Build.MODEL (Unity's deviceModel puts
// the maker in front); a release build is told by its package (BuildInfo.ReleasePackage), as everywhere in the port.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.App
{
    /// What the running app is, as Platform's rules read it (Application and the process).
    public struct PlatformFacts
    {
        public RuntimePlatform Runtime;          // Application.platform
        public bool IsEditor;                    // Application.isEditor
        public bool IsPlaying;                   // Application.isPlaying (the game runs, in the Editor or a build)
        public string PackageId;                 // Application.identifier (the Android package)
        public Architecture ProcessArchitecture; // RuntimeInformation.ProcessArchitecture (IL2CPP: as compiled)
        public bool Is64Bit;                     // IntPtr.Size == 8
    }

    /// The answer of PackageManager.hasSigningCertificate, and the two ways it can fail in Godot's _signature_state.
    public enum SigningAnswer
    {
        No = 0,
        Yes = 1,
        NoAnswer = 2,    // no such method for these arguments (Godot's JavaObject call gives no bool or int)
        JavaError = 3,   // the call threw (Godot's JavaClassWrapper.get_exception() is not null)
    }

    /// How Android answered a permission request (Unity's PermissionCallbacks).
    public enum PermissionAnswer
    {
        Granted = 0,
        Denied = 1,      // also "don't ask again" (Unity calls PermissionDenied when nobody takes that one)
        Dismissed = 2,   // the request was interrupted: Android answered nothing
    }

    /// The calls under Platform: each is one Unity API or one Java call of Godot's Android code. OsCalls makes them;
    /// tests give a stand-in. The Android members are asked only on Android; a Java call that fails throws.
    public interface IOsCalls
    {
        PlatformFacts Facts { get; }

        // ---------------------------------------------------------------- Android (Java)
        /// Build.VERSION.SDK_INT.
        int SdkInt();
        /// GodotIO(): Settings.Secure.getString(getContentResolver(), "android_id"); null when the phone has none.
        string AndroidId();
        /// GodotIO.getModel(): Build.MODEL.
        string BuildModel();
        /// AndroidRuntime.getApplicationContext() is a Java object.
        bool HasContext();
        /// context.getPackageManager() is a Java object.
        bool HasPackageManager();
        /// packageManager.hasSigningCertificate(context.getPackageName(), sha256, CERT_INPUT_SHA256): Android 9+.
        SigningAnswer HasSigningCertificate(byte[] sha256);
        /// context.checkSelfPermission(name) == PERMISSION_GRANTED.
        bool HasPermission(string name);
        /// activity.requestPermissions([name]): `answer` once Android answers, on any thread.
        void RequestPermission(string name, Action<PermissionAnswer> answer);
        /// context.getSystemService("vibrator") is a Vibrator.
        bool HasVibrator();
        /// vibrator.vibrate(VibrationEffect.createOneShot(ms, amplitude)) (Android 8+); a missing VIBRATE permission
        /// throws System.Security.SecurityException.
        void VibrateOneShot(long ms, int amplitude);
        /// vibrator.vibrate(ms) (before Android 8); a missing VIBRATE permission throws SecurityException.
        void VibrateLegacy(long ms);
        /// The display's getRefreshRate(), the rate it runs at now: activity.getWindowManager().getDefaultDisplay(), else
        /// (Android 11+) context.getDisplay(); null when there is no display.
        double? DisplayRefreshRate();
        /// The fastest of the same display's getSupportedRefreshRates() (its rates without another resolution); null when
        /// there is no display or it tells none.
        double? DisplayTopRate();
        /// The height of the app's window in its own pixels (activity.getWindow().getDecorView().getHeight()); 0 while there
        /// is no window. This and the two under it are asked a few times a second while a field is typed in: they allocate
        /// nothing after the first ask, and give 0 where a Java call fails.
        int WindowHeight();
        /// Android 11 and up: how much of the window the phone's keyboard covers from below, in the window's pixels
        /// (getRootWindowInsets().getInsets(WindowInsets.Type.ime()).bottom): 0 while it is closed, and for one that floats.
        int KeyboardInset();
        /// Before Android 11: where the visible part of the window ends (getWindowVisibleDisplayFrame's bottom, in pixels
        /// from the top of the screen): the keyboard's top edge while it is up, a bar's where one is shown.
        int VisibleFrameBottom();
        /// Whether the activity's text input still wants its keyboard (GameActivity's: the games-activity library's
        /// InputConnection.getSoftKeyboardActive()): no more once the app has put it away itself, as Unity's Android part
        /// does for the done key, and for the phone's back where it gets that as a key (it hands the key on first). A
        /// keyboard that goes by itself is still wanted. Null: not known (another activity, or a build that gave the
        /// library's fields other names: R8 needs a keep rule for GameActivity.mSurfaceView and its view's mInputConnection).
        bool? KeyboardWanted();

        // ---------------------------------------------------------------- Unity and the desktop
        /// Linux: /etc/machine-id's first line that is not empty after strip_edges(), "" when it cannot be read.
        string MachineId();
        /// SystemInfo.deviceUniqueIdentifier and SystemInfo.deviceModel (desktops other than Linux).
        string DeviceUniqueIdentifier { get; }
        string DeviceModel { get; }
        /// GUIUtility.systemCopyBuffer.
        string Clipboard { get; set; }
        /// Screen.safeArea (screen pixels, y up from the bottom) and the screen's size.
        Rect SafeArea { get; }
        int ScreenWidth { get; }
        int ScreenHeight { get; }
        /// Screen.currentResolution.refreshRateRatio.value (0 where Unity cannot tell).
        double UnityRefreshRate { get; }
        /// Application.OpenURL.
        void OpenUrl(string url);
        /// Not Godot's (Platform.ShareText): activity.startActivity(Intent.createChooser(an Intent.ACTION_SEND of
        /// type text/plain with EXTRA_TEXT text, title)); throws when a Java call fails. Asked only on Android.
        void ShareText(string text, string title);
    }

    public sealed class Platform : IPlatform, IShareSheet, IScreenRateNow, IKeyboardDoneKey
    {
        /// net_voice.gd MIC_PERMISSION.
        public const string MIC_PERMISSION = "android.permission.RECORD_AUDIO";
        /// What GodotNativeBridge.vibrate asks PermissionsUtil for ("VIBRATE").
        public const string VIBRATE_PERMISSION = "android.permission.VIBRATE";
        /// Input.vibrate_handheld's amplitude -1.0 as GodotNativeBridge.vibrate gets it: VibrationEffect.DEFAULT_AMPLITUDE.
        public const int DEFAULT_AMPLITUDE = -1;
        /// guard.gd CERT_INPUT_SHA256 (android.content.pm.PackageManager.CERT_INPUT_SHA256).
        public const int CERT_INPUT_SHA256 = 1;
        /// DisplayServer.screen_get_refresh_rate() when it cannot tell (Godot's SCREEN_REFRESH_RATE_FALLBACK).
        public const float SCREEN_REFRESH_RATE_FALLBACK = -1.0f;
        /// OS.get_model_name() where the system names none (Godot's OS base answer; its Linux desktop's too).
        public const string GENERIC_MODEL = "GenericDevice";
        /// GodotNativeBridge.vibrate's warning (android.util.Log.w) when the VIBRATE permission is missing.
        public const string NO_VIBRATE_PERMISSION = "SecurityException: VIBRATE permission not found. Make sure it is "
            + "declared in the manifest or enabled in the export preset.";
        /// Android 8 (API 26): VibrationEffect, and PackageManager.canRequestPackageInstalls (device_restore.gd
        /// per_app_ids asks for that method; the platform has it from this level on).
        public const int API_OREO = 26;
        /// Android 9 (API 28): PackageManager.hasSigningCertificate (guard.gd asks for that method).
        public const int API_PIE = 28;
        /// Android 11 (API 30): WindowInsets.Type.ime(), the keyboard's own word.
        public const int API_R = 30;
        /// Before Android 11 the keyboard is what hides at least this much of the window from below: a navigation bar hides
        /// up to 48 dp, a seventh of the lowest screen (320 dp), and a keyboard a third and more.
        public const double KEYBOARD_LEAST = 0.2;

        readonly IOsCalls os;
        readonly ILog log;
        readonly object answersLock = new object();
        readonly List<Action> answers = new List<Action>();   // permission answers for Process (main thread)
        readonly List<Action> delivering = new List<Action>();
        string uniqueId;                                       // read once, as GodotIO reads it at start
        bool vibrateChecked;
        bool vibrateAllowed;

        /// The app's platform: Unity's API, and on a phone the Android calls through JNI.
        public static Platform ForThisApp(ILog log) => new Platform(new OsCalls(), log);

        public Platform(IOsCalls os, ILog log)
        {
            this.os = os ?? throw new ArgumentNullException(nameof(os));
            this.log = log;
        }

        bool OnAndroid => os.Facts.Runtime == RuntimePlatform.Android && !os.Facts.IsEditor;

        // ---------------------------------------------------------------- what the app is

        /// OS.get_name().
        public string OsName => OsNameOf(os.Facts.Runtime);

        /// OS.get_name() for a Unity platform: Godot's names ("Android", "Linux", "Windows", "macOS", "iOS", "Web").
        public static string OsNameOf(RuntimePlatform runtime)
        {
            switch (runtime)
            {
                case RuntimePlatform.Android: return "Android";
                case RuntimePlatform.LinuxEditor:
                case RuntimePlatform.LinuxPlayer: return "Linux";
                case RuntimePlatform.WindowsEditor:
                case RuntimePlatform.WindowsPlayer: return "Windows";
                case RuntimePlatform.OSXEditor:
                case RuntimePlatform.OSXPlayer: return "macOS";
                case RuntimePlatform.IPhonePlayer: return "iOS";
                case RuntimePlatform.WebGLPlayer: return "Web";
                default: return runtime.ToString();
            }
        }

        /// OS.has_feature(tag).
        public bool HasFeature(string tag) => HasFeatureOf(tag, os.Facts);

        /// OS.has_feature(tag) for an app of these facts: the tags Godot 4.7.2 gives the platform, the build and the
        /// processor (OS::has_feature and OS_Android::_check_internal_feature_support); every other tag is false.
        /// The Unity Editor is Godot's editor binary ("editor"; "editor_runtime" while the game runs, "editor_hint"
        /// otherwise); a player build is an export ("template"). A RELEASE build ("template_release", "release") is
        /// the real game's package, com.lonewolf.arena (BuildInfo.IsReleasePackage: Tools/build_apk.sh --release
        /// builds nothing else); every test build (com.lonewolf.arena.unity) is "template_debug" and "debug", as
        /// the Editor is "debug". (guard.gd: a release build without its signer list was altered.) OS::has_feature
        /// (core/os/os.cpp) and OS_Android::_check_internal_feature_support (platform/android/os_android.cpp).
        /// Ported from the Godot Engine, MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md);
        /// Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
        /// (Assets/WolfArena/Licences.txt, "Godot Engine").
        public static bool HasFeatureOf(string tag, PlatformFacts f)
        {
            if (tag == null)
                return false;
            RuntimePlatform p = f.Runtime;
            bool linux = p == RuntimePlatform.LinuxEditor || p == RuntimePlatform.LinuxPlayer;
            bool windows = p == RuntimePlatform.WindowsEditor || p == RuntimePlatform.WindowsPlayer;
            bool macos = p == RuntimePlatform.OSXEditor || p == RuntimePlatform.OSXPlayer;
            bool android = p == RuntimePlatform.Android;
            bool ios = p == RuntimePlatform.IPhonePlayer;
            bool release = !f.IsEditor && BuildInfo.IsReleasePackage(f.PackageId);
            Architecture a = f.ProcessArchitecture;
            switch (tag)
            {
                case "android": return android;
                case "ios": return ios;
                case "mobile": return android || ios;
                case "pc": return linux || windows || macos;
                case "web": return p == RuntimePlatform.WebGLPlayer;
                case "linux":
                case "linuxbsd": return linux;
                case "windows": return windows;
                case "macos": return macos;
                case "editor": return f.IsEditor;
                case "editor_hint": return f.IsEditor && !f.IsPlaying;
                case "editor_runtime": return f.IsEditor && f.IsPlaying;
                case "template": return !f.IsEditor;
                case "template_release":
                case "release": return release;
                case "template_debug": return !f.IsEditor && !release;
                case "debug": return !release;
                case "64": return f.Is64Bit;
                case "32": return !f.Is64Bit;
                case "x86_64": return a == Architecture.X64;
                case "x86_32": return a == Architecture.X86;
                case "x86": return a == Architecture.X64 || a == Architecture.X86;
                case "arm64": return a == Architecture.Arm64;
                case "arm32": return a == Architecture.Arm;
                case "arm": return a == Architecture.Arm64 || a == Architecture.Arm;
                case "armv7a":
                case "armv7": return a == Architecture.Arm;            // IL2CPP's 32-bit ARM is ARMv7-A
                case "arm64-v8a": return android && a == Architecture.Arm64;
                case "armeabi-v7a":
                case "armeabi": return android && a == Architecture.Arm;
                case "threads": return true;
                case "single": return true;
                default: return false;   // "nothreads", "double", other processors and systems, the texture formats
            }
        }

        /// Engine.get_architecture_name(): what the game's code was compiled for ("arm64", "arm32", "x86_64", "x86_32";
        /// device_restore.gd looks_emulated).
        public string ArchitectureName => ArchitectureNameOf(os.Facts.ProcessArchitecture);

        public static string ArchitectureNameOf(Architecture a)
        {
            switch (a)
            {
                case Architecture.Arm64: return "arm64";
                case Architecture.Arm: return "arm32";
                case Architecture.X64: return "x86_64";
                case Architecture.X86: return "x86_32";
                default: return "unknown";
            }
        }

        // ---------------------------------------------------------------- the device

        /// OS.get_unique_id(). On Android the RAW Settings.Secure.ANDROID_ID, read once (GodotIO reads it when the app
        /// starts; none or a failed read: ""); OS_Android hands it over as it is: no trimming, no case change (the
        /// profile signer's key and device_restore.gd's keys depend on it). On a Linux desktop /etc/machine-id's id, as
        /// Godot's linuxbsd. Elsewhere Unity's deviceUniqueIdentifier (not Godot's id there; no player data lives on
        /// those desktops).
        public string UniqueId
        {
            get
            {
                if (uniqueId != null)
                    return uniqueId;
                string id;
                try
                {
                    if (OnAndroid)
                        id = os.AndroidId();
                    else if (OsName == "Linux")
                        id = os.MachineId();
                    else
                        id = os.DeviceUniqueIdentifier;
                }
                catch (Exception)
                {
                    id = null;
                }
                uniqueId = id ?? "";
                return uniqueId;
            }
        }

        /// OS.get_model_name(): on Android Build.MODEL ("GenericDevice" when it is empty, Godot's OS base answer); on a
        /// Linux desktop "GenericDevice", as Godot's; elsewhere Unity's deviceModel.
        public string Model
        {
            get
            {
                string model = null;
                try
                {
                    if (OnAndroid)
                        model = os.BuildModel();
                    else if (OsName != "Linux")
                        model = os.DeviceModel;
                }
                catch (Exception)
                {
                    model = null;
                }
                return string.IsNullOrEmpty(model) ? GENERIC_MODEL : model;
            }
        }

        /// device_restore.gd per_app_ids(): whether the phone gives each app signer its own id: Android 8 (API 26) or
        /// newer, told by a method that came with it (PackageManager.canRequestPackageInstalls; the platform has it
        /// exactly from API 26). False off Android, and when the context or the package manager is not there.
        public bool PerAppIds()
        {
            if (!OnAndroid)
                return false;    // (no AndroidRuntime singleton)
            try
            {
                if (!os.HasContext())
                    return false;
                return os.HasPackageManager() && os.SdkInt() >= API_OREO;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// guard.gd _signature_state()'s Android part, for the listed certificates (32-byte SHA-256s; Guard checks the
        /// list and the OS first): "ok" when the package manager confirms one of them (also an older key of a rotated
        /// signing lineage), "mismatch" when it confirms none, else "unknown (<why>)" with Godot's words. Godot asks
        /// whether the package manager has hasSigningCertificate (Android 9, API 28); this asks the API level.
        public string SigningCheck(IList<byte[]> acceptedCertSha256)
        {
            // The installed APK can't be read directly: Godot only opens files in the app's own storage.
            if (!OnAndroid)
                return "unknown (no android runtime)";
            try
            {
                if (!os.HasContext())
                    return "unknown (no context)";
                if (!os.HasPackageManager() || os.SdkInt() < API_PIE)
                    return "unknown (android < 9)";
            }
            catch (Exception)
            {
                return "unknown (java error)";
            }
            if (acceptedCertSha256 != null)
            {
                foreach (byte[] digest in acceptedCertSha256)
                {
                    SigningAnswer signed;
                    try
                    {
                        signed = os.HasSigningCertificate(digest);
                    }
                    catch (Exception)
                    {
                        signed = SigningAnswer.JavaError;
                    }
                    if (signed == SigningAnswer.NoAnswer)
                        return "unknown (no answer)";
                    if (signed == SigningAnswer.JavaError)
                        return "unknown (java error)";
                    if (signed == SigningAnswer.Yes)
                        return "ok";
                }
            }
            return "mismatch";
        }

        /// Input.vibrate_handheld(ms) (amplitude -1.0: the phone's default strength). GodotNativeBridge.vibrate: only
        /// when ms > 0 and the VIBRATE permission is granted (a permission granted at install: asked once per run);
        /// VibrationEffect.createOneShot(ms, DEFAULT_AMPLITUDE) from Android 8, vibrate(ms) before; no vibrator: nothing;
        /// a missing permission: Godot's warning. Godot's desktops do nothing. Allocates nothing (called per shot).
        public void Vibrate(int ms)
        {
            if (!OnAndroid || ms <= 0)
                return;
            try
            {
                if (!vibrateChecked)
                {
                    vibrateAllowed = os.HasPermission(VIBRATE_PERMISSION);
                    vibrateChecked = true;
                }
                if (!vibrateAllowed || !os.HasVibrator())
                    return;
                if (os.SdkInt() >= API_OREO)
                    os.VibrateOneShot(ms, DEFAULT_AMPLITUDE);
                else
                    os.VibrateLegacy(ms);
            }
            catch (System.Security.SecurityException)
            {
                log?.Warn(NO_VIBRATE_PERMISSION);
            }
            catch (Exception e)
            {
                log?.Warn("[Platform] vibrate failed: " + e.GetType().Name);
            }
        }

        // ---------------------------------------------------------------- the screen

        /// DisplayServer.virtual_keyboard_get_height(): the on-screen keyboard's height in window (screen) pixels, 0
        /// while it is down or floats; Godot's desktops have none: 0. Android is asked (WindowInsets, before Android 11 the
        /// visible display frame), as Godot's Java code does: Unity's TouchScreenKeyboard.area is always empty on Android
        /// (Unity's own code answers four zeros there, with either activity). The window's pixels are the screen's
        /// (the camera's cutout and the bars' room belong to it: androidRenderOutsideSafeArea, full screen); where the game
        /// draws its picture in fewer, the height is given in the picture's (Screen.height), as bar_top compares the two.
        public int VirtualKeyboardHeight
        {
            get
            {
                if (!OnAndroid)
                    return 0;
                try
                {
                    int window = os.WindowHeight();
                    int covered = window > 0 ? KeyboardOver(window) : 0;
                    return covered <= 0 ? 0
                        : (int)((Math.Min(covered, window) * (long)os.ScreenHeight + window / 2) / window);
                }
                catch (Exception)
                {
                    return 0;
                }
            }
        }

        /// Not Godot's (IKeyboardDoneKey). With GameActivity, this app's Android entry, TouchScreenKeyboard.status is Done
        /// whatever closed the keyboard (its glue only tells that it is no longer to be seen), so its text input is asked.
        /// (It says the same of the phone's back that came as a key: KeyboardLift tells that one by the key.)
        public bool KeyboardDoneKey
        {
            get
            {
                if (!OnAndroid)
                    return true;
                try
                {
                    return os.KeyboardWanted() == false;    // (not known: nothing is submitted for the player)
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        /// How many of the window's `window` pixels the keyboard covers from below.
        int KeyboardOver(int window)
        {
            if (os.SdkInt() >= API_R)
                return os.KeyboardInset();
            int visible = os.VisibleFrameBottom();
            int covered = visible > 0 ? window - visible : 0;
            return covered < window * KEYBOARD_LEAST ? 0 : covered;
        }

        /// DisplayServer.screen_get_refresh_rate(), for the frame rates the settings offer. DIFFERENT FROM GODOT on a phone,
        /// whose GodotIO.getScreenRefreshRate is the rate of now (ScreenRateNow): Godot's game asks the screen for nothing,
        /// so there that is the screen's own. Here Android's frame pacing asks for a screen that fits the game's frame rate:
        /// at 60 FPS a 120 Hz phone goes to 60 Hz, and the settings would offer no 90 and 120 any more. So it is the fastest
        /// rate the display has (or the one of now, where it tells no others).
        public float ScreenRefreshRate
        {
            get
            {
                float now = ScreenRateNow;
                if (!OnAndroid)
                    return now;
                double top;
                try
                {
                    top = os.DisplayTopRate() ?? SCREEN_REFRESH_RATE_FALLBACK;
                }
                catch (Exception)
                {
                    top = SCREEN_REFRESH_RATE_FALLBACK;
                }
                return Math.Max(Rate(top), now);
            }
        }

        /// The rate the screen runs at now. On a phone GodotIO.getScreenRefreshRate: the display's getRefreshRate()
        /// (SCREEN_REFRESH_RATE_FALLBACK, -1, when there is no display or the call fails); on a desktop the screen's rate
        /// (-1 when Unity cannot tell, as Godot where its display server cannot).
        public float ScreenRateNow
        {
            get
            {
                double hz;
                try
                {
                    hz = OnAndroid ? os.DisplayRefreshRate() ?? SCREEN_REFRESH_RATE_FALLBACK : os.UnityRefreshRate;
                }
                catch (Exception)
                {
                    hz = SCREEN_REFRESH_RATE_FALLBACK;
                }
                return Rate(hz);
            }
        }

        static float Rate(double hz) =>
            hz > 0.0 && !double.IsNaN(hz) && !double.IsInfinity(hz) ? (float)hz : SCREEN_REFRESH_RATE_FALLBACK;

        /// DisplayServer.get_display_safe_area() as insets: left, top, right, bottom in screen pixels (the sides a
        /// camera cutout covers; ui.gd safe_margins). GodotIO.getDisplaySafeArea in immersive mode (export_presets.cfg
        /// screen/immersive_mode) takes the display cutout's insets; Unity's Screen.safeArea is the screen without
        /// them, in the pixels of Screen.width and Screen.height. A new array each time.
        public float[] SafeAreaInsets
        {
            get
            {
                Rect safe = os.SafeArea;
                int w = os.ScreenWidth;
                int h = os.ScreenHeight;
                if (w <= 0 || h <= 0 || safe.width <= 0f || safe.height <= 0f)
                    return new float[4];
                return new[]
                {
                    Mathf.Max(0f, safe.xMin),
                    Mathf.Max(0f, h - safe.yMax),
                    Mathf.Max(0f, w - safe.xMax),
                    Mathf.Max(0f, safe.yMin),
                };
            }
        }

        // ---------------------------------------------------------------- clipboard and links

        /// DisplayServer.clipboard_get(): the clipboard's text ("" when it holds none; Godot.getClipboard: the first
        /// item's text). Unity's systemCopyBuffer reads Android's clipboard on the right thread.
        public string ClipboardGet()
        {
            try
            {
                return os.Clipboard ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        /// DisplayServer.clipboard_set(text) (Godot.setClipboard: a plain-text clip; null as "").
        public void ClipboardSet(string text)
        {
            try
            {
                os.Clipboard = text ?? "";
            }
            catch (Exception e)
            {
                log?.Warn("[Platform] clipboard_set failed: " + e.GetType().Name);
            }
        }

        /// OS.shell_open(url) (lobby_coins.gd: the update page): GodotIO.openURI opens a link with an ACTION_VIEW intent,
        /// as Unity's OpenURL does on a phone; the desktop's browser elsewhere. (Godot's local-file branch, a path or a
        /// file:// link shared through a FileProvider, is not ported: the game opens no file.) The link is never
        /// logged: a link can carry an account's or an order's numbers.
        public void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
                return;
            try
            {
                os.OpenUrl(url);
            }
            catch (Exception e)
            {
                log?.Warn("[Platform] unable to open a link: " + e.GetType().Name);
            }
        }

        /// IShareSheet (not in the Godot game: NOTES 11.05): Android's share sheet with the text, as a plain-text
        /// Intent.ACTION_SEND through Intent.createChooser(title); false off Android, for an empty text or when the
        /// call fails (logged without the text: an invite carries a room's password).
        public bool ShareText(string text, string title)
        {
            if (!OnAndroid || string.IsNullOrEmpty(text))
                return false;
            try
            {
                os.ShareText(text, title ?? "");
                return true;
            }
            catch (Exception e)
            {
                log?.Warn("[Platform] unable to open the share sheet: " + e.GetType().Name);
                return false;
            }
        }

        // ---------------------------------------------------------------- the microphone

        /// MIC_PERMISSION in OS.get_granted_permissions(): checkSelfPermission(RECORD_AUDIO) on Android; Godot's desktops
        /// list no permissions: false (net_voice.gd does not ask there).
        public bool MicGranted
        {
            get
            {
                if (!OnAndroid)
                    return false;
                try
                {
                    return os.HasPermission(MIC_PERMISSION);
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        /// OS.request_permission(MIC_PERMISSION) and the tree's on_request_permissions_result for it, as one callback:
        /// done(true) at once, before this returns, when the permission is there (request_permission's true; also on
        /// Godot's desktops, which ask nothing). Otherwise Android's question shows (request_permission's false) and
        /// done(granted) comes later from Process, on the main thread, once Android answers (Godot emits the result in
        /// its main loop). A refusal, also "don't ask again", is done(false); a question Android interrupted gives no
        /// answer, as in Godot (net_voice.gd asks again after 30 s).
        public void RequestMic(Action<bool> done)
        {
            if (!OnAndroid)
            {
                done?.Invoke(true);
                return;
            }
            bool granted;
            try
            {
                granted = os.HasPermission(MIC_PERMISSION);
            }
            catch (Exception)
            {
                granted = false;
            }
            if (granted)
            {
                done?.Invoke(true);
                return;
            }
            try
            {
                os.RequestPermission(MIC_PERMISSION, answer =>
                {
                    if (answer == PermissionAnswer.Dismissed || done == null)
                        return;
                    bool yes = answer == PermissionAnswer.Granted;
                    lock (answersLock)
                        answers.Add(() => done(yes));
                });
            }
            catch (Exception e)
            {
                log?.Warn("[Platform] the microphone permission could not be asked for: " + e.GetType().Name);
            }
        }

        /// The frame loop's step (App's Pump, from RegisterPlatform): hands Android's permission answers to their
        /// callbacks on the main thread, each on its own (one that throws is logged and the others still get theirs, as
        /// a signal's other handlers do in Godot). Allocates nothing while there is no answer.
        public void Process(double delta)
        {
            lock (answersLock)
            {
                if (answers.Count == 0)
                    return;
                delivering.AddRange(answers);
                answers.Clear();
            }
            for (int i = 0; i < delivering.Count; i++)
            {
                try
                {
                    delivering[i]();
                }
                catch (Exception e)
                {
                    log?.Error("[Platform] a permission answer's handler failed: " + e);
                }
            }
            delivering.Clear();
        }
    }
}
