using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// results_screen.gd _build_hero_view: the player's own character in a small 3D world of its own on page 1. The results
    /// screen only knows this interface; the chars lane's character model comes in its place (ResultsScreen.HeroFactory).
    /// </summary>
    public interface IHeroView : IDisposable
    {
        /// <summary>Shows the hero in `box` (transparent over the stage): the victory pose for a win, else the calm stand.</summary>
        void Show(VisualElement box, bool victory, string bundle);
        /// <summary>UPDATE_WHEN_VISIBLE: the hero is filmed only while page 1 shows.</summary>
        void SetActive(bool on);
    }

    /// <summary>
    /// The stand-in until the character model lands: a capsule on a glowing disc in its own corner of the world, filmed
    /// into a RenderTexture (camera: fov 36 from (0, 1.0, 3.9) at (0, 0.92, 0), the disc 0.62 across in the side's colour,
    /// the capsule turned PI - 0.15 about y as Godot turns the model). Nothing is made without a graphics device.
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

        public void Show(VisualElement box, bool victory, string bundle)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !Application.isPlaying) return;
            root = new GameObject("HeroView") { hideFlags = HideFlags.DontSave };
            root.transform.position = HOME;
            var glow = victory ? UiKit.ACCENT : UiKit.BLUE;
            Part(PrimitiveType.Cylinder, "Disc", new Vector3(0f, 0.01f, 0f), new Vector3(DISC_RADIUS * 2f, 0.01f, DISC_RADIUS * 2f), new Color(glow.r, glow.g, glow.b, 1f));
            var body = Part(PrimitiveType.Capsule, "HeroModel", new Vector3(0f, 0.9f, 0f), new Vector3(0.55f, 0.9f, 0.55f), BodyColor(bundle));
            body.transform.rotation = Quaternion.Euler(0f, (Mathf.PI - 0.15f) * Mathf.Rad2Deg, 0f);
            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = CAMERA;
            camGo.transform.LookAt(HOME + LOOK);
            var cam = camGo.AddComponent<Camera>();
            camera = cam;
            cam.fieldOfView = FOV;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            target = new RenderTexture(512, 640, 24, RenderTextureFormat.ARGB32) { name = "HeroView" };
            cam.targetTexture = target;
            box.style.backgroundImage = Background.FromRenderTexture(target);
            box.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        }

        public void SetActive(bool on)
        {
            if (camera != null) camera.enabled = on;
        }

        GameObject Part(PrimitiveType kind, string name, Vector3 pos, Vector3 scale, Color color)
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

        static Color BodyColor(string bundle)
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

        public void Dispose()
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
