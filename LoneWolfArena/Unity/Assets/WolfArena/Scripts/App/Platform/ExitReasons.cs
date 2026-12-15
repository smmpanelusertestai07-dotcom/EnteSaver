// Not in Godot (Tools/ported_from/unity_only.txt): how this app's last runs ended, as Android 11 and later say it
// (ActivityManager.getHistoricalProcessExitReasons, a platform call, not an SDK), for the crash reports' previous-run check
// (Server/Diag/DiagLog.cs PreviousRun; DiagReport.KindOf maps the reasons). Per ApplicationExitInfo only getReason,
// getStatus, getImportance, getTimestamp and getDescription are read. Never read: getTraceInputStream (ANR traces and
// native tombstones can hold memory contents). Not used: setProcessStateSummary (the running marker has the scene).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.App
{
    public static class ExitReasons
    {
        /// getHistoricalProcessExitReasons came with Android 11 (API 30).
        public const int API_MIN = 30;

        /// The newest exits read (the previous run's is the newest one).
        public const int MAX_NUM = 5;

        /// This app's last exits, newest first (its own package, pid 0: any of its processes, at most MAX_NUM); null where
        /// Android cannot say: before Android 11, off Android, in the Editor, or when the call fails (the log says so).
        public static List<DiagExit> Read(ILog log)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    if (version.GetStatic<int>("SDK_INT") < API_MIN)
                        return null;
                }
                AndroidJavaObject context = UnityEngine.Android.AndroidApplication.currentContext;   // Unity's own: not disposed here
                if (context == null)
                    return null;
                string package = context.Call<string>("getPackageName");
                using (AndroidJavaObject manager = context.Call<AndroidJavaObject>("getSystemService", "activity"))
                using (AndroidJavaObject list = manager?.Call<AndroidJavaObject>("getHistoricalProcessExitReasons", package, 0, MAX_NUM))
                {
                    var exits = new List<DiagExit>();
                    int n = list != null ? list.Call<int>("size") : 0;
                    for (int i = 0; i < n; i++)
                    {
                        using (AndroidJavaObject info = list.Call<AndroidJavaObject>("get", i))
                        {
                            if (info == null)
                                continue;
                            exits.Add(new DiagExit
                            {
                                Reason = info.Call<int>("getReason"), Status = info.Call<int>("getStatus"),
                                Importance = info.Call<int>("getImportance"), TimestampMs = info.Call<long>("getTimestamp"),
                                Description = info.Call<string>("getDescription"),
                            });
                        }
                    }
                    return exits;
                }
            }
            catch (Exception e)
            {
                log?.Warn("WolfArena: crash reports: Android's exit reasons could not be read (" + e.GetType().Name
                    + "): the running marker alone tells how the last run ended");
                return null;
            }
#else
            return null;
#endif
        }
    }
}
