// Assets/WolfArena/Scripts/Net.Protocol/Match/MatchBayGround.cs, assembly WolfArena.Net.Protocol (engine-free).
// THE BIG MAP UNDER THE OWN FIGHTER'S PREDICTION (MatchPrediction.OnBay), tick by tick as the match server has it (its
// core/bay/match.js _phaseStep, _wade and _fighterStep). In every tick of the fight, before the fighter's own step:
//   - what the water takes away (gates, banks, bridges, loose crates) is solid no more from the very tick on in which the room
//     takes it. A snapshot's replay begins before such a moment and ends behind it, so the boxes follow the tick that is stepped;
//   - the pace in the water round the fighter, by the place it stands at before this tick's move, and no sprint above the hip;
//   - the gun of the second hand (BAY's) stands in the side arm's place; who asks for it and has none keeps the hand he has;
//   - the feet are free on the tick the look round ends (ROUND's PhaseEnd): the room's word of it comes half a round trip later.
// What it knows are the room's ROUND and BAY (Take: MatchClient gives them on); a WELCOME forgets it all, for the room then tells
// everything again. What the server's code makes of a phone's inputs there and what this does is held together by
// Goldens/Match/predict_bay.json (Tests/Net.Protocol/Match/MatchPredictionBayTests.cs).
// Nothing here allocates after the constructor.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Net.Protocol.Match
{
    public sealed class MatchBayGround
    {
        readonly BayMap map;
        readonly BayWater water;
        readonly int[] order = new int[BayPlaces.FIELDS];       // the places in the order they go, as told; -1: not told yet
        readonly int[][] boxesOf;                               // by group of the map: its boxes in the world
        readonly int[] goes;                                    // the groups that have boxes, the first to go first ...
        int away;                                               // ... and so many of them are away now
        bool begins;                                            // the fight's first tick is known:
        long first;
        int changes = -1;                                       // the BAY read last (MatchBayTold.Changes)

        /// The map's boxes, its own: nothing but the prediction moves in this world.
        public MotionWorld World { get; }

        /// The gun in the second hand (MatchProtocol.None: none).
        public byte Side { get; private set; } = MatchProtocol.None;

        // the body rules round the step look at the same boxes (MatchPrediction)
        internal MatchBodies Bodies;

        public MatchBayGround(BayMap map)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            var slots = new int[map.Shapes.Length];
            World = map.NewWorld(slots);
            boxesOf = new int[map.Groups.Length][];
            var many = new int[map.Groups.Length];
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] >= 0 && Goes(map.Shapes[i].Group)) many[map.Shapes[i].Group]++;
            int n = 0;
            for (int g = 0; g < many.Length; g++)
            {
                boxesOf[g] = many[g] > 0 ? new int[many[g]] : Array.Empty<int>();
                if (many[g] > 0) n++;
                many[g] = 0;
            }
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] >= 0 && Goes(map.Shapes[i].Group)) boxesOf[map.Shapes[i].Group][many[map.Shapes[i].Group]++] = slots[i];
            goes = new int[n];
            for (int g = 0; g < many.Length; g++)
                if (many[g] > 0) goes[--n] = g;
            Array.Fill(order, -1);
            water = new BayWater(map, order);
            Sort();
        }

        // (group 0 is the ground and all that stays; 255 none at all: map.js groups)
        bool Goes(byte group) => group > 0 && group < map.Groups.Length;

        // ------------------------------------------------------------------------------------- what the room says

        /// A new socket's WELCOME: nothing is known, and all of the map stands.
        public void Forget()
        {
            begins = false;
            Side = MatchProtocol.None;
            changes = -1;
            Until(double.NegativeInfinity);
            Array.Fill(order, -1);
            water.Tell(order);
            Sort();
        }

        /// The room's ROUND and BAY as the view holds them, after each of its messages.
        public void Take(MatchView view)
        {
            if (view.HasRound) Take(in view.Round);
            if (view.Bay.Told && view.Bay.Changes != changes) Take(view.Bay);
        }

        public void Take(in MatchRoundInfo r)
        {
            begins = r.Phase == MatchPhase.Fight || (r.Phase == MatchPhase.Prep && r.PhaseEnd > 0);
            first = r.Phase == MatchPhase.Prep ? r.PhaseEnd : r.FightStart;
        }

        public void Take(MatchBayTold told)
        {
            changes = told.Changes;
            Side = told.Side;
            ReadOnlySpan<byte> now = told.Order;
            bool same = true;
            for (int i = 0; i < order.Length; i++)
            {
                int f = i < now.Length ? now[i] : -1;
                same &= order[i] == f;
                order[i] = f;
            }
            if (same) return;
            Until(double.NegativeInfinity);     // (all of it stands again: what goes first may be another one now)
            water.Tell(order);
            Sort();
        }

        // the groups by the time they go: a few dozen, and nearly in order each time
        void Sort()
        {
            for (int i = 1; i < goes.Length; i++)
            {
                int g = goes[i], k = i;
                double at = water.GoneAt(g);
                for (; k > 0 && water.GoneAt(goes[k - 1]) > at; k--) goes[k] = goes[k - 1];
                goes[k] = g;
            }
        }

        // ------------------------------------------------------------------------------------- a tick

        /// The room's fight goes on in its tick `tick` (from its first one on, known since the look round began).
        public bool Fights(long tick) => begins && tick >= first;

        /// The map as it stands in the room's tick `tick`, and what the water makes of a fighter whose feet are at `feet`: its
        /// pace, and whether it may sprint. In the fight's first tick the water does nothing yet (_startFight).
        public double Pace(long tick, in GVec3 feet, out bool sprint)
        {
            double t = (tick - first) * FighterMotion.Dt;
            Until(t);
            if (tick <= first)
            {
                sprint = true;
                return 1.0;
            }
            return BayWater.Wade(Math.Max(0.0, water.LevelOf(water.Region(feet.x, feet.z), t) - feet.y), out sprint);
        }

        /// Before the fight: all of the map stands.
        public void Stand() => Until(double.NegativeInfinity);

        void Until(double t)
        {
            while (away < goes.Length && t >= water.GoneAt(goes[away])) Turn(goes[away++], false);
            while (away > 0 && t < water.GoneAt(goes[away - 1])) Turn(goes[--away], true);
        }

        void Turn(int group, bool stands)
        {
            foreach (int box in boxesOf[group])
            {
                World.SetSolid(box, stands);
                Bodies?.BoxUp(box);
            }
        }

        // ------------------------------------------------------------------------------------- the landing

        /// The look of a fighter the room put at (x, z): from the landing there inland (Godot's yaw, radians).
        public double LookFrom(double x, double z)
        {
            double yaw = 0, least = double.MaxValue;
            foreach (BaySpot l in map.Landings)
            {
                double d = (l.X - x) * (l.X - x) + (l.Z - z) * (l.Z - z);
                if (d >= least) continue;
                least = d;
                yaw = l.Yaw + Math.PI;
            }
            return yaw;
        }
    }
}
