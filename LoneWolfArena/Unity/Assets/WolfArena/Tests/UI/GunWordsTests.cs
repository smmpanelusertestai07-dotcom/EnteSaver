using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The page GUNS around its guns: every gun stands in one class, the page's places on narrow and wide screens, the way the gun
    /// turns.
    /// </summary>
    public class GunWordsTests
    {
        static List<string> Guns => Weapons.GunIds();

        [Test]
        public void EveryGunStandsInOneClass()
        {
            var seen = new List<string>();
            for (int k = 0; k < GunWords.CLASSES.Count; k++)
            {
                List<string> guns = GunWords.GunsOf(k);
                Assert.That(guns.Count, Is.InRange(1, 4), GunWords.CLASSES[k].word);
                foreach (string id in guns)
                {
                    Assert.That(Weapons.DEFS[id].Class, Is.EqualTo(GunWords.CLASSES[k].of));
                    Assert.That(GunWords.ClassOf(id), Is.EqualTo(k));
                }
                seen.AddRange(guns);
            }
            Assert.That(seen, Is.EquivalentTo(Guns), "none is missing");
        }

        // ------------------------------------------------------------------ the places

        // (inside the cutouts: 1280 is the narrowest canvas, 1600 most phones', 1767 a very long one's)
        [TestCase(1280f, 720f)]
        [TestCase(1360f, 720f)]
        [TestCase(1520f, 720f)]
        [TestCase(1600f, 720f)]
        [TestCase(1607f, 720f)]
        [TestCase(1680f, 720f)]
        [TestCase(1767f, 720f)]
        [TestCase(1280f, 960f)]
        public void NothingLiesOnAnything(float w, float h)
        {
            GunsLayout at = GunsLayout.For(w, h);
            var page = new Rect(0f, 0f, w, h);
            var places = new List<(string name, Rect r)>
            {
                ("name", at.Name), ("window", at.Window), ("mine", at.Mine), ("try", at.Try),
            };
            for (int k = 0; k < GunWords.CLASSES.Count; k++)
                places.Add(("tab " + k, GunsLayout.Tab(k)));
            for (int k = 0; k < 4; k++)
                places.Add(("card " + k, GunsLayout.Card(k)));
            for (int i = 0; i < places.Count; i++)
            {
                (string name, Rect r) = places[i];
                Assert.That(r.width > 0f && r.height > 0f, name + " has a size: " + r);
                Assert.That(r.xMin >= page.xMin && r.yMin >= page.yMin && r.xMax <= page.xMax && r.yMax <= page.yMax, name + " is on the page: " + r);
                for (int k = i + 1; k < places.Count; k++)
                    Assert.That(r.Overlaps(places[k].r), Is.False, name + " lies on " + places[k].name + ": " + r + " " + places[k].r);
            }
            Rect gun = at.Window;
            Assert.That(gun.width / gun.height, Is.EqualTo((float)GunView.FILM_W / GunView.FILM_H).Within(0.01f), "the gun in its own shape, never stretched");
            Assert.That(gun.width, Is.GreaterThanOrEqualTo(w * 0.6f), "the gun is the page: " + gun);
            foreach (string id in Guns)
            {
                // the gun itself in it, from the side: its shape's file tells its size (GunView.Shape)
                byte[] head = Resources.Load<TextAsset>(GunView.FILES + id).bytes;
                var full = new Vector3(BitConverter.ToSingle(head, 24), BitConverter.ToSingle(head, 28), BitConverter.ToSingle(head, 32));
                float tall = GunView.Tall(full), high = full.y / tall * gun.height, wide = full.x / tall * gun.height;
                Assert.That(wide >= w * 0.5f || high >= gun.height * 0.7f, Is.True, id + " is large on the page: " + wide + " x " + high);
                Assert.That(GunView.MIDDLE + high / gun.height * 0.5f <= 0.97f && GunView.MIDDLE - high / gun.height * 0.5f >= 0.1f && wide <= gun.width * 0.9f, Is.True, id + " is whole in it");
            }
            Assert.That(GunsLayout.Tab(GunWords.CLASSES.Count - 1).yMax, Is.EqualTo(720f - GunsLayout.MARGIN).Within(1f), "the classes down to the page's foot");
            Assert.That(GunsLayout.Card(3).yMax, Is.EqualTo(720f - GunsLayout.MARGIN).Within(1f), "and their guns");
            Assert.That(GunsLayout.CARD_TEXT, Is.GreaterThanOrEqualTo(22), "a gun's name in large letters");
            Assert.That(gun.width * gun.height, Is.GreaterThanOrEqualTo(3f * (at.Mine.width * at.Mine.height + at.Try.width * at.Try.height + at.Name.width * at.Name.height)));
            Assert.That(gun.center.x, Is.EqualTo(at.Name.center.x).Within(0.05f), "in the middle of its room");
            Assert.That(Mathf.Min(at.Mine.height, at.Try.height), Is.GreaterThanOrEqualTo(60f), "large buttons");
            Assert.That((at.Try.xMax, at.Try.yMax), Is.EqualTo((w - GunsLayout.MARGIN, h - GunsLayout.MARGIN)), "TRY IT under the right thumb");
            Assert.That((at.Mine.y, at.Mine.height), Is.EqualTo((at.Try.y, at.Try.height)), "and the other beside it");
        }

        // ------------------------------------------------------------------ the turn

        [Test]
        public void ItTurnsTwentyDegreesASecondOnTheWhole()
        {
            var turn = new GunTurn();
            turn.Start();
            double all = 0.0, was = turn.Yaw;
            double slow = double.MaxValue, fast = 0.0;
            for (int k = 0; k < 60 * 18; k++)
            {
                turn.Step(1.0 / 60.0);
                double d = turn.Yaw - was;
                d += d < -180.0 ? 360.0 : 0.0;
                was = turn.Yaw;
                all += d;
                slow = Math.Min(slow, d * 60.0);
                fast = Math.Max(fast, d * 60.0);
            }
            Assert.That(all, Is.EqualTo(360.0).Within(3.0), "one turn in 18 s");
            Assert.That(slow, Is.GreaterThan(8.0), "it never stands still");
            Assert.That(fast, Is.LessThan(40.0), "nor spins");
            Assert.That(GunTurn.SpeedAt(0.0), Is.LessThan(GunTurn.SpeedAt(90.0)), "slower past its side, where there is most to see");
        }

        [Test]
        public void AFingerTurnsItAndItRestsAfterwards()
        {
            var turn = new GunTurn();
            turn.Start();
            double was = turn.Yaw;
            turn.Drag(10.0, 0.0);
            Assert.That(turn.Yaw, Is.EqualTo(was), "no finger, no drag");
            turn.Press();
            turn.Step(1.0);
            Assert.That(turn.Yaw, Is.EqualTo(was), "held: it does not turn by itself");
            turn.Drag(40.0, 500.0);
            Assert.That(turn.Yaw, Is.EqualTo((was + 40.0) % 360.0).Within(1e-9), "1 : 1");
            Assert.That(turn.Tip, Is.EqualTo(GunTurn.TIP_MOST), "tipped no further than one can still read it");
            turn.Release();
            was = turn.Yaw;
            for (int k = 0; k < 29; k++)
                turn.Step(0.1);
            Assert.That(turn.Yaw, Is.EqualTo(was), "it rests");
            for (int k = 0; k < 20; k++)
                turn.Step(0.1);
            Assert.That(turn.Yaw, Is.Not.EqualTo(was), "and turns again after " + GunTurn.REST_S + " s");
            Assert.That(turn.Tip, Is.LessThan(GunTurn.TIP_MOST), "upright again, slowly");
        }

        [Test]
        public void ATapLooksCloserAtTheTappedPlaceAndAnotherStepsBack()
        {
            var turn = new GunTurn();
            turn.Start();
            Assert.That(turn.Zoom, Is.EqualTo(1.0));
            turn.Tap(new Vector2(0.3f, -0.1f));
            for (int k = 0; k < 16; k++)
                turn.Step(1.0 / 60.0);
            Assert.That(turn.Zoom, Is.EqualTo(GunTurn.CLOSER).Within(1e-9), "there in a quarter of a second");
            // the tapped place of the picture is still under the finger: look + place / zoom = place
            Assert.That(turn.Look.x + 0.3f / (float)turn.Zoom, Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(turn.Look.y - 0.1f / (float)turn.Zoom, Is.EqualTo(-0.1f).Within(1e-5f));
            turn.Tap(Vector2.zero);
            for (int k = 0; k < 16; k++)
                turn.Step(1.0 / 60.0);
            Assert.That(turn.Zoom, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(turn.Look, Is.EqualTo(Vector2.zero));
        }
    }
}
