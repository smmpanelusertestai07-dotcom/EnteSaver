// A bot on MONSOON BAY: the hall's eyes, aim, stances and mistakes (Bot.Fight.cs), led by the match's own head (BayTown): where
// he goes, whom he fights and when he leaves for dry ground is decided there, his body walks and shoots here. And what a man
// of the bay carries: he begins with fists, his armour is what he found.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public abstract partial class FighterBase
    {
        /// <summary>He is a man of MONSOON BAY (null: the hall).</summary>
        internal BayMan Man;

        internal double BayMult(string zone) => Weapons.AfterArmor(1.0, zone, BayLoot.VEST[Man.Vest], BayLoot.HELMET[Man.Helmet]);

        /// <summary>Fists only, no kit: as everybody steps out of his boat.</summary>
        internal void BayBare()
        {
            AwaitPick();
            weapons[Weapons.GUN] = new WeaponState("fists");
            weapons[Weapons.SIDE] = new WeaponState("fists");
            BayKit(0, 0, 0);
        }

        internal void BayKit(int medkitCount, int walls, int frags)
        {
            medkits.SetValue(medkitCount);
            shields.SetValue(walls);
            grenades.SetValue(frags);
        }

        /// <summary>In his boat: carried, he only looks round.</summary>
        internal abstract void BayCarry(GVec3 at, double delta);

        internal WeaponState BaySlot(int slot) => weapons[slot];

        /// <summary>A med kit used out of the player's sight.</summary>
        internal void BayHeal()
        {
            if (Medkits <= 0 || !motion.Alive)
                return;
            medkits.SetValue(Medkits - 1);
            hp.SetValue(Math.Min(HpMax, HpValue + FighterRules.HEAL_AMOUNT));
        }

        /// <summary>Rounds of a far fight: out of the magazine, a new one in when it is empty.</summary>
        internal void BaySpend(int rounds)
        {
            WeaponState w = Weapon();
            if (rounds <= 0)
                return;
            if (w.Ammo <= 0 && w.Reserve <= 0)
            {
                WeaponState a = weapons[Weapons.GUN], b = weapons[Weapons.SIDE];
                SwitchWeapon(a.Ammo + a.Reserve > 0 ? Weapons.GUN : b.Ammo + b.Reserve > 0 ? Weapons.SIDE : Weapons.FISTS);
                w = Weapon();
            }
            if (Weapons.IsMelee(w.Def))
                return;
            if (w.Ammo <= 0)
            {
                int more = Math.Min(w.Def.Mag, w.Reserve);
                w.Ammo = more;
                w.Reserve -= more;
            }
            w.Ammo = Math.Max(0, w.Ammo - rounds);
        }

        /// <summary>A gun into a slot (GUN or SIDE), in the hands at once when he has none out.</summary>
        internal void BayGun(int slot, string id, int ammo, int reserve)
        {
            bool had = current == slot;
            weapons[slot] = new WeaponState(id) { Ammo = ammo, Reserve = reserve };
            AwaitingPick = false;
            if (had || current == Weapons.FISTS)
            {
                current = had ? Weapons.FISTS : current;
                SwitchWeapon(slot);
            }
        }

        const float FLASH_SEEN_M = 120f;            // m from the camera: a fight farther off is a streak and a sound

        // a shot of a far fight: seen and heard, no bullet
        internal void BayShot(FighterBase at, double db)
        {
            WeaponDef d = Weapon().Def;
            Drawn?.OnFire();
            Vector3 muzzle = MuzzlePosition();
            Effects.Tracer(this, muzzle, at.ChestPosition(), true);
            Camera eye = CharacterModel.DetailCamera != null ? CharacterModel.DetailCamera : Camera.main;
            if (eye != null && (muzzle - eye.transform.position).sqrMagnitude < FLASH_SEEN_M * FLASH_SEEN_M)
                Effects.MuzzleFlash(this, muzzle, (at.ChestPosition() - muzzle).normalized, Effects.FlashOf(d.Class), Drawn, true);
            PlayAt(d.Sound, db, d.Pitch * rng.RandfRange(0.95, 1.05), 160.0);
        }
    }

    public partial class Player
    {
        internal override void BayCarry(GVec3 at, double delta) => Place(GodotSpace.ToUnity(at));

        public override double ArmorMult(string zone) => Man != null ? BayMult(zone) : base.ArmorMult(zone);
    }

    public partial class Bot
    {
        const double BAY_STUCK_S = 0.8;

        /// <summary>His own head (null: the hall's, Bot.Brain.cs Think).</summary>
        public Action<Bot, double> Head;

        GVec3 bayAt;
        double bayStuck, bayAside;
        int bayTries;

        /// <summary>He has not come on for so many looks.</summary>
        public int BayTries => bayTries;

        public override double ArmorMult(string zone) => Man != null ? BayMult(zone) : base.ArmorMult(zone);

        internal override void BayCarry(GVec3 at, double delta) => BayStand(at, Man.Yaw, GVec3.ZERO, delta);

        /// <summary>One tick of his body: `foe` is whom he sees (null: nobody).</summary>
        internal void BayThink(BayTown town, FighterBase foe, double delta)
        {
            BayMan m = Man;
            bodyYaw = motion.AimYaw;
            shieldCooldown -= delta;
            grenadeTimer -= delta;
            Reaction -= delta;
            See(foe, delta);
            if (Throwing)
            {
                Rest();
                return;
            }
            if (m.Goes)
                throwLeft = 0.0;                                 // (who flees keeps his frag)
            else if (TurnToThrow(delta))
                return;
            if (m.Do == BayDo.Heal && foe == null)
            {
                Rest();
                if (motion.Healing || StartHeal())
                    return;
                m.Do = BayDo.Look;
            }
            else if (motion.Healing)
                CancelHeal();
            bool walks = town.Next(m, out GVec3 to), fights = m.Do == BayDo.Fight && foe != null;
            State = fights ? BotRules.S.ENGAGE : BotRules.S.SEARCH;
            if (fights && !m.Armed && !HasRounds())
                Punch(foe, delta);
            else if (fights && !(m.Goes && walks))
            {
                WallBeforeHim(foe);
                Engage(delta);
                bayTries = 0;
            }
            else if (walks)
            {
                Walk(town, to, fights, delta);
                if (fights)
                    AimAndShoot(delta);
            }
            else
            {
                Rest();
                bayTries = 0;
                FacePoint(motion.Position + BotSteer.Facing(m.Turn) * 8f + GVec3.UP * 1.5f, delta, 0.3);
            }
            if (!fights && !m.Goes)
                MaybeGrenade();
            ArmUp();
            LoadUp();
            if (!fights && Weapon().Ammo < Weapon().Def.Mag / 2 && !Weapon().Reloading)
                StartReload();                                   // (in a quiet moment)
        }

        bool HasRounds() => Gun().Ammo + Gun().Reserve > 0 || WeaponAt(Weapons.SIDE).Ammo + WeaponAt(Weapons.SIDE).Reserve > 0;

        void Rest()
        {
            motion.MoveDir = GVec2.ZERO;
            motion.Sprinting = false;
        }

        // the hall's eyes: a first sight draws the reaction and whether the first burst goes for the head
        void See(FighterBase foe, double delta)
        {
            bool was = SeeTarget && Target == foe;
            SeeTarget = foe != null;
            if (foe == null)
                return;
            Target = foe;
            LastSeenPos = Pos(foe);
            LastSeenTime = Now();
            HasInfo = true;
            if (was)
            {
                TrackTime += delta;
                return;
            }
            BotLevel p = P;
            Reaction = p.Reaction * rng.RandfRange(0.8, 1.25);
            TrackTime = 0.0;
            AimHead = rng.Randf() < p.Head;
            if (Difficulty < 2 && Now() - foe.LastShotTime > 3.0)
                Reaction = Math.Max(Reaction, Difficulty == 1 ? rng.RandfRange(0.6, 0.9) : rng.RandfRange(0.9, 1.2));
        }

        void WallBeforeHim(FighterBase foe)
        {
            if (Shields <= 0 || shieldCooldown > 0.0 || Now() - LastAttackedTime > 0.25 || motion.Position.DistanceTo(Pos(foe)) < 6.0)
                return;
            shieldCooldown = 9.0;
            if (rng.Randf() < P.Shield * 0.6)
                DeployShield(foe.transform.position - transform.position, 2f);
        }

        // no gun: at him, and at it
        void Punch(FighterBase foe, double delta)
        {
            GVec3 to = Pos(foe) - motion.Position;
            to.y = 0f;
            TakeStance(MotionStance.Stand);
            SwitchWeapon(Weapons.FISTS);
            SetMoveWorld(to.Length() > 0.9 ? to : GVec3.ZERO);
            AimHead = false;
            AimAndShoot(delta);
        }

        void Walk(BayTown town, GVec3 to, bool fights, double delta)
        {
            BayMan m = Man;
            GVec3 d = to - motion.Position;
            float up = d.y;
            d.y = 0f;
            double far = d.Length();
            if (m.Walking && far < 0.55 && Math.Abs(up) < 1.7)
            {
                m.PathI++;
                bayTries = 0;
                bayStuck = 0.0;
                if (!town.Next(m, out to))
                {
                    Rest();
                    return;
                }
                d = to - motion.Position;
                d.y = 0f;
                far = d.Length();
            }
            if (motion.Stance != MotionStance.Stand)
                TakeStance(MotionStance.Stand);
            if (!fights)
                FacePoint(to + GVec3.UP * 1.45f, delta, 0.8);
            if (bayAside > 0.0)
            {
                bayAside -= delta;                               // (round what stands in his way)
                d = new GVec3(-d.z * (float)StrafeDir + d.x * 0.3f, 0f, d.x * (float)StrafeDir + d.z * 0.3f);
            }
            SetMoveWorld(d);
            double off = Math.Abs(GMath.AngleDifference(motion.AimYaw, Math.Atan2(-d.x, -d.z)));
            motion.Sprinting = !fights && off < 0.5 && motion.RuleSpeed >= 1.0 && (m.Goes || far > 3.0 || m.PathN - m.PathI > 2) && town.Clock - m.HeardAt > 2.0;
            bayStuck += delta;
            if (bayStuck < BAY_STUCK_S)
                return;
            bayStuck = 0.0;
            if (motion.Position.DistanceTo(bayAt) > 0.6)
            {
                bayTries = 0;
                m.Walked += motion.Position.DistanceTo(bayAt);
            }
            else
            {
                bayTries++;
                if (bayTries == 1 || bayTries == 3)
                    motion.WantJump = true;
                else if (bayTries == 2)
                {
                    StrafeDir = -StrafeDir;
                    bayAside = 0.5;
                }
                else if (bayTries == 4 && m.Goal >= 0)
                    m.WantGoal = m.Goal;                         // (another way)
                else if (bayTries > 8)
                    bayTries = 0;
            }
            bayAt = motion.Position;
        }

        /// <summary>He was moved without a body and has his own again: on his feet, on the ground.</summary>
        internal void BayWake(BayMan m, GVec3 at)
        {
            Place(GodotSpace.ToUnity(at));
            motion.AimYaw = m.Yaw;
            motion.OnFloor = true;
            motion.PeakY = at.y;
            motion.RuleSpeed = 1.0;
            FaceAim();
            SeeTarget = false;
            bayAt = at;
            bayStuck = 0.0;
            bayTries = 0;
        }

        /// <summary>A tick of one who is moved without a body: there, looking that way, his legs at `v` (m/s).</summary>
        internal void BayStand(GVec3 at, double yaw, GVec3 v, double delta)
        {
            motion.Position = at;
            motion.Velocity = v;
            motion.AimYaw = yaw;
            transform.localPosition = GodotSpace.ToUnity(at);
            FaceAim();
            if (model == null || !motion.Alive)
                return;
            bool runs = v.x * v.x + v.z * v.z > 20f;
            model.Tick(CharacterGait.LocalVelocity(v, yaw), MotionStance.Stand, true, runs, false, delta);
            SetModelAim();
        }

        /// <summary>Not seen by the player and held by something: he stands at the next point of his way.</summary>
        internal void BayFree(GVec3 at)
        {
            Place(GodotSpace.ToUnity(at));
            bayTries = 0;
            bayAt = at;
        }
    }
}
