// The Guard autoload's ties to the app's life (autoload/guard.gd at the pin 19eeff1), made by RegisterData
// (DataServices): _ready's _check_signature.call_deferred() is the first frame's (Update, once), and _notification's
// APPLICATION_PAUSED and APPLICATION_RESUMED reset the speed check's window (OnApplicationPause: the phone's monotonic
// clock stands still while it sleeps). The first frame also runs LaunchCheck when the launch asked for it (a test build
// on a phone). Tests: Tests/App/AppRootDataStepsTests.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App
{
    public sealed class DataAppEvents : MonoBehaviour
    {
        /// The object that hears the app for the Guard (DontDestroyOnLoad while playing).
        public const string ObjectName = "WolfArena.Data";

        static DataAppEvents instance;

        Guard guard;
        IPlatform platform;
        bool firstFrame;

        /// The one object (null before RegisterData).
        public static DataAppEvents Instance => instance;

        /// The Guard it serves.
        public Guard Guard => guard;

        /// RegisterData: the app's object (made once, kept across scenes) now serves `guard` on `platform`; the APK
        /// check (and the launch check) run at the end of the next frame.
        public static DataAppEvents Attach(Guard guard, IPlatform platform)
        {
            if (instance == null)
            {
                var go = new GameObject(ObjectName);
                if (Application.isPlaying)
                    DontDestroyOnLoad(go);   // EditMode tests: a plain object
                instance = go.AddComponent<DataAppEvents>();
            }
            instance.guard = guard ?? throw new ArgumentNullException(nameof(guard));
            instance.platform = platform ?? throw new ArgumentNullException(nameof(platform));
            instance.firstFrame = true;
            return instance;
        }

        void Update()
        {
            if (!firstFrame)
                return;
            firstFrame = false;
            ILog log = Services.TryGet(out ILog l) ? l : null;
            try
            {
                guard.CheckSignature(platform);       // _check_signature.call_deferred(): "[LoneWolf] signature <state>"
            }
            catch (Exception e)
            {
                if (guard.LogsMarks)             // (as the check's results: only in the builds that log them)
                    log?.Error("[Guard] the APK signature check failed: " + e);
            }
            if (LaunchCheck.Asked(platform))
                LaunchCheck.Run(platform, Services.TryGet(out IAudio audio) ? audio : null, log);
        }

        /// guard.gd _notification: NOTIFICATION_APPLICATION_PAUSED and _RESUMED (Unity tells both here) start a new
        /// window of the speed check; a pending strike is kept.
        void OnApplicationPause(bool paused) => guard?.ResetClock();

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        /// Tests only (with Services.Reset, Pump.ResetForTests and AppRoot.ResetForTests): removes the object at once,
        /// so the next RegisterData makes a new one.
        public static void ResetForTests()
        {
            if (instance != null)
                DestroyImmediate(instance.gameObject);
            instance = null;
        }
    }
}
