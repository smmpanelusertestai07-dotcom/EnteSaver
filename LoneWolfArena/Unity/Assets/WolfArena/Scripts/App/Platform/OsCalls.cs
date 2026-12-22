// The data lane's IOsCalls: what Platform asks the system. Unity's API everywhere; on a phone also the Java calls of
// Godot 4.7.2's Android code, made through JNI the same way (each member names Godot's). The vibrator and the window with
// the phone's keyboard on it are called through raw JNI with their method ids found once, so a buzz per shot and a field
// that is typed in allocate nothing; the rest is asked rarely.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Scripting;
using WolfArena.Server;
#if UNITY_ANDROID && !UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine.Android;
#endif

namespace WolfArena.App
{
    public sealed class OsCalls : IOsCalls
    {
        public const string MACHINE_ID = "/etc/machine-id";

        readonly PlatformFacts facts;
        readonly int mainThread;
        volatile bool playing;

        /// Reads what the app is (Application, the process): on the main thread, as RegisterPlatform makes it.
        public OsCalls()
        {
            mainThread = Thread.CurrentThread.ManagedThreadId;
            playing = Application.isPlaying;
            facts = new PlatformFacts
            {
                Runtime = Application.platform,
                IsEditor = Application.isEditor,
                IsPlaying = playing,
                PackageId = Application.identifier,
                ProcessArchitecture = RuntimeInformation.ProcessArchitecture,
                Is64Bit = IntPtr.Size == 8,
            };
        }

        /// Any thread may ask (OS.has_feature is asked from everywhere). Only the Editor starts and stops the game, and
        /// Unity answers Application.isPlaying on the main thread only: elsewhere the main thread's last answer stands.
        public PlatformFacts Facts
        {
            get
            {
                PlatformFacts f = facts;
                if (f.IsEditor)
                {
                    if (Thread.CurrentThread.ManagedThreadId == mainThread)
                        playing = Application.isPlaying;
                    f.IsPlaying = playing;
                }
                return f;
            }
        }

        // ---------------------------------------------------------------- Unity and the desktop

        /// OS_LinuxBSD::get_unique_id: the first line of /etc/machine-id that is not empty after strip_edges()
        /// (platform/linuxbsd/os_linuxbsd.cpp). Ported from the Godot Engine, MIT: Copyright (c) 2014-present Godot
        /// Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice
        /// ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
        public string MachineId()
        {
            try
            {
                if (!File.Exists(MACHINE_ID))
                    return "";
                foreach (string line in File.ReadAllText(MACHINE_ID, new UTF8Encoding(false)).Split('\n'))
                {
                    string id = StripEdges(line);
                    if (id.Length > 0)
                        return id;
                }
            }
            catch (Exception)
            {
                // (Godot's id stays empty when the file does not open)
            }
            return "";
        }

        /// Godot's String.strip_edges(): every character up to the space off both ends.
        public static string StripEdges(string s)
        {
            int start = 0;
            int end = s.Length;
            while (start < end && s[start] <= ' ')
                start++;
            while (end > start && s[end - 1] <= ' ')
                end--;
            return s.Substring(start, end - start);
        }

        public string DeviceUniqueIdentifier => SystemInfo.deviceUniqueIdentifier;
        public string DeviceModel => SystemInfo.deviceModel;

        public string Clipboard
        {
            get => GUIUtility.systemCopyBuffer;
            set => GUIUtility.systemCopyBuffer = value;
        }

        public Rect SafeArea => Screen.safeArea;
        public int ScreenWidth => Screen.width;
        public int ScreenHeight => Screen.height;
        public double UnityRefreshRate => Screen.currentResolution.refreshRateRatio.value;
        public void OpenUrl(string url)
        {
            if (ServerConfig.MayOpenPage)        // (a test-world build opens no page: TestWorldBuild)
                Application.OpenURL(url);
        }

        /// The share sheet (IOsCalls.ShareText): Unity's activity starts Android's chooser for a plain-text
        /// Intent.ACTION_SEND. Off a phone there is none (Platform asks only on Android).
        public void ShareText(string text, string title)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var intents = new AndroidJavaClass("android.content.Intent"))
            using (var send = new AndroidJavaObject("android.content.Intent", intents.GetStatic<string>("ACTION_SEND")))
            {
                send.Call<AndroidJavaObject>("setType", "text/plain")?.Dispose();
                send.Call<AndroidJavaObject>("putExtra", intents.GetStatic<string>("EXTRA_TEXT"), text)?.Dispose();
                using (AndroidJavaObject chooser = intents.CallStatic<AndroidJavaObject>("createChooser", send, title))
                    AndroidApplication.currentActivity.Call("startActivity", chooser);   // Unity's own: not disposed here
            }
#else
            throw new PlatformNotSupportedException("no share sheet off Android");
#endif
        }

#if UNITY_ANDROID
        /// Never called. Unity's Android build puts android.permission.VIBRATE into the manifest only when a script
        /// references Handheld.Vibrate (its build program's kPermissionVibrate); the Godot game's manifest has it
        /// (export_presets.cfg permissions/vibrate=true) and Platform.Vibrate needs it, but buzzes through JNI for
        /// Godot's milliseconds (Handheld.Vibrate has no length). [Preserve] keeps the reference through stripping.
        [Preserve]
        static void KeepsTheVibratePermission() => Handheld.Vibrate();
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        // ---------------------------------------------------------------- Android (Java)

        int sdk = -1;
        bool vibratorLooked;
        IntPtr vibrator;                                     // global refs, kept for the app's life
        IntPtr effectClass;
        IntPtr securityException;
        IntPtr vibrateMs;                                    // method ids
        IntPtr vibrateEffect;
        IntPtr createOneShot;
        readonly jvalue[] oneShotArgs = new jvalue[2];
        readonly jvalue[] effectArgs = new jvalue[1];
        readonly jvalue[] msArgs = new jvalue[1];
        readonly object requestsLock = new object();
        readonly List<PermissionCallbacks> requests = new List<PermissionCallbacks>();   // alive until answered

        /// The application context (AndroidRuntime.getApplicationContext(), guard.gd and device_restore.gd); Unity's
        /// own context object is never disposed here.
        static AndroidJavaObject AppContext() =>
            AndroidApplication.currentContext?.Call<AndroidJavaObject>("getApplicationContext");

        public int SdkInt()
        {
            if (sdk < 0)
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                    sdk = version.GetStatic<int>("SDK_INT");
            }
            return sdk;
        }

        /// GodotIO(): Settings.Secure.getString(getContext().getContentResolver(), "android_id").
        public string AndroidId()
        {
            using (AndroidJavaObject context = AppContext())
            using (AndroidJavaObject resolver = context.Call<AndroidJavaObject>("getContentResolver"))
            using (var secure = new AndroidJavaClass("android.provider.Settings$Secure"))
                return secure.CallStatic<string>("getString", resolver, "android_id");
        }

        /// GodotIO.getModel(): Build.MODEL.
        public string BuildModel()
        {
            using (var build = new AndroidJavaClass("android.os.Build"))
                return build.GetStatic<string>("MODEL");
        }

        public bool HasContext()
        {
            using (AndroidJavaObject context = AppContext())
                return context != null;
        }

        public bool HasPackageManager()
        {
            using (AndroidJavaObject context = AppContext())
            using (AndroidJavaObject packages = context?.Call<AndroidJavaObject>("getPackageManager"))
                return packages != null;
        }

        /// guard.gd: pm.call("hasSigningCertificate", package, digest, CERT_INPUT_SHA256). Java's byte is signed: the
        /// digest goes as sbyte[] (the same bits), so the call is hasSigningCertificate(String, byte[], int).
        public SigningAnswer HasSigningCertificate(byte[] sha256)
        {
            var digest = new sbyte[sha256.Length];
            Buffer.BlockCopy(sha256, 0, digest, 0, sha256.Length);
            using (AndroidJavaObject context = AppContext())
            using (AndroidJavaObject packages = context.Call<AndroidJavaObject>("getPackageManager"))
            {
                string package = context.Call<string>("getPackageName");
                try
                {
                    return packages.Call<bool>("hasSigningCertificate", package, digest, Platform.CERT_INPUT_SHA256)
                        ? SigningAnswer.Yes : SigningAnswer.No;
                }
                catch (AndroidJavaException e)
                {
                    return (e.Message ?? "").IndexOf("NoSuchMethodError", StringComparison.Ordinal) >= 0
                        ? SigningAnswer.NoAnswer : SigningAnswer.JavaError;
                }
            }
        }

        /// PermissionsUtil: checkSelfPermission (Unity's checkCallingOrSelfPermission, the same for the app itself).
        public bool HasPermission(string name) => Permission.HasUserAuthorizedPermission(name);

        /// PermissionsUtil.requestPermissions (activity.requestPermissions) and Godot.onRequestPermissionsResult.
        /// "Don't ask again" comes as PermissionDenied (Unity's fallback when nobody takes PermissionDeniedAndDontAskAgain).
        public void RequestPermission(string name, Action<PermissionAnswer> answer)
        {
            var callbacks = new PermissionCallbacks();
            void Answer(PermissionAnswer a)
            {
                lock (requestsLock)
                    requests.Remove(callbacks);
                answer(a);
            }
            callbacks.PermissionGranted += _ => Answer(PermissionAnswer.Granted);
            callbacks.PermissionDenied += _ => Answer(PermissionAnswer.Denied);
            callbacks.PermissionRequestDismissed += _ => Answer(PermissionAnswer.Dismissed);
            lock (requestsLock)
                requests.Add(callbacks);
            Permission.RequestUserPermission(name, callbacks);
        }

        /// GodotNativeBridge's vibratorService: context.getSystemService("vibrator") as a Vibrator, found once with the
        /// method ids the buzz needs.
        public bool HasVibrator()
        {
            if (vibratorLooked)
                return vibrator != IntPtr.Zero;
            vibratorLooked = true;
            using (AndroidJavaObject context = AppContext())
            using (AndroidJavaObject service = context?.Call<AndroidJavaObject>("getSystemService", "vibrator"))
            {
                if (service == null)
                    return false;
                IntPtr vibratorClass = AndroidJNI.FindClass("android/os/Vibrator");
                if (!Cleared() && vibratorClass != IntPtr.Zero)
                {
                    IntPtr ms = AndroidJNI.GetMethodID(vibratorClass, "vibrate", "(J)V");
                    IntPtr withEffect = IntPtr.Zero;
                    IntPtr oneShot = IntPtr.Zero;
                    IntPtr effects = IntPtr.Zero;
                    bool ok = !Cleared() && ms != IntPtr.Zero && AndroidJNI.IsInstanceOf(service.GetRawObject(), vibratorClass);
                    if (ok && SdkInt() >= Platform.API_OREO)
                    {
                        withEffect = AndroidJNI.GetMethodID(vibratorClass, "vibrate", "(Landroid/os/VibrationEffect;)V");
                        ok = !Cleared() && withEffect != IntPtr.Zero;
                        IntPtr local = ok ? AndroidJNI.FindClass("android/os/VibrationEffect") : IntPtr.Zero;
                        ok = ok && !Cleared() && local != IntPtr.Zero;
                        if (ok)
                        {
                            effects = AndroidJNI.NewGlobalRef(local);
                            oneShot = AndroidJNI.GetStaticMethodID(effects, "createOneShot", "(JI)Landroid/os/VibrationEffect;");
                            ok = !Cleared() && oneShot != IntPtr.Zero;
                        }
                        if (local != IntPtr.Zero)
                            AndroidJNI.DeleteLocalRef(local);
                    }
                    IntPtr security = ok ? AndroidJNI.FindClass("java/lang/SecurityException") : IntPtr.Zero;
                    ok = ok && !Cleared() && security != IntPtr.Zero;
                    if (ok)
                    {
                        vibrator = AndroidJNI.NewGlobalRef(service.GetRawObject());
                        securityException = AndroidJNI.NewGlobalRef(security);
                        effectClass = effects;
                        vibrateMs = ms;
                        vibrateEffect = withEffect;
                        createOneShot = oneShot;
                    }
                    else if (effects != IntPtr.Zero)
                    {
                        AndroidJNI.DeleteGlobalRef(effects);
                    }
                    if (security != IntPtr.Zero)
                        AndroidJNI.DeleteLocalRef(security);
                    AndroidJNI.DeleteLocalRef(vibratorClass);
                }
            }
            return vibrator != IntPtr.Zero;
        }

        /// GodotNativeBridge.vibrate, Android 8+: vibrator.vibrate(VibrationEffect.createOneShot(ms, amplitude)).
        public void VibrateOneShot(long ms, int amplitude)
        {
            oneShotArgs[0].j = ms;
            oneShotArgs[1].i = amplitude;
            IntPtr effect = AndroidJNI.CallStaticObjectMethod(effectClass, createOneShot, oneShotArgs);
            try
            {
                ThrowPending();
                effectArgs[0].l = effect;
                AndroidJNI.CallVoidMethod(vibrator, vibrateEffect, effectArgs);
                ThrowPending();
            }
            finally
            {
                if (effect != IntPtr.Zero)
                    AndroidJNI.DeleteLocalRef(effect);
            }
        }

        /// GodotNativeBridge.vibrate before Android 8: vibrator.vibrate(ms).
        public void VibrateLegacy(long ms)
        {
            msArgs[0].j = ms;
            AndroidJNI.CallVoidMethod(vibrator, vibrateMs, msArgs);
            ThrowPending();
        }

        /// GodotIO.getScreenRefreshRate: the activity's default display, else (Android 11+) the context's display.
        public double? DisplayRefreshRate() => OfTheDisplay(display => display.Call<float>("getRefreshRate"));

        public double? DisplayTopRate() => OfTheDisplay(display =>
        {
            double? top = null;
            foreach (float hz in display.Call<float[]>("getSupportedRefreshRates") ?? Array.Empty<float>())
                if (top == null || hz > top)
                    top = hz;
            return top;
        });

        double? OfTheDisplay(Func<AndroidJavaObject, double?> ask)
        {
            AndroidJavaObject activity = AndroidApplication.currentActivity;    // Unity's own: never disposed here
            if (activity != null)
            {
                using (AndroidJavaObject windows = activity.Call<AndroidJavaObject>("getWindowManager"))
                using (AndroidJavaObject display = windows?.Call<AndroidJavaObject>("getDefaultDisplay"))
                    return display == null ? null : ask(display);
            }
            if (SdkInt() >= 30)
            {
                using (AndroidJavaObject display = AndroidApplication.currentContext?.Call<AndroidJavaObject>("getDisplay"))
                    return display == null ? null : ask(display);
            }
            return null;
        }

        // the app's window with the phone's keyboard on it: asked a few times a second while a field is typed in
        IntPtr window;                                       // the decor view (a global ref), while it is on the screen
        IntPtr viewHeight;                                   // method and field ids
        IntPtr rootInsets;
        IntPtr insetsOf;
        IntPtr insetBottom;
        IntPtr visibleFrame;
        IntPtr frameBottom;
        IntPtr frame;                                        // an android.graphics.Rect (a global ref)
        readonly jvalue[] noArgs = new jvalue[0];
        readonly jvalue[] imeArgs = new jvalue[1];           // WindowInsets.Type.ime()
        readonly jvalue[] frameArgs = new jvalue[1];

        public int WindowHeight()
        {
            if (!HasWindow())
                return 0;
            int height = AndroidJNI.CallIntMethod(window, viewHeight, noArgs);
            if (!Cleared() && height > 0)
                return height;
            ForgetWindow();                                  // looked for again at the next ask
            return 0;
        }

        public int KeyboardInset()
        {
            if (!HasWindow())
                return 0;
            IntPtr insets = AndroidJNI.CallObjectMethod(window, rootInsets, noArgs);
            if (Cleared() || insets == IntPtr.Zero)
            {
                ForgetWindow();                              // a view that is off the screen has none
                return 0;
            }
            IntPtr keyboard = AndroidJNI.CallObjectMethod(insets, insetsOf, imeArgs);
            bool ok = !Cleared() && keyboard != IntPtr.Zero;
            AndroidJNI.DeleteLocalRef(insets);
            if (!ok)
                return 0;
            int bottom = AndroidJNI.GetIntField(keyboard, insetBottom);
            AndroidJNI.DeleteLocalRef(keyboard);
            return bottom;
        }

        public int VisibleFrameBottom()
        {
            if (!HasWindow())
                return 0;
            AndroidJNI.CallVoidMethod(window, visibleFrame, frameArgs);
            return Cleared() ? 0 : AndroidJNI.GetIntField(frame, frameBottom);
        }

        const string GAME_VIEW = "Lcom/google/androidgamesdk/GameActivity$InputEnabledSurfaceView;";
        const string GAME_INPUT = "Lcom/google/androidgamesdk/gametextinput/InputConnection;";

        /// GameActivity.mSurfaceView.mInputConnection.getSoftKeyboardActive(), asked when a keyboard closed.
        public bool? KeyboardWanted()
        {
            AndroidJavaObject activity = AndroidApplication.currentActivity;    // Unity's own: never disposed here
            if (activity == null)
                return null;
            IntPtr view = FieldOf(activity.GetRawObject(), "mSurfaceView", GAME_VIEW);
            IntPtr input = view != IntPtr.Zero ? FieldOf(view, "mInputConnection", GAME_INPUT) : IntPtr.Zero;
            bool? wanted = null;
            if (input != IntPtr.Zero)
            {
                IntPtr type = AndroidJNI.GetObjectClass(input);
                IntPtr active = AndroidJNI.GetMethodID(type, "getSoftKeyboardActive", "()Z");
                if (!Cleared() && active != IntPtr.Zero)
                {
                    bool answer = AndroidJNI.CallBooleanMethod(input, active, noArgs);
                    if (!Cleared())
                        wanted = answer;
                }
                AndroidJNI.DeleteLocalRef(type);
                AndroidJNI.DeleteLocalRef(input);
            }
            if (view != IntPtr.Zero)
                AndroidJNI.DeleteLocalRef(view);
            return wanted;
        }

        /// An object field of a Java object (a local reference), zero when it has none of that name and type.
        static IntPtr FieldOf(IntPtr of, string name, string type)
        {
            IntPtr c = AndroidJNI.GetObjectClass(of);
            IntPtr id = AndroidJNI.GetFieldID(c, name, type);
            bool ok = !Cleared() && id != IntPtr.Zero;
            AndroidJNI.DeleteLocalRef(c);
            return ok ? AndroidJNI.GetObjectField(of, id) : IntPtr.Zero;
        }

        /// The activity's decor view and the ids of what is asked of it, found at the first ask (and again when the
        /// activity got another window).
        bool HasWindow()
        {
            if (window != IntPtr.Zero)
                return true;
            AndroidJavaObject activity = AndroidApplication.currentActivity;    // Unity's own: never disposed here
            using (AndroidJavaObject w = activity?.Call<AndroidJavaObject>("getWindow"))
            using (AndroidJavaObject decor = w?.Call<AndroidJavaObject>("getDecorView"))
            {
                if (decor == null || !(viewHeight != IntPtr.Zero || FindWindowCalls()))
                    return false;
                window = AndroidJNI.NewGlobalRef(decor.GetRawObject());
                return window != IntPtr.Zero;
            }
        }

        void ForgetWindow()
        {
            if (window != IntPtr.Zero)
                AndroidJNI.DeleteGlobalRef(window);
            window = IntPtr.Zero;
        }

        bool FindWindowCalls()
        {
            IntPtr view = AndroidJNI.FindClass("android/view/View");
            if (Cleared() || view == IntPtr.Zero)
                return false;
            IntPtr height = AndroidJNI.GetMethodID(view, "getHeight", "()I");
            bool ok = !Cleared() && height != IntPtr.Zero && (SdkInt() >= Platform.API_R ? FindInsets(view) : FindFrame(view));
            AndroidJNI.DeleteLocalRef(view);
            if (ok)
                viewHeight = height;
            return ok;
        }

        bool FindInsets(IntPtr view)
        {
            rootInsets = AndroidJNI.GetMethodID(view, "getRootWindowInsets", "()Landroid/view/WindowInsets;");
            if (Cleared() || rootInsets == IntPtr.Zero)
                return false;
            IntPtr all = AndroidJNI.FindClass("android/view/WindowInsets");
            bool ok = !Cleared() && all != IntPtr.Zero;
            IntPtr one = ok ? AndroidJNI.FindClass("android/graphics/Insets") : IntPtr.Zero;
            ok = ok && !Cleared() && one != IntPtr.Zero;
            IntPtr types = ok ? AndroidJNI.FindClass("android/view/WindowInsets$Type") : IntPtr.Zero;
            ok = ok && !Cleared() && types != IntPtr.Zero;
            if (ok)
            {
                insetsOf = AndroidJNI.GetMethodID(all, "getInsets", "(I)Landroid/graphics/Insets;");
                ok = !Cleared() && insetsOf != IntPtr.Zero;
            }
            if (ok)
            {
                insetBottom = AndroidJNI.GetFieldID(one, "bottom", "I");
                ok = !Cleared() && insetBottom != IntPtr.Zero;
            }
            if (ok)
            {
                IntPtr ime = AndroidJNI.GetStaticMethodID(types, "ime", "()I");
                ok = !Cleared() && ime != IntPtr.Zero;
                if (ok)
                {
                    imeArgs[0].i = AndroidJNI.CallStaticIntMethod(types, ime, noArgs);
                    ok = !Cleared();
                }
            }
            if (types != IntPtr.Zero)
                AndroidJNI.DeleteLocalRef(types);
            if (one != IntPtr.Zero)
                AndroidJNI.DeleteLocalRef(one);
            if (all != IntPtr.Zero)
                AndroidJNI.DeleteLocalRef(all);
            return ok;
        }

        bool FindFrame(IntPtr view)
        {
            visibleFrame = AndroidJNI.GetMethodID(view, "getWindowVisibleDisplayFrame", "(Landroid/graphics/Rect;)V");
            if (Cleared() || visibleFrame == IntPtr.Zero)
                return false;
            IntPtr rect = AndroidJNI.FindClass("android/graphics/Rect");
            if (Cleared() || rect == IntPtr.Zero)
                return false;
            frameBottom = AndroidJNI.GetFieldID(rect, "bottom", "I");
            bool ok = !Cleared() && frameBottom != IntPtr.Zero;
            IntPtr make = ok ? AndroidJNI.GetMethodID(rect, "<init>", "()V") : IntPtr.Zero;
            ok = ok && !Cleared() && make != IntPtr.Zero;
            IntPtr local = ok ? AndroidJNI.NewObject(rect, make, noArgs) : IntPtr.Zero;
            ok = ok && !Cleared() && local != IntPtr.Zero;
            if (ok)
            {
                frame = AndroidJNI.NewGlobalRef(local);
                frameArgs[0].l = frame;
            }
            if (local != IntPtr.Zero)
                AndroidJNI.DeleteLocalRef(local);
            AndroidJNI.DeleteLocalRef(rect);
            return ok;
        }

        /// A Java exception left by a raw JNI call: cleared, and true.
        static bool Cleared()
        {
            IntPtr e = AndroidJNI.ExceptionOccurred();
            if (e == IntPtr.Zero)
                return false;
            AndroidJNI.ExceptionClear();
            AndroidJNI.DeleteLocalRef(e);
            return true;
        }

        /// A Java exception left by a raw JNI call, cleared and thrown here: SecurityException as itself (GodotNativeBridge
        /// catches that one), any other as InvalidOperationException.
        void ThrowPending()
        {
            IntPtr e = AndroidJNI.ExceptionOccurred();
            if (e == IntPtr.Zero)
                return;
            AndroidJNI.ExceptionClear();
            bool security = AndroidJNI.IsInstanceOf(e, securityException);
            AndroidJNI.DeleteLocalRef(e);
            if (security)
                throw new System.Security.SecurityException("VIBRATE");
            throw new InvalidOperationException("the vibrator's Java call failed");
        }
#else
        // ---------------------------------------------------------------- not on a phone: Platform never asks these

        static NotSupportedException NoAndroid() => new NotSupportedException("no Android runtime");
        public int SdkInt() => throw NoAndroid();
        public string AndroidId() => throw NoAndroid();
        public string BuildModel() => throw NoAndroid();
        public bool HasContext() => throw NoAndroid();
        public bool HasPackageManager() => throw NoAndroid();
        public SigningAnswer HasSigningCertificate(byte[] sha256) => throw NoAndroid();
        public bool HasPermission(string name) => throw NoAndroid();
        public void RequestPermission(string name, Action<PermissionAnswer> answer) => throw NoAndroid();
        public bool HasVibrator() => throw NoAndroid();
        public void VibrateOneShot(long ms, int amplitude) => throw NoAndroid();
        public void VibrateLegacy(long ms) => throw NoAndroid();
        public double? DisplayRefreshRate() => throw NoAndroid();
        public double? DisplayTopRate() => throw NoAndroid();
        public int WindowHeight() => throw NoAndroid();
        public int KeyboardInset() => throw NoAndroid();
        public int VisibleFrameBottom() => throw NoAndroid();
        public bool? KeyboardWanted() => throw NoAndroid();
#endif
    }
}
