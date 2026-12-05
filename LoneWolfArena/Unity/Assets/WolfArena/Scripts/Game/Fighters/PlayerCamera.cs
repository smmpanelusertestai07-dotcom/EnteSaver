using UnityEngine;

namespace WolfArena.Game
{
    /// <summary>
    /// The player's over-the-shoulder camera: scripts/player.gd's _build_camera and the camera lines of _process at the
    /// pin 19eeff1. The rig stands at the body's drawn position, _cam_y up (the eye height + 0.02: CAM_HEIGHT standing),
    /// turns by the aim's yaw, then by its pitch (clamped to PITCH_MIN..PITCH_MAX); the spring arm starts CAM_SHOULDER
    /// right of the head and CAM_RAISE up in the view's own axes, "so the crosshair's ray passes clear of the own body
    /// and the head sits below and left of the crosshair, never on it", and the camera hangs CAM_DIST behind that
    /// (x 0.9 prone), with FOV_HIP (Godot's fov is vertical, as Unity's). Yaw and pitch are Godot radians; the places
    /// are Unity space. Not yet (unity/arena STEP 1e): the pull-in on walls (CAM_RADIUS, CAM_MASK, the spring arm's
    /// sweep), ADS, the scope, recoil, shake, free look and the spectator's view.
    /// </summary>
    public sealed class PlayerCamera
    {
        public const float CAM_HEIGHT = 1.62f;
        public const float CAM_SHOULDER = 0.55f;
        public const float CAM_RAISE = 0.2f;
        public const float CAM_DIST = 3.25f;
        public const float FOV_HIP = 68f;
        public const float PITCH_MIN = -70f;       // degrees
        public const float PITCH_MAX = 62f;
        public const float NEAR = 0.06f;           // _build_camera: camera.near, camera.far
        public const float FAR = 600f;

        float camY = CAM_HEIGHT;                   // _cam_y
        float springLength = CAM_DIST;             // spring.spring_length

        public PlayerCamera(Camera camera)
        {
            Camera = camera;
            camera.fieldOfView = FOV_HIP;
            camera.nearClipPlane = NEAR;
            camera.farClipPlane = FAR;
        }

        public Camera Camera { get; }

        /// <summary>The rig's height over the feet now (_cam_y).</summary>
        public float CamY => camY;

        /// <summary>The spring arm's length now (spring.spring_length).</summary>
        public float SpringLength => springLength;

        /// <summary>The spring arm's length the camera eases to: CAM_DIST, 0.9 of it prone.</summary>
        public static float SpringFor(bool prone) => prone ? CAM_DIST * 0.9f : CAM_DIST;

        /// <summary>The view's turn: the aim yaw about +Y, then the pitch clamped to PITCH_MIN..PITCH_MAX.</summary>
        public static Quaternion ViewRotation(float aimYaw, float aimPitch)
        {
            float pitch = Mathf.Clamp(aimPitch, PITCH_MIN * Mathf.Deg2Rad, PITCH_MAX * Mathf.Deg2Rad);
            return Quaternion.Euler(GodotSpace.PitchToUnityDeg(pitch), GodotSpace.YawToUnityDeg(aimYaw), 0f);
        }

        /// <summary>
        /// Where the camera stands for the rig at `head` (Unity space) turned by `view`, with the spring arm this long:
        /// the spring's start (CAM_SHOULDER, CAM_RAISE) and its length behind it (Godot's +Z is Unity's -Z).
        /// </summary>
        public static Vector3 CameraPosition(Vector3 head, Quaternion view, float spring)
        {
            return head + view * new Vector3(CAM_SHOULDER, CAM_RAISE, -spring);
        }

        /// <summary>
        /// One frame of player.gd's _process for the camera: _cam_y and the spring's length ease toward their targets
        /// (1 - exp(-10 delta) and 1 - exp(-12 delta)), then the camera takes its place behind the rig at the drawn feet.
        /// `camYTarget` is the fighter's eye height + 0.02; delta 0 places it without easing.
        /// </summary>
        public void Follow(Vector3 drawnFeet, float camYTarget, float aimYaw, float aimPitch, bool prone, float delta)
        {
            camY = Mathf.LerpUnclamped(camY, camYTarget, 1f - Mathf.Exp(-10f * delta));
            springLength = Mathf.LerpUnclamped(springLength, SpringFor(prone), 1f - Mathf.Exp(-12f * delta));
            var view = ViewRotation(aimYaw, aimPitch);
            Camera.transform.SetPositionAndRotation(CameraPosition(drawnFeet + Vector3.up * camY, view, springLength), view);
        }
    }
}
