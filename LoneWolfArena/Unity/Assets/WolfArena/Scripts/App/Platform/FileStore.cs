// The data lane's user:// (PLAN 2.5, Core's IFileStore): the Godot game's files folder as the Unity game reads and
// writes it. On Android Root is Context.getFilesDir() (where the Godot app kept user://, and where the Unity build
// that replaces it finds the player's files after the update); in the Editor and in tests a folder given.
// Text is read and written exactly as Godot 4.7.2's FileAccess does (Goldens/Save/filestore.json), and files are
// found, listed and renamed as its FileAccess and DirAccess do.
// THE SNAPSHOT (PLAN 2.5a): OpenForGame copies every file of the folder into godot_snapshot_<versionCode>/ on the
// Unity app's first start, before anything writes, and the game's writes never write into, rename or delete a
// snapshot folder or its marker afterwards (every write of the store refuses them). A file it cannot read is named in
// the marker and never written until a later start has copied it beside the snapshot (<snapshot>.late-<unix ms>/); a
// save's .bak or .tmp that cannot be read goes there as it is when the save needs its place (SetAsideUnread).
// What the game can make again (the Godot engine's caches: CacheCleaner.CACHE_DIRS, the only big folders there) is left
// out, so that a phone with little room left can still keep the player's own files. A copy that cannot be made is told:
// Core's StorageGate (the lobby's popup and line, BUY and the paid rooms shut: Tools/ported_from/gap_keep.txt).
// The one exception (the decision of 10 Dec 2026; Tools/ported_from/data.txt, carry-over rule 3): the snapshot
// is erased (a) by DELETE MY DATA, through ISnapshotKeeper (CarryOver.EraseSnapshot alone calls it), and (b) by the
// first start of a build whose migration window has ended (OpenForGame's migrationWindow, CarryOver.MIGRATION_WINDOW);
// its marker stays, so no later start snapshots the files again (EraseSnapshotFolders).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.UI;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
using UnityEngine.Android;
#endif

namespace WolfArena.App
{
    public sealed class FileStore : IFileStore, ISnapshotKeeper
    {
        public const string USER = "user://";
        /// The file whose presence says the snapshot was made (files/unity_snapshot_done; its first line names the
        /// snapshot folder, "" when none was), and, once it is erased, that it was (its ERASED line): either way no
        /// start snapshots the files again.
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
        /// How often the snapshot tries to open and read a file before it leaves it out (another program may hold it for
        /// a moment, storage that wears out reads it the second time), SNAPSHOT_RETRY_MS apart.
        public const int SNAPSHOT_OPEN_TRIES = 3;
        public const int SNAPSHOT_RETRY_MS = 100;
        /// The marker's line for a file the snapshot left out (it could not be read): "left out: <path below the
        /// files folder>". Nothing writes that file until a later start has copied it (a late copy).
        public const string LEFT_OUT = "left out: ";
        /// <snapshot folder>.late-<unix ms>/: a later start's copy of files the snapshot left out, made whole as the
        /// snapshot is (a .partial-<ms> folder first), or a save's .bak or .tmp it left out, moved there (SetAsideUnread);
        /// like the snapshot, never changed.
        public const string LATE = ".late-";
        /// The marker's line once the snapshot is erased: "erased: <unix ms> <why>", why BY_DELETE_MY_DATA or
        /// BY_WINDOW_END. From then on no start makes a snapshot or a late copy, and each start erases what an erase cut
        /// short left (EraseSnapshotFolders).
        public const string ERASED = "erased: ";
        /// Why the snapshot was erased: the player asked DELETE MY DATA (CarryOver.EraseSnapshot) ...
        public const string BY_DELETE_MY_DATA = "DELETE MY DATA";
        /// ... or this build's migration window has ended (PLAN 2.5b: CarryOver.MIGRATION_WINDOW false).
        public const string BY_WINDOW_END = "the migration window ended";

        /// A write of the game that failed (WriteBytes, WriteText: the phone's storage full, a file the system holds),
        /// with its user:// path; a refused write (a closed store, a missing folder, a snapshot file) is none. Raised on
        /// the thread that wrote; a listener that throws never breaks the write's answer. The mobile lane's PhoneHost
        /// counts them and tells the player when the phone's storage is full (App/Mobile/PhoneHost.cs).
        public static event Action<string> WriteFailed;

        /// Tests only: runs before each file is copied into the snapshot (or an unread .bak or .tmp moved beside it), with
        /// its user:// path; an exception thrown here is a copy that failed (a full phone).
        public static Action<string> SnapshotCopyHookForTests;
        /// Tests only: runs before each try to open a file for the snapshot, with its user:// path and the try (0,
        /// 1, ...); an exception thrown here is that try failing to open the file (one the phone cannot read now).
        public static Action<string, int> SnapshotOpenHookForTests;
        /// Tests only: runs before each read of a file for the snapshot (into its copy, then once more to check the copy),
        /// with its user:// path and how many of its bytes were read before; an exception thrown here is that read failing.
        public static Action<string, long> SnapshotReadHookForTests;
        /// Tests only: runs after each file is copied into the snapshot and before the copy is checked against the
        /// file, with its user:// path and the copy's full path (a test changes the copy: a copy that is not the file).
        public static Action<string, string> SnapshotCopiedHookForTests;
        /// Tests only: runs before each file of a snapshot is erased, with its path below the files folder; an exception
        /// thrown here is that file not erased (one that would not go, or the app stopped there).
        public static Action<string> SnapshotEraseHookForTests;

        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        // (game.gd write_json: where a new save is written first, and the old one's name once the new one takes its place)
        const string FIRST = ".tmp", BACKUP = ".bak";

        readonly string root;
        readonly ILog log;
        IClock clock;               // OpenForGame's (the erase's time in the marker); null: the system's
        string closedWhy;           // null: writes go ahead; else why nothing is written in this run
        bool closedLogged;
        // The files the snapshot left out and no later start has copied yet (paths below the folder): never written,
        // renamed or removed in this run; each refusal logged once.
        readonly HashSet<string> leftOut = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> leftOutSaid = new HashSet<string>(StringComparer.Ordinal);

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
        /// next start tries again) and the copy it began is removed: the files themselves are only ever read. A file
        /// that cannot be opened, or has a read error (SNAPSHOT_OPEN_TRIES tries), is left out and named in the marker, and
        /// the store never writes it until a later start has copied it (LeftOut). migrationWindow is the build's
        /// CarryOver.MIGRATION_WINDOW (RegisterPlatform hands it over; PLAN 2.5b): a build whose window has ended makes
        /// no snapshot, and its first start erases the one an earlier build made (the decision (b) of 10 Dec
        /// 2026), keeping the marker or writing one. Any start finishes an erase that was cut short.
        public static FileStore OpenForGame(string root, long versionCode, IClock clock, ILog log, bool migrationWindow = true)
        {
            var store = new FileStore(root, log) { closedWhy = "the snapshot of the Godot files is not made yet", clock = clock };
            StorageGate.SetCopy("");                        // (this start's own copy says)
            store.TakeSnapshot(versionCode, clock, migrationWindow);
            return store;
        }

        public string Root => root;

        /// The snapshot folder's name ("godot_snapshot_1002") once OpenForGame made or found it; null otherwise
        /// (and "" when an older marker does not name one).
        public string SnapshotFolder { get; private set; }

        /// True when this start made the snapshot (the app's first start); false when it was made before.
        public bool SnapshotMade { get; private set; }

        /// True once the snapshot is erased (DELETE MY DATA, or a build after the migration window; its marker says so),
        /// in this run or an earlier one: no start makes a snapshot or a late copy any more.
        public bool SnapshotErased { get; private set; }

        /// Why nothing is written in this run (the snapshot could not be made), or null when writes go ahead.
        public string ClosedWhy => closedWhy;

        /// The files (paths below the folder, in code point order) the snapshot left out and no start has copied
        /// since: the store never writes, renames or removes them in this run.
        public string[] LeftOut
        {
            get
            {
                var l = new List<string>(leftOut);
                l.Sort(CompareCodePoints);
                return l.ToArray();
            }
        }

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
        /// is the old one or the new one whole, never a part. The .tmp a save begins with puts one that cannot be read out of
        /// the way first (SetAsideUnread).
        public bool WriteBytes(string userPath, byte[] data)
        {
            FrameMarks.Set(FrameMarks.Save);
            if (data != null && leftOut.Count > 0 && Relative(userPath, out string first) && first.EndsWith(FIRST, StringComparison.Ordinal)
                && !leftOut.Contains(first.Substring(0, first.Length - FIRST.Length)))
                SetAsideUnread(first);
            if (data == null || !Writable("write", userPath, out string rel) || rel.Length == 0)
                return false;
            try
            {
                return WriteWhole(Full(rel), data);
            }
            catch (Exception)
            {
                TellWriteFailed(userPath);
                return false;
            }
        }

        static void TellWriteFailed(string userPath)
        {
            try
            {
                WriteFailed?.Invoke(userPath);
            }
            catch (Exception)
            {
                // (a listener's own trouble: the write's answer stands)
            }
        }

        /// DirAccess.rename_absolute: the file takes the new name, replacing a file there (one rename: the target is
        /// the old file or the new one, never neither). False when the source is missing or a folder, or the
        /// target's folder is missing. A save that becomes its .bak puts one that cannot be read out of the way first
        /// (SetAsideUnread).
        public bool Rename(string fromUserPath, string toUserPath)
        {
            if (!Writable("rename", fromUserPath, out string from) || from.Length == 0)
                return false;
            if (leftOut.Count > 0 && Relative(toUserPath, out string backup) && backup == from + BACKUP && File.Exists(Full(from)))
                SetAsideUnread(backup);
            if (!Writable("rename", toUserPath, out string to) || to.Length == 0)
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
                names.Sort(CompareCodePoints);
                return names.ToArray();
            }
            catch (Exception)
            {
                return new string[0];
            }
        }

        /// Godot's String order (operator <, as get_files_at sorts): by code point, which UTF-16 code units
        /// (StringComparer.Ordinal) are not: a character above U+FFFF (two surrogates, D800-DFFF) comes after
        /// U+E000-U+FFFF, not before them (Goldens/Save/filestore.json's folder case).
        static int CompareCodePoints(string a, string b)
        {
            int n = Math.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                char x = a[i], y = b[i];
                if (x == y)
                    continue;
                if (x >= 0xD800 && y >= 0xD800)
                {
                    x = (char)(x >= 0xE000 ? x - 0x800 : x + 0x2000);
                    y = (char)(y >= 0xE000 ? y - 0x800 : y + 0x2000);
                }
                return x < y ? -1 : 1;
            }
            return a.Length.CompareTo(b.Length);
        }

        // ---------------------------------------------------------------- Godot's text

        /// The text FileAccess.get_file_as_string gives for these bytes (Godot 4.7.2's String::utf8, proven on
        /// Goldens/Save/filestore.json): one UTF-8 byte order mark at the start is skipped; the text ends at the first
        /// NUL byte (so a file whose end a crash filled with zeros still reads as what came before); carriage returns
        /// stay. A broken sequence becomes U+FFFD: one for a byte that cannot start a sequence (80-BF, F8-FF); one for
        /// a lead whose second byte is outside its range (E0: A0-BF, ED: 80-9F, F0: 90-BF, F4: 80-8F, the others:
        /// 80-BF), whose whole sequence is an overlong form, a surrogate or above U+10FFFF, or which the end cuts short
        /// (each time the bytes after the lead are read again); and one for a sequence that a byte that is no
        /// continuation cuts short (that byte is read again). String::utf8 as FileAccess::get_file_as_string decodes
        /// (core/string/ustring.cpp, core/io/file_access.cpp). Ported from the Godot Engine, MIT: Copyright (c)
        /// 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel
        /// Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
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

        void TakeSnapshot(long versionCode, IClock clock, bool migrationWindow)
        {
            string name = SNAPSHOT_PREFIX + versionCode.ToString(CultureInfo.InvariantCulture);
            string marker = Full(SNAPSHOT_MARKER);
            bool marked = File.Exists(marker);
            string erasedBy = marked ? MarkerErased(marker) : null;
            if (erasedBy != null || !migrationWindow)
            {
                // The snapshot is erased (the marker says so: what an erase cut short left goes now), or goes now: this
                // build's migration window has ended (the decision (b)). Either way no snapshot is made, and no
                // late copy: the window's guards and its snapshot end together.
                string found = null;
                if (!marked)
                {
                    try
                    {
                        found = EarlierSnapshot();
                    }
                    catch (Exception)
                    {
                        // (no name for the lines: every godot_snapshot_* folder is erased all the same)
                    }
                }
                SnapshotFolder = marked ? MarkerFolder(marker) : found ?? "";
                Open();
                EraseSnapshotFolders(erasedBy ?? BY_WINDOW_END, true);
                return;
            }
            if (marked)
            {
                SnapshotFolder = MarkerFolder(marker);
                Open();
                log?.Print("[LoneWolf] snapshot " + (SnapshotFolder.Length > 0 ? SnapshotFolder : SNAPSHOT_MARKER) + " (made before)");
                CopyLate(marker, clock);
                return;
            }
            var made = new List<string>();                  // what this copy made, in order: removed again if it fails
            var unreadable = new List<string>();            // the files left out (paths below the folder)
            var tooDeep = new List<string>();               // the folders left out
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
                    CopyFolder(root, "", staging, 0, made, unreadable, tooDeep, ref files, ref bytes);
                    Directory.Move(staging, final);
                }
            }
            catch (Exception e)
            {
                RemoveCopy(made);
                closedWhy = "the snapshot of the Godot files could not be made (" + e.GetType().Name + ": " + e.Message + ")";
                StorageGate.SetCopy(StorageGate.NOT_COPIED);    // (the player is told, and buys nothing on a phone that keeps nothing)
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
                WriteMarker(marker, earlier + "\nmade before; its marker written later\n", "; the next start finds " + earlier + " and writes it");
                log?.Print("[LoneWolf] snapshot " + earlier + " (made before)");
                return;
            }
            SnapshotFolder = name;
            SnapshotMade = true;
            Open();
            var text = new StringBuilder(name + "\n" + Count(files, bytes) + "\n" + ms.ToString(CultureInfo.InvariantCulture) + "\n");
            foreach (string rel in unreadable)
            {
                leftOut.Add(rel);
                if (rel.IndexOf('\n') < 0 && rel.IndexOf('\r') < 0)      // (a name a line cannot hold is kept in this run only)
                    text.Append(LEFT_OUT).Append(rel).Append('\n');
            }
            WriteMarker(marker, text.ToString(), "; the next start finds " + name + " and writes it");
            log?.Print("[LoneWolf] snapshot " + name + ": " + Count(files, bytes));
            foreach (string rel in unreadable)
                log?.Warn("[LoneWolf] snapshot: " + rel + " could not be read; it is left as it is, and nothing writes it until a later start copies it");
            foreach (string rel in tooDeep)
                log?.Warn("[LoneWolf] snapshot: " + rel + "/ is deeper than " + SNAPSHOT_DEPTH.ToString(CultureInfo.InvariantCulture)
                          + " folders; it is left as it is");
        }

        /// A later start's part of the snapshot: each file the marker names as left out that is still there and has
        /// no late copy yet is copied (with its folders, checked byte for byte) into <snapshot>.late-<unix ms>/, made
        /// whole as the snapshot is; the snapshot itself is never changed. One that still cannot be read stays left
        /// out: nothing writes it in this run either. A copy that fails (a full phone) is removed again, and its files
        /// stay left out.
        void CopyLate(string marker, IClock clock)
        {
            if (string.IsNullOrEmpty(SnapshotFolder))
                return;
            var pending = new List<string>();
            foreach (string rel in LeftOutLines(marker))
            {
                if (File.Exists(Full(rel)) && !pending.Contains(rel) && !HasLateCopy(rel))
                    pending.Add(rel);
            }
            if (pending.Count == 0)
                return;
            string final = NewLateFolder(clock, out long ms);
            string staging = Staging(final, ms);
            var made = new List<string>();
            var copied = new List<string>();
            bool failed = false;
            try
            {
                Directory.CreateDirectory(staging);
                made.Add(staging);
                foreach (string rel in pending)
                {
                    if (CopyFile(Full(rel), PlaceIn(staging, rel, made), USER + rel, made) >= 0)
                        copied.Add(rel);
                }
                if (copied.Count > 0)
                    Directory.Move(staging, final);
                else
                    RemoveCopy(made);
            }
            catch (Exception e)
            {
                RemoveCopy(made);
                copied.Clear();
                failed = true;
                StorageGate.SetCopy(StorageGate.NOT_COPIED);    // (what those files hold is not saved in this run)
                log?.Error("[LoneWolf] snapshot: the late copy failed: " + e.GetType().Name + ": " + e.Message);
            }
            foreach (string rel in pending)
            {
                if (copied.Contains(rel))
                {
                    log?.Print("[LoneWolf] snapshot: " + rel + " copied late into " + Path.GetFileName(final));
                    continue;
                }
                leftOut.Add(rel);
                log?.Warn("[LoneWolf] snapshot: " + rel + (failed ? " was not copied" : " could not be read again")
                          + "; nothing writes it until a later start copies it");
            }
        }

        /// A late copy's folder that is not there yet (nor one half made): <snapshot>.late-<unix ms>, from now on.
        string NewLateFolder(IClock clock, out long ms)
        {
            ms = clock != null ? clock.UnixMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string final = Full(SnapshotFolder + LATE + ms.ToString(CultureInfo.InvariantCulture));
            while (Directory.Exists(final) || File.Exists(final) || Directory.Exists(Staging(final, ms)) || File.Exists(Staging(final, ms)))
                final = Full(SnapshotFolder + LATE + (++ms).ToString(CultureInfo.InvariantCulture));
            return final;
        }

        /// The full path of the file `rel` (a path below the files folder) in `folder`, the folders it lies in made there.
        static string PlaceIn(string folder, string rel, List<string> made)
        {
            string[] parts = rel.Split('/');
            for (int k = 0; k < parts.Length - 1; k++)
            {
                folder = Path.Combine(folder, parts[k]);
                if (!Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                    made.Add(folder);
                }
            }
            return Path.Combine(folder, parts[parts.Length - 1]);
        }

        /// The .tmp or the .bak that an earlier save left behind, as the next one needs its place (game.gd write_json), when
        /// the snapshot left it out: it goes into a late copy's folder of its own as it is. The save beside it reads well, so
        /// nothing says that anything is wrong, and no start may ever read this file again: held back, it would keep that save
        /// from being written for good. A rename reads nothing of it and needs no room, so nothing of the Godot game's is
        /// written over. Where it cannot be done the file stays left out where it is, and the save is refused.
        void SetAsideUnread(string rel)
        {
            if (closedWhy != null || !leftOut.Contains(rel) || string.IsNullOrEmpty(SnapshotFolder))
                return;
            var made = new List<string>();
            try
            {
                SnapshotCopyHookForTests?.Invoke(USER + rel);
                string late = NewLateFolder(clock, out _);
                Directory.CreateDirectory(late);
                made.Add(late);
                File.Move(Full(rel), PlaceIn(late, rel, made));
                leftOut.Remove(rel);
                log?.Print("[LoneWolf] snapshot: " + rel + ", which could not be read, is kept as it is in " + Path.GetFileName(late));
            }
            catch (Exception e)
            {
                RemoveCopy(made);
                if (!leftOutSaid.Contains(rel))         // (once: the refusal that follows is said once too)
                    log?.Error("[LoneWolf] snapshot: " + rel + " could not be moved: " + e.GetType().Name + ": " + e.Message);
            }
        }

        /// The files the marker names as left out (its LEFT_OUT lines), as paths below the folder.
        static List<string> LeftOutLines(string marker)
        {
            var rels = new List<string>();
            try
            {
                foreach (string line in GodotText(File.ReadAllBytes(marker)).Split('\n'))
                {
                    if (line.StartsWith(LEFT_OUT, StringComparison.Ordinal) && Relative(USER + line.Substring(LEFT_OUT.Length), out string rel)
                        && rel.Length > 0 && !InSnapshot(rel))
                        rels.Add(rel);
                }
            }
            catch (Exception)
            {
                // (a marker that cannot be read names none)
            }
            return rels;
        }

        /// Whether a late copy (<snapshot>.late-<digits>/) holds this file (a folder that cannot be listed: none does).
        bool HasLateCopy(string rel)
        {
            string prefix = SnapshotFolder + LATE;
            try
            {
                foreach (string d in Directory.GetDirectories(root))
                {
                    string n = Path.GetFileName(d);
                    if (n.StartsWith(prefix, StringComparison.Ordinal) && AllDigits(n, prefix.Length) && File.Exists(Path.Combine(d, rel)))
                        return true;
                }
            }
            catch (Exception)
            {
                // (none found: the file is copied again, or stays left out)
            }
            return false;
        }

        static bool AllDigits(string s, int from)
        {
            if (from >= s.Length)
                return false;
            for (int k = from; k < s.Length; k++)
            {
                if (s[k] < '0' || s[k] > '9')
                    return false;
            }
            return true;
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

        /// Whether a folder at the top of the files folder is one the engine fills again by itself (CLEAR CACHE's
        /// CacheCleaner.CACHE_DIRS): no file in it is the player's.
        static bool IsCache(string folder) => CacheCleaner.CACHE_DIRS.Contains(folder);

        /// Copies every file of srcDir (and of the folders below it) into dstDir, checking each copy byte for byte.
        /// At the top the snapshots (and copies being made), the marker and the engine's caches (IsCache) are left out.
        /// A file that cannot be opened, or read to its end, is left out and listed in unreadable (the game cannot read it
        /// either), a folder too deep in tooDeep; anything else that goes wrong throws.
        void CopyFolder(string srcDir, string relDir, string dstDir, int depth, List<string> made, List<string> unreadable,
            List<string> tooDeep, ref long files, ref long bytes)
        {
            var names = new List<string>(Directory.GetFiles(srcDir));
            names.Sort(CompareCodePoints);
            foreach (string src in names)
            {
                string n = Path.GetFileName(src);
                string rel = relDir.Length == 0 ? n : relDir + "/" + n;
                if (relDir.Length == 0 && InSnapshot(n))
                    continue;
                if (IsLink(src))
                    continue;
                SnapshotCopyHookForTests?.Invoke(USER + rel);
                long length = CopyFile(src, Path.Combine(dstDir, n), USER + rel, made);
                if (length < 0)
                {
                    unreadable.Add(rel);
                    continue;
                }
                files++;
                bytes += length;
            }
            var folders = new List<string>(Directory.GetDirectories(srcDir));
            folders.Sort(CompareCodePoints);
            foreach (string sub in folders)
            {
                string n = Path.GetFileName(sub);
                if ((relDir.Length == 0 && (InSnapshot(n) || IsCache(n))) || IsLink(sub))
                    continue;
                if (depth + 1 > SNAPSHOT_DEPTH)
                {
                    tooDeep.Add(relDir.Length == 0 ? n : relDir + "/" + n);
                    continue;
                }
                string dst = Path.Combine(dstDir, n);
                Directory.CreateDirectory(dst);
                made.Add(dst);
                CopyFolder(sub, relDir.Length == 0 ? n : relDir + "/" + n, dst, depth + 1, made, unreadable, tooDeep, ref files, ref bytes);
            }
        }

        /// The old game's file itself could not be opened or read (its copy's trouble is any other exception).
        sealed class UnreadableException : Exception
        {
            public UnreadableException(Exception why) : base(why.Message, why) { }
        }

        /// Copies the file src to dst (a new file) and checks the copy byte for byte: returns its length, or -1 when
        /// the file cannot be read in SNAPSHOT_OPEN_TRIES tries, SNAPSHOT_RETRY_MS apart: it does not open, or it opens
        /// and a read of it fails (storage that wears out). Then no part of a copy is left. A copy that is not the file,
        /// or anything else that goes wrong (a full phone), throws.
        static long CopyFile(string src, string dst, string userPath, List<string> made)
        {
            made.Add(dst);
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    return CopyOnce(src, dst, userPath, attempt);
                }
                catch (UnreadableException)
                {
                    if (File.Exists(dst))
                        File.Delete(dst);                   // (what came over before the read that failed)
                    if (attempt + 1 >= SNAPSHOT_OPEN_TRIES)
                        return -1;
                    Thread.Sleep(SNAPSHOT_RETRY_MS);
                }
            }
        }

        static long CopyOnce(string src, string dst, string userPath, int attempt)
        {
            using (FileStream input = OpenOld(src, userPath, attempt))
            using (var output = new FileStream(dst, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                long total = 0;
                for (int n; (n = ReadOld(input, buffer, userPath, total)) > 0; total += n)
                    output.Write(buffer, 0, n);
            }
            SnapshotCopiedHookForTests?.Invoke(userPath, dst);
            long length = SameFile(src, dst, userPath);
            if (length < 0)
                throw new IOException("the copy of " + userPath.Substring(USER.Length) + " is not the file");
            return length;
        }

        /// The old game's file opened for reading (with its userPath for its copy, without one for the check of it);
        /// UnreadableException when it does not open.
        static FileStream OpenOld(string src, string userPath = null, int attempt = 0)
        {
            try
            {
                if (userPath != null)
                    SnapshotOpenHookForTests?.Invoke(userPath, attempt);
                return new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            }
            catch (Exception e)
            {
                throw new UnreadableException(e);
            }
        }

        /// The next bytes of the old game's file, as many as fit in `buffer` (fewer only at its end), after the `before`
        /// ones read already; UnreadableException when the read fails.
        static int ReadOld(Stream input, byte[] buffer, string userPath, long before)
        {
            try
            {
                SnapshotReadHookForTests?.Invoke(userPath, before);
                return ReadFully(input, buffer);
            }
            catch (Exception e)
            {
                throw new UnreadableException(e);
            }
        }

        /// The length of the old game's file and of its copy when both hold the same bytes, else -1.
        static long SameFile(string old, string copy, string userPath)
        {
            using (FileStream fa = OpenOld(old))
            using (var fb = new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (fa.Length != fb.Length)
                    return -1;
                var ba = new byte[81920];
                var bb = new byte[81920];
                long total = 0;
                while (true)
                {
                    int na = ReadOld(fa, ba, userPath, total);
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

        /// Writes the marker whole (WriteWhole); when it cannot, says so with `otherwise` (what follows from that).
        bool WriteMarker(string marker, string text, string otherwise)
        {
            try
            {
                if (!WriteWhole(marker, Utf8.GetBytes(text)))
                    throw new IOException("not written");
                return true;
            }
            catch (Exception e)
            {
                log?.Warn("[FileStore] " + SNAPSHOT_MARKER + " could not be written (" + e.Message + ")" + otherwise);
                return false;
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

        static string FileCount(int files) => files.ToString(CultureInfo.InvariantCulture) + (files == 1 ? " file" : " files");

        // ---------------------------------------------------------------- the erase (the decision of 10 Dec 2026)

        /// DELETE MY DATA's erase of the snapshot (ISnapshotKeeper, implemented here alone and explicitly: only
        /// CarryOver.EraseSnapshot calls it, the last step of the ui lane's port of settings_account.gd run_delete). The
        /// one exception to PLAN 2.5a the player asks for: DELETE_TEXT promises to delete everything Wolf Arena keeps on
        /// the phone, and the snapshot holds the Godot game's profile, settings, identity key, friends and chats.
        /// EraseSnapshotFolders erases every godot_snapshot_* folder and keeps the marker, so the next start takes nothing
        /// of the new guest's for the Godot game's. Returns how many files went. A run whose snapshot could not be made
        /// writes nothing (DELETE MY DATA removes no save there either): then this erases nothing, and its refusal is
        /// logged with the run's first.
        int ISnapshotKeeper.EraseSnapshotForDeleteMyData()
        {
            if (closedWhy != null)
            {
                if (!closedLogged)
                {
                    closedLogged = true;
                    log?.Error("[FileStore] nothing is written in this run: " + closedWhy + " (first refused: erase the snapshot)");
                }
                return 0;
            }
            if (SnapshotFolder == null)
            {
                string marker = Full(SNAPSHOT_MARKER);
                SnapshotFolder = File.Exists(marker) ? MarkerFolder(marker) : "";
            }
            return EraseSnapshotFolders(BY_DELETE_MY_DATA, false);
        }

        /// Erases the snapshot, the one exception to PLAN 2.5a: called by DELETE MY DATA's erase and by OpenForGame (a
        /// build whose migration window has ended, or a start after an erase), nothing else
        /// (SnapshotTests.NothingButDeleteMyDataAndTheWindowsEndReachesTheErase). First the marker says so (ERASED, when
        /// and why; a marker that already does is kept as it is), so a start after an erase cut short (the app stopped,
        /// a file that would not go) finishes it, and no start makes a snapshot or a late copy again; then every file
        /// and folder at the top whose name starts with godot_snapshot_ (the snapshot, its late copies, a copy left half
        /// made; any letter case, as InSnapshot) is removed, a link as itself and never what it points to; then no file
        /// is held back from the game's writes for a snapshot any more (LeftOut). The game's own writes still refuse
        /// every snapshot path and the marker. atStart: OpenForGame's (its line says "erased before" when the marker
        /// already did). Returns how many files went.
        int EraseSnapshotFolders(string why, bool atStart)
        {
            string marker = Full(SNAPSHOT_MARKER);
            string before = File.Exists(marker) ? MarkerErased(marker) : null;
            if (before == null)
            {
                long ms = clock != null ? clock.UnixMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                WriteMarker(marker, (SnapshotFolder ?? "") + "\n" + ERASED + ms.ToString(CultureInfo.InvariantCulture) + " " + why + "\n",
                    "; the snapshot is erased all the same, and a later start may copy the files into a snapshot again");
            }
            int files = 0, filesLeft = 0;
            string firstLeft = null;
            var top = new List<string>();
            try
            {
                foreach (string entry in Directory.GetFileSystemEntries(root))
                {
                    if (Path.GetFileName(entry).StartsWith(SNAPSHOT_PREFIX, StringComparison.OrdinalIgnoreCase))
                        top.Add(entry);
                }
            }
            catch (Exception e)
            {
                firstLeft = "the files folder (" + e.GetType().Name + ": " + e.Message + ")";
            }
            top.Sort(CompareCodePoints);
            foreach (string entry in top)
                files += RemoveTree(entry, ref filesLeft, ref firstLeft);
            leftOut.Clear();
            leftOutSaid.Clear();
            SnapshotErased = true;
            string named = string.IsNullOrEmpty(SnapshotFolder) ? "" : " " + SnapshotFolder;
            if (atStart && before != null)
                log?.Print("[LoneWolf] snapshot" + named + " erased before (" + before + ")"
                           + (files == 0 ? "" : "; " + FileCount(files) + " it left " + (files == 1 ? "is" : "are") + " erased now"));
            else if (named.Length == 0 && files == 0 && firstLeft == null)
                log?.Print("[LoneWolf] snapshot: none (" + why + ")");
            else
                log?.Print("[LoneWolf] snapshot" + named + " erased (" + why + "): " + FileCount(files));
            if (firstLeft != null)
                log?.Error("[LoneWolf] snapshot: " + (filesLeft > 0 ? FileCount(filesLeft) : "a folder") + " could not be erased (first: "
                           + firstLeft + "); the next start erases " + (filesLeft > 1 ? "them" : "it"));
            return files;
        }

        /// Removes the file or folder `full` (a path below the files folder) with all it holds, the deepest first, and
        /// a link as itself (never what it points to). Returns how many files went; a file that would not go counts in
        /// filesLeft, and the first thing that would not go is firstLeft (its path below the files folder).
        int RemoveTree(string full, ref int filesLeft, ref string firstLeft)
        {
            string rel = full.Substring(root.Length + 1).Replace('\\', '/');
            if (IsLink(full))
            {
                if (!RemoveLink(full))
                    firstLeft = firstLeft ?? rel;
                return 0;
            }
            if (Directory.Exists(full))
            {
                var inside = new List<string>();
                try
                {
                    inside.AddRange(Directory.GetFileSystemEntries(full));
                }
                catch (Exception)
                {
                    firstLeft = firstLeft ?? rel;
                    return 0;
                }
                inside.Sort(CompareCodePoints);
                int files = 0;
                foreach (string entry in inside)
                    files += RemoveTree(entry, ref filesLeft, ref firstLeft);
                try
                {
                    Directory.Delete(full, false);
                }
                catch (Exception)
                {
                    firstLeft = firstLeft ?? rel;
                }
                return files;
            }
            if (!File.Exists(full))
                return 0;                                   // (gone meanwhile)
            try
            {
                SnapshotEraseHookForTests?.Invoke(rel);
                File.Delete(full);
                return 1;
            }
            catch (Exception)
            {
                filesLeft++;
                firstLeft = firstLeft ?? rel;
                return 0;
            }
        }

        /// Removes a link itself, never what it points to: unlink, or for a link to a folder the runtime's own way
        /// (Mono's Directory.Delete unlinks a link); true once no link is there.
        static bool RemoveLink(string full)
        {
            try
            {
                File.Delete(full);
            }
            catch (Exception)
            {
                try
                {
                    Directory.Delete(full, false);
                }
                catch (Exception)
                {
                    // (still there: said by the caller)
                }
            }
            return !IsLink(full);
        }

        /// The erase the marker records: its ERASED line's why (after the time; "" when it names none), or null when it
        /// records none or cannot be read (then no erase is known, and the snapshot stays as it is).
        static string MarkerErased(string marker)
        {
            try
            {
                foreach (string line in GodotText(File.ReadAllBytes(marker)).Split('\n'))
                {
                    if (!line.StartsWith(ERASED, StringComparison.Ordinal))
                        continue;
                    string rest = line.Substring(ERASED.Length);
                    int space = rest.IndexOf(' ');
                    return space < 0 ? "" : rest.Substring(space + 1).TrimEnd('\r');
                }
            }
            catch (Exception)
            {
                // (none known)
            }
            return null;
        }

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
        /// each logged as an error: a port bug), never a file the snapshot left out and has no copy of yet (each
        /// such path's first refusal logged), and nothing while the store is closed (the first refusal logged).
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
            if (leftOut.Contains(rel))
            {
                if (leftOutSaid.Add(rel))
                    log?.Error("[FileStore] refused: " + op + " " + rel + " (the snapshot has no copy of it yet: PLAN 2.5a)");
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
                {
                    f.Write(data, 0, data.Length);
                    // On the storage itself before the rename (fsync; the mobile lane): a phone that loses power right
                    // after it never finds an empty file in the save's place (f2fs and ext4 may hold the bytes in
                    // memory for seconds after a write).
                    f.Flush(true);
                }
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

#if UNITY_ANDROID && !UNITY_EDITOR
        static long installedCode;      // (the PackageManager's answer: it cannot change while the app runs)
#endif

        /// The installed app's versionCode (the PackageManager's, asked once a run) on an Android phone: the number in the
        /// snapshot folder's name and in the crash reports. BuildInfo.UnityVersionCode anywhere else or when the call fails.
        public static long InstalledVersionCode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (installedCode > 0)
                return installedCode;
            try
            {
                AndroidJavaObject context = AndroidApplication.currentContext;
                using (AndroidJavaObject packages = context.Call<AndroidJavaObject>("getPackageManager"))
                using (AndroidJavaObject info = packages.Call<AndroidJavaObject>("getPackageInfo", context.Call<string>("getPackageName"), 0))
                    return installedCode = info.Get<int>("versionCode");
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
