// What the led first round draws in the hall (Arena.Lesson.cs): a ring and a cross of chalk on the floor where the player shall walk,
// and a marigold arrowhead over it, or over the dummy's head. Two small meshes with the effects' own material: no light, no
// shadow, no texture.
using System;
using UnityEngine;

namespace WolfArena.Game
{
    public sealed class LessonMark
    {
        /// The chalk (cream) and the arrowhead (marigold), as written.
        public static readonly Color CHALK = new Color32(0xF3, 0xEB, 0xD8, 0xEB);
        public static readonly Color ARROW = new Color32(0xF0, 0xA2, 0x1C, 0xFF);
        /// The arrowhead's height over the mark and over the dummy's feet, and how far it dips once a second (m).
        public const float OVER_MARK = 1.25f, OVER_DUMMY = 2.3f, DIP = 0.12f;
        const float RING = 0.72f, WIDE = 0.11f, CROSS = 0.4f, FLOOR_GAP = 0.02f;
        const int PIECES = 36;

        static Mesh chalkMesh, arrowMesh;

        readonly GameObject chalk, arrow;
        Vector3 at;
        double t;

        public LessonMark(Transform parent)
        {
            chalk = Node(parent, "LessonChalk", Chalk(), Effects.Mat(CHALK, false));
            arrow = Node(parent, "LessonArrow", Arrow(), Effects.Mat(ARROW, false, null, true));
            Show(false, false, Vector3.zero);
        }

        public GameObject ChalkNode => chalk;
        public GameObject ArrowNode => arrow;

        /// The chalk at `place` (the arena's space) or the arrow alone over the dummy that stands there; neither: gone.
        public void Show(bool floor, bool head, Vector3 place)
        {
            chalk.SetActive(floor);
            arrow.SetActive(floor || head);
            chalk.transform.localPosition = place + Vector3.up * FLOOR_GAP;
            at = place + Vector3.up * (head ? OVER_DUMMY : OVER_MARK);
            arrow.transform.localPosition = at;
        }

        public void Tick(double delta)
        {
            if (!arrow.activeSelf)
                return;
            t += delta;
            arrow.transform.localPosition = at + Vector3.down * (DIP * Mathf.Abs(Mathf.Sin((float)(t * Math.PI))));
        }

        static GameObject Node(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return go;
        }

        // The ring as drawn by hand: its edges wander by a centimetre or two; then two strokes across.
        static Mesh Chalk()
        {
            if (chalkMesh != null)
                return chalkMesh;
            var points = new Vector3[PIECES * 2 + 8];
            var pieces = new int[PIECES * 6 + 12];
            var rng = new System.Random(7);
            for (int i = 0; i < PIECES; i++)
            {
                float a = i * 2f * Mathf.PI / PIECES, x = Mathf.Cos(a), z = Mathf.Sin(a);
                float inner = RING - WIDE + 0.03f * (float)rng.NextDouble(), outer = RING - 0.03f * (float)rng.NextDouble();
                points[i * 2] = new Vector3(x * inner, 0f, z * inner);
                points[i * 2 + 1] = new Vector3(x * outer, 0f, z * outer);
                int j = (i + 1) % PIECES;
                Quad(pieces, i * 6, i * 2, i * 2 + 1, j * 2 + 1, j * 2);
            }
            for (int k = 0; k < 2; k++)
            {
                Vector3 along = new Vector3(k == 0 ? 1f : -1f, 0f, 1f).normalized * CROSS, side = new Vector3(along.z, 0f, -along.x).normalized;
                int n = PIECES * 2 + k * 4;
                points[n] = -along - side * 0.05f;
                points[n + 1] = -along + side * 0.035f;
                points[n + 2] = along + side * 0.05f;
                points[n + 3] = along - side * 0.035f;
                Quad(pieces, PIECES * 6 + k * 6, n, n + 1, n + 2, n + 3);
            }
            return chalkMesh = Made("Lesson chalk", points, pieces);
        }

        // An arrowhead that points down, standing in the picture's plane (its material turns it to the camera).
        static Mesh Arrow()
        {
            if (arrowMesh != null)
                return arrowMesh;
            return arrowMesh = Made("Lesson arrow", new[]
            {
                new Vector3(0f, -0.2f), new Vector3(-0.24f, 0.14f), new Vector3(0f, 0.04f), new Vector3(0.24f, 0.14f),
            }, new[] { 0, 1, 2, 0, 2, 3 });
        }

        static void Quad(int[] to, int at, int a, int b, int c, int d)
        {
            to[at] = a;
            to[at + 1] = b;
            to[at + 2] = c;
            to[at + 3] = a;
            to[at + 4] = c;
            to[at + 5] = d;
        }

        static Mesh Made(string name, Vector3[] points, int[] pieces)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave, vertices = points, uv = new Vector2[points.Length], triangles = pieces };
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return m;
        }
    }
}
