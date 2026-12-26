// World lane: the Godot groups scripts/effects.gd impact_kind() reads (lanes/world.txt STEP 3): a node in the group
// "metal" or "wood" (node.add_to_group) sounds so when a bullet hits it, whatever its name. Unity has no groups; a
// GameObject carries this component instead, with the group's name. The map's colliders of steel and of wood are in one
// (MapKit.GroupColliders, MapBuilder.Ramp). In the Godot game none was, and they have no names either, so every bullet
// sounded as on concrete there.
using UnityEngine;

namespace WolfArena.Game
{
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class ImpactGroup : MonoBehaviour
    {
        /// "metal" or "wood" (Godot's group name).
        public string Group = "";

        /// node.add_to_group(group).
        public static void Add(GameObject node, string group)
        {
            ImpactGroup g = node.GetComponent<ImpactGroup>();
            if (g == null)
                g = node.AddComponent<ImpactGroup>();
            g.Group = group;
        }

        /// node.is_in_group(group).
        public static bool Has(GameObject node, string group)
        {
            ImpactGroup g = node.GetComponent<ImpactGroup>();
            return g != null && string.Equals(g.Group, group, System.StringComparison.Ordinal);
        }
    }
}
