// The qa lane (STEP 3): what the thumb model (ThumbCore, tests/thumb.gd pin 0f78631) does with a press, on FakeThumb
// (a record of its calls): the families' timing, the sniper's scope, the timed kills, the flick sized as it starts, the
// drag on the look area, the gestures played exactly, a lost target, and its numbers (Mj, strokes, head_drag, Fire
// Button Drag). ThumbGoldenTests checks the same code against Godot's numbers to the bit. Engine-free: dotnet runs them
// (Dotnet/WolfArena.Tour.Tests, also under de-DE), Unity too (WolfArena.Tour.Tests).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class ThumbCoreTests
    {
        const double VH = 1280.0;

        static FakeThumb Auto(ulong seed) => new FakeThumb(new Pcg32(seed), VH);

        static FakeThumb Sniper(ulong seed, bool holdToScope = true) =>
            new FakeThumb(new Pcg32(seed), VH).WithGun(false, 1.4, "sniper", holdToScope);

        static int Play(FakeThumb thumb, ThumbPress press, int most = 2000)
        {
            thumb.Start(press);
            int ticks = 0;
            while (ticks < most && thumb.Step())
                ticks++;
            return ticks;
        }

        [Test]
        public void ATapHoldsFireTwoToFiveTicksThenLetsGo()
        {
            for (ulong seed = 1; seed <= 40; seed++)
            {
                FakeThumb thumb = Auto(seed);
                ThumbPress tap = thumb.Make("tap");
                Assert.That(tap.Fires.Count, Is.EqualTo(1));
                Assert.That(tap.Fires[0][0], Is.EqualTo(0));
                Assert.That(tap.Fires[0][1], Is.InRange(2, 5));
                Assert.That(tap.Strokes, Is.Empty);
                Assert.That(tap.Len, Is.EqualTo(tap.Fires[0][1] + 1));
                Assert.That(Play(thumb, tap), Is.EqualTo(tap.Len), "one step a tick until the press is over");
                Assert.That(thumb.Calls.First(), Is.EqualTo("F1"));
                Assert.That(thumb.Calls.Count(c => c == "F0"), Is.EqualTo(1), "FIRE goes up once");
                Assert.That(thumb.Calls, Has.None.EqualTo("B"), "no finger on the look area");
                Assert.That(thumb.FireHeld, Is.False);
            }
        }

        [Test]
        public void TheFamiliesHoldFireAsLongAsPlayersDo()
        {
            for (ulong seed = 1; seed <= 30; seed++)
            {
                long burst = Auto(seed).Make("burst").Fires[0][1];
                Assert.That(burst, Is.InRange(12, 36), "a burst: 0.2-0.6 s");
                long spray = Auto(seed).Make("spray").Fires[0][1];
                Assert.That(spray, Is.InRange(72, 150), "a spray: 1.2-2.5 s");
                ThumbPress through = Auto(seed).Make("through");
                Assert.That(through.Strokes.Single().OnFire, Is.True);
                Assert.That(through.Size, Is.InRange(0.04, 0.45));
                ThumbPress sloppy = Auto(seed).Make("sloppy");
                Assert.That(sloppy.Size, Is.InRange(0.05, 0.4));
                Assert.That(sloppy.Strokes.Single().Start, Is.InRange(0, 24));
            }
        }

        [Test]
        public void ADragBeforeFireGoesOnTheLookArea()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                FakeThumb thumb = Auto(seed);
                ThumbPress press = thumb.Make("drag_fire");
                ThumbStroke st = press.Strokes.Single();
                Assert.That(st.OnFire, Is.False);
                Play(thumb, press);
                Assert.That(thumb.Calls, Has.Some.EqualTo("B"), "look_begin as the finger lands");
                Assert.That(thumb.Calls, Has.Some.EqualTo("E"), "look_end as it lifts");
                Assert.That(thumb.Calls, Has.Some.StartsWith("L0:"), "moves from the look area");
                Assert.That(thumb.Calls.IndexOf("B"), Is.LessThan(thumb.Calls.IndexOf("E")));
                Assert.That(thumb.AreaHeld, Is.False);
            }
        }

        [Test]
        public void ASniperThatScopesOnFireSettlesThenShootsOnce()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                ThumbPress tap = Sniper(seed).Make("tap");
                Assert.That(tap.Fires.Single()[1] - tap.Fires.Single()[0], Is.InRange(16, 24), "FIRE held while the scope comes in");
                ThumbPress through = Sniper(seed).Make("through");
                long start = through.Strokes.Single().Start;
                Assert.That(start, Is.GreaterThanOrEqualTo(16), "the drag waits for the scope");
                Assert.That(through.Fires.Single()[1], Is.GreaterThan(start + through.Strokes.Single().Moves.Count),
                    "FIRE goes up after the drag: the one shot");
                ThumbPress plain = Sniper(seed, false).Make("tap");
                Assert.That(plain.Fires.Single()[1], Is.InRange(2, 5), "without hold fire to scope a sniper taps as any gun");
            }
        }

        [Test]
        public void ATimedKillLastsKillSecondsAndASnipersPressesAgain()
        {
            ThumbPress hold = Auto(3).Make("hold");
            long end = GMath.Roundi(ThumbCore.KILL_S * 60.0);
            Assert.That(hold.Len, Is.EqualTo(end + 1));
            Assert.That(hold.Fires.Single(), Is.EqualTo(new[] { 0L, end }), "FIRE held to the end");
            ThumbPress sniper = Sniper(3).Make("hold");
            Assert.That(sniper.Len, Is.EqualTo(end + 1));
            Assert.That(sniper.Fires.Count, Is.GreaterThan(3), "a scoped kill presses again and again");
            for (int i = 1; i < sniper.Fires.Count; i++)
                Assert.That(sniper.Fires[i][0], Is.GreaterThanOrEqualTo(sniper.Fires[i - 1][1] + GMath.Roundi(1.4 * 60.0) + 6));
        }

        [Test]
        public void AFlickIsSizedForTheHeadAsItStarts()
        {
            FakeThumb thumb = Auto(5);
            thumb.Assist = true;
            ThumbPress flick = thumb.Make("flick");
            ThumbStroke st = flick.Strokes.Single();
            Assert.That(st.Flick, Is.True);
            Assert.That(st.Moves, Is.Empty, "made when it starts");
            Assert.That(flick.Size, Is.EqualTo(0.0));
            Assert.That(flick.Text(), Does.Contain(", true, [], "), "an unmade flick: an untyped []");
            Play(thumb, flick);
            Assert.That(st.Moves.Count, Is.EqualTo(st.Ticks));
            Assert.That(flick.Size, Is.EqualTo(thumb.HeadDrag() * st.Factor).Within(1e-12));
            Assert.That(flick.Text(), Does.Contain("Array[Vector2]("));
        }

        [Test]
        public void HeadDragIsTheAssistsShareOrTheLooksResponse()
        {
            FakeThumb thumb = Auto(1);
            thumb.Assist = true;
            thumb.Strength = 0.9;
            Assert.That(thumb.HeadDrag(), Is.EqualTo((0.075 + 0.5 * 0.18) * 0.9).Within(1e-12));
            thumb.Strength = 1.7;
            Assert.That(thumb.HeadDrag(), Is.EqualTo(0.075 + 0.5 * 0.18).Within(1e-12), "the strength clamped to 1");
            thumb.Assist = false;
            double plain = thumb.HeadDrag();
            double want = GMath.RadToDeg(Math.Atan2(1.62f - 1.6, 12.0) - Math.Atan2(1.3f - 1.6, 12.0));
            Assert.That(FakeThumb.Travel(plain) * thumb.DegPerPx() * ThumbCore.LOOK_PITCH * VH, Is.EqualTo(want).Within(1e-6),
                "the drag whose look turns from the chest to the head");
            thumb.Sens = 50.0;
            Assert.That(thumb.HeadDrag(), Is.GreaterThan(plain), "half the Fire Button Drag: a longer drag");
        }

        [Test]
        public void FireButtonDragScalesTheLook()
        {
            FakeThumb thumb = Auto(1);
            thumb.DegPerPxValue = 0.2;
            Assert.That(thumb.DegPerPx(), Is.EqualTo(0.2).Within(1e-15));
            thumb.Sens = 50.0;
            Assert.That(thumb.DegPerPx(), Is.EqualTo(0.1).Within(1e-15));
            thumb.Sens = 0.0;
            Assert.That(thumb.DegPerPx(), Is.EqualTo(0.002).Within(1e-15), "at least 1 %");
        }

        [Test]
        public void AGestureIsPlayedExactly()
        {
            ThumbPress g2 = ThumbCore.GesturePress("g2");
            Assert.That(g2.Plain, Is.True);
            Assert.That(g2.Fires.Single(), Is.EqualTo(new[] { 0L, 9L }), "0.15 s");
            Assert.That(g2.Strokes.Single().Moves.Distinct().Count(), Is.EqualTo(1), "an even speed all the way");
            FakeThumb thumb = Auto(1);
            Play(thumb, g2);
            List<string> looks = thumb.Calls.Where(c => c.StartsWith("L1:", StringComparison.Ordinal)).ToList();
            Assert.That(looks.Count, Is.EqualTo(9));
            Assert.That(looks.Distinct().Count(), Is.EqualTo(1), "no tremor, no tracking");
            Assert.That(ThumbCore.GesturePress("g1").Strokes, Is.Empty, "a tap: no stroke");
            Assert.That(ThumbCore.GesturePress("g4").Fires.Single()[1], Is.EqualTo(90), "a hold: 1.5 s");
            Assert.That(ThumbCore.Gesture("g7"), Is.Null);
            Assert.Throws<ArgumentException>(() => ThumbCore.GesturePress("g7"));
        }

        [Test]
        public void ALostTargetEndsThePressAndFireGoesUp()
        {
            FakeThumb thumb = Auto(2);
            ThumbPress spray = thumb.Make("spray");
            thumb.Start(spray);
            for (int i = 0; i < 10; i++)
                Assert.That(thumb.Step(), Is.True);
            Assert.That(thumb.FireHeld, Is.True);
            thumb.HasTarget = false;
            Assert.That(thumb.Step(), Is.False);
            Assert.That(thumb.Calls.Last(), Is.EqualTo("F0"));
            Assert.That(thumb.FireHeld, Is.False);
        }

        [Test]
        public void MovesEaseInAndOutAndLandOnWholePhonePixels()
        {
            Assert.That(ThumbCore.Mj(0.0), Is.EqualTo(0.0));
            Assert.That(ThumbCore.Mj(1.0), Is.EqualTo(1.0));
            Assert.That(ThumbCore.Mj(0.5), Is.EqualTo(0.5).Within(1e-12));
            Assert.That(ThumbCore.Mj(-1.0), Is.EqualTo(0.0), "clamped");
            FakeThumb thumb = Auto(9);
            List<GVec2> moves = thumb.Stroke(0.3, 0.0, 10);
            Assert.That(moves.Count, Is.EqualTo(10));
            double y = moves.Sum(m => (double)m.y);
            double x = moves.Sum(m => (double)m.x);
            Assert.That(y, Is.EqualTo(0.3).Within(1e-5), "straight up, the whole size");
            Assert.That(x, Is.EqualTo(0.0).Within(1e-5), "the bow comes back");
            Assert.That(moves[4].y, Is.GreaterThan(moves[0].y), "slow, fast, slow");
            Assert.That(moves[4].y, Is.GreaterThan(moves[9].y));
            // a drag on FIRE moves the view in whole pixels of a PHONE_PX high phone
            FakeThumb player = Auto(9);
            Play(player, player.Make("through"));
            double grid = ThumbCore.PHONE_PX / VH;
            foreach (string call in player.Calls.Where(c => c.StartsWith("L1:", StringComparison.Ordinal)))
            {
                string[] parts = call.Split(':');
                double px = FakeThumb.FromBits(parts[2]) * grid;
                Assert.That(Math.Abs(px - Math.Round(px)), Is.LessThan(1e-3), call);
            }
        }

        [Test]
        public void TurningToAPointBeginsALookStrokeAndStopLiftsIt()
        {
            FakeThumb thumb = Auto(4);
            thumb.Reset();
            double left = thumb.TurnTo(new GVec3(3f, 1.6f, -10f));
            Assert.That(left, Is.GreaterThan(10.0), "degrees off the point");
            Assert.That(thumb.Calls.First(), Is.EqualTo("B"));
            Assert.That(thumb.AreaHeld, Is.True);
            for (int i = 0; i < 20; i++)
                thumb.TurnTo(new GVec3(3f, 1.6f, -10f));
            Assert.That(thumb.Calls, Has.Some.StartsWith("L0:"), "the look area's finger moves");
            thumb.Stop();
            Assert.That(thumb.Calls.Last(), Is.EqualTo("E"));
            Assert.That(thumb.AreaHeld, Is.False);
        }

        // the game's own look in short: nothing over the first bit, then an even rate up and down, a rising one sideways
        static double Axis(bool upDown, double d)
        {
            double far = Math.Max(Math.Abs(d) - 0.02, 0.0);
            return Math.Sign(d) * (upDown ? 0.5 * far : 0.6 * far + 1.5 * far * far);
        }

        [Test]
        public void WithEachAxisAloneTheDragsAreSizedByItAndTheViewStillComesToThePoint()
        {
            FakeThumb thumb = Auto(4);
            thumb.Axes = Axis;
            thumb.Still = 0.02;
            thumb.Assist = true;
            Assert.That(thumb.HeadDrag(), Is.EqualTo((0.075 + 0.5 * 0.18) * 0.9 + 0.02).Within(1e-12), "the still first bit more");
            thumb.Assist = false;
            double want = GMath.RadToDeg(Math.Atan2(1.62f - 1.6, 12.0) - Math.Atan2(1.3f - 1.6, 12.0));
            Assert.That(Axis(true, thumb.HeadDrag()) * thumb.DegPerPx() * VH, Is.EqualTo(want).Within(1e-6));

            // the finger's moves turn the camera as the game would
            thumb.Reset();
            double x = 0.0, y = 0.0, left = 0.0;
            int told = 0;
            for (int tick = 0; tick < 150; tick++)
            {
                left = thumb.TurnTo(new GVec3(5f, 3.5f, -10f));
                for (; told < thumb.Calls.Count; told++)
                {
                    string[] parts = thumb.Calls[told].Split(':');
                    if (parts[0] != "L0")
                        continue;
                    x += FakeThumb.FromBits(parts[1]) / VH;
                    y += FakeThumb.FromBits(parts[2]) / VH;
                }
                double yaw = GMath.DegToRad(Axis(false, x) * VH * thumb.DegPerPx()), pitch = GMath.DegToRad(-Axis(true, y) * VH * thumb.DegPerPx());
                double cy = Math.Cos(yaw), sy = Math.Sin(yaw), cp = Math.Cos(pitch), sp = Math.Sin(pitch);
                thumb.BasisX = new GVec3((float)cy, 0f, (float)sy);
                thumb.BasisY = new GVec3((float)(-sy * sp), (float)cp, (float)(cy * sp));
                thumb.BasisZ = new GVec3((float)(-sy * cp), (float)-sp, (float)(cy * cp));
            }
            Assert.That(left, Is.LessThan(2.0), "degrees off the point");
        }
    }
}
