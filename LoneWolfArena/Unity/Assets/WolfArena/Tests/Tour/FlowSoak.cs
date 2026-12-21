// The qa lane (STEP 4): tests/flow_soak.gd (pin 6882252), the FLOW SOAK: long-session stability, lobby -> match ->
// results -> lobby, LW_ROUNDS times (default 6) in one process, the object, node and memory counts watched for leaks
// (tools/qa/run_checks.sh's step soak: LW_ROUNDS=4, headless). Each match: the prep (the weapon pick's timer), then the
// fight until the bot is killed (round i % 3 == 0), the player is killed (1) or the round times out (2), at 4 times the
// game's speed; the results; back to the lobby. A killed fighter must stay on the floor. One line a round with the
// lobby's counts, a FAIL line for each thing wrong, "FLOW SOAK DONE bad=N"; it returns N. The rounds, the lines and the
// limits are FlowSoakRules' (engine-free); Godot's monitors in Unity: Monitors (the orphans: the GameObjects a match
// leaves outside the scenes, counted from the end of the first match on; the static memory with the managed heap's).
// The kill and the time-out's invulnerable fighters: TourGaps.TakeDamage and SetInvulnerable (FighterBase.TakeDamage
// and its Invulnerable switch, which the Editor honours).
//   LW_AUTOTEST=script:res://tests/flow_soak.gd LW_ROUNDS=4 (uwrun test <worktree> playmode WolfArena.Tour.Tests.FlowSoakTests).
using System;
using System.Collections;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    [GodotScript("res://tests/flow_soak.gd")]
    public sealed class FlowSoak : ScriptTour
    {
        long bad;
        AutoTour at;

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            long rounds = FlowSoakRules.Rounds(Environment.GetEnvironmentVariable);
            long baseNodes = 0;
            long baseObjects = 0;
            long baseMem = 0;
            for (long i = 0; i < rounds; i++)
            {
                yield return at.GotoArena();
                yield return at.Wait(1.0);
                Arena arena = AutoTour.CurrentArena();
                Time.timeScale = (float)FlowSoakRules.TIME_SCALE;      // (after the scene change)
                yield return at.WaitForPhase(arena, ArenaPhase.Fight, 60.0);
                if (arena.Phase != ArenaPhase.Fight)
                {
                    Fail(FlowSoakRules.NeverFightWhat(i));
                    break;
                }
                Player p = arena.Player;
                Bot b = arena.Bot;
                yield return at.Wait(1.5);
                IFighterView victim = null;
                switch (i % 3)
                {
                    case 0:
                        TourGaps.TakeDamage(b, FlowSoakRules.KILL_DAMAGE, "head", p, p.Position);
                        victim = b;
                        break;
                    case 1:
                        TourGaps.TakeDamage(p, FlowSoakRules.KILL_DAMAGE, "body", b, b.Position);
                        victim = p;
                        break;
                    default:
                        TourGaps.SetInvulnerable(p, true);
                        TourGaps.SetInvulnerable(b, true);
                        break;
                }
                double t = 0.0;
                double lowest = double.PositiveInfinity;
                while (!arena.ResultShown && t < FlowSoakRules.RESULT_WAIT_S)
                {
                    yield return at.Wait(FlowSoakRules.RESULT_STEP_S);
                    t += FlowSoakRules.RESULT_STEP_S;
                    if (victim != null)
                        lowest = Math.Min(lowest, Feet(victim).y);
                }
                Time.timeScale = 1f;
                if (!arena.ResultShown)
                {
                    Fail(FlowSoakRules.NoResultsWhat(i));
                    break;
                }
                if (victim != null && lowest < FlowSoakRules.SANK_BELOW)      // the hall floor is at 0: a corpse must stay on it
                    Fail(FlowSoakRules.SankWhat(i, lowest));
                yield return at.Wait(0.8);
                yield return at.GotoLobby();
                yield return at.Wait(1.5);
                if (i == 0)
                    Monitors.MarkOrphans();          // (the first match made what the app makes on first use: Monitors)
                long nodes = Monitors.NodeCount();
                long objects = Monitors.ObjectCount();
                long orphans = Monitors.OrphanCount();
                long mem = Monitors.StaticMemory();
                if (i == FlowSoakRules.BASE_ROUND)      // round 0 warms caches (shared clips, weapon scenes, textures)
                {
                    baseNodes = nodes;
                    baseObjects = objects;
                    baseMem = mem;
                }
                at.LogLine(FlowSoakRules.RoundLine(i, nodes, objects, Monitors.ResourceCount(), orphans, mem));
                if (orphans > 0)
                    Fail(FlowSoakRules.OrphansWhat(i, orphans));
            }
            if (rounds >= FlowSoakRules.GROWTH_FROM)
            {
                long nodes = Monitors.NodeCount();
                long objects = Monitors.ObjectCount();
                long mem = Monitors.StaticMemory();
                // A lobby just opened can still hold the last match's resources for a moment (a free at the end of a frame,
                // a thread's last reference): before calling the growth a leak, let it settle for up to SETTLE_S and measure
                // again. A leak stays; the log says what was measured when.
                double waited = 0.0;
                while (FlowSoakRules.Over(mem, objects, baseMem, baseObjects) && waited < FlowSoakRules.SETTLE_S)
                {
                    yield return at.Wait(FlowSoakRules.SETTLE_STEP_S);
                    waited += FlowSoakRules.SETTLE_STEP_S;
                    nodes = Monitors.NodeCount();
                    objects = Monitors.ObjectCount();
                    mem = Monitors.StaticMemory();
                }
                if (waited > 0.0)
                    at.LogLine(FlowSoakRules.MeasuredAgainLine(waited, nodes, objects, Monitors.ResourceCount(), mem));
                foreach (string what in FlowSoakRules.Growth(baseNodes, nodes, baseObjects, objects, baseMem, mem))
                    Fail(what);
            }
            at.LogLine(FlowSoakRules.DoneLine(bad));
            yield return Gave((int)bad);
        }

        /// <summary>victim.global_position (the arena's Godot space: the hall's floor at y 0).</summary>
        static GVec3 Feet(IFighterView f) => f is Player p ? p.Motion.Position : ((Bot)f).Motion.Position;

        void Fail(string what)
        {
            bad += 1;
            at.LogLine(FlowSoakRules.FailLine(what));
        }
    }
}
