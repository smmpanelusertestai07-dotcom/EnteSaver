// The yard's door (Unity's own: the Godot game cuts from its lobby to the match card): when a match begins, the long container
// behind the hero opens. Its side rolls up in DOOR_S, warm light comes out of it over the wet ground and falls on his back (his two
// rim lights grow with it); then the match card (LobbyEntry.TheDoor). It is hidden until then: four draws while it opens, none in
// the lobby.
using UnityEngine;
using WolfArena.Game.World;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>How long the door takes to go up (s).</summary>
        public const float DOOR_S = 0.7f;

        /// <summary>The opening in the long container's side: the middle of its foot (Godot's space, just before the emblem) and its
        /// size.</summary>
        public static readonly Vector3 DOOR_AT = new Vector3(2f, 0.16f, -31.7f);
        public static readonly Vector2 DOOR_SIZE = new Vector2(11.4f, 2.3f);

        /// <summary>The light in it: how strong, and its colours from the lamp in its middle out to its corners.</summary>
        public const float DOOR_LIGHT = 1.05f;
        static readonly float[] DOOR_OFFSETS = { 0f, 0.4f, 0.9f, 1.3f };
        static readonly Color[] DOOR_COLORS =
        {
            new Color(1f, 0.9f, 0.66f), new Color(1f, 0.72f, 0.38f), new Color(0.74f, 0.42f, 0.17f), new Color(0.42f, 0.22f, 0.09f),
        };

        /// <summary>The light round it in the wet air (its size), and what the wet ground gives back of it on the way to the camera (its
        /// width and length).</summary>
        public static readonly Vector2 DOOR_GLOW = new Vector2(22f, 9f), DOOR_STREAK = new Vector2(10f, 44f);
        public static readonly Color DOOR_GLOW_COLOR = new Color(1f, 0.76f, 0.46f, 0.4f), DOOR_STREAK_COLOR = new Color(1f, 0.74f, 0.44f, 0.75f);

        /// <summary>His rim lights with the door up, as a share of what they are.</summary>
        public const float DOOR_RIMS = 3f;

        /// <summary>The door's parts (hidden while it is down).</summary>
        public GameObject Door { get; private set; }

        /// <summary>How far the door is up, 0 to 1.</summary>
        public float DoorUp { get; private set; }

        Transform doorLight, doorEdge;
        Material doorGlow, doorStreak;
        float rimCool, rimWarm;             // the rim lights as they were when it began to open

        void BuildDoor()
        {
            Door = new GameObject("Door");
            Door.transform.SetParent(Root.transform, false);
            doorLight = Part("DoorLight", Door.transform, Quad("DoorLight", DOOR_SIZE, false),
                Unshaded("DoorLight", new Color(DOOR_LIGHT, DOOR_LIGHT, DOOR_LIGHT), false, Gradient("DoorLight", 64, 16, true, DOOR_OFFSETS, DOOR_COLORS)),
                Vector3.zero, Vector3.one).transform;
            doorEdge = Box("DoorEdge", Door.transform, Std("DoorEdge", DARK, 0.6f, 0.2f), DOOR_AT, new Vector3(DOOR_SIZE.x + 0.1f, 0.14f, 0.1f)).transform;
            Texture2D glow = Tex("glow");
            if (glow != null)
            {
                doorGlow = Unshaded("DoorGlow", Color.clear, true, glow);
                Part("DoorGlow", Door.transform, Quad("DoorGlow", DOOR_GLOW, false), doorGlow, GodotVec.ToUnity(DOOR_AT + new Vector3(0f, DOOR_SIZE.y * 0.5f, 0.3f)), Vector3.one);
                doorStreak = Unshaded("DoorStreak", Color.clear, true, glow);
                Vector3 foot = GodotVec.ToUnity(new Vector3(DOOR_AT.x, 0f, DOOR_AT.z)), way = (GodotVec.ToUnity(new Vector3(0f, 0f, CAM_DIST)) - foot).normalized;
                Part("DoorStreak", Door.transform, Quad("DoorStreak", DOOR_STREAK, true), doorStreak, foot + way * (DOOR_STREAK.y * 0.46f) + new Vector3(0f, 0.02f, 0f), Vector3.one)
                    .transform.localRotation = Quaternion.LookRotation(way);
            }
            Door.SetActive(false);
        }

        /// <summary>The door `t` of its way up, 0 (down: nothing of it is seen) to 1, soft at both ends. Allocates nothing.</summary>
        public void RollDoor(float t)
        {
            if (Door == null || Lights == null)
                return;
            float up = Mathf.SmoothStep(0f, 1f, t);
            if (up == DoorUp)
                return;
            if (DoorUp == 0f)
            {
                Door.SetActive(true);
                (rimCool, rimWarm) = (Lights[1].intensity, Lights[2].intensity);
            }
            DoorUp = up;
            Vector3 foot = GodotVec.ToUnity(DOOR_AT);
            float h = DOOR_SIZE.y * up;
            doorLight.localScale = new Vector3(1f, up, 1f);
            doorLight.localPosition = foot + new Vector3(0f, h * 0.5f, 0f);
            doorEdge.localPosition = foot + new Vector3(0f, h, 0f);
            if (doorGlow != null)
            {
                Color air = DOOR_GLOW_COLOR, ground = DOOR_STREAK_COLOR;
                air.a *= up;
                ground.a *= up;
                doorGlow.SetColor(BaseColorId, air);
                doorStreak.SetColor(BaseColorId, ground);
            }
            float rims = Mathf.Lerp(1f, DOOR_RIMS, up);
            (Lights[1].intensity, Lights[2].intensity) = (rimCool * rims, rimWarm * rims);
            if (up == 0f)
                Door.SetActive(false);
        }
    }
}
