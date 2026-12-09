// The data lane's user:// (PLAN 2.5, Core's IFileStore): the Godot game's files folder as the Unity game reads and
// writes it. On Android Root is Context.getFilesDir() (where the Godot app kept user://, and where the Unity build
// that replaces it finds the player's files after the update); in the Editor and in tests a folder given.
// Text is read and written exactly as Godot 4.7.2's FileAccess does (Goldens/Save/filestore.json), and files are
// found, listed and renamed as its FileAccess and DirAccess do.
// THE SNAPSHOT (PLAN 2.5a): OpenForGame copies every file of the folder into godot_snapshot_<versionCode>/ on the
// Unity app's first start, before anything writes, and nothing ever writes into, renames or deletes a snapshot
// folder or its marker afterwards (every write of the store refuses them).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WolfArena.Core;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
using UnityEngine.Android;
#endif

namespace WolfArena.App
{
    public sealed class FileStore : IFileStore
    {
        public const string USER = "user://";
        /// The file whose presence says the snapshot was made (files/unity_snapshot_done; its first line names the
        /// snapshot folder).
        public const string SNAPSHOT_MARKER = "unity_snapshot_done";
        /// godot_snapshot_<versionCode>/: the files as the Unity app found them on its first start. A copy still
        /// being made is godot_snapshot_<versionCode>.partial-<unix ms>/ until it is whole.
        public const string SNAPSHOT_PREFIX = "godot_snapshot_";
        /// A write's own file next to its target, renamed over the target once it is whole, so a write cut short (the
        /// app killed, a full phone) never leaves a broken file in the target's place. Its extension is "tmp", one of
        /// the extensions DELETE MY DATA erases at the folder's top (settings_account.gd SAVE_EXTENSIONS).
        public const string WRITING = ".unity.tmp";
        /// Folders deeper than this under the files folder are not copied into the snapshot (the Godot game keeps its
        /// files at the top; only a folder that links back into itself goes this deep).
        public const int SNAPSHOT_DEPTH = 16;

        /// Tests only: runs before each file is copied into the snapshot, with its user:// path; an exception thrown
        /// here is a copy that failed (a full phone).
        public static Action<string> SnapshotCopyHookForTests;

        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        readonly string root;
        readonly ILog log;
        string closedWhy;           // null: writes go ahead; else why nothing is written in this run
        bool closedLogged;

        /// A store on this folder (made when missing, as Godot makes its user folder at start) that writes at once:
        /// tests and tools. The game opens its files folder with OpenForGame.
        public FileStore(string root, ILog log = null)
        {
            if (string.IsNullOrEmpty(root))
                throw new ArgumentException("FileStore needs a folder", nameof(root));
            string full = Path.GetFullPath(root);
            while (full.Length > 1 && (full.EndsWith("/", StringComparison.Ordinal) || full.EndsWith("\\", StringComparison.Ordinal))
                   && Path.GetDirectoryName(full) != null)
                full = full.Substring(0, full.Length - 1);
            if (Path.GetDirectoryName(full) == null)
                throw new ArgumentException("FileStore refuses a drive's or the system's root folder: " + full, nameof(root));
            Directory.CreateDirectory(full);
            this.root = full;
            this.log = log;
        }

        /// The game's store (RegisterPlatform, first of all, PLAN 2.5a): on the Unity app's first start (no
        /// unity_snapshot_done) every file of the folder, in every folder below it, is copied into
        /// godot_snapshot_<versionCode>/ and checked byte for byte before the store writes anything; then the marker
        /// is written. When that copy cannot be made the store writes nothing in this run (ClosedWhy says why; the
        /// next start tries again) and the copy it began is removed: the files themselves are only ever read.
        public static FileStore OpenForGame(string root, long versionCode, IClock clock, ILog log)
        {
            var store = new FileStore(root, log) { closedWhy = "the snapshot of the Godot files is not made yet" };
            store.TakeSnapshot(versionCode, clock);
            return store;
        }

        public string Root => root;

        /// The snapshot folder's name ("godot_snapshot_1001") once OpenForGame made or found it; null otherwise
        /// (and "" when an older marker does not name one).
        public string SnapshotFolder { get; private set; }

        /// True when this start made the snapshot (the app's first start); false when it was made before.
        public bool SnapshotMade { get; private set; }

        /// Why nothing is written in this run (the snapshot could not be made), or null when writes go ahead.
        public string ClosedWhy => closedWhy;

        // ---------------------------------------------------------------- IFileStore

        /// ProjectSettings.globalize_path: "user://a.json" -> Root + "/a.json" ("user://" -> Root + "/"); any other
        /// path as it is.
        public string Abs(string userPath)
        {
            if (userPath == null || !userPath.StartsWith(USER, StringComparison.Ordinal))
                return userPath;
            return root + "/" + userPath.Substring(USER.Length);
        }

        /// FileAccess.file_exists: a file (not a folder).
        public bool Exists(string userPath)
        {
            if (!Relative(userPath, out string rel) || rel.Length == 0)
                return false;
            try
            {
                return File.Exists(Full(rel));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// FileAccess.get_file_as_string (GodotText); null when the file is missing or cannot be read.
        public string ReadText(string userPath)
        {
            byte[] bytes = ReadBytes(userPath);
            return bytes == null ? null : GodotText(bytes);
        }

        /// FileAccess.get_file_as_bytes; null when the file is missing or cannot be read.
        public byte[] ReadBytes(string userPath)
        {
            if (!Relative(userPath, out string rel) || rel.Length == 0)
                return null;
            try
            {
                string full = Full(rel);
                return File.Exists(full) ? File.ReadAllBytes(full) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// FileAccess.open(WRITE) + store_string: the text as UTF-8 without a byte order mark, in place of the file.
        public bool WriteText(string userPath, string text) => text != null && WriteBytes(userPath, Utf8.GetBytes(text));

        /// FileAccess.open(WRITE) + store_buffer: these bytes in place of the file (made when missing; its folder must
        /// exist, as Godot's). The bytes go to the file's own .unity.tmp first and only then take its name, so the file
        /// is the old one or the new one whole, never a part.
        public bool WriteBytes(string userPath, byte[] data)
        {
            if (data == null || !Writable("write", userPath, out string rel) || rel.Length == 0)
                return false;
            try
            {
                return WriteWhole(Full(rel), data);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// DirAccess.rename_absolute: the file takes the new name, replacing a file there (one rename: the target is
        /// the old file or the new one, never neither). False when the source is missing or a folder, or the
        /// target's folder is missing.
        public bool Rename(string fromUserPath, string toUserPath)
        {
            if (!Writable("rename", fromUserPath, out string from) || from.Length == 0
                || !Writable("rename", toUserPath, out string to) || to.Length == 0)
                return false;
            try
            {
                string src = Full(from);
                string dst = Full(to);
                if (!File.Exists(src) || Directory.Exists(dst) || !Directory.Exists(Path.GetDirectoryName(dst)))
                    return false;
                if (string.Equals(src, dst, StringComparison.Ordinal))
                    return true;                                // (rename(2) of a file onto itself: nothing to do)
                MoveOver(src, dst);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// DirAccess.remove_absolute of a file (a folder is never removed here).
        public bool Remove(string userPath)
        {
            if (!Writable("remove", userPath, out string rel) || rel.Length == 0)
                return false;
            try
            {
                string full = Full(rel);
                if (!File.Exists(full))
                    return false;
                File.Delete(full);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// DirAccess.get_files_at: the folder's file names in code point order, without folders and without hidden
        /// names (starting with '.'); none for a missing folder.
        public string[] List(string userDirPath)
        {
            if (!Relative(userDirPath, out string rel))
                return new string[0];
            try
            {
                string full = Full(rel);
                if (!Directory.Exists(full))
                    return new string[0];
                var names = new List<string>();
                foreach (string path in Directory.GetFiles(full))
                {
                    string name = Path.GetFileName(path);
                    if (name.Length > 0 && name[0] != '.')
                        names.Add(name);
                }
                names.Sort(StringComparer.Ordinal);
                return names.ToArray();
            }
            catch (Exception)
            {
                return new string[0];
            }
        }

        // ---------------------------------------------------------------- Godot's text

        /// The text FileAccess.get_file_as_string gives for these bytes (Godot 4.7.2's String::utf8, proven on
        /// Goldens/Save/filestore.json): one UTF-8 byte order mark at the start is skipped; the text ends at the first
        /// NUL byte (so a file whose end a crash filled with zeros still reads as what came before); carriage returns
        /// stay. A broken sequence becomes U+FFFD: one for a byte that cannot start a sequence (80-BF, F8-FF); one for
        /// a lead whose second byte is outside its range (E0: A0-BF, ED: 80-9F, F0: 90-BF, F4: 80-8F, the others:
        /// 80-BF), whose whole sequence is an overlong form, a surrogate or above U+10FFFF, or which the end cuts short
        /// (each time the bytes after the lead are read again); and one for a sequence that a byte that is no
        /// continuation cuts short (that byte is read again).
        public static string GodotText(byte[] bytes)
        {
            if (bytes == null)
                return null;
            int i = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            int end = Array.IndexOf(bytes, (byte)0, i);
            if (end < 0)
                end = bytes.Length;
            var text = new StringBuilder(end - i);
            while (i < end)
            {
                int c = bytes[i];
                if (c < 0x80)
                {
                    text.Append((char)c);
                    i++;
                    continue;
                }
                int size, cp;
                if (c >= 0xC0 && c <= 0xDF)
                {
                    size = 2;
                    cp = c & 0x1F;
                }
                else if (c >= 0xE0 && c <= 0xEF)
                {
                    size = 3;
                    cp = c & 0x0F;
                }
                else if (c >= 0xF0 && c <= 0xF7)
                {
                    size = 4;
                    cp = c & 0x07;
                }
                else
                {
                    text.Append('�');                      // no lead byte
                    i++;
                    continue;
                }
                if (i + 1 < end && !SecondByteFits(c, bytes[i + 1]))
                {
                    text.Append('�');
                    i++;
                    continue;
                }
                int j = i + 1;
                while (j < i + size && j < end && bytes[j] >= 0x80 && bytes[j] <= 0xBF)
                {
                    cp = (cp << 6) | (bytes[j] & 0x3F);
                    j++;
                }
                if (j == i + size)
                {
                    if (cp < (size == 2 ? 0x80 : size == 3 ? 0x800 : 0x10000) || (cp >= 0xD800 && cp <= 0xDFFF) || cp > 0x10FFFF)
                    {
                        text.Append('�');
                        i++;
                    }
                    else
                    {
                        if (cp > 0xFFFF)
                            text.Append(char.ConvertFromUtf32(cp));
                        else
                            text.Append((char)cp);
                        i = j;
                    }
                }
                else if (j < end)
                {
                    text.Append('�');                      // cut short by a byte that is no continuation
                    i = j;
                }
                else
                {
                    text.Append('�');                      // cut short by the end (or a NUL)
                    i++;
                }
            }
            return text.ToString();
        }

        static bool SecondByteFits(int lead, byte second)
        {
            switch (lead)
            {
                case 0xE0: return second >= 0xA0 && second <= 0xBF;
                case 0xED: return second >= 0x80 && second <= 0x9F;
                case 0xF0: return second >= 0x90 && second <= 0xBF;
                case 0xF4: return second >= 0x80 && second <= 0x8F;
                default: return second >= 0x80 && second <= 0xBF;
            }
        }

        // ---------------------------------------------------------------- the snapshot (PLAN 2.5a)

        /// Whether a path below the files folder is a snapshot's: the marker, or anything in a folder at the top
        /// named godot_snapshot_* (letter case ignored: a phone's or an Editor's file system may ignore it too).
        public static bool InSnapshot(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath))
                return false;
            int slash = relativePath.IndexOf('/');
            string top = slash < 0 ? relativePath : relativePath.Substring(0, slash);
            return string.Equals(top, SNAPSHOT_MARKER, StringComparison.OrdinalIgnoreCase)
                || top.StartsWith(SNAPSHOT_PREFIX, StringComparison.OrdinalIgnoreCase);
        }

        void TakeSnapshot(long versionCode, IClock clock)
        {
            string name = SNAPSHOT_PREFIX + versionCode.ToString(CultureInfo.InvariantCulture);
            string marker = Full(SNAPSHOT_MARKER);
            if (File.Exists(marker))
            {
                SnapshotFolder = MarkerFolder(marker);
                Open();
                log?.Print("[LoneWolf] snapshot " + (SnapshotFolder.Length > 0 ? SnapshotFolder : SNAPSHOT_MARKER) + " (made before)");
                return;
            }
            var made = new List<string>();                  // what this copy made, in order: removed again if it fails
            var unreadable = new List<string>();
            long files = 0, bytes = 0;
            long ms = clock != null ? clock.UnixMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string earlier;
            try
            {
                earlier = EarlierSnapshot();
                if (earlier == null)
                {
                    string final = Full(name);
                    while (Directory.Exists(Staging(final, ms)) || File.Exists(Staging(final, ms)))
                        ms++;
                    string staging = Staging(final, ms);
                    Directory.CreateDirectory(staging);
                    made.Add(staging);
                    CopyFolder(root, "", staging, 0, made, unreadable, ref files, ref bytes);
                    Directory.Move(staging, final);
                }
            }
            catch (Exception e)
            {
                RemoveCopy(made);
                closedWhy = "the snapshot of the Godot files could not be made (" + e.GetType().Name + ": " + e.Message + ")";
                log?.Error("[LoneWolf] snapshot failed: " + e.GetType().Name + ": " + e.Message + "; nothing is written in this run");
                return;
            }
            if (earlier != null)
            {
                // An earlier start (of this build or of an earlier one) made the whole copy (a copy takes its name only
                // when it is whole) but left no marker: it stopped before the marker, or the marker could not be
                // written and that run went on writing. That copy is the snapshot; the files now may hold what the
                // Unity game wrote, so they are never copied as the Godot game's.
                SnapshotFolder = earlier;
                Open();
                WriteMarker(marker, earlier + "\nmade before; its marker written later\n");
                log?.Print("[LoneWolf] snapshot " + earlier + " (made before)");
                return;
            }
            SnapshotFolder = name;
            SnapshotMade = true;
            Open();
            WriteMarker(marker, name + "\n" + Count(files, bytes) + "\n" + ms.ToString(CultureInfo.InvariantCulture) + "\n");
            log?.Print("[LoneWolf] snapshot " + name + ": " + Count(files, bytes));
            foreach (string rel in unreadable)
                log?.Warn("[LoneWolf] snapshot: " + rel + " could not be read; it is left as it is");
        }

        static string Staging(string final, long ms) => final + ".partial-" + ms.ToString(CultureInfo.InvariantCulture);

        /// The whole snapshot an earlier start made (a folder at the top named godot_snapshot_<digits>, as only
        /// TakeSnapshot names one; the lowest number when there are more), or null.
        string EarlierSnapshot()
        {
            string found = null;
            long foundCode = long.MaxValue;
            foreach (string d in Directory.GetDirectories(root))
            {
                string n = Path.GetFileName(d);
                if (!n.StartsWith(SNAPSHOT_PREFIX, StringComparison.Ordinal) || n.Length == SNAPSHOT_PREFIX.Length
                    || n.Length > SNAPSHOT_PREFIX.Length + 18)
                    continue;
                long code = 0;
                bool digits = true;
                for (int k = SNAPSHOT_PREFIX.Length; k < n.Length; k++)
                {
                    if (n[k] < '0' || n[k] > '9')
                    {
                        digits = false;
                        break;
                    }
                    code = code * 10 + (n[k] - '0');
                }
                if (digits && code < foundCode)
                {
                    found = n;
                    foundCode = code;
                }
            }
            return found;
        }

        void Open()
        {
            closedWhy = null;
            closedLogged = false;
        }

        /// Copies every file of srcDir (and of the folders below it) into dstDir, checking each copy byte for byte.
        /// At the top the snapshots (and copies being made) and the marker are left out. A file that cannot be opened
        /// for reading is left out and listed (the game cannot read it either); anything else that goes wrong throws.
        void CopyFolder(string srcDir, string relDir, string dstDir, int depth, List<string> made, List<string> unreadable,
            ref long files, ref long bytes)
        {
            var names = new List<string>(Directory.GetFiles(srcDir));
            names.Sort(StringComparer.Ordinal);
            foreach (string src in names)
            {
                string n = Path.GetFileName(src);
                string rel = relDir.Length == 0 ? n : relDir + "/" + n;
                if (relDir.Length == 0 && InSnapshot(n))
                    continue;
                if (IsLink(src))
                    continue;
                SnapshotCopyHookForTests?.Invoke(USER + rel);
                FileStream input;
                try
                {
                    input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                }
                catch (Exception)
                {
                    unreadable.Add(rel);
                    continue;
                }
                string dst = Path.Combine(dstDir, n);
                made.Add(dst);
                using (input)
                using (var output = new FileStream(dst, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    input.CopyTo(output, 81920);
                long length = SameFile(src, dst);
                if (length < 0)
                    throw new IOException("the copy of " + rel + " is not the file");
                files++;
                bytes += length;
            }
            var folders = new List<string>(Directory.GetDirectories(srcDir));
            folders.Sort(StringComparer.Ordinal);
            foreach (string sub in folders)
            {
                string n = Path.GetFileName(sub);
                if ((relDir.Length == 0 && InSnapshot(n)) || IsLink(sub))
                    continue;
                if (depth + 1 > SNAPSHOT_DEPTH)
                {
                    unreadable.Add((relDir.Length == 0 ? n : relDir + "/" + n) + "/ (deeper than " + SNAPSHOT_DEPTH.ToString(CultureInfo.InvariantCulture) + " folders)");
                    continue;
                }
                string dst = Path.Combine(dstDir, n);
                Directory.CreateDirectory(dst);
                made.Add(dst);
                CopyFolder(sub, relDir.Length == 0 ? n : relDir + "/" + n, dst, depth + 1, made, unreadable, ref files, ref bytes);
            }
        }

        /// The files' length when both hold the same bytes, else -1.
        static long SameFile(string a, string b)
        {
            using (var fa = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var fb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (fa.Length != fb.Length)
                    return -1;
                var ba = new byte[81920];
                var bb = new byte[81920];
                long total = 0;
                while (true)
                {
                    int na = ReadFully(fa, ba);
                    int nb = ReadFully(fb, bb);
                    if (na != nb)
                        return -1;
                    if (na == 0)
                        return total;
                    for (int k = 0; k < na; k++)
                    {
                        if (ba[k] != bb[k])
                            return -1;
                    }
                    total += na;
                }
            }
        }

        static int ReadFully(Stream s, byte[] buffer)
        {
            int n = 0;
            while (n < buffer.Length)
            {
                int got = s.Read(buffer, n, buffer.Length - n);
                if (got <= 0)
                    break;
                n += got;
            }
            return n;
        }

        static bool IsLink(string path)
        {
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// Removes what a failed snapshot copy made (its own files and folders only, newest first; a folder only when
        /// it is empty). The Godot files themselves were only read.
        static void RemoveCopy(List<string> made)
        {
            for (int k = made.Count - 1; k >= 0; k--)
            {
                try
                {
                    if (File.Exists(made[k]))
                        File.Delete(made[k]);
                    else if (Directory.Exists(made[k]))
                        Directory.Delete(made[k], false);
                }
                catch (Exception)
                {
                    // (left as it is: a partial copy never takes a snapshot's name)
                }
            }
        }

        void WriteMarker(string marker, string text)
        {
            try
            {
                if (!WriteWhole(marker, Utf8.GetBytes(text)))
                    throw new IOException("not written");
            }
            catch (Exception e)
            {
                log?.Warn("[FileStore] " + SNAPSHOT_MARKER + " could not be written (" + e.Message + "); the next start finds "
                          + SnapshotFolder + " and writes it");
            }
        }

        /// The snapshot folder the marker names (its first line), or "" when it names none.
        static string MarkerFolder(string marker)
        {
            try
            {
                string text = GodotText(File.ReadAllBytes(marker));
                int nl = text.IndexOf('\n');
                string first = (nl < 0 ? text : text.Substring(0, nl)).Trim();
                return first.StartsWith(SNAPSHOT_PREFIX, StringComparison.Ordinal) && first.IndexOf('/') < 0 ? first : "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        static string Count(long files, long bytes) =>
            files.ToString(CultureInfo.InvariantCulture) + (files == 1 ? " file, " : " files, ")
            + bytes.ToString(CultureInfo.InvariantCulture) + " bytes";

        // ---------------------------------------------------------------- paths and writes

        /// "user://a/b.json" -> "a/b.json" ("user://" -> ""), with '\' read as '/' (Godot's fix_path) and empty or "."
        /// parts dropped. False for a path that is not user:// or that has a ".." part (it would leave the folder).
        static bool Relative(string userPath, out string rel)
        {
            rel = null;
            if (userPath == null || !userPath.StartsWith(USER, StringComparison.Ordinal))
                return false;
            string[] parts = userPath.Substring(USER.Length).Replace('\\', '/').Split('/');
            var kept = new List<string>(parts.Length);
            foreach (string p in parts)
            {
                if (p.Length == 0 || p == ".")
                    continue;
                if (p == "..")
                    return false;
                kept.Add(p);
            }
            rel = string.Join("/", kept);
            return true;
        }

        string Full(string rel) => rel.Length == 0 ? root : root + "/" + rel;

        /// Whether the store may change this user:// path: never a path outside user:// nor a snapshot's (PLAN 2.5a;
        /// each logged as an error: a port bug), and nothing while the store is closed (the first refusal logged).
        bool Writable(string op, string userPath, out string rel)
        {
            if (!Relative(userPath, out rel))
            {
                log?.Error("[FileStore] refused: " + op + " " + (userPath ?? "null") + " (not a path inside user://)");
                return false;
            }
            if (InSnapshot(rel))
            {
                log?.Error("[FileStore] refused: " + op + " " + rel + " (a snapshot is never changed: PLAN 2.5a)");
                return false;
            }
            if (closedWhy != null)
            {
                if (!closedLogged)
                {
                    closedLogged = true;
                    log?.Error("[FileStore] nothing is written in this run: " + closedWhy + " (first refused: " + op + " " + rel + ")");
                }
                return false;
            }
            return true;
        }

        /// The bytes to path + WRITING, then that file renamed over path. False (and no WRITING file left) when the
        /// path is a folder or its folder is missing.
        static bool WriteWhole(string full, byte[] data)
        {
            if (Directory.Exists(full) || !Directory.Exists(Path.GetDirectoryName(full)))
                return false;
            string part = full + WRITING;
            try
            {
                using (var f = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                    f.Write(data, 0, data.Length);
                MoveOver(part, full);
                return true;
            }
            catch (Exception)
            {
                try
                {
                    if (File.Exists(part))
                        File.Delete(part);
                }
                catch (Exception)
                {
                    // (a later write replaces it)
                }
                throw;
            }
        }

        /// rename(2): src takes dst's name, replacing the file there in one step (File.Replace renames; File.Move
        /// refuses an existing target).
        static void MoveOver(string src, string dst)
        {
            if (File.Exists(dst))
                File.Replace(src, dst, null);
            else
                File.Move(src, dst);
        }

        // ---------------------------------------------------------------- Android

        /// Context.getFilesDir() on an Android phone: the Godot game's user:// (OS.get_user_data_dir()), which the
        /// Unity build that replaces it reads in place. Null anywhere else, or when the call fails (then the game must
        /// not fall back to another folder: it would not find the player's files).
        public static string AndroidFilesDir()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (AndroidJavaObject dir = AndroidApplication.currentContext.Call<AndroidJavaObject>("getFilesDir"))
                    return dir?.Call<string>("getAbsolutePath");
            }
            catch (Exception)
            {
                return null;
            }
#else
            return null;
#endif
        }

        /// The installed app's versionCode (the PackageManager's) on an Android phone: the number in the snapshot
        /// folder's name. BuildInfo.UnityVersionCode anywhere else or when the call fails.
        public static long InstalledVersionCode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                AndroidJavaObject context = AndroidApplication.currentContext;
                using (AndroidJavaObject packages = context.Call<AndroidJavaObject>("getPackageManager"))
                using (AndroidJavaObject info = packages.Call<AndroidJavaObject>("getPackageInfo", context.Call<string>("getPackageName"), 0))
                    return info.Get<int>("versionCode");
            }
            catch (Exception)
            {
                // (the build's own number below)
            }
#endif
            return BuildInfo.UnityVersionCode;
        }
    }
}
