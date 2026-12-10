using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// ui.gd blur_shade's "BlurShade" (graphics above LOW): the screen under it, blurred and darkened to `Keep` of
    /// its brightness, opaque. Godot reads the live screen in a canvas shader (9 taps of mip level 2.5, 7 px
    /// apart). UI Toolkit draws a panel in one go and has no screen-reading shader, so the shade takes the screen
    /// once, when it appears: for that one frame it and the elements after it in its parent (the popup it is
    /// for) are hidden, the frame is captured at its end (ScreenCapture), halved three times (bilinear: an eighth
    /// of the screen's pixels, about the blur of Godot's mip 2.5 and its taps) and drawn under them from then on,
    /// tinted by Keep. Until then, and wherever the screen cannot be taken (the Editor's EditMode, no GPU, a lost
    /// texture after the app was paused), it is the darkening without the blur: black at 1 - Keep alpha. It takes
    /// every touch on it (mouse_filter STOP).
    /// </summary>
    public sealed class UiBlurShade : VisualElement
    {
        RenderTexture blurred;
        readonly List<(VisualElement element, StyleEnum<Visibility> was)> hidden = new List<(VisualElement, StyleEnum<Visibility>)>();
        bool capturing;

        public UiBlurShade(float keep)
        {
            name = "BlurShade";
            Keep = keep;
            generateVisualContent += Paint;
            RegisterCallback<AttachToPanelEvent>(_ => StartCapture());
            RegisterCallback<DetachFromPanelEvent>(_ => DropCapture());
        }

        /// <summary>The shader's `keep`: how much of the screen's brightness is left (clampf(1 - dim * 0.7, 0.2, 0.8)).</summary>
        public float Keep { get; }

        /// <summary>ColorRect.color (white: the shaded screen as it is).</summary>
        public Color Color { get; set; } = Color.white;

        /// <summary>The blurred screen once taken (null before, or where it cannot be taken).</summary>
        public RenderTexture Blurred => blurred;

        /// <summary>What the shade shows without the blurred screen: the darkening alone.</summary>
        public Color FallbackColor => new Color(0f, 0f, 0f, 1f - Keep);

        static bool CanCapture => Application.isPlaying && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        void StartCapture()
        {
            if (!CanCapture || capturing || blurred != null) return;
            capturing = true;
            HideFromCapture();
            // the popup is usually added after the shade: hide what was added by the time the panel updates too
            schedule.Execute(HideFromCapture);
            UiScreenGrab.Request(this);
        }

        /// <summary>The shade and the elements after it in its parent leave the captured frame.</summary>
        void HideFromCapture()
        {
            if (!capturing) return;
            Hide(this);
            var parent = hierarchy.parent;
            if (parent == null) return;
            int at = parent.hierarchy.IndexOf(this);
            for (int i = at + 1; i < parent.hierarchy.childCount; i++) Hide(parent.hierarchy[i]);
        }

        void Hide(VisualElement e)
        {
            foreach (var h in hidden) if (h.element == e) return;
            hidden.Add((e, e.style.visibility));
            e.style.visibility = Visibility.Hidden;
        }

        void ShowAgain()
        {
            foreach (var h in hidden) h.element.style.visibility = h.was;
            hidden.Clear();
        }

        /// <summary>UiScreenGrab's answer: the blurred frame (null when it could not be taken).</summary>
        internal void CaptureDone(RenderTexture texture)
        {
            capturing = false;
            ShowAgain();
            if (panel == null)
            {
                if (texture != null) RenderTexture.ReleaseTemporary(texture);
                return;
            }
            blurred = texture;
            MarkDirtyRepaint();
        }

        void DropCapture()
        {
            if (capturing)
            {
                capturing = false;
                ShowAgain();
            }
            if (blurred != null) RenderTexture.ReleaseTemporary(blurred);
            blurred = null;
        }

        void Paint(MeshGenerationContext mgc)
        {
            var size = layout.size;
            if (!(size.x > 0f) || !(size.y > 0f) || panel == null) return;
            var rect = new Rect(Vector2.zero, size);
            if (blurred != null && blurred.IsCreated())
            {
                // the part of the screen under the shade (panel pixels to 0..1, v up)
                var screen = panel.visualTree.layout.size;
                var wb = worldBound;
                if (screen.x > 0f && screen.y > 0f)
                {
                    var part = Rect.MinMaxRect(wb.xMin / screen.x, 1f - wb.yMax / screen.y, wb.xMax / screen.x, 1f - wb.yMin / screen.y);
                    // a frame copied from a screen whose rows start at the top lies upside down in the texture
                    if (SystemInfo.graphicsUVStartsAtTop) part = new Rect(part.x, 1f - part.y, part.width, -part.height);
                    var tint = new Color(Keep * Color.r, Keep * Color.g, Keep * Color.b, Color.a);
                    UiMesh.PaintTexture(mgc, blurred, rect, tint, part);
                    return;
                }
            }
            var mesh = fallbackMesh;
            mesh.AddVertex(rect.position, FallbackColor);
            mesh.AddVertex(new Vector2(rect.xMax, rect.yMin), FallbackColor);
            mesh.AddVertex(rect.max, FallbackColor);
            mesh.AddVertex(new Vector2(rect.xMin, rect.yMax), FallbackColor);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
            mesh.Paint(mgc);
        }

        static readonly UiMesh fallbackMesh = new UiMesh();
    }

    /// <summary>Takes the screen at the end of a frame for UiBlurShade (a coroutine on a hidden object that lives
    /// as long as the app).</summary>
    sealed class UiScreenGrab : MonoBehaviour
    {
        static UiScreenGrab instance;

        /// <summary>How many times the frame is halved: an eighth of the screen's size.</summary>
        public const int HALVINGS = 3;

        public static void Request(UiBlurShade shade)
        {
            if (instance == null)
            {
                var go = new GameObject("UiScreenGrab") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(go);
                instance = go.AddComponent<UiScreenGrab>();
            }
            instance.StartCoroutine(instance.Grab(shade));
        }

        IEnumerator Grab(UiBlurShade shade)
        {
            yield return new WaitForEndOfFrame();
            RenderTexture result = null;
            int w = Screen.width, h = Screen.height;
            if (shade.panel != null && w > 0 && h > 0)
            {
                var src = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                ScreenCapture.CaptureScreenshotIntoRenderTexture(src);
                for (int i = 0; i < HALVINGS; i++)
                {
                    w = Mathf.Max(1, w / 2);
                    h = Mathf.Max(1, h / 2);
                    var dst = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                    dst.filterMode = FilterMode.Bilinear;
                    dst.wrapMode = TextureWrapMode.Clamp;
                    Graphics.Blit(src, dst);
                    RenderTexture.ReleaseTemporary(src);
                    src = dst;
                }
                result = src;
            }
            shade.CaptureDone(result);
        }
    }
}
