// The LAN duel's opponent, tests only: a fighter run here (FighterMotion with its body rules) meeting the other phone's
// fighter (NetPuppet: a body put where its phone's states say, on no layer the engine's step meets) against
// Goldens/Duel/push.json: the Godot game's own fighter.gd and remote_fighter.gd in the same runs (Goldens/Duel/
// make_opponent.gd). Here the other phone's fighter is put where Godot had it after every tick; the fighter that gets it
// there from the states is Unity's RemoteFighter, held to the same runs in the Editor (OpponentGoldenTests).
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Core.Rules.Net;
using static WolfArena.Core.Rules.Tests.DuelGolden;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class PuppetGoldenTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        static readonly string[] RunNames =
        {
            "walk_into_it", "sprint_past_it", "it_walks_up", "it_runs_through", "head_on", "head_on_late", "pass_by",
            "round_its_head_lying", "into_its_legs_lying", "it_walks_over_me_lying", "drop_on_it", "it_jumps_past", "corner",
            "lie_down_beside_it", "it_lies_down_on_me", "it_dies", "it_goes_away",
        };

        static GDict Push => OpponentGolden.Load("push.json");

        [Test]
        public void TheConstantsAndTheRunsAreTheGames()
        {
            GDict c = Obj(Push["constants"]);
            Assert.That(L(c["LAYER_PUPPET"]), Is.EqualTo(32), "a layer of its own: in no fighter's collision_mask");
            Assert.That(D(c["STANDOFF_REST"]), Is.EqualTo(FighterBodies.STANDOFF_REST));
            Assert.That(D(c["STANDOFF_MIN"]), Is.EqualTo(FighterBodies.STANDOFF_MIN));
            Assert.That(D(c["STANDOFF_HELD_S"]), Is.EqualTo(FighterBodies.STANDOFF_HELD_S));
            Assert.That(D(c["STANDOFF_WAIT_S"]), Is.EqualTo(FighterBodies.STANDOFF_WAIT_S));
            Assert.That(D(c["SOFT_PUSH"]), Is.EqualTo(FighterBodies.SOFT_PUSH));
            var names = new List<string>();
            foreach (object r in List(Push["runs"]))
                names.Add((string)Obj(r)["name"]);
            Assert.That(names, Is.EqualTo(RunNames), "every run has its test");
        }

        /// <summary>
        /// One run: the fighter run here takes the run's inputs, the other phone's is where Godot had it (its stance from the
        /// state that arrives, as apply_state sets it): the same floor contact and stance after every tick, and its feet and
        /// speed within the run's Parted of Godot's.
        /// </summary>
        [TestCaseSource(nameof(RunNames))]
        public void AFighterRunHereMeetsTheOtherPhonesAsGodots(string name)
        {
            GDict run = Named(name);
            var world = new MotionWorld();
            foreach (object o in List(run["boxes"]))
            {
                List<object> b = List(o);
                world.AddBox(new GVec3(F(b[0]), F(b[1]), F(b[2])), new GVec3(F(b[3]) * 0.5f, F(b[4]) * 0.5f, F(b[5]) * 0.5f),
                    F(b[6]), MotionWorld.LayerWorld);
            }
            List<object> at = List(run["me"]), itAt = List(run["it"]);
            FighterMotionState me = FighterMotion.Spawn(new GVec3(F(at[0]), F(at[1]), F(at[2])), D(at[3]), world);
            me.BodyId = world.Bodies.Add();
            me.BodiesOn = true;
            world.Bodies.Publish(me);
            FighterMotionState it = FighterMotion.Spawn(new GVec3(F(itAt[0]), F(itAt[1]), F(itAt[2])), D(itAt[3]), world);
            it.BodyId = world.Bodies.Add();
            it.BodiesOn = true;
            world.Bodies.Publish(it);
            NetPuppet.Make(world.Bodies, it.BodyId);
            if (L(itAt[4]) != 0)
                Assert.That(FighterMotion.SetStance(ref it, (Stance)L(itAt[4]), world, true, true), Is.True);
            int frame = 0;
            for (int i = 0; i < (int)L(run["settle"]); i++)
            {
                world.Bodies.PhysicsFrame(frame++);
                me = FighterMotion.Step(me, world);
            }
            var report = new StringBuilder();
            double worst = Check(me, (string)run["first"], "first", report), fastest = 0.0, deepest = 0.0, godots = 0.0;
            int worstTick = 0;
            List<object> rows = List(run["rows"]), states = List(run["states"]), inputs = List(run["inputs"]), answers = List(run["answers"]);
            int answered = 0;
            for (int t = 0; t < rows.Count; t++)
            {
                world.Bodies.PhysicsFrame(frame++);
                foreach (object o in states)
                {
                    List<object> s = List(o);
                    if (L(s[0]) != t)
                        continue;
                    var st = (Stance)OpponentGolden.F32(((string)s[2]).Split(' ')[RemotePack.STANCE]);
                    if (st != it.Stance)
                        FighterMotion.SetStance(ref it, st, world, true, true);
                }
                foreach (object o in inputs)
                {
                    List<object> e = List(o);
                    if (L(e[0]) != t)
                        continue;
                    switch ((string)e[1])
                    {
                        case "move": me.MoveDir = new GVec2(F(e[2]), F(e[3])); break;
                        case "sprint": me.Sprinting = true; break;
                        case "stance":
                            bool ok = FighterMotion.SetStance(ref me, StanceNamed((string)e[2]), world);
                            List<object> a = List(answers[answered++]);
                            if (L(a[0]) != t || B(a[1]) != ok)
                                report.Append("tick " + GStr.Num(t) + ": " + (string)e[2] + " answered " + ok + ", Godot " + B(a[1]) + "\n");
                            break;
                        case "away": world.Bodies.ClearAhead(it.BodyId); break;
                        case "it_dies":
                            it.Alive = false;
                            world.Bodies.Publish(it);
                            break;
                        default: throw new InvalidOperationException("unknown input " + (string)e[1]);
                    }
                }
                me = FighterMotion.Step(me, world);
                string[] parts = ((string)rows[t]).Split(new[] { " | " }, StringSplitOptions.None);
                Put(ref it, parts[1].Split(' '), parts[2], world);
                double off = Check(me, (string)rows[t], "tick " + GStr.Num(t), report);
                if (off > worst)
                {
                    worst = off;
                    worstTick = t;
                }
                string[] g = parts[0].Split(' ');
                fastest = Math.Max(fastest, me.Velocity.DistanceTo(OpponentGolden.Vec(g, 3)));
                deepest = Math.Max(deepest, Into(me.Position, me.Stance, it));
                godots = Math.Max(godots, Into(OpponentGolden.Vec(g, 0), (Stance)int.Parse(g[7]), it));
            }
            TestContext.WriteLine(name + ": parted " + GStr.Num(worst * 1000.0, 4) + " mm (tick " + worstTick + "), speeds " + GStr.Num(fastest * 1000.0, 4)
                + " mm/s, deepest into it " + GStr.Num(deepest * 1000.0, 2) + " mm (Godot " + GStr.Num(godots * 1000.0, 2) + ")");
            if (worst > Parted(name))
                report.Append("it parted from Godot's by " + GStr.Num(worst * 1000.0, 3) + " mm\n");
            if (deepest > godots + 0.001)
                report.Append("it went " + GStr.Num(deepest * 1000.0, 2) + " mm into the other, Godot's " + GStr.Num(godots * 1000.0, 2) + "\n");
            Assert.That(report.ToString(), Is.Empty, name);
        }

        // How far (m) a run may part from Godot's: a millimetre, as the motion goldens. Under .NET every run is Godot's
        // within 0.001 mm; the Editor's Mono rounds some float steps otherwise (FighterBodiesGoldenTests.Parted), and two
        // runs make more of it: sliding off a round head from its very top (1.794 mm), and pressed into a corner by the
        // other, both walls and the floor at once (2.556 mm).
        static double Parted(string run) => run == "corner" || run == "drop_on_it" ? 0.003 : 0.001;

        /// <summary>How deep (m, flat) a body is into the other's (the axes of their stances' capsules); a dead one is no solid.</summary>
        static double Into(GVec3 at, Stance stance, in FighterMotionState it)
        {
            if (!it.Alive || Math.Abs(at.y - it.Position.y) > 1.2)
                return 0.0;
            double dx = at.x - it.Position.x, dz = at.z - it.Position.z;
            return Math.Max(FighterMotion.StanceRadius(stance) + FighterMotion.StanceRadius(it.Stance) - Math.Sqrt(dx * dx + dz * dz), 0.0);
        }

        // the other phone's fighter after its tick, as Godot had it
        static void Put(ref FighterMotionState it, string[] row, string ahead, MotionWorld world)
        {
            it.Position = OpponentGolden.Vec(row, 0);
            it.Stance = (Stance)int.Parse(row[3]);
            it.Alive = row[4] == "1";
            it.ProneYaw = OpponentGolden.F64(row[5]);
            it.ProneTilt = new GVec3(OpponentGolden.F32(row[6]), 0f, OpponentGolden.F32(row[7]));
            world.Bodies.PosePads(it);
            world.Bodies.Publish(it);
            if (ahead == "-")
            {
                world.Bodies.ClearAhead(it.BodyId);
                return;
            }
            string[] a = ahead.Split(' ');
            world.Bodies.SetAhead(it.BodyId, OpponentGolden.Vec(a, 0), OpponentGolden.Vec(a, 3), OpponentGolden.F64(a[6]));
        }

        static double Check(in FighterMotionState me, string row, string when, StringBuilder report)
        {
            string[] g = row.Substring(0, row.IndexOf(" | ", StringComparison.Ordinal)).Split(' ');
            if ((int)me.Stance != int.Parse(g[7]))
                report.Append(when + ": stance " + GStr.Num((int)me.Stance) + ", Godot " + g[7] + "\n");
            if (me.OnFloor != (g[6] == "1"))
                report.Append(when + ": on the floor " + me.OnFloor + ", Godot " + g[6] + "\n");
            double lie = Math.Abs(GMath.Wrapf(me.ProneYaw - OpponentGolden.F64(g[8]), -Math.PI, Math.PI));
            if (me.Stance == Stance.Prone && lie > 0.0001)
                report.Append(when + ": lies " + GStr.Num(lie) + " rad off Godot's\n");
            return me.Position.DistanceTo(OpponentGolden.Vec(g, 0));
        }

        static Stance StanceNamed(string s) => s == "PRONE" ? Stance.Prone : s == "CROUCH" ? Stance.Crouch : Stance.Stand;

        static GDict Named(string name)
        {
            foreach (object r in List(Push["runs"]))
                if ((string)Obj(r)["name"] == name)
                    return Obj(r);
            throw new KeyNotFoundException("no run " + name);
        }
    }
}
