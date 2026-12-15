// eliminated()'s "ELIMINATED" tag (effects.gd, smallui lane): the Label3D Godot adds over a fighter as it falls, drawn
// here by the UI assembly, whose fonts the Game assembly cannot reach (Effects.cs's header: NOT PORTED HERE). Effects
// calls Effects.EliminatedTag (set by App/SmalluiHooks.cs) with the scene's runner and the tag's place; the scene's
// tags are drawn by one Canvas2D in a UIDocument of their own under the runner, below every scene UI (Godot draws its
// 3D under the canvas layers: the HUD and the pause screens are over the tag).
// The Label3D (Goldens/World/fx_dump.json "eliminated"): billboard, no depth test, fixed_size, pixel_size 0.0009,
// font_size 28, outline_size 8, modulate (1, 0.86, 0.3), outline_modulate (0.12, 0.05, 0.02, 0.9), UI.font("italic"),
// at pos + UP * 1.9; a tween fades modulate:a and outline_modulate:a to 0 over 0.4 s after ELIMINATED_S - 0.45, and
// _free_after frees it after ELIMINATED_S + 0.1 (a SceneTreeTimer, paused with the game, as the tween is).
// What Godot draws of it (label_3d.cpp and the material's fixed_size code, ported: see below): a billboard faces the
// camera, so the text is upright on the screen around the place's projection; fixed_size scales the label's model-view
// by the place's view depth (orthographic: by 1 / P[1][1]), so one font pixel is PIXEL_SIZE x P[1][1] x half the
// viewport's height on the screen whatever the distance (orthographic: PIXEL_SIZE x half the height); the line is
// centred on its width, and on its ascent and descent (the baseline (ascent - descent) / 2 under the place, as
// HudDraw.Text puts it); the outline surface is drawn under the text in outline_modulate alone (both alphas fade
// together, so it is HudDraw.Text's outline colour of alpha 0.9 x the text's); a tag behind the camera, or past its
// near or far plane, is clipped; several tags are sorted back to front, as transparent surfaces are. Text and outline
// are Canvas2D's (its font sizes and outline, not Label3D's glyph textures).
// Ported from the Godot Engine 4.7.2 (a fixed-size billboard Label3D's place, size and outline on the screen:
// scene/3d/label_3d.cpp, and BaseMaterial3D's billboard and fixed_size code in scene/resources/material.cpp; the
// delayed fade of PropertyTweener::step, scene/animation/tween.cpp), MIT: Copyright (c) 2014-present Godot Engine
// contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.UI
{
    // LateUpdate after the scenes' scripts (the tags' timers and tweens step after every node's process, as Godot's
    // scene tree steps them), and just before the effects runner, which stays the frame's last script (as Audio's).
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(EffectsRunner.ORDER - 1)]
    public sealed class EliminatedTags : MonoBehaviour
    {
        public const string TEXT = "ELIMINATED";
        public const string NAME = "EliminatedTags";
        public const float PIXEL_SIZE = 0.0009f;
        public const int FONT_SIZE = 28;
        public const int OUTLINE_SIZE = 8;
        public const string FONT_KIND = "italic";
        public static readonly Color MODULATE = new Color(1.0f, 0.86f, 0.3f);
        public static readonly Color OUTLINE_MODULATE = new Color(0.12f, 0.05f, 0.02f, 0.9f);
        /// The tween: modulate:a and outline_modulate:a to 0 over FADE_S after FADE_DELAY.
        public const double FADE_DELAY = Effects.ELIMINATED_S - 0.45;
        public const double FADE_S = 0.4;
        /// _free_after(l, ELIMINATED_S + 0.1).
        public const double LIFE_S = Effects.ELIMINATED_S + 0.1;
        /// Under every scene's UI (their documents keep the default order 0).
        public const int SORTING_ORDER = -1;

        struct Tag
        {
            public Vector3 At;
            public double Elapsed;   // the tween's time
            public double Left;      // the timer's time_left
        }

        readonly List<Tag> tags = new List<Tag>();
        int[] order = new int[4];
        float[] depths = new float[4];
        Vector2[] places = new Vector2[4];
        float[] scales = new float[4];
        Canvas2D canvas;
        bool clear;

        /// The camera the tags are seen by (Godot's current Camera3D): Camera.main unless set (tests).
        public Camera CameraOverride { get; set; }

        /// The canvas the tags are drawn on (null when made without fonts: tests).
        public Canvas2D Canvas => canvas;

        /// How many tags the scene shows.
        public int Count => tags.Count;

        /// Effects.EliminatedTag: a tag at `at` (Godot's global_position) in the runner's scene. Without fonts (no
        /// IUiFonts registered) there is nothing to draw it with, and no tag.
        public static void Show(EffectsRunner runner, Vector3 at)
        {
            if (runner == null)
                return;
            var tags = runner.GetComponent<EliminatedTags>();
            if (tags == null)
            {
                if (!Services.TryGet<IUiFonts>(out var fonts) || fonts == null)
                    return;
                tags = runner.gameObject.AddComponent<EliminatedTags>();
                tags.MakeCanvas(fonts);
            }
            tags.Add(at);
        }

        /// The tags' own document (UiRoot.Create: a child of the runner, the app's panel), its root taking no touch.
        void MakeCanvas(IUiFonts fonts)
        {
            var doc = UiRoot.Create(this, fonts, NAME);
            doc.sortingOrder = SORTING_ORDER;
            var root = doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            canvas = new Canvas2D(fonts) { name = NAME };
            canvas.Draw += DrawTags;
            root.Add(canvas);
        }

        /// A tag at `at`: eliminated()'s Label3D, its tween and its timer.
        public void Add(Vector3 at)
        {
            tags.Add(new Tag { At = at, Elapsed = 0.0, Left = LIFE_S });
            canvas?.QueueRedraw();
        }

        /// The tween's alpha `elapsed` seconds after the tag was made (PropertyTweener::step: the start value until
        /// the delay has passed, then linear to 0 over the duration, then 0).
        public static float Alpha(double elapsed)
        {
            if (elapsed < FADE_DELAY)
                return 1f;
            double time = elapsed - FADE_DELAY;
            return time < FADE_S ? (float)(1.0 - time / FADE_S) : 0f;
        }

        /// The alpha of tag `i` now.
        public float AlphaOf(int i) => Alpha(tags[i].Elapsed);

        void LateUpdate()
        {
            Tick(Time.deltaTime);
            if (canvas != null && (tags.Count > 0 || clear))
            {
                canvas.QueueRedraw();     // the camera moves: the tags are placed again at each frame
                clear = tags.Count > 0;
            }
        }

        /// A frame of `delta` game seconds (none while the game is paused): each tag's timer (SceneTreeTimer: time_left
        /// less the delta, freed at 0 or under, before the tween's step), then its tween.
        public void Tick(double delta)
        {
            if (delta <= 0.0)
                return;
            for (int i = tags.Count - 1; i >= 0; i--)
            {
                Tag t = tags[i];
                t.Left -= delta;
                if (t.Left <= 0.0)
                {
                    tags.RemoveAt(i);
                    clear = true;
                    continue;
                }
                t.Elapsed += delta;
                tags[i] = t;
            }
        }

        void DrawTags(ICanvas2D ci) => DrawTags(ci, CameraOverride != null ? CameraOverride : Camera.main);

        /// What a repaint draws: each tag seen by `cam` on a canvas of ci.Size, the farthest first.
        public void DrawTags(ICanvas2D ci, Camera cam)
        {
            int n = tags.Count;
            if (n == 0 || cam == null)
                return;
            if (order.Length < n)
            {
                int size = Mathf.NextPowerOfTwo(n);
                order = new int[size];
                depths = new float[size];
                places = new Vector2[size];
                scales = new float[size];
            }
            int shown = 0;
            for (int i = 0; i < n; i++)
            {
                if (!Project(cam, tags[i].At, ci.Size, out places[i], out scales[i], out depths[i]))
                    continue;
                // insertion by depth, the farthest first (equal depths keep the order they were made in)
                int j = shown++;
                while (j > 0 && depths[order[j - 1]] < depths[i])
                {
                    order[j] = order[j - 1];
                    j--;
                }
                order[j] = i;
            }
            for (int k = 0; k < shown; k++)
            {
                int i = order[k];
                DrawTag(ci, places[i], scales[i], Alpha(tags[i].Elapsed));
            }
        }

        /// Where `world` is on a canvas of `canvas` units seen by `cam` (its viewport the whole screen, as Godot's 3D
        /// viewport is the window), and the canvas units of one font pixel there (fixed_size); `depth` is its view
        /// depth. False when it is behind the camera or past the near or far plane.
        public static bool Project(Camera cam, Vector3 world, Vector2 canvas, out Vector2 at, out float scale, out float depth)
        {
            at = Vector2.zero;
            scale = 0f;
            Vector3 v = cam.worldToCameraMatrix.MultiplyPoint3x4(world);
            depth = -v.z;      // Unity's camera looks down its -Z, as Godot's does
            if (!(depth >= cam.nearClipPlane && depth <= cam.farClipPlane))
                return false;
            Matrix4x4 p = cam.projectionMatrix;
            Vector4 clip = p * new Vector4(v.x, v.y, v.z, 1f);
            if (!(clip.w > 0f))
                return false;
            float nx = clip.x / clip.w, ny = clip.y / clip.w;
            at = new Vector2((nx + 1f) * 0.5f * canvas.x, (1f - ny) * 0.5f * canvas.y);
            scale = PIXEL_SIZE * (cam.orthographic ? 1f : Mathf.Abs(p[1, 1])) * canvas.y * 0.5f;
            return scale > 0f;
        }

        /// One tag at `at`, `scale` canvas units per font pixel, its tween's alpha `alpha`: the outline under the text.
        public static void DrawTag(ICanvas2D ci, Vector2 at, float scale, float alpha)
        {
            if (!(alpha > 0f) || !(scale > 0f))
                return;
            Color col = MODULATE;
            col.a *= alpha;
            ci.DrawSetTransform(at, 0f, new Vector2(scale, scale));
            HudDraw.Text(ci, TEXT, Vector2.zero, FONT_SIZE, col, 1, OUTLINE_SIZE, FONT_KIND, OUTLINE_MODULATE);
            ci.ResetTransform();
        }
    }
}
