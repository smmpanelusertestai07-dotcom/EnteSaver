// Wardrobe lane: lobby.gd on main (63d87e2), WARDROBE's camera: CAM_WARD_DIST / CAM_WARD_Y / CAM_WARD_LOOK_Y, _cam_x,
// _ward_view, _main_view (the hero alone; the line-up's frame is the lineup lane's), _move_camera, _process's camera
// tween and _on_viewport_resized. LobbyEntry runs the tween and follows the screen's size each frame from the lobby's
// start. STEP 2, _dress_stage (the aura of an outfit with one and the stage's colours with it), is LobbyStage.Dress.cs's.
// [sp-lineup] What lobby.gd holds back while WARDROBE is open (Wardrobe.IsOpenOn(lobby)): group_view hidden, the line-up
// held off (LobbyAura.SetLineup follows _lineup_on) and no re-frame of the camera on a group change: the 2D lobby asks
// the stage for each (UI/Screens/Lobby/Lobby.Lineup.cs: StepLineup, SyncLineup, FrameMainView); _main_view frames the
// row while members stand beside the hero (MainView's `group`).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>lobby.gd CAM_WARD_DIST, CAM_WARD_Y, CAM_WARD_LOOK_Y: the wardrobe's view, a little further back and
        /// higher than the main one, the hero at WARD_X of the screen's width.</summary>
        public const float CAM_WARD_DIST = 3.75f;
        public const float CAM_WARD_Y = 1f;
        public const float CAM_WARD_LOOK_Y = 1.13f;

        /// <summary>_move_camera: "Moves the camera to a view (the wardrobe's or the main one) over the next 0.45 s"
        /// (easing out: 1 - (1 - t)^3).</summary>
        public const double CAM_MOVE_S = 0.45;

        /// <summary>Not in Godot: how much further back than its view the camera starts when a page that hid the stage has closed
        /// (ComeHome), as a share of its distance.</summary>
        public const float CAM_HOME = 0.05f;

        // _cam_t, _cam_from_pos, _cam_from_look, _cam_to_pos, _cam_to_look (Unity's space): at rest on the main view
        double camT = 1.0;
        Vector3 camFromPos = GodotSpace.ToUnity(new GVec3(0f, CAM_Y, CAM_DIST));
        Vector3 camFromLook = GodotSpace.ToUnity(new GVec3(0f, CAM_LOOK_Y, 0f));
        Vector3 camToPos = GodotSpace.ToUnity(new GVec3(0f, CAM_Y, CAM_DIST));
        Vector3 camToLook = GodotSpace.ToUnity(new GVec3(0f, CAM_LOOK_Y, 0f));

        /// <summary>Whether the camera's way leads to the wardrobe's view (lobby.wardrobe open: _on_viewport_resized's
        /// choice), else to the main view.</summary>
        public bool CameraOnWardrobe { get; private set; }

        /// <summary>Whether the camera is on its way (_cam_t &lt; 1).</summary>
        public bool CameraMoving => camT < 1.0;

        /// <summary>_cam_t: how far along its way the camera is (1: there).</summary>
        public double CameraT => camT;

        /// <summary>Where the camera's way ends (_cam_to_pos, _cam_to_look), in Unity's space.</summary>
        public Vector3 CameraToPos => camToPos;
        public Vector3 CameraToLook => camToLook;

        /// <summary>_cam_x: "Camera x that puts the character (at x = 0) at `frac` of the screen width on this aspect
        /// (the camera keeps its vertical field of view, so wider screens see more to the sides)."</summary>
        public static double CamX(double frac, double dist, double aspect) =>
            -(frac - 0.5) * 2.0 * Math.Tan(CAM_FOV * 0.5 * Math.PI / 180.0) * aspect * dist;

        /// <summary>_main_view: "the hero alone (CAM_*), or the line-up's frame (CAM_GROUP_*: further back, a little
        /// higher, looking a little down, so the whole row and its plates stand clear of the bars)" while members stand
        /// beside him (`group`: LineupRules.GroupView). Alone: (x, CAM_Y, CAM_DIST) looking at (x, CAM_LOOK_Y, 0), x =
        /// _cam_x(HERO_X) (0: the hero in the middle), in Godot's space.</summary>
        public static (GVec3 pos, GVec3 look) MainView(double aspect, bool group = false)
        {
            if (group)
                return LineupRules.GroupView(aspect, CAM_FOV);
            float x = (float)CamX(Lobby.HERO_X, CAM_DIST, aspect);
            return (new GVec3(x, CAM_Y, CAM_DIST), new GVec3(x, CAM_LOOK_Y, 0f));
        }

        /// <summary>_ward_view: (x, CAM_WARD_Y, CAM_WARD_DIST) looking at (x, CAM_WARD_LOOK_Y, 0), x = _cam_x(WARD_X,
        /// CAM_WARD_DIST), in Godot's space.</summary>
        public static (GVec3 pos, GVec3 look) WardView(double aspect, float listEnd = WardrobeRules.COL_RIGHT)
        {
            float x = (float)CamX(WardrobeRules.WardX(aspect, listEnd), CAM_WARD_DIST, aspect);
            return (new GVec3(x, CAM_WARD_Y, CAM_WARD_DIST), new GVec3(x, CAM_WARD_LOOK_Y, 0f));
        }

        /// <summary>The screen's aspect (get_viewport().get_visible_rect().size: x / max(y, 1)): the camera's, else the
        /// screen's.</summary>
        public double Aspect()
        {
            if (Camera != null && Camera.aspect > 0f)
                return Camera.aspect;
            return Screen.width / (double)Mathf.Max(Screen.height, 1);
        }

        float listEnd = WardrobeRules.COL_RIGHT;

        /// <summary>The vault's list ends there from now on (units); an open vault's camera goes along.</summary>
        public void Beside(float end)
        {
            if (listEnd == end)
                return;
            listEnd = end;
            if (CameraOnWardrobe)
                MoveCamera(true);
        }

        /// <summary>_move_camera(_ward_view()) when `wardrobe`, else _move_camera(_main_view()): "start from where the
        /// camera looks now (also mid-transition)", then over CAM_MOVE_S to the view (StepCamera).</summary>
        public void MoveCamera(bool wardrobe)
        {
            CameraOnWardrobe = wardrobe;
            var (pos, look) = wardrobe ? WardView(Aspect(), listEnd) : MainView(Aspect(), MemberCount > 0);
            if (Camera != null)
            {
                var t = Camera.transform;
                camFromPos = t.position;
                camFromLook = t.position + t.forward * Vector3.Distance(t.position, camToLook);
            }
            camToPos = GodotSpace.ToUnity(pos);
            camToLook = GodotSpace.ToUnity(look);
            camT = 0.0;
            ForgetTheRoom();
        }

        /// <summary>_process's camera: `delta` seconds further along the way (k = 1 - (1 - t)^3), the camera between its
        /// start and the view, looking between where it looked and the view's point. There it makes room for an arm he raises
        /// (LobbyStage.Front.cs). Allocates nothing.</summary>
        public void StepCamera(double delta)
        {
            StepHall(delta);
            if (camT >= 1.0)
            {
                StepRoom(delta);
                return;
            }
            camT = Math.Min(1.0, camT + delta / CAM_MOVE_S);
            if (Camera == null)
                return;
            float k = (float)(1.0 - Math.Pow(1.0 - camT, 3.0));
            var t = Camera.transform;
            t.position = Vector3.Lerp(camFromPos, camToPos, k);
            t.LookAt(Vector3.Lerp(camFromLook, camToLook, k));
        }

        /// <summary>Not in Godot: the stage is seen again after a page that filled the screen: the camera starts CAM_HOME further back
        /// and settles on its view over CAM_MOVE_S, quick first (StepCamera). One that is on its way goes on as it was.</summary>
        public void ComeHome()
        {
            if (camT < 1.0 || Camera == null)
                return;
            camFromLook = camToLook;
            camFromPos = camToLook + (camToPos - camToLook) * (1f + CAM_HOME);
            camT = 0.0;
            ForgetTheRoom();
            Camera.transform.position = camFromPos;
        }

        /// <summary>_on_viewport_resized: the view the camera is on (or on its way to) for the screen's new aspect; a
        /// camera at rest goes there at once.</summary>
        public void FollowViewport()
        {
            var (pos, look) = CameraOnWardrobe ? WardrobeView() : MainView(Aspect(), MemberCount > 0);
            camToPos = GodotSpace.ToUnity(pos);
            camToLook = GodotSpace.ToUnity(look);
            if (camT >= 1.0 && Camera != null)
            {
                Camera.transform.position = camToPos;
                Camera.transform.LookAt(camToLook);
                ForgetTheRoom();
            }
        }
    }
}
