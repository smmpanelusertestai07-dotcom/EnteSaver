using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using NUnit.Framework;
using WolfArena.Core.Rules.Motion;
using static WolfArena.Core.Rules.Tests.MotionGolden;

namespace WolfArena.Core.Rules.Tests
{
    /// <summary>
    /// FighterMotion against Godot's own runs (Goldens/Arena/motion_vectors.json, made by make_motion.gd with the real
    /// Player on GodotPhysics3D at the pin): every run settles at its start as Godot's did, then every tick of its
    /// inputs lands within 1 mm of Godot's position and 1 cm/s of its velocity, with the same floor, stance and
    /// sprint (design/MATCH_SERVER.txt asks the same of the match server's port), where C#'s float arithmetic is single
    /// precision as Godot's is (.NET: Tools/dotnet_test.sh; IL2CPP on the phone). Unity's Editor runs these tests on
    /// Mono, which works a float sum out at double precision (WideFloats): a capsule settling into a corner or onto a
    /// step's edge then tips the other way by up to 1.2 mm (corner_inside, step_0.10), so there the bound is 2 mm.
    /// The same against turned and leaning boxes (motion_turned.json: a wall turned about Y, map_builder.gd's ramp and
    /// tilted container, built from the boxes' own axes as the map's colliders will be): within the same bounds, but
    /// for the runs in EdgeRuns (and, in the Editor's Mono, WideEdgeRuns), each held to its own limit (as the match
    /// server's motion test holds its map runs):
    /// where the capsule comes to rest on a box or grazes one, a rounding tips a touch one way or the other (the
    /// recovery's depth threshold; cast_motion's GJK, which gives up at a support point within 1 cm of one it had), and
    /// the paths part by a millimetre or two. Godot tests the capsule in the body's own basis (rotation.y = aim_yaw,
    /// every tick), and so does FighterMotion: under .NET most runs replay Godot's to the bit. Each run settles from the
    /// floor state the run before it left (the goldens drive one Player through all their runs, and reset_for_round
    /// keeps the body's floor state).
    /// A golden suite (PLAN 3.6): the goldens APK runs it at each APK round on a phone, under IL2CPP on ARM64 and in
    /// German, as the game runs its movement there, so each round checks the phone's fighter.gd movement against
    /// Godot's runs (WideFloats picks the bounds by what the phone's float arithmetic is).
    /// </summary>
    [Category("Golden")]
    public sealed class FighterMotionTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        const string File = "motion_vectors.json";
        const string TurnedFile = "motion_turned.json";
        const double VelocityWithin = 0.01;    // m/s
        const int Settle = 10;                 // make_motion.gd SETTLE

        /// <summary>Whether this runtime keeps float intermediates wider than single precision (2^24 + 1 - 2^24 is 1).</summary>
        static readonly bool WideFloats = SumOf(16777216f, 1f) != 0f;

        static readonly double PositionWithin = WideFloats ? 0.002 : 0.001;   // m

        [MethodImpl(MethodImplOptions.NoInlining)]
        static float SumOf(float a, float b) => a + b - a;

        // The turned stage's runs that graze a box, each with the most it may part from Godot: [position (m),
        // velocity (m/s)]. A run comes off this list once it keeps within the common bounds (ramp_down did when the
        // capsule went through the body's basis: it replays Godot's to the bit).
        static readonly Dictionary<string, double[]> EdgeRuns = new Dictionary<string, double[]>();

        // The same in Unity's Editor (Mono: WideFloats), where the wider float sums tip a grazing contact with a turned
        // or leaning box the other way; .NET's single precision (Tools/dotnet_test.sh, as IL2CPP's on the phone) holds
        // these runs to the bounds above.
        static readonly Dictionary<string, double[]> WideEdgeRuns = new Dictionary<string, double[]>
        {
            // up the leaning roof and off its end (2.03 mm), down it (2.24 mm)
            { "tilted_roof_up", new[] { 0.003, VelocityWithin } },
            { "tilted_roof_down", new[] { 0.003, VelocityWithin } },
            // off the container's roof and down the ramp (2.09 mm; .NET replays Godot's to the bit)
            { "ramp_down", new[] { 0.003, VelocityWithin } },
            // sprinting along the turned wall, the body slides round its end a tick apart from Godot's (0.72 m/s off
            // for that tick), then runs on at Godot's velocity 12 mm aside
            { "turned_wall_sprint", new[] { 0.015, 0.75 } },
        };

        static GDict golden, turned;

        static GDict Golden => golden ??= Load(File);

        static GDict Turned => turned ??= Load(TurnedFile);

        public static IEnumerable<string> RunNames() => Names(Golden);

        public static IEnumerable<string> TurnedRunNames() => Names(Turned);

        static IEnumerable<string> Names(GDict g)
        {
            foreach (object run in List(g["runs"]))
                yield return S(Obj(run)["name"]);
        }

        [Test]
        public void TheGoldenIsGodotsPhysicsAtSixtyTicks()
        {
            Assert.That(D(Golden["physics_ticks_per_second"]), Is.EqualTo(60.0));
            Assert.That(1.0 / FighterMotion.Dt, Is.EqualTo(60.0).Within(1e-9));
            Assert.That(S(Golden["physics_engine"]), Does.Contain("GodotPhysics3D"));
            Assert.That(List(Golden["runs"]).Count, Is.EqualTo(29));
        }

        [Test]
        public void TheConstantsAreFighterGds()
        {
            var c = Obj(Golden["constants"]);
            Assert.That(FighterMotion.GRAVITY, Is.EqualTo(D(c["GRAVITY"])));
            Assert.That(FighterMotion.JUMP_V, Is.EqualTo(D(c["JUMP_V"])));
            Assert.That(FighterMotion.RUN_SPEED, Is.EqualTo(D(c["RUN_SPEED"])));
            Assert.That(FighterMotion.SPRINT_SPEED, Is.EqualTo(D(c["SPRINT_SPEED"])));
            Assert.That(FighterMotion.WALK_SPEED, Is.EqualTo(D(c["WALK_SPEED"])));
            Assert.That(FighterMotion.CROUCH_SPEED, Is.EqualTo(D(c["CROUCH_SPEED"])));
            Assert.That(FighterMotion.PRONE_SPEED, Is.EqualTo(D(c["PRONE_SPEED"])));
            Assert.That(FighterMotion.KNOCK_SPEED, Is.EqualTo(D(c["KNOCK_SPEED"])));
            Assert.That(FighterMotion.ADS_MULT, Is.EqualTo(D(c["ADS_MULT"])));
            Assert.That(FighterMotion.HEAL_MULT, Is.EqualTo(D(c["HEAL_MULT"])));
            Assert.That(FighterMotion.EYE_HEIGHT, Is.EqualTo(D(c["EYE_HEIGHT"])));
            Assert.That(FighterMotion.CROUCH_EYE, Is.EqualTo(D(c["CROUCH_EYE"])));
            Assert.That(FighterMotion.PRONE_EYE, Is.EqualTo(D(c["PRONE_EYE"])));
            Assert.That(FighterMotion.STAND_HEIGHT, Is.EqualTo(D(c["STAND_HEIGHT"])));
            Assert.That(FighterMotion.CROUCH_HEIGHT, Is.EqualTo(D(c["CROUCH_HEIGHT"])));
            Assert.That(FighterMotion.PRONE_HEIGHT, Is.EqualTo(D(c["PRONE_HEIGHT"])));
            Assert.That(FighterMotion.FALL_SAFE, Is.EqualTo(D(c["FALL_SAFE"])));
            Assert.That(FighterMotion.FALL_DMG_PER_M, Is.EqualTo(D(c["FALL_DMG_PER_M"])));
            var stanceTime = List(c["STANCE_TIME"]);
            Assert.That(FighterMotion.StanceTime(Stance.Stand), Is.EqualTo(D(stanceTime[0])));
            Assert.That(D(stanceTime[1]), Is.EqualTo(0.2), "(the recording's: a crouch held up a shot then)");
            Assert.That(FighterMotion.StanceTime(Stance.Crouch), Is.EqualTo(0.0), "a crouch holds up no shot");
            Assert.That(FighterMotion.StanceTime(Stance.Prone), Is.EqualTo(D(stanceTime[2])));
            Assert.That(MotionWorld.LayerWorld, Is.EqualTo((int)D(c["LAYER_WORLD"])));
            Assert.That(MotionWorld.LayerShield, Is.EqualTo((int)D(c["LAYER_SHIELD"])));
            Assert.That(Obj(Golden["weapon"])["move_mult"], Is.EqualTo(1.0), "the runs' gun moves at the base speeds");
        }

        [Test]
        public void TheStancesAreTheBodysCapsules()
        {
            var stances = Obj(Obj(Golden["body"])["stances"]);
            foreach (Stance s in new[] { Stance.Stand, Stance.Crouch, Stance.Prone })
            {
                var g = Obj(stances[s.ToString().ToUpperInvariant()]);
                Assert.That((int)D(g["value"]), Is.EqualTo((int)s));
                Assert.That((float)FighterMotion.StanceRadius(s), Is.EqualTo(F(g["capsule_radius"])), s + " radius");
                Assert.That((float)FighterMotion.StanceHeight(s), Is.EqualTo(F(g["capsule_height"])), s + " height");
                Assert.That((float)(FighterMotion.StanceHeight(s) * 0.5), Is.EqualTo(F(g["collider_y"])), s + " collider");
                Assert.That(FighterMotion.EyeHeight(s), Is.EqualTo(D(g["eye_height"])), s + " eyes");
            }
        }

        [TestCaseSource(nameof(RunNames))]
        public void ARunSettlesAndMovesAsGodots(string name) => Replay(Golden, name, PositionWithin, VelocityWithin);

        [Test]
        public void TheTurnedStageIsTheSameBodyAmongTurnedAndLeaningBoxes()
        {
            Assert.That(D(Turned["physics_ticks_per_second"]), Is.EqualTo(60.0));
            Assert.That(S(Turned["physics_engine"]), Is.EqualTo(S(Golden["physics_engine"])));
            Assert.That(GV.Str(Turned["constants"]), Is.EqualTo(GV.Str(Golden["constants"])), "fighter.gd's constants");
            Assert.That(List(Turned["runs"]).Count, Is.EqualTo(12));
            int turnedBoxes = 0, leaning = 0;
            foreach (object o in List(Turned["stage"]))
            {
                var axes = List(Obj(o)["axes"]);
                if (D(List(axes[0])[0]) != 1.0)
                    turnedBoxes++;
                if (D(List(axes[1])[1]) != 1.0)
                    leaning++;
            }
            Assert.That(turnedBoxes, Is.EqualTo(4), "the turned wall, the ramp, the tilted container and its wedge");
            Assert.That(leaning, Is.EqualTo(3), "the ramp, the tilted container and its wedge");
            foreach (string name in EdgeRuns.Keys)
                Named(Turned, name);
            foreach (string name in WideEdgeRuns.Keys)
                Named(Turned, name);
        }

        [TestCaseSource(nameof(TurnedRunNames))]
        public void ATurnedRunSettlesAndMovesAsGodots(string name)
        {
            double[] limit = null;
            if (WideFloats)
                WideEdgeRuns.TryGetValue(name, out limit);
            if (limit == null)
                EdgeRuns.TryGetValue(name, out limit);
            if (limit == null)
                Replay(Turned, name, PositionWithin, VelocityWithin);
            else
                Replay(Turned, name, Math.Max(limit[0], PositionWithin), limit[1]);
        }

        /// <summary>The bound on a run's position in this runtime (1 mm; 2 mm where float sums are wider).</summary>
        internal static double PositionBound => PositionWithin;

        /// <summary>Whether this runtime works float sums out wider than single precision (the Editor's Mono).</summary>
        internal static bool WideFloatSums => WideFloats;

        /// <summary>The bound on a run's velocity (1 cm/s).</summary>
        internal const double VelocityBound = VelocityWithin;

        /// <summary>
        /// One run of `g` (a golden with "stage" and "runs", as make_motion.gd writes them) from its start: SETTLE ticks,
        /// then its inputs tick by tick, each row against Godot's (its first `ticks` rows only, when given: a run whose
        /// path parts from Godot's for good in this runtime). Returns what it measured over those rows: the most the
        /// body's position and velocity parted from Godot's (m, m/s), the lowest the body went (its y, m: a floor's top
        /// is 0), and the first tick past this runtime's common bounds (PositionBound, VelocityBound, or another floor,
        /// stance or sprint than Godot's), -1 when none.
        /// </summary>
        internal static (double position, double velocity, double lowest, int partsAt) Replay(GDict g, string name,
            double positionWithin, double velocityWithin, int ticks = int.MaxValue)
        {
            var run = Named(g, name);
            MotionWorld world = Stage(g);
            GVec3 start = Vec(run["start"]);
            var s = FighterMotion.Spawn(start, D(run["yaw"]), world);
            // The goldens drive one Player through all their runs, and reset_for_round keeps the body's floor state:
            // a run settles from where the run before it ended (on the floor or not); the first from the Player's
            // first two ticks, standing at its start.
            s.OnFloor = FloorBefore(g, name);
            if (s.OnFloor)
                s.FloorNormal = new GVec3(0f, 1f, 0f);
            for (int i = 0; i < Settle; i++)
                s = FighterMotion.Step(s, world);
            var report = new StringBuilder();
            Compare(s, List(run["first"]), "after settling", report, positionWithin, velocityWithin);

            var inputs = List(run["inputs"]);
            var rows = List(run["ticks"]);
            double worstPos = 0, worstVel = 0, lowest = double.PositiveInfinity;
            int partsAt = -1;
            for (int t = 0; t < Math.Min(rows.Count, ticks); t++)
            {
                foreach (object e in inputs)
                {
                    var input = List(e);
                    if ((int)D(input[0]) == t)
                        Apply(ref s, input, world);
                }
                s = FighterMotion.Step(s, world);
                var row = List(rows[t]);
                worstPos = Math.Max(worstPos, PositionError(s, row));
                worstVel = Math.Max(worstVel, VelocityError(s, row));
                lowest = Math.Min(lowest, s.Position.y);
                if (partsAt < 0 && !Matches(s, row, PositionWithin, VelocityWithin))
                    partsAt = t;
                Compare(s, row, "after tick " + t.ToString(CultureInfo.InvariantCulture), report, positionWithin, velocityWithin);
            }
            Assert.That(report.Length, Is.Zero, name + " differs from Godot by more than " + Mm(positionWithin)
                + (WideFloats ? " (float intermediates wider than single precision)" : "") + " (worst position "
                + Mm(worstPos) + ", velocity " + Mm(worstVel) + "/s; lowest " + Mm(lowest) + "; past the common bounds from tick "
                + partsAt.ToString(CultureInfo.InvariantCulture) + "):\n" + report);
            return (worstPos, worstVel, lowest, partsAt);
        }

        [Test]
        public void TheEyeGoesToItsStancesHeightInATenthOfASecond()
        {
            MotionWorld world = Stage();
            var s = FighterMotion.Spawn(new GVec3(-51f, 0f, 8f), 0f, world);
            Assert.That(s.Eye, Is.EqualTo(FighterMotion.EYE_HEIGHT));
            foreach (Stance to in new[] { Stance.Crouch, Stance.Prone, Stance.Stand })
            {
                double from = s.Eye, goal = FighterMotion.EyeHeight(to), way = Math.Abs(goal - from), last = from;
                Assert.That(FighterMotion.SetStance(ref s, to, world), Is.True, to.ToString());
                Assert.That(s.Eye, Is.EqualTo(from), "the change itself moves it nowhere");
                for (int tick = 1; tick <= 40; tick++)
                {
                    FighterMotion.EaseEye(ref s);
                    double left = way * Math.Exp(-22.0 * tick / 60.0);
                    Assert.That(Math.Abs(goal - s.Eye), Is.EqualTo(left).Within(1e-9), to + ", tick " + tick);
                    Assert.That(Math.Abs(s.Eye - last), Is.LessThan(0.31 * way + 1e-9), "never more than a third of the way in one");
                    last = s.Eye;
                    if (tick == 6)
                        Assert.That(left, Is.LessThan(0.12 * way), "nearly there in a tenth of a second");
                }
            }
            FighterMotion.SetStance(ref s, Stance.Prone, world);
            FighterMotion.EaseEye(ref s);
            FighterMotion.ResetForRound(ref s, new GVec3(-51f, 0f, 8f), 0.0, world);
            Assert.That(s.Eye, Is.EqualTo(FighterMotion.EYE_HEIGHT), "a new round: standing at once");
        }

        [Test]
        public void HeadRoomRefusesAStandUnderTheRoof()
        {
            MotionWorld world = Stage();
            var s = FighterMotion.Spawn(new GVec3(-51f, 0f, 0f), 0f, world);
            Assert.That(FighterMotion.SetStance(ref s, Stance.Prone, world), Is.True, "lying down needs no head room");
            Assert.That(s.StanceLock, Is.EqualTo(0.45));
            Assert.That(FighterMotion.ToggleProne(ref s, world), Is.False, "the roof's underside is 1.4 m up");
            Assert.That(s.Stance, Is.EqualTo(Stance.Prone));
            Assert.That(FighterMotion.ToggleCrouch(ref s, world), Is.True, "a crouch (1.25 m) fits under it");
            Assert.That(FighterMotion.ToggleCrouch(ref s, world), Is.False);
            Assert.That(s.Stance, Is.EqualTo(Stance.Crouch));
        }

        [Test]
        public void MoveSpeedFollowsTheStickStanceAndFighter()
        {
            MotionWorld world = Stage();
            var s = FighterMotion.Spawn(new GVec3(0f, 0f, 0f), 0f, world);
            s.MoveDir = new GVec2(0f, 1f);
            Assert.That(FighterMotion.MoveSpeed(s), Is.EqualTo(4.6));
            FighterMotion.SetSprint(ref s, true, false);
            Assert.That(FighterMotion.MoveSpeed(s), Is.EqualTo(5.5));
            FighterMotion.SetSprint(ref s, true, true);
            Assert.That(s.Sprinting, Is.False, "never with FIRE held");
            s.MoveDir = new GVec2(0f, 0.3f);
            Assert.That(FighterMotion.MoveSpeed(s), Is.EqualTo(1.85 * 0.3f / 0.45).Within(1e-12), "a light push walks");
            s.MoveDir = new GVec2(0f, 1f);
            s.Ads = true;
            s.Healing = true;
            Assert.That(FighterMotion.MoveSpeed(s), Is.EqualTo(4.6 * 0.7 * 0.6).Within(1e-12));
            s.Reviving = true;
            Assert.That(FighterMotion.MoveSpeed(s), Is.Zero);
            s.Knocked = true;
            Assert.That(FighterMotion.MoveSpeed(s), Is.EqualTo(0.8), "crawling, whatever else");
            FighterMotion.DoJump(ref s);
            Assert.That(s.WantJump, Is.False, "a knocked fighter does not jump");
            Assert.That(FighterMotion.FallDamage(4.0), Is.Zero);
            Assert.That(FighterMotion.FallDamage(6.5), Is.EqualTo(30.0).Within(1e-12));
        }

        [Test]
        public void ANewRoundBeginsWithoutTheFallOfTheOneBefore()
        {
            MotionWorld world = Stage();
            var floor = new GVec3(0f, 0f, 0f);
            var s = FighterMotion.Spawn(floor, 0f, world);
            double Falls(ref FighterMotionState f, int ticks)
            {
                double most = 0.0;
                for (int i = 0; i < ticks; i++)
                {
                    f = FighterMotion.Step(f, world);
                    most = Math.Max(most, f.LandDrop);
                }
                return most;
            }
            s.Position = new GVec3(0f, 6f, 0f);
            Assert.That(Falls(ref s, 10), Is.Zero);
            Assert.That(s.OnFloor, Is.False, "he falls");
            FighterMotion.ResetForRound(ref s, floor, 0.0, world);
            Assert.That(Falls(ref s, 60), Is.LessThan(0.05), "he stands on his spawn, not fallen from anywhere");
            Assert.That(s.OnFloor, Is.True);
            s.Position = new GVec3(0f, 6f, 0f);
            Assert.That(Falls(ref s, 90), Is.EqualTo(6.0).Within(0.05), "a fall of the new round counts as ever");
            Assert.That(s.OnFloor, Is.True);
        }

        [Test]
        public void AStepIsPureAndTheWorldReusable()
        {
            MotionWorld world = Stage();
            var s = FighterMotion.Spawn(new GVec3(18.5f, 0f, 4f), -0.785f, world);
            s.MoveDir = new GVec2(0f, 1f);
            var a = s;
            var b = s;
            for (int i = 0; i < 40; i++)
            {
                a = FighterMotion.Step(a, world);
                b = FighterMotion.Step(b, world);
            }
            Assert.That(a.Position.x, Is.EqualTo(b.Position.x));
            Assert.That(a.Position.z, Is.EqualTo(b.Position.z));
            Assert.That(s.Position.x, Is.EqualTo(18.5f), "the state passed in is not changed");
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// A golden's stage: boxes not turned (make_motion.gd STAGE) or on their own axes (the turned stage, the shield
        /// wall's: the columns of the box's basis as the engine keeps them), on LAYER_WORLD or on the box's "layer"
        /// (make_shield.gd's walls: LAYER_SHIELD).
        /// </summary>
        internal static MotionWorld Stage(GDict g)
        {
            var world = new MotionWorld();
            foreach (object o in List(g["stage"]))
            {
                var box = Obj(o);
                GVec3 size = Vec(box["size"]);
                var half = new GVec3(size.x * 0.5f, size.y * 0.5f, size.z * 0.5f);
                int layer = box.Has("layer") ? (int)D(box["layer"]) : MotionWorld.LayerWorld;
                if (box.Has("axes"))
                {
                    var axes = List(box["axes"]);
                    world.AddBox(Vec(box["center"]), half, Vec(axes[0]), Vec(axes[1]), Vec(axes[2]), layer);
                }
                else
                {
                    world.AddBox(Vec(box["center"]), half, 0f, layer);
                }
            }
            return world;
        }

        static MotionWorld Stage() => Stage(Golden);

        // is_on_floor() as the run before `name` left it (the last row's floor column); true before the first run
        static bool FloorBefore(GDict g, string name)
        {
            bool floor = true;
            foreach (object o in List(g["runs"]))
            {
                var run = Obj(o);
                if (S(run["name"]) == name)
                    return floor;
                var ticks = List(run["ticks"]);
                floor = (int)D(List(ticks[ticks.Count - 1])[6]) == 1;
            }
            throw new KeyNotFoundException(name);
        }

        internal static GDict Named(GDict g, string name)
        {
            foreach (object run in List(g["runs"]))
            {
                if (S(Obj(run)["name"]) == name)
                    return Obj(run);
            }
            throw new KeyNotFoundException(name);
        }

        // make_motion.gd _apply
        static void Apply(ref FighterMotionState s, List<object> e, MotionWorld world)
        {
            switch (S(e[1]))
            {
                case "move":
                    s.MoveDir = new GVec2(F(e[2]), F(e[3]));
                    break;
                case "sprint":
                    FighterMotion.SetSprint(ref s, (int)D(e[2]) != 0, false);
                    break;
                case "jump":
                    FighterMotion.DoJump(ref s);
                    break;
                case "crouch":
                    FighterMotion.ToggleCrouch(ref s, world);
                    break;
                case "prone":
                    FighterMotion.ToggleProne(ref s, world);
                    break;
                case "yaw":
                    s.AimYaw = D(e[2]);
                    break;
                default:
                    throw new ArgumentException("unknown input " + S(e[1]));
            }
        }

        internal static GVec3 Vec(object o)
        {
            var l = List(o);
            return new GVec3(F(l[0]), F(l[1]), F(l[2]));
        }

        static double PositionError(in FighterMotionState s, List<object> row) =>
            Distance(s.Position.x - D(row[0]), s.Position.y - D(row[1]), s.Position.z - D(row[2]));

        static double VelocityError(in FighterMotionState s, List<object> row) =>
            Distance(s.Velocity.x - D(row[3]), s.Velocity.y - D(row[4]), s.Velocity.z - D(row[5]));

        static double Distance(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

        static void Compare(in FighterMotionState s, List<object> row, string when, StringBuilder report,
            double positionWithin, double velocityWithin)
        {
            if (report.Length > 4000)
                return;
            if (Matches(s, row, positionWithin, velocityWithin))
                return;
            bool floor = (int)D(row[6]) != 0;
            int stance = (int)D(row[7]);
            bool sprint = (int)D(row[8]) != 0;
            report.Append("  ").Append(when).Append(": at ").Append(V(s.Position.x, s.Position.y, s.Position.z))
                .Append(" v ").Append(V(s.Velocity.x, s.Velocity.y, s.Velocity.z))
                .Append(" floor ").Append(s.OnFloor ? 1 : 0).Append(" stance ").Append((int)s.Stance)
                .Append(" sprint ").Append(s.Sprinting ? 1 : 0)
                .Append("; Godot ").Append(V(D(row[0]), D(row[1]), D(row[2])))
                .Append(" v ").Append(V(D(row[3]), D(row[4]), D(row[5])))
                .Append(" floor ").Append(floor ? 1 : 0).Append(" stance ").Append(stance).Append(" sprint ").Append(sprint ? 1 : 0)
                .Append('\n');
        }

        // Whether the body's state after a tick is Godot's row: its position and velocity within the bounds, the same
        // floor, stance and sprint.
        static bool Matches(in FighterMotionState s, List<object> row, double positionWithin, double velocityWithin) =>
            PositionError(s, row) <= positionWithin && VelocityError(s, row) <= velocityWithin
            && s.OnFloor == ((int)D(row[6]) != 0) && (int)s.Stance == (int)D(row[7]) && s.Sprinting == ((int)D(row[8]) != 0);

        static string V(double x, double y, double z) =>
            "(" + x.ToString("F6", CultureInfo.InvariantCulture) + ", " + y.ToString("F6", CultureInfo.InvariantCulture)
            + ", " + z.ToString("F6", CultureInfo.InvariantCulture) + ")";

        static string Mm(double m) => (m * 1000.0).ToString("F3", CultureInfo.InvariantCulture) + " mm";
    }
}
