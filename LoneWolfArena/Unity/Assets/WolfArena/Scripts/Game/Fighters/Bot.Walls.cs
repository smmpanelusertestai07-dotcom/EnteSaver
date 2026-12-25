// A shield wall in a bot's way (25 Dec, the game's own: Tools/ported_from/brain.txt). The navigation mesh knows no wall that was put
// down: a bot sees one two metres ahead of it and walks round the end that is the shorter way, in one go; where both ends are shut (on a
// ramp, in a door), or when the same wall holds it up once more, it shoots it down. Godot space, the arena's own; nothing of it allocates.
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    public partial class Bot
    {
        // How often it looks for a wall (s), how far ahead (m), how wide it is itself (from its middle), and how wide it looks when it is
        // stuck: whatever its body touches then.
        const double WALL_LOOK_S = 0.2;
        const float WALL_AHEAD_M = 2.2f, WALL_BODY_M = 0.3f, WALL_TOUCH_M = 0.45f;
        // How far out from a wall's middle a body comes past its end (1.7), and a bot walks; how far before and behind it (m: the ends are
        // bent half a metre to one side).
        const float WALL_PAST_M = 2.05f, WALL_OUT_M = 2.7f, WALL_OFF_M = 1.1f;
        // So near it is there, and so near it walks there straight (m: its path ends some way off).
        const float WALL_THERE_M = 0.5f, WALL_NEAR_M = 1.3f;
        // How fast it is at least on its way round (m/s), the shortest and the longest that one half of it takes, and after this long it is
        // over in any case: a fight came between (s).
        const double WALL_SPEED = 4.0, WALL_LEAST_S = 0.3, WALL_MOST_S = 1.6, WALL_LATE_S = 4.0;
        // The same wall within this time (s) once more: it cannot get past it. So long it shoots at one at a time (s), and no longer
        // than this while somebody stands in its line; how high it aims; and none that is so near (m) to a player of its own side: it
        // may be his.
        const double WALL_AGAIN_S = 6.0, BREAK_S = 4.0, BREAK_WAIT_S = 0.5;
        const float BREAK_HIGH_M = 1.1f, BREAK_REACH_M = 5f, HIS_WALL_M = 4f;

        ShieldWall walkedRound, breaks;     // the wall it walked round last, and the one it shoots down
        double roundAt, breakLeft, wallLook;
        bool walksRound;                    // the detour it is on is one round a wall ...
        GVec3 past = GVec3.INF;             // ... whose second half leads there: beyond the wall (INF: it is on it already)
        GVec3 wallMid, wallOut;             // that wall's middle, and the way from there to the end it walks round

        /// <summary>It stands before a wall that shuts its way and shoots it down.</summary>
        public bool ShootsAWallDown => breakLeft > 0.0;

        void ResetWalls()
        {
            walkedRound = breaks = null;
            breakLeft = wallLook = 0.0;
            walksRound = false;
            past = GVec3.INF;
        }

        // On its own way, `way` to where it turns next: a look for a wall that stands in it, now and then. (An easy bot does not look: it
        // finds a wall by walking into it, StartDetour, and whoever heals behind one has a moment more.)
        void MindTheWall(GVec3 way, double delta)
        {
            wallLook -= delta;
            if (wallLook > 0.0 || Difficulty == 0)
                return;
            wallLook = WALL_LOOK_S;
            float far = (float)way.Length();
            if (far > 0.1f && ShieldWall.InPlay.Count > 0)
                MeetsAWall(way / far, Mathf.Min(WALL_AHEAD_M, far + WALL_BODY_M), WALL_BODY_M);
        }

        // Whether a wall stands so near ahead of it, and it knows what to do about it: round it, or down with it.
        bool MeetsAWall(GVec3 ahead, float far, float wide)
        {
            Vector3 from = W(motion.Position + GVec3.UP * 0.6f - ahead * 0.2f);
            if (!Physics.SphereCast(from, wide, WDir(ahead), out RaycastHit hit, far + 0.2f, 1 << Layers.Shield, QueryTriggerInteraction.Collide))
                return false;
            ShieldWall wall = hit.collider.GetComponentInParent<ShieldWall>();
            if (wall == null || wall.Queued)
                return false;
            bool again = wall == walkedRound && Now() - roundAt < WALL_AGAIN_S;
            return !again && RoundTheWall(wall, ahead) || ShootsDown(wall) || again && RoundTheWall(wall, ahead);
        }

        // Its way round a wall: to the end that is the shorter way, on the side it stands on, and past it. False: both ends are shut.
        bool RoundTheWall(ShieldWall wall, GVec3 ahead)
        {
            Transform t = wall.transform;
            GVec3 mid = G(t.position), along = G(t.position + t.right) - mid, over = G(t.position + t.forward) - mid;
            GVec3 me = motion.Position - mid, goal = goesTo != GVec3.INF ? goesTo - mid : me + ahead * 5f, to = GVec3.INF, then = GVec3.INF;
            bool beside = GMath.Absf(me.Dot(along)) > WALL_PAST_M;
            GVec3 mine = over * (me.Dot(over) >= 0f ? WALL_OFF_M : -WALL_OFF_M);
            double least = double.PositiveInfinity;
            for (int i = -1; i <= 1; i += 2)
            {
                GVec3 end = along * (i * WALL_OUT_M);
                double all = Flat(end, me) + Flat(goal, end);
                if (all >= least || beside && me.Dot(along) * i < 0f || !Free(mid, along * i, end + mine, motion.Position, out GVec3 near))
                    continue;
                bool beyond = Free(mid, along * i, end - mine, beside ? motion.Position : near, out GVec3 far);
                if (beside && !beyond)
                    continue;
                least = all;
                to = beside ? far : near;
                then = beside || !beyond ? GVec3.INF : far;
                wallOut = along * i;
            }
            if (to == GVec3.INF)
                return false;
            walkedRound = wall;
            roundAt = Now();
            wallMid = mid;
            walksRound = true;
            past = then;
            detour = to;
            detourT = WayTime();
            return true;
        }

        // Whether a bot can walk from `from` straight to this place beside a wall's end (`outward` from its middle), and has room there:
        // on the mesh all the way, so over no edge and through nothing of the map (before the mesh is baked: nothing of the map between).
        bool Free(GVec3 mid, GVec3 outward, GVec3 at, GVec3 from, out GVec3 place)
        {
            place = NavPoint(mid + at);
            if ((place - mid).Dot(outward) < WALL_PAST_M)
                return false;
            if (NavReady && ClosestOnMesh(W(from), out NavMeshHit a) && ClosestOnMesh(W(place), out NavMeshHit b))
                return !NavMesh.Raycast(a.position, b.position, out _, NavMesh.AllAreas);
            GVec3 way = place - from;
            way.y = 0f;
            return !Trace(W(from + GVec3.UP * 0.6f), WDir(way), (float)way.Length(), 1 << Layers.World, out _);
        }

        double WayTime() => GMath.Clampf(Flat(detour, motion.Position) / WALL_SPEED + 0.2, WALL_LEAST_S, WALL_MOST_S);

        // A tick of a detour. Round a wall: beside its end it goes on past it. False: it is past it, and its way is its own again.
        bool OnItsDetour()
        {
            if (!walksRound)
                return true;
            bool late = Now() - roundAt > WALL_LATE_S, there = late || detourT <= 0.0 || Flat(motion.Position, detour) < WALL_THERE_M;
            if (past != GVec3.INF && !late)
            {
                if (there || (motion.Position - wallMid).Dot(wallOut) > WALL_PAST_M)
                {
                    detour = past;
                    past = GVec3.INF;
                    detourT = WayTime();
                }
                return true;
            }
            if (!there)
                return true;
            walksRound = false;
            past = GVec3.INF;
            detourT = 0.0;
            return false;
        }

        // Whether it shoots this wall down from now on: with a gun in its hands, nobody in sight, and nobody in its line.
        bool ShootsDown(ShieldWall wall)
        {
            if (SeeTarget || motion.Knocked || motion.Healing || Weapons.IsMelee(Weapon().Def))
                return false;
            for (int i = 0; i < Allies.Count; i++)
            {
                FighterBase f = Allies[i];
                if (f != null && !(f is Bot) && f.IsAlive && Vector3.Distance(f.transform.position, wall.transform.position) < HIS_WALL_M)
                    return false;
            }
            if (!InItsLine(wall, out _))
                return false;
            breaks = wall;
            breakLeft = BREAK_S;
            return true;
        }

        // whether a shot at this wall's middle would meet it, and the way of that shot
        bool InItsLine(ShieldWall wall, out GVec3 dir)
        {
            GVec3 from = EyeG();
            dir = (G(wall.transform.position) + GVec3.UP * BREAK_HIGH_M - from).Normalized();
            return Trace(W(from), WDir(dir), BREAK_REACH_M, Layers.HitscanMask, out RaycastHit hit) && hit.collider.GetComponentInParent<ShieldWall>() == wall;
        }

        // A tick of its shooting a wall down: it stands and keeps its finger on the trigger. False: it does not, or it is over (the wall is
        // down, somebody is in sight, or it takes too long).
        bool BreaksTheWall(double delta)
        {
            if (breakLeft <= 0.0)
                return false;
            breakLeft -= delta;
            if (breakLeft <= 0.0 || SeeTarget || motion.Healing || breaks == null || breaks.Queued)
            {
                breaks = null;
                breakLeft = 0.0;
                return false;
            }
            motion.MoveDir = GVec2.ZERO;
            motion.Sprinting = false;
            if (!FacePoint(G(breaks.transform.position) + GVec3.UP * BREAK_HIGH_M, delta, 1.0) || !Weapon().CanFire())
                return true;
            GVec3 from = EyeG();
            if (!InItsLine(breaks, out GVec3 dir))
                breakLeft = GMath.Minf(breakLeft, BREAK_WAIT_S);
            else if (PerformShot(W(from), WDir(dir)))
                NetShotBy?.Invoke(this, from, dir);
            return true;
        }
    }
}
