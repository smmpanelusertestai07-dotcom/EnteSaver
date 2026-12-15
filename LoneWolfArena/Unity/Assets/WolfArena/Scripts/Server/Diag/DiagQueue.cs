// The crash reporter's queue on the phone (NEW IN UNITY, no Godot source: the owner's change of 15 Dec;
// Tools/ported_from/unity_only.txt): user://crash_q_<n>.json, one report each (DiagReport's JSON, exactly what is
// sent), and the caps that keep the reports few, so the whole account's daily requests stay the game's own.
// Engine-free; CrashLog (WolfArena.App) adds reports and flushes, ServerApi.SendDiag sends (IDiagSender).
//   QUEUING (Add): nothing while the player says OFF; at most MADE_DAY_MAX new reports an IST day and one a hash a day
//   (a repeat of a queued hash only raises its count, to DiagReport.COUNT_MAX); at most FILES_MAX files (the oldest
//   dropped).
//   SENDING (Flush): at most one flush an hour (a resume's too), FLUSH_FILES files a flush, one after the other, and
//   SENT_DAY_MAX POSTs an IST day, retries included. 200, 400 and 413 delete the file (a 200 ends the pauses' doubling);
//   any other answer, or none, keeps it and pauses the sending: PAUSE_FIRST_H hours, doubled each time up to
//   PAUSE_MAX_H; 404 or 410 (no crash server there) GONE_H; an answer's retry_h is a floor (at most GONE_H). A file is
//   dropped after TRIES_MAX POSTs or AGE_MAX_MS in the queue.
//   IST days come from the server's time when known (dayMs), the pauses and ages from the phone's clock (nowMs).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// Where DiagQueue sends its reports: ServerApi (ServerApi.Diag.cs: wa-diag's POST /v1/diag).
    public interface IDiagSender
    {
        /// Whether this build can send a report now (a crash server to send to, live writes allowed): false sends
        /// nothing and counts nothing.
        bool DiagReady { get; }

        /// POSTs one report's JSON; done(the answer's HTTP code, 0 for none; its retry_h, 0 for none) comes once.
        void SendDiag(string json, Action<long, long> done);
    }

    public sealed class DiagQueue
    {
        public const string PREFIX = "crash_q_";
        public const int FILES_MAX = 10;
        public const int MADE_DAY_MAX = 5;
        public const int FLUSH_FILES = 3;
        public const int SENT_DAY_MAX = 10;
        public const long FLUSH_GAP_MS = 3600000L;
        public const long PAUSE_FIRST_H = 6, PAUSE_MAX_H = 48, GONE_H = 7 * 24;
        public const int TRIES_MAX = 5;
        public const long AGE_MAX_MS = 7 * 86400000L;
        const long HOUR_MS = 3600000L;

        /// What Add did.
        public const string QUEUED = "queued", COUNTED = "counted", OFF = "off", REPEAT = "repeat", DAY_FULL = "day_full",
            NOT_WRITTEN = "not_written";

        readonly IFileStore files;
        readonly Func<long> nowMs;
        readonly Func<long> dayMs;
        bool sending;

        /// `nowMs` the phone's clock (ms); `dayMs` the time IST days are of (the server's when known; null: nowMs).
        public DiagQueue(IFileStore files, Func<long> nowMs, Func<long> dayMs = null)
        {
            this.files = files ?? throw new ArgumentNullException(nameof(files));
            this.nowMs = nowMs ?? throw new ArgumentNullException(nameof(nowMs));
            this.dayMs = dayMs ?? nowMs;
        }

        /// Whether the player lets reports go (crash_prefs.json "on").
        public bool On => DiagPrefs.Load(files).On;

        /// A flush is waiting for an answer.
        public bool Sending => sending;

        /// The player's choice (Settings > ONLINE: CRASH REPORTS). OFF deletes the queued files at once (the ring and
        /// the running marker stay on the phone: they never leave it). False: not saved.
        public bool SetOn(bool on)
        {
            DiagPrefs p = DiagPrefs.Load(files);
            if (p.Unreadable)
                p = DiagPrefs.Fresh(on);
            p.On = on;
            if (!on)
            {
                DeleteAll();
                p.Tries = new GDict();
            }
            return p.Save(files);
        }

        /// Queues a report (QUEUED), or raises the count of the queued report with its hash by the report's own count
        /// (COUNTED: 1, or the repeats CrashLog counted meanwhile; at most COUNT_MAX); or nothing: OFF, REPEAT (its
        /// hash went today already), DAY_FULL (MADE_DAY_MAX new reports today), NOT_WRITTEN.
        public string Add(DiagReport report)
        {
            if (report == null)
                return NOT_WRITTEN;
            report.Count = Math.Min(Math.Max(report.Count, 1), DiagReport.COUNT_MAX);
            DiagPrefs p = DiagPrefs.Load(files);
            if (!p.On)
                return OFF;
            p.TurnDay(DiagPrefs.IstDay(dayMs()));
            List<string> queued = Files();
            foreach (string path in queued)
            {
                DiagReport same = DiagReport.Parse(files.ReadText(path));
                if (same == null || !string.Equals(same.Hash, report.Hash, StringComparison.Ordinal))
                    continue;
                same.Count = Math.Min(same.Count + report.Count, DiagReport.COUNT_MAX);
                if (!files.WriteText(path, same.ToJson()))
                    return NOT_WRITTEN;
                if (!p.HashesToday.Contains(report.Hash))
                    p.HashesToday.Add(report.Hash);
                p.Save(files);
                return COUNTED;
            }
            if (p.HashesToday.Contains(report.Hash) || p.MadeToday >= MADE_DAY_MAX)
            {
                p.Save(files);
                return p.HashesToday.Contains(report.Hash) ? REPEAT : DAY_FULL;
            }
            string file = PathOf(queued.Count > 0 ? NumberOf(queued[queued.Count - 1]) + 1 : 1);
            if (!files.WriteText(file, report.ToJson()))
                return NOT_WRITTEN;
            queued.Add(file);
            for (int i = 0; i < queued.Count - FILES_MAX; i++)
                Drop(p, queued[i]);
            p.MadeToday++;
            p.HashesToday.Add(report.Hash);
            p.Save(files);
            return QUEUED;
        }

        /// Sends the queue's oldest files, one after the other, when the caps allow (true: a POST went). The answers
        /// come to `sender`'s done: each one deletes or keeps its file (Answered) and the next file goes after a 200,
        /// 400 or 413 only.
        public bool Flush(IDiagSender sender)
        {
            if (sending || sender == null)
                return false;
            DiagPrefs p = DiagPrefs.Load(files);
            if (!p.On)
                return false;
            long now = nowMs();
            List<string> queued = Prune(p, now);
            if (queued.Count == 0 || Paused(p, now) || TooSoon(p, now) || !sender.DiagReady)
                return false;
            p.TurnSentDay(DiagPrefs.IstDay(dayMs()));
            if (p.SentN >= SENT_DAY_MAX)
            {
                p.Save(files);
                return false;
            }
            p.FlushAt = now;
            p.Save(files);
            sending = true;
            return Send(sender, queued, 0, 0);
        }

        /// The queued files (user:// paths), the oldest first.
        public List<string> Files()
        {
            var numbers = new List<long>();
            foreach (string name in files.List("user://"))
            {
                long n = NumberOfName(name);
                if (n > 0)
                    numbers.Add(n);
            }
            numbers.Sort();
            var paths = new List<string>(numbers.Count);
            foreach (long n in numbers)
                paths.Add(PathOf(n));
            return paths;
        }

        /// Deletes every queued file (OFF; DELETE MY DATA's CrashLog.Forget).
        public void DeleteAll()
        {
            foreach (string path in Files())
                files.Remove(path);
        }

        // ------------------------------------------------------------------ sending

        /// Sends queued[i] and, after a 200, 400 or 413, the next one, up to FLUSH_FILES a flush and SENT_DAY_MAX a day.
        bool Send(IDiagSender sender, List<string> queued, int i, int sent)
        {
            for (; i < queued.Count && sent < FLUSH_FILES; i++)
            {
                DiagPrefs p = DiagPrefs.Load(files);
                p.TurnSentDay(DiagPrefs.IstDay(dayMs()));
                if (!p.On || p.SentN >= SENT_DAY_MAX || !sender.DiagReady)
                    break;
                string path = queued[i];
                string json = files.ReadText(path);
                if (json == null)
                    continue;                                   // (gone meanwhile: OFF, DELETE MY DATA)
                string name = NameOf(path);
                p.SentN++;
                p.Tries[name] = p.TriesOf(name) + 1;
                p.Save(files);
                int next = i + 1, sentNow = sent + 1;
                sender.SendDiag(json, (code, retryH) =>
                {
                    if (Answered(path, code, retryH))
                        Send(sender, queued, next, sentNow);
                    else
                        sending = false;
                });
                return true;
            }
            sending = false;
            return sent > 0;
        }

        /// An answer to a file's POST: 200, 400 or 413 delete it (true: the flush goes on); any other code (0: none)
        /// keeps it and pauses the sending (false).
        bool Answered(string path, long code, long retryH)
        {
            DiagPrefs p = DiagPrefs.Load(files);
            string name = NameOf(path);
            if (code == 200 || code == 400 || code == 413)
            {
                Drop(p, path);
                if (code == 200)
                    p.PauseH = 0;
                p.Save(files);
                return true;
            }
            long hours;
            if (code == 404 || code == 410)
            {
                hours = GONE_H;
            }
            else
            {
                p.PauseH = p.PauseH <= 0 ? PAUSE_FIRST_H : Math.Min(p.PauseH * 2, PAUSE_MAX_H);
                hours = p.PauseH;
            }
            hours = Math.Max(hours, Math.Min(Math.Max(retryH, 0), GONE_H));
            p.PauseUntil = nowMs() + hours * HOUR_MS;
            if (p.TriesOf(name) >= TRIES_MAX)
                Drop(p, path);
            p.Save(files);
            return false;
        }

        /// The queued files still worth sending: a file that does not read as a report, has taken TRIES_MAX POSTs or
        /// waited AGE_MAX_MS is deleted; the tries of files that are gone are forgotten.
        List<string> Prune(DiagPrefs p, long now)
        {
            var keep = new List<string>();
            bool changed = false;
            foreach (string path in Files())
            {
                DiagReport r = DiagReport.Parse(files.ReadText(path));
                if (r == null || p.TriesOf(NameOf(path)) >= TRIES_MAX || (r.At <= now && now - r.At > AGE_MAX_MS))
                {
                    Drop(p, path);
                    changed = true;
                }
                else
                {
                    keep.Add(path);
                }
            }
            foreach (string name in p.Tries.Keys())
            {
                if (!keep.Contains(PathOfName(name)))
                {
                    p.Tries.Erase(name);
                    changed = true;
                }
            }
            if (changed)
                p.Save(files);
            return keep;
        }

        /// A pause is on (one further away than the longest pause can be is the phone's clock set back: over).
        static bool Paused(DiagPrefs p, long now) => now < p.PauseUntil && p.PauseUntil - now <= GONE_H * HOUR_MS;

        /// The last flush was less than FLUSH_GAP_MS ago (one in the phone clock's future is not counted).
        static bool TooSoon(DiagPrefs p, long now) => p.FlushAt > 0 && now >= p.FlushAt && now - p.FlushAt < FLUSH_GAP_MS;

        void Drop(DiagPrefs p, string path)
        {
            files.Remove(path);
            p.Tries.Erase(NameOf(path));
        }

        // ------------------------------------------------------------------ names

        static string PathOf(long n) => "user://" + PREFIX + n.ToString(CultureInfo.InvariantCulture) + ".json";

        static string PathOfName(string name) => "user://" + name;

        static string NameOf(string path) => path.StartsWith("user://", StringComparison.Ordinal) ? path.Substring("user://".Length) : path;

        static long NumberOf(string path) => NumberOfName(NameOf(path));

        /// n of "crash_q_<n>.json" (1 to 9 digits, no leading 0), else 0.
        static long NumberOfName(string name)
        {
            if (name == null || !name.StartsWith(PREFIX, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal))
                return 0;
            string digits = name.Substring(PREFIX.Length, name.Length - PREFIX.Length - ".json".Length);
            if (digits.Length == 0 || digits.Length > 9 || digits[0] == '0')
                return 0;
            long n = 0;
            foreach (char c in digits)
            {
                if (c < '0' || c > '9')
                    return 0;
                n = n * 10 + (c - '0');
            }
            return n;
        }
    }
}
