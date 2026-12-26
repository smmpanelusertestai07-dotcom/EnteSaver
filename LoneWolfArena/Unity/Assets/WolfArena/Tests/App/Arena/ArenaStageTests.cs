using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Core.Rules.Motion;
using static WolfArena.App.Tests.ArenaGolden;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/arena STEP 1d): steps, ledges and walls as Godot's move_and_slide takes them, in the engine's own
    /// frame loop. Godot's runs over them (Goldens/Arena/motion_vectors.json, on the golden's own stage of boxes) replay
    /// through a Player: each input goes in through IPlayerControls just before its tick, Player.FixedUpdate steps the
    /// body once per physics tick, and after every tick the body stands where Godot's stood (within the golden's bound),
    /// on the floor or not as Godot's, in Godot's stance. So the body rides up a 0.10 or 0.12 m step and stops at a
    /// 0.14 or 0.25 m one (as Godot's capsule does: no step climbing beyond what its round bottom slides over), runs off
    /// a 0.30 or 1.00 m ledge and falls, slides along a wall, round a wall's end and into a corner, and is refused a
    /// stand-up and a jump under a low roof.
    /// </summary>
    public class ArenaStageTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        public static readonly string[] Runs =
        {
            "step_0.10", "step_0.12", "step_0.14", "step_0.25", "ledge_0.30", "ledge_1.00",
            "wall_slide", "wall_end", "corner_inside", "stand_blocked",
        };

        static GDict golden;

        GameObject root;
        Camera camera;

        static GDict Golden => golden ??= Load("motion_vectors.json");

        [TearDown]
        public void RemoveTheStage()
        {
            if (root != null)
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                    Object.Destroy(r.sharedMaterial);
                Object.Destroy(root);
            }
            if (camera != null)
                Object.Destroy(camera.gameObject);
        }

        [UnityTest]
        public IEnumerator GodotsRunReplaysTickByTick([ValueSource(nameof(Runs))] string name)
        {
            var run = Run(Golden, name);
            root = new GameObject("ArenaStageTests " + name);
            camera = new GameObject("ArenaStageTests camera", typeof(Camera)).GetComponent<Camera>();
            var player = Player.Create(root.transform, camera, Stage(Golden));
            player.ResetForRound(GodotSpace.ToUnity(G(run["start"])), D(run["yaw"]));
            for (int i = 0; i < Settle; i++)
                yield return new WaitForFixedUpdate();
            var report = new StringBuilder();
            double worst = 0.0;
            Compare(player, L(run["first"]), "after settling", report, ref worst);
            var ticks = L(run["ticks"]);
            for (int t = 0; t < ticks.Count; t++)
            {
                Apply(run, t, player);
                double before = Time.fixedTimeAsDouble;
                yield return new WaitForFixedUpdate();
                Assert.That((Time.fixedTimeAsDouble - before) / Time.fixedDeltaTime, Is.EqualTo(1.0).Within(1e-3),
                    "one physics tick between the inputs (tick " + GStr.Num(t) + ")");
                Compare(player, L(ticks[t]), "after tick " + GStr.Num(t), report, ref worst);
            }
            var end = L(ticks[ticks.Count - 1]);
            Debug.Log("WolfArena test: " + name + " in the frame loop: worst " + Mm(worst) + " from Godot's; ends at "
                + Num(player.Motion.Position.x) + ", " + Num(player.Motion.Position.y) + ", " + Num(player.Motion.Position.z)
                + " (Godot " + Num(D(end[0])) + ", " + Num(D(end[1])) + ", " + Num(D(end[2])) + ")");
            Assert.That(report.Length, Is.Zero, name + " differs from Godot's by more than " + Mm(PositionWithin)
                + (WideFloats ? " (float intermediates wider than single precision)" : "") + " (worst " + Mm(worst) + "):\n" + report);
        }

        // After a tick: the place within PositionWithin of Godot's, the floor, the stance and the sprint as Godot's.
        static void Compare(Player player, List<object> row, string when, StringBuilder report, ref double worst)
        {
            var s = player.Motion;
            double off = Off(s.Position, row);
            if (off > worst)
                worst = off;
            bool floor = D(row[6]) != 0.0;
            int stance = (int)D(row[7]);
            bool sprint = D(row[8]) != 0.0;
            if ((off <= PositionWithin && s.OnFloor == floor && (int)s.Stance == stance && s.Sprinting == sprint) || report.Length > 4000)
                return;
            report.Append("  ").Append(when).Append(": ").Append(Mm(off)).Append(" off; floor ").Append(s.OnFloor ? "1" : "0")
                .Append(" stance ").Append(GStr.Num((int)s.Stance)).Append(" sprint ").Append(s.Sprinting ? "1" : "0")
                .Append(" (Godot's floor ").Append(floor ? "1" : "0").Append(" stance ").Append(GStr.Num(stance))
                .Append(" sprint ").Append(sprint ? "1" : "0").Append(")\n");
        }
    }
}
