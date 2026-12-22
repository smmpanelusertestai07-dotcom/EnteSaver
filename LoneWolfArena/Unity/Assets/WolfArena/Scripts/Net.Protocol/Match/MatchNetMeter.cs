// The test-world build: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchNetMeter.cs (WolfArena.Net.Protocol, engine-free).
// WHAT THE NETWORK DID TO ONE ONLINE MATCH ON THIS PHONE, in numbers, for a test with two phones on the private test world
// (WolfArena.Server.TestWorldBuild): two short lines for the debug overlay, new once a second while the match is on, and one
// line for the log when it is over. It reads what the match's client counts already (MatchClock, MatchOthers, MatchView,
// MatchSocket) once a frame and changes nothing there. No id, no name, no address and no ticket is in its texts.
//
// THE NUMBERS
//   ping   the round trip to the room (MatchClock.RttMs, the game's own ping: its PONGs', one every 2 s, smoothed).
//   tick   the room's tick on the newest snapshot, and how many went by in a second here. 60 while the server keeps up: a
//          room that stood still for more than 6 ticks skips the rest (room.js _wake), so its clock falls behind.
//   snap   snapshots read in a second: the room makes one every snap_every ticks (30 a second in a room of up to 8 players,
//          20 in a bigger one).
//   lost   snapshots the room's tick went past and this phone never read, on one and the same socket. The match server's
//          line is a WebSocket over TCP, which brings every byte or ends: anything but 0 was never put on the line.
//   late   times the others' drawing ran past the newest snapshot (MatchOthers.FramesPastNewest, counted once each time it
//          begins): the next one came later than the 3 snapshots the drawing waits. The player sees the others run on, stop
//          and jump.
// The log's line has them over the whole match, from its WELCOME to its RESULT (or until it went without one), and:
//   the lowest and the highest ping, the longest wait between two snapshots (as fine as a frame), how often the PHONE stood
//   still (MatchClock.Stalls: a long frame, not the line's fault), how often the match came back on a new socket after its
//   line was lost (the time away counts in none of the rates, and nothing in it as lost), and the bytes both ways.
// A new match starts every number again, also on the same client (MatchClient.Begin: its frames count from 0 again).
// Tests: Tests/Net.Protocol/Match/MatchNetMeterTests.cs.
using System;
using System.Globalization;

namespace WolfArena.Net.Protocol.Match
{
    /// What the meter reads of an online match, one frame's (see the file's head).
    public struct MatchNetReading
    {
        /// In a room: its WELCOME came. False: no match (every other number is 0).
        public bool On;
        /// The room's RESULT came.
        public bool Ended;
        /// The client's frames (0 again: a new match), its WELCOMEs (one more each time the match came back) and the number
        /// of its socket.
        public long Frames;
        public int Welcomes, Socket;
        /// WELCOME's snap_every; the newest snapshot's tick; the snapshots read.
        public int SnapEvery;
        public uint Tick;
        public int Snapshots;
        /// Frames that drew the others past the newest snapshot.
        public long PastNewest;
        /// The round trip now (ms) and the PONGs it was made of.
        public double RttMs;
        public int Pongs;
        /// The phone's own long frames.
        public int Stalls;
        public long BytesDown, BytesUp;

        /// The numbers of `client`'s match now (null: none).
        public static MatchNetReading Of(MatchClient client)
        {
            if (client == null || !client.View.HasWelcome) return default;
            return new MatchNetReading
            {
                On = true,
                Ended = client.View.HasEnded,
                Frames = client.Frames,
                Welcomes = client.View.Welcomes,
                Socket = client.Socket.Connects,
                SnapEvery = client.Others.SnapEvery,
                Tick = client.Others.NewestTick,
                Snapshots = client.Others.Snapshots,
                PastNewest = client.Others.FramesPastNewest,
                RttMs = client.Clock.RttMs,
                Pongs = client.Clock.Pongs,
                Stalls = client.Clock.Stalls,
                BytesDown = client.Socket.BytesDown,
                BytesUp = client.Socket.BytesUp,
            };
        }
    }

    /// The network's numbers of one online match after another (see the file's head).
    public sealed class MatchNetMeter
    {
        /// The overlay's text is new this often (ms).
        public const double TextMs = 1000;

        bool have;                  // a match is being counted, or was and its client is still there
        bool told;                  // ... its log line was made
        MatchNetReading first, last;
        double startAt, textAt;
        bool inLate;

        // since the match began
        double pingSum, pingLow, pingHigh;
        int pings;
        long lost, late;
        double snapAt;              // when the newest snapshot was read; NaN before this socket's first
        double longestMs;
        long ranTicks;              // the room's ticks and the snapshots between two that were read on one socket ...
        long ranSnaps;
        double ranMs;               // ... and the time between them
        // since the text was new
        long textTicks, textSnaps;
        double textRanMs;

        string summary;

        /// The debug overlay's two lines ("ping 38 ms  tick 12345 60/s", "snap 30/s  lost 0  late 0"), or "" while no match
        /// is on (until TextMs after its WELCOME, and after its RESULT).
        public string Text { get; private set; } = "";

        /// The match's numbers so far.
        public long Lost => lost;
        public long Late => late;

        /// The log's line of a match that is over, once (null: none is waiting).
        public string TakeSummary()
        {
            string s = summary;
            summary = null;
            return s;
        }

        /// One frame at the phone's `nowMs`, with the match's numbers in it. True when Text is new.
        public bool Step(in MatchNetReading r, double nowMs)
        {
            bool changed = false;
            if (have && (!r.On || r.Frames < last.Frames))
            {
                Over(nowMs, false);             // (gone without its RESULT; nothing when its line was made)
                have = false;
                changed = Say("");
            }
            if (!r.On) return changed;
            if (!have) Begin(in r, nowMs);
            else if (!told) Count(in r, nowMs);
            last = r;
            if (r.Ended) Over(nowMs, true);
            if (told) return Say("");
            if (nowMs - textAt < TextMs) return changed;
            string text = Now(in r);
            textAt = nowMs;
            textTicks = textSnaps = 0;
            textRanMs = 0;
            return Say(text);
        }

        void Begin(in MatchNetReading r, double nowMs)
        {
            have = true;
            told = inLate = false;
            first = r;
            startAt = textAt = nowMs;
            pingSum = pingLow = pingHigh = 0;
            pings = 0;
            lost = late = 0;
            snapAt = r.Snapshots > 0 ? nowMs : double.NaN;
            longestMs = 0;
            ranTicks = ranSnaps = textTicks = textSnaps = 0;
            ranMs = textRanMs = 0;
        }

        void Count(in MatchNetReading r, double nowMs)
        {
            if (r.Pongs != last.Pongs && r.RttMs > 0)
            {
                pingLow = pings == 0 ? r.RttMs : Math.Min(pingLow, r.RttMs);
                pingHigh = Math.Max(pingHigh, r.RttMs);
                pingSum += r.RttMs;
                pings++;
            }
            if (r.Socket != last.Socket) snapAt = double.NaN;     // (the time away is no wait for a snapshot)
            int came = r.Snapshots - last.Snapshots;
            if (came > 0)
            {
                if (!double.IsNaN(snapAt) && r.Tick >= last.Tick)     // (a restarted room's tick is behind: another count)
                {
                    long ticks = (long)r.Tick - last.Tick;
                    double wait = nowMs - snapAt;
                    lost += Math.Max(0, ticks / Math.Max(1, r.SnapEvery) - came);
                    longestMs = Math.Max(longestMs, wait);
                    ranTicks += ticks;
                    ranSnaps += came;
                    ranMs += wait;
                    textTicks += ticks;
                    textSnaps += came;
                    textRanMs += wait;
                }
                snapAt = nowMs;
            }
            bool past = r.PastNewest > last.PastNewest;
            if (past && !inLate) late++;
            inLate = past;
        }

        // the overlay's two lines: the last second's rates
        string Now(in MatchNetReading r)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            return "ping " + (r.RttMs > 0 ? r.RttMs.ToString("0", inv) + " ms" : "-") + "  tick " + r.Tick.ToString(inv) + " "
                + Rate(textTicks, textRanMs).ToString("0", inv) + "/s\nsnap " + Rate(textSnaps, textRanMs).ToString("0", inv)
                + "/s  lost " + lost.ToString(inv) + "  late " + late.ToString(inv);
        }

        // the log's line, once a match
        void Over(double nowMs, bool result)
        {
            if (told) return;
            told = true;
            CultureInfo inv = CultureInfo.InvariantCulture;
            summary = "WolfArena: online match " + (result ? "over" : "left before its result") + ": "
                + ((nowMs - startAt) / 1000).ToString("0", inv) + " s, ping "
                + (pings > 0 ? (pingSum / pings).ToString("0", inv) + " ms (" + pingLow.ToString("0", inv) + " to " + pingHigh.ToString("0", inv) + ")" : "not measured")
                + ", server tick " + Rate(ranTicks, ranMs).ToString("0.0", inv) + "/s, snapshots " + Rate(ranSnaps, ranMs).ToString("0.0", inv)
                + "/s, lost " + lost.ToString(inv) + ", late " + late.ToString(inv) + ", longest wait " + longestMs.ToString("0", inv)
                + " ms, phone stood still " + (last.Stalls - first.Stalls).ToString(inv) + "x, line lost and back "
                + (last.Welcomes - first.Welcomes).ToString(inv) + "x, " + ((last.BytesDown - first.BytesDown) / 1024).ToString(inv)
                + " KB down, " + ((last.BytesUp - first.BytesUp) / 1024).ToString(inv) + " KB up";
        }

        static double Rate(long count, double ms) => ms > 0 ? count * 1000.0 / ms : 0;

        bool Say(string text)
        {
            if (string.Equals(text, Text, StringComparison.Ordinal)) return false;
            Text = text;
            return true;
        }
    }
}
