// Guns lane: the picture of the page GUNS: one gun, close, with its own light, filmed by its own camera into one picture. The
// gun's shape and its two pictures are files of its own (Resources/Art/guns, made by LoneWolfArena/tools/guns): read when the
// gun is shown, gone when another is. Nothing here lives on when the page is closed.
using System;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.UI
{
    /// <summary>
    /// One gun turning over a dark wet plate. Show(id) reads it over the next frames (the shape and its colour, then the rest) and
    /// swaps it in; Step places it for this frame (nothing is allocated); Dispose frees all of it. Without a graphics device,
    /// or outside play, there is no picture (Film is null).
    /// </summary>
    public sealed class GunView : IDisposable
    {
        /// <summary>Resources.Load names: the shape, with _base and _mask its pictures.</summary>
        public const string FILES = "Art/guns/";
        /// <summary>Under the lobby's floor. (Not high above the halls as the results' hero: up there places come in steps of half a
        /// millimetre, more than a screw's head stands out.)</summary>
        public static readonly Vector3 HOME = new Vector3(0f, -90f, 0f);
        /// <summary>The picture's size, whatever the screen's (a bigger screen shows it a little softer).</summary>
        public const int FILM_W = 1000, FILM_H = 420;
        public const float FOV = 13f, EYE_DOWN = 7f;
        /// <summary>How much of the window's width and height a gun may fill, and where its middle hangs (from the bottom).</summary>
        public const float WIDE = 0.86f, HIGH = 0.74f, MIDDLE = 0.555f;
        /// <summary>The plate lies this share of the window's height under the gun.</summary>
        public const float GAP = 0.045f;
        /// <summary>How far down the plate still shows it (a share of the window's height).</summary>
        public const float DEEP = 0.24f;
        /// <summary>A gun just shown comes up out of the dark (s).</summary>
        public const double LIGHTS_UP_S = 0.35;

        static readonly int SHOWN = Shader.PropertyToID("_Shown"), FLOOR = Shader.PropertyToID("_Floor"),
            MIRROR = Shader.PropertyToID("_Mirror"), DEPTH = Shader.PropertyToID("_Depth"), WINDOW = Shader.PropertyToID("_Window");

        static readonly VertexAttributeDescriptor[] CORNER =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.UNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2),
        };
        const int HEAD = 36, CORNER_BYTES = 16;     // (tools/guns/pack_guns.py)
        const MeshUpdateFlags QUIET = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;

        GameObject root;
        Camera camera;
        Transform pivot, shape, below, belowPivot, belowShape;
        Material skin, wet, ground;
        MeshFilter gunMesh, wetMesh;
        Mesh mesh, back;
        Texture2D colour, mask;
        RenderTexture film;
        string wanted = "", next = "";
        Texture2D nextColour;
        Mesh nextMesh;
        Vector3 nextFull;
        int step;
        float floorAt;                  // the plate's place in the window, from the gun's middle (a share of its height)
        double light;

        /// <summary>The picture; null without one.</summary>
        public RenderTexture Film => film;

        public Camera Eye => camera;

        /// <summary>The gun that stands there now ("" none yet).</summary>
        public string Gun { get; private set; } = "";

        public GunTurn Turn { get; } = new GunTurn();

        /// <summary>A gun pixel's worth of turn: a finger across the gun's own length turns it half round.</summary>
        public double DegreesAWindow => 180.0 / Math.Max(0.2, Filled);

        /// <summary>The share of the window's width that the gun fills from the side.</summary>
        public double Filled { get; private set; } = WIDE;

        /// <summary>`id` from the next frames on (the one that is there stays until then).</summary>
        public void Show(string id)
        {
            wanted = id ?? "";
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !Application.isPlaying)
            {
                Gun = wanted;
                Turn.Start();
                return;
            }
            if (root == null)
                Build();
            DropNext();
            next = wanted;
            step = 0;
        }

        /// <summary>One frame: the next part of a gun on its way, then the gun, its reflection and the eye where they are now.</summary>
        public void Step(double delta)
        {
            if (next.Length != 0)
                Read();
            Turn.Step(Math.Min(delta, 0.1));
            if (root == null)
                return;
            light = Math.Min(1.0, light + delta / LIGHTS_UP_S);
            Place();
        }

        // ------------------------------------------------------------------ reading a gun

        void Read()
        {
            switch (step++)
            {
                case 0:
                    nextMesh = Shape(next, out nextFull);
                    if (nextMesh == null)
                        next = "";
                    break;
                case 1:
                    nextColour = Picture(next, "_base", false);
                    break;
                default:
                    Texture2D nextMask = Picture(next, "_mask", true);
                    Swap(nextMask);
                    break;
            }
        }

        void Swap(Texture2D nextMask)
        {
            Free(ref mesh);
            Free(ref colour);
            Free(ref mask);
            (mesh, colour, mask) = (nextMesh, nextColour, nextMask);
            (nextMesh, nextColour) = (null, null);
            Gun = next;
            next = "";
            gunMesh.sharedMesh = wetMesh.sharedMesh = mesh;
            foreach (Material m in new[] { skin, wet })
            {
                m.SetTexture("_Base", colour);
                m.SetTexture("_Mask", mask);
            }
            // (its corners' numbers run from 0 to 1 over its longest side)
            float longest = Mathf.Max(nextFull.x, Mathf.Max(nextFull.y, nextFull.z));
            shape.localPosition = belowShape.localPosition = -nextFull * 0.5f;
            shape.localScale = belowShape.localScale = Vector3.one * longest;
            Turn.Start();
            light = 0.0;
            // so near that it fills the window as far as it may, one way or the other
            float tall = Mathf.Max(nextFull.y / HIGH, nextFull.x / WIDE * FILM_H / FILM_W);
            float away = tall * 0.5f / Mathf.Tan(FOV * 0.5f * Mathf.Deg2Rad);
            Filled = nextFull.x / (tall * FILM_W / FILM_H);
            var down = Quaternion.Euler(EYE_DOWN, 0f, 0f);
            camera.transform.localPosition = down * new Vector3(0f, 0f, -away);
            camera.transform.localRotation = down;
            camera.nearClipPlane = Mathf.Max(0.05f, away - longest * 0.75f);
            camera.farClipPlane = away + longest * 0.9f;
            float floor = -nextFull.y * 0.5f - tall * GAP;
            below.localPosition = new Vector3(0f, 2f * floor, 0f);
            floorAt = floor * Mathf.Cos(EYE_DOWN * Mathf.Deg2Rad) / tall;
            skin.SetFloat(FLOOR, HOME.y + floor);
            wet.SetFloat(FLOOR, HOME.y + floor);
            wet.SetFloat(DEPTH, tall * DEEP);
        }

        // The shape in the file `id`, and the box it fills (m); null when there is none.
        static Mesh Shape(string id, out Vector3 full)
        {
            full = Vector3.one;
            var file = Resources.Load<TextAsset>(FILES + id);
            if (file == null)
                return null;
            var data = file.GetData<byte>();
            Mesh m = null;
            if (data.Length > HEAD && data[0] == 'G' && data[1] == 'U' && data[2] == 'N' && data[3] == '1')
            {
                var head = data.GetSubArray(0, HEAD);
                var whole = head.Reinterpret<int>(1);
                var parts = head.Reinterpret<float>(1);
                int corners = whole[1], indices = whole[2];
                full = new Vector3(parts[6], parts[7], parts[8]);
                if (data.Length == HEAD + corners * CORNER_BYTES + indices * 2)
                {
                    m = new Mesh { name = "Gun " + id };
                    m.SetVertexBufferParams(corners, CORNER);
                    m.SetVertexBufferData(data, HEAD, 0, corners * CORNER_BYTES, 0, QUIET);
                    m.SetIndexBufferParams(indices, IndexFormat.UInt16);
                    m.SetIndexBufferData(data, HEAD + corners * CORNER_BYTES, 0, indices * 2, QUIET);
                    m.SetSubMesh(0, new SubMeshDescriptor(0, indices), QUIET);
                    Vector3 box = full / Mathf.Max(full.x, Mathf.Max(full.y, full.z));
                    m.bounds = new Bounds(box * 0.5f, box);
                    m.UploadMeshData(true);
                }
            }
            Resources.UnloadAsset(file);
            return m;
        }

        static Texture2D Picture(string id, string part, bool linear)
        {
            var file = Resources.Load<TextAsset>(FILES + id + part);
            if (file == null)
                return null;
            var t = new Texture2D(4, 4, TextureFormat.RGB24, true, linear) { name = id + part, wrapMode = TextureWrapMode.Clamp };
            t.LoadImage(file.bytes, true);
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            Resources.UnloadAsset(file);
            return t;
        }

        // ------------------------------------------------------------------ the stage

        void Build()
        {
            root = new GameObject("GunView") { hideFlags = HideFlags.DontSave };
            root.transform.position = HOME;
            skin = new Material(Resources.Load<Shader>("GunShow")) { name = "Gun" };
            wet = new Material(skin) { name = "Gun in the wet plate" };
            wet.SetFloat(MIRROR, 1f);
            ground = new Material(Resources.Load<Shader>("GunGround")) { name = "Gun ground" };
            pivot = Child(root.transform, "Gun");
            shape = Child(pivot, "Shape");
            gunMesh = Drawn(shape, skin);
            below = Child(root.transform, "Below");
            below.localScale = new Vector3(1f, -1f, 1f);
            belowPivot = Child(below, "Gun");
            belowShape = Child(belowPivot, "Shape");
            wetMesh = Drawn(belowShape, wet);
            Transform far = Child(root.transform, "Ground");
            back = new Mesh { name = "Gun ground", vertices = new[] { new Vector3(-1f, -1f), new Vector3(-1f, 3f), new Vector3(3f, -1f) } };
            back.triangles = new[] { 0, 1, 2 };
            back.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
            Drawn(far, ground).sharedMesh = back;
            var eye = Child(root.transform, "Eye");
            camera = eye.gameObject.AddComponent<Camera>();
            camera.fieldOfView = FOV;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = UiKit.INK;
            camera.cullingMask = 1 << ModelHeroView.LAYER;
            camera.allowHDR = false;
            film = new RenderTexture(FILM_W, FILM_H, 24, RenderTextureFormat.ARGB32) { name = "GunView", antiAliasing = 4 };
            camera.targetTexture = film;
            GraphicsLevels.DrawsAtItsOwnSize(camera);
            foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = ModelHeroView.LAYER;
        }

        static Transform Child(Transform of, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(of, false);
            return t;
        }

        static MeshFilter Drawn(Transform t, Material m)
        {
            var filter = t.gameObject.AddComponent<MeshFilter>();
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return filter;
        }

        void Place()
        {
            var stands = Quaternion.Euler(0f, (float)Turn.Yaw, 0f);
            pivot.localRotation = belowPivot.localRotation = Quaternion.AngleAxis((float)Turn.Tip, Vector3.right) * stands;
            float on = (float)(light * light * (3.0 - 2.0 * light));
            skin.SetFloat(SHOWN, on);
            wet.SetFloat(SHOWN, on);
            // closer: the same eye through a longer glass, moved toward the tapped place
            float zoom = (float)Turn.Zoom;
            Vector2 look = Turn.Look;
            float half = Mathf.Tan(FOV * 0.5f * Mathf.Deg2Rad) * camera.nearClipPlane / zoom, side = half * FILM_W / FILM_H;
            var from = new Vector2(look.x, look.y - (MIDDLE - 0.5f));       // (the window's middle from the gun's, in windows)
            float x = from.x * 2f * side * zoom, y = from.y * 2f * half * zoom;
            camera.projectionMatrix = Matrix4x4.Frustum(x - side, x + side, y - half, y + half, camera.nearClipPlane, camera.farClipPlane);
            var window = new Vector4(from.x, from.y, zoom, floorAt);
            ground.SetVector(WINDOW, window);
            wet.SetVector(WINDOW, window);
        }

        // ------------------------------------------------------------------ the end

        /// <summary>Whether the eye is open (the page is on the glass).</summary>
        public void SetActive(bool on)
        {
            if (camera != null)
                camera.enabled = on;
        }

        void DropNext()
        {
            Free(ref nextMesh);
            Free(ref nextColour);
            next = "";
        }

        static void Free<T>(ref T made) where T : Object
        {
            if (made != null)
                Object.Destroy(made);
            made = null;
        }

        public void Dispose()
        {
            DropNext();
            if (camera != null)
                camera.targetTexture = null;
            if (film != null)
                film.Release();
            Free(ref film);
            Free(ref mesh);
            Free(ref back);
            Free(ref colour);
            Free(ref mask);
            Free(ref skin);
            Free(ref wet);
            Free(ref ground);
            Free(ref root);
            Gun = wanted = "";
        }
    }
}
