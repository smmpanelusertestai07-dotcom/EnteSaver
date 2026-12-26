// The qa lane (STEP 3): a ThumbCore over a record instead of the Unity player, the same stand-in player and target
// Goldens/Tour/make_tour.gd gives tests/thumb.gd (player.gd's LOOK and look_travel as they are, its ASSIST shares, a
// fixed look rate, a chest 1.3 m and a head 1.62 m over the target's feet, an aim angle of atan2(y - 1.6, 12) to a
// point): ThumbGoldenTests plays it beside Godot's numbers, ThumbCoreTests checks what the thumb does. Its log of the
// thumb's calls is the golden's: "F1" / "F0" set_firing, "B" look_begin, "E" look_end, "L1:<x>:<y>" / "L0:<x>:<y>"
// add_look from FIRE / not (the parts' IEEE-754 bits). Engine-free: Unity compiles it into WolfArena.Tour.Tests,
// dotnet into Dotnet/WolfArena.Tour.Tests.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public sealed class FakeThumb : ThumbCore
    {
        /// <summary>player.gd LOOK.curve: [screen heights of drag, the look's rate there].</summary>
        static readonly double[][] CURVE =
        {
            new[] { 0.0, 0.26 }, new[] { 0.0833, 0.26 }, new[] { 0.0833, 1.0 }, new[] { 0.347, 1.0 }, new[] { 0.521, 1.8 },
            new[] { 0.729, 2.32 },
        };

        public readonly List<string> Calls = new List<string>();

        // the gun: [auto, interval, scope, hold_fire_scope]
        public bool Auto = true;
        public double Interval = 0.1;
        public string Scope = "none";
        public bool HoldScope = true;

        public double DegPerPxValue = 0.2;
        public double Sens = 100.0;
        public bool Assist;
        public double Strength = 0.9;
        /// <summary>The game's own look instead of Godot's: how far a finger `d` screen heights off turns, (up or down, d).</summary>
        public Func<bool, double, double> Axes;
        public double Still;

        /// <summary>The target's feet (Godot space); no target when false.</summary>
        public bool HasTarget = true;
        public GVec3 TargetPos = new GVec3(0f, 0f, -12f);

        /// <summary>The camera's global transform (Godot space).</summary>
        public GVec3 Origin = new GVec3(0f, 1.6f, 0f);
        public GVec3 BasisX = new GVec3(1f, 0f, 0f);
        public GVec3 BasisY = new GVec3(0f, 1f, 0f);
        public GVec3 BasisZ = new GVec3(0f, 0f, 1f);

        public FakeThumb(Pcg32 numbers, double vh) : base(numbers, vh)
        {
        }

        /// <summary>The gun as the golden's guns give it: [auto, interval (s), scope, hold_fire_scope].</summary>
        public FakeThumb WithGun(bool auto, double interval, string scope, bool holdScope)
        {
            Auto = auto;
            Interval = interval;
            Scope = scope;
            HoldScope = holdScope;
            return this;
        }

        /// <summary>Player.look_travel(d) as player.gd has it.</summary>
        public static double Travel(double d)
        {
            double sum = 0.0;
            for (int i = 0; i < CURVE.Length - 1; i++)
            {
                double[] a = CURVE[i];
                double[] b = CURVE[i + 1];
                if (d <= a[0])
                    return sum;
                if (b[0] > a[0])
                {
                    double x = Math.Min(d, b[0]);
                    double weight = (x - a[0]) / (b[0] - a[0]);
                    double atX = a[1] + (b[1] - a[1]) * weight;
                    sum += (x - a[0]) * (a[1] + atX) * 0.5;
                }
            }
            double[] last = CURVE[CURVE.Length - 1];
            return sum + Math.Max(d - last[0], 0.0) * last[1];
        }

        /// <summary>A double's IEEE-754 bits as 16 lower-case hex digits (the golden's floats).</summary>
        public static string Bits(double x) => BitConverter.DoubleToInt64Bits(x).ToString("x16", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The golden's 16 hex digits back to the double.</summary>
        public static double FromBits(string hex) =>
            BitConverter.Int64BitsToDouble(long.Parse(hex, System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture));

        protected override void SetFiring(bool on) => Calls.Add(on ? "F1" : "F0");

        protected override void AddLook(GVec2 rel, bool fromFire) =>
            Calls.Add("L" + (fromFire ? "1" : "0") + ":" + Bits(rel.x) + ":" + Bits(rel.y));

        protected override void LookBegin() => Calls.Add("B");

        protected override void LookEnd() => Calls.Add("E");

        protected override double LookDegPerPx() => DegPerPxValue;

        protected override double SensFire() => Sens;

        protected override double LookTravel(double d) => Travel(d);

        protected override bool AxesAlone => Axes != null;

        protected override double AxisTravel(bool upDown, double d) => Axes(upDown, d);

        protected override double DragStart => Still;

        protected override string ScopeType() => Scope;

        protected override bool HoldFireScope() => HoldScope;

        protected override bool GunAuto() => Auto;

        protected override double GunInterval() => Interval;

        protected override bool AssistActive() => Assist;

        protected override double AssistStrength() => Strength;

        protected override GVec2 AimAnglesFor(bool head)
        {
            GVec3 point = TargetPos + new GVec3(0f, head ? 1.62f : 1.3f, 0f);
            return new GVec2(0f, (float)Math.Atan2((double)point.y - 1.6, 12.0));
        }

        protected override bool TargetGone() => !HasTarget;

        protected override void View(out GVec3 origin, out GVec3 basisX, out GVec3 basisY, out GVec3 basisZ)
        {
            origin = Origin;
            basisX = BasisX;
            basisY = BasisY;
            basisZ = BasisZ;
        }

        protected override GVec3 TargetChest() => TargetPos + new GVec3(0f, 1.3f, 0f);
    }
}
