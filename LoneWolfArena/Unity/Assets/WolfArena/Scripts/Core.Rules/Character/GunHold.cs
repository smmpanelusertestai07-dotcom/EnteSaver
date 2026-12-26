// How a fighter holds his gun, engine-free: every gun model's measures (its butt plate, its magazine, its bore, in the
// gun's own frame) and the places both hands keep it in: low and ready across the chest (standing, running, sprinting,
// crouched, in the air) and at the shoulder. CharacterModel.Moves.cs puts the gun there on the drawn bones and the hands on
// the gun. Not from the Godot game, which carried a long gun at the thigh in one hand (Tools/ported_from/body.txt).
// The measures are the models' own (Resources/Art/weapons): Tests/Game/Fighters/GunHoldTests.cs reads them from the GLBs.
using System;

namespace WolfArena.Core.Rules.Character
{
    /// <summary>
    /// One gun model's measures in its own frame (metres: x to its right, y up, z ahead along the barrel; the origin is the
    /// point the firing hand holds).
    /// </summary>
    public readonly struct GunShape
    {
        /// <summary>Its model ("weapon_ar" ...), and whether it has a stock (else both hands hold a handgun).</summary>
        public readonly string Model;
        public readonly bool Stock;
        /// <summary>The butt plate: its middle's height, its half height, and how far behind the grip it ends.</summary>
        public readonly float ButtY, ButtHalf, ButtBack;
        /// <summary>The magazine's lowest point (its height and how far ahead of the grip); 0, 0 for none under the gun.</summary>
        public readonly float MagY, MagZ;
        /// <summary>The bore's height and the muzzle's distance ahead of the grip.</summary>
        public readonly float BoreY, MuzzleZ;
        /// <summary>The nearest to the grip the support hand may hold it (a long gun on a short arm).</summary>
        public readonly float ForeNear;
        /// <summary>The nearest it comes when it could reach farther: before the magazine, a hand's half away from it.</summary>
        public float BeforeMag => MagZ > 0f ? Math.Max(ForeNear, MagZ + 0.05f) : ForeNear;

        public GunShape(string model, bool stock, float buttY, float buttHalf, float buttBack, float magY, float magZ,
            float boreY, float muzzleZ, float foreNear)
        {
            Model = model;
            Stock = stock;
            ButtY = buttY;
            ButtHalf = buttHalf;
            ButtBack = buttBack;
            MagY = magY;
            MagZ = magZ;
            BoreY = boreY;
            MuzzleZ = muzzleZ;
            ForeNear = foreNear;
        }
    }

    /// <summary>
    /// A place of the gun on the body: a long gun's butt plate off the right shoulder joint, a handgun's grip off the
    /// middle between the shoulders (metres: x right, y up, z ahead, as his chest faces), and the way it points: degrees to
    /// the left of ahead, down, and its top turned over to the left.
    /// </summary>
    public struct GunPlace
    {
        public float X, Y, Z, Left, Down, Roll;

        public GunPlace(float x, float y, float z, float left, float down, float roll)
        {
            X = x;
            Y = y;
            Z = z;
            Left = left;
            Down = down;
            Roll = roll;
        }

        public static GunPlace Lerp(in GunPlace a, in GunPlace b, float t) => new GunPlace(
            a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t,
            a.Left + (b.Left - a.Left) * t, a.Down + (b.Down - a.Down) * t, a.Roll + (b.Roll - a.Roll) * t);
    }

    /// <summary>The guns' measures and the places they are held in.</summary>
    public static class GunHold
    {
        /// <summary>Every gun model of the game (the last is what a model not listed is held as).</summary>
        public static readonly GunShape[] Shapes =
        {
            //           model              stock  butt: y, half, back      mag: y, z         bore y, muzzle  fore
            new GunShape("weapon_ak", true, 0.022f, 0.068f, 0.297f, -0.134f, 0.205f, 0.090f, 0.616f, 0.12f),
            new GunShape("weapon_groza", true, 0.066f, 0.052f, 0.294f, -0.134f, -0.050f, 0.088f, 0.416f, 0.14f),
            new GunShape("weapon_smg", true, 0.068f, 0.058f, 0.292f, -0.214f, 0.118f, 0.090f, 0.420f, 0.16f),
            new GunShape("weapon_bizon", true, 0.075f, 0.046f, 0.298f, -0.002f, 0.195f, 0.092f, 0.398f, 0.12f),
            new GunShape("weapon_sg", true, 0.042f, 0.075f, 0.298f, 0f, 0f, 0.080f, 0.601f, 0.14f),
            new GunShape("weapon_lever", true, -0.014f, 0.079f, 0.328f, 0f, 0f, 0.076f, 0.643f, 0.14f),
            new GunShape("weapon_sks", true, -0.020f, 0.076f, 0.326f, -0.006f, 0.110f, 0.088f, 0.700f, 0.15f),
            new GunShape("weapon_kar98k", true, -0.027f, 0.074f, 0.388f, 0f, 0f, 0.082f, 0.739f, 0.10f),
            new GunShape("weapon_sniper", true, 0.027f, 0.083f, 0.458f, -0.050f, 0.128f, 0.092f, 0.915f, 0.11f),
            new GunShape("weapon_pistol", false, 0f, 0f, 0.062f, -0.075f, -0.030f, 0.086f, 0.213f, 0f),
            new GunShape("weapon_m1917", false, 0f, 0f, 0.044f, -0.063f, -0.020f, 0.080f, 0.233f, 0f),
            new GunShape("weapon_sidearm", false, 0f, 0f, 0.042f, -0.055f, -0.020f, 0.074f, 0.147f, 0f),
            new GunShape("weapon_ar", true, 0.050f, 0.078f, 0.286f, -0.124f, 0.150f, 0.095f, 0.565f, 0.14f),
        };

        /// <summary>The measures of a gun model (a model not listed is held as the AR, whose model it borrows).</summary>
        public static ref readonly GunShape ShapeOf(string model)
        {
            for (int i = 0; i < Shapes.Length; i++)
                if (string.Equals(Shapes[i].Model, model, StringComparison.Ordinal))
                    return ref Shapes[i];
            return ref Shapes[Shapes.Length - 1];
        }

        // A long gun: the butt plate in front of the right shoulder. Standing, his chest is turned 40 degrees to his right
        // (CharacterWeight.CHEST_STANDS) and the gun lies nearly along his look, low at his right side, the muzzle well down:
        // whoever looks on from behind, as the player does, sees its butt and its front beside him, between his arm and his
        // ribs. Running ahead, it lies across his chest, the muzzle down to his left, a long magazine turned out of his knee's way;
        // running to a side (LongAside), a little lower, so that the player still sees it.
        static readonly GunPlace LongReady = new GunPlace(-0.023f, -0.152f, 0.010f, 43.7f, 44f, 6.3f);
        static readonly GunPlace LongRun = new GunPlace(-0.045f, -0.055f, 0.090f, 63f, 32f, 20f);
        static readonly GunPlace LongAside = new GunPlace(-0.006f, -0.130f, 0.070f, 59f, 33f, 9.5f);
        static readonly GunPlace LongSprint = new GunPlace(-0.020f, -0.098f, 0.089f, 59f, 20f, 18f);
        static readonly GunPlace LongCrouch = new GunPlace(-0.109f, 0.010f, 0.071f, 65f, 9f, 4f);
        static readonly GunPlace LongAir = new GunPlace(-0.080f, -0.065f, 0.085f, 65f, 26f, 12f);

        // A handgun: the grip before the belly, both hands on it.
        static readonly GunPlace HandReady = new GunPlace(-0.147f, -0.330f, 0.226f, 45f, 52f, 0f);
        static readonly GunPlace HandRun = new GunPlace(-0.070f, -0.265f, 0.240f, 37f, 40f, 0f);
        static readonly GunPlace HandSprint = new GunPlace(0.007f, -0.215f, 0.241f, 31f, 28f, 0f);
        static readonly GunPlace HandCrouch = new GunPlace(-0.180f, -0.215f, 0.277f, 41f, 34f, 0f);
        static readonly GunPlace HandAir = new GunPlace(-0.123f, -0.210f, 0.263f, 41f, 30f, 0f);

        /// <summary>
        /// Where the lowered gun is: `run`, `sprint`, `crouch` and `air` are how far he does each (0..1), `step` the stride
        /// (-1 the left foot ahead .. 1 the right one): the gun swings a little with the steps. `aside` is how much of a run
        /// to the side it is (0 ahead or back .. 1).
        /// </summary>
        public static GunPlace Low(bool stock, float run, float sprint, float crouch, float air, float step, float aside = 0f)
        {
            GunPlace p = GunPlace.Lerp(stock ? LongReady : HandReady, stock ? GunPlace.Lerp(LongRun, LongAside, aside) : HandRun, run);
            p = GunPlace.Lerp(p, stock ? LongSprint : HandSprint, sprint);
            p = GunPlace.Lerp(p, stock ? LongCrouch : HandCrouch, crouch);
            p = GunPlace.Lerp(p, stock ? LongAir : HandAir, air);
            float swing = step * Math.Max(run, sprint) * (1f - air) * (1f - 0.5f * crouch);
            p.Left += swing * (3.5f + 4.5f * sprint);
            p.Down += (1f - Math.Abs(step)) * Math.Max(run, sprint) * (2f + sprint);
            p.X -= swing * (0.006f + 0.012f * sprint);
            return p;
        }

        /// <summary>The butt plate off the right shoulder joint in the aim's frame, the gun at the shoulder: on his clothes, not before
        /// them.</summary>
        public const float ShoulderX = -0.066f, ShoulderY = 0.045f, ShoulderZ = 0.116f;

        /// <summary>A handgun's grip off the middle between the shoulders in the aim's frame, both arms out.</summary>
        public const float HandX = 0.035f, HandY = 0.045f, HandZ = 0.430f;
    }
}
