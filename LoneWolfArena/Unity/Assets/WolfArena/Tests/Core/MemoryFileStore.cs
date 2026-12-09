// The shared IFileStore fake for every lane's tests: Godot 4.7.2's user:// in memory, keeping IFileStore's contract
// (Services.cs) as the game's store (the data lane's FileStore) does, checked by FileStoreContract and step by
// step against Godot's own Goldens/Core/files.json (MemoryFileStoreTests):
//   - Paths are user:// paths: '\' reads as '/', empty and "." parts are dropped, so a file's key in Files is
//     its plain path ("user://a/b.json"); a path that is not user:// (null too) or has a ".." part is refused.
//   - WriteText is UTF-8 without a byte order mark (store_string); a write replaces the file, and fails (false,
//     quietly) where Godot's FileAccess.open(WRITE) fails: into a folder that is not there, onto a folder; and
//     for a null text or null bytes (as the game's store: nothing is written).
//   - ReadText is FileAccess.get_as_text(): a byte order mark skipped, a NUL byte ends the text, each bad UTF-8
//     part one U+FFFD (GStr.FromUtf8); null for a file that is not there or a folder. ReadBytes is the bytes.
//   - Exists is FileAccess.file_exists: files only (a folder is not one).
//   - Rename (DirAccess.rename_absolute) replaces its target; a file renamed to itself is OK and unchanged; a
//     source that is not there fails, and so does a target in a folder that is not there or onto a folder.
//   - Remove (DirAccess.remove_absolute) removes a file; a folder (an empty one too: Godot would remove that)
//     or anything else fails, as in the game's store.
//   - List (DirAccess.get_files_at) gives the names of the files in the folder, sorted by code point as Godot
//     sorts, without folders and without hidden files (a name starting with "."); a folder that is not there
//     gives none and logs nothing (Godot prints "Couldn't open directory at path "<path>"."; the game's store
//     does not).
// Folders: user:// is always there; another folder is there once MakeDir made it or a file is in it (a test may
// put files in Files directly, under their plain paths); one that had a file stays when the file goes, as on disk.
//
// The levers the lanes' tests use: FailWrite and FailRead (by path) and FailRename (by source) make those calls
// fail as IFileStore's contract says (false, null); CutWrite keeps only the first half of what is written to a
// path and says it worked (a write cut short that nobody noticed); ReadBack, when set, changes what ReadText
// gives (a store that reads back other bytes); Throws, when set, makes a call throw an IOException where it says
// true for (op, path), op being "exists", "read" (ReadText, ReadBytes), "write", "rename" (by source), "remove"
// or "list": an I/O error the contract does not allow, which the code under test must survive. Ops lists every
// call that changes a file, in order, also one that then fails or throws: "write <path>", "rename <from> <to>",
// "remove <path>". Text, Bytes, Paths, PathsStarting and Snapshot read the files without touching Ops or the
// levers.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WolfArena.Core.Tests
{
    public sealed class MemoryFileStore : IFileStore
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        const string USER = "user://";

        /// Every file: its plain path ("user://a.json") -> bytes, in ordinal order. The levers below name files by
        /// their plain paths too; Ops and Throws see the paths as the calls gave them.
        public readonly SortedDictionary<string, byte[]> Files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        /// The folders made (MakeDir) or left behind by a file that went; "user://chats", no "/" at the end.
        public readonly SortedSet<string> Folders = new SortedSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailWrite = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRead = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRename = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> CutWrite = new HashSet<string>(StringComparer.Ordinal);
        public readonly List<string> Ops = new List<string>();
        public Func<string, string, string> ReadBack;
        public Func<string, string, bool> Throws;

        /// Where user:// would be on disk (only Abs uses it).
        public string Root { get; set; } = "memory";

        /// ProjectSettings.globalize_path, as the game's store: "user://a.json" -> Root + "/a.json"; any other path
        /// (null too) as it is.
        public string Abs(string userPath) =>
            userPath != null && userPath.StartsWith(USER, StringComparison.Ordinal) ? Root + "/" + userPath.Substring(USER.Length) : userPath;

        public bool Exists(string userPath)
        {
            Throw("exists", userPath ?? "");
            string p = Plain(userPath);
            return p != null && Files.ContainsKey(p);
        }

        public string ReadText(string userPath)
        {
            Throw("read", userPath ?? "");
            string p = Plain(userPath);
            if (p == null || FailRead.Contains(p) || !Files.TryGetValue(p, out byte[] b)) return null;
            string text = GStr.FromUtf8(b);
            return ReadBack != null ? ReadBack(p, text) : text;
        }

        public byte[] ReadBytes(string userPath)
        {
            Throw("read", userPath ?? "");
            string p = Plain(userPath);
            if (p == null || FailRead.Contains(p) || !Files.TryGetValue(p, out byte[] b)) return null;
            return (byte[])b.Clone();
        }

        public bool WriteText(string userPath, string text) => WriteBytes(userPath, text == null ? null : GStr.Utf8(text));

        public bool WriteBytes(string userPath, byte[] data)
        {
            string given = userPath ?? "";
            Ops.Add("write " + given);
            Throw("write", given);
            string p = Plain(userPath);
            if (data == null || p == null || FailWrite.Contains(p) || !CanHoldFile(p)) return false;
            byte[] kept = (byte[])data.Clone();
            if (CutWrite.Contains(p)) Array.Resize(ref kept, kept.Length / 2);
            Files[p] = kept;
            return true;
        }

        public bool Rename(string fromUserPath, string toUserPath)
        {
            string givenFrom = fromUserPath ?? "";
            Ops.Add("rename " + givenFrom + " " + (toUserPath ?? ""));
            Throw("rename", givenFrom);
            string from = Plain(fromUserPath), to = Plain(toUserPath);
            if (from == null || to == null || FailRename.Contains(from) || !Files.TryGetValue(from, out byte[] b)) return false;
            if (string.Equals(from, to, StringComparison.Ordinal)) return true;
            if (!CanHoldFile(to)) return false;
            Files.Remove(from);
            KeepFolder(Parent(from));
            Files[to] = b;
            return true;
        }

        public bool Remove(string userPath)
        {
            string given = userPath ?? "";
            Ops.Add("remove " + given);
            Throw("remove", given);
            string p = Plain(userPath);
            if (p == null || !Files.Remove(p)) return false;
            KeepFolder(Parent(p));
            return true;
        }

        public string[] List(string userDirPath)
        {
            Throw("list", userDirPath ?? "");
            string dir = Plain(userDirPath);
            if (dir == null || !FolderExists(dir)) return new string[0];
            var names = new List<string>();
            foreach (string p in Files.Keys)
            {
                if (!string.Equals(Parent(p), dir, StringComparison.Ordinal)) continue;
                string name = NameIn(p, dir);
                if (name.Length > 0 && name[0] != '.') names.Add(name);
            }
            names.Sort(CompareCodePoints);
            return names.ToArray();
        }

        // --- for the tests ---------------------------------------------------------------------------------------

        /// DirAccess.make_dir_absolute(dir): makes a folder in a folder that is there; false when it is there
        /// already (or a file has its name), its own folder is not, or the path is refused (IFileStore's rules).
        public bool MakeDir(string userDirPath)
        {
            string dir = Plain(userDirPath);
            if (dir == null || IsRoot(dir) || FolderExists(dir) || Files.ContainsKey(dir) || !FolderExists(Parent(dir))) return false;
            Folders.Add(dir);
            return true;
        }

        /// A file's text as it is (UTF-8, a byte order mark kept as U+FEFF); null when there is no such file.
        public string Text(string userPath) =>
            userPath != null && Files.TryGetValue(userPath, out byte[] b) ? Utf8.GetString(b) : null;

        /// A file's bytes (a copy); null when there is no such file.
        public byte[] Bytes(string userPath) =>
            userPath != null && Files.TryGetValue(userPath, out byte[] b) ? (byte[])b.Clone() : null;

        /// The paths of the files there are now, in ordinal order.
        public List<string> Paths() => new List<string>(Files.Keys);

        /// The paths that start with `start`, in ordinal order.
        public List<string> PathsStarting(string start)
        {
            var found = new List<string>();
            foreach (string p in Files.Keys)
            {
                if (p.StartsWith(start, StringComparison.Ordinal)) found.Add(p);
            }
            return found;
        }

        /// A copy of every file (path -> bytes), to compare after a step.
        public SortedDictionary<string, byte[]> Snapshot()
        {
            var copy = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> e in Files) copy[e.Key] = (byte[])e.Value.Clone();
            return copy;
        }

        /// Godot's order of two names (String's operator <): by code point, where C#'s ordinal order puts an
        /// emoji (a surrogate pair) before U+E000..U+FFFF.
        public static int CompareCodePoints(string a, string b) => GodotJson.CompareCodePoints(a, b);

        // --- paths -----------------------------------------------------------------------------------------------

        void Throw(string op, string path)
        {
            if (Throws != null && Throws(op, path)) throw new IOException("MemoryFileStore.Throws: " + op + " " + path);
        }

        /// A path's plain form, as the game's store reads it (FileStore.Relative): "user://" and its parts, '\'
        /// read as '/', empty and "." parts dropped ("user://a//./b.json" is "user://a/b.json", "user://x/" is
        /// "user://x", "user://" stays); null for a path that is not user:// or has a ".." part.
        public static string Plain(string userPath)
        {
            if (userPath == null || !userPath.StartsWith(USER, StringComparison.Ordinal)) return null;
            var kept = new List<string>();
            foreach (string part in userPath.Substring(USER.Length).Replace('\\', '/').Split('/'))
            {
                if (part.Length == 0 || part == ".") continue;
                if (part == "..") return null;
                kept.Add(part);
            }
            return USER + string.Join("/", kept);
        }

        // The folder a plain path is in: "user://a/b.txt" -> "user://a", "user://b.txt" -> "user://" (the root).
        static string Parent(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash < USER.Length ? USER : path.Substring(0, slash);
        }

        // A plain path's name in its folder dir (Parent(path)).
        static string NameIn(string path, string dir) => path.Substring(IsRoot(dir) ? dir.Length : dir.Length + 1);

        static bool IsRoot(string dir) => dir == USER;

        bool FolderExists(string dir) => IsRoot(dir) || Folders.Contains(dir) || HasChildren(dir);

        bool HasChildren(string dir)
        {
            string prefix = IsRoot(dir) ? dir : dir + "/";
            foreach (string p in Files.Keys)
            {
                if (p.StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            foreach (string f in Folders)
            {
                if (f.StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // A file can be at path: it has a name, no folder has that path, and its folder is there.
        bool CanHoldFile(string path)
        {
            string dir = Parent(path);
            return NameIn(path, dir).Length > 0 && !Folders.Contains(path) && !HasChildren(path) && FolderExists(dir);
        }

        void KeepFolder(string dir)
        {
            if (!IsRoot(dir)) Folders.Add(dir);
        }
    }
}
