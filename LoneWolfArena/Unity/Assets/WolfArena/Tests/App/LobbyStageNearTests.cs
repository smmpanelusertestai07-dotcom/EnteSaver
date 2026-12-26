// The place near him in the lobby (App/Scenes/LobbyStage.Near.cs): the open container with its lamp on and the goods. What it may
// cost (draws, triangles, no lamp of the engine's), that its light is where a lamp's is, that it leaves him, the two empty places and
// the corner of ADD free, and when it is away.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class LobbyStageNearTests
    {
        Func<Transform, ICharacterModel> heroWas;
        Func<Transform, string, ICharacterModel> memberWas;
        Material skyWas;
        GameObject parent;
        Camera camera;
        LobbyStage stage;

        [SetUp]
        public void SetUp()
        {
            heroWas = LobbyStage.NewHero;
            memberWas = LobbyStage.NewMember;
            skyWas = RenderSettings.skybox;
            LobbyStage.NewHero = null;
            LobbyStage.NewMember = null;
            parent = new GameObject("LobbyStageNearTests");
            camera = new GameObject("NearCamera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(parent.transform, false);
            camera.aspect = 2142f / 960f;
            stage = LobbyStage.Build(parent.transform, camera, "", 0, true);
        }

        [TearDown]
        public void TearDown()
        {
            stage?.Dispose();
            Object.DestroyImmediate(parent);
            RenderSettings.skybox = skyWas;
            LobbyStage.NewHero = heroWas;
            LobbyStage.NewMember = memberWas;
        }

        Mesh Of(string part) => stage.Near.transform.Find(part).GetComponent<MeshFilter>().sharedMesh;

        [Test]
        public void ItCostsAPhoneAFewDrawsAndNoLamp()
        {
            Renderer[] drawn = stage.Near.GetComponentsInChildren<Renderer>(true);
            Assert.That(drawn.Length, Is.EqualTo(5), "the paint, the goods, the light, the glow, the shadows");
            Assert.That(drawn.All(r => r.sharedMaterials.Length == 1), Is.True, "one draw each");
            Assert.That(drawn.All(r => r.shadowCastingMode == ShadowCastingMode.Off), Is.True);
            long triangles = drawn.Sum(r => (long)r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
            TestContext.WriteLine("triangles " + triangles);
            Assert.That(triangles, Is.InRange(3000L, 8000L));
            Assert.That(stage.Near.GetComponentsInChildren<Light>(true), Is.Empty, "its light is worked out when the stage is built");
            foreach (string added in new[] { "NearLight", "NearGlow" })
            {
                Material m = stage.Near.transform.Find(added).GetComponent<Renderer>().sharedMaterial;
                Assert.That((m.GetFloat("_DstBlend"), m.GetFloat("_NoFog"), m.GetFloat("_Unshaded"), m.GetFloat("_UseVertexColor")),
                    Is.EqualTo(((float)BlendMode.One, 1f, 1f, 1f)), added + ": added to what is behind it");
            }
        }

        /// The lamp's light: warm everywhere, strongest under the roof by the lamp, less than half of that on the floor, and none
        /// outside the container.
        [Test]
        public void ItsLightLiesInTheContainerAndIsStrongestByTheLamp()
        {
            Mesh light = Of("NearLight");
            Vector3[] v = light.vertices;
            Color[] c = light.colors;
            Matrix4x4 into = Matrix4x4.TRS(GodotVec.ToUnity(LobbyStage.NEAR_AT), Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(LobbyStage.NEAR_YAW * Mathf.Deg2Rad), 0f), Vector3.one).inverse;
            float roof = 0f, floor = 0f;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = into.MultiplyPoint3x4(v[i]);
                Assert.That(Mathf.Abs(p.x) < 3.1f && Mathf.Abs(p.z) < 1.25f && p.y > -0.05f && p.y < 2.6f, Is.True, "in the container: " + p);
                Assert.That(c[i].r >= c[i].g && c[i].g >= c[i].b, Is.True, "warm: " + c[i]);
                if (p.y > 2.2f && p.y < 2.33f)
                    continue;                                   // (the tube)
                if (p.y > 1.9f)
                    roof = Mathf.Max(roof, c[i].linear.r);
                if (p.y < 0.2f && p.y > 0.1f)
                    floor = Mathf.Max(floor, c[i].linear.r);
            }
            TestContext.WriteLine("roof " + roof + " floor " + floor);
            Assert.That(roof, Is.InRange(0.25f, 1f));
            Assert.That(floor, Is.InRange(roof * 0.05f, roof * 0.5f));
        }

        // where a point of the stage is on the screen (0..1 from the left and from the foot)
        Vector2 Seen(Vector3 p) => camera.WorldToViewportPoint(p);

        /// He, the two empty places behind him and the corner where ADD stands are free of it: on a phone's wide screen the container is
        /// at the left third, below the TODAY card, the goods at the right.
        [Test]
        public void ItStandsClearOfHimOfTheEmptyPlacesAndOfTheCards()
        {
            Transform cam = camera.transform;
            cam.position = GodotSpace.ToUnity(new GVec3(0f, LobbyStage.CAM_Y, LobbyStage.CAM_DIST));
            cam.LookAt(GodotSpace.ToUnity(new GVec3(0f, LobbyStage.CAM_LOOK_Y, 0f)));
            camera.fieldOfView = LobbyStage.CAM_FOV;
            float left = 0f, right = 1f, top = 0f;
            foreach (string part in new[] { "NearPaint", "NearGoods" })
                foreach (Vector3 p in Of(part).vertices)
                {
                    Vector2 at = Seen(stage.Near.transform.TransformPoint(p));
                    if (at.x < 0.5f)
                    {
                        left = Mathf.Max(left, at.x);
                        top = Mathf.Max(top, at.y);
                    }
                    else
                        right = Mathf.Min(right, at.x);
                }
            Vector3 place = GodotVec.ToUnity(LobbyStage.PLACE_AT);
            float plus = LobbyStage.PLUS_SIZE * 0.5f;
            TestContext.WriteLine("left " + left + " right " + right + " top " + top);
            Assert.That(left, Is.LessThan(Seen(new Vector3(-place.x - plus, LobbyStage.PLUS_Y, place.z)).x), "left of the plus over the left place");
            Assert.That(right, Is.GreaterThan(Seen(new Vector3(place.x + LineupRulesDisc, 0f, place.z)).x), "right of the right place's disc");
            Assert.That(top, Is.LessThan(1f - (LobbyToday.Y + LobbyToday.H) / 720f + 0.02f), "below the TODAY card");
            Assert.That(right, Is.LessThan(0.92f), "seen beside ADD, not cut off");
        }

        const float LineupRulesDisc = Core.Rules.LineupRules.PLATFORM_R_MEMBER;

        /// With a friend beside him the row has the ground to itself; under WARDROBE he is alone; under PROFILE it goes where the empty
        /// places go.
        [Test]
        public void ItIsAwayWithAFriendAndUnderWardrobeAndProfile()
        {
            stage.StepLineup(0.016, true);
            Assert.That(stage.Near.activeInHierarchy, Is.True, "alone");
            stage.StepLineup(0.016, false);
            Assert.That(stage.Near.activeInHierarchy, Is.False, "WARDROBE");
            stage.StepLineup(0.016, true);
            Assert.That(stage.Near.activeInHierarchy, Is.True, "closed again");
            stage.ShowMembers(new List<(string id, int slot, string bundle)> { ("a friend", 0, "") });
            stage.SyncLineup(true, true);
            stage.StepLineup(0.016, true);
            Assert.That((stage.MemberCount, stage.Near.activeInHierarchy), Is.EqualTo((1, false)), "a friend beside him");
            stage.ShowMembers(new List<(string id, int slot, string bundle)>());
            stage.SyncLineup(false, true);
            stage.StepLineup(0.016, true);
            Assert.That(stage.Near.activeInHierarchy, Is.True, "alone again");
            stage.ShowFigure(0.5);
            Assert.That(stage.Near.transform.localPosition.y, Is.EqualTo(stage.Places.transform.localPosition.y).And.LessThan(-10f), "PROFILE");
            stage.LeaveFigure();
            Assert.That(stage.Near.transform.localPosition, Is.EqualTo(Vector3.zero));
        }
    }
}
