// The map's boxes as data for FighterMotion. Its box tests are ported from Godot 4.7.2: a box's world AABB
// (Transform3D::xform of an AABB), intersect_ray's box test (GodotBoxShape3D::intersect_point and
// AABB::intersects_segment). Godot Engine: Copyright (c) 2014-present Godot Engine contributors; Copyright (c)
// 2007-2014 Juan Linietsky, Ariel Manzur. MIT licence (its text: GodotCollision.cs).
using System;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>
    /// The static world a fighter moves through, as data (no engine): the map's box colliders (Godot's StaticBody3D
    /// with a BoxShape3D), each a centre, its half extents and the three axes of its turn, on a collision layer. The
    /// arena fills it from the map (the greybox today, the world lane's engine-free collider data when it lands) and
    /// FighterMotion steps fighters through it; the match server steps the same boxes. Positions are Godot space
    /// (right-handed, -Z forward, metres). One world serves one thread: its step keeps its scratch here.
    /// </summary>
    public sealed class MotionWorld
    {
        /// <summary>fighter.gd LAYER_WORLD: the map.</summary>
        public const int LayerWorld = 1;

        /// <summary>fighter.gd LAYER_SHIELD: shield walls (shield_wall.gd), which bodies collide with.</summary>
        public const int LayerShield = 8;

        /// <summary>
        /// The low steps round a pallet (Map.MapSteps): under a fighter's feet alone, standing, crouched or running (its own
        /// step's FighterMotion.Slide); no lying body, no push, no shot and no view meets them (the match server's world.js).
        /// </summary>
        public const int LayerStep = 16;

        /// <summary>
        /// What a living fighter's body collides with here: fighter.gd's collision_mask (LAYER_WORLD | LAYER_BODY |
        /// LAYER_SHIELD) without the fighters themselves, which are not boxes (design/MATCH_SERVER.txt MOVEMENT): the
        /// fighters keep out of each other through their body rules (FighterBodies, Bodies).
        /// </summary>
        public const int BodyMask = LayerWorld | LayerShield;

        /// <summary>fighter.gd MASK_ROOM: what a body may never be inside besides the other fighters (the map, the walls).</summary>
        public const int RoomMask = LayerWorld | LayerShield;

        /// <summary>The map whose boxes this world begins with (MapWorld.Build: Core.Rules.Map.Maps' number); 0: none's.</summary>
        public int Map { get; internal set; }

        /// <summary>The fighters' bodies in this world (fighter.gd's "fighters" group as the body rules see it).</summary>
        public readonly BodyRoster Bodies = new BodyRoster();

        internal readonly BodyScratch Scratch = new BodyScratch();

        internal Box[] Boxes = new Box[16];
        internal int BoxCount;
        internal readonly GodotBody Body;
        int[] freeSlots = new int[8];   // the indices RemoveBox freed, the last freed on top
        int freeCount;

        public MotionWorld()
        {
            Body = new GodotBody(this);
        }

        // collide_shape's results (fighter.gd _overlaps asks for 16 pairs)
        readonly PairSink shapePairs = new PairSink(16);
        int[] shapeCulled = new int[16];

        /// <summary>
        /// How many box slots the world holds (indices 0 .. Count - 1): the boxes added, in the order they were added,
        /// and the slots of boxes removed since, which the next boxes added take again (RemoveBox).
        /// </summary>
        public int Count => BoxCount;

        // a big map's boxes by cells of the ground (UseCells); null in the halls: every box is asked
        BoxCells cells;
        int[] near;

        /// <summary>From here on a body asks only the boxes in the cells near it, `cell` metres wide each (a big map's thousands;
        /// what it meets stays the same). Call it once the map's boxes are in; a box added later is asked every time.</summary>
        public void UseCells(float cell)
        {
            cells = new BoxCells(Boxes, BoxCount, cell);
            near = new int[BoxCount];
        }

        /// <summary>
        /// Adds a box turned `yaw` radians about +Y (a Node3D's rotation.y; 0 for an unturned box) and returns its
        /// index. halfExtents is half the BoxShape3D's size.
        /// </summary>
        public int AddBox(GVec3 center, GVec3 halfExtents, float yaw, int layer = LayerWorld)
        {
            // Basis(Vector3.UP, yaw) by columns: x (cos, 0, -sin), y (0, 1, 0), z (sin, 0, cos)
            float c = MathF.Cos(yaw), s = MathF.Sin(yaw);
            return AddBox(center, halfExtents, new GVec3(c, 0f, -s), new GVec3(0f, 1f, 0f), new GVec3(s, 0f, c), layer);
        }

        /// <summary>
        /// Adds a box turned any way: axisX, axisY and axisZ are the columns of its basis (unit length, at right angles
        /// to each other: a collider's global basis without scale, the scale being in the half extents).
        /// </summary>
        public int AddBox(GVec3 center, GVec3 halfExtents, GVec3 axisX, GVec3 axisY, GVec3 axisZ, int layer = LayerWorld)
        {
            if (!(halfExtents.x >= 0f && halfExtents.y >= 0f && halfExtents.z >= 0f))
                throw new ArgumentOutOfRangeException(nameof(halfExtents), "a box's half extents are not negative");
            if (freeCount == 0 && BoxCount == Boxes.Length)
                Array.Resize(ref Boxes, Boxes.Length * 2);
            var box = new Box
            {
                C = V3.From(center),
                H = V3.From(halfExtents),
                X = V3.From(axisX),
                Y = V3.From(axisY),
                Z = V3.From(axisZ),
                Layer = layer,
                Solid = true,
            };
            // its world AABB: the centre +- the half extents along the axes
            var ext = new V3(
                MathF.Abs(box.X.x) * box.H.x + MathF.Abs(box.Y.x) * box.H.y + MathF.Abs(box.Z.x) * box.H.z,
                MathF.Abs(box.X.y) * box.H.x + MathF.Abs(box.Y.y) * box.H.y + MathF.Abs(box.Z.y) * box.H.z,
                MathF.Abs(box.X.z) * box.H.x + MathF.Abs(box.Y.z) * box.H.y + MathF.Abs(box.Z.z) * box.H.z);
            box.Min = box.C - ext;
            box.Max = box.C + ext;
            if (freeCount > 0)
            {
                int slot = freeSlots[--freeCount];
                Boxes[slot] = box;
                return slot;
            }
            Boxes[BoxCount] = box;
            Body.Reserve(BoxCount + 1);
            if (shapeCulled.Length < BoxCount + 1)
                Array.Resize(ref shapeCulled, Math.Max(BoxCount + 1, shapeCulled.Length * 2));
            return BoxCount++;
        }

        /// <summary>
        /// Takes box `index` out of the world: a body that is freed (a shield wall that breaks or melts away:
        /// shield_wall.gd queue_free) collides no more. Its slot goes to the next box added (AddBox returns that index
        /// again), so the walls of a long match do not pile up in every step's search. The index is no box's until
        /// then: SetSolid, IsSolid and RemoveBox refuse it.
        /// </summary>
        public void RemoveBox(int index)
        {
            Check(index);
            Boxes[index] = new Box { Free = true };
            if (freeCount == freeSlots.Length)
                Array.Resize(ref freeSlots, freeSlots.Length * 2);
            freeSlots[freeCount++] = index;
        }

        /// <summary>Turns box `index`'s collision off or on again (a map's barriers: map_builder.gd set_barriers).</summary>
        public void SetSolid(int index, bool solid)
        {
            Check(index);
            Boxes[index].Solid = solid;
        }

        public bool IsSolid(int index)
        {
            Check(index);
            return Boxes[index].Solid;
        }

        /// <summary>Box `index` as it was added: its centre, half extents, basis columns and layer.</summary>
        public void GetBox(int index, out GVec3 center, out GVec3 halfExtents, out GVec3 axisX, out GVec3 axisY,
            out GVec3 axisZ, out int layer)
        {
            Check(index);
            ref Box b = ref Boxes[index];
            center = b.C.ToG();
            halfExtents = b.H.ToG();
            axisX = b.X.ToG();
            axisY = b.Y.ToG();
            axisZ = b.Z.ToG();
            layer = b.Layer;
        }

        void Check(int index)
        {
            if (index < 0 || index >= BoxCount)
                throw new ArgumentOutOfRangeException(nameof(index));
            if (Boxes[index].Free)
                throw new ArgumentException("box " + index.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " was removed", nameof(index));
        }

        /// <summary>
        /// Whether the segment from `from` to `to` hits a solid box on a layer in `mask`: Godot's intersect_ray as
        /// fighter.gd trace() asks it (a box the segment starts inside is not hit: hit_from_inside is off).
        /// </summary>
        public bool RayHits(GVec3 from, GVec3 to, int mask) => RayHits(V3.From(from), V3.From(to), mask, false);

        /// <summary>
        /// intersect_ray with hit_from_inside on (fighter.gd _way_clear): a box the segment starts inside is hit too.
        /// </summary>
        public bool RayHitsFromInside(GVec3 from, GVec3 to, int mask) => RayHits(V3.From(from), V3.From(to), mask, true);

        internal bool RayHits(V3 f, V3 t, int mask, bool hitFromInside)
        {
            int listed = cells == null ? 0 : cells.Near(new V3(MathF.Min(f.x, t.x), 0f, MathF.Min(f.z, t.z)), new V3(MathF.Max(f.x, t.x), 0f, MathF.Max(f.z, t.z)), near, false);
            for (int k = 0, i; (i = Next(k, listed)) < BoxCount; k++)
            {
                ref Box b = ref Boxes[i];
                if (!b.Solid || (b.Layer & mask) == 0)
                    continue;
                V3 lf = b.ToLocal(f), lt = b.ToLocal(t);
                // GodotBoxShape3D::intersect_point: strictly inside -> a hit with hit_from_inside, else ignored
                if (MathF.Abs(lf.x) < b.H.x && MathF.Abs(lf.y) < b.H.y && MathF.Abs(lf.z) < b.H.z)
                {
                    if (hitFromInside)
                        return true;
                    continue;
                }
                if (SegmentHitsBox(lf, lt, b.H))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// collide_shape for an upright capsule (`radius`, full `height`, centre `center`, no turn) with margin 0 against
        /// the solid boxes on `mask`, at most 16 pairs (fighter.gd _overlaps' query): each pair a point on the capsule,
        /// then one on the box, into shapePairs; their count.
        /// </summary>
        internal int CollideCapsule(V3 center, float radius, float height, int mask, out PairSink pairs)
        {
            pairs = shapePairs;
            pairs.Count = 0;
            // the shape's AABB (xform of the capsule's), grown by the margin (0)
            var ext = new V3(radius, height * 0.5f, radius);
            int amount = Cull(center - ext, center + ext, mask, shapeCulled);
            for (int i = 0; i < amount; i++)
            {
                pairs.Box = shapeCulled[i];
                BoxCapsuleSat.Solve(Boxes[shapeCulled[i]], center, GodotBasis.Identity, radius, height, 0f, pairs);
            }
            return pairs.Count;
        }

        /// <summary>The solid boxes on `mask` whose AABB meets [min, max], in the world's order, into `results`.</summary>
        internal int Cull(V3 min, V3 max, int mask, int[] results)
        {
            int n = 0;
            int listed = cells == null ? 0 : cells.Near(min, max, near);
            for (int k = 0, i; (i = Next(k, listed)) < BoxCount; k++)
            {
                ref Box b = ref Boxes[i];
                if (!b.Solid || (b.Layer & mask) == 0)
                    continue;
                if (b.Min.x > max.x || b.Max.x < min.x || b.Min.y > max.y || b.Max.y < min.y || b.Min.z > max.z || b.Max.z < min.z)
                    continue;
                results[n++] = i;
            }
            return n;
        }

        // the k-th box to ask: the listed ones of the cells first, then those added since; without cells simply the k-th
        int Next(int k, int listed) => k < listed ? near[k] : k - listed + (cells == null ? 0 : cells.Count);

        // AABB::intersects_segment for the box's own AABB (-h .. h)
        static bool SegmentHitsBox(V3 from, V3 to, V3 h)
        {
            float min = 0f, max = 1f;
            for (int i = 0; i < 3; i++)
            {
                float segFrom = from[i], segTo = to[i];
                float boxBegin = -h[i], boxEnd = boxBegin + h[i] * 2f;
                float cmin, cmax;
                if (segFrom < segTo)
                {
                    if (segFrom > boxEnd || segTo < boxBegin)
                        return false;
                    float length = segTo - segFrom;
                    cmin = segFrom < boxBegin ? (boxBegin - segFrom) / length : 0f;
                    cmax = segTo > boxEnd ? (boxEnd - segFrom) / length : 1f;
                }
                else
                {
                    if (segTo > boxEnd || segFrom < boxBegin)
                        return false;
                    float length = segTo - segFrom;
                    cmin = segFrom > boxEnd ? (boxEnd - segFrom) / length : 0f;
                    cmax = segTo < boxBegin ? (boxBegin - segFrom) / length : 1f;
                }
                if (cmin > min)
                    min = cmin;
                if (cmax < max)
                    max = cmax;
                if (max < min)
                    return false;
            }
            return true;
        }
    }

    /// <summary>
    /// A box collider: centre, half extents, the basis columns, its world AABB, layer, whether it is on, and whether its
    /// slot is free (removed: never solid).
    /// </summary>
    internal struct Box
    {
        public V3 C, H, X, Y, Z;
        public V3 Min, Max;
        public int Layer;
        public bool Solid;
        public bool Free;

        /// <summary>Transform3D::xform_inv: world to box space.</summary>
        public V3 ToLocal(V3 p)
        {
            V3 v = p - C;
            return new V3(X.x * v.x + X.y * v.y + X.z * v.z, Y.x * v.x + Y.y * v.y + Y.z * v.z, Z.x * v.x + Z.y * v.y + Z.z * v.z);
        }

        /// <summary>Basis::xform_inv: a direction to box space.</summary>
        public V3 DirToLocal(V3 v) =>
            new V3(X.x * v.x + X.y * v.y + X.z * v.z, Y.x * v.x + Y.y * v.y + Y.z * v.z, Z.x * v.x + Z.y * v.y + Z.z * v.z);

        /// <summary>Transform3D::xform: box space to world.</summary>
        public V3 ToWorld(V3 l) =>
            new V3(X.x * l.x + Y.x * l.y + Z.x * l.z + C.x, X.y * l.x + Y.y * l.y + Z.y * l.z + C.y, X.z * l.x + Y.z * l.y + Z.z * l.z + C.z);

        public V3 Column(int i) => i == 0 ? X : i == 1 ? Y : Z;
    }
}
