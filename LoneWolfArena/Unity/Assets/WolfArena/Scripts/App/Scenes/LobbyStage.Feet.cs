// The shade under the shoes (Unity's own, not in the Godot game): one soft dark oval on the plate under each foot of the hero and of
// every friend in the row, so that they stand on it and do not hang over it (the key light's own shadow is there from MEDIUM up
// only). It lies where the foot is, turned as the foot is, and is gone when the foot is ten centimetres up. One mesh and one draw for
// all of them, on every level; a frame of it allocates nothing.
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Game.World;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>One shoe's shade: how long and how wide it is (m), its colour in the middle (nothing at its edge), how high over
        /// the plate it lies and how high a foot hangs when nothing of it is left (m).</summary>
        public static readonly Vector2 SHOE_SHADE = new Vector2(0.34f, 0.16f);
        public static readonly Color SHOE_COLOR = new Color(5f / 255f, 9f / 255f, 10f / 255f, 0.55f);
        public const float SHOE_Y = 0.006f, SHOE_GONE = 0.1f;

        /// <summary>The joints of a foot that stands (m over the sole): its ankle's and its ball's, a little more than a shoe has.</summary>
        public const float ANKLE_UP = 0.11f, BALL_UP = 0.04f;

        /// <summary>The points of a shade: its middle, a ring half way out and its edge.</summary>
        public const int SHOE_RIM = 12, SHOE_POINTS = 1 + 2 * SHOE_RIM, SHOES = 2 * (LineupRules.SPOTS + 1);
        const float SHOE_MID = 0.55f, SHOE_MID_DARK = 0.7f;

        static readonly string[] ANKLES = { "foot_l", "foot_r" }, BALLS = { "ball_l", "ball_r" };
        static readonly Vector2[] shoeRing = ShoeRing();

        readonly Vector3[] shoeAt = new Vector3[SHOES * SHOE_POINTS];
        readonly Color[] shoeColor = new Color[SHOES * SHOE_POINTS];
        Mesh shoeMesh;

        static Vector2[] ShoeRing()
        {
            var ring = new Vector2[SHOE_RIM];
            for (int i = 0; i < SHOE_RIM; i++)
            {
                float a = 2f * Mathf.PI * i / SHOE_RIM;
                ring[i] = new Vector2(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f);
            }
            return ring;
        }

        void BuildShoes()
        {
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int s = 0; s < SHOES; s++)
            {
                int o = s * SHOE_POINTS, mid = o + 1, rim = mid + SHOE_RIM;
                for (int i = 0; i < SHOE_POINTS; i++)
                {
                    n.Add(Vector3.up);
                    uv.Add(Vector2.zero);
                }
                for (int i = 0; i < SHOE_RIM; i++)
                {
                    int k = (i + 1) % SHOE_RIM;
                    // (clockwise from above: along the foot is x of the ring, to its right is y)
                    t.AddRange(new[] { o, mid + i, mid + k, mid + i, rim + i, rim + k, mid + i, rim + k, mid + k });
                }
            }
            shoeMesh = new Mesh { name = "ShoeShades" };
            shoeMesh.MarkDynamic();
            shoeMesh.SetVertices(shoeAt);
            shoeMesh.SetNormals(n);
            shoeMesh.SetUVs(0, uv);
            shoeMesh.SetColors(shoeColor);
            shoeMesh.SetTriangles(t, 0, false);
            shoeMesh.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(10f, 2f, 12f));      // (the row and what is round it)
            made.Add(shoeMesh);
            Part("ShoeShades", Root.transform, shoeMesh, ShadowMaterial(), Vector3.zero, Vector3.one);
        }

        /// <summary>The yard's own life, once a frame: the shades follow the feet. Allocates nothing.</summary>
        public void StepYard()
        {
            if (shoeMesh == null)
                return;
            int s = 0;
            s = Shoes(Hero, heroHolder, s);
            foreach (KeyValuePair<string, Member> kv in members)
                if (s < SHOES)
                    s = Shoes(kv.Value.Model, kv.Value.Holder, s);
            for (int i = s * SHOE_POINTS; i < shoeAt.Length; i++)
            {
                shoeAt[i] = Vector3.zero;
                shoeColor[i] = Color.clear;
            }
            shoeMesh.SetVertices(shoeAt);
            shoeMesh.SetColors(shoeColor);
        }

        // the two shades of one figure from the place `s` on; returns the next free place
        int Shoes(ICharacterModel model, Transform holder, int s)
        {
            if (model == null || holder == null || !holder.gameObject.activeInHierarchy)
                return s;
            Transform root = Root.transform;
            float floor = root.InverseTransformPoint(holder.position).y;
            for (int foot = 0; foot < 2; foot++, s++)
            {
                Vector3 ankle = root.InverseTransformPoint(model.BonePosition(ANKLES[foot]));
                Vector3 ball = root.InverseTransformPoint(model.BonePosition(BALLS[foot]));
                float up = Mathf.Max(Mathf.Min(ankle.y - ANKLE_UP, ball.y - BALL_UP) - floor, 0f);
                Vector3 along = new Vector3(ball.x - ankle.x, 0f, ball.z - ankle.z);
                float reach = along.magnitude;
                float dark = reach > 0.02f ? SHOE_COLOR.a * Mathf.Clamp01(1f - up / SHOE_GONE) : 0f;
                along = reach > 0.02f ? along / reach : Vector3.forward;
                var right = new Vector3(along.z, 0f, -along.x);
                // (the ball is two thirds of the way from the heel to the toes: the middle of the shoe lies just before it)
                Vector3 middle = new Vector3(ankle.x, floor + SHOE_Y, ankle.z) + along * (reach * 0.6f);
                int o = s * SHOE_POINTS;
                Shade(o, middle, dark);
                for (int i = 0; i < SHOE_RIM; i++)
                {
                    Vector3 out_ = along * (shoeRing[i].x * SHOE_SHADE.x) + right * (shoeRing[i].y * SHOE_SHADE.y);
                    Shade(o + 1 + i, middle + out_ * SHOE_MID, dark * SHOE_MID_DARK);
                    Shade(o + 1 + SHOE_RIM + i, middle + out_, 0f);
                }
            }
            return s;
        }

        void Shade(int i, Vector3 at, float dark)
        {
            shoeAt[i] = at;
            shoeColor[i] = new Color(SHOE_COLOR.r, SHOE_COLOR.g, SHOE_COLOR.b, dark);
        }
    }
}
