// The qa lane (STEP 4): tests/match_lab.gd (pin 0f78631), MATCH LAB, a measuring tool (no pass / fail; tools/qa/run_checks.sh
// does not run it): whole offline matches played by a pilot with a player's thumb (Thumb, the thumb model) against the
// game's own bots, at the game's own pace (no fixed frame rate: the bots' timers and the animations run on the wall
// clock, so a match keeps time with it; each logs the game's speed). LW_MATCH_MODE solo (TRAINING GROUND, 1 v 1, at
// LW_MATCH_LEVEL 0 EASY, 1 NORMAL, 2 HARD), duo (the player and a bot teammate against two bots) or squad (4 against 4).
// The pilot walks the navigation mesh toward the nearest enemy (into the safe zone when out of it, turning the view along
// the way); when an enemy comes into sight it reacts after 0.25-0.4 s (out of sight for less than LOST_S is no new
// sighting), turns onto its chest with a look drag, lifts, and fires press after press (the thumb's families, weighted
// as players fight), strafing in most presses and now and then crouched; out of sight and not hit for HEAL_QUIET_S it
// heals below HEAL_BELOW and (DUO, SQUAD) revives a knocked teammate. The gun: LW_MATCH_GUN, else a random pickable one
// at each of the player's picks. One JSON line a match to LW_MATCH_OUT (the row tools/qa/match_lab_report.py reads), a
// MATCH line each (LW_MATCH_TRACE=1: a line for each sighting, press, heal and hit taken), "MATCH LAB DONE matches=N
// bad=M" (bad: a match that never ended); it returns M (2: a setup it refuses). The options, the seeds, the dice, the
// choices and the lines are MatchLabRules', the numbers and the row MatchBook's (engine-free, checked against Godot's
// own functions); this is the run itself, tick by tick where Godot's awaits physics frames. Positions are the arena's own
// Godot space (the fighters' Motion.Position, as global_position in the Godot arena); the thumb and the sight lines read
// Unity's world in Godot's axes. The arena's HUD (in this base its temporary touch driver) runs on, as Godot's: it sets
// the stick each frame and the pilot sets it again before each tick's move. The parts other lanes bring are stubs: the
// shots, the spread, the pick, the heal and the fighters' signals (TODO(combat)), the team matches and their revives
// (TODO(squad)) (MatchGaps, LabGaps, TourGaps); the bots that fight come with the brain lane.
//   LW_AUTOTEST=script:res://tests/match_lab.gd with the LW_MATCH_* options (uwrun test <worktree> playmode
//   WolfArena.Tour.Tests.AutoTourEntry); its own checks: MatchLabTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using Object = UnityEngine.Object;

namespace WolfArena.Tour.Tests
{
    [GodotScript("res://tests/match_lab.gd")]
    public sealed class MatchLab : ScriptTour
    {
        const double TICK = MatchLabRules.TICK;

        long bad;
        AutoTour at;
        Arena arena;
        Player p;
        Thumb thumb;
        readonly Pcg32 rng = new Pcg32();
        StreamWriter output;
        MatchLabRules.Options o;
        List<string> pickable;
        long tick;
        int phase = -1;
        long prepRound = -1;
        long prepTicks;
        // the pilot
        IFighterView foe;
        double react;
        double aimT;
        double gap;
        bool armed;
        bool pressing;
        bool crouched;
        double strafe;
        double strafeT;
        double quiet;
        double unseen;
        List<GVec3> path = new List<GVec3>();
        int pathI;
        double pathT;
        // the numbers
        readonly MatchBook book = new MatchBook();
        // the pilot's questions each tick, made once (per-frame code allocates nothing): Fighters' list, filled again at
        // each call (no caller holds it across another), and what the rules ask of each fighter
        readonly List<IFighterView> fighters = new List<IFighterView>();
        readonly Func<IFighterView, bool> enemyUp;
        readonly Func<IFighterView, double> distance;
        readonly Func<IFighterView, bool> seen;
        readonly Func<IFighterView, bool> knocked;
        readonly Func<IFighterView, bool> mate;
        readonly Func<IFighterView, bool> alive;
        readonly Func<IFighterView, bool> nobodyElse;
        readonly Func<IFighterView, GVec3> position;

        public MatchLab()
        {
            enemyUp = f => Enemy(f) && f.Alive;
            distance = f => PlayerPos.DistanceTo(Pos(f));
            seen = f => TourGaps.CanSee(p, TourGaps.ChestPosition(f)) || TourGaps.CanSee(p, TourGaps.HeadPosition(f));
            knocked = Knocked;
            mate = f => !ReferenceEquals(f, p) && !Enemy(f);
            alive = f => f.Alive;
            nobodyElse = NobodyElse;
            position = Pos;
        }

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            o = MatchLabRules.Read(Environment.GetEnvironmentVariable);
            pickable = new List<string>(LabGaps.Pickable());
            if (MatchLabRules.BadSetup(o, pickable))
            {
                at.LogLine(MatchLabRules.BAD_SETUP_LINE);
                yield return Gave(2);
                yield break;
            }
            output = AimLab.OpenOut(o.OutPath);
            if (output == null)
            {
                at.LogLine(MatchLabRules.CannotWriteLine(o.OutPath));
                yield return Gave(2);
                yield break;
            }
            at.Game.Practice = false;
            at.Game.Settings["difficulty"] = o.Level;
            at.LogLine(MatchLabRules.HeaderLine(o, at.Game.RoundsToWin()));
            for (long m = 0; m < o.Matches; m++)
            {
                rng.Seed = (ulong)MatchLabRules.MatchSeed(o, m);
                yield return Match(m, o.Level, o.MaxS);
            }
            CloseOut();
            at.LogLine(MatchLabRules.DoneLine(o.Matches, bad));
            yield return Gave((int)bad);
        }

        /// <summary>_log(what): a trace line (LW_MATCH_TRACE=1; the callers build `what` only then).</summary>
        void Trace(string what) => at.LogLine(MatchLabRules.TraceLine(tick, what));

        // ------------------------------------------------------------------ one match

        /// <summary>_match: one match from the lobby's TRAINING GROUND to its result (at most `maxS` game seconds), its row
        /// to the JSON lines and its MATCH line.</summary>
        IEnumerator Match(long index, long level, double maxS)
        {
            long size = MatchLabRules.ModeSize(o.Mode);
            at.Game.TeamMatch = size > 0 ? MatchGaps.OfflineMatch(size, "training", level) : new GDict();
            yield return at.GotoArena();
            yield return at.Wait(1.0);
            arena = AutoTour.CurrentArena();
            p = arena != null ? arena.Player : null;
            if (p == null)
            {
                at.LogLine(MatchLabRules.NoArenaLine(index));
                bad += 1;
                yield break;
            }
            thumb = new Thumb(p, rng);
            LabGaps.SeedSpread(p, (long)(rng.Seed + 1));
            ResetNumbers();
            TourGaps.ConnectFired(p, OnFired);
            p.HitLanded += OnHit;
            p.Damaged += OnHurt;
            MatchGaps.ConnectDied(p, OnPlayerDown);
            MatchGaps.ConnectKnockedDown(p, OnPlayerDown);
            MatchGaps.ConnectRevived(p, (v, by) => book.OnPlayerRevived());
            foreach (IFighterView f in Fighters())
            {
                if (!Enemy(f))
                    continue;
                IFighterView enemy = f;
                MatchGaps.ConnectDied(f, OnFoeDown);
                MatchGaps.ConnectKnockedDown(f, OnFoeDown);
                MatchGaps.ConnectRevived(f, (v, by) => book.OnFoeRevived(v));
                MatchGaps.ConnectDamaged(f, (amount, from, head, attacker) => OnFoeHurt(amount, attacker, enemy));
            }
            long wall0 = AutoTour.TicksMsec();
            long tick0 = tick;
            bool ended = false;
            while ((tick - tick0) * TICK < maxS)
            {
                if (Gone())
                    break;
                if (arena.ResultShown)
                {
                    ended = true;
                    break;
                }
                Step();
                yield return AutoTour.PhysicsFrame;
                tick += 1;
            }
            if (Gone())
            {
                bad += 1;
                at.LogLine(MatchLabRules.WentAwayLine(index));
                yield break;
            }
            if (pressing || thumb.FireHeld || thumb.AreaHeld)
                EndPress();
            p.MoveDir = Vector2.zero;
            double gameS = (tick - tick0) * TICK;
            double wallS = (AutoTour.TicksMsec() - wall0) / 1000.0;
            if (!ended)
            {
                bad += 1;
                at.LogLine(MatchLabRules.NoResultLine(index, gameS));
            }
            GDict row = Row(index, level, ended, gameS, wallS);
            output.Write(MatchLabRules.JsonLine(row) + "\n");
            output.Flush();
            at.LogLine(MatchLabRules.MatchLine(row));
            Time.timeScale = 1f;
            at.Game.TeamMatch = new GDict();
        }

        /// <summary>is_instance_valid(arena) and is_instance_valid(p), failed: the match's scene went away.</summary>
        bool Gone() => arena == null || p == null;

        /// <summary>_reset_numbers: the pilot's state and the numbers at a match's start.</summary>
        void ResetNumbers()
        {
            phase = -1;
            prepRound = -1;
            prepTicks = 0;
            foe = null;
            pressing = false;
            armed = false;
            crouched = false;
            book.Reset();
            path = new List<GVec3>();
        }

        /// <summary>_fighters: the arena's fighters that are still there (the one list, filled again).</summary>
        List<IFighterView> Fighters()
        {
            fighters.Clear();
            IReadOnlyList<IFighterView> all = arena.Fighters;
            for (int i = 0; i < all.Count; i++)
            {
                IFighterView f = all[i];
                if (f is Object uo ? uo != null : f != null)
                    fighters.Add(f);
            }
            return fighters;
        }

        /// <summary>_enemy(f): another fighter, of the other side (the 1 v 1: every other one).</summary>
        bool Enemy(IFighterView f) => !ReferenceEquals(f, p) && (p.Team < 0 || f.Team != p.Team);

        /// <summary>_score: [the player's side's rounds won, the other side's].</summary>
        long[] Score() => o.Mode == "solo" ? new long[] { arena.ScorePlayer, arena.ScoreBot } : MatchGaps.TeamScore(arena, p.Team);

        // ------------------------------------------------------------------ the fighters' state

        /// <summary>The player's global_position (the arena's Godot space).</summary>
        GVec3 PlayerPos => p.Motion.Position;

        /// <summary>f.global_position (the arena's Godot space): the player's and the bots' bodies where their last tick
        /// left them.</summary>
        GVec3 Pos(IFighterView f) => f switch
        {
            Player pl => pl.Motion.Position,
            Bot b => b.Motion.Position,
            _ => AutoTour.ArenaGodot(arena, f.Position),
        };

        /// <summary>f.knocked.</summary>
        static bool Knocked(IFighterView f) => f switch
        {
            Player pl => pl.Motion.Knocked,
            Bot b => b.Motion.Knocked,
            _ => throw new NotSupportedException("WolfArena: MATCH LAB knows the player's and the bots' state, not a " + f.GetType().Name + "'s"),
        };

        /// <summary>f.hp (the combat lane's through the arena's seam, Arena.Combat).</summary>
        double Hp(IFighterView f) => arena.Combat.Hp(f);

        /// <summary>f.name: the fighter's node (here GameObject) name, in the trace.</summary>
        static string Name(IFighterView f) => f is Component c ? c.gameObject.name : f.DisplayName;

        /// <summary>A point of the arena's Godot space in Unity's world.</summary>
        Vector3 World(GVec3 pos) => arena.transform.TransformPoint(GodotSpace.ToUnity(pos));

        /// <summary>p.set_stance(s) (not instant): the player's own crouch and prone toggles make that same change
        /// (FighterMotion.SetStance); true when it stands so now.</summary>
        bool SetStance(Stance s)
        {
            var now = (Stance)p.Stance;
            if (now == s)
                return true;
            if (s == Stance.Prone || (now == Stance.Prone && s == Stance.Stand))
                p.ToggleProne();
            else
                p.ToggleCrouch();
            return (Stance)p.Stance == s;
        }

        // ------------------------------------------------------------------ each tick

        /// <summary>_step: each physics tick, before the fighters move.</summary>
        void Step()
        {
            var now = (int)arena.Phase;
            if (now != phase)
            {
                OnPhase(phase, now);
                phase = now;
            }
            if (now == (int)ArenaPhase.Prep)
                Prep();
            if (now != (int)ArenaPhase.Fight || !p.Alive || p.Motion.Knocked)
            {
                if (pressing || thumb.FireHeld || thumb.AreaHeld)
                    EndPress();
                foe = null;
                return;
            }
            Pilot();
        }

        /// <summary>_on_phase: into the fight, a round's clock and score; out of it, the round's entry.</summary>
        void OnPhase(int was, int now)
        {
            if (now == (int)ArenaPhase.Fight)
            {
                book.RoundBegins(tick, Score());
                foe = null;
                crouched = false;
                quiet = 0.0;
            }
            else if (was == (int)ArenaPhase.Fight)
            {
                long[] s = Score();
                var foes = new List<object>();
                foreach (IFighterView f in Fighters())
                    if (Enemy(f))
                        foes.Add(arena.Combat.GunId(f));
                book.RoundEnds(arena.RoundIndex, tick, s, arena.Combat.GunId(p), foes, p.Alive && !p.Motion.Knocked);
            }
        }

        /// <summary>_prep: the pick made at once (LW_MATCH_GUN or a random gun on the player's turn), half a second to the
        /// fight.</summary>
        void Prep()
        {
            long r = arena.RoundIndex;
            if (prepRound == r)
                return;
            prepTicks += 1;
            if (prepTicks < MatchLabRules.PREP_TICKS)
                return;
            prepRound = r;
            prepTicks = 0;
            IHud hud = arena.Hud;
            string any = MatchLabRules.AnyGun(rng, pickable);
            switch (MatchLabRules.Prep(o.Mode, r, o.Gun, () => MatchGaps.IPick(arena)))
            {
                case MatchLabRules.PrepMove.PlayerPicks:
                    CloseWeaponPick(hud);
                    MatchGaps.SetBotPickT(arena, -1.0);
                    LabGaps.ApplyPick(arena, o.Gun != "" ? o.Gun : arena.LegalPick(any));
                    break;
                case MatchLabRules.PrepMove.BotPicks:
                    MatchGaps.SetBotPickT(arena, 0.05);           // the bot's turn: it picks now
                    break;
                case MatchLabRules.PrepMove.TeamPick:
                    CloseWeaponPick(hud);
                    MatchGaps.OnWeaponPicked(arena, o.Gun != "" ? o.Gun : any);
                    break;
            }
            if (arena.PrepLeft > MatchLabRules.PREP_LEFT)
                arena.PrepLeft = MatchLabRules.PREP_LEFT;
        }

        /// <summary>hud.close_weapon_pick() (this base has no HUD and so no weapon pick to close).</summary>
        static void CloseWeaponPick(IHud hud)
        {
            if (hud != null)
                hud.CloseWeaponPick();
        }

        // ------------------------------------------------------------------ the pilot

        /// <summary>_pilot: the fight's tick: sight, reaction, the look drag onto the chest, the presses.</summary>
        void Pilot()
        {
            IFighterView seen = VisibleFoe();
            if (seen == null)
            {
                unseen += TICK;
                if (foe != null && unseen < MatchLabRules.LOST_S)
                {
                    if (pressing)
                        PressStep();                 // (a moment out of sight behind a post: the thumb goes on)
                    return;
                }
                if (pressing || thumb.AreaHeld)
                    EndPress();
                if (foe != null && o.Trace)
                    Trace(MatchLabRules.LOSES_SIGHT);
                foe = null;
                quiet += TICK;
                Roam();
                return;
            }
            unseen = 0.0;
            quiet = 0.0;
            if (!ReferenceEquals(seen, foe))
            {
                if (pressing || thumb.AreaHeld)
                    EndPress();
                react = MatchLabRules.ReactTime(rng, foe != null);
                foe = seen;
                if (o.Trace)
                    Trace(MatchLabRules.SeesWhat(Name(seen), PlayerPos.DistanceTo(Pos(seen)), Knocked(seen), Hp(p)));
                aimT = 0.0;
                armed = false;
                thumb.Reset();
                if (p.Healing)
                    MatchGaps.CancelHeal(p);
            }
            FightMoves();
            if (react > 0.0)
            {
                react -= TICK;
                return;
            }
            if (pressing)
            {
                PressStep();
                return;
            }
            if (gap > 0.0)
            {
                gap -= TICK;
                return;
            }
            if (armed)
            {
                armed = false;
                StartPress(seen);
                return;
            }
            double off = thumb.TurnTo(GodotSpace.ToGodot(TourGaps.ChestPosition(seen)), 0.03, 6);
            aimT += TICK;
            if (off <= MatchLabRules.AIM_OK_DEG || aimT >= MatchLabRules.AIM_MAX_S)
            {
                thumb.Stop();                        // the look finger up, the thumb on to FIRE
                armed = true;
                gap = MatchLabRules.AimGap(rng);
                aimT = 0.0;
            }
        }

        /// <summary>_visible_foe: the nearest enemy in sight that is up (the one already fought while it stays in sight),
        /// else the nearest knocked one.</summary>
        IFighterView VisibleFoe() => MatchLabRules.VisibleFoe(Fighters(), foe, enemyUp, distance, seen, knocked);

        /// <summary>_start_press: a family by the weights, now and then a crouch, a strafe, and the press's first tick.</summary>
        void StartPress(IFighterView target)
        {
            string family = MatchLabRules.PickFamily(rng);
            book.PressStarted(family);
            crouched = MatchLabRules.CrouchDraw(rng, crouched, crouch => SetStance(crouch ? Stance.Crouch : Stance.Stand));
            strafe = MatchLabRules.StrafeDraw(rng);
            strafeT = MatchLabRules.StrafeTime(rng);
            thumb.Start(thumb.Make(family), target);
            pressing = true;
            if (o.Trace)
                Trace(MatchLabRules.PressWhat(family, crouched, strafe, thumb.ChestSeen().Length()));
            PressStep();
        }

        void PressStep()
        {
            if (!thumb.Step())
                EndPress();
        }

        /// <summary>_end_press: the thumb up; a press that ran counts, and the next one waits a moment.</summary>
        void EndPress()
        {
            thumb.Stop();
            if (pressing)
            {
                pressing = false;
                book.PressEnded();
                gap = MatchLabRules.PressGap(rng);
                if (o.Trace)
                    Trace(MatchLabRules.PressOverWhat(book.PressShots, book.PressHeads));
            }
            armed = false;
        }

        /// <summary>_fight_moves: the strafe (the stick across, turning now and then).</summary>
        void FightMoves() => p.MoveDir = new Vector2((float)MatchLabRules.StrafeTick(rng, ref strafe, ref strafeT), 0f);

        /// <summary>_roam: out of sight: heal, revive a knocked teammate, or walk (into the safe zone, else toward the
        /// nearest enemy).</summary>
        void Roam()
        {
            if (crouched)
                crouched = !SetStance(Stance.Stand);
            if (p.Healing || p.Motion.Reviving)
            {
                p.MoveDir = Vector2.zero;
                return;
            }
            if (quiet > 1.5 && (tick - book.HurtLast) * TICK > MatchLabRules.HEAL_QUIET_S && Hp(p) < MatchLabRules.HEAL_BELOW
                && p.Medkits > 0)
            {
                p.UseMedkit();
                p.MoveDir = Vector2.zero;
                if (o.Trace)
                    Trace(MatchLabRules.HealsWhat(Hp(p)));
                return;
            }
            if (o.Mode != "solo" && quiet > 1.0)
            {
                IFighterView mate = KnockedMate();
                if (mate != null)
                {
                    if (ReferenceEquals(MatchGaps.ReviveCandidate(arena, p), mate) && MatchGaps.StartRevive(arena, p, mate))
                    {
                        p.MoveDir = Vector2.zero;
                        return;
                    }
                    WalkTo(Pos(mate));
                    return;
                }
            }
            WalkTo(MatchLabRules.RoamGoal(Fighters(), arena.ZoneCenterGodot, arena.InZone(GodotSpace.ToUnity(PlayerPos)), PlayerPos,
                enemyUp, position));
        }

        /// <summary>_knocked_mate: the nearest knocked teammate within REVIVE_GO_M that nobody else revives.</summary>
        IFighterView KnockedMate()
        {
            return MatchLabRules.KnockedMate(Fighters(), mate, alive, knocked, nobodyElse, distance);
        }

        bool NobodyElse(IFighterView f)
        {
            IFighterView by = MatchGaps.RevivedBy(f);
            return by == null || ReferenceEquals(by, p);
        }

        /// <summary>_walk_to: along the navigation mesh (the path asked for again every PATH_EVERY_S once nav_map.is_valid():
        /// arena.NavReady, set where Godot's arena sets nav_map, _on_nav_baked), the view turning toward the way
        /// ahead.</summary>
        void WalkTo(GVec3 goal)
        {
            pathT -= TICK;
            if (pathT <= 0.0 && arena.NavReady)
            {
                pathT = MatchLabRules.PATH_EVERY_S;
                path = AutoTour.NavPath(arena, World(PlayerPos), World(goal));
                pathI = 0;
            }
            if (MatchLabRules.NextCorner(path, ref pathI, PlayerPos, out GVec3 to))
            {
                p.AimYaw = MatchLabRules.WalkYaw(p.AimYaw, to);
                p.AimPitch = MatchLabRules.WalkPitch(p.AimPitch);
                TourGaps.ForgetAimHold(p);
                p.MoveDir = new Vector2(0f, 1f);
                return;
            }
            p.MoveDir = Vector2.zero;
        }

        // ------------------------------------------------------------------ the numbers (the fighters' signals)

        void OnHit(IFighterView target, float amount, bool headshot, Vector3 pos, bool killed)
        {
            if (!Enemy(target))
                return;
            book.OnHit(tick, target, Knocked(target), amount, headshot, () => Hp(target));
        }

        void OnFoeHurt(float amount, IFighterView attacker, IFighterView f) =>
            book.OnFoeHurt(tick, f, ReferenceEquals(attacker, p), () => Knocked(f), amount, () => Hp(f));

        void OnFired() => book.OnFired();

        void OnFoeDown(IFighterView victim, IFighterView killer, bool headshot) =>
            book.OnFoeDown(tick, victim, ReferenceEquals(killer, p), headshot, () => arena.Combat.WeaponId(p),
                () => PlayerPos.DistanceTo(Pos(victim)), () => Knocked(victim));

        void OnHurt(float amount, Vector3 from, bool head, IFighterView attacker)
        {
            if (book.OnHurt(tick, amount, attacker != null && !ReferenceEquals(attacker, p), p.Motion.Knocked, () => Hp(p)) && o.Trace)
                Trace(MatchLabRules.HitByWhat(Name(attacker), amount, head, Hp(p)));
        }

        void OnPlayerDown(IFighterView victim, IFighterView killer, bool headshot) =>
            book.OnPlayerDown(tick, killer != null && !ReferenceEquals(killer, p), headshot, () => arena.Combat.WeaponId(killer));

        /// <summary>_row: the match's row (the fighters' stats: the arena's seam, Arena.Combat).</summary>
        GDict Row(long index, long level, bool ended, double gameS, double wallS)
        {
            GDict allies = MatchBook.Side();
            GDict enemies = MatchBook.Side();
            foreach (IFighterView f in Fighters())
            {
                if (ReferenceEquals(f, p))
                    continue;
                MatchStats fs = arena.Combat.Stats(f);
                MatchBook.AddTo(Enemy(f) ? enemies : allies, fs.Shots, fs.Hits, fs.Headshots, fs.Damage);
            }
            MatchStats st = arena.Combat.Stats(p);
            GDict player = MatchBook.PlayerRow(st.Shots, st.Hits, st.Headshots, st.Damage, st.Kills, MatchGaps.Knocks(p),
                MatchGaps.Revives(p), st.Taken, MatchGaps.Healed(p));
            return book.Row(o.Mode, level, o.Gun, index, ended, gameS, wallS, Score(), player, allies, enemies);
        }

        void CloseOut()
        {
            output?.Dispose();
            output = null;
        }
    }
}
