// Brain lane: scripts/arena.gd's parts for the fighters' senses on main (b2353d6; the file's last commit f706aaf):
// random_nav_point (the bot's _search and _check_stuck wander to it: Bot.Move.cs lifts a point of the mesh to Godot's
// height), on_gunshot and on_footstep (the fighters' Gunshot and Footstep, which the arena takes as it spawns them: the
// bots hear them, the HUD shows another's), is_enemy and apply_outlines (ENEMY OUTLINE: run by apply_graphics, as the
// match starts and on every Game.settings_changed; the character models draw it: TODO(chars)).
// TODO(squad): team_arena.gd's own on_gunshot, on_footstep (only the bots this phone runs hear, runs_here; the HUD shows
// the other team's, not ally) and is_enemy (the other team's fighters).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Save;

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

        // ------------------------------------------------------------------ hearing (on_gunshot, on_footstep)

        /// <summary>
        /// arena.gd on_gunshot(shooter): a gun went off (the fighter's Gunshot, perform_shot's arena.on_gunshot(self)).
        /// Every bot but the shooter hears it where the shooter stands (hear at loudness 1.0: within its level's hearing it
        /// learns where to look); another's shot shows on this phone's HUD (hud.reveal for 2.5 s, hud.shot_heard: the
        /// minimap's fading mark where it fired, out of sight). TODO(duelnet): RemoteFighter's shots come here too
        /// (remote_fighter.gd calls on_gunshot).
        /// </summary>
        public void OnGunshot(FighterBase shooter)
        {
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

        /// <summary>arena.gd is_enemy(f): whether `f` is on the other side from the player (the 1 vs 1: the other fighter).</summary>
        public bool IsEnemy(IFighterView f) => !ReferenceEquals(f, Player);

        /// <summary>
        /// CharacterModel.set_outline_color(i): the outline's colour for every enemy (OUTLINE_COLORS[i], one shared material).
        /// TODO(chars): set by the chars lane's hooks (App/CharsHooks.cs) once the fighters wear its character models; until
        /// then (null) the stand-in capsules draw no outline.
        /// </summary>
        public static Action<int> OutlineColorHook;

        /// <summary>
        /// f.model.set_outline(on) for the fighter `f` (only one with a character model: f.model != null). TODO(chars): as
        /// OutlineColorHook.
        /// </summary>
        public static Action<FighterBase, bool> OutlineHook;

        /// <summary>
        /// arena.gd apply_outlines(): ENEMY OUTLINE (the setting enemy_outline, on by default) in its colour (outline_color,
        /// 0: RED): the outline's colour first, then the outline on every fighter of the other side (is_enemy) and off on
        /// the rest. ApplyGraphics runs it (as the match starts and on every Game.settings_changed). Both are read as
        /// Game.settings.get(key, default) reads them: a settings file or defaults without the key give true and 0
        /// (later mains drop both settings and keep 1.13's default look: on, the red).
        /// </summary>
        public void ApplyOutlines()
        {
            bool on = GV.Truthy(SettingOr("enemy_outline", true));       // bool(Game.settings.get("enemy_outline", true))
            OutlineColorHook?.Invoke((int)GV.Int(SettingOr("outline_color", 0L)));
            IReadOnlyList<IFighterView> all = Fighters;
            for (int i = 0; i < all.Count; i++)
                if (all[i] is FighterBase f && f != null)                 // (is_instance_valid(f))
                    OutlineHook?.Invoke(f, on && IsEnemy(all[i]));
        }

        /// <summary>Game.settings.get(key, fallback): Setting(key) where the game's settings or their defaults hold the key,
        /// else `fallback` (never the unknown key's exception).</summary>
        static object SettingOr(string key, object fallback)
        {
            object v;
            if (Services.TryGet<GameState>(out var game) && game.Settings.TryGetValue(key, out v))
                return v;
            if (GameState.FIXED_SETTINGS.TryGetValue(key, out v) || GameState.DEFAULT_SETTINGS.TryGetValue(key, out v))
                return v;
            return fallback;
        }
    }
}
