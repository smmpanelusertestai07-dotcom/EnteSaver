// The flood as a player sees it (Tools/ported_from/flood_ring.txt: new in Unity, no Godot source): outside the dry circle the
// whole floor of the hall lies under muddy water, LEVEL m high and solid; a torn line of foam lies on the circle itself, rain
// falls in that line and shows it over boxes and from far away, foam lies where a box or a wall comes out of the water and
// round everybody who stands in it, and splashes at his feet as he goes. The circle is the rule's, to the centimetre: who
// stands on dry floor is inside (LevelAt). ZoneWall.cs puts it into a match.
// Two draws: the water (Water.shader, before the ground, so what it hides costs nothing) and all the rest (WaterFoam.shader).
// Both meshes are made once and never change: the circle, the rings and the splashes are numbers that the shaders read. A frame
// writes into arrays made once and allocates nothing.
// The colours are the mud's own under this hall's light, put through the map's haze and tone here, once (MapLook), so that
// no pixel has to: SetLight.
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace WolfArena.Game.World
{
    public sealed class WaterSurface : IDisposable
    {
        /// m the water stands over the hall's floor.
        public const float LEVEL = 0.12f;

        /// The circle's parts: at 30 m the straight side of one is within 2 cm of it.
        public const int PARTS = 96;

        /// The torn foam on the circle: m it reaches into the dry side and out on the water at the most.
        public const float FOAM_IN = 0.34f, FOAM_OUT = 0.95f;

        /// The rain: how thick at a height over the floor (m), an even slope between two; a mist hangs at its foot.
        public static readonly float[] RAIN_AT = { 0f, 0.8f, 4.6f, 8f }, RAIN = { 0.42f, 0.17f, 0.12f, 0f };

        /// How many can stand in it at once, and how many splashes there are at once (then the oldest goes): WaterFoam.shader's SPOTS.
        public const int PEOPLE = 8;
        public const int SPLASHES = 16;

        const float OUT = 90f;               // m: farther than any corner of a hall
        const float RING_M = 0.6f;           // m from the legs to the ring's outer end
        const float STEP_M = 1.1f;           // m from one splash at the feet to the next
        const float STEP_HIGH = 0.34f, STEP_S = 0.42f;

        public const string SHADER = "Water", FOAM_SHADER = "WaterFoam", RIPPLE = "WaterRipple";

        public static readonly int PlaceId = Shader.PropertyToID("_Place"), SpotsId = Shader.PropertyToID("_WaterSpots"), SpotsHowId = Shader.PropertyToID("_WaterSpotsHow");
        static readonly int AreaId = Shader.PropertyToID("_GroundArea"), RippleId = Shader.PropertyToID("_Ripple"), GroundId = Shader.PropertyToID("_Ground");

        // The mud as it is (sRGB); what it mirrors: the walls, the roof; the lamps' glints; foam.
        static readonly Color32 MUD = new Color32(135, 121, 86, 255), WALLS = new Color32(172, 172, 156, 255), ROOF = new Color32(86, 88, 82, 255),
            GLINT = new Color32(120, 118, 108, 255), FOAM = new Color32(236, 228, 204, 255);

        /// The rain as the player sees it, whatever the light: between old cream and paper cream, never blue, never white.
        public static readonly Color32 RAIN_COLOR = new Color32(207, 196, 171, 255), DROP_COLOR = new Color32(243, 235, 216, 255);

        const float SUN_SHARE = 0.6f;        // the sun's light on it: some of the floor lies in shadow, the water has none

        struct Person
        {
            public Vector3 Feet;
            public bool Known, Here;
            public float Way, Wave;
        }

        static Shader shader, foamShader;

        readonly WaterGround ground;
        readonly Person[] people = new Person[PEOPLE];
        readonly Vector4[] spots = new Vector4[PEOPLE + SPLASHES], spotsHow = new Vector4[PEOPLE + SPLASHES];
        readonly float[] ages = new float[SPLASHES];
        Mesh flat, air;
        Material water, white;
        int next;
        float clock;
        Vector3 middle;
        float radius;

        /// The water of the match now, null without one: whoever wants to know whether a place lies under it asks here.
        public static WaterSurface Now { get; private set; }

        /// The water ("Water") under the Transform Build was given; null once disposed.
        public GameObject Root { get; private set; }

        /// Its two draws.
        public MeshRenderer Surface { get; private set; }
        public MeshRenderer Foam { get; private set; }

        WaterSurface(WaterGround ground) => this.ground = ground;

        /// The water of the hall `ground` knows, under `parent`, not drawn yet. SetLight comes before it is first shown.
        public static WaterSurface Build(Transform parent, WaterGround ground)
        {
            if (shader == null)
                shader = MapMaterials.LoadShader(SHADER);
            if (foamShader == null)
                foamShader = MapMaterials.LoadShader(FOAM_SHADER);
            var ripple = Resources.Load<Texture2D>(RIPPLE);
            var w = new WaterSurface(ground) { water = new Material(shader) { name = "Water" }, white = new Material(foamShader) { name = "WaterFoam" } };
            w.water.SetTexture(RippleId, ripple);
            w.white.SetTexture(RippleId, ripple);
            w.water.SetTexture(GroundId, ground.Picture());
            w.water.SetVector(AreaId, new Vector4(ground.Area.xMin, ground.Area.yMin, 1f / ground.Area.width, 1f / ground.Area.height));
            w.Root = new GameObject("Water") { layer = Layers.Actors };          // (not in the small map's own picture)
            w.Root.transform.SetParent(parent, false);
            w.flat = FlatMesh();
            w.air = AirMesh();
            w.Surface = Draw(w.Root, w.flat, w.water);
            var foam = new GameObject("WaterFoam") { layer = Layers.Actors };
            foam.transform.SetParent(w.Root.transform, false);
            w.Foam = Draw(foam, w.air, w.white);
            w.SetLight(Vector3.one);
            w.Drawn = false;
            Now = w;
            return w;
        }

        static MeshRenderer Draw(GameObject on, Mesh mesh, Material material)
        {
            on.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = on.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        /// Whether a picture shows it.
        public bool Drawn
        {
            get => Root != null && Surface.enabled;
            set
            {
                if (Root != null)
                    Surface.enabled = Foam.enabled = value;
            }
        }

        // ---------------------------------------------------------------- the light

        /// The light a map with this sun puts on flat ground (linear): its sky's and most of the sun's, the same on every graphics
        /// level (on LOW the hall's own sun is SunLow times as strong), so that the water has one colour for everybody.
        public static Vector3 LightOf(Light sun)
        {
            Vector3 light = MapLook.Ambient(1f);
            if (sun == null || !sun.isActiveAndEnabled)
                return light;
            float strong = sun.intensity / (MapLook.SunHasItsOwnPass(MapLook.Level) ? 1f : MapStyle.Current.SunLow);
            Color c = sun.color.linear * (strong * SUN_SHARE * Mathf.Max(0f, -sun.transform.forward.y));
            return light + new Vector3(c.r, c.g, c.b);
        }

        /// The colours under this light (LightOf): once when the map stands, and again when its light changes.
        public void SetLight(Vector3 light)
        {
            Lit(water, "_Mud", MUD, light);
            Lit(water, "_Walls", WALLS, light);
            Lit(water, "_Roof", ROOF, light);
            Lit(water, "_Glint", GLINT, light);
            Lit(water, "_Foam", FOAM, light);
            Lit(white, "_Foam", FOAM, light);
            Ready(water, "_Far", MapLook.Display(MapLook.FogColor), MapLook.Encode(MapLook.FogColor));
            Seen(white, "_Rain", RAIN_COLOR);
            Seen(white, "_Drop", DROP_COLOR);
        }

        static void Lit(Material m, string name, Color32 c, Vector3 light)
        {
            Vector3 linear = Vector3.Scale(MapLook.SrgbToLinear(new Vector3(c.r, c.g, c.b) / 255f), light);
            Ready(m, name, MapLook.Display(linear), MapLook.Encode(linear));
        }

        /// A colour that is seen just so, whatever the light and the tone.
        static void Seen(Material m, string name, Color32 c)
        {
            Vector3 shown = new Vector3(c.r, c.g, c.b) / 255f;
            Ready(m, name, shown, BufferOf(shown));
        }

        /// A colour as the two targets want it (WorldLook.hlsl WorldWrite): what is shown (sRGB), made linear for the screen's own
        /// encoding; and a quarter of the 3D buffer's value.
        static void Ready(Material m, string name, Vector3 shown, Vector3 buffer)
        {
            m.SetVector(name, new Vector4(MapLook.SrgbToLinearExact(shown.x), MapLook.SrgbToLinearExact(shown.y), MapLook.SrgbToLinearExact(shown.z), 1f));
            m.SetVector(name + "Glow", new Vector4(buffer.x * 0.25f, buffer.y * 0.25f, buffer.z * 0.25f, 1f));
        }

        /// The 3D buffer's value that the last step (MapLook.Post) shows as this sRGB colour.
        public static Vector3 BufferOf(Vector3 shown)
        {
            float grey = (shown.x + shown.y + shown.z) / 3f;
            Vector3 plain = Vector3.one * grey + (shown - Vector3.one * grey) / MapLook.ADJUSTMENT_SATURATION;
            return new Vector3(Back(plain.x), Back(plain.y), Back(plain.z));
        }

        // (a grey stays grey under the saturation, and the last step only grows: halving finds its way back)
        static float Back(float shown)
        {
            float low = 0f, high = 4f;
            for (int i = 0; i < 20; i++)
            {
                float half = (low + high) * 0.5f;
                if (MapLook.Post(Vector3.one * half).x < shown)
                    low = half;
                else
                    high = half;
            }
            return high;
        }

        // ---------------------------------------------------------------- where it stands

        /// Water round the dry circle of centre `center` (Unity space, on the floor) and this radius. Allocates nothing.
        public void Place(Vector3 center, float dryRadius)
        {
            middle = center;
            radius = dryRadius;
            var place = new Vector4(center.x, center.z, dryRadius, center.y);
            water.SetVector(PlaceId, place);
            white.SetVector(PlaceId, place);
        }

        /// How high it stands at this place (0: it is dry): the rule's circle, whose edge itself is dry.
        public float LevelAt(Vector3 at)
        {
            float dx = at.x - middle.x, dz = at.z - middle.z;
            return dx * dx + dz * dz > radius * radius ? LEVEL : 0f;
        }

        /// How high its surface lies (Unity's y).
        public float Height => middle.y + LEVEL;

        /// Whether this place lies under it, while there is any (not what stands higher than it does: a crate's top).
        public bool Covers(Vector3 at) => Drawn && LevelAt(at) > 0f && at.y < Height;

        // ---------------------------------------------------------------- who is in it

        /// Somebody's feet, once a frame for everybody who is in the round (`who`: 0 .. PEOPLE - 1, the same number for the same one):
        /// a ring where he stands in it, a splash at every step he moves. True with each such step: it wants its sound.
        public bool Stand(int who, Vector3 feet, float dt)
        {
            if ((uint)who >= PEOPLE)
                return false;
            ref Person p = ref people[who];
            float dx = feet.x - p.Feet.x, dz = feet.z - p.Feet.z, way = Mathf.Sqrt(dx * dx + dz * dz);
            bool known = p.Known && way < 4f;              // (else he is new, or was put somewhere else: no step)
            p.Feet = feet;
            p.Known = true;
            p.Here = LevelAt(feet) > 0f && feet.y < middle.y + LEVEL;
            if (!p.Here || !known)
            {
                p.Way = STEP_M * 0.6f;                     // (his first step in it comes soon)
                return false;
            }
            p.Wave = Mathf.Repeat(p.Wave + dt * (0.7f + Mathf.Min(way / Mathf.Max(dt, 1e-4f), 6f) * 0.25f), 1f);
            p.Way += way;
            if (p.Way < STEP_M)
                return false;
            p.Way = 0f;
            Splash(new Vector3(feet.x, middle.y + LEVEL, feet.z), 1f);
            return true;
        }

        /// He is not in the round any more: no ring, and no step from where he was.
        public void Gone(int who)
        {
            if ((uint)who < PEOPLE)
                people[who] = default;
        }

        /// White thrown up at a place on the water; `size` 1 is a step's.
        public void Splash(Vector3 at, float size)
        {
            spots[PEOPLE + next] = new Vector4(at.x, at.y, at.z, 0.3f * size);
            spotsHow[PEOPLE + next] = new Vector4(1f, 0f, next * 0.37f, STEP_HIGH * size);
            ages[next] = STEP_S;
            next = (next + 1) % SPLASHES;
        }

        /// Everybody's rings and the splashes for the next picture: once a frame, after the Stands. Allocates nothing.
        public void Frame(float dt)
        {
            clock = Mathf.Repeat(clock + dt * 0.03f, 1f);
            for (int i = 0; i < PEOPLE; i++)
            {
                ref Person p = ref people[i];
                float half = p.Here ? RING_M : 0f;
                spots[i] = new Vector4(p.Feet.x, middle.y + LEVEL + 0.015f, p.Feet.z, half);
                spotsHow[i] = new Vector4(1f, p.Wave, i * 0.53f + clock, 0f);
            }
            for (int i = 0; i < SPLASHES; i++)
            {
                if (ages[i] <= 0f)
                    continue;
                ages[i] -= dt;
                float t = 1f - Mathf.Clamp01(ages[i] / STEP_S), high = 4f * t * (1f - t);
                ref Vector4 how = ref spotsHow[PEOPLE + i];
                how.x = Mathf.Clamp01((1f - t) * 2.5f);
                how.w = STEP_HIGH * (0.25f + 0.75f * high);
                if (ages[i] <= 0f)
                    spots[PEOPLE + i].w = 0f;
            }
            Shader.SetGlobalVectorArray(SpotsId, spots);
            Shader.SetGlobalVectorArray(SpotsHowId, spotsHow);
        }

        /// Nobody in it and no splash: a new round begins.
        public void Still()
        {
            Array.Clear(people, 0, PEOPLE);
            Array.Clear(ages, 0, SPLASHES);
            Array.Clear(spots, 0, spots.Length);
        }

        // ---------------------------------------------------------------- the meshes

        // the way out from the middle to the circle's i-th corner
        static Vector3 Way(int i)
        {
            double turn = i % PARTS * (2.0 * Math.PI / PARTS);
            return new Vector3((float)Math.Cos(turn), 0f, (float)Math.Sin(turn));
        }

        /// Everything outside a circle of radius 0 (the shader puts it out to the circle, uv.x m outside it): its bank, which comes out
        /// of the floor on the circle itself, and the rest.
        static Mesh FlatMesh()
        {
            float[] away = { -0.02f, LEVEL, OUT }, high = { -0.02f, LEVEL, LEVEL };
            var at = new Vector3[(PARTS + 1) * away.Length];
            var uv = new Vector2[at.Length];
            var triangles = new int[PARTS * (away.Length - 1) * 6];
            int t = 0;
            for (int j = 0; j < away.Length; j++)
                Round(at, j * (PARTS + 1), high[j], i => uv[i] = new Vector2(away[j], 0f));
            for (int j = 0; j + 1 < away.Length; j++)
                Band(triangles, ref t, j * (PARTS + 1));
            return Made("WaterRound", at, m => m.uv = uv, triangles);
        }

        /// The edge's foam, the rings, the splashes and the rain, in this order: each lies over the ones before.
        static Mesh AirMesh()
        {
            // the foam on the circle: thick on the line itself, so that nothing of the water's straight edge is seen, torn to both sides
            float[] away = { -FOAM_IN, -0.07f, LEVEL, FOAM_OUT }, high = { 0.012f, 0.012f, LEVEL + 0.014f, LEVEL + 0.014f }, thick = { 0f, 1f, 1f, 0f };
            int ring = PARTS + 1, count = PEOPLE + SPLASHES;
            var at = new Vector3[ring * (away.Length + RAIN.Length) + count * 4];
            var uv = new Vector4[at.Length];
            var triangles = new int[PARTS * (away.Length - 1 + RAIN.Length - 1) * 6 + count * 6];
            int v = 0, t = 0;
            for (int j = 0; j < away.Length; j++, v += ring)
                Round(at, v, high[j], i => uv[i] = new Vector4(away[j], thick[j], 0f, 0f));
            for (int j = 0; j + 1 < away.Length; j++)
                Band(triangles, ref t, j * ring);
            for (int i = 0; i < count; i++, v += 4)
            {
                float kind = i < PEOPLE ? 2f : 3f, low = i < PEOPLE ? -1f : 0f;
                at[v] = new Vector3(-1f, low, 0f);
                at[v + 1] = new Vector3(1f, low, 0f);
                at[v + 2] = new Vector3(1f, 1f, 0f);
                at[v + 3] = new Vector3(-1f, 1f, 0f);
                for (int k = 0; k < 4; k++)
                    uv[v + k] = new Vector4(i, 0f, kind, 0f);
                foreach (int k in new[] { 0, 1, 2, 0, 2, 3 })
                    triangles[t++] = v + k;
            }
            int rain = v;
            for (int j = 0; j < RAIN.Length; j++, v += ring)
                Round(at, v, RAIN_AT[j], i => uv[i] = new Vector4(0f, RAIN[j], 1f, 0f));
            for (int j = 0; j + 1 < RAIN.Length; j++)
                Band(triangles, ref t, rain + j * ring);
            return Made("WaterAir", at, m => m.SetUVs(0, uv), triangles);
        }

        // one row of points round the circle from `from` on, `high` m over the floor
        static void Round(Vector3[] at, int from, float high, Action<int> each)
        {
            for (int i = 0; i <= PARTS; i++)
            {
                Vector3 way = Way(i);
                way.y = high;
                at[from + i] = way;
                each(from + i);
            }
        }

        // the band between the row that begins at `row` and the next one
        static void Band(int[] triangles, ref int t, int row)
        {
            for (int i = 0; i < PARTS; i++)
            {
                int a = row + i, b = a + 1, c = a + PARTS + 1, d = c + 1;
                triangles[t++] = a;
                triangles[t++] = c;
                triangles[t++] = b;
                triangles[t++] = b;
                triangles[t++] = c;
                triangles[t++] = d;
            }
        }

        static Mesh Made(string name, Vector3[] at, Action<Mesh> uv, int[] triangles)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave, vertices = at };
            uv(m);
            m.triangles = triangles;
            m.bounds = new Bounds(Vector3.zero, new Vector3(OUT * 4f, 20f, OUT * 4f));      // the shader puts it in its place
            m.UploadMeshData(!Application.isEditor);
            return m;
        }

        /// Frees the water, its meshes and its materials.
        public void Dispose()
        {
            if (Root == null)
                return;
            foreach (UnityEngine.Object o in new UnityEngine.Object[] { Root, flat, air, water, white })
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(o);
                else
                    UnityEngine.Object.DestroyImmediate(o);
            Root = null;
            Surface = Foam = null;
            if (ReferenceEquals(Now, this))
                Now = null;
            ground.Dispose();
        }
    }
}
