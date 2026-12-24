// Tests only: Assets/WolfArena/Tests/Net.Protocol/Match/PlayerRecoilGoldenTests.cs. THE TRAINING GROUND'S KICK IS THE MATCH'S
// (Core.Rules/Combat/PlayerRecoil.cs): Goldens/Match/recoil_vectors.json (recoil_vectors.mjs, from the match server's own room)
// has a phone's input ticks and every YOUR STATE while it fired a GROZA, an M1917, a shotgun and a sniper from the hip and through
// the sight, standing, crouched and lying. The same shots through the training ground's own weapon and recoil, tick by tick from
// the first to the last without ever being put right, must climb and settle as the room says, to YOUR STATE's hundredth of a
// degree; the kick to the side, the room's random number, settles as the room's does. (MatchRecoilGoldenTests: the same file
// against what the phone predicts in a match.)
// [Category("Golden")]: it reads the goldens.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Net.Protocol.Match;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public sealed class PlayerRecoilGoldenTests
    {
        const double Dt = 1 / 60.0;
        const double Told = 0.005 + 1e-9;       // degrees: YOUR STATE's rounding, and float noise

        [TestCase("groza")]
        [TestCase("m1917")]
        [TestCase("sg")]
        [TestCase("sniper")]
        public void TheTrainingGroundsGunKicksAsTheMatchs(string gun)
        {
            Feel.All(false);
            Dictionary<string, object> root = MatchVectors.Obj(MatchVectors.Load("recoil_vectors.json")), run = null;
            foreach (object r in MatchVectors.Arr(root["runs"]))
                if ((string)MatchVectors.Obj(r)["gun"] == gun) run = MatchVectors.Obj(r);
            Assert.That(run, Is.Not.Null, "no run " + gun);
            // a snapshot: [tick, phase, ack_seq, queue, YOUR STATE's wire fields in me_fields' order]
            var at = new Dictionary<string, int>(StringComparer.Ordinal);
            List<object> names = MatchVectors.Arr(root["me_fields"]);
            for (int i = 0; i < names.Count; i++) at[(string)names[i]] = 4 + i;
            uint first = (uint)MatchVectors.L(run["first_seq"]);
            List<object> ticks = MatchVectors.Arr(run["ticks"]), snapshots = MatchVectors.Arr(run["snapshots"]);

            var kit = new WeaponState[3];
            var recoil = new PlayerRecoil();
            var side = new PlayerRecoil();                  // (the sideways part alone, taken from the room's after each shot)
            var rng = new Pcg32(1);
            double aim = 0, kept = 0, worst = 0, worstSide = 0, most = 0;
            long tick = -1, ack = -1;
            int shots = 0, judged = 0, sideways = 0, stances = 0, sights = 0;
            var wrong = new List<string>();
            foreach (object o in snapshots)
            {
                List<object> s = MatchVectors.Arr(o);
                long L(string field) => MatchVectors.L(s[at[field]]);
                if (MatchVectors.L(s[1]) != (long)MatchPhase.Fight) { ack = -1; continue; }
                long nowTick = MatchVectors.L(s[0]), nowAck = MatchVectors.L(s[2]);
                double up = L("recoilPitch") / 100.0, across = L("recoilYaw") / 100.0;
                if (ack < 0)
                {
                    // the fight begins, and nothing was fired before the first snapshot's own tick
                    Assert.That(nowAck, Is.EqualTo(first), "the first snapshot of the fight");
                    kit[(int)MatchKit.Gun] = new WeaponState(MatchProtocol.WeaponIds[(int)L("gun")]);
                    kit[(int)MatchKit.Fists] = new WeaponState("fists");
                    kit[(int)MatchKit.Side] = new WeaponState(Weapons.SIDEARM);
                    tick = nowTick - 1;
                    ack = nowAck - 1;
                }
                Assert.That(nowTick - tick, Is.EqualTo(nowAck - ack), "the room stepped an input a tick, to " + nowTick);
                uint sinceShot = (uint)L("sinceShot");
                long firedAt = sinceShot == MatchProtocol.Ms16Max ? -1 : nowAck - (long)Math.Round(sinceShot * 0.06);
                bool shot = false;
                for (long seq = ack + 1; seq <= nowAck; seq++)
                {
                    List<object> input = MatchVectors.Arr(ticks[(int)(seq - first)]);
                    WeaponState w = kit[(int)MatchVectors.L(input[5])];
                    if (seq == firedAt)
                    {
                        bool ads = (MatchVectors.L(input[4]) & MatchButtons.Ads) != 0;
                        var stance = (MotionStance)MatchVectors.L(input[6]);
                        w.OnFire();
                        double was = aim, before = recoil.Pitch;
                        recoil.Apply(w, ads, stance, rng, false, double.NaN, ref aim);
                        kept = Math.Max(kept, Math.Abs((aim - was) - GMath.DegToRad((recoil.Pitch - before) / 4)));
                        aim = 0;
                        shot = true;
                        shots++;
                        stances |= 1 << (int)stance;
                        if (ads) sights++;
                    }
                    w.Tick(Dt);
                    recoil.Ease(w.SinceShot, Dt);
                    side.Ease(w.SinceShot, Dt);
                }
                tick = nowTick;
                ack = nowAck;
                judged++;
                most = Math.Max(most, up);
                double off = Math.Abs(recoil.Pitch - up);
                worst = Math.Max(worst, off);
                if (off > Told && wrong.Count < 6)
                    wrong.Add(string.Format(CultureInfo.InvariantCulture, "tick {0}: {1:0.00000}, the room {2:0.00}{3}", tick, recoil.Pitch, up,
                        shot ? " (a shot)" : ""));
                if (!shot)
                {
                    sideways++;
                    worstSide = Math.Max(worstSide, Math.Abs(side.Yaw - across));
                }
                side.Yaw = across;
            }
            string all = string.Format(CultureInfo.InvariantCulture, "{0}: {1} snapshots, {2} shots ({3} through the sight), up to {4:0.00} degrees; "
                + "at most {5:0.00000} off, to the side {6:0.00000} in {7} without a shot, the aim's own part {8:0.0E+00}", gun, judged, shots, sights,
                most, worst, worstSide, sideways, kept);
            TestContext.WriteLine(all);
            Assert.That(wrong, Is.Empty, all);
            Assert.That(judged, Is.GreaterThan(300), all);
            Assert.That(shots, Is.GreaterThan(20), all);
            Assert.That(sights, Is.GreaterThan(0), all);
            Assert.That(stances, Is.EqualTo(7), "standing, crouched and lying");
            Assert.That(most, Is.GreaterThan(0.5), all);
            Assert.That(worstSide, Is.LessThan(2 * Told), all);          // (rounded on both ends)
            Assert.That(kept, Is.LessThan(1e-12), "a quarter of the climb's part goes into the aim: a fifth of the kick, the climb four");
        }
    }
}
