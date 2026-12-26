// The water of the big map in the scene: the planes at the clock's levels, what goes with a place, and a man who is caught in it.
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.Bay;

namespace WolfArena.App.Tests
{
    public class BayWaterViewTests
    {
        GameObject root;
        BayMatch match;

        [SetUp]
        public void Up()
        {
            root = new GameObject("Bay water test");
            var camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            match = BayMatch.Create(root.transform, camera, null, 5);
        }

        [TearDown]
        public void Down()
        {
            Time.timeScale = 1f;
            Object.DestroyImmediate(root);
        }

        Transform Child(string name) => match.World.Root.transform.Find(name);

        [UnityTest]
        public IEnumerator TheCanalsAreSeenUntilTheRiverComesIn()
        {
            yield return null;
            Assert.IsTrue(Child("Canals").gameObject.activeSelf, "no water in the canals");
            Assert.IsFalse(Child("Water between").gameObject.activeSelf, "two waters in the canals");
            match.ClockTo(300.0);
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsFalse(Child("Canals").gameObject.activeSelf, "two waters in the canals");
            Assert.IsTrue(Child("Water between").gameObject.activeSelf, "no water in the canals");
            Assert.AreEqual(match.Water.Level(BayPlaces.CANALS), Child("Water between").localPosition.y, 0.02f);
        }

        [UnityTest]
        public IEnumerator APlaceFillsItsGateAndBanksAreGoneAndTheOthersStayDry()
        {
            BayWater w = match.Water;
            int first = w.Order[0], last = w.Order[8], gate = System.Array.FindIndex(match.World.Map.Groups, g => g.Kind == "gate" && g.A == first);
            Assert.IsFalse(Child("Water in place " + first).gameObject.activeSelf);
            Assert.IsNotNull(Child("Body " + -gate));
            match.ClockTo(179.0);
            Assert.IsTrue(Child("Body " + -gate).gameObject.activeSelf);
            match.ClockTo(200.5);
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(Child("Water in place " + first).gameObject.activeSelf);
            Assert.AreEqual(w.Level(first), Child("Water in place " + first).localPosition.y, 0.01f);
            Assert.IsFalse(Child("Water in place " + last).gameObject.activeSelf);
            Assert.AreEqual(w.Level(BayPlaces.RIVER), Child("River").localPosition.y, 0.01f);
            Assert.IsFalse(Child("Body " + -gate).gameObject.activeSelf, "one still walks into the gate that is gone");
            for (int i = 0; i < match.World.Map.Shapes.Length; i++)
                if (match.World.Map.Shapes[i].Group == gate && match.World.Slots[i] >= 0)
                    Assert.IsFalse(match.Motion.IsSolid(match.World.Slots[i]));
            Time.timeScale = 8f;
            yield return new WaitForSeconds(2f);
            Assert.IsFalse(Child("Piece " + -gate) != null && Child("Piece " + -gate).gameObject.activeSelf, "the gate is still seen");
        }

        [UnityTest]
        public IEnumerator WhoIsCaughtFloatsIsShownTheWayOutAndIsOutWhenHeStays()
        {
            int first = match.Water.Order[0];
            BayPlace p = BayPlaces.Of(match.World.Map, first);
            GVecPlace(p);
            match.ClockTo(215.0);
            Time.timeScale = 6f;
            for (int i = 0; i < 120; i++)
                yield return new WaitForFixedUpdate();
            Assert.IsTrue(match.DryGround.HasValue, "no arrow for a man in the water");
            Assert.That(match.DryMetres, Is.InRange(1f, 120f));
            Assert.AreEqual("DEEP WATER: GET TO DRY GROUND!", match.ZoneWarning);
            float over = match.You.transform.localPosition.y + 1.8f - match.Water.Level(first);
            Assert.That(over, Is.InRange(0.2f, 1.0f), "his head is not over the water: " + match.You.transform.localPosition);
            int n = 0;
            while (match.You.IsAlive && n++ < 60 * 40)
                yield return new WaitForFixedUpdate();
            Assert.IsFalse(match.You.IsAlive, "he lives in deep water for ever");
            Assert.AreEqual("zone", match.You.LastHitCause);
        }

        [UnityTest]
        public IEnumerator NoMedKitIsBegunInDeepWaterAndItsFirstBiteStopsOne()
        {
            Player you = match.You;
            GVecPlace(BayPlaces.Of(match.World.Map, match.Water.Order[0]));
            you.SetMedkits(3);
            for (int i = 0; i < 5; i++)
                yield return new WaitForFixedUpdate();
            you.TakeDamage(100.0, "body", null, you.transform.position, "fall");
            you.UseMedkit();
            Assert.IsTrue(you.Healing, "on dry ground");
            Assert.IsFalse(you.InFlood);
            match.ClockTo(215.0);
            int ticks = 0;
            while (you.Healing && ticks++ < 60 * 5)
                yield return new WaitForFixedUpdate();
            Assert.That(ticks / 60.0, Is.InRange(2.8, 3.3), "s in deep water until its bite stops the kit (a whole one takes 4)");
            Assert.AreEqual(2, you.Medkits);
            Assert.IsTrue(((IHudPlayerView)you).InFlood, "the screen is not told");
            you.UseMedkit();
            Assert.IsFalse(you.Healing, "a kit is begun in deep water");
            GVecPlace(BayPlaces.Of(match.World.Map, match.Water.Order[8]));
            for (int i = 0; i < 3; i++)
                yield return new WaitForFixedUpdate();
            you.UseMedkit();
            Assert.IsTrue(you.Healing, "on dry ground again");
        }

        // on the floor of a place, under the open sky: a way point of its floor with no roof over it
        void GVecPlace(BayPlace p)
        {
            foreach (var w in match.World.Map.Ways)
                if (BayPlaces.FieldAt(match.World.Map, w.x, w.z) == p.Field && w.y < 2.2f && Mathf.Abs(w.x - p.X) > 22f
                    && !match.Motion.RayHits(w + new GVec3(0f, 1.7f, 0f), w + new GVec3(0f, 14f, 0f), MotionWorld.LayerWorld))
                {
                    match.You.Place(new Vector3(w.x, w.y + 0.05f, -w.z));
                    return;
                }
            Assert.Fail("no floor in " + p.Name);
        }
    }
}
