// How a fighter falls when he is out, engine-free: his joints as he stood, ran or lay in the last picture, let go. They keep
// their bones' lengths, bend only the way joints bend, and lie on the floor and against walls, not in them. The shot pushes his
// chest the way it flies and his own run carries him on, so he goes over backwards, forwards or to a side with a turn; with no
// push, or no room, his knees give way and he goes down on them and over. Not from the Godot game, whose one clip fell the same
// way each time with both arms spread (Tools/ported_from/body.txt). Lengths in metres, in his own frame as he went down: x to
// his right, y up, z ahead, his feet at 0. Nothing is allocated once it is made; he lies still after a second or so.
using System;

namespace WolfArena.Core.Rules.Character
{
    public enum FallWay
    {
        Back, Forward, Side, Knees,
    }

    public sealed class FallingBody
    {
        // the joints
        public const int HipL = 0, HipR = 1, Waist = 2, Chest = 3, ShoulderL = 4, ShoulderR = 5, Neck = 6, Head = 7, ElbowL = 8, ElbowR = 9,
            HandL = 10, HandR = 11, KneeL = 12, KneeR = 13, AnkleL = 14, AnkleR = 15, ToeL = 16, ToeR = 17;
        public const int Points = 18;

        /// He lies still after this long at the latest (s).
        public const double LONGEST = 1.0;

        /// The floor where he falls: Cells x Cells heights, CELL m from one to the next.
        public const int Cells = 5;
        public const float CELL = 0.55f;

        const double Tick = 1.0 / 120.0;
        const int Rounds = 6;
        internal const double Pace = 1.7;           // his own clock goes so much faster than the game's (the times below are its own):
                                                    // his head and his hips are down in about 0.3 s, he lies still in 0.6 to 0.9
        const float Pull = 12.5f;                   // m/s2
        const float Far = 9f;                       // (no limit)
        const float Step1 = 0.12f;                  // m: over a higher step than this no joint slides
        const float Topples = 0.20f, KneelsFor = 0.30f;   // s: from then on a trunk that is still up goes over; from his knees
        const float Softly = 0.015f;                // m: so far at once a joint is led back to where it can be
        const float Quickest = 0.058f;              // m in a tick: 7.0 m/s (12 of the game's): 0.23 m in a picture of four ticks
        const float Lying = 0.75f;                  // m: whose head is no higher than this lies already
        const float Legs = 1.07f;                   // the trunk's mass over the legs'
        const float Cone = 0.47f;                   // the cosine of how far a thigh swings about its middle (62 degrees)

        // how thick he is round a joint (m), and how easily it moves (one over its mass)
        static readonly float[] Thick =
        {
            0.105f, 0.105f, 0.100f, 0.115f, 0.085f, 0.085f, 0.075f, 0.105f, 0.045f, 0.045f, 0.040f, 0.040f, 0.055f, 0.055f, 0.050f, 0.050f, 0.020f, 0.020f,
        };
        static readonly float[] Light =
        {
            0.8f, 0.8f, 0.7f, 0.6f, 0.9f, 0.9f, 0.9f, 1.1f, 2.2f, 2.2f, 3.2f, 3.2f, 1.3f, 1.3f, 2.2f, 2.2f, 3.5f, 3.5f,
        };

        // the bones between them, and the joints that carry the next one along
        static readonly int[] BoneA = { HipL, HipL, HipR, Chest, Chest, ShoulderL, Chest, ShoulderL, ShoulderR, Waist, Neck, ShoulderL, ShoulderR, ElbowL, ElbowR, HipL, HipR, KneeL, KneeR, AnkleL, AnkleR };
        static readonly int[] BoneB = { HipR, Waist, Waist, ShoulderL, ShoulderR, ShoulderR, Neck, Neck, Neck, Chest, Head, ElbowL, ElbowR, HandL, HandR, KneeL, KneeR, AnkleL, AnkleR, ToeL, ToeR };
        const int ArmL = 11, ArmR = 12;                                         // (the upper arms among them)
        static readonly int[] CarriedBy = { Waist, Waist, Chest, Chest, Chest, Chest, Chest, Neck, ShoulderL, ShoulderR, ElbowL, ElbowR, HipL, HipR, KneeL, KneeR, AnkleL, AnkleR };

        // two joints that come no nearer to each other than Min and no farther than Max (at the start: than they are)
        struct Range
        {
            public int A, B;
            public float Min, Max, Min0, Max0, Firm, Grows;                     // (Grows: s from the start's to the last)
        }

        /// The joints now.
        public readonly GVec3[] At = new GVec3[Points];

        /// How he falls, how long he has (s), and that he lies still.
        public FallWay Way { get; private set; }
        public double Time => clock / Pace;
        public bool Still { get; private set; }

        // where a joint was a tick ago, less what the joints' own rules moved it (that gives no speed), and truly; and where it
        // last had floor under it
        readonly GVec3[] was = new GVec3[Points], from = new GVec3[Points], free = new GVec3[Points];
        readonly float[] low = new float[Points];                               // how high over the floor it was at the start, at most Thick
        readonly float[] under = new float[Points];                             // the floor under it
        readonly bool[] down = new bool[Points];
        readonly float[] bone = new float[21];
        readonly float[] trunk = new float[4];                                  // the shoulders over the hips: left, right, and across
        readonly Range[] ranges = new Range[24];
        int count;
        float legL, legR, thigh, upper, straight;                               // (straight: from a knee to the chest of a man who stands)
        int loose;                                                              // which leg lies bent more
        GVec3 nods;                                                             // the head over the neck, in the chest's frame
        float giveL, giveR, stands;                                             // s until a knee gives way, and the trunk
        double left, calm, clock;
        readonly bool[] stuck = new bool[Points];                               // before a step too high for it
        bool lies, room;                                                        // (room: ahead of him)
        bool crouched;                                                          // he fell out of a crouch

        // the walls about him: a point and the way it faces
        const int MostWalls = 16;
        readonly GVec3[] wallAt = new GVec3[MostWalls], wallOut = new GVec3[MostWalls];
        readonly float[] wallTop = new float[MostWalls];
        readonly float[] floor = new float[Cells * Cells];
        int walls;
        GVec3 middle;                                                           // of the cells

        /// The joints are to be put in At, the floor (CellAt, SetFloor) and the walls (AddWall) told, then Start with the same
        /// shot and run. Clear: a level floor and no wall; the cells lie about the place he falls to.
        public void Clear(GVec3 shot, GVec3 run)
        {
            walls = 0;
            Array.Clear(floor, 0, floor.Length);
            GVec3 go = Going(shot, run);
            middle = go.LengthSquared() > 0.5f ? go.Normalized() * 0.6f : new GVec3(0f, 0f, 0.3f);
        }

        // the way the shot and his run carry him (m/s)
        static GVec3 Going(GVec3 shot, GVec3 run) => new GVec3(shot.x, 0f, shot.z) * 2.2f + new GVec3(run.x, 0f, run.z) * 0.6f;

        /// A wall or a crate near him: a point of it, the way it faces (level), how high it goes (m).
        public void AddWall(GVec3 at, GVec3 facing, float top)
        {
            if (walls >= MostWalls)
                return;
            wallAt[walls] = at;
            wallTop[walls] = top;
            wallOut[walls++] = facing;
        }

        /// Where a cell of the floor lies (x, z).
        public GVec3 CellAt(int cell) => middle + new GVec3((cell % Cells - Cells / 2) * CELL, 0f, (cell / Cells - Cells / 2) * CELL);

        public void SetFloor(int cell, float height) => floor[cell] = height;

        /// The floor's height at a place (m).
        public float FloorAt(float x, float z)
        {
            float gx = Math.Min(Math.Max((x - middle.x) / CELL + Cells / 2, 0f), Cells - 1.001f);
            float gz = Math.Min(Math.Max((z - middle.z) / CELL + Cells / 2, 0f), Cells - 1.001f);
            int i = (int)gx, j = (int)gz, c = j * Cells + i;
            float a = floor[c], b = floor[c + 1], d = floor[c + Cells], e = floor[c + Cells + 1];
            if (a == b && a == d && a == e)
                return a;
            gx -= i;
            gz -= j;
            if (Math.Max(Math.Max(a, b), Math.Max(d, e)) - Math.Min(Math.Min(a, b), Math.Min(d, e)) > 0.35f)
                return gz < 0.5f ? (gx < 0.5f ? a : b) : (gx < 0.5f ? d : e);   // (an edge: this side or that)
            return (a * (1f - gx) + b * gx) * (1f - gz) + (d * (1f - gx) + e * gx) * gz;
        }

        /// How far it is from him to a wall that way (level, one long), m.
        public float RoomTo(GVec3 way)
        {
            float least = Far;
            for (int i = 0; i < walls; i++)
            {
                float against = -way.Dot(wallOut[i]);
                if (against > 0.35f)
                    least = Math.Min(least, -wallAt[i].Dot(wallOut[i]) / against);
            }
            return Math.Max(least, 0f);
        }

        /// How he goes down: by the shot that hit him (the way it flies, level; ZERO: none known), his run (m/s) and `chance`
        /// (0..1: of a man who stands and is hit from the front one in three goes down on his knees).
        public static FallWay WayOf(GVec3 shot, GVec3 run, double chance)
        {
            GVec3 go = Going(shot, run);
            float l = go.Length();
            if (l < 0.7f || (run.Length() < 1f && shot.z < -0.5f && chance < 0.33))
                return FallWay.Knees;
            if (Math.Abs(go.x) > l * 0.72f)
                return FallWay.Side;
            return go.z < 0f ? FallWay.Back : FallWay.Forward;
        }

        /// He is let go, from the joints in At. `chance` (0..1) makes two falls the same way differ.
        public void Start(GVec3 shot, GVec3 run, double chance)
        {
            left = calm = clock = 0.0;
            Still = false;
            for (int i = 0; i < bone.Length; i++)
                bone[i] = At[BoneA[i]].DistanceTo(At[BoneB[i]]);
            trunk[0] = At[HipL].DistanceTo(At[ShoulderL]);
            trunk[1] = At[HipR].DistanceTo(At[ShoulderR]);
            trunk[2] = At[HipL].DistanceTo(At[ShoulderR]);
            trunk[3] = At[HipR].DistanceTo(At[ShoulderL]);
            upper = bone[11];
            thigh = bone[15];
            legL = At[HipL].DistanceTo(At[AnkleL]);
            legR = At[HipR].DistanceTo(At[AnkleR]);
            GVec3 hips = (At[HipL] + At[HipR]) * 0.5f;
            Frame(out GVec3 across, out GVec3 up, out GVec3 front);
            GVec3 nod = At[Head] - At[Neck];
            nods = new GVec3(nod.Dot(across), nod.Dot(up), nod.Dot(front));

            Way = WayOf(shot, run, chance);
            run *= (float)(1.0 / Pace);                                         // (he goes on as fast as he ran)
            GVec3 go = new GVec3(shot.x, 0f, shot.z) * 2.2f + new GVec3(run.x, 0f, run.z) * 0.35f;
            float side = chance * 7.0 % 1.0 < 0.5 ? -1f : 1f, turn = (Way == FallWay.Side ? 2.4f : 1.2f) * side;    // rad/s about the upright
            if (Way != FallWay.Knees && go.LengthSquared() > 0.01f && RoomTo(go.Normalized()) < 0.75f)
                Way = FallWay.Knees;                                            // (a wall: he slides down before it)
            crouched = hips.y - FloorAt(hips.x, hips.z) < 0.65f && At[Head].y - FloorAt(At[Head].x, At[Head].z) >= Lying;
            if (crouched && Way == FallWay.Knees)
            {
                Way = FallWay.Side;                                             // (he is on a knee already: he goes over)
                go = new GVec3(side * 1.1f, 0f, -0.4f);
            }
            float push = 0.85f + 0.3f * (float)(chance * 11.0 % 1.0), bend = 0.88f;
            giveL = giveR = 0.10f;
            stands = 0.05f;
            room = RoomTo(new GVec3(0f, 0f, 1f)) > 1.2f;
            if (Way == FallWay.Knees)
            {
                push = 0.12f;
                turn *= 0.6f;
                giveL = giveR = 0f;
                stands = 0.20f;
                bend = room ? 0.78f : 0.60f;
            }
            else if (Way == FallWay.Forward)
            {
                giveL = giveR = 0.03f;
                bend = 0.92f;
            }
            else if (Way == FallWay.Side)
            {
                giveL = go.x < 0f ? 0.20f : 0.04f;                              // (he goes over the leg on that side)
                giveR = go.x < 0f ? 0.04f : 0.20f;
                push *= 1.3f;
            }
            float low0 = FloorAt(At[Head].x, At[Head].z);
            lies = At[Head].y - low0 < Lying;
            if (lies)
            {
                Way = Way == FallWay.Knees ? FallWay.Forward : Way;             // (he only goes limp)
                push = 0.35f;
                giveL = giveR = stands = 0f;
                turn = 0f;
            }
            if (chance < 0.5)
                giveL += Way == FallWay.Knees ? 0.02f : 0.07f;
            else
                giveR += Way == FallWay.Knees ? 0.02f : 0.07f;

            count = 0;
            float leg = thigh + bone[17], arm = upper + bone[13];
            straight = thigh + hips.DistanceTo(At[Waist]) + bone[9];
            loose = chance * 5.0 % 1.0 < 0.5 ? 0 : 1;
            for (int i = 0; i < 4; i++)
                Limit(i == 0 || i == 2 ? HipL : HipR, i == 0 || i == 3 ? ShoulderL : ShoulderR, trunk[i] * 0.86f, trunk[i] * 1.07f, 0.8f);
            Limit(Waist, Neck, (bone[9] + bone[6]) * 0.92f, Far, 0.8f);
            for (int s = 0; s < 2; s++)
            {
                Limit(HipL + s, AnkleL + s, leg * 0.42f, Far, 1f);
                Limit(KneeL + s, Chest, straight * bend, Far, 0.5f);   // (the thigh no nearer to the chest)
                Limit(KneeL + s, ToeL + s, bone[17] * 0.98f, bone[17] * 1.27f, 0.6f);
                Limit(KneeL + s, AnkleR - s, 0.11f, Far, 0.6f);
                Limit(ShoulderL + s, HandL + s, arm * 0.45f, Far, 1f);
                Limit(HandL + s, Head, 0.17f, Far, 0.6f);
            }
            Limit(KneeL, KneeR, 0.14f, 0.60f, 0.6f);
            Limit(AnkleL, AnkleR, 0.12f, 0.85f, 0.6f);
            Limit(HandL, HandR, 0.10f, Far, 0.6f);
            Limit(ElbowL, ElbowR, 0.30f, Far, 0.5f);

            for (int i = 0; i < Points; i++)
            {
                // (what he stands in already is his floor)
                int cell = CellOf(At[i]);
                if (floor[cell] > At[i].y)
                    floor[cell] = Math.Min(At[i].y, 0f);
            }
            float tall = Math.Max(At[Head].y, 0.4f);
            for (int i = 0; i < Points; i++)
            {
                float high = At[i].y / tall, share = high * high;               // (the head and the chest most, the feet not)
                var v = new GVec3(run.x * 0.6f + go.x * push * share * 1.25f + turn * (At[i].z - hips.z) * high, 0f,
                    run.z * 0.6f + go.z * push * share * 1.25f - turn * (At[i].x - hips.x) * high);
                if (Way == FallWay.Knees && i < AnkleL)
                {
                    // (his knees go ahead and he comes after them; at a wall he sinks down where he is)
                    v.z += room ? 0.4f : 0.3f;
                    if (i >= Chest && i <= Head)
                        v.x += side * 0.55f;
                }
                was[i] = At[i] - v * (float)Tick;
                under[i] = FloorAt(At[i].x, At[i].z);
                free[i] = At[i];
                low[i] = Math.Min(Math.Max(At[i].y - under[i], 0.004f), Thick[i]);
                down[i] = false;
            }
        }

        int CellOf(GVec3 at)
        {
            int i = (int)Math.Round((at.x - middle.x) / CELL) + Cells / 2, j = (int)Math.Round((at.z - middle.z) / CELL) + Cells / 2;
            return Math.Min(Math.Max(j, 0), Cells - 1) * Cells + Math.Min(Math.Max(i, 0), Cells - 1);
        }

        void Limit(int a, int b, float min, float max, float firm)
        {
            float d = At[a].DistanceTo(At[b]);
            ranges[count++] = new Range
            {
                A = a, B = b, Min = min, Max = max, Min0 = Math.Min(min, d), Max0 = Math.Max(max, d), Firm = firm,
                Grows = b == Chest ? 1f : 0.35f,                                // (whom his crouch has bent opens slowly)
            };
        }

        // the chest's own frame
        void Frame(out GVec3 across, out GVec3 up, out GVec3 front)
        {
            across = (At[ShoulderR] - At[ShoulderL]).Normalized();
            front = across.Cross(At[Neck] - At[Chest]).Normalized();
            up = front.Cross(across);
        }

        /// One picture of the fall.
        public void Step(double delta)
        {
            if (Still)
                return;
            left += Math.Min(delta, 0.1) * Pace;
            while (left >= Tick && !Still)
            {
                left -= Tick;
                One();
            }
        }

        void One()
        {
            clock += Tick;
            float t = (float)clock;
            const float fall = Pull * (float)(Tick * Tick);
            // nobody stays upright: a trunk that is still high after a while goes on over, the way it leans; from a seat, back
            // from his knees
            GVec3 hips = (At[HipL] + At[HipR]) * 0.5f, knees = (At[KneeL] + At[KneeR]) * 0.5f, over = At[Head] - hips;
            if (hips.y - under[HipL] < 0.3f && (hips - knees).LengthSquared() > 0.06f)
                over = (hips - knees).Normalized() * 0.6f + over * 0.4f;
            over.y = 0f;
            float lean = over.Length();
            bool high = At[Chest].y - under[Chest] > 0.3f || At[Neck].y - under[Neck] > 0.36f;     // (or he is propped on an elbow)
            float rest = t < 0.6f ? 0.982f : Math.Max(0.982f - (t - 0.6f) * (high ? 0f : 0.5f), 0.85f);    // (he comes to rest)
            over = t < (Way == FallWay.Knees ? KneelsFor : Topples) || lies || !high ? GVec3.ZERO
                : (lean > 0.03f ? over / lean : (At[ShoulderR] - At[ShoulderL]).Normalized()) * ((7f + 25f * Math.Max(t - 0.4f, 0f)) * (float)(Tick * Tick));
            bool sinks = Way == FallWay.Knees && t < 0.32f;                      // (onto his knees: they go ahead and he over them)
            float onward = (room ? 8f : 2f) * (float)(Tick * Tick);
            for (int i = 0; i < Points; i++)
            {
                GVec3 v = At[i] - was[i];
                GVec3 with = At[CarriedBy[i]] - was[CarriedBy[i]];
                v = v * rest + with * 0.016f;
                if (v.y > 0f)
                    v.y *= 0.88f;                                               // (nothing kicks up)
                if (down[i])
                {
                    float hold = i >= AnkleL ? 0.78f : high && i >= ElbowL && i <= HandR ? 0.97f : 0.86f;   // (the floor holds him; his arms do not)
                    v.x *= hold;
                    v.z *= hold;
                }
                was[i] = from[i] = At[i];
                v.y -= fall;
                if (sinks && i < AnkleL)
                    v.z += onward;
                v += i >= Chest && i <= Head ? over : i < Waist || i >= KneeL ? over * -Legs : GVec3.ZERO;
                At[i] += v;
                down[i] = false;
                float h = FloorAt(At[i].x, At[i].z);
                stuck[i] = h > under[i] + 0.01f && h > was[i].y + Step1;
                if (stuck[i])
                {
                    // (a step too high for it: back to where it was free)
                    GVec3 back = free[i] - At[i];
                    back.y = 0f;
                    back = back.LimitLength(0.05f);
                    was[i] = At[i] + back;
                    was[i].y -= v.y;
                    At[i] += back;                                              // (without speed)
                }
                else
                {
                    under[i] = h;
                    free[i] = At[i];
                }
            }
            // his legs stretch out as he goes down: at the hips and the knees, with less force than his weight has
            float reach = 6f * (float)(Tick * Tick) * Math.Min(Math.Max(Math.Min((t - (Way == FallWay.Knees ? 0.42f : 0.15f)) * 4f, (1f - t) * 4f), 0f), 1f);
            if (reach > 0f)
            {
                GVec3 along = ((At[HipL] + At[HipR]) * 0.5f - At[Neck]).Normalized();
                for (int s = 0; s < 2; s++)
                {
                    GVec3 leg = (At[KneeL + s] - At[HipL + s]).Normalized(), shin = (At[AnkleL + s] - At[KneeL + s]).Normalized();
                    Bend(KneeL + s, HipL + s, Neck, (along - leg * leg.Dot(along)) * reach, 1f, 1f);
                    if (s != loose)
                        Bend(AnkleL + s, KneeL + s, HipL + s, (leg - shin * shin.Dot(leg)) * reach, 1f, 1f);
                }
            }
            if (!high && t > 0.45f)
            {
                // hips on top of the knees, or a knee on top of its foot, tip over to the side
                GVec3 aside = (At[HipR] - At[HipL]) * (6f * (float)(Tick * Tick) / bone[0]);
                aside.y = 0f;
                if (hips.y - under[HipL] > 0.22f)
                {
                    float s = loose == 0 ? 1f : -1f;
                    At[HipL] += aside * s;
                    At[HipR] += aside * s;
                    At[Waist] += aside * s;
                }
                if (At[KneeL].y - under[KneeL] > 0.2f)
                    At[KneeL] -= aside;
                if (At[KneeR].y - under[KneeR] > 0.2f)
                    At[KneeR] += aside;
            }
            for (int round = 0; round < Rounds; round++)
                Solve(t);
            float most = 0f;
            for (int i = 0; i < Points; i++)
            {
                // (who falls does not rise again, whatever his limbs meet, and no joint is quicker than a fall makes it)
                if (stuck[i] || FloorAt(At[i].x, At[i].z) > Math.Max(under[i] + 0.01f, At[i].y + Step1))
                {
                    At[i].x = free[i].x;                                        // (no limb pulls it into the step)
                    At[i].z = free[i].z;
                }
                GVec3 d = (At[i] - from[i]).LimitLength(Quickest);
                d.y = Math.Min(d.y, i <= Head ? 0.0035f : i < KneeL ? 0.020f : 0.008f);
                At[i] = from[i] + d;
                most = Math.Max(most, d.LengthSquared());
            }
            calm = most < 0.0022f * 0.0022f && !(high && walls == 0) ? calm + Tick : 0.0;   // (0.26 m/s)
            if (calm > 0.12 || Time > LONGEST)
                Still = true;
        }

        void Solve(float t)
        {
            float thick = Math.Min(t / 0.35f, 1f);
            for (int i = 0; i < bone.Length; i++)
                if (i != ArmL && i != ArmR)
                    Keep(BoneA[i], BoneB[i], bone[i], bone[i], 1f);
            Drag(ShoulderL, ElbowL, bone[ArmL]);
            Drag(ShoulderR, ElbowR, bone[ArmR]);
            for (int i = 0; i < count; i++)
            {
                Range r = ranges[i];
                float grown = Math.Min(t / r.Grows, 1f);
                Keep(r.A, r.B, r.Min0 + (r.Min - r.Min0) * grown, r.Max0 + (r.Max - r.Max0) * grown, r.Firm);
            }

            // the trunk keeps its shape, firmly at first
            float firm = t < stands ? 0.35f : Math.Max(0.35f - (t - stands) * 1.6f, 0.03f);
            for (int i = 0; i < 4; i++)
                Keep(i == 0 || i == 2 ? HipL : HipR, i == 0 || i == 3 ? ShoulderL : ShoulderR, trunk[i], trunk[i], firm);

            // the legs carry him until they give way
            if (t < giveL + 0.12f)
                Keep(HipL, AnkleL, legL, Far, t < giveL ? 0.7f : 0.7f * (giveL + 0.12f - t) / 0.12f);
            if (t < giveR + 0.12f)
                Keep(HipR, AnkleR, legR, Far, t < giveR ? 0.7f : 0.7f * (giveR + 0.12f - t) / 0.12f);
            if (Way == FallWay.Knees && t < stands)
            {
                // (the trunk upright over the hips)
                GVec3 off = At[Chest] - (At[HipL] + At[HipR]) * 0.5f;
                Shift(Chest, new GVec3(-off.x, 0f, 0.03f - off.z), 0.08f * (1f - t / stands));
            }

            GVec3 right = (At[HipR] - At[HipL]).Normalized();
            GVec3 up = (At[Waist] - (At[HipL] + At[HipR]) * 0.5f).Normalized();
            GVec3 ahead = right.Cross(up);
            Leg(HipL, KneeL, AnkleL, right, up, ahead, -1f);
            Leg(HipR, KneeR, AnkleR, right, up, ahead, 1f);
            if (!lies && t > (crouched ? 0f : 0.35f))
            {
                float k = crouched ? Math.Min(t * 3f, 0.5f) : Math.Min(t - 0.35f, 0.15f);
                Unfold(HipL, KneeL, AnkleL, right, up, ahead, -1f, loose == 0, k);
                Unfold(HipR, KneeR, AnkleR, right, up, ahead, 1f, loose == 1, k);
            }

            Frame(out GVec3 across, out GVec3 upright, out GVec3 front);
            Arm(ShoulderL, ElbowL, HandL, HipL, front, across * -1f);
            Arm(ShoulderR, ElbowR, HandR, HipR, front, across);

            // the head over the neck, as he held it at first; never bent farther than a neck bends
            GVec3 nod = At[Head] - At[Neck], wish = across * nods.x + upright * nods.y + front * nods.z;
            float neck = Math.Max(0.30f - t * 0.5f, 0.005f), over = nod.Dot(upright), least = bone[10] * 0.70f;
            if (over < least)
                neck = Math.Max(neck, Math.Min((least - over) / bone[10] * 2f, 0.8f));
            Bend(Head, Neck, Waist, wish - nod, neck);

            for (int i = 0; i < Points; i++)
            {
                float r = under[i] + low[i] + (Thick[i] - low[i]) * thick;
                if (At[i].y < r)
                {
                    At[i].y = r;
                    down[i] = true;
                }
                for (int w = 0; w < walls; w++)
                {
                    GVec3 d = At[i] - wallAt[w], n = wallOut[w];
                    float off = d.x * n.x + d.z * n.z, along = d.x * n.z - d.z * n.x;
                    if (off < Thick[i] && off > -0.6f && At[i].y < wallTop[w] && along * along < (wallTop[w] > 1f ? 4f : 0.8f))    // (a wall goes on, a crate ends)
                        At[i] += n * (Thick[i] - off);
                }
            }
            Slip(ShoulderL, ElbowL, bone[ArmL], across * -1f);
            Slip(ShoulderR, ElbowR, bone[ArmR], across);
        }

        // a leg: the thigh not across the other one, and in a cone about the way ahead and down (on its side: 1 the right one), so
        // hardly back, no higher to the side than a man can lift it; the shin goes back from the thigh, never ahead of it
        void Leg(int hip, int knee, int ankle, GVec3 right, GVec3 up, GVec3 ahead, float side)
        {
            GVec3 middle = (At[HipL] + At[HipR]) * 0.5f;
            float outward = (At[knee] - middle).Dot(right) * side;
            if (outward < 0.02f)
                Bend(knee, hip, Neck, right * (side * Math.Min(0.02f - outward, Softly)), 0.6f);
            GVec3 about = ahead * 0.65f - up * 0.75f + right * (side * 0.12f), along = (At[knee] - At[hip]).Normalized();
            float with = along.Dot(about);
            if (with < Cone)
                Bend(knee, hip, Neck, (about - along * with).Normalized() * Math.Min((Cone - with) * thigh, Softly), 0.6f);
            float over = -0.12f - (At[ankle] - middle).Dot(right) * side;
            if (over > 0f)
                Bend(ankle, knee, hip, right * (side * Math.Min(over, Softly)), 0.6f);
            GVec3 front = (At[knee] - At[hip]).Cross(right);
            float l = front.Length();
            if (l < 0.2f * thigh)
                return;
            front = front / l;
            float before = (At[ankle] - At[knee]).Dot(front) + 0.02f;
            if (before > 0f)
                Bend(ankle, knee, hip, front * -Math.Min(before, Softly * 1.5f), 0.7f);
        }

        // out of a crouch a leg comes out from under him to how a man lies: hardly bent, or (`bent`) the knee drawn up a little
        void Unfold(int hip, int knee, int ankle, GVec3 right, GVec3 up, GVec3 ahead, float side, bool bent, float k)
        {
            float before = ahead.y < -0.3f ? 0f : bent ? 0.6f : 0.2f;
            GVec3 thighTo = (right * (side * 0.2f) - up + ahead * before).Normalized();
            GVec3 shinTo = (right * (side * 0.1f) - up - ahead * (bent ? 0.6f : 0.15f)).Normalized();
            Toward(knee, hip, Neck, thighTo, k);
            Toward(ankle, knee, hip, shinTo, k);
        }

        void Toward(int end, int joint, int other, GVec3 to, float k)
        {
            GVec3 one = At[end] - At[joint];
            float l = one.Length();
            if (l < 0.01f)
                return;
            GVec3 way = to * l - one;
            way -= one * (way.Dot(one) / (l * l));
            Bend(end, joint, other, way.LimitLength(Softly), k);
        }

        // an arm: the elbow not behind the back, elbow and hand not in the trunk
        void Arm(int shoulder, int elbow, int hand, int hip, GVec3 front, GVec3 outward)
        {
            float back = -0.45f * upper - (At[elbow] - At[shoulder]).Dot(front);
            if (back > 0f)
                Bend(elbow, shoulder, hip, front * Math.Min(back, Softly), 0.6f);
            float inward = -0.35f * upper - (At[elbow] - At[shoulder]).Dot(outward);
            if (inward > 0f)
                Bend(elbow, shoulder, hip, outward * Math.Min(inward, Softly), 0.6f);
            OutOfTrunk(elbow, 0.165f);
            OutOfTrunk(hand, 0.150f);
        }

        // at a joint: `end` turns about it by `way`, k of it, against `other` beyond the joint; both shares and the joint's own
        // step are such that the three together are neither carried off nor turned: so no bend drives a lying man about
        void Bend(int end, int joint, int other, GVec3 way, float k, float speed = 0.1f)
        {
            GVec3 one = At[end] - At[joint], two = At[other] - At[joint], n = one.Cross(way);
            float l = n.Length(), a = one.LengthSquared();
            if (l < 1e-9f || a < 1e-6f)
                return;
            n = n / l;
            two -= n * two.Dot(n);
            float me = 1f / Light[end], mo = 1f / Light[other], all = me + mo + 1f / Light[joint];
            GVec3 s = one * me + two * mo;
            float first = me * (a - s.Dot(one) / all), second = mo * (two.LengthSquared() - s.Dot(two) / all), sum = first + second;
            if (sum < 1e-6f)
                return;
            float turn = l / a * k / sum;
            GVec3 d1 = n.Cross(one) * (turn * second), d2 = n.Cross(two) * (-turn * first), with = (d1 * me + d2 * mo) * (-1f / all);
            Move(end, d1 + with, speed);
            Move(other, d2 + with, speed);
            Move(joint, with, speed);
        }

        // a joint by `way`; only `speed` of it goes on
        void Move(int i, GVec3 way, float speed)
        {
            At[i] += way;
            was[i] += way * (1f - speed);
        }

        void OutOfTrunk(int point, float far)
        {
            GVec3 a = At[Waist], along = At[Neck] - a;
            float k = Math.Min(Math.Max((At[point] - a).Dot(along) / Math.Max(along.LengthSquared(), 1e-6f), 0f), 1f);
            GVec3 d = At[point] - (a + along * k);
            float l = d.Length();
            if (l >= far || l < 1e-5f)
                return;
            float sum = Light[point] + (1f - k) * (1f - k) * Light[Waist] + k * k * Light[Neck];
            GVec3 c = d * (Math.Min(far - l, 2f * Softly) / l / sum);
            Move(point, c * Light[point], 0.1f);
            Move(Waist, c * (-Light[Waist] * (1f - k)), 0.1f);
            Move(Neck, c * (-Light[Neck] * k), 0.1f);
        }

        // the chest by `way` from the hips
        void Shift(int a, GVec3 way, float k)
        {
            GVec3 c = way * (k / (Light[a] + 0.25f * (Light[HipL] + Light[HipR])));
            At[a] += c * Light[a];
            At[HipL] -= c * (Light[HipL] * 0.5f);
            At[HipR] -= c * (Light[HipR] * 0.5f);
        }

        // the upper arm: it goes with the shoulder and hardly holds it up
        void Drag(int shoulder, int elbow, float length)
        {
            GVec3 d = At[elbow] - At[shoulder];
            float l = d.Length();
            if (l < 1e-6f)
                return;
            d *= (l - length) / l;
            At[elbow] -= d * 0.92f;
            At[shoulder] += d * 0.08f;
        }

        // an elbow on the floor under a shoulder that comes down slides out of its way
        void Slip(int shoulder, int elbow, float length, GVec3 outward)
        {
            if (!down[elbow])
                return;
            GVec3 d = At[elbow] - At[shoulder];
            float far = length * length - d.y * d.y;
            d.y = 0f;
            float l = d.Length();
            if (far <= l * l)
                return;
            if (l < 0.02f)
                d = new GVec3(outward.x, 0f, outward.z);
            At[elbow] += d.Normalized() * Math.Min((float)Math.Sqrt(far) - l, Softly);
        }

        // two joints not nearer to each other than `min` and not farther than `max`, by `k` of the way
        void Keep(int a, int b, float min, float max, float k)
        {
            float dx = At[b].x - At[a].x, dy = At[b].y - At[a].y, dz = At[b].z - At[a].z, l = dx * dx + dy * dy + dz * dz;
            bool near = l < min * min;
            if ((!near && l <= max * max) || l < 1e-12f)
                return;
            l = (float)Math.Sqrt(l);
            k *= (l - (near ? min : max)) / (l * (Light[a] + Light[b]));
            float ka = k * Light[a], kb = k * Light[b];
            At[a].x += dx * ka;
            At[a].y += dy * ka;
            At[a].z += dz * ka;
            At[b].x -= dx * kb;
            At[b].y -= dy * kb;
            At[b].z -= dz * kb;
        }
    }

    /// <summary>
    /// His gun as he lets go of it: its muzzle, its butt and the foot of its grip, falling, turning, lying on its side on the
    /// floor in the end. The same frame as the body's.
    /// </summary>
    public sealed class FallingGun
    {
        public const int Muzzle = 0, Butt = 1, Grip = 2;
        const double Tick = 1.0 / 120.0;
        const float Pull = 12.5f, Half = 0.024f;        // half as thick as a gun is wide (m)

        /// So long his hand still holds it (s). Its clock goes with his (FallingBody.Pace).
        public const double HELD = 0.15;

        public readonly GVec3[] At = new GVec3[3];
        public bool Still { get; private set; }

        readonly GVec3[] was = new GVec3[3];
        readonly float[] apart = new float[3], ground = new float[3];
        double left, time, calm;

        /// It goes on from the points in At, at `v` (m/s).
        public void Start(GVec3 v)
        {
            left = time = calm = 0.0;
            Still = false;
            for (int i = 0; i < 3; i++)
            {
                apart[i] = At[i].DistanceTo(At[(i + 1) % 3]);
                was[i] = At[i] - v * (float)(Tick / FallingBody.Pace);
            }
            held = At[Grip];
        }

        /// One picture: `hand`: where his hand has its grip now (while it holds it); `aside`: the way it slips out of it (m/s);
        /// `on`: the floor.
        public void Step(double delta, GVec3 hand, GVec3 aside, FallingBody on)
        {
            if (Still)
                return;
            left += Math.Min(delta, 0.1) * FallingBody.Pace;
            GVec3 from = held;
            double all = left;
            while (left >= Tick && !Still)
            {
                left -= Tick;
                const double let = HELD * FallingBody.Pace;
                bool holds = time < let;
                One(on);
                if (!holds)
                    continue;
                held = from.Lerp(hand, (float)(1.0 - left / all));
                held.y = Math.Max(held.y, ground[Grip] + Half);
                At[Grip] = held;
                if (time >= let)
                    for (int i = 0; i < 3; i++)
                        was[i] -= aside * (float)(Tick / FallingBody.Pace);
            }
        }

        GVec3 held;

        void One(FallingBody on)
        {
            time += Tick;
            float most = 0f;
            for (int i = 0; i < 3; i++)
            {
                GVec3 v = (At[i] - was[i]) * 0.998f;
                if (v.y > 0f)
                    v.y *= 0.90f;                                   // (it does not fly up)
                if (At[i].y <= ground[i] + Half + 0.002f)
                {
                    v.x *= 0.90f;
                    v.z *= 0.90f;
                    v.y = Math.Max(v.y, Math.Abs(v.y) * 0.28f);     // (it hops once)
                }
                was[i] = At[i];
                v.y -= Pull * (float)(Tick * Tick);
                At[i] += v;
                ground[i] = on.FloorAt(At[i].x, At[i].z);
            }
            for (int round = 0; round < 4; round++)
            {
                for (int i = 0; i < 3; i++)
                {
                    int j = (i + 1) % 3;
                    GVec3 d = At[j] - At[i];
                    float l = d.Length();
                    if (l < 1e-6f)
                        continue;
                    d *= (l - apart[i]) / l * 0.5f;
                    At[i] += d;
                    At[j] -= d;
                }
                for (int i = 0; i < 3; i++)
                    At[i].y = Math.Max(At[i].y, ground[i] + Half);
            }
            for (int i = 0; i < 3; i++)
                most = Math.Max(most, (At[i] - was[i]).LengthSquared());
            calm = most < 0.0012f * 0.0012f ? calm + Tick : 0.0;
            Still = calm > 0.08 || time > 2.0;
        }
    }
}
