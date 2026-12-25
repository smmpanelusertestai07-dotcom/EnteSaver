using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Server.Tests
{
    /// <summary>GUN COUNTER in a custom room: the one more choice of the draft, and its rule on its way to the match.</summary>
    public class RoomCounterTests
    {
        static string[] Offered(RoomDraft d) => d.GunChoices().Select(g => g[0]).ToArray();

        [Test]
        public void TheChoiceIsAFreeRoomsOfFourAgainstFour()
        {
            var d = new RoomDraft();
            Assert.That(Offered(d), Is.EqualTo(new[] { "pick", "fixed", "random" }));
            d.SetSize(4);
            Assert.That(Offered(d), Is.EqualTo(new[] { "pick", "fixed", "random", "counter" }));
            d.Rules["gun"] = RoomRules.COUNTER;
            Assert.That(GV.Str(d.RulesFor("A")["gun"]), Is.EqualTo("counter"));
            d.ForForm(true, 20);
            Assert.That(Offered(d), Does.Not.Contain("counter"));
            Assert.That(GV.Str(d.RulesFor("A")["gun"]), Is.EqualTo("pick"));
            d.ForForm(false, 0);
            d.SetSize(2);
            Assert.That(GV.Str(d.Rules["gun"]), Is.EqualTo("pick"), "another size: the pick again");
        }

        [Test]
        public void TheRuleTravelsInTheRoomsTextAndIsNamedOnItsPage()
        {
            GDict r = RoomRules.Classic(4);
            r["gun"] = RoomRules.COUNTER;
            GDict back = RoomRules.Parse(RoomRules.Text(r));
            Assert.That(GV.Str(back["gun"]), Is.EqualTo("counter"));
            Assert.That(RoomRules.Summary(back, true), Does.Contain("GUN COUNTER"));
            Assert.That(RoomRules.Table(back, true).First(x => x.Key == "gun").Value, Is.EqualTo("COUNTER"));
            Assert.That(RoomRules.IsClassic(back, true), Is.False);
            Assert.That(new RoomRules(back).GunForced(), Is.False);
        }
    }
}
