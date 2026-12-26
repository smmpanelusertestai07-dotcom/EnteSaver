using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.World;
using static WolfArena.App.Tests.ArenaGolden;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/arena STEP 1d; on the world lane's map since STEP 2b): the Arena scene as the bootstrap hands over
    /// to it, in the engine's own frame loop. ArenaEntry builds the TRAINING GROUND (CARGO CAGE, the player at spawn A,
    /// the camera behind it over the map's sky, the temporary touch driver), then fighter.gd's movement runs one tick per
    /// FixedUpdate at the project's fixed step through the map's collider data (MapWorld) and the player moves as Godot's
    /// own runs (Goldens/Arena/motion_vectors.json, made by make_motion.gd at the pin): one second of each input from the
    /// open centre bay covers the distance of Godot's 60-tick run within 2 % (and takes Godot's 60 ticks), a jump rises as
    /// high and stays up as long, the map's boxes stop the body at their face and slide it along them as move_and_slide
    /// does (the high-ground container's flat side, the alcove's back wall), and the spawn barrier holds the player in
    /// the alcove through the prep and lets it out from the fight's second tick. The inputs go in through
    /// IPlayerControls as the HUD gives them, with the touch driver off (with a HUD the entry attaches none: STEP 1f). A
    /// second is the game's clock: the physics ticks of one second. The measured numbers go to the log
    /// ("WolfArena test: ...") next to Godot's.
    /// </summary>
    public class ArenaSceneTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        /// <summary>The golden runs of one input each from a standstill: walk, run, sprint, crouch, prone, strafe, back.</summary>
        public static readonly string[] Inputs = { "walk", "run", "sprint", "crouch", "prone", "strafe_left", "run_back" };

        // The hall's middle (arena space), the open centre bay: a second of any input from here at the runs' yaw stays
        // clear of the high-ground containers either side (4.25 m away) and the barrels and pallets 8.65 m north and south.
        static readonly Vector3 HallMiddle = Vector3.zero;

        static GDict golden;

        ArenaEntry entry;
        Player player;

        static GDict Golden => golden ??= Load("motion_vectors.json");

        // No HUD (ArenaEntry.NewHud null): these tests drive the player themselves (the touch driver, or with it off).
        [TearDown]
        public void TheHudBack() => ArenaEntry.NewHud = ArenaEntry.MatchHud;

        [UnitySetUp]
        public IEnumerator LoadTheArenaScene()
        {
            ArenaEntry.NewHud = null;
            Assert.That(SceneEntry.EntryFor(SceneNames.Arena), Is.EqualTo(typeof(ArenaEntry)), "the Arena scene's entry");
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            // ArenaEntry builds the match in its Start, before the scene's first frame is drawn
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<ArenaEntry>();
                if (entry != null && entry.Arena != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the TRAINING GROUND");
                yield return null;
            }
            player = entry.Arena.Player;
            player.SetLoadout("ak");                               // (Godot's runs are without a gun: an AK47 makes nobody faster or slower)
            Assert.That(Core.Rules.Combat.Weapons.Def("ak").Move, Is.EqualTo(1.0));
        }

        [UnityTest]
        public IEnumerator TheTrainingGroundStandsThePlayerAtSpawnAWithTheCameraBehind()
        {
            var arena = entry.Arena;
            Assert.That(arena.Map, Is.InstanceOf<MapBuilder>(), "the world lane's CARGO CAGE");
            Assert.That(arena.World.Count, Is.EqualTo(MapWorld.Count), "moving through its collider data");
            Assert.That(Camera.main.clearFlags, Is.EqualTo(CameraClearFlags.Skybox), "over the map's sky");
            Assert.That(entry.Driver, Is.Not.Null, "the temporary touch driver");
            Assert.That(entry.Driver.enabled, Is.True);
            Assert.That(entry.Driver.Player, Is.SameAs(player), "it drives the player");
            Assert.That(player.Camera, Is.SameAs(Camera.main), "the scene's Main Camera is the player's view");
            for (int i = 0; i < Settle; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(player.Motion.OnFloor, Is.True, "the first ticks found the floor");
            Near(player.transform.localPosition, arena.Map.SpawnA, 1e-5f, "at spawn A");
            Near(player.transform.forward, Vector3.right, 1e-6f, "facing spawn A's yaw, into the hall");
            // two frames: the frame's LateUpdate drew the still body and put the camera behind its shoulder
            yield return null;
            yield return null;
            Assert.That(player.Rig.CamY, Is.EqualTo(PlayerCamera.CAM_HEIGHT).Within(1e-5f), "CAM_HEIGHT standing");
            Assert.That(player.Rig.SpringLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-5f), "CAM_DIST");
            Vector3 head = player.transform.position + Vector3.up * (float)player.Rig.CamY;
            var view = PlayerCamera.ViewRotation(player.AimYaw, player.AimPitch);
            Near(Camera.main.transform.position, PlayerCamera.CameraPosition(head, view, player.Rig.SpringLength), 1e-4f,
                "the camera CAM_SHOULDER right, CAM_RAISE up and CAM_DIST behind the head");
        }

        [UnityTest]
        public IEnumerator OneSecondOfAnInputCoversGodotsDistance([ValueSource(nameof(Inputs))] string name)
        {
            var run = Run(Golden, name);
            entry.Driver.enabled = false;
            player.ResetForRound(HallMiddle, D(run["yaw"]));
            for (int i = 0; i < Settle; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(player.Motion.OnFloor, Is.True, "settled on the floor");
            Vector3 from = player.transform.localPosition;
            double start = Time.fixedTimeAsDouble;
            int ticks = 0;
            do
            {
                Apply(run, ticks, player);
                yield return new WaitForFixedUpdate();
                ticks++;
            } while (Time.fixedTimeAsDouble - start < 1.0 - 0.25 * Time.fixedDeltaTime);
            Assert.That(ticks, Is.EqualTo(TicksPerSecond), "one second of the game's clock is Godot's 60 physics ticks");

            var first = L(run["first"]);
            var last = L(L(run["ticks"])[TicksPerSecond - 1]);
            Vector3 godot = GodotSpace.ToUnity(new GVec3((float)(D(last[0]) - D(first[0])), (float)(D(last[1]) - D(first[1])),
                (float)(D(last[2]) - D(first[2]))));
            Vector3 moved = player.transform.localPosition - from;
            float distance = new Vector2(moved.x, moved.z).magnitude;
            float godotDistance = new Vector2(godot.x, godot.z).magnitude;
            Debug.Log("WolfArena test: 1 s of " + name + ": " + Num(distance) + " m in " + GStr.Num(ticks) + " ticks (Godot "
                + Num(godotDistance) + " m in 60)");
            Assert.That(distance, Is.EqualTo(godotDistance).Within(2).Percent, name + ": the second's distance (m)");
            Assert.That(Vector3.Angle(moved, godot), Is.LessThan(0.5f), name + ": the way it went (degrees off Godot's)");
            Assert.That(moved.y, Is.EqualTo(godot.y).Within((float)PositionWithin), name + ": on the floor all the way");
            Assert.That(player.Stance, Is.EqualTo((int)D(last[7])), name + ": the stance");
            Assert.That(player.Sprinting, Is.EqualTo(D(last[8]) != 0.0), name + ": sprinting");
            Assert.That(player.Motion.OnFloor, Is.True, name + ": on the floor");
        }

        [UnityTest]
        public IEnumerator AJumpRisesAsHighAndStaysUpAsLongAsGodots()
        {
            var run = Run(Golden, "jump");
            double godotFloor = D(L(run["first"])[1]);
            double godotApex = 0.0;
            int godotAir = 0;
            foreach (object r in L(run["ticks"]))
            {
                var row = L(r);
                godotApex = Math.Max(godotApex, D(row[1]) - godotFloor);
                if (D(row[6]) == 0.0)
                    godotAir++;
            }
            Assert.That(godotApex, Is.GreaterThan(1.2), "the golden's jump (apex about 1.3 m: a 1.2 m crate can be jumped onto)");

            entry.Driver.enabled = false;
            player.ResetForRound(HallMiddle, D(run["yaw"]));
            for (int i = 0; i < Settle; i++)
                yield return new WaitForFixedUpdate();
            float floor = player.transform.localPosition.y;
            IPlayerControls controls = player;
            controls.DoJump();
            double apex = 0.0, leftAt = double.NaN, landedAt = double.NaN;
            for (int t = 0; t < 2 * TicksPerSecond && double.IsNaN(landedAt); t++)
            {
                yield return new WaitForFixedUpdate();
                apex = Math.Max(apex, player.transform.localPosition.y - floor);
                if (!player.Motion.OnFloor && double.IsNaN(leftAt))
                    leftAt = Time.fixedTimeAsDouble;
                else if (player.Motion.OnFloor && !double.IsNaN(leftAt))
                    landedAt = Time.fixedTimeAsDouble;
            }
            Assert.That(leftAt, Is.Not.NaN, "the first tick on the floor jumped");
            Assert.That(landedAt, Is.Not.NaN, "it came down on the floor within two seconds");
            double air = landedAt - leftAt;
            double godotAirTime = godotAir / (double)TicksPerSecond;
            Debug.Log("WolfArena test: jump: apex " + Num(apex) + " m, " + Num(air) + " s in the air (Godot " + Num(godotApex)
                + " m, " + Num(godotAirTime) + " s)");
            Assert.That(apex, Is.EqualTo(godotApex).Within(0.01), "the jump's height (m)");
            Assert.That(air, Is.EqualTo(godotAirTime).Within(1.0 / TicksPerSecond + 1e-6), "the time in the air (s), within a tick");
            Assert.That(player.transform.localPosition.y - floor, Is.EqualTo(0.0).Within(PositionWithin), "back on the floor");
        }

        [UnityTest]
        public IEnumerator TheMapsBoxesStopTheBodyAndSlideItAlongAsGodots()
        {
            entry.Driver.enabled = false;
            IPlayerControls controls = player;

            // Godot's wall_slide (its stage: a wall whose face is x = 20, the run 1.5 m before it, 45 degrees into it),
            // mirrored onto the west high-ground container's flat side facing the centre bay (MapColliders box 28, the 40 ft
            // container turned a quarter: its face x = -4.25 runs from z = -6.1 to 6.1, the bay open in front of it). A
            // place (x, y, z) of Godot's run is (face + goldenFace - x, y, z) here, and the yaw turns the other way.
            var run = Run(Golden, "wall_slide");
            var inputs = L(run["inputs"]);
            Assert.That(inputs.Count, Is.EqualTo(1), "one input: the stick forward from tick 0");
            Assert.That(D(L(inputs[0])[2]), Is.Zero, "straight forward: the same input mirrored");
            float goldenFace = StageFace("wall");
            float face = ContainerFace();
            const float Shift = 0f;
            GVec3 start = G(run["start"]);
            player.ResetForRound(GodotSpace.ToUnity(new GVec3(face + goldenFace - start.x, start.y, start.z + Shift)), -D(run["yaw"]));
            for (int i = 0; i < Settle; i++)
                yield return new WaitForFixedUpdate();
            var report = new StringBuilder();
            double worst = Compare(L(run["first"]), "after settling", report, 0.0);
            var ticks = L(run["ticks"]);
            for (int t = 0; t < ticks.Count; t++)
            {
                Apply(run, t, player);
                yield return new WaitForFixedUpdate();
                worst = Compare(L(ticks[t]), "after tick " + GStr.Num(t), report, worst);
            }
            var end = L(ticks[ticks.Count - 1]);
            Debug.Log("WolfArena test: wall slide on the map's container: worst " + Mm(worst) + " from Godot's (mirrored), sliding at "
                + Num(-player.Motion.Velocity.z) + " m/s (Godot " + Num(-D(end[5])) + ")");
            Assert.That(report.Length, Is.Zero, "the slide along the container differs from Godot's wall_slide by more than "
                + Mm(PositionWithin) + " (worst " + Mm(worst) + "):\n" + report);
            Assert.That(player.Motion.OnWall, Is.True, "against the container");

            // The alcove's back wall stops a run at Godot's distance from a face it runs into (wall_slide's last gap): its
            // collider's inner face is 0.08 m in front of the alcove's line x = -HX - AL_D (map_builder.gd _wall_run).
            double gap = goldenFace - D(end[0]);
            float backFace = (float)(-MapBuilder.HX - MapBuilder.AL_D + 0.08);
            player.ResetForRound(entry.Arena.Map.SpawnA, Math.PI * 0.5);     // facing -X: the alcove's back
            for (int i = 0; i < Settle; i++)
                yield return new WaitForFixedUpdate();
            controls.MoveDir = new Vector2(0f, 1f);
            for (int t = 0; t < 2 * TicksPerSecond; t++)
                yield return new WaitForFixedUpdate();
            Debug.Log("WolfArena test: the alcove's back wall stopped the body " + Mm(player.Motion.Position.x - backFace)
                + " from its face (Godot's gap " + Mm(gap) + ")");
            Assert.That(player.Motion.Position.x, Is.EqualTo(backFace + gap).Within(PositionWithin), "stopped at the face");
            Assert.That(player.Motion.Velocity.x, Is.EqualTo(0f).Within(1e-3f), "not pushing into it");
            Assert.That(player.Motion.OnFloor, Is.True);
            Assert.That(player.Motion.Position.y, Is.EqualTo(0.0).Within(PositionWithin), "not climbing it");

            // the mirror of Godot's row: Godot space, x mirrored about the two faces, z shifted
            double Compare(List<object> row, string when, StringBuilder into, double worstSoFar)
            {
                GVec3 at = player.Motion.Position;
                double off = Distance(at.x - (face + goldenFace - D(row[0])), at.y - D(row[1]), at.z - (D(row[2]) + Shift));
                bool floor = D(row[6]) != 0.0;
                if ((off > PositionWithin || player.Motion.OnFloor != floor) && into.Length < 4000)
                {
                    into.Append("  ").Append(when).Append(": ").Append(Mm(off)).Append(" off, floor ")
                        .Append(player.Motion.OnFloor ? "1" : "0").Append(" (Godot's ").Append(floor ? "1" : "0").Append(")\n");
                }
                return Math.Max(worstSoFar, off);
            }
        }

        [UnityTest]
        public IEnumerator TheSpawnBarrierHoldsThePlayerInTheAlcoveUntilTheFight()
        {
            entry.Driver.enabled = false;
            IPlayerControls controls = player;
            var arena = entry.Arena;
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            float face = BarrierFaceA();
            for (int i = 0; i < Settle; i++)
                yield return new WaitForFixedUpdate();
            controls.MoveDir = new Vector2(0f, 1f);          // spawn A faces into the hall
            for (int t = 0; t < 2 * TicksPerSecond; t++)
                yield return new WaitForFixedUpdate();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep), "still the prep");
            Debug.Log("WolfArena test: the prep's barrier held the player " + Mm(face - player.Motion.Position.x) + " from its face");
            Assert.That(player.Motion.Position.x, Is.EqualTo(face - FighterMotion.STAND_RADIUS).Within(0.01), "held at the barrier");
            Assert.That(player.Motion.OnWall, Is.True);

            arena.PrepLeft = 0.5 * FighterMotion.Dt;         // (a test may shorten the prep): the fight on the next tick
            yield return new WaitForFixedUpdate();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            for (int t = 0; t < TicksPerSecond; t++)
                yield return new WaitForFixedUpdate();
            Assert.That(player.Motion.Position.x, Is.GreaterThan(face + 2f), "out of the alcove once the fight is on");
            Assert.That(player.Motion.OnFloor, Is.True);
        }

        // The x of the face looking -X of spawn A's barrier at the alcove's mouth (MapBox.Barrier, x < 0): the face a body
        // from the alcove meets. (Out of the iterator: a ReadOnlySpan's enumerator cannot live in one.)
        static float BarrierFaceA()
        {
            float face = float.NaN;
            foreach (MapBox b in MapColliders.Boxes)
                if (b.Barrier && b.Cx < 0.0)
                    face = (float)(b.Cx - Math.Abs(b.Xx) * b.Hx - Math.Abs(b.Zx) * b.Hz);
            Assert.That(face, Is.Not.NaN, "spawn A's barrier");
            return face;
        }

        // The x of the face looking +X of the west high-ground container (MapColliders box 28: its centre plus its half
        // size along its own Z axis, which is the hall's X).
        static float ContainerFace()
        {
            MapBox b = MapColliders.Boxes[28];
            Assert.That(b.Hy * 2.0, Is.EqualTo(MapBuilder.C_H).Within(1e-3), "box 28: a container");
            Assert.That(Math.Abs(b.Zx), Is.EqualTo(1.0).Within(1e-9), "turned a quarter: its length along the hall's Z");
            return (float)(b.Cx + Math.Abs(b.Zx) * b.Hz);
        }

        // The x of the face looking -X of the golden stage's box `name` (its centre minus half its size).
        static float StageFace(string name)
        {
            foreach (object o in L(Golden["stage"]))
            {
                var box = (GDict)o;
                if (string.Equals((string)box["name"], name, StringComparison.Ordinal))
                    return G(box["center"]).x - G(box["size"]).x * 0.5f;
            }
            throw new KeyNotFoundException("no box \"" + name + "\" on the golden's stage");
        }

        static void Near(Vector3 actual, Vector3 expected, float within, string what)
        {
            Assert.That((actual - expected).magnitude, Is.LessThanOrEqualTo(within),
                what + ": " + actual.ToString("F6") + ", expected " + expected.ToString("F6"));
        }
    }
}
