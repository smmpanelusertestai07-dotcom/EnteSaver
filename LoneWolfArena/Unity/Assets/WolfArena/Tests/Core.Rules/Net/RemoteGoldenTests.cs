// duelnet lane, tests only: RemotePack and NetSmoother against Goldens/Duel/remote.json (DuelGolden): what the Godot
// game's own remote_fighter.gd and net_smoother.gd gave for the same inputs, compared bit for bit.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;
using static WolfArena.Core.Rules.Tests.DuelGolden;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class RemoteGoldenTests
    {
        [Test]
        public void TheConstantsAreTheGames()
        {
            GDict c = Obj(Load()["constants"]);
            Assert.That(L(c["STATE_SIZE"]), Is.EqualTo(RemotePack.STATE_SIZE));
            Assert.That(L(c["FACING_SENT"]), Is.EqualTo(RemotePack.FACING_SENT));
            Assert.That(L(c["FACING_STEPS"]), Is.EqualTo(RemotePack.FACING_STEPS));
            Assert.That(D(c["SHOT_FACE_S"]), Is.EqualTo(RemotePack.SHOT_FACE_S));
            Assert.That(D(c["RESYNC_S"]), Is.EqualTo(RemotePack.RESYNC_S));
            Assert.That(L(c["HELD_GRACE_MS"]), Is.EqualTo(RemotePack.HELD_GRACE_MS));
            Assert.That(D(c["DELAY_MS"]), Is.EqualTo(NetSmoother.DELAY_MS));
            Assert.That(D(c["EXTRAP_MS"]), Is.EqualTo(NetSmoother.EXTRAP_MS));
            Assert.That(L(c["MAX_SAMPLES"]), Is.EqualTo(NetSmoother.MAX_SAMPLES));
            Assert.That(D(c["RELAX"]), Is.EqualTo(NetSmoother.RELAX));
            Assert.That(D(c["MAX_SPEED"]), Is.EqualTo(NetSmoother.MAX_SPEED));
        }

        [Test]
        public void FacingBitsAreTheGames()
        {
            var bad = new List<string>();
            List<object> rows = List(Load()["facing_bits"]);
            foreach (object r in rows)
            {
                List<object> row = List(r);
                double turn = D(row[0]);
                long got = RemotePack.FacingBits(turn), want = L(row[1]);
                if (got != want)
                    bad.Add("facing_bits(" + Bits(turn) + ") = " + GStr.Num(got) + ", Godot " + GStr.Num(want));
            }
            Assert.That(rows.Count, Is.GreaterThan(150));
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }

        [Test]
        public void FacingFromIsTheGames()
        {
            var bad = new List<string>();
            List<object> rows = List(Load()["facing_from"]);
            foreach (object r in rows)
            {
                List<object> row = List(r);
                long flags = L(row[0]);
                double got = RemotePack.FacingFrom(flags), want = D(row[1]);
                if (System.BitConverter.DoubleToInt64Bits(got) != System.BitConverter.DoubleToInt64Bits(want))
                    bad.Add("facing_from(" + GStr.Num(flags) + ") = " + Bits(got) + ", Godot " + Bits(want));
            }
            Assert.That(rows.Count, Is.GreaterThan(60));
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }

        [Test]
        public void PackIsTheGames()
        {
            var bad = new List<string>();
            var state = new float[RemotePack.STATE_SIZE];
            int seen = 0, player = 0, air = 0, knocked = 0, reviving = 0;
            foreach (object r in List(Load()["pack"]))
            {
                GDict row = Obj(r);
                GDict i = Obj(row["in"]);
                bool knock = B(i["knocked"]);
                long flags = RemotePack.Flags(B(i["sprinting"]), B(i["ads"]), B(i["healing"]), B(i["on_floor"]), knock,
                    B(i["reviving"]), B(i["is_player"]), D(i["body_turn"]));
                RemotePack.Pack(state, V3(i["pos"]), D(i["aim_yaw"]), D(i["aim_pitch"]), (int)L(i["stance"]), flags,
                    (int)L(i["current"]), knock ? D(i["knock_hp"]) : D(i["hp"]), L(i["round"]));
                List<object> want = List(row["out"]);
                Assert.That(want.Count, Is.EqualTo(RemotePack.STATE_SIZE));
                for (int k = 0; k < RemotePack.STATE_SIZE; k++)
                    if (System.BitConverter.SingleToInt32Bits(state[k]) != System.BitConverter.SingleToInt32Bits(F(want[k])))
                        bad.Add("row " + GStr.Num(seen) + " slot " + GStr.Num(k) + ": " + GStr.Num(state[k]) + ", Godot " + GStr.Num(D(want[k])));
                seen++;
                player += B(i["is_player"]) ? 1 : 0;
                air += B(i["on_floor"]) ? 0 : 1;
                knocked += knock ? 1 : 0;
                reviving += B(i["reviving"]) ? 1 : 0;
            }
            Assert.That(seen, Is.GreaterThan(20));
            Assert.That(new[] { player, air, knocked, reviving }, Has.All.GreaterThan(0), "the rows cover the player, the air, a knock and a revive");
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }

        [TestCase("steady")]
        [TestCase("jitter")]
        [TestCase("gap")]
        [TestCase("fast")]
        [TestCase("fall")]
        [TestCase("old")]
        [TestCase("back")]
        [TestCase("trim")]
        [TestCase("wrap")]
        [TestCase("slower")]
        public void TheSmootherDrawsWhatTheGamesDraws(string program)
        {
            var bad = new List<string>();
            var sm = new NetSmoother();
            int op = 0, drawn = 0;
            foreach (object o in List(Obj(Load()["smoother"])[program]))
            {
                List<object> row = List(o);
                if ((string)row[0] == "push")
                {
                    sm.Push(new GVec3(F(row[1]), F(row[2]), F(row[3])), D(row[4]), D(row[5]), D(row[6]), D(row[7]), D(row[8]));
                }
                else
                {
                    bool got = sm.Sample(D(row[1]), out NetPose pose);
                    string at = program + " op " + GStr.Num(op) + " (sample at " + GStr.Num(D(row[1])) + "): ";
                    if (sm.Size != (int)L(row[2]))
                        bad.Add(at + "size " + GStr.Num(sm.Size) + ", Godot " + GStr.Num(L(row[2])));
                    if (sm.Offset() != D(row[3]))
                        bad.Add(at + "offset " + Bits(sm.Offset()) + ", Godot " + Bits(D(row[3])));
                    if (row[4] == null)
                    {
                        if (got)
                            bad.Add(at + "a pose before the first state");
                    }
                    else
                    {
                        drawn++;
                        List<object> want = List(row[4]);
                        var mine = new double[] { pose.Pos.x, pose.Pos.y, pose.Pos.z, pose.Yaw, pose.Pitch, pose.Turn };
                        if (!got)
                            bad.Add(at + "no pose");
                        for (int k = 0; k < 6 && got; k++)
                            if (System.BitConverter.DoubleToInt64Bits(mine[k]) != System.BitConverter.DoubleToInt64Bits(D(want[k])))
                                bad.Add(at + "pose[" + GStr.Num(k) + "] " + Bits(mine[k]) + ", Godot " + Bits(D(want[k])));
                    }
                }
                op++;
            }
            Assert.That(drawn, Is.GreaterThan(20));
            Assert.That(bad, Is.Empty, string.Join("\n", bad.Count > 40 ? bad.GetRange(0, 40) : bad));
        }
    }
}
