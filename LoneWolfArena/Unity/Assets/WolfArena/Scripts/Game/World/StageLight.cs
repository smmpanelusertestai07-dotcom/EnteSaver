// looks lane: the lobby stage's light as Godot computes it (scripts/lobby.gd _build_stage; WorldStage.hlsl): when the
// world shaders use it, and what it needs beside the lights themselves. The shaders have it as a variant of their own
// (KEYWORD), on while a camera draws under the lobby's look: a match and the boot's warm-up never carry its cost.
//  - the lamps' numbers that URP's lights have no place for: the key light's spot_attenuation 0.8, the face light's
//    light_specular 0.3 and spot_angle_attenuation 1.6 (Godot counts a lamp's light_specular twice, a sun's once);
//  - the sky as the stage's surfaces reflect it: a cube of 64 pixels and its three smaller sizes, each blurred for its
//    roughness as Godot's radiance map is (Editor/Import/StageSkyBake.cs writes it from the sky's own colours, SKY; 128
//    KB, loaded with the stage and kept: every lobby visit needs it).
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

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

        static readonly GlobalKeyword keyword = GlobalKeyword.Create(KEYWORD);

        static Cubemap sky;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.beginCameraRendering += Begin;
        }

        static void Begin(ScriptableRenderContext context, Camera camera) => Follow(camera);

        /// Gives the world shaders the stage's light while the lobby's look is the one that draws, and URP's else. The boot's
        /// warm-up has URP's also when the lobby opens before it has finished: it makes the programs of a match.
        public static void Follow(Camera camera = null) =>
            Shader.SetKeyword(keyword, MapLook.LobbyDraws && !(camera != null && GlowPass.WarmsTheBoot(camera)));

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
