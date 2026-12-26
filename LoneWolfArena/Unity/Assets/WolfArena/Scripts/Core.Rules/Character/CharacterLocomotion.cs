// Chars lane: character_model.gd's per-tick API (update_locomotion with _track_landing, _stance_clips, _update_carry,
// the hands' follow and hold; gun_up, raise_gun, on_fire, on_punch, on_jump, play_reload, play_heal,
// play_swap, play_hit, play_throw, play_death, revive, standing_up, land_dip, arms_up) over its AnimationTree
// (CharacterAnimTree), engine-free. The Unity CharacterModel calls it from the fighter's physics tick, as fighter.gd
// calls the model's, and gives it what it reads from the scene: the clock (Time.get_ticks_msec() / 1000.0), the model's
// yaw and the stride. What it decides for the scene (the gun shown, the hands' hold on it, a swap's gun due, the aim
// modifier's kick and pitch scale) the model reads back.
using System;
using System.Collections.Generic;
using WolfArena.Core.Rules.Combat;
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

        /// weapon_id: the model of the gun in the hands (equip_weapon), "" for the fists (empty_hands).
        public string WeaponId = "";

        /// weapon_id != "": a gun in the hands; false: the fists.
        public bool HasWeapon => WeaponId.Length > 0;

        /// show_weapon: false in the lobby, the results and the victory (setup's with_weapon, play_victory, play_lobby).
        public bool ShowWeapon = true;

        /// _healing (play_heal).
        public bool Healing;

        /// _stride_phase(): 0..1, which fist leads (0 = the left one), from the feet; the model sets it before each
        /// tick (0.5 without feet).
        public double StridePhase = 0.5;

        // ---------------------------------------------------------------- read by the model

        /// How he leans, sinks and turns his hips as he runs, starts, stops and turns (the Godot game had a roll into turns
        /// and a bend of the chest at a sprint).
        public readonly CharacterWeight Weight = new CharacterWeight();

        /// What he does with his gun besides holding it: on the back, changed for another, in the left hand for a throw.
        public readonly GunWork Work = new GunWork();

        /// The flinch of a hit (rad off the trunk's lean).
        public readonly Flinch Flinch = new Flinch();

        /// The gun being loaded, and the bolt after a shot (what each hand does at it).
        public readonly GunLoading Loading = new GunLoading();

        /// _kick: the recoil's pitch kick (rad).
        public double Kick => kick;

        /// _carry: 0 = the aim pose, 1 = the gun carried low.
        public double Carry => carry;

        /// How far the gun is up at the shoulder (1) from low across the chest (0): up within RAISE_TIME, down softly ...
        public double Raised => raised;

        /// ... and as it is drawn: before a wall he has it down (how far, 0 .. 1: CharacterModel.Wall.cs).
        public double GunRaised => raised * (1.0 - PulledIn);
        public double PulledIn;

        public double SprintAmount => sprintAmt;
        public double ProneAmount => proneAmt;

        /// How far his left hand is off the gun and at the floor (0 to 1): on his way down to it, and on his way up again.
        public double HandDown => GunWork.Smooth(handDown);

        public double CrouchAmount => crouchAmt;
        public double HealAmount => healAmt;
        public double Speed => speed;

        /// How he goes over the floor, as the last tick had it (m/s: to his right, ahead).
        public GVec2 Velocity { get; private set; }

        public bool Dead => dead;

        /// tree.active: the tree poses the body (false while a clip outside it does: death, the victory, the lobby).
        public bool TreeActive => treeActive;

        /// hold_ik.weight: how far both hands are on the gun (GunHoldIK), eased in and out; Work takes one off it.
        public double HoldWeight => holdWeight;

        /// aim_mod.kick: the recoil's kick (rad, about the model's right).
        public double AimKick => aimKick;

        /// On the floor at the last tick.
        public bool OnFloor => wasFloor;

        /// aim_mod.pitch_scale: less bend prone (the body already lies on the ground), the gun carried low or pumping in
        /// a sprint (the chest hardly follows the camera's pitch).
        public double PitchScale => pitchScale;

        /// The last jab was with the left hand (the next one is the right).
        public bool PunchLeft => punchLeft;

        // ---------------------------------------------------------------- state (character_model.gd's)

        GVec2 loco = GVec2.ZERO;
        double speed, aside;            // (aside: 0 as he runs ahead or back .. 1 as he runs to a side, or half way to it)
        double crouchAmt, proneAmt, handDown, air, gunAir, healAmt, fistsAmt;
        double fwdSign = 1.0;
        double airTime, landLeft, landPeak;
        bool dead;
        double kick;
        double readyUntil, carry, sprintAmt;
        double askedAt = double.NegativeInfinity, shotAt = double.NegativeInfinity;     // the last raise of the gun, the last shot
        double raised = 1.0, raiseRate, busy;
        bool jumped, sneaks, wasFloor = true;
        int lastStance = -1;
        double proneUpUntil, kneels = 1.0;
        bool treeActive = true;
        double nextFlinch, holdWeight;
        double aimKick, pitchScale = 1.0;
        bool punchLeft = true;
        string pendingEquip;            // _pending_equip: swapped in at the lowest point of the swap clip (null: none)
        double equipAt;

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
            Velocity = v;
            double ease = 1.0 - Math.Exp(-10.0 * delta);
            speed = GMath.Lerp(speed, sp, ease);
            if (sp > 0.15)                  // (stopping he keeps it: it goes with his run)
                aside = GMath.Lerp(aside, Math.Min(Math.Abs(v.x) / sp * 1.42, 1.0), ease);
            TrackLanding(onFloor, delta, now);
            StanceClips(stance, onFloor, now);
            crouchAmt = GMath.MoveToward(crouchAmt, stance == Stance.Crouch ? 1.0 : 0.0, delta / CharacterGait.CROUCH_TIME);
            proneAmt = GMath.MoveToward(proneAmt, stance == Stance.Prone ? 1.0 : 0.0, delta / CharacterGait.PRONE_TIME);
            air = GMath.MoveToward(air, onFloor ? 0.0 : 1.0, delta * (onFloor ? Weight.LandFade : 6.0));
            gunAir = GMath.MoveToward(gunAir, onFloor ? 0.0 : 1.0, delta * 6.0);
            healAmt = GMath.MoveToward(healAmt, Healing ? 1.0 : 0.0, delta * 4.0);
            UpdateCarry(stance, onFloor, delta, now);
            UpdateHand(stance, onFloor, delta, now);
            Weight.Step(v, yaw, onFloor, crouchAmt, proneAmt, raised, sprintAmt, delta, busy);
            // The legs' cycles go the way he runs as the hips have it, which turn toward it (Weight).
            GVec2 dir = sp > 0.05 ? Weight.InHips(v / (float)sp) : GVec2.ZERO;
            loco = loco.Lerp(dir * (float)CharacterGait.GaitWeight(sp, stance, RunAuthored), (float)ease);
            // Crouch-walk and crawl only have a forward cycle: backing up plays it backwards (no moonwalk); the sign
            // eases through 0, so a reversal slows the legs down instead of popping them.
            if (sp > 0.15)
                fwdSign = GMath.MoveToward(fwdSign, Weight.Backward ? -1.0 : 1.0, delta * 6.0);
            if (treeActive)
                SetTree(delta, now);
            kick = GMath.MoveToward(kick, 0.0, delta * 0.6);
            aimKick = kick;
            // (the gun low or pumping in a sprint: the chest hardly follows the camera's pitch)
            pitchScale = (1.0 - 0.7 * proneAmt) * (1.0 - 0.8 * Math.Max(carry, sprintAmt));
            Work.Step(pendingEquip != null, Healing, delta, now);
            Flinch.Step(delta);
            bool loading = Loading.On;
            Loading.Step(delta, now, Work.InHands);
            if (loading && !Loading.On && Tree.ShotActive(CharacterAnimTree.ShotReload))
                Tree.FadeOut(CharacterAnimTree.ShotReload);     // (rounds left: done before the clip is)
            // Both hands on the gun, low or up, standing, running or lying; not with no gun in them (between the one on his
            // back and his fists the hand has a long way).
            holdWeight = GMath.MoveToward(holdWeight, GunShown() ? 1.0 : 0.0, delta * (Work.Stow > 0.0 ? 6.0 : 8.0));
        }

        // The tree's parameters (only while it poses the body: a clip outside it leaves them where they were).
        void SetTree(double delta, double now)
        {
            CharacterAnimTree t = Tree;
            t.LocoPosition = loco;
            // (standing, the crouch space only shows through a landing dip, and on the way to the floor: its idle, bent knees)
            t.CrouchPosition = loco * (float)GunWork.Smooth(crouchAmt * 2.0);
            // (off the floor into a run: up from the way he lay, not over a crawl)
            if (lastStance == (int)Stance.Prone)
                t.PronePosition = CharacterGait.GaitWeight(speed, Stance.Prone, RunAuthored);
            // (down to the floor and up from it over a bent knee, not like a plank; every way with a soft start and end)
            // (while prone_up gets him up he does without the knee, which comes and goes as the clip does)
            kneels = GMath.MoveToward(kneels, StandingUp(now) ? 0.0 : 1.0, delta / CharacterGait.KNEEL_FADE);
            double lying = GunWork.Smooth(proneAmt), kneel = kneels * CharacterGait.KNEEL * Math.Sin(Math.PI * proneAmt);
            t.CrouchBlend = Math.Max(Math.Max(GunWork.Smooth(crouchAmt), kneel), LandDip());
            t.ProneBlend = lying;
            t.AirBlend = air;
            t.JumpScale = Weight.JumpScale(t.ClipTime(CharacterAnimTree.JumpAir));
            // The feet cover the real speed (any weapon class, the fists, walk to sprint).
            t.LocoScale = CharacterGait.GaitScale(speed, Stance.Stand, RunAuthored);
            t.CrouchScale = CharacterGait.GaitScale(speed, Stance.Crouch, RunAuthored) * fwdSign;
            // (on his way down and up again his legs crawl the slower the higher he is: his body's way is enough for a picture)
            t.ProneScale = CharacterGait.GaitScale(speed, Stance.Prone, RunAuthored, proneAmt) * fwdSign;
            t.IdleCarry = 0.0;
            t.SprintBlend = sprintAmt;
            t.SprintScale = GMath.Clampf(speed / CharacterGait.SPRINT_AUTHORED, 0.5, 1.6);
            if (Weight.StepsOff)
                t.LegsFrom(CharacterGait.STEP_OFF);
            if (!Weight.Off)            // (the clips alone, as the Godot game drew them, keep their own step)
                t.KeepStep();
            // (a gun in the hands: the arms and the fingers of the aim clip under every gait, for the hold to bend from; lying,
            // the clips' own)
            t.CarryBlend = HasWeapon ? 1.0 - proneAmt : 0.0;
            t.CarrySwing = 0.0;
            t.HealBlend = healAmt;
            fistsAmt = GMath.MoveToward(fistsAmt, (HasWeapon ? 0.0 : 1.0) * (1.0 - proneAmt), delta * 6.0);
            t.FistsBlend = fistsAmt;
            t.FistsMove = GMath.Clampf(speed / 1.5, 0.0, 1.0);
            t.FistsSwing = StridePhase;
        }

        /// weapon_node.visible as update_locomotion sets it: a gun in the hands, shown (not the lobby, the results, the
        /// victory), not dead.
        public bool GunShown() => HasWeapon && ShowWeapon && !dead;

        /// arms_up(): the gun is up at the shoulder (not low, not on the way up, not on the back or in one hand).
        public bool ArmsUp() => raised > 0.985 && Work.InHands && Loading.Placed <= 0.0;

        /// Where the lowered gun is on the body (GunHold.Low) at this gait and in this stance.
        public GunPlace LowGun(bool stock) => GunHold.Low(stock,
            (float)CharacterGait.GaitWeight(speed, Stance.Stand, RunAuthored), (float)sprintAmt, (float)crouchAmt, (float)gunAir,
            (float)(StridePhase * 2.0 - 1.0), (float)aside);

        /// How much he just stands there (1 .. 0 as he runs, sprints, is crouched or in the air), by the lowered gun's own shares.
        public double Quiet => (1.0 - GMath.Clampf(CharacterGait.GaitWeight(speed, Stance.Stand, RunAuthored), 0.0, 1.0)) * (1.0 - sprintAmt)
            * (1.0 - crouchAmt) * (1.0 - gunAir);

        /// The start of update_locomotion: a swap's gun due now (the old one is on the back; never while dead).
        /// True gives the model to put in the hands (equip_weapon), and forgets it.
        public bool TakeDueEquip(double now, out string model)
        {
            model = null;
            if (dead || pendingEquip == null || now < equipAt)
                return false;
            model = pendingEquip;
            pendingEquip = null;
            Work.Left();
            return true;
        }

        /// equip_weapon(model)'s state part: a gun put in the hands now cancels a swap still on its way (a swap started
        /// just before a death would otherwise land after the next round's loadout).
        public void Equip(string model)
        {
            pendingEquip = null;
            Loading.Reset();
            WeaponId = model ?? "";
            Work.Equip(HasWeapon);
        }

        /// The swap still on its way (null: none).
        public string PendingEquip => pendingEquip;

        /// on_punch() (its tree part): a jab, the right and left hand in turn (from a guard before the chin).
        public void OnPunch(double now)
        {
            RaiseGun(now);
            kick = Math.Min(kick + 0.08, 0.14);
            punchLeft = !punchLeft;
            if (treeActive)
                Tree.Fire(punchLeft ? CharacterAnimTree.ShotPunchL : CharacterAnimTree.ShotPunchR);
        }

        /// play_reload(seconds): the upper-body reload stretched to the weapon's reload time. Its clip only keeps the time: the
        /// hands load the gun in its own way (GunLoading; the model draws that and not the clip). `over`: the share of the seconds
        /// at which it is done (rounds left in the magazine: nobody pulls the bolt).
        public void PlayReload(double seconds, double now, double over = 1.0)
        {
            if (!treeActive)
                return;
            double length = Tree.ClipLength(CharacterAnimTree.Reload);
            Tree.ShotScale[CharacterAnimTree.ShotReload] = GMath.Clampf(length / Math.Max(seconds, 0.3), 0.4, 3.0);
            Tree.Fire(CharacterAnimTree.ShotReload);
            Loading.Begin(HasWeapon ? GunLoads.Of(WeaponId) : null, seconds, now, over);
        }

        /// play_heal(on): the heal's loop on the upper body (the kit in the left hand: the model's), the gun on the back. A
        /// heal ends a reload (Fighter.start_heal cancels it).
        public void PlayHeal(bool on, double now)
        {
            Healing = on;
            if (on && treeActive)
                StopReload();
        }

        /// play_swap(model, seconds): the gun in the hands goes to the back and the new one comes from there (a handgun: from
        /// the hip) in the weapon's equip time ("" = the fists). True: the model goes in the hands now (no tree, or from the
        /// fists: it is taken from the back); false: it waits until the old one is on the back (TakeDueEquip).
        public bool PlaySwap(string model, double seconds, double now)
        {
            model = model ?? "";
            pendingEquip = null;
            if (!treeActive || (WeaponId.Length == 0 && model.Length == 0))
                return true;
            StopReload();
            if (WeaponId.Length == 0)
            {
                Work.Take(seconds, now);
                return true;
            }
            pendingEquip = model;
            equipAt = now + Work.Leave(seconds, now);
            return false;
        }

        /// <summary>A reload is given up: something else needs the hands, or he is down.</summary>
        public void StopReload()
        {
            if (Tree.ShotActive(CharacterAnimTree.ShotReload))
                Tree.FadeOut(CharacterAnimTree.ShotReload);
            Loading.Stop();
        }

        /// play_hit(): a short flinch of the trunk away from the shot (at most one each FLINCH_GAP s), both hands on the gun.
        /// `ahead` and `right`: the way the shot flies as he faces (0, 0: not known). True when it flinched.
        public bool PlayHit(double now, double ahead = 0.0, double right = 0.0)
        {
            if (dead || now < nextFlinch || !treeActive)
                return false;
            nextFlinch = now + CharacterGait.FLINCH_GAP;
            Flinch.Hit(ahead, right);
            return true;
        }

        /// play_throw(): the throw on the right arm; the left hand keeps the gun before the chest.
        public void PlayThrow(double now)
        {
            if (!treeActive)
                return;
            Tree.Fire(CharacterAnimTree.ShotThrow);
            Work.Throw(Tree.ClipLength(CharacterAnimTree.Throw) * 0.85, now);
        }

        /// A clip outside the tree takes the body over (play_death, play_victory, play_lobby: tree.active = false).
        public void StopTree()
        {
            treeActive = false;
            Loading.Reset();
        }

        /// _update_carry(): the gun down across the chest READY_HOLD s after the last shot (SPRINT_HOLD when he sprints on),
        /// softly, and up again fast (it is at the shoulder when the first bullet leaves); the sprint's own legs. It is up all
        /// the while he walks in a crouch, and from a jump's take-off until he is down again. Lying it is up; on his way down
        /// to the floor (PRONE_LOW) and up from it it is low.
        void UpdateCarry(Stance stance, bool onFloor, double delta, double now)
        {
            bool standing = stance == Stance.Stand && HasWeapon && !Healing && !StandingUp(now);
            bool sprintOn = Sprint && standing && onFloor && speed > FighterMotion.RUN_SPEED * 0.8;
            // (a sprint takes the gun down with it: the chest turns so far in it that the left hand would come off a gun at the
            // shoulder)
            if (sprintOn && now >= askedAt + CharacterGait.SPRINT_HOLD)
                readyUntil = Math.Min(readyUntil, now);
            sneaks = stance == Stance.Crouch && onFloor && speed > (sneaks ? CharacterGait.SNEAKS_NOT : CharacterGait.SNEAKS);
            bool up = (GunUp(now) || sneaks || (jumped && !onFloor)) && !Work.Away && pendingEquip == null;
            bool low = !up && HasWeapon && (stance != Stance.Prone || proneAmt < CharacterGait.PRONE_LOW);
            Raise(low ? 0.0 : 1.0, delta, GunUp(now) ? CharacterGait.RAISE_TIME : CharacterGait.READY_TIME);
            carry = 1.0 - raised;
            // (fists have no low and no high: a punch has them)
            busy = HasWeapon ? raised : GMath.MoveToward(busy, GunUp(now) ? 1.0 : 0.0, delta / CharacterGait.RAISE_TIME);
            sprintOn &= low;
            sprintAmt = GMath.MoveToward(sprintAmt, sprintOn ? 1.0 : 0.0, delta * (sprintOn ? CharacterGait.SPRINT_IN : CharacterGait.SPRINT_OUT));
        }

        // His left hand goes to the floor before him on his way down and pushes him up from it; a shot, a throw or a reload has it
        // back at the gun.
        void UpdateHand(Stance stance, bool onFloor, double delta, double now)
        {
            bool reach = stance == Stance.Prone ? proneAmt > CharacterGait.HAND_FROM && proneAmt < CharacterGait.HAND_TO
                : StandingUp(now) ? proneUpUntil - now > (1.0 - CharacterGait.HAND_UP) * CharacterGait.PRONE_UP_TIME
                : proneAmt > 1.0 - CharacterGait.HAND_UP;
            bool gun = GunUp(now);
            reach &= HasWeapon && onFloor && !gun && !Healing && Work.InHands && !Loading.On && pendingEquip == null;
            handDown = GMath.MoveToward(handDown, reach ? 1.0 : 0.0,
                delta / (gun ? CharacterGait.HAND_SHOT : reach && stance != Stance.Prone ? CharacterGait.HAND_NEAR : CharacterGait.HAND_TIME));
        }

        // up: within `takes` s, with a soft start and a soft end (from where it is on its way down too); down: the same more
        // slowly (a critically damped spring), LOWER_TIME for nearly all of the way
        void Raise(double goal, double delta, double takes)
        {
            if (goal > raised)
            {
                raiseRate = 0.0;
                double t = 0.5 - Math.Sin(Math.Asin(1.0 - 2.0 * raised) / 3.0) + delta / takes;
                raised = t >= 0.999 ? goal : GunWork.Smooth(t);
                return;
            }
            double w = 5.8 / CharacterGait.LOWER_TIME, x = raised - goal;
            double e = Math.Exp(-w * delta), k = (raiseRate + w * x) * delta;
            raised = goal + (x + k) * e;
            raiseRate = (raiseRate - w * k) * e;
            if (raised - goal < 0.002)
            {
                raised = goal;
                raiseRate = 0.0;
            }
        }

        /// gun_up(): the gun is up in the aim pose (a shot within READY_HOLD s, scoped in), not carried low.
        public bool GunUp(double now) => Aiming || now < readyUntil;

        /// raise_gun(): up with the gun now (a shot, FIRE): it stays up READY_HOLD s.
        public void RaiseGun(double now)
        {
            readyUntil = Math.Max(readyUntil, now + CharacterGait.READY_HOLD);
            askedAt = now;
            Work.Ask();
        }

        /// How long (s) the gun stays up after a shot that came `gap` s after the one before: long enough for the next one of a
        /// row, so that a slow gun does not go down and up again between two (0: no row, READY_HOLD alone).
        public static double InARow(double gap) => gap > 0.0 && gap <= CharacterGait.ROW_GAP ? gap * CharacterGait.ROW_HOLD : 0.0;

        // How long (s) each gun stays up after one shot: READY_HOLD, a slow one until its next shot could leave it, one whose bolt
        // he works by hand until READY_HOLD after it is shut.
        static readonly Dictionary<string, double> OneShot = OneShots();

        static Dictionary<string, double> OneShots()
        {
            var holds = new Dictionary<string, double>();
            foreach (WeaponDef gun in Weapons.DEFS.Values)
                if (gun.Model.Length > 0)
                    holds[gun.Model] = GunLoads.Of(gun.Model)?.WorkedByHand == true ? GunLoading.CYCLE + CharacterGait.READY_HOLD
                        : Math.Max(CharacterGait.READY_HOLD, gun.Interval > CharacterGait.READY_HOLD ? InARow(gun.Interval) : 0.0);
            return holds;
        }

        /// How long (s) this gun (its model) stays at the shoulder after a shot that stands for itself.
        public static double AfterAShot(string model) => OneShot.TryGetValue(model, out double s) ? s : CharacterGait.READY_HOLD;

        /// on_fire() (its tree part): the gun up and a kick; a bolt gun's bolt is worked after it.
        public void OnFire(double now)
        {
            RaiseGun(now);
            readyUntil = Math.Max(readyUntil, now + Math.Max(AfterAShot(WeaponId), InARow(now - shotAt)));
            shotAt = now;
            Loading.Shot(HasWeapon ? GunLoads.Of(WeaponId) : null, now);
            kick = Math.Min(kick + 0.035, 0.09);
        }

        /// play_death() (its state part): the locomotion stops, the hands let go of the gun (the death clip plays
        /// outside the tree).
        public void Die()
        {
            dead = true;
            Work.Reset();
            Loading.Reset();
            Flinch.Reset();
            holdWeight = 0.0;
            aimKick = 0.0;
            treeActive = false;
        }

        /// revive() (its state part): on his feet again (the tree back on), the gun shown and up for half a second. A round
        /// begins like the first one, whatever he died in: the Godot game's model got up from the floor again, healed on and
        /// threw once more (Tools/ported_from/body.txt).
        public void Revive(double now)
        {
            dead = Healing = jumped = sneaks = false;
            ShowWeapon = wasFloor = true;
            loco = Velocity = GVec2.ZERO;
            speed = crouchAmt = proneAmt = handDown = air = gunAir = healAmt = fistsAmt = sprintAmt = 0.0;
            carry = raiseRate = kick = aimKick = airTime = landLeft = proneUpUntil = nextFlinch = 0.0;
            raised = fwdSign = pitchScale = kneels = 1.0;
            lastStance = -1;
            pendingEquip = null;
            readyUntil = now + 0.5;
            askedAt = shotAt = double.NegativeInfinity;
            Tree.DropShots();
            if (!treeActive)
                Tree.Restart();
            treeActive = true;
            Weight.Reset();
            Work.Reset();
            Loading.Reset();
            Flinch.Reset();
        }

        /// fighter.gd _physics_process's take-off, read from the movement state before the tick's step: alive (a dead
        /// body's tick returns first), on the floor, a jump wanted, not healing nor knocked down, standing (crouched or
        /// prone the jump only stands up): the tick calls model.on_jump(). The player's and the bots' alike.
        public static bool TakesOff(in FighterMotionState s) =>
            s.Alive && s.OnFloor && s.WantJump && !s.Healing && !s.Knocked && s.Stance == Stance.Stand;

        /// on_jump(): the take-off.
        public void OnJump()
        {
            jumped = true;
            if (!treeActive)
                return;
            Weight.Jumped();
            Tree.SeekJump(0.0);
            // (the take-off is short: no slow fade into it, unless he is still on his way up from the floor; the gun's way is
            // a fade: gunAir)
            air = Math.Max(air, Weight.TakeOff * Math.Max(1.0 - 2.0 * proneAmt, 0.0));
        }

        /// _track_landing(): counts the time off the floor; touching down after a real fall starts the landing dip (the gun comes
        /// down after it, not in it).
        void TrackLanding(bool onFloor, double delta, double now)
        {
            if (!onFloor)
            {
                airTime += delta;
                return;
            }
            if (airTime >= CharacterGait.LAND_MIN_AIR)
            {
                landLeft = CharacterGait.LAND_TIME;
                landPeak = GMath.Lerp(CharacterGait.LAND_STILL, CharacterGait.LAND_RUN, GMath.Clampf(speed / CharacterGait.LAND_RUN_SPEED, 0.0, 1.0))
                    * Math.Min(airTime / CharacterGait.LAND_FULL_AIR, 1.0);
                if (jumped)
                    readyUntil = Math.Max(readyUntil, now + CharacterGait.LAND_TIME);
            }
            airTime = 0.0;
            landLeft = Math.Max(landLeft - delta, 0.0);
        }

        /// _stance_clips(): the jump's fall part when the body leaves the ground without a jump; the stand-up from
        /// prone (faded out early when the fighter moves on, changes stance or raises the gun; one who was still on his way
        /// down goes up again the way he came).
        void StanceClips(Stance stance, bool onFloor, double now)
        {
            if (!treeActive)
                return;
            if (wasFloor && !onFloor && !jumped)
                Tree.SeekJump(CharacterGait.JUMP_FALL);
            if (onFloor)
                jumped = false;
            wasFloor = onFloor;
            if (lastStance == (int)Stance.Prone && stance == Stance.Stand && speed < CharacterGait.PRONE_UP_MAX_SPEED && proneAmt >= CharacterGait.PRONE_UP_FROM)
            {
                Tree.ShotScale[CharacterAnimTree.ShotProneUp] = Tree.ClipLength(CharacterAnimTree.ProneUp) / CharacterGait.PRONE_UP_TIME;
                Tree.Fire(CharacterAnimTree.ShotProneUp);
                proneUpUntil = now + CharacterGait.PRONE_UP_TIME;
            }
            else if (now < proneUpUntil && (speed > CharacterGait.PRONE_UP_MAX_SPEED || stance != Stance.Stand || GunUp(now)))
            {
                Tree.Leave(CharacterAnimTree.ShotProneUp);
                proneUpUntil = 0.0;
            }
            lastStance = (int)stance;
        }

        /// standing_up(): getting up from prone (prone_up playing).
        public bool StandingUp(double now) => now < proneUpUntil;

        /// land_dip(): how far the knees give right now, 1 a crouch (a bump over LAND_TIME, quick down, slower up).
        public double LandDip()
        {
            if (landLeft <= 0.0)
                return 0.0;
            return landPeak * Math.Sin(Math.PI * Math.Pow(1.0 - landLeft / CharacterGait.LAND_TIME, 0.75));
        }
    }
}
