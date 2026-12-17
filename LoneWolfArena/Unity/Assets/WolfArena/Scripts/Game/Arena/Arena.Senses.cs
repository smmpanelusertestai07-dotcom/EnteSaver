// Brain lane: scripts/arena.gd's parts for the fighters' senses on main (63d87e2; the file's last commit 3935ea0):
// random_nav_point (the bot's _search and _check_stuck wander to it: Bot.Move.cs lifts a point of the mesh to Godot's
// height), on_gunshot and on_footstep (the fighters' Gunshot and Footstep, which the arena takes as it spawns them: the
// bots hear them, the HUD shows another's), is_enemy and apply_outlines (the enemy outline, always on since 1.14: run
// by apply_graphics, as the match starts and on every Game.settings_changed; the fighters' character models draw it).
// In DUO / SQUAD team_arena.gd's own on_gunshot, on_footstep (only the bots this phone runs hear, runs_here; the HUD
// shows the other team's, not an ally's) and is_enemy (the other team's fighters) answer first (Arena.TeamRounds.cs).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    public sealed partial class Arena
    {
        // random_nav_point's mesh: the baked navigation's triangles in the arena's Godot space (this map's only), read
        // once it has baked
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
        /// Vector3.ZERO when the mesh has none, as Godot's answer while the map has none (before the bake: NavReady).
        /// </summary>
        public GVec3 NavRandomPoint()
        {
            if (!NavReady)
                return GVec3.ZERO;
            if (navTris == null)
                ReadNavMesh();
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

        // The baked mesh's triangles that are this map's: NavMesh.CalculateTriangulation gives every mesh loaded (another
        // arena's, one a test left), Godot's nav_map only this map's region. A triangle is this map's when its middle lies
        // in the map's baking box (Nav: MapNavMesh's own space, a cell more all round); its corners in the arena's Godot
        // space.
        void ReadNavMesh()
        {
            NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
            int[] tris = mesh.indices ?? new int[0];
            Vector3[] v = mesh.vertices ?? new Vector3[0];
            MapNavMesh nav = Nav;               // (NavReady: the map's MapNavMesh has baked)
            Bounds box = nav.LocalBounds;
            box.Expand(2f * nav.Settings.CellSize);
            Quaternion toBox = Quaternion.Inverse(nav.DataRotation);
            Vector3 origin = nav.DataPosition;
            var keep = new List<int>(tris.Length);
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 mid = (v[tris[t]] + v[tris[t + 1]] + v[tris[t + 2]]) / 3f;
                if (box.Contains(toBox * (mid - origin)))
                {
                    keep.Add(tris[t]);
                    keep.Add(tris[t + 1]);
                    keep.Add(tris[t + 2]);
                }
            }
            navTris = keep.ToArray();
            navVerts = new GVec3[v.Length];
            for (int i = 0; i < v.Length; i++)
                navVerts[i] = GodotSpace.ToGodot(transform.InverseTransformPoint(v[i]));
        }

        // ------------------------------------------------------------------ hearing (on_gunshot, on_footstep)

        /// <summary>
        /// arena.gd on_gunshot(shooter): a gun went off (the fighter's Gunshot, perform_shot's arena.on_gunshot(self)).
        /// Every bot but the shooter hears it where the shooter stands (hear at loudness 1.0: within its level's hearing it
        /// learns where to look); another's shot shows on this phone's HUD (hud.reveal for 2.5 s, hud.shot_heard: the
        /// minimap's fading mark where it fired, out of sight). The other phone's fighter's shots come here too
        /// (remote_fighter.gd calls on_gunshot: RemoteFighter's Gunshot, in the arena's Bot slot online).
        /// </summary>
        public void OnGunshot(FighterBase shooter)
        {
            if (TeamOnGunshot(shooter)) return;     // team_arena.gd on_gunshot (Arena.TeamRounds.cs)
            IReadOnlyList<IFighterView> all = Fighters;
            for (int i = 0; i < all.Count; i++)
                if (all[i] is Bot b && !ReferenceEquals(b, shooter))
                    b.Hear(shooter.transform.position, 1.0);
            if (!ReferenceEquals(shooter, Player) && Hud != null && shooter is IFighterView view)
            {
                Hud.Reveal(view, 2.5f);
                Hud.ShotHeard(view);
            }
        }

        /// <summary>
        /// arena.gd on_footstep(f): a step that gives `f` away (a run: the fighter's Footstep, _footsteps' arena.on_footstep).
        /// Every bot but `f` hears it where `f` stands (hear at loudness 0.35: within 0.35 of its level's hearing); another's
        /// step shows on this phone's HUD (hud.reveal for 1.0 s, hud.footstep: its footprint on the minimap).
        /// </summary>
        public void OnFootstep(FighterBase f)
        {
            if (TeamOnFootstep(f)) return;          // team_arena.gd on_footstep (Arena.TeamRounds.cs)
            IReadOnlyList<IFighterView> all = Fighters;
            for (int i = 0; i < all.Count; i++)
                if (all[i] is Bot b && !ReferenceEquals(b, f))
                    b.Hear(f.transform.position, 0.35);
            if (!ReferenceEquals(f, Player) && Hud != null && f is IFighterView view)
            {
                Hud.Reveal(view, 1f);
                Hud.Footstep(view);
            }
        }

        // ------------------------------------------------------------------ the enemy outline (is_enemy, apply_outlines)

        /// <summary>
        /// arena.gd is_enemy(f): whether `f` is on the other side from the player (the 1 vs 1: the other fighter; DUO /
        /// SQUAD: the other team's, team_arena.gd is_enemy: TeamIsEnemy).
        /// </summary>
        public bool IsEnemy(IFighterView f) => IsTeamArena ? TeamIsEnemy(f as FighterBase) : !ReferenceEquals(f, Player);

        /// <summary>
        /// arena.gd apply_outlines(): the enemy outline (always on since 1.14, a fixed red) on every fighter of the other
        /// side (is_enemy: in DUO / SQUAD the other team's), none on the player's: f.model.set_outline(is_enemy(f)) on each
        /// fighter's character model (CharacterModel.SetOutline; a fighter drawn as the stand-in capsule has none).
        /// ApplyGraphics runs it (as the match starts and on every Game.settings_changed); no setting changes it (the
        /// settings' version 12 dropped enemy_outline and outline_color).
        /// </summary>
        public void ApplyOutlines()
        {
            IReadOnlyList<IFighterView> all = Fighters;
            for (int i = 0; i < all.Count; i++)
            {
                if (!(all[i] is FighterBase f) || f == null)              // is_instance_valid(f)
                    continue;
                CharacterModel model = ModelOf(all[i]);
                if (model != null)                                         // f.model != null
                    model.SetOutline(IsEnemy(all[i]));
            }
        }
    }
}
