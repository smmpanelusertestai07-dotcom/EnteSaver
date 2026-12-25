// The lobby's hero goes on turning when the finger has left him (HeroSpin, not in Godot): as fast as the finger turned him last, slower
// and slower, the same at every frame rate; a finger that rested, a tap, a new touch and a page stop him. Nothing is allocated.
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public class HeroSpinTests
    {
        static float Drag(HeroSpin spin, float radPerSecond, float seconds, float fps)
        {
            for (int i = 0; i < (int)Math.Round(seconds * fps); i++)
                Assert.That(spin.Step(true, radPerSecond / fps, 1f / fps), Is.EqualTo(0f), "the finger alone turns him");
            return 1f / fps;
        }

        static (float way, float time) RunOut(HeroSpin spin, float dt)
        {
            float way = 0f, time = 0f;
            for (int i = 0; i < 1000; i++)
            {
                way += spin.Step(false, 0f, dt);
                if (spin.Speed == 0f)
                    break;
                time += dt;
            }
            return (way, time);
        }

        [TestCase(30f)]
        [TestCase(60f)]
        [TestCase(120f)]
        public void HeRunsOnSoftlyAndTheSameAtEveryFrameRate(float fps)
        {
            foreach (float speed in new[] { 2f, -2f })
            {
                var spin = new HeroSpin();
                float dt = Drag(spin, speed, 0.2f, fps);
                (float way, float time) = RunOut(spin, dt);
                Assert.That(Math.Abs(way), Is.EqualTo(2f / HeroSpin.FADE).Within(0.008f));
                Assert.That(Math.Sign(way), Is.EqualTo(Math.Sign(speed)));
                Assert.That(time, Is.InRange(0.3f, 0.4f), "about a third of a second (s)");
            }
        }

        [Test]
        public void HeNeverSpinsFasterThanFourRadiansASecond()
        {
            var spin = new HeroSpin();
            float dt = Drag(spin, 30f, 0.1f, 60f);
            spin.Step(false, 0f, dt);
            Assert.That(spin.Speed, Is.InRange(3.3f, HeroSpin.MAX_SPEED));
        }

        [Test]
        public void AFingerThatRestedATapANewTouchAndAPageStopHim()
        {
            var spin = new HeroSpin();
            float dt = Drag(spin, 3f, 0.2f, 60f);
            for (int i = 0; i < 6; i++)
                spin.Step(true, 0f, dt);
            Assert.That(spin.Step(false, 0f, dt), Is.EqualTo(0f), "the finger rested for a tenth of a second");
            Drag(spin, 3f, 0.05f, 60f);
            spin.Stop();                                        // (a tap)
            Assert.That(spin.Step(false, 0f, dt), Is.EqualTo(0f));
            Drag(spin, 3f, 0.2f, 60f);
            Assert.That(spin.Step(false, 0f, dt), Is.GreaterThan(0f));
            spin.Step(true, 0f, dt);
            Assert.That(spin.Speed, Is.EqualTo(0f), "a new touch");
            Drag(spin, 3f, 0.2f, 60f);
            spin.Step(false, 0f, dt);
            spin.Stop();                                        // (a page)
            Assert.That(spin.Step(false, 0f, dt), Is.EqualTo(0f));
        }

        [Test]
        public void ATurnIsTheSameWayAsTheDragsOwn()
        {
            Assert.That(LobbyRules.Turned(1f, LobbyRules.TurnOf(120f, 1920f)), Is.EqualTo(LobbyRules.TurnYaw(1f, 120f, 1920f)).Within(1e-6f));
            Assert.That(LobbyRules.Turned(3.1f, 0.2f), Is.EqualTo(3.3f - 2f * (float)Math.PI).Within(1e-5f), "round past the back");
        }

        [Test]
        public void AButtonAndAPlateKeepATapTheRestOfThePageLetsItThrough()
        {
            var page = new VisualElement();
            var box = new VisualElement();
            var word = new Label("A WORD");
            LobbyPlate plate = LobbyPlate.Make(false);
            var on = new VisualElement();
            UiButton button = UiKit.Button("OK", 20, "primary", new Vector2(100f, 50f));
            page.Add(box);
            box.Add(word);
            box.Add(button);
            page.Add(plate);
            plate.Add(on);
            Assert.That(LobbyRules.TakesTaps(null, page), Is.False);
            Assert.That(LobbyRules.TakesTaps(page, page), Is.False);
            Assert.That(LobbyRules.TakesTaps(word, page), Is.False);
            Assert.That(LobbyRules.TakesTaps(button, page), Is.True);
            Assert.That(LobbyRules.TakesTaps(plate, page), Is.True, "his plate has its own tap: it wins over his body");
            Assert.That(LobbyRules.TakesTaps(on, page), Is.True, "whatever of it");
        }

        [Test]
        public void NothingIsAllocated()
        {
            var spin = new HeroSpin();
            spin.Step(true, 0.02f, 0.016f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
                spin.Step(i % 40 < 20, 0.02f, 0.016f);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L));
        }
    }
}
