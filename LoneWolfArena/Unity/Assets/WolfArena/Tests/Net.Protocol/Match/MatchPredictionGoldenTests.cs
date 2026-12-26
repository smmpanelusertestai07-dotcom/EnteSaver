// sp-net lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchPredictionGoldenTests.cs. MatchPrediction (the
// own fighter's prediction, design/MATCH_SERVER.txt PREDICTION AND RECONCILIATION) against the room's own code:
// Goldens/Match/predict_vectors.json, made by Goldens/Match/predict_vectors.mjs from the match server's in-process room
// and its motion.js, bodies.js and combat.js (its head says how). For every pair of snapshots a phone can step through
// (predict.test.mjs judge's rules), the phone's prediction from the first's YOUR STATE through its own inputs to the
// second's ack_seq, as the phone runs it (every tick sent, then the snapshot), must land where the room's own movement
// code without the body rules puts it ("plain"), the stance, the floor and the sprint exactly: and so on the room's next
// YOUR STATE wherever the room's body rules did not touch the fighter (all but the pushed ones in the file). In place
// and speed within 1 mm and 1 cm/s (motion_vectors.json's agreement, design MOVEMENT) where neither touched a wall or a
// ceiling in the pair's ticks; where one did, within 1 cm in place: FighterMotion (Core.Rules) and the room's
// motion.js are two ports of Godot's move_and_slide, and the single-precision touch test of a body pressed to a wall
// tips one way in one and the other in the other now and then (a tick's 2.5 mm in the air, the speed into the wall
// kept or cut; in a corner of the spawn room a stop or not, 6 mm): the design's "a phone and the room that part at an
// edge meet again at the next correction". Pressed into corners all the time (the "corner" run) they part by up to
// 3.5 cm, held under its own bound (CornerKnownMost), in every run that comes into that corner too: AtCorner. Both
// jump free there: where Godot's own engine hangs on the walls FighterMotion makes the contact Godot's solver leaves
// out (GodotCollision, FighterBodiesGoldenTests). The prediction steps by the room's
// weapon numbers here (the file's "weapons", which the room steps by): where Core.Rules' Weapons (weapons.gd, which
// the phone steps by: the HELLO's NUMBERS) has others, the test says so (TheRoomsWeaponNumbersAreTheGames), as the
// room's must be the game's. Where the room's own weapons in the file's "plain" are its YOUR STATE's ("timed": the kit
// index, the cooldown and the reload to the ms, the magazine, the med kit), the prediction's must be too (sp-net round
// 2: the holstered weapon's cooldown, combat.js startReload's gate, useMedkit's cancelReload; the "kit" run).
// [Category("Golden")]: it reads the goldens.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public sealed class MatchPredictionGoldenTests
    {
        const double PlaceMost = 0.001;     // m: motion_vectors.json's agreement (design MOVEMENT)
        const double SpeedMost = 0.01;      // m/s
        const double WallPlaceMost = 0.01;  // m: where a wall or a ceiling was touched (the file's head)
        const double CornerKnownMost = 0.07; // m: pressed into a corner, a gap of the two steps (the "corner" test)
        const double CornerX = -26.191, CornerZ = -2.559;   // the spawn room's corner: the "corner" run's crouch in it
        const double CornerNear = 0.1;      // m: feet this near it (flat) are in that corner (AtCorner)

        static Dictionary<string, object> root;

        static Dictionary<string, object> Root =>
            root ?? (root = MatchVectors.Obj(MatchVectors.Load("predict_vectors.json")));

        [Test]
        public void AMovingPhonePredictsItselfFromYourStateAsTheRoomsOwnStepDoes()
        {
            Tally t = Check("move");
            // the run walks, runs, sprints, jumps, crouches and lies down, in the prep and the fight, in the open and
            // against the walls
            Assert.That(t.Pairs, Is.GreaterThan(800), t.ToString());
            Assert.That(t.Open, Is.GreaterThan(300), t.ToString());
            Assert.That(t.Moved, Is.GreaterThan(500), t.ToString());
            Assert.That(t.Air, Is.GreaterThan(200), t.ToString());
            Assert.That(t.Crouched, Is.GreaterThan(10), t.ToString());
            Assert.That(t.Prone, Is.GreaterThan(20), t.ToString());
            Assert.That(t.Sprinting, Is.GreaterThan(50), t.ToString());
            Assert.That(t.Side, Is.GreaterThan(100), t.ToString());
        }

        [Test]
        public void AShootingPhonePredictsItselfTooWithItsOwnExactTimers()
        {
            Tally t = Check("shoot");
            Assert.That(t.Pairs, Is.GreaterThan(800), t.ToString());
            Assert.That(t.Open, Is.GreaterThan(500), t.ToString());
            Assert.That(t.Shots, Is.GreaterThan(20), t.ToString());
            Assert.That(t.Reloading, Is.GreaterThan(20), t.ToString());
        }

        /// "corner": the stick forward into the spawn room's corner, a jump every 104 ticks, a crouch in every 156. In the
        /// open the step is the room's; pressed into a corner FighterMotion (single precision) and the room's motion.js
        /// (double) meet one wall or the other a tick sooner or later and part by some centimetres, held under
        /// CornerKnownMost. How many is the beat's doing, and any change of the way makes another beat: over twenty beats it
        /// was 2.7 to 6.6 cm, at the run of 4.6 m/s that was before 2.2 to 6.8, and with the flat pallets as steps (the way
        /// goes over one of them) over twenty-four beats 2.5 to 5.4. So the limit is what the beats gave, not what this one
        /// gives.
        /// From a crouch at (-26.191, 0.0008, -2.559) the tick that stands and jumps: both rise free, where Godot's own
        /// move_and_slide hangs on the walls (FighterBodiesGoldenTests, Goldens/Body/body_corner.json).
        [Test]
        public void ACorneredPhoneIsTheRoomsStepInTheOpenAndPartsFromItInTheSpawnRoomsCorner()
        {
            Tally t = Check("corner", CornerKnownMost, true);
            Assert.That(t.Pairs, Is.GreaterThan(800), t.ToString());
            Assert.That(t.Pairs - t.Open, Is.GreaterThan(500), "pressed into the corner: " + t);
            Assert.That(t.Air, Is.GreaterThan(100), t.ToString());
            Assert.That(t.Crouched, Is.GreaterThan(100), t.ToString());
        }

        /// "kit": a room of the sniper alone, its fight scripted for the weapon's timers (predict_vectors.mjs kitScript):
        /// the sniper drawn back on the cooldown it was put away with (not on its equip), RELOAD, a med kit stopping that
        /// reload, FIRE stopping the med kit, and with the magazine empty no reload while a med kit goes on: the weapon in
        /// hand (its cooldown and reload to the ms, its magazine) and the med kit are the room's YOUR STATE's.
        [Test]
        public void AKitPhonePredictsItsGunsTimersItsReloadAndItsMedKitAsTheRoomDoes()
        {
            Tally t = Check("kit");
            Assert.That(t.Pairs, Is.GreaterThan(1200), t.ToString());
            Assert.That(t.Timed, Is.GreaterThan(1200), t.ToString());
            Assert.That(t.Shots, Is.GreaterThanOrEqualTo(7), t.ToString());
            Assert.That(t.Side, Is.GreaterThan(3), t.ToString());
            Assert.That(t.Reloading, Is.GreaterThan(20), t.ToString());
            Assert.That(t.Healing, Is.GreaterThan(100), t.ToString());
        }

        /// The room's weapon numbers (the file's) against the game's (Core.Rules Weapons, which the phone steps by): the
        /// differences are written out, for the server's tables must follow weapons.gd (NUMBERS_V is the same on both).
        [Test]
        public void TheRoomsWeaponNumbersAreTheGames()
        {
            var p = MatchPrediction.OnMap();
            List<object> rows = MatchVectors.Arr(Root["weapons"]);
            Assert.That(rows.Count, Is.EqualTo(MatchProtocol.WeaponIds.Count));
            var differ = new List<string>();
            for (int i = 0; i < rows.Count; i++)
            {
                MatchGunNumbers room = RoomNumbers(MatchVectors.Arr(rows[i])), game = p.NumbersOf(i);
                if (room.MoveMult != game.MoveMult || room.FireMove != game.FireMove || room.Equip != game.Equip ||
                    room.Interval != game.Interval || room.Reload != game.Reload || room.ReloadShort != game.ReloadShort || room.Mag != game.Mag ||
                    room.Melee != game.Melee)
                    differ.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0}: the room's move {1} fire_move {2} equip {3} interval {4} reload {5} mag {6} short {13}; the game's " +
                        "{7} {8} {9} {10} {11} {12} {14}", MatchProtocol.WeaponIds[i], room.MoveMult, room.FireMove, room.Equip,
                        room.Interval, room.Reload, room.Mag, game.MoveMult, game.FireMove, game.Equip, game.Interval,
                        game.Reload, game.Mag, room.ReloadShort, game.ReloadShort));
            }
            foreach (string d in differ) TestContext.WriteLine("the room's weapon numbers differ: " + d);
            // the fists and the AR, the kit every room has, are the same
            Assert.That(differ.Find(d => d.StartsWith("fists:", StringComparison.Ordinal) ||
                d.StartsWith("ar:", StringComparison.Ordinal)), Is.Null, string.Join("\n", differ));
        }

        internal static MatchGunNumbers RoomNumbers(List<object> w) => new MatchGunNumbers {
            MoveMult = MatchVectors.D(w[0]),
            FireMove = MatchVectors.D(w[1]),
            Equip = MatchVectors.D(w[2]),
            Interval = MatchVectors.D(w[3]),
            Reload = MatchVectors.D(w[4]),
            Mag = (int)MatchVectors.L(w[5]),
            Melee = MatchVectors.L(w[6]) == 1,
            ReloadShort = MatchVectors.D(w[7]),
        };

        sealed class Tally
        {
            public int Pairs, OnRoom, Pushed, Bitwise, Open, Parted, Moved, Air, Crouched, Prone, Sprinting, Side, Shots,
                Reloading, Healing, Timed;
            public double WorstOpenPlace, WorstOpenSpeed, WorstWallPlace, WorstWallSpeed;

            public override string ToString() => string.Format(CultureInfo.InvariantCulture,
                "{0} pairs ({1} on the room's next YOUR STATE, {2} pushed, {3} to the bit); {4} in the open, worst {5:G3} m " +
                "and {6:G3} m/s; {7} touching a wall or a ceiling, {8} of them parted by over 1 mm or 1 cm/s, worst {9:G3} m " +
                "and {10:G3} m/s; moving {11}, in the air {12}, crouched {13}, prone {14}, sprinting {15}, side arm {16}, " +
                "shots {17}, reloading {18}, a med kit on {19}; the weapon's timers on the room's {20}",
                Pairs, OnRoom, Pushed, Bitwise, Open, WorstOpenPlace, WorstOpenSpeed, Pairs - Open, Parted, WorstWallPlace,
                WorstWallSpeed, Moved, Air, Crouched, Prone, Sprinting, Side, Shots, Reloading, Healing, Timed);
        }

        // every pair of run `name` (the file's head); at a wall within `wallMost`, and the floor and the stance there
        // parting only where `wallFlagsMayPart` (the "corner" run's known gap)
        static Tally Check(string name, double wallMost = WallPlaceMost, bool wallFlagsMayPart = false)
        {
            Dictionary<string, object> run = null;
            foreach (object r in MatchVectors.Arr(Root["runs"]))
                if ((string)MatchVectors.Obj(r)["name"] == name) run = MatchVectors.Obj(r);
            Assert.That(run, Is.Not.Null, "no run " + name);
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            List<object> names = MatchVectors.Arr(Root["me_fields"]);
            for (int i = 0; i < names.Count; i++) fields[(string)names[i]] = 4 + i;
            Dictionary<string, object> welcome = MatchVectors.Obj(run["welcome"]);
            uint first = (uint)MatchVectors.L(run["first_seq"]);
            List<object> ticks = MatchVectors.Arr(run["ticks"]);
            List<object> snaps = MatchVectors.Arr(run["snapshots"]);

            var p = MatchPrediction.OnMap();
            p.BodyRules = false;            // ("plain": the step alone; with them MatchPredictionBodiesGoldenTests)
            List<object> rows = MatchVectors.Arr(Root["weapons"]);
            for (int i = 0; i < rows.Count; i++) p.SetNumbers(i, RoomNumbers(MatchVectors.Arr(rows[i])));
            p.OnWelcome(new MatchWelcome {
                Map = (byte)MatchVectors.L(welcome["map"]),
                Speed = (byte)MatchVectors.L(welcome["speed"]),
                Jump = (byte)MatchVectors.L(welcome["jump"]),
                Hp = 200,
            });
            var t = new Tally();
            var wrong = new List<string>();
            uint fed = first;
            foreach (object pairNode in MatchVectors.Arr(run["pairs"]))
            {
                List<object> pair = MatchVectors.Arr(pairNode);
                int k = (int)MatchVectors.L(pair[0]);
                bool pushed = MatchVectors.L(pair[1]) == 1;
                bool touched = MatchVectors.L(pair[2]) == 1;
                bool timed = MatchVectors.L(pair[3]) == 1;
                List<object> a = MatchVectors.Arr(snaps[k - 1]), b = MatchVectors.Arr(snaps[k]);
                uint ackA = (uint)MatchVectors.L(a[2]), ackB = (uint)MatchVectors.L(b[2]);
                // the phone sent every tick up to the second's ack_seq, then reads the first snapshot
                for (; fed <= ackB; fed++)
                {
                    object tick = ticks[(int)(fed - first)];
                    if (tick != null) p.Sent(fed, TickOf(MatchVectors.Arr(tick)));
                }
                MatchSelf me = SelfOf(a, fields);
                long walls = p.WallSteps;
                Assert.That(p.OnSnapshot(in me, ackA, (MatchPhase)MatchVectors.L(a[1])), Is.True,
                    name + " pair " + k + ": predicted");
                Assert.That(p.Seq, Is.EqualTo(ackB), name + " pair " + k);
                // the room's own step without the body rules: as the file has it, else the room's next YOUR STATE
                double[] want = new double[9];
                bool onRoom = pair.Count == 4;
                bool open = !touched && p.WallSteps == walls;
                if (onRoom)
                {
                    MatchSelf next = SelfOf(b, fields);
                    want[0] = next.X; want[1] = next.Y; want[2] = next.Z;
                    want[3] = next.Vx; want[4] = next.Vy; want[5] = next.Vz;
                    want[6] = (int)next.Stance; want[7] = next.OnFloor ? 1 : 0; want[8] = next.Sprinting ? 1 : 0;
                }
                else
                {
                    for (int j = 0; j < 9; j++) want[j] = MatchVectors.D(pair[4 + j]);
                }
                ref readonly FighterMotionState s = ref p.State;
                double[] got = {
                    s.Position.x, s.Position.y, s.Position.z, s.Velocity.x, s.Velocity.y, s.Velocity.z, (int)s.Stance,
                    s.OnFloor ? 1 : 0, s.Sprinting ? 1 : 0,
                };
                double place = Math.Sqrt(Sq(got[0] - want[0]) + Sq(got[1] - want[1]) + Sq(got[2] - want[2]));
                double speed = Math.Sqrt(Sq(got[3] - want[3]) + Sq(got[4] - want[4]) + Sq(got[5] - want[5]));
                t.Pairs++;
                if (onRoom) t.OnRoom++;
                if (pushed) t.Pushed++;
                bool bitwise = true;
                for (int j = 0; j < 9; j++) bitwise &= got[j] == want[j];
                if (bitwise) t.Bitwise++;
                bool close = place <= PlaceMost && speed <= SpeedMost;
                if (open)
                {
                    t.Open++;
                    t.WorstOpenPlace = Math.Max(t.WorstOpenPlace, place);
                    t.WorstOpenSpeed = Math.Max(t.WorstOpenSpeed, speed);
                }
                else
                {
                    if (!close) t.Parted++;
                    t.WorstWallPlace = Math.Max(t.WorstWallPlace, place);
                    t.WorstWallSpeed = Math.Max(t.WorstWallSpeed, speed);
                }
                bool flags = got[6] == want[6] && got[7] == want[7] && got[8] == want[8];
                // at the walls of the spawn room's corner any run's pair is held as the "corner" run's (its known gap)
                bool corner = !open && (AtCorner(got) || AtCorner(want));
                if (!flags && !open && (wallFlagsMayPart || corner)) flags = true;
                double most = corner ? Math.Max(wallMost, CornerKnownMost) : wallMost;
                if ((!flags || (open ? !close : !(place <= most))) && wrong.Count < 6)
                    wrong.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0} pair {1} (tick {2}, acks {3}..{4}{5}): got {6} want {7} ({8:G3} m, {9:G3} m/s)", name, k,
                        MatchVectors.L(b[0]), ackA, ackB, open ? "" : ", at a wall", Show(got), Show(want), place, speed));
                // what the pair holds
                MatchSelf before = SelfOf(a, fields), after = SelfOf(b, fields);
                if (timed)
                {
                    // the weapon in hand and the med kit as the room's next YOUR STATE has them
                    t.Timed++;
                    int mag = after.Hand == MatchKit.Gun ? after.GunMag : after.Hand == MatchKit.Side ? after.SideMag : -1;
                    int reload = p.Reloading ? MatchQuant.Ms16(p.ReloadLeft) : 0;
                    if (Math.Abs(p.Eye - after.EyeM) > 0.0016 && wrong.Count < 6)
                        wrong.Add(string.Format(CultureInfo.InvariantCulture, "{0} pair {1} (tick {2}, acks {3}..{4}): the eye {5:F4} m up; the room's {6:F3}",
                            name, k, MatchVectors.L(b[0]), ackA, ackB, p.Eye, after.EyeM));
                    if ((p.Hand != (byte)after.Hand || MatchQuant.Ms16(p.Cooldown) != MatchQuant.Ms16(after.CooldownS) ||
                         reload != MatchQuant.Ms16(after.ReloadS) || p.Mag != mag || p.Healing != after.Healing) &&
                        wrong.Count < 6)
                        wrong.Add(string.Format(CultureInfo.InvariantCulture,
                            "{0} pair {1} (tick {2}, acks {3}..{4}): the weapon {5} cooldown {6} ms reload {7} ms mag {8} " +
                            "med kit {9}; the room's {10} {11} ms {12} ms {13} {14}", name, k, MatchVectors.L(b[0]), ackA,
                            ackB, p.Hand, MatchQuant.Ms16(p.Cooldown), reload, p.Mag, p.Healing, (byte)after.Hand,
                            MatchQuant.Ms16(after.CooldownS), MatchQuant.Ms16(after.ReloadS), mag, after.Healing));
                }
                if (after.Healing) t.Healing++;
                if (Math.Sqrt(after.Vx * after.Vx + after.Vz * after.Vz) > 0.5) t.Moved++;
                if (!after.OnFloor) t.Air++;
                if (after.Stance == MatchStance.Crouch) t.Crouched++;
                if (after.Stance == MatchStance.Prone) t.Prone++;
                if (after.Sprinting) t.Sprinting++;
                if (after.Hand == MatchKit.Side) t.Side++;
                if (after.SinceShotS < (double.IsNaN(before.SinceShotS) ? double.MaxValue : before.SinceShotS)) t.Shots++;
                if (after.Reloading) t.Reloading++;
            }
            TestContext.WriteLine(t.ToString());
            Assert.That(wrong, Is.Empty, t.ToString());
            return t;
        }

        static double Sq(double v) => v * v;

        // feet [x, y, z, ...] within CornerNear of the spawn room's corner, flat (the "corner" test's known gap)
        static bool AtCorner(double[] v) => Math.Sqrt(Sq(v[0] - CornerX) + Sq(v[2] - CornerZ)) <= CornerNear;

        static string Show(double[] v)
        {
            var parts = new string[v.Length];
            for (int i = 0; i < v.Length; i++) parts[i] = v[i].ToString("0.#####", CultureInfo.InvariantCulture);
            return "[" + string.Join(", ", parts) + "]";
        }

        // the file's tick: [mx, my, yaw, pitch, buttons, hand, stance], as the wire has them
        internal static MatchInputTick TickOf(List<object> v) => new MatchInputTick {
            MoveX = (sbyte)MatchVectors.L(v[0]),
            MoveY = (sbyte)MatchVectors.L(v[1]),
            Yaw = (ushort)MatchVectors.L(v[2]),
            Pitch = (short)MatchVectors.L(v[3]),
            Buttons = (ushort)MatchVectors.L(v[4]),
            Hand = (byte)MatchVectors.L(v[5]),
            Stance = (byte)MatchVectors.L(v[6]),
        };

        // the file's snapshot: [tick, phase, ack_seq, queue, YOUR STATE's wire fields], read as MatchView reads it
        internal static MatchSelf SelfOf(List<object> s, Dictionary<string, int> at)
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
                Hp = (ushort)(at.ContainsKey("hp") ? L("hp") : 2000),
                Medkits = (byte)(at.ContainsKey("medkits") ? L("medkits") : 0),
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
                Eye = (ushort)(at.ContainsKey("eye") ? L("eye") : 0),
            };
            return MatchSelf.Of(in me, (uint)MatchVectors.L(s[0]));
        }
    }
}
