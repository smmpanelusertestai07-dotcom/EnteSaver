// The qa lane (STEP 1): what the harness's helpers (scripts/autotest.gd _aim_at, _aim_height, _crosshair_hits,
// touch and drag; pin f469903) need from parts of the game that other lanes bring and that are not in this lane's
// base yet. Each is named after its Godot counterpart and marked with the lane that brings it: the integration pass
// puts the lane's member in its place (and deletes the stub).
using System;
using UnityEngine;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public static class TourGaps
    {
        /// <summary>Player.recoil_yaw (degrees): the camera's recoil offset across. TODO(combat): the combat lane's
        /// Player recoil; 0 until it is in (no gun fires in this base, so there is no recoil).</summary>
        public static double RecoilYaw(Player p) => 0.0;

        /// <summary>Player.recoil_pitch (degrees): the gun's climb. TODO(combat): as RecoilYaw.</summary>
        public static double RecoilPitch(Player p) => 0.0;

        /// <summary>Player.forget_aim_hold(). TODO(combat): p.ForgetAimHold() (it throws NotSupportedException in this
        /// base, unity/arena STEP 2c); until aim assist is in there is no hold to forget.</summary>
        public static void ForgetAimHold(Player p)
        {
        }

        /// <summary>Fighter.eye_position(). TODO(combat): the combat lane's fighter.</summary>
        public static Vector3 EyePosition(Player p) => throw Missing("combat", "Fighter.eye_position()");

        /// <summary>Fighter.chest_position(). TODO(combat): the combat lane's fighter.</summary>
        public static Vector3 ChestPosition(IFighterView b) => throw Missing("combat", "Fighter.chest_position()");

        /// <summary>Fighter.head_position(). TODO(combat): the combat lane's fighter.</summary>
        public static Vector3 HeadPosition(IFighterView b) => throw Missing("combat", "Fighter.head_position()");

        /// <summary>Player._aim_angles_for(point): (yaw, pitch) in Godot radians that aim the camera at `point` (Unity
        /// space). TODO(combat): the combat lane's Player.</summary>
        public static Vector2 AimAnglesFor(Player p, Vector3 point) => throw Missing("combat", "Player._aim_angles_for()");

        /// <summary>p.trace(from, dir, dist) and whether its collider is a hit zone of `b` (an Area3D whose meta
        /// "fighter" is b): Player._try_fire's trace. TODO(combat): the combat lane's trace and hit zones.</summary>
        public static bool TraceHitsFighter(Player p, Vector3 from, Vector3 dir, float dist, IFighterView b) =>
            throw Missing("combat", "Player.trace() and the fighters' hit zones");

        /// <summary>
        /// The HUD's touch router (hud.gd _input takes the touches touch() and drag() make). TODO(hud2): the hud2 lane's
        /// HUD reads its fingers through a TouchRouter: hand back its router (AutoTour gives it scripted fingers). Null
        /// until then: the arena of this base drives the player with its TempTouchDriver, which reads
        /// UnityEngine.Input itself and cannot be given fingers.
        /// </summary>
        public static TouchRouter HudTouchRouter() => null;

        static NotSupportedException Missing(string lane, string what) =>
            new NotSupportedException("WolfArena: " + what + " comes with the " + lane + " lane (TODO(" + lane
                + ") in Tests/Tour/TourGaps.cs)");
    }
}
