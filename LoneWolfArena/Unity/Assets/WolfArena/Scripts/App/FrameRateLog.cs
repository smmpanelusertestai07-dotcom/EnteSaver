// Not in Godot (Tools/ported_from/unity_only.txt): the log's frame-rate line, for a phone that shows fewer frames than the
// game asks for (the phone test of 21 Dec: 30 a second on a 60 Hz phone). The FPS line cannot say which of these it is:
//   - the game asks for less (Application.targetFrameRate; QualitySettings.vSyncCount, which Android ignores);
//   - the phone's screen runs slower (Android's own rate, IPlatform.ScreenRefreshRate);
//   - Android's frame pacing (Swappy, the player setting Optimized Frame Pacing) shows each frame for two refreshes of the
//     screen: Unity's own reading (Screen.currentResolution.refreshRateRatio) then goes to the paced rate, half the screen's.
// So one line has them all: at the first frame, and SettleS after the start, after the player changes the FPS and after
// Unity's reading changes (at most one line every SettleS), once the screen has answered. DebugOverlay ticks it: in every
// test build, its plate drawn or not; a release build has no overlay and writes no plain line to the phone's log.
// Tests: Tests/App/FrameRateLogTests.cs.
using System;
using System.Globalization;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.App
{
    /// <summary>When the log gets the frame-rate line, and the line: see the file's head.</summary>
    public sealed class FrameRateLog
    {
        /// <summary>
        /// Whether this player paces its frames with Android's frame pacing (no Unity call says so at run time):
        /// ProjectSetup turns it on and its Check, which runs before every APK, holds it; only the test APK built to run
        /// beside the usual one turns it off, with this define (FramePacingOff: uwrun apk ... nopacing).
        /// </summary>
#if WA_PACING_OFF
        public const bool FramePacing = false;
#else
        public const bool FramePacing = true;
#endif

        /// <summary>A line about a change waits this long (s): the screen takes its new rate within a second or two.</summary>
        public const double SettleS = 2.0;

        /// <summary>Two readings of a rate this close (Hz) are the same rate.</summary>
        public const double SameHz = 0.5;

        /// <summary>What a line is about (Step).</summary>
        public const string AtFirstFrame = "at the first frame";
        public const string AfterStart = "after the start";
        public const string AfterSetting = "after a settings change";
        public const string AfterScreen = "after the screen's rate changed";

        bool started;
        int target;
        double screenHz;
        string due;       // the line that waits (null: none) ...
        double waitS;     // ... and for how long yet

        /// <summary>
        /// One frame, `delta` s after the last: what the line to write now is about, or null (nearly every frame).
        /// `targetFps` is Application.targetFrameRate, `unityHz` Unity's reading of the screen's rate.
        /// </summary>
        public string Step(double delta, int targetFps, double unityHz)
        {
            double hz = Known(unityHz);
            if (!started)
            {
                started = true;
                target = targetFps;
                screenHz = hz;
                due = AfterStart;
                waitS = SettleS;
                return AtFirstFrame;
            }
            if (targetFps != target)
            {
                target = targetFps;
                due = AfterSetting;     // (a second change meanwhile: one line, SettleS after the last)
                waitS = SettleS;
            }
            if (Math.Abs(hz - screenHz) > SameHz)
            {
                screenHz = hz;
                if (due == null)        // (a line already waits: it will have this rate)
                {
                    due = AfterScreen;
                    waitS = SettleS;
                }
            }
            if (due == null)
                return null;
            waitS -= delta;
            if (waitS > 0.0)
                return null;
            string now = due;
            due = null;
            return now;
        }

        /// <summary>One frame of the app (DebugOverlay.Update): writes the line when one is due.</summary>
        public void Tick(double delta)
        {
            double unityHz = Screen.currentResolution.refreshRateRatio.value;
            string when = Step(delta, Application.targetFrameRate, unityHz);
            if (when == null)
                return;
            double androidHz = Services.TryGet(out IPlatform platform) ? platform.ScreenRefreshRate : 0.0;
            Debug.Log(Line(when, Application.targetFrameRate, QualitySettings.vSyncCount, androidHz, unityHz, FramePacing));
        }

        /// <summary>
        /// The line: "WolfArena: frame rate at the first frame: targetFrameRate 60, vSyncCount 0, screen 60.00 Hz
        /// (Android), 30.00 Hz (Unity), frame pacing on" ("unknown" for a rate that is not above 0).
        /// </summary>
        public static string Line(string when, int targetFps, int vSyncCount, double androidHz, double unityHz, bool framePacing)
        {
            return "WolfArena: frame rate " + when + ": targetFrameRate " + targetFps.ToString(CultureInfo.InvariantCulture)
                + ", vSyncCount " + vSyncCount.ToString(CultureInfo.InvariantCulture)
                + ", screen " + Hz(androidHz) + " (Android), " + Hz(unityHz) + " (Unity), frame pacing "
                + (framePacing ? "on" : "off");
        }

        /// <summary>"60.00 Hz", or "unknown" for a rate that is not a number above 0.</summary>
        public static string Hz(double hz)
        {
            return Known(hz) > 0.0 ? hz.ToString("0.00", CultureInfo.InvariantCulture) + " Hz" : "unknown";
        }

        // (Unity's ratio is not a number, or endless, where its denominator is 0)
        static double Known(double hz) => hz > 0.0 && !double.IsInfinity(hz) ? hz : 0.0;
    }
}
