// The qa lane (STEP 3): tests/aim_lab.gd (pin 0f78631), AIM LAB, a measuring tool (no pass / fail on its numbers;
// tools/qa/run_checks.sh runs only its repeat check, LW_LAB_REPEAT: AimLabTests): what a player's thumb (Thumb, the
// thumb model) gets from each gun, pressing and dragging FIRE the ways players do, at the arena's bot (frozen, silent,
// endless HP) DISTS metres away where the eye and the shoulder camera see its head and chest: standing, crouched or
// strafing (or TRAINING GROUND's target dummy where the game puts it: LW_LAB_PRACTICE=1). For every gun, distance,
// target and aim assist (a cell) the thumb presses FIRE in each of the families REPS times in a seeded shuffle, then
// the timed kills; each press is seeded on its own (from LW_LAB_SEED, the cell and the press's number), so a cell
// played twice meets the same presses. One JSON line a cell to LW_LAB_OUT (the row aim_lab_report.py reads), a LAB line
// each, "AIM LAB DONE cells=N bad=M"; it returns M (2: a setup it refuses). The options, the seeds, the order, the
// strafe, the rows and the lines are AimLabRules' (engine-free, Godot's numbers: ThumbGoldenTests); this is the run
// itself, tick by tick where Godot's awaits physics frames. Positions are the arena's own Godot space (the fighters'
// Motion.Position, as global_position in the Godot arena); the thumb, the shots and the aim helpers read Unity's world
// in Godot's axes. The guns, the shots, the assist and the HUD come with other lanes (LabGaps, TourGaps: TODO(combat),
// TODO(brain), TODO(hud2)).
//   LW_AUTOTEST=script:res://tests/aim_lab.gd with the LW_LAB_* options (uwrun test <worktree> playmode
//   WolfArena.Tour.Tests.AutoTourEntry); its own check: AimLabTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    [GodotScript("res://tests/aim_lab.gd")]
    public sealed class AimLab : ScriptTour
    {
        /// <summary>A cell's play: _cell's {"row": the cell's numbers, "fp": per press its fingerprint}.</summary>
        sealed class CellResult
        {
            public readonly GDict Row;
            public readonly List<object> Fp;

            public CellResult(GDict row, List<object> fp)
            {
                Row = row;
                Fp = fp;
            }
        }

        /// <summary>A played cell: [gun, target, assist, the cell's first play] (LW_LAB_REPEAT plays it again).</summary>
        sealed class Played
        {
            public readonly string Gun;
            public readonly string Target;
            public readonly string Assist;
            public readonly CellResult First;

            public Played(string gun, string target, string assist, CellResult first)
            {
                Gun = gun;
                Target = target;
                Assist = assist;
                First = first;
            }
        }

        long bad;
        long cells;
        long repeats;
        long mismatched;
        AutoTour at;
        Arena arena;
        Player p;
        Bot b;
        readonly Pcg32 rng = new Pcg32();            // the thumb's numbers
        readonly Pcg32 strafeRng = new Pcg32();      // the strafing target's (both seeded for each press: BeginPress)
        Thumb thumb;
        StreamWriter output;
        long tick;
        bool recording;
        string family = "";
        long press;
        long pressShots;
        double shotHead;
        double shotBody;
        readonly AimLabRules.Cell cell = new AimLabRules.Cell();   // _shots, _rises, and the cell's presses and sizes
        string target = "stand";
        GVec3 baseSpot = GVec3.ZERO;                                 // _base
        GVec3 side = GVec3.RIGHT;
        readonly AimLabRules.Strafe strafe = new AimLabRules.Strafe();
        string start = "chest";
        bool gestures;
        string armed = "";                                           // the gun both fighters hold now

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            AimLabRules.Options o = AimLabRules.Read(Environment.GetEnvironmentVariable, LabGaps.Pickable());
            gestures = o.Gestures;
            start = o.Start;
            if (AimLabRules.BadSetup(o))
            {
                at.LogLine(AimLabRules.BAD_SETUP_LINE);
                yield return Gave(2);
                yield break;
            }
            // (a cell it cannot play is no pass: the run would report on the others as if it had, or measure a standing
            // target under a strafing one's name, the assist off under "yes")
            string unknown = AimLabRules.UnknownLine(o, LabGaps.IsWeapon, WeaponIds());
            if (unknown != null)
            {
                at.LogLine(unknown);
                yield return Gave(2);
                yield break;
            }
            List<string> targets = o.Practice ? new List<string> { "stand" } : o.Targets;
            output = OpenOut(o.OutPath);
            if (output == null)
            {
                at.LogLine(AimLabRules.CannotWriteLine(o.OutPath));
                yield return Gave(2);
                yield break;
            }
            at.Game.Practice = o.Practice;
            at.Game.Settings["difficulty"] = 1L;
            yield return at.GotoArena();
            yield return at.Wait(1.0);
            arena = AutoTour.CurrentArena();
            // the prep: the first gun, half a second (this base has no HUD and so no weapon pick to close)
            if (arena.Hud != null)
                arena.Hud.CloseWeaponPick();
            LabGaps.ApplyPick(arena, LabGaps.IsWeapon(o.Guns[0]) ? o.Guns[0] : LabGaps.DEFAULT_PICK);
            arena.PrepLeft = 0.5;
            yield return at.WaitForPhase(arena, ArenaPhase.Fight, 40.0);
            p = arena.Player;
            b = arena.Bot;
            if (p == null || b == null || arena.Phase != ArenaPhase.Fight)
            {
                at.LogLine(AimLabRules.NO_FIGHT_LINE);
                at.Game.Practice = false;
                CloseOut();
                yield return Gave(2);
                yield break;
            }
            thumb = new Thumb(p, rng);
            LabGaps.StopHud(arena);                       // (its stick would reset move_dir)
            b.Frozen = true;
            b.HoldFire = true;
            b.EndlessHp = true;
            TourGaps.SetInvulnerable(b, false);
            TourGaps.ConnectFired(p, OnFired);
            p.HitLanded += OnHit;
            at.LogLine(AimLabRules.HeaderLine(o, targets, (long)AutoTour.ViewSize().x, (long)thumb.Vh));
            // The arena bakes its navigation map on a thread, on the wall clock: placed before it is ready the target
            // would stand on raw points, not the map's (another spot each run, or "no clear spot" at all). The spots wait
            // for it.
            long navFrom = AutoTour.TicksMsec();
            while (!b.NavReady && AutoTour.TicksMsec() - navFrom < AimLabRules.NAV_WAIT_S * 1000.0)
                yield return null;
            if (!b.NavReady)
            {
                at.LogLine(AimLabRules.NavLateLine());
                at.Game.Practice = false;
                CloseOut();
                yield return Gave(2);
                yield break;
            }
            at.LogLine(AimLabRules.NavReadyLine(AutoTour.TicksMsec() - navFrom));
            List<string> dists = o.Dists;
            if (o.Practice)
                dists = new List<string> { AimLabRules.PracticeDist(PlayerPos.DistanceTo(BotPos)) };
            foreach (string distS in dists)
            {
                double dist = GStr.ToFloat(distS);
                if (o.Practice)
                {
                    baseSpot = BotPos;
                    at.LogLine(AimLabRules.DummyLine(PlayerPos.DistanceTo(baseSpot), baseSpot, PlayerPos));
                    bool seen = false;
                    yield return DummySeen(r => seen = r);
                    if (!seen)
                    {
                        at.LogLine(AimLabRules.DUMMY_HIDDEN_LINE);
                        bad += 1;
                        continue;
                    }
                }
                else
                {
                    bool placed = false;
                    yield return Place(dist, r => placed = r);
                    if (!placed)
                    {
                        at.LogLine(AimLabRules.NoSpotLine(dist));
                        bad += 1;
                        continue;
                    }
                }
                double realD = PlayerPos.DistanceTo(BotPos);
                var played = new List<Played>();
                foreach (string t in targets)
                {
                    yield return SetTarget(t);
                    foreach (string gun in o.Guns)
                    {
                        yield return Arm(gun);
                        foreach (string assist in o.Assists)
                        {
                            CellResult first = null;
                            yield return Play(gun, distS, realD, t, assist, o, true, r => first = r);
                            played.Add(new Played(gun, t, assist, first));
                        }
                    }
                }
                if (o.Repeat)
                {
                    // This distance's cells once more, in reverse order: other cells (and their timed kills, which stop
                    // early) ran before each one now. A cell must play the same presses again.
                    for (int i = played.Count - 1; i >= 0; i--)
                    {
                        Played c = played[i];
                        if (c.Target != target)
                            yield return SetTarget(c.Target);
                        if (c.Gun != armed)
                            yield return Arm(c.Gun);
                        CellResult again = null;
                        yield return Play(c.Gun, distS, realD, c.Target, c.Assist, o, false, r => again = r);
                        Compare(c, distS, again);
                    }
                }
                yield return SetTarget("stand");
            }
            CloseOut();
            at.Game.Practice = false;
            p.HitLanded -= OnHit;
            TourGaps.DisconnectFired(p, OnFired);
            at.LogLine(AimLabRules.DoneLine(cells, bad, o.Repeat, repeats, mismatched));
            yield return Gave((int)bad);
        }

        // Weapons.DEFS.keys(), read only when a line names them (as Godot's % reads them only then).
        static IEnumerable<string> WeaponIds()
        {
            foreach (string id in LabGaps.WeaponIds())
                yield return id;
        }

        // ------------------------------------------------------------------ the arena's places

        /// <summary>The player's global_position (the arena's Godot space).</summary>
        GVec3 PlayerPos => p.Motion.Position;

        /// <summary>The bot's global_position (the arena's Godot space).</summary>
        GVec3 BotPos => b.Motion.Position;

        /// <summary>p.global_position = pos; p.velocity = ZERO: the player placed there, still, on its aim (its pitch
        /// level: the lab aims it again before each look).</summary>
        void PlacePlayer(GVec3 pos) => p.ResetForRound(GodotSpace.ToUnity(pos), p.AimYaw);

        /// <summary>b.global_position = pos; b.velocity = ZERO.</summary>
        void PlaceBot(GVec3 pos) => b.Place(GodotSpace.ToUnity(pos));

        /// <summary>A point of the arena's Godot space in Unity's world.</summary>
        Vector3 World(GVec3 pos) => arena.transform.TransformPoint(GodotSpace.ToUnity(pos));

        /// <summary>A direction of the arena's Godot space in Unity's world.</summary>
        Vector3 WorldDir(GVec3 dir) => arena.transform.TransformDirection(GodotSpace.ToUnity(dir));

        // ------------------------------------------------------------------ the cells

        /// <summary>_arm: both fighters take `gun`.</summary>
        IEnumerator Arm(string gun)
        {
            TourGaps.SetLoadout(p, gun);
            TourGaps.SetLoadout(b, gun);
            armed = gun;
            yield return Ticks(24);
        }

        /// <summary>_play: one cell with the assist as named; `record`: its row goes to the JSON lines (a repeat's does
        /// not).</summary>
        IEnumerator Play(string gun, string distS, double realD, string t, string assist, AimLabRules.Options o, bool record,
            Action<CellResult> done)
        {
            TourGaps.SetAssistOn(p, assist == "on");
            yield return CellOf(gun, distS, realD, t, assist, o.Reps, o.Kills, AimLabRules.CellSeed(o.SeedBase, gun, distS, t, assist),
                record, done);
        }

        /// <summary>_begin_press: before press n of a cell, the thumb's and the strafe's numbers start from the cell's seed
        /// and n, and the target from a seeded start (_reset_target).</summary>
        void BeginPress(long cellSeed, long n)
        {
            rng.Seed = (ulong)AimLabRules.PressSeed(cellSeed, n);
            strafeRng.Seed = (ulong)AimLabRules.StrafeSeed(cellSeed, n);
            ResetTarget();
        }

        /// <summary>_seed_run: right before press n is played, the thumb's numbers for the press itself and the gun's
        /// spread (Player.rng) start from the seed too.</summary>
        void SeedRun(long cellSeed, long n)
        {
            rng.Seed = (ulong)AimLabRules.RunSeed(cellSeed, n);
            LabGaps.SeedSpread(p, AimLabRules.SpreadSeed(cellSeed, n));
        }

        /// <summary>_reset_target: standing or crouched on its spot; strafing, at a seeded point of its run, running a
        /// seeded way (placing it stops it: b.velocity = ZERO).</summary>
        void ResetTarget() => PlaceBot(strafe.Reset(strafeRng, target, baseSpot, side, arena.ClosestNavPoint));

        /// <summary>_compare: a cell's second play against its first (LW_LAB_REPEAT).</summary>
        void Compare(Played c, string distS, CellResult again)
        {
            repeats += 1;
            AimLabRules.Compare(c.First.Fp, again.Fp, out int diff, out int shotsDiff);
            at.LogLine(AimLabRules.RepeatLine(c.Gun, distS, c.Target, c.Assist, c.First.Fp.Count, diff, shotsDiff, c.First.Row, again.Row));
            if (diff >= 0)
            {
                mismatched += 1;
                bad += 1;
                at.LogLine(AimLabRules.MismatchLine(diff, c.First.Fp, again.Fp));
            }
        }

        /// <summary>_ticks: n physics ticks, driving the target meanwhile.</summary>
        IEnumerator Ticks(long n)
        {
            for (long i = 0; i < n; i++)
            {
                DriveTarget();
                yield return AutoTour.PhysicsFrame;
                tick += 1;
            }
        }

        // ------------------------------------------------------------------ the target

        /// <summary>
        /// _place: the bot DIST m ahead (or within 2 m of it) where the eye and the shoulder camera see its head and chest
        /// standing, a crouched body's chest, and its chest and head STRAFE_M to either side. From the spawn first, then
        /// from the middle of the map, then (a long distance) from the first spot of FLOOR_X x FLOOR_Z with such a line on
        /// the same floor (sight lines checked first).
        /// </summary>
        IEnumerator Place(double dist, Action<bool> done)
        {
            double[] tries = { dist, dist - 1.0, dist + 1.0, dist - 2.0, dist + 2.0 };
            foreach (bool fromMid in new[] { false, true })
            {
                if (fromMid)
                {
                    PlacePlayer(arena.ClosestNavPoint(arena.ZoneCenterGodot));
                    yield return Ticks(10);
                }
                foreach (double d in tries)
                {
                    foreach (double ang in AimLabRules.ANGLES)
                    {
                        GVec3 dir = AimRules.PlaceDir(p.AimYaw, ang);       // Vector3(0, 0, -1).rotated(UP, aim_yaw + ang)
                        PlaceBot(arena.ClosestNavPoint(PlayerPos + dir * (float)d));
                        yield return Ticks(15);
                        bool clear = false;
                        if (Math.Abs(PlayerPos.DistanceTo(BotPos) - d) < 0.8)
                            yield return Clear(r => clear = r);
                        if (clear)
                        {
                            done(Placed(dist));
                            yield break;
                        }
                    }
                }
            }
            GVec3 chestOff = AutoTour.ArenaGodot(arena, TourGaps.ChestPosition(b)) - BotPos;
            GVec3 headOff = AutoTour.ArenaGodot(arena, TourGaps.HeadPosition(b)) - BotPos;
            foreach (double x in AimLabRules.FLOOR_X)
            {
                foreach (double z in AimLabRules.FLOOR_Z)
                {
                    GVec3 from = arena.ClosestNavPoint(new GVec3((float)x, 0f, (float)z));
                    foreach (double d in tries)
                    {
                        for (int k = 0; k < 24; k++)
                        {
                            GVec3 spot = arena.ClosestNavPoint(from + AimRules.PlaceDir(0.0, 15.0 * k) * (float)d);
                            if (Math.Abs(from.DistanceTo(spot) - d) >= 0.8 || Math.Abs(spot.y - from.y) > 0.3
                                || !SightLines(from, spot, chestOff, headOff))
                                continue;
                            PlacePlayer(from);
                            GVec3 to = spot - from;
                            p.AimYaw = Math.Atan2(-to.x, -to.z);
                            TourGaps.ForgetAimHold(p);
                            yield return Ticks(10);
                            PlaceBot(spot);
                            yield return Ticks(15);
                            bool clear = false;
                            if (Math.Abs(PlayerPos.DistanceTo(BotPos) - d) < 0.8)
                                yield return Clear(r => clear = r);
                            if (clear)
                            {
                                done(Placed(dist));
                                yield break;
                            }
                        }
                    }
                }
            }
            done(false);
        }

        bool Placed(double dist)
        {
            baseSpot = BotPos;
            at.LogLine(AimLabRules.PlacedLine(PlayerPos.DistanceTo(baseSpot), dist));
            return true;
        }

        /// <summary>_sight_lines: the lines _clear checks, as straight rays from where the eye and (about) the shoulder
        /// camera would be standing at `from` facing `spot` (the arena's Godot space): a quick test before anything is
        /// moved there.</summary>
        bool SightLines(GVec3 from, GVec3 spot, GVec3 chestOff, GVec3 headOff)
        {
            GVec3 fwd = spot - from;
            fwd.y = 0f;
            fwd = fwd.Normalized();
            GVec3 across = GVec3.UP.Cross(fwd);
            GVec3 eye = from + GVec3.UP * (float)FighterMotion.EYE_HEIGHT;
            GVec3 cam = from + GVec3.UP * (PlayerCamera.CAM_HEIGHT + PlayerCamera.CAM_RAISE) + fwd.Cross(GVec3.UP) * PlayerCamera.CAM_SHOULDER
                        - fwd * PlayerCamera.CAM_DIST;
            GVec3 chest = spot + chestOff;
            GVec3 head = spot + headOff;
            var m = (float)AimLabRules.STRAFE_M;
            foreach (GVec3 o in new[] { eye, cam })
            {
                foreach (GVec3 pt in new[] { chest, head, chest + GVec3.DOWN * 0.5f, chest + across * m, chest - across * m,
                             head + across * m, head - across * m })
                {
                    if (Physics.Linecast(World(o), World(pt), Arena.MASK_SIGHT, QueryTriggerInteraction.Ignore))
                        return false;
                }
            }
            return true;
        }

        /// <summary>_dummy_seen: the target dummy where the game put it: a shot's ray reaches its head and chest, and
        /// turned onto it the eye and the camera see both.</summary>
        IEnumerator DummySeen(Action<bool> done)
        {
            bool head = false;
            bool chest = false;
            yield return RayHits(TourGaps.HeadPosition(b), r => head = r);
            if (head)
                yield return RayHits(TourGaps.ChestPosition(b), r => chest = r);
            if (!head || !chest)
            {
                done(false);
                yield break;
            }
            Vector3 cam = p.Camera.transform.position;
            foreach (Vector3 pt in new[] { TourGaps.ChestPosition(b), TourGaps.HeadPosition(b) })
            {
                if (!TourGaps.CanSee(p, pt) || !TourGaps.CanSee(p, pt, cam))
                {
                    done(false);
                    yield break;
                }
            }
            done(true);
        }

        /// <summary>_clear: the eye and the camera see the target's chest and head, a crouched body's chest and both STRAFE_M
        /// to either side; a shot's ray reaches its chest and its head.</summary>
        IEnumerator Clear(Action<bool> done)
        {
            Vector3 cam = p.Camera.transform.position;
            Vector3 chest = TourGaps.ChestPosition(b);
            Vector3 head = TourGaps.HeadPosition(b);
            GVec3 to = BotPos - PlayerPos;
            to.y = 0f;
            Vector3 across = WorldDir(GVec3.UP.Cross(to.Normalized())) * (float)AimLabRules.STRAFE_M;
            foreach (Vector3 pt in new[] { chest, head, chest + Vector3.down * 0.5f, chest + across, chest - across, head + across,
                         head - across })
            {
                if (!TourGaps.CanSee(p, pt) || !TourGaps.CanSee(p, pt, cam))
                {
                    done(false);
                    yield break;
                }
            }
            bool chestHit = false;
            bool headHit = false;
            yield return RayHits(chest, r => chestHit = r);
            if (chestHit)
                yield return RayHits(head, r => headHit = r);
            done(chestHit && headHit);
        }

        /// <summary>_ray_hits: aimed at `point` (Unity's world) twice, each time a process and a physics frame, a shot's
        /// ray (p._shot_ray(), p.trace() 60 m) reaches the bot first.</summary>
        IEnumerator RayHits(Vector3 point, Action<bool> done)
        {
            for (int k = 0; k < 2; k++)
            {
                at.AimAt(p, point);
                yield return null;
                yield return AutoTour.PhysicsFrame;
                tick += 1;
            }
            TourGaps.ShotRay(p, out Vector3 origin, out Vector3 dir);
            done(TourGaps.TraceHitsFighter(p, origin, dir, 60f, b));
        }

        /// <summary>_set_target: the target on its spot, standing or crouched (instantly), its run across the player's
        /// line, 40 ticks to settle.</summary>
        IEnumerator SetTarget(string t)
        {
            target = t;
            PlaceBot(baseSpot);
            LabGaps.SetBotStance(b, t == "crouch");
            side = AimLabRules.SideOf(BotPos, PlayerPos);
            strafe.Clear();
            yield return Ticks(40);
        }

        /// <summary>
        /// _drive_target, each tick: the target faces the player; strafing, it runs side to side (frozen, the fighter
        /// eases its velocity to 0 by 38 m/s a second on the floor: it is handed that much more, so it moves at the run's
        /// speed and its legs play the strafe). Otherwise it stands still on its spot: placed there (velocity zero) and
        /// frozen, it has no velocity across to take away (Godot's lab sets x and z to 0 each tick).
        /// </summary>
        void DriveTarget()
        {
            b.AimYaw = AimLabRules.FaceYaw(BotPos, PlayerPos);
            if (target != "strafe")
                return;
            double off = (BotPos - baseSpot).Dot(side);
            strafe.Drive(strafeRng, off, side, FighterMotion.RUN_SPEED, LabGaps.MoveMult(b), out double vx, out double vz);
            LabGaps.SetBotVelocity(b, vx, vz);
        }

        // ------------------------------------------------------------------ the shots

        void OnHit(IFighterView hit, float amount, bool headshot, Vector3 pos, bool killed)
        {
            if (!recording || !ReferenceEquals(hit, b))
                return;
            if (headshot)
                shotHead += amount;
            else
                shotBody += amount;
        }

        /// <summary>_on_fired: one shot (a shotgun's shell: all its pellets): what it hit, what it took, where the
        /// crosshair's ray passed the head.</summary>
        void OnFired()
        {
            if (!recording)
                return;
            TourGaps.ShotRay(p, out Vector3 origin, out Vector3 dir);
            GVec3 hc = GodotSpace.ToGodot(TourGaps.HeadPosition(b));
            cell.Shots.Add(AimLabRules.ShotOf(family, press, pressShots, tick, shotHead, shotBody, GodotSpace.ToGodot(origin),
                GodotSpace.ToGodot(dir), hc));
            pressShots += 1;
            shotHead = 0.0;
            shotBody = 0.0;
        }

        /// <summary>_view_pitch: the drawn view's pitch (radians, + up): the aim, its climb and the kick.</summary>
        double ViewPitch() => AimLabRules.ViewPitch(p.AimPitch, TourGaps.RecoilPitch(p), LabGaps.Punch(p));

        /// <summary>_rise_px: how far the view has risen since `from`, in pixels of a PHONE_H high screen at the camera's
        /// field of view.</summary>
        double RisePx(double from) => AimLabRules.RisePx(p.Rig.Fov, ViewPitch(), from);

        /// <summary>
        /// _run: plays one press at the bot, tick by tick; a kill stops once the bot has lost KILL_HP. `done` gets [the
        /// first shot's tick, the tick its damage reached KILL_HP] (-1: none).
        /// </summary>
        IEnumerator RunPress(ThumbPress plan, bool kill, Action<long, long> done)
        {
            family = plan.Family;
            press += 1;
            pressShots = 0;
            recording = true;
            int firstI = cell.Shots.Count;
            int counted = firstI;
            double dealt = 0.0;
            long killedAt = -1;
            long dragSeen = TourGaps.DragShots(p);
            double pitch0 = ViewPitch();
            double most = 0.0;
            thumb.Start(plan, b);
            while (true)
            {
                DriveTarget();
                if (!thumb.Step())
                    break;
                yield return AutoTour.PhysicsFrame;
                tick += 1;
                most = Math.Max(most, RisePx(pitch0));
                if (TourGaps.DragShots(p) != dragSeen && cell.Shots.Count > firstI)
                {
                    cell.Shots[cell.Shots.Count - 1].G = true;
                    dragSeen = TourGaps.DragShots(p);
                }
                if (kill)
                {
                    while (counted < cell.Shots.Count)
                    {
                        dealt += cell.Shots[counted].D;
                        counted += 1;
                    }
                    if (dealt >= AimLabRules.KILL_HP)
                    {
                        killedAt = cell.Shots[cell.Shots.Count - 1].T;
                        break;
                    }
                }
            }
            double lift = RisePx(pitch0);
            thumb.Stop();
            yield return Ticks(3);                    // (a tap's shot leaves as FIRE goes up)
            if (TourGaps.DragShots(p) != dragSeen && cell.Shots.Count > firstI)
                cell.Shots[cell.Shots.Count - 1].G = true;
            recording = false;
            if (gestures && !kill)
            {
                for (int i = 0; i < 15; i++)          // where the view rests 0.3 s after the lift
                {
                    most = Math.Max(most, RisePx(pitch0));
                    yield return Ticks(1);
                }
                cell.Rises[press] = new List<object> { GMath.Snapped(most, 0.1), GMath.Snapped(lift, 0.1), GMath.Snapped(RisePx(pitch0), 0.1) };
            }
            long firstT = cell.Shots.Count > firstI ? cell.Shots[firstI].T : -1;
            done(firstT, killedAt);
        }

        /// <summary>arena.set(name, value) for the round's clock. Godot's set() of a property the arena no longer has
        /// does nothing; here it stops the lab (a SCRIPT ERROR): a clock that runs on would bring the zone and the
        /// round's end into the presses.</summary>
        void SetClock(string name, double value)
        {
            if (!LabGaps.SetByName(arena, name, value))
                throw new InvalidOperationException("WolfArena: the arena has no " + name + " to set (AIM LAB's _ready_press)");
        }

        /// <summary>_ready_press: before a press the round goes on (no zone, no clock), a pause, the gun full and cool,
        /// the last climb gone and the crosshair where LW_LAB_START puts it.</summary>
        IEnumerator ReadyPress()
        {
            SetClock(nameof(Arena.Elapsed), 1.0);
            SetClock(nameof(Arena.TimeLeft), 100.0);
            yield return Ticks(AimLabRules.PauseTicks(rng));
            LabGaps.ReadyGun(p);
            GVec3 right = AimLabRules.RightOf(GodotSpace.ToGodot(TourGaps.ChestPosition(b)), GodotSpace.ToGodot(p.Camera.transform.position));
            GVec3 off = AimLabRules.ChestError(rng, right, start);
            for (int k = 0; k < 2; k++)
            {
                at.AimAt(p, TourGaps.ChestPosition(b) + GodotSpace.ToUnity(off));
                if (start == "upper")
                {
                    at.AimAt(p, TourGaps.HeadPosition(b));
                    p.AimPitch -= GMath.DegToRad(AimLabRules.UPPER_DEG);
                }
                yield return null;
                DriveTarget();
                yield return AutoTour.PhysicsFrame;
                tick += 1;
            }
            if (start != "look")
                yield break;
            // Looking 5-20 degrees to a side (and a little up or down), the thumb turns back onto the chest on the look
            // area as a player's does, lifts, and comes down on FIRE a moment later.
            AimLabRules.LookAway(rng, out double yaw, out double pitch);
            p.AimYaw += yaw;
            p.AimPitch += pitch;
            TourGaps.ForgetAimHold(p);
            yield return Ticks(rng.RandiRange(6, 15));
            thumb.Reset();
            long delay = rng.RandiRange(5, 8);
            for (int t = 0; t < 90; t++)
            {
                DriveTarget();
                double left = thumb.TurnTo(GodotSpace.ToGodot(TourGaps.ChestPosition(b)), 0.03, delay);
                yield return AutoTour.PhysicsFrame;
                tick += 1;
                if (left < 1.5)
                    break;
            }
            thumb.Stop();
            yield return Ticks(rng.RandiRange(4, 10));
        }

        // ------------------------------------------------------------------ one cell

        /// <summary>
        /// _cell: plays one cell, its presses, then its timed kills, each press seeded on its own (BeginPress, SeedRun).
        /// `done` gets {"row": the cell's numbers (_summarise), "fp": per press [number in the cell, family, its plan's
        /// hash, where the target stood along its run and which way it ran as the press began, its shots (-1 for a timed
        /// kill)]}. `record`: the row goes to LW_LAB_OUT and the log.
        /// </summary>
        IEnumerator CellOf(string gun, string distS, double realD, string t, string assist, long reps, long kills, long cellSeed,
            bool record, Action<CellResult> done)
        {
            cell.Clear();
            long wall0 = AutoTour.TicksMsec();
            long tick0 = tick;
            rng.Seed = (ulong)cellSeed;                       // the order of the presses
            List<string> order = AimLabRules.Order(rng, gestures, reps);
            var fp = new List<object>();
            foreach (string fam in order)
            {
                BeginPress(cellSeed, fp.Count);
                List<object> startAt = AimLabRules.TargetStart(BotPos, baseSpot, side, strafe.Dir);
                ThumbPress plan = gestures ? ThumbCore.GesturePress(fam) : thumb.Make(fam);
                long planHash = plan.Hash();
                yield return ReadyPress();
                SeedRun(cellSeed, fp.Count);
                cell.Presses.Add(new KeyValuePair<long, string>(press + 1, fam));
                yield return RunPress(plan, false, (first, killed) => { });
                cell.Sizes[press] = plan.Size;
                fp.Add(AimLabRules.FpEntry(fp.Count, fam, planHash, startAt, pressShots));
            }
            var ttk = new GDict();
            var killFail = new GDict();
            foreach (string kind in ThumbCore.KILL_FAMILIES)
            {
                var times = new List<object>();
                ttk[kind] = times;
                killFail[kind] = 0L;
                for (long i = 0; i < kills; i++)
                {
                    BeginPress(cellSeed, fp.Count);
                    List<object> startAt = AimLabRules.TargetStart(BotPos, baseSpot, side, strafe.Dir);
                    ThumbPress plan = thumb.Make(kind);
                    long planHash = plan.Hash();
                    yield return ReadyPress();
                    SeedRun(cellSeed, fp.Count);
                    long firstT = -1;
                    long killedAt = -1;
                    yield return RunPress(plan, true, (first, killed) =>
                    {
                        firstT = first;
                        killedAt = killed;
                    });
                    fp.Add(AimLabRules.FpEntry(fp.Count, kind, planHash, startAt, -1));
                    if (killedAt >= 0)
                        times.Add(AimLabRules.KillTime(firstT, killedAt));
                    else
                        killFail[kind] = GV.Int(killFail[kind]) + 1;
                }
            }
            double wallS = (AutoTour.TicksMsec() - wall0) / 1000.0;
            double gameS = (tick - tick0) / 60.0;
            double k = LabGaps.AssistOn(p) ? AimLabRules.RowK(true, LabGaps.AssistStrength(p)) : 0.0;
            GDict row = AimLabRules.Summarise(cell, gun, distS, realD, t, assist, k, LabGaps.GunInterval(p), LabGaps.GunAuto(p));
            row["ttk"] = ttk;
            row["kill_fail"] = killFail;
            row["theory"] = Theory(realD);
            row["speed"] = AimLabRules.Speed(gameS, wallS);
            row["game_s"] = GMath.Snapped(gameS, 0.1);
            row["fp"] = fp;
            var result = new CellResult(row, fp);
            if (!record)
            {
                done(result);
                yield break;
            }
            output.Write(AimLabRules.JsonLine(row) + "\n");
            output.Flush();
            cells += 1;
            var all = (GDict)row["all"];
            if (GV.Int(all["shots"]) == 0)
                bad += 1;
            at.LogLine(AimLabRules.LabLine(row, distS, realD, kills));
            done(result);
        }

        /// <summary>_theory: the fewest shots (a shell's pellets all on) that take KILL_HP through the armour at distance
        /// `d`, on the body and on the head, and how long they take from the first (reloads included).</summary>
        GDict Theory(double d)
        {
            string[] zones = { "body", "head" };
            var shots = new long[2];
            var seconds = new double[2];
            var dmg = new double[2];
            for (int i = 0; i < zones.Length; i++)
            {
                LabGaps.GunTheory(p, d, zones[i], out double damageAt, out double zoneMult, out double penMult, out double cut,
                    out long pellets, out long mag, out double interval, out double reload);
                AimLabRules.TheoryZone(damageAt, zoneMult, penMult, cut, pellets, mag, interval, reload, out shots[i], out seconds[i],
                    out dmg[i]);
            }
            return AimLabRules.Theory(shots[0], seconds[0], dmg[0], shots[1], seconds[1], dmg[1]);
        }

        // ------------------------------------------------------------------ the JSON lines

        /// <summary>FileAccess.open(path, WRITE): user:// in the app's user folder (IFileStore), any other path as it is;
        /// null when it cannot be written (a missing folder, no right to). MATCH LAB opens its JSON lines so too.</summary>
        internal static StreamWriter OpenOut(string path)
        {
            string abs = path;
            if (path.StartsWith("user://", StringComparison.Ordinal))
            {
                if (!Services.TryGet<IFileStore>(out IFileStore files))
                    return null;
                abs = files.Abs(path);
            }
            try
            {
                return new StreamWriter(abs, false, new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException
                                      || e is NotSupportedException)
            {
                return null;
            }
        }

        void CloseOut()
        {
            output?.Dispose();
            output = null;
        }
    }
}
