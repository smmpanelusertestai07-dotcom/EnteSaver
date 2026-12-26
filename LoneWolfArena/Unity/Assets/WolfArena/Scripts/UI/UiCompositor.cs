using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.UIElements;
using WolfArena.Game.World;

namespace WolfArena.UI
{
    /// <summary>
    /// The UI blended as Godot blends it. The Godot game's 2D (gl_compatibility, no hdr_2d) mixes colours as their
    /// sRGB numbers: a box of alpha 0.5 over white comes out halfway in those numbers. This project is Linear, and UI
    /// Toolkit drawing to the screen turns every vertex colour into linear light and mixes there, so each see-through
    /// box, shade, gradient and soft edge came out lighter (the dark button's 0.88 over white: Godot 46, here 99).
    /// So the panel draws into a texture of its own (UNorm: the numbers as they are) with forceGammaRendering (UI
    /// Toolkit then keeps colours and textures as their sRGB numbers, and a UNorm target mixes them as Godot does;
    /// Unity applies the flag only to a panel with a targetTexture), and that texture is laid over the camera's
    /// picture by a uGUI overlay under core's debug overlay (UiComposite.shader: each colour back to linear light by
    /// the sRGB curve, premultiplied). Where the UI covers the screen the result is Godot's number; where it
    /// lets the 3D world through, the mix with the world is still made in linear light (making that one exact too
    /// would need the camera's picture in sRGB numbers under the UI). Only with a graphics device in a player or Play
    /// mode; elsewhere (the Editor's tests, -nographics) the panel draws to the screen as before.
    /// </summary>
    public sealed class UiCompositor : MonoBehaviour
    {
        /// <summary>The composite shader, a Resources name (Scripts/UI/Resources/UiComposite.shader).</summary>
        public const string SHADER = "UiComposite";

        /// <summary>The composite's keyword for the sRGB curve itself in place of the fraction that stands for it.</summary>
        public const string EXACT_CURVE = "EXACT_CURVE";

        /// <summary>The overlay's sorting order: over every other canvas, under core's DebugOverlay (short.MaxValue).</summary>
        public const int SORTING_ORDER = short.MaxValue - 1;

        /// <summary>The compositor of the app's panel (null until a scene makes its UI, or where it is off).</summary>
        public static UiCompositor Current { get; private set; }

        PanelSettings panel;
        RawImage image;
        Material material;

        /// <summary>The panel's texture (the screen's size).</summary>
        public RenderTexture Target { get; private set; }

        /// <summary>The uGUI overlay that shows Target.</summary>
        public Canvas Canvas { get; private set; }

        /// <summary>Whether the UI is composited here: a player or Play mode with a graphics device.</summary>
        public static bool IsOn => Application.isPlaying && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>UiRoot.Create's call: the app's panel composited where IsOn (once; the compositor outlives the
        /// scenes, as the panel does). Nothing where the shader is missing or the texture cannot be made: the panel
        /// then draws to the screen as before.</summary>
        public static void Ensure(PanelSettings ps)
        {
            if (!IsOn || (Current != null && Current.panel == ps)) return;
            Attach(ps, Screen.width, Screen.height);
        }

        /// <summary>Composites `ps` for a screen of w x h: its texture, the overlay showing it. Null (and `ps` left as
        /// it is) when the shader is missing or the texture cannot be made.</summary>
        public static UiCompositor Attach(PanelSettings ps, int w, int h)
        {
            var shader = Resources.Load<Shader>(SHADER);
            if (shader == null)
            {
                Debug.LogError("WolfArena: no " + SHADER + " shader in Resources: the UI draws to the screen (blended in linear light)");
                return null;
            }
            var go = new GameObject("UiCompositor");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            var c = go.AddComponent<UiCompositor>();
            c.panel = ps;
            c.material = new Material(shader) { name = "UiComposite (code)", hideFlags = HideFlags.DontSave };
            if (!WorldShort.On)
                c.material.EnableKeyword(EXACT_CURVE);
            c.Canvas = go.AddComponent<Canvas>();
            c.Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            c.Canvas.sortingOrder = SORTING_ORDER;
            var child = new GameObject("Panel", typeof(RectTransform));
            child.transform.SetParent(go.transform, false);
            var rect = (RectTransform)child.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            c.image = child.AddComponent<RawImage>();
            c.image.raycastTarget = false;
            c.image.material = c.material;
            if (!c.Fit(w, h))
            {
                c.Detach();
                return null;
            }
            Current = c;
            return c;
        }

        /// <summary>The panel's texture for a screen of w x h: UNorm colour (no sRGB step: the numbers UI Toolkit
        /// writes are the ones it mixes) with a depth-stencil buffer (UI Toolkit's masks), one texel per screen
        /// pixel (point filtering: the overlay maps them one to one). The depth-stencil buffer lives only while the panel is
        /// drawn into the texture (cleared before, read by nobody after: memoryless), so a phone's GPU that draws in tiles
        /// neither writes it to memory nor keeps room for it there. Null when it cannot be made.</summary>
        public static RenderTexture MakeTarget(int w, int h)
        {
            var desc = new RenderTextureDescriptor(w, h, GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormatUtility.GetDepthStencilFormat(24, 8))
            {
                useMipMap = false,
                autoGenerateMips = false,
                msaaSamples = 1,
                memoryless = WorldShort.On ? RenderTextureMemoryless.Depth : RenderTextureMemoryless.None,
            };
            var rt = new RenderTexture(desc) { name = "UI panel", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            if (!rt.Create())
            {
                DestroyImmediate(rt);
                return null;
            }
            return rt;
        }

        /// <summary>`ps` drawing into `rt` with sRGB numbers, as Godot blends: forceGammaRendering, and the texture
        /// cleared to transparent (colour, depth and stencil) before each frame's UI.</summary>
        public static void Configure(PanelSettings ps, RenderTexture rt)
        {
            ps.forceGammaRendering = true;
            ps.clearColor = true;
            ps.colorClearValue = new Color(0f, 0f, 0f, 0f);
            ps.clearDepthStencil = true;
            ps.targetTexture = rt;
        }

        /// <summary>A texture of w x h for the panel (a new one when the screen's size changed or it was lost); false
        /// when it cannot be made (the panel then draws to the screen).</summary>
        public bool Fit(int w, int h)
        {
            if (Target != null && Target.width == w && Target.height == h && Target.IsCreated()) return true;
            var rt = w > 0 && h > 0 ? MakeTarget(w, h) : null;
            if (rt == null)
            {
                Debug.LogError("WolfArena: the UI's " + w + " x " + h + " texture could not be made: the UI draws to the screen");
                Release();
                return false;
            }
            Configure(panel, rt);
            image.texture = rt;
            var old = Target;
            Target = rt;
            if (old != null)
            {
                old.Release();
                DestroyImmediate(old);
            }
            return true;
        }

        /// <summary>A new texture when the screen's size changed or the texture was lost (once one could not be made,
        /// the panel stays on the screen).</summary>
        void LateUpdate()
        {
            if (panel != null && Target != null && (Target.width != Screen.width || Target.height != Screen.height || !Target.IsCreated()))
                Fit(Screen.width, Screen.height);
        }

        /// <summary>The panel back on the screen, the texture freed.</summary>
        void Release()
        {
            if (panel != null && panel.targetTexture == Target)
            {
                panel.targetTexture = null;
                panel.forceGammaRendering = false;
                panel.clearColor = false;
            }
            if (image != null) image.texture = null;
            if (Target != null)
            {
                Target.Release();
                DestroyImmediate(Target);
                Target = null;
            }
        }

        /// <summary>The panel back on the screen, the compositor gone (also what its OnDestroy does in a player,
        /// where a scene change never destroys it: it is DontDestroyOnLoad).</summary>
        public void Detach()
        {
            Forget();
            DestroyImmediate(gameObject);
        }

        void OnDestroy() => Forget();

        void Forget()
        {
            Release();
            if (material != null)
            {
                DestroyImmediate(material);
                material = null;
            }
            if (Current == this) Current = null;
        }

        /// <summary>UiComposite.shader's sum for one texel of the panel's texture (premultiplied, sRGB numbers): the
        /// premultiplied linear colour it puts over the screen (blend One, OneMinusSrcAlpha).</summary>
        public static Color Composite(Color texel)
        {
            if (texel.a <= 0f) return new Color(0f, 0f, 0f, 0f);
            float a = texel.a;
            return new Color(ToLinear(Mathf.Clamp01(texel.r / a)) * a, ToLinear(Mathf.Clamp01(texel.g / a)) * a,
                ToLinear(Mathf.Clamp01(texel.b / a)) * a, a);
        }

        static float ToLinear(float c) => WorldShort.On ? WorldShort.Linear(c) : SrgbToLinear(c);

        /// <summary>The sRGB curve (IEC 61966-2-1), number to linear light: the shader's with EXACT_CURVE.</summary>
        public static float SrgbToLinear(float c) => c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);

        /// <summary>The screen's step back, linear light to the sRGB number (what an sRGB framebuffer stores).</summary>
        public static float LinearToSrgb(float c) => c <= 0.0031308f ? c * 12.92f : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f;
    }
}
