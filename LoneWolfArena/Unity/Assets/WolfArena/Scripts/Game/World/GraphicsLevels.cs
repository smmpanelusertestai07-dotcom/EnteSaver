// World lane (lanes/world.txt STEP 3): the graphics levels' 3D render scale, what Godot keeps in the root viewport's
// scaling_3d_scale. PerfGovernor writes it (Scripts/Game/World/PerfGovernor.cs); the levels' own values (arena.gd
// apply_graphics, lobby.gd _apply_quality) join here with the levels themselves.
namespace WolfArena.Game.World
{
    /// The graphics levels (settings.graphics: LOW 0, MEDIUM 1, HIGH 2, EXTREME 3) as the 3D view draws them.
    public static class GraphicsLevels
    {
        /// The 3D view's render scale: Godot's root viewport scaling_3d_scale (1.0, project.godot's), the 3D picture
        /// rendered that much smaller and upscaled bilinear while the HUD, 2D, keeps the screen's full resolution. A
        /// scene sets its level's own scale (arena.gd apply_graphics: LOW 0.7, MEDIUM 0.85, HIGH and EXTREME 1.0;
        /// lobby.gd _apply_quality: LOW 0.85, else 1.0) and hands it to PerfGovernor.Attach, whose dynamic resolution
        /// lowers it on a slow phone (PerfGovernor.Process). URP's own render scale follows it once the Game assembly
        /// references URP; until then this is the scale the port's scenes and tests read.
        public static float Scale3D { get; set; } = 1f;
    }
}
