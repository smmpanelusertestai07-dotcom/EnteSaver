using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;

namespace WolfArena.Game
{
    /// <summary>
    /// The minimap's picture (arena.gd _render_minimap), drawn once for a match, offline and online alike (ArenaSetup, whose
    /// Minimap it is): the map from straight above, its floor plan alone. One picture for the arena and the HUD (hud_minimap.gd
    /// makes a second one of it, for its colours and its mipmaps): it is handed over with its pixels on the CPU alone, and the
    /// HUD's minimap, which draws it (HudMinimap.MapTexture), adjusts them there, sends them to the GPU and gives them up.
    /// </summary>
    public static class ArenaMinimap
    {
        /// <summary>_render_minimap: the image's height in pixels (its width keeps the map rect's aspect).</summary>
        public const int HEIGHT = 512;

        /// <summary>Draws the map standing under `ground` (its root) and covering `rect` (Godot X / Z) and hands the image
        /// over, a frame or two later; none without graphics. A coroutine of the match. Tests put theirs in.</summary>
        public static Func<Transform, Rect, Action<Texture2D>, IEnumerator> Draw = Photograph;

        // _render_minimap: the arena drawn once from straight above into the minimap's image, a frame after the arena is
        // ready (await process_frame): an orthographic camera over the map rect's centre, 30 m up, looking down with the
        // north (Godot's -Z) at the image's top, the map rect's height in view (Godot's size is the whole height, Unity's
        // orthographicSize half of it), near 0.5, far 60, seeing Layers.MinimapMask alone (Godot's cull_mask 1: the roof,
        // ceiling, trusses and lamps, the walls, the characters, weapons, effects, barrier glow and zone wall are on other
        // layers), over the map's background (transparent_bg off: its sky). It draws into a texture for one frame
        // (UPDATE_ONCE; await frame_post_draw), which is read back into the image (get_image, ImageTexture). Without
        // graphics (a batch run with -nographics) nothing is drawn: the minimap stays null, as Godot's empty image leaves it.
        /// <summary>The game's own Draw.</summary>
        public static IEnumerator Photograph(Transform ground, Rect rect, Action<Texture2D> done)
        {
            yield return null;
            if (ground == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;
            float aspect = rect.width / Mathf.Max(rect.height, 0.01f);
            int w = Mathf.RoundToInt(HEIGHT * aspect), h = HEIGHT;
            var target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "Minimap" };
            var go = new GameObject("MinimapCamera");
            go.transform.SetParent(ground, false);
            Vector2 c = rect.center;
            go.transform.localPosition = GodotSpace.ToUnity(new GVec3(c.x, 30f, c.y));
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);       // Basis(Vector3.RIGHT, -PI * 0.5): straight down
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = rect.height * 0.5f;
            cam.cullingMask = Layers.MinimapMask;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 60f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.targetTexture = target;
            World.GraphicsLevels.DrawsAtItsOwnSize(cam);
            yield return new WaitForEndOfFrame();
            FrameMarks.Set(FrameMarks.MapPicture);
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D image = NewImage(w, h);
            image.ReadPixels(new Rect(0f, 0f, w, h), 0, 0, false);      // (not sent to the GPU yet: the class's summary)
            RenderTexture.active = before;
            cam.targetTexture = null;
            UnityEngine.Object.Destroy(go);
            target.Release();
            UnityEngine.Object.Destroy(target);
            done(image);
        }

        /// <summary>The picture's texture, `w` by `h`: RGBA8 as Godot's image, with room for the mipmaps the HUD makes.</summary>
        public static Texture2D NewImage(int w, int h) =>
            new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Minimap", wrapMode = TextureWrapMode.Clamp };
    }
}
