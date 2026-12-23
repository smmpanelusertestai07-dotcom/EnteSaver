// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the crash reporter's own file (Server/Diag/
// DiagPrefs.cs, user://crash_prefs.json): a new install's defaults, the round trip, a file that does not read (OFF,
// never written back), DELETE MY DATA's fresh prefs, and the IST day that turns at 18:30 UTC.
using System;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class DiagPrefsTests
    {
        static long Utc(int y, int mo, int d, int h, int mi, int s = 0, int ms = 0) =>
            new DateTimeOffset(y, mo, d, h, mi, s, ms, TimeSpan.Zero).ToUnixTimeMilliseconds();

        [Test]
        public void A_New_Install_Sends_Reports_And_Has_Counted_Nothing()
        {
            DiagPrefs p = DiagPrefs.Load(new MemoryFiles());
            Assert.That(p.On, Is.True);
            Assert.That(p.Unreadable, Is.False);
            Assert.That(p.Day, Is.EqualTo(""));
            Assert.That(p.MadeToday, Is.EqualTo(0));
            Assert.That(p.HashesToday, Is.Empty);
            Assert.That(p.LastExitTs, Is.EqualTo(0));
            Assert.That(p.SentN, Is.EqualTo(0));
            Assert.That(p.PauseUntil, Is.EqualTo(0));
            Assert.That(p.Tries.Count, Is.EqualTo(0));
        }

        [Test]
        public void Every_Field_Reads_Back()
        {
            var files = new MemoryFiles();
            var p = new DiagPrefs
            {
                On = false, Day = "2026-12-15", MadeToday = 3, LastExitTs = 1765000000123, SentDay = "2026-12-14", SentN = 7,
                PauseUntil = 1765000500000, PauseH = 12, FlushAt = 1765000000000,
            };
            p.HashesToday.Add("0123456789abcdef");
            p.Tries["crash_q_2.json"] = 3L;
            Assert.That(p.Save(files), Is.True);
            Assert.That(files.Text(DiagPrefs.PATH), Does.StartWith("{\"day\":\"2026-12-15\",\"flush_at\":1765000000000,\"hashes_today\":[\"0123456789abcdef\"],"));
            DiagPrefs back = DiagPrefs.Load(files);
            Assert.That(back.On, Is.False);
            Assert.That(back.Day, Is.EqualTo("2026-12-15"));
            Assert.That(back.MadeToday, Is.EqualTo(3));
            Assert.That(back.HashesToday, Is.EqualTo(new[] { "0123456789abcdef" }));
            Assert.That(back.LastExitTs, Is.EqualTo(1765000000123));
            Assert.That(back.SentDay, Is.EqualTo("2026-12-14"));
            Assert.That(back.SentN, Is.EqualTo(7));
            Assert.That(back.PauseUntil, Is.EqualTo(1765000500000));
            Assert.That(back.PauseH, Is.EqualTo(12));
            Assert.That(back.FlushAt, Is.EqualTo(1765000000000));
            Assert.That(back.TriesOf("crash_q_2.json"), Is.EqualTo(3));
            Assert.That(back.TriesOf("crash_q_9.json"), Is.EqualTo(0));
        }

        [Test]
        public void A_File_That_Does_Not_Read_Is_Off_And_Never_Written_Back()
        {
            foreach (string text in new[] { "{oops", "[]", "{\"day\":\"2026-12-15\"}", "{\"on\":\"yes\"}" })
            {
                var files = new MemoryFiles();
                files.Put(DiagPrefs.PATH, text);
                DiagPrefs p = DiagPrefs.Load(files);
                Assert.That(p.On, Is.False, text);
                Assert.That(p.Unreadable, Is.True, text);
                p.SentN = 3;
                Assert.That(p.Save(files), Is.False, text);
                Assert.That(files.Text(DiagPrefs.PATH), Is.EqualTo(text), text);
                // (the player's choice writes a fresh file over it)
                var queue = new DiagQueue(files, () => 0);
                Assert.That(queue.SetOn(true), Is.True, text);
                Assert.That(DiagPrefs.Load(files).On, Is.True, text);
                Assert.That(DiagPrefs.Load(files).Unreadable, Is.False, text);
            }
        }

        [Test]
        public void Values_Of_The_Wrong_Type_Are_Their_Defaults()
        {
            var files = new MemoryFiles();
            files.Put(DiagPrefs.PATH, "{\"on\":true,\"day\":7,\"made_today\":\"3\",\"hashes_today\":[1,\"abc\"],\"sent_n\":-4,\"pause_until\":1.5e3,\"tries\":[]}");
            DiagPrefs p = DiagPrefs.Load(files);
            Assert.That(p.On, Is.True);
            Assert.That(p.Day, Is.EqualTo(""));
            Assert.That(p.MadeToday, Is.EqualTo(0));
            Assert.That(p.HashesToday, Is.EqualTo(new[] { "abc" }));
            Assert.That(p.SentN, Is.EqualTo(0));
            Assert.That(p.PauseUntil, Is.EqualTo(1500));
            Assert.That(p.Tries.Count, Is.EqualTo(0));
        }

        [Test]
        public void Fresh_Prefs_Keep_Only_The_Players_Choice()
        {
            Assert.That(DiagPrefs.Fresh(false).On, Is.False);
            Assert.That(DiagPrefs.Fresh(true).On, Is.True);
            DiagPrefs p = DiagPrefs.Fresh(false);
            Assert.That(p.SentN + p.MadeToday + p.PauseUntil + p.LastExitTs + p.FlushAt, Is.EqualTo(0));
            Assert.That(p.HashesToday, Is.Empty);
        }

        [Test]
        public void The_Ist_Day_Turns_At_1830_Utc()
        {
            Assert.That(DiagPrefs.IstDay(Utc(2026, 12, 15, 18, 29, 59, 999)), Is.EqualTo("2026-12-15"));
            Assert.That(DiagPrefs.IstDay(Utc(2026, 12, 15, 18, 30)), Is.EqualTo("2026-12-16"));
            Assert.That(DiagPrefs.IstDay(Utc(2026, 12, 31, 18, 30)), Is.EqualTo("2027-01-01"));
            Assert.That(DiagPrefs.IstDay(0), Is.EqualTo("1970-01-01"));
            Assert.That(DiagPrefs.IstDay(-19800001), Is.EqualTo("1969-12-31"));
        }

        [Test]
        public void A_New_Day_Starts_Its_Counters_Again()
        {
            var p = new DiagPrefs { Day = "2026-12-15", MadeToday = 5, SentDay = "2026-12-15", SentN = 10 };
            p.HashesToday.Add("0123456789abcdef");
            p.TurnDay("2026-12-15");
            p.TurnSentDay("2026-12-15");
            Assert.That(p.MadeToday, Is.EqualTo(5));
            Assert.That(p.SentN, Is.EqualTo(10));
            p.TurnDay("2026-12-16");
            Assert.That(p.MadeToday, Is.EqualTo(0));
            Assert.That(p.HashesToday, Is.Empty);
            Assert.That(p.SentN, Is.EqualTo(10), "the POSTs' day turns on its own");
            p.TurnSentDay("2026-12-16");
            Assert.That(p.SentN, Is.EqualTo(0));
            Assert.That(GStr.Left(p.SentDay, 4), Is.EqualTo("2026"));
        }
    }
}
