// Squad lane (unity/squad STEP 1): scripts/player.gd's team-mode parts on main (46a80e5): knock (the item in hand goes
// away, FIRE lets go) and covers_crosshair (COVER_GAP), the own body or gun near the crosshair's ray.
using UnityEngine;

namespace WolfArena.Game
{
    public sealed partial class Player
    {
        /// <summary>
        /// COVER_GAP: the own body within this many m of the crosshair's ray is see-through (_update_fade; 0.06 more
        /// to come back out).
        /// </summary>
        public const float COVER_GAP = 0.06f;

        /// <summary>
        /// player.gd knock(by, headshot): team modes: knocked down (FighterBase.Knock): the item in hand goes away, FIRE
        /// lets go, no first shot waits, no scope hold.
        /// </summary>
        public override void Knock(FighterBase by, bool headshot = false)
        {
            PutAwayItem();
            firing = false;
            shotWait = -1.0;
            scopeHold = false;
            base.Knock(by, headshot);
        }

        /// <summary>
        /// covers_crosshair(gap): true when the own body (any hit zone: head, torso, arms, legs) or the gun in hand comes
        /// within `gap` m of the crosshair's ray between the camera and a little past the body (the head's distance +
        /// 1.2 m): it would hide what the crosshair is on. The hand's segment is the right hand to the muzzle, 0.05 m
        /// thick. _update_fade makes the own model see-through then.
        /// TODO(chars): the see-through model (transparency 0.75 of the character's meshes) is the character model's;
        /// the Godot game's Compatibility renderer draws it opaque all the same, so nothing shows it yet.
        /// </summary>
        public bool CoversCrosshair(float gap = COVER_GAP)
        {
            Transform cam = Rig.Camera.transform;
            Vector3 from = cam.position;
            Vector3 to = from + cam.forward * (Vector3.Distance(from, HeadPosition()) + 1.2f);
            if (ZonesNear(from, to, gap))
                return true;
            return SegmentDistance(from, to, BonePosition("hand_r"), MuzzlePosition()) < 0.05f + gap;
        }
    }
}
