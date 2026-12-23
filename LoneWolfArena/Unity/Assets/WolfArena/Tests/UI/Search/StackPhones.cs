// small-tools lane, tests only: Assets/WolfArena/Tests/UI/Search/StackPhones.cs (EditMode, WolfArena.UI.Tests). What the tests
// of two phones on THE LOCAL MATCH STACK share (LobbyTwoPhonesStackTests, RematchStackTests):
//   the stack      at the run's LW_SERVER_URL, on this machine; without one that listens there the test is ignored
//   the accounts   the phones' keys are made for the test (ChallengePhones' ownKeys): nothing that a test before did with its
//                  accounts (their calls, coins and matches) is this one's, and one stack serves run after run
//   the frames     60 a second as on a phone, each as long as it was. (They came as fast as the Editor goes and counted 1 ms
//                  at least: the phones' time ran up to 15 times as fast as the server's, so they asked for their places that
//                  much more often than a phone does, until wa-api refused them (429 "slow": 60 calls of an account a
//                  minute), and their own waits were over before the server had had its time.)
using System;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    internal static class StackPhones
    {
        const string Local = "http://127.0.0.1:";
        const int DeadPort = 9;                     // (uwrun's dead server: a run without a stack)
        internal const double FRAME_S = 1.0 / 60.0;
        const double LONGEST_S = 0.1;               // (a longer one counts as this)

        /// The stack's address; the test is ignored when none listens.
        internal static string Api()
        {
            int port = Port(Environment.GetEnvironmentVariable("LW_SERVER_URL") ?? "");
            if (port == 0 || !Listening(port))
                Assert.Ignore("no local match stack: start it beside the run (node Goldens/Match/local_match.mjs 47896 0) and give "
                    + "the run LW_SERVER_URL=http://127.0.0.1:47896");
            Assert.That(ServerConfig.IsTestServer(ServerApi.BaseUrl()), Is.True, "the stack is a test server");
            return Local + port.ToString(CultureInfo.InvariantCulture);
        }

        static int Port(string url)
        {
            if (!url.StartsWith(Local, StringComparison.Ordinal))
                return 0;
            string rest = url.Substring(Local.Length);
            int slash = rest.IndexOf('/');
            if (slash >= 0)
                rest = rest.Substring(0, slash);
            return int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port > 0 && port < 65536
                && port != DeadPort ? port : 0;
        }

        static bool Listening(int port)
        {
            try
            {
                using (var tcp = new TcpClient())
                    return tcp.ConnectAsync("127.0.0.1", port).Wait(500) && tcp.Connected;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// The next frame's length on the machine's time `time`, after the rest of the one before was waited out (`last`: when
        /// that one began; this one's begin after the call).
        internal static double NextFrame(Stopwatch time, ref double last)
        {
            double early = last + FRAME_S - time.Elapsed.TotalSeconds;
            if (early > 0.0)
                Thread.Sleep((int)Math.Ceiling(early * 1000.0));
            double now = time.Elapsed.TotalSeconds;
            double dt = Math.Min(now - last, LONGEST_S);
            last = now;
            return dt;
        }
    }

    /// The machine's clock (wa-api checks a call's time against its own).
    internal sealed class MachineClock : IClock
    {
        readonly Stopwatch since = Stopwatch.StartNew();
        public long TicksMs => since.ElapsedMilliseconds;
        public long TicksUs => since.ElapsedTicks * 1000000L / Stopwatch.Frequency;
        public double UnixTime => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        public long UnixMs => (long)(UnixTime * 1000.0);
    }

    public class StackPhonesTests
    {
        [Test]
        public void ThePhonesTimeIsNeverFasterThanTheMachines()
        {
            var time = Stopwatch.StartNew();
            double last = 0.0, counted = 0.0;
            for (int i = 0; i < 20; i++)
                counted += StackPhones.NextFrame(time, ref last);
            Assert.That(counted, Is.LessThanOrEqualTo(time.Elapsed.TotalSeconds + 1e-6), "each frame counts the time that passed, no more");
            Assert.That(time.Elapsed.TotalSeconds, Is.GreaterThanOrEqualTo(20 * StackPhones.FRAME_S - 0.001), "no more than 60 a second");
        }
    }
}
