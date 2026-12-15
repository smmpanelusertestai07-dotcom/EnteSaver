// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_victory (--autotest=victory; with a renderer): a real
// scripted fight until somebody wins (the scripted player aims and chases: it holds FIRE on the bot it sees within
// 45 m, strafing, else walks the navigation's path to it), then the end banner and the results screen; the PNGs
// v1_fight, v2_end, v3_results. Its lines and numbers: RunRules (engine-free); the fighters' and the HUD's parts:
// TourGaps (TODO(combat), TODO(hud2)).
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    public static class VictoryTour
    {
        /// <summary>The fight is waited for 600 times 0.1 s at most.</summary>
        public const int FIGHT_TRIES = 600;

        public static IEnumerator Run(AutoTour at)
        {
            at.Game.Settings["difficulty"] = 0L;
            yield return at.GotoArena();
            Arena arena = null;
            yield return at.WaitForFight(FIGHT_TRIES, a => arena = a);
            Player p = arena.Player;
            Bot b = arena.Bot;
            Vector2 vs = AutoTour.ViewSize();
            Vector2 fireC = TourGaps.FireCenter(vs);
            bool firing = false;
            var path = new List<GVec3>();
            int idx = 0;
            double pathT = 0.0;
            double t = 0.0;
            bool shotTaken = false;
            while (b.Alive && p.Alive && t < RunRules.VICTORY_LIMIT_S)
            {
                yield return at.Wait(0.05);
                t += 0.05;
                if (TourGaps.CanSee(p, TourGaps.ChestPosition(b)) && Vector3.Distance(p.Position, b.Position) < RunRules.VICTORY_FIGHT_RANGE)
                {
                    at.AimAt(p, AutoTour.Randf() < 0.25 ? TourGaps.HeadPosition(b) : TourGaps.ChestPosition(b));
                    p.MoveDir = new Vector2((float)(Math.Sin(t * 2.0) * 0.6), 0f);
                    if (!firing)
                    {
                        at.Touch(RunRules.VICTORY_FINGER, at.Win(fireC), true);
                        firing = true;
                    }
                    if (!shotTaken && t > 1.0)
                    {
                        shotTaken = true;
                        yield return at.Shot("v1_fight");
                    }
                }
                else
                {
                    if (firing)
                    {
                        at.Touch(RunRules.VICTORY_FINGER, at.Win(fireC), false);
                        firing = false;
                    }
                    pathT -= 0.05;
                    if (pathT <= 0.0 && arena.NavReady)
                    {
                        pathT = RunRules.VICTORY_PATH_EVERY;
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
            if (firing)
                at.Touch(RunRules.VICTORY_FINGER, at.Win(fireC), false);
            at.Log(RunRules.VictoryLine(p.Hp, b.Hp, t));
            yield return at.Wait(1.5);
            yield return at.Shot("v2_end");
            double waited = 0.0;
            while (!arena.ResultShown && waited < RunRules.VICTORY_RESULTS_S)
            {
                yield return at.Wait(0.5);
                waited += 0.5;
            }
            yield return at.Wait(1.0);
            yield return at.Shot("v3_results");
            at.Quit(0);
        }
    }
}
