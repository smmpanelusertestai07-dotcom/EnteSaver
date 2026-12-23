// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchOthersSimTests.cs. MatchOthers in whole matches
// (MatchRoomSim: a room whose snapshots carry a crowd of others and frags, SimCrowd, INTEREST hiding each enemy now and
// then; the line; the phone's frame loop as the session runs it), against the truth the room had (design/MATCH_SERVER.txt
// SNAPSHOT, INTEREST, LAG COMPENSATION; lane/matchsrv at 3fd816a). Every frame of every match: NEVER GUESSED, what is
// drawn is exactly the others and frags of the snapshot at or before the render time. Once settled (from 4 s): how each
// was drawn (interpolated, held, carried on, stopped), how far from where the room had it at the render time (to the
// 1/64 m of pos16 and the millimetres a straight line misses a curve by), the look to the yaw16 step, one muzzle flash
// for each snapshot that says one fired. And the view the INPUT carries: the room hears the render time the phone drew
// at, and how far back that is against how far back the room believes one (room.js rewindOf: its own PINGs' round trip,
// the interpolation, the queue and 2 ticks, at most 20). Lines: a good one, jitter, lost segments, a frozen line, a room
// that stood still, a dropped line and a reconnect, a battle royale at 20 snapshots a second, a 30 FPS phone. Each prints
// its numbers.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchOthersSimTests
    {
        static string S(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        static string Pc(long part, long whole) => whole > 0 ? S(100.0 * part / whole) + " %" : "-";

        /// What a match drew. The never-guessed check runs on every frame; the rest from From (sim ms) on.
        sealed class Watch
        {
            public double From;
            public long Drawn, Interpolated, Held, Extrapolated, Stopped, FragsDrawn, FragsInterpolated;
            public double WorstInterp, SumInterp, WorstYaw, WorstFrag, SumPast;
            public long Flashes, FramesChecked, Wrong;
            public string FirstWrong;
            // when (sim ms) the drawing was first and last past the limit, and when it last cut
            public double FirstPastLimit = double.NaN, LastPastLimit = double.NaN, CutAt = double.NaN;
            public long PastLimitSeen, CutsSeen;
        }

        sealed class Result
        {
            public string Name;
            public SimMatch M;
            public Watch W;
            public long Views, Clamped, Ahead, HeardChecked;
            public double MeanLag, MeanMeasure, WorstOver, WorstHeard, Rtt;
            public long FlagsPassed;

            public MatchOthers O => M.Phone.Others;
        }

        // The newest snapshot the phone kept at or before render time r (the oldest MatchOthers still keeps, if r is
        // before it: drawn as it says until the drawing reaches it).
        static int SnapshotAt(SimPhone p, double r)
        {
            List<uint> ticks = p.KeptTicks;
            int lo = Math.Max(0, ticks.Count - MatchOthers.Kept), hi = ticks.Count - 1, k = lo;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (ticks[mid] <= r)
                {
                    k = mid;
                    lo = mid + 1;
                }
                else hi = mid - 1;
            }
            return k;
        }

        static int Bits(ulong[] set)
        {
            int n = 0;
            foreach (ulong v in set)
                for (ulong b = v; b != 0; b &= b - 1) n++;
            return n;
        }

        static void Wrong(Watch w, string what)
        {
            w.Wrong++;
            if (w.FirstWrong == null) w.FirstWrong = what;
        }

        static void Look(SimMatch m, SimCrowd crowd, Watch w, SimPhone p)
        {
            MatchOthers o = p.Others;
            for (int i = 0; i < o.Count; i++)
                if (o[i].Fired) w.Flashes++;
            if (o.FramesPastLimit > w.PastLimitSeen)
            {
                if (double.IsNaN(w.FirstPastLimit)) w.FirstPastLimit = m.Loop.Now;
                w.LastPastLimit = m.Loop.Now;
                w.PastLimitSeen = o.FramesPastLimit;
            }
            if (o.Cuts > w.CutsSeen)
            {
                w.CutAt = m.Loop.Now;
                w.CutsSeen = o.Cuts;
            }
            double r = o.RenderTick;
            if (double.IsNaN(r))
            {
                if (o.Count != 0 || o.FragCount != 0) Wrong(w, "drawn before the first snapshot");
                return;
            }
            if (o.Restarts != 0) Wrong(w, "a restart (no room restarts here)");
            // NEVER GUESSED: exactly the others and the frags of the snapshot at or before the render time
            w.FramesChecked++;
            int k = SnapshotAt(p, r);
            ulong[] slots = p.KeptSlots[k], frags = p.KeptFrags[k];
            string at = " at " + S(m.Loop.Now) + " ms, render tick " + S(r) + ", snapshot " + p.KeptTicks[k];
            if (o.Count != Bits(slots)) Wrong(w, o.Count + " others drawn, " + Bits(slots) + " sent" + at);
            for (int i = 0; i < o.Count; i++)
                if (!SimPhone.Has(slots, o[i].Slot)) Wrong(w, "slot " + o[i].Slot + " drawn, not sent" + at);
            if (o.FragCount != Bits(frags)) Wrong(w, o.FragCount + " frags drawn, " + Bits(frags) + " sent" + at);
            for (int i = 0; i < o.FragCount; i++)
                if (!SimPhone.Has(frags, o.Frag(i).Id)) Wrong(w, "frag " + o.Frag(i).Id + " drawn, not sent" + at);
            if (m.Loop.Now < w.From) return;

            // against the truth at the render time
            for (int i = 0; i < o.Count; i++)
            {
                ref readonly MatchShownFighter f = ref o[i];
                crowd.Fighter(f.Slot, r, out double x, out double y, out double z, out double yaw, out _);
                double dx = f.X - x, dy = f.Y - y, dz = f.Z - z;
                double e = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                w.Drawn++;
                switch (f.How)
                {
                    case MatchShownHow.Interpolated:
                        w.Interpolated++;
                        w.SumInterp += e;
                        w.WorstInterp = Math.Max(w.WorstInterp, e);
                        w.WorstYaw = Math.Max(w.WorstYaw, Math.Abs(Math.IEEERemainder(f.Yaw - yaw, 2 * Math.PI)));
                        break;
                    case MatchShownHow.Held:
                        w.Held++;
                        w.SumPast += e;
                        break;
                    case MatchShownHow.Extrapolated:
                        w.Extrapolated++;
                        w.SumPast += e;
                        break;
                    case MatchShownHow.Stopped:
                        w.Stopped++;
                        w.SumPast += e;
                        break;
                }
            }
            SimCrowd.FragsAt((long)Math.Floor(r), out long first, out long last);
            for (int i = 0; i < o.FragCount; i++)
            {
                ref readonly MatchShownFrag g = ref o.Frag(i);
                w.FragsDrawn++;
                if (g.How != MatchShownHow.Interpolated) continue;
                w.FragsInterpolated++;
                long id = -1;
                for (long j = first; j <= last; j++)
                    if (SimCrowd.FragId(j) == g.Id) id = j;
                if (id < 0)
                {
                    Wrong(w, "frag " + g.Id + " interpolated, not in the air at " + S(r));
                    continue;
                }
                crowd.Frag(id, r, out double x, out double y, out double z);
                double dx = g.X - x, dy = g.Y - y, dz = g.Z - z;
                w.WorstFrag = Math.Max(w.WorstFrag, Math.Sqrt(dx * dx + dy * dy + dz * dz));
            }
        }

        /// A match of `players` on a line (ms each way, jitter, loss) with the crowd and the room's PINGs, played until
        /// untilMs; setup changes it before it runs (a freeze, a stall, a drop, the frame rate).
        static Result Play(string name, ulong seed, int players, double upMs, double downMs, double jitterMs, double loss,
            double untilMs, Action<SimMatch> setup = null)
        {
            var m = new SimMatch(seed, players, upMs, downMs, jitterMs, loss);
            var crowd = new SimCrowd(players);
            m.Room.Crowd = crowd;
            m.Room.RoomPings = true;
            var w = new Watch { From = 4000 };
            m.Phone.AfterOthers = p => Look(m, crowd, w, p);
            setup?.Invoke(m);
            m.RunUntil(untilMs);

            var res = new Result { Name = name, M = m, W = w, Rtt = m.Room.Rtt };
            SimRoom room = m.Room;
            SimPhone phone = m.Phone;
            // the view the room hears: the phone's render time when it sampled the INPUT's first tick (to 1/256), and
            // how far back it is from the tick before the step against how far back the room believes one. Only the
            // first tick of the INPUT the room took carries a view of its own: the room gives tick i of an INPUT its
            // view + i, and a seq that led an INPUT the room dropped as early may come again as a later tick of another
            // (the early rebase gives it again, in INPUTs that may start a seq before)
            double sumLag = 0, sumMeasure = 0;
            for (int i = 0; i < room.ViewOf.Count; i++)
            {
                long seq = room.ViewSeq[i];
                if (room.ViewLed[i] && phone.Sampled.TryGetValue(seq, out MatchInputSample sample) && !double.IsNaN(sample.ViewTick))
                {
                    res.HeardChecked++;
                    res.WorstHeard = Math.Max(res.WorstHeard, Math.Abs(room.ViewOf[i] - sample.ViewTick));
                }
                if (room.ViewStepAt[i] < w.From) continue;
                double lag = room.ViewStepTick[i] - 1 - room.ViewOf[i];
                double believed = Math.Min(room.ViewMeasure[i], SimRoom.RewindMax);
                res.Views++;
                sumLag += lag;
                sumMeasure += room.ViewMeasure[i];
                if (lag < 0) res.Ahead++;
                else if (lag > believed + 1e-9)
                {
                    res.Clamped++;
                    res.WorstOver = Math.Max(res.WorstOver, lag - believed);
                }
            }
            res.MeanLag = res.Views > 0 ? sumLag / res.Views : double.NaN;
            res.MeanMeasure = res.Views > 0 ? sumMeasure / res.Views : double.NaN;
            // the muzzle flashes owed: every others' Fired of every snapshot kept that the drawing passed
            for (int i = 0; i < phone.KeptTicks.Count; i++)
                if (phone.KeptTicks[i] <= phone.Others.RenderTick) res.FlagsPassed += phone.KeptFired[i];

            MatchOthers o = phone.Others;
            TestContext.WriteLine(name + ": " + o.Snapshots + " snapshots (" + o.Stale + " stale), " + w.FramesChecked
                + " frames checked, never guessed: " + (w.Wrong == 0 ? "yes" : w.Wrong + " wrong, first: " + w.FirstWrong));
            TestContext.WriteLine("  from 4 s: " + w.Drawn + " fighters drawn: interpolated " + Pc(w.Interpolated, w.Drawn) + ", held "
                + Pc(w.Held, w.Drawn) + ", carried on " + Pc(w.Extrapolated, w.Drawn) + ", stopped " + Pc(w.Stopped, w.Drawn)
                + "; frames past the newest " + Pc(o.FramesPastNewest, o.Frames) + ", past the limit " + Pc(o.FramesPastLimit, o.Frames)
                + "; cuts " + o.Cuts + (o.Cuts > 0 ? " (the last at " + S(w.CutAt) + " ms)" : "")
                + (w.PastLimitSeen > 0 ? "; past the limit from " + S(w.FirstPastLimit) + " to " + S(w.LastPastLimit) + " ms" : ""));
            TestContext.WriteLine("  interpolated: " + S(100 * w.SumInterp / Math.Max(1, w.Interpolated)) + " cm from the truth on average, "
                + S(100 * w.WorstInterp) + " cm at worst, the look " + S(w.WorstYaw * 180 / Math.PI) + " degrees at worst; frags "
                + Pc(w.FragsInterpolated, w.FragsDrawn) + " interpolated, " + S(100 * w.WorstFrag) + " cm at worst; drawn as past a snapshot "
                + "(an enemy going out of sight, a round's move, a late line) " + S(100 * w.SumPast / Math.Max(1, w.Held + w.Extrapolated + w.Stopped))
                + " cm on average");
            TestContext.WriteLine("  muzzle flashes " + w.Flashes + " of " + res.FlagsPassed + " Fired passed; the room's round trip "
                + S(res.Rtt) + " ms; views: " + res.Views + ", the room heard the drawn time to " + S(res.WorstHeard * 256) + "/256 tick ("
                + res.HeardChecked + " INPUTs), " + S(res.MeanLag) + " ticks back from the tick before the step on average, the room's "
                + "measure " + S(res.MeanMeasure) + " (round trip, interp_ticks, queue, 2) capped at " + S(SimRoom.RewindMax)
                + ": further back than it believes " + Pc(res.Clamped, res.Views) + " (by " + S(res.WorstOver) + " ticks at most), ahead of it "
                + Pc(res.Ahead, res.Views));
            return res;
        }

        // What every match must show.
        static void Always(Result r)
        {
            Assert.That(r.W.FramesChecked, Is.GreaterThan(500), r.Name);
            Assert.That(r.W.Wrong, Is.EqualTo(0), r.Name + ", never guessed: " + r.W.FirstWrong);
            Assert.That(r.O.Refused + r.O.Dropped + r.O.Restarts, Is.EqualTo(0), r.Name);
            Assert.That(r.W.WorstInterp, Is.LessThan(0.02), r.Name + ": interpolated within the pos16 quantum and the millimetres a line misses a curve by");
            Assert.That(r.W.WorstYaw, Is.LessThan(0.001), r.Name + ": the look interpolated the short way round, to the yaw16 step");
            Assert.That(r.W.WorstFrag, Is.LessThan(0.02), r.Name);
            Assert.That(r.M.Phone.RoomPings, Is.GreaterThan(10), r.Name);
            Assert.That(r.M.Room.RoomPongs, Is.GreaterThan(10), r.Name);
            Assert.That(r.HeardChecked, Is.GreaterThan(100), r.Name);
            Assert.That(r.WorstHeard, Is.LessThanOrEqualTo(0.5 / 256 + 1e-9), r.Name + ": the room hears the render time the phone drew at");
            Assert.That(r.Views, Is.GreaterThan(500), r.Name);
            Assert.That(r.Ahead, Is.EqualTo(0), r.Name + ": no view after the tick before the step");
            Assert.That(r.MeanLag, Is.LessThan(r.MeanMeasure), r.Name + ": the views are no further back than the room's own measure of a phone's delay");
            Assert.That(r.M.Room.Kicks, Is.EqualTo(0), r.Name);
        }

        // --- lines that work ---------------------------------------------------------------------------------------------

        [Test]
        public void ASquadOnAGoodLineIsDrawnBetweenSnapshotsWhereTheRoomHadIt()
        {
            Result r = Play("a squad, 25 ms each way", 501, 8, 25, 25, 5, 0, 20000);
            Always(r);
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.99 * r.W.Drawn),
                "between two snapshots, but for the 2 ticks before an enemy goes out of sight or a round moves everyone");
            Assert.That(r.W.Held + r.W.Stopped, Is.EqualTo(0));
            Assert.That(r.O.FramesPastNewest, Is.EqualTo(0));
            Assert.That(r.O.Cuts, Is.EqualTo(0));
            Assert.That(r.W.Flashes, Is.EqualTo(r.FlagsPassed), "one flash for each snapshot that says one fired");
            Assert.That(r.Clamped, Is.EqualTo(0), "the room believes every view (its round trip is short enough)");
        }

        [Test]
        public void JitterOfUpToASnapshotIntervalStaysBetweenSnapshots()
        {
            Result r = Play("a squad, 40 ms each way and 30 ms of jitter", 502, 8, 40, 40, 30, 0, 20000);
            Always(r);
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.99 * r.W.Drawn));
            Assert.That(r.O.FramesPastNewest, Is.EqualTo(0), "a snapshot later than its fellows by up to an interval finds the drawing before it");
            Assert.That(r.O.Cuts, Is.EqualTo(0));
            Assert.That(r.W.Flashes, Is.EqualTo(r.FlagsPassed));
        }

        [Test]
        public void ABattleRoyaleAt20SnapshotsASecondIsDrawnTheSameWay()
        {
            Result r = Play("a battle royale of 50, 40 ms each way", 503, 50, 40, 40, 10, 0, 16000);
            Always(r);
            Assert.That(r.O.InterpTicks, Is.EqualTo(MatchProtocol.InterpTicks(3)));
            Assert.That(r.W.Drawn, Is.GreaterThan(20000));
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.985 * r.W.Drawn));
            Assert.That(r.O.FramesPastNewest, Is.EqualTo(0));
            Assert.That(r.O.Cuts, Is.EqualTo(0));
            Assert.That(r.W.Flashes, Is.EqualTo(r.FlagsPassed));
        }

        [Test]
        public void APhoneAt30FramesASecondLosesNoFlash()
        {
            Result r = Play("a squad at 30 FPS", 504, 8, 30, 30, 5, 0, 20000, m => m.Phone.FrameMs = 1000.0 / 30);
            Always(r);
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.99 * r.W.Drawn));
            Assert.That(r.O.FramesPastNewest, Is.EqualTo(0));
            Assert.That(r.O.Cuts, Is.EqualTo(0));
            Assert.That(r.W.Flashes, Is.EqualTo(r.FlagsPassed), "a snapshot passed between two frames still flashes");
        }

        // --- lines that fail -------------------------------------------------------------------------------------------

        [Test]
        public void LostSegmentsStopTheDrawingForAMomentWithoutACut()
        {
            // each lost segment holds the line up 220 ms (TCP sends it again): the drawing passes the newest snapshot,
            // carries the others on to the limit and stops them there, and the burst that follows is no new timeline.
            // How many frames it interpolates hangs on how many segments of the way down the match loses: 82 to 95 %
            // (89 % on average) over the seeds 500 .. 539 of this match, with this clock and the one before it, so at
            // least 80 % (90 %, the old mark, held for half of those seeds only)
            Result r = Play("a squad, 2 % of segments lost", 505, 8, 40, 40, 5, 0.02, 30000);
            Always(r);
            Assert.That(r.O.FramesPastLimit, Is.GreaterThan(0));
            Assert.That(r.W.Stopped, Is.GreaterThan(0));
            Assert.That(r.O.Cuts, Is.EqualTo(0));
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.8 * r.W.Drawn));
            Assert.That(r.W.Flashes, Is.EqualTo(r.FlagsPassed));
        }

        [Test]
        public void AFrozenLineStopsTheOthersThenTheyGoOnWithoutACut()
        {
            Result r = Play("a squad, the line frozen 600 ms", 506, 8, 40, 40, 5, 0, 20000, m => m.Loop.At(1000, () =>
            {
                m.Phone.Socket.Down.FreezeFrom = 10000;
                m.Phone.Socket.Down.FreezeUntil = 10600;
            }));
            Always(r);
            Assert.That(r.W.FirstPastLimit, Is.GreaterThan(10000), "stopped past the limit only while the line was frozen");
            Assert.That(r.W.LastPastLimit, Is.LessThan(10600 + 100));
            Assert.That(r.W.Stopped, Is.GreaterThan(0));
            Assert.That(r.O.Cuts, Is.EqualTo(0), "the room's clock went on: no new timeline");
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.95 * r.W.Drawn));
            Assert.That(r.W.Flashes, Is.EqualTo(r.FlagsPassed));
        }

        [Test]
        public void ARoomThatStoodStillIsFollowedWithOneCut()
        {
            // the room stands still 400 ms, steps 6 ticks and skips the rest: its clock runs 18 ticks behind from then on
            Result r = Play("a squad, the room still for 400 ms", 507, 8, 40, 40, 5, 0, 20000, m =>
            {
                m.Room.StallFrom = 10000;
                m.Room.StallUntil = 10400;
            });
            Always(r);
            Assert.That(r.M.Room.SkippedTicks, Is.GreaterThan(10));
            Assert.That(r.O.Cuts, Is.EqualTo(1));
            Assert.That(r.W.CutAt, Is.GreaterThan(10400).And.LessThan(10400 + 150), "on the second frame with a snapshot after the stall");
            Assert.That(r.W.FirstPastLimit, Is.GreaterThan(10000));
            Assert.That(r.W.LastPastLimit, Is.LessThan(r.W.CutAt));
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.95 * r.W.Drawn));
            Assert.That(r.W.Flashes, Is.EqualTo(r.FlagsPassed));
        }

        [Test]
        public void ADroppedLineAndAReconnectKeepTheBuffer()
        {
            // the line drops at 10 s, a new socket opens 300 ms later: a WELCOME whose tick went on, the join's snapshot
            // (fresh, at the room's tick), then the cadence again; what was kept stays, nothing is slid across the gap
            Result r = Play("a squad, the line dropped for 300 ms", 508, 8, 40, 40, 5, 0, 20000, m => m.Phone.Drop(10000, 300));
            Always(r);
            Assert.That(r.M.Phone.Welcomes, Is.EqualTo(2));
            Assert.That(r.W.FirstPastLimit, Is.GreaterThan(10000));
            Assert.That(r.W.LastPastLimit, Is.LessThan(10000 + 300 + 300), "until the new socket's first snapshots");
            Assert.That(r.O.Cuts, Is.EqualTo(0), "the render clock ran on through the drop: the new snapshots find it where they put it");
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.95 * r.W.Drawn));
        }

        // --- LAG COMPENSATION's cap ------------------------------------------------------------------------------------

        [TestCase(60.0)]
        [TestCase(75.0)]
        public void AFarLinesViewsAreBelievedUpToTheRoomsCap(double oneWayMs)
        {
            // The room believes a view as far back as its own measure of the phone's delay (the round trip, interp_ticks,
            // the queue and 2 ticks), up to the cap of 20 ticks: in a squad every view up to a round trip of about 200 ms
            // (room.js rewindOf; lag_allowance.test's phone 150 ms away, the paid rooms' cap)
            Result r = Play("a squad, " + S(oneWayMs) + " ms each way", 509, 8, oneWayMs, oneWayMs, 5, 0, 20000);
            Always(r);
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.99 * r.W.Drawn));
            Assert.That(r.Clamped, Is.EqualTo(0), "the room believes every view");
            Assert.That(r.MeanMeasure, Is.LessThan(SimRoom.RewindMax));
        }

        [TestCase(125.0)]
        [TestCase(150.0)]
        public void ASlowLinesViewsAreFurtherBackThanTheRoomsCap(double oneWayMs)
        {
            // The views are honest (within the room's own measure of a phone's delay), but past a round trip of about
            // 200 ms in a squad (about 100 ms in a battle royale, whose interpolation is 9 ticks and whose queue is near 3)
            // that measure passes the cap of 20 ticks (room.js LIMITS.REWIND), and the room traces such a phone's shots
            // later than it drew the others (from a round trip of 250 ms on, every view: lag_allowance.test's phone 300 ms
            // away).
            Result r = Play("a squad, " + S(oneWayMs) + " ms each way", 509, 8, oneWayMs, oneWayMs, 5, 0, 20000);
            Always(r);
            Assert.That(r.W.Interpolated, Is.GreaterThanOrEqualTo(0.99 * r.W.Drawn), "a slow line is drawn as well as a fast one");
            Assert.That(r.MeanLag, Is.GreaterThan(SimRoom.RewindMax));
            Assert.That(r.Clamped, Is.EqualTo(r.Views));
        }
    }
}
