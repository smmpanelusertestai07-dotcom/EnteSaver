// Brain lane: scripts/bot.gd's brain on main (b2353d6; the file's last commit 3508844): configure (the level, the
// target, the strafe's side), reset_for_round's brain part, _perceive, hear, _think (SEARCH, ENGAGE, CHASE, COVER, HEAL),
// _decide, _zone_pressure (BotRules.ZonePressure), _zone_clamp_move (BotSteer.ZoneClamp), _retarget, _search, _cover,
// _find_cover and _face_point (BotRules.FacePoint), run by fighter.gd's _physics_process before the weapon's timers
// (Bot.Tick: BrainTick). The bot's own generator is fighter.gd's rng (FighterBase's Pcg32), drawn in bot.gd's order.
// STEP 2's parts are the partial methods below (Bot.Move.cs: _move_to, _check_stuck; Bot.Fight.cs: _engage,
// _aim_and_shoot, _arm_up, _maybe_grenade; Bot.Team.cs: _team_errand, _crawl). Places are Godot space, the arena's own
// (bot.gd's global_position is the motion state's Position); a Unity place (another fighter's, a hit zone's) goes
// through G. The navigation mesh's points it walks to are at Godot's mesh height (Bot.Move.cs: NavPoint).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public partial class Bot
    {
        /// <summary>bot.gd target: the fighter it fights (the 1 vs 1's player; DUO / SQUAD: _retarget's pick).</summary>
        public FighterBase Target { get; set; }

        /// <summary>state</summary>
        public BotRules.S State { get; set; } = BotRules.S.SEARCH;

        /// <summary>difficulty: 0 EASY, 1 NORMAL, 2 HARD (configure).</summary>
        public long Difficulty { get; private set; } = 1;

        /// <summary>p: the level's numbers; null until configure (p.is_empty(): _think configures NORMAL).</summary>
        public BotLevel Level { get; private set; }

        // p as the brain reads it (a step called before any configure reads NORMAL's)
        BotLevel P => Level ?? BotRules.Level(1);

        /// <summary>see_target: the target was in sight at the last look (_perceive, every 0.1 s).</summary>
        public bool SeeTarget { get; set; }

        /// <summary>last_seen_pos: where the target was last seen or heard (Godot space).</summary>
        public GVec3 LastSeenPos { get; set; }

        /// <summary>last_seen_time: _now() when it was (-999: never).</summary>
        public double LastSeenTime { get; set; } = -999.0;

        /// <summary>has_info: it knows where to look for the target (seen or heard).</summary>
        public bool HasInfo { get; set; }

        /// <summary>reaction: s before it may fire at a target it has just seen.</summary>
        public double Reaction { get; set; }

        /// <summary>track_time: s it has had the target in sight.</summary>
        public double TrackTime { get; set; }

        /// <summary>aim_head: this burst aims at the head (else the chest).</summary>
        public bool AimHead { get; set; }

        /// <summary>strafe_dir: 1 right, -1 left.</summary>
        public double StrafeDir { get; set; } = 1.0;

        /// <summary>perceive_timer: s to the next look (the team arena staggers its bots' looks).</summary>
        public double PerceiveTimer { get; set; }

        /// <summary>cover_point: where it goes to heal (INF: nowhere).</summary>
        public GVec3 CoverPoint { get; set; } = GVec3.INF;

        /// <summary>wander_point: where it searches (INF: nowhere yet).</summary>
        public GVec3 WanderPoint { get; set; } = GVec3.INF;

        /// <summary>_zone_goal, _zone_hold, _zone_best, _zone_progress_t, _zone_turn, _zone_goal_timer (ZonePressure).</summary>
        public BotZone Zone { get; } = new BotZone();

        /// <summary>
        /// enemies, allies: DUO / SQUAD, the other team's fighters and this bot's teammates (JoinTeam); empty in the 1 vs 1,
        /// where `target` stays the one opponent.
        /// </summary>
        public List<FighterBase> Enemies { get; } = new List<FighterBase>();
        public List<FighterBase> Allies { get; } = new List<FighterBase>();

        /// <summary>_retarget_t: s to the next _retarget (the team arena staggers it).</summary>
        public double RetargetT { get; set; }

        /// <summary>The team arena it asks about knocked teammates and revives (team_arena.gd); null in the 1 vs 1.</summary>
        public IBotTeam TeamArena { get; private set; }

        double shieldCooldown;          // _shield_cooldown
        double decisionTimer;           // _decision_timer
        double grenadeTimer;            // _grenade_timer

        Arena brainArena;               // bot.gd's `arena` (the bot's parent's Arena, looked up until found)
        Func<GVec3, GVec3> closestNav;  // arena.closest_nav_point (made once: no delegate a tick)

        // --- STEP 2 (Bot.Move.cs, Bot.Fight.cs, Bot.Team.cs) ----------------------------------------------------------

        partial void MoveTo(GVec3 point, double delta);                        // _move_to
        partial void CheckStuck(double delta);                                 // _check_stuck
        partial void Engage(double delta);                                     // _engage
        partial void AimAndShoot(double delta);                                // _aim_and_shoot
        partial void ArmUp();                                                  // _arm_up
        partial void MaybeGrenade();                                           // _maybe_grenade
        partial void TeamErrand(double delta, bool mayFollow, ref bool moved); // _team_errand(delta, may_follow)
        partial void Crawl(double delta);                                      // _crawl
        partial void ResetMoves();      // reset_for_round's _stuck_timer, _last_pos and _detour_t (Bot.Move.cs)
        partial void ResetFight();      // reset_for_round's burst_left and burst_pause (Bot.Fight.cs)

        // --- the level --------------------------------------------------------------------------------------------

        /// <summary>
        /// configure(diff, enemy): the level (`diff` held to 0 EASY .. 2 HARD), the enemy it fights and the strafe's first
        /// side (one draw of its generator). The arena gives the setting "difficulty" and the player
        /// (Arena.SpawnFighters); the team arena each bot's roster level and its first foe. The bot's name is the arena's
        /// (Arena.SpawnFighters: "BOT " and one of BOT_NAMES); its outfit (BundleBody.pick_bot_bundle(_rng, graphics)) is
        /// the arena's too: CharacterBundles.PickBotBundle, worn by the bot's character model from Bot.Create on
        /// (Arena.SpawnFighters, the team arena's FighterFor).
        /// </summary>
        public void Configure(long diff, FighterBase enemy, bool first = false)
        {
            SetLevel(diff, first);
            Target = enemy;
            StrafeDir = rng.Randf() < 0.5 ? 1.0 : -1.0;
        }

        /// <summary>
        /// The level alone (configure's half without the draw of the strafe's side): `diff`, or, for the first bot of a new
        /// player (`first`, with EASY), BotRules.FIRST. The arena asks again before each round.
        /// </summary>
        public void SetLevel(long diff, bool first)
        {
            Difficulty = BotRules.Difficulty(diff);
            Level = BotRules.Level(Difficulty, first);
        }

        /// <summary>
        /// team_arena.gd _spawn_fighters for a bot: the team arena it asks about knocked teammates and revives, its enemies
        /// (members of the other team) and its allies (its own team's but itself); null: the 1 vs 1 (none). The team
        /// arena sets the rest as Godot does: configure, PerceiveTimer and RetargetT from its own draws, Frozen.
        /// </summary>
        public void JoinTeam(IBotTeam team)
        {
            TeamArena = team;
            Enemies.Clear();
            Allies.Clear();
            if (team == null)
                return;
            int t = team.TeamOf(this);
            IReadOnlyList<FighterBase> foes = team.Members(1 - t);
            for (int i = 0; i < foes.Count; i++)
                Enemies.Add(foes[i]);
            IReadOnlyList<FighterBase> mates = team.Members(t);
            for (int i = 0; i < mates.Count; i++)
                if (mates[i] != this)
                    Allies.Add(mates[i]);
        }

        /// <summary>reset_for_round(pos, yaw)'s brain part (after the movement's and the fight's: ResetForRound).</summary>
        void ResetBrain()
        {
            State = BotRules.S.SEARCH;
            SeeTarget = false;
            HasInfo = false;
            LastSeenTime = -999.0;
            Reaction = 0.0;
            TrackTime = 0.0;
            ResetFight();
            ResetHunt();
            Peek.ResetForRound();
            ResetWay();
            CoverPoint = GVec3.INF;
            WanderPoint = GVec3.INF;
            ResetMoves();
            shieldCooldown = 0.0;
            decisionTimer = 0.0;
            grenadeTimer = 0.0;
            StartsIn = 0.0;
            wait.End();
            Zone.ResetForRound();           // _zone_goal, _zone_goal_timer, _zone_best, _zone_progress_t, _zone_turn
        }

        // --- the tick ---------------------------------------------------------------------------------------------

        /// <summary>
        /// fighter.gd _physics_process up to the weapon's timers, for a living bot: stance_lock counts down, then _think
        /// unless frozen (FighterMotion.Step counts the lock down again: the tick given back here keeps Godot's lock, and
        /// a stance _think sets lasts its whole time, as perform_shot reads it in the same _think).
        /// </summary>
        void BrainTick(double delta)
        {
            if (!motion.Alive)
                return;
            motion.StanceLock = Math.Max(motion.StanceLock - delta, 0.0);
            if (!motion.Frozen && wait.On)
                WaitTick(delta);                // (before the doors open: Bot.Wait.cs)
            else if (!motion.Frozen && StartsIn > 0.0)
                StartsIn = Math.Max(StartsIn - delta, 0.0);
            else if (!motion.Frozen && Head != null)
                Head(this, delta);              // (MONSOON BAY's own: Bay/BayBots.cs)
            else if (!motion.Frozen)
                Think(delta);
            motion.StanceLock += delta;
        }

        /// <summary>_think(delta): the brain's one tick.</summary>
        public void Think(double delta)
        {
            navFrame++;                         // a physics frame of the agent's (Bot.Move.cs)
            bodyYaw = motion.AimYaw;            // rotation.y while _think runs: the last tick's aim (Bot.Fight.cs)
            if (Level == null)
                Configure(1, Target);           // if p.is_empty(): configure(1, target)
            if (motion.Knocked)
            {
                Crawl(delta);
                return;
            }
            if (Enemies.Count > 0)
            {
                RetargetT -= delta;
                if (RetargetT <= 0.0)
                {
                    RetargetT = BotRules.RETARGET_S;
                    Retarget();
                }
            }
            if (motion.Reviving)
            {
                // Reviving a teammate (the team arena runs it): still, unless shot at.
                motion.MoveDir = GVec2.ZERO;
                if (Now() - LastAttackedTime < 0.3 && TeamArena != null)
                    TeamArena.CancelRevive(this);
                return;
            }
            Hunt.Tick(delta);
            PerceiveTimer -= delta;
            if (PerceiveTimer <= 0.0)
            {
                PerceiveTimer = 0.1;
                Perceive();
            }
            shieldCooldown -= delta;
            grenadeTimer -= delta;
            Reaction -= delta;
            if (SeeTarget)
                TrackTime += delta;
            if (Throwing)
            {
                // The throw's wind-up (Fighter.THROW_RELEASE): stand still and keep facing, so the frag leaves the hand
                // from where the bot solved its arc (not from a step into cover).
                motion.MoveDir = GVec2.ZERO;
                motion.Sprinting = false;
                return;
            }
            Decide(delta);
            wayLeft = SeeTarget || HasInfo ? 0.0 : wayLeft - delta;
            if (State != BotRules.S.ENGAGE)
                Peek.Stop();
            // (it lay or crouched for a fight that is over: it would crawl through the hall until the next)
            if (!SeeTarget && State != BotRules.S.HEAL && !Peek.On && motion.Stance != MotionStance.Stand && Now() - LastSeenTime > BotRules.UP_AGAIN_S)
                TakeStance(MotionStance.Stand);
            if (BreaksTheWall(delta))
            {
                ArmUp();
                LoadUp();
                return;
            }
            if (ZonePressure(delta))
            {
                // Get inside the safe zone first; keep shooting on the way if the enemy is in sight.
                Peek.Stop();
                Hunt.StopLooking();
                throwLeft = 0.0;
                if (motion.Healing)
                    CancelHeal();
                if (State == BotRules.S.HEAL || State == BotRules.S.COVER)
                    State = SeeTarget ? BotRules.S.ENGAGE : BotRules.S.CHASE;
                if (Zone.Hold)
                {
                    // Straight onto the zone's last spot (it is off the cover), and stand still there.
                    GVec3 to = Zone.Goal - motion.Position;
                    to.y = 0f;
                    SetMoveWorld(to.Length() > 0.2 ? to : GVec3.ZERO);
                    motion.Sprinting = false;
                }
                else
                {
                    MoveTo(Zone.Goal, delta);
                }
                if (SeeTarget)
                    AimAndShoot(delta);
                else
                    FacePoint(Zone.Goal + GVec3.UP * 1.5f, delta, 0.6);
                ArmUp();
                LoadUp();
                CheckStuck(delta);
                return;
            }
            if (TurnToThrow(delta))
                return;
            MaybeGrenade();
            if (HelpsNow() == null && LooksRound(delta))
            {
                ArmUp();
                LoadUp();
                return;
            }
            if ((State == BotRules.S.SEARCH || State == BotRules.S.CHASE) && Allies.Count > 0)
            {
                bool moved = false;
                TeamErrand(delta, State == BotRules.S.SEARCH, ref moved);
                if (moved)
                {
                    ArmUp();
                    LoadUp();
                    CheckStuck(delta);
                    return;
                }
            }
            switch (State)
            {
                case BotRules.S.ENGAGE:
                    Engage(delta);
                    break;
                case BotRules.S.CHASE:
                    MoveTo(LastSeenPos, delta);
                    GoSoftly();
                    FacePoint(LastSeenPos + GVec3.UP * 1.4f, delta, 0.6);
                    break;
                case BotRules.S.COVER:
                    Cover(delta);
                    break;
                case BotRules.S.HEAL:
                    motion.MoveDir = GVec2.ZERO;
                    if (SeeTarget)
                        FacePoint(G(Target.ChestPosition()), delta, 0.8);
                    if (!motion.Healing)
                    {
                        if (HpValue < HpMax && Medkits > 0 && !StartHeal())
                            State = BotRules.S.ENGAGE;
                        else if (HpValue >= HpMax || Medkits <= 0)
                            State = BotRules.S.ENGAGE;
                    }
                    break;
                default:
                    Search(delta);
                    break;
            }
            ArmUp();
            LoadUp();
            ZoneClampMove();
            CheckStuck(delta);
        }

        // --- perception -------------------------------------------------------------------------------------------

        /// <summary>
        /// _perceive(): a look for the target (its chest or head in sight within 85 m, in the 70 degree field of view of
        /// the body's facing, or alerted, or within 6 m: BotSteer.Looks). A first sight draws the reaction (the level's x
        /// 0.8 to 1.25), and whether the first burst aims at the head; EASY and NORMAL wait longer for a player who has not
        /// fired in 3 s (0.6 to 0.9 s NORMAL, 0.9 to 1.2 s EASY), so an idle newcomer is not dropped at GO.
        /// </summary>
        public void Perceive()
        {
            bool was = SeeTarget;
            SeeTarget = false;
            if (Target == null || !Target.IsAlive)
                return;
            Vector3 head = Target.HeadPosition();
            Vector3 chest = Target.ChestPosition();
            if (!BotSteer.Looks(motion.AimYaw, EyeG(), G(chest), Now() - LastSeenTime, Now() - LastAttackedTime))
                return;
            if (CanSee(chest) || CanSee(head))
            {
                SeeTarget = true;
                LastSeenPos = Pos(Target);
                LastSeenTime = Now();
                HasInfo = true;
                Hunt.Saw(LastSeenPos);
                if (!was)
                {
                    BotLevel p = P;
                    Reaction = p.Reaction * rng.RandfRange(0.8, 1.25);
                    TrackTime = 0.0;
                    AimHead = rng.Randf() < p.Head;
                    if (Difficulty < 2 && Now() - Target.LastShotTime > 3.0)
                    {
                        double lo = Difficulty == 1 ? 0.6 : 0.9;
                        Reaction = Math.Max(Reaction, rng.RandfRange(lo, lo + 0.3));
                    }
                }
            }
        }

        /// <summary>
        /// hear(pos, loudness): a sound at `pos` (Godot space) within the level's hearing x `loudness` tells the bot where to
        /// look while it does not see its target (last seen a second ago at least: it goes there). Nothing before the doors open.
        /// </summary>
        public void Hear(GVec3 pos, double loudness)
        {
            if (wait.On)
                return;
            if (BotSteer.Hears(motion.Position, pos, Level != null ? Level.Hear : BotSteer.HEAR_DEFAULT_M, loudness))
            {
                if (!SeeTarget)
                {
                    LastSeenPos = pos;
                    HasInfo = true;
                    Hunt.Heard(pos);
                    if (Now() - LastSeenTime > 1.0)
                        LastSeenTime = Now() - 1.0;
                }
            }
        }

        /// <summary>hear(pos, loudness) of a sound at the Unity place `pos` (a fighter's: the arena's senses).</summary>
        public void Hear(Vector3 pos, double loudness) => Hear(G(pos), loudness);

        // --- decisions --------------------------------------------------------------------------------------------

        /// <summary>
        /// _decide(delta): low (under 42 % HP) with a medkit, every 3 s at most: a shield wall toward the target in sight
        /// and the heal behind it (the level's shield chance), else to cover (_find_cover) to heal there; under fire in
        /// the open (hit in the last 0.25 s, the target over 5 m away) a wall toward the shooter a third as often; then
        /// ENGAGE the target in sight (or from behind a cover: Bot.Peek.cs), CHASE where it was last seen or heard (12 s; SEARCH once
        /// there), else SEARCH.
        /// HEAL ends when shot at with the target in sight.
        /// </summary>
        public void Decide(double delta)
        {
            decisionTimer -= delta;
            bool low = HpValue < HpMax * 0.42;
            if (State == BotRules.S.HEAL)
            {
                if (SeeTarget && Now() - LastAttackedTime < 0.5)
                {
                    CancelHeal();
                    State = BotRules.S.ENGAGE;
                }
                return;
            }
            if (low && Medkits > 0 && State != BotRules.S.COVER && decisionTimer <= 0.0)
            {
                decisionTimer = 3.0;
                if (Peek.Hidden)
                {
                    State = BotRules.S.HEAL;        // behind a cover already: there
                    return;
                }
                if (SeeTarget && Shields > 0 && shieldCooldown <= 0.0 && rng.Randf() < P.Shield)
                {
                    shieldCooldown = 8.0;
                    DeployShield(Target.transform.position - transform.position, 2f);
                    State = BotRules.S.HEAL;
                    Crouch(true);
                    return;
                }
                CoverPoint = FindCover();
                if (CoverPoint != GVec3.INF)
                {
                    State = BotRules.S.COVER;
                    return;
                }
            }
            if (State == BotRules.S.COVER)
                return;
            if (Peek.On)
            {
                State = BotRules.S.ENGAGE;          // (from behind its cover, in sight of him or not: Bot.Peek.cs)
                return;
            }
            if (SeeTarget && Shields > 0 && shieldCooldown <= 0.0 && Now() - LastAttackedTime < 0.25
                && motion.Position.DistanceTo(Pos(Target)) > 5.0 && rng.Randf() < P.Shield * 0.3)
            {
                // Under fire in the open: drop a wall toward the shooter and keep fighting around it.
                shieldCooldown = 10.0;
                DeployShield(Target.transform.position - transform.position, 2f);
            }
            if (SeeTarget)
            {
                State = BotRules.S.ENGAGE;
            }
            else if (HasInfo && Now() - LastSeenTime < 12.0)
            {
                State = BotRules.S.CHASE;
                if (motion.Position.DistanceTo(LastSeenPos) < 1.5)
                {
                    HasInfo = false;
                    State = BotRules.S.SEARCH;
                    Hunt.LookRound(motion.AimYaw, BotHunt.LAST_MIN_S, BotHunt.LAST_MAX_S, rng);
                }
            }
            else
            {
                State = BotRules.S.SEARCH;
            }
        }

        /// <summary>
        /// _zone_pressure(delta): true while the bot should head into the safe zone (only in the fight), keeping Zone.Goal
        /// (BotRules.ZonePressure over the arena's zone_at(elapsed + ZONE_AHEAD_S) and closest_nav_point).
        /// </summary>
        public bool ZonePressure(double delta)
        {
            Arena a = BrainArena();
            if (a == null || a.Phase != ArenaPhase.Fight)
                return false;
            (GVec3 c, double r) = a.ZoneAt(a.Elapsed + BotRules.ZONE_AHEAD_S);
            return BotRules.ZonePressure(Zone, motion.Position, delta, c, r, closestNav, rng);
        }

        /// <summary>
        /// _zone_clamp_move(): while the zone is closing (the fight, not stationary), never step outward across its edge
        /// (strafing, backing off): BotSteer.ZoneClamp on move_dir.
        /// </summary>
        public void ZoneClampMove()
        {
            Arena a = BrainArena();
            if (a == null || a.Phase != ArenaPhase.Fight || a.ZoneState == "stationary" || motion.MoveDir.Length() < 0.05)
                return;
            motion.MoveDir = BotSteer.ZoneClamp(motion.MoveDir, motion.AimYaw, motion.Position, a.ZoneCenterGodot, a.ZoneRadius);
        }

        // --- teams (DUO / SQUAD) ----------------------------------------------------------------------------------

        /// <summary>
        /// _retarget(): whom to fight: the UP enemy in sight nearest (within 85 m), else the one that hit it in the last
        /// 3 s, else a knocked enemy in sight, else the nearest one alive (a knocked one counted 30 m farther). A new face
        /// is a new sight: the reaction time again.
        /// </summary>
        public void Retarget()
        {
            FighterBase best = null;
            double bestD = double.PositiveInfinity;
            for (int i = 0; i < Enemies.Count; i++)
            {
                FighterBase e = Enemies[i];
                if (e != null && e.IsAlive && !KnockedOf(e))
                {
                    double d = motion.Position.DistanceTo(Pos(e)), counts = d + Crowded(e);
                    if (counts < bestD && d < 85.0 && (CanSee(e.ChestPosition()) || CanSee(e.HeadPosition())))
                    {
                        best = e;
                        bestD = counts;
                    }
                }
            }
            if (best == null && LastAttacker != null && LastAttacker.IsAlive && Now() - LastAttackedTime < 3.0
                && Enemies.Contains(LastAttacker))
                best = LastAttacker;
            if (best == null)
            {
                for (int i = 0; i < Enemies.Count; i++)
                {
                    FighterBase e = Enemies[i];
                    if (e != null && e.IsAlive && KnockedOf(e))
                    {
                        double d = motion.Position.DistanceTo(Pos(e));
                        if (d < bestD && CanSee(e.ChestPosition()))
                        {
                            best = e;
                            bestD = d;
                        }
                    }
                }
            }
            if (best == null)
            {
                for (int i = 0; i < Enemies.Count; i++)
                {
                    FighterBase e = Enemies[i];
                    if (e != null && e.IsAlive)
                    {
                        double d = motion.Position.DistanceTo(Pos(e)) + (KnockedOf(e) ? 30.0 : 0.0);
                        if (d < bestD)
                        {
                            best = e;
                            bestD = d;
                        }
                    }
                }
            }
            if (best != null && best != Target)
            {
                Target = best;
                SeeTarget = false;              // a new face: the reaction time again
                TrackTime = 0.0;
            }
        }

        // f.knocked: the bot's own, or a team arena's answer for another (no team arena: nobody is knocked)
        bool KnockedOf(FighterBase f) => f == this ? motion.Knocked : TeamArena != null && TeamArena.Knocked(f);

        // --- searching and cover ----------------------------------------------------------------------------------

        /// A bot that searches and does not move for this long (s) takes another point.
        const double SEARCH_STAND_S = 0.5;
        double searchStood;

        /// <summary>
        /// _search(delta): to one place after the other (OwnWay as a round starts, then NextPlace), looking ahead; at each it stands for
        /// a moment and looks to both sides (LooksRound). Another place too (not in the Godot game) when it stands: right over or under its point, or where
        /// the mesh leads no nearer.
        /// </summary>
        public void Search(double delta)
        {
            Arena a = BrainArena();
            searchStood = motion.MoveDir.Length() < 0.2 ? searchStood + delta : 0.0;
            bool none = WanderPoint == GVec3.INF;
            if (none || motion.Position.DistanceTo(WanderPoint) < 1.5 || searchStood > SEARCH_STAND_S)
            {
                searchStood = 0.0;
                GVec3 way = none && a != null ? OwnWay(a) : GVec3.INF;
                WanderPoint = way != GVec3.INF ? way : a != null ? NextPlace(a) : motion.Position;
                if (!none)
                {
                    Hunt.LookRound(motion.AimYaw, BotHunt.PLACE_MIN_S, BotHunt.PLACE_MAX_S, rng);
                    motion.MoveDir = GVec2.ZERO;
                    motion.Sprinting = false;
                    return;
                }
            }
            MoveTo(WanderPoint, delta);
            GoSoftly();
            GVec3 look = WanderPoint + GVec3.UP * 1.5f;
            FacePoint(look, delta, 0.5);
        }

        /// <summary>
        /// _cover(delta): to the cover point, facing the target in sight (else past the point); there (1 m, or 3 m out of
        /// sight) it heals (HEAL). No point: ENGAGE.
        /// </summary>
        public void Cover(double delta)
        {
            if (CoverPoint == GVec3.INF)
            {
                State = BotRules.S.ENGAGE;
                return;
            }
            MoveTo(CoverPoint, delta);
            if (SeeTarget)
                FacePoint(G(Target.ChestPosition()), delta, 0.8);
            else
                FacePoint(CoverPoint + (CoverPoint - motion.Position) + GVec3.UP * 1.4f, delta, 0.5);
            if (motion.Position.DistanceTo(CoverPoint) < 1.0 || (!SeeTarget && motion.Position.DistanceTo(CoverPoint) < 3.0))
            {
                State = BotRules.S.HEAL;
                CoverPoint = GVec3.INF;
            }
        }

        /// <summary>
        /// _find_cover(): the arena's cover point (the map's) 1.5 to 20 m away that hides its middle (1.1 m up) from the
        /// target's eyes (the map and the walls, MASK_SIGHT), the nearest and farthest from the target first (the score:
        /// its distance less 0.3 x the target's), among the first 40 in range; INF when none (or no arena or target).
        /// </summary>
        public GVec3 FindCover()
        {
            Arena a = BrainArena();
            if (a == null || Target == null)
                return GVec3.INF;
            GVec3 best = GVec3.INF;
            double bestScore = double.PositiveInfinity;
            Vector3 teye = Target.EyePosition();
            GVec3 tpos = Pos(Target);
            IReadOnlyList<Vector3> pts = a.Map.CoverPoints;
            int tries = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                GVec3 cp = GodotSpace.ToGodot(pts[i]);
                double d = motion.Position.DistanceTo(cp);
                if (d > 20.0 || d < 1.5)
                    continue;
                tries++;
                if (tries > 40)
                    break;
                GVec3 probe = cp + GVec3.UP * 1.1f;
                if (!SightBlocked(teye, W(probe)))
                    continue;
                double score = d - cp.DistanceTo(tpos) * 0.3;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = cp;
                }
            }
            return best;
        }

        // intersect_ray(from -> to, MASK_SIGHT) not empty: the map or a wall between two Unity places (a ray skips the
        // hit zones and a collider it starts inside, as Godot's)
        static bool SightBlocked(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len <= 0f)
                return false;
            return Physics.Raycast(from, d / len, len, FighterBase.SightMask, QueryTriggerInteraction.Ignore);
        }

        // --- the aim and the body ---------------------------------------------------------------------------------

        /// <summary>
        /// _face_point(point, delta, speed_mult): the aim turned toward `point` (Godot space) at the level's turn rate x
        /// `speedMult` (BotRules.FacePoint from the eyes); true once it is on it.
        /// </summary>
        public bool FacePoint(GVec3 point, double delta, double speedMult)
        {
            return BotRules.FacePoint(EyeG(), point, P.Turn, speedMult, delta, ref motion.AimYaw, ref AimPitch);
        }

        /// <summary>
        /// set_stance(s): false when it may not change (eliminated, knocked, no room for the new body); a nudge for room
        /// moves the bot at once (FollowNudge).
        /// </summary>
        public bool TakeStance(MotionStance s)
        {
            bool taken = FighterMotion.SetStance(ref motion, s, world);
            FollowNudge();
            return taken;
        }

        /// <summary>set_crouch(on): crouch, or stand.</summary>
        public void Crouch(bool on) => TakeStance(on ? MotionStance.Crouch : MotionStance.Stand);

        /// <summary>eye_position() in Godot space: the feet + the stance's eye height.</summary>
        public GVec3 EyeG() => motion.Position + GVec3.UP * (float)FighterMotion.EyeHeight(motion.Stance);

        // the arena's own Godot space of a Unity place (the bot's parent is the arena)
        GVec3 G(Vector3 world)
        {
            Transform p = transform.parent;
            return GodotSpace.ToGodot(p != null ? p.InverseTransformPoint(world) : world);
        }

        // ... and back
        Vector3 W(GVec3 godot)
        {
            Transform p = transform.parent;
            Vector3 local = GodotSpace.ToUnity(godot);
            return p != null ? p.TransformPoint(local) : local;
        }

        // f.global_position (Godot space)
        GVec3 Pos(FighterBase f) => G(f.transform.position);

        // bot.gd's `arena`: the Arena the bot is in (its parent's: looked up again until there is one, a bot made before
        // it is put under an arena finds it then; once found it is kept), with closest_nav_point as a delegate
        Arena BrainArena()
        {
            if (brainArena is null)
            {
                Arena found = GetComponentInParent<Arena>();
                if (found != null)
                {
                    brainArena = found;
                    closestNav = NavPoint;      // (Godot's mesh height: Bot.Move.cs)
                }
            }
            return brainArena;
        }
    }
}
