// WaterGround: where a hall's boxes, walls and ramps come out of the flood, and how far its floors go: on a few boxes made here
// and on the match's own hall.
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Game.World;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests.World
{
    public class WaterGroundTests
    {
        GameObject hall;
        readonly List<BoxCollider> boxes = new List<BoxCollider>();

        [SetUp]
        public void SetUp()
        {
            hall = new GameObject("WaterGroundTests");
            boxes.Clear();
            Box(new Vector3(0f, -1f, 0f), new Vector3(20f, 2f, 12f));
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(hall);

        BoxCollider Box(Vector3 at, Vector3 size, float pitch = 0f, float yaw = 0f)
        {
            var g = new GameObject("box");
            g.transform.SetParent(hall.transform, false);
            g.transform.SetPositionAndRotation(at, Quaternion.Euler(pitch, yaw, 0f));
            BoxCollider c = g.AddComponent<BoxCollider>();
            c.size = size;
            boxes.Add(c);
            return c;
        }

        WaterGround Of() => WaterGround.Of(boxes, WaterSurface.LEVEL, default);

        [Test]
        public void TheFloorsSayHowFarTheHallGoes()
        {
            Box(new Vector3(12f, -1f, 0f), new Vector3(4f, 2f, 3f));                  // a room beside it
            Box(new Vector3(0f, 5f, 0f), new Vector3(200f, 0.5f, 200f));              // the roof
            Box(new Vector3(0f, 0.5f, 6.5f), new Vector3(60f, 1f, 1f));               // a wall that goes on outside
            WaterGround g = Of();
            Assert.That(g.Area.width, Is.EqualTo(24f).Within(0.3f));
            Assert.That(g.Area.height, Is.EqualTo(12f).Within(0.3f));
            Assert.That(g.Farthest(0f, 0f), Is.EqualTo(Mathf.Sqrt(14f * 14f + 1.5f * 1.5f)).Within(1e-3f), "the corner of the room beside it");
            Assert.That(g.Farthest(9f, 0f), Is.EqualTo(Mathf.Sqrt(19f * 19f + 6f * 6f)).Within(1e-3f), "from there the hall's other corners are farther");
            WaterGround none = WaterGround.Of(null, WaterSurface.LEVEL, new Rect(-3f, -4f, 6f, 8f));
            Assert.That(none.Farthest(0f, 0f), Is.EqualTo(5f).Within(1e-4f), "a map without boxes: its rect");
        }

        [Test]
        public void WhatStandsInTheWaterHasItsLineWhereItIs()
        {
            Box(new Vector3(-4f, 0.6f, 0f), new Vector3(2f, 1.2f, 2f));               // a crate
            Box(new Vector3(4f, 0.6f, 0f), new Vector3(2f, 1.2f, 1f), 0f, 90f);       // one that is turned
            Box(new Vector3(0f, 1.5f, 3f), new Vector3(2f, 1f, 2f));                  // it hangs over the water
            Box(new Vector3(0f, 0.04f, -3f), new Vector3(2f, 0.08f, 2f));             // a plate that lies under it
            Box(new Vector3(7f, 0.6f, 4f), new Vector3(1f, 1.2f, 1f)).enabled = false;
            WaterGround g = Of();
            Assert.That(g.Away(-4f, 0f), Is.LessThan(-0.7f), "inside the crate");
            Assert.That(g.Away(-2.9f + 0.225f, 0f), Is.EqualTo(0.375f).Within(0.13f), "beside it");
            Assert.That(g.Away(4f, 1.3f), Is.EqualTo(0.375f).Within(0.13f), "a turned one is as long as it stands");
            Assert.That(g.Away(5.4f, 0f), Is.GreaterThan(0.7f));
            Assert.That(g.Away(0f, 3f), Is.EqualTo(WaterGround.NEAR), "under what hangs over it");
            Assert.That(g.Away(0f, -3f), Is.EqualTo(WaterGround.NEAR), "over what lies under it");
            Assert.That(g.Away(7f, 4f), Is.EqualTo(WaterGround.NEAR), "a barrier that is off");
        }

        [Test]
        public void ARampHasItsLineWhereItComesOutOfTheWater()
        {
            // 30 degrees up along z; its top goes through height 0 at z = 0
            const float DEG = 30f;
            Quaternion lean = Quaternion.Euler(-DEG, 0f, 0f);
            Vector3 along = lean * Vector3.forward, up = lean * Vector3.up;
            Box(along * 1.5f - up * 0.1f, new Vector3(2f, 0.2f, 3f), -DEG);
            WaterGround g = Of();
            float line = WaterSurface.LEVEL / Mathf.Tan(DEG * Mathf.Deg2Rad);         // 0.21 m up the ramp
            Assert.That(g.Away(0f, line), Is.EqualTo(0f).Within(0.13f), "at the line");
            Assert.That(g.Away(0f, line - 0.5f), Is.EqualTo(0.5f).Within(0.2f), "in the water before it");
            Assert.That(g.Away(0f, line + 0.2f), Is.LessThan(0.02f), "out of it, up the ramp");
        }

        [Test]
        public void ThePictureHoldsHowNearThatLineIs()
        {
            Box(new Vector3(0f, 0.6f, 0f), new Vector3(4f, 1.2f, 4f));
            WaterGround g = Of();
            Texture2D p = g.Picture();
            Assert.That((p.width, p.height, p.format, p.isDataSRGB), Is.EqualTo((g.Width, g.Height, TextureFormat.R8, false)));
            byte[] b = p.GetPixelData<byte>(0).ToArray();
            int row = g.Height / 2 * g.Width;
            Assert.That(b[row + g.Width / 2], Is.EqualTo(255), "inside");
            Assert.That(b[row + 2], Is.Zero, "far away");
            float wanted = (WaterGround.NEAR - g.Away(2.1f, 0.05f)) / (WaterGround.NEAR + WaterGround.DEEP) * 255f;
            Assert.That(b[row + Mathf.FloorToInt((2.1f - g.Area.xMin) / WaterGround.CELL)], Is.EqualTo(wanted).Within(1f), "beside it");
            Assert.That(g.Picture(), Is.SameAs(p), "made once");
            g.Dispose();
            Assert.That(p == null, Is.True);
            g.Dispose();
        }

        [Test]
        public void TheMatchsOwnHall_IsReadInAMomentAndLiesInsideTheFirstCircle()
        {
            var map = new MapBuilder();
            try
            {
                map.Build(hall.transform);
                var clock = Stopwatch.StartNew();
                WaterGround g = WaterGround.Of(map.Colliders, WaterSurface.LEVEL, default);
                g.Picture();
                Debug.Log("the hall for the flood: " + g.Width + " x " + g.Height + " spots, " + clock.ElapsedMilliseconds + " ms");
                Assert.That(clock.ElapsedMilliseconds, Is.LessThan(400), "ms at the load of a match");
                Assert.That(g.Farthest(0f, 0f), Is.LessThan(map.ZoneStartRadius), "the rule's first circle holds the whole hall, online too");
                Assert.That(g.Farthest(0f, 0f), Is.LessThan((float)Arena.ZoneStartFor(map.MapRect, map.ZoneStartRadius, false) - 1f), "and against a bot, where it starts nearer");
                g.Dispose();
            }
            finally
            {
                map.Dispose();
            }
        }
    }
}
