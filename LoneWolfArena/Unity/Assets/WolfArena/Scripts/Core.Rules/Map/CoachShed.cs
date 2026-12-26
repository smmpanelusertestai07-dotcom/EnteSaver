// The mapslot lane: COACH SHED, map 2 and the game's own arena: a hall where old railway coaches are repaired. Every box its
// fighters move through is written here once, as data: the phone moves its fighters through them (Maps), its builder draws
// and stands the same ones (Game.World.CoachShedBuilder), and the match server's list is written from here
// (Tests/Net.Protocol/Match/MapExportTests.cs -> server/match/src/core/gen/map_coach.js).
//
// THE HALL is 42 x 28 m inside with walls 9 m high; a start room of 6 x 6 m lies behind each short wall, in opposite
// corners. A platform runs through the middle (a ramp at each end). On each side of it stands a coach: one half closed, with
// a door to the platform, a door and a ramp to its lane, a window and a door to its other half, an open deck beside the
// platform. Beyond each coach a lane runs along the long wall. Over the walls the hall is closed by its roof: the boxes go
// past the ridges of the roof that is drawn, so a mark on them is never seen under its sheets.
//
// ONE HALF IS WRITTEN. The floor and the platform lie in the middle; every other piece has a copy, the same box turned by
// half a turn about the hall's middle, so both sides play the same map. The order: a piece, then its copy, and so on; the
// two spawn barriers last. Godot space (right-handed, -Z forward, metres), the numbers single precision as the match server
// holds them.
using System;
using System.Collections.Generic;

namespace WolfArena.Core.Rules.Map
{
    /// What a box of COACH SHED stands for: its builder draws it by this.
    public enum ShedPiece
    {
        Floor, Wall, Lintel, Roof, Loft, Platform, Ramp, CoachFloor, CoachRoof, CoachWall, Partition, Bins, BinStep, Store, Tractor,
        Cupboards, Trolley, DeckLoad, ToolRack, Sleepers, WheelRack, WheelFrame, Barrier,
    }

    /// COACH SHED's numbers and boxes (Maps.CoachShed).
    public static class CoachShed
    {
        public const string MAP_NAME = "COACH SHED";
        public const float HX = 21f;                 // half length of the hall inside (x)
        public const float HZ = 14f;                 // half width (z)
        public const float WALL_H = 9f;
        public const float AL_D = 6f;                // a start room's depth behind the short wall
        public const float AL_HW = 3f;               // its half width
        public const float AL_H = 4.6f;              // its ceiling
        public const float AL_Z = 11f;               // its middle: side A's at +z, side B's at -z
        public const float DECK = 1.2f;              // the platform's and the coaches' floor
        public const float ZONE_START_R = 47f;       // the safe zone's start circle holds both start rooms
        /// How high the tall covers are that stand alone (the bins, the tool rack, the sleepers, the wheel rack).
        const double TALL = 2.4;
        /// How thick a ramp's box is: its underside lies in the floor.
        const double RAMP_THICK = 3.2;

        // One piece of the written half: a box (its centre and its size), or a ramp (the middle of its low edge, the middle of
        // its high edge and its width).
        readonly struct Part
        {
            public readonly ShedPiece Kind;
            public readonly bool Alone, Slope;
            public readonly double X, Y, Z, A, B, C, Width;

            public Part(ShedPiece kind, bool alone, bool slope, double x, double y, double z, double a, double b, double c, double width)
            {
                Kind = kind;
                Alone = alone;
                Slope = slope;
                X = x;
                Y = y;
                Z = z;
                A = a;
                B = b;
                C = c;
                Width = width;
            }
        }

        static Part Alone(ShedPiece kind, double cx, double cy, double cz, double sx, double sy, double sz) =>
            new Part(kind, true, false, cx, cy, cz, sx, sy, sz, 0.0);

        static Part Box(ShedPiece kind, double cx, double cy, double cz, double sx, double sy, double sz) =>
            new Part(kind, false, false, cx, cy, cz, sx, sy, sz, 0.0);

        static Part Ramp(double lowX, double lowY, double lowZ, double highX, double highY, double highZ, double width) =>
            new Part(ShedPiece.Ramp, false, true, lowX, lowY, lowZ, highX, highY, highZ, width);

        static readonly Part[] HALF =
        {
            // the hall and side A's start room
            Alone(ShedPiece.Floor, 0, -1, 0, 42, 2, 28),
            Box(ShedPiece.Floor, -24, -1, 11, 6.4, 2, 6),
            Box(ShedPiece.Wall, 0, 4.5, -14.2, 42.4, 9, 0.4),           // the long wall
            Box(ShedPiece.Wall, -21.2, 4.5, -3, 0.4, 9, 22),            // the short wall beside the start room's mouth
            Box(ShedPiece.Lintel, -21.2, 6.8, 11, 0.4, 4.4, 6),         // over the mouth
            Box(ShedPiece.Wall, -27.2, 2.3, 11, 0.4, 4.6, 6.8),         // the start room's back
            Box(ShedPiece.Wall, -24, 2.3, 7.8, 6, 4.6, 0.4),            // and its sides
            Box(ShedPiece.Wall, -24, 2.3, 14.2, 6, 4.6, 0.4),
            Box(ShedPiece.Roof, -24, 4.75, 11, 6.4, 0.3, 6.8),
            // the hall's own roof, round and over its ridges
            Box(ShedPiece.Loft, 0, 10.2, -14.2, 42.4, 2.4, 0.4),
            Box(ShedPiece.Loft, -21.2, 10.2, 0, 0.4, 2.4, 28),
            Alone(ShedPiece.Loft, 0, 11.6, 0, 42.8, 0.4, 28.8),
            // the platform
            Alone(ShedPiece.Platform, 0, 0.6, 0, 20, 1.2, 5.2),
            Ramp(-12.6, 0, 1.1, -10, 1.2, 1.1, 3),
            // the coach: its floor, the closed half's roof and walls
            Box(ShedPiece.CoachFloor, -2.5, 0.6, 4.3, 15, 1.2, 3.4),
            Box(ShedPiece.CoachRoof, -5.5, 3.9, 4.3, 9, 0.6, 3.4),
            Box(ShedPiece.CoachWall, -9.2, 2.4, 2.7, 1.6, 2.4, 0.2),    // to the platform: a door at x -7.5
            Box(ShedPiece.CoachWall, -7.5, 3.45, 2.7, 1.8, 0.3, 0.2),   // over it
            Box(ShedPiece.CoachWall, -3.8, 2.4, 2.7, 5.6, 2.4, 0.2),
            Box(ShedPiece.CoachWall, -9.1, 2.4, 5.9, 1.8, 2.4, 0.2),    // to the lane: a window at x -7.4
            Box(ShedPiece.CoachWall, -7.4, 1.7, 5.9, 1.6, 1.0, 0.2),    // under it
            Box(ShedPiece.CoachWall, -7.4, 3.35, 5.9, 1.6, 0.5, 0.2),   // over it
            Box(ShedPiece.CoachWall, -5, 2.4, 5.9, 3.2, 2.4, 0.2),
            Box(ShedPiece.CoachWall, -2.5, 3.45, 5.9, 1.8, 0.3, 0.2),   // over the door at x -2.5
            Box(ShedPiece.CoachWall, -1.3, 2.4, 5.9, 0.6, 2.4, 0.2),
            Box(ShedPiece.CoachWall, -9.9, 2.4, 4.3, 0.2, 2.4, 3),      // the closed end
            Box(ShedPiece.CoachWall, -1.1, 2.4, 3.1, 0.2, 2.4, 0.6),    // the end with the door to the deck
            Box(ShedPiece.CoachWall, -1.1, 2.4, 5.5, 0.2, 2.4, 0.6),
            Box(ShedPiece.CoachWall, -1.1, 3.45, 4.3, 0.2, 0.3, 1.8),   // over it
            Box(ShedPiece.Partition, -5.2, 2.4, 3.55, 0.5, 2.4, 1.5),
            Ramp(-2.5, 0, 8.6, -2.5, 1.2, 6, 1.8),                      // from the lane to its door
            // what stands about: tall covers (TALL and more), low ones (1.0 and 1.2 m)
            Box(ShedPiece.Bins, -20.4, TALL * 0.5, -3.4, 1.2, TALL, 1.2),
            Box(ShedPiece.BinStep, -19.2, 0.6, -3.4, 1.2, 1.2, 1.2),
            Box(ShedPiece.Store, -17.95, 1.3, -12.8, 6.1, 2.6, 2.4),
            Box(ShedPiece.Tractor, -16.4, 1.3, 1.9, 2.4, 2.6, 4.6),
            Box(ShedPiece.Cupboards, -5.5, 2.6, -1, 1, 2.8, 3.2),       // on the platform
            Box(ShedPiece.Trolley, -8.2, 1.7, -1.8, 2, 1, 1),           // on the platform
            Box(ShedPiece.DeckLoad, 2.4, 1.7, 5.2, 3, 1, 1.2),          // on the deck
            Box(ShedPiece.ToolRack, -11.4, TALL * 0.5, 9.7, 1.2, TALL, 3),
            Box(ShedPiece.Sleepers, -3.8, TALL * 0.5, 12, 1.6, TALL, 4),
            Box(ShedPiece.WheelRack, -12.4, TALL * 0.5, -6.8, 1.2, TALL, 4.2),
            Box(ShedPiece.WheelFrame, -6.2, 0.5, -9.4, 2.4, 1, 3.4),
            Box(ShedPiece.WheelFrame, -1, 0.5, -12.2, 3.4, 1, 2.4),
            // the spawn barrier: solid until the fight, one at each start room's mouth
            Box(ShedPiece.Barrier, -20.9, 2.3, 11, 0.3, 4.6, 6),
        };

        static readonly MapBox[] BOXES;
        static readonly ShedPiece[] PIECES;
        static readonly GRect2[] COVER;

        /// COACH SHED as every map of the game is held (Maps.Of(Maps.CoachShed)).
        public static readonly MapData Data;

        static CoachShed()
        {
            var boxes = new List<MapBox>();
            var pieces = new List<ShedPiece>();
            var cover = new List<GRect2>();
            foreach (Part p in HALF)
            {
                MapBox box = p.Slope ? SlopeBox(p) : LevelBox(p);
                Add(box, p.Kind);
                if (!p.Alone)
                    Add(Turned(box), p.Kind);
                if (!IsCover(p.Kind))
                    continue;
                GRect2 ground = p.Slope ? SlopeGround(p) : new GRect2((float)(p.X - p.A * 0.5), (float)(p.Z - p.C * 0.5), (float)p.A, (float)p.C);
                cover.Add(ground);
                cover.Add(new GRect2(-ground.position.x - ground.size.x, -ground.position.y - ground.size.y, ground.size.x, ground.size.y));
            }
            BOXES = boxes.ToArray();
            PIECES = pieces.ToArray();
            COVER = cover.ToArray();
            Data = new MapData(Maps.CoachShed, MAP_NAME, HX, HZ, new GVec3(-23f, 0f, AL_Z), -Math.PI * 0.5, new GVec3(23f, 0f, -AL_Z),
                Math.PI * 0.5, new GVec3(0f, 0f, 0f), ZONE_START_R, new GRect2(-27.6f, -14.6f, 55.2f, 29.2f), BOXES, COVER,
                new[] { new GVec3(0f, 0f, -9.1f), new GVec3(0f, DECK, 0f), new GVec3(0f, 0f, 8.9f) });

            void Add(MapBox b, ShedPiece kind)
            {
                boxes.Add(new MapBox(boxes.Count, b.Cx, b.Cy, b.Cz, b.Hx, b.Hy, b.Hz, b.Xx, b.Xy, b.Xz, b.Yx, b.Yy, b.Yz, b.Zx, b.Zy, b.Zz,
                    b.Yaw, b.Tilted, kind == ShedPiece.Barrier));
                pieces.Add(kind);
            }
        }

        /// Every box, the barriers last: Boxes[k].Index == k.
        public static ReadOnlySpan<MapBox> Boxes => BOXES;

        /// What box k stands for.
        public static ReadOnlySpan<ShedPiece> Pieces => PIECES;

        /// Whether the last circle keeps clear of a piece of this kind: the hall itself and the platform are floor to it.
        static bool IsCover(ShedPiece kind)
        {
            switch (kind)
            {
                case ShedPiece.Floor:
                case ShedPiece.Wall:
                case ShedPiece.Lintel:
                case ShedPiece.Roof:
                case ShedPiece.Loft:
                case ShedPiece.Platform:
                case ShedPiece.CoachRoof:       // (over the coach's floor, which is one)
                case ShedPiece.CoachWall:
                case ShedPiece.Partition:
                case ShedPiece.Barrier:
                    return false;
                default:
                    return true;
            }
        }

        static MapBox LevelBox(in Part p) => Make(p.X, p.Y, p.Z, p.A, p.B, p.C, 1, 0, 0, 0, 1, 0, 0, 0, 1, false);

        // a ramp's box: its top runs from the low edge to the high one, X along it, Z level
        static MapBox SlopeBox(in Part p)
        {
            double dx = p.A - p.X, dy = p.B - p.Y, dz = p.C - p.Z;
            double run = Math.Sqrt(dx * dx + dz * dz), length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            double xx = dx / length, xy = dy / length, xz = dz / length;
            double yx = -dx * dy / (run * length), yy = run / length, yz = -dz * dy / (run * length);
            return Make((p.X + p.A) * 0.5 - yx * RAMP_THICK * 0.5, (p.Y + p.B) * 0.5 - yy * RAMP_THICK * 0.5,
                (p.Z + p.C) * 0.5 - yz * RAMP_THICK * 0.5, length, RAMP_THICK, p.Width, xx, xy, xz, yx, yy, yz,
                xy * yz - xz * yy, xz * yx - xx * yz, xx * yy - xy * yx, true);
        }

        // the ground a ramp covers (one that runs along x or along z)
        static GRect2 SlopeGround(in Part p)
        {
            double x0 = Math.Min(p.X, p.A), x1 = Math.Max(p.X, p.A), z0 = Math.Min(p.Z, p.C), z1 = Math.Max(p.Z, p.C);
            double wx = p.X == p.A ? p.Width * 0.5 : 0.0, wz = p.Z == p.C ? p.Width * 0.5 : 0.0;
            return new GRect2((float)(x0 - wx), (float)(z0 - wz), (float)(x1 - x0 + wx * 2.0), (float)(z1 - z0 + wz * 2.0));
        }

        // the same box turned by half a turn about the hall's middle: exact, a half turn only changes signs
        static MapBox Turned(in MapBox b) => new MapBox(b.Index, N(-b.Cx), b.Cy, N(-b.Cz), b.Hx, b.Hy, b.Hz, N(-b.Xx), b.Xy, N(-b.Xz),
            N(-b.Yx), b.Yy, N(-b.Yz), N(-b.Zx), b.Zy, N(-b.Zz), Math.Atan2(N(-b.Zx), N(-b.Zz)), b.Tilted, b.Barrier);

        static MapBox Make(double cx, double cy, double cz, double sx, double sy, double sz, double xx, double xy, double xz,
            double yx, double yy, double yz, double zx, double zy, double zz, bool tilted) =>
            new MapBox(0, N(cx), N(cy), N(cz), N(sx * 0.5), N(sy * 0.5), N(sz * 0.5), N(xx), N(xy), N(xz), N(yx), N(yy), N(yz), N(zx), N(zy),
                N(zz), Math.Atan2(N(zx), N(zz)), tilted, false);

        // single precision, and no zero with a sign
        static double N(double v) => (float)v + 0.0;
    }
}
