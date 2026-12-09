// Foundation lane, tests only: the masked-number half of autoload/guard.gd (pin 19eeff1, its last commit there
// 6882252) as Godot runs it, for SecureNum's tests. WolfArena.Core.Rules and its tests sit a layer below the game's
// own port of it (WolfArena.Save.Guard, the data lane's), so they get this copy of next_mask, checksum and flag,
// with the state Goldens/Rules/secure_num.json sets (_mask_state, _salt) and Godot's log lines. The golden's every
// mask and checksum came from Godot's Guard, so SecureNumGoldenTests checks this copy too.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    internal sealed class GodotGuard : IGuardLink
    {
        /// _mask_state (guard.gd _ready draws randi() | 1).
        public long MaskState;
        /// _salt (guard.gd _ready draws randi() | (randi() << 31)).
        public long Salt;
        /// flags: each reason once, in the order they came.
        public readonly List<string> Flags = new List<string>();
        /// How many masks NextMask drew (tests).
        public int Masks;

        /// signal tampered(reason).
        public event Action<string> Tampered;

        readonly ILog log;

        public GodotGuard(ILog log = null)
        {
            this.log = log;
        }

        /// next_mask(): xorshift64*, wrapping, with GDScript's arithmetic >> on a negative int; at 0 it starts again
        /// at 0x2545F491.
        public long NextMask()
        {
            Masks++;
            long x = MaskState;
            unchecked
            {
                x ^= x << 13;
                x ^= x >> 7;
                x ^= x << 17;
            }
            MaskState = x != 0 ? x : 0x2545F491;
            return MaskState;
        }

        /// checksum(raw, mask): the low 62 bits of (raw * 0x9E3779B1) ^ (mask >> 7) ^ _salt (0x3FFFFFFFFFFFFFFF).
        public long Checksum(long raw, long mask) => unchecked((raw * 0x9E3779B1L) ^ (mask >> 7) ^ Salt) & 0x3FFFFFFFFFFFFFFF;

        /// flag(reason): a reason already in flags changes nothing; a new one is added, then push_warning and print
        /// report it and tampered is emitted.
        public void Flag(string reason)
        {
            if (Flags.Contains(reason))
                return;
            Flags.Add(reason);
            log?.Warn("[Guard] integrity check failed: " + reason);
            log?.Print("[LoneWolf] integrity flag: " + reason);
            Tampered?.Invoke(reason);
        }
    }
}
