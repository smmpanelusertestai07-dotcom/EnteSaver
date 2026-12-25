// What the other phones hear of a player's emotes (Core.Rules/Character/EmoteTeller.cs).
using NUnit.Framework;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Core.Rules.Tests
{
    public class EmoteTellerTests
    {
        [Test]
        public void EachOneHeBeginsIsToldOnce()
        {
            var t = new EmoteTeller();
            Assert.That(t.Due(Emotes.None, out _), Is.False);
            t.Began(Emotes.Wave);
            Assert.That(t.Due(Emotes.Wave, out int e) && e == Emotes.Wave, Is.True);
            Assert.That(t.Due(Emotes.Wave, out e) && e == Emotes.Wave, Is.True, "until it went");
            t.Told();
            Assert.That(t.Due(Emotes.Wave, out _), Is.False);
            Assert.That(t.Due(Emotes.None, out _), Is.False, "one that ends by itself needs no word");
            t.Began(Emotes.Wave);
            Assert.That(t.Due(Emotes.Wave, out _), Is.True, "the same again is another one");
        }

        [Test]
        public void TheEndOfOneThatGoesOnIsTold()
        {
            var t = new EmoteTeller();
            t.Began(Emotes.Dhol);
            t.Told();
            Assert.That(t.Due(Emotes.Dhol, out _), Is.False);
            Assert.That(t.Due(Emotes.None, out int e) && e == Emotes.None, Is.True);
            t.Told();
            Assert.That(t.Due(Emotes.None, out _), Is.False);
            t.Began(Emotes.RainDance);
            t.Told();
            t.Began(Emotes.Clap);
            Assert.That(t.Due(Emotes.Clap, out e) && e == Emotes.Clap, Is.True, "another one takes its place");
            t.Told();
            Assert.That(t.Due(Emotes.None, out _), Is.False);
        }

        [Test]
        public void OneThatEndedBeforeItWasToldIsToldWithItsEnd()
        {
            var t = new EmoteTeller();
            t.Began(Emotes.Dhol);
            Assert.That(t.Due(Emotes.None, out int e) && e == Emotes.Dhol, Is.True);
            t.Told();
            Assert.That(t.Due(Emotes.None, out e) && e == Emotes.None, Is.True);
        }
    }
}
