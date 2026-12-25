// Squad lane (unity/squad STEP 1): scripts/player.gd's team-mode parts on main (46a80e5): knock (the item in hand goes
// away, FIRE lets go) and covers_crosshair (COVER_GAP), the own body or gun near the crosshair's ray. STEP 2: the player's
// lines of team_arena.gd start_revive (StopForRevive) and set_firing's cancel_revive (one call line in Player.SetFiring).
using UnityEngine;

namespace WolfArena.Game
{
    public sealed partial class Player
    {
        /// <summary>
        /// COVER_GAP: with the own body within this many m of the crosshair's ray, what of him lies on it is left out (_update_fade;
        /// 0.06 more to come back out).
        /// </summary>
        public const float COVER_GAP = 0.06f;

        bool othersThinned;                        // the last picture was one of who watches

        // while he watches: the men near the lens (PlayerCamera.ThinWatched), whole again with the first picture of his own view
        void ThinOthers()
        {
            if (!Rig.OutView && !othersThinned)
                return;
            othersThinned = Rig.OutView;
            var fighters = InPlay;
            for (int i = 0; i < fighters.Count; i++)
            {
                CharacterModel man = fighters[i] != null && fighters[i] != this ? fighters[i].Model : null;
                if (man != null)
                    Rig.ThinWatched(man);
            }
        }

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

        /// <summary>team_arena.gd start_revive's player lines: the item in hand goes away and FIRE lets go (firing = false).</summary>
        protected override void StopForRevive()
        {
            PutAwayItem();
            firing = false;
        }

        /// <summary>
        /// set_firing's team line: FIRE pressed while reviving cancels the revive (arena.cancel_revive(self)) before the
        /// press counts, so a quick tap still shoots once the revive is off.
        /// </summary>
        void FireCancelsRevive(bool on)
        {
            if (!on || Reviving == null)
                return;
            Arena a = ArenaOf();
            if (a != null)
                a.CancelRevive(this);
        }

        /// <summary>
        /// covers_crosshair(gap): true when the own body (any hit zone: head, torso, arms, legs) or the gun in hand comes
        /// within `gap` m of the crosshair's ray between the camera and a little past the body (the head's distance +
        /// 1.2 m): it would hide what the crosshair is on. The hand's segment is the right hand to the muzzle, 0.05 m
        /// thick. What of him lies on it is left out then (PlayerCamera.UpdateFade, Thinning); the Godot game's renderer never
        /// drew its own see-through body. No camera rig (a player made without one): false.
        /// </summary>
        public bool CoversCrosshair(float gap = COVER_GAP)
        {
            if (Rig == null || Rig.Camera == null)
                return false;
            Transform cam = Rig.Camera.transform;
            Vector3 from = cam.position;
            Vector3 to = from + cam.forward * (Vector3.Distance(from, HeadPosition()) + 1.2f);
            if (ZonesNear(from, to, gap))
                return true;
            return SegmentDistance(from, to, BonePosition("hand_r"), MuzzlePosition()) < 0.05f + gap;
        }
    }
}
