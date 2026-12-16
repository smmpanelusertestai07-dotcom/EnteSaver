// duelnet lane (STEP 2): scripts/player.gd's net part on main (50e2852; the file's last commit 0e16f73): the line
// _try_fire hands the arena (arena.net_shot(start, fwd)) after a shot of the player, for the 1 vs 1 against another
// phone (Arena.Net.cs sends it on the player's Fired).
using UnityEngine;

namespace WolfArena.Game
{
    public sealed partial class Player
    {
        /// <summary>
        /// _try_fire's (start, fwd) for arena.net_shot, worked out again as the shot's Fired comes (inside perform_shot,
        /// before the climb): the crosshair's line (_shot_ray) from level with the eyes, into the torso of the fighter the
        /// crosshair is red on (_magnet_dir), a bullet's to the head when a drag headshot is armed (_drag_head_dir). Unity
        /// space. A drag armed only for the press's first shot (_press_drag, cleared before the shot) is not seen here:
        /// that shot goes out along the magnet's line, and the other phone draws its tracer from it (no damage rides on
        /// it). TODO(combat): a hook in TryFire handing its own (start, fwd) would replace this.
        /// </summary>
        public void NetShotLine(out Vector3 start, out Vector3 fwd)
        {
            ShotRay(out start, out Vector3 line);
            fwd = MagnetDir(start, line);
            Vector3 head = DragHeadDir(start);
            if (head != Vector3.zero && Weapon().Def.Pellets <= 1)
                fwd = head;
        }
    }
}
