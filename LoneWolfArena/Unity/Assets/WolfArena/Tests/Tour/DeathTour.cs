// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_death (--autotest=death): the player is killed in a
// match; ten lines, half a second apart, follow the end's sequence: the phase, the end's time, whether the results
// showed and the time scale (the kill's slow motion). Its lines: RunRules (engine-free); the damage: TourGaps
// (TODO(combat)).
using System.Collections;
using UnityEngine;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    public static class DeathTour
    {
        public static IEnumerator Run(AutoTour at)
        {
            yield return at.GotoArena();
            yield return at.Wait(4.5);
            Arena arena = AutoTour.CurrentArena();
            Player p = arena.Player;
            Bot b = arena.Bot;
            TourGaps.TakeDamage(p, 9999.0, "body", b, b.Position);
            for (int i = 0; i < RunRules.DEATH_LINES; i++)
            {
                yield return at.Wait(0.5);
                at.Log(RunRules.DeathLine(i, (int)arena.Phase, arena.EndTime, arena.ResultShown, Time.timeScale));
            }
            at.Quit(0);
        }
    }
}
