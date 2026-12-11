// Chars lane: character_model.gd's per-tick API (update_locomotion with _track_landing, _stance_clips, _update_carry,
// _update_lean; gun_up, raise_gun, on_fire, on_jump, standing_up, land_dip) over its AnimationTree (CharacterAnimTree),
// engine-free. The Unity CharacterModel calls it from the fighter's physics tick, as fighter.gd calls the model's, and
// gives it what it reads from the scene: the clock (Time.get_ticks_msec() / 1000.0), the model's yaw and the stride.
using System;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Character
{
    public sealed class CharacterLocomotion
    {
        public readonly CharacterAnimTree Tree = new CharacterAnimTree();

        /// _run_authored: the tree's runs are the runx_* cycles.
        public double RunAuthored = CharacterGait.RUNX_AUTHORED;

        // ---------------------------------------------------------------- set by the fighter and the model

        /// fighter.gd: model.sprint = sprinting.
        public bool Sprint;

        /// fighter.gd: model.aiming = ads (scoped in: the gun up).
        public bool Aiming;

        /// weapon_id != "": a gun in the hands (equip_weapon); false: the fists (empty_hands).
        public bool HasWeapon;

        /// _healing (play_heal).
        public bool Healing;

        /// _stride_phase(): 0..1, which fist leads (0 = the left one), from the feet; the model sets it before each
        /// tick (0.5 without feet).
        public double StridePhase = 0.5;

        // ---------------------------------------------------------------- read by the model

        /// _lean: the roll (rad) of the model into turns (root_scene.rotation.z).
        public double Lean => lean;

        /// _sprint_lean: rad the chest bends forward at a sprint (aim_mod.kick = _kick - _sprint_lean).
        public double SprintLean => sprintLean;

        /// _kick: the recoil's pitch kick (rad).
        public double Kick => kick;

        /// _carry: 0 = the aim pose, 1 = the gun carried low.
        public double Carry => carry;

        /// _carry_gun: how far the gun follows the hand instead of the aim (carry, sprint).
        public double CarryGun => carryGun;

        public double SprintAmount => sprintAmt;
        public double ProneAmount => proneAmt;
        public double Speed => speed;
        public bool Dead => dead;

        // ---------------------------------------------------------------- state (character_model.gd's)

        GVec2 loco = GVec2.ZERO;
        double speed;
        double crouchAmt, proneAmt, air, healAmt, fistsAmt;
        double fwdSign = 1.0;
        double airTime, landLeft, landPeak;
        bool dead;
        double kick, lean, sprintLean;
        double lastYaw = double.PositiveInfinity;
        double readyUntil, carry, carryGun, sprintAmt;
        bool jumped, wasFloor = true, landClip;
        int lastStance = -1;
        double proneUpUntil;

        /// setup(): the gun up for the first half second (the first frames learn the aim pose's grip).
        public void Setup(double now)
        {
            readyUntil = now + 0.5;
        }

        /// update_locomotion(): v = the local velocity (m/s, x right, y forward), once per physics tick. `yaw` is the
        /// model's global rotation.y (rad, Godot's), for the lean into turns.
        public void UpdateLocomotion(GVec2 v, Stance stance, bool onFloor, double delta, double now, double yaw)
        {
            if (dead)
                return;
            double sp = v.Length();
            double ease = 1.0 - Math.Exp(-10.0 * delta);
            speed = GMath.Lerp(speed, sp, ease);
            GVec2 dir = sp > 0.05 ? v / (float)sp : GVec2.ZERO;
            loco = loco.Lerp(dir * (float)CharacterGait.GaitWeight(sp, stance, RunAuthored), (float)ease);
            // Crouch-walk and crawl only have a forward cycle: backing up plays it backwards (no moonwalk); the sign
            // eases through 0, so a reversal slows the legs down instead of popping them.
            if (sp > 0.15)
                fwdSign = GMath.MoveToward(fwdSign, v.y < -0.3 * sp ? -1.0 : 1.0, delta * 6.0);
            TrackLanding(onFloor, delta);
            StanceClips(stance, onFloor, now);
            crouchAmt = GMath.MoveToward(crouchAmt, stance == Stance.Crouch ? 1.0 : 0.0, delta * 5.0);
            proneAmt = GMath.MoveToward(proneAmt, stance == Stance.Prone ? 1.0 : 0.0, delta * 2.6);
            air = GMath.MoveToward(air, onFloor ? 0.0 : 1.0, delta * 6.0);
            healAmt = GMath.MoveToward(healAmt, Healing ? 1.0 : 0.0, delta * 4.0);
            UpdateCarry(stance, onFloor, delta, now);
            CharacterAnimTree t = Tree;
            t.LocoPosition = loco;
            // (standing, the crouch space only shows through a landing dip: its idle, bent knees)
            t.CrouchPosition = crouchAmt > 0.02 ? loco : GVec2.ZERO;
            t.PronePosition = CharacterGait.GaitWeight(speed, Stance.Prone, RunAuthored);
            t.CrouchBlend = Math.Max(crouchAmt, landClip ? 0.0 : LandDip());
            t.ProneBlend = proneAmt;
            t.AirBlend = air;
            // The feet cover the real speed (any weapon class, the fists, walk to sprint).
            t.LocoScale = CharacterGait.GaitScale(speed, Stance.Stand, RunAuthored);
            t.CrouchScale = CharacterGait.GaitScale(speed, Stance.Crouch, RunAuthored) * fwdSign;
            t.ProneScale = CharacterGait.GaitScale(speed, Stance.Prone, RunAuthored) * fwdSign;
            t.IdleCarry = carry;
            t.SprintBlend = sprintAmt;
            t.SprintScale = GMath.Clampf(speed / CharacterGait.SPRINT_AUTHORED, 0.5, 1.6);
            t.CarryBlend = carry * Math.Max(CharacterGait.GaitWeight(speed, Stance.Stand, RunAuthored), air) * (1.0 - sprintAmt);
            t.CarrySwing = StridePhase;
            t.HealBlend = healAmt;
            fistsAmt = GMath.MoveToward(fistsAmt, (HasWeapon ? 0.0 : 1.0) * (1.0 - proneAmt), delta * 6.0);
            t.FistsBlend = fistsAmt;
            t.FistsMove = GMath.Clampf(speed / 1.5, 0.0, 1.0);
            t.FistsSwing = StridePhase;
            kick = GMath.MoveToward(kick, 0.0, delta * 0.6);
            UpdateLean(delta, onFloor, yaw);
        }

        /// _update_carry(): the hip carry and the sprint layer (READY_HOLD, sprint_fwd): the arms ease down to the carry
        /// (about 0.35 s) and snap up to the aim (about 0.1 s); the gun follows the hand while carried.
        void UpdateCarry(Stance stance, bool onFloor, double delta, double now)
        {
            bool up = GunUp(now);
            bool standing = stance == Stance.Stand && HasWeapon && !Healing && !StandingUp(now);
            double want = up || !standing ? 0.0 : 1.0;
            carry = GMath.MoveToward(carry, want, delta * (want > carry ? 3.0 : 10.0));
            bool sprintOn = Sprint && standing && onFloor && speed > FighterMotion.RUN_SPEED * 0.8;
            sprintAmt = GMath.MoveToward(sprintAmt, sprintOn ? 1.0 : 0.0, delta * (sprintOn ? 4.0 : 6.0));
            carryGun = up ? 0.0 : Math.Max(carry, sprintAmt);
        }

        /// gun_up(): the gun is up in the aim pose (a shot within READY_HOLD s, scoped in), not carried low.
        public bool GunUp(double now) => Aiming || now < readyUntil;

        /// raise_gun(): up with the gun now (a shot, FIRE): it stays up READY_HOLD s.
        public void RaiseGun(double now)
        {
            readyUntil = now + CharacterGait.READY_HOLD;
            carryGun = 0.0;
        }

        /// on_fire() (its tree part): the gun up and a kick.
        public void OnFire(double now)
        {
            RaiseGun(now);
            kick = Math.Min(kick + 0.035, 0.09);
        }

        /// play_death() (its state part): the locomotion stops (the death clip plays outside the tree).
        public void Die()
        {
            dead = true;
        }

        /// revive() (its state part): on its feet again, the gun up for half a second.
        public void Revive(double now)
        {
            dead = false;
            readyUntil = now + 0.5;
        }

        /// on_jump(): the take-off.
        public void OnJump()
        {
            jumped = true;
            Tree.SeekJump(0.0);
            air = Math.Max(air, 0.5);            // (the take-off is short: no slow fade into it)
        }

        /// _update_lean(): the lean into turns and the sprint's forward bend.
        void UpdateLean(double delta, bool onFloor, double yaw)
        {
            double rate = double.IsInfinity(lastYaw) || delta <= 0.0 ? 0.0 : GMath.Wrapf(yaw - lastYaw, -Math.PI, Math.PI) / delta;
            lastYaw = yaw;
            double run = GMath.Clampf((speed - 2.0) / 2.6, 0.0, 1.0) * (1.0 - crouchAmt) * (1.0 - proneAmt) * (onFloor ? 1.0 : 0.4);
            double want = GMath.Clampf(-rate * CharacterGait.LEAN_PER_TURN * run, -CharacterGait.LEAN_MAX, CharacterGait.LEAN_MAX);
            lean = GMath.Lerp(lean, want, 1.0 - Math.Exp(-8.0 * delta));
            sprintLean = GMath.MoveToward(sprintLean, Sprint ? CharacterGait.SPRINT_LEAN * run : 0.0, delta * 0.8);
        }

        /// _track_landing(): counts the time off the floor; touching down after a real fall starts the landing dip
        /// (or, slow, jump_land).
        void TrackLanding(bool onFloor, double delta)
        {
            if (!onFloor)
            {
                airTime += delta;
                return;
            }
            if (airTime >= CharacterGait.LAND_MIN_AIR)
            {
                landLeft = CharacterGait.LAND_TIME;
                landPeak = GMath.Clampf(0.2 + airTime * 0.45, 0.25, 0.6);
                landClip = speed < CharacterGait.LAND_CLIP_MAX_SPEED;
                if (landClip)
                    Tree.Fire(CharacterAnimTree.ShotJumpLand);
            }
            airTime = 0.0;
            landLeft = Math.Max(landLeft - delta, 0.0);
            if (landLeft <= 0.0)
                landClip = false;
        }

        /// _stance_clips(): the jump's fall part when the body leaves the ground without a jump; the stand-up from
        /// prone (faded out early when the fighter moves on, changes stance or raises the gun).
        void StanceClips(Stance stance, bool onFloor, double now)
        {
            if (wasFloor && !onFloor && !jumped)
                Tree.SeekJump(CharacterGait.JUMP_FALL);
            if (onFloor)
                jumped = false;
            wasFloor = onFloor;
            if (lastStance == (int)Stance.Prone && stance == Stance.Stand && speed < CharacterGait.PRONE_UP_MAX_SPEED)
            {
                Tree.Fire(CharacterAnimTree.ShotProneUp);
                proneUpUntil = now + Tree.ClipLength(CharacterAnimTree.ProneUp);
            }
            else if (now < proneUpUntil && (speed > CharacterGait.PRONE_UP_MAX_SPEED || stance != Stance.Stand || GunUp(now)))
            {
                Tree.FadeOut(CharacterAnimTree.ShotProneUp);
                proneUpUntil = 0.0;
            }
            lastStance = (int)stance;
        }

        /// standing_up(): getting up from prone (prone_up playing).
        public bool StandingUp(double now) => now < proneUpUntil;

        /// land_dip(): 0..~0.6, how far the knees give right now (a smooth bump over LAND_TIME).
        public double LandDip()
        {
            if (landLeft <= 0.0)
                return 0.0;
            return landPeak * Math.Sin(Math.PI * (1.0 - landLeft / CharacterGait.LAND_TIME));
        }
    }
}
