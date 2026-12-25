// What lies on the ground on MONSOON BAY, seen: each thing a small card that turns to the camera over a soft ring of light in
// its kind's colour. All of them near the camera are one mesh and one draw (the shader of the lobby's small pictures), filled
// again in each frame from arrays made once; their pictures are the HUD's own, drawn side by side on one sheet at the start.
using System;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game.Bay
{
    sealed class BayLootView : IDisposable
    {
        const int MOST = 72, COLS = 4, ROWS = 6, RING = 21, BLOB = 22;
        const string ICONS = "Art/Hud/";
        static readonly string[] SMALL = { "v_mag", "v_medkit", "v_wall", "item_grenade", "v_vest", "v_helmet" };
        static readonly Color Common = new Color(0.95f, 0.92f, 0.85f), Good = new Color(0.31f, 0.85f, 0.8f), Best = new Color(1f, 0.69f, 0.16f),
            Rounds = new Color(0.86f, 0.8f, 0.62f), Kit = new Color(0.5f, 0.92f, 0.55f), Bags = new Color(0.83f, 0.68f, 0.46f), Frag = new Color(0.95f, 0.42f, 0.27f), Steel = new Color(0.5f, 0.76f, 0.98f);

        readonly BayLoot loot;
        readonly Mesh mesh;
        readonly Material material;
        readonly RenderTexture sheet;
        readonly Texture2D ring;
        readonly string[] guns;
        readonly Texture2D[] pictures;
        readonly GameObject go;
        readonly Vector3[] at = new Vector3[MOST * 8], uv = new Vector3[MOST * 8];
        readonly Color[] color = new Color[MOST * 8];
        readonly int[] near = new int[MOST];
        readonly float[] far = new float[MOST];
        int nearN, version = -1, shown = -1;
        float lookIn, seen = 50f;

        public int Shown => nearN;

        public BayLootView(BayLoot loot, Transform parent, bool light)
        {
            this.loot = loot;
            seen = light ? 38f : 52f;
            guns = new string[Weapons.DEFS.Count];
            int n = 0;
            foreach (string id in Weapons.DEFS.Keys)
                if (BayLoot.GunWorth(id) > 0 && n < 15)
                    guns[n++] = id;
            Array.Resize(ref guns, n);
            pictures = new Texture2D[COLS * ROWS];
            for (int i = 0; i < n; i++)
                pictures[i] = Resources.Load<Texture2D>(ICONS + Weapons.DEFS[guns[i]].Icon);
            for (int i = 0; i < SMALL.Length; i++)
                pictures[15 + i] = Resources.Load<Texture2D>(ICONS + SMALL[i]);
            pictures[RING] = ring = Ring();
            sheet = new RenderTexture(light ? 512 : 1024, light ? 256 : 512, 0, RenderTextureFormat.ARGB32) { name = "Bay loot", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Bilinear };
            Paint();
            material = new Material(Resources.Load<Shader>("LookFx")) { name = "Bay loot" };
            material.SetTexture("_Sheet", sheet);
            mesh = new Mesh { name = "Bay loot" };
            mesh.MarkDynamic();
            mesh.vertices = at;
            mesh.colors = color;
            mesh.SetUVs(0, uv);
            var tri = new ushort[MOST * 12];
            for (int q = 0; q < MOST * 2; q++)
            {
                int v = q * 4, t = q * 6;
                tri[t] = (ushort)v; tri[t + 1] = (ushort)(v + 1); tri[t + 2] = (ushort)(v + 2);
                tri[t + 3] = (ushort)v; tri[t + 4] = (ushort)(v + 2); tri[t + 5] = (ushort)(v + 3);
            }
            mesh.SetTriangles(tri, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f * BayMap.HALF);
            go = new GameObject("Loot");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // every picture on its place of the sheet, white on nothing
        void Paint()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;
            RenderTexture was = RenderTexture.active;
            RenderTexture.active = sheet;
            GL.Clear(false, true, new Color(1f, 1f, 1f, 0f));
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, sheet.width, sheet.height, 0f);
            float w = sheet.width / (float)COLS, h = sheet.height / (float)ROWS;
            for (int i = 0; i < pictures.Length; i++)
            {
                Texture2D p = pictures[i];
                if (p == null)
                    continue;
                float k = Mathf.Min((w - 4f) / p.width, (h - 4f) / p.height), pw = p.width * k, ph = p.height * k;
                Graphics.DrawTexture(new Rect(i % COLS * w + (w - pw) * 0.5f, i / COLS * h + (h - ph) * 0.5f, pw, ph), p);
            }
            GL.PopMatrix();
            RenderTexture.active = was;
            sheet.GenerateMips();
        }

        // a soft ring of light with a faint glow inside
        static Texture2D Ring()
        {
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "Bay loot ring" };
            var c = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float r = Mathf.Sqrt((x - 31.5f) * (x - 31.5f) + (y - 31.5f) * (y - 31.5f)) / 31.5f;
                    float a = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.09f, 2f)) + 0.32f * Mathf.Clamp01(1f - r);
                    c[y * N + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(a) * Mathf.Clamp01((1f - r) * 8f)));
                }
            t.SetPixels32(c);
            t.Apply(false, true);
            return t;
        }

        int Picture(in BayThing t)
        {
            if (t.Kind != BayKind.Gun)
                return 15 + (t.Kind == BayKind.Rounds ? 0 : t.Kind == BayKind.Medkit ? 1 : t.Kind == BayKind.Wall ? 2 : t.Kind == BayKind.Grenade ? 3 : t.Kind == BayKind.Vest ? 4 : 5);
            for (int i = 0; i < guns.Length; i++)
                if (ReferenceEquals(guns[i], t.Gun) || guns[i] == t.Gun)
                    return i;
            return 0;
        }

        /// <summary>The colour of a thing: a gun by its worth, armour by its level, the rest by its kind.</summary>
        public static Color Of(in BayThing t)
        {
            switch (t.Kind)
            {
                case BayKind.Gun: int w = BayLoot.GunWorth(t.Gun); return w >= 3 ? Best : w == 2 ? Good : Common;
                case BayKind.Rounds: return Rounds;
                case BayKind.Medkit: return Kit;
                case BayKind.Wall: return Bags;
                case BayKind.Grenade: return Frag;
                default: return t.Level >= 2 ? Best : Steel;
            }
        }

        /// <summary>One frame, seen from `camera`.</summary>
        public void Frame(Transform camera, float dt)
        {
            if (!sheet.IsCreated())
                Paint();                                        // (a phone may lose it while the app is away)
            Transform root = go.transform;
            Vector3 eye = root.InverseTransformPoint(camera.position);
            lookIn -= dt;
            if (lookIn <= 0f || version != loot.Version)
            {
                lookIn = 0.35f;
                version = loot.Version;
                Gather(eye);
            }
            Vector3 right = root.InverseTransformDirection(camera.right);
            right.y = 0f;
            right.Normalize();
            float time = Time.time;
            for (int k = 0; k < nearN; k++)
            {
                ref BayThing t = ref loot.Things[near[k]];
                var p = new Vector3(t.X, t.Y, -t.Z);
                float d = Vector3.Distance(p, eye), there = Mathf.Clamp01((seen - d) * 0.12f), big = 1f + Mathf.Min(d, 30f) * 0.022f;
                Color c = Of(t);
                bool gun = t.Kind == BayKind.Gun;
                Vector3 ground = p + new Vector3(0f, 0.05f, 0f);
                float r = (gun ? 0.52f : 0.36f) * big;
                Quad(k * 2, ground + new Vector3(-r, 0f, -r), ground + new Vector3(-r, 0f, r), ground + new Vector3(r, 0f, r), ground + new Vector3(r, 0f, -r), RING, true, c, 0.95f * there, 0.12f);
                float h = (gun ? 0.37f : 0.36f) * big, w = h * 1.5f * 2f;
                Vector3 mid = p + new Vector3(0f, 0.16f + h * 0.5f + 0.03f * Mathf.Sin(time * 2.2f + near[k]), 0f), up = new Vector3(0f, h * 0.5f, 0f), side = right * (w * 0.5f);
                Color white = Color.Lerp(c, Color.white, 0.35f);
                Quad(k * 2 + 1, mid - side - up, mid - side + up, mid + side + up, mid + side - up, Picture(t), false, white, there, 1f);
            }
            for (int k = nearN; k < shown; k++)
                for (int v = k * 8; v < k * 8 + 8; v++)
                    at[v] = Vector3.zero;
            shown = nearN;
            const MeshUpdateFlags still = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            mesh.SetVertices(at, 0, at.Length, still);
            mesh.SetColors(color, 0, color.Length, still);
            mesh.SetUVs(0, uv, 0, uv.Length, still);
        }

        void Quad(int q, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int picture, bool square, Color light, float there, float covers)
        {
            int v = q * 4;
            at[v] = a;
            at[v + 1] = b;
            at[v + 2] = c;
            at[v + 3] = d;
            light.a = there;
            color[v] = color[v + 1] = color[v + 2] = color[v + 3] = light;
            float w = 1f / COLS, h = 1f / ROWS, x = picture % COLS * w, y = 1f - (picture / COLS + 1) * h, in0 = 0f;
            if (square)                                          // (the ring stands in the middle of its place)
            {
                float share = h * sheet.height / (w * sheet.width);
                in0 = w * (1f - share) * 0.5f;
            }
            uv[v] = new Vector3(x + in0, y, covers);
            uv[v + 1] = new Vector3(x + in0, y + h, covers);
            uv[v + 2] = new Vector3(x + w - in0, y + h, covers);
            uv[v + 3] = new Vector3(x + w - in0, y, covers);
        }

        // the nearest MOST things that are there
        void Gather(Vector3 eye)
        {
            nearN = 0;
            for (int i = 0; i < loot.Count; i++)
            {
                ref BayThing t = ref loot.Things[i];
                if (!t.There)
                    continue;
                float dx = t.X - eye.x, dz = -t.Z - eye.z, d = dx * dx + dz * dz;
                if (d > seen * seen)
                    continue;
                int k = nearN < MOST ? nearN++ : MOST;
                if (k == MOST)
                {
                    if (far[MOST - 1] <= d)
                        continue;
                    k = MOST - 1;
                }
                for (; k > 0 && far[k - 1] > d; k--)
                {
                    far[k] = far[k - 1];
                    near[k] = near[k - 1];
                }
                far[k] = d;
                near[k] = i;
            }
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(material);
            UnityEngine.Object.Destroy(ring);
            sheet.Release();
            UnityEngine.Object.Destroy(sheet);
        }
    }
}
