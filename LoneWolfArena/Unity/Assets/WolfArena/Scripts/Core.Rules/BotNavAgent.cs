// Brain lane: Assets/WolfArena/Scripts/Core.Rules/BotNavAgent.cs, assembly WolfArena.Core.Rules (engine-free). The
// NavigationAgent3D that scripts/bot.gd (main b2353d6; the file's last commit 3508844) makes in _ready and walks in
// _move_to and _start_detour: path_desired_distance 0.7, target_desired_distance 0.9, avoidance off, the rest Godot
// 4.7.2's defaults (path_max_distance 5, path_height_offset 0, the corridor funnel). This is the node's own state
// machine (scene/3d/navigation/navigation_agent_3d.cpp: set_target_position, is_navigation_finished,
// get_next_path_position, _update_navigation with its waypoints and its finish), in float32 as Godot's real_t; the
// path itself is the caller's query (Godot's NavigationServer3D.query_path on the world's navigation map: the Unity Bot
// asks Unity's NavMesh, Bot.Move.cs). Goldens/Bot/nav_agent.json (Goldens/Bot/make_nav_agent.gd: Godot's own agent
// walked along its paths on a hand-made mesh) holds what Godot's node answers; BotNavAgentGoldenTests checks it frame
// by frame, BotNavAgentTests the rest. The node updates only when asked (its own physics process leaves the path
// alone: the golden's quiet frames): a bot that fights, and asks nothing, finds its waypoint where it left it.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// bot.gd's NavigationAgent3D: where the bot goes next on its way to a target point, and when it is there. Godot
    /// space; the agent's parent's global_position (the bot's feet) comes with each call, as `origin`, and so does the
    /// physics frame (`frame`: Engine.get_physics_frames(), which never repeats from one tick to the next): the node
    /// updates its path at most once a physics frame, and only when asked.
    public sealed class BotNavAgent
    {
        /// path_desired_distance: a waypoint this close (3D, from the feet) is passed.
        public const float PATH_DESIRED_DISTANCE = 0.7f;
        /// target_desired_distance: the target this close (3D, from the feet) is reached.
        public const float TARGET_DESIRED_DISTANCE = 0.9f;
        /// path_max_distance (Godot's default): this far from the path's segment ahead, the path is asked again.
        public const float PATH_MAX_DISTANCE = 5.0f;
        /// bot.gd _move_to: a point farther than this from the agent's target is set as its new target (a GDScript float:
        /// the float32 distance compares as a double).
        public const double RETARGET_M = 0.6;

        /// NavigationServer3D.query_path(from, to): the path's points from the closest point of the mesh to `from` to the
        /// closest reachable one to `to`, added to `into` (empty: none).
        public delegate void PathQuery(GVec3 from, GVec3 to, List<GVec3> into);

        readonly PathQuery query;
        readonly List<GVec3> path = new List<GVec3>();
        int index;                      // navigation_path_index
        bool submitted;                 // target_position_submitted
        bool reached;                   // target_reached
        bool finished = true;           // navigation_finished (a new node's: true)
        bool lastWaypoint;              // last_waypoint_reached
        long updateFrame = NO_FRAME;    // update_frame_id

        // _request_repath's update_frame_id = 0, which no physics frame of Godot's is (they count from 1): no frame here
        const long NO_FRAME = long.MinValue;

        public BotNavAgent(PathQuery query)
        {
            this.query = query ?? throw new ArgumentNullException(nameof(query));
        }

        /// target_position (a new node's: (0, 0, 0)).
        public GVec3 TargetPosition { get; private set; }

        /// The path as the last query gave it (get_current_navigation_path()).
        public IReadOnlyList<GVec3> Path => path;

        /// get_current_navigation_path_index().
        public int PathIndex => index;

        /// is_target_reached(): the target was within TARGET_DESIRED_DISTANCE (and reachable) since it was set.
        public bool TargetReached => reached;

        /// How many times the path was asked for (tests).
        public int Queries { get; private set; }

        /// target_position = `p`: a new path is asked for at the next update (_request_repath).
        public void SetTarget(GVec3 p)
        {
            TargetPosition = p;
            submitted = true;
            path.Clear();
            reached = false;
            finished = false;
            lastWaypoint = false;
            updateFrame = NO_FRAME;
        }

        /// is_navigation_finished() of an agent whose parent stands at `origin` in physics frame `frame`.
        public bool IsNavigationFinished(GVec3 origin, long frame)
        {
            Update(origin, frame);
            return finished;
        }

        /// get_next_path_position(): the waypoint the agent heads for, `origin` itself while it has no path.
        public GVec3 NextPathPosition(GVec3 origin, long frame)
        {
            Update(origin, frame);
            return path.Count == 0 ? origin : path[index];
        }

        /// is_target_reachable(): the path's last point is within TARGET_DESIRED_DISTANCE of the target.
        public bool IsTargetReachable() => TARGET_DESIRED_DISTANCE >= FinalPosition().DistanceTo(TargetPosition);

        /// get_final_position(): the path's last point, (0, 0, 0) without one.
        public GVec3 FinalPosition() => path.Count == 0 ? GVec3.ZERO : path[path.Count - 1];

        // _update_navigation(): the path asked for when there is none (a new target) or the agent strayed
        // PATH_MAX_DISTANCE from the segment it walks (the navigation map does not change after its bake: Godot's
        // agent_is_map_changed only ever adds the first query, which an empty path asks anyway); then the waypoints
        // within PATH_DESIRED_DISTANCE are passed, and the navigation finishes at the target (within
        // TARGET_DESIRED_DISTANCE), or at the last waypoint when the path does not reach the target.
        void Update(GVec3 origin, long frame)
        {
            if (!submitted)
                return;
            if (updateFrame == frame)
                return;
            updateFrame = frame;
            bool reload = path.Count == 0;
            if (!reload && index > 0)
            {
                GVec3 p = ClosestPointToSegment(origin, path[index - 1], path[index]);
                if (origin.DistanceTo(p) >= PATH_MAX_DISTANCE)
                    reload = true;
            }
            if (reload)
            {
                path.Clear();
                Queries++;
                query(origin, TargetPosition, path);
                finished = false;
                lastWaypoint = false;
                index = 0;
            }
            if (path.Count == 0)
                return;
            if (finished)
                return;
            if (origin.DistanceTo(TargetPosition) < TARGET_DESIRED_DISTANCE)
            {
                AdvanceWaypoints(origin);
                if (!reached && IsTargetReachable())
                    reached = true;
                Finish();
            }
            else
            {
                AdvanceWaypoints(origin);
                // the navigation keeps going past the last waypoint while the target is reachable
                if (lastWaypoint && !IsTargetReachable())
                    Finish();
            }
        }

        // _advance_waypoints(): to the farthest waypoint not yet within PATH_DESIRED_DISTANCE
        void AdvanceWaypoints(GVec3 origin)
        {
            if (lastWaypoint)
                return;
            while (origin.DistanceTo(path[index]) < PATH_DESIRED_DISTANCE)
            {
                if (index == path.Count - 1)
                {
                    lastWaypoint = true;
                    break;
                }
                index++;
            }
        }

        // _check_navigation_finished()
        void Finish()
        {
            if (finished)
                return;
            finished = true;
            submitted = false;
        }

        /// Geometry3D.get_closest_point_to_segment(p, a, b) in float32.
        public static GVec3 ClosestPointToSegment(GVec3 point, GVec3 a, GVec3 b)
        {
            GVec3 p = point - a;
            GVec3 n = b - a;
            float l2 = n.LengthSquared();
            if (l2 < 1e-20f)
                return a;
            float d = (float)(n.Dot(p) / l2);
            if (d <= 0f)
                return a;
            if (d >= 1f)
                return b;
            return a + n * d;
        }
    }
}
