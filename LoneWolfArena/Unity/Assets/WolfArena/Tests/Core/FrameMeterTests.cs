using System;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Tests
{
    [Category("Golden")]
    public class FrameMeterTests
    {
        [Test]
        public void NothingUntilAWindowIsComplete()
        {
            var meter = new FrameMeter(0.5);
            Assert.That(meter.Add(0.1), Is.False);
            Assert.That(meter.Fps, Is.EqualTo(0.0));
            Assert.That(meter.FrameMs, Is.EqualTo(0.0));
        }

        [Test]
        public void SixtyFramesPerSecond()
        {
            var meter = new FrameMeter(0.5);
            int frames = 1;
            while (!meter.Add(1.0 / 60.0) && frames < 100)
                frames++;
            // 30 frames of 1/60 s add up to a hair under or over 0.5 s in floating point: 30 or 31 frames.
            Assert.That(frames, Is.InRange(30, 31));
            Assert.That(meter.Fps, Is.EqualTo(60.0).Within(1e-6));
            Assert.That(meter.FrameMs, Is.EqualTo(1000.0 / 60.0).Within(1e-6));
            Assert.That(meter.WorstMs, Is.EqualTo(1000.0 / 60.0).Within(1e-6));
        }

        [Test]
        public void OneSlowFrameShowsAsTheWorst()
        {
            var meter = new FrameMeter(0.5);
            meter.Add(0.1);
            meter.Add(0.4);
            Assert.That(meter.Fps, Is.EqualTo(4.0).Within(1e-6));
            Assert.That(meter.FrameMs, Is.EqualTo(250.0).Within(1e-6));
            Assert.That(meter.WorstMs, Is.EqualTo(400.0).Within(1e-6));
        }

        [Test]
        public void NewWindowStartsFresh()
        {
            var meter = new FrameMeter(0.5);
            meter.Add(0.5);                       // window 1: 2 FPS
            Assert.That(meter.Fps, Is.EqualTo(2.0).Within(1e-6));
            for (int i = 0; i < 5; i++)
                meter.Add(0.1);                   // window 2: 10 FPS
            Assert.That(meter.Fps, Is.EqualTo(10.0).Within(1e-6));
            Assert.That(meter.WorstMs, Is.EqualTo(100.0).Within(1e-6));
        }

        [Test]
        public void BadFramesAreIgnored()
        {
            var meter = new FrameMeter(0.5);
            Assert.That(meter.Add(-1.0), Is.False);
            Assert.That(meter.Add(double.NaN), Is.False);
            Assert.That(meter.Add(0.5), Is.True);
            Assert.That(meter.Fps, Is.EqualTo(2.0).Within(1e-6));
        }

        [Test]
        public void WindowMustBePositive()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new FrameMeter(0.0));
        }
    }
}
