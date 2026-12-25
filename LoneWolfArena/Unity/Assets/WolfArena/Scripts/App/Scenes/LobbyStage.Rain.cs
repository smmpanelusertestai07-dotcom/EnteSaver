// It rains in the lobby's yard (Unity's own: the Godot game's monsoon yard stands dry): thin streaks along the wind, far ones
// and near ones, rings on the wet ground round the podium, drops from the edge of the lamp, and the lamp flickers now and then.
// One mesh a layer, moved by its shader alone (Shaders/Resources/LobbyRain.shader): two draws, and nothing to compute in a frame.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Game.World;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>The streaks of the far layer and of the near one, the rings on the ground, the drops at the lamp.</summary>
        public const int RAIN_FAR = 230, RAIN_NEAR = 64, RAIN_RINGS = 44, RAIN_DROPS = 5;

        /// <summary>How far from the camera's place a layer's streaks fall (m).</summary>
        public static readonly Vector2 RAIN_FAR_AT = new Vector2(5f, 22f), RAIN_NEAR_AT = new Vector2(2f, 5f);

        /// <summary>How fast they fall (m/s) and how long one is (m): longer than its way from one picture to the next at 30 a
        /// second, so the rain looks as whole in a lobby at rest, which is drawn every second frame.</summary>
        public const float RAIN_FAR_SPEED = 6.5f, RAIN_FAR_LENGTH = 0.42f, RAIN_NEAR_SPEED = 9.5f, RAIN_NEAR_LENGTH = 0.44f;

        /// <summary>How far the wind takes the rain across (m a metre).</summary>
        public const float RAIN_WIND = 0.12f;

        /// <summary>A streak's and a ring's colour (sRGB) and strength, far and near; a drop's at the lamp.</summary>
        public static readonly Color RAIN_FAR_COLOR = new Color(0.7f, 0.78f, 0.82f, 0.42f);
        public static readonly Color RAIN_NEAR_COLOR = new Color(0.74f, 0.81f, 0.85f, 0.42f);
        public static readonly Color RAIN_DROP_COLOR = new Color(1f, 0.84f, 0.6f, 0.75f);

        /// <summary>The lamp flickers once in so many seconds, and how: two short dips (from, to, how bright), far enough apart
        /// that it never flickers faster than three times a second.</summary>
        public const float FLICKER_MIN_S = 20f, FLICKER_MAX_S = 40f;
        public static readonly (float from, float to, float bright)[] FLICKER = { (0f, 0.09f, 0.3f), (0.44f, 0.52f, 0.55f) };

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>The rain's layers (off with VISUAL EFFECTS; LOW has the far one alone).</summary>
        public GameObject RainFar { get; private set; }
        public GameObject RainNear { get; private set; }

        /// <summary>How bright the lamp is now (1: as built).</summary>
        public float LampLight { get; private set; } = 1f;

        readonly List<(Material material, Color colour)> lampParts = new List<(Material, Color)>();
        float flickerIn, flickerFor = -1f;      // to the next flicker, and how long the one now has gone on (s; -1: none)

        void BuildRain()
        {
            var dice = new Pcg32(20);           // (the same rain each time: a picture of it can be compared)
            RainFar = RainLayer("RainFar", RAIN_FAR_COLOR, RAIN_FAR_SPEED, Streaks(dice, RAIN_FAR, RAIN_FAR_AT, RAIN_FAR_LENGTH, 0.003f, new RainMesh()));
            RainMesh near = Streaks(dice, RAIN_NEAR, RAIN_NEAR_AT, RAIN_NEAR_LENGTH, 0.0011f, new RainMesh());
            Rings(dice, near);
            LampDrops(dice, near);
            RainNear = RainLayer("RainNear", RAIN_NEAR_COLOR, RAIN_NEAR_SPEED, near);
            foreach (string part in new[] { "LampHead", "LampGlow", "LampStreak" })
                if (Backdrop != null && Backdrop.transform.Find("Lamp/" + part) is Transform t && t.GetComponent<MeshRenderer>().sharedMaterial is Material m
                    && m.HasProperty(BaseColorId))
                    lampParts.Add((m, m.GetVector(BaseColorId)));
            flickerIn = Random.Range(FLICKER_MIN_S, FLICKER_MAX_S);
        }

        // a layer's quads: where each stands and what the shader reads of it (LobbyRain.shader's uv0 and uv1)
        sealed class RainMesh
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector4> What = new List<Vector4>(), How = new List<Vector4>();
            public readonly List<int> Triangles = new List<int>();

            public void Add(Vector3 at, float phase, int kind, Vector4 how)
            {
                int n = Vertices.Count;
                for (int k = 0; k < 4; k++)
                {
                    Vertices.Add(at);
                    What.Add(new Vector4(k % 3 == 0 ? -1f : 1f, k < 2 ? 0f : 1f, phase, kind));
                    How.Add(how);
                }
                foreach (int k in new[] { 0, 1, 2, 0, 2, 3 })
                    Triangles.Add(n + k);
            }
        }

        // `count` streaks in what the camera sees between two distances of it, a little wider: each falls through the height seen
        // there, so none is drawn above the picture
        static RainMesh Streaks(Pcg32 dice, int count, Vector2 from, float length, float halfWidth, RainMesh into)
        {
            for (int i = 0; i < count; i++)
            {
                float d = Mathf.Lerp(from.x, from.y, Mathf.Sqrt((i + 0.5f) / count)), top = CAM_Y + 0.35f + 0.42f * d;
                float across = (float)dice.RandfRange(-1.0, 1.0) * (0.85f * d + 0.6f);
                into.Add(GodotVec.ToUnity(new Vector3(across, 0f, CAM_DIST - d)), (float)dice.Randf(), 0,
                    new Vector4(top, top + length, length * (float)dice.RandfRange(0.8, 1.2), halfWidth));
            }
            return into;
        }

        // rings on the ground round the podium, none under it
        static void Rings(Pcg32 dice, RainMesh into)
        {
            for (int i = 0; i < RAIN_RINGS; i++)
            {
                float d = Mathf.Lerp(1.9f, 11f, (i + 0.5f) / RAIN_RINGS), x = (float)dice.RandfRange(-1.0, 1.0) * (0.75f * d), z = CAM_DIST - d;
                if (new Vector2(x, z).magnitude < 1.9f)
                    x = Mathf.Sign(x) * 1.9f + x;
                into.Add(GodotVec.ToUnity(new Vector3(x, 0.02f, z)), (float)dice.Randf(), 1,
                    new Vector4(0f, (float)dice.RandfRange(0.9, 1.5), (float)dice.RandfRange(0.05, 0.11), 0f));
            }
        }

        // drops along the lower edge of the lamp's head, on the camera's side
        static void LampDrops(Pcg32 dice, RainMesh into)
        {
            for (int i = 0; i < RAIN_DROPS; i++)
            {
                float x = LAMP_POS.x + LAMP_ARM + HEAD_SIZE.x * ((i + 0.5f) / RAIN_DROPS - 0.5f);
                into.Add(GodotVec.ToUnity(new Vector3(x, 0f, LAMP_POS.z + HEAD_SIZE.z * 0.5f)), (float)dice.Randf(), 2,
                    new Vector4(LAMP_H - 0.1f - HEAD_SIZE.y * 0.5f, (float)dice.RandfRange(1.5, 2.6), 0.14f, 0.012f));
            }
        }

        GameObject RainLayer(string name, Color colour, float speed, RainMesh quads)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(quads.Vertices);
            mesh.SetUVs(0, quads.What);
            mesh.SetUVs(1, quads.How);
            mesh.SetTriangles(quads.Triangles, 0, false);
            mesh.bounds = new Bounds(new Vector3(0f, 5f, 8f), new Vector3(60f, 14f, 40f));     // (the shader moves them)
            mesh.UploadMeshData(true);
            made.Add(mesh);
            var m = new Material(MapMaterials.LoadShader("LobbyRain")) { name = name };
            m.SetVector("_Rain", colour);
            m.SetVector("_Drop", RAIN_DROP_COLOR);
            m.SetVector("_Fall", new Vector4(speed, RAIN_WIND, 0f, 0f));
            made.Add(m);
            GameObject go = Part(name, Root.transform, mesh, m, Vector3.zero, Vector3.one);
            var r = go.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        /// <summary>The rain on a graphics level, with or without VISUAL EFFECTS: none without them; LOW has the far layer
        /// alone.</summary>
        void SetRain(int graphics, bool effects)
        {
            RainFar?.SetActive(effects);
            RainNear?.SetActive(effects && graphics >= 1);
        }

        /// <summary>The yard's own life, `delta` seconds further: the shade under the shoes follows the feet, and the lamp flickers
        /// now and then, while it rains. Allocates nothing.</summary>
        public void StepYard(float delta)
        {
            StepShoes();
            if (flickerFor < 0f)
            {
                flickerIn -= delta;
                if (flickerIn > 0f || RainFar == null || !RainFar.activeSelf)
                    return;
                flickerFor = 0f;
            }
            else
            {
                flickerFor += delta;
            }
            float light = 1f;
            for (int i = 0; i < FLICKER.Length; i++)
                if (flickerFor >= FLICKER[i].from && flickerFor < FLICKER[i].to)
                    light = FLICKER[i].bright;
            if (flickerFor >= FLICKER[FLICKER.Length - 1].to)
            {
                flickerFor = -1f;
                flickerIn = Random.Range(FLICKER_MIN_S, FLICKER_MAX_S);
            }
            if (light == LampLight)
                return;
            LampLight = light;
            for (int i = 0; i < lampParts.Count; i++)
                lampParts[i].material.SetVector(BaseColorId, lampParts[i].colour * light);
        }
    }
}
