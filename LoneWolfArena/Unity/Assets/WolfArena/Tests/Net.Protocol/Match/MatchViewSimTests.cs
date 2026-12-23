// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchViewSimTests.cs. MatchView in whole matches
// (MatchRoomSim: a room whose snapshots of the cadence carry the EVENTS its crowd's ticks route to the phone,
// SimCrowd.Events, and a ROSTER after each WELCOME; the line; the phone's frame loop as the session runs it), against what
// the room sent (design/MATCH_SERVER.txt EVENTS and INTEREST, lane/matchsrv at 5678864). Every event of every snapshot the
// phone read is told exactly once, with the room's numbers in the game's units; what is about the phone while the frame
// reads its messages, on the frame its snapshot arrived; what is about the others on the first frame whose drawing passes
// its snapshot (the frame it arrived, if the drawing was past it already), each kind in the room's order, a SHOT on the
// frame its shooter is drawn with its muzzle flash. The shield walls standing are exactly those the room said went up and
// not down; the kills and deaths are the DOWNs' as the room counts them (rules.js _out). Lines: a good one, lost
// segments, a frozen line, a dropped line and a reconnect, a battle royale at 20 snapshots a second, a 30 FPS phone. Each
// prints its numbers.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchViewSimTests
    {
        const double Tau = 2 * Math.PI;

        static string S(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        static string I(long v) => v.ToString(CultureInfo.InvariantCulture);

        /// An event the room sent, as the phone read it.
        sealed class Sent
        {
            public MatchEvent E;
            public uint Tick;
            public long ReadFrame;
            public double ReadAt;                   // sim ms
        }

        /// What a match told, against what the room sent.
        sealed class Watch
        {
            public readonly List<Sent> AboutYou = new List<Sent>(), AboutOthers = new List<Sent>();
            public int NextAboutYou, NextAboutOthers;
            public long Wrong;
            public string FirstWrong;
            public double LastRender = double.NaN;  // the render tick of the frame before
            public long FramesChecked;
            public readonly long[] ToldOfKind = new long[12];
            public long DrawnShots, ShotsFlashed, ShootersGone, ToldOnArrival;
            public double SumWaitMs, WorstWaitMs;
            public long Waited;
            // the test's own reading of what came: the walls up and not down, WALL_HP and WALL_GONE of walls it never
            // had; the kills, deaths and your damage of the events told
            public readonly HashSet<int> Walls = new HashSet<int>();
            public int UnknownWalls;
            public readonly int[] Kills = new int[256], Deaths = new int[256];
            public double MyDamage;
        }

        sealed class Result
        {
            public string Name;
            public SimMatch M;
            public Watch W;

            public MatchView V => M.Phone.View;
        }

        // The test's own rule (the view's file head): what is about the phone in slot 0 is told as it arrives.
        static bool IsAboutYou(in MatchEvent e)
        {
            switch ((MatchEventKind)e.Kind)
            {
                case MatchEventKind.Hit:
                case MatchEventKind.Hurt:
                case MatchEventKind.Wall:
                case MatchEventKind.WallHp:
                case MatchEventKind.WallGone:
                    return true;
                case MatchEventKind.Shot: return e.Shooter == 0;
                case MatchEventKind.Down: return e.Victim == 0 || e.By == 0;
                case MatchEventKind.Revived: return e.Slot == 0 || e.By == 0;
                default: return false;
            }
        }

        static void Wrong(Watch w, string what)
        {
            w.Wrong++;
            if (w.FirstWrong == null) w.FirstWrong = what;
        }

        // The next event the room sent of the list the moment says (reading the messages: about you; drawing: about the
        // others), checked against the one told: its kind, its snapshot, its moment.
        static bool Next(Watch w, SimMatch m, MatchEventKind kind, uint tick, out MatchEvent e)
        {
            SimPhone p = m.Phone;
            bool reading = p.Reading;
            List<Sent> list = reading ? w.AboutYou : w.AboutOthers;
            int i = reading ? w.NextAboutYou++ : w.NextAboutOthers++;
            w.ToldOfKind[(int)kind]++;
            e = default;
            string at = " (" + kind + " of snapshot " + I(tick) + ", at " + S(m.Loop.Now) + " ms)";
            if (i >= list.Count)
            {
                Wrong(w, "told " + (reading ? "as it arrived" : "with the drawing") + " with nothing more sent so" + at);
                return false;
            }
            Sent x = list[i];
            e = x.E;
            if ((MatchEventKind)x.E.Kind != kind || x.Tick != tick)
            {
                Wrong(w, "the room's next " + (reading ? "about you" : "about the others") + " was " + (MatchEventKind)x.E.Kind
                    + " of snapshot " + I(x.Tick) + at);
                return false;
            }
            if (reading)
            {
                if (x.ReadFrame != p.Frames) Wrong(w, "not on the frame its snapshot arrived" + at);
                return true;
            }
            double r = p.Others.RenderTick;
            if (!(r >= tick)) Wrong(w, "before the drawing passed its snapshot (render tick " + S(r) + ")" + at);
            else if (x.ReadFrame != p.Frames && w.LastRender >= tick)
                Wrong(w, "not on the first frame past its snapshot (the frame before drew " + S(w.LastRender) + ")" + at);
            if (x.ReadFrame == p.Frames) w.ToldOnArrival++;
            double wait = m.Loop.Now - x.ReadAt;
            w.Waited++;
            w.SumWaitMs += wait;
            w.WorstWaitMs = Math.Max(w.WorstWaitMs, wait);
            return true;
        }

        static bool Pos(double v, short wire) => v == wire / 64.0;

        static void Listen(SimMatch m, SimCrowd crowd, Watch w)
        {
            SimPhone p = m.Phone;
            MatchView v = p.View;
            p.Read = (phone, msg) =>
            {
                if (msg.Type != RoomMsg.Snapshot) return;
                MatchSnapshot s = msg.Snapshot;
                for (int i = 0; i < s.EventCount; i++)
                {
                    var x = new Sent { E = s.Events[i], Tick = s.Tick, ReadFrame = phone.Frames, ReadAt = m.Loop.Now };
                    (IsAboutYou(in x.E) ? w.AboutYou : w.AboutOthers).Add(x);
                    switch ((MatchEventKind)x.E.Kind)
                    {
                        case MatchEventKind.Wall:
                            w.Walls.Add(x.E.Id);
                            break;
                        case MatchEventKind.WallHp:
                            if (!w.Walls.Contains(x.E.Id)) w.UnknownWalls++;
                            break;
                        case MatchEventKind.WallGone:
                            if (!w.Walls.Remove(x.E.Id)) w.UnknownWalls++;
                            break;
                    }
                }
            };
            p.AfterOthers = phone =>
            {
                w.FramesChecked++;
                if (v.WallCount != w.Walls.Count) Wrong(w, v.WallCount + " walls stand, the room's say " + w.Walls.Count + " at " + S(m.Loop.Now) + " ms");
                else
                    for (int i = 0; i < v.WallCount; i++)
                        if (!w.Walls.Contains(v.Wall(i).Id)) Wrong(w, "wall " + v.Wall(i).Id + " stands, the room took it down, at " + S(m.Loop.Now) + " ms");
                w.LastRender = phone.Others.RenderTick;
            };

            v.Shot += (in MatchShot e) =>
            {
                if (!Next(w, m, MatchEventKind.Shot, e.Tick, out MatchEvent x)) return;
                if (e.Shooter != x.Shooter || e.Weapon != x.Weapon || !Pos(e.X, x.X) || !Pos(e.Y, x.Y) || !Pos(e.Z, x.Z)
                    || (byte)e.What != x.What || e.Mine != (x.Shooter == 0))
                    Wrong(w, "a SHOT's numbers at " + S(m.Loop.Now));
                if (e.Mine) return;
                w.DrawnShots++;
                if (!p.Others.TryGet(e.Shooter, out MatchShownFighter f)) w.ShootersGone++;
                else if (f.Fired) w.ShotsFlashed++;
                else Wrong(w, "slot " + e.Shooter + "'s SHOT of " + I(e.Tick) + " told while it is drawn with no flash, at " + S(m.Loop.Now) + " ms");
            };
            v.Hit += (in MatchHit e) =>
            {
                if (!Next(w, m, MatchEventKind.Hit, e.Tick, out MatchEvent x)) return;
                if (e.Victim != x.Victim || (byte)e.Zone != x.Zone || e.Damage != x.Damage / 10.0 || e.Flags != x.Flags)
                    Wrong(w, "a HIT's numbers at " + S(m.Loop.Now));
                if ((x.Flags & HitFlags.Wall) == 0) w.MyDamage += x.Damage / 10.0;
            };
            v.Hurt += (in MatchHurt e) =>
            {
                if (!Next(w, m, MatchEventKind.Hurt, e.Tick, out MatchEvent x)) return;
                if ((byte)e.Cause != x.Cause || e.Dir != x.Dir * Tau / 256 || e.Damage != x.Damage / 10.0 || (byte)e.Zone != x.Zone || e.From != x.From)
                    Wrong(w, "a HURT's numbers at " + S(m.Loop.Now));
            };
            v.Down += (in MatchDown e) =>
            {
                if (!Next(w, m, MatchEventKind.Down, e.Tick, out MatchEvent x)) return;
                if (e.Victim != x.Victim || e.By != x.By || e.Weapon != x.Weapon || e.Flags != x.Flags || e.Mine != (x.Victim == 0 || x.By == 0))
                    Wrong(w, "a DOWN's numbers at " + S(m.Loop.Now));
                if ((x.Flags & DownFlags.Out) == 0) return;
                w.Deaths[x.Victim]++;
                if (x.By != MatchProtocol.None && crowd.TeamOf(x.By) != crowd.TeamOf(x.Victim)) w.Kills[x.By]++;
            };
            v.Revived += (in MatchRevived e) =>
            {
                if (!Next(w, m, MatchEventKind.Revived, e.Tick, out MatchEvent x)) return;
                if (e.Slot != x.Slot || e.By != x.By || e.Mine != (x.Slot == 0 || x.By == 0)) Wrong(w, "a REVIVED's numbers at " + S(m.Loop.Now));
            };
            v.FragThrown += (in MatchFragThrown e) =>
            {
                if (!Next(w, m, MatchEventKind.Frag, e.Tick, out MatchEvent x)) return;
                if (e.Id != x.Id || e.Thrower != x.Thrower || !Pos(e.X, x.X) || !Pos(e.Y, x.Y) || !Pos(e.Z, x.Z)
                    || !Pos(e.Vx, x.Vx) || !Pos(e.Vy, x.Vy) || !Pos(e.Vz, x.Vz))
                    Wrong(w, "a FRAG's numbers at " + S(m.Loop.Now));
            };
            v.Boom += (in MatchBoom e) =>
            {
                if (!Next(w, m, MatchEventKind.Boom, e.Tick, out MatchEvent x)) return;
                if (e.Id != x.Id || !Pos(e.X, x.X) || !Pos(e.Y, x.Y) || !Pos(e.Z, x.Z)) Wrong(w, "a BOOM's numbers at " + S(m.Loop.Now));
            };
            v.WallUp += (in MatchWall e) =>
            {
                if (!Next(w, m, MatchEventKind.Wall, e.Tick, out MatchEvent x)) return;
                if (e.Id != x.Id || e.Team != x.Team || !Pos(e.X, x.X) || !Pos(e.Y, x.Y) || !Pos(e.Z, x.Z) || e.Yaw != x.Yaw * Tau / 65536 || e.Hp != x.Hp)
                    Wrong(w, "a WALL's numbers at " + S(m.Loop.Now));
            };
            v.WallHp += (in MatchWallHp e) =>
            {
                if (!Next(w, m, MatchEventKind.WallHp, e.Tick, out MatchEvent x)) return;
                if (e.Id != x.Id || e.Hp != x.Hp) Wrong(w, "a WALL_HP's numbers at " + S(m.Loop.Now));
            };
            v.WallGone += (in MatchWallGone e) =>
            {
                if (e.Why != MatchWallGoneWhy.Room)
                {
                    // (no round begins in these rooms and no wall outlives 47 s)
                    Wrong(w, "wall " + e.Id + " dropped by the view (" + e.Why + ") at " + S(m.Loop.Now) + " ms");
                    return;
                }
                if (!Next(w, m, MatchEventKind.WallGone, e.Tick, out MatchEvent x)) return;
                if (e.Id != x.Id) Wrong(w, "a WALL_GONE's numbers at " + S(m.Loop.Now));
            };
            v.Noise += (in MatchNoise e) =>
            {
                if (!Next(w, m, MatchEventKind.Noise, e.Tick, out MatchEvent x)) return;
                if ((byte)e.What != x.What || !Pos(e.X, x.X) || !Pos(e.Y, x.Y) || !Pos(e.Z, x.Z)) Wrong(w, "a NOISE's numbers at " + S(m.Loop.Now));
            };
        }

        /// A match of `players` on a line (ms each way, jitter, loss), its snapshots carrying the crowd's events, played
        /// until untilMs; setup changes it before it runs.
        static Result Play(string name, ulong seed, int players, double upMs, double downMs, double jitterMs, double loss,
            double untilMs, Action<SimMatch> setup = null)
        {
            var m = new SimMatch(seed, players, upMs, downMs, jitterMs, loss);
            var crowd = new SimCrowd(players) { Events = true };
            m.Room.Crowd = crowd;
            m.Room.RoomPings = true;
            var w = new Watch();
            Listen(m, crowd, w);
            setup?.Invoke(m);
            m.RunUntil(untilMs);

            MatchView v = m.Phone.View;
            TestContext.WriteLine(name + ": " + I(v.Snapshots) + " snapshots, " + I(w.AboutYou.Count + w.AboutOthers.Count) + " events sent ("
                + I(w.AboutYou.Count) + " about you, " + I(w.AboutOthers.Count) + " about the others), " + I(v.Told) + " told ("
                + I(v.ToldAsArrived) + " as they arrived, " + I(v.ToldWithDrawing) + " with the drawing), " + I(v.Waiting)
                + " waiting at the end; right: " + (w.Wrong == 0 ? "yes" : I(w.Wrong) + " wrong, first: " + w.FirstWrong));
            TestContext.WriteLine("  the others' waited for the drawing " + S(w.Waited > 0 ? w.SumWaitMs / w.Waited : 0) + " ms on average, "
                + S(w.WorstWaitMs) + " ms at worst, " + I(w.ToldOnArrival) + " told on the frame they arrived (the drawing past them); their SHOTs "
                + I(w.DrawnShots) + ": " + I(w.ShotsFlashed) + " with the shooter's flash, " + I(w.ShootersGone) + " whose shooter the drawing no longer had");
            TestContext.WriteLine("  walls standing " + v.WallCount + ", WALL_HP or WALL_GONE of walls never had " + v.UnknownWalls + "; kills by slot "
                + string.Join(" ", KillsOf(v, crowd.Players)) + "; your damage " + S(v.MyDamage) + " HP; welcomes " + v.Welcomes);
            return new Result { Name = name, M = m, W = w };
        }

        static string[] KillsOf(MatchView v, int players)
        {
            var a = new string[players];
            for (int i = 0; i < players; i++) a[i] = I(v.Kills(i)) + "/" + I(v.Deaths(i));
            return a;
        }

        // How long the others' events wait for the drawing: on average interp_ticks and up to a frame (the drawing is that
        // far behind each snapshot as it arrives, and a snapshot's events are told on the first frame past it), and never
        // longer than the drawing's own delay (a drift past interp_ticks and an interval is a cut: MatchOthers.CutTicks)
        // and a frame.
        static double InterpMs(Result r) => r.V.Others.InterpTicks * 1000.0 / MatchProtocol.TickHz;

        static double OwnDelayMs(Result r) => r.V.Others.CutTicks * 1000.0 / MatchProtocol.TickHz + r.M.Phone.FrameMs;

        static string AboutInterp(Result r) => "interp_ticks (" + S(r.V.Others.InterpTicks) + " ticks, " + S(InterpMs(r))
            + " ms) and up to a frame (" + S(r.M.Phone.FrameMs) + " ms) on average";

        // What every match must show.
        static void Always(Result r)
        {
            Watch w = r.W;
            MatchView v = r.V;
            Assert.That(w.FramesChecked, Is.GreaterThan(500), r.Name);
            Assert.That(w.Wrong, Is.EqualTo(0), r.Name + ": " + w.FirstWrong);
            Assert.That(w.NextAboutYou, Is.EqualTo(w.AboutYou.Count), r.Name + ": every event about you told as it arrived");
            Assert.That(w.NextAboutOthers + v.Waiting, Is.EqualTo(w.AboutOthers.Count), r.Name + ": every other told, or waiting");
            double end = v.Others.RenderTick;
            for (int i = w.NextAboutOthers; i < w.AboutOthers.Count; i++)
                Assert.That(w.AboutOthers[i].Tick, Is.GreaterThan(end), r.Name + ": waiting only for a snapshot the drawing has not passed");
            Assert.That(v.Told, Is.EqualTo(w.NextAboutYou + w.NextAboutOthers), r.Name);
            Assert.That(v.ToldAsArrived, Is.EqualTo(w.NextAboutYou), r.Name);
            Assert.That(v.ToldWithDrawing, Is.EqualTo(w.NextAboutOthers), r.Name);
            Assert.That(v.ToldAtRestart + v.QueueGrown + v.WallsCleared + v.WallsExpired + v.RefusedMessages, Is.EqualTo(0), r.Name);
            for (int kind = 1; kind <= 11; kind++)
                Assert.That(w.ToldOfKind[kind], Is.GreaterThan(0), r.Name + ": " + (MatchEventKind)kind + " told");
            Assert.That(w.DrawnShots, Is.GreaterThan(50), r.Name);
            Assert.That(w.ShotsFlashed + w.ShootersGone, Is.EqualTo(w.DrawnShots), r.Name);
            Assert.That(w.ShotsFlashed, Is.GreaterThanOrEqualTo(0.95 * w.DrawnShots), r.Name + ": the tracer with the muzzle flash");
            Assert.That(v.UnknownWalls, Is.EqualTo(w.UnknownWalls), r.Name);
            for (int slot = 0; slot < 256; slot++)
            {
                Assert.That(v.Kills(slot), Is.EqualTo(w.Kills[slot]), r.Name + ": slot " + slot + "'s kills");
                Assert.That(v.Deaths(slot), Is.EqualTo(w.Deaths[slot]), r.Name + ": slot " + slot + "'s deaths");
            }
            Assert.That(v.MyDamage, Is.EqualTo(w.MyDamage).Within(1e-6), r.Name);
            Assert.That(v.RosterCount, Is.EqualTo(r.M.Room.Crowd.Players), r.Name);
            Assert.That(v.TeamOf(r.M.Room.Crowd.Players - 1), Is.EqualTo(r.M.Room.Crowd.TeamOf(r.M.Room.Crowd.Players - 1)), r.Name);
            Assert.That(r.M.Room.Kicks, Is.EqualTo(0), r.Name);
        }

        // --- lines that work ---------------------------------------------------------------------------------------------

        [Test]
        public void ASquadOnAGoodLineIsToldEveryEventOnceAtItsMoment()
        {
            Result r = Play("a squad, 25 ms each way", 601, 8, 25, 25, 5, 0, 30000);
            Always(r);
            Assert.That(r.W.AboutYou.Count + r.W.AboutOthers.Count, Is.GreaterThan(500));
            Assert.That(r.V.UnknownWalls, Is.EqualTo(2), "the first wall went up before the phone joined: its WALL_HP and WALL_GONE");
            Assert.That(r.W.ShotsFlashed, Is.EqualTo(r.W.DrawnShots), "every tracer with its flash");
            Assert.That(r.W.ToldOnArrival, Is.EqualTo(0), "the drawing is behind every snapshot that arrives");
            Assert.That(r.W.SumWaitMs / r.W.Waited, Is.InRange(InterpMs(r), InterpMs(r) + r.M.Phone.FrameMs), AboutInterp(r));
            Assert.That(r.W.WorstWaitMs, Is.LessThan(OwnDelayMs(r)));
            Assert.That(r.V.Welcomes, Is.EqualTo(1));
        }

        [Test]
        public void ABattleRoyaleAt20SnapshotsASecondIsToldTheSameWay()
        {
            Result r = Play("a battle royale of 50, 40 ms each way", 602, 50, 40, 40, 10, 0, 16000);
            Always(r);
            Assert.That(r.W.AboutOthers.Count, Is.GreaterThan(1000));
            Assert.That(r.W.SumWaitMs / r.W.Waited, Is.InRange(InterpMs(r), InterpMs(r) + r.M.Phone.FrameMs), AboutInterp(r));
        }

        [Test]
        public void APhoneAt30FramesASecondTellsTwoSnapshotsInOrderInOneFrame()
        {
            Result r = Play("a squad at 30 FPS", 603, 8, 30, 30, 5, 0, 20000, m => m.Phone.FrameMs = 1000.0 / 30);
            Always(r);
            Assert.That(r.W.ShotsFlashed, Is.GreaterThanOrEqualTo(0.98 * r.W.DrawnShots));
        }

        // --- lines that fail -------------------------------------------------------------------------------------------

        [Test]
        public void LostSegmentsDelayTheEventsWithTheirSnapshotsAndLoseNone()
        {
            // each lost segment holds the line up 220 ms: the drawing runs past the newest snapshot, and the snapshots that
            // come in a burst then tell the others' events on the frame they arrive
            Result r = Play("a squad, 2 % of segments lost", 604, 8, 40, 40, 5, 0.02, 30000);
            Always(r);
            Assert.That(r.W.ToldOnArrival, Is.GreaterThan(0));
            Assert.That(r.W.WorstWaitMs, Is.LessThan(OwnDelayMs(r)), "never longer than the drawing's own delay");
        }

        [Test]
        public void AFrozenLineHoldsTheEventsWithTheSnapshotsThenTellsThemInOrder()
        {
            Result r = Play("a squad, the line frozen 600 ms", 605, 8, 40, 40, 5, 0, 20000, m => m.Loop.At(1000, () =>
            {
                m.Phone.Socket.Down.FreezeFrom = 10000;
                m.Phone.Socket.Down.FreezeUntil = 10600;
            }));
            Always(r);
            Assert.That(r.W.ToldOnArrival, Is.GreaterThan(0), "the burst after the freeze: the drawing was past those snapshots");
        }

        [Test]
        public void ADroppedLineAndAReconnectLoseOnlyWhatTheRoomNeverSent()
        {
            // the line drops at 10 s and a new socket opens 300 ms later: the room sent nothing while the phone was away
            // and its join snapshot carries no events (room.js clears them); everything that came is told once
            Result r = Play("a squad, the line dropped for 300 ms", 606, 8, 40, 40, 5, 0, 30000, m => m.Phone.Drop(10000, 300));
            Always(r);
            Assert.That(r.V.Welcomes, Is.EqualTo(2));
            Assert.That(r.M.Phone.Welcomes, Is.EqualTo(2));
            Assert.That(r.V.Others.Restarts, Is.EqualTo(0));
        }
    }
}
