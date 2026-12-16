// Not in Godot: PLAN 2.5's carry-over rules on the files scripts/server_api.gd (pin 19eeff1) keeps on this phone
// (user://server_recovery.json, user://server_bonus.json, user://server_last_order.json), which Godot reads and
// writes with game.gd's read_json and write_json (GameCode) each time it needs them; with the integrator's D2 of
// 10 Dec for a new recovery code and a new order (Write's mustSurvive).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server
{
    /// <summary>
    /// The server part's files on this phone, read and written as game.gd's read_json and write_json do
    /// (CarryOver.ReadJson: the file, else its .bak, else nothing; GameState.WriteJson: Godot's bytes through a checked
    /// .tmp, the old file kept as .bak), with PLAN 2.5's carry-over rules on top:
    /// - A file (or its .bak) that exists but does not read as a JSON object is quarantined the first time it is read
    ///   (CarryOver.Quarantine: a copy, "[LoneWolf] unreadable <file> <why>", a line in CarryOver.Lines) and, in the
    ///   migration window, is READ-ONLY for the rest of the run: never moved to .bak or deleted, as a recovery code or
    ///   an open order may be the only record of a player's money. What the game writes to it meanwhile is kept in
    ///   memory for this run only (the log says so once); its reads give that, else what could be read when it was
    ///   quarantined (the .bak's, else nothing). The next run reads the file again.
    /// - The integrator's D2 (10 Dec), for a write that must survive a restart (mustSurvive: a NEW recovery code,
    ///   ServerApi.KeepRecovery; a NEW order, ServerApi.KeepOrder): once every file of such a hold that could not be
    ///   read and is still there (the file, its .bak or both) has a quarantine copy with exactly its bytes, read back
    ///   at the write, the data is written to the file IN PLACE: Godot's bytes through a checked .tmp that then takes
    ///   the file's name in one rename, the file NOT moved to .bak first as write_json moves it (the .bak is left as it
    ///   was) and the copies never touched (only DELETE MY DATA's CarryOver.EraseCopies removes them). The hold then
    ///   goes: the file is the game's again, read, written and deleted as Godot does, and each file that could not be
    ///   read lives on in its checked copy. Without such a copy, or when that write fails, the rule above holds (this
    ///   run only, the log says why once). A newer version's hold (below), every other write (a state the server said,
    ///   the welcome bonus's file) and every Drop keep the rule above.
    /// - The keys a file holds that a write does not set (a later version's) are written back with it, but those the
    ///   write names as replaced (an older layout's this build moves on from).
    /// - PLAN 2.5c's version gate, for a file that says its version (a VersionGate: user://server_last_order.json's
    ///   "v"): one newer than this build writes is quarantined (a copy) the first time it is read and is READ-ONLY for
    ///   the rest of the run, migration window or not: this build never writes it with a lower version (as above,
    ///   what it writes meanwhile is kept in memory for this run only; D2 too).
    /// - A hold lasts while there is a file to keep: once the file and its .bak are both gone (DELETE MY DATA:
    ///   ServerApi.Forget, then the port of settings_account.gd erase_files deletes every save at the top of user://
    ///   and CarryOver.EraseCopies the copies), the next read lets the hold go and reads the folder again as Godot
    ///   does (nothing: what this run kept in memory was the deleted account's), and the next write writes the file
    ///   as on a first run. So a new account's one-time recovery code, its BUY COINS orders and its shown welcome
    ///   bonus are on this phone at once, as in Godot (the data lane's rule 2 in Tools/ported_from/data.txt;
    ///   GameState.AfterDeleteMyData does the same for the settings and the profile). A file or .bak still there (a
    ///   store that refused the deletion, or one that throws) keeps the hold.
    /// Every other read goes to the file, as Godot's does. With no file store (tests of the requests only): nothing
    /// is read, nothing is written.
    /// </summary>
    internal sealed class SaveFiles
    {
        readonly IFileStore files;
        readonly IClock clock;
        readonly ILog log;
        /// The files this run could not read (by user path): quarantined once, then read from here.
        readonly Dictionary<string, Held> held = new Dictionary<string, Held>(StringComparer.Ordinal);

        sealed class Held
        {
            public GDict Data;                       // what this run reads instead of the file
            public bool ReadOnly;                    // the migration window, or a newer version's file: never changed
            public bool Newer;                       // a newer version's file (the version gate): no D2 either
            /// The files of the hold that could not be read, as Read found them (the file, its .bak or both): D2 writes
            /// only once each one still there has a copy with exactly its bytes.
            public List<string> Unreadable = new List<string>();
            /// The lines this hold logged, each once (a later hold of the same file says them again).
            public readonly HashSet<string> Said = new HashSet<string>(StringComparer.Ordinal);
        }

        const double TwoTo63 = 9223372036854775808.0;

        public SaveFiles(IFileStore files, IClock clock, ILog log)
        {
            this.files = files;
            this.clock = clock;
            this.log = log;
        }

        /// read_json(path): the file's JSON object, else its .bak's, else an empty one (the caller's own copy). With a
        /// gate, a file of a newer version than gate.Known is held read-only from here on (quarantined once). A hold
        /// whose file and .bak are both gone is let go first, and the folder read again (the class's summary).
        public GDict Read(string path, VersionGate gate = null)
        {
            if (files == null)
                return new GDict();
            if (held.TryGetValue(path, out Held h))
            {
                if (!Gone(path))
                    return h.Data.Duplicate(true);
                held.Remove(path);
                if (h.ReadOnly)
                    log?.Print("[LoneWolf] " + Name(path) + " and its .bak are gone: no longer read-only (written again from now on)");
            }
            GDict data = CarryOver.ReadJson(files, clock, log, path, out bool unreadable, out string readFrom);
            if (unreadable)
                held[path] = new Held { Data = data.Duplicate(true), ReadOnly = CarryOver.MIGRATION_WINDOW, Unreadable = UnreadableOf(path, readFrom) };
            if (gate != null && readFrom.Length > 0)
            {
                object version = data.Get(gate.Key, 1L);
                long read = GateVersion(version);
                if (!CarryOver.MayWrite(read, gate.Known))
                {
                    string shown = version is double big && big >= TwoTo63
                        ? big.ToString("R", CultureInfo.InvariantCulture) : read.ToString(CultureInfo.InvariantCulture);
                    CarryOver.Quarantine(files, clock, log, readFrom, gate.Key + " " + shown + " is newer than this game's "
                        + gate.Known.ToString(CultureInfo.InvariantCulture));
                    held[path] = new Held { Data = data.Duplicate(true), ReadOnly = true, Newer = true };
                }
            }
            return data;
        }

        /// write_json(path, data), the keys of the file that `data` does not set carried over (but the `replaced`
        /// ones): whether it was written (when it was not, the file is as it was). A read-only file is not: this run
        /// reads `data` instead; but with mustSurvive (a new recovery code or order, the integrator's D2) a file that
        /// could not be read is written in place once what could not be read has a checked copy (the class's summary).
        /// gate: as Read's.
        public bool Write(string path, GDict data, VersionGate gate = null, IReadOnlyCollection<string> replaced = null, bool mustSurvive = false)
        {
            if (files == null)
                return false;
            // (a file this build cannot read, or a newer one, is quarantined first)
            GDict before = Read(path, gate);
            GDict all = data.Duplicate(true);
            foreach (KeyValuePair<string, object> e in before)
            {
                if (!all.Has(e.Key) && (replaced == null || !Contains(replaced, e.Key)))
                    all[e.Key] = e.Value;
            }
            if (held.TryGetValue(path, out Held h) && h.ReadOnly)
            {
                h.Data = all;
                if (!mustSurvive || h.Newer)
                {
                    Say(h, "[LoneWolf] " + Name(path) + " not saved: it is read-only in this version (kept for this run only)");
                    return false;
                }
                var copies = new List<string>();
                string uncopied = Uncopied(h, copies);
                if (uncopied != null)
                {
                    Say(h, "[LoneWolf] " + Name(path) + " not saved: no copy of " + Name(uncopied) + " with its exact bytes was found (kept for this run only)");
                    return false;
                }
                if (!WriteInPlace(path, all))
                {
                    Say(h, "[LoneWolf] " + Name(path) + " not saved: it could not be written (kept for this run only)");
                    return false;
                }
                held.Remove(path);
                log?.Print("[LoneWolf] " + Name(path) + " saved; "
                    + (copies.Count > 0 ? "what could not be read stays in " + string.Join(", ", copies) + "; " : "") + "the .bak is left as it was");
                return true;
            }
            if (!GameState.WriteJson(files, path, all))
                return false;
            held.Remove(path);
            return true;
        }

        /// drop_recovery(path): the file, its .bak and its .tmp deleted. A read-only file stays as it is (this run
        /// then reads nothing from it). gate: as Read's.
        public void Drop(string path, VersionGate gate = null)
        {
            if (files == null)
                return;
            // (a file this build cannot read, or a newer one, is quarantined first, and kept)
            Read(path, gate);
            if (held.TryGetValue(path, out Held h) && h.ReadOnly)
            {
                h.Data = new GDict();
                Say(h, "[LoneWolf] " + Name(path) + " not deleted: it is read-only in this version (gone for this run only)");
                return;
            }
            held.Remove(path);
            foreach (string p in new[] { path, path + ".bak", path + ".tmp" })
            {
                if (files.Exists(p))
                    files.Remove(p);
            }
        }

        /// Whether this run keeps the file read-only (it could not be read, in the migration window, or it is newer),
        /// as the next read finds it (a hold whose file and .bak are gone is not).
        public bool ReadOnly(string path) => held.TryGetValue(path, out Held h) && h.ReadOnly && !Gone(path);

        /// Whether a held file and its .bak are both gone (DELETE MY DATA's erase): nothing left to keep. A store
        /// that throws: not gone (the hold stays).
        bool Gone(string path)
        {
            try
            {
                return !files.Exists(path) && !files.Exists(path + ".bak");
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// The files read_json could not read for a new hold: of the file and its .bak, those that are there and are
        /// not the one the data came from (read_json stops at the first that reads). A store that throws: there (D2
        /// then finds no copy of it).
        List<string> UnreadableOf(string path, string readFrom)
        {
            var found = new List<string>();
            foreach (string p in new[] { path, path + ".bak" })
            {
                if (p == readFrom)
                    break;
                bool there;
                try
                {
                    there = files.Exists(p);
                }
                catch (Exception)
                {
                    there = true;
                }
                if (there)
                    found.Add(p);
            }
            return found;
        }

        /// D2's check, at the write: the first file of the hold that could not be read, is still there and has no
        /// quarantine copy with exactly its bytes, or null when every one has one (`copies` gets their names). A
        /// file gone since needs none: nothing is there to lose. A store that throws: that file (nothing is known).
        string Uncopied(Held h, List<string> copies)
        {
            foreach (string p in h.Unreadable)
            {
                try
                {
                    if (!files.Exists(p))
                        continue;
                    byte[] bytes = files.ReadBytes(p);
                    string copy = bytes != null ? CopyOf(p, bytes) : null;
                    if (copy == null)
                        return p;
                    copies.Add(Name(copy));
                }
                catch (Exception)
                {
                    return p;
                }
            }
            return null;
        }

        /// The quarantine copy of `path` with exactly these bytes, read back now: a file of its folder named
        /// <name>.unreadable-<digits> (CarryOver.Quarantine's: the one this hold made, or one made before), the first
        /// in ordinal order; null when there is none, or the folder cannot be listed.
        string CopyOf(string path, byte[] bytes)
        {
            int slash = path.LastIndexOf('/');
            string folder = path.Substring(0, slash + 1);
            string prefix = path.Substring(slash + 1) + CarryOver.COPY_MARK;
            string[] listed = files.List(folder);
            if (listed == null)
                return null;
            var names = new List<string>(listed);
            names.Sort(StringComparer.Ordinal);
            foreach (string n in names)
            {
                if (n == null || !n.StartsWith(prefix, StringComparison.Ordinal) || !DigitsFrom(n, prefix.Length))
                    continue;
                byte[] copy = files.ReadBytes(folder + n);
                if (copy != null && SameBytes(copy, bytes))
                    return folder + n;
            }
            return null;
        }

        /// D2's write: game.gd write_json without its rename of the file to .bak. Godot's bytes go to path + ".tmp",
        /// are checked whole, and only then take the file's name in one rename (IFileStore.Rename replaces the file
        /// there), so the file is the one that could not be read or the new one, never neither; the .bak is not
        /// touched. Whether it was written; when it was not, the file is as it was and no .tmp is left.
        bool WriteInPlace(string path, GDict data)
        {
            string text = GodotJson.Stringify(data, "\t");
            string tmp = path + ".tmp";
            try
            {
                if (files.WriteText(tmp, text) && string.Equals(files.ReadText(tmp), text, StringComparison.Ordinal) && files.Rename(tmp, path))
                    return true;
            }
            catch (Exception)
            {
                // (a store that lets an error through: not written)
            }
            try
            {
                if (files.Exists(tmp))
                    files.Remove(tmp);
            }
            catch (Exception)
            {
                // (the .tmp stays: the next write writes over it, drop_recovery deletes it)
            }
            return false;
        }

        void Say(Held h, string line)
        {
            if (h.Said.Add(line))
                log?.Print(line);
        }

        /// A user path as the log names it: "user://server_bonus.json" -> "server_bonus.json".
        internal static string Name(string path)
        {
            const string user = "user://";
            return path.StartsWith(user, StringComparison.Ordinal) ? path.Substring(user.Length) : path;
        }

        static bool Contains(IReadOnlyCollection<string> keys, string key)
        {
            foreach (string k in keys)
            {
                if (k == key)
                    return true;
            }
            return false;
        }

        /// Whether s has one or more characters from `from` on and all of them are the digits 0-9.
        static bool DigitsFrom(string s, int from)
        {
            if (from >= s.Length)
                return false;
            for (int i = from; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9')
                    return false;
            }
            return true;
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }

        /// A file's version for the gate, as GameState's settings_version: its whole part (2.5 is 2), anything but a
        /// number version 1; a number past a long's range (an edited file: 1e20, or 1e999 read as infinity) the end
        /// of the range it lies on, so a positive one is newer than any build whatever int() makes of it on the
        /// phone's CPU.
        static long GateVersion(object version)
        {
            if (!(version is double d))
                return GV.IsNum(version) ? GV.Int(version) : 1;
            if (double.IsNaN(d))
                return 1;
            if (d >= TwoTo63)
                return long.MaxValue;
            if (d < -TwoTo63)
                return long.MinValue;
            return (long)d;                          // (toward zero, as int())
        }
    }

    /// <summary>
    /// PLAN 2.5c's version gate of a file that says its version: the key that holds it and the newest version this
    /// build writes (SaveFiles: a file above it is read-only).
    /// </summary>
    internal sealed class VersionGate
    {
        public readonly string Key;
        public readonly long Known;

        public VersionGate(string key, long known)
        {
            Key = key;
            Known = known;
        }
    }
}
