// The qa lane (STEP 4): tests/perf_bodies.gd (pin f706aaf): what the outfits with a body of their own cost a SQUAD frame,
// against today's outfits (a renderer's run: tools/qa/capture.sh <dir> 1560x720 script:res://tests/perf_bodies.gd; here
// uwrun shot). A SQUAD training match (4 against 4) with every fighter standing in front of the player's camera, all of
// them casting shadows: the frame counted (its draw calls and primitives, the shadow pass's in), on LOW, MEDIUM and HIGH,
// with the same eight fighters in each set of outfits (TODAY, NEW, ROOKIE, MIXED and GAME: PerfBodiesRules), then each
// outfit alone (one enemy in front, everyone else hidden: the frame minus the empty one). PERF lines in the run's log, a
// shot of each set on each level (perf_squad8_<set>_<level>.png). Fails when NEW costs a LOW or MEDIUM frame more draw
// calls or more primitives than TODAY; logs the texture memory with only the first set ever worn (LW_PERF_FIRST), no more
// than LW_PERF_TEX_MAX (MiB) when it is set. The sets, the order, the spots, the costs and the lines are PerfBodiesRules'
// (engine-free); Godot's render info in Unity: Monitors (FrameCounters: the profiler's counters; the objects: the
// renderers in the player's camera's frustum). Godot's `visible = false` on a fighter is its renderers switched off
// (Renderer.forceRenderingOff: drawn in no pass, the shadows' included). The parts other lanes bring are stubs: the
// outfits and their bodies (TODO(chars)), the team match and its slots (TODO(squad)) (MatchGaps); the invulnerable
// switch is FighterBase.Invulnerable (TourGaps.SetInvulnerable); the HUD's processing as AIM LAB's (LabGaps.StopHud).
//   LW_AUTOTEST=script:res://tests/perf_bodies.gd [LW_PERF_FIRST=<set>] [LW_PERF_LEVEL=0|1] [LW_PERF_TEX_MAX=<MiB>].
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    [GodotScript("res://tests/perf_bodies.gd")]
    public sealed class PerfBodies : ScriptTour
    {
        AutoTour at;
        long fails;

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            List<string> order = PerfBodiesRules.Order(Environment.GetEnvironmentVariable("LW_PERF_FIRST") ?? "");
            yield return at.Wait(1.0);
            // the match starts in the first set (the bots' outfits too), so its textures are the only ones loaded; GAME's
            // bots in what the team match picks them on the level the match starts on
            Dictionary<string, List<string>> sets = PerfBodiesRules.Sets();
            long level = PerfBodiesRules.Level(Environment.GetEnvironmentVariable);
            sets["game"] = PerfBodiesRules.GameSet(MatchGaps.BotBundles(level));
            List<string> firstSet = sets[order[0]];
            MatchGaps.SetBodiesEnabled(PerfBodiesRules.WITH_BODIES.Contains(order[0]));
            at.Game.Practice = false;
            at.Game.Settings["graphics"] = level;
            at.Game.Profile["bundle"] = firstSet[0];
            GDict tm = MatchGaps.OfflineMatch(4, "training", 0);
            if (order[0] != "game")
            {
                foreach (object e in (List<object>)tm["roster"])
                {
                    var entry = (GDict)e;
                    entry["bundle"] = firstSet[(int)GV.Int(entry["slot"])];
                }
            }
            at.Game.TeamMatch = tm;
            yield return at.GotoArena();
            yield return at.Wait(1.5);
            Arena arena = AutoTour.CurrentArena();
            arena.PrepLeft = 0.5;
            yield return at.WaitForPhase(arena, ArenaPhase.Fight, 60.0);
            yield return at.Wait(0.5);
            Player p = arena.Player;
            IReadOnlyList<IFighterView> slots = MatchGaps.Slots(arena);
            Check(p != null && slots.Count == PerfBodiesRules.FIGHTERS, PerfBodiesRules.SquadWhat(slots.Count));
            if (p == null || slots.Count != PerfBodiesRules.FIGHTERS)
            {
                yield return Gave((int)fails);
                yield break;
            }
            if (order[0] == "game")
            {
                var dressed = new List<object>();
                var outfits = new List<string>();
                long bodies = 0;
                foreach (IFighterView f in slots)
                {
                    string bundle = MatchGaps.ModelBundle(f);
                    dressed.Add(bundle);
                    outfits.Add(bundle);
                    if (MatchGaps.HasBody(f))
                        bodies += 1;
                }
                sets["game"] = outfits;
                Check(level >= MatchGaps.BotBodiesFrom() || bodies == 0, PerfBodiesRules.NoBodyWhat(level, dressed));
            }
            var others = new List<IFighterView>();
            foreach (IFighterView f in slots)
            {
                if (!ReferenceEquals(f, p))
                    others.Add(f);
                if (f is Bot bot)
                    bot.Frozen = true;
                TourGaps.SetInvulnerable(f, true);
                HoldFire(f);
            }
            LabGaps.StopHud(arena);
            GVec3 baseSpot = arena.ClosestNavPoint(PerfBodiesRules.BASE);
            p.ResetForRound(GodotSpace.ToUnity(baseSpot), 0.0);       // global_position = base, aim_yaw 0, aim_pitch 0
            for (int i = 0; i < others.Count; i++)
                PlaceFacing(others[i], arena.ClosestNavPoint(PerfBodiesRules.Spot(baseSpot, i)), Math.PI);
            yield return at.Wait(1.0);
            using (var counters = new Monitors.FrameCounters())
            {
                var cost = new Dictionary<string, PerfBodiesRules.Cost>(StringComparer.Ordinal);   // "<set> <level>" -> its cost
                foreach (string s in order)
                {
                    bool withBodies = PerfBodiesRules.WITH_BODIES.Contains(s);
                    Wear(slots, sets[s], withBodies);
                    yield return at.Wait(0.6);
                    var worn = new List<object>();
                    foreach (IFighterView f in slots)
                        worn.Add(PerfBodiesRules.WornEntry(MatchGaps.ModelBundle(f), MatchGaps.HasBody(f)));
                    at.LogLine(PerfBodiesRules.WornLine(s, worn));
                    Check(AllWorn(slots, sets[s], withBodies), PerfBodiesRules.WornWhat(s));
                    for (int g = 0; g < PerfBodiesRules.LEVELS.Count; g++)
                    {
                        at.Game.Settings["graphics"] = (long)g;
                        arena.ApplyGraphics();
                        yield return at.Wait(0.6);
                        PerfBodiesRules.Cost c = null;
                        yield return Measure(counters, p.Camera, PerfBodiesRules.SquadTag(s, g), r => c = r);
                        cost[PerfBodiesRules.CostKey(s, g)] = c;
                        if (s == order[0] && g == 1)
                        {
                            double tex = counters.TextureMemory / 1048576.0;
                            at.LogLine(PerfBodiesRules.TextureLine(s, tex, Monitors.VideoMemory()));
                            string cap = Environment.GetEnvironmentVariable("LW_PERF_TEX_MAX") ?? "";
                            if (cap != "")
                                Check(PerfBodiesRules.TextureOk(tex, cap), PerfBodiesRules.TextureWhat(s, level, tex, cap));
                        }
                        yield return at.Shot(PerfBodiesRules.ShotName(s, g));
                    }
                }
                foreach (long g in new long[] { 0, 1 })
                {
                    PerfBodiesRules.Cost today = cost[PerfBodiesRules.CostKey("today", g)];
                    PerfBodiesRules.Cost neu = cost[PerfBodiesRules.CostKey("new", g)];
                    Check(PerfBodiesRules.BudgetOk(today, neu), PerfBodiesRules.BudgetWhat(g, today, neu));
                }
                // each outfit alone: one enemy in front of the player, everyone else hidden
                IFighterView lone = others[4];
                PlaceFacing(lone, arena.ClosestNavPoint(baseSpot + PerfBodiesRules.LONE), null);
                foreach (long g in new long[] { 0, 1 })
                {
                    at.Game.Settings["graphics"] = g;
                    arena.ApplyGraphics();
                    foreach (IFighterView f in slots)
                        SetVisible(f, false);
                    yield return at.Wait(0.5);
                    PerfBodiesRules.Cost empty = null;
                    yield return Measure(counters, p.Camera, PerfBodiesRules.NoneTag(g), r => empty = r);
                    SetVisible(lone, true);
                    foreach (string id in PerfBodiesRules.ALONE)
                    {
                        MatchGaps.SetBodiesEnabled(PerfBodiesRules.AloneBodies(id));
                        MatchGaps.ApplyBundle(lone, PerfBodiesRules.AloneOutfit(id));
                        yield return at.Wait(0.3);
                        PerfBodiesRules.Cost m = null;
                        yield return Measure(counters, p.Camera, PerfBodiesRules.AloneTag(id, g), r => m = r);
                        at.LogLine(PerfBodiesRules.AloneLine(id, g, m, empty));
                    }
                }
            }
            MatchGaps.SetBodiesEnabled(true);
            at.LogLine(PerfBodiesRules.DoneLine(fails));
            yield return Gave((int)fails);
        }

        void Check(bool ok, string what)
        {
            at.LogLine(PerfBodiesRules.CheckLine(ok, what));
            if (!ok)
                fails += 1;
        }

        /// <summary>_wear: the fighters (slot order) dressed in a set; `bodies`: bodies on (NEW) or off (TODAY).</summary>
        static void Wear(IReadOnlyList<IFighterView> slots, List<string> outfits, bool bodies)
        {
            MatchGaps.SetBodiesEnabled(bodies);
            for (int i = 0; i < slots.Count; i++)
                MatchGaps.ApplyBundle(slots[i], outfits[i]);
        }

        /// <summary>_all_worn: each fighter in its outfit, in a body exactly when the set is worn with bodies on and the
        /// outfit has one.</summary>
        static bool AllWorn(IReadOnlyList<IFighterView> slots, List<string> outfits, bool bodies)
        {
            var bundles = new List<string>();
            foreach (IFighterView f in slots)
                bundles.Add(MatchGaps.ModelBundle(f));
            return PerfBodiesRules.AllWorn(bundles, i => MatchGaps.HasBody(slots[i]), outfits, bodies, MatchGaps.KeyOf);
        }

        /// <summary>
        /// _measure: the frame's draw calls (the shadow pass inside) and primitives (the shadow pass's added) and the
        /// objects the camera draws, the largest of FRAMES frames, each read once the frame is drawn; its PERF line.
        /// </summary>
        IEnumerator Measure(Monitors.FrameCounters counters, Camera cam, string tag, Action<PerfBodiesRules.Cost> done)
        {
            var c = new PerfBodiesRules.Cost();
            for (int i = 0; i < PerfBodiesRules.FRAMES; i++)
            {
                yield return null;                               // (RenderingServer.frame_post_draw: the last frame is drawn)
                c.Take(counters.DrawCalls, counters.Primitives, Monitors.ObjectsInFrame(cam));
            }
            at.LogLine(PerfBodiesRules.MeasureLine(tag, c, counters.TextureMemory));
            done(c);
        }

        /// <summary>f.hold_fire = true.</summary>
        static void HoldFire(IFighterView f)
        {
            switch (f)
            {
                case Player pl:
                    pl.HoldFire = true;
                    break;
                case Bot b:
                    b.HoldFire = true;
                    break;
                default:
                    throw new NotSupportedException("WolfArena: PERF holds the fire of the player and the bots, not of a " + f.GetType().Name);
            }
        }

        /// <summary>f.global_position = pos (the arena's Godot space), f.velocity = ZERO and, given, f.aim_yaw = yaw.</summary>
        static void PlaceFacing(IFighterView f, GVec3 pos, double? yaw)
        {
            if (!(f is Bot b))
                throw new NotSupportedException("WolfArena: PERF places the bots, not a " + f.GetType().Name);
            b.Place(GodotSpace.ToUnity(pos));
            if (yaw.HasValue)
                b.AimYaw = yaw.Value;
        }

        /// <summary>f.visible = on: the fighter's renderers drawn or switched off (in every pass).</summary>
        static void SetVisible(IFighterView f, bool on)
        {
            foreach (Renderer r in ((Component)f).GetComponentsInChildren<Renderer>(true))
                r.forceRenderingOff = !on;
        }
    }
}
