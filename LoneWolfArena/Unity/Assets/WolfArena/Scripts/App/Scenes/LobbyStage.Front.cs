// The player's man in the lobby is seen from the front and whole (not in Godot): when WARDROBE closes he turns to the front again,
// however he was turned there, and while he raises an arm the camera stands a little further back and higher, so that no hand is cut
// off by the picture's upper edge. Allocates nothing.
// Tests: Tests/App/LobbyStageFrontTests.cs.
using System;
using UnityEngine;
using WolfArena.Game;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>He turns to the front over this long (s).</summary>
        public const double FRONT_S = 0.6;

        double frontT = FRONT_S;        // how long he has been turning there (s); FRONT_S: he is not
        float frontFrom, frontBy, frontAt;

        /// <summary>From the way he stands now to the front (MODEL_YAW), the shorter way round; a finger that turns him meanwhile has
        /// its way.</summary>
        public void TurnToFront()
        {
            frontBy = Mathf.Repeat(MODEL_YAW - HeroYaw + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
            frontFrom = frontAt = HeroYaw;
            frontT = Mathf.Abs(frontBy) < 0.01f ? FRONT_S : 0.0;
        }

        void StepFront(double delta)
        {
            if (frontT >= FRONT_S)
                return;
            if (HeroYaw != frontAt)
            {
                frontT = FRONT_S;               // (somebody else has turned him since the last frame)
                return;
            }
            frontT = Math.Min(frontT + delta, FRONT_S);
            double k = frontT / FRONT_S;
            frontAt = k < 1.0 ? frontFrom + frontBy * (float)(k * k * (3.0 - 2.0 * k)) : MODEL_YAW;     // (soft at both ends)
            TurnHero(frontAt);
        }

        /// <summary>From a wrist to the finger tips, and what stays free over them (m).</summary>
        public const float HAND = 0.19f, OVER_HAND = 0.05f;

        /// <summary>For an arm straight up the camera stands so much of its distance further back and so much higher (m): the finger tips
        /// are in the picture then, and his feet stay where they were in it.</summary>
        public const float ROOM_BACK = 0.13f, ROOM_UP = 0.1f;

        /// <summary>It goes back this quickly and comes home this slowly (time constants, s), when no arm has asked for the room for this
        /// long (s): it does not rock with a dance.</summary>
        public const float ROOM_IN_S = 0.12f, ROOM_OUT_S = 0.5f, ROOM_WAITS_S = 1.2f;

        static readonly string[] HANDS = { "hand_l", "hand_r" };
        float roomAsked, roomFor;       // what the highest arm of the last ROOM_WAITS_S asks for (0..1), and how long that still counts

        /// <summary>How much of the way back the camera has gone (0: at rest, 1: there).</summary>
        public float Room { get; private set; }

        /// <summary>The camera stands where its view has it, or is sent on a way from where it is: it asks anew.</summary>
        void ForgetTheRoom() => Room = roomAsked = roomFor = 0f;

        /// <summary>How high the picture reaches where he stands (m), seen from `pos` looking at `look`.</summary>
        public static float TopOfView(Vector3 pos, Vector3 look)
        {
            float x = look.x - pos.x, z = look.z - pos.z;
            float away = Mathf.Sqrt(x * x + z * z);
            return pos.y + away * Mathf.Tan(Mathf.Atan2(look.y - pos.y, away) + 0.5f * CAM_FOV * Mathf.Deg2Rad);
        }

        // how high the wrist is in the picture (m). An emote moves his arms after BonePosition's pose (CharacterModel.Emote.cs): the bone
        // itself stands where it is drawn
        float HandUp(int side)
        {
            Transform hand = Hero is CharacterModel man ? man.Bone(HANDS[side]) : null;
            return hand != null ? hand.position.y : Hero.BonePosition(HANDS[side]).y;
        }

        // the camera at rest (StepCamera), but not in WARDROBE, whose view has the room
        void StepRoom(double delta)
        {
            if (CameraOnWardrobe || Camera == null || Hero == null)
                return;
            float high = Mathf.Max(HandUp(0), HandUp(1)) + HAND + OVER_HAND;
            Vector3 up = new Vector3(0f, ROOM_UP, 0f);
            Vector3 back = camToLook + (camToPos - camToLook) * (1f + ROOM_BACK) + up;
            float top = TopOfView(camToPos, camToLook);
            float asks = Mathf.Clamp01((high - top) / (TopOfView(back, camToLook + up) - top));
            if (asks >= roomAsked)
            {
                roomAsked = asks;
                roomFor = ROOM_WAITS_S;
            }
            else if ((roomFor -= (float)delta) <= 0f)
            {
                roomAsked = asks;
            }
            if (Room == roomAsked)
                return;
            Room = Mathf.Lerp(roomAsked, Room, Mathf.Exp(-(float)delta / (roomAsked > Room ? ROOM_IN_S : ROOM_OUT_S)));
            if (Mathf.Abs(Room - roomAsked) < 0.002f)
                Room = roomAsked;
            Camera.transform.position = Vector3.Lerp(camToPos, back, Room);         // (the same angle all the way)
        }
    }
}
