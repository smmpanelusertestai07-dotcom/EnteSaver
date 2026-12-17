// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_sim, the headless match simulation (--autotest=sim;
// tools/qa/run_checks.sh's step "sim"): a full match at 3x speed, a scripted player against the bot (it fights the bot
// it sees within 40 m, strafing, and heals now and then; else it walks the navigation's path to it), then the result,
// the shot counters, the winner and whether the results showed; exit 0 once the match reached its end. Tick by tick
// (Godot's physics_frame: TourTicks). Unity's time scale runs 3 ticks of 1/60 s for each tick of Godot's 3x (Godot
// stretches its ticks instead), so the tick's 1 % heal roll comes three times as often per second of the match. Its
// lines and numbers: RunRules (engine-free); the fighters' parts: TourGaps (TODO(combat)).
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    public static class SimTour
    {
        public static IEnumerator Run(AutoTour at)
        {
            at.Game.Settings["difficulty"] = 1L;
            yield return at.GotoArena();
            yield return at.Wait(0.5);
            Time.timeScale = (float)RunRules.SIM_TIME_SCALE;     // after the scene change, which resets it
            Arena arena = AutoTour.CurrentArena();
            Player p = arena.Player;
            Bot b = arena.Bot;
            long start = AutoTour.TicksMsec();
            double pathTimer = 0.0;
            var path = new List<GVec3>();
            int idx = 0;
            while (arena.Phase != ArenaPhase.End && AutoTour.TicksMsec() - start < RunRules.SIM_LIMIT_MS)
            {
                yield return AutoTour.PhysicsFrame;
                if (arena.Phase != ArenaPhase.Fight)
                    continue;
                bool sees = TourGaps.CanSee(p, TourGaps.ChestPosition(b));
                if (sees && Vector3.Distance(p.Position, b.Position) < RunRules.SIM_FIGHT_RANGE)
                {
                    // (Godot's offset across and up; its z is 0, the same in Unity's axes)
                    at.AimAt(p, TourGaps.ChestPosition(b)
                        + new Vector3((float)AutoTour.RandfRange(-0.25, 0.25), (float)AutoTour.RandfRange(-0.2, 0.25), 0f));
                    p.SetFiring(true);
                    p.MoveDir = new Vector2((float)Math.Sin(AutoTour.TicksMsec() / 400.0), 0f);
                    if (p.Hp < RunRules.SIM_HEAL_BELOW && p.Medkits > 0 && !p.Healing && AutoTour.Randf() < RunRules.SIM_HEAL_CHANCE)
                    {
                        p.SetFiring(false);
                        p.UseMedkit();
                    }
                }
                else
                {
                    p.SetFiring(false);
                    pathTimer -= Time.fixedDeltaTime;            // get_physics_process_delta_time(): a tick of game time
                    if (pathTimer <= 0.0 && arena.NavReady)
                    {
                        pathTimer = RunRules.SIM_PATH_EVERY;
                        path = AutoTour.NavPath(arena, p.Position, b.Position);
                        idx = 0;
                    }
                    if (RunRules.PathStep(path, ref idx, AutoTour.ArenaGodot(arena, p.Position), out double yaw))
                    {
                        p.AimYaw = yaw;
                        p.AimPitch = 0.0;
                        p.MoveDir = new Vector2(0f, 1f);
                    }
                }
            }
            ShotCount st = TourGaps.Stats(p);
            ShotCount bs = TourGaps.Stats(b);
            at.Log(RunRules.SimResult((int)arena.Phase, arena.Elapsed, p.Hp, b.Hp));
            at.Log(RunRules.SimShots(st, bs));
            at.Log(RunRules.WinnerLine(p.Alive, b.Alive));
            yield return at.Wait(3.5);
            at.Log(RunRules.ResultsShown(arena.ResultShown, GV.Int(at.Game.Profile["matches"])));
            at.Quit(RunRules.SimExitCode((int)arena.Phase));
        }
    }
}
