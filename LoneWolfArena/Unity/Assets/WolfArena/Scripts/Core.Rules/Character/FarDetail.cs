// Looks lane: how simple a far fighter's mesh may be (engine-free). Godot's import gives every mesh levels of detail, each
// with its edge length (how far it is off the mesh, in metres), and the renderer draws the coarsest one that is off by
// no more than one pixel of the window at the fighter's distance; scripts/bundle_body.gd lets a fighter's body be off
// by more than that on LOW and MEDIUM (FAR_LOD_BIAS). Here the meshes are made at import (BodyLods, MeshDetail) and
// CharacterModel picks one each frame by the same numbers.
// Ported from the Godot Engine 4.7.2 (the pick: drivers/gles3/rasterizer_scene_gles3.cpp _fill_render_list,
// mesh_storage.h mesh_surface_get_lod), MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md);
// Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt,
// "Godot Engine"). Altered from the original: C#.
// Godot looks at each frame alone, so a fighter at a border may change its mesh every frame; here a level taken is kept
// until the fighter is a tenth nearer than the border (HOLD).
using System;

namespace WolfArena.Core.Rules.Character
{
    public static class FarDetail
    {
        /// <summary>bundle_body.gd FAR_LOD_BIAS: another fighter's body on LOW and MEDIUM may be off by 1 / 0.4 of what the
        /// engine allows (2.5 pixels).</summary>
        public const float FAR_LOD_BIAS = 0.4f;

        /// <summary>rendering/mesh_lod/lod_change/threshold_pixels, its default: a level may be off by one pixel.</summary>
        public const float THRESHOLD_PX = 1f;

        /// <summary>A level is let go for a finer one at this share of the distance it was taken at.</summary>
        public const float HOLD = 0.9f;

        /// <summary>How far (metres) a body is off when each of its points follows two bones instead of all four: 95 of 100
        /// points of every look in every pose are no further (a long coat in a crouch the most). The rest, at its hem and at the
        /// shoulders, tears it open, seen from near.</summary>
        public const float TWO_BONES_OFF = 0.04f;

        /// <summary>The box round a standing fighter, from its feet to its front (its arms), back, left and right side and up
        /// (metres): the engine measures the distance to the posed body's box, which detail.json has by direction.</summary>
        public const float FRONT = 0.725f, BACK = 0.351f, LEFT = 0.477f, RIGHT = 0.598f, HEIGHT = 1.758f;

        /// <summary>
        /// An outfit of character.glb is drawn as one mesh of all its pieces, whose levels in Godot change one by one: these
        /// are how far off (metres) the pieces of its simpler meshes may be, each taking its coarsest level within that.
        /// Four, where the outfits' triangles fall most for fighters 5 to 35 m away: 14 % more than Godot's piece by piece.
        /// </summary>
        public static readonly float[] OutfitSteps = { 0.0068f, 0.011f, 0.0173f, 0.0257f };

        /// <summary>lod_bias_for() of a fighter other than the player's own: `body`: it wears a body of its own.</summary>
        public static float Bias(bool body, int graphics) => body && graphics < 2 ? FAR_LOD_BIAS : 1f;

        /// <summary>Projection::get_lod_multiplier: how wide the view is a metre ahead of the eye (metres), from its field of
        /// view (degrees, top to bottom) and its width over its height.</summary>
        public static double WidthAtOne(double fov, double aspect) => 2.0 * Math.Tan(fov * (Math.PI / 360.0)) * aspect;

        /// <summary>From the eye to the fighter's box (0 inside it): the eye as the fighter sees it, so far to the right of its
        /// feet, up, and ahead.</summary>
        public static double Distance(double right, double up, double ahead)
        {
            double dx = Math.Max(Math.Max(right - RIGHT, -LEFT - right), 0.0);
            double dy = Math.Max(Math.Max(up - HEIGHT, -up), 0.0);
            double dz = Math.Max(Math.Max(ahead - FRONT, -BACK - ahead), 0.0);
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>How far off a mesh may be (metres) at a distance, in a view `pixels` wide.</summary>
        public static float Allowed(double distance, double widthAtOne, int pixels, float bias) =>
            (float)(distance * widthAtOne * THRESHOLD_PX / (Math.Max(pixels, 1) * (double)bias));

        /// <summary>
        /// Whether another fighter's points follow two bones instead of four: only on LOW, and only so far away that
        /// TWO_BONES_OFF is no more than a body may be off there (2.5 pixels; a scope brings it near). `now`: they do already,
        /// and take all four again a tenth nearer. Not in the Godot game: there the graphics chip bends every body.
        /// </summary>
        public static bool TwoBones(double distance, double widthAtOne, int pixels, int graphics, bool now) =>
            graphics < 1 && Allowed(distance, widthAtOne, pixels, FAR_LOD_BIAS) >= (now ? TWO_BONES_OFF * HOLD : TWO_BONES_OFF);

        /// <summary>mesh_surface_get_lod: the level drawn (0: the full mesh, 1: the first of `edges`, finest first).</summary>
        public static int Level(float[] edges, float allowed)
        {
            int level = 0;
            while (level < edges.Length && edges[level] <= allowed)
                level++;
            return level;
        }

        /// <summary>The level to draw after `now`: a coarser one at its border, a finer one HOLD of the way inside it.</summary>
        public static int Next(float[] edges, float allowed, int now)
        {
            int level = Level(edges, allowed);
            return level >= now ? level : Math.Max(level, Math.Min(now, Level(edges, allowed / HOLD)));
        }
    }
}
