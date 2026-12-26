// Cover before the barrel. The crosshair is where the eye looks, but a shot goes from the muzzle to the place the crosshair is on
// (FighterBase, the room's shots, OnlineArenaView.Pellet): at a crate's edge or a wall's corner the eye sees past what the gun does
// not. The HUD shows a sign where such a shot would end and leaves its crosshair cream (HUD.Info.cs, DrawCrosshair). It is for the
// eye alone: FIRE and the aim's help stay as they are.
using UnityEngine;

namespace WolfArena.Game
{
    public sealed class MuzzleCover
    {
        /// The time between two looks (s). Two in a row must say the same before it counts: at an edge the sign does not flicker.
        public const double EVERY = 0.1;
        /// What lies closer than this to the aimed place belongs to it (m).
        public const float SAME = 0.3f;

        bool seen;
        double wait;

        /// Cover stops a shot of now ...
        public bool Blocked { get; private set; }
        /// ... here (Unity space).
        public Vector3 At { get; private set; }

        public void Clear()
        {
            Blocked = seen = false;
            wait = 0.0;
        }

        /// A frame of `delta` s with the gun ready to fire: the crosshair's line from level with the eyes, the muzzle, how far the gun
        /// reaches, and how far along the line the man is whom the shot is for (infinity: nobody). While the gun is blocked the place
        /// is measured in every frame, so that the sign stays on the edge while the view turns.
        public void Tick(double delta, Vector3 eye, Vector3 along, Vector3 muzzle, float reach, float man)
        {
            wait -= delta;
            if (wait > 0.0 && !Blocked)
                return;
            bool now = Stops(eye, along, muzzle, reach, man, out Vector3 at);
            if (now)
                At = at;
            if (wait > 0.0)
                return;
            wait = EVERY;
            if (now == seen)
                Blocked = now;
            seen = now;
        }

        static bool Stops(Vector3 eye, Vector3 along, Vector3 muzzle, float reach, float man, out Vector3 at)
        {
            at = default;
            bool map = Physics.Raycast(eye, along, out RaycastHit aimed, Mathf.Clamp(man, 0.01f, reach), Layers.CamMask, QueryTriggerInteraction.Ignore);
            if (!map && man > reach)
                return false;                       // (nothing there to hit)
            Vector3 way = (map ? aimed.point : eye + along * man) - muzzle;
            float far = way.magnitude;
            if (far <= SAME || !Physics.Raycast(muzzle, way / far, out RaycastHit cover, far - SAME, Layers.CamMask, QueryTriggerInteraction.Ignore)
                || (map && cover.collider == aimed.collider))
                return false;
            at = cover.point;
            return true;
        }
    }
}
