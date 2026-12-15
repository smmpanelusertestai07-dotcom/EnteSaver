// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_perf (--autotest=perf; needs a renderer): two
// back-to-back matches (the leak check), each seen from 8 yaws once its fight is on, the worst frame's draw calls,
// primitives and objects, then the counts after the round; and the lobby's after both. Godot's monitors in Unity:
// - draw calls: ProfilerRecorder "Draw Calls Count" (every pass, the shadows' too: Godot's are the visible pass's);
// - primitives: ProfilerRecorder "Triangles Count";
// - objects in the frame: the renderers drawn in the main pass (enabled, on a layer the camera draws, not shadow only,
//   their bounds in the camera's frustum: Godot's count after its frustum culling);
// - nodes (OBJECT_NODE_COUNT): the GameObjects in the loaded scenes and the elements of the UI's panels;
// - objects (OBJECT_COUNT): every object Unity holds (Resources.FindObjectsOfTypeAll);
// - orphans (OBJECT_ORPHAN_NODE_COUNT): GameObjects in no scene that are no asset (a leak, as Godot's orphan nodes; the
//   Editor tells an asset, where the harness runs: outside it a loaded prefab would count too);
// - static memory (MEMORY_STATIC): the engine's allocated memory (Profiler.GetTotalAllocatedMemoryLong).
// The report, its PERF lines and their JSON: PerfRules (engine-free).
using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using Object = UnityEngine.Object;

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
                        PerfRules.TakeView(worst, drawCalls.LastValue, primitives.LastValue, ObjectsInFrame(p.Camera));
                    }
                }
                finally
                {
                    drawCalls.Dispose();
                    primitives.Dispose();
                }
                string key = PerfRules.RoundKey(roundI);
                report[key] = PerfRules.Round(worst, NodeCount(), ObjectCount(), OrphanCount(), Profiler.GetTotalAllocatedMemoryLong());
                at.Log(PerfRules.RoundLine(roundI, (GDict)report[key]));
            }
            yield return at.GotoLobby();
            yield return at.Wait(1.0);
            at.Log(PerfRules.LobbyLine(NodeCount(), OrphanCount()));
            at.Quit(0);
        }

        /// <summary>The objects the camera's main pass draws: its renderers in its frustum (no occlusion culling).</summary>
        static long ObjectsInFrame(Camera cam)
        {
            if (cam == null)
                return 0;
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);
            long n = 0;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || (cam.cullingMask & (1 << r.gameObject.layer)) == 0)
                    continue;
                if (GeometryUtility.TestPlanesAABB(planes, r.bounds))
                    n += 1;
            }
            return n;
        }

        /// <summary>Performance.OBJECT_NODE_COUNT: the GameObjects of the loaded scenes (the inactive ones too) and the
        /// elements of each UI panel.</summary>
        static double NodeCount()
        {
            long n = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            var panels = new HashSet<IPanel>();
            foreach (UIDocument doc in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                IPanel panel = doc.rootVisualElement?.panel;
                if (panel != null && panels.Add(panel))
                    n += Elements(panel.visualTree);
            }
            return n;
        }

        static long Elements(VisualElement e)
        {
            long n = 1;
            foreach (VisualElement child in e.Children())
                n += Elements(child);
            return n;
        }

        /// <summary>Performance.OBJECT_COUNT: every object Unity holds.</summary>
        static double ObjectCount() => Resources.FindObjectsOfTypeAll<Object>().Length;

        /// <summary>Performance.OBJECT_ORPHAN_NODE_COUNT: GameObjects in no scene, neither hidden by the engine nor an
        /// asset.</summary>
        static double OrphanCount()
        {
            long n = 0;
            foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (go.scene.IsValid() || go.hideFlags != HideFlags.None)
                    continue;
#if UNITY_EDITOR
                if (UnityEditor.EditorUtility.IsPersistent(go))
                    continue;
#endif
                n += 1;
            }
            return n;
        }
    }
}
