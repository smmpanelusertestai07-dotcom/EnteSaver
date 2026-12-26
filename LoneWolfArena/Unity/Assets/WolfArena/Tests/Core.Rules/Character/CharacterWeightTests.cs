// The weight of a man who moves (CharacterWeight; not in the Godot game: Tools/ported_from/body.txt): how he leans into a
// run, a start, a stop, a change of side and a curve, which way his hips go, that nothing of it jumps, and that it takes
// him to where he can be hit, never away from it.
using System;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using W = WolfArena.Core.Rules.Character.CharacterWeight;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class CharacterWeightTests
    {
        const double Dt = 1.0 / 60.0;
        const double Degree = Math.PI / 180.0;

        // the bounds of a start and of a curve were found at a run of 4.6 m/s; what leans him goes with his speed
        static readonly double Pace = FighterMotion.RUN_SPEED / 4.6;

        /// A fighter on the floor who speeds up and slows down as the game's do (38 m/s2 toward what is wanted).
        sealed class Man
        {
            public readonly W W = new W();
            public double E, N, WantE, WantN, Yaw, TurnRate, Crouch, Prone, Raised, Sprint;
            public bool OnFloor = true;
            public Action After;

            public GVec2 Own()
            {
                double sin = Math.Sin(Yaw), cos = Math.Cos(Yaw);
                return new GVec2((float)(E * cos + N * sin), (float)(N * cos - E * sin));
            }

            /// Wants to run that way in his own frame (m/s: to his right, ahead).
            public void Run(double right, double ahead)
            {
                double sin = Math.Sin(Yaw), cos = Math.Cos(Yaw);
                WantE = right * cos - ahead * sin;
                WantN = right * sin + ahead * cos;
            }

            public void Tick(double seconds)
            {
                for (int i = (int)Math.Round(seconds / Dt); i > 0; i--)
                {
                    double de = WantE - E, dn = WantN - N, d = Math.Sqrt(de * de + dn * dn), most = 38.0 * Dt;
                    double k = d <= most ? 1.0 : most / d;
                    E += de * k;
                    N += dn * k;
                    W.Step(Own(), Yaw, OnFloor, Crouch, Prone, Raised, Sprint, Dt, Raised);
                    Yaw += TurnRate * Dt;
                    After?.Invoke();
                }
            }
        }

        [Test]
        public void ARunLeansHimForwardFromTheHipsAndTheMoreTheFasterHeGoes()
        {
            var m = new Man();
            m.Tick(0.5);
            Assert.That(m.W.LeanForward, Is.EqualTo(0.0), "standing: the clip's own pose");
            Assert.That(m.W.HipsYaw, Is.EqualTo(0.0));
            m.Run(0.0, 1.85);
            m.Tick(1.5);
            double walk = 1.85 / FighterMotion.RUN_SPEED;
            Assert.That(m.W.LeanForward, Is.EqualTo(W.RUN_LEAN * walk * (0.6 + 0.4 * walk)).Within(1e-3), "a walk: less than its speed's share");
            m.Run(0.0, FighterMotion.RUN_SPEED);
            m.Tick(1.5);
            Assert.That(m.W.LeanForward, Is.EqualTo(W.RUN_LEAN).Within(1e-3));
            Assert.That(m.W.LeanForward / Degree, Is.InRange(5.0, 10.0), "degrees over what the clip leans");
            Assert.That(m.W.LeanRight, Is.EqualTo(0.0).Within(1e-9), "straight ahead: to no side");
            Assert.That(m.W.TiltForward, Is.EqualTo(0.0).Within(1e-3), "a steady run pushes nowhere");
            Assert.That(m.W.TiltRight, Is.EqualTo(0.0).Within(1e-9));
            m.Raised = 1.0;
            m.Tick(1.0);
            Assert.That(m.W.LeanForward, Is.EqualTo(W.RUN_LEAN * W.AIM_LEAN).Within(1e-3), "upright behind a gun at the shoulder");
        }

        [Test]
        public void AStartLeansHimForwardAStopBackAndBothAreOverInHalfASecond()
        {
            var m = new Man();
            double most = 0.0, least = 0.0, low = 0.0;
            int at = 0, i = 0;
            m.After = () =>
            {
                i++;
                if (m.W.TiltForward > most)
                {
                    most = m.W.TiltForward;
                    at = i;
                }
                least = Math.Min(least, m.W.TiltForward);
                low = Math.Min(low, m.W.Rise);
            };
            m.Run(0.0, FighterMotion.RUN_SPEED);
            m.Tick(0.5);
            Assert.That(most / Degree, Is.InRange(4.0, 8.03), "into the start, at most 8 degrees");
            Assert.That(at * Dt, Is.InRange(0.08, 0.25), "seconds to the most of it");
            Assert.That(low, Is.LessThan(-0.005 * Pace), "the hips give a little");
            m.Tick(0.3);
            Assert.That(m.W.TiltForward / Degree, Is.EqualTo(0.0).Within(0.6), "over");
            most = least = 0.0;
            m.Run(0.0, 0.0);
            m.Tick(0.5);
            Assert.That(least / Degree, Is.InRange(-6.1, -3.0), "back when he stops, less far");
            Assert.That(most / Degree, Is.LessThan(0.7));
            m.Tick(0.5);
            Assert.That(m.W.TiltForward, Is.EqualTo(0.0).Within(1e-3));
            Assert.That(m.W.LeanForward, Is.EqualTo(0.0).Within(1e-3), "upright again");
        }

        // how far he throws himself into a start: the most of it (degrees) and when (s), what is left of it at 0.35 s, how low his
        // hips go (m)
        static (double Most, double At, double Left, double Low) Starts(Man m, double right, double ahead, double seconds = 0.5)
        {
            double most = 0.0, at = 0.0, left = 0.0, low = 0.0;
            int i = 0;
            m.After = () =>
            {
                i++;
                if (m.W.Dive / Degree > most)
                {
                    most = m.W.Dive / Degree;
                    at = i * Dt;
                }
                if (i == 21)
                    left = m.W.Dive / Degree;
                low = Math.Min(low, m.W.Rise + m.W.Low);
            };
            m.Run(right, ahead);
            m.Tick(seconds);
            m.After = null;
            return (most, at, left, low);
        }

        [Test]
        public void OutOfAStandHeThrowsHimselfIntoTheRunAndIsUpAgainAtOnce()
        {
            var m = new Man();
            m.Tick(0.5);
            Assert.That(m.W.Dive, Is.EqualTo(0.0));
            (double most, double at, double left, double low) = Starts(m, 0.0, FighterMotion.RUN_SPEED);
            Assert.That(most, Is.InRange(14.0, 16.0), "degrees the trunk dives besides (0.26 rad)");
            Assert.That(at, Is.InRange(0.12, 0.17), "s from the stick to the most of it");
            Assert.That(left, Is.LessThan(1.5), "0.35 s after it he is up");
            Assert.That(m.W.Dive / Degree, Is.EqualTo(0.0).Within(0.1), "and nothing of it is left at half a second");

            // no start of its own after a stop as short as this, and the hips are 4 cm higher without it
            m.Run(0.0, 0.0);
            m.Tick(0.3);
            (double again, _, _, double high) = Starts(m, 0.0, FighterMotion.RUN_SPEED);
            Assert.That(again, Is.EqualTo(0.0).Within(0.01), "a stop of two tenths of a second");
            Assert.That(high - low, Is.GreaterThan(0.03), "the hips go down with it");

            // a sprint as a run; a walk has hardly any of it
            m = new Man();
            m.Tick(0.5);
            Assert.That(Starts(m, 0.0, FighterMotion.SPRINT_SPEED).Most, Is.InRange(14.0, 16.0), "a sprint");
            m = new Man();
            m.Tick(0.5);
            Assert.That(Starts(m, 0.0, FighterMotion.WALK_SPEED).Most, Is.LessThan(4.0), "a walk");
        }

        [Test]
        public void HeThrowsHimselfIntoNothingButARunAheadWithTheGunLow()
        {
            double Start(Action<Man> how, double right, double ahead)
            {
                var m = new Man();
                how(m);
                m.Tick(0.5);
                return Starts(m, right, ahead).Most;
            }

            double run = FighterMotion.RUN_SPEED;
            Assert.That(Start(m => { }, run, 0.0), Is.EqualTo(0.0), "to the side");
            Assert.That(Start(m => { }, 0.0, -run), Is.EqualTo(0.0), "backing off");
            Assert.That(Start(m => m.Raised = 1.0, 0.0, run), Is.EqualTo(0.0), "the gun at the shoulder");
            Assert.That(Start(m => m.Crouch = 1.0, 0.0, FighterMotion.CROUCH_SPEED), Is.EqualTo(0.0), "in a crouch");
            Assert.That(Start(m => m.OnFloor = false, 0.0, run), Is.EqualTo(0.0), "off the floor");
        }

        [Test]
        public void AShotAJumpOrACrouchEndsItAtOnce([Values("shot", "jump", "crouch")] string how)
        {
            var m = new Man();
            m.Tick(0.5);
            m.Run(0.0, FighterMotion.RUN_SPEED);
            m.Tick(8.0 / 60.0);
            double most = m.W.Dive;
            Assert.That(most / Degree, Is.GreaterThan(10.0));
            m.OnFloor = how != "jump";
            for (int i = 0; i < 5; i++)
            {
                // (the gun comes up in a tenth of a second, a crouch in a seventh)
                m.Raised = how == "shot" ? Math.Min(m.Raised + 1.0 / 6.0, 1.0) : 0.0;
                m.Crouch = how == "crouch" ? Math.Min(m.Crouch + 7.0 / 60.0, 1.0) : 0.0;
                m.Tick(Dt);
            }
            Assert.That(m.W.Dive, Is.LessThan(most * 0.12), "0.08 s after it");
            m.Raised = m.Crouch = 0.0;
            m.OnFloor = true;
            Assert.That(Starts(m, 0.0, FighterMotion.RUN_SPEED).Most, Is.LessThan(2.0), "and it does not come back in this run");
        }

        // one whole cycle of his legs in 360 pictures, each of them handed over with where in the cycle it is
        static void Cycle(Man m, double run, double sprint, Action<double> after)
        {
            for (int i = 0; i < 360; i++)
            {
                m.W.Swing(run, i / 360.0, sprint, i / 360.0);
                after(i / 360.0);
            }
        }

        [TestCase(1.0, 0.0, W.SWING_CHEST)]
        [TestCase(0.0, 1.0, W.SWING_SPRINT)]
        [TestCase(0.5, 0.5, (W.SWING_CHEST + W.SWING_SPRINT) * 0.5)]
        public void EveryStrideSwingsHisTrunkForwardTwiceAndHisChestAgainstTheLeadingLeg(double run, double sprint, double chest)
        {
            var m = new Man();
            m.Run(0.0, FighterMotion.RUN_SPEED);
            m.Tick(1.0);
            double lean = m.W.LeanForward, most = 0.0, least = 0.0, sum = 0.0, right = 0.0, left = 0.0, turns = 0.0, mostAt = 0.0, rightAt = 0.0;
            Cycle(m, run, sprint, at =>
            {
                if (m.W.SwingLean > most + 1e-12)
                {
                    most = m.W.SwingLean;
                    mostAt = at;
                }
                if (m.W.SwingChest > right + 1e-12)
                {
                    right = m.W.SwingChest;
                    rightAt = at;
                }
                least = Math.Min(least, m.W.SwingLean);
                left = Math.Min(left, m.W.SwingChest);
                sum += m.W.SwingLean;
                turns += m.W.SwingChest;
                Assert.That(m.W.HipsForward, Is.EqualTo(-W.HEAD_GOES * m.W.SwingLean).Within(1e-12), "his hips go back as his trunk goes forward");
            });
            Assert.That((most - least) / Degree, Is.InRange(5.0, 6.0), "degrees from the one end to the other");
            Assert.That(sum, Is.EqualTo(0.0).Within(1e-9), "his mean lean is what it was");
            Assert.That(m.W.LeanForward, Is.EqualTo(lean));
            Assert.That(mostAt, Is.EqualTo(0.125).Within(0.01), "the farthest forward as he is the lowest, on the foot that has landed");
            Assert.That(right, Is.EqualTo(chest).Within(1e-9));
            Assert.That(left, Is.EqualTo(-chest).Within(1e-9));
            Assert.That(turns, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(rightAt, Is.EqualTo(0.5).Within(0.01), "the chest to his right with the right foot ahead");
        }

        [Test]
        public void TheSwingIsGoneATenthOfASecondAfterAShotAndLyingAndStandingThereIsNone()
        {
            var m = new Man();
            m.Run(0.0, FighterMotion.RUN_SPEED);
            m.Tick(1.0);
            double Swings()
            {
                double most = 0.0;
                Cycle(m, 1.0, 0.0, at => most = Math.Max(most, Math.Abs(m.W.SwingLean) + Math.Abs(m.W.SwingChest)));
                return most;
            }

            Assert.That(Swings(), Is.GreaterThan(0.1));
            for (int i = 0; i < 6; i++)
            {
                m.Raised = Math.Min(m.Raised + 1.0 / 6.0, 1.0);
                m.Tick(Dt);
            }
            Assert.That(Swings(), Is.EqualTo(0.0).Within(1e-9), "0.1 s after it");
            m.Raised = 0.0;
            m.Tick(Dt);
            Assert.That(Swings(), Is.GreaterThan(0.1));
            m.W.Swing(0.0, 0.3, 0.0, 0.3);
            Assert.That(Math.Abs(m.W.SwingLean) + Math.Abs(m.W.SwingChest), Is.EqualTo(0.0), "nothing of the run's legs in the picture");
            m.W.Off = true;
            m.Tick(Dt);
            Assert.That(Swings(), Is.EqualTo(0.0), "the clips alone");
        }

        [Test]
        public void ACurveLeansHimIntoItBySpeedTimesTurningAndNeverMoreThanEightDegrees()
        {
            double Curve(double speed, double degrees)
            {
                // (Godot's yaw goes up to the left: + degrees here are to his right)
                var m = new Man { TurnRate = -degrees * Degree };
                m.After = () => m.Run(0.0, speed);
                m.Tick(3.0);
                return m.W.TiltRight / Degree;
            }

            Assert.That(Curve(FighterMotion.RUN_SPEED, 45.0), Is.InRange(1.5 * Pace, 2.5 * Pace));
            Assert.That(Curve(FighterMotion.RUN_SPEED, 90.0), Is.InRange(3.2 * Pace, 4.8 * Pace));
            Assert.That(Curve(FighterMotion.RUN_SPEED, -90.0), Is.EqualTo(-Curve(FighterMotion.RUN_SPEED, 90.0)).Within(1e-6), "as far to the left");
            Assert.That(Curve(FighterMotion.SPRINT_SPEED, 90.0), Is.GreaterThan(Curve(FighterMotion.RUN_SPEED, 90.0)));
            Assert.That(Curve(FighterMotion.WALK_SPEED, 90.0), Is.LessThan(2.0));
            Assert.That(Curve(FighterMotion.SPRINT_SPEED, 500.0), Is.LessThan(8.03));
            Assert.That(Curve(0.0, 300.0), Is.EqualTo(0.0).Within(1e-9), "turning on the spot he stays upright");
        }

        [Test]
        public void HisHipsGoTheWayHeRunsAndTheLegsRunAheadInThem()
        {
            void Way(double right, double ahead, double hips, bool backward)
            {
                var m = new Man();
                m.Run(right, ahead);
                m.Tick(1.5);
                string who = "to " + right + ", " + ahead;
                Assert.That(m.W.HipsYaw / Degree, Is.EqualTo(hips).Within(0.5), who);
                Assert.That(m.W.Backward, Is.EqualTo(backward), who);
                GVec2 legs = m.W.InHips(m.Own());
                Assert.That(Math.Abs(legs.y), Is.GreaterThan(0.8 * legs.Length()), who + ": the legs run ahead or back, hardly to a side");
                Assert.That(legs.y < 0f, Is.EqualTo(backward), who);
                Assert.That(Math.Abs(m.W.ChestYaw / Degree), Is.LessThan(20.0), who + ": the chest stays to the front");
            }

            double v = FighterMotion.RUN_SPEED, d = v * Math.Sqrt(0.5), side = W.HIPS_LOW / Degree;
            Way(0.0, v, 0.0, false);
            Way(d, d, 45.0, false);
            Way(-d, d, -45.0, false);
            Way(v, 0.0, side, false);
            Way(-v, 0.0, -side, false);
            Way(0.0, -v, 0.0, true);
            Way(d, -d, -45.0, true);
            Way(-d, -d, 45.0, true);
            // the gun at the shoulder: the chest square behind it
            var a = new Man { Raised = 1.0 };
            a.Run(3.9, 0.0);
            a.Tick(1.5);
            Assert.That(a.W.HipsYaw, Is.EqualTo(W.HIPS_AIMED).Within(0.01));
            Assert.That(a.W.ChestYaw, Is.EqualTo(0.0));
        }

        [Test]
        public void ThumbTremblingBesideTheSideDoesNotTurnHisHipsRoundAndRound()
        {
            var m = new Man();
            m.Run(FighterMotion.RUN_SPEED, 0.0);
            m.Tick(1.0);
            int turns = 0;
            bool was = m.W.Backward;
            for (int i = 0; i < 120; i++)
            {
                double a = (90.0 + 9.0 * (i % 4 < 2 ? 1.0 : -1.0)) * Degree;        // 81 to 99 degrees off ahead
                m.Run(FighterMotion.RUN_SPEED * Math.Sin(a), FighterMotion.RUN_SPEED * Math.Cos(a));
                m.Tick(Dt);
                turns += m.W.Backward == was ? 0 : 1;
                was = m.W.Backward;
            }
            Assert.That(turns, Is.EqualTo(0));
        }

        [Test]
        public void NothingOfItJumpsWhateverHeDoes()
        {
            var m = new Man();
            var r = new Random(11);
            double lean = 0.0, right = 0.0, tilt = 0.0, tiltRight = 0.0, hips = 0.0, chest = 0.0, rise = 0.0, wide = 0.0, low = 0.0, dive = 0.0;
            int dives = 0;
            m.After = () =>
            {
                void Smooth(ref double was, double now, double most, string what)
                {
                    Assert.That(Math.Abs(now - was), Is.LessThan(most), what + " from one tick to the next");
                    was = now;
                }

                Smooth(ref lean, m.W.LeanForward, 1.2 * Degree, "the lean");
                dives += dive < 8.0 * Degree && m.W.Dive >= 8.0 * Degree ? 1 : 0;
                Smooth(ref dive, m.W.Dive, 5.5 * Degree, "the dive into a run (a shot ends all of it in 0.08 s)");
                Smooth(ref right, m.W.LeanRight, 1.0 * Degree, "the lean to the side");
                Smooth(ref tilt, m.W.TiltForward, 2.2 * Degree, "the tilt");
                Smooth(ref tiltRight, m.W.TiltRight, 2.2 * Degree, "the tilt to the side");
                Smooth(ref hips, m.W.HipsYaw, 11.0 * Degree, "the hips");
                Smooth(ref chest, m.W.ChestYaw, 5.0 * Degree, "the chest");
                Smooth(ref rise, m.W.Rise + m.W.Low, 0.013, "the hips' height");
                Smooth(ref low, m.W.Low, 3.01 * W.CROUCH_LOW * 7.0 / 60.0, "the crouch's own (it goes with the crouch's clip: a seventh of a second)");
                Smooth(ref wide, m.W.Wide, 0.004, "the feet's width");
                // (PUSH_MAX: 12.6 degrees since he goes farther into a start and a stop, 8 before)
                Assert.That(Math.Abs(m.W.TiltForward) / Degree, Is.LessThan(13.5));
                Assert.That(Math.Abs(m.W.TiltRight) / Degree, Is.LessThan(13.5));
                Assert.That(m.W.Rise + m.W.Low, Is.InRange(-0.09, 0.05));
                Assert.That(m.W.Dive / Degree, Is.InRange(-0.5, 16.0));
            };
            for (int i = 0; i < 150; i++)
            {
                double a = r.NextDouble() * 2.0 * Math.PI, v = r.Next(4) == 0 ? 0.0 : r.NextDouble() * FighterMotion.SPRINT_SPEED;
                m.Run(v * Math.Sin(a), v * Math.Cos(a));
                m.TurnRate = (r.NextDouble() - 0.5) * 12.0;
                m.OnFloor = r.Next(5) != 0;
                double crouch = r.Next(3) == 0 ? 1.0 : 0.0, raised = r.Next(2), sprint = r.Next(2);
                for (int k = 0; k < 20; k++)
                {
                    // (the stances and the gun come and go as CharacterLocomotion eases them)
                    m.Crouch = GMath.MoveToward(m.Crouch, crouch, 7.0 * Dt);
                    m.Raised = GMath.MoveToward(m.Raised, raised, 10.0 * Dt);
                    m.Sprint = GMath.MoveToward(m.Sprint, sprint, 6.0 * Dt);
                    m.Tick(Dt);
                }
            }
            // out of a stand, straight ahead: a shot, a jump, a crouch or another way ends the dive at any moment of it
            for (int i = 0; i < 60; i++)
            {
                int end = 30 + r.Next(24), how = r.Next(5);
                m.TurnRate = 0.0;
                m.OnFloor = true;
                for (int k = 0; k < 54; k++)
                {
                    m.Run(0.0, k < 30 || (k >= end && how == 3) ? 0.0 : k >= end && how == 4 ? -FighterMotion.RUN_SPEED : FighterMotion.SPRINT_SPEED);
                    m.OnFloor = !(k >= end && how == 1);
                    m.Raised = GMath.MoveToward(m.Raised, k >= end && how == 0 ? 1.0 : 0.0, 10.0 * Dt);
                    m.Crouch = GMath.MoveToward(m.Crouch, k >= end && how == 2 ? 1.0 : 0.0, 7.0 * Dt);
                    m.Tick(Dt);
                }
            }
            Assert.That(dives, Is.GreaterThan(25), "(he did throw himself into a run)");
        }

        [Test]
        public void LyingHeHasNoneOfItAndCrouchedLittle()
        {
            var m = new Man { Prone = 1.0 };
            m.Run(0.0, FighterMotion.PRONE_SPEED);
            m.Tick(1.0);
            Assert.That(Math.Abs(m.W.LeanForward) + Math.Abs(m.W.TiltForward) + Math.Abs(m.W.Rise) + Math.Abs(m.W.HipsYaw), Is.EqualTo(0.0).Within(1e-9));
            var c = new Man { Crouch = 1.0 };
            c.Run(0.0, FighterMotion.CROUCH_SPEED);
            c.Tick(1.5);
            double sneak = FighterMotion.CROUCH_SPEED / FighterMotion.RUN_SPEED;
            Assert.That(c.W.LeanForward, Is.EqualTo(W.CROUCH_LEAN * sneak * (0.6 + 0.4 * sneak)).Within(1e-3));
            Assert.That(c.W.Low, Is.EqualTo(W.CROUCH_LOW).Within(1e-9), "his hips are as much lower than in the clip as his hit zones");
            Assert.That(c.W.Rise, Is.EqualTo(-W.CROUCH_LOW - W.CROUCH_DIP).Within(1e-3), "no higher than crouching still");
            // (a crouch has only forward steps: to the side the hips go nearly all the way)
            c.Run(FighterMotion.CROUCH_SPEED, 0.0);
            c.Tick(1.5);
            Assert.That(c.W.HipsYaw, Is.EqualTo(W.HIPS_CROUCH).Within(0.01));
        }

        /// The clip takes his hips 0.4 m down, slowly at both ends of the way and fast in its middle; what the crouch has besides
        /// comes at the ends: down and up again he goes at one pace, and is under way in the first picture.
        [Test]
        public void DownToACrouchAndUpFromItHeGoesAtOnePace()
        {
            double was = 0.0;
            for (int i = 1; i <= 8; i++)
            {
                double crouch = i * 7.0 / 60.0;
                var m = new Man { Crouch = crouch };
                m.Tick(Dt);
                double down = 0.41 * GunWork.Smooth(crouch) + m.W.Low;
                Assert.That(down - was, Is.InRange(0.052, 0.074), "m in picture " + i);
                was = down;
            }
        }

        /// Hips so low have the knee of a leg that is far behind him in the floor: his feet are before him the way he goes, each a
        /// little farther out, and hardly lifted. Standing, running and lying he has nothing of it; it comes and goes without a jump.
        [Test]
        public void WalkingLowInACrouchHisFeetAreBeforeHimTheWayHeGoes()
        {
            foreach ((double right, double ahead) in new[] { (0.0, 1.0), (1.0, 0.0), (-1.0, 0.0), (0.6, 0.8), (0.0, -1.0), (0.6, -0.8) })
            {
                string way = $"to {right}, {ahead}";
                var m = new Man { Crouch = 1.0 };
                m.Tick(0.5);
                Assert.That(Math.Abs(m.W.StepForward) + Math.Abs(m.W.StepRight) + m.W.StepWide, Is.LessThan(1e-9), "crouching still");
                Assert.That(m.W.StepLift, Is.EqualTo(1.0).Within(1e-9), "crouching still");
                double forward = 0.0, side = 0.0;
                m.After = () =>
                {
                    Assert.That(Math.Max(Math.Abs(m.W.StepForward - forward), Math.Abs(m.W.StepRight - side)), Is.LessThan(0.04), way + ": a jump");
                    forward = m.W.StepForward;
                    side = m.W.StepRight;
                };
                m.Run(right * FighterMotion.CROUCH_SPEED, ahead * FighterMotion.CROUCH_SPEED);
                m.Tick(1.0);
                double far = ahead < -0.3 ? -W.STEP_BACK : W.STEP_AHEAD;
                Assert.That(m.W.StepForward, Is.EqualTo(ahead * far).Within(0.002), way);
                Assert.That(m.W.StepRight, Is.EqualTo(right * far).Within(0.002), way);
                Assert.That(m.W.StepWide, Is.EqualTo(W.STEP_WIDE).Within(0.001), way);
                Assert.That(m.W.StepLift, Is.EqualTo(W.STEP_LIFT).Within(0.01), way);
                m.Prone = 1.0;
                m.After = null;
                m.Tick(Dt);
                Assert.That(Math.Abs(m.W.StepForward) + Math.Abs(m.W.StepRight) + m.W.StepWide, Is.LessThan(1e-9), way + ", lying");
                Assert.That(m.W.StepLift, Is.EqualTo(1.0).Within(1e-9), way + ", lying");
            }
            var r = new Man();
            r.Run(0.0, FighterMotion.RUN_SPEED);
            r.Tick(1.0);
            Assert.That(Math.Abs(r.W.StepForward) + Math.Abs(r.W.StepRight) + r.W.StepWide, Is.LessThan(1e-9), "a run");
            Assert.That(r.W.StepLift, Is.EqualTo(1.0).Within(1e-9), "a run");
        }

        [Test]
        public void HisLowStepsKeepTheirPlacesOnTheFloorWhileHeTurnsRound()
        {
            var m = new Man { Crouch = 1.0 };
            m.Run(0.0, FighterMotion.CROUCH_SPEED);
            m.Tick(1.0);
            m.TurnRate = 20.0;
            double yaw = m.Yaw, east = 0.0, north = W.STEP_AHEAD;
            m.After = () =>
            {
                double e = m.W.StepRight * Math.Cos(yaw) - m.W.StepForward * Math.Sin(yaw), n = m.W.StepRight * Math.Sin(yaw) + m.W.StepForward * Math.Cos(yaw);
                // (to a quarter turn the same way before him; beyond it he backs up, and they go to the other side of him softly)
                Assert.That(Math.Max(Math.Abs(e - east), Math.Abs(n - north)), Is.LessThan(yaw < Math.PI * 0.5 ? 0.003 : 0.06), $"turned {yaw:F2} rad: m in one picture");
                east = e;
                north = n;
                yaw = m.Yaw;
            };
            m.Tick(Math.PI / 20.0);
            m.TurnRate = 0.0;
            m.Tick(1.0);
            Assert.That(north, Is.EqualTo(-W.STEP_BACK).Within(0.003), "backing up now: before him still");
        }

        [Test]
        public void GoingDownToTheFloorAllOfItGoesToNothingWithHisWayDownAndNoneOfItJumps()
        {
            foreach ((double right, double ahead) in new[] { (0.0, 4.6), (4.6, 0.0), (-3.2, -3.2), (3.2, -3.2) })
                foreach (double from in new[] { 0.05, 0.12, 1.5 })
                {
                    var m = new Man();
                    m.Run(right, ahead);
                    m.Tick(from);
                    double Turned() => Math.Abs(m.W.HipsYaw) + Math.Abs(m.W.ChestYaw);
                    double Leant() => Math.Abs(m.W.LeanForward) + Math.Abs(m.W.LeanRight) + Math.Abs(m.W.TiltForward) + Math.Abs(m.W.TiltRight);
                    double hips = m.W.HipsYaw, tilt = m.W.TiltForward, side = m.W.TiltRight, rise = m.W.Rise;
                    m.Run(right * 0.15, ahead * 0.15);
                    string who = $"to {right}, {ahead}, down after {from} s";
                    for (int i = 1; i <= 20; i++)
                    {
                        m.Prone = Math.Min(i / 19.2, 1.0);
                        m.Tick(Dt);
                        Assert.That(Math.Abs(m.W.HipsYaw - hips), Is.LessThan(7.0 * Degree), who + ": the hips' turn, tick " + i);
                        Assert.That(Math.Abs(m.W.TiltForward - tilt), Is.LessThan(2.2 * Degree), who + ": the tilt, tick " + i);
                        Assert.That(Math.Abs(m.W.TiltRight - side), Is.LessThan(2.2 * Degree), who + ": the tilt to the side, tick " + i);
                        Assert.That(Math.Abs(m.W.Rise - rise), Is.LessThan(0.013), who + ": the hips' height, tick " + i);
                        hips = m.W.HipsYaw;
                        tilt = m.W.TiltForward;
                        side = m.W.TiltRight;
                        rise = m.W.Rise;
                    }
                    Assert.That(Turned() + Leant() + Math.Abs(m.W.Rise), Is.EqualTo(0.0), who + ": what is left of it as he lies");
                }
        }

        [Test]
        public void TheWholeBodyGoesToWhereHeCanBeHit()
        {
            var w = new W();
            // the drawn head 12 cm too far ahead, the chest 4 cm: back by a share of each, softly
            double was = 0.0;
            for (int i = 0; i < 60; i++)
            {
                w.Centre(0.12, -0.05, 0.04, 0.01, Dt);
                Assert.That(Math.Abs(w.ShiftForward - was), Is.LessThan(0.012), "no jump");
                was = w.ShiftForward;
            }
            Assert.That(w.ShiftForward, Is.EqualTo(-(0.12 * W.HEAD_AHEAD + 0.04 * (1.0 - W.HEAD_AHEAD))).Within(1e-3));
            Assert.That(w.ShiftRight, Is.EqualTo(0.05 * W.HEAD_ASIDE - 0.01 * (1.0 - W.HEAD_ASIDE)).Within(1e-3));
            for (int i = 0; i < 120; i++)
                w.Centre(3.0, 0.0, 3.0, 0.0, Dt);
            Assert.That(w.ShiftForward, Is.EqualTo(-W.SHIFT_MAX).Within(1e-6), "never farther than that");
            w.Reset();
            Assert.That(w.ShiftForward, Is.EqualTo(0.0));
        }

        [Test]
        public void TheZonesAreTheServersOwn()
        {
            foreach (Stance s in new[] { Stance.Stand, Stance.Crouch })
            {
                StandInSkeleton.Zone(s, 0, out GVec3 head, out _, out _, out _);
                StandInSkeleton.Zone(s, 2, out GVec3 chest, out _, out _, out _);
                double crouch = s == Stance.Crouch ? 1.0 : 0.0;
                W.Zones(crouch, 0.0, out double hf, out double hr, out double cf, out double cr);
                Assert.That(hf, Is.EqualTo(-head.z).Within(1e-6));
                Assert.That(hr, Is.EqualTo(head.x).Within(1e-6));
                Assert.That(cf, Is.EqualTo(-chest.z).Within(1e-6));
                Assert.That(cr, Is.EqualTo(chest.x).Within(1e-6));
                // drawn a quarter turn to his left: what is ahead of the zones is to his right, what is to their right behind him
                W.Zones(crouch, Math.PI / 2.0, out hf, out hr, out cf, out cr);
                Assert.That(hr, Is.EqualTo(-head.z).Within(1e-6));
                Assert.That(hf, Is.EqualTo(-head.x).Within(1e-6));
                Assert.That(cr, Is.EqualTo(-chest.z).Within(1e-6));
                Assert.That(cf, Is.EqualTo(-chest.x).Within(1e-6));
            }
        }

        [Test]
        public void ANewStartHasNothingOfTheMovementBefore()
        {
            var m = new Man();
            m.Run(FighterMotion.RUN_SPEED, 1.0);
            m.Tick(0.2);
            m.W.Reset();
            Assert.That(Math.Abs(m.W.LeanForward) + Math.Abs(m.W.LeanRight) + Math.Abs(m.W.TiltForward) + Math.Abs(m.W.TiltRight)
                + Math.Abs(m.W.HipsYaw) + Math.Abs(m.W.ChestYaw) + Math.Abs(m.W.Rise) + m.W.Wide + Math.Abs(m.W.Dive), Is.EqualTo(0.0));
            // (what he does at the first tick after it is no push)
            m.W.Step(new GVec2(0f, 4.6f), 0.0, true, 0.0, 0.0, 0.0, 0.0, Dt, 0.0);
            Assert.That(m.W.TiltForward, Is.EqualTo(0.0));
        }

        [Test]
        public void OffItIsTheClipsAlone()
        {
            var m = new Man();
            m.W.Off = true;
            m.Run(3.0, -3.0);
            m.Tick(0.5);
            Assert.That(Math.Abs(m.W.LeanForward) + Math.Abs(m.W.TiltForward) + Math.Abs(m.W.TiltRight) + Math.Abs(m.W.HipsYaw)
                + Math.Abs(m.W.ChestYaw) + Math.Abs(m.W.Rise) + m.W.Wide, Is.EqualTo(0.0));
            Assert.That(m.W.Backward, Is.True);
            Assert.That(m.W.InHips(new GVec2(0.6f, -0.8f)).x, Is.EqualTo(0.6f));
        }

        [Test]
        public void ATickAllocatesNothing()
        {
            var m = new Man();
            m.Run(3.0, 2.0);
            m.Tick(0.1);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                m.W.Step(new GVec2(3f, 2f), i * 0.01, true, 0.2, 0.0, 0.5, 0.0, Dt, 0.5);
                m.W.Swing(0.6, i * 0.01, 0.4, i * 0.013);
                m.W.Centre(0.1, 0.0, 0.05, 0.0, Dt);
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L));
        }
    }
}
