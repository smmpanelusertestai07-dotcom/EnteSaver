// What a bullet and a blast meet where a map is more than one kind of thing (OWN, Tools/ported_from/unity_only.txt): how high the water
// stands there and what it throws up, and of what the wall or the ground is made. The map that knows it says so; without one a place is
// dry, and a wall is what its collider's name says (ImpactKind).
using System;
using UnityEngine;

namespace WolfArena.Game
{
    /// What a surface answers a bullet with.
    public enum Ground : byte { Concrete, Metal, Wood, Earth }

    public static partial class Effects
    {
        /// How high the water stands over a place (Unity's y), asked at the moment something hits there; NaN: none does. Who has water sets
        /// it and takes it back (WaterSurface: the hall's flood; BaySplashes: the big map's river, canals and flooded places).
        public static Func<Vector3, float> WaterHeight { get; set; }

        /// White thrown up at a place on that water, so big (1: a step's).
        public static Action<Vector3, float> WaterSplash { get; set; }

        /// What the triangle of a collider is made of, where one collider holds many things (BayGround).
        public static Func<Collider, int, Ground> GroundOf { get; set; }

        /// Earth, and the dust over it: clods that fall back, no hole, a dull knock.
        public static readonly Color CLOD = new Color(110f / 255f, 90f / 255f, 64f / 255f, 1f);
        public static readonly Color EARTH_DUST = new Color(143f / 255f, 128f / 255f, 105f / 255f, 0.5f);

        const string METAL = "impact_metal", WOOD = "impact_wood", CONCRETE = "impact_concrete";

        // what the last bullet met, and where: its hole, its blast's cloud and its sound are asked for right after its dust
        static Vector3 metAt = HIDDEN_HOLE_ORIGIN;
        static Ground met;

        static float WaterAt(Vector3 at) => WaterHeight != null ? WaterHeight(at) : float.NaN;

        // the ground of a hit, seen from outside: what lies within a few centimetres of it; none: concrete
        static Ground Met(EffectsRunner parent, Vector3 pos, Vector3 normal, bool again = false)
        {
            if (!again && GroundOf != null && pos == metAt)
                return met;
            bool any = Physics.Raycast(pos + normal * 0.08f, -normal, out RaycastHit hit, 0.16f, 1 << Layers.World, QueryTriggerInteraction.Ignore);
            metAt = pos;
            return met = any && GroundOf != null && hit.triangleIndex >= 0 ? GroundOf(hit.collider, hit.triangleIndex)
                : Of(ImpactName(parent, any ? hit.collider : null));
        }

        static Ground Of(string name) => string.Equals(name, METAL, StringComparison.Ordinal) ? Ground.Metal
            : string.Equals(name, WOOD, StringComparison.Ordinal) ? Ground.Wood : Ground.Concrete;

        static string NameOf(Ground g) => g == Ground.Metal ? METAL : g == Ground.Wood ? WOOD : CONCRETE;
    }
}
