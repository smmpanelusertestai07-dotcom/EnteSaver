// Combat lane: fighter.gd's hit zones on main (041233d): an Area3D per HITBOX_DEFS entry with the meta "fighter" and
// "zone" (owner_of reads them). Here a trigger collider on Layers.Hitbox with this component.
using UnityEngine;

namespace WolfArena.Game
{
    /// <summary>
    /// One hit zone of a fighter (fighter.gd's hitbox Area3D): its owner and its zone ("head", "body" or "limb"), on a
    /// trigger collider of Layers.Hitbox that only the shots' queries see (they ask QueryTriggerInteraction.Collide).
    /// </summary>
    public sealed class HitZone : MonoBehaviour
    {
        /// <summary>get_meta("fighter").</summary>
        public FighterBase Owner;
        /// <summary>get_meta("zone").</summary>
        public string Zone = "";
        /// <summary>The HITBOX_DEFS key ("head", "chest", "forearm_l" ...).</summary>
        public string Key = "";

        /// <summary>fighter.gd owner_of(o): the fighter a hit zone belongs to, null for anything else.</summary>
        public static FighterBase OwnerOf(Collider c)
        {
            if (c == null || c.gameObject.layer != Layers.Hitbox)
                return null;
            return c.TryGetComponent(out HitZone z) ? z.Owner : null;
        }

        /// <summary>The hit zone `c` is (null for anything else).</summary>
        public static HitZone Of(Collider c)
        {
            if (c == null || c.gameObject.layer != Layers.Hitbox)
                return null;
            return c.TryGetComponent(out HitZone z) ? z : null;
        }
    }
}
