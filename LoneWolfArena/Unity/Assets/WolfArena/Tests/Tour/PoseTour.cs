// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_pose (--autotest=pose; with a renderer): the player's
// character from the side, the front and the back, crouched and aiming up, and the bot, each through a camera of the
// run's own (Godot's Camera3D.new(): fov 40, near 0.05, far 4000, every layer), the HUD hidden; the PNGs pose_side,
// pose_front, pose_back, pose_crouch, pose_aim_up, pose_bot. The offsets are Godot's, along the fighter's own axes:
// basis.x is the transform's right, -basis.z its forward (GodotSpace's mirror keeps both), so "- basis.z * z" goes
// forward by z. The stance: TourGaps (TODO(combat) for an instant change); the HUD: TourGaps.HideHud (main's HUD.Visible).
using System;
using System.Collections;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    public static class PoseTour
    {
        /// <summary>The fight is waited for 400 times 0.1 s at most.</summary>
        public const int FIGHT_TRIES = 400;

        /// <summary>The three views of the player: the camera's offset (Godot's: along basis.x, up, along basis.z).</summary>
        static readonly (string name, Vector3 off)[] Views =
        {
            ("pose_side", new Vector3(2.4f, 1.5f, 0f)),
            ("pose_front", new Vector3(0.6f, 1.5f, 2.6f)),
            ("pose_back", new Vector3(0.5f, 1.6f, -2.4f)),
        };

        public static IEnumerator Run(AutoTour at)
        {
            yield return at.GotoArena();
            Arena arena = null;
            yield return at.WaitForFight(FIGHT_TRIES, a => arena = a);
            Player p = arena.Player;
            Bot b = arena.Bot;
            b.Frozen = true;
            // global_position = closest_nav_point(p.global_position + Vector3(0, 0, 8)) (Place: its velocity too); Godot's
            // global axes are the arena's own
            Vector3 ahead = arena.transform.TransformDirection(GodotSpace.ToUnity(new GVec3(0f, 0f, 8f)));
            b.Place(AutoTour.ClosestNavPoint(arena, p.Position + ahead));
            b.AimYaw = Math.PI * 0.0;
            yield return at.Wait(1.0);
            TourGaps.HideHud(arena);
            Camera cam = PoseCamera(arena, p);
            foreach ((string name, Vector3 off) in Views)
            {
                Transform xf = p.transform;
                cam.transform.position = p.Position + xf.right * off.x + Vector3.up * off.y + xf.forward * off.z;
                cam.transform.LookAt(p.Position + Vector3.up * 1.25f, Vector3.up);
                cam.enabled = true;                              // cam.current = true
                yield return at.Wait(0.6);
                yield return at.Shot(name);
            }
            TourGaps.SetStance(p, Stance.Stand, true);
            TourGaps.SetCrouch(p, true);
            yield return at.Wait(0.8);
            cam.transform.position = p.Position + p.transform.right * 2.4f + Vector3.up * 1.2f;
            cam.transform.LookAt(p.Position + Vector3.up * 0.9f, Vector3.up);
            yield return at.Wait(0.4);
            yield return at.Shot("pose_crouch");
            TourGaps.SetCrouch(p, false);
            p.AimPitch = GMath.DegToRad(35);
            yield return at.Wait(0.6);
            cam.transform.position = p.Position + p.transform.right * 2.4f + Vector3.up * 1.4f;
            cam.transform.LookAt(p.Position + Vector3.up * 1.3f, Vector3.up);
            yield return at.Wait(0.4);
            yield return at.Shot("pose_aim_up");
            p.AimPitch = 0.0;
            Transform bx = b.transform;
            cam.transform.position = b.Position + bx.right * 1.6f + bx.forward * 2.6f + Vector3.up * 1.5f;
            cam.transform.LookAt(b.Position + Vector3.up * 1.3f, Vector3.up);
            yield return at.Wait(0.6);
            yield return at.Shot("pose_bot");
            at.Quit(0);
        }

        /// <summary>Camera3D.new() under the arena, fov 40, made the current one: the player's view's own settings (its
        /// sky, its rendering), Camera3D's near and far and cull mask, drawn over the player's camera.</summary>
        static Camera PoseCamera(Arena arena, Player p)
        {
            var go = new GameObject("PoseCamera");
            go.transform.SetParent(arena.transform, false);
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(p.Camera);
            cam.fieldOfView = 40f;                               // (vertical, as Godot's keep height)
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 4000f;
            cam.cullingMask = ~0;
            cam.depth = p.Camera.depth + 1f;
            return cam;
        }
    }
}
