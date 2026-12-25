// The emote after a match won (WinnersEmote.cs): what the profile's word for it means, and when he begins.
using NUnit.Framework;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Core.Rules.Tests.Character
{
    public sealed class WinnersEmoteTests
    {
        [TestCase(null, Emotes.Champion)]
        [TestCase(7L, Emotes.Champion)]
        [TestCase("somersault", Emotes.Champion)]
        [TestCase("", Emotes.None)]
        [TestCase("dhol", Emotes.Dhol)]
        [TestCase("sixer", Emotes.Sixer)]
        public void WhatTheProfilesWordMeans(object saved, int means) => Assert.That(WinnersEmote.Read(saved), Is.EqualTo(means));

        [Test]
        public void EachIsReadAsItWasWritten()
        {
            for (int e = 0; e < Emotes.Count; e++)
                Assert.That(WinnersEmote.Read(WinnersEmote.Write(e)), Is.EqualTo(e));
            Assert.That(WinnersEmote.Write(Emotes.None), Is.EqualTo(""));
            Assert.That(WinnersEmote.Write(Emotes.Count), Is.EqualTo(""));
        }

        [Test]
        public void HeBeginsAMomentAfterTheRoundAndOnce()
        {
            var w = default(WinnersEmote);
            Assert.That(w.On || w.Due(1.0), Is.False, "nothing is won");
            w.Won(Emotes.Clap);
            Assert.That(w.On && !w.Begun && w.Emote == Emotes.Clap, Is.True);
            int steps = 1;
            while (!w.Due(0.02))
                steps++;
            Assert.That(steps, Is.EqualTo(20), "0.4 s");
            Assert.That(w.Due(0.02), Is.True, "asked again until he does");
            w.Begin();
            Assert.That(w.Begun, Is.True);
            Assert.That(w.Due(9.0) || w.TooLate, Is.False, "once");
            w.Drop();
            Assert.That(w.On || w.Begun, Is.False);
            Assert.That(w.Emote, Is.EqualTo(Emotes.None));
        }

        [Test]
        public void OneWhoCannotInTimeIsTooLateForIt()
        {
            var w = default(WinnersEmote);
            w.Won(Emotes.Wave);
            w.Due(WinnersEmote.LATEST);
            Assert.That(w.TooLate, Is.False);
            Assert.That(w.Due(0.02) && w.TooLate, Is.True);
        }

        [TestCase(Emotes.None)]
        [TestCase(Emotes.Count)]
        public void TheCheerIsNoEmote(int e)
        {
            var w = default(WinnersEmote);
            w.Won(e);
            w.Begin();
            Assert.That(w.On || w.Begun || w.Due(9.0) || w.TooLate, Is.False);
            Assert.That(w.Emote, Is.EqualTo(Emotes.None));
        }
    }
}
