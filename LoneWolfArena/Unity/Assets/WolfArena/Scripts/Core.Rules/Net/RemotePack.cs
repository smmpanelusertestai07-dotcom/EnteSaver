// duelnet lane (STEP 1): scripts/remote_fighter.gd's state on main (b2353d6; the file's last commit 0058b05), engine-free:
// STATE_SIZE, FACING_SENT, FACING_STEPS, SHOT_FACE_S, RESYNC_S, HELD_GRACE_MS, pack()'s layout and flags, facing_bits()
// and facing_from(), with GDScript's int() of a state's float. The fighter that sends and follows it is
// Game/Fighters/RemoteFighter.cs; the golden is Goldens/Duel/remote.json (Goldens/Duel/make_remote.gd).
using System;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Net
{
    /// <summary>
    /// remote_fighter.gd's state of a fighter, what a phone sends of its own player (Cloud: 20 times a second) and the
    /// other phone's RemoteFighter follows: [x, y, z, yaw, pitch, stance, flags, weapon index, hp, round], each a float32
    /// (a PackedFloat32Array). The weapon index is the kit's (Weapons.GUN, FISTS, SIDE), clamped to the kit on arrival;
    /// flags: 1 sprint, 2 ads, 4 healing, 8 on the floor; DUO / SQUAD only (never in the 1 vs 1): 16 knocked (the hp
    /// value is then the knock HP), 32 reviving a teammate; the player's: its body's facing (FacingBits). Places are Godot
    /// space (the arena's own), angles Godot radians.
    /// </summary>
    public static class RemotePack
    {
        public const int STATE_SIZE = 10;

        /// <summary>
        /// The state's flags also carry where its body faces (Fighter.body_turn: the player's faces where it runs):
        /// FACING_SENT, and the yaw off the aim in FACING_STEPS steps round from bit 7 up (whole numbers a float holds
        /// exactly). The bots' states (their bodies face the aim) and an older build's leave FACING_SENT off: the body is
        /// drawn facing the aim. An older build reads only the low bits.
        /// </summary>
        public const int FACING_SENT = 64;
        public const int FACING_STEPS = 1024;

        /// <summary>
        /// A shot of its own turns its body to the aim at once and holds it there this long (s), whatever the states
        /// drawn a little in the past still say (they lag the shot).
        /// </summary>
        public const double SHOT_FACE_S = 0.35;

        /// <summary>
        /// Its HP as this phone's own hits leave it is back in step with its reports once no hit has been sent for this
        /// long (s), or at once when they show less (the zone, a fall).
        /// </summary>
        public const double RESYNC_S = 0.8;

        /// <summary>
        /// The hit checks allow what a weapon it held within this many ms can do: a hit and the state that says the hand
        /// changed may arrive in either order, and late.
        /// </summary>
        public const int HELD_GRACE_MS = 3000;

        // The state's slots.
        public const int X = 0;
        public const int Y = 1;
        public const int Z = 2;
        public const int YAW = 3;
        public const int PITCH = 4;
        public const int STANCE = 5;
        public const int FLAGS = 6;
        public const int WEAPON = 7;
        public const int HP = 8;
        public const int ROUND = 9;

        // The flags' bits below the facing.
        public const long SPRINT = 1;
        public const long ADS = 2;
        public const long HEALING = 4;
        public const long ON_FLOOR = 8;
        public const long KNOCKED = 16;
        public const long REVIVING = 32;

        const double PI = Math.PI;
        const double TAU = 2.0 * Math.PI;

        /// <summary>
        /// pack()'s flags: 1 sprint, 2 ads, 4 healing, 8 on the floor, 16 knocked, 32 reviving, and for the player its
        /// body's facing (FacingBits of `bodyTurn`, its yaw off the aim).
        /// </summary>
        public static long Flags(bool sprinting, bool ads, bool healing, bool onFloor, bool knocked, bool reviving,
            bool isPlayer, double bodyTurn) =>
            (sprinting ? SPRINT : 0) | (ads ? ADS : 0) | (healing ? HEALING : 0) | (onFloor ? ON_FLOOR : 0)
            | (knocked ? KNOCKED : 0) | (reviving ? REVIVING : 0) | (isPlayer ? FacingBits(bodyTurn) : 0);

        /// <summary>facing_bits(turn): the flags that carry a body's facing, `turn` its yaw off the aim (radians).</summary>
        public static long FacingBits(double turn) =>
            FACING_SENT | (GMath.Posmod(GMath.Roundi(GMath.Wrapf(turn, -PI, PI) / TAU * FACING_STEPS), FACING_STEPS) << 7);

        /// <summary>facing_from(flags): the body's yaw off the aim that a state's flags carry (0: facing the aim, also when not sent).</summary>
        public static double FacingFrom(long flags)
        {
            if ((flags & FACING_SENT) == 0)
                return 0.0;
            return GMath.Wrapf((double)((flags >> 7) % FACING_STEPS) * TAU / FACING_STEPS, -PI, PI);
        }

        /// <summary>
        /// pack(f, round_index) into `state` (STATE_SIZE floats): the feet `at` (Godot space), the aim, the stance (0
        /// stand, 1 crouch, 2 prone), the flags (Flags), the kit's index in hand, the HP (the knock HP while knocked) and
        /// the round, each made a float32 as a PackedFloat32Array keeps it.
        /// </summary>
        public static void Pack(float[] state, GVec3 at, double aimYaw, double aimPitch, int stance, long flags, int current,
            double hp, long roundIndex)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (state.Length < STATE_SIZE)
                throw new ArgumentException("WolfArena: a state holds STATE_SIZE (10) floats", nameof(state));
            state[X] = at.x;
            state[Y] = at.y;
            state[Z] = at.z;
            state[YAW] = (float)aimYaw;
            state[PITCH] = (float)aimPitch;
            state[STANCE] = stance;
            state[FLAGS] = flags;
            state[WEAPON] = current;
            state[HP] = (float)hp;
            state[ROUND] = roundIndex;
        }

        /// <summary>
        /// GDScript's int() of a state's float (int(s[6])): toward zero; a NaN or a value past the 64-bit range gives the
        /// lowest int, as Godot's cast does (GodotNumbers.TruncToInt64).
        /// </summary>
        public static long Int(float v)
        {
            double x = v;
            if (double.IsNaN(x) || x >= 9223372036854775808.0 || x < -9223372036854775808.0)
                return long.MinValue;
            return (long)x;
        }
    }
}
