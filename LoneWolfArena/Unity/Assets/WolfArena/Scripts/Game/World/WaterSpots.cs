// White water where somebody moves in it (OWN, Tools/ported_from/flood_ring.txt): the ring of foam round everybody who stands in it and
// the splashes at his feet, each a few numbers that WaterFoam.shader reads (_WaterSpots). The hall's flood has them in one mesh with its
// line and its rain (WaterSurface); the big map's river and canals have them alone (BaySplashes, Quads). A frame allocates nothing.
using System;
using UnityEngine;

namespace WolfArena.Game.World
{
    public sealed class WaterSpots
    {
        const int PEOPLE = WaterSurface.PEOPLE, SPLASHES = WaterSurface.SPLASHES;
        const float HIGH = 0.34f, WIDE = 0.3f, LASTS_S = 0.42f;                    // a step's splash: m high, half its width, s
        const float LIFT = 0.015f;                                                // m a ring lies over the water

        readonly Vector4[] spots = new Vector4[PEOPLE + SPLASHES], how = new Vector4[PEOPLE + SPLASHES];
        readonly float[] ages = new float[SPLASHES], sizes = new float[SPLASHES];
        int next;
        float clock;

        /// How many rings and splashes the next picture has.
        public int Shown { get; private set; }

        /// How many splashes there have been so far.
        public int Thrown { get; private set; }

        /// White thrown up at a place on the water; `size` 1 is a step's. With all of SPLASHES in the air the oldest goes.
        public void Splash(Vector3 at, float size)
        {
            int i = PEOPLE + next;
            spots[i] = new Vector4(at.x, at.y, at.z, WIDE * size);
            how[i] = new Vector4(1f, 0f, next * 0.37f, HIGH * 0.25f * size);
            ages[next] = LASTS_S;
            sizes[next] = size;
            next = (next + 1) % SPLASHES;
            Thrown++;
        }

        /// The ring round the legs of the one with this number (0 .. PEOPLE - 1), `half` its reach (0: he has none), `wave` how far its
        /// wave has run (0 .. 1).
        public void Ring(int who, Vector3 at, float half, float wave)
        {
            spots[who] = new Vector4(at.x, at.y + LIFT, at.z, half);
            how[who] = new Vector4(1f, wave, who * 0.53f + clock, 0f);
        }

        /// All of them for the next picture: once a frame, after the rings.
        public void Frame(float dt)
        {
            clock = Mathf.Repeat(clock + dt * 0.03f, 1f);
            Shown = 0;
            for (int i = 0; i < PEOPLE; i++)
                if (spots[i].w > 0f)
                    Shown++;
            for (int i = 0; i < SPLASHES; i++)
            {
                if (ages[i] <= 0f)
                    continue;
                ages[i] -= dt;
                float t = 1f - Mathf.Clamp01(ages[i] / LASTS_S), high = 4f * t * (1f - t);
                ref Vector4 h = ref how[PEOPLE + i];
                h.x = Mathf.Clamp01((1f - t) * 2.5f);
                h.w = HIGH * sizes[i] * (0.25f + 0.75f * high);
                if (ages[i] <= 0f)
                    spots[PEOPLE + i].w = 0f;
                else
                    Shown++;
            }
            Shader.SetGlobalVectorArray(WaterSurface.SpotsId, spots);
            Shader.SetGlobalVectorArray(WaterSurface.SpotsHowId, how);
        }

        /// None of them.
        public void Still()
        {
            Array.Clear(ages, 0, SPLASHES);
            Array.Clear(spots, 0, spots.Length);
            Shown = 0;
        }

        /// So many corners and numbers a list has for all of them.
        public const int CORNERS = (PEOPLE + SPLASHES) * 4, INDICES = (PEOPLE + SPLASHES) * 6;

        /// Their pieces into such lists, from corner `v` and number `t` on: the rings first, then the splashes, which lie over them.
        public static void Put(Vector3[] at, Vector4[] uv, int[] triangles, int v, int t)
        {
            for (int i = 0; i < PEOPLE + SPLASHES; i++, v += 4)
            {
                float kind = i < PEOPLE ? 2f : 3f, low = i < PEOPLE ? -1f : 0f;
                at[v] = new Vector3(-1f, low, 0f);
                at[v + 1] = new Vector3(1f, low, 0f);
                at[v + 2] = new Vector3(1f, 1f, 0f);
                at[v + 3] = new Vector3(-1f, 1f, 0f);
                for (int k = 0; k < 4; k++)
                    uv[v + k] = new Vector4(i, 0f, kind, 0f);
                for (int k = 0; k < 6; k++)
                    triangles[t++] = v + (k < 3 ? k : k == 3 ? 0 : k - 2);
            }
        }

        /// A mesh of them alone, for whoever has other water: the program puts them in their places, `room` holds all of it.
        public static Mesh Quads(Bounds room)
        {
            var at = new Vector3[CORNERS];
            var uv = new Vector4[CORNERS];
            var triangles = new int[INDICES];
            Put(at, uv, triangles, 0, 0);
            var m = new Mesh { name = "WaterSpots", hideFlags = HideFlags.DontSave, vertices = at };
            m.SetUVs(0, uv);
            m.triangles = triangles;
            m.bounds = room;
            m.UploadMeshData(!Application.isEditor);
            return m;
        }
    }
}
