// World lane (lanes/world.txt STEP 3): the graphics levels' 3D render scale, what Godot keeps in the root viewport's
// scaling_3d_scale. PerfGovernor writes it (Scripts/Game/World/PerfGovernor.cs); the levels' own values (arena.gd
// apply_graphics, lobby.gd _apply_quality) join here with the levels themselves.
// sp-fixnow (R6-2, weak phones): the scale reaches URP. It is the render scale of the URP asset the quality level
// draws with (GraphicsSettings.currentRenderPipeline), which is what Godot's scaling_3d_scale does to the root viewport;
// each asset the game writes gets its own value back as play ends (Application.quitting), so the Editor's project keeps
// the files as ProjectSetup makes them.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WolfArena.Game.World
{
    /// The graphics levels (settings.graphics: LOW 0, MEDIUM 1, HIGH 2, EXTREME 3) as the 3D view draws them.
    public static class GraphicsLevels
    {
        static float scale3D = 1f;
        // each URP asset's render scale as the project ships it (ProjectSetup: LOW 0.8, the others 1.0), kept the first
        // time the game writes that asset
        static readonly Dictionary<UniversalRenderPipelineAsset, float> shipped =
            new Dictionary<UniversalRenderPipelineAsset, float>();
        static bool restoreHooked;

        /// The 3D view's render scale: Godot's root viewport scaling_3d_scale (1.0, project.godot's), the 3D picture
        /// rendered that much smaller and upscaled bilinear while the HUD, 2D, keeps the screen's full resolution. A
        /// scene sets its level's own scale (arena.gd apply_graphics: LOW 0.7, MEDIUM 0.85, HIGH and EXTREME 1.0;
        /// lobby.gd _apply_quality: LOW 0.85, else 1.0) right after the level's QualitySettings, and hands it to
        /// PerfGovernor.Attach, whose dynamic resolution lowers it on a slow phone (PerfGovernor.Process). Every set
        /// reaches URP (ApplyRenderScale), the same value too: a new quality level draws with its own asset.
        public static float Scale3D
        {
            get => scale3D;
            set
            {
                scale3D = value;
                ApplyRenderScale();
            }
        }

        /// The URP asset the 3D view draws with now: the quality level's own, else the project's default. None outside
        /// play: the Editor's edit mode keeps the project's assets as they are (its tests set the scale freely). Tests
        /// put theirs in.
        public static Func<UniversalRenderPipelineAsset> Pipeline = () =>
            Application.isPlaying ? GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset : null;

        /// Scale3D as the render scale of the asset that draws now (URP keeps it within 0.1 to 3; a scale that is not a
        /// number draws at full size). The first write to an asset keeps its own value for RestoreRenderScales.
        public static void ApplyRenderScale()
        {
            UniversalRenderPipelineAsset urp = Pipeline?.Invoke();
            if (urp == null)
                return;
            if (!shipped.ContainsKey(urp))
            {
                shipped.Add(urp, urp.renderScale);
                if (!restoreHooked)
                {
                    restoreHooked = true;
                    Application.quitting += RestoreRenderScales;      // the Editor sends it as play mode ends
                }
            }
            urp.renderScale = float.IsNaN(scale3D) || float.IsInfinity(scale3D) ? 1f : scale3D;
        }

        /// Every asset the game wrote gets its own render scale back (play ends; tests). Scale3D stays as it is.
        public static void RestoreRenderScales()
        {
            foreach (KeyValuePair<UniversalRenderPipelineAsset, float> entry in shipped)
            {
                if (entry.Key != null)
                    entry.Key.renderScale = entry.Value;
            }
            shipped.Clear();
        }
    }
}
