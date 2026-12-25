using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// What the page GUNS and the gun pick say of a gun (GunFacts), held against a real fighter with full health, a vest and a
    /// helmet: he stands after one hit less than they say, and is down after exactly as many.
    /// </summary>
    public class GunFactsFightTests : ArenaFightFixture
    {
        static List<string> Guns => Weapons.GunIds();

        // One pull of the trigger at him from `metres`: every pellet its own hit, as Player's and Bot's shots land them.
        double Shoot(Bot him, WeaponDef gun, string zone, double metres)
        {
            double amount = Weapons.DamageAt(gun, gun.Damage, metres) * Weapons.ZoneMult(gun, zone, metres) * Weapons.PenMult(gun, zone);
            double dealt = 0.0;
            for (int pellet = 0; pellet < gun.Pellets; pellet++)
                dealt += him.TakeDamage(amount, zone, arena.Player, arena.Player.transform.position);
            return dealt;
        }

        [SetUp]
        public void TheFightIsOn()
        {
            for (int k = 0; k < 4000 && arena.Phase != ArenaPhase.Fight; k++)
            {
                arena.Tick(FighterMotion.Dt);
                now += FighterMotion.Dt;
            }
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(arena.Bot.HpValue, Is.EqualTo(FighterRules.MAX_HP), "full health");
        }

        // (one fight a case: he falls once in a round)
        [Test]
        public void HeFallsAfterExactlyTheHitsThePageSays([ValueSource(nameof(Guns))] string id, [Values(0, 1, 2)] int range)
        {
            GunFacts facts = GunFacts.For(id);
            double metres = GunFacts.DISTANCES[range];
            Bot him = arena.Bot;
            Assert.That(Shoot(him, facts.Def, "body", metres), Is.EqualTo(System.Math.Min(facts.Damage[range], FighterRules.MAX_HP)).Within(1e-9),
                "one hit takes what the page says");
            for (int hit = 2; hit <= facts.Hits[range]; hit++)
            {
                Assert.That(him.Alive, Is.True, "he stands before hit " + hit);
                Shoot(him, facts.Def, "body", metres);
            }
            Assert.That(him.Alive, Is.False, "down after " + facts.Hits[range] + " hits");
        }

        [TestCaseSource(nameof(Guns))]
        public void AtTheHeadToo(string id)
        {
            GunFacts facts = GunFacts.For(id);
            Bot him = arena.Bot;
            for (int hit = 1; hit <= facts.HeadHits; hit++)
            {
                Assert.That(him.Alive, Is.True, "he stands before hit " + hit);
                Shoot(him, facts.Def, "head", GunFacts.DISTANCES[0]);
            }
            Assert.That(him.Alive, Is.False, "down after " + facts.HeadHits + " hits");
        }
    }
}
