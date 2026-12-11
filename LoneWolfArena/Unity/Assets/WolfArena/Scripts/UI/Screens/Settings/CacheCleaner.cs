using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/cache_cleaner.gd (pin 19eeff1; main has it as the pin), class CacheCleaner: "CLEAR CACHE (SETTINGS &gt;
    /// BASIC): deletes what the game can rebuild or no longer needs, never a save. Under user:// that is
    ///  - shader_cache/ and vulkan/: the engine's compiled shaders and pipelines (rebuilt when they are needed again: the
    ///    next match may stutter for a moment while they compile);
    ///  - logs/: the engine's old log files (the current one, godot.log, stays);
    ///  - what the safe saves (Game.write_json) leave behind: "&lt;save&gt;.tmp" (a write cut short) and "&lt;save&gt;.bak"
    ///    (the save before the last one) once the save itself reads as whole JSON and is at least as new as it.
    /// Never touched: profile.json, settings.json, hud_layout.json, the identity key (net_identity*.key) or any other
    /// file. Folders stay (the engine writes into them again)."
    /// On a phone the Unity build took over from the Godot game, shader_cache/, vulkan/ and logs/ are the Godot game's
    /// leftovers in the files folder (the Unity engine keeps its own elsewhere): CLEAR CACHE frees them as Godot would.
    /// Through the game's IFileStore (user:// paths): its List for a folder's files (get_files_at), its Exists and
    /// ReadText, and its Remove, so the store's own rules hold (nothing written or removed in a run whose snapshot of the
    /// Godot files could not be made, nor a file that snapshot left out: PLAN 2.5a). What the store has no call for is
    /// read from the folder its Abs gives: the sub-folders (get_directories_at, hidden names left out as Godot leaves
    /// them out), a file's size (FileAccess.get_length) and its time (get_modified_time, whole seconds); a store that is
    /// no folder on the disk (the tests' memory stores) has no sub-folders, and a file's size is then its bytes.
    /// </summary>
    public static class CacheCleaner
    {
        public static readonly ReadOnlyCollection<string> CACHE_DIRS = Array.AsReadOnly(new[] { "shader_cache", "vulkan" });
        public const string LOG_DIR = "logs";
        public const string CURRENT_LOG = "godot.log";

        static readonly string[] SAVES = { GameState.SETTINGS_PATH, GameState.PROFILE_PATH, GameState.HUD_PATH };

        /// <summary>scan: "What CLEAR CACHE would delete under `root` now: {"files": PackedStringArray, "bytes": int}"
        /// (user:// paths, in Godot's order: the cache folders' files, the old logs, then each save's .tmp and .bak). A
        /// missing store finds nothing.</summary>
        public static (List<string> files, long bytes) Scan(IFileStore files, string root = "user://")
        {
            var found = new List<string>();
            if (files == null)
                return (found, 0L);
            foreach (string d in CACHE_DIRS)
                Collect(files, Join(root, d), found);
            string logs = Join(root, LOG_DIR);
            foreach (string f in files.List(logs) ?? Array.Empty<string>())
            {
                if (f != CURRENT_LOG)
                    found.Add(Join(logs, f));
            }
            foreach (string path in SAVES)
            {
                string save = Join(root, FileName(path));
                if (files.Exists(save + ".tmp"))
                    found.Add(save + ".tmp");
                if (files.Exists(save + ".bak") && WholeJson(files, save) && ModifiedTime(files, save) >= ModifiedTime(files, save + ".bak"))
                    found.Add(save + ".bak");
            }
            long bytes = 0;
            foreach (string f in found)
                bytes += Size(files, f);
            return (found, bytes);
        }

        /// <summary>clear: "Deletes what scan() finds; returns the bytes freed."</summary>
        public static long Clear(IFileStore files, string root = "user://")
        {
            long freed = 0;
            foreach (string f in Scan(files, root).files)
            {
                long n = Size(files, f);
                if (files.Remove(f))
                    freed += n;
            }
            return freed;
        }

        /// <summary>size_text: "0 B", "640 KB", "12.4 MB" (KB rounded up; MB with one decimal, Godot's "%.1f").</summary>
        public static string SizeText(long bytes)
        {
            if (bytes < 1024)
                return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            if (bytes < 1024 * 1024)
                return ((long)Math.Ceiling(bytes / 1024.0)).ToString(CultureInfo.InvariantCulture) + " KB";
            return (bytes / 1048576.0).ToString("F1", CultureInfo.InvariantCulture) + " MB";
        }

        /// <summary>_collect: every file under `dir` (a user:// folder), its sub-folders' too.</summary>
        static void Collect(IFileStore files, string dir, List<string> found)
        {
            foreach (string f in files.List(dir) ?? Array.Empty<string>())
                found.Add(Join(dir, f));
            foreach (string sub in Folders(files, dir))
                Collect(files, Join(dir, sub), found);
        }

        /// <summary>DirAccess.get_directories_at(dir): the folder's sub-folders on the disk (not hidden ones), sorted;
        /// none for a folder that is not there.</summary>
        static List<string> Folders(IFileStore files, string dir)
        {
            var names = new List<string>();
            try
            {
                string abs = files.Abs(dir);
                if (string.IsNullOrEmpty(abs) || !Directory.Exists(abs))
                    return names;
                foreach (string d in Directory.GetDirectories(abs))
                {
                    string name = Path.GetFileName(d);
                    if (!string.IsNullOrEmpty(name) && name[0] != '.')
                        names.Add(name);
                }
            }
            catch (Exception)
            {
                // (a folder that cannot be read: nothing under it is found)
            }
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        /// <summary>_size: the file's length in bytes (0 when it cannot be read).</summary>
        static long Size(IFileStore files, string path)
        {
            try
            {
                string abs = files.Abs(path);
                if (!string.IsNullOrEmpty(abs) && File.Exists(abs))
                    return new FileInfo(abs).Length;
            }
            catch (Exception)
            {
                return 0;
            }
            byte[] bytes = files.ReadBytes(path);
            return bytes != null ? bytes.Length : 0;
        }

        /// <summary>FileAccess.get_modified_time: the file's last write, in whole seconds since 1970 (0 when there is none
        /// on the disk).</summary>
        static long ModifiedTime(IFileStore files, string path)
        {
            try
            {
                string abs = files.Abs(path);
                if (string.IsNullOrEmpty(abs) || !File.Exists(abs))
                    return 0;
                return (long)Math.Floor((File.GetLastWriteTimeUtc(abs) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>_whole_json: "The save reads as a whole JSON object (its backup is then not needed)."</summary>
        static bool WholeJson(IFileStore files, string path)
        {
            if (!files.Exists(path))
                return false;
            return GodotJson.TryParse(files.ReadText(path) ?? "", out object data, out _, out _) && data is GDict;
        }

        /// <summary>String.path_join.</summary>
        internal static string Join(string dir, string name) =>
            dir.EndsWith("/", StringComparison.Ordinal) ? dir + name : dir + "/" + name;

        /// <summary>String.get_file: the name after the last "/".</summary>
        static string FileName(string path) => path.Substring(path.LastIndexOf('/') + 1);
    }
}
