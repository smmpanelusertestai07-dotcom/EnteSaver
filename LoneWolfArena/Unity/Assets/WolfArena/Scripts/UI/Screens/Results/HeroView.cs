using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WolfArena.Game;
using GodotVec = WolfArena.Game.World.GodotVec;
using GraphicsLevels = WolfArena.Game.World.GraphicsLevels;

namespace WolfArena.UI
{
    /// <summary>
    /// results_screen.gd _build_hero_view: the player's own character in a small 3D world of its own on page 1. The results
    /// screen only knows this interface (ResultsScreen.HeroFactory: ModelHeroView, the character model).
    /// </summary>
    public interface IHeroView : IDisposable
    {
        /// <summary>Shows the hero in `box` (transparent over the stage) wearing `bundle`: for a win its victory pose
        /// `victoryClip` (ResultsScreen.VictoryClip), else the calm lobby stand.</summary>
        void Show(VisualElement box, bool victory, string bundle, string victoryClip);
        /// <summary>UPDATE_WHEN_VISIBLE: the hero is filmed only while page 1 shows.</summary>
        void SetActive(bool on);
    }

    /// <summary>
    /// results_screen.gd _build_hero_view's world (sp-fixnow): the player's CharacterModel ("HeroModel": the profile's
    /// outfit, no weapon, turned PI - 0.15 to face the camera a little turned) on the glowing disc (unshaded, the side's
    /// colour at alpha 0.45), in its victory pose for a win (play_victory(clip)) or play_lobby() otherwise, lit by the warm
    /// key light and the blue and orange rim lights, filmed by the camera at fov 36 from (0, 1.0, 3.9) at (0, 0.92, 0) into
    /// a RenderTexture with a clear background, shown in the box. Godot's numbers, placed through GodotSpace / GodotVec as
    /// LobbyStage places its hero. Godot's SubViewport has a world of its own; here the stage stands far from the arena
    /// (HOME), its lights are spot and point lights whose range ends long before the arena (Godot's key is a
    /// DirectionalLight3D: a spot here, matched at the hero; the rims' OmniLight3D matched at the hero's middle), and the
    /// environment's ambient colour is the scene's (Unity has one per scene).
    /// Without the character's GLB the capsule stands in (CapsuleHeroView's body); without a graphics device nothing is
    /// made.
    /// </summary>
    public sealed class ModelHeroView : IHeroView
    {
        /// <summary>model.rotation.y = PI - 0.15 ("faces the camera, a little turned"), Godot's radians.</summary>
        public const float MODEL_YAW = Mathf.PI - 0.15f;
        /// <summary>The key light: energy 1.25, colour (1.0, 0.93, 0.84), from (2, 3, 3) toward (0, 1, 0).</summary>
        public const float KEY_ENERGY = 1.25f;
        public static readonly Color KEY_COLOR = new Color(1.0f, 0.93f, 0.84f);
        public static readonly Vector3 KEY_FROM = new Vector3(2f, 3f, 3f), KEY_AT = new Vector3(0f, 1f, 0f);
        /// <summary>The rims: OmniLight3D at energy 3, range 6.</summary>
        public static readonly Vector3 RIM_BLUE = new Vector3(-2.2f, 2.4f, -1.6f), RIM_ORANGE = new Vector3(2.4f, 2.2f, -1.6f);
        public static readonly Color RIM_BLUE_COLOR = new Color(0.3f, 0.72f, 1.0f), RIM_ORANGE_COLOR = new Color(1.0f, 0.55f, 0.25f);
        public const float RIM_ENERGY = 3f, RIM_RANGE = 6f;
        /// <summary>The disc's albedo alpha (Color(glow, 0.45), unshaded, alpha-blended).</summary>
        public const float DISC_ALPHA = 0.45f;

        GameObject root;
        RenderTexture target;
        Camera camera;

        public GameObject Root => root;
        public RenderTexture Target => target;
        /// <summary>The character (null when the capsule stands in or nothing was made).</summary>
        public CharacterModel Model { get; private set; }

        public void Show(VisualElement box, bool victory, string bundle, string victoryClip)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !Application.isPlaying) return;
            root = new GameObject("HeroView") { hideFlags = HideFlags.DontSave };
            root.transform.position = CapsuleHeroView.HOME;
            Color glow = victory ? UiKit.ACCENT : UiKit.BLUE;
            var glowAlpha = new Color(glow.r, glow.g, glow.b, DISC_ALPHA);
            GameObject disc = CapsuleHeroView.Part(root, PrimitiveType.Cylinder, "Disc", Vector3.zero,
                new Vector3(CapsuleHeroView.DISC_RADIUS * 2f, 0.01f, CapsuleHeroView.DISC_RADIUS * 2f), glowAlpha);
            var discLook = disc.GetComponent<Renderer>();
            discLook.SetPropertyBlock(null);
            discLook.sharedMaterial = Effects.Mat(glowAlpha, false);        // SHADING_MODE_UNSHADED, TRANSPARENCY_ALPHA
            discLook.shadowCastingMode = ShadowCastingMode.Off;
            var holder = new GameObject("HeroModel");
            holder.transform.SetParent(root.transform, false);
            holder.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(MODEL_YAW), 0f);
            Model = CharacterModel.Create(holder.transform, bundle ?? "default", false);
            if (Model != null)
            {
                if (victory)
                    Model.PlayVictory(string.IsNullOrEmpty(victoryClip) ? "victory_pose" : victoryClip);
                else
                    Model.PlayLobby();
            }
            else
                CapsuleHeroView.Part(root, PrimitiveType.Capsule, "HeroStandIn", new Vector3(0f, 0.9f, 0f),
                    new Vector3(0.55f, 0.9f, 0.55f), CapsuleHeroView.BodyColor(bundle));
            // the key (a DirectionalLight3D in Godot's own world): a spot from its place, matched at the hero
            Vector3 keyFrom = GodotVec.ToUnity(KEY_FROM), keyAt = GodotVec.ToUnity(KEY_AT);
            Light key = StageLight("KeyLight", keyFrom, LightType.Spot, KEY_COLOR, 12f);
            key.transform.localRotation = Quaternion.LookRotation(keyAt - keyFrom);
            key.spotAngle = 60f;
            key.innerSpotAngle = 40f;
            key.intensity = KEY_ENERGY * (keyAt - keyFrom).sqrMagnitude;
            Vector3 middle = new Vector3(0f, CapsuleHeroView.LOOK.y, 0f);
            foreach (var (at, color, name) in new[] { (RIM_BLUE, RIM_BLUE_COLOR, "RimBlue"), (RIM_ORANGE, RIM_ORANGE_COLOR, "RimOrange") })
            {
                Light rim = StageLight(name, GodotVec.ToUnity(at), LightType.Point, color, RIM_RANGE);
                // Godot's 1 / d as URP's 1 / d^2, the same at the hero's middle
                rim.intensity = RIM_ENERGY * Vector3.Distance(GodotVec.ToUnity(at), middle);
            }
            camera = CapsuleHeroView.Film(root, out target);
            box.style.backgroundImage = Background.FromRenderTexture(target);
            box.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        }

        Light StageLight(string name, Vector3 local, LightType type, Color color, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = local;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        public void SetActive(bool on)
        {
            if (camera != null) camera.enabled = on;
        }

        public void Dispose()
        {
            Model = null;
            CapsuleHeroView.Free(ref root, ref target);
        }
    }

    /// <summary>
    /// The stand-in without the character model: a capsule on a glowing disc in its own corner of the world, filmed
    /// into a RenderTexture (camera: fov 36 from Godot's (0, 1.0, 3.9) at (0, 0.92, 0), the disc 0.62 across in the side's
    /// colour, the capsule turned PI - 0.15 about y as Godot turns the model). Nothing is made without a graphics device.
    /// </summary>
    public sealed class CapsuleHeroView : IHeroView
    {
        public const float FOV = 36f;
        public static readonly Vector3 CAMERA = new Vector3(0f, 1.0f, 3.9f);
        public static readonly Vector3 LOOK = new Vector3(0f, 0.92f, 0f);
        public const float DISC_RADIUS = 0.62f;
        public static readonly Vector3 HOME = new Vector3(0f, 6000f, 0f);

        GameObject root;
        RenderTexture target;
        Camera camera;

        public GameObject Root => root;
        public RenderTexture Target => target;

        public void Show(VisualElement box, bool victory, string bundle, string victoryClip)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !Application.isPlaying) return;
            root = new GameObject("HeroView") { hideFlags = HideFlags.DontSave };
            root.transform.position = HOME;
            var glow = victory ? UiKit.ACCENT : UiKit.BLUE;
            Part(root, PrimitiveType.Cylinder, "Disc", new Vector3(0f, 0.01f, 0f), new Vector3(DISC_RADIUS * 2f, 0.01f, DISC_RADIUS * 2f), new Color(glow.r, glow.g, glow.b, 1f));
            var body = Part(root, PrimitiveType.Capsule, "HeroModel", new Vector3(0f, 0.9f, 0f), new Vector3(0.55f, 0.9f, 0.55f), BodyColor(bundle));
            body.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(ModelHeroView.MODEL_YAW), 0f);
            camera = Film(root, out target);
            box.style.backgroundImage = Background.FromRenderTexture(target);
            box.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        }

        public void SetActive(bool on)
        {
            if (camera != null) camera.enabled = on;
        }

        /// <summary>The stage's camera (fov FOV from Godot's CAMERA at LOOK, a clear background) filming into a 512 x 640
        /// target. Godot's camera stands on its +Z, the side a model turned PI faces: Unity's -Z (GodotVec).</summary>
        internal static Camera Film(GameObject root, out RenderTexture target)
        {
            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = GodotVec.ToUnity(CAMERA);
            camGo.transform.LookAt(root.transform.position + LOOK);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = FOV;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            target = new RenderTexture(512, 640, 24, RenderTextureFormat.ARGB32) { name = "HeroView" };
            cam.targetTexture = target;
            GraphicsLevels.DrawsAtItsOwnSize(cam);
            return cam;
        }

        internal static GameObject Part(GameObject root, PrimitiveType kind, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(kind);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            go.GetComponent<Renderer>().SetPropertyBlock(block);
            return go;
        }

        internal static Color BodyColor(string bundle)
        {
            switch (bundle)
            {
                case "desert": return new Color(0.78f, 0.62f, 0.38f);
                case "neon": return new Color(0.2f, 0.9f, 0.7f);
                case "royal": return new Color(0.55f, 0.3f, 0.8f);
                case "shadow": return new Color(0.25f, 0.25f, 0.3f);
                case "wolf": return new Color(0.6f, 0.62f, 0.66f);
                default: return new Color(0.85f, 0.45f, 0.15f);
            }
        }

        public void Dispose() => Free(ref root, ref target);

        /// <summary>The stage and its target go (Destroy in play, DestroyImmediate in the Editor's edit mode).</summary>
        internal static void Free(ref GameObject root, ref RenderTexture target)
        {
            if (root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(root);
                else UnityEngine.Object.DestroyImmediate(root);
                root = null;
            }
            if (target != null)
            {
                target.Release();
                if (Application.isPlaying) UnityEngine.Object.Destroy(target);
                else UnityEngine.Object.DestroyImmediate(target);
                target = null;
            }
        }
    }
}
