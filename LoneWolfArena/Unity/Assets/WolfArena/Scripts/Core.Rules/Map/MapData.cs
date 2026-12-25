// The mapslot lane: one map of the game as data (no engine), the same numbers on the phone and on the match server
// (server/match/src/core/gen/map_*.js). Maps lists every map this game has.
using System;
using System.Collections.Generic;

namespace WolfArena.Core.Rules.Map
{
    /// One map: its number (the match server's WELCOME names it), its name, its hall, where the sides start, where the safe
    /// zone starts, and the boxes its fighters move through (MapWorld makes the movement's world of them). Godot space
    /// (right-handed, -Z forward, metres, radians), single precision as the match server holds it. What a map looks like is
    /// its builder's (Game.World.GameMaps).
    public sealed class MapData
    {
        readonly MapBox[] boxes;
        readonly int[] barriers;
        readonly GRect2[] obstacles;
        readonly MapBox[] steps;
        readonly GVec3[] ways;

        /// `boxes` in their own order (each one's Index its place), the spawn barriers among them (MapBox.Barrier);
        /// `obstacles`: Obstacles; `ways`: Ways.
        public MapData(int id, string name, float hx, float hz, GVec3 spawnA, double spawnAYaw, GVec3 spawnB, double spawnBYaw,
            GVec3 zoneCenter, float zoneStartRadius, GRect2 rect, ReadOnlySpan<MapBox> boxes,
            ReadOnlySpan<GRect2> obstacles = default, ReadOnlySpan<GVec3> ways = default)
        {
            if (id < 1 || id > 255)
                throw new ArgumentOutOfRangeException(nameof(id), "a map's number is WELCOME's byte, 1 to 255");
            Id = id;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            HX = hx;
            HZ = hz;
            SpawnA = spawnA;
            SpawnAYaw = spawnAYaw;
            SpawnB = spawnB;
            SpawnBYaw = spawnBYaw;
            ZoneCenter = zoneCenter;
            ZoneStartRadius = zoneStartRadius;
            Rect = rect;
            this.boxes = boxes.ToArray();
            this.obstacles = obstacles.ToArray();
            this.ways = ways.ToArray();
            var found = new List<int>();
            for (int i = 0; i < this.boxes.Length; i++)
            {
                if (this.boxes[i].Index != i)
                    throw new ArgumentException("WolfArena: " + name + ": box " + this.boxes[i].Index + " stands at place " + i, nameof(boxes));
                if (this.boxes[i].Barrier)
                    found.Add(i);
            }
            barriers = found.ToArray();
            steps = MapSteps.Of(this.boxes);
        }

        /// The map's number: WELCOME's map byte, the seat's and the ask's (server/match/src/core/maps.js).
        public int Id { get; }

        /// Its name as the players read it.
        public string Name { get; }

        /// The hall's half length (x) and half width (z): its walls' inner faces. The last circle stays inside them.
        public float HX { get; }
        public float HZ { get; }

        /// Where side A and side B start, and the way each looks into the hall (radians about +Y).
        public GVec3 SpawnA { get; }
        public double SpawnAYaw { get; }
        public GVec3 SpawnB { get; }
        public double SpawnBYaw { get; }

        /// The safe zone's circle as a fight starts; its centre is also where the last circle closes when no free spot was found.
        public GVec3 ZoneCenter { get; }
        public float ZoneStartRadius { get; }

        /// m: a start room behind the hall's end wall, its depth and half its width (map_builder.gd AL_D, AL_HW; alike in every hall).
        const float START_DEEP = 6f, START_HALF = 3f;

        /// m from the zone's first middle to the hall's farthest floor: a corner of the hall, or of a start room (rules.js
        /// zoneStartFor's, RoundRules.ZoneStartFor).
        public double FarthestFloor
        {
            get
            {
                double end = (double)HX + START_DEEP, side = Math.Abs((double)SpawnA.z) + START_HALF;
                return Math.Max(Math.Sqrt((double)HX * HX + (double)HZ * HZ), Math.Sqrt(end * end + side * side));
            }
        }

        /// The ground it covers, Godot X / Z (the minimap's picture).
        public GRect2 Rect { get; }

        /// Its boxes: Boxes[k].Index == k.
        public ReadOnlySpan<MapBox> Boxes => boxes;

        /// The low steps round its pallets, numbered on from Boxes (MapSteps): under the fighters' feet alone.
        public ReadOnlySpan<MapBox> Steps => steps;

        /// Its spawn barriers' places in Boxes.
        public ReadOnlySpan<int> Barriers => barriers;

        /// The ground its covers stand on, Godot X / Z: the last circle keeps a metre off them. None for CARGO CAGE, whose
        /// builder measures its own as it makes them (Game.World.MapBuilder.Obstacles).
        public ReadOnlySpan<GRect2> Obstacles => obstacles;

        /// The ways from one start to the other: the place each leads through half way, in the middle of the hall's length. The bots of
        /// a team take different ones as a round starts. None: they go as they like.
        public ReadOnlySpan<GVec3> Ways => ways;
    }
}
