// The qa lane (STEP 2): the harness's own runs (scripts/autotest.gd, pin f469903: _ready's match on Game.autotest:
// screens, sim, death, pose, victory, perf, aim), each a coroutine of its own (ScreensTour.cs ... AimTour.cs) driven
// as a script test's run (TourDriver: GDScript's await, a SCRIPT ERROR stops the coroutine it is in; TourTicks:
// Godot's physics_frame), and what they share: game.gd's Game (the settings and the profile; its scene changes, done
// once the next scene is on the screen), the arena on the screen and its fight, the canvas's size, the real time's
// milliseconds, the global random numbers, the navigation's closest points and paths. A run ends with its own
// get_tree().quit(code); one that a SCRIPT ERROR stops ends without quitting (AutoTour.Run's FAIL line).
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public sealed partial class AutoTour
    {
        /// <summary>How long a scene change may take to put its scene on the screen (s of real time). Godot's
        /// change_scene_to_file is done by the next frame; Unity loads a scene over frames (and the arena builds its map
        /// in its first frame), so the runs' own waits start once the scene is there.</summary>
        public const double SCENE_WAIT_S = 120.0;

        /// <summary>The run of mode `mode` (one of RUNS); null for any other.</summary>
        public static Func<AutoTour, IEnumerator> RunFor(string mode)
        {
            switch (mode)
            {
                case "screens":
                    return ScreensTour.Run;
                case "sim":
                    return SimTour.Run;
                case "death":
                    return DeathTour.Run;
                case "pose":
                    return PoseTour.Run;
                case "victory":
                    return VictoryTour.Run;
                case "perf":
                    return PerfTour.Run;
                case "aim":
                    return AimTour.Run;
                default:
                    return null;
            }
        }

        /// <summary>
        /// _ready's match: the mode's run (_run_screens ... _run_aim) under the tour driver. A mode with no run is the
        /// port's own line and exit 2 (Godot's harness would wait for ever).
        /// </summary>
        IEnumerator RunMode(string mode)
        {
            Func<AutoTour, IEnumerator> run = RunFor(mode);
            if (run == null)
            {
                Log("autotest mode=" + mode + ": no such run (screens, sim, death, pose, victory, perf, aim or script:res://tests/<name>.gd)");
                Quit(EXIT_CANNOT_RUN);
                yield break;
            }
            var driver = new TourDriver(run(this), ReportScriptError, () => QuitAsked);
            yield return DriveTicks(driver);
        }

        // ------------------------------------------------------------------ game.gd's Game

        /// <summary>game.gd's Game: the app's settings and profile.</summary>
        public GameState Game => Services.Get<GameState>();

        /// <summary>Game.goto_lobby(), done: the lobby's scene on the screen.</summary>
        public IEnumerator GotoLobby() => ChangeScene(() => Services.Get<ISceneFlow>().GotoLobby());

        /// <summary>Game.goto_hud_editor(), done: the HUD editor's scene on the screen.</summary>
        public IEnumerator GotoHudEditor() => ChangeScene(() => Services.Get<ISceneFlow>().GotoHudEditor());

        /// <summary>Game.goto_arena(), done: the arena's scene on the screen with its arena built (the arena's entry
        /// builds it in its first frame).</summary>
        public IEnumerator GotoArena()
        {
            yield return ChangeScene(() => Services.Get<ISceneFlow>().GotoArena());
            double waited = 0.0;
            while (CurrentArena() == null && waited < SCENE_WAIT_S)
            {
                yield return null;
                waited += Time.unscaledDeltaTime;
            }
        }

        /// <summary>A scene change (`go`), done: another scene is the active one and loaded (at most SCENE_WAIT_S).</summary>
        static IEnumerator ChangeScene(Action go)
        {
            Scene before = SceneManager.GetActiveScene();
            go();
            double waited = 0.0;
            while (waited < SCENE_WAIT_S)
            {
                yield return null;
                waited += Time.unscaledDeltaTime;
                Scene now = SceneManager.GetActiveScene();
                if (now != before && now.IsValid() && now.isLoaded)
                    yield break;
            }
        }

        // ------------------------------------------------------------------ the arena

        /// <summary>_scene() in a match: the arena on the screen; null elsewhere.</summary>
        public static Arena CurrentArena() => Find<Arena>();

        /// <summary>
        /// The runs' wait for the fight: `for i in tries: await _wait(0.1); arena = _scene(); if arena and
        /// arena.get("phase") == 1: break`. `found` gets the arena on the screen then (null when there is none: the run
        /// stops at its next use of it, as Godot's).
        /// </summary>
        public IEnumerator WaitForFight(int tries, Action<Arena> found)
        {
            Arena arena = null;
            for (int i = 0; i < tries; i++)
            {
                yield return Wait(0.1);
                arena = CurrentArena();
                if (arena != null && arena.Phase == ArenaPhase.Fight)
                    break;
            }
            found(arena);
        }

        /// <summary>arena.call("closest_nav_point", point) for `point` in Unity's world space: the navigation's closest
        /// point, in the arena's own space with Unity's axes (what Bot.Place takes for global_position).</summary>
        public static Vector3 ClosestNavPoint(Arena arena, Vector3 point) =>
            GodotSpace.ToUnity(arena.ClosestNavPoint(ArenaGodot(arena, point)));

        /// <summary>A point of Unity's world space in the arena's own Godot space (where the fighters move and aim).</summary>
        public static GVec3 ArenaGodot(Arena arena, Vector3 point) => GodotSpace.ToGodot(arena.transform.InverseTransformPoint(point));

        /// <summary>
        /// NavigationServer3D.map_get_path(nav_map, from, to, true) (nav_map.is_valid(): arena.NavReady): the corners
        /// (the arena's own Godot space) of the navigation's path from the point closest to `from` to the one closest to
        /// `to` (Unity's world space), as Godot's map takes its ends (NavMesh.SamplePosition within the arena's
        /// NAV_REACH, then NavMesh.CalculatePath); none when the navigation has no path between them.
        /// </summary>
        public static List<GVec3> NavPath(Arena arena, Vector3 from, Vector3 to)
        {
            var corners = new List<GVec3>();
            if (!NavMesh.SamplePosition(from, out NavMeshHit a, Arena.NAV_REACH, NavMesh.AllAreas)
                || !NavMesh.SamplePosition(to, out NavMeshHit b, Arena.NAV_REACH, NavMesh.AllAreas))
                return corners;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) || path.status == NavMeshPathStatus.PathInvalid)
                return corners;
            foreach (Vector3 c in path.corners)
                corners.Add(ArenaGodot(arena, c));
            return corners;
        }

        // ------------------------------------------------------------------ the screen, the time, the dice

        /// <summary>get_viewport().get_visible_rect().size: the canvas (Godot's stretch of the screen over 1280 x 720,
        /// CanvasSpace); without a screen (the Editor under -nographics, as run_checks.sh runs the tours headless)
        /// Godot's headless canvas: its headless window is square (64 x 64), so the canvas (canvas_items, expand) is
        /// 1280 x 1280, as Godot 4.7.2 shows it (the aim run's drags and the aim lab's thumb are sized on its height).</summary>
        public static Vector2 ViewSize()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || Screen.width <= 0 || Screen.height <= 0)
                return new Vector2(CanvasSpace.BASE_WIDTH, CanvasSpace.BASE_WIDTH);
            float k = CanvasSpace.OfScreen(Screen.width, Screen.height).Scale;
            return new Vector2(Screen.width / k, Screen.height / k);
        }

        /// <summary>Time.get_ticks_msec(): the real time since the start, in whole milliseconds.</summary>
        public static long TicksMsec() => (long)(Time.realtimeSinceStartupAsDouble * 1000.0);

        /// <summary>randf(): the global random number generator's next number in [0, 1].</summary>
        public static double Randf() => Pcg32.Global.Randf();

        /// <summary>randf_range(from, to): the global generator's next number between them.</summary>
        public static double RandfRange(double from, double to) => Pcg32.Global.RandfRange(from, to);
    }
}
