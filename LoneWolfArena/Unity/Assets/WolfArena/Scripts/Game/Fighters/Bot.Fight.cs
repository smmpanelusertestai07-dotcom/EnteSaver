// Brain lane: scripts/bot.gd's fight on main (b2353d6; the file's last commit 3508844): _engage (the strafe, the stance,
// the range band, the walls at its sides), _aim_and_shoot (the aim error, the bursts and their pauses, the shot:
// FighterBase.PerformShot from the eyes), _choose_arm and _arm_up (the kit: BotFight.ChooseArm), _maybe_grenade (a frag
// where it last saw its target: FighterBase.ThrowGrenade), with reset_for_round's part of them (ResetFight). The sums
// are BotFight's (engine-free, Goldens/Bot/bot_fight.json); Godot space, the arena's own, the bot's generator drawn in
// bot.gd's order.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public partial class Bot
    {
        GVec3 aimErr;                   // aim_err
        double errTimer;                // _err_timer
        double strafeTimer;             // strafe_timer
        long burstLeft;                 // burst_left
        double burstPause;              // burst_pause
        double bodyYaw;                 // rotation.y while _think runs: the last tick's aim (Think sets it)

        /// <summary>aim_err: where its aim drifts off the aim point (Godot space, m).</summary>
        public GVec3 AimErr => aimErr;

        /// <summary>burst_left: shots left in this burst (0: a new one draws its length).</summary>
        public long BurstLeft => burstLeft;

        /// <summary>burst_pause: s before the next burst.</summary>
        public double BurstPause => burstPause;

        /// <summary>
        /// arena.net_shot_by(self, origin, dir): told of each shot (Godot space: the eyes, the way) by a bot the online host
        /// runs (net_local), for the guests' copies. TODO(netarena): the online arena sets it on the bots it runs.
        /// </summary>
        public Action<Bot, GVec3, GVec3> NetShotBy { get; set; }

        /// <summary>
        /// _engage(delta): in a fight with the target in sight: the kit for its distance (_choose_arm), the strafe's side
        /// (a new one every 0.35 to 1.2 s, 70 % of the time the other way) with a stance or a hop at its turns (prone
        /// with a sniper rifle past 18 m, else the level's crouch, standing back up half the time, the level's jump while
        /// standing on the floor), forward into the gun's range band or back out of it, never into a wall at its side
        /// (the strafe flips) or ahead (it stops), then the aim and the shots.
        /// </summary>
        partial void Engage(double delta)
        {
            if (FightsFromCover(delta))
                return;
            if (!SeeTarget)
            {
                motion.MoveDir = GVec2.ZERO;        // (it has just left its cover: the next tick decides where to)
                return;
            }
            GVec3 to = Pos(Target) - motion.Position;
            to.y = 0f;
            double dist = to.Length();
            if (GoesToCover(delta, dist) && FightsFromCover(delta))
                return;
            // One gun per round (Lone Wolf): keep the range that suits it; the sidearm when the gun runs empty up close,
            // the fists only when both are dry.
            ChooseArm(dist);
            // Strafe left/right, keep a comfortable distance.
            strafeTimer -= delta;
            if (strafeTimer <= 0.0)
            {
                strafeTimer = rng.RandfRange(BotFight.STRAFE_MIN_S, BotFight.STRAFE_MAX_S);
                if (rng.Randf() < BotFight.STRAFE_FLIP)
                    StrafeDir = -StrafeDir;
                string cls = Weapon().Def.Class;
                BotLevel p = P;
                if (cls == "SNIPER" && dist > BotFight.PRONE_FAR_M && rng.Randf() < p.Crouch * 1.5)
                    TakeStance(motion.Stance != MotionStance.Prone ? MotionStance.Prone : MotionStance.Crouch);
                else if (rng.Randf() < p.Crouch)
                    Crouch(motion.Stance != MotionStance.Crouch);
                else if (motion.Stance != MotionStance.Stand && rng.Randf() < 0.5)
                    TakeStance(MotionStance.Stand);
                else if (motion.Stance == MotionStance.Stand && motion.OnFloor && cls != "SNIPER" && rng.Randf() < p.Jump)
                    motion.WantJump = true;     // jump-strafe while shooting, like players do
            }
            GVec2 band = BotRules.RangeBand(Weapon().Def.Class);
            double fwdAmt = 0.0;
            if (dist > band.y)
                fwdAmt = 1.0;
            else if (dist < band.x)
                fwdAmt = BotFight.BACK_OFF;
            double side = StrafeDir * P.Strafe;
            if (Blocked(BodyRight() * (float)GMath.Signf(side)))
            {
                StrafeDir = -StrafeDir;
                side = -side;
            }
            if (fwdAmt > 0.0 && Blocked(BotSteer.Facing(bodyYaw)))
                fwdAmt = 0.0;
            motion.MoveDir = new GVec2((float)side, (float)fwdAmt).LimitLength(1f);
            AimAndShoot(delta);
        }

        /// <summary>
        /// _aim_and_shoot(delta): the aim turned onto the target's head or chest plus the aim error (a new one every
        /// ERR_S: BotFight); once the reaction time is over and the aim is on it, the bursts: a new one draws its length
        /// (the level's) and whether it aims at the head, each shot from the eyes (FighterBase.PerformShot), a pause
        /// (the level's x 0.7 to 1.4) after the last.
        /// </summary>
        partial void AimAndShoot(double delta)
        {
            GVec3 aimPoint = G(AimHead ? Target.HeadPosition() : Target.ChestPosition());
            errTimer -= delta;
            if (errTimer <= 0.0)
            {
                errTimer = BotFight.ERR_S;
                FighterMotionState tm = MotionOf(Target);
                double tv = new GVec2(tm.Velocity.x, tm.Velocity.z).Length();
                double errDeg = BotFight.ErrorDeg(P.Error, TrackTime, tv, tm.Stance == MotionStance.Crouch);
                aimErr = BotFight.NextAimErr(aimErr, errDeg, EyeG().DistanceTo(aimPoint), rng);
            }
            GVec3 goal = BotFight.AimGoal(aimPoint, aimErr, Difficulty, AimHead);
            bool facingOk = FacePoint(goal, delta, 1.0);
            if (Reaction > 0.0 || !facingOk)
                return;
            if (burstPause > 0.0)
            {
                burstPause -= delta;
                return;
            }
            if (burstLeft <= 0)
            {
                burstLeft = rng.RandiRange(P.BurstMin, P.BurstMax);
                AimHead = rng.Randf() < P.Head;
            }
            if (Weapon().CanFire())
            {
                GVec3 origin = EyeG();
                GVec3 dir = (goal - origin).Normalized();
                if (PerformShot(W(origin), WDir(dir)))
                {
                    NetShotBy?.Invoke(this, origin, dir);
                    burstLeft -= 1;
                    if (burstLeft <= 0)
                        burstPause = P.Pause * rng.RandfRange(0.7, 1.4);
                }
            }
        }

        /// <summary>
        /// _choose_arm(dist): the kit's weapon for a fight with the enemy `dist` m away (BotFight.ChooseArm): the gun while
        /// it has rounds, the sidearm up close for an empty magazine, the fists for a dry kit.
        /// </summary>
        public void ChooseArm(double dist)
        {
            BotFight.Arm? side = WeaponCount > Weapons.SIDE ? BotFight.Arm.Of(WeaponAt(Weapons.SIDE)) : (BotFight.Arm?)null;
            int pick = BotFight.ChooseArm(Current, BotFight.Arm.Of(Gun()), side, dist);
            if (pick >= 0)
                SwitchWeapon(pick);
        }

        /// <summary>
        /// _arm_up(): the kit at the end of every path of _think, just before its reload of an empty magazine: in a fight
        /// with the target in sight, _choose_arm; otherwise the sidearm goes away for a gun with rounds (or a reload).
        /// </summary>
        partial void ArmUp()
        {
            if (State == BotRules.S.ENGAGE && SeeTarget && Target != null)
            {
                GVec3 to = Pos(Target) - motion.Position;
                to.y = 0f;
                ChooseArm(to.Length());
            }
            else if (Current == Weapons.SIDE)
            {
                WeaponState g = Gun();
                if (g.Ammo > 0 || g.Reserve > 0 || g.Reloading)
                    SwitchWeapon(Weapons.GUN);
            }
        }

        /// <summary>
        /// _maybe_grenade(): with a grenade, out of sight of a target last seen 0.8 to 5 s ago 7 to 22 m away, every 2.5 s
        /// at most: the level's chance of a frag thrown where it was seen, once it has turned there (TurnToThrow; the Godot game
        /// snaps the aim round in one tick).
        /// </summary>
        partial void MaybeGrenade()
        {
            if (Grenades <= 0 || grenadeTimer > 0.0 || SeeTarget || Peek.On || !HasInfo || motion.Healing || Target == null)
                return;
            double since = Now() - LastSeenTime;
            if (since < 0.8 || since > 5.0)
                return;
            grenadeTimer = 2.5;
            double d = motion.Position.DistanceTo(LastSeenPos);
            if (d < 7.0 || d > 22.0 || rng.Randf() >= P.Grenade)
                return;
            throwAt = LastSeenPos;
            throwLeft = BotHunt.THROW_TURN_S;
        }

        // reset_for_round: burst_left = 0, burst_pause = 0.0 (aim_err, the timers and the strafe's carry on, as Godot's)
        partial void ResetFight()
        {
            burstLeft = 0;
            burstPause = 0.0;
        }

        // global_basis.x of the body turned to rotation.y (bodyYaw): the bot's right
        GVec3 BodyRight()
        {
            float a = (float)bodyYaw;
            return new GVec3(MathF.Cos(a), 0f, -MathF.Sin(a));
        }

        // another fighter's movement state (its velocity, stance and aim): a bot's (a RemoteFighter's too: it is a Bot)
        // or the player's, as bot.gd reads any Fighter's
        static FighterMotionState MotionOf(FighterBase f) => f is Bot b ? b.Motion : f is Player p ? p.Motion : default;
    }
}
