// MONSOON BAY, the big map, as data (LoneWolfArena/tools/map/bay/make_bay.py writes it: bay.bytes). Engine-free: the
// picture (Game/Bay/BayWorld), the movement's boxes and the bots' ways all read this one list. x west to east, z north to
// south, y up, in metres, the middle of the map at 0, 0.
using System;
using System.Collections.Generic;
using System.Text;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay
{
    public enum BayForm : byte { Box, Prism, Post, Palm, Tree, Banana, Bamboo, Tuft, Wire, Sign, Smoke, Birds }

    public struct BayShape
    {
        public const int SOLID = 1, DETAIL = 2, GROUND = 4, LEAF = 8, HIDDEN = 16, LAMP = 32, SLIME = 64, EAVE = 128;      // for the picture: it shines by itself | its foot stands in a canal | a roof hangs over it
        public BayForm Form;
        public byte Flags, Layer, Group, R, G, B;
        public byte Hides;                           // the sides nobody ever sees (for the picture): 1 back, 2 front, 4 left, 8 right, 16 top, 32 bottom
        public float Cx, Cy, Cz, Hx, Hy, Hz, Yaw, Pitch;

        public bool Solid => (Flags & SOLID) != 0;

        /// <summary>Its own three axes: x along its length (risen by Pitch), y up, z across.</summary>
        public void Axes(out GVec3 x, out GVec3 y, out GVec3 z)
        {
            float cy = MathF.Cos(Yaw), sy = MathF.Sin(Yaw), cp = MathF.Cos(Pitch), sp = MathF.Sin(Pitch);
            x = new GVec3(cy * cp, sp, -sy * cp);
            y = new GVec3(-cy * sp, cp, sy * sp);
            z = new GVec3(sy, 0f, cy);
        }

        /// <summary>The box a body, a bullet and the camera meet: a tree's is its trunk; false: nothing is there.</summary>
        public bool Body(out GVec3 center, out GVec3 half, out GVec3 x, out GVec3 y, out GVec3 z)
        {
            center = new GVec3(Cx, Cy, Cz);
            half = new GVec3(Hx, Hy, Hz);
            Axes(out x, out y, out z);
            if (!Solid || Form == BayForm.Prism || Form == BayForm.Wire)
                return false;
            if (Form == BayForm.Palm || Form == BayForm.Tree)
            {
                center = new GVec3(Cx, Cy + 1.6f, Cz);
                half = new GVec3(Hz, 1.6f, Hz);
                x = new GVec3(1f, 0f, 0f);
                y = new GVec3(0f, 1f, 0f);
                z = new GVec3(0f, 0f, 1f);
            }
            else if (Form == BayForm.Post)
                half = new GVec3(Hx, Hy, Hx);
            return true;
        }
    }

    public struct BayGroup { public string Kind; public int A, B; }
    public struct BayPlace
    {
        public string Name, Gate;
        public float X, Z;
        public int Field;
        public GVec2[] Corners;                      // on the crest of its wall (x, z), from the north-west with the clock; a river place has none
        public float Turn;                           // what stands in it is turned by this, radians, as a shape's Yaw
        public float GateX, GateZ, GateYaw;          // the middle of its gate on the crest; the way out as a shape's z
    }
    public struct BaySpot { public float X, Y, Z, Yaw; public int Worth; }
    public struct BayHouse { public float X, Y, Z, W, D, Yaw; public int Turns, Floors; }
    /// <summary>Water with four corners: 0 the canals and the river arm (at 5.0), 1 the river round the town (its height moves), 2 stays as it is.</summary>
    public struct BaySheet { public int Kind; public GVec3 A, B, C, D; }
    public struct BaySign { public float X, Y, Z, YawDeg, W, H; public byte R, G, B, InkR, InkG, InkB; public string Text; }

    public sealed class BayMap
    {
        public const float HALF = 200f;              // the map's edge, m from its middle

        public readonly BayGroup[] Groups;
        public readonly BayShape[] Shapes;
        public readonly BayPlace[] Places;
        public readonly BaySpot[] Landings, Loot;
        public readonly BayHouse[] Houses;
        public readonly BaySign[] Signs;
        public readonly BaySheet[] Waters;
        public readonly GVec3[] Ways;                // the points a bot walks between
        public readonly int[] WayFrom, WayTo;        // the free straight ways: those of i are WayTo[WayFrom[i] .. WayFrom[i + 1]]

        public BayMap(byte[] data)
        {
            if (data == null || data.Length < 40 || data[0] != 'B' || data[1] != 'A' || data[2] != 'Y' || data[3] != '2')
                throw new ArgumentException("WolfArena: no big map file", nameof(data));
            int at = 4;
            int I() { int v = BitConverter.ToInt32(data, at); at += 4; return v; }
            float F() { float v = BitConverter.ToSingle(data, at); at += 4; return v; }
            string S() { int n = data[at++]; string s = Encoding.UTF8.GetString(data, at, n); at += n; return s; }
            Groups = new BayGroup[I()];
            Shapes = new BayShape[I()];
            Places = new BayPlace[I()];
            Landings = new BaySpot[I()];
            Loot = new BaySpot[I()];
            Houses = new BayHouse[I()];
            Signs = new BaySign[I()];
            Ways = new GVec3[I()];
            var pairs = new (int, int)[I()];
            Waters = new BaySheet[I()];
            for (int i = 0; i < Groups.Length; i++)
                Groups[i] = new BayGroup { Kind = S(), A = (sbyte)data[at++], B = (sbyte)data[at++] };
            for (int i = 0; i < Shapes.Length; i++)
            {
                var s = new BayShape { Form = (BayForm)data[at], Flags = data[at + 1], Layer = data[at + 2], Group = data[at + 3], R = data[at + 4], G = data[at + 5], B = data[at + 6], Hides = data[at + 7] };
                at += 8;
                s.Cx = F(); s.Cy = F(); s.Cz = F(); s.Hx = F(); s.Hy = F(); s.Hz = F(); s.Yaw = F(); s.Pitch = F();
                Shapes[i] = s;
            }
            for (int i = 0; i < Places.Length; i++)
            {
                var p = new BayPlace { Name = S(), Gate = S(), X = F(), Z = F(), Field = I(), Corners = new GVec2[4] };
                for (int k = 0; k < 4; k++)
                    p.Corners[k] = new GVec2(F(), F());
                p.Turn = F(); p.GateX = F(); p.GateZ = F(); p.GateYaw = F();
                if (p.Field < 0)
                    p.Corners = Array.Empty<GVec2>();
                Places[i] = p;
            }
            for (int i = 0; i < Landings.Length; i++)
                Landings[i] = new BaySpot { X = F(), Y = F(), Z = F(), Yaw = F() };
            for (int i = 0; i < Loot.Length; i++)
                Loot[i] = new BaySpot { X = F(), Y = F(), Z = F(), Worth = I() };
            for (int i = 0; i < Houses.Length; i++)
                Houses[i] = new BayHouse { X = F(), Y = F(), Z = F(), W = F(), D = F(), Turns = I(), Floors = I(), Yaw = F() };
            for (int i = 0; i < Signs.Length; i++)
            {
                Signs[i] = new BaySign { X = F(), Y = F(), Z = F(), YawDeg = F(), W = F(), H = F(), R = data[at], G = data[at + 1], B = data[at + 2], InkR = data[at + 3], InkG = data[at + 4], InkB = data[at + 5] };
                at += 6;
                Signs[i].Text = S();
            }
            for (int i = 0; i < Ways.Length; i++)
                Ways[i] = new GVec3(F(), F(), F());
            WayFrom = new int[Ways.Length + 1];
            for (int i = 0; i < pairs.Length; i++, at += 4)
            {
                pairs[i] = (BitConverter.ToUInt16(data, at), BitConverter.ToUInt16(data, at + 2));
                WayFrom[pairs[i].Item1 + 1]++;
                WayFrom[pairs[i].Item2 + 1]++;
            }
            for (int i = 0; i < Ways.Length; i++)
                WayFrom[i + 1] += WayFrom[i];
            WayTo = new int[pairs.Length * 2];
            var next = (int[])WayFrom.Clone();
            foreach ((int a, int b) in pairs)
            {
                WayTo[next[a]++] = b;
                WayTo[next[b]++] = a;
            }
            for (int i = 0; i < Waters.Length; i++)
                Waters[i] = new BaySheet { Kind = I(), A = new GVec3(F(), F(), F()), B = new GVec3(F(), F(), F()), C = new GVec3(F(), F(), F()), D = new GVec3(F(), F(), F()) };
            if (at != data.Length)
                throw new ArgumentException("WolfArena: the big map file is " + (data.Length - at) + " bytes too long", nameof(data));
        }

        /// <summary>The boxes a body moves through, asked by cells of 10 m of the ground; slots[i]: shape i's box, else -1.</summary>
        public MotionWorld NewWorld(int[] slots = null, bool cells = true)
        {
            var world = new MotionWorld();
            for (int i = 0; i < Shapes.Length; i++)
            {
                int slot = Shapes[i].Body(out var c, out var h, out var x, out var y, out var z) ? world.AddBox(c, h, x, y, z) : -1;
                if (slots != null)
                    slots[i] = slot;
            }
            if (cells)
                world.UseCells(10f);
            return world;
        }

        /// <summary>The one of the nine (its Field, 0 to 8) a point lies in, within the crest of its wall; -1: outside all of them.</summary>
        public int FieldAt(float x, float z) => Within(x, z, 0f);

        int Within(float x, float z, float more)
        {
            foreach (BayPlace p in Places)
            {
                GVec2[] q = p.Corners;
                bool inside = q.Length == 4;
                for (int k = 0; k < q.Length && inside; k++)
                {
                    GVec2 a = q[k], b = q[(k + 1) & 3];
                    float ex = b.x - a.x, ez = b.y - a.y, d = ex * (z - a.y) - ez * (x - a.x);
                    inside = d >= 0f || d * d < more * more * (ex * ex + ez * ez);
                }
                if (inside)
                    return p.Field;
            }
            return -1;
        }

        /// <summary>The place a point lies in: one of the nine with the path round its wall, else a river place nearer than 30 m, else "".</summary>
        public string PlaceAt(float x, float z)
        {
            int field = Within(x, z, 3.8f);
            foreach (BayPlace p in Places)
                if (field >= 0 ? p.Field == field : p.Field < 0 && Math.Max(Math.Abs(x - p.X), Math.Abs(z - p.Z)) < 30f)
                    return p.Name;
            return "";
        }
    }
}
