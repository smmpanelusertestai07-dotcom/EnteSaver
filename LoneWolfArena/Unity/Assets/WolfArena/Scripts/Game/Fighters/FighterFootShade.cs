// The soft dark place under everybody's feet (the game's own; the Godot game had none, and on LOW its fighters floated: that level has
// no shadow of the sun). One flat piece a fighter, a centimetre over the ground under him and lying on it as it lies, dark in its
// middle and nothing at its edge (WorldEffect.shader's flat shade, _Billboard 6). All of them are one mesh with one material: one draw a
// picture, however many fighters. Weaker from MEDIUM on, where the sun's shadow is there too; thinner the higher he jumps; none for
// one who is hidden, out, in the flood or far away; cut off where what he stands on ends. A picture and nothing else.
// (On the big map each of them has the sun's shadow beside him too: FighterFootShade.Sun.cs.)
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    [DefaultExecutionOrder(110)]         // (LateUpdate after CharacterModel's: where each of them is drawn in this picture)
    [DisallowMultipleComponent]
    public sealed partial class FighterFootShade : MonoBehaviour
    {
        /// As many fighters as it draws.
        public const int ROOM = 32;
        /// How far it lies over the ground (m), and how high over it a fighter's is gone.
        public const float LIFT = 0.01f, GONE_M = 1.2f;
        /// Whole up to here from the camera, gone from there on (m).
        public const float FAR_FROM = 34f, FAR_GONE = 42f;
        /// A fighter's who is out goes in this time (s).
        public const float OUT_S = 0.25f;
        /// How dark its middle is, for each graphics level.
        public static readonly float[] DARK = { 0.65f, 0.4f, 0.4f, 0.4f };
        /// How wide it is across the body and along it (m), standing, crouched and lying: half of that is dark, so both feet stand in it.
        public static readonly Vector2 STANDS = new Vector2(1f, 0.75f), CROUCHES = new Vector2(1.15f, 1f), LIES = new Vector2(0.9f, 2.1f);

        // the ground under each is asked for every third picture, in turns, or once he is this far from where it was
        const int EVERY = 3;
        const float MOVED = 0.3f, UP = 0.4f;

        /// One fighter's: his figure, the ground under him as it was asked last, how much of his shade is left (1: he is in the round),
        /// and how far it reaches to each side before what he stands on ends (m: right, left, ahead, back).
        struct Foot
        {
            public CharacterModel Model;
            public bool Known, Ground;
            public Vector3 Asked, At, Up;
            public float Left;
            public Vector4 Reach;
        }

        struct Corner
        {
            public Vector3 At;
            public Vector2 Uv, Dark;            // (Dark.y: how dark its middle is, below 0 the sun's; the puffs' TEXCOORD1)
        }

        static Material material;

        readonly Foot[] feet = new Foot[ROOM];
        readonly Corner[] corners = new Corner[ROOM * 8];      // (first everybody's soft place, then everybody's shadow from the sun)
        int used, turn;
        bool sunWas;
        Mesh mesh;

        /// What draws them, how many of them the last picture has, and how many fighters have one.
        public MeshRenderer Drawn { get; private set; }
        public int Shown { get; private set; }
        public int Followed
        {
            get
            {
                int n = 0;
                for (int i = 0; i < used; i++)
                    if (feet[i].Model != null)
                        n++;
                return n;
            }
        }

        /// A shade for this fighter's figure from now on, as long as there is one. The one object that draws them all stands beside the
        /// fighters, under what holds them, and goes with it. (The Editor's own tests make theirs with Under.)
        public static void Add(CharacterModel model)
        {
            if (!Application.isPlaying || model == null || model.transform.parent == null)
                return;
            Transform holder = model.transform.parent.parent;
            if (holder != null)
                Under(holder).Follow(model);
        }

        /// The one under this holder of fighters, made the first time.
        public static FighterFootShade Under(Transform holder)
        {
            foreach (Transform child in holder)
                if (child.TryGetComponent(out FighterFootShade there))
                    return there;
            var go = new GameObject("FootShade") { layer = Layers.Actors };
            go.transform.SetParent(holder, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);         // (its corners are the world's places)
            FighterFootShade made = go.AddComponent<FighterFootShade>();
            made.Make();
            return made;
        }

        void Make()
        {
            if (material == null)
                material = Effects.ShadeMat();
            mesh = new Mesh { name = "FootShade" };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(corners.Length, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2));
            mesh.SetVertexBufferData(corners, 0, 0, corners.Length, 0, Quietly);
            var tris = new ushort[ROOM * 12];
            for (int i = 0; i < ROOM * 2; i++)
                for (int k = 0; k < 6; k++)
                    tris[i * 6 + k] = (ushort)(i * 4 + (k < 3 ? k : k == 3 ? 0 : k - 2));
            mesh.SetIndexBufferParams(tris.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(tris, 0, 0, tris.Length, Quietly);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, tris.Length) { vertexCount = corners.Length }, Quietly);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            Drawn = gameObject.AddComponent<MeshRenderer>();
            Drawn.sharedMaterial = material;
            Drawn.shadowCastingMode = ShadowCastingMode.Off;
            Drawn.receiveShadows = false;
            Drawn.lightProbeUsage = LightProbeUsage.Off;
            Drawn.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Drawn.enabled = false;
        }

        const MeshUpdateFlags Quietly = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;

        void OnDestroy()
        {
            if (mesh == null)
                return;
            if (Application.isPlaying)
                Destroy(mesh);
            else
                DestroyImmediate(mesh);
        }

        /// A shade for him from now on. (There is one for each of ROOM: one more fighter than that has none.)
        public void Follow(CharacterModel model)
        {
            int free = -1;
            for (int i = 0; i < ROOM; i++)
            {
                if (ReferenceEquals(feet[i].Model, model))
                    return;
                if (free < 0 && feet[i].Model == null)
                    free = i;
            }
            if (free < 0)
                return;
            feet[free] = new Foot { Model = model, Left = 1f };
            used = Mathf.Max(used, free + 1);
        }

        void LateUpdate() => Frame(Time.deltaTime);

        /// This picture's: everybody's piece where he is drawn. Allocates nothing.
        public void Frame(float dt)
        {
            Camera camera = CharacterModel.DetailCamera != null ? CharacterModel.DetailCamera : Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            float dark = DARK[Mathf.Clamp(MapLook.Level, 0, DARK.Length - 1)];
            WaterSurface water = WaterSurface.Now;
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            turn++;
            Shown = SunShown = 0;
            for (int i = 0; i < used; i++)
            {
                ref Foot f = ref feet[i];
                if (ReferenceEquals(f.Model, null))
                    continue;
                if (f.Model == null)
                {
                    f = default;                                        // (his figure is gone: the place is free)
                    Clear(i);
                    continue;
                }
                f.Left = Mathf.MoveTowards(f.Left, f.Model.Locomotion.Dead ? 0f : 1f, dt / OUT_S);
                Transform body = f.Model.transform;
                Vector3 at = body.position;
                float away = camera != null ? (at - eye).magnitude : 0f;
                float left = !f.Model.Visible || !f.Model.isActiveAndEnabled ? 0f
                    : dark * f.Left * Mathf.InverseLerp(FAR_GONE, FAR_FROM, away);
                if (left <= 0f)
                {
                    f.Known = false;
                    Clear(i);
                    continue;
                }
                float crouch = (float)f.Model.Locomotion.CrouchAmount, prone = (float)f.Model.Locomotion.ProneAmount;
                Vector2 half = 0.5f * Vector2.Lerp(Vector2.Lerp(STANDS, CROUCHES, crouch), LIES, prone);
                bool ask = !f.Known || (turn + i) % EVERY == 0 || (at - f.Asked).sqrMagnitude > MOVED * MOVED;
                if (ask)
                    Ask(ref f, at, body, Mathf.Max(half.x, half.y) + 0.1f);
                float ground = f.Ground ? f.At.y - ((at.x - f.At.x) * f.Up.x + (at.z - f.At.z) * f.Up.z) / f.Up.y : 0f;
                left *= f.Ground ? 1f - Mathf.Clamp01((at.y - ground) / GONE_M) : 0f;
                var middle = new Vector3(at.x, ground, at.z);
                if (left <= 0f || water != null && water.Covers(middle))
                {
                    Clear(i);
                    continue;
                }
                Vector3 ahead = Vector3.ProjectOnPlane(body.forward, f.Up).normalized, right = Vector3.Cross(f.Up, ahead);
                middle += f.Up * LIFT;
                // (each side ends where what he stands on does, and the picture of it is cut there, not pressed together)
                float r = Mathf.Min(half.x, f.Reach.x), l = Mathf.Min(half.x, f.Reach.y), a = Mathf.Min(half.y, f.Reach.z), b = Mathf.Min(half.y, f.Reach.w);
                Put(i * 4, middle - right * l - ahead * b, -l / half.x, -b / half.y, left, ref low, ref high);
                Put(i * 4 + 1, middle - right * l + ahead * a, -l / half.x, a / half.y, left, ref low, ref high);
                Put(i * 4 + 2, middle + right * r + ahead * a, r / half.x, a / half.y, left, ref low, ref high);
                Put(i * 4 + 3, middle + right * r - ahead * b, r / half.x, -b / half.y, left, ref low, ref high);
                PutSun(i, f, at, ground, left / dark, crouch, prone, ask, dt, ref low, ref high);
                Shown++;
            }
            Drawn.enabled = Shown > 0;
            if (Shown == 0)
                return;
            mesh.SetVertexBufferData(corners, 0, 0, used * 4, 0, Quietly);
            if (SunShown > 0 || sunWas)
                mesh.SetVertexBufferData(corners, ROOM * 4, ROOM * 4, used * 4, 0, Quietly);
            sunWas = SunShown > 0;
            mesh.bounds = new Bounds((low + high) * 0.5f, high - low);
        }

        void Put(int c, Vector3 at, float u, float v, float left, ref Vector3 low, ref Vector3 high)
        {
            corners[c] = new Corner { At = at, Uv = new Vector2(0.5f + 0.5f * u, 0.5f + 0.5f * v), Dark = new Vector2(0f, left) };
            low = Vector3.Min(low, at);
            high = Vector3.Max(high, at);
        }

        // nothing of his in the picture: his corners in one place
        void Clear(int i)
        {
            None(i * 4);
            None((ROOM + i) * 4);
            shadows[i].Known = false;
        }

        void None(int c)
        {
            for (int k = c; k < c + 4; k++)
                corners[k] = default;
        }

        // the ground under his feet, and how far it goes on to each side of him where it ends within `reach`
        static void Ask(ref Foot f, Vector3 at, Transform body, float reach)
        {
            f.Known = true;
            f.Asked = at;
            f.Reach = new Vector4(NEVER, NEVER, NEVER, NEVER);
            f.Ground = Physics.Raycast(at + Vector3.up * UP, Vector3.down, out RaycastHit hit, UP + GONE_M, 1 << Layers.World, QueryTriggerInteraction.Ignore);
            if (!f.Ground)
                return;
            f.At = hit.point;
            f.Up = hit.normal.y > 0.5f ? hit.normal : Vector3.up;
            Bounds b = hit.collider.bounds;
            if (hit.point.x - b.min.x > reach && b.max.x - hit.point.x > reach && hit.point.z - b.min.z > reach && b.max.z - hit.point.z > reach)
                return;
            Vector3 ahead = Vector3.ProjectOnPlane(body.forward, f.Up).normalized, right = Vector3.Cross(f.Up, ahead);
            f.Reach = new Vector4(Ends(hit.point, right, reach, b), Ends(hit.point, -right, reach, b), Ends(hit.point, ahead, reach, b), Ends(hit.point, -ahead, reach, b));
        }

        const float NEVER = 9f;

        // how far the ground goes on this way: to the end of what he stands on, unless something as high lies there too
        static float Ends(Vector3 at, Vector3 way, float reach, Bounds b)
        {
            if (Physics.Raycast(at + way * reach + Vector3.up * 0.15f, Vector3.down, 0.3f, 1 << Layers.World, QueryTriggerInteraction.Ignore))
                return NEVER;
            float x = Mathf.Abs(way.x) < 1e-3f ? NEVER : ((way.x > 0f ? b.max.x : b.min.x) - at.x) / way.x;
            float z = Mathf.Abs(way.z) < 1e-3f ? NEVER : ((way.z > 0f ? b.max.z : b.min.z) - at.z) / way.z;
            return Mathf.Clamp(Mathf.Min(x, z), 0f, NEVER);
        }
    }
}
