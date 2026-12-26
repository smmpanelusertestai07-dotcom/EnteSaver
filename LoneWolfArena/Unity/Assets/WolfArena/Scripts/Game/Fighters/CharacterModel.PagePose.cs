// People lane: how this game's own people stand on a page: in the lobby, in a group, in the WARDROBE and on the result page
// (a model set up without a gun, as those pages do). The skeleton is one man's for everybody and stays so, because the hit
// zones are made for it: with the arms hanging down, a woman or a slim man on it has the shoulders of a big man, wide and
// square; the first looks, made of the pieces of character.glb, have them too. So here, after the clip has posed the
// bones and the body's fit has run, the joint of each shoulder goes LookInfo.ShouldersIn in and a little down (the collar
// bone turns, the upper arm keeps its turn), and the elbow bends so that the hand ends where the clip has it, a finger's
// breadth nearer to the body: a hand on the hip stays on the hip.
// In a match nothing of this runs: a model set up with a gun keeps the clips' pose, with the gun up, lying or cheering. The
// clips write every bone's place and turn afresh each frame, so the step never adds up. A few bones' math a frame, nothing
// allocated. The Godot game has no such step (Tools/ported_from/people.txt).
// Tests: Tests/Game/Fighters/PagePoseTests.cs.
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        // for each metre a shoulder goes in: how far it goes down, and its hand in and down
        const float SHOULDER_DOWN = 0.38f, HAND_IN = 0.24f, HAND_DOWN = 0.36f;

        bool onPage;                        // set up without a gun: a page's model
        readonly Transform[] armL = new Transform[4], armR = new Transform[4];

        /// <summary>How far each shoulder goes in now (m): the look's own number on a page, 0 in a match.</summary>
        public float ShouldersIn { get; private set; }

        // ApplyBundle(): the look worn has a number of its own, and only on a page
        void SetupPagePose()
        {
            ShouldersIn = onPage && ArmOf("_l", armL) && ArmOf("_r", armR) ? Looks.Of(Bundle).ShouldersIn : 0f;
        }

        bool ArmOf(string side, Transform[] arm)
        {
            arm[0] = Bone("clavicle" + side);
            arm[1] = Bone("upperarm" + side);
            arm[2] = Bone("lowerarm" + side);
            arm[3] = Bone("hand" + side);
            return arm[0] != null && arm[1] != null && arm[2] != null && arm[3] != null;
        }

        // UpdateSkeleton(), ShouldersIn over 0: both arms, each away from the other's shoulder
        void PagePose()
        {
            Vector3 up = rootScene.up;
            Vector3 left = armL[1].position - armR[1].position;
            left -= up * Vector3.Dot(left, up);
            if (left.sqrMagnitude < 1e-8f)
                return;
            left.Normalize();
            ShoulderIn(armL, left, up);
            ShoulderIn(armR, -left, up);
        }

        void ShoulderIn(Transform[] arm, Vector3 outward, Vector3 up)
        {
            Vector3 collar = arm[0].position, shoulder = arm[1].position, hand = arm[3].position;
            Quaternion turn = arm[1].rotation;
            Vector3 to = shoulder - outward * ShouldersIn - up * (ShouldersIn * SHOULDER_DOWN);
            arm[0].rotation = Quaternion.FromToRotation(shoulder - collar, to - collar) * arm[0].rotation;
            arm[1].SetPositionAndRotation(to, turn);
            Reach(arm[1], arm[2], arm[3], hand - outward * (ShouldersIn * HAND_IN) - up * (ShouldersIn * HAND_DOWN) - arm[3].position);
        }
    }
}
