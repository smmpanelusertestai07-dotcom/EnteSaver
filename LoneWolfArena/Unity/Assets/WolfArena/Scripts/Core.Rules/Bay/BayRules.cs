// The match on MONSOON BAY, engine-free: twenty men, each for himself, on one map with one water. What each knows and wants (his
// mind: away from the water, a gun, what he lacks, whom he sees or hears), how he walks the ways, and how two who are far from
// the player settle a fight. A man near the player has a real body (IBayBody): it walks and shoots, this decides.
using System;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay
{
    /// <summary>A man's body as the match asks it: a fighter in the scene, or none in a match played by numbers alone.</summary>
    public interface IBayBody
    {
        void Read(BayMan m);                                                      // where he is and what he has now
        void Hurt(BayMan m, double amount, BayMan by, bool head);                 // a hit of a far fight
        void Take(BayMan m, int thing);                                           // he picks it up (BayTown.Loot.Things)
        void Heal(BayMan m);                                                      // begins to use a med kit
        void Clip(BayMan m);                                                      // a magazine more for his better gun
    }

    public enum BayDo : byte { Look, Walk, Fight, Heal }

    public sealed class BayMan
    {
        public int Index, Landing, Level = 1;                                              // Level: BotRules.DIFF
        public string Name = "";
        public bool You, Alive = true;
        public bool Beginner;                                                     // the player on EASY: the others see him late
        public bool Led;                                                          // the head leads the player's man too (a match that plays itself)
        public IBayBody Body;
        public GVec3 At;
        public double Yaw, Hp = 200.0;
        public int Medkits, Walls, Grenades, Vest, Helmet, Kills, Place;
        public string GunA = "", GunB = "";
        public bool Full = true;                                                  // no gun of his wants rounds
        public bool Fed = true;                                                   // he has a round left to fire
        public double Damage, Wet, OutAt;
        public BayMan OutBy;
        public string OutCause = "";

        // the mind
        public bool Real;                                                         // his own body walks and shoots
        public bool Drawn;                                                        // no body of his own, but he is seen: moved in every tick
        public double Turn;                                                       // where he wants to look (Yaw: where he looks)
        public BayDo Do;
        public BayMan Foe;                                                        // whom he sees now
        public BayMan Last;                                                       // whom he saw or who hit him last
        public GVec3 LastAt;
        public double SeenAt = -99.0, HurtAt = -99.0, HeardAt = -99.0, HealsUntil, StandsUntil, NextThink, PathAt = -99.0, Reaction;
        public readonly int[] Path = new int[200];
        public int PathN, PathI, Goal = -1, Thing = -1, WantGoal = -1, NoWay, Never = -1;
        public double NeverUntil, LastSteps = -1.0, BreakAt, BreaksUntil, DryAt, WadesUntil;
        public bool Fleeing;
        public bool Goes;                                                         // whatever he sees, he goes on (the water, or hurt)
        public double Walked;                                                     // m, for the table of a match
        public GVec3 StuckAt;
        public double StuckSince;

        public bool Armed => (GunA != "" || GunB != "") && Fed;
        public string BestGun => BayLoot.GunWorth(GunB) > BayLoot.GunWorth(GunA) ? GunB : GunA;
        public bool Walking => PathI < PathN;
    }

    public sealed partial class BayTown
    {
        public const int MEN = 20;
        public const double BOATS_S = 10.0;                                       // in the boats, to look round
        public const double FAR_THINKS_S = 0.25;                                   // how often one without a body thinks
        const double RUN = 5.2;                                                   // m a second of a man who is not seen
        const double LATE = 1.15;                                                 // the last ones settle an unseen fight so much faster
        const int LATE_MEN = 3;                                                   // so few look for each other at once, more only when the last places are told
        const double CROWD = 1.7;                                                 // on EASY the others are quicker done with each other: more often the player is there at the end
        const double DRY_S = 12.0, DRY_LATE_S = 4.0;                              // so long a bot looks for rounds: then he finds a last magazine

        public readonly BayMap Map;
        public readonly BayWater Water;
        public readonly BayWays Ways;
        public readonly BayLoot Loot;
        public readonly BayMan[] Men = new BayMan[MEN];
        public readonly Pcg32 Rng = new Pcg32();
        /// <summary>Nothing stands between two points (an eye and a chest).</summary>
        public Func<GVec3, GVec3, bool> Clear = (a, b) => true;
        /// <summary>Who is out, by whom (null: nobody), what did it.</summary>
        public event Action<BayMan, BayMan, string> Out;
        /// <summary>A shot of a far fight: who fires, at whom.</summary>
        public event Action<BayMan, BayMan> FarShot;

        public int Alive { get; private set; } = MEN;
        public BayMan Winner { get; private set; }
        public double Clock { get; private set; }
        public int Searches { get; private set; }                                 // ways looked for since the start
        /// <summary>The man the player watches when he is out himself (null: nobody).</summary>
        public BayMan Watched;
        int turn;

        public BayTown(BayMap map, ulong seed, BayWater water = null, MotionWorld walls = null)
        {
            Map = map;
            Rng.Seed = seed ^ 0xD1B54A32D192ED03UL;
            Water = water ?? BayWater.Fair(map, seed);
            Ways = new BayWays(map, Water, walls);
            Loot = new BayLoot(map, Water, seed);
            for (int i = 0; i < MEN; i++)
                Men[i] = new BayMan { Index = i, NextThink = BOATS_S + i * 0.013 };
        }

        /// <summary>A match of so many men (the first ones); the others are not in it.</summary>
        public void Only(int men)
        {
            Alive = men;
            for (int i = men; i < MEN; i++)
                Men[i].Alive = false;
        }

        /// <summary>Everybody to a landing of his own; the player's (men 0) is `yours`, or any.</summary>
        public void Land(int yours = -1)
        {
            int n = Map.Landings.Length;
            int first = yours >= 0 ? yours % n : (int)(Rng.Randi() % (uint)n);
            for (int i = 0; i < MEN; i++)
            {
                Men[i].Landing = (first + i * 7) % n;                             // (7 and 20: each once)
                BaySpot l = Map.Landings[Men[i].Landing];
                Men[i].At = new GVec3(l.X, l.Y, l.Z);
                Men[i].Yaw = l.Yaw + Math.PI;
            }
        }

        // ------------------------------------------------------------------ the clock

        /// <summary>One step of the match: the water, who thinks now, one way looked for, who walks and fights unseen.</summary>
        public void Step(double dt)
        {
            if (Winner != null)
                return;
            Clock += dt;
            Water.Set(Clock);
            if (Clock < BOATS_S && Alive > 1)
                return;                                                           // (all in their boats)
            Ways.Spread(Water);
            for (int i = 0; i < MEN; i++)
            {
                BayMan m = Men[i];
                if (!m.Alive || (m.You && !m.Led))
                    continue;
                if (Clock >= m.NextThink)
                {
                    double since = m.Real ? 0.1 : FAR_THINKS_S;
                    m.NextThink = Clock + since;
                    m.Body?.Read(m);
                    if (m.Fed || m.You || m.BestGun == "")
                        m.DryAt = Clock;
                    else if (Clock - m.DryAt > (Late ? DRY_LATE_S : DRY_S))
                    {
                        m.DryAt = Clock;
                        m.Body?.Clip(m);
                    }
                    if (m.Alive)
                        Think(m, since);
                }
            }
            for (int k = 0; k < MEN; k++)
            {
                turn = (turn + 1) % MEN;
                BayMan m = Men[turn];
                if (m.Alive && m.WantGoal >= 0)
                {
                    FindWay(m);
                    break;                                                        // (one a step)
                }
            }
        }

        void FindWay(BayMan m)
        {
            int goal = m.WantGoal;
            m.WantGoal = -1;
            Searches++;
            int a = Ways.Nearest(m.At, Water);
            m.PathN = Ways.Find(a, goal, Water, m.Path, m.Index + 1, m.NoWay < 2);   // (at last over a bridge that may go under him)
            m.PathI = m.PathN > 1 ? 1 : 0;
            m.PathAt = Clock;
            m.Goal = goal;
            if (m.PathN > 0)
                m.NoWay = 0;
            else
            {
                m.NoWay++;
                m.Thing = -1;
                m.StandsUntil = 0.0;
            }
            // (the first point lies behind him: he goes on to the second when he is on the way already)
            if (m.PathN > 1 && Flat(m.At, Map.Ways[m.Path[0]]) > 2.0)
                m.PathI = 0;
        }

        // ------------------------------------------------------------------ the mind

        static double Flat(GVec3 a, GVec3 b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));

        /// <summary>s before the water at which a man of a level leaves.</summary>
        static double Leaves(int level) => level == 0 ? 26.0 : level == 1 ? 34.0 : 42.0;

        static double Sight(BayMan m) => m.Level == 0 ? 36.0 : m.Level == 1 ? 46.0 : 58.0;

        void Think(BayMan m, double dt)
        {
            Look(m);
            int region = Water.Region(m.At.x, m.At.z);
            if (!m.Real)
                GoesDown(m, region);
            double depth = Math.Max(0.0, Water.Level(region) - m.At.y);
            if (!m.Real)
                FarWater(m, depth, dt);
            if (!m.Alive)
                return;
            double dry = depth > BayWater.KNEE ? 0.0 : Water.KnownDry(region, m.At.y, Clock);
            if (region >= BayPlaces.FIELDS && dry > 12.0 && m.Walking && m.Goal >= 0 && Ways.Region[m.Goal] < BayPlaces.FIELDS)
            {
                region = Ways.Region[m.Goal];                     // (over a bridge or a bank: what counts is where he goes)
                dry = Water.KnownDry(region, Map.Ways[m.Goal].y, Clock);
            }
            if (m.Do == BayDo.Heal)
            {
                if (Clock < m.HealsUntil && m.Foe == null && depth <= BayWater.HIP)
                    return;
                m.Do = BayDo.Look;
            }
            bool sees = m.Foe != null && (m.Armed || m.At.DistanceTo(m.Foe.At) < 2.2);
            // the water first: a man in deep water swims, one whose place is told goes in time
            bool last = Clock > BayWater.BREAKS[5] - BayWater.WARN + 4.0 + 5.0 * (2 - m.Level) && Clock < BayWater.BREAKS[6];
            if (last && !Lasts(region))
                dry = Math.Min(dry, 5.0);                         // (all know the last three places now)
            if (region == BayPlaces.RIVER && Clock > BayWater.BREAKS[0] - 10.0 - 3.0 * m.Level)
                dry = Math.Min(dry, 5.0);                         // (outside the places the bridges go with them: in, while one can)
            if (region < BayPlaces.FIELDS && region != Water.Order[8] && Clock > Water.BreakAt(region) - BayWater.WARN)
                dry = Math.Min(dry, Math.Max(5.0, Water.BreakAt(region) - Clock));     // (its hill stays dry longer, but its bridges go)
            double leaves = Clock > BayWater.BREAKS[7] ? 12.0 : Leaves(m.Level);      // (in the last place there is only up)
            if (dry < leaves && !m.Fleeing)
            {
                m.Fleeing = true;
                m.Thing = -1;
                GoDry(m);
            }
            else if (m.Fleeing && (!m.Walking && m.WantGoal < 0))
            {
                if (dry > leaves + 10.0 || Clock - m.PathAt < 1.5)
                    m.Fleeing = dry <= leaves;
                else
                    GoDry(m);
            }
            if (sees && (dry > 5.0 || Water.DryFields == 0 || Flat(m.At, m.Foe.At) < 14.0))
            {
                m.Do = BayDo.Fight;
                if (!m.Real)
                    FarFight(m, dt);
                if (m.Foe != null && m.Hp < 75.0 && !m.Fleeing && Clock > m.BreakAt && Flat(m.At, m.Foe.At) > 9.0)
                    BreakOff(m);
                m.Goes = m.Fleeing || Clock < m.BreaksUntil;
                if (!m.Goes)
                    return;
            }
            else if (m.Do == BayDo.Fight)
                m.Do = BayDo.Look;
            if (m.Foe == null && m.Medkits > 0 && m.Hp < 130.0 && Clock - m.HurtAt > (m.Level == 0 ? 3.5 : 2.0) && depth <= BayWater.KNEE && dry > 8.0)
            {
                m.Do = BayDo.Heal;
                m.HealsUntil = Clock + FighterRules.HEAL_TIME + 0.2;
                m.Body?.Heal(m);
                return;
            }
            m.Goes = m.Fleeing || Clock < m.BreaksUntil;
            if (m.Walking && m.WantGoal < 0 && depth <= BayWater.KNEE && Clock - m.PathAt > 1.5 && Clock > m.WadesUntil && Deep(m.Path[m.PathI]))
                Turn(m);
            Pick(m);
            if (!m.Goes)
                Wish(m, dry);
            if (Next(m, out _))
            {
                m.Do = m.Do == BayDo.Fight ? BayDo.Fight : BayDo.Walk;
                if (!m.Real && !m.Drawn)
                    Glide(m, dt);
            }
            else if (m.Do == BayDo.Walk)
                m.Do = BayDo.Look;
        }

        bool Gone(int point) => Ways.Stands[point] != 0 && Water.GoneAt(Ways.Stands[point]) <= Clock;

        // the bank or the bridge under him went (one with a body falls by himself): he lies in the water and swims
        void GoesDown(BayMan m, int region)
        {
            if (m.PathI == 0 || !Gone(m.Path[m.PathI - 1]) || (m.Walking && !Gone(m.Path[m.PathI])))
                return;
            m.PathN = m.PathI = 0;
            m.Thing = -1;
            m.StandsUntil = 0.0;
            m.Fleeing = false;
            m.At = new GVec3(m.At.x, Math.Min(m.At.y, Math.Max(Water.Level(region) - (float)BayWater.SWIM, BayWater.FLOOR)), m.At.z);
        }

        bool Deep(int point) => Water.LevelOf(Ways.Region[point], Clock + 1.5) - Map.Ways[point].y > BayWater.HIP;

        // the water has come over his way: another one; where none is left he goes through it
        void Turn(BayMan m)
        {
            int was = m.Goal;
            m.PathN = 0;
            m.Thing = -1;
            m.StandsUntil = 0.0;
            m.BreaksUntil = 0.0;
            m.WantGoal = was >= 0 && Ways.Reaches(Ways.Nearest(m.At, Water), was) ? was : -1;
            if (m.WantGoal < 0)
                GoDry(m);
            if (m.WantGoal < 0 || !Ways.Reaches(Ways.Nearest(m.At, Water), m.WantGoal))
                m.WadesUntil = Clock + 12.0;
        }

        // hurt: away behind something, there he heals; some stay and fight on
        void BreakOff(BayMan m)
        {
            m.BreakAt = Clock + 9.0;
            if (Rng.Randf() < 0.3)
                return;
            var from = new GVec3(m.Foe.At.x, m.Foe.At.y + 1.5f, m.Foe.At.z);
            int best = -1, here = Ways.Nearest(m.At, Water);
            double most = 0.0;
            int rays = 0;
            for (int k = 0; k < 60 && rays < 5; k++)
            {
                int i = (int)(Rng.Randi() % (uint)Map.Ways.Length);
                double d = m.At.DistanceTo(Map.Ways[i]);
                if (d < 7.0 || d > 34.0 || !Ways.Reaches(here, i) || Water.KnownDry(Ways.Region[i], Map.Ways[i].y, Clock) < 30.0)
                    continue;
                double w = Flat(from, Map.Ways[i]) - 0.7 * d + 40.0;
                if (w <= most)
                    continue;
                rays++;
                if (Clear(from, Map.Ways[i] + new GVec3(0f, 1.3f, 0f)))
                    continue;
                most = w;
                best = i;
            }
            if (best < 0)
                return;
            m.WantGoal = best;
            m.Thing = -1;
            m.BreaksUntil = Clock + 6.0;
        }

        bool Lasts(int field) => field == Water.Order[6] || field == Water.Order[7] || field == Water.Order[8];

        /// <summary>The point he walks to now: the next of his way, then the last steps to the thing he goes for.</summary>
        public bool Next(BayMan m, out GVec3 to)
        {
            to = m.At;
            if (m.Walking)
            {
                to = Map.Ways[m.Path[m.PathI]];
                m.LastSteps = -1.0;
                return true;
            }
            if (m.Thing < 0 || m.WantGoal >= 0 || !Loot.Things[m.Thing].There)
                return false;
            BayItem t = Loot.Things[m.Thing];
            to = new GVec3(t.X, t.Y, t.Z);
            if (m.LastSteps < 0.0)
                m.LastSteps = Clock;
            if (Clock - m.LastSteps < 2.5 && Flat(m.At, to) < 8.0)
                return true;
            m.Never = m.Thing;                                    // (not to be reached from here: another one)
            m.NeverUntil = Clock + 60.0;
            m.Thing = -1;
            m.LastSteps = -1.0;
            return false;
        }

        // whom he sees: the nearest in his view with nothing between; who hit him he turns to
        void Look(BayMan m)
        {
            BayMan best = null, second = null;
            double bestD = Sight(m), secondD = bestD;
            var eye = new GVec3(m.At.x, m.At.y + 1.55f, m.At.z);
            for (int i = 0; i < MEN; i++)
            {
                BayMan o = Men[i];
                if (o == m || !o.Alive)
                    continue;
                double d = m.At.DistanceTo(o.At);
                if (o.Beginner && Clock - m.HurtAt > 6.0)
                    d *= Clock < 110.0 ? 2.4 : 1.5;
                if (d >= secondD || !BotSteer.Looks(m.Yaw, eye, new GVec3(o.At.x, o.At.y + 1.1f, o.At.z), Clock - m.SeenAt, Clock - m.HurtAt))
                    continue;
                if (d < bestD)
                {
                    second = best;
                    secondD = best != null ? bestD : secondD;
                    best = o;
                    bestD = d;
                }
                else
                {
                    second = o;
                    secondD = d;
                }
            }
            BayMan sees = null;
            if (best != null && Clear(eye, new GVec3(best.At.x, best.At.y + 1.2f, best.At.z)))
                sees = best;
            else if (second != null && Clear(eye, new GVec3(second.At.x, second.At.y + 1.2f, second.At.z)))
                sees = second;
            if (sees != null && m.Foe != sees)
                m.Reaction = Clock + BotRules.DIFF[m.Level].Reaction;
            m.Foe = sees;
            if (sees == null)
                return;
            m.Last = sees;
            m.LastAt = sees.At;
            m.SeenAt = Clock;
        }

        /// <summary>The clock at `t` (a test).</summary>
        public void ClockTo(double t)
        {
            Clock = t;
            Water.Set(t);
            foreach (BayMan m in Men)
                m.NextThink = t + m.Index * 0.013;
        }

        /// <summary>Somebody was hit by a real shot.</summary>
        public void WasHit(BayMan m, BayMan by)
        {
            m.HurtAt = Clock;
            if (by == null || by == m)
                return;
            m.Last = by;
            m.LastAt = by.At;
        }

        /// <summary>A shot (`loud` 1) or steps at `at`: whoever stands near enough hears it.</summary>
        public void Heard(BayMan by, GVec3 at, double loud = 1.4)
        {
            for (int i = 0; i < MEN; i++)
            {
                BayMan m = Men[i];
                if (m == by || !m.Alive || (m.You && !m.Led) || Clock - m.HeardAt < 2.0 || m.Foe != null)
                    continue;
                if (m.At.DistanceTo(at) > BotRules.DIFF[m.Level].Hear * loud)
                    continue;
                m.HeardAt = Clock;
                m.Last = by;
                m.LastAt = at;
            }
        }

        // what he lies down for: the nearest thing he needs, then a gun he heard, then a place to stand and look
        void Wish(BayMan m, double dry)
        {
            if (m.WantGoal >= 0)
                return;
            if (m.Thing >= 0 && !Loot.Things[m.Thing].There)
            {
                m.Thing = -1;
                m.PathN = 0;
            }
            if (m.Walking || m.Thing >= 0)
                return;
            bool late = Late;
            double far = !m.Armed ? 170.0 : !late ? 90.0 : m.Medkits == 0 && m.Hp < 130.0 ? 45.0 : 14.0;
            int want = m.NoWay > 2 ? -1 : Wanted(m, far);
            if (want >= 0)
            {
                m.Thing = want;
                BayItem t = Loot.Things[want];
                m.WantGoal = Ways.Nearest(new GVec3(t.X, t.Y, t.Z), Water);
                m.StandsUntil = 0.0;
                return;
            }
            if (m.StandsUntil == 0.0)
            {
                m.StandsUntil = Clock + (late ? Rng.RandfRange(0.6, 2.2) : Rng.RandfRange(4.0, 13.0));
                Face(m, late && Nearest(m) is BayMan o ? Math.Atan2(m.At.x - o.At.x, m.At.z - o.At.z) : Rng.Randf() * 6.283);
                return;
            }
            if (Clock < m.StandsUntil && (Clock - m.HeardAt > 3.0 || !m.Armed || m.Level == 0))
            {
                if (Rng.Randf() < 0.06)
                    Face(m, m.Turn + Rng.RandfRange(-1.6, 1.6));                  // looks another way
                return;
            }
            m.StandsUntil = 0.0;
            m.WantGoal = Roam(m);
        }

        static void Face(BayMan m, double yaw)
        {
            m.Turn = yaw;
            if (!m.Real)
                m.Yaw = yaw;
        }

        // is it worth his way? the nearer, the more he needs it; nobody goes for a thing another one has in his eye
        int Wanted(BayMan m, double far)
        {
            int best = -1, here = Ways.Nearest(m.At, Water);
            double most = 0.0;
            for (int i = 0; i < Loot.Count; i++)
            {
                BayItem t = Loot.Things[i];
                if (!t.There || (i == m.Never && Clock < m.NeverUntil))
                    continue;
                double need = Need(m, t);
                if (need <= 0.0)
                    continue;
                double d = Math.Abs(t.X - m.At.x) + Math.Abs(t.Z - m.At.z) + 3.0 * Math.Abs(t.Y - m.At.y);
                double w = need / (12.0 + d);
                if (w <= most || d > far)
                    continue;
                int region = Water.Region(t.X, t.Z);
                if (Water.KnownDry(region, t.Y, Clock) < 25.0 + d / 5.0 || Taken(m, i, t) || !Ways.Reaches(here, WayTo(i)))
                    continue;
                most = w;
                best = i;
            }
            return best;
        }

        // the way point a thing lies at (things move: another one lies at the same number)
        readonly int[] wayTo = new int[BayLoot.MAX];
        readonly float[] wayX = new float[BayLoot.MAX], wayZ = new float[BayLoot.MAX];

        int WayTo(int i)
        {
            BayItem t = Loot.Things[i];
            if (wayX[i] != t.X || wayZ[i] != t.Z)
            {
                wayX[i] = t.X;
                wayZ[i] = t.Z;
                wayTo[i] = Ways.Nearest(new GVec3(t.X, t.Y, t.Z), Water);
            }
            return wayTo[i];
        }

        bool Taken(BayMan m, int thing, in BayItem t)
        {
            for (int i = 0; i < MEN; i++)
                if (Men[i] != m && Men[i].Alive && Men[i].Thing == thing)
                    return true;
            return false;
        }

        static double Need(BayMan m, in BayItem t)
        {
            switch (t.Kind)
            {
                case BayKind.Gun:
                {
                    int w = BayLoot.GunWorth(t.Gun), a = BayLoot.GunWorth(m.GunA), b = BayLoot.GunWorth(m.GunB);
                    if (t.Ammo + t.Reserve <= 0)
                        return 0.0;
                    return a == 0 && b == 0 ? 60.0 : !m.Fed ? 40.0 : w > Math.Max(a, b) ? 9.0 : a == 0 || b == 0 ? 7.0 : 0.0;
                }
                case BayKind.Rounds: return m.GunA == "" && m.GunB == "" || m.Full ? 0.0 : m.Fed ? 6.0 : 50.0;
                case BayKind.Medkit: return m.Medkits >= BayLoot.MEDKITS ? 0.0 : m.Medkits == 0 ? 10.0 : 4.0;
                case BayKind.Vest: return t.Level > m.Vest ? 9.0 : 0.0;
                case BayKind.Helmet: return t.Level > m.Helmet ? 7.0 : 0.0;
                case BayKind.Wall: return m.Walls >= 1 ? 0.0 : 2.0;
                default: return m.Grenades >= 1 ? 0.0 : 2.0;
            }
        }

        /// <summary>Whether walking over it takes it (a gun only when he has a hand free for it: bots; the player taps).</summary>
        public static bool Takes(BayMan m, in BayItem t)
        {
            switch (t.Kind)
            {
                case BayKind.Gun: return !m.You && t.Ammo + t.Reserve > 0 && (m.GunA == "" || m.GunB == "" || BayLoot.GunWorth(t.Gun) > Math.Min(BayLoot.GunWorth(m.GunA), BayLoot.GunWorth(m.GunB)) || !m.Fed)
                    && t.Gun != m.GunA && t.Gun != m.GunB;
                case BayKind.Rounds: return (m.GunA != "" || m.GunB != "") && !m.Full;
                case BayKind.Medkit: return m.Medkits < BayLoot.MEDKITS;
                case BayKind.Vest: return t.Level > m.Vest;
                case BayKind.Helmet: return t.Level > m.Helmet;
                case BayKind.Wall: return m.Walls < BayLoot.WALLS;
                default: return m.Grenades < BayLoot.GRENADES;
            }
        }

        /// <summary>He takes what he stands on and needs, one thing a call.</summary>
        public bool Pick(BayMan m)
        {
            for (int i = 0; i < Loot.Count; i++)
                if (Loot.Within(i, m.At, BayLoot.REACH + (m.You ? 0f : 0.9f)) && Takes(m, Loot.Things[i]))
                {
                    m.Body?.Take(m, i);
                    if (m.Thing == i)
                        m.Thing = -1;
                    return true;
                }
            return false;
        }

        // away from the water: of some dry points the one that stays dry long, is near and is not where all the others go
        void GoDry(BayMan m)
        {
            int best = -1, here = Ways.Nearest(m.At, Water);
            double most = double.MinValue;
            for (int k = 0; k < 160; k++)
            {
                int i = (int)(Rng.Randi() % (uint)Map.Ways.Length);
                if (Ways.Stands[i] > 0 || (!Ways.Reaches(here, i) && (k < 100 || best >= 0)))
                    continue;                                     // (over the water only when nothing else is left)
                double d = m.At.DistanceTo(Map.Ways[i]);
                int region = Ways.Region[i];
                double dry = Math.Min(Water.KnownDry(region, Map.Ways[i].y, Clock) - d / 3.2, 150.0);
                if (region == BayPlaces.RIVER ? Clock > 150.0 : region < BayPlaces.FIELDS && Clock > Water.BreakAt(region) - BayWater.WARN && region != Water.Order[8])
                    dry = Math.Min(dry, 40.0);                    // (a hill in the water is a trap: its bridges go too)
                if (Clock > BayWater.BREAKS[5] - 50.0 && Clock < BayWater.BREAKS[7] && region < BayPlaces.FIELDS && Lasts(region) && !Water.Told(region))
                    dry += 60.0;
                if (dry <= 0.0)
                    continue;
                double w = dry - 0.55 * d - 9.0 * Going(m, i) + Rng.Randf() * 14.0 + (region < BayPlaces.FIELDS ? 14.0 : 0.0);
                if (w <= most)
                    continue;
                most = w;
                best = i;
            }
            if (best < 0 && Highest(m) is int top && top >= 0)
                best = top;
            m.WantGoal = best;
            m.PathAt = Clock;
        }

        // everything goes under: the highest ground of the last place, each his own corner of it
        int Highest(BayMan m)
        {
            int best = -1, here = Ways.Nearest(m.At, Water);
            double most = double.MinValue;
            for (int i = 0; i < Map.Ways.Length; i++)
            {
                if (!Ways.Reaches(here, i))
                    continue;
                double w = Map.Ways[i].y * 6.0 - 0.3 * m.At.DistanceTo(Map.Ways[i]) + (i * 7 + m.Index * 3) % 5 - (Water.Level(Ways.Region[i]) > Map.Ways[i].y ? 30.0 : 0.0);
                if (w > most)
                {
                    most = w;
                    best = i;
                }
            }
            return best;
        }

        int Going(BayMan m, int point)
        {
            int n = 0;
            for (int i = 0; i < MEN; i++)
                if (Men[i] != m && Men[i].Alive && Men[i].Goal >= 0 && Men[i].Walking && Flat(Map.Ways[Men[i].Goal], Map.Ways[point]) < 9.0)
                    n++;
            return n;
        }

        // few are left, or the last three places are told: nobody hides any more, who has a gun looks for the nearest man
        bool Late => Alive <= LATE_MEN || Clock > BayWater.BREAKS[6] - BayWater.WARN;

        BayMan Nearest(BayMan m)
        {
            BayMan near = null;
            double best = double.MaxValue;
            for (int i = 0; i < MEN; i++)
            {
                double d = Men[i] != m && Men[i].Alive ? m.At.DistanceTo(Men[i].At) : double.MaxValue;
                if (d >= best)
                    continue;
                near = Men[i];
                best = d;
            }
            return near;
        }

        // where he goes when he lacks nothing: to a shot he heard, near somebody late in the match, else a room or a height
        int Roam(BayMan m)
        {
            if (m.Armed && Clock - m.HeardAt < 12.0 && m.Level > 0)
                return DryNear(m, m.LastAt, 10.0);
            if (m.Armed && Late && (Alive <= 3 || Rng.Randf() < 0.85) && Nearest(m) is BayMan near)
                return DryNear(m, near.At, Alive <= 3 ? 5.0 : 11.0);
            int best = -1, here = Ways.Nearest(m.At, Water);
            double most = double.MinValue;
            for (int k = 0; k < 14; k++)
            {
                BaySpot s = Map.Loot[(int)(Rng.Randi() % (uint)Map.Loot.Length)];
                double d = Math.Abs(s.X - m.At.x) + Math.Abs(s.Z - m.At.z), dry = Water.KnownDry(Water.Region(s.X, s.Z), s.Y, Clock);
                double w = -d + 12.0 * s.Worth + Rng.Randf() * 40.0 + (dry > 60.0 ? 60.0 : -200.0);
                if (d < 8.0 || w <= most)
                    continue;
                int i = Ways.Nearest(new GVec3(s.X, s.Y, s.Z), Water);
                if (!Ways.Reaches(here, i))
                    continue;
                most = w;
                best = i;
            }
            return best;
        }

        int DryNear(BayMan m, GVec3 at, double about)
        {
            int here = Ways.Nearest(m.At, Water);
            for (int k = 0; k < 6; k++)
            {
                var p = new GVec3(at.x + (float)Rng.RandfRange(-about, about), at.y, at.z + (float)Rng.RandfRange(-about, about));
                int i = Ways.Nearest(p, Water);
                if (Ways.Reaches(here, i) && Water.KnownDry(Ways.Region[i], Map.Ways[i].y, Clock) > 20.0)
                    return i;
            }
            return -1;
        }

        // ------------------------------------------------------------------ out of the player's sight

        void FarWater(BayMan m, double depth, double dt)
        {
            double cost = BayWater.Cost(ref m.Wet, depth, dt);
            if (cost > 0.0)
                Hit(m, cost * dt, null, false, "zone");
        }

        /// <summary>Along his way without a body: straight from point to point.</summary>
        public void Glide(BayMan m, double dt)
        {
            double left = RUN * BayWater.Wade(Water.Depth(m.At), out _) * dt;
            if (!m.Walking && Next(m, out GVec3 thing))
            {
                GVec3 d = thing - m.At;
                m.At += d * (float)Math.Min(1.0, left / Math.Max(d.Length(), 0.01));
                return;
            }
            while (left > 0.0 && m.PathI < m.PathN)
            {
                GVec3 to = Map.Ways[m.Path[m.PathI]], d = to - m.At;
                double far = d.Length();
                if (far > 0.05)
                    m.Yaw = Math.Atan2(-d.x, -d.z);
                if (far <= left)
                {
                    m.At = to;
                    m.PathI++;
                    m.Walked += far;
                    left -= far;
                    continue;
                }
                m.At += d * (float)(left / far);
                m.Walked += left;
                left = 0.0;
            }
        }

        /// <summary>HP a second a man of a level takes from another at a distance, by his gun.</summary>
        public static double Strength(string gun, int level, double dist)
        {
            if (BayLoot.GunWorth(gun) == 0)
                return dist < 2.2 ? 20.0 : 0.0;
            WeaponDef d = Weapons.DEFS[gun];
            double aim = level == 0 ? 0.024 : level == 1 ? 0.032 : 0.048, one = Weapons.DamageAt(d, d.Damage, dist) * (1.0 + 0.55 * (d.Pellets - 1));
            double clip = d.Mag * d.Interval, share = clip / (clip + d.Reload);   // (what he spends with a new magazine)
            double far = Math.Max(0.12, 1.15 - dist / (d.Range * 0.95)), slow = d.Interval > 1.0 ? 2.6 : d.Auto ? 1.0 : 1.5;
            return Math.Min(one / d.Interval * share * aim * far * slow, 75.0);
        }

        void FarFight(BayMan m, double dt)
        {
            BayMan foe = m.Foe;
            GVec3 d = foe.At - m.At;
            m.Yaw = Math.Atan2(-d.x, -d.z);
            if (Clock < m.Reaction)
                return;
            double dist = d.Length(), hit = Strength(m.Fed ? m.BestGun : "", Math.Min(m.Level, 1), dist) * (Late ? LATE : 1.0)   // (on HARD they are hard on the player, not on each other)
                * (m.Level == 0 && !m.Beginner && !foe.Beginner ? CROWD : 1.0) * dt * Rng.RandfRange(0.2, 1.8);
            FarShot?.Invoke(m, foe);
            if (Rng.Randf() < 0.3)
                Heard(m, m.At);
            if (hit <= 0.0 || foe.You)
                return;                                                           // (the player is hit by real shots only)
            m.Damage += hit;
            Hit(foe, hit, m, Rng.Randf() < 0.12, "");
            if (!foe.Alive)
                return;
            foe.HurtAt = Clock;
            foe.Last = m;
            foe.LastAt = m.At;
            if (foe.Foe == null && !foe.Real)
                foe.Yaw = m.Yaw + Math.PI;
        }

        void Hit(BayMan m, double amount, BayMan by, bool head, string cause)
        {
            if (m.Body != null)
            {
                m.Body.Hurt(m, amount, by, head);
                return;
            }
            m.Hp -= by != null ? amount * BayLoot.Armour(m, head) : amount;
            if (m.Hp <= 0.0)
                Fall(m, by, cause);
        }

        /// <summary>A man is out: his place, who did it, what he leaves on the ground; the last one standing has won.</summary>
        public void Fall(BayMan m, BayMan by, string cause)
        {
            if (!m.Alive || Winner != null)
                return;
            m.Alive = false;
            m.Hp = 0.0;
            m.Place = Alive--;
            m.OutAt = Clock;
            m.OutBy = by;
            m.OutCause = cause;
            if (by != null && by != m)
                by.Kills++;
            m.PathN = 0;
            m.WantGoal = -1;
            m.Foe = null;
            Bundle(m);
            for (int i = 0; i < MEN; i++)
                if (Men[i].Foe == m)
                    Men[i].Foe = null;
            Out?.Invoke(m, by, cause);
            if (Alive != 1)
                return;
            for (int i = 0; i < MEN; i++)
                if (Men[i].Alive)
                {
                    Men[i].Place = 1;
                    Men[i].OutAt = Clock;
                    Winner = Men[i];
                }
        }

        // what he had, in a small ring round him
        void Bundle(BayMan m)
        {
            int n = 0;
            void Leave(BayItem t)
            {
                float a = n++ * 1.05f;
                t.X = m.At.x + MathF.Cos(a) * 0.7f;
                t.Y = m.At.y;
                t.Z = m.At.z + MathF.Sin(a) * 0.7f;
                Loot.Put(t);
            }
            if (m.GunA != "")
                Leave(Guns(m, 0));
            if (m.GunB != "")
                Leave(Guns(m, 1));
            if (m.Medkits > 0)
                Leave(new BayItem { Kind = BayKind.Medkit, Count = m.Medkits });
            if (m.Vest > 0)
                Leave(new BayItem { Kind = BayKind.Vest, Level = (byte)m.Vest, Count = 1 });
            if (m.Helmet > 0)
                Leave(new BayItem { Kind = BayKind.Helmet, Level = (byte)m.Helmet, Count = 1 });
            if (m.Walls > 0)
                Leave(new BayItem { Kind = BayKind.Wall, Count = m.Walls });
            if (m.Grenades > 0)
                Leave(new BayItem { Kind = BayKind.Grenade, Count = m.Grenades });
        }

        /// <summary>A man's gun as a thing on the ground; the scene's bodies know their rounds (LeaveGun), the numbers alone do not.</summary>
        public Func<BayMan, int, BayItem> LeaveGun;

        BayItem Guns(BayMan m, int slot)
        {
            if (LeaveGun != null)
                return LeaveGun(m, slot);
            string id = slot == 0 ? m.GunA : m.GunB;
            return new BayItem { Kind = BayKind.Gun, Gun = id, Ammo = Weapons.DEFS[id].Mag, Reserve = Weapons.DEFS[id].Mag, Count = 1 };
        }
    }
}
