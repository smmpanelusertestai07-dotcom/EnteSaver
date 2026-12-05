// CONTRACT (core lane, pre-branch commit; ProjectSetup writes the same table into TagManager and the physics
// matrix): Assets/WolfArena/Scripts/Game/Layers.cs, assembly WolfArena.Game.
// Unity has one layer per GameObject for both physics and camera culling; Godot has separate collision
// layers (fighter.gd LAYER_WORLD 1, LAYER_BODY 2, LAYER_HITBOX 4, LAYER_SHIELD 8, grenade 16) and visual
// layers (map_builder.gd: 1 floor / minimap, LAYER_ROOF 2, LAYER_FX = CharacterModel.LAYER_ACTORS 4,
// LAYER_WALLS 16). Rule: every map COLLIDER is on World; a renderer goes on the layer of its Godot visual
// layer (World / Roof / Walls / Actors), with its collider on a child on World when the two differ.
// The spawn barriers' colliders are map colliders on World, as in Godot (map_builder.gd _body; barrier_bodies()
// lets a sight check skip them). Physics matrix (ProjectSetup): Body hits World, Body, Shield; Grenade hits
// World, Shield; Hitbox and Shield are hit only by queries; the camera pull-in mask (player.gd CAM_MASK) =
// World | Shield. Layers 14-19 are reserved for the world and arena lanes (ask core to name one).
namespace WolfArena.Game
{
    public static class Layers
    {
        public const int World = 6;     // map colliders; floor, containers, crates, wall caps (the minimap sees it)
        public const int Roof = 7;      // roof, ceiling, trusses, hanging lamps (renderers only)
        public const int Walls = 8;     // corrugated walls, columns, lintels (renderers; not lit by sun or fill)
        public const int Actors = 9;    // characters, weapons, effects, zone wall, barrier glow (not in the minimap)
        public const int Body = 10;     // a fighter's CharacterController (Godot LAYER_BODY)
        public const int Hitbox = 11;   // hit zones (Godot LAYER_HITBOX), trigger colliders for raycasts
        public const int Shield = 12;   // deployed shield walls (Godot LAYER_SHIELD)
        public const int Grenade = 13;  // thrown grenades (Godot layer 16)
        public const int MinimapMask = 1 << World;
        public const int CamMask = (1 << World) | (1 << Shield);              // player.gd CAM_MASK
        public const int BodyMask = (1 << World) | (1 << Body) | (1 << Shield);
        public const int GrenadeMask = (1 << World) | (1 << Shield);
        public const int HitscanMask = (1 << World) | (1 << Hitbox) | (1 << Shield);
    }
}
