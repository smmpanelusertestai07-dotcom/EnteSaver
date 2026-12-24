// looks lane: the lobby stage's light as Godot computes it (scripts/lobby.gd _build_stage; WorldStage.hlsl): when the
// world shaders use it, and what it needs beside the lights themselves. The shaders have it as a variant of their own
// (KEYWORD), on while a camera draws under the lobby's look: a match and the boot's warm-up never carry its cost.
// The same place turns on the short program of a match's graphics level (WorldShort.KEYWORDS): the shaders have all of these as one
// set, so one of them is on for a camera or none, and nobody else may touch them.
//  - the lamps' numbers that URP's lights have no place for: the key light's spot_attenuation 0.8, the face light's
//    light_specular 0.3 and spot_angle_attenuation 1.6 (Godot counts a lamp's light_specular twice, a sun's once);
//  - the sky as the stage's surfaces reflect it: a cube of 64 pixels and its three smaller sizes, each blurred for its
//    roughness as Godot's radiance map is (Editor/Import/StageSkyBake.cs writes it from the sky's own colours, SKY; 128
//    KB, loaded with the stage and kept: every lobby visit needs it).
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Game.World
{
    public static class StageLight
    {
        public const string KEYWORD = "_WORLD_STAGE";

        public const float KEY_ATTENUATION = 0.8f;
        public const float FACE_SPECULAR = 0.3f;
        public const float FACE_ANGLE_ATTENUATION = 1.6f;
        /// DirectionalLight3D's own light_specular (an omni's and a spot's is 0.5: LobbyLookRules.LIGHT_SPECULAR).
        public const float SUN_SPECULAR = 1f;

        /// The sky's reflection (Resources): the four sizes, largest first, six faces each (Unity's order), RGBA.
        public const string SKY = "Art/Sky/lobby_sky";
        public const int SKY_SIZE = 64;
        public const int SKY_SIZES = 4;

        /// WorldStage.hlsl _WorldStageShape and _WorldStageSky.
        public static readonly int ShapeId = Shader.PropertyToID("_WorldStageShape");
        public static readonly int SkyId = Shader.PropertyToID("_WorldStageSky");

        /// The key light's attenuation, the face light's highlight and the exponent of its cone, the sun's highlight.
        public static Vector4 Shape => new Vector4(KEY_ATTENUATION, 2f * FACE_SPECULAR, 1f / FACE_ANGLE_ATTENUATION, SUN_SPECULAR);

        // the stage's, then the levels'
        static readonly GlobalKeyword[] keywords = Array.ConvertAll(new[] { KEYWORD }.Concat(WorldShort.KEYWORDS).ToArray(), GlobalKeyword.Create);

        static Cubemap sky;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.beginCameraRendering += Begin;
        }

        static void Begin(ScriptableRenderContext context, Camera camera) => Follow(camera);

        /// Gives the world shaders the light `camera` draws with: the stage's while the lobby's look is the one that draws, in a map
        /// its graphics level's short program, the long way else (a scene without a map's look; WorldShort.On false; a level that has
        /// none; the results' hero, who stands under lamps of his own: GraphicsLevels.HasLampsOfItsOwn). The boot's warm-up makes the
        /// programs of the first match: it has the level this phone draws for the settings' (ThisPhone.Draws), for the look's own is
        /// HIGH until a match sets one (GlowPass.Wanted does the same), and never the stage's light, though the lobby may open before
        /// it is done.
        public static void Follow(Camera camera = null)
        {
            bool boot = camera != null && GlowPass.WarmsTheBoot(camera);
            int on = -1;
            if (!boot && MapLook.LobbyDraws)
                on = 0;
            else if (MapLook.IsOn && !GraphicsLevels.HasLampsOfItsOwn(camera))
            {
                int level = boot ? ThisPhone.Draws(ArenaLookRules.Level(GV.Int(Arena.Setting("graphics")))) : MapLook.Level;
                if (WorldShort.Draws(level))
                    on = 1 + level;
            }
            for (int i = 0; i < keywords.Length; i++)
                Shader.SetKeyword(keywords[i], i == on);
        }

        /// The values of the shaders' globals (LobbyLook.Write).
        internal static void Write()
        {
            Shader.SetGlobalVector(ShapeId, Shape);
            Shader.SetGlobalTexture(SkyId, Sky());
        }

        /// The bytes of the file: six faces of each size, four bytes a pixel.
        public static int SkyBytes
        {
            get
            {
                int n = 0;
                for (int i = 0; i < SKY_SIZES; i++)
                    n += 6 * 4 * (SKY_SIZE >> i) * (SKY_SIZE >> i);
                return n;
            }
        }

        /// The sky's reflection. A file that is missing or not of its size says so once, and the sky reflects black.
        public static Texture Sky()
        {
            if (sky != null)
                return sky;
            var file = Resources.Load<TextAsset>(SKY);
            byte[] bytes = file != null ? file.bytes : null;
            bool ok = bytes != null && bytes.Length == SkyBytes;
            if (!ok)
                Debug.LogError("StageLight: no " + SKY + " of " + SkyBytes + " bytes: the lobby's surfaces reflect no sky");
            // (UNorm, not SRGB: Godot blends the stored values and makes the result linear, and so does the shader)
            sky = new Cubemap(ok ? SKY_SIZE : 1, GraphicsFormat.R8G8B8A8_UNorm, ok ? TextureCreationFlags.MipChain : TextureCreationFlags.None,
                ok ? SKY_SIZES : 1)
            {
                name = "StageSky", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            if (!ok)
                bytes = new byte[6 * 4];
            int at = 0;
            for (int i = 0; i < sky.mipmapCount; i++)
                for (int face = 0; face < 6; face++)
                {
                    sky.SetPixelData(bytes, i, (CubemapFace)face, at);
                    at += 4 * (sky.width >> i) * (sky.width >> i);
                }
            sky.Apply(false, true);
            if (file != null)
                Resources.UnloadAsset(file);
            return sky;
        }
    }
}
