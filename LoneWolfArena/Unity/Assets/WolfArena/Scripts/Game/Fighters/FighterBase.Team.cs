// Squad lane (unity/squad STEP 1): scripts/fighter.gd's team modes on main (46a80e5): team and slot, ally_of (friendly
// fire off), knock, _take_knock_damage, _stop_reviving, stand_up, ignore_fighters, the bleed of _physics_process, and
// die()'s and reset_for_round's knock lines. FighterBase.cs calls in here at its few team seams (take_damage's two
// branches and its knock at 0 HP, die, reset_for_round's ResetCombat, the tick's CombatTick, trace's own zones); the
// numbers are Core.Rules' TeamRules. STEP 2: the reviver's side of team_arena.gd start_revive and _end_revive
// (BeginRevive, EndRevive), the stats the team arena counts (knocks, revives, deaths) and what it reads of a fighter;
// the arena's side (the revives, the spectating of a teammate, the referee) is Arena.Team.cs / Arena.TeamRevive.cs's.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public abstract partial class FighterBase
    {
        FighterBase reviving;
        List<FighterBase> ignored;      // _exclude's other fighters (ignore_fighters): their hit zones are not hit

        /// <summary>team: DUO / SQUAD: 0 or 1 (-1: no teams, the 1 vs 1). IFighterView's.</summary>
        public int Team { get; set; } = -1;

        /// <summary>slot: DUO / SQUAD: the roster slot (Game.team_match; -1 outside a team match).</summary>
        public int Slot { get; set; } = -1;

        /// <summary>knocked: down on the floor, waiting for a revive (team modes only).</summary>
        public bool Knocked => motion.Knocked;

        /// <summary>knock_hp: what is left of KNOCK_HP while knocked.</summary>
        public double KnockHp;

        /// <summary>knocked_by: who knocked it (the kill goes to them when nobody finishes it).</summary>
        public FighterBase KnockedBy;

        /// <summary>
        /// reviving: the knocked teammate this fighter is reviving (null: none). The movement stands still while it is
        /// set (FighterMotionState.Reviving).
        /// </summary>
        public FighterBase Reviving
        {
            get => reviving;
            set
            {
                reviving = value;
                motion.Reviving = value != null;
            }
        }

        /// <summary>revive_t: s of that revive done so far.</summary>
        public double ReviveT;

        /// <summary>revived_by: the teammate reviving this knocked fighter now (null: nobody; it bleeds).</summary>
        public FighterBase RevivedBy;

        /// <summary>knocked_down(victim, killer, headshot): HP gone in a team match (the arena tells the referee).</summary>
        public event Action<FighterBase, FighterBase, bool> KnockedDown;

        /// <summary>revived(victim, by): up again (stand_up).</summary>
        public event Action<FighterBase, FighterBase> Revived;

        /// <summary>
        /// knock_finished(victim, killer, headshot): a KNOCKED fighter's knock HP ran out (finished off by a hit or the
        /// zone, or bled out: killer null, last_hit_cause "bleed"). It stays down until the referee's word.
        /// </summary>
        public event Action<FighterBase, FighterBase, bool> KnockFinished;

        /// <summary>ally_of(other): on the same team (team modes only; never itself).</summary>
        public bool AllyOf(FighterBase other) => Team >= 0 && other != null && other != this && other.Team == Team;

        /// <summary>
        /// knock(by, headshot): team modes: HP gone, down on the floor (prone, crawling at KNOCK_SPEED, no gun, items,
        /// jump or stance change) with KNOCK_HP that bleeds out over BLEED_S unless a teammate revives it.
        /// knocked_down tells the arena. The player's own puts the item in hand away first (Player.Team.cs).
        /// </summary>
        public virtual void Knock(FighterBase by, bool headshot = false)
        {
            if (motion.Knocked || !motion.Alive)
                return;
            hp.SetValue(0.0);
            CancelHeal();
            motion.Ads = false;
            motion.Sprinting = false;
            motion.WantJump = false;
            throwing = false;
            if (weapons.Count > 0)
                GiveUpReload();
            Drawn?.StopReload();                // (his hands too: he lies there with nothing to load)
            if (world != null)
            {
                FighterMotion.SetStance(ref motion, MotionStance.Prone, world, true, true);  // (down where it fits best, wherever it is)
                FollowNudge();
            }
            else
            {
                motion.Stance = MotionStance.Prone;
            }
            motion.Knocked = true;
            KnockHp = TeamRules.KNOCK_HP;
            KnockedBy = by != this ? by : null;
            StopReviving();
            RevivedBy = null;
            KnockedDown?.Invoke(this, by, headshot);
        }

        /// <summary>
        /// _take_knock_damage: a hit on a KNOCKED fighter takes its knock HP (hit_points, never more than is left); at 0
        /// it is finished (knock_finished), and stays down until the referee's word.
        /// </summary>
        double TakeKnockDamage(double amount, string zone, FighterBase attacker, Vector3 fromPos, string cause)
        {
            if (KnockHp <= 0.0)
                return 0.0;
            LastHitCause = cause ?? "";
            bool head = zone == "head";
            double dmg = GMath.Clampf(HitPoints(amount, zone), 0.0, KnockHp);
            KnockHp -= dmg;
            Stats.Taken += dmg;
            if (attacker != null && attacker != this)
            {
                RoundTaken.TryGetValue(attacker, out double before);       // (the card of who finished him says it)
                RoundTaken[attacker] = before + dmg;
            }
            LastDamageTime = Now();
            damaged?.Invoke((float)dmg, fromPos, head, attacker as IFighterView);
            if (KnockHp <= 0.001)
            {
                KnockHp = 0.0;
                KnockFinished?.Invoke(this, attacker, head);
            }
            return dmg;
        }

        /// <summary>
        /// _stop_reviving: stops the revive this fighter was doing (knocked, out): the teammate bleeds again, and the
        /// revive's kneel ends unless a heal plays (model.play_heal(false)).
        /// </summary>
        void StopReviving()
        {
            if (reviving != null && reviving.RevivedBy == this)
                reviving.RevivedBy = null;
            if (reviving != null && !motion.Healing)
                PlayHealModel(false);
            Reviving = null;
            ReviveT = 0.0;
        }

        /// <summary>
        /// stand_up(with_hp, by): revived: up again with `withHp` HP (TeamRules.REVIVE_HP; at least 1, at most hp_max),
        /// standing, or crouched when a stand has no head room.
        /// </summary>
        public void StandUp(double withHp, FighterBase by)
        {
            if (!motion.Knocked || !motion.Alive)
                return;
            motion.Knocked = false;
            KnockHp = 0.0;
            KnockedBy = null;
            RevivedBy = null;
            hp.SetValue(GMath.Clampf(withHp, 1.0, HpMax));
            LastHitCause = "";
            if (world != null && !FighterMotion.SetStance(ref motion, MotionStance.Stand, world, true))
                FighterMotion.SetStance(ref motion, MotionStance.Crouch, world, true);
            FollowNudge();
            Revived?.Invoke(this, by);
        }

        /// <summary>ignore_fighters(others): team modes: bullets and sight lines pass through these (teammates).</summary>
        public void IgnoreFighters(IEnumerable<FighterBase> others)
        {
            if (others == null)
                return;
            foreach (FighterBase o in others)
            {
                if (o == null || o == this)
                    continue;
                ignored ??= new List<FighterBase>(4);
                if (!ignored.Contains(o))
                    ignored.Add(o);
            }
        }

        /// <summary>Whether trace() skips the hit zones of `owner`: its own, and those of the fighters it ignores.</summary>
        bool Excludes(FighterBase owner)
        {
            if (owner == null)
                return false;
            if (owner == this)
                return true;
            if (ignored == null)
                return false;
            for (int i = 0; i < ignored.Count; i++)
            {
                if (ignored[i] == owner)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// fighter.gd _physics_process's bleed (alive): knocked, not frozen and nobody reviving it, the knock HP runs out
        /// over BLEED_S; at 0 it is finished with no killer ("bleed"). CombatTick runs it before the weapon's timers, as
        /// Godot's; Godot bleeds before _think too, the player's Think comes first here: that one tick's order shows only
        /// when a bleed-out ends the fighter (the referee's die()) and its _think then ran for the dead body in Godot.
        /// </summary>
        void Bleed(double delta)
        {
            if (!motion.Knocked || motion.Frozen || RevivedBy != null || KnockHp <= 0.0)
                return;
            KnockHp = TeamRules.Bleed(KnockHp, delta);
            if (KnockHp <= 0.0)
            {
                LastHitCause = "bleed";
                KnockFinished?.Invoke(this, null, false);
            }
        }

        /// <summary>
        /// die()'s knock lines (Godot's follow knocked = false; nothing reads it in between): no knock HP, no revive
        /// either way.
        /// </summary>
        void DieKnock()
        {
            KnockHp = 0.0;
            StopReviving();
            RevivedBy = null;
        }

        /// <summary>
        /// reset_for_round's knock lines (the movement's reset already stood it up): no knock HP, nobody's knock, no
        /// revive either way. The player adds its spectating's reset (Player.Spectate.cs).
        /// </summary>
        protected virtual void ResetTeam()
        {
            KnockHp = 0.0;
            KnockedBy = null;
            StopReviving();
            RevivedBy = null;
        }

        /// <summary>
        /// The start of die(killer, headshot), before the fighter's own (the player's: the kit it still carried and whom
        /// to watch, Player.Spectate.cs). Nothing for a bot.
        /// </summary>
        protected virtual void NoteDeath(FighterBase killer)
        {
        }

        // ------------------------------------------------------------------ the team arena's side (STEP 2)

        /// <summary>
        /// stats "knocks", "revives" and "deaths" (team modes): the knocks the referee gave this fighter, the revives it
        /// finished and its times out, which team_arena.gd counts (STEP 3); the other stats are FighterStats'. A match's
        /// numbers, as Godot's stats: no round resets them.
        /// </summary>
        public int Knocks, Revives, Deaths;

        /// <summary>global_position as the movement keeps it (Godot space, the arena's own): the team arena's distances.</summary>
        internal GVec3 GodotPosition => motion.Position;

        /// <summary>move_dir.length(): how far the stick pushes (a revive stops past 0.2).</summary>
        internal float MoveDirLength => motion.MoveDir.Length();

        /// <summary>healing: a medkit is being used.</summary>
        internal bool HealingNow => motion.Healing;

        /// <summary>
        /// team_arena.gd start_revive's lines on the reviver: the heal stops, no sight, sprint or stick (the player also
        /// puts the item in hand away and lets go of FIRE: StopForRevive), then it revives `target` from 0 s, the
        /// target's revived_by is this fighter, and the model kneels (model.play_heal(true)).
        /// </summary>
        internal void BeginRevive(FighterBase target)
        {
            CancelHeal();
            motion.Ads = false;
            motion.Sprinting = false;
            motion.MoveDir = GVec2.ZERO;
            StopForRevive();
            Reviving = target;
            ReviveT = 0.0;
            target.RevivedBy = this;
            PlayHealModel(true);
        }

        /// <summary>
        /// team_arena.gd _end_revive(f): the revive is over (done or stopped): nobody revived and 0 s, the target bleeds
        /// again when this fighter was its reviver, and the kneel ends unless a heal plays (model.play_heal(false)).
        /// </summary>
        internal void EndRevive()
        {
            FighterBase t = reviving;
            Reviving = null;
            ReviveT = 0.0;
            if (t != null && t.RevivedBy == this)
                t.RevivedBy = null;
            if (!motion.Healing)
                PlayHealModel(false);
        }

        /// <summary>start_revive's player lines (Player.Team.cs: put_away_item, firing = false); nothing for a bot.</summary>
        protected virtual void StopForRevive()
        {
        }

        // `if model: model.play_heal(on)`: the revive's kneel (the heal's loop)
        void PlayHealModel(bool on)
        {
            Drawn?.PlayHeal(on);
        }

        /// <summary>`arena`: the arena this fighter is in (its parent's Arena, found once), or null.</summary>
        internal Arena ArenaOf()
        {
            if (arena == null)
                arena = GetComponentInParent<Arena>();
            return arena;
        }

        /// <summary>eye_height(): the stance's eye height over the feet (the spectating camera's).</summary>
        public double EyeHeightNow => FighterMotion.EyeHeight(motion.Stance);

        /// <summary>aim_yaw (Godot radians), as the motion state keeps it.</summary>
        public double AimYawNow => motion.AimYaw;

        /// <summary>
        /// covers_crosshair's hit zones: whether any of this fighter's zones (a sphere: its centre; a capsule: the
        /// segment along its up, its height / 2 - radius each way) comes within its radius + `gap` of the segment
        /// `from`..`to` (Unity space).
        /// </summary>
        protected bool ZonesNear(Vector3 from, Vector3 to, float gap)
        {
            for (int i = 0; i < zones.Length; i++)
            {
                Collider c = zoneColliders[i];
                if (zones[i] == null || c == null)
                    continue;
                Transform t = zones[i].transform;
                Vector3 a = t.position;
                Vector3 b = a;
                float r = 0f;
                if (c is SphereCollider sphere)
                {
                    r = sphere.radius;
                }
                else if (c is CapsuleCollider cap)
                {
                    r = cap.radius;
                    Vector3 half = t.up.normalized * Mathf.Max(cap.height * 0.5f - r, 0f);
                    a -= half;
                    b += half;
                }
                if (SegmentDistance(from, to, a, b) < r + gap)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// The shortest distance between the segments p1..q1 and p2..q2 (their closest points: each segment's parameter
        /// clamped to 0..1, the other's found again from it; a segment of no length is its point).
        /// </summary>
        public static float SegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);
            const float Tiny = 1e-12f;
            float s, t;
            if (a <= Tiny && e <= Tiny)
                return r.magnitude;
            if (a <= Tiny)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= Tiny)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > Tiny ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }
            return (p1 + d1 * s - (p2 + d2 * t)).magnitude;
        }
    }
}
