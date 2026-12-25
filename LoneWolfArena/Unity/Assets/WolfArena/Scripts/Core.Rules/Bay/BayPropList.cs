// MONSOON BAY, its finished things and plants as data (LoneWolfArena/tools/map/bay/props writes them: things.bytes).
// Engine-free: the picture (Game/Bay/BayProps) draws their near and far forms, the movement takes their solid boxes.
// A thing's own room: x to its right, y up, z to its back, in metres, the middle of its foot at 0, 0, 0; its front looks to -z.
using System;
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
        public BayThingForm Near, Far;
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
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BPT1")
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
                t.Near.At = (int)r.BaseStream.Position;
                t.Far.At = t.Near.End;
                r.BaseStream.Position = t.Far.End;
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
}
