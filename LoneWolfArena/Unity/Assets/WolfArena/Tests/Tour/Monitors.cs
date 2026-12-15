// The qa lane (STEPS 2 and 4): Godot's Performance monitors and a viewport's render info as the tours read them in Unity
// (scripts/autotest.gd _run_perf: PerfTour; tests/flow_soak.gd: FlowSoak; tests/perf_bodies.gd: PerfBodies;
// tests/bench_lobby.gd: BenchLobby):
// - nodes (OBJECT_NODE_COUNT): the GameObjects in the loaded scenes (the inactive ones too) and the elements of each UI
//   panel;
// - objects (OBJECT_COUNT): every object Unity holds (Resources.FindObjectsOfTypeAll);
// - resources (OBJECT_RESOURCE_COUNT): those of them that are neither a GameObject nor a component (meshes, materials,
//   textures, clips ...);
// - orphans (OBJECT_ORPHAN_NODE_COUNT): Unity has no node out of the tree (an object it makes is always in a scene), so
//   what it can leak in its place: the GameObjects that outlive the scenes on the screen (in the DontDestroyOnLoad
//   scene, or in none and no asset; not hidden by the engine), as many more of them as there were at the last
//   MarkOrphans (AutoTour marks when the boot is over: the app's own lasting objects; the soak again after its first
//   match, which makes the ones the app makes on first use, as Godot's round 0 warms its caches). A count, not a list: an
//   object the app puts in the place of another is none, a match that leaves one behind adds one each time;
// - static memory (MEMORY_STATIC, which holds the scripts' memory in Godot): the engine's allocated memory
//   (Profiler.GetTotalAllocatedMemoryLong) and the managed heap after a full collection (GC.GetTotalMemory(true): a C#
//   object kept alive by a static event or a service is the likeliest leak);
// - video memory (RENDER_VIDEO_MEM_USED): the graphics driver's (Profiler.GetAllocatedMemoryForGraphicsDriver);
// - a frame's draw calls and primitives (VIEWPORT_RENDER_INFO_DRAW_CALLS_IN_FRAME, PRIMITIVES_IN_FRAME) and the texture
//   memory (RENDER_TEXTURE_MEM_USED): the profiler's "Draw Calls Count", "Triangles Count" (every pass, the shadows'
//   too) and "Texture Memory" (FrameCounters; where the profiler has no texture counter, Texture.currentTextureMemory);
// - a frame's objects (OBJECTS_IN_FRAME): the renderers the camera's main pass draws (enabled and not switched off, on a
//   layer it draws, not shadow only, their bounds in its frustum: Godot's count after its frustum culling).
// The profiler's counters and the driver's memory count in the Editor and development players (where uwrun runs the
// tours); elsewhere they read 0.
using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace WolfArena.Tour.Tests
{
    public static class Monitors
    {
        /// <summary>Performance.OBJECT_NODE_COUNT: the GameObjects of the loaded scenes (the inactive ones too) and the
        /// elements of each UI panel.</summary>
        public static long NodeCount()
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
        public static long ObjectCount() => Resources.FindObjectsOfTypeAll<Object>().Length;

        /// <summary>Performance.OBJECT_RESOURCE_COUNT: the objects that are neither a GameObject nor a component.</summary>
        public static long ResourceCount()
        {
            long n = 0;
            foreach (Object o in Resources.FindObjectsOfTypeAll<Object>())
                if (!(o is GameObject) && !(o is Component))
                    n += 1;
            return n;
        }

        static long outsideAtMark;

        /// <summary>The GameObjects outside the scenes now are no orphans: OrphanCount counts the ones more than
        /// these.</summary>
        public static void MarkOrphans() => outsideAtMark = OutsideCount();

        /// <summary>Performance.OBJECT_ORPHAN_NODE_COUNT in Unity: as many more GameObjects outside the scenes on the
        /// screen as at MarkOrphans (see the file's head).</summary>
        public static long OrphanCount() => Math.Max(0L, OutsideCount() - outsideAtMark);

        static long OutsideCount()
        {
            long n = 0;
            foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
                if (OutsideTheScenes(go))
                    n += 1;
            return n;
        }

        /// <summary>A GameObject that outlives the scenes: in the DontDestroyOnLoad scene, or in no scene and no asset (a
        /// player has none: there a GameObject in no scene is a loaded prefab); not hidden by the engine.</summary>
        static bool OutsideTheScenes(GameObject go)
        {
            if (go.hideFlags != HideFlags.None)
                return false;
            Scene scene = go.scene;
            if (scene.IsValid())
                return scene.buildIndex < 0 && string.Equals(scene.name, DONT_DESTROY_ON_LOAD, StringComparison.Ordinal);
#if UNITY_EDITOR
            return !UnityEditor.EditorUtility.IsPersistent(go);
#else
            return false;
#endif
        }

        /// <summary>The scene Unity keeps Object.DontDestroyOnLoad's objects in.</summary>
        const string DONT_DESTROY_ON_LOAD = "DontDestroyOnLoad";

        /// <summary>Performance.MEMORY_STATIC (bytes): the engine's allocations and the managed heap after a full
        /// collection.</summary>
        public static long StaticMemory() => Profiler.GetTotalAllocatedMemoryLong() + GC.GetTotalMemory(true);

        /// <summary>Performance.RENDER_VIDEO_MEM_USED (bytes).</summary>
        public static long VideoMemory() => Profiler.GetAllocatedMemoryForGraphicsDriver();

        /// <summary>The objects the camera's main pass draws: its renderers in its frustum (no occlusion culling); a
        /// renderer switched off (Godot: a hidden node) draws nothing.</summary>
        public static long ObjectsInFrame(Camera cam)
        {
            if (cam == null)
                return 0;
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);
            long n = 0;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.forceRenderingOff || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly
                    || (cam.cullingMask & (1 << r.gameObject.layer)) == 0)
                    continue;
                if (GeometryUtility.TestPlanesAABB(planes, r.bounds))
                    n += 1;
            }
            return n;
        }

        /// <summary>
        /// The profiler's counters of a frame, recorded from when they are made until disposed: each value is the last
        /// whole frame's (read after a `yield return null`, as Godot reads its render info after frame_post_draw).
        /// </summary>
        public sealed class FrameCounters : IDisposable
        {
            ProfilerRecorder drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            ProfilerRecorder primitives = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            ProfilerRecorder textures = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Texture Memory");

            /// <summary>The last frame's draw calls (every pass).</summary>
            public long DrawCalls => drawCalls.Valid ? drawCalls.LastValue : 0;

            /// <summary>The last frame's triangles (every pass).</summary>
            public long Primitives => primitives.Valid ? primitives.LastValue : 0;

            /// <summary>Performance.RENDER_TEXTURE_MEM_USED (bytes).</summary>
            public long TextureMemory =>
                textures.Valid && textures.LastValue > 0 ? textures.LastValue : (long)Texture.currentTextureMemory;

            public void Dispose()
            {
                drawCalls.Dispose();
                primitives.Dispose();
                textures.Dispose();
            }
        }
    }
}
