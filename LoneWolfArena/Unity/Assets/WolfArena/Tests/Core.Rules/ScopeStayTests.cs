// The scope after a shot through it (Core.Rules ScopeStay).
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class ScopeStayTests
    {
        const double FRAME = 1.0 / 60.0;

        static List<(int step, double at)> Run(ScopeStay s, double seconds)
        {
            var told = new List<(int, double)>();
            for (int i = 1; i <= (int)(seconds / FRAME); i++)
            {
                int step = s.Step(FRAME);
                if (step != 0)
                    told.Add((step, i * FRAME));
            }
            return told;
        }

        [TestCase("sniper", 1.799, 1.499)]
        [TestCase("kar98k", 1.449, 1.249)]
        public void ItStaysUpComesDownAndGoesUpAgainAsTheGunGetsReady(string gun, double interval, double again)
        {
            var s = new ScopeStay();
            s.Shot(gun, interval, true);
            Assert.That(s.Up && s.Returns, Is.True);
            List<(int step, double at)> told = Run(s, 3.0);
            Assert.That(told.Count, Is.EqualTo(2));
            Assert.That(told[0].step, Is.EqualTo(-1));
            Assert.That(told[0].at, Is.EqualTo(0.70).Within(FRAME * 1.01));
            Assert.That(told[1].step, Is.EqualTo(1));
            Assert.That(told[1].at, Is.EqualTo(again).Within(FRAME * 1.01));
        }

        [Test]
        public void HeldOpenWithFireItOnlyStays()
        {
            var s = new ScopeStay();
            s.Shot("sniper", 1.799, false);
            Assert.That(s.Returns, Is.False);
            List<(int step, double at)> told = Run(s, 3.0);
            Assert.That(told.Count, Is.EqualTo(1));
            Assert.That(told[0].step, Is.EqualTo(-1));
        }

        [Test]
        public void DroppedItTellsNothingMore()
        {
            var s = new ScopeStay();
            Assert.That(Run(s, 1.0), Is.Empty, "no shot");
            s.Shot("sniper", 1.799, true);
            s.Step(0.3);
            s.Drop();
            Assert.That(s.Up || s.Returns, Is.False);
            Assert.That(Run(s, 3.0), Is.Empty);
        }
    }
}
