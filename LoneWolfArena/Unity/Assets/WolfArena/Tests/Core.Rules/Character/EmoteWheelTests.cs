// The wheel of the emotes (Core.Rules/Character/EmoteWheel.cs): the field under a thumb, and which emote lies where.
using System;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Core.Rules.Tests.Character
{
    public class EmoteWheelTests
    {
        [TestCase(38.0, -92.0, 0, TestName = "up, on the right")]
        [TestCase(92.0, -38.0, 1, TestName = "right, over the middle")]
        [TestCase(92.0, 38.0, 2, TestName = "right, under the middle")]
        [TestCase(38.0, 92.0, 3, TestName = "down, on the right")]
        [TestCase(-38.0, 92.0, 4, TestName = "down, on the left")]
        [TestCase(-92.0, 38.0, 5, TestName = "left, under the middle")]
        [TestCase(-92.0, -38.0, 6, TestName = "left, over the middle")]
        [TestCase(-38.0, -92.0, 7, TestName = "up, on the left")]
        [TestCase(-5.0, -100.0, 7, TestName = "a little left of up is the last")]
        [TestCase(5.0, -4000.0, 0, TestName = "past the rim it is the same field")]
        public void AThumbIsOnTheFieldInItsDirection(double x, double y, int field) =>
            Assert.That(EmoteWheel.FieldAt(x, y, 40.0), Is.EqualTo(field));

        [Test]
        public void TheMiddlePicksNothing()
        {
            Assert.That(EmoteWheel.FieldAt(0.0, 0.0, 40.0), Is.EqualTo(Emotes.None));
            Assert.That(EmoteWheel.FieldAt(28.0, 28.0, 40.0), Is.EqualTo(Emotes.None));
            Assert.That(EmoteWheel.FieldAt(0.0, 0.0, 0.0), Is.EqualTo(Emotes.None));
            Assert.That(EmoteWheel.FieldAt(double.NaN, 3.0, 40.0), Is.EqualTo(Emotes.None));
            Assert.That(EmoteWheel.FieldAt(double.PositiveInfinity, 3.0, 40.0), Is.EqualTo(Emotes.None));
        }

        [Test]
        public void EachFieldHoldsAnEighthOfTheWay()
        {
            var seen = new int[EmoteWheel.FIELDS];
            for (int d = 0; d < 3600; d++)
            {
                double a = (d + 0.5) / 3600.0 * 2.0 * Math.PI;
                seen[EmoteWheel.FieldAt(Math.Sin(a) * 90.0, -Math.Cos(a) * 90.0, 40.0)]++;
            }
            Assert.That(seen, Is.All.EqualTo(450));
            for (int f = 0; f < EmoteWheel.FIELDS; f++)
            {
                EmoteWheel.Way(f, out double x, out double y);
                Assert.That(EmoteWheel.FieldAt(x * 90.0, y * 90.0, 40.0), Is.EqualTo(f), "its own middle");
                Assert.That(Math.Sqrt(x * x + y * y), Is.EqualTo(1.0).Within(1e-9));
            }
        }

        [TestCase(null, "champion wave come clap laugh salute dhol rain")]
        [TestCase("", "champion wave come clap laugh salute dhol rain")]
        [TestCase("dhol rain champion wave come clap laugh salute", "dhol rain champion wave come clap laugh salute")]
        [TestCase("dhol", "dhol champion wave come clap laugh salute rain")]
        [TestCase("dhol dhol dhol", "dhol champion wave come clap laugh salute rain")]
        [TestCase("dhol moonwalk rain", "dhol champion rain wave come clap laugh salute")]
        [TestCase("  WAVE  5 {} ", "champion wave come clap laugh salute dhol rain")]
        [TestCase("champion rain dhol salute laugh clap come wave extra", "champion rain dhol salute laugh clap come wave")]
        [TestCase("sixer swag thok kick", "sixer swag thok kick champion wave come clap")]
        [TestCase("sixer come clap laugh salute dhol rain champion", "sixer come clap laugh salute dhol rain champion")]
        public void ItIsAlwaysEightEachOnce(string saved, string means)
        {
            int[] wheel = EmoteWheel.Read(saved);
            Assert.That(wheel, Has.Length.EqualTo(8).And.Unique);
            Assert.That(wheel.All(Emotes.Known), Is.True);
            Assert.That(EmoteWheel.Write(wheel), Is.EqualTo(means));
            Assert.That(EmoteWheel.Read(means), Is.EqualTo(wheel), "and what it writes it reads");
        }

        [Test]
        public void OneLaidOverAnotherChangesPlacesWithIt()
        {
            int[] wheel = EmoteWheel.Read("");
            Assert.That(EmoteWheel.Lay(wheel, 0, Emotes.Dhol), Is.True);
            Assert.That(EmoteWheel.Write(wheel), Is.EqualTo("dhol wave come clap laugh salute champion rain"));
            Assert.That(EmoteWheel.Lay(wheel, 0, Emotes.Dhol), Is.False, "it lies there");
            Assert.That(EmoteWheel.Lay(wheel, 8, Emotes.Wave), Is.False);
            Assert.That(EmoteWheel.Lay(wheel, -1, Emotes.Wave), Is.False);
            Assert.That(EmoteWheel.Lay(wheel, 0, Emotes.None), Is.False);
            Assert.That(EmoteWheel.Write(wheel), Is.EqualTo("dhol wave come clap laugh salute champion rain"));
        }

        [Test]
        public void OneThatIsNotOnTheWheelTakesThePlaceAndTheOtherGoesOffIt()
        {
            int[] wheel = EmoteWheel.Read("");
            Assert.That(EmoteWheel.Lay(wheel, 0, Emotes.Sixer), Is.True);
            Assert.That(EmoteWheel.Write(wheel), Is.EqualTo("sixer wave come clap laugh salute dhol rain"));
            Assert.That(EmoteWheel.Read(EmoteWheel.Write(wheel)), Is.EqualTo(wheel), "saved and read again");
            Assert.That(EmoteWheel.Lay(wheel, 7, Emotes.Champion), Is.True, "and back, over another one");
            Assert.That(EmoteWheel.Write(wheel), Is.EqualTo("sixer wave come clap laugh salute dhol champion"));
        }
    }
}
