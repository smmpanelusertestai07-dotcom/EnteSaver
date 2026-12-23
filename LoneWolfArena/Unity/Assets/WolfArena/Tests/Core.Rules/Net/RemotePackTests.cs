// duelnet lane, tests only: remote_fighter.gd's state (RemotePack) by hand: the facing's bits, the flags, the layout
// and GDScript's int() of a state's float. The Godot game's own numbers: RemoteGoldenTests.
using System;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class RemotePackTests
    {
        const double Step = 2.0 * Math.PI / RemotePack.FACING_STEPS;

        [Test]
        public void EveryFacingStepComesBackAsItWent()
        {
            for (int k = 0; k < RemotePack.FACING_STEPS; k++)
            {
                double turn = GMath.Wrapf(Step * k, -Math.PI, Math.PI);
                long bits = RemotePack.FacingBits(turn);
                Assert.That(bits & RemotePack.FACING_SENT, Is.EqualTo(RemotePack.FACING_SENT), "FACING_SENT is set");
                Assert.That(bits & 63, Is.EqualTo(0L), "the facing leaves the low bits (an older build reads only those)");
                Assert.That(RemotePack.FacingFrom(bits), Is.EqualTo(turn).Within(1e-12), "step " + GStr.Num(k));
            }
        }

        [Test]
        public void AFacingIsTheNearestStepAndHalfARoundIsThePositiveHalf()
        {
            Assert.That(RemotePack.FacingBits(0.0), Is.EqualTo(64L));
            Assert.That(RemotePack.FacingBits(Step * 0.49), Is.EqualTo(64L));
            Assert.That(RemotePack.FacingBits(Step * 0.51), Is.EqualTo(64L | (1L << 7)));
            Assert.That(RemotePack.FacingBits(-Step), Is.EqualTo(64L | (1023L << 7)), "a negative turn goes round");
            // wrapf(PI, -PI, PI) is -PI: step -512, posmod 512, and back as -PI
            Assert.That(RemotePack.FacingBits(Math.PI), Is.EqualTo(64L | (512L << 7)));
            Assert.That(RemotePack.FacingFrom(64L | (512L << 7)), Is.EqualTo(-Math.PI));
            Assert.That(RemotePack.FacingBits(4.0 * Math.PI + Step * 3), Is.EqualTo(64L | (3L << 7)), "whole turns drop out");
        }

        [Test]
        public void WithoutFacingSentTheBodyFacesTheAim()
        {
            Assert.That(RemotePack.FacingFrom(0), Is.EqualTo(0.0));
            Assert.That(RemotePack.FacingFrom(15 | (300L << 7)), Is.EqualTo(0.0), "the bits above are not read without FACING_SENT");
            Assert.That(RemotePack.FacingFrom(64 | 15 | (300L << 7)), Is.EqualTo(RemotePack.FacingFrom(64 | (300L << 7))),
                "the low flags do not move the facing");
        }

        [Test]
        public void TheFlagsAreTheGames()
        {
            Assert.That(RemotePack.Flags(true, false, false, false, false, false, false, 0.0), Is.EqualTo(1L));
            Assert.That(RemotePack.Flags(false, true, false, false, false, false, false, 0.0), Is.EqualTo(2L));
            Assert.That(RemotePack.Flags(false, false, true, false, false, false, false, 0.0), Is.EqualTo(4L));
            Assert.That(RemotePack.Flags(false, false, false, true, false, false, false, 0.0), Is.EqualTo(8L));
            Assert.That(RemotePack.Flags(false, false, false, false, true, false, false, 0.0), Is.EqualTo(16L));
            Assert.That(RemotePack.Flags(false, false, false, false, false, true, false, 0.0), Is.EqualTo(32L));
            Assert.That(RemotePack.Flags(false, false, false, false, false, false, false, 1.0), Is.EqualTo(0L),
                "a bot's state never carries a facing (its body faces the aim)");
            Assert.That(RemotePack.Flags(true, true, false, true, false, false, true, 1.0),
                Is.EqualTo(1L | 2L | 8L | RemotePack.FacingBits(1.0)));
        }

        [Test]
        public void PackWritesTheSlotsInTheirOrderAsFloat32()
        {
            var s = new float[RemotePack.STATE_SIZE];
            RemotePack.Pack(s, new GVec3(1.5f, -2.25f, 3.125f), 0.1, -0.2, 2, 64 | 8, 1, 123.456, 3);
            Assert.That(s, Is.EqualTo(new[] { 1.5f, -2.25f, 3.125f, 0.1f, -0.2f, 2f, 72f, 1f, 123.456f, 3f }));
            Assert.That(RemotePack.FLAGS, Is.EqualTo(6));
            Assert.That(RemotePack.ROUND, Is.EqualTo(RemotePack.STATE_SIZE - 1), "the round is the last slot (arena.gd reads s[s.size() - 1])");
            Assert.Throws<ArgumentException>(() => RemotePack.Pack(new float[9], GVec3.ZERO, 0, 0, 0, 0, 0, 0, 1));
            Assert.Throws<ArgumentNullException>(() => RemotePack.Pack(null, GVec3.ZERO, 0, 0, 0, 0, 0, 0, 1));
        }

        [Test]
        public void TheLargestFacingIsAWholeNumberAFloatHolds()
        {
            long most = RemotePack.Flags(true, true, true, true, true, true, true, -Step);
            Assert.That((long)(float)most, Is.EqualTo(most));
            Assert.That(RemotePack.Int((float)most), Is.EqualTo(most));
        }

        [Test]
        public void IntOfAStateFloatIsGodotsCast()
        {
            Assert.That(RemotePack.Int(2.9f), Is.EqualTo(2L));
            Assert.That(RemotePack.Int(-2.9f), Is.EqualTo(-2L), "toward zero");
            Assert.That(RemotePack.Int(float.NaN), Is.EqualTo(long.MinValue));
            Assert.That(RemotePack.Int(float.PositiveInfinity), Is.EqualTo(long.MinValue));
            Assert.That(RemotePack.Int(float.NegativeInfinity), Is.EqualTo(long.MinValue));
            Assert.That(RemotePack.Int(1e19f), Is.EqualTo(long.MinValue), "past the 64-bit range");
        }
    }
}
