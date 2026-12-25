// The sun's shadow of a body on the big map, whose land takes none (its houses' and trees' are painted): from MEDIUM up a second flat
// piece beside each fighter, in the same mesh and the same draw as the soft place under his feet. It goes from his feet along the
// sun's way, as long as he is high, and has a body's outline (WorldEffect.shader draws legs, trunk and head in it, soft at the edge).
// It ends earlier where the ground does not go on, is half as dark where the sun does not reach him, lies on shallow water, and moves
// off with him in a jump. LOW has the soft place alone. The hall's sun draws its shadows itself. Allocates nothing.
using UnityEngine;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    public sealed partial class FighterFootShade
    {
        /// The way the light of the sun goes on a map whose land takes no shadow of it, one metre long; zero: there is none such. The map
        /// says it and takes it back (BayWorld).
        public static Vector3 Sun { get; set; }

        /// How far it goes from his feet (m), standing, crouched and lying.
        public const float SUN_STANDS = 1.9f, SUN_CROUCHES = 1.3f, SUN_LIES = 0.4f;
        /// How dark it is at his feet and at his head, and how much of that is left in the shade of a wall.
        public const float SUN_FEET = 0.40f, SUN_HEAD = 0.28f, SUN_SHADED = 0.5f;
        /// Half the piece across (m): the body's outline in it is WorldEffect.shader's.
        public const float SUN_HALF = 0.36f;
        /// How far the ground at its end may lie off his own ground's slope (m), and the water over his ground it still lies on.
        public const float SUN_BENDS = 0.3f, SUN_WADES = 0.45f;

        const float SUN_FAR = 34f;                          // m toward the sun: what stands farther off throws no shadow on him

        /// One fighter's: how far his goes and how much higher its end lies than the slope, as it was asked and as it is drawn; how lit he is.
        struct Shadow
        {
            public bool Known;
            public float Asked, Long, Bend, Bent, Shines, Lit;
        }

        readonly Shadow[] shadows = new Shadow[ROOM];

        /// How many fighters have one in the last picture.
        public int SunShown { get; private set; }

        // how far his shadow can go and how high the ground lies there, and whether the sun sees him
        static void AskSun(ref Shadow s, in Foot f, Vector3 way, float want)
        {
            s.Asked = s.Bend = 0f;
            for (float l = want; f.Ground && l > want * 0.2f; l -= want * 0.25f)
            {
                Vector3 far = f.At + way * l;
                far.y = Slope(f, far);
                if (!Physics.Raycast(far + Vector3.up * 0.6f, Vector3.down, out RaycastHit hit, 1.2f, 1 << Layers.World, QueryTriggerInteraction.Ignore)
                    || Mathf.Abs(hit.point.y - far.y) > SUN_BENDS || hit.normal.y < 0.5f)
                    continue;
                s.Asked = l;
                s.Bend = hit.point.y - far.y;
                break;
            }
            s.Shines = Physics.Raycast(f.At + Vector3.up * 1.2f, -Sun, SUN_FAR, 1 << Layers.World, QueryTriggerInteraction.Ignore) ? SUN_SHADED : 1f;
            if (s.Known)
                return;
            s.Known = true;                                 // (he is seen for the first time: at once as it is)
            s.Long = s.Asked;
            s.Bent = s.Bend;
            s.Lit = s.Shines;
        }

        // how high his own ground's slope is at a place
        static float Slope(in Foot f, Vector3 at) => f.At.y - ((at.x - f.At.x) * f.Up.x + (at.z - f.At.z) * f.Up.z) / f.Up.y;

        // his piece for this picture; `whole` 1: he stands on the ground and is near
        void PutSun(int i, in Foot f, Vector3 at, float ground, float whole, float crouch, float prone, bool ask, float dt, ref Vector3 low, ref Vector3 high)
        {
            int c = (ROOM + i) * 4;
            ref Shadow s = ref shadows[i];
            Vector3 way = new Vector3(Sun.x, 0f, Sun.z);
            float flat = way.magnitude;
            if (flat < 0.05f || Sun.y > -0.05f || MapLook.Level < 1)
            {
                s.Known = false;
                None(c);
                return;
            }
            way /= flat;
            float want = Mathf.Lerp(Mathf.Lerp(SUN_STANDS, SUN_CROUCHES, crouch), SUN_LIES, prone);
            if (ask || !s.Known)
                AskSun(ref s, f, way, want);
            s.Long = Mathf.MoveTowards(s.Long, Mathf.Min(s.Asked, want), dt * 8f);
            s.Bent = Mathf.MoveTowards(s.Bent, s.Bend, dt * 2f);
            s.Lit = Mathf.MoveTowards(s.Lit, s.Shines, dt * 4f);
            float dark = whole * s.Lit * (1f - 0.6f * prone), wet = Effects.WaterHeight != null ? Effects.WaterHeight(new Vector3(at.x, ground, at.z)) : float.NaN;
            if (dark <= 0f || s.Long < 0.15f || wet - ground > SUN_WADES)
            {
                None(c);
                return;
            }
            Vector3 foot = at + way * (Mathf.Max(at.y - ground, 0f) * flat / -Sun.y), head = foot + way * s.Long, side = new Vector3(way.z, 0f, -way.x) * SUN_HALF;
            foot.y = Slope(f, foot) + LIFT;
            head.y = Slope(f, head) + s.Bent + LIFT;
            side.y = Slope(f, f.At + side) - f.At.y;
            if (wet > ground)                               // (on the water, not on its bed)
            {
                foot.y = Mathf.Max(foot.y, wet + LIFT);
                head.y = Mathf.Max(head.y, wet + LIFT);
                side.y = 0f;
            }
            // (its shade is written as less than nothing: so the program knows the body's outline from the soft place)
            Put(c, foot - side, -1f, -1f, -SUN_FEET * dark, ref low, ref high);
            Put(c + 1, head - side, -1f, 1f, -SUN_HEAD * dark, ref low, ref high);
            Put(c + 2, head + side, 1f, 1f, -SUN_HEAD * dark, ref low, ref high);
            Put(c + 3, foot + side, 1f, -1f, -SUN_FEET * dark, ref low, ref high);
            SunShown++;
        }
    }
}
