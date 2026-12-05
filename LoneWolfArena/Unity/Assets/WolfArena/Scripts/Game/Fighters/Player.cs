using UnityEngine;
using UnityEngine.Rendering;

namespace WolfArena.Game
{
    /// <summary>
    /// The local player: scripts/player.gd (a Fighter, fighter.gd) at the pin 19eeff1. unity/arena STEP 1b: the body
    /// stands where reset_for_round puts it and faces the aim (_process: rotation.y = aim_yaw), drawn as a capsule of
    /// the standing body's size until the hero lane's character model, and the over-the-shoulder camera follows it
    /// (PlayerCamera). Movement, stances and the touch driver come in STEP 1c (FighterMotion), the rest of player.gd's
    /// API (IPlayerControls) with STEP 2.
    /// </summary>
    public sealed class Player : MonoBehaviour
    {
        // fighter.gd's standing body (its CapsuleShape3D): CATCH-UP guns (the guns lane keeps these numbers)
        public const float BODY_RADIUS = 0.36f;    // CATCH-UP guns: _capsule.radius standing
        public const float STAND_HEIGHT = 1.8f;    // CATCH-UP guns

        // The capsule's colour until the character model: map_builder.gd's DEEP_BLUE.
        static readonly Color BodyColor = new Color32(0x2c, 0x5a, 0xa6, 0xff);

        /// <summary>aim_yaw: where the body looks, Godot radians about +Y (0 faces Godot's -Z).</summary>
        public float AimYaw;

        /// <summary>aim_pitch: Godot radians, up positive (the camera clamps it to PITCH_MIN..PITCH_MAX).</summary>
        public float AimPitch;

        /// <summary>The camera rig (player.gd's rig, spring arm and camera).</summary>
        public PlayerCamera Rig { get; private set; }

        /// <summary>The drawn body (the capsule).</summary>
        public Transform Body { get; private set; }

        /// <summary>
        /// A player under `parent` (arena.gd _spawn_fighters: Player.new(), named "Player") with `camera` as its view.
        /// </summary>
        public static Player Create(Transform parent, Camera camera)
        {
            var go = new GameObject("Player") { layer = Layers.Body };
            go.transform.SetParent(parent, false);
            var player = go.AddComponent<Player>();
            player.Body = AddCapsule(go.transform);
            player.Rig = new PlayerCamera(camera);
            return player;
        }

        /// <summary>
        /// fighter.gd / player.gd reset_for_round, as far as STEP 1b goes: the body at `pos` (Unity space) facing `yaw`
        /// (Godot radians), the aim level, and the camera at once behind it.
        /// </summary>
        public void ResetForRound(Vector3 pos, float yaw)
        {
            transform.position = pos;
            AimYaw = yaw;
            AimPitch = 0f;
            FaceAim();
            Rig.Follow(transform.position, PlayerCamera.CAM_HEIGHT, AimYaw, AimPitch, false, 0f);
        }

        void LateUpdate()
        {
            FaceAim();
            Rig.Follow(transform.position, PlayerCamera.CAM_HEIGHT, AimYaw, AimPitch, false, Time.deltaTime);
        }

        void FaceAim()
        {
            transform.rotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(AimYaw), 0f);
        }

        // The standing capsule: the built-in capsule (1 m wide, 2 m tall) scaled to BODY_RADIUS and STAND_HEIGHT, its
        // centre at half the height (fighter.gd: _collider.position.y = STAND_HEIGHT * 0.5); it casts the sun's shadow.
        static Transform AddCapsule(Transform parent)
        {
            var go = new GameObject("Body", typeof(MeshFilter), typeof(MeshRenderer)) { layer = Layers.Actors };
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = new Vector3(0f, STAND_HEIGHT * 0.5f, 0f);
            t.localScale = new Vector3(BODY_RADIUS * 2f, STAND_HEIGHT * 0.5f, BODY_RADIUS * 2f);
            go.GetComponent<MeshFilter>().sharedMesh = Greybox.PrimitiveMesh(PrimitiveType.Capsule);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Greybox.NewMaterial("Greybox player", BodyColor, true);
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return t;
        }
    }
}
