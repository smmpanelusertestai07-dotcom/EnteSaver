// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the crash reporter's queue (Server/Diag/
// DiagQueue.cs): the files and their caps (10 files, 5 new reports an IST day, one a hash a day, repeats counted to
// 1000), the IST day's turn at 18:30 UTC from the server's time, OFF, and the sending's limits (one flush an hour, 3
// files a flush, 10 POSTs an IST day, the pauses after a failed answer, 5 tries, 7 days).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class DiagQueueTests
    {
        const long HOUR = 3600000L;

        /// A crash server that answers each POST with the next of Answers (then Code, RetryH), at once, or when the test
        /// says (Hold: Answer).
        sealed class Sender : IDiagSender
        {
            public bool Ready = true;
            public bool Hold;
            public long Code = 200, RetryH;
            public readonly Queue<long> Answers = new Queue<long>();
            public readonly List<string> Sent = new List<string>();
            Action<long, long> waiting;

            public bool DiagReady => Ready;

            public void SendDiag(string json, Action<long, long> done)
            {
                Sent.Add(json);
                if (Hold)
                    waiting = done;
                else
                    done(Answers.Count > 0 ? Answers.Dequeue() : Code, RetryH);
            }

            public void Answer(long code, long retryH = 0)
            {
                Action<long, long> done = waiting;
                waiting = null;
                done(code, retryH);
            }
        }

        MemoryFiles files;
        long now;
        long offset;
        DiagQueue queue;

        [SetUp]
        public void SetUp()
        {
            files = new MemoryFiles();
            now = Utc(2026, 12, 15, 6, 0);
            offset = 0;
            queue = new DiagQueue(files, () => now, () => now + offset);
        }

        static long Utc(int y, int mo, int d, int h, int mi, int s = 0, int ms = 0) =>
            new DateTimeOffset(y, mo, d, h, mi, s, ms, TimeSpan.Zero).ToUnixTimeMilliseconds();

        /// A report of its own hash (its type is "E<tag>Exception"), made now.
        DiagReport Report(string tag) => DiagReport.ForException("E" + tag + "Exception: x", "WolfArena.Test.Thrower.Throw" + tag + " ()", null,
            new DiagDevice { Ver = "1.15.0", Code = 33, Os = "Android 13", Api = 33, Model = "SM-A145F", Gfx = "Vulkan", Mem = 3800, Scene = "Arena" },
            now, null);

        static string Q(int n) => "user://crash_q_" + n.ToString(CultureInfo.InvariantCulture) + ".json";

        DiagPrefs Prefs() => DiagPrefs.Load(files);

        [Test]
        public void A_Report_Is_One_File_And_A_Repeat_Only_Raises_Its_Count_To_1000()
        {
            DiagReport r = Report("A");
            Assert.That(queue.Add(r), Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(queue.Files(), Is.EqualTo(new[] { Q(1) }));
            Assert.That(files.Text(Q(1)), Is.EqualTo(r.ToJson()));
            Assert.That(queue.Add(Report("A")), Is.EqualTo(DiagQueue.COUNTED));
            Assert.That(queue.Files(), Is.EqualTo(new[] { Q(1) }));
            Assert.That(DiagReport.Parse(files.Text(Q(1))).Count, Is.EqualTo(2));
            for (int i = 0; i < 1000; i++)
                queue.Add(Report("A"));
            Assert.That(DiagReport.Parse(files.Text(Q(1))).Count, Is.EqualTo(DiagReport.COUNT_MAX));
            Assert.That(Prefs().MadeToday, Is.EqualTo(1));
            Assert.That(Prefs().HashesToday, Is.EqualTo(new[] { r.Hash }));
        }

        [Test]
        public void At_Most_Five_New_Reports_An_Ist_Day_And_One_A_Hash_The_Day_Turning_At_1830_Utc()
        {
            now = Utc(2026, 12, 15, 18, 29, 59, 999);     // 23:59:59.999 IST, 15 Dec
            foreach (string tag in new[] { "A", "B", "C", "D", "E" })
                Assert.That(queue.Add(Report(tag)), Is.EqualTo(DiagQueue.QUEUED), tag);
            Assert.That(queue.Add(Report("F")), Is.EqualTo(DiagQueue.DAY_FULL));
            Assert.That(queue.Files().Count, Is.EqualTo(5));
            var sender = new Sender();
            Assert.That(queue.Flush(sender), Is.True);
            Assert.That(sender.Sent.Count, Is.EqualTo(3));
            Assert.That(queue.Files(), Is.EqualTo(new[] { Q(4), Q(5) }));
            Assert.That(queue.Add(Report("A")), Is.EqualTo(DiagQueue.REPEAT), "A went today: not again today");
            Assert.That(queue.Add(Report("D")), Is.EqualTo(DiagQueue.COUNTED), "D is still queued");
            now = Utc(2026, 12, 15, 18, 30);              // 00:00 IST, 16 Dec: a new day
            Assert.That(Prefs().Day, Is.EqualTo("2026-12-15"));
            Assert.That(queue.Add(Report("F")), Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(queue.Add(Report("A")), Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(Prefs().Day, Is.EqualTo("2026-12-16"));
            Assert.That(Prefs().MadeToday, Is.EqualTo(2));
        }

        [Test]
        public void The_Day_Is_The_Servers_When_Known()
        {
            now = Utc(2026, 12, 15, 18, 0);               // the phone: 23:30 IST, 15 Dec
            foreach (string tag in new[] { "A", "B", "C", "D", "E" })
                queue.Add(Report(tag));
            Assert.That(queue.Add(Report("F")), Is.EqualTo(DiagQueue.DAY_FULL));
            offset = 45 * 60000L;                         // the server: 00:15 IST, 16 Dec
            Assert.That(queue.Add(Report("F")), Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(Prefs().Day, Is.EqualTo("2026-12-16"));
        }

        [Test]
        public void At_Most_Ten_Files_The_Oldest_Dropped()
        {
            for (int i = 1; i <= 12; i++)
            {
                if (i % 5 == 1 && i > 1)
                    now += 24 * HOUR;                     // (5 new reports a day)
                Assert.That(queue.Add(Report("N" + i.ToString(CultureInfo.InvariantCulture))), Is.EqualTo(DiagQueue.QUEUED));
            }
            var expected = new List<string>();
            for (int n = 3; n <= 12; n++)
                expected.Add(Q(n));
            Assert.That(queue.Files(), Is.EqualTo(expected));
            Assert.That(files.Text(Q(1)), Is.Null);
        }

        [Test]
        public void Off_Queues_Nothing_And_Deletes_The_Queue_At_Once()
        {
            Assert.That(queue.On, Is.True, "a new install's");
            queue.Add(Report("A"));
            queue.Add(Report("B"));
            files.Put("user://crash_run.json", "{\"tail\":[]}");
            Assert.That(queue.SetOn(false), Is.True);
            Assert.That(queue.On, Is.False);
            Assert.That(queue.Files(), Is.Empty);
            Assert.That(files.Text("user://crash_run.json"), Is.Not.Null, "the running marker stays on the phone");
            Assert.That(queue.Add(Report("C")), Is.EqualTo(DiagQueue.OFF));
            Assert.That(queue.Files(), Is.Empty);
            Assert.That(queue.Flush(new Sender()), Is.False);
            Assert.That(queue.SetOn(true), Is.True);
            Assert.That(queue.Add(Report("C")), Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(queue.Files(), Is.EqualTo(new[] { Q(1) }));
        }

        [Test]
        public void A_Flush_Sends_The_Oldest_Three_One_After_The_Other_And_One_Flush_An_Hour()
        {
            foreach (string tag in new[] { "A", "B", "C", "D", "E" })
                queue.Add(Report(tag));
            var sender = new Sender { Hold = true };
            Assert.That(queue.Flush(sender), Is.True);
            Assert.That(sender.Sent, Is.EqualTo(new[] { files.Text(Q(1)) }), "one POST at a time");
            Assert.That(queue.Sending, Is.True);
            Assert.That(queue.Flush(sender), Is.False, "a flush is out");
            sender.Answer(200);
            Assert.That(sender.Sent.Count, Is.EqualTo(2));
            sender.Answer(400);
            Assert.That(sender.Sent.Count, Is.EqualTo(3));
            sender.Answer(413);
            Assert.That(sender.Sent.Count, Is.EqualTo(3), "3 files a flush");
            Assert.That(queue.Sending, Is.False);
            Assert.That(queue.Files(), Is.EqualTo(new[] { Q(4), Q(5) }), "200, 400 and 413 delete the file");
            Assert.That(Prefs().SentN, Is.EqualTo(3));
            now += HOUR - 1;
            Assert.That(queue.Flush(sender), Is.False, "one flush an hour");
            now += 1;
            Assert.That(queue.Flush(sender), Is.True);
            sender.Answer(200);
            sender.Answer(200);
            Assert.That(queue.Files(), Is.Empty);
            Assert.That(sender.Sent.Count, Is.EqualTo(5));
            Assert.That(Prefs().Tries.Count, Is.EqualTo(0));
            now += 2 * HOUR;
            Assert.That(queue.Flush(sender), Is.False, "nothing queued");
        }

        [Test]
        public void A_503_Sends_One_Post_And_Then_Nothing_Through_Twenty_Resumes_And_Its_Pause()
        {
            queue.Add(Report("A"));
            queue.Add(Report("B"));
            var sender = new Sender { Code = 503, RetryH = 24 };
            long first = now;
            Assert.That(queue.Flush(sender), Is.True);
            for (int i = 0; i < 20; i++)
            {
                now += 3 * 60000L;                        // 20 resumes in an hour
                queue.Flush(sender);
            }
            Assert.That(sender.Sent.Count, Is.EqualTo(1), "one POST, then the pause");
            Assert.That(queue.Files().Count, Is.EqualTo(2), "a 503 keeps the file");
            Assert.That(Prefs().PauseH, Is.EqualTo(DiagQueue.PAUSE_FIRST_H));
            Assert.That(Prefs().PauseUntil, Is.EqualTo(first + 24 * HOUR), "retry_h 24 is a floor over 6 hours");
            now = first + 24 * HOUR - 1;
            Assert.That(queue.Flush(sender), Is.False);
            now = first + 24 * HOUR;
            sender.Code = 200;
            Assert.That(queue.Flush(sender), Is.True);
            Assert.That(sender.Sent.Count, Is.EqualTo(3));
            Assert.That(queue.Files(), Is.Empty);
        }

        [Test]
        public void The_Pause_Doubles_To_48_Hours_A_File_Goes_After_5_Tries_And_A_200_Starts_It_Again()
        {
            queue.Add(Report("A"));
            queue.Add(Report("B"));
            queue.Add(Report("C"));
            var sender = new Sender { Code = 500 };
            long[] pauses = { 6, 12, 24, 48, 48 };
            foreach (long hours in pauses)
            {
                Assert.That(queue.Flush(sender), Is.True);
                Assert.That(Prefs().PauseUntil, Is.EqualTo(now + hours * HOUR));
                now += hours * HOUR;
            }
            Assert.That(sender.Sent.Count, Is.EqualTo(5));
            Assert.That(queue.Files(), Is.EqualTo(new[] { Q(2), Q(3) }), "the first file went after its 5th try");
            sender.Answers.Enqueue(200);                  // B, then C fails
            Assert.That(queue.Flush(sender), Is.True);
            Assert.That(sender.Sent.Count, Is.EqualTo(7));
            Assert.That(queue.Files(), Is.EqualTo(new[] { Q(3) }));
            Assert.That(Prefs().PauseH, Is.EqualTo(6), "the 200 started the doubling again");
            Assert.That(Prefs().PauseUntil, Is.EqualTo(now + 6 * HOUR));
            Assert.That(Prefs().TriesOf("crash_q_3.json"), Is.EqualTo(1));
        }

        [Test]
        public void No_Answer_Pauses_As_A_Failure_Does()
        {
            queue.Add(Report("A"));
            var sender = new Sender { Code = 0 };
            Assert.That(queue.Flush(sender), Is.True);
            Assert.That(Prefs().PauseUntil, Is.EqualTo(now + 6 * HOUR));
            Assert.That(queue.Files().Count, Is.EqualTo(1));
        }

        [Test]
        public void A_404_Or_410_Sends_Nothing_For_Seven_Days()
        {
            foreach (long code in new long[] { 404, 410 })
            {
                SetUp();
                queue.Add(Report("A"));
                var sender = new Sender { Code = code, RetryH = 24 };
                long first = now;
                Assert.That(queue.Flush(sender), Is.True);
                Assert.That(Prefs().PauseUntil, Is.EqualTo(first + 7 * 24 * HOUR));
                now = first + 7 * 24 * HOUR - 1;
                Assert.That(queue.Flush(sender), Is.False);
                Assert.That(queue.Files().Count, Is.EqualTo(1), "the file waits");
                now = first + 7 * 24 * HOUR;
                sender.Code = 200;
                // (the report is 7 days old by now, but not older: it still goes)
                Assert.That(queue.Flush(sender), Is.True);
                Assert.That(sender.Sent.Count, Is.EqualTo(2));
                Assert.That(queue.Files(), Is.Empty);
            }
        }

        [Test]
        public void The_Eleventh_Post_Of_An_Ist_Day_Never_Goes()
        {
            now = Utc(2026, 12, 10, 6, 0);                // 10 Dec IST
            foreach (string tag in new[] { "A", "B", "C", "D", "E" })
                queue.Add(Report(tag));
            now = Utc(2026, 12, 11, 6, 0);                // 11 Dec IST
            foreach (string tag in new[] { "F", "G", "H", "I", "J" })
                queue.Add(Report(tag));
            var sender = new Sender();
            now = Utc(2026, 12, 11, 18, 40);              // 00:10 IST, 12 Dec
            for (int i = 0; i < 4; i++)
            {
                Assert.That(queue.Flush(sender), Is.True);
                now += HOUR;
            }
            Assert.That(sender.Sent.Count, Is.EqualTo(10));
            Assert.That(queue.Add(Report("K")), Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(queue.Flush(sender), Is.False, "the 11th POST of the day");
            Assert.That(sender.Sent.Count, Is.EqualTo(10));
            now = Utc(2026, 12, 12, 18, 40);              // 00:10 IST, 13 Dec
            Assert.That(queue.Flush(sender), Is.True);
            Assert.That(sender.Sent.Count, Is.EqualTo(11));
        }

        [Test]
        public void A_Report_Seven_Days_In_The_Queue_Goes_Without_A_Post()
        {
            queue.Add(Report("A"));
            long made = now;
            queue.Add(Report("B"));
            var sender = new Sender();
            now = made + DiagQueue.AGE_MAX_MS + 1;
            queue.Add(Report("C"));
            Assert.That(queue.Flush(sender), Is.True);
            Assert.That(sender.Sent.Count, Is.EqualTo(1));
            Assert.That(DiagReport.Parse(sender.Sent[0]).Type, Is.EqualTo("ECException"));
            Assert.That(queue.Files(), Is.Empty);
        }

        [Test]
        public void Nothing_Is_Sent_Or_Counted_While_This_Build_Cannot_Send()
        {
            queue.Add(Report("A"));
            var sender = new Sender { Ready = false };
            Assert.That(queue.Flush(sender), Is.False);
            Assert.That(sender.Sent, Is.Empty);
            DiagPrefs p = Prefs();
            Assert.That(p.SentN, Is.EqualTo(0));
            Assert.That(p.FlushAt, Is.EqualTo(0));
            Assert.That(p.TriesOf("crash_q_1.json"), Is.EqualTo(0));
            sender.Ready = true;
            Assert.That(queue.Flush(sender), Is.True, "no hour to wait: nothing went");
        }

        [Test]
        public void Off_While_A_Post_Is_Out_Leaves_Nothing_Behind()
        {
            queue.Add(Report("A"));
            queue.Add(Report("B"));
            var sender = new Sender { Hold = true };
            Assert.That(queue.Flush(sender), Is.True);
            queue.SetOn(false);
            sender.Answer(200);
            Assert.That(sender.Sent.Count, Is.EqualTo(1));
            Assert.That(queue.Files(), Is.Empty);
            Assert.That(queue.Sending, Is.False);
            Assert.That(Prefs().On, Is.False);
        }

        [Test]
        public void A_File_That_Does_Not_Read_Is_Dropped_And_Other_Files_Are_Not_Queue_Files()
        {
            queue.Add(Report("A"));
            files.Put(Q(2), "{\"v\":1}");
            files.Put("user://crash_q_03.json", "{}");
            files.Put("user://crash_q_x.json", "{}");
            files.Put("user://crash_prefs_old.json", "{}");
            Assert.That(queue.Files(), Is.EqualTo(new[] { Q(1), Q(2) }));
            var sender = new Sender();
            Assert.That(queue.Flush(sender), Is.True);
            Assert.That(sender.Sent.Count, Is.EqualTo(1));
            Assert.That(files.Text(Q(2)), Is.Null);
            Assert.That(files.Text("user://crash_q_03.json"), Is.Not.Null);
        }
    }
}
