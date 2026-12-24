// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the line of files written beside the picture
// (Server/FileJobs.cs): a job given does not hold up who gave it, the jobs run in their order and never two at once, one
// that fails takes no other with it, Wait comes back with every job done, and AtOnce runs a job inside Add. What the
// match's two files make of it is in MatchSearchTests (the seat) and DiagLogTests (the running marker).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class FileJobsTests
    {
        const int LONG_MS = 20000;              // (a wait that is over long before; a test that fails still ends)

        [SetUp]
        public void AnEmptyLine()
        {
            FileJobs.Wait();
            FileJobs.AtOnce = false;
        }

        [TearDown]
        public void NothingOnItsWay()
        {
            FileJobs.Wait();
            FileJobs.AtOnce = false;
        }

        [Test]
        public void AJobGivenHoldsNobodyUp()
        {
            var go = new ManualResetEventSlim(false);
            int done = 0;
            Assert.That(FileJobs.Add(() =>
            {
                go.Wait(LONG_MS);
                Interlocked.Increment(ref done);
                return false;
            }), Is.True, "given");
            Assert.That(Volatile.Read(ref done), Is.Zero, "back before the job is done");
            go.Set();
            FileJobs.Wait();
            Assert.That(Volatile.Read(ref done), Is.EqualTo(1));
            Assert.That(FileJobs.Add(null), Is.False);
            FileJobs.Wait();
        }

        [Test]
        public void TheJobsRunInTheirOrderAndNeverTwoAtOnce()
        {
            var order = new List<int>();
            int inside = 0, most = 0;
            for (int i = 0; i < 60; i++)
            {
                int n = i;
                FileJobs.Add(() =>
                {
                    most = Math.Max(most, Interlocked.Increment(ref inside));
                    Thread.Sleep(n % 3);
                    order.Add(n);
                    Interlocked.Decrement(ref inside);
                    return true;
                });
                if (n % 20 == 19)
                {
                    FileJobs.Wait();
                    Assert.That(order.Count, Is.EqualTo(n + 1), "Wait: every one given is done");
                }
            }
            Assert.That(order, Is.EqualTo(Enumerable.Range(0, 60)));
            Assert.That(most, Is.EqualTo(1));
        }

        [Test]
        public void AJobThatFailsTakesNoOtherWithIt()
        {
            int ran = 0;
            for (int i = 0; i < 3; i++)
            {
                FileJobs.Add(() => throw new IOException("the storage is full (a test's)"));
                FileJobs.Add(() => ++ran > 0);
            }
            Assert.That(() => FileJobs.Wait(), Throws.Nothing);
            Assert.That(ran, Is.EqualTo(3));
        }

        [Test]
        public void ManyThreadsMayGiveAndWait()
        {
            int sum = 0;                        // (no lock and no Interlocked: only one job runs at a time)
            var threads = new List<Thread>();
            for (int t = 0; t < 4; t++)
            {
                var thread = new Thread(() =>
                {
                    for (int i = 0; i < 100; i++)
                    {
                        FileJobs.Add(() =>
                        {
                            sum++;
                            return true;
                        });
                        if (i % 10 == 0)
                            FileJobs.Wait();
                    }
                    FileJobs.Wait();
                });
                threads.Add(thread);
                thread.Start();
            }
            foreach (Thread thread in threads)
                Assert.That(thread.Join(LONG_MS), Is.True, "nobody waits for ever");
            Assert.That(sum, Is.EqualTo(400));
        }

        [Test]
        public void AJobNeverWaitsForItself()
        {
            var ended = new ManualResetEventSlim(false);
            FileJobs.Add(() =>
            {
                FileJobs.Wait();
                return FileJobs.Add(() =>
                {
                    ended.Set();
                    return true;
                });
            });
            Assert.That(ended.Wait(LONG_MS), Is.True, "and one it gives runs after it");
        }

        [Test]
        public void AtOnceAJobRunsInsideAddAfterTheOnesBeforeIt()
        {
            var order = new List<string>();
            FileJobs.Add(() =>
            {
                Thread.Sleep(20);
                order.Add("the worker's");
                return true;
            });
            FileJobs.AtOnce = true;
            int me = Environment.CurrentManagedThreadId, on = 0;
            Assert.That(FileJobs.Add(() =>
            {
                on = Environment.CurrentManagedThreadId;
                order.Add("this one");
                return true;
            }), Is.True, "what the job said");
            Assert.That(order, Is.EqualTo(new[] { "the worker's", "this one" }));
            Assert.That(on, Is.EqualTo(me));
            Assert.That(FileJobs.Add(() => false), Is.False);
            Assert.That(FileJobs.Add(() => throw new IOException("the storage is full (a test's)")), Is.False, "one that fails");
        }
    }
}
