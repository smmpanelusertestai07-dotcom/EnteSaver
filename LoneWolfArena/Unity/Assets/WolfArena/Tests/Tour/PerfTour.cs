// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_perf (--autotest=perf; needs a renderer): two
// back-to-back matches (the leak check), each seen from 8 yaws once its fight is on, the worst frame's draw calls,
// primitives and objects, then the counts after the round; and the lobby's after both. Godot's monitors in Unity:
// Monitors (the draw calls and primitives: ProfilerRecorder "Draw Calls Count" and "Triangles Count", every pass, the
// shadows' too: Godot's are the visible pass's). The report, its PERF lines and their JSON: PerfRules (engine-free).
using System.Collections;
using Unity.Profiling;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    public static class PerfTour
    {
        public static IEnumerator Run(AutoTour at)
        {
            var report = new GDict();
            for (int roundI = 0; roundI < PerfRules.ROUNDS; roundI++)
            {
                yield return at.GotoArena();
                Arena arena = null;
                yield return at.WaitForFight(PerfRules.FIGHT_TRIES, a => arena = a);
                Player p = arena.Player;
                GDict worst = PerfRules.Worst();
                ProfilerRecorder drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
                ProfilerRecorder primitives = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
                try
                {
                    for (int k = 0; k < PerfRules.VIEWS; k++)
                    {
                        p.AimYaw = PerfRules.ViewYaw(k);
                        yield return at.Wait(PerfRules.VIEW_WAIT_S);
                        PerfRules.TakeView(worst, drawCalls.LastValue, primitives.LastValue, Monitors.ObjectsInFrame(p.Camera));
                    }
                }
                finally
                {
                    drawCalls.Dispose();
                    primitives.Dispose();
                }
                string key = PerfRules.RoundKey(roundI);
                report[key] = PerfRules.Round(worst, Monitors.NodeCount(), Monitors.ObjectCount(), Monitors.OrphanCount(), Monitors.StaticMemory());
                at.Log(PerfRules.RoundLine(roundI, (GDict)report[key]));
            }
            yield return at.GotoLobby();
            yield return at.Wait(1.0);
            at.Log(PerfRules.LobbyLine(Monitors.NodeCount(), Monitors.OrphanCount()));
            at.Quit(0);
        }
    }
}
