// Brain lane: scripts/arena.gd's parts for the bots' senses on main (b2353d6; the file's last commit f706aaf). Now:
// random_nav_point (the bot's _search and _check_stuck wander to it: Bot.Move.cs lifts a point of the mesh to Godot's
// height). The brain lane's STEP 3 brings on_gunshot, on_footstep, apply_outlines and is_enemy here.
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;

namespace WolfArena.Game
{
    public sealed partial class Arena
    {
        // random_nav_point's mesh: the baked navigation's triangles in the arena's Godot space, read once it has baked
        GVec3[] navVerts;
        int[] navTris;

        /// <summary>
        /// arena.gd random_nav_point(): a point of the navigation mesh inside the zone (6 tries of Godot's
        /// map_get_random_point(nav_map, 1, false): NavRandomPoint), else the zone's centre +- 8 m on each axis (the
        /// arena's _rng). Godot space, the arena's own.
        /// </summary>
        public GVec3 RandomNavPoint() => RandomNavPoint(out _);

        /// <summary>random_nav_point(), and whether the point is the mesh's (`onMesh`) or the zone's fallback.</summary>
        public GVec3 RandomNavPoint(out bool onMesh)
        {
            onMesh = false;
            if (NavReady)
            {
                for (int i = 0; i < 6; i++)
                {
                    GVec3 p = NavRandomPoint();
                    if (p != GVec3.ZERO && InZone(GodotSpace.ToUnity(p)))
                    {
                        onMesh = true;
                        return p;
                    }
                }
            }
            float x = (float)Rng.RandfRange(-8, 8);
            float z = (float)Rng.RandfRange(-8, 8);
            return ZoneCenterGodot + new GVec3(x, 0f, z);
        }

        /// <summary>
        /// NavigationServer3D.map_get_random_point(nav_map, 1, false) on the baked mesh: a piece of it drawn evenly (not by
        /// its area), then Face3.get_random_point_inside() on it (two draws, the smaller first), all from the global
        /// generator (Godot's Math::random). Godot draws one of its polygons and a triangle of its fan, Unity's mesh comes
        /// as triangles: the same rule on Unity's pieces. Its height is Unity's mesh's (closest_nav_point's too).
        /// Vector3.ZERO when the mesh has none.
        /// </summary>
        public GVec3 NavRandomPoint()
        {
            if (navTris == null)
            {
                NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
                navTris = mesh.indices ?? new int[0];
                Vector3[] v = mesh.vertices ?? new Vector3[0];
                navVerts = new GVec3[v.Length];
                for (int i = 0; i < v.Length; i++)
                    navVerts[i] = GodotSpace.ToGodot(transform.InverseTransformPoint(v[i]));
            }
            int n = navTris.Length / 3;
            if (n == 0)
                return GVec3.ZERO;
            int k = (int)Pcg32.Global.RandiRange(0, n - 1);
            GVec3 a = navVerts[navTris[k * 3]], b = navVerts[navTris[k * 3 + 1]], c = navVerts[navTris[k * 3 + 2]];
            float r1 = (float)Pcg32.Global.RandfRange(0.0, 1.0);
            float r2 = (float)Pcg32.Global.RandfRange(0.0, 1.0);
            if (r1 > r2)
            {
                float swap = r1;
                r1 = r2;
                r2 = swap;
            }
            return a * r1 + b * (float)(r2 - r1) + c * (float)(1f - r2);
        }
    }
}
