// eliminated()'s "ELIMINATED" tag (smallui lane): EliminatedTags against Goldens/World/fx_dump.json "eliminated"
// (make_fx_dump.gd: the game's own effects.gd run by Godot 4.7.2: the Label3D's values, its alphas frame by frame and
// when it is freed), the hook Effects calls, and where the tag is drawn against Unity's own camera projection.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Tests
{
    public sealed class EliminatedTagsTests
    {
        /// make_fx_dump.gd's DT: its frames are 1 ms long.
        const double FRAME_S = 0.001;
        const float TOL = 1e-4f;
        static readonly Vector2 Canvas = new Vector2(1600f, 720f);

        static Dictionary<string, object> golden;

        static Dictionary<string, object> G()
        {
            if (golden == null)
                golden = Golden.Obj(Golden.Obj(CanvasGolden.Load("World", "fx_dump.json"))["eliminated"]);
            return golden;
        }

        /// Text metrics of round numbers: what is checked is where the text goes, not the font.
        sealed class RoundMetrics : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => text.Length * fontSize * 0.5f;
            public float Ascent(string fontKind, int fontSize) => fontSize * 0.75f;
            public float Descent(string fontKind, int fontSize) => fontSize * 0.25f;
        }

        readonly List<Object> made = new List<Object>();
        Action<EffectsRunner, Vector3> keepHook;
        UiFonts fonts;
        GameObject ctx;

        [SetUp]
        public void SetUp()
        {
            keepHook = Effects.EliminatedTag;
            Services.Reset();
            ctx = new GameObject("Ctx");
        }

        [TearDown]
        public void TearDown()
        {
            Effects.EliminatedTag = keepHook;
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            foreach (Object o in made)
                if (o != null)
                    Object.DestroyImmediate(o);
            made.Clear();
            Object.DestroyImmediate(ctx);
            Services.Reset();
            fonts?.Dispose();
            fonts = null;
        }

        EliminatedTags Bare()
        {
            var go = new GameObject("Tags");
            made.Add(go);
            return go.AddComponent<EliminatedTags>();
        }

        Camera MakeCamera(Vector3 at, Vector3 lookAt, bool orthographic = false)
        {
            var go = new GameObject("Camera");
            made.Add(go);
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.fieldOfView = 70f;
            cam.orthographic = orthographic;
            cam.orthographicSize = 9f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 300f;
            cam.aspect = Canvas.x / Canvas.y;
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(lookAt - at, Vector3.up));
            return cam;
        }

        /// Unity's own projection of `world` (Camera.WorldToScreenPoint over the camera's pixel rect) on the canvas.
        static Vector2 UnityCanvasPoint(Camera cam, Vector3 world)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            Rect pr = cam.pixelRect;
            return new Vector2((sp.x - pr.x) / pr.width * Canvas.x, (1f - (sp.y - pr.y) / pr.height) * Canvas.y);
        }

        static void Near(Vector2 mine, Vector2 want, float tol, string what)
            => Assert.That(new[] { mine.x, mine.y }, Is.EqualTo(new[] { want.x, want.y }).Within(tol), what);

        [Test]
        public void TheTagIsGodotsLabel3D()
        {
            var g = G();
            Assert.That(EliminatedTags.TEXT, Is.EqualTo((string)g["text"]));
            Assert.That(EliminatedTags.PIXEL_SIZE, Is.EqualTo(Golden.F(g["pixel_size"])).Within(1e-9f));
            Assert.That(EliminatedTags.FONT_SIZE, Is.EqualTo(Golden.I(g["font_size"])));
            Assert.That(EliminatedTags.OUTLINE_SIZE, Is.EqualTo(Golden.I(g["outline_size"])));
            Color m = CanvasGolden.C(g["modulate"]), om = CanvasGolden.C(g["outline_modulate"]);
            Assert.That(new[] { EliminatedTags.MODULATE.r, EliminatedTags.MODULATE.g, EliminatedTags.MODULATE.b, EliminatedTags.MODULATE.a },
                Is.EqualTo(new[] { m.r, m.g, m.b, m.a }).Within(1e-6f), "modulate");
            Assert.That(new[] { EliminatedTags.OUTLINE_MODULATE.r, EliminatedTags.OUTLINE_MODULATE.g, EliminatedTags.OUTLINE_MODULATE.b,
                EliminatedTags.OUTLINE_MODULATE.a }, Is.EqualTo(new[] { om.r, om.g, om.b, om.a }).Within(1e-6f), "outline_modulate");
            Assert.That((string)g["font"], Is.EqualTo("FontVariation"), "UI.font(\"italic\"): a variation of the title face");
            Assert.That(UiFonts.VARIATIONS.ContainsKey(EliminatedTags.FONT_KIND), Is.True);
            Assert.That(HudDraw.Face(EliminatedTags.FONT_KIND), Is.EqualTo("italic"), "drawn in UI.font(\"italic\")");
            Assert.That(Golden.I(g["billboard"]), Is.EqualTo(1), "BILLBOARD_ENABLED: upright on the screen");
            Assert.That((bool)g["fixed_size"] && (bool)g["no_depth_test"], Is.True, "fixed size, over the world");
            Assert.That(Golden.I(g["horizontal_alignment"]) == 1 && Golden.I(g["vertical_alignment"]) == 1, Is.True,
                "centred on its place both ways");
            Assert.That(Golden.I(g["outline_render_priority"]), Is.LessThan(Golden.I(g["render_priority"])), "the outline under the text");
        }

        [Test]
        public void EffectsHandTheTagItsPlace()
        {
            var calls = new List<(EffectsRunner, Vector3)>();
            Effects.EliminatedTag = (r, at) => calls.Add((r, at));
            Effects.Eliminated(ctx.transform, GodotVec.ToUnity(new Vector3(5f, 0f, -9f)));   // make_fx_dump.gd's call
            Assert.That(calls.Count, Is.EqualTo(1), "one tag a call");
            Assert.That(calls[0].Item1, Is.SameAs(Effects.Scene(ctx.transform)), "the scene's runner");
            var gp = Golden.List(G()["position"]);
            var want = GodotVec.ToUnity(new Vector3(Golden.F(gp[0]), Golden.F(gp[1]), Golden.F(gp[2])));
            Assert.That(new[] { calls[0].Item2.x, calls[0].Item2.y, calls[0].Item2.z }, Is.EqualTo(new[] { want.x, want.y, want.z }).Within(1e-5f),
                "global_position = pos + UP * 1.9");
            Effects.EliminatedTag = null;
            Assert.DoesNotThrow(() => Effects.Eliminated(ctx.transform, Vector3.zero), "no hook: the burst alone");
        }

        [Test]
        public void TheTagFadesAndGoesOnGodotsFrames()
        {
            var tags = Bare();
            tags.Add(Vector3.zero);
            int frame = 0, freed = -1;
            foreach (object o in Golden.List(G()["samples"]))
            {
                var s = Golden.List(o);
                int at = (int)Math.Round(Golden.Num(s[0]) / FRAME_S);
                while (frame < at)
                {
                    tags.Tick(FRAME_S);
                    frame++;
                    if (freed < 0 && tags.Count == 0)
                        freed = frame;
                }
                string what = "frame " + frame;
                if (s[1] == null)
                {
                    Assert.That(tags.Count, Is.Zero, what + ": freed in Godot");
                    continue;
                }
                Assert.That(tags.Count, Is.EqualTo(1), what + ": still there in Godot");
                float a = tags.AlphaOf(0);
                Assert.That(a, Is.EqualTo(Golden.F(s[1])).Within(TOL), what + ": modulate:a");
                Assert.That(EliminatedTags.OUTLINE_MODULATE.a * a, Is.EqualTo(Golden.F(s[2])).Within(TOL), what + ": outline_modulate:a");
            }
            Assert.That(freed * FRAME_S, Is.EqualTo(Golden.Num(G()["life_s"])).Within(1e-9), "freed on Godot's frame");
        }

        [Test]
        public void APausedGameKeepsItsTags()
        {
            var tags = Bare();
            tags.Add(Vector3.zero);
            for (int i = 0; i < 1300; i++)
                tags.Tick(FRAME_S);
            float a = tags.AlphaOf(0);
            for (int i = 0; i < 5000; i++)
                tags.Tick(0.0);
            Assert.That(tags.Count, Is.EqualTo(1), "the timer stands still while paused");
            Assert.That(tags.AlphaOf(0), Is.EqualTo(a), "and the tween");
        }

        [Test]
        public void TheAlphaIsTheTweens()
        {
            Assert.That(EliminatedTags.Alpha(0.0), Is.EqualTo(1f));
            Assert.That(EliminatedTags.Alpha(EliminatedTags.FADE_DELAY - 1e-6), Is.EqualTo(1f));
            Assert.That(EliminatedTags.Alpha(EliminatedTags.FADE_DELAY), Is.EqualTo(1f), "the start value when the delay ends");
            Assert.That(EliminatedTags.Alpha(EliminatedTags.FADE_DELAY + 0.1), Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(EliminatedTags.Alpha(EliminatedTags.FADE_DELAY + EliminatedTags.FADE_S), Is.Zero);
            Assert.That(EliminatedTags.Alpha(5.0), Is.Zero);
            Assert.That(EliminatedTags.FADE_DELAY, Is.EqualTo(1.15).Within(1e-12), "ELIMINATED_S - 0.45");
            Assert.That(EliminatedTags.LIFE_S, Is.EqualTo(1.7).Within(1e-12), "ELIMINATED_S + 0.1");
        }

        [Test]
        public void TheTagIsDrawnWhereTheCameraSeesItsPlace()
        {
            var cam = MakeCamera(new Vector3(2f, 6f, -8f), new Vector3(0f, 1f, 4f));
            var place = new Vector3(1.5f, 1.9f, 3f);
            Assert.That(EliminatedTags.Project(cam, place, Canvas, out Vector2 at, out float k, out float depth), Is.True);
            Near(at, UnityCanvasPoint(cam, place), 0.01f, "the place on the canvas");
            // fixed_size: one font pixel is PIXEL_SIZE x the depth in the camera's space, wherever the place is
            Vector3 v = cam.worldToCameraMatrix.MultiplyPoint3x4(place);
            Assert.That(depth, Is.EqualTo(-v.z).Within(1e-5f));
            Vector3 up = cam.cameraToWorldMatrix.MultiplyPoint3x4(v + new Vector3(0f, EliminatedTags.PIXEL_SIZE * depth, 0f));
            Vector3 right = cam.cameraToWorldMatrix.MultiplyPoint3x4(v + new Vector3(EliminatedTags.PIXEL_SIZE * depth, 0f, 0f));
            Assert.That(at.y - UnityCanvasPoint(cam, up).y, Is.EqualTo(k).Within(1e-3f), "a font pixel up");
            Assert.That(UnityCanvasPoint(cam, right).x - at.x, Is.EqualTo(k).Within(1e-3f), "a font pixel right: the same");
            Assert.That(k, Is.EqualTo(EliminatedTags.PIXEL_SIZE * cam.projectionMatrix[1, 1] * Canvas.y * 0.5f).Within(1e-6f));
            // farther away the tag keeps its size
            var far = place + cam.transform.forward * 40f;
            Assert.That(EliminatedTags.Project(cam, far, Canvas, out _, out float kFar, out _), Is.True);
            Assert.That(kFar, Is.EqualTo(k).Within(1e-6f), "fixed_size: the same size at any distance");
        }

        [Test]
        public void AnOrthographicCameraSeesTheSameSize()
        {
            var cam = MakeCamera(new Vector3(0f, 30f, 0f), new Vector3(0f, 0f, 0.01f), true);
            var place = new Vector3(2f, 1.9f, 1f);
            Assert.That(EliminatedTags.Project(cam, place, Canvas, out Vector2 at, out float k, out _), Is.True);
            Near(at, UnityCanvasPoint(cam, place), 0.01f, "the place on the canvas");
            Vector3 v = cam.worldToCameraMatrix.MultiplyPoint3x4(place);
            // Godot: the model-view scaled by 1 / P[1][1] (the half height), so a font pixel is PIXEL_SIZE of NDC
            Vector3 up = cam.cameraToWorldMatrix.MultiplyPoint3x4(v + new Vector3(0f, EliminatedTags.PIXEL_SIZE / cam.projectionMatrix[1, 1], 0f));
            Assert.That(at.y - UnityCanvasPoint(cam, up).y, Is.EqualTo(k).Within(1e-3f));
            Assert.That(k, Is.EqualTo(EliminatedTags.PIXEL_SIZE * Canvas.y * 0.5f).Within(1e-6f));
        }

        [Test]
        public void ATagOutOfTheCamerasViewIsNotDrawn()
        {
            var cam = MakeCamera(Vector3.zero, Vector3.forward);
            Assert.That(EliminatedTags.Project(cam, new Vector3(0f, 0f, -3f), Canvas, out _, out _, out _), Is.False, "behind");
            Assert.That(EliminatedTags.Project(cam, new Vector3(0f, 0f, 0.01f), Canvas, out _, out _, out _), Is.False, "before the near plane");
            Assert.That(EliminatedTags.Project(cam, new Vector3(0f, 0f, 400f), Canvas, out _, out _, out _), Is.False, "past the far plane");
            var tags = Bare();
            tags.Add(new Vector3(0f, 0f, -3f));
            var ci = new RecordingCanvas(new RoundMetrics()) { Size = Canvas };
            tags.DrawTags(ci, cam);
            Assert.That(ci.Calls, Is.Empty);
        }

        [Test]
        public void ATagIsTheOutlineUnderTheTextAroundItsPlace()
        {
            var cam = MakeCamera(new Vector3(0f, 3f, -6f), new Vector3(0f, 1f, 2f));
            var place = new Vector3(0.5f, 1.9f, 2f);
            var tags = Bare();
            tags.Add(place);
            for (int i = 0; i < 1250; i++)
                tags.Tick(FRAME_S);
            float a = tags.AlphaOf(0);
            Assert.That(a, Is.EqualTo(0.75f).Within(1e-3f), "1.25 s: a quarter faded");
            var ci = new RecordingCanvas(new RoundMetrics()) { Size = Canvas };
            tags.DrawTags(ci, cam);
            EliminatedTags.Project(cam, place, Canvas, out Vector2 at, out float k, out _);
            var ops = new List<string>();
            foreach (CanvasCall c in ci.Calls)
                ops.Add(c.Op);
            Assert.That(ops, Is.EqualTo(new[] { "draw_set_transform", "draw_string_outline", "draw_string", "reset_transform" }));
            Near((Vector2)ci.Calls[0]["position"], at, 1e-3f, "around its place");
            Assert.That((float)ci.Calls[0]["rotation"], Is.Zero, "upright: a billboard");
            Near((Vector2)ci.Calls[0]["scale"], new Vector2(k, k), 1e-6f, "fixed_size");
            // the line centred on its width and on its ascent and descent: 10 letters x 14 wide, ascent 21, descent 7
            var pos = new Vector2(-70f, 7f);
            CanvasCall outline = ci.Calls[1], text = ci.Calls[2];
            Assert.That((string)outline["font"] == "italic" && (string)text["font"] == "italic", Is.True);
            Assert.That((string)outline["text"] == "ELIMINATED" && (string)text["text"] == "ELIMINATED", Is.True);
            Near((Vector2)outline["pos"], pos, 1e-4f, "the outline's baseline");
            Near((Vector2)text["pos"], pos, 1e-4f, "the text's baseline");
            Assert.That((int)outline["font_size"] == 28 && (int)text["font_size"] == 28 && (int)outline["size"] == 8, Is.True);
            Color oc = (Color)outline["modulate"], tc = (Color)text["modulate"];
            Assert.That(new[] { oc.r, oc.g, oc.b, oc.a }, Is.EqualTo(new[] { 0.12f, 0.05f, 0.02f, 0.9f * a }).Within(1e-5f),
                "outline_modulate, its alpha faded with the text's");
            Assert.That(new[] { tc.r, tc.g, tc.b, tc.a }, Is.EqualTo(new[] { 1f, 0.86f, 0.3f, a }).Within(1e-5f), "modulate");
        }

        [Test]
        public void TheFartherTagIsDrawnFirst()
        {
            var cam = MakeCamera(new Vector3(0f, 2f, -5f), new Vector3(0f, 2f, 5f));
            Vector3 near = new Vector3(-1f, 1.9f, 0f), far = new Vector3(1f, 1.9f, 12f);
            var tags = Bare();
            tags.Add(near);
            tags.Add(far);
            var ci = new RecordingCanvas(new RoundMetrics()) { Size = Canvas };
            tags.DrawTags(ci, cam);
            Assert.That(ci.Calls.Count, Is.EqualTo(8), "two tags");
            EliminatedTags.Project(cam, far, Canvas, out Vector2 farAt, out _, out _);
            EliminatedTags.Project(cam, near, Canvas, out Vector2 nearAt, out _, out _);
            Near((Vector2)ci.Calls[0]["position"], farAt, 1e-3f, "the farther first (back to front, as transparent surfaces)");
            Near((Vector2)ci.Calls[4]["position"], nearAt, 1e-3f, "the nearer over it");
        }

        [Test]
        public void AFadedTagDrawsNothing()
        {
            var cam = MakeCamera(new Vector3(0f, 2f, -5f), new Vector3(0f, 2f, 5f));
            var tags = Bare();
            tags.Add(new Vector3(0f, 1.9f, 3f));
            for (int i = 0; i < 1600; i++)
                tags.Tick(FRAME_S);
            Assert.That(tags.Count, Is.EqualTo(1), "1.6 s: there, faded");
            var ci = new RecordingCanvas(new RoundMetrics()) { Size = Canvas };
            tags.DrawTags(ci, cam);
            Assert.That(ci.Calls, Is.Empty);
        }

        [Test]
        public void TheScenesTagsHaveACanvasOfTheirOwnUnderItsUi()
        {
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Effects.EliminatedTag = EliminatedTags.Show;
            Effects.Eliminated(ctx.transform, Vector3.zero);
            Effects.Eliminated(ctx.transform, Vector3.one);
            EffectsRunner runner = Effects.Scene(ctx.transform);
            var tags = runner.GetComponent<EliminatedTags>();
            Assert.That(tags, Is.Not.Null, "the scene's tags, on its runner");
            Assert.That(tags.Count, Is.EqualTo(2));
            Transform t = runner.transform.Find(EliminatedTags.NAME);
            Assert.That(t, Is.Not.Null, "their document, under the runner (freed with the scene)");
            var doc = t.GetComponent<UIDocument>();
            Assert.That(doc.panelSettings, Is.SameAs(UiRoot.Settings), "the app's panel");
            Assert.That(doc.sortingOrder, Is.EqualTo(EliminatedTags.SORTING_ORDER).And.LessThan(0f), "under every scene's UI (order 0)");
            Assert.That(doc.rootVisualElement.pickingMode, Is.EqualTo(PickingMode.Ignore), "taking no touch");
            var canvas = doc.rootVisualElement.Q<Canvas2D>(EliminatedTags.NAME);
            Assert.That(canvas, Is.Not.Null.And.SameAs(tags.Canvas));
            Assert.That(canvas.pickingMode, Is.EqualTo(PickingMode.Ignore));
            Assert.That(canvas.Fonts, Is.SameAs(fonts));
        }

        [Test]
        public void WithoutFontsThereIsNoTag()
        {
            Effects.EliminatedTag = EliminatedTags.Show;
            Assert.DoesNotThrow(() => Effects.Eliminated(ctx.transform, Vector3.zero));
            Assert.That(Effects.Scene(ctx.transform).GetComponent<EliminatedTags>(), Is.Null);
            Assert.DoesNotThrow(() => EliminatedTags.Show(null, Vector3.zero));
        }
    }
}
