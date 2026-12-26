// Tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchRecoilGoldenTests.cs. THE ROOM'S RECOIL on the phone's own
// shots (MatchPrediction, THE RECOIL): Goldens/Match/recoil_vectors.json, made by recoil_vectors.mjs from the match
// server's own room (its head says how), has a phone's input ticks and every YOUR STATE it read while it fired a GROZA, an
// M1917, a shotgun and a sniper from the hip and through the sight, standing, crouched and lying. The phone reads each
// YOUR STATE while its own newest tick is some ticks on (the way there and back): the recoil it predicts for that tick
// must be what the room then says of it, to YOUR STATE's hundredth of a degree: up always, to the side (the room's own
// random number) where no shot came in between. And the own fighter shows it: a shot's kick with the shot's own tick, a
// correction without a jump. And the line of each shot the room fired (MatchPrediction.ShotAt) is kept with its input tick:
// from where the room had the fighter just before it, along that tick's aim with the recoil that was on it.
// [Category("Golden")]: it reads the goldens.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public sealed class MatchRecoilGoldenTests
    {
        const double Most = 0.0111;     // degrees: YOUR STATE's rounding (0.005) on both ends, and float noise
        const int Ahead = 5;            // snapshots the phone is in front by: 10 ticks, a sixth of a second

        static Dictionary<string, object> root;

        static Dictionary<string, object> Root =>
            root ?? (root = MatchVectors.Obj(MatchVectors.Load("recoil_vectors.json")));

        [TestCase("groza")]
        [TestCase("m1917")]
        [TestCase("sg")]
        [TestCase("sniper")]
        public void ThePhonesShotsKickTheViewAsTheRoomKicksTheAim(string gun)
        {
            Dictionary<string, object> run = null;
            foreach (object r in MatchVectors.Arr(Root["runs"]))
                if ((string)MatchVectors.Obj(r)["gun"] == gun) run = MatchVectors.Obj(r);
            Assert.That(run, Is.Not.Null, "no run " + gun);
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            List<object> names = MatchVectors.Arr(Root["me_fields"]);
            for (int i = 0; i < names.Count; i++) fields[(string)names[i]] = 4 + i;
            Dictionary<string, object> welcome = MatchVectors.Obj(run["welcome"]);
            uint first = (uint)MatchVectors.L(run["first_seq"]);
            List<object> ticks = MatchVectors.Arr(run["ticks"]);
            var snaps = new List<List<object>>();
            foreach (object s in MatchVectors.Arr(run["snapshots"])) snaps.Add(MatchVectors.Arr(s));

            var p = MatchPrediction.OnMap();
            p.OnWelcome(new MatchWelcome {
                Map = (byte)MatchVectors.L(welcome["map"]),
                Speed = (byte)MatchVectors.L(welcome["speed"]),
                Jump = (byte)MatchVectors.L(welcome["jump"]),
                Hp = 200,
            });
            var wrong = new List<string>();
            uint fed = first;
            int judged = 0, shotIn = 0, sideways = 0, stances = 0;
            double worst = 0, worstSide = 0, worstTold = 0, most = 0;
            for (int k = 0; k + Ahead < snaps.Count; k++)
            {
                List<object> a = snaps[k], b = snaps[k + Ahead];
                if (MatchVectors.L(a[1]) != (long)MatchPhase.Fight || MatchVectors.L(b[1]) != (long)MatchPhase.Fight) continue;
                uint ackA = (uint)MatchVectors.L(a[2]), ackB = (uint)MatchVectors.L(b[2]);
                for (; fed <= ackB; fed++)
                    if (ticks[(int)(fed - first)] is List<object> tick)
                        p.Sent(fed, TickOf(tick));
                MatchSelf me = SelfOf(a, fields), then = SelfOf(b, fields);
                if (me.MovedByRoom || !me.Alive) continue;
                bool own = ackB > ackA;
                for (uint seq = ackA; seq <= ackB; seq++) own &= ticks[(int)(seq - first)] != null;
                if (!own) continue;
                Assert.That(p.OnSnapshot(in me, ackA, MatchPhase.Fight), Is.True, "snapshot " + k + ": predicted");
                Assert.That(p.Seq, Is.EqualTo(ackB));
                // a shot between them: the room's own count of its last one says so
                bool shot = !double.IsNaN(then.SinceShotS) && then.SinceShotS < (ackB - ackA) / 60.0 - 0.001;
                judged++;
                if (shot) shotIn++;
                stances |= 1 << (int)then.Stance;
                double off = Math.Abs(p.RecoilPitchDeg - then.RecoilPitchDeg);
                worst = Math.Max(worst, off);
                worstTold = Math.Max(worstTold, Math.Abs(me.RecoilPitchDeg - then.RecoilPitchDeg));
                most = Math.Max(most, then.RecoilPitchDeg);
                double side = 0;
                if (!shot)
                {
                    sideways++;
                    side = Math.Abs(p.RecoilYawDeg - then.RecoilYawDeg);
                    worstSide = Math.Max(worstSide, side);
                }
                if ((off > Most || side > Most) && wrong.Count < 6)
                    wrong.Add(string.Format(CultureInfo.InvariantCulture,
                        "tick {0} (acks {1}..{2}): up {3:0.0000} want {4:0.00}, to the side {5:0.0000} want {6:0.00}{7}, {8}",
                        MatchVectors.L(b[0]), ackA, ackB, p.RecoilPitchDeg, then.RecoilPitchDeg, p.RecoilYawDeg, then.RecoilYawDeg,
                        shot ? " (a shot in between)" : "", then.Stance));
            }
            string all = string.Format(CultureInfo.InvariantCulture,
                "{0}: {1} snapshots, {2} with a shot in the {3} ticks after them; up to {4:0.00} degrees; the prediction at most " +
                "{5:0.0000} off (YOUR STATE as it was told: {6:0.00}), to the side {7:0.0000} in {8} without a shot",
                gun, judged, shotIn, Ahead * 2, most, worst, worstTold, worstSide, sideways);
            TestContext.WriteLine(all);
            Assert.That(wrong, Is.Empty, all);
            Assert.That(judged, Is.GreaterThan(150), all);
            Assert.That(shotIn, Is.GreaterThan(20), all);
            Assert.That(worstTold, Is.GreaterThan(10 * Most), "the prediction is what the view needs: " + all);
            Assert.That(stances, Is.EqualTo(7), "standing, crouched and lying");
        }

        /// Every shot the room fired in the ticks the phone is ahead by has its line kept with its own input tick, and no
        /// other tick has one: the place and the recoil YOUR STATE told for the tick just before it, and the tick's own aim.
        /// It is still there when the room has stepped the tick (its word of the shot comes with that).
        [TestCase("groza")]
        [TestCase("m1917")]
        [TestCase("sg")]
        [TestCase("sniper")]
        public void EachShotsLineIsKeptWithItsInputTick(string gun)
        {
            Dictionary<string, object> run = null;
            foreach (object r in MatchVectors.Arr(Root["runs"]))
                if ((string)MatchVectors.Obj(r)["gun"] == gun) run = MatchVectors.Obj(r);
            Assert.That(run, Is.Not.Null, "no run " + gun);
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            List<object> names = MatchVectors.Arr(Root["me_fields"]);
            for (int i = 0; i < names.Count; i++) fields[(string)names[i]] = 4 + i;
            uint first = (uint)MatchVectors.L(run["first_seq"]);
            List<object> ticks = MatchVectors.Arr(run["ticks"]);
            var snaps = new List<List<object>>();
            var told = new Dictionary<uint, MatchSelf>();       // YOUR STATE after each input tick that has one
            var fired = new HashSet<uint>();                    // the input ticks the room's shots went on
            foreach (object o in MatchVectors.Arr(run["snapshots"]))
            {
                List<object> s = MatchVectors.Arr(o);
                snaps.Add(s);
                MatchSelf me = SelfOf(s, fields);
                uint ack = (uint)MatchVectors.L(s[2]);
                told[ack] = me;
                if (!double.IsNaN(me.SinceShotS)) fired.Add(ack - (uint)Math.Round(me.SinceShotS * 60));
            }
            var welcome = new MatchWelcome { Map = MatchProtocol.MapCargoCage, Speed = 100, Jump = 100, Hp = 200 };
            var p = MatchPrediction.OnMap();
            p.OnWelcome(in welcome);
            var kept = new HashSet<uint>();
            uint fed = first;
            int lines = 0, held = 0, sideways = 0, later = 0;
            double place = 0, up = 0, side = 0;
            for (int k = 0; k + Ahead < snaps.Count; k++)
            {
                List<object> a = snaps[k], b = snaps[k + Ahead];
                if (MatchVectors.L(a[1]) != (long)MatchPhase.Fight || MatchVectors.L(b[1]) != (long)MatchPhase.Fight) continue;
                uint ackA = (uint)MatchVectors.L(a[2]), ackB = (uint)MatchVectors.L(b[2]);
                for (; fed <= ackB; fed++) p.Sent(fed, TickOf((List<object>)ticks[(int)(fed - first)]));
                MatchSelf me = told[ackA];
                if (me.MovedByRoom || !me.Alive || ackB == ackA) continue;
                p.OnSnapshot(in me, ackA, MatchPhase.Fight);
                for (uint seq = Math.Max(first, ackA - 30); seq <= ackA; seq++)
                {
                    if (!kept.Contains(seq)) continue;
                    later++;
                    Assert.That(p.ShotAt(seq, out _), Is.True, "input tick " + seq + ", stepped by the room at " + ackA);
                }
                bool shot = false;
                for (uint seq = ackA + 1; seq <= ackB; seq++)
                {
                    bool has = p.ShotAt(seq, out MatchShotLine line);
                    Assert.That(has, Is.EqualTo(fired.Contains(seq)), "input tick " + seq + " after " + ackA);
                    if (!has) continue;
                    lines++;
                    kept.Add(seq);
                    MatchInputTick t = TickOf((List<object>)ticks[(int)(seq - first)]);
                    Assert.That(line.Yaw, Is.EqualTo(MatchQuant.YawOf16(t.Yaw)));
                    Assert.That(line.Pitch, Is.EqualTo(MatchQuant.PitchOf16(t.Pitch)));
                    if (told.TryGetValue(seq - 1, out MatchSelf was))
                    {
                        held++;
                        place = Math.Max(place, Math.Max(Math.Abs(line.At.x - was.X), Math.Max(Math.Abs(line.At.y - was.Y), Math.Abs(line.At.z - was.Z))));
                        up = Math.Max(up, Math.Abs(line.RecoilPitchDeg - was.RecoilPitchDeg));
                        if (!shot)
                        {
                            sideways++;
                            side = Math.Max(side, Math.Abs(line.RecoilYawDeg - was.RecoilYawDeg));
                        }
                    }
                    shot = true;
                }
            }
            string all = string.Format(CultureInfo.InvariantCulture, "{0}: {1} lines of {2} shots, {3} against YOUR STATE before them: at most "
                + "{4:0.0000} m, {5:0.0000} degrees up and {6:0.0000} to the side ({7} without a shot between) off", gun, lines, fired.Count, held, place, up, side, sideways);
            TestContext.WriteLine(all);
            Assert.That(lines, Is.GreaterThan(60), all);
            Assert.That(held, Is.GreaterThanOrEqualTo(10), all);
            Assert.That(sideways, Is.GreaterThanOrEqualTo(10), all);
            Assert.That(later, Is.GreaterThan(60), all);
            Assert.That(place, Is.LessThan(0.002), all);
            Assert.That(up, Is.LessThan(Most), all);
            Assert.That(side, Is.LessThan(Most), all);
        }

        /// A shot's line goes with its input tick: laid anew from where YOUR STATE puts the fighter, gone when the room lets no
        /// shot go, when the ring gives the tick's place to a later one, and with a WELCOME.
        [Test]
        public void AShotsLineGoesWithItsInputTick()
        {
            var welcome = new MatchWelcome { Map = MatchProtocol.MapCargoCage, Speed = 100, Jump = 100, Hp = 200 };
            var p = MatchPrediction.OnMap();
            p.OnWelcome(in welcome);
            var me = new MatchSelf {
                X = -10, Y = 0.001, Z = 0, FloorNy = 1, Flags = (byte)(MeFlags.Alive | MeFlags.OnFloor), Hp = 200, SinceShotS = double.NaN,
                Hand = MatchKit.Gun, Gun = 7, GunMag = 30, GunReserve = -1, SideMag = 12, SideReserve = -1, Partner = MatchProtocol.None,
                RecoilPitchDeg = 1.5, RecoilYawDeg = -0.5,
            };
            var rest = new MatchInputTick { Hand = (byte)MatchKit.Gun };
            var fire = new MatchInputTick { Hand = (byte)MatchKit.Gun, Buttons = MatchButtons.Fire, Yaw = 16384, Pitch = 3277 };
            p.Sent(1, in rest);
            Assert.That(p.OnSnapshot(in me, 1, MatchPhase.Fight), Is.True);
            p.Sent(2, in fire);
            p.Sent(3, in rest);
            Assert.That(p.ShotAt(2, out MatchShotLine line), Is.True);
            Assert.That(line.At.x, Is.EqualTo(-10f));
            Assert.That(line.Yaw, Is.EqualTo(Math.PI / 2).Within(1e-9));
            Assert.That(line.Pitch, Is.EqualTo(3277 * (Math.PI / 2) / 32767).Within(1e-9));
            Assert.That(line.RecoilPitchDeg, Is.EqualTo(1.5), "before the shot's own kick");
            Assert.That(line.RecoilYawDeg, Is.EqualTo(-0.5));
            Assert.That(p.ShotAt(1, out _), Is.False);
            Assert.That(p.ShotAt(3, out _), Is.False, "nothing went on that one");
            Assert.That(p.ShotAt(4, out _), Is.False, "never sent");

            me.X = -9;
            p.OnSnapshot(in me, 1, MatchPhase.Fight);
            Assert.That(p.ShotAt(2, out line), Is.True);
            Assert.That(line.At.x, Is.EqualTo(-9f), "from where the room has him");
            MatchSelf held = me;
            held.Flags |= (byte)MeFlags.HoldFire;
            p.OnSnapshot(in held, 1, MatchPhase.Fight);
            Assert.That(p.ShotAt(2, out _), Is.False, "the room lets no shot go");
            p.OnSnapshot(in me, 1, MatchPhase.Fight);
            Assert.That(p.ShotAt(2, out _), Is.True);

            for (uint seq = 4; seq < 2 + MatchPrediction.Kept; seq++) p.Sent(seq, in rest);
            Assert.That(p.ShotAt(2, out _), Is.True, "the ring still has the tick");
            p.Sent(2 + MatchPrediction.Kept, in rest);
            Assert.That(p.ShotAt(2, out _), Is.False);
            Assert.That(p.ShotAt(2 + MatchPrediction.Kept, out _), Is.False);

            p.OnWelcome(in welcome);
            p.Sent(1, in rest);
            p.OnSnapshot(in me, 1, MatchPhase.Fight);
            p.Sent(2, in fire);
            Assert.That(p.ShotAt(2, out _), Is.True);
            p.OnWelcome(in welcome);
            Assert.That(p.ShotAt(2, out _), Is.False, "another socket's ticks");
        }

        /// The own fighter's recoil on the screen: a shot kicks with its own input tick, before the room can say so; what the
        /// room then adds (the kick to the side) comes over RecoilSmoothMs without a jump; a new round's place ends it.
        [Test]
        public void TheScreenKicksWithTheShotAndACorrectionIsSmoothed()
        {
            var own = new MatchOwnFighter(MatchPrediction.OnMap());
            own.OnWelcome(new MatchWelcome { Map = MatchProtocol.MapCargoCage, Speed = 100, Jump = 100, Hp = 200 });
            var me = new MatchSelf {
                X = -10, Y = 0.001, Z = 0, FloorNy = 1, Flags = (byte)(MeFlags.Alive | MeFlags.OnFloor), Hp = 200, SinceShotS = double.NaN,
                Hand = MatchKit.Gun, Gun = 7, GunMag = 30, GunReserve = -1, SideMag = 12, SideReserve = -1, Partner = MatchProtocol.None,
            };
            Assert.That(MatchProtocol.WeaponIds[7], Is.EqualTo("groza"));
            WolfArena.Core.Rules.Combat.WeaponDef groza = WolfArena.Core.Rules.Combat.Weapons.Def("groza");
            var rest = new MatchInputTick { Hand = (byte)MatchKit.Gun };
            var fire = new MatchInputTick { Hand = (byte)MatchKit.Gun, Buttons = MatchButtons.Fire };
            for (uint seq = 1; seq <= 8; seq++) own.Sent(seq, in rest, 0);
            own.OnSnapshot(in me, 4, MatchPhase.Fight, 0);
            own.Advance(0, 1);
            Assert.That(own.Predicted, Is.True);
            Assert.That(own.RecoilPitchDeg, Is.EqualTo(0));

            own.Sent(9, in fire, 0);
            own.Advance(0, 0);
            Assert.That(own.RecoilPitchDeg, Is.EqualTo(0), "the picture is still before the shot's tick");
            own.Advance(0, 1);
            double kick = groza.RecoilV * (1 + groza.RecoilRamp) * (1 - MatchPrediction.RecoilKeep) * Math.Exp(-3.5 / 60);
            Assert.That(own.RecoilPitchDeg, Is.EqualTo(kick).Within(1e-9), "then the room's part of the kick");
            own.Advance(0, 0.5);
            Assert.That(own.RecoilPitchDeg, Is.EqualTo(kick / 2).Within(1e-9), "and half of it half way");
            Assert.That(own.RecoilYawDeg, Is.EqualTo(0), "the side is the room's to say");

            // YOUR STATE after the shot's tick: the same kick up, and 0.3 degrees to the side
            own.Advance(100, 1);
            MatchSelf told = me;
            told.RecoilPitchDeg = Math.Round(kick, 2);
            told.RecoilYawDeg = 0.3;
            told.Burst = 1;
            told.SinceShotS = 0;
            told.CooldownS = Math.Round(groza.Interval - 1 / 60.0, 3);
            told.GunMag = 29;
            own.OnSnapshot(in told, 9, MatchPhase.Fight, 100);
            Assert.That(own.RecoilYawDeg, Is.EqualTo(0).Within(1e-9), "the screen stays where it was");
            Assert.That(own.RecoilPitchDeg, Is.EqualTo(kick).Within(0.0051));
            own.Advance(100 + MatchOwnFighter.RecoilSmoothMs / 2, 1);
            Assert.That(own.RecoilYawDeg, Is.EqualTo(0.15).Within(1e-9));
            own.OnSnapshot(in told, 9, MatchPhase.Fight, 100 + MatchOwnFighter.RecoilSmoothMs / 2);
            own.Advance(100 + MatchOwnFighter.RecoilSmoothMs, 1);
            Assert.That(own.RecoilYawDeg, Is.EqualTo(0.3).Within(1e-9), "the same told again: the smoothing runs on to its end");

            MatchSelf placed = me;
            placed.Extra = MeFlags.ExtraMovedByRoom;
            own.OnSnapshot(in placed, 9, MatchPhase.Prep, 200);
            Assert.That(own.RecoilYawDeg, Is.EqualTo(0), "a new round's place: at once");
            Assert.That(own.RecoilPitchDeg, Is.EqualTo(0));
        }

        /// What is left of the recoil when the next shot may go (the aim assist's): all of it with the next tick, the settled
        /// part of it on a cooldown.
        [Test]
        public void TheRecoilLeftAtTheNextShotIsWhatTheNextTicksLeave()
        {
            var p = MatchPrediction.OnMap();
            p.OnWelcome(new MatchWelcome { Map = MatchProtocol.MapCargoCage, Speed = 100, Jump = 100, Hp = 200 });
            Assert.That(p.RecoilLeftAtNextShot, Is.EqualTo(1), "not predicted");
            var me = new MatchSelf {
                X = -10, Y = 0.001, Z = 0, FloorNy = 1, Flags = (byte)(MeFlags.Alive | MeFlags.OnFloor), Hp = 200, SinceShotS = double.NaN,
                Hand = MatchKit.Gun, Gun = 7, GunMag = 30, GunReserve = -1, SideMag = 12, SideReserve = -1, Partner = MatchProtocol.None,
            };
            var fire = new MatchInputTick { Hand = (byte)MatchKit.Gun, Buttons = MatchButtons.Fire };
            uint seq = 0;
            p.Sent(++seq, in fire);
            p.OnSnapshot(in me, 1, MatchPhase.Fight);
            Assert.That(p.RecoilLeftAtNextShot, Is.EqualTo(1), "the gun is ready");
            int shots = 0;
            double expected = double.NaN;
            for (int i = 0; i < 90; i++)
            {
                double before = p.RecoilPitchDeg;
                p.Sent(++seq, in fire);
                if (p.RecoilPitchDeg > before)
                {
                    if (!double.IsNaN(expected)) Assert.That(before, Is.EqualTo(expected).Within(1e-9), "shot " + shots);
                    shots++;
                    expected = p.RecoilPitchDeg * p.RecoilLeftAtNextShot;
                }
            }
            Assert.That(shots, Is.GreaterThan(6));
        }

        // the file's tick: [mx, my, yaw, pitch, buttons, hand, stance], as the wire has them
        static MatchInputTick TickOf(List<object> v) => new MatchInputTick {
            MoveX = (sbyte)MatchVectors.L(v[0]),
            MoveY = (sbyte)MatchVectors.L(v[1]),
            Yaw = (ushort)MatchVectors.L(v[2]),
            Pitch = (short)MatchVectors.L(v[3]),
            Buttons = (ushort)MatchVectors.L(v[4]),
            Hand = (byte)MatchVectors.L(v[5]),
            Stance = (byte)MatchVectors.L(v[6]),
        };

        // the file's snapshot: [tick, phase, ack_seq, queue, YOUR STATE's wire fields], read as MatchView reads it
        static MatchSelf SelfOf(List<object> s, Dictionary<string, int> at)
        {
            long L(string f) => MatchVectors.L(s[at[f]]);
            float F(string f) => (float)MatchVectors.D(s[at[f]]);
            var me = new MatchMe {
                X = F("x"), Y = F("y"), Z = F("z"),
                Vx = F("vx"), Vy = F("vy"), Vz = F("vz"),
                Fnx = (short)L("fnx"), Fny = (short)L("fny"), Fnz = (short)L("fnz"),
                Stance = (byte)L("stance"),
                Flags = (byte)L("flags"),
                StanceLock = (ushort)L("stanceLock"),
                SinceShot = (ushort)L("sinceShot"),
                Hp = (ushort)L("hp"),
                Medkits = (byte)L("medkits"),
                Hand = (byte)L("hand"),
                Gun = (byte)L("gun"),
                GunMag = (byte)L("gunMag"),
                GunReserve = (ushort)L("gunReserve"),
                SideMag = (byte)L("sideMag"),
                SideReserve = (ushort)L("sideReserve"),
                Cooldown = (ushort)L("cooldown"),
                Reload = (ushort)L("reload"),
                Heal = (ushort)L("heal"),
                Revive = (ushort)L("revive"),
                Partner = (byte)L("partner"),
                Extra = (byte)L("extra"),
                Burst = (byte)L("burst"),
                RecoilPitch = (short)L("recoilPitch"),
                RecoilYaw = (short)L("recoilYaw"),
            };
            return MatchSelf.Of(in me, (uint)MatchVectors.L(s[0]));
        }
    }
}
