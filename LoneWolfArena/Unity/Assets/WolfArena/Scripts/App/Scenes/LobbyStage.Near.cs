// The place near him (Unity's own: the ground behind the Godot game's hero is bare for 17 m): an open container on his right hand
// with its lamp on, two crates and a drum in it, and a crate with two drums on the other side. The lamp is no lamp of the engine's:
// what it gives is worked out once, when the stage is built, and lies on the walls and the goods as colours that are added to
// them; so it costs a phone nothing but its five draws. Gone with a friend beside him and under WARDROBE, as the empty places are.
// Tests: Tests/App/LobbyStageNearTests.cs.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>The open container (container_open.glb): its place (Godot's space), its turn in degrees (its open end looks at the
        /// camera, 20 degrees inward) and its paint, a warm clay.</summary>
        public static readonly Vector3 NEAR_AT = new Vector3(-5.5f, 0f, -8.4f);
        public const float NEAR_YAW = -70f;
        public static readonly Color NEAR_PAINT = new Color(0.88f, 0.62f, 0.44f);

        /// <summary>The goods: the prop, its place (in the container's own space the first three, on the ground in Godot's the others)
        /// and its turn.</summary>
        public static readonly (string file, Vector3 at, float yaw, bool inside)[] NEAR_GOODS =
        {
            ("crate", new Vector3(-1.9f, 0.12f, -0.5f), 12f, true), ("crate", new Vector3(-0.55f, 0.12f, -0.55f), -8f, true),
            ("barrel", new Vector3(-1.2f, 0.12f, 0.75f), 0f, true),
            ("crate", new Vector3(6.1f, 0f, -7f), 14f, false), ("barrel", new Vector3(5f, 0f, -6.9f), 0f, false), ("barrel", new Vector3(5.35f, 0f, -6.2f), 0f, false),
        };

        /// <summary>What the goods are made of: a crate's boards and its frame, a drum, and the containers' steel and seals.</summary>
        public static readonly Color NEAR_BOARDS = new Color(0.87f, 0.62f, 0.38f), NEAR_FRAME = new Color(0.68f, 0.47f, 0.28f),
            NEAR_DRUM = new Color(0.20f, 0.52f, 0.62f), NEAR_STEEL = new Color(0.36f, 0.40f, 0.42f), NEAR_SEAL = new Color(0.12f, 0.14f, 0.15f);

        /// <summary>The lamp under the container's roof: its colour, how strong it is, and where it hangs (the container's own space): a
        /// tube along its middle, for its light four points of it.</summary>
        public static readonly Color NEAR_LAMP = new Color(1f, 0xC2 / 255f, 0x7A / 255f), NEAR_TUBE = new Color(1f, 0.94f, 0.80f);
        public const float NEAR_LAMP_ENERGY = 2.1f, NEAR_LAMP_Y = 2.36f;
        static readonly float[] NEAR_LAMP_X = { -1.6f, -0.6f, 0.4f, 1.4f };
        public static readonly Vector3 NEAR_TUBE_AT = new Vector3(0.2f, 2.38f, 0f), NEAR_TUBE_SIZE = new Vector3(1.4f, 0.07f, 0.16f);

        /// <summary>The warm air before its open end (its size) and its light on the wet ground, which runs toward the camera (its width
        /// and length).</summary>
        public static readonly Vector2 NEAR_GLOW = new Vector2(5.4f, 4.4f), NEAR_STREAK = new Vector2(3.2f, 6.4f);
        public static readonly Color NEAR_GLOW_COLOR = new Color(1f, 0.70f, 0.40f, 0.30f), NEAR_STREAK_COLOR = new Color(1f, 0.66f, 0.36f, 0.55f);

        // the room in the container (its own space): from its closed end to its open one, half its width, its floor and its roof
        const float INSIDE_BACK = -2.96f, INSIDE_FRONT = 3.03f, INSIDE_HALF = 1.15f, INSIDE_FLOOR = 0.12f, INSIDE_ROOF = 2.47f;
        // its light lies this far before a wall, and on pieces no longer than this
        const float LIGHT_OFF = 0.014f, LIGHT_PIECE = 1.2f;

        /// <summary>The place near him: the open container, its light and the goods.</summary>
        public GameObject Near { get; private set; }

        // one mesh of many pieces, each in a colour of its own
        sealed class Pile
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> Uv = new List<Vector2>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<int> T = new List<int>();

            public int Point(Vector3 v, Vector3 n, Vector2 uv, Color c)
            {
                V.Add(v);
                N.Add(n);
                Uv.Add(uv);
                C.Add(c);
                return V.Count - 1;
            }

            /// <summary>Surface `sub` of `mesh`, moved by `to`, in `c`.</summary>
            public void Add(Mesh mesh, int sub, Matrix4x4 to, Color c)
            {
                Vector3[] v = mesh.vertices, n = mesh.normals;
                Vector2[] uv = mesh.uv;
                var at = new Dictionary<int, int>();
                foreach (int i in mesh.GetTriangles(sub))
                {
                    if (!at.TryGetValue(i, out int k))
                        at[i] = k = Point(to.MultiplyPoint3x4(v[i]), to.MultiplyVector(n[i]).normalized, uv[i], c);
                    T.Add(k);
                }
            }
        }

        static Matrix4x4 Placed(Vector3 godot, float yaw) =>
            Matrix4x4.TRS(GodotVec.ToUnity(godot), Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(yaw * Mathf.Deg2Rad), 0f), Vector3.one);

        void BuildNear()
        {
            Near = new GameObject("Near");
            Near.transform.SetParent(Root.transform, false);
            var kit = new MapKit();
            var box = PropMesh(kit, "container_open");
            if (box.mesh == null)
                return;                                     // (no prop: bare ground, as it was)
            Matrix4x4 stands = Placed(NEAR_AT, NEAR_YAW);
            Pile paint = new Pile(), goods = new Pile(), light = new Pile();
            for (int k = 0; k < box.names.Length; k++)
            {
                string of = GStr.ToLower(box.names[k]);
                bool painted = of.IndexOf("paint", StringComparison.Ordinal) >= 0, wood = of.IndexOf("wood", StringComparison.Ordinal) >= 0;
                (painted ? paint : goods).Add(box.mesh, k, stands, painted ? Color.white : wood ? NEAR_BOARDS : of.IndexOf("rubber", StringComparison.Ordinal) >= 0 ? NEAR_SEAL : NEAR_STEEL);
                if (painted)
                    LightRoom(light, box.mesh, k, stands);
            }
            CloseRoom(paint, light, stands);
            var props = new Dictionary<string, (Mesh mesh, string[] names, Material[] own)>(StringComparer.Ordinal);
            foreach (var g in NEAR_GOODS)
            {
                if (!props.TryGetValue(g.file, out var prop))
                    props[g.file] = prop = PropMesh(kit, g.file);
                Matrix4x4 at = g.inside ? stands * Placed(g.at, g.yaw) : Placed(g.at, g.yaw);
                for (int k = 0; prop.mesh != null && k < prop.names.Length; k++)
                {
                    string of = GStr.ToLower(prop.names[k]);
                    Color c = of == "wood" ? NEAR_BOARDS : of == "wooddark" ? NEAR_FRAME : of == "paint" ? NEAR_DRUM : NEAR_STEEL;
                    goods.Add(prop.mesh, k, at, c);
                    if (g.inside)
                        LightGoods(light, prop.mesh, k, stands, Placed(g.at, g.yaw), c);
                }
            }
            LightTube(light, stands);

            Mesh walls = FlatMesh("NearPaint", paint.V, paint.N, paint.Uv, paint.C, paint.T);
            walls.RecalculateTangents();                    // (the paint's normal map)
            Part("NearPaint", Near.transform, walls, Std("NearPaint", NEAR_PAINT, 0.78f, 0.2f, Tex("container_paint"), Tex("corrugated_n"), 0.55f), Vector3.zero, Vector3.one);
            var own = MapMaterials.Standard(new MapMaterialDef { Key = "NearGoods", Roughness = 0.7f, Metallic = 0.1f, CullMode = 2, VertexColorAsAlbedo = true }, null, null);
            made.Add(own);
            Part("NearGoods", Near.transform, FlatMesh("NearGoods", goods.V, goods.N, goods.Uv, goods.C, goods.T), own, Vector3.zero, Vector3.one);
            Part("NearLight", Near.transform, FlatMesh("NearLight", light.V, light.N, light.Uv, light.C, light.T), Added("NearLight", null), Vector3.zero, Vector3.one);
            BuildNearGlow(stands);
            BuildNearShadows();
        }

        /// <summary>A material that adds its mesh's own colours to what is behind, out of the fog.</summary>
        Material Added(string name, Texture2D texture)
        {
            Material m = Unshaded(name, Color.white, true, texture);
            m.SetFloat("_UseVertexColor", 1f);
            return m;
        }

        /// <summary>What the lamp gives a surface of `paint` at `p` (the container's own space, Unity's) that faces `n`.</summary>
        static Color LampOn(Vector3 p, Vector3 n, Color paint)
        {
            float sum = 0f;
            foreach (float x in NEAR_LAMP_X)
            {
                Vector3 to = new Vector3(x, NEAR_LAMP_Y, 0f) - p;
                sum += (Mathf.Max(Vector3.Dot(to.normalized, n), 0f) * 0.8f + 0.2f) / Mathf.Max(to.sqrMagnitude, 0.3f);
            }
            Color lamp = NEAR_LAMP.linear, on = paint.linear;
            sum *= NEAR_LAMP_ENERGY / NEAR_LAMP_X.Length;
            return new Color(Mathf.Min(lamp.r * on.r * sum, 1f), Mathf.Min(lamp.g * on.g * sum, 1f), Mathf.Min(lamp.b * on.b * sum, 1f), 1f).gamma;
        }

        static bool InTheRoom(Vector3 p) =>
            Mathf.Abs(p.x) <= INSIDE_FRONT + 0.01f && Mathf.Abs(p.z) <= INSIDE_HALF + 0.07f && p.y > INSIDE_FLOOR - 0.13f && p.y < INSIDE_ROOF + 0.06f;

        // the lamp's light on the inner side of the container's own walls and roof: each triangle that looks into the room, in pieces
        static void LightRoom(Pile into, Mesh mesh, int sub, Matrix4x4 stands)
        {
            Vector3[] v = mesh.vertices, n = mesh.normals;
            int[] t = mesh.GetTriangles(sub);
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]], middle = (a + b + c) / 3f, faces = (n[t[i]] + n[t[i + 1]] + n[t[i + 2]]).normalized;
                if (!InTheRoom(a) || !InTheRoom(b) || !InTheRoom(c) || Vector3.Dot(faces, new Vector3(middle.x, INSIDE_ROOF * 0.6f, 0f) - middle) < 0.3f)
                    continue;
                LightPiece(into, a, b, c, n[t[i]], n[t[i + 1]], n[t[i + 2]], NEAR_PAINT, stands);
            }
        }

        static void LightPiece(Pile into, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Color paint, Matrix4x4 stands)
        {
            float ab = (a - b).sqrMagnitude, bc = (b - c).sqrMagnitude, ca = (c - a).sqrMagnitude, most = Mathf.Max(ab, Mathf.Max(bc, ca));
            if (most > LIGHT_PIECE * LIGHT_PIECE)
            {
                if (most == ab)
                {
                    LightPiece(into, a, (a + b) * 0.5f, c, na, (na + nb).normalized, nc, paint, stands);
                    LightPiece(into, (a + b) * 0.5f, b, c, (na + nb).normalized, nb, nc, paint, stands);
                }
                else if (most == bc)
                {
                    LightPiece(into, a, b, (b + c) * 0.5f, na, nb, (nb + nc).normalized, paint, stands);
                    LightPiece(into, a, (b + c) * 0.5f, c, na, (nb + nc).normalized, nc, paint, stands);
                }
                else
                {
                    LightPiece(into, a, b, (c + a) * 0.5f, na, nb, (nc + na).normalized, paint, stands);
                    LightPiece(into, (c + a) * 0.5f, b, c, (nc + na).normalized, nb, nc, paint, stands);
                }
                return;
            }
            int P(Vector3 p, Vector3 n) => into.Point(stands.MultiplyPoint3x4(p + n * LIGHT_OFF), stands.MultiplyVector(n), Vector2.zero, LampOn(p, n, paint));
            int x = P(a, na), y = P(b, nb), z = P(c, nc);
            into.T.Add(x);
            into.T.Add(y);
            into.T.Add(z);
        }

        // its closed end (the prop is open at both) and the lamp's light on it and on the boards of the floor
        static void CloseRoom(Pile paint, Pile light, Matrix4x4 stands)
        {
            Flat(paint, light, new Vector3(INSIDE_BACK, INSIDE_FLOOR, -INSIDE_HALF), new Vector3(0f, 0f, 2f * INSIDE_HALF), new Vector3(0f, INSIDE_ROOF - INSIDE_FLOOR, 0f), Vector3.right, NEAR_PAINT, stands);
            Flat(null, light, new Vector3(INSIDE_BACK, INSIDE_FLOOR, -INSIDE_HALF), new Vector3(INSIDE_FRONT - 0.15f - INSIDE_BACK, 0f, 0f), new Vector3(0f, 0f, 2f * INSIDE_HALF), Vector3.up, NEAR_BOARDS, stands);
        }

        // a flat piece from `from` along `u` and `v`: into `paint` (its picture a metre a tile, as the prop's) and its light
        static void Flat(Pile paint, Pile light, Vector3 from, Vector3 u, Vector3 v, Vector3 faces, Color colour, Matrix4x4 stands)
        {
            Vector3 a = from, b = from + u, c = from + u + v, d = from + v;
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), faces) < 0f)
                (b, d) = (d, b);                            // (its face looks into the room)
            if (paint != null)
            {
                int P(Vector3 p) => paint.Point(stands.MultiplyPoint3x4(p), stands.MultiplyVector(faces), new Vector2(p.z, p.y), Color.white);
                int k = P(a);
                P(b);
                P(c);
                P(d);
                paint.T.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            LightPiece(light, a, b, c, faces, faces, faces, colour, stands);
            LightPiece(light, a, c, d, faces, faces, faces, colour, stands);
        }

        // the lamp's light on what stands in the room, on the sides that see the lamp
        static void LightGoods(Pile into, Mesh mesh, int sub, Matrix4x4 stands, Matrix4x4 placed, Color colour)
        {
            Vector3[] v = mesh.vertices, n = mesh.normals;
            int[] t = mesh.GetTriangles(sub);
            var lamp = new Vector3(0f, NEAR_LAMP_Y, 0f);
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = placed.MultiplyPoint3x4(v[t[i]]), b = placed.MultiplyPoint3x4(v[t[i + 1]]), c = placed.MultiplyPoint3x4(v[t[i + 2]]);
                Vector3 na = placed.MultiplyVector(n[t[i]]).normalized, nb = placed.MultiplyVector(n[t[i + 1]]).normalized, nc = placed.MultiplyVector(n[t[i + 2]]).normalized;
                Vector3 faces = (na + nb + nc).normalized;
                if (faces.y < -0.5f || (Vector3.Dot(faces, lamp - (a + b + c) / 3f) < 0f && faces.x < 0.3f))
                    continue;                               // (neither the lamp nor the camera sees it)
                LightPiece(into, a, b, c, na, nb, nc, colour, stands);
            }
        }

        // the tube itself
        static void LightTube(Pile into, Matrix4x4 stands)
        {
            Vector3 h = NEAR_TUBE_SIZE * 0.5f;
            for (int axis = 0; axis < 3; axis++)
                for (int way = -1; way <= 1; way += 2)
                {
                    Vector3 n = Vector3.zero, u = Vector3.zero, v = Vector3.zero;
                    n[axis] = way;
                    u[(axis + 1) % 3] = h[(axis + 1) % 3];
                    v[(axis + 2) % 3] = h[(axis + 2) % 3];
                    Vector3 middle = NEAR_TUBE_AT + Vector3.Scale(n, h);
                    int P(Vector3 p) => into.Point(stands.MultiplyPoint3x4(middle + p), stands.MultiplyVector(n), Vector2.zero, NEAR_TUBE);
                    int k = P(-u - v);
                    P(u - v);
                    P(u + v);
                    P(v - u);
                    AddQuad(into.T, into.V, k, stands.MultiplyVector(n));
                }
        }

        void BuildNearGlow(Matrix4x4 stands)
        {
            Texture2D glow = Tex("glow");
            if (glow == null)
                return;
            var p = new Pile();
            void Lay(Vector3 middle, Vector3 u, Vector3 v, Vector3 faces, Color c)
            {
                int k = p.Point(middle - u - v, faces, new Vector2(0f, 0f), c);
                p.Point(middle + u - v, faces, new Vector2(1f, 0f), c);
                p.Point(middle + u + v, faces, new Vector2(1f, 1f), c);
                p.Point(middle - u + v, faces, new Vector2(0f, 1f), c);
                AddQuad(p.T, p.V, k, faces);
            }
            Lay(stands.MultiplyPoint3x4(new Vector3(2.2f, 1.5f, 0f)), Vector3.right * NEAR_GLOW.x * 0.5f, Vector3.up * NEAR_GLOW.y * 0.5f, Vector3.back, NEAR_GLOW_COLOR);
            // (toward the camera's own foot, as the lamp's in the yard)
            Vector3 foot = stands.MultiplyPoint3x4(new Vector3(3.1f, 0f, 0f)), way = GodotVec.ToUnity(new Vector3(0f, 0f, CAM_DIST)) - foot;
            foot.y = way.y = 0f;
            way.Normalize();
            Lay(foot + way * 1.5f + new Vector3(0f, 0.018f, 0f), Vector3.Cross(Vector3.up, way) * NEAR_STREAK.x * 0.5f, way * NEAR_STREAK.y * 0.5f, Vector3.up, NEAR_STREAK_COLOR);
            Part("NearGlow", Near.transform, FlatMesh("NearGlow", p.V, p.N, p.Uv, p.C, p.T), Added("NearGlow", glow), Vector3.zero, Vector3.one);
        }

        // the soft shadow under all of it, as under the stacks
        void BuildNearShadows()
        {
            var p = new Pile();
            Color dark = STACK_SHADOW_COLOR, none = WithAlpha(STACK_SHADOW_COLOR, 0f);
            void Under(Vector3 at, float yaw, float x, float z, float past)
            {
                Matrix4x4 to = Placed(at, yaw);
                int k = p.V.Count;
                for (int ring = 0; ring < 2; ring++)
                    for (int i = 0; i < 4; i++)
                    {
                        float sx = i == 1 || i == 2 ? 1f : -1f, sz = i >= 2 ? 1f : -1f;
                        p.Point(to.MultiplyPoint3x4(new Vector3(sx * (x + ring * past), 0.014f, sz * (z + ring * past))), Vector3.up, Vector2.zero, ring == 0 ? dark : none);
                    }
                AddTri(p.T, p.V, k, k + 1, k + 2, Vector3.up);
                AddTri(p.T, p.V, k, k + 2, k + 3, Vector3.up);
                for (int i = 0; i < 4; i++)
                {
                    int i1 = (i + 1) % 4;
                    AddTri(p.T, p.V, k + i, k + i1, k + 4 + i1, Vector3.up);
                    AddTri(p.T, p.V, k + i, k + 4 + i1, k + 4 + i, Vector3.up);
                }
            }
            Under(NEAR_AT, NEAR_YAW, STACK_FALLBACK.x * 0.5f, STACK_FALLBACK.z * 0.5f, 0.7f);
            foreach (var g in NEAR_GOODS)
                if (!g.inside)
                    Under(g.at, g.yaw, g.file == "crate" ? 0.58f : 0.24f, g.file == "crate" ? 0.58f : 0.24f, 0.4f);
            Part("NearShadows", Near.transform, FlatMesh("NearShadows", p.V, p.N, p.Uv, p.C, p.T), ShadowMaterial(), Vector3.zero, Vector3.one);
        }

        /// <summary>Whether the place near him stands: he is alone, and no WARDROBE.</summary>
        void ShowNear(bool on)
        {
            if (Near != null && Near.activeSelf != on)
                Near.SetActive(on);
        }
    }
}
