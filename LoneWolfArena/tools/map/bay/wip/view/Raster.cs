// preview: view <data root> <plan> <out folder> ; plan lines: size W H SS | level g | cam x y z yawdeg pitchdeg fov | eye x y z yaw(radians of the game) pitch | snap name   (x z as on the map)
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Threading.Tasks; using UnityEngine; using WolfArena.Game.Bay;
static class View
{
    static int W = 1280, H = 576, SS = 1; static byte[] det; static float[][] detMip; static float[][] gr; static int gN; static byte[] rip; static int ripN;
    static float V4(Vector4 v, int i) => i == 0 ? v.x : i == 1 ? v.y : i == 2 ? v.z : v.w;
    static float[] lin = Enumerable.Range(0, 256).Select(i => new Color(i / 255f, 0, 0).linear.r).ToArray();
    static void Load(string root)
    {
        det = File.ReadAllBytes(root + "/Art/map/bay/bay_detail.bytes"); detMip = new float[9][];
        detMip[0] = new float[18 * 65536]; for (int l = 0; l < 18; l++) for (int k = 0; k < 65536; k++) detMip[0][l * 65536 + k] = det[(l > 15 ? l + 1 : l) * 65536 + k] / 255f;
        for (int m = 1; m < 9; m++) { int n = 256 >> m, p = n * 2; var a = new float[18 * n * n]; for (int l = 0; l < 18; l++) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { int o = l * p * p; a[l * n * n + y * n + x] = (detMip[m - 1][o + 2 * y * p + 2 * x] + detMip[m - 1][o + 2 * y * p + 2 * x + 1] + detMip[m - 1][o + (2 * y + 1) * p + 2 * x] + detMip[m - 1][o + (2 * y + 1) * p + 2 * x + 1]) / 4; } detMip[m] = a; }
        var g = File.ReadAllBytes("ground.raw"); gN = (int)Math.Sqrt(g.Length / 4); gr = new float[7][]; gr[0] = new float[g.Length];
        for (int y = 0; y < gN; y++) for (int x = 0; x < gN; x++) for (int k = 0; k < 4; k++) gr[0][((gN - 1 - y) * gN + x) * 4 + k] = k == 3 ? g[(y * gN + x) * 4 + 3] / 255f : lin[g[(y * gN + x) * 4 + k]];      // v up
        for (int m = 1; m < 7; m++) { int n = gN >> m, p = n * 2; var a = new float[n * n * 4]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) for (int k = 0; k < 4; k++) a[(y * n + x) * 4 + k] = (gr[m - 1][(2 * y * p + 2 * x) * 4 + k] + gr[m - 1][(2 * y * p + 2 * x + 1) * 4 + k] + gr[m - 1][((2 * y + 1) * p + 2 * x) * 4 + k] + gr[m - 1][((2 * y + 1) * p + 2 * x + 1) * 4 + k]) / 4; gr[m] = a; }
        rip = File.ReadAllBytes("ripple.raw"); ripN = (int)Math.Sqrt(rip.Length / 4);
    }
    static float Det(float u, float v, int l, float lod)
    {
        int m = Math.Clamp((int)(lod + .5f), 0, 8), n = 256 >> m; float x = u * n - .5f, y = v * n - .5f; int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y); float fx = x - xi, fy = y - yi; var a = detMip[m]; int o = l * n * n, k = n - 1;
        return (a[o + (yi & k) * n + (xi & k)] * (1 - fx) + a[o + (yi & k) * n + ((xi + 1) & k)] * fx) * (1 - fy) + (a[o + ((yi + 1) & k) * n + (xi & k)] * (1 - fx) + a[o + ((yi + 1) & k) * n + ((xi + 1) & k)] * fx) * fy;
    }
    static void Ground(float u, float v, float lod, Span<float> c)
    {
        int m = Math.Clamp((int)(lod + .5f), 0, 6), n = gN >> m; float x = Math.Clamp(u * n - .5f, 0, n - 1.01f), y = Math.Clamp(v * n - .5f, 0, n - 1.01f); int xi = (int)x, yi = (int)y; float fx = x - xi, fy = y - yi; var a = gr[m];
        for (int k = 0; k < 4; k++) c[k] = (a[(yi * n + xi) * 4 + k] * (1 - fx) + a[(yi * n + xi + 1) * 4 + k] * fx) * (1 - fy) + (a[((yi + 1) * n + xi) * 4 + k] * (1 - fx) + a[((yi + 1) * n + xi + 1) * 4 + k] * fx) * fy;
    }
    static void Rip(float u, float v, Span<float> c) { float x = u * ripN - .5f, y = v * ripN - .5f; int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y), k = ripN - 1; float fx = x - xi, fy = y - yi; for (int i = 0; i < 4; i++) c[i] = ((rip[((yi & k) * ripN + (xi & k)) * 4 + i] * (1 - fx) + rip[((yi & k) * ripN + ((xi + 1) & k)) * 4 + i] * fx) * (1 - fy) + (rip[(((yi + 1) & k) * ripN + (xi & k)) * 4 + i] * (1 - fx) + rip[(((yi + 1) & k) * ripN + ((xi + 1) & k)) * 4 + i] * fx) * fy) / 255f; }
    static float[][][] pics; static int[] pw, ph;
    static void LoadPics() { pics = new float[2][][]; pw = new int[2]; ph = new int[2]; for (int i = 0; i < 2; i++) { var raw = File.ReadAllBytes(i == 0 ? "props.raw" : "plants.raw"); int w = 2048, h = i == 0 ? 2048 : 1024, n = i == 0 ? 3 : 4; pw[i] = w; ph[i] = h; pics[i] = new float[9][]; var a = new float[w * h * 4]; for (int p = 0; p < w * h; p++) for (int k = 0; k < 4; k++) a[p * 4 + k] = k == 3 ? (n == 4 ? raw[p * n + 3] / 255f : 1) : lin[raw[p * n + k]]; pics[i][0] = a; for (int m = 1; m < 9; m++) { int W2 = w >> m, H2 = h >> m; var b = new float[W2 * H2 * 4]; var q = pics[i][m - 1]; for (int y = 0; y < H2; y++) for (int x = 0; x < W2; x++) { float s = 0; for (int e = 0; e < 4; e++) s += q[((2 * y + e / 2) * W2 * 2 + 2 * x + e % 2) * 4 + 3]; for (int k = 0; k < 4; k++) { float v = 0; for (int e = 0; e < 4; e++) { int o = ((2 * y + e / 2) * W2 * 2 + 2 * x + e % 2) * 4; v += q[o + k]; } b[(y * W2 + x) * 4 + k] = v / 4; } } if (n == 4) { float Cover(float[] c, float f) { int g = 0; for (int p = 3; p < c.Length; p += 4) if (c[p] * f > .45f) g++; return g / (c.Length / 4f); } float want = Cover(a, 1), lo = .5f, hi = 4; for (int e = 0; e < 12; e++) { float mid = (lo + hi) / 2; if (Cover(b, mid) < want) lo = mid; else hi = mid; } for (int p = 3; p < b.Length; p += 4) b[p] = MathF.Min(1, b[p] * lo); } pics[i][m] = b; } } }
    static float Pic(int i, float u, float v, float lod, int k) { int m = Math.Clamp((int)(lod + .5f), 0, 8), w = pw[i] >> m, h = ph[i] >> m; float x = Math.Clamp(u * w - .5f, 0, w - 1.01f), y = Math.Clamp((1 - v) * h - .5f, 0, h - 1.01f); int xi = (int)x, yi = (int)y; float fx = x - xi, fy = y - yi; var a = pics[i][m]; int o = (yi * w + xi) * 4 + k; return (a[o] * (1 - fx) + a[o + 4] * fx) * (1 - fy) + (a[o + w * 4] * (1 - fx) + a[o + w * 4 + 4] * fx) * fy; }
    static float Lod(float[] T, int i, float z, float u, float v) { float ex = T[N] - T[0], ey = T[N + 1] - T[1], gx = T[2 * N] - T[0], gy = T[2 * N + 1] - T[1], dt = 1 / (ex * gy - gx * ey); float X(int k) { float e = T[N + k] - T[k], l = T[2 * N + k] - T[k]; return (e * gy - l * ey) * dt; } float Y(int k) { float e = T[N + k] - T[k], l = T[2 * N + k] - T[k]; return (l * ex - e * gx) * dt; } float ux = (X(3) - u * X(2)) * z * pw[i], uy = (Y(3) - u * Y(2)) * z * pw[i], vx = (X(4) - v * X(2)) * z * ph[i], vy = (Y(4) - v * Y(2)) * z * ph[i]; return MathF.Log2(MathF.Max(1e-3f, MathF.Max(MathF.Sqrt(ux * ux + vx * vx), MathF.Sqrt(uy * uy + vy * vy)))); }
    static Vector4 Get(Material m, string n) => m.V.TryGetValue(n, out var v) ? v : default;
    static Vector4 Or(Material m, string n, string o) => m.V.TryGetValue(n, out var v) ? v : m.V[o];
    static float Sat(float f) => f < 0 ? 0 : f > 1 ? 1 : f;
    static void Show(Span<float> c, Span<float> fog, float haze)
    {
        for (int k = 0; k < 3; k++) { float l = Sat(c[k] + (fog[k] - c[k]) * haze), s = MathF.Sqrt(l); c[k] = MathF.Max(s * (.56829f * s + 1.49097f) - .07398f, 0) / (s * (.94658f * s + .43932f) + 1); }
        float grey = (c[0] + c[1] + c[2]) * (1.06f * (1 - 1.05f) / 3) + .5f - .5f * 1.06f; for (int k = 0; k < 3; k++) c[k] = Sat(c[k] * 1.06f * 1.05f + grey);
    }
    sealed class Tri { public float[] a; public int kind; public Material m; }      // 3 corners x (sx, sy, 1/z, attributes / z ...)
    const int N = 17;                                                              // sx sy iz | uv4 | paint3 | light3 | pos3 | haze
    static void Main(string[] arg)
    {
        Resources.Root = arg[0]; Load(arg[0]); LoadPics(); var clock_ = System.Diagnostics.Stopwatch.StartNew(); var world = new BayWorld(); world.Build(new GameObject("top").transform); Console.WriteLine("built in " + clock_.ElapsedMilliseconds + " ms, bytes " + GC.GetTotalAllocatedBytes() / 1000000 + " MB"); int level = 2;
        var camera = new GameObject("cam").AddComponent<Camera>(); typeof(BayWorld).GetField("camera", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(world, camera);
        Console.WriteLine("corners " + world.Corners + " = " + world.Corners * 28 / 1000000f + " MB"); Console.WriteLine("pieces " + world.Pieces + " triangles " + world.Triangles); Vector3 at = default; float yaw = 0, pitch = 0, fov = 60;
        foreach (string line in File.ReadAllLines(arg[1]))
        {
            var a = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (a.Length == 0) continue; float F(int i) => float.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture);
            if (a[0] == "size") { W = (int)F(1); H = (int)F(2); SS = (int)F(3); }
            else if (a[0] == "level") level = (int)F(1);
            else if (a[0] == "cam") { at = new Vector3(F(1), F(2), -F(3)); yaw = F(4) * MathF.PI / 180; pitch = F(5) * MathF.PI / 180; fov = a.Length > 6 ? F(6) : 60; }
            else if (a[0] == "place") { float y = F(4); at = new Vector3(F(1), F(2) + 1.6f, -F(3)); yaw = MathF.Atan2(-MathF.Sin(y), MathF.Cos(y)); pitch = -F(5); fov = 60; at += new Vector3(-MathF.Sin(yaw), 0, -MathF.Cos(yaw)) * 2.4f + new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)) * .5f + Vector3.up * .25f; }
            else if (a[0] == "count") for (int lv = 0; lv < 4; lv++) Count(world, camera, lv);
            else if (a[0] == "snap") { camera.transform.position = at; world.ApplyQuality(level); Draw(world, at, yaw, pitch, fov, level, arg[2] + "/" + a[1]); }
        }
    }
    // what BayWorldTests measures: the renderers whose box is in view from forty places, eight ways each
    static void Count(BayWorld world, Camera camera, int level)
    {
        world.ApplyQuality(level); var near = world.GetType().GetMethod("Near", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); var map = world.Map;
        var box = new Dictionary<GameObject, (Mesh, Vector3, Vector3)>(); int most = 0, tri = 0; string where = "", what = "", triWhat = ""; float far = BayWorld.FAR[level];
        for (int i = 0; i < 40; i++)
        {
            var p = map.Places[i % map.Places.Length]; float a = i * 73f; Vector3 at = i < 20 ? new Vector3(p.X + 18f * Mathf.Sin(a), p.Field >= 0 && i < 9 ? 10.5f : 5f, -p.Z + 18f * Mathf.Cos(a)) : new Vector3(map.Landings[i - 20].X, map.Landings[i - 20].Y + 1.6f, -map.Landings[i - 20].Z);
            camera.transform.position = at; near.Invoke(world, new object[] { true });
            for (int turn = 0; turn < 8; turn++)
            {
                float y = turn * 45 * MathF.PI / 180, d = 6 * MathF.PI / 180; Vector3 f = new Vector3(MathF.Sin(y) * MathF.Cos(d), -MathF.Sin(d), MathF.Cos(y) * MathF.Cos(d)), r = new Vector3(MathF.Cos(y), 0, -MathF.Sin(y)), u = Vector3.Cross(f, r); float th = MathF.Tan(30 * MathF.PI / 180), tw = th * 16 / 9;
                var planes = new[] { f, (f * tw + r).normalized, (f * tw - r).normalized, (f * th + u).normalized, (f * th - u).normalized }; int draws = 0, tris = 0; var by = new SortedDictionary<string, (int, int)>();
                foreach (var go in GameObject.All)
                {
                    var mr = go.GetComponent<MeshRenderer>(); var mf = go.GetComponent<MeshFilter>(); if (mr is null || !mr.enabled || mf is null || mf.sharedMesh is null) continue; var me = mf.sharedMesh;
                    if (!box.TryGetValue(go, out var b) || !ReferenceEquals(b.Item1, me) || go.name.StartsWith("At hand")) { Vector3 lo = new Vector3(9e9f, 9e9f, 9e9f), hi = lo * -1, g = go.transform.localScale, o = go.transform.localPosition; float yw = -go.transform.localRotation.e.y * MathF.PI / 180, c = MathF.Cos(yw), n = MathF.Sin(yw); foreach (var v in me.At) { var w = new Vector3(v.x * g.x * c - v.z * g.z * n, v.y * g.y, v.x * g.x * n + v.z * g.z * c) + o; lo = Vector3.Min(lo, w); hi = Vector3.Max(hi, w); } box[go] = b = (me, (lo + hi) * .5f, (hi - lo) * .5f); }
                    bool seen = true; for (int k = 0; k < 5 && seen; k++) { var n = planes[k]; if (Vector3.Dot(b.Item2 - at, n) + MathF.Abs(n.x) * b.Item3.x + MathF.Abs(n.y) * b.Item3.y + MathF.Abs(n.z) * b.Item3.z < 0) seen = false; } if (!seen) continue;
                    float nearest = Vector3.Dot(b.Item2 - at, f) - MathF.Abs(f.x) * b.Item3.x - MathF.Abs(f.y) * b.Item3.y - MathF.Abs(f.z) * b.Item3.z, end = go.layer == WolfArena.Game.Layers.Roof ? 620 : far; if (nearest > end) continue;
                    draws++; tris += me.tris.Length / 3; string kind = go.name.Split(' ')[0]; by.TryGetValue(kind, out var e_); by[kind] = (e_.Item1 + 1, e_.Item2 + me.tris.Length / 3);
                }
                string txt = string.Join(" ", by.Select(k => k.Key + " " + k.Value.Item1 + "/" + k.Value.Item2)); if (draws > most) { most = draws; where = i + " turned " + turn * 45; what = txt; } if (tris > tri) { tri = tris; triWhat = txt; }
            }
        }
        Console.WriteLine("level " + level + ": " + most + " draws at " + where + ": " + what); Console.WriteLine("   most triangles " + tri + ": " + triWhat);
    }
    static void Draw(BayWorld world, Vector3 at, float yaw, float pitch, float fov, int level, string file)
    {
        int w = W * SS, h = H * SS; float f = h / 2f / MathF.Tan(fov * MathF.PI / 360), far = BayWorld.FAR[level]; const float near = .08f;
        Vector3 fwd = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), -MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch)), right = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)), up = Vector3.Cross(fwd, right);
        world.GetType().GetMethod("Near", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(world, new object[] { true }); Vector4 fogc = Shader.G["_WorldFogColor"], fogp = Shader.G["_WorldFogParams"]; var tris = new List<(float[] a, int kind, Material m)>();
        int draws = 0, count = 0;
        foreach (GameObject go in GameObject.All)
        {
            var mr = go.GetComponent<MeshRenderer>(); if (mr is null || !mr.enabled) continue; Mesh me = go.GetComponent<MeshFilter>().sharedMesh; Material mat = mr.sharedMaterial; Vector3 off = go.transform.localPosition; string sh = mat.shader.name;
            int kind = sh == "BayWater" ? 1 : sh == "BayFar" ? 2 : sh == "BayWorld" ? 0 : sh.EndsWith("BayProps") ? (mat.V.ContainsKey("_LEAVES") ? 5 : 4) : 3; if (kind == 3 || me == null) continue; Vector4 range = default, eye = default; if (kind > 3) { range = Get(mat, "_Range"); eye = Shader.G["_BayEye"]; } Vector3 big = go.transform.localScale; float ya_ = -go.transform.localRotation.e.y * MathF.PI / 180, cr = MathF.Cos(ya_), sr = MathF.Sin(ya_); Vector3 Put(Vector3 v) => kind < 4 ? v + off : new Vector3(v.x * big.x * cr - v.z * big.z * sr, v.y * big.y, v.x * big.x * sr + v.z * big.z * cr) + off;
            if (go.name.StartsWith("Small ")) { Vector3 c = default; foreach (var v in me.At) c += v; c = c / me.At.Length + off - at; if (c.x * c.x + c.z * c.z > MathF.Pow(BayWorld.SMALL[level] + BayWorld.SMALL_PIECE * .4f, 2)) continue; }
            float end = kind == 2 ? 620 : far; bool seen = false; int before = tris.Count; Vector4 U = default, S = default, D = default, Su = default, Wy = default; if (kind == 0 || kind > 3) { U = Get(mat, "_Up"); S = Get(mat, "_Side"); D = Get(mat, "_Down"); Su = Get(mat, "_Sun"); Wy = Get(mat, "_SunWay"); }
            var P = new float[3 * N]; var poly = new float[7 * N];
            for (int t = 0; t < me.tris.Length; t += 3)
            {
                Vector3 p0 = Put(me.At[me.tris[t]]), p1 = Put(me.At[me.tris[t + 1]]), p2 = Put(me.At[me.tris[t + 2]]); if (kind != 5 && Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), at - p0) <= 0) continue;
                if (kind > 3) { int q = me.tris[t]; float ax = me.Middle[2 * q] / 65535f * 400 - 200 - eye.x, az = me.Middle[2 * q + 1] / 65535f * 400 - 200 - eye.y, dd = ax * ax + az * az, w_ = me.Reach[q] / 127f, reach = 1 + 3 * MathF.Abs(w_), fr = (w_ < 0 ? range.y : range.x) * reach, to = range.z * reach; if (dd < fr * fr || dd >= to * to) continue; }
                float z0 = Vector3.Dot(p0 - at, fwd), z1 = Vector3.Dot(p1 - at, fwd), z2 = Vector3.Dot(p2 - at, fwd); if (z0 < near && z1 < near && z2 < near) continue; if (z0 > end && z1 > end && z2 > end) continue;
                for (int i = 0; i < 3; i++)
                {
                    int q = me.tris[t + i]; Vector3 p = i == 0 ? p0 : i == 1 ? p1 : p2, d = p - at; int o = i * N; P[o] = Vector3.Dot(d, right); P[o + 1] = Vector3.Dot(d, up); P[o + 2] = i == 0 ? z0 : i == 1 ? z1 : z2; P[o + 13] = p.x; P[o + 14] = p.y; P[o + 15] = p.z; P[o + 16] = 0;
                    if (kind > 3) { var uv = me.Uv[q]; P[o + 3] = uv.x; P[o + 4] = uv.y; Vector3 nn = me.Normal[q], n = new Vector3(nn.x * cr - nn.z * sr, nn.y, nn.x * sr + nn.z * cr).normalized; float s = Sat(n.x * Wy.x + n.y * Wy.y + n.z * Wy.z), ay = MathF.Abs(n.y); for (int k = 0; k < 3; k++) P[o + 10 + k] = V4(S, k) + ((n.y > 0 ? V4(U, k) : V4(D, k)) - V4(S, k)) * ay + V4(Su, k) * s; P[o + 16] = 1 - .36f * Sat((p.y - 14) * .12f); }
                    else if (kind == 0) { var uv = me.Uv[q]; P[o + 3] = uv.x; P[o + 4] = uv.y; P[o + 5] = uv.z; P[o + 6] = uv.w > .5f && uv.w < 1.5f ? 1 : 0; var c = me.Paint[q]; P[o + 7] = lin[c.r]; P[o + 8] = lin[c.g]; P[o + 9] = lin[c.b]; Vector3 n = me.Normal[q]; float s = Sat(n.x * Wy.x + n.y * Wy.y + n.z * Wy.z), ay = MathF.Abs(n.y), ca = c.a / 255f; for (int k = 0; k < 3; k++) P[o + 10 + k] = (V4(S, k) + ((n.y > 0 ? V4(U, k) : V4(D, k)) - V4(S, k)) * ay + V4(Su, k) * s) * ca; P[o + 16] = 1 - .36f * Sat((p.y - 14) * .12f); if (uv.w > 1.5f) { P[o + 10] = 2.2f; P[o + 11] = 2; P[o + 12] = 1.8f; } }
                    else if (kind == 2) { var c = me.Paint[q]; float ny = me.Normal[q].y, dxz = MathF.Sqrt((p.x - at.x) * (p.x - at.x) + (p.z - at.z) * (p.z - at.z)), fr = Sat((dxz - 200) * .0045f); bool hill = p.x * p.x + p.z * p.z > 62500; float mist = hill ? Sat(1 - p.y * .05f) : Sat((20 - p.y) * .16f), most = .62f + .12f * MathF.Max(fr, hill ? 1 : 0); for (int k = 0; k < 3; k++) P[o + 7 + k] = lin[k == 0 ? c.r : k == 1 ? c.g : c.b] * (.62f + .2f * ny); P[o + 16] = MathF.Max(most, mist); }
                }
                int m = 0; for (int i = 0; i < 3; i++) { int j = (i + 1) % 3; float zi = P[i * N + 2], zj = P[j * N + 2]; if (zi >= near) { Array.Copy(P, i * N, poly, m * N, N); m++; } if (zi >= near != zj >= near) { float g = (near - zi) / (zj - zi); for (int k = 0; k < N; k++) poly[m * N + k] = P[i * N + k] + (P[j * N + k] - P[i * N + k]) * g; m++; } }
                for (int i = 0; i < m; i++) { int o = i * N; float iz = 1 / poly[o + 2]; for (int k = 3; k < N; k++) poly[o + k] *= iz; poly[o] = w / 2f + poly[o] * iz * f; poly[o + 1] = h / 2f - poly[o + 1] * iz * f; poly[o + 2] = iz; }
                for (int i = 1; i + 1 < m; i++) { var T = new float[3 * N]; Array.Copy(poly, 0, T, 0, N); Array.Copy(poly, i * N, T, N, N); Array.Copy(poly, (i + 1) * N, T, 2 * N, N); if (MathF.Max(T[0], MathF.Max(T[N], T[2 * N])) < 0 || MathF.Min(T[0], MathF.Min(T[N], T[2 * N])) > w || MathF.Max(T[1], MathF.Max(T[N + 1], T[2 * N + 1])) < 0 || MathF.Min(T[1], MathF.Min(T[N + 1], T[2 * N + 1])) > h) continue; tris.Add((T, kind, mat)); seen = true; }
            }
            if (seen) { draws++; count += me.tris.Length / 3; }
        }
        var img = new float[w * h * 3]; var depth = new float[w * h]; const int BAND = 24;
        Parallel.For(0, (h + BAND - 1) / BAND, new ParallelOptions { MaxDegreeOfParallelism = 3 }, b =>
        {
            int ya = b * BAND, yb = Math.Min(h, ya + BAND); Span<float> c = stackalloc float[3], g = stackalloc float[4], fg = stackalloc float[3] { fogc.x, fogc.y, fogc.z }, A = stackalloc float[N], r1 = stackalloc float[4], r2 = stackalloc float[4];
            for (int y = ya; y < yb; y++) for (int x = 0; x < w; x++) { Vector3 d = (fwd + right * ((x + .5f - w / 2f) / f) + up * ((h / 2f - y - .5f) / f)).normalized; Sky(d, c); Show(c, fg, 0); for (int k = 0; k < 3; k++) img[(y * w + x) * 3 + k] = c[k]; }
            var hit = new int[w * (yb - ya)]; var bu = new float[w * (yb - ya)]; var bv = new float[w * (yb - ya)]; Array.Fill(hit, -1);
            for (int ti = 0; ti < tris.Count; ti++)
            {
                var T = tris[ti].a; float x0 = T[0], y0 = T[1], x1 = T[N], y1 = T[N + 1], x2 = T[2 * N], y2 = T[2 * N + 1]; float miny = MathF.Min(y0, MathF.Min(y1, y2)), maxy = MathF.Max(y0, MathF.Max(y1, y2)); if (maxy < ya || miny > yb) continue;
                float det_ = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0); if (MathF.Abs(det_) < 1e-9f) continue; float inv = 1 / det_; int X0 = Math.Max(0, (int)MathF.Min(x0, MathF.Min(x1, x2))), X1 = Math.Min(w - 1, (int)MathF.Max(x0, MathF.Max(x1, x2))), Y0 = Math.Max(ya, (int)miny), Y1 = Math.Min(yb - 1, (int)maxy);
                for (int y = Y0; y <= Y1; y++)
                {
                    float py = y + .5f - y0;
                    for (int x = X0; x <= X1; x++)
                    {
                        float px = x + .5f - x0, u = (px * (y2 - y0) - (x2 - x0) * py) * inv, v = ((x1 - x0) * py - px * (y1 - y0)) * inv; if (u < 0 || v < 0 || u + v > 1) continue; float iz = T[2] + (T[N + 2] - T[2]) * u + (T[2 * N + 2] - T[2]) * v; int o = y * w + x; if (iz <= depth[o]) continue; if (tris[ti].kind != 2 && 1 / iz > far) continue; if (tris[ti].kind == 5) { float uu = (T[3] + (T[N + 3] - T[3]) * u + (T[2 * N + 3] - T[3]) * v) / iz, vv = (T[4] + (T[N + 4] - T[4]) * u + (T[2 * N + 4] - T[4]) * v) / iz; if (Pic(1, uu, vv, Lod(T, 1, 1 / iz, uu, vv), 3) < .45f) continue; } depth[o] = iz; int q = (y - ya) * w + x; hit[q] = ti; bu[q] = u; bv[q] = v;
                    }
                }
            }
            for (int q = 0; q < hit.Length; q++)
            {
                int ti = hit[q]; if (ti < 0) continue; var (T, kind, mat) = tris[ti]; float u = bu[q], v = bv[q]; float iz = T[2] + (T[N + 2] - T[2]) * u + (T[2 * N + 2] - T[2]) * v, z = 1 / iz; for (int k = 3; k < N; k++) A[k] = (T[k] + (T[N + k] - T[k]) * u + (T[2 * N + k] - T[k]) * v) * z;
                Vector3 p = new Vector3(A[13], A[14], A[15]); float dist = (p - at).magnitude, t = Sat(dist * fogp.y - fogp.x * fogp.y), haze = t * t * (3 - 2 * t) * fogp.w;
                if (kind == 0)
                {
                    float ex = T[N] - T[0], ey = T[N + 1] - T[1], gx = T[2 * N] - T[0], gy = T[2 * N + 1] - T[1], dt = 1 / (ex * gy - gx * ey); float Dx(int k) { float e = T[N + k] - T[k], l = T[2 * N + k] - T[k]; return (e * gy - l * ey) * dt; } float Dy(int k) { float e = T[N + k] - T[k], l = T[2 * N + k] - T[k]; return (l * ex - e * gx) * dt; }
                    float ux = (Dx(3) - A[3] * Dx(2)) * z, uy = (Dy(3) - A[3] * Dy(2)) * z, vx = (Dx(4) - A[4] * Dx(2)) * z, vy = (Dy(4) - A[4] * Dy(2)) * z, ra = MathF.Sqrt(ux * ux + vx * vx), rb = MathF.Sqrt(uy * uy + vy * vy), rho = MathF.Max(MathF.Max(ra, rb) / 2, MathF.Min(ra, rb)) * 256; float grain = Det(A[3], A[4], (int)(A[5] + .5f), MathF.Log2(MathF.Max(rho, 1e-4f)));
                    if (A[6] > .5f) { float wx = (Dx(13) - A[13] * Dx(2)) * z, wy = (Dy(13) - A[13] * Dy(2)) * z, zx = (Dx(15) - A[15] * Dx(2)) * z, zy = (Dy(15) - A[15] * Dy(2)) * z; float r = MathF.Max(MathF.Sqrt(wx * wx + zx * zx), MathF.Sqrt(wy * wy + zy * zy)) * gN / 400 / 2; Ground(p.x * .0025f + .5f, p.z * .0025f + .5f, MathF.Log2(MathF.Max(r, 1e-4f)), g); } else { g[0] = A[7]; g[1] = A[8]; g[2] = A[9]; }
                    float wet = A[6] > .5f && mat.V.ContainsKey("_WetCloud") ? Sat((g[3] + (.75f - grain) * .8f - .5f) * 6) : 0, along = 1 - Sat((at.y - p.y) / dist), mirror = wet * (.10f + .76f * along * along * along); float hx = (at.x - p.x) / dist, hz = (at.z - p.z) / dist; Vector4 wv = Get(mat, "_SunWay"), wc = Get(mat, "_WetCloud"), wh = Get(mat, "_WetHigh"), wl = Get(mat, "_WetLow"), gt = Get(mat, "_Glint"); float hy = MathF.Max(at.y - p.y, 0) / dist, cl = Sat((Cloud(-hx / (hy + .17f) * .105f, -hz / (hy + .17f) * .105f) - .42f) * 4) * Sat(1.6f - 1.5f * along); float sun = Sat(-(hx * wv.x + hz * wv.z) * 1.35f);
                    for (int k = 0; k < 3; k++) { float dry = g[k] * grain * (1.45f - .5f * wet) * A[10 + k], shine = V4(wh, k) + (V4(wl, k) - V4(wh, k)) * along * along; shine += (V4(wc, k) - shine) * cl + V4(gt, k) * sun * sun * sun * along; c[k] = dry + (shine - dry) * mirror; } Show(c, fg, haze * A[16]);
                }
                else if (kind > 3)
                {
                    float lod = Lod(T, kind - 4, z, A[3], A[4]); for (int k = 0; k < 3; k++) c[k] = Pic(kind - 4, A[3], A[4], lod, k) * A[10 + k]; Show(c, fg, haze * A[16]);
                }
                else if (kind == 1)
                {
                    Vector4 mud = mat.V["_Mud"], deep = Or(mat, "_Deep", "_Mud"), wv = Get(mat, "_SunWay"), wc = Or(mat, "_WetCloud", "_Sky"), wh = Or(mat, "_WetHigh", "_Sky"), wl = Or(mat, "_WetLow", "_Sky"), gt = Get(mat, "_Glint"); Vector3 view = (at - p) / dist; float qx = p.x, qz = p.z; Rip(qx / 3.3f, qz / 3.3f, r1); Rip((qx * .6f + qz * .8f) / 9.1f, (qx * .8f - qz * .6f) / 9.1f, r2); float calm = 1 / (1 + dist * dist / (900 * MathF.Max(view.y, .02f) * 6)); for (int k = 0; k < 4; k++) { r1[k] = .5f + (r1[k] - .5f) * calm; r2[k] = .5f + (r2[k] - .5f) * MathF.Min(1, calm * 2); } float sx = (r1[0] - .5f) * 1.1f + r2[1] - .5f, sz = (r1[1] - .5f) * 1.1f + r2[0] - .5f; float slant = Sat(1 - view.y + (sx * view.x + sz * view.z) * .42f), s3 = slant * slant * slant * .82f, gl = Sat((r1[2] + r2[2]) * .5f - .72f) * .34f, cl = Sat((Cloud((view.x / (MathF.Max(view.y, 0) + .17f) + sx * .9f) * -.105f, (view.z / (MathF.Max(view.y, 0) + .17f) + sz * .9f) * -.105f) - .42f) * 4) * Sat(1.75f - 1.5f * slant), sun = Sat(-(view.x * wv.x + view.z * wv.z) * 1.35f), gg = sun * sun * sun * (.35f + 3f * Sat(sx + sz)); if (level == 0) { cl = 0; gg = 0; }
                    for (int k = 0; k < 3; k++) { float m = V4(deep, k) + (V4(mud, k) - V4(deep, k)) * r2[3], sh_ = V4(wh, k) + (V4(wl, k) - V4(wh, k)) * slant * slant; sh_ += (V4(wc, k) - sh_) * cl; sh_ += V4(gt, k) * gg; c[k] = m + (sh_ - m) * s3 + gl; } Show(c, fg, haze);
                }
                else { for (int k = 0; k < 3; k++) c[k] = A[7 + k]; Show(c, fg, A[16]); }
                int o = (ya * w + q) * 3; img[o] = c[0]; img[o + 1] = c[1]; img[o + 2] = c[2];
            }
        });
        var outp = new byte[W * H * 3]; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) for (int k = 0; k < 3; k++) { float s = 0; for (int i = 0; i < SS; i++) for (int j = 0; j < SS; j++) s += img[((y * SS + i) * w + x * SS + j) * 3 + k]; outp[(y * W + x) * 3 + k] = (byte)(s / (SS * SS) * 255 + .5f); }
        File.WriteAllBytes(file + ".raw", outp); Console.WriteLine(Path.GetFileName(file) + " draws " + draws + " triangles " + count);
    }
    static float Step(float a, float b, float x) { x = Sat((x - a) / (b - a)); return x * x * (3 - 2 * x); }
    static float Cloud(float u, float v) { if (det.Length <= 16 * 65536) return 0; float x = u * 256 - .5f, y = v * 256 - .5f; int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y); float fx = x - xi, fy = y - yi; const int o = 16 * 65536; float P(int a, int b) => det[o + (b & 255) * 256 + (a & 255)] / 255f; return (P(xi, yi) * (1 - fx) + P(xi + 1, yi) * fx) * (1 - fy) + (P(xi, yi + 1) * (1 - fx) + P(xi + 1, yi + 1) * fx) * fy; }
    static void Sky(Vector3 d, Span<float> c)
    {
        if (RenderSettings.skybox is null) { Vector4 h0 = Shader.G["_WorldFogColor"]; float k0 = Sat(d.y * 1.8f); c[0] = h0.x + (.20f - h0.x) * k0; c[1] = h0.y + (.27f - h0.y) * k0; c[2] = h0.z + (.32f - h0.z) * k0; return; }
        var V = RenderSettings.skybox.V; Vector4 hz = V["_Haze"], tp = V["_Top"], bd = V["_Band"], li = V["_Light"], dk = V["_Dark"], sw = V["_SunWay"]; float e = Sat(d.y), sun = Sat((d.x * sw.x + d.z * sw.z) * .5f + .5f), px = d.x / (MathF.Max(d.y, 0) + .17f), pz = d.z / (MathF.Max(d.y, 0) + .17f);
        float n = Cloud(px * .105f, pz * .105f) * .64f + Cloud(px * .31f, pz * .31f) * .36f, q = Sat(e * 2.1f), t = q * (1.6f - .6f * q), cover = Step(.46f, .62f, n) * Sat(e * 7 - .25f) * .9f, dn = Step(.46f, .74f, n), b = Sat(1 - MathF.Abs(e - .085f) * 11); b = b * b * (3 - 2 * b) * (.22f + .78f * sun * sun);
        for (int k = 0; k < 3; k++) { float s = V4(hz, k) + (V4(tp, k) - V4(hz, k)) * t, cl = V4(li, k) + (V4(dk, k) - V4(li, k)) * dn; c[k] = s + (cl - s) * cover + V4(bd, k) * b; }
    }
}
