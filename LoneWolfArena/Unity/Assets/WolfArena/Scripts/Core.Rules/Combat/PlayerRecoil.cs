// Combat lane: scripts/player.gd's recoil on main (041233d; the file's last commit 0e16f73), engine-free: the
// constants, _apply_recoil(w) and _process's easing of the climb and the kick, and current_spread()'s player part.
// Golden: Goldens/Combat/combat.json "recoil" (every gun's burst from the hip, aiming, crouched and prone, then the
// frames that ease it back) and "spread"; tests: Tests/Core.Rules/Combat/WeaponsGoldenTests.cs.
// UNITY ONLY: a gun kicks in the training ground as it kicks in a match, by the match server's numbers (combat.js applyRecoil,
// decayRecoil); player.gd's own stand behind Feel.OldKick (the names ending in _OLD, and the kick of the picture alone).
// Golden: Goldens/Match/recoil_vectors.json; tests: Tests/Net.Protocol/Match/PlayerRecoilGoldenTests.cs.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>
    /// The recoil, per gun (Weapons: recoil_v degrees a shot, x (1 + recoil_ramp x the shots of the burst so far, up to 14),
    /// x 0.8 through a sight, x 0.75 crouched, x 0.6 prone; recoil_h the random sideways part). Each shot adds CLIMB_SHARE of
    /// it to the climb (recoil_pitch, and the sideways part to recoil_yaw: the camera and the aim's line, so the bullets climb
    /// with the crosshair). The climb builds over a burst (it eases off at CLIMB_EASE for CLIMB_GAP s after each shot) and
    /// comes back down after that (CLIMB_RECOVER). The rest of it, RECOIL_KEEP, stays in the aim when no assist holds a target.
    /// Behind Feel.OldKick player.gd's: its shares and rates, and each shot also kicks the picture up by all of it (_punch:
    /// drawn only), back in about 0.15 s (PUNCH_RECOVER). Degrees for the recoil, radians for the aim.
    /// </summary>
    public sealed class PlayerRecoil
    {
        public const double CLIMB_SHARE = 0.8;
        public const double CLIMB_EASE = 3.5;          // 1/s while the gun fires on
        public const double CLIMB_RECOVER = 9.0;       // 1/s after that
        public const double CLIMB_GAP = 0.08;          // s after a shot the gun still counts as firing on
        public const double RECOIL_KEEP = 0.2;
        public const double CLIMB_SHARE_OLD = 0.6;     // (player.gd's, Feel.OldKick, down to PUNCH_RECOVER)
        public const double CLIMB_EASE_OLD = 0.8;
        public const double CLIMB_RECOVER_OLD = 7.0;
        public const double CLIMB_GAP_OLD = 0.2;
        public const double RECOIL_KEEP_OLD = 0.1;
        public const double PUNCH_RECOVER = 20.0;      // 1/s
        public const double SHOW_TOP_F = 0.8;          // the highest the climb takes a held crosshair (0 the chest, 1 the head band's bottom) ...
        public const double SHOW_HEAD = 0.5;           // ... and the most of the head band's height the spread round it may reach up into
        /// <summary>ASSIST.recoil_show: the share of the gun's climb the body hold lets show.</summary>
        public const double RECOIL_SHOW = 0.6;
        /// <summary>ASSIST.on_target_spread: the spread multiplier while the crosshair is on the target (full strength).</summary>
        public const double ON_TARGET_SPREAD = 0.35;
        public const double PITCH_MIN = -70.0;         // degrees (player.gd PITCH_MIN, PITCH_MAX)
        public const double PITCH_MAX = 62.0;

        /// <summary>recoil_pitch: the climb (degrees up), on the camera and the aim's line.</summary>
        public double Pitch;
        /// <summary>recoil_yaw: its sideways part (degrees).</summary>
        public double Yaw;
        /// <summary>_punch: the picture's kick of the last shots (degrees up, drawn only; 0 without Feel.OldKick).</summary>
        public double Punch;
        /// <summary>shake: the camera's shake.</summary>
        public double Shake;

        /// <summary>reset_for_round's recoil part.</summary>
        public void Reset()
        {
            Pitch = 0.0;
            Yaw = 0.0;
            Punch = 0.0;
            Shake = 0.0;
        }

        /// <summary>
        /// _apply_recoil(w) for a shot of `w` (after its on_fire: its burst counts this shot): the kick, the climb and
        /// its sideways part (rng.randf_range(-recoil_h, recoil_h)). `held` (_assist_engaged(): firing with the assist on
        /// a target, not dragged over its head) lets only RECOIL_SHOW of the climb show and, with `heldCapDeg` not NaN
        /// (the body hold: rad_to_deg(max(_climb_top() - max(_hold_f, 0) x neck, 0)), not while a drag headshot holds the
        /// head), never more than that; not held, RECOIL_KEEP of the kick stays in `aimPitch` (radians, clamped to
        /// PITCH_MIN..PITCH_MAX). Returns whether the shot vibrates the phone (Game.vibrate(25, "shooting"): a shotgun or
        /// a sniper rifle).
        /// </summary>
        public bool Apply(WeaponState w, bool ads, Stance stance, Pcg32 rng, bool held, double heldCapDeg, ref double aimPitch)
        {
            WeaponDef d = w.Def;
            double k = 1.0;
            if (ads)
                k *= 0.8;
            if (stance == Stance.Crouch)
                k *= 0.75;
            else if (stance == Stance.Prone)
                k *= 0.6;
            double ramp = 1.0 + d.RecoilRamp * GMath.Minf(w.Burst, 14);
            double kick = d.RecoilV * ramp * k;
            bool old = Feel.OldKick;
            if (old)
                Punch = GMath.Minf(Punch + kick, 8.0);
            double climb = kick * (old ? CLIMB_SHARE_OLD : CLIMB_SHARE);
            double side = rng.RandfRange(-d.RecoilH, d.RecoilH) * k;
            if (held)
            {
                climb *= RECOIL_SHOW;
                side *= RECOIL_SHOW;
            }
            Pitch += climb;
            Yaw += side;
            if (held && !double.IsNaN(heldCapDeg))
                Pitch = GMath.Minf(Pitch, heldCapDeg);
            if (!held)
                aimPitch = GMath.Clampf(aimPitch + GMath.DegToRad(kick * (old ? RECOIL_KEEP_OLD : RECOIL_KEEP)), GMath.DegToRad(PITCH_MIN), GMath.DegToRad(PITCH_MAX));
            Shake = GMath.Minf(Shake + (d.Pellets > 1 ? 0.35 : 0.1), 0.7);
            return d.Pellets > 1 || d.Class == "SNIPER";
        }

        /// <summary>
        /// _process's recoil lines for a frame of `delta` s: the climb and its sideways part ease back (CLIMB_EASE while
        /// the gun fires on, `sinceShot` under CLIMB_GAP, else CLIMB_RECOVER), the kick at PUNCH_RECOVER, the shake at
        /// 2.5 a second.
        /// </summary>
        public void Ease(double sinceShot, double delta)
        {
            double rate = Feel.OldKick ? (sinceShot < CLIMB_GAP_OLD ? CLIMB_EASE_OLD : CLIMB_RECOVER_OLD)
                : (sinceShot > CLIMB_GAP ? CLIMB_RECOVER : CLIMB_EASE);
            double rec = 1.0 - Math.Exp(-rate * delta);
            Pitch = GMath.Lerp(Pitch, 0.0, rec);
            Yaw = GMath.Lerp(Yaw, 0.0, rec);
            Punch = GMath.Lerp(Punch, 0.0, 1.0 - Math.Exp(-PUNCH_RECOVER * delta));
            Shake = GMath.Maxf(Shake - delta * 2.5, 0.0);
        }

        /// <summary>
        /// player.gd current_spread() over fighter.gd's (`fighterSpread`, of weapon `w`): on the target with the assist on
        /// (`onTargetAssisted`) the spray's growth counts a quarter and the cone shrinks with the assist's strength
        /// (`assistStrength`, ON_TARGET_SPREAD at full); a single bullet after a pause (since_shot over 0.35 s) goes with
        /// half the cone ("the first bullet after a pause goes where the crosshair is").
        /// </summary>
        public static double PlayerSpread(double fighterSpread, WeaponState w, bool onTargetAssisted, double assistStrength)
        {
            double s = fighterSpread;
            if (onTargetAssisted)
                s = (s - w.Bloom * 0.75) * GMath.Lerp(1.0, ON_TARGET_SPREAD, assistStrength);
            if (w.Def.Pellets == 1 && w.SinceShot > 0.35)
                s *= 0.5;
            return s;
        }
    }
}
