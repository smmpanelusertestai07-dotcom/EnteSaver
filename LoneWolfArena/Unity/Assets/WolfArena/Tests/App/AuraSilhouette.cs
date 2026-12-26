// Wardrobe lane (STEP 2): tests/aura_silhouette.gd on main (63d87e2). NIGHT ALPHA's aura draws its bright outline round
// the hero's own STAND TALL as the lobby's camera sees it (Game/World/LobbyAura.cs; the Godot game's
// tools/media/make_aura.py draws the art). This finds that silhouette from the model: the hero in the outfit where the
// lobby stands him (on the podium, turned LobbyStage.MODEL_YAW) under the solo view's camera (LobbyStage.CAM_*), STAND
// TALL at a time through its loop (it breathes and shifts his weight), every triangle he wears projected onto the fire's
// quad as the aura's shader places it (LobbyAura.LAYERS' AuraFlames: in the camera's frame at his distance) and, for the
// bake (run), filled into a mask SS times the fire's texture (make_aura.FIRE_W x FIRE_H, 255 inside). The static
// functions are the tests' too (AuraSilhouetteTests: bundle_unit._aura_outline).
// Unity: the model draws what he wears with one skinned renderer (CharacterModel.BodyRenderer: with the bodies off, as
// AuraSilhouetteTests measure him, NIGHT ALPHA's pieces of character.glb, as Godot's bake saw him), so his posed
// triangles are its baked mesh (BakeMesh, four bones a vertex as Godot skins them) instead of Godot's skinning by hand.
// A pose is anim.seek(t, true)'s: the clip at t on the AnimationPlayer's layer, the graph evaluated, the clips' toes as
// Godot imports them (FixToes), no skeleton modifier (Godot puts the pose from before its modifiers back after each
// update, and the bake reads that one). The bake writes no file: the art is the Godot game's, and
// Goldens/Wardrobe/aura_stance.png is the mask Godot's bake wrote for it, which AuraSilhouetteTests holds this one
// against.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    static class AuraSilhouette
    {
        /// <summary>SS: the mask's texels to one of the fire's texture, each way.</summary>
        public const int SS = 4;

        /// <summary>TEX: the fire's texture (make_aura.FIRE_W, FIRE_H).</summary>
        public static readonly Vector2Int TEX = new Vector2Int(256, 512);

        /// <summary>FRAMES: STAND TALL's times (s) the bake fills in.</summary>
        public static readonly float[] FRAMES = { 0f, 1f, 2f, 3f, 4f, 5f };

        /// <summary>The solo view's camera: where it stands, its right (world) and its world-to-camera matrix (view space
        /// as Godot's: x right, y up, looking down -z).</summary>
        public sealed class Cam
        {
            public Vector3 Position, Right;
            public Matrix4x4 View;
        }

        /// <summary>quad_frame: the camera's view, the quad's centre in view space, its size in view space (m).</summary>
        public sealed class Frame
        {
            public Matrix4x4 View;
            public Vector3 Centre;
            public Vector2 Span;
        }

        /// <summary>LobbyAura.LAYERS' AuraFlames.</summary>
        public static AuraLayer Flames()
        {
            foreach (AuraLayer l in LobbyAura.LAYERS)
                if (string.Equals(l.Name, LobbyAura.FlamesName, StringComparison.Ordinal))
                    return l;
            throw new InvalidOperationException("no AuraFlames layer");
        }

        /// <summary>hero(parent): a model wearing NIGHT ALPHA where the lobby stands its hero (Lobby: on the podium, turned
        /// MODEL_YAW), STAND TALL playing (Pose sets the time), its animation tree off; its frames are Pose's (null without
        /// the character's GLB).</summary>
        public static CharacterModel Hero(Transform parent)
        {
            var holder = new GameObject("AuraSilhouette.Hero");
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = new Vector3(0f, LobbyStage.PODIUM_TOP, 0f);
            holder.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(LobbyStage.MODEL_YAW), 0f);
            CharacterModel m = CharacterModel.Create(holder.transform, CharacterBundles.LEGENDARY_ID, false);
            if (m == null)
            {
                Object.DestroyImmediate(holder);
                return null;
            }
            m.enabled = false;
            m.PoseChoice = CharacterClips.STANCE;
            m.PlayLobby(false);
            return m;
        }

        /// <summary>The model Hero made goes (its graph, its body, its holder).</summary>
        public static void Free(CharacterModel m)
        {
            if (m == null)
                return;
            m.ReleaseGraph();
            Object.DestroyImmediate(m.transform.parent.gameObject);
        }

        /// <summary>pose(m, t): STAND TALL at t seconds (anim.seek(t, true)).</summary>
        public static void Pose(CharacterModel m, float t)
        {
            m.Playback.EndLobby();      // (Unity only) in the lobby he moves by himself now and then: here he only stands
            m.Playback.Stop();
            m.Playback.Play(CharacterClips.LobbyStance, 0.0);
            m.Animate(0f);              // (the first frame after a play holds its start)
            m.Animate(t);
            m.EvaluateGraph();
            m.FixToes();
        }

        /// <summary>camera(): the solo lobby view's camera (Lobby._main_view with the hero alone, in the middle of the
        /// screen): at (0, CAM_Y, CAM_DIST) looking at (0, CAM_LOOK_Y, 0), Godot's.</summary>
        public static Cam Camera()
        {
            Vector3 pos = GodotSpace.ToUnity(new GVec3(0f, LobbyStage.CAM_Y, LobbyStage.CAM_DIST));
            Vector3 look = GodotSpace.ToUnity(new GVec3(0f, LobbyStage.CAM_LOOK_Y, 0f));
            Quaternion rot = Quaternion.LookRotation(look - pos, Vector3.up);
            return new Cam
            {
                Position = pos,
                Right = (rot * Vector3.right).normalized,
                View = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(pos, rot, Vector3.one).inverse,
            };
        }

        /// <summary>quad_frame(m, cam): the fire's quad as the aura's shader places it for this camera: its centre along
        /// the camera's right and the world's up from his origin (LAYERS' centre times the model's scale), its size drawn
        /// in by `squash` as he turns side-on.</summary>
        public static Frame QuadFrame(CharacterModel m, Cam cam)
        {
            AuraLayer l = Flames();
            Matrix4x4 mt = m.transform.localToWorldMatrix;
            float sc = ((Vector3)mt.GetColumn(0)).magnitude;
            Vector3 origin = mt.GetColumn(3);
            Vector3 c = origin + (cam.Right * l.Centre.x + new Vector3(0f, l.Centre.y, 0f)) * sc;
            // how square he stands to the camera (level): his front (+Z here, Godot's -Z) against the way to the camera
            Vector3 fwd = mt.GetColumn(2);
            Vector2 front = new Vector2(fwd.x, fwd.z).normalized;
            Vector2 toCam = new Vector2(cam.Position.x - origin.x, cam.Position.z - origin.z).normalized;
            float kx = Mathf.Lerp(1f, Mathf.Lerp(0.62f, 1f, Mathf.Abs(Vector2.Dot(front, toCam))), l.Squash);
            return new Frame { View = cam.View, Centre = cam.View.MultiplyPoint3x4(c), Span = new Vector2(l.Size.x * sc * kx, l.Size.y * sc) };
        }

        /// <summary>to_quad(frame, p): where a point (world) shows on the fire's quad: its UV (0..1 to the right and
        /// down).</summary>
        public static Vector2 ToQuad(Frame f, Vector3 p)
        {
            Vector3 vp = f.View.MultiplyPoint3x4(p);
            Vector3 vc = f.Centre;
            Vector2 q = new Vector2(vp.x, vp.y) * (vc.z / vp.z) - new Vector2(vc.x, vc.y);
            return new Vector2(q.x / f.Span.x + 0.5f, 0.5f - q.y / f.Span.y);
        }

        /// <summary>worn(m) and posed(m, mi, s): what he wears where the skeleton holds it now: its vertices (world) and,
        /// in `triangles`, the drawn surfaces' triangles (three indices each).</summary>
        public static Vector3[] Posed(CharacterModel m, List<int> triangles)
        {
            SkinnedMeshRenderer r = m.BodyRenderer;
            var baked = new Mesh();
            SkinQuality quality = r.quality;
            try
            {
                r.quality = SkinQuality.Bone4;
                r.BakeMesh(baked, true);
                Vector3[] v = baked.vertices;
                Matrix4x4 w = r.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++)
                    v[i] = w.MultiplyPoint3x4(v[i]);
                triangles.Clear();
                int drawn = Math.Min(r.sharedMaterials.Length, baked.subMeshCount);
                for (int s = 0; s < drawn; s++)
                    triangles.AddRange(baked.GetTriangles(s));
                return v;
            }
            finally
            {
                r.quality = quality;
                Object.DestroyImmediate(baked);
            }
        }

        /// <summary>run(): the bake: the mask (TEX x SS, the top row first, 255 inside) of every triangle he wears at
        /// each of FRAMES; `triangles` counts them. Null without the character's GLB.</summary>
        public static byte[] Bake(Transform parent, out int triangles)
        {
            triangles = 0;
            CharacterModel m = Hero(parent);
            if (m == null)
                return null;
            Cam cam = Camera();
            Vector2Int size = TEX * SS;
            var mask = new byte[size.x * size.y];
            var tris = new List<int>();
            try
            {
                foreach (float f in FRAMES)
                {
                    Pose(m, f);
                    Frame frame = QuadFrame(m, cam);
                    Vector3[] pts = Posed(m, tris);
                    var uv = new Vector2[pts.Length];
                    for (int v = 0; v < pts.Length; v++)
                        uv[v] = Vector2.Scale(ToQuad(frame, pts[v]), size);
                    for (int i = 0; i + 2 < tris.Count; i += 3)
                    {
                        Fill(mask, size, uv[tris[i]], uv[tris[i + 1]], uv[tris[i + 2]]);
                        triangles++;
                    }
                }
            }
            finally
            {
                Free(m);
            }
            return mask;
        }

        /// <summary>_fill: fills the pixels whose centres the triangle covers (pixel units, either winding).</summary>
        public static void Fill(byte[] mask, Vector2Int size, Vector2 a, Vector2 b, Vector2 c)
        {
            int y0 = Math.Max((int)Math.Ceiling(Math.Min(a.y, Math.Min(b.y, c.y)) - 0.5f), 0);
            int y1 = Math.Min((int)Math.Floor(Math.Max(a.y, Math.Max(b.y, c.y)) - 0.5f), size.y - 1);
            for (int y = y0; y <= y1; y++)
            {
                Vector2 span = RowSpan(a, b, c, y + 0.5f);
                int x0 = Math.Max((int)Math.Ceiling(span.x - 0.5f), 0);
                int x1 = Math.Min((int)Math.Floor(span.y - 0.5f), size.x - 1);
                int row = y * size.x;
                for (int x = x0; x <= x1; x++)
                    mask[row + x] = 255;
            }
        }

        /// <summary>row_span: where the triangle crosses the line at height py: (from x, to x), or (INF, -INF) if it does
        /// not.</summary>
        public static Vector2 RowSpan(Vector2 a, Vector2 b, Vector2 c, float py)
        {
            float lo = float.PositiveInfinity;
            float hi = float.NegativeInfinity;
            for (int e = 0; e < 3; e++)
            {
                Vector2 p = e == 0 ? a : e == 1 ? b : c;
                Vector2 q = e == 0 ? b : e == 1 ? c : a;
                if ((p.y <= py && q.y >= py) || (q.y <= py && p.y >= py))
                {
                    if (EqualApprox(p.y, q.y))
                    {
                        lo = Math.Min(lo, Math.Min(p.x, q.x));
                        hi = Math.Max(hi, Math.Max(p.x, q.x));
                    }
                    else
                    {
                        float x = p.x + (q.x - p.x) * (py - p.y) / (q.y - p.y);
                        lo = Math.Min(lo, x);
                        hi = Math.Max(hi, x);
                    }
                }
            }
            return new Vector2(lo, hi);
        }

        // Godot's is_equal_approx: CMP_EPSILON relative to the bigger one, at least CMP_EPSILON
        static bool EqualApprox(float a, float b)
        {
            if (a == b)
                return true;
            float tolerance = Math.Max(0.00001f * Math.Abs(a), 0.00001f);
            return Math.Abs(a - b) < tolerance;
        }
    }
}
