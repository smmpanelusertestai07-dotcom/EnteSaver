// The phone's own fighter on the big map stepped ahead of the room (MatchPrediction.OnBay, MatchBayGround) against what the match
// server's own room made of the same inputs: Goldens/Match/predict_bay.json (predict_bay.mjs says what its runs hold and how it is
// made). From each snapshot through the 20 input ticks after it (a round trip of a third of a second) the phone must have its
// fighter where the room had it: in the water at the water's pace, through a gate on the very tick it goes, with the second gun's
// pace and timers, off at once when the look round is over. The same steps on the same boxes without the water's rule (`Plain`)
// show what each run would be off by, so the file sees what the rule is for.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public sealed class MatchPredictionBayTests
    {
        static Dictionary<string, object> root;
        static byte[] file;
        static BayMap map;

        static Dictionary<string, object> Root => root ?? (root = MatchVectors.Obj(MatchVectors.Load("predict_bay.json")));

        internal static byte[] MapFile => file ?? (file = File.ReadAllBytes(Path.Combine(MatchVectors.Folder, "../../Assets/WolfArena/Resources/Art/map/bay/bay.bytes")));
        internal static BayMap Map => map ?? (map = new BayMap(MapFile));

        sealed class Run
        {
            public readonly List<double> Off = new List<double>();
            public int Hands, Timers, Stances, Side, Deep, Sprint, Shots, OverStart;
            public double Slowest = double.MaxValue;
            public readonly List<double> Ms = new List<double>();
            public string Worst = "";

            public int Over(double m)
            {
                int n = 0;
                foreach (double v in Off)
                    if (v > m) n++;
                return n;
            }

            public double Most
            {
                get
                {
                    double most = 0;
                    foreach (double v in Off) most = Math.Max(most, v);
                    return most;
                }
            }

            public double Tick30()
            {
                var v = new List<double>(Ms);
                v.Sort();
                return 30 * v[v.Count / 10];
            }

            public override string ToString() => string.Format(CultureInfo.InvariantCulture,
                "{0} stretches, {1} over 1 cm, worst {2:0.0} cm{3}; another hand {4}, other timers {5}, another stance {6}; side gun {7}, slowed {8}, sprinting {9}, shots {10}, " +
                "over the start {11}; 30 ticks stepped again {12:0.00} ms", Off.Count, Over(0.01), 100 * Most, Worst, Hands, Timers, Stances, Side, Deep, Sprint, Shots, OverStart, Tick30());
        }

        static Run Step(string name, bool water)
        {
            Dictionary<string, object> run = null;
            foreach (object r in MatchVectors.Arr(Root["runs"]))
                if ((string)MatchVectors.Obj(r)["name"] == name) run = MatchVectors.Obj(r);
            Assert.That(run, Is.Not.Null, "no run " + name);
            var at = new Dictionary<string, int>(StringComparer.Ordinal);
            List<object> names = MatchVectors.Arr(Root["at_fields"]);
            for (int i = 0; i < names.Count; i++) at[(string)names[i]] = i;
            uint first = (uint)MatchVectors.L(run["first_seq"]), fed = first;
            List<object> ticks = MatchVectors.Arr(run["ticks"]), walls = MatchVectors.Arr(run["walls"]), words = MatchVectors.Arr(run["words"]);
            int wall = 0, word = 0;
            var ground = new MatchBayGround(Map);
            MatchPrediction p = water ? MatchPrediction.OnBay(ground) : new MatchPrediction(Map.NewWorld());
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
            var told = new MatchBayTold();
            var t = new Run();
            foreach (object node in MatchVectors.Arr(run["stretches"]))
            {
                Dictionary<string, object> s = MatchVectors.Obj(node);
                List<object> from = MatchVectors.Arr(s["at"]), room = MatchVectors.Arr(s["room"]);
                long tick = MatchVectors.L(from[0]);
                uint ack = (uint)MatchVectors.L(from[2]), last = (uint)MatchVectors.L(room[0]);
                for (; word < words.Count && MatchVectors.L(MatchVectors.Arr(words[word])[0]) <= tick; word++)
                    Tell(ground, told, MatchVectors.Arr(words[word]));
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
                MatchSelf me = MatchPredictionGoldenTests.SelfOf(from, at);
                long began = Stopwatch.GetTimestamp();
                bool stepped = p.OnSnapshot(in me, ack, (MatchPhase)MatchVectors.L(from[1]));
                t.Ms.Add((Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency / (last - ack));
                Assert.That(stepped, Is.True, name + " tick " + tick);
                Assert.That(p.Seq, Is.EqualTo(last), name + " tick " + tick);
                ref readonly FighterMotionState m = ref p.State;
                double x = m.Position.x - MatchVectors.D(room[1]), y = m.Position.y - MatchVectors.D(room[2]), z = m.Position.z - MatchVectors.D(room[3]);
                double off = Math.Sqrt(x * x + y * y + z * z);
                if (off > t.Most)
                    t.Worst = string.Format(CultureInfo.InvariantCulture, " (from tick {0}: {1:0.000}, {2:0.000}, {3:0.000}, the room {4:0.000}, {5:0.000}, {6:0.000})", tick,
                        m.Position.x, m.Position.y, m.Position.z, MatchVectors.D(room[1]), MatchVectors.D(room[2]), MatchVectors.D(room[3]));
                t.Off.Add(off);
                int hand = (int)MatchVectors.L(room[9]);
                if ((int)m.Stance != MatchVectors.L(room[7])) t.Stances++;
                if (p.Hand != hand) t.Hands++;
                else if (hand != (int)MatchKit.Fists && (Math.Abs(MatchQuant.Ms16(p.Cooldown) - (int)MatchVectors.L(room[10])) > 1
                    || Math.Abs(MatchQuant.Ms16(p.Reloading ? p.ReloadLeft : 0) - (int)MatchVectors.L(room[11])) > 1
                    || p.Mag != (int)MatchVectors.L(room[hand == (int)MatchKit.Gun ? 12 : 13]))) t.Timers++;
                if (hand == (int)MatchKit.Side) t.Side++;
                if (m.RuleSpeed < 1) t.Deep++;
                if (m.Sprinting) t.Sprint++;
                if (p.Burst > 0) t.Shots++;
                if (me.Frozen && MatchVectors.D(room[4]) != 0) t.OverStart++;
                t.Slowest = Math.Min(t.Slowest, m.RuleSpeed);
            }
            return t;
        }

        // the file's word: [tick, phase, phase_end, fight_start, side, the places told ...]
        static void Tell(MatchBayGround ground, MatchBayTold told, List<object> w)
        {
            var bay = new MatchBay { Alive = 2, Side = (byte)MatchVectors.L(w[4]) };
            for (int i = 5; i < w.Count; i++) bay.Order[bay.OrderCount++] = (byte)MatchVectors.L(w[i]);
            told.OnBay(bay);
            ground.Take(told);
            ground.Take(new MatchRoundInfo { Phase = (MatchPhase)MatchVectors.L(w[1]), PhaseEnd = (uint)MatchVectors.L(w[2]), FightStart = (uint)MatchVectors.L(w[3]) });
        }

        [Test]
        public void TheFileIsOfTheMapInThisBuild()
        {
            using (var sha = SHA256.Create())
                Assert.That(Root["of"], Is.EqualTo(BitConverter.ToString(sha.ComputeHash(MapFile)).Replace("-", "").ToLowerInvariant().Substring(0, 16)),
                    "the big map changed: node LoneWolfArena/Unity/Goldens/Match/predict_bay.mjs > .../predict_bay.json");
        }

        /// Off with the first tick of the fight, in the water, along the rising river, through the gate and off the bank as they go,
        /// with the sand-bag walls before it: where the room has it. "off": how far a phone without the rule would be off at least.
        [TestCase("start", 1.0)]
        [TestCase("river", 0.2)]
        [TestCase("rise", 1.0)]
        [TestCase("gate", 0.5)]
        [TestCase("bank", 0.5)]
        [TestCase("shield", 0.0)]
        public void ThePhoneHasItsFighterWhereTheRoomHasIt(string name, double off)
        {
            Run with = Step(name, true), without = Step(name, false);
            TestContext.WriteLine("with the big map's rules: " + with);
            TestContext.WriteLine("without them: " + without);
            Assert.That(with.Off.Count, Is.GreaterThan(50));
            Assert.That(with.Over(0.01), Is.LessThanOrEqualTo(with.Off.Count / 25), with.ToString());
            Assert.That(with.Most, Is.LessThan(0.06), with.ToString());
            Assert.That(with.Hands, Is.Zero, with.ToString());
            Assert.That(with.Stances, Is.Zero, with.ToString());
            Assert.That(without.Most, Is.GreaterThanOrEqualTo(off), without.ToString());
        }

        [Test]
        public void TheRiverSlowsAndOverTheHipNobodySprints()
        {
            Run river = Step("river", true), rise = Step("rise", true), start = Step("start", true);
            Assert.That(river.Deep, Is.GreaterThan(30), river.ToString());
            Assert.That(river.Slowest, Is.EqualTo(0.85), river.ToString());
            Assert.That(rise.Slowest, Is.EqualTo(0.4), rise.ToString());
            Assert.That(rise.Sprint, Is.GreaterThan(5).And.LessThan(rise.Off.Count / 2), "SPRINT is held all the time: " + rise);
            Assert.That(start.OverStart, Is.GreaterThan(2), "from the look round into the fight: " + start);
        }

        /// The gun of the second hand in the side arm's place: its pace, its draw, its shots and its magazine; asked for while there
        /// is none, the hand stays.
        [Test]
        public void TheSecondGunIsDrawnAndFiresAsInTheRoom()
        {
            Run with = Step("guns", true), without = Step("guns", false);
            TestContext.WriteLine("with the big map's rules: " + with);
            TestContext.WriteLine("without them: " + without);
            Assert.That(with.Off.Count, Is.GreaterThan(60));
            Assert.That((with.Hands, with.Timers), Is.EqualTo((0, 0)), with.ToString());
            Assert.That(with.Side, Is.GreaterThan(15), with.ToString());
            Assert.That(with.Shots, Is.GreaterThan(8), with.ToString());
            Assert.That(with.Over(0.01), Is.LessThanOrEqualTo(2), with.ToString());
            Assert.That(with.Most, Is.LessThan(0.06), with.ToString());
            Assert.That(without.Hands + without.Timers, Is.GreaterThan(3), without.ToString());
        }

        [Test]
        public void AWelcomeForgetsWhatWasToldAndPutsTheMapUpAgain()
        {
            var ground = new MatchBayGround(Map);
            var told = new MatchBayTold();
            int solid = Solid(ground.World), gate = -1;
            for (int g = 0; g < Map.Groups.Length; g++)
                if (Map.Groups[g].Kind == "gate" && Map.Groups[g].A == 4) gate = g;
            var bay = new MatchBay { Side = 6 };
            bay.Order[bay.OrderCount++] = 4;
            told.OnBay(bay);
            ground.Take(told);
            ground.Take(new MatchRoundInfo { Phase = MatchPhase.Fight, FightStart = 1000 });
            long breaks = 1000 + (long)(BayWater.BREAKS[0] * 60);
            Assert.That(ground.Side, Is.EqualTo(6));
            Assert.That(ground.Fights(999), Is.False);
            ground.Pace(breaks - 1, default, out _);
            Assert.That(Solid(ground.World), Is.EqualTo(solid));
            ground.Pace(breaks, default, out _);
            int gone = 0;
            foreach (BayShape s in Map.Shapes)
                if (s.Group == gate && s.Body(out _, out _, out _, out _, out _)) gone++;
            Assert.That(gone, Is.GreaterThan(0));
            Assert.That(Solid(ground.World), Is.EqualTo(solid - gone), "its gate");
            ground.Pace(breaks - 1, default, out _);
            Assert.That(Solid(ground.World), Is.EqualTo(solid), "a replay goes back over it");
            ground.Pace(breaks + (long)((BayWater.BANK2 + 1) * 60), default, out _);
            Assert.That(Solid(ground.World), Is.LessThan(solid - gone));
            ground.Forget();
            Assert.That(Solid(ground.World), Is.EqualTo(solid));
            Assert.That(ground.Side, Is.EqualTo(MatchProtocol.None));
            Assert.That(ground.Fights(5000), Is.False);
        }

        static int Solid(MotionWorld w)
        {
            int n = 0;
            for (int i = 0; i < w.Count; i++)
                if (w.IsSolid(i)) n++;
            return n;
        }

        [Test]
        public void ItPredictsNoOtherMapAndALandingLooksInland()
        {
            var ground = new MatchBayGround(Map);
            MatchPrediction p = MatchPrediction.OnBay(ground);
            p.OnWelcome(new MatchWelcome { Map = 1, Speed = 100, Jump = 100, Hp = 200 });
            Assert.That(p.OnTheMap, Is.False);
            p.OnWelcome(new MatchWelcome { Map = BayOnline.MAP, Speed = 100, Jump = 100, Hp = 200 });
            Assert.That(p.OnTheMap, Is.True);
            foreach (BaySpot l in Map.Landings)
            {
                double yaw = ground.LookFrom(l.X + 0.3, l.Z - 0.2);
                double ahead = Math.Sqrt(Math.Pow(l.X - 20 * Math.Sin(yaw), 2) + Math.Pow(l.Z - 20 * Math.Cos(yaw), 2)), here = Math.Sqrt(l.X * (double)l.X + l.Z * (double)l.Z);
                Assert.That(ahead, Is.LessThan(here), "inland from " + l.X + " " + l.Z);
            }
        }
    }
}
