using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.UIElements;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// UiCompositor: the panel drawn into a texture with its colours as sRGB numbers (forceGammaRendering in a UNorm
    /// texture: UI Toolkit then mixes them as Godot's 2D does), laid over the camera by UiComposite.shader. The
    /// Editor's tests have no graphics device, so these check the set-up and the composite's sums; the pixels
    /// themselves want a phone (a Godot / Unity screenshot pair of LOADING and of a popup over the lobby).
    /// </summary>
    public sealed class UiCompositorTests
    {
        PanelSettings ps;
        UiCompositor compositor;

        [SetUp]
        public void MakeAPanel()
        {
            ps = UiRoot.MakePanelSettings();   // the app's panel's settings, not the shared one
        }

        [TearDown]
        public void DropIt()
        {
            WorldShort.On = true;
            if (compositor != null) compositor.Detach();
            Object.DestroyImmediate(ps);
        }

        [Test]
        public void ThePanelDrawsIntoAUNormTextureWithSrgbNumbers()
        {
            compositor = UiCompositor.Attach(ps, 1600, 720);
            Assert.That(compositor, Is.Not.Null, "the shader is in Resources and the texture is made");
            var rt = compositor.Target;
            Assert.That(ps.targetTexture, Is.SameAs(rt), "the panel draws into the texture");
            Assert.That(ps.forceGammaRendering, Is.True, "UI Toolkit keeps colours and textures as their sRGB numbers");
            Assert.That(rt.graphicsFormat, Is.EqualTo(GraphicsFormat.R8G8B8A8_UNorm), "no sRGB step: the texture mixes the numbers, as Godot");
            Assert.That(rt.sRGB, Is.False);
            Assert.That(GraphicsFormatUtility.IsStencilFormat(rt.depthStencilFormat), Is.True, "a stencil for UI Toolkit's masks");
            Assert.That(rt.width, Is.EqualTo(1600));
            Assert.That(rt.height, Is.EqualTo(720));
            Assert.That(rt.useMipMap, Is.False);
            Assert.That(rt.filterMode, Is.EqualTo(FilterMode.Point), "one texel per screen pixel");
            Assert.That(ps.clearColor, Is.True, "cleared before each frame's UI");
            Assert.That(ps.colorClearValue, Is.EqualTo(new Color(0f, 0f, 0f, 0f)), "to transparent: the camera shows where the UI is not");
            Assert.That(ps.clearDepthStencil, Is.True);
            Assert.That(rt.descriptor.memoryless, Is.EqualTo(RenderTextureMemoryless.Depth),
                "the masks' buffer is cleared before each frame and read by nobody after it: a phone need not keep it");
            // the canvas is Godot's still (the texture is the screen's size, so the panel's screen is the same)
            Assert.That(ps.scaleMode, Is.EqualTo(PanelScaleMode.ScaleWithScreenSize));
            Assert.That(ps.referenceResolution, Is.EqualTo(new Vector2Int(UiRoot.VIEWPORT_WIDTH, UiRoot.VIEWPORT_HEIGHT)));
            Assert.That(ps.screenMatchMode, Is.EqualTo(PanelScreenMatchMode.Expand));
            Assert.That(UiCompositor.Current, Is.SameAs(compositor));
        }

        [Test]
        public void AnOverlayUnderTheDebugOverlayShowsTheTexture()
        {
            compositor = UiCompositor.Attach(ps, 1280, 720);
            Assert.That(compositor.Canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(compositor.Canvas.sortingOrder, Is.LessThan((int)short.MaxValue), "under core's DebugOverlay (short.MaxValue)");
            Assert.That(compositor.Canvas.sortingOrder, Is.GreaterThan(0), "over the boot splash's canvas");
            var image = compositor.GetComponentInChildren<UnityEngine.UI.RawImage>();
            Assert.That(image, Is.Not.Null);
            Assert.That(image.texture, Is.SameAs(compositor.Target));
            Assert.That(image.raycastTarget, Is.False, "a tap goes to UI Toolkit's panel, not to uGUI");
            Assert.That(image.material.shader.name, Is.EqualTo("WolfArena/UI Composite"));
            var r = image.rectTransform;
            Assert.That(r.anchorMin, Is.EqualTo(Vector2.zero), "the whole screen");
            Assert.That(r.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(r.offsetMin, Is.EqualTo(Vector2.zero));
            Assert.That(r.offsetMax, Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void ANewScreenSizeGetsANewTexture()
        {
            compositor = UiCompositor.Attach(ps, 1280, 720);
            var first = compositor.Target;
            Assert.That(compositor.Fit(1280, 720), Is.True);
            Assert.That(compositor.Target, Is.SameAs(first), "the same size: the same texture");
            Assert.That(compositor.Fit(2400, 1080), Is.True);
            var second = compositor.Target;
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(second.width, Is.EqualTo(2400));
            Assert.That(second.height, Is.EqualTo(1080));
            Assert.That(ps.targetTexture, Is.SameAs(second));
            Assert.That(compositor.GetComponentInChildren<UnityEngine.UI.RawImage>().texture, Is.SameAs(second));
            Assert.That(first == null, Is.True, "the old texture is freed");
        }

        [Test]
        public void WithoutTheCompositorThePanelDrawsToTheScreen()
        {
            compositor = UiCompositor.Attach(ps, 1280, 720);
            var rt = compositor.Target;
            var go = compositor.gameObject;
            compositor.Detach();
            compositor = null;
            Assert.That(go == null, Is.True, "the overlay is gone");
            Assert.That(ps.targetTexture, Is.Null);
            Assert.That(ps.forceGammaRendering, Is.False);
            Assert.That(ps.clearColor, Is.False, "drawn over the scene's camera, as before");
            Assert.That(rt == null, Is.True, "the texture is freed");
            Assert.That(UiCompositor.Current, Is.Null);
        }

        [Test]
        public void TheEditorsTestsDrawTheAppsPanelToTheScreen()
        {
            Assert.That(UiCompositor.IsOn, Is.False, "not playing, no graphics device: no compositing here");
            var host = new GameObject("SceneEntry");
            var fonts = new UiFonts();
            try
            {
                UiRoot.Create(host.transform, fonts);
                Assert.That(UiRoot.Settings.targetTexture, Is.Null, "UiRoot.Create's Ensure leaves the panel on the screen");
                Assert.That(UiCompositor.Current, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(host);
                fonts.Dispose();
            }
        }

        static int Byte(float srgb) => Mathf.RoundToInt(srgb * 255f);

        /// A colour as the panel's texture keeps it (R8G8B8A8_UNorm).
        static Color Stored(Color c) => new Color(Byte(c.r) / 255f, Byte(c.g) / 255f, Byte(c.b) / 255f, Byte(c.a) / 255f);

        /// The one switch back to the way it was (WorldShort.On): the sRGB curve itself, and a depth buffer that is kept.
        [Test]
        public void TheLongWayTakesTheExactCurve([Values] bool shortWay)
        {
            WorldShort.On = shortWay;
            compositor = UiCompositor.Attach(ps, 1280, 720);
            Material m = compositor.GetComponentInChildren<UnityEngine.UI.RawImage>().material;
            Assert.That(m.IsKeywordEnabled(UiCompositor.EXACT_CURVE), Is.EqualTo(!shortWay));
            Assert.That(m.shader.keywordSpace.FindKeyword(UiCompositor.EXACT_CURVE).isValid, Is.True, "the shader has both");
            Assert.That(compositor.Target.descriptor.memoryless, Is.EqualTo(shortWay ? RenderTextureMemoryless.Depth : RenderTextureMemoryless.None));
        }

        [Test]
        public void TheCompositeGivesGodotsNumbers([Values] bool shortWay)
        {
            WorldShort.On = shortWay;
            // ui.gd button("dark")'s base over a white panel: Godot mixes the sRGB numbers, (46, 44, 47)
            var dark = new Color(0.067f, 0.059f, 0.071f, 0.88f);
            // in the panel's texture: UI Toolkit's blend in sRGB numbers over the opaque white (premultiplied, alpha 1), which the
            // texture keeps as whole numbers of 255
            var texel = Stored(new Color(dark.r * dark.a + (1f - dark.a), dark.g * dark.a + (1f - dark.a), dark.b * dark.a + (1f - dark.a), 1f));
            var screen = UiCompositor.Composite(texel);
            Assert.That(screen.a, Is.EqualTo(1f));
            Assert.That(Byte(UiCompositor.LinearToSrgb(screen.r)), Is.EqualTo(46), "the screen stores Godot's number");
            Assert.That(Byte(UiCompositor.LinearToSrgb(screen.g)), Is.EqualTo(44));
            Assert.That(Byte(UiCompositor.LinearToSrgb(screen.b)), Is.EqualTo(47));
            // what UI Toolkit gave on the screen (mixed in linear light): 99
            float linear = UiCompositor.SrgbToLinear(dark.r) * dark.a + (1f - dark.a);
            Assert.That(Byte(UiCompositor.LinearToSrgb(linear)), Is.EqualTo(99), "the review's number for the old way");
            // a texel the UI leaves bare adds nothing (the camera shows); a half-covered one, premultiplied linear
            Assert.That(UiCompositor.Composite(new Color(0f, 0f, 0f, 0f)), Is.EqualTo(new Color(0f, 0f, 0f, 0f)));
            var half = UiCompositor.Composite(new Color(0.5f * 0.5f, 0f, 0f, 0.5f));
            Assert.That(half.r, Is.EqualTo((shortWay ? WorldShort.Linear(0.5f) : UiCompositor.SrgbToLinear(0.5f)) * 0.5f).Within(1e-6f));
            Assert.That(half.a, Is.EqualTo(0.5f));
            // every 8-bit number the UI covers fully comes back the same off the screen
            for (int n = 0; n < 256; n++)
            {
                var c = UiCompositor.Composite(new Color(n / 255f, n / 255f, n / 255f, 1f));
                Assert.That(Byte(UiCompositor.LinearToSrgb(c.r)), Is.EqualTo(n), "the number " + n);
            }
        }

        [Test]
        public void TheShaderMakesTheSumsTested()
        {
            var shader = Resources.Load<Shader>(UiCompositor.SHADER);
            Assert.That(shader, Is.Not.Null, "Scripts/UI/Resources/UiComposite.shader ships (a Resources folder)");
            Assert.That(shader.name, Is.EqualTo("WolfArena/UI Composite"));
            Assert.That(UnityEditor.ShaderUtil.ShaderHasError(shader), Is.False, "it compiles");
            string src = File.ReadAllText("Assets/WolfArena/Scripts/UI/Resources/UiComposite.shader");
            StringAssert.Contains("Blend One OneMinusSrcAlpha", src, "premultiplied over the camera's picture");
            StringAssert.Contains("saturate(texel.rgb / texel.a)", src, "the colour un-premultiplied before the curve");
            StringAssert.Contains("WorldShortLinear(straight) * texel.a, texel.a", src, "and premultiplied again");
            StringAssert.Contains("SrgbToLinear(straight) * texel.a, texel.a", src, "the long way too");
            foreach (var n in new[] { "c / 12.92", "pow((c + 0.055) / 1.055, 2.4)", "step(c, 0.04045)" })
                StringAssert.Contains(n, src, "the exact sRGB curve, as UiCompositor.SrgbToLinear");
        }

        [Test]
        public void TheShaderCompilesForThePhone()
        {
            // the Editor's compilers for Android's graphics APIs (no device needed): its vertex and fragment stages
            var shader = Resources.Load<Shader>(UiCompositor.SHADER);
            var pass = UnityEditor.ShaderUtil.GetShaderData(shader).GetSubshader(0).GetPass(0);
            foreach (var platform in new[] { UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x, UnityEditor.Rendering.ShaderCompilerPlatform.Vulkan })
                foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                foreach (var keywords in new[] { new string[0], new[] { UiCompositor.EXACT_CURVE } })
                {
                    var info = pass.CompileVariant(stage, keywords, platform, UnityEditor.BuildTarget.Android);
                    var messages = new System.Text.StringBuilder();
                    foreach (var m in info.Messages) messages.Append(m.message).Append("; ");
                    Assert.That(info.Success, Is.True, platform + " " + stage + ": " + messages);
                }
        }

        [Test]
        public void UiToolkitsShaderHasTheForceGammaVariant()
        {
            var uir = Shader.Find("Hidden/Internal-UIRDefault");
            Assert.That(uir, Is.Not.Null, "UI Toolkit's runtime shader");
            Assert.That(uir.keywordSpace.FindKeyword("_UIE_FORCE_GAMMA").isValid, Is.True, "forceGammaRendering's keyword is one of its variants");
        }
    }
}
