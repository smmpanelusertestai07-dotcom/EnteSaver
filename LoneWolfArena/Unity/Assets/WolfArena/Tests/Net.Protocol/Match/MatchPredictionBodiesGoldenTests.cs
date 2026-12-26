// sp-net lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchPredictionBodiesGoldenTests.cs. MatchPrediction's
// BODY RULES (its head; design/MATCH_SERVER.txt BODIES, PREDICTION) against the room's own code: Goldens/Match/predict_bodies.json,
// made by `predict_vectors.mjs bodies` from the match server's in-process room and its bodies.js (the script's head: THE SECOND
// FILE). A fighter lies down, crawls, turns, crouches, stands up and jumps at a wall, in a corner, between two walls, on a ramp
// and over its edge, behind its own shield walls and beside another who does the same. From a snapshot through the 21 input
// ticks after it (a round trip of a third of a second) the phone must have it where the prediction with the server's own
// bodies.js has it, and so, but for what no snapshot could tell it, where the room had it.
//   - "end" is the server's prediction, "room" the room itself. Within a centimetre: the two ports of the step part by
//     millimetres at a wall (MatchPredictionGoldenTests), and one stretch of a run may be a tick apart where a body slides off
//     an edge (which one is the runtime's single-precision arithmetic: Unity's Mono has another than .NET).
//   - beside another ("bodies") the place is only as good as what the wire says of him: how he lies it does not say, and he goes
//     on for the 21 ticks. There the phone must be nearer to the room than without the rules, and no more than a body's width off.
//     Where the two lie in each other by the wire ("guess": the server's own code has no answer to that) the phone keeps out of
//     it (MatchBodies.Begin) and only the room is asked.
// Each run's lines in the test's output say what the rules are worth and what they cost: the own fighter beside the room's with
// and without them, and the time of 30 ticks stepped again (Stopwatch; of the quickest tenth: the machine has other work too).
// [Category("Golden")]: it reads the goldens.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public sealed class MatchPredictionBodiesGoldenTests
    {
        static Dictionary<string, object> root;

        static Dictionary<string, object> Root =>
            root ?? (root = MatchVectors.Obj(MatchVectors.Load("predict_bodies.json")));

        sealed class Run
        {
            public string Name;
            public readonly List<double> OffServer = new List<double>(), OffRoom = new List<double>();
            public int Lying, OtherStance, OtherLying;
            public long Pushes;
            public readonly List<double> TickMs = new List<double>();
            public string Worst = "";

            public int Over(List<double> of, double m)
            {
                int n = 0;
                foreach (double v in of)
                    if (v > m) n++;
                return n;
            }

            public double Most(List<double> of, double share = 1)
            {
                var v = new List<double>(of);
                v.Sort();
                return v[Math.Min(v.Count - 1, (int)(v.Count * share))];
            }

            public override string ToString() => string.Format(CultureInfo.InvariantCulture,
                "{0}: {1} stretches; beside the server's own prediction ({2}): {3} over 1 cm, worst {4:0.0} cm; beside the room: {5} over " +
                "1 cm, one in ten over {6:0.0} cm, worst {7:0.0} cm; ended lying {8}, another stance {9}, lying another way {10}; pushed {11} times; 30 ticks stepped again {12:0.00} ms{13}",
                Name, OffRoom.Count, OffServer.Count, Over(OffServer, 0.01), 100 * Most(OffServer), Over(OffRoom, 0.01), 100 * Most(OffRoom, 0.9),
                100 * Most(OffRoom), Lying, OtherStance, OtherLying, Pushes, 30 * Most(TickMs, 0.1), Worst);
        }

        /// The walls, a corner, a gap a lying body just fits, ramps, the ramps' edges (over which a lying body loses its lean, and the
        /// room has its legs out of the ramp 17 and 26 cm further on in one tick: keepOut) and the own shield walls: nothing the
        /// phone does not know, so it stands where the room has it.
        [Test]
        public void AtTheWallsThePhoneHasItsFighterWhereTheRoomHasIt(
            [Values("wall", "corner", "gap", "ramp", "ledge", "ledge2", "shield")] string name)
        {
            Run with = Step(name, true), without = Step(name, false);
            TestContext.WriteLine("with the body rules " + with);
            TestContext.WriteLine("without them " + without);
            Assert.That(with.OffServer.Count, Is.EqualTo(with.OffRoom.Count), "no guess in it");
            Assert.That(with.Lying, Is.GreaterThan(with.OffRoom.Count / 4), "much of it lying");
            Assert.That(with.Pushes, Is.GreaterThan(40), "the rules had something to do");
            foreach (List<double> off in new[] { with.OffServer, with.OffRoom })
            {
                Assert.That(with.Over(off, 0.01), Is.LessThanOrEqualTo(1), with.ToString());
                Assert.That(with.Most(off), Is.LessThan(0.05), with.ToString());
            }
            Assert.That(with.OtherStance, Is.Zero, with.ToString());
            // ... and the vectors see what the rules are for
            Assert.That(without.Over(without.OffRoom, 0.01), Is.GreaterThan(5), without.ToString());
            Assert.That(without.Most(without.OffRoom), Is.GreaterThan(0.09), without.ToString());
        }

        [Test]
        public void BesideAnotherItIsNearerToTheRoomThanWithoutTheRules()
        {
            Run with = Step("bodies", true), without = Step("bodies", false);
            TestContext.WriteLine("with the body rules " + with);
            TestContext.WriteLine("without them " + without);
            Assert.That(with.OffServer.Count, Is.LessThan(with.OffRoom.Count), "some snapshots cannot be true");
            Assert.That(with.Over(with.OffServer, 0.015), Is.LessThanOrEqualTo(3), with.ToString());
            Assert.That(with.Over(with.OffRoom, 0.01), Is.LessThan(without.Over(without.OffRoom, 0.01)), with.ToString());
            Assert.That(with.Most(with.OffRoom, 0.9), Is.LessThan(0.6 * without.Most(without.OffRoom, 0.9)), with.ToString());
            Assert.That(with.Most(with.OffRoom), Is.LessThan(0.4), with.ToString());
        }

        // every stretch of run `name`: the ticks sent, the walls told, the others seen, then the snapshot, as MatchClient hands them on
        static Run Step(string name, bool rules)
        {
            Dictionary<string, object> run = null;
            foreach (object r in MatchVectors.Arr(Root["runs"]))
                if ((string)MatchVectors.Obj(r)["name"] == name) run = MatchVectors.Obj(r);
            Assert.That(run, Is.Not.Null, "no run " + name);
            var at = new Dictionary<string, int>(StringComparer.Ordinal);
            List<object> names = MatchVectors.Arr(Root["at_fields"]);
            for (int i = 0; i < names.Count; i++) at[(string)names[i]] = i;
            uint first = (uint)MatchVectors.L(run["first_seq"]), fed = first;
            List<object> ticks = MatchVectors.Arr(run["ticks"]), walls = MatchVectors.Arr(run["walls"]);
            int wall = 0;

            var p = MatchPrediction.OnMap();
            p.BodyRules = rules;
            List<object> rows = MatchVectors.Arr(Root["weapons"]);
            for (int i = 0; i < rows.Count; i++) p.SetNumbers(i, MatchPredictionGoldenTests.RoomNumbers(MatchVectors.Arr(rows[i])));
            Dictionary<string, object> welcome = MatchVectors.Obj(run["welcome"]);
            p.OnWelcome(new MatchWelcome
            {
                You = (byte)MatchVectors.L(welcome["you"]),
                Map = (byte)MatchVectors.L(welcome["map"]),
                Speed = (byte)MatchVectors.L(welcome["speed"]),
                Jump = (byte)MatchVectors.L(welcome["jump"]),
                Hp = 200,
            });
            var others = new MatchOther[8];
            var t = new Run { Name = name };
            double worst = 0;
            foreach (object node in MatchVectors.Arr(run["stretches"]))
            {
                Dictionary<string, object> s = MatchVectors.Obj(node);
                List<object> from = MatchVectors.Arr(s["at"]), end = MatchVectors.Arr(s["end"]), room = MatchVectors.Arr(s["room"]);
                long tick = MatchVectors.L(from[0]);
                uint ack = (uint)MatchVectors.L(from[2]), last = (uint)MatchVectors.L(end[0]);
                for (; wall < walls.Count && MatchVectors.L(MatchVectors.Arr(walls[wall])[0]) <= tick; wall++)
                {
                    List<object> w = MatchVectors.Arr(walls[wall]);
                    byte id = (byte)MatchVectors.L(w[2]);
                    if (MatchVectors.L(w[1]) == 0) p.WallGone(id);
                    else
                        p.WallUp(id, MatchQuant.PosOf16((short)MatchVectors.L(w[3])), MatchQuant.PosOf16((short)MatchVectors.L(w[4])),
                            MatchQuant.PosOf16((short)MatchVectors.L(w[5])), MatchQuant.YawOf16((ushort)MatchVectors.L(w[6])));
                }
                for (; fed <= last; fed++)
                {
                    object sent = ticks[(int)(fed - first)];
                    if (sent != null) p.Sent(fed, MatchPredictionGoldenTests.TickOf(MatchVectors.Arr(sent)));
                }
                int n = 0;
                foreach (object o in MatchVectors.Arr(s["others"]))
                {
                    List<object> v = MatchVectors.Arr(o);
                    others[n++] = new MatchOther
                    {
                        Slot = (byte)MatchVectors.L(v[0]),
                        X = (short)MatchVectors.L(v[1]),
                        Y = (short)MatchVectors.L(v[2]),
                        Z = (short)MatchVectors.L(v[3]),
                        Yaw = (ushort)MatchVectors.L(v[4]),
                        Flags = (ushort)MatchVectors.L(v[5]),
                    };
                }
                p.See(others, n);
                MatchSelf me = MatchPredictionGoldenTests.SelfOf(from, at);
                var phase = (MatchPhase)MatchVectors.L(from[1]);
                long began = Stopwatch.GetTimestamp();
                bool stepped = p.OnSnapshot(in me, ack, phase);
                t.TickMs.Add((Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency / (last - ack));
                Assert.That(stepped, Is.True, name + " tick " + tick);
                Assert.That(p.Seq, Is.EqualTo(last), name + " tick " + tick);
                ref readonly FighterMotionState m = ref p.State;
                double off = Off(in m, end, 1);
                bool guess = MatchVectors.L(s["guess"]) == 1;
                if (!guess)
                {
                    t.OffServer.Add(off);
                    if ((int)m.Stance != MatchVectors.L(end[7])) t.OtherStance++;
                    if (m.Stance == Stance.Prone && Math.Abs(MatchPrediction.WrapAngle(p.BodyYaw - MatchVectors.D(end[10]))) > 0.05) t.OtherLying++;
                }
                if (m.Stance == Stance.Prone) t.Lying++;
                double offRoom = Off(in m, room, 0);
                t.OffRoom.Add(offRoom);
                if (offRoom <= worst) continue;
                worst = offRoom;
                t.Worst = string.Format(CultureInfo.InvariantCulture, " (worst from tick {0}: the phone at {1:0.000}, {2:0.000}, {3:0.000}, the room at {4:0.000}, {5:0.000}, {6:0.000})",
                    tick, m.Position.x, m.Position.y, m.Position.z, MatchVectors.D(room[0]), MatchVectors.D(room[1]), MatchVectors.D(room[2]));
            }
            t.Pushes = p.Pushes;
            return t;
        }

        static double Off(in FighterMotionState m, List<object> v, int i)
        {
            double x = m.Position.x - MatchVectors.D(v[i]), y = m.Position.y - MatchVectors.D(v[i + 1]), z = m.Position.z - MatchVectors.D(v[i + 2]);
            return Math.Sqrt(x * x + y * y + z * z);
        }
    }
}
