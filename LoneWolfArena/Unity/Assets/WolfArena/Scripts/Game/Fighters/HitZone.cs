// Combat lane: fighter.gd's hit zones on main (041233d): an Area3D per HITBOX_DEFS entry with the meta "fighter" and
// "zone" (owner_of reads them). Here a trigger collider on Layers.Hitbox with this component. Lane sp-zones: where a
// zone goes on a character model's bones (fighter.gd _update_hitboxes, _build_hitboxes: OnModel, BuiltHeight), the one
// rule the offline fighters' zones (FighterBase) and the online fighters' head and chest (OnlineFighterView) follow.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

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

        /// <summary>HITBOX_DEFS' index of the head's zone (head_position()) and of the chest's (chest_position()).</summary>
        public const int HeadIndex = 0, ChestIndex = 2;

        // each HITBOX_DEFS entry's bones as CharacterModel roles (CharacterModel.RoleIndex; -1: a sphere's B), found once
        static int[] boneA, boneB;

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

        static void FindRoles()
        {
            int n = FighterRules.HITBOX_DEFS.Count;
            var a = new int[n];
            var b = new int[n];
            for (int i = 0; i < n; i++)
            {
                HitboxDef h = FighterRules.HITBOX_DEFS[i];
                a[i] = CharacterModel.RoleIndex(h.BoneA);
                b[i] = h.Sphere ? -1 : CharacterModel.RoleIndex(h.BoneB);
            }
            boneB = b;
            boneA = a;
        }

        /// <summary>
        /// fighter.gd _update_hitboxes() for HITBOX_DEFS' zone `i` on `model`'s bones as they are drawn (Unity space; the
        /// rule is FighterRules.PlaceZone's, in Godot's float32): its centre, and its local Y (`axis`) for a capsule along
        /// its bones. False when the zone keeps the turn it has: the head's sphere (HEAD_LIFT along head_up() over the
        /// head bone), or bones closer than 1 mm (the zone on bone A).
        /// </summary>
        public static bool OnModel(CharacterModel model, int i, out Vector3 centre, out Vector3 axis)
        {
            if (boneA == null)
                FindRoles();
            HitboxDef h = FighterRules.HITBOX_DEFS[i];
            GVec3 a = GodotSpace.ToGodot(model.BonePosition(boneA[i]));
            GVec3 b = h.Sphere ? a : GodotSpace.ToGodot(model.BonePosition(boneB[i]));
            GVec3 up = h.Sphere ? GodotSpace.ToGodot(model.HeadUp()) : GVec3.UP;     // (only the head's sphere reads it)
            bool turned = FighterRules.PlaceZone(h, a, b, up, out GVec3 c, out GVec3 ax);
            centre = GodotSpace.ToUnity(c);
            axis = turned ? GodotSpace.ToUnity(ax) : Vector3.up;
            return turned;
        }

        /// <summary>The centre of HITBOX_DEFS' zone `i` on `model`'s bones (OnModel): head_position() for HeadIndex.</summary>
        public static Vector3 CentreOnModel(CharacterModel model, int i)
        {
            OnModel(model, i, out Vector3 centre, out _);
            return centre;
        }

        /// <summary>
        /// fighter.gd _build_hitboxes(): the height of HITBOX_DEFS' capsule `i` sized on `model`'s bones as they stand now
        /// (FighterRules.ZoneHeight; 0 for the head's sphere).
        /// </summary>
        public static float BuiltHeight(CharacterModel model, int i)
        {
            if (boneA == null)
                FindRoles();
            HitboxDef h = FighterRules.HITBOX_DEFS[i];
            if (h.Sphere)
                return 0f;
            GVec3 a = GodotSpace.ToGodot(model.BonePosition(boneA[i]));
            GVec3 b = GodotSpace.ToGodot(model.BonePosition(boneB[i]));
            return FighterRules.ZoneHeight(h, a.DistanceTo(b));
        }
    }
}
