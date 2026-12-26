using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// Not in Godot (Tools/ported_from/unity_only.txt, OWNER CHANGE 15 Dec): the Unity game's crash reports' switch, the
    /// CRASH REPORTS section at the end of Settings > ONLINE (SettingsOnline.Build's line, after WHO CAN REACH YOU):
    /// Send crash reports OFF / ON ("Toggle_crash_reports", the look of the panel's other OFF / ON rows).
    /// Its choice is the crash reporter's own (crash_prefs.json "on", DiagPrefs: ON as a new install's), not a
    /// settings.json key: the tab's RESET leaves it (SettingsPanel.ResetTab puts TAB_KEYS back only), and DELETE MY DATA
    /// keeps a player's OFF (SettingsAccount.EraseAll: ICrashReports.AfterDeleteMyData). The switch is the running crash
    /// log's (ICrashReports: App's CrashLog registers it as the app starts); where none runs, the files' (a DiagQueue
    /// over the registered IFileStore). OFF deletes the reports waiting to be sent at once.
    /// </summary>
    public static class SettingsCrash
    {
        /// <summary>The section's title.</summary>
        public const string SECTION = "CRASH REPORTS";

        /// <summary>The row's title.</summary>
        public const string TITLE = "Send crash reports";

        /// <summary>The row's note.</summary>
        public const string NOTE = "When the game crashes, it sends what went wrong and your phone's model to our own server: no name, no chat, no player ID";

        /// <summary>The section and its row into the panel's body (after the tab's own rows, before its hint).</summary>
        public static void Build(SettingsPanel panel)
        {
            var body = panel.Body;
            body.AddChild(UiKit.Section(SECTION));
            var t = SettingsPanel.Choices(new[] { "OFF", "ON" }, On ? 1 : 0, v => SetOn(v == 1));
            t.name = "Toggle_crash_reports";
            body.AddChild(panel.Plate(TITLE, t, NOTE));
        }

        /// <summary>Whether crash reports go: the crash log's switch, else the files' (no files: ON, a new
        /// install's).</summary>
        public static bool On
        {
            get
            {
                if (Services.TryGet(out ICrashReports crash))
                    return crash.On;
                return !Services.TryGet(out IFileStore files) || DiagPrefs.Load(files).On;
            }
        }

        /// <summary>The player's choice: saved at once (OFF: the queued reports deleted at once).</summary>
        public static void SetOn(bool on)
        {
            if (Services.TryGet(out ICrashReports crash))
                crash.SetOn(on);
            else if (Services.TryGet(out IFileStore files))
                new DiagQueue(files, () => 0L).SetOn(on);
        }
    }
}
