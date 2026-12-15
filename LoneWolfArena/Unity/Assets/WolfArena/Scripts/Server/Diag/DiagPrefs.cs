// The crash reporter's own file, user://crash_prefs.json (NEW IN UNITY, no Godot source: the owner's change of 15 Dec;
// Tools/ported_from/unity_only.txt): whether the player lets crash reports go (Settings > ONLINE: CRASH REPORTS), and
// the counters that keep the reports few: the IST day's new reports and their hashes (DiagQueue.Add), the day's POSTs,
// the pause after a failed one, the last flush and each queued file's tries (DiagQueue.Flush), the newest exit reason
// read (CrashLog). Not a settings.json key: RESET of the ONLINE tab does not touch it. Engine-free.
//   A missing file is a new install's: reports on. A file that does not read (or has no "on") is OFF and is never
//   written back in that state (Unreadable): a player who said no is not asked again by a broken file, and a read that
//   failed once does not turn reports off for good. DELETE MY DATA writes Fresh(the player's choice).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed class DiagPrefs
    {
        public const string PATH = "user://crash_prefs.json";

        /// The player lets reports go (default true; OFF also empties the queue: DiagQueue.SetOn).
        public bool On = true;
        /// The IST day the day's counters are of ("2026-12-15"; IstDay).
        public string Day = "";
        /// New reports queued that day (DiagQueue.MADE_DAY_MAX).
        public long MadeToday;
        /// The hashes queued that day (one report a hash a day).
        public List<string> HashesToday = new List<string>();
        /// The newest ApplicationExitInfo timestamp read (ms): older exit reasons are not read again.
        public long LastExitTs;
        /// The IST day of SentN, and the POSTs sent that day, retries included (DiagQueue.SENT_DAY_MAX).
        public string SentDay = "";
        public long SentN;
        /// No POST before this (the phone's clock, ms), and the last pause's hours (6, doubled up to 48; 0 after a 200).
        public long PauseUntil;
        public long PauseH;
        /// When the last flush sent (the phone's clock, ms): one an hour.
        public long FlushAt;
        /// A queued file's name -> the POSTs it took ("crash_q_3.json" -> 2).
        public GDict Tries = new GDict();

        /// The file was there and did not read (On is false): Save never writes this state back.
        public bool Unreadable { get; private set; }

        /// The prefs of a new install, but the player's choice `on` (DELETE MY DATA: everything else starts again).
        public static DiagPrefs Fresh(bool on) => new DiagPrefs { On = on };

        /// The file's prefs: a new install's when it is missing, OFF and Unreadable when it does not read; a value of
        /// the wrong type is its default.
        public static DiagPrefs Load(IFileStore files)
        {
            var p = new DiagPrefs();
            if (files == null || !files.Exists(PATH))
                return p;
            string text = files.ReadText(PATH);
            if (text == null || !GodotJson.TryParse(text, out object data, out _, out _) || !(data is GDict d) || !(d.Get("on") is bool on))
            {
                p.On = false;
                p.Unreadable = true;
                return p;
            }
            p.On = on;
            p.Day = d.Get("day") as string ?? "";
            p.MadeToday = Whole(d.Get("made_today"));
            if (d.Get("hashes_today") is List<object> hashes)
            {
                foreach (object h in hashes)
                {
                    if (h is string hash)
                        p.HashesToday.Add(hash);
                }
            }
            p.LastExitTs = Whole(d.Get("last_exit_ts"));
            p.SentDay = d.Get("sent_day") as string ?? "";
            p.SentN = Whole(d.Get("sent_n"));
            p.PauseUntil = Whole(d.Get("pause_until"));
            p.PauseH = Whole(d.Get("pause_h"));
            p.FlushAt = Whole(d.Get("flush_at"));
            if (d.Get("tries") is GDict tries)
            {
                foreach (KeyValuePair<string, object> kv in tries)
                    p.Tries[kv.Key] = Whole(kv.Value);
            }
            return p;
        }

        /// Writes the file (false: not written, or Unreadable).
        public bool Save(IFileStore files)
        {
            if (files == null || Unreadable)
                return false;
            var hashes = new List<object>();
            foreach (string h in HashesToday)
                hashes.Add(h);
            var tries = new GDict();
            foreach (KeyValuePair<string, object> kv in Tries)
                tries[kv.Key] = Whole(kv.Value);
            return files.WriteText(PATH, GodotJson.Stringify(new GDict
            {
                ["on"] = On, ["day"] = Day, ["made_today"] = MadeToday, ["hashes_today"] = hashes,
                ["last_exit_ts"] = LastExitTs, ["sent_day"] = SentDay, ["sent_n"] = SentN, ["pause_until"] = PauseUntil,
                ["pause_h"] = PauseH, ["flush_at"] = FlushAt, ["tries"] = tries,
            }));
        }

        /// A new IST day for the new reports' counters: they start again.
        public void TurnDay(string day)
        {
            if (string.Equals(Day, day, StringComparison.Ordinal))
                return;
            Day = day;
            MadeToday = 0;
            HashesToday.Clear();
        }

        /// A new IST day for the POSTs' counter: it starts again.
        public void TurnSentDay(string day)
        {
            if (string.Equals(SentDay, day, StringComparison.Ordinal))
                return;
            SentDay = day;
            SentN = 0;
        }

        /// The POSTs a queued file took.
        public long TriesOf(string name) => Whole(Tries.Get(name ?? "", 0L));

        /// The IST day (India's clock, UTC + 5:30: the server's day; it turns at 18:30 UTC) of a time in unix ms:
        /// "2026-12-15".
        public static string IstDay(long ms)
        {
            long s = ms >= 0 ? ms / 1000 : -((-ms + 999) / 1000);
            ServerApi.DateParts d = ServerApi.DatetimeFromUnixTime(s + ServerApi.IST_S);
            return GStr.Format("%04d-%02d-%02d", d.Year, d.Month, d.Day);
        }

        /// A whole number at least 0 (JSON's numbers read as doubles), else 0.
        internal static long Whole(object v)
        {
            if (v is long l)
                return Math.Max(0, l);
            if (v is double x && !double.IsNaN(x) && x >= 0 && x <= 9007199254740991.0)
                return (long)Math.Floor(x);
            return 0;
        }
    }
}
