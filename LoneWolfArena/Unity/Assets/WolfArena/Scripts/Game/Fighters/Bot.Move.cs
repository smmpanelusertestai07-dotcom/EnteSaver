// Brain lane: scripts/bot.gd's moves on main (b2353d6; the file's last commit 3508844): _move_to (the NavigationAgent3D
// bot.gd makes in _ready: BotNavAgent, its path asked of Unity's NavMesh), _set_move_world (BotSteer.MoveFor),
// _blocked, _start_detour and _check_stuck, with reset_for_round's part of them (ResetMoves). Godot space, the arena's
// own. Unity's navigation mesh floats lower over the floor than Godot's (MapNavMesh.GODOT_FLOOR_LIFT): the bot's points
// of the mesh (its path's corners, the arena's closest and random points it walks to) are lifted to where Godot's
// would be, GODOT_FLOOR_LIFT over the floor under them, so the agent's 3D distances from the feet (0.7 to pass a
// waypoint, 0.9 to reach the target) and the brain's (1.5 to a wander point, the zone's goal) measure as Godot's do.
// Unity's path has only its corners where Godot's has a point on each polygon edge it crosses too: the same line.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public partial class Bot
    {
        /// <summary>m: _move_to sprints toward a point farther than this with nothing in sight.</summary>
        public const double SPRINT_FAR_M = 8.0;

        /// <summary>_check_stuck: s of trying to move before it checks how far it got ...</summary>
        public const double STUCK_S = 1.2;

        /// <summary>... and less than this far (m) is stuck.</summary>
        public const double STUCK_M = 0.5;

        /// <summary>m: how far off the mesh a path's end still finds its closest point (past any map: Godot's has no limit).</summary>
        public const float NAV_FAR_M = 1000f;

        double stuckTimer;              // _stuck_timer
        GVec3 lastPos;                  // _last_pos
        GVec3 detour = GVec3.INF;       // _detour
        double detourT;                 // _detour_t
        BotNavAgent agent;              // agent
        long navFrame;                  // Engine.get_physics_frames() as the agent sees it: one a _think (Think counts)
        NavMeshPath navPath;            // the agent's query's (made once)
        Vector3[] corners = new Vector3[16];

        /// <summary>
        /// agent: bot.gd's NavigationAgent3D (path_desired_distance 0.7, target_desired_distance 0.9, avoidance off), its
        /// path asked of Unity's NavMesh (made at the first use).
        /// </summary>
        public BotNavAgent Agent => agent ?? (agent = new BotNavAgent(QueryPath));

        /// <summary>_detour: the point it steps to round a snag (INF: none yet).</summary>
        public GVec3 Detour => detour;

        /// <summary>_detour_t: s it still walks to Detour instead of where it goes.</summary>
        public double DetourT => detourT;

        /// <summary>_move_to(point, delta): one tick's walk toward `point` (Godot space).</summary>
        public void WalkTo(GVec3 point, double delta) => MoveTo(point, delta);

        /// <summary>
        /// _move_to(point, delta): the stick toward `point` (or the detour while it lasts), along the navigation path once
        /// the arena's navigation has baked (straight before: nav_ready), at rest once there; a sprint toward a far point
        /// with nothing in sight, standing and not healing.
        /// </summary>
        partial void MoveTo(GVec3 point, double delta)
        {
            goesTo = point;
            if (detourT > 0.0)
            {
                detourT -= delta;
                point = detour;
            }
            // Sprint when the destination is far and nothing is in sight (like players running in).
            motion.Sprinting = !SeeTarget && motion.Position.DistanceTo(point) > SPRINT_FAR_M && motion.Stance == MotionStance.Stand
                               && !motion.Healing;
            if (!NavReady)
            {
                GVec3 dir = point - motion.Position;
                dir.y = 0f;
                SetMoveWorld(dir);
                return;
            }
            BotNavAgent a = Agent;
            if (a.TargetPosition.DistanceTo(point) > BotNavAgent.RETARGET_M)
                a.SetTarget(point);
            if (a.IsNavigationFinished(motion.Position, navFrame))
            {
                motion.MoveDir = GVec2.ZERO;
                return;
            }
            GVec3 next = a.NextPathPosition(motion.Position, navFrame);
            GVec3 dir2 = next - motion.Position;
            dir2.y = 0f;
            SetMoveWorld(dir2);
        }

        /// <summary>
        /// _set_move_world(dir): the stick that moves the bot along `dir` (Godot space, flat; its length does not matter)
        /// whichever way it aims; at rest for a direction shorter than 0.05.
        /// </summary>
        public void SetMoveWorld(GVec3 dir)
        {
            motion.MoveDir = BotSteer.MoveFor(motion.AimYaw, dir);
        }

        /// <summary>Bot _blocked's mask: LAYER_WORLD | LAYER_SHIELD | LAYER_BODY (no fighter has a collider here: the bodies
        /// are the motion world's, FighterBodies.SegmentMeetsBodies).</summary>
        const int BlockMask = (1 << Layers.World) | (1 << Layers.Shield) | (1 << Layers.Body);

        /// <summary>
        /// _blocked(dir) (bot.gd at integ/fix-godot 09a26717, 214088be; lane sp-body): something solid within 1.3 m along
        /// `dir` (Godot space, flattened) from 0.6 m over the feet: the map, a wall or another fighter (LAYER_WORLD |
        /// LAYER_SHIELD | LAYER_BODY | LAYER_PUPPET, its own body left out; a team mate too: bots walk round each other,
        /// not into them); false for a direction shorter than 0.1.
        /// </summary>
        public bool Blocked(GVec3 dir)
        {
            GVec3 d = dir;
            d.y = 0f;
            if (d.Length() < 0.1)
                return false;
            d = d.Normalized();
            GVec3 from = motion.Position + GVec3.UP * 0.6f;
            if (Trace(W(from), WDir(d), 1.3f, BlockMask, out _))
                return true;
            return world != null && FighterBodies.SegmentMeetsBodies(world, motion.BodyId, from, from + d * 1.3f);
        }

        /// <summary>
        /// _start_detour(): a detour point about 2.5 m to the side of the way the bot was going (its next waypoint, else
        /// its facing) and 0.5 m back, on the navigation mesh, to the side the strafe holds (it flips at each snag), walked
        /// to for DETOUR_S before the path is asked again. Nothing without an arena. Not in the Godot game: a shield wall is walked
        /// round (RoundTheWall), and a side that the map shuts (between the walls of a coach) is none: the other one, or back.
        /// </summary>
        void StartDetour()
        {
            Arena a = BrainArena();
            if (a == null)
                return;
            GVec3 ahead = GVec3.ZERO;
            if (NavReady && !Agent.IsNavigationFinished(motion.Position, navFrame))
                ahead = Agent.NextPathPosition(motion.Position, navFrame) - motion.Position;
            ahead.y = 0f;
            if (ahead.Length() < 0.1)
                ahead = BotSteer.RotY(motion.AimYaw, GVec3.FORWARD);
            ahead = ahead.Normalized();
            if (RoundTheWall(ahead))
                return;
            GVec3 side = new GVec3(-ahead.z, 0f, ahead.x) * (StrafeDir >= 0.0 ? 1f : -1f);
            Vector3 from = W(motion.Position + GVec3.UP * 0.6f);
            if (Trace(from, WDir(side), SIDE_FREE_M, 1 << Layers.World, out _))
                side = Trace(from, WDir(side * -1f), SIDE_FREE_M, 1 << Layers.World, out _) ? ahead * -0.6f : side * -1f;
            detour = NavPoint(motion.Position + side * 2.5f - ahead * 0.5f);
            detourT = BotRules.DETOUR_S;
        }

        GVec3 goesTo = GVec3.INF;       // where it goes, past any detour

        // The game's own (Tools/ported_from/brain.txt): so far a side must be free of the map for a detour (m); so near ahead a shield wall
        // is what holds it up, half its length, how far beside its middle and how far before or behind it a bot comes past (m); and how
        // fast it is at least on its way there (m/s), and the longest that takes (s).
        const float SIDE_FREE_M = 1.5f, WALL_AHEAD_M = 1.6f, WALL_HALF_M = 1.6f, WALL_PAST_M = 2.5f, WALL_OFF_M = 0.6f;
        const double WALL_SPEED = 4.0, WALL_MOST_S = 1.6;

        // A shield wall in its way, which the mesh does not know: to its end that is the shorter way, on the side it stands on, and once
        // it stands beside it past it; an end that the map shuts is none. False: no wall is there, or no way round it.
        bool RoundTheWall(GVec3 ahead)
        {
            Vector3 from = W(motion.Position + GVec3.UP * 0.6f);
            if (!Trace(from, WDir(ahead), WALL_AHEAD_M, 1 << Layers.Shield, out RaycastHit hit))
                return false;
            ShieldWall wall = hit.collider.GetComponentInParent<ShieldWall>();
            if (wall == null)
                return false;
            Transform t = wall.transform;
            GVec3 mid = G(t.position), along = G(t.position + t.right) - mid, over = G(t.position + t.forward) - mid;
            GVec3 me = motion.Position - mid, goal = goesTo != GVec3.INF ? goesTo - mid : me + ahead * 5f, best = GVec3.INF;
            bool beside = GMath.Absf(me.Dot(along)) > WALL_HALF_M;
            float off = me.Dot(over) >= 0f != beside ? WALL_OFF_M : -WALL_OFF_M;
            double least = double.PositiveInfinity;
            for (int i = -1; i <= 1; i += 2)
            {
                GVec3 end = along * (i * WALL_PAST_M) + over * off, way = end - me;
                way.y = 0f;
                double all = Flat(end, me) + Flat(goal, end);
                if (all >= least || Trace(from, WDir(way), (float)way.Length() + 0.4f, 1 << Layers.World, out _))
                    continue;
                least = all;
                best = end;
            }
            if (best == GVec3.INF)
                return false;
            detour = NavPoint(mid + best);
            detourT = GMath.Clampf(Flat(best, me) / WALL_SPEED + 0.2, BotRules.DETOUR_S, WALL_MOST_S);
            return true;
        }

        // how far apart two places are over the floor (m)
        static double Flat(GVec3 a, GVec3 b)
        {
            GVec3 d = a - b;
            d.y = 0f;
            return d.Length();
        }

        /// <summary>
        /// _check_stuck(delta): trying to move (a stick over 0.2) for STUCK_S and less than STUCK_M from where it was: the
        /// strafe flips, a fresh wander point, a detour round the snag, a hop at once while the zone closes (else 30 % of
        /// the time) when on the floor, and a fresh spot inside the zone.
        /// </summary>
        partial void CheckStuck(double delta)
        {
            if (motion.MoveDir.Length() < 0.2)
            {
                stuckTimer = 0.0;
                lastPos = motion.Position;
                return;
            }
            stuckTimer += delta;
            if (stuckTimer > STUCK_S)
            {
                if (motion.Position.DistanceTo(lastPos) < STUCK_M)
                {
                    StrafeDir = -StrafeDir;
                    Arena a = BrainArena();
                    WanderPoint = a != null ? RandomNavPoint(a) : WanderPoint;
                    // Step sideways around the snag for a moment instead of pushing into the same corner, and hop it at
                    // once while the zone is closing (a stuck bot there loses HP every second).
                    StartDetour();
                    if (motion.OnFloor && (Zone.Goal != GVec3.INF || rng.Randf() < 0.3))
                        motion.WantJump = true;
                    Zone.GoalTimer = 0.0;       // and pick a fresh spot inside the zone
                }
                stuckTimer = 0.0;
                lastPos = motion.Position;
            }
        }

        // reset_for_round: _stuck_timer = 0.0, _last_pos = pos, _detour_t = 0.0 (the motion's reset placed it)
        partial void ResetMoves()
        {
            stuckTimer = 0.0;
            lastPos = motion.Position;
            detourT = 0.0;
        }

        // --- the navigation mesh ----------------------------------------------------------------------------------

        /// <summary>
        /// arena.closest_nav_point(p) as Godot's mesh has it: the arena's closest point of Unity's mesh lifted to Godot's
        /// (OnGodotMesh); `p` itself while there is no navigation (before the bake, the greybox) or no arena.
        /// </summary>
        public GVec3 NavPoint(GVec3 p)
        {
            Arena a = BrainArena();
            if (a == null || !a.NavReady)
                return p;
            return OnGodotMesh(a.ClosestNavPoint(p));
        }

        // arena.random_nav_point() as Godot's mesh has it (the zone's fallback point stays as it is)
        GVec3 RandomNavPoint(Arena a)
        {
            GVec3 p = a.RandomNavPoint(out bool onMesh);
            return onMesh ? OnGodotMesh(p) : p;
        }

        /// <summary>
        /// A point of Unity's navigation mesh (Godot space) where Godot's mesh has it: GODOT_FLOOR_LIFT over the floor
        /// under it (the map's World layer, a ray down from 0.6 m over the point); the point itself with no floor within
        /// 2.6 m.
        /// </summary>
        public GVec3 OnGodotMesh(GVec3 p)
        {
            Vector3 at = W(p);
            Vector3 up = transform.parent != null ? transform.parent.up : Vector3.up;
            if (!Physics.Raycast(at + up * 0.6f, -up, out RaycastHit hit, 2.6f, 1 << Layers.World, QueryTriggerInteraction.Ignore))
                return p;
            return new GVec3(p.x, G(hit.point).y + MapNavMesh.GODOT_FLOOR_LIFT, p.z);
        }

        // NavigationServer3D.query_path(from, to) on the arena's map, as the agent asks it: Unity's path between the mesh's
        // closest points to `from` and `to` (partial when the mesh does not join them: to the reachable point closest to
        // `to`, as Godot's), its corners lifted to Godot's mesh; none without a mesh.
        void QueryPath(GVec3 from, GVec3 to, List<GVec3> into)
        {
            if (!ClosestOnMesh(W(from), out NavMeshHit a) || !ClosestOnMesh(W(to), out NavMeshHit b))
                return;
            FrameMarks.Set(FrameMarks.BotWay);
            if (navPath == null)
                navPath = new NavMeshPath();
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, navPath) || navPath.status == NavMeshPathStatus.PathInvalid)
                return;
            int n;
            while ((n = navPath.GetCornersNonAlloc(corners)) >= corners.Length)
                corners = new Vector3[corners.Length * 2];
            for (int i = 0; i < n; i++)
                into.Add(OnGodotMesh(G(corners[i])));
        }

        // Godot's query_path snaps each end to the mesh's closest point however far off it is: Unity's SamplePosition
        // within Arena.NAV_REACH, else (an end far off the mesh: high over it, out past the walls) within NAV_FAR_M
        static bool ClosestOnMesh(Vector3 p, out NavMeshHit hit) =>
            NavMesh.SamplePosition(p, out hit, Arena.NAV_REACH, NavMesh.AllAreas)
            || NavMesh.SamplePosition(p, out hit, NAV_FAR_M, NavMesh.AllAreas);

        // a Godot-space direction of the arena as a Unity one
        Vector3 WDir(GVec3 godot)
        {
            Transform p = transform.parent;
            Vector3 local = GodotSpace.ToUnity(godot);
            return p != null ? p.TransformDirection(local) : local;
        }
    }
}
