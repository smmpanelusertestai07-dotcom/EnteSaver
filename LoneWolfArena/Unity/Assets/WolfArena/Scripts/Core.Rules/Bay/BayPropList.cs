// MONSOON BAY, its finished things and plants as data (LoneWolfArena/tools/map/bay/props writes them: things.bytes).
// Engine-free: the picture (Game/Bay/BayProps) draws their near and far forms, the movement takes their solid boxes.
// A thing's own room: x to its right, y up, z to its back, in metres, the middle of its foot at 0, 0, 0; its front looks to -z.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay
{
    /// <summary>One form of a thing in the file: its corners, then its triangles (three ushort each).</summary>
    public struct BayThingForm
    {
        /// <summary>Bytes a corner: place in mm (3 short), light side (3 sbyte), how far the wind moves it (byte), place in the picture (2 ushort).</summary>
        public const int CORNER = 14;
        public int At, Corners, Triangles;

        public int TrianglesAt => At + Corners * CORNER;
        public int End => TrianglesAt + Triangles * 6;
    }

    public struct BayThingBox
    {
        public float X, Y, Z, SizeX, SizeY, SizeZ;
    }

    public sealed class BayThing
    {
        public string Name = "";
        /// <summary>A plant wears the picture with cut-out edges (plants), everything else the one of the things (props).</summary>
        public bool Plant;
        public BayThingBox[] Boxes = Array.Empty<BayThingBox>();
        /// <summary>Near: at hand. Far: from about twenty metres. Afar: a few dozen triangles for what is only a hand high on the
        /// screen (a plant has none: its far form is as light).</summary>
        public BayThingForm Near, Far, Afar;
        public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
    }

    public sealed class BayPropList
    {
        public readonly byte[] Data;
        public readonly BayThing[] Things;

        public BayPropList(byte[] things)
        {
            Data = things;
            using var r = new BinaryReader(new MemoryStream(things), Encoding.ASCII);
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BPT2")
                throw new InvalidDataException("not a list of the bay's things");
            Things = new BayThing[r.ReadInt32()];
            for (int i = 0; i < Things.Length; i++)
            {
                var t = new BayThing { Name = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte())), Plant = r.ReadByte() == 1 };
                t.Boxes = new BayThingBox[r.ReadByte()];
                for (int b = 0; b < t.Boxes.Length; b++)
                    t.Boxes[b] = new BayThingBox { X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(), SizeX = r.ReadSingle(), SizeY = r.ReadSingle(), SizeZ = r.ReadSingle() };
                t.Near.Corners = r.ReadUInt16();
                t.Near.Triangles = r.ReadUInt16();
                t.Far.Corners = r.ReadUInt16();
                t.Far.Triangles = r.ReadUInt16();
                t.Afar.Corners = r.ReadUInt16();
                t.Afar.Triangles = r.ReadUInt16();
                t.Near.At = (int)r.BaseStream.Position;
                t.Far.At = t.Near.End;
                t.Afar.At = t.Far.End;
                r.BaseStream.Position = t.Afar.End;
                Measure(t);
                Things[i] = t;
            }
        }

        /// <summary>Which thing has this name, -1 when there is none.</summary>
        public int Find(string name)
        {
            for (int i = 0; i < Things.Length; i++)
                if (Things[i].Name == name)
                    return i;
            return -1;
        }

        public void Corner(in BayThingForm form, int i, out GVec3 place, out GVec3 light, out byte sway, out ushort u, out ushort v)
        {
            int at = form.At + i * BayThingForm.CORNER;
            place = new GVec3(Short(at) * .001f, Short(at + 2) * .001f, Short(at + 4) * .001f);
            light = new GVec3((sbyte)Data[at + 6] / 127f, (sbyte)Data[at + 7] / 127f, (sbyte)Data[at + 8] / 127f);
            sway = Data[at + 9];
            u = (ushort)Short(at + 10);
            v = (ushort)Short(at + 12);
        }

        /// <summary>The i-th corner number of a form's triangles (three belong together, with the clock from outside).</summary>
        public int Index(in BayThingForm form, int i) => (ushort)Short(form.TrianglesAt + i * 2);

        short Short(int at) => (short)(Data[at] | Data[at + 1] << 8);

        void Measure(BayThing t)
        {
            t.MinX = t.MinY = t.MinZ = float.MaxValue;
            t.MaxX = t.MaxY = t.MaxZ = float.MinValue;
            for (int i = 0; i < t.Near.Corners; i++)
            {
                Corner(t.Near, i, out GVec3 p, out _, out _, out _, out _);
                t.MinX = Math.Min(t.MinX, p.x);
                t.MinY = Math.Min(t.MinY, p.y);
                t.MinZ = Math.Min(t.MinZ, p.z);
                t.MaxX = Math.Max(t.MaxX, p.x);
                t.MaxY = Math.Max(t.MaxY, p.y);
                t.MaxZ = Math.Max(t.MaxZ, p.z);
            }
        }
    }

    /// <summary>One thing where it stands: x to the east, z to the south, turned as a shape's Yaw.</summary>
    public struct BayStand
    {
        /// <summary>NEW_FORM: it is the finished form of something the map has (that keeps its own body). BODY: it is solid, so it
        /// is only there when the map holds its body.</summary>
        public const byte NEW_FORM = 1, BODY = 2;
        public int Thing, Place;                     // Place: the number in BayMap.Places, -1: along the shore and the ring road
        public byte Flags;
        public float X, Y, Z, Yaw, SizeX, SizeY, SizeZ;
    }

    /// <summary>Which thing stands where (stands.bytes, written by LoneWolfArena/tools/map/bay/props/place.py from the wishes for
    /// each place) and which of the map's own shapes are not drawn because a finished form stands in their place.</summary>
    public sealed class BayStands
    {
        public readonly BayStand[] All;
        /// <summary>The map this list was made for (Key).</summary>
        public readonly uint MapKey;
        readonly ushort[] taken;                     // counted without the bodies of the things
        public int TakenCount => taken.Length;

        public BayStands(byte[] data)
        {
            using var r = new BinaryReader(new MemoryStream(data), Encoding.ASCII);
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BST1")
                throw new InvalidDataException("not a list of what stands in the bay");
            MapKey = r.ReadUInt32();
            All = new BayStand[r.ReadInt32()];
            taken = new ushort[r.ReadInt32()];
            for (int i = 0; i < All.Length; i++)
                All[i] = new BayStand
                {
                    Thing = r.ReadUInt16(), Place = r.ReadSByte(), Flags = r.ReadByte(), X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(), Yaw = r.ReadSingle(),
                    SizeX = r.ReadSingle(), SizeY = r.ReadSingle(), SizeZ = r.ReadSingle(),
                };
            for (int i = 0; i < taken.Length; i++)
                taken[i] = r.ReadUInt16();
        }

        /// <summary>A number that changes when a shape of the map moves; the bodies of the things do not count.</summary>
        public static uint Key(BayMap map)
        {
            uint h = 2166136261;
            foreach (BayShape s in map.Shapes)
                if (!IsBody(s))
                    unchecked
                    {
                        h = (h ^ (uint)BitConverter.SingleToInt32Bits(s.Cx)) * 16777619;
                        h = (h ^ (uint)BitConverter.SingleToInt32Bits(s.Cz)) * 16777619;
                        h = (h ^ (uint)BitConverter.SingleToInt32Bits(s.Hy)) * 16777619;
                    }
            return h;
        }

        /// <summary>The solid box of a thing, kept in the map's own file: never drawn, known by its colour.</summary>
        public static bool IsBody(in BayShape s) => (s.Flags & BayShape.HIDDEN) != 0 && s.R == 1 && s.G == 2 && s.B == 3;

        /// <summary>By shape of the map: true where a finished form is drawn in its place.</summary>
        public bool[] Taken(BayMap map)
        {
            var gone = new bool[map.Shapes.Length];
            int own = 0, next = 0;
            for (int i = 0; i < gone.Length; i++)
                if (!IsBody(map.Shapes[i]))
                {
                    if (next < taken.Length && taken[next] == own)
                    {
                        gone[i] = true;
                        next++;
                    }
                    own++;
                }
            return gone;
        }

        /// <summary>The middle of one solid box of a standing thing, in the map's measure.</summary>
        public static GVec3 Middle(in BayStand s, in BayThingBox b)
        {
            float c = MathF.Cos(s.Yaw), n = MathF.Sin(s.Yaw), x = b.X * s.SizeX, z = -b.Z * s.SizeZ;      // (a thing's z goes to its back, a shape's to its front)
            return new GVec3(s.X + x * c + z * n, s.Y + b.Y * s.SizeY, s.Z - x * n + z * c);
        }

        /// <summary>By stand: whether it is really there. A thing that needs a body is only there when the map holds all its boxes.</summary>
        public bool[] Here(BayMap map, BayPropList list)
        {
            var bodies = new List<GVec3>();
            foreach (BayShape s in map.Shapes)
                if (IsBody(s))
                    bodies.Add(new GVec3(s.Cx, s.Cy, s.Cz));
            var here = new bool[All.Length];
            for (int i = 0; i < here.Length; i++)
            {
                here[i] = true;
                if ((All[i].Flags & BayStand.BODY) != 0)
                    foreach (BayThingBox b in list.Things[All[i].Thing].Boxes)
                        here[i] &= Holds(bodies, Middle(All[i], b));
            }
            return here;
        }

        static bool Holds(List<GVec3> bodies, GVec3 m)
        {
            foreach (GVec3 q in bodies)
                if (MathF.Abs(q.x - m.x) < .02f && MathF.Abs(q.y - m.y) < .02f && MathF.Abs(q.z - m.z) < .02f)
                    return true;
            return false;
        }
    }
}
