// The data lane's check of a test build on a phone (STEP 2e, for the integrator): nothing in the game buzzes the phone yet
// (game.gd vibrate() is ported with the screens that call it), so a launch that asks for it (the intent's boolean extra
// LaunchExtra, `adb shell am start ... --ez wa_check true`) buzzes and plays one sound at the end of the first frame,
// through the same calls the game makes: IPlatform.Vibrate (Input.vibrate_handheld: VibrationEffect through JNI) and
// IAudio.Play (the effects bus). Never in a release build (the real game's package), and never unless asked: a player's
// launch has no such extra. Tests: Tests/App/AppRootDataStepsTests.
using System;
using System.Globalization;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.App
{
    public static class LaunchCheck
    {
        /// The launch intent's boolean extra that asks for the check (false when missing).
        public const string LaunchExtra = "wa_check";

        /// The buzz, in Godot's milliseconds (Input.vibrate_handheld), long enough to feel for sure.
        public const int BuzzMs = 400;

        /// The sound (by its Godot name): the countdown's GO, short and at full level.
        public const string Sound = "countdown_go";

        /// Tests only: stands for the launch's extra (null: the launch intent is read).
        public static bool? AskedForTests;

        /// Whether this launch asked for the check: never in a release build (IPlatform.HasFeature("template_release")),
        /// else the launch intent's LaunchExtra (false off Android and in the Editor).
        public static bool Asked(IPlatform platform)
        {
            if (platform == null || platform.HasFeature("template_release"))
                return false;
            return AskedForTests ?? ExtraAtLaunch();
        }

        /// The check: the log line, the buzz, the log line, the sound (none without an IAudio: a warning says so).
        public static void Run(IPlatform platform, IAudio audio, ILog log)
        {
            if (platform == null)
                throw new ArgumentNullException(nameof(platform));
            log?.Print("WolfArena: launch check: vibrate " + BuzzMs.ToString(CultureInfo.InvariantCulture) + " ms");
            platform.Vibrate(BuzzMs);
            if (audio == null)
            {
                log?.Warn("WolfArena: launch check: no sound (no IAudio registered)");
                return;
            }
            log?.Print("WolfArena: launch check: sound " + Sound);
            audio.Play(Sound);
        }

        /// The launch intent's LaunchExtra (false when missing or unreadable); false off Android and in the Editor.
        static bool ExtraAtLaunch()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var activity = UnityEngine.Android.AndroidApplication.currentActivity;   // Unity's own: not disposed here
                using (var intent = activity != null ? activity.Call<AndroidJavaObject>("getIntent") : null)
                    return intent != null && intent.Call<bool>("getBooleanExtra", LaunchExtra, false);
            }
            catch (Exception e)
            {
                Debug.LogWarning("WolfArena: the launch's " + LaunchExtra + " could not be read (" + e.Message + "): no launch check");
                return false;
            }
#else
            return false;
#endif
        }
    }
}
