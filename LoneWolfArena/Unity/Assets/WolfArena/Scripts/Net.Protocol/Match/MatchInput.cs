// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchInput.cs, assembly WolfArena.Net.Protocol
// (engine-free). One input tick both ways across the LIMITS of design/MATCH_SERVER.txt (lane/matchsrv at c59ec9c;
// Tools/ported_from/unet.txt): what the phone samples (MatchInputSample: the stick, the look, the held buttons, hand
// and stance, in the game's own units) made into the wire's tick (MatchInputTick) so that the room never counts a value
// of it as impossible, and a wire tick read back as the room's step reads it (MatchStepInput: room.js _clean at
// 6991dec, the design's LIMITS in code), for the phone's prediction (STEP 2a steps exactly what the room steps) and the
// tests. MatchInputPacker packs the ticks into INPUTs.
//
// THE PHONE SENDS NO IMPOSSIBLE VALUE (LIMITS; ANTI-CHEAT b: more than 30 such ticks in a match is KICK IMPOSSIBLE, and
// a ban). The stick is cut to length 1, as fighter.gd's limit_length (the room's step cuts it too; the quantising adds
// at most 0.006, under the 1.01 the room allows); the pitch is kept to PITCH_MIN .. PITCH_MAX (player.gd clamps
// aim_pitch there too); hand and stance to 0 .. 2; the buttons to the bits v1 knows; stick8 never makes -128. A value
// that is no number (NaN, an infinity) is the caller's bug: the stick and the yaw read it as 0, the pitch a NaN as 0 and
// an infinity as its limit; the match goes on.
//
// THE LOOK WRAPS (the design's yaw16: yaw = v x 2 pi / 65536, 0 .. 2 pi). player.gd's aim_yaw is never wrapped: it is
// any number of turns either way. yaw16 takes it modulo a turn as codec.js q.yaw16 does, ((rad % 2 pi) + 2 pi) % 2 pi
// (MatchQuant.Yaw16), and a yaw that rounds up to a whole turn is 0: a look turning through 0 sends ... 65534, 65535,
// 0, 1 ..., one step each, never a jump. The room reads 0 .. 2 pi back (yawOf16) and turns its look vector by it, so
// the wrap changes nothing it computes; the phone's prediction steps that same yaw (Read). The pitch does not wrap.
using System;

namespace WolfArena.Net.Protocol.Match
{
    /// One input tick as the phone samples it, in the game's units (INPUT's tick, design CLIENT -> ROOM). The session
    /// samples one per input tick the clock gives (MatchInputPacker.Add), oldest first. Presses are not here: they go
    /// through MatchInputPacker.Press, which puts each on exactly one tick.
    public struct MatchInputSample
    {
        /// The move stick (Fighter.move_dir): x right, y forward, -1 .. 1. Cut to length 1 before it is sent.
        public double MoveX, MoveY;
        /// The aim's yaw, radians (player.gd aim_yaw: about +Y, 0 faces -Z, any number of turns; wrapped when sent).
        public double Yaw;
        /// The aim's pitch, radians, up positive, with the part of each recoil kick the phone keeps in its aim (player.gd
        /// aim_pitch: RECOIL_KEEP of the kick, the design's RECOIL). Kept to PITCH_MIN .. PITCH_MAX when sent.
        public double Pitch;
        /// The held buttons now: FIRE, ADS, SPRINT, REVIVE (MatchButtons.Held), and ASSIST on the tick of the drag
        /// headshot's shot (AIM ASSIST). A press (JUMP, RELOAD, HEAL, THROW, WALL) or a reserved bit here is not sent
        /// (MatchInputPacker counts it): presses go through MatchInputPacker.Press.
        public ushort Held;
        /// The kit index wanted in hand (MatchKit: 0 gun, 1 fists, 2 sidearm) and the stance wanted (MatchStance): what
        /// the player wants now, on every tick. The room acts when the value CHANGES from the tick before, so the wanted
        /// stance follows what the phone predicts once the room may have changed it (a jump from a crouch stands up; a
        /// stand-up refused under a roof stays a crouch): the player's next ask is then a change again (design INPUT).
        public byte Hand, Stance;
        /// The server time, in ticks with their fraction, the phone shows the OTHER players at now (the interpolation's
        /// time, STEP 2b). An INPUT carries its first tick's (LAG COMPENSATION: tick i adds i). NaN while nobody is
        /// shown: the packer sends the room's tick now then (a later view only makes the room's measure of a reaction
        /// longer: ANTI-CHEAT c).
        public double ViewTick;
    }

    /// One INPUT tick as the room's step reads it (room.js _clean): the stick and the look as numbers, clamped, and
    /// whether the room counted the tick as impossible.
    public struct MatchStepInput
    {
        public double MoveX, MoveY;     // byte / 127 (the step's limit_length then cuts it to 1)
        public double Yaw;              // yawOf16: 0 .. 2 pi
        public double Pitch;            // pitchOf16, clamped to PITCH_MIN .. PITCH_MAX
        public short Pitch16;           // pitch16 of that pitch (room.js keeps it for the drag headshot's flick)
        public ushort Buttons;          // the bits v1 knows
        public byte Hand, Stance;       // 0 .. 2
        public bool Impossible;         // the room counted the tick (LIMITS): a value past a margin
    }

    /// The LIMITS of an INPUT tick, both ways: the phone's sample made into a tick the room takes as it is (ToTick), and
    /// a tick read as the room reads it (Read).
    public static class MatchInputLimits
    {
        /// What ToTick changed of a sample (0: nothing). The packer counts the ticks with any.
        public const int StickCut = 1 << 0;         // longer than 1: cut to 1
        public const int PitchKept = 1 << 1;        // outside PITCH_MIN .. PITCH_MAX
        public const int HandKept = 1 << 2;         // over 2
        public const int StanceKept = 1 << 3;       // over 2
        public const int ButtonsKept = 1 << 4;      // a bit v1 gives no meaning
        public const int NotANumber = 1 << 5;       // a NaN or an infinity in the stick, the yaw or the pitch

        /// The wire tick for a sample with these buttons (the held ones and this tick's presses): nothing in it the room
        /// counts as impossible, and what the room reads of it is the sample as near as the wire's steps allow.
        /// Gives what it had to change (StickCut ...; 0 for a sample inside the limits).
        public static int ToTick(in MatchInputSample s, ushort buttons, out MatchInputTick tick)
        {
            int changed = 0;
            double x = s.MoveX, y = s.MoveY;
            if (!double.IsFinite(x))
            {
                x = 0;
                changed |= NotANumber;
            }
            if (!double.IsFinite(y))
            {
                y = 0;
                changed |= NotANumber;
            }
            // fighter.gd's limit_length(1.0); a component past 1 is brought in first so that the squares never overflow
            // (a scale keeps the direction)
            double big = Math.Max(Math.Abs(x), Math.Abs(y));
            if (big > 1)
            {
                x /= big;
                y /= big;
                changed |= StickCut;
            }
            double len = Math.Sqrt(x * x + y * y);
            if (len > 1)
            {
                x /= len;
                y /= len;
                changed |= StickCut;
            }

            double yaw = s.Yaw;
            if (!double.IsFinite(yaw))
            {
                yaw = 0;
                changed |= NotANumber;
            }

            double pitch = s.Pitch;
            if (double.IsNaN(pitch))
            {
                pitch = 0;
                changed |= NotANumber;
            }
            else if (double.IsInfinity(pitch)) changed |= NotANumber;
            if (pitch < MatchProtocol.PitchMin)
            {
                pitch = MatchProtocol.PitchMin;
                changed |= PitchKept;
            }
            else if (pitch > MatchProtocol.PitchMax)
            {
                pitch = MatchProtocol.PitchMax;
                changed |= PitchKept;
            }

            if ((buttons & ~MatchButtons.Known) != 0)
            {
                buttons &= MatchButtons.Known;
                changed |= ButtonsKept;
            }
            byte hand = s.Hand, stance = s.Stance;
            if (hand > MatchProtocol.MaxHand)
            {
                hand = MatchProtocol.MaxHand;
                changed |= HandKept;
            }
            if (stance > MatchProtocol.MaxStance)
            {
                stance = MatchProtocol.MaxStance;
                changed |= StanceKept;
            }

            tick = new MatchInputTick {
                MoveX = MatchQuant.Stick8(x),
                MoveY = MatchQuant.Stick8(y),
                Yaw = MatchQuant.Yaw16(yaw),
                Pitch = MatchQuant.Pitch16(pitch),
                Buttons = buttons,
                Hand = hand,
                Stance = stance,
            };
            return changed;
        }

        /// A tick as the room's step reads it (room.js _clean, operation for operation): the stick byte / 127 (-128 and
        /// a stick longer than 1.01 are impossible), the yaw 0 .. 2 pi, the pitch clamped to PITCH_MIN .. PITCH_MAX (more
        /// than 0.5 degree past them is impossible), hand and stance over 2 clamped to 2 (impossible), reserved button
        /// bits cleared (impossible).
        public static MatchStepInput Read(in MatchInputTick t)
        {
            double x = t.MoveX / 127.0, y = t.MoveY / 127.0;
            // (Math.hypot in the room: no stick byte pair lies within a rounding of 1.01, so the square root is the same
            // answer; MatchInputPackerTests sweeps every pair)
            bool bad = t.MoveX == -128 || t.MoveY == -128 || Math.Sqrt(x * x + y * y) > MatchProtocol.StickMax;
            double pitch = MatchQuant.PitchOf16(t.Pitch);
            if (pitch < MatchProtocol.PitchMin - MatchProtocol.PitchSlack || pitch > MatchProtocol.PitchMax + MatchProtocol.PitchSlack)
                bad = true;
            pitch = pitch < MatchProtocol.PitchMin ? MatchProtocol.PitchMin : pitch > MatchProtocol.PitchMax ? MatchProtocol.PitchMax : pitch;
            byte hand = t.Hand, stance = t.Stance;
            ushort buttons = t.Buttons;
            if (hand > MatchProtocol.MaxHand)
            {
                bad = true;
                hand = MatchProtocol.MaxHand;
            }
            if (stance > MatchProtocol.MaxStance)
            {
                bad = true;
                stance = MatchProtocol.MaxStance;
            }
            if ((buttons & ~MatchButtons.Known) != 0)
            {
                bad = true;
                buttons &= MatchButtons.Known;
            }
            return new MatchStepInput {
                MoveX = x,
                MoveY = y,
                Yaw = MatchQuant.YawOf16(t.Yaw),
                Pitch = pitch,
                Pitch16 = MatchQuant.Pitch16(pitch),
                Buttons = buttons,
                Hand = hand,
                Stance = stance,
                Impossible = bad,
            };
        }

        /// INPUT's view_tick and view_frac (1/256 tick) for a view time in ticks: the nearest 1/256 (a half up), 0 for
        /// a time before the room's first tick (or NaN), the last u32 tick for one past it.
        public static void View(double ticks, out uint viewTick, out byte viewFrac)
        {
            double v = Math.Floor(ticks * 256 + 0.5);
            if (!(v > 0))
            {
                viewTick = 0;
                viewFrac = 0;
                return;
            }
            if (v >= 4294967296.0 * 256)
            {
                viewTick = uint.MaxValue;
                viewFrac = 255;
                return;
            }
            long f = (long)v;
            viewTick = (uint)(f >> 8);
            viewFrac = (byte)(f & 0xff);
        }
    }
}
