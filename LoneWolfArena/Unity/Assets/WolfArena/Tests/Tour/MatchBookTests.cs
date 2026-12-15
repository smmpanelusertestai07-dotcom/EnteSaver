// The qa lane (STEP 4): MatchBook's unit tests, MATCH LAB's numbers (tests/match_lab.gd pin 0f78631): the shots of each
// press family (the finishing shots on a knocked enemy apart), the time to kill and to be killed (over a life and over
// the last fight, and the HP that fight began at), the rounds, and a match's row as JSON.stringify writes it (GDScript's
// types: ints and floats spelled as Godot spells them). Engine-free: dotnet runs them (also under de-DE), Unity too.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class MatchBookTests
    {
        static GDict Fam(MatchBook book, string fam) => (GDict)book.Fam[fam];

        static long N(GDict row, string key) => GV.Int(row[key]);

        static double Never() => throw new AssertionException("the HP is read only where Godot reads it");

        [Test]
        public void AFamilysRowIsMadeWhenFirstUsed()
        {
            var book = new MatchBook();
            GDict none = book.FamRow("");
            Assert.That(book.Fam.Keys(), Is.EqualTo(new[] { "none" }), "the shots before any press");
            Assert.That(none.Keys(), Is.EqualTo(new[] { "presses", "shots", "hits", "heads", "head1", "down_shots" }));
            foreach (KeyValuePair<string, object> kv in none)
                Assert.That(kv.Value, Is.EqualTo(0L).And.TypeOf<long>(), kv.Key);
            Assert.That(book.FamRow("none"), Is.SameAs(none));
        }

        [Test]
        public void EachShotCountsForItsPress()
        {
            var book = new MatchBook();
            book.PressStarted("burst");
            book.OnHit(5, "bot", false, 40.0, true, () => 160.0);
            book.OnHit(5, "bot", false, 12.0, false, Never);   // (a second pellet of the same shot: the fight began already)
            book.OnFired();
            book.OnFired();                                    // a miss
            Assert.That(book.PressShots, Is.EqualTo(2));
            Assert.That(book.PressHeads, Is.EqualTo(1));
            book.PressEnded();
            book.PressStarted("burst");
            book.OnHit(8, "bot", false, 20.0, false, Never);
            book.OnFired();
            book.PressEnded();
            GDict burst = Fam(book, "burst");
            Assert.That(N(burst, "presses"), Is.EqualTo(2));
            Assert.That(N(burst, "shots"), Is.EqualTo(3));
            Assert.That(N(burst, "hits"), Is.EqualTo(2));
            Assert.That(N(burst, "heads"), Is.EqualTo(1));
            Assert.That(N(burst, "head1"), Is.EqualTo(1), "one press with a head hit");
            Assert.That(N(burst, "down_shots"), Is.EqualTo(0));
            Assert.That(book.PressShots, Is.EqualTo(1));
            Assert.That(book.PressHeads, Is.EqualTo(0));
        }

        [Test]
        public void TheShotsThatOnlyFinishAKnockedEnemyAreApart()
        {
            var book = new MatchBook();
            book.PressStarted("spray");
            book.OnFoeDown(30, "bot", false, false, () => "ar", () => 1.0, () => true);   // knocked by a teammate at tick 30
            book.OnHit(40, "bot", true, 25.0, false, Never);
            book.OnFired();
            GDict spray = Fam(book, "spray");
            Assert.That(N(spray, "down_shots"), Is.EqualTo(1));
            Assert.That(N(spray, "shots"), Is.EqualTo(0));
            Assert.That(book.PressShots, Is.EqualTo(1), "the press's own count has every shot");
            // a shot that knocks it this very tick and hits it: a hit
            book.OnFoeDown(50, "bot2", false, false, () => "ar", () => 1.0, () => true);
            book.OnHit(50, "bot2", true, 25.0, false, () => 0.0);
            book.OnFired();
            Assert.That(N(spray, "shots"), Is.EqualTo(1));
            Assert.That(N(spray, "hits"), Is.EqualTo(1));
            Assert.That(N(spray, "down_shots"), Is.EqualTo(1));
        }

        [Test]
        public void TheTimeToKillIsOverTheLifeAndTheLastFight()
        {
            var book = new MatchBook();
            book.RoundBegins(0, new long[] { 0, 0 });
            // the first fight: its HP as the tick began (the damage lands before the hit is reported)
            book.OnFoeHurt(100, "bot", true, () => false, 30.0, () => 170.0);
            book.OnFoeHurt(100, "bot", true, () => false, 30.0, Never);   // (the same tick: kept)
            book.OnHit(100, "bot", false, 60.0, false, Never);
            book.OnHit(130, "bot", false, 30.0, false, Never);
            // broken off, taken up again 5 s later (no damage report this tick: its HP now and the hit's damage)
            book.OnHit(430, "bot", false, 30.0, true, () => 80.0);
            book.OnFoeDown(460, "bot", true, true, () => "smg", () => 12.34, () => false);
            Assert.That(book.Ttk.Count, Is.EqualTo(1));
            Assert.That(GodotJson.Stringify(book.Ttk[0]),
                Is.EqualTo("{\"d\":12.3,\"fight\":0.5,\"gun\":\"smg\",\"head\":true,\"hp0\":110.0,\"knock\":false,\"s\":6.0}"));
            // its next life: downed by the player in a fight the downing shot starts
            book.OnHit(1000, "bot", false, 40.0, false, () => 160.0);
            book.OnFoeHurt(1400, "bot", true, () => false, 200.0, () => 0.0);
            book.OnFoeDown(1400, "bot", true, false, () => "sniper", () => 30.0, () => false);
            Assert.That(GodotJson.Stringify(book.Ttk[1]),
                Is.EqualTo("{\"d\":30.0,\"fight\":0.0,\"gun\":\"sniper\",\"head\":false,\"hp0\":200.0,\"knock\":false,\"s\":6.667}"));
            // downed by someone else: no time; downed by the player without a hit of its own: none either
            book.OnHit(2000, "bot", false, 40.0, false, () => 160.0);
            book.OnFoeDown(2010, "bot", false, false, () => "ar", () => 1.0, () => false);
            book.OnFoeDown(2500, "bot", true, false, () => "ar", () => 1.0, () => false);
            Assert.That(book.Ttk.Count, Is.EqualTo(2));
        }

        [Test]
        public void ADownWithoutTheFightsHpHasNone()
        {
            var book = new MatchBook();
            book.OnHit(100, "bot", false, 60.0, false, () => 140.0);
            book.OnFoeDown(400, "bot", true, false, () => "ar", () => 5.0, () => true);   // 5 s later, no damage seen this tick
            Assert.That(GodotJson.Stringify(book.Ttk[0]),
                Is.EqualTo("{\"d\":5.0,\"fight\":0.0,\"gun\":\"ar\",\"head\":false,\"hp0\":-1.0,\"knock\":true,\"s\":5.0}"));
        }

        [Test]
        public void AnEnemyRevivedStartsANewLife()
        {
            var book = new MatchBook();
            book.OnHit(100, "bot", false, 60.0, false, () => 140.0);
            book.OnFoeRevived("bot");
            book.OnHit(160, "bot", false, 60.0, false, Never);
            book.OnFoeDown(220, "bot", true, false, () => "ar", () => 5.0, () => false);
            Assert.That(GV.Float(((GDict)book.Ttk[0])["s"]), Is.EqualTo(1.0), "from its first hit after the revive");
            Assert.That(GV.Float(((GDict)book.Ttk[0])["fight"]), Is.EqualTo(2.0), "the fight goes on");
        }

        [Test]
        public void TheTimeToBeKilledIsOverTheDamageTaken()
        {
            var book = new MatchBook();
            Assert.That(book.OnHurt(10, 0.0, true, false, Never), Is.False, "no damage");
            Assert.That(book.OnHurt(10, 20.0, false, false, Never), Is.False, "its own (or no attacker's)");
            Assert.That(book.OnHurt(10, 20.0, true, true, Never), Is.False, "knocked: its going down was counted");
            Assert.That(book.HurtSince, Is.EqualTo(-1));
            Assert.That(book.OnHurt(50, 40.0, true, false, () => 160.0), Is.True);
            Assert.That(book.OnHurt(80, 30.0, true, false, Never), Is.True);
            Assert.That(book.HurtSince, Is.EqualTo(50));
            Assert.That(book.HurtFight, Is.EqualTo(50));
            Assert.That(book.HurtHp, Is.EqualTo(200.0));
            book.OnPlayerDown(90, true, true, () => "ar");
            Assert.That(GodotJson.Stringify(book.Ttd[0]), Is.EqualTo("{\"fight\":0.667,\"gun\":\"ar\",\"head\":true,\"hp0\":200.0,\"s\":0.667}"));
            Assert.That(book.HurtSince, Is.EqualTo(-1));
            // the next life: hurt, then finished more than FIGHT_GAP_S later (a new fight: no HP for it)
            book.OnHurt(500, 40.0, true, false, () => 120.0);
            book.OnPlayerDown(800, true, false, () => "smg");
            Assert.That(GodotJson.Stringify(book.Ttd[1]), Is.EqualTo("{\"fight\":0.0,\"gun\":\"smg\",\"head\":false,\"hp0\":-1.0,\"s\":5.0}"));
            // downed by nobody's hand (the zone) or without damage taken: none
            book.OnHurt(900, 40.0, true, false, () => 100.0);
            book.OnPlayerDown(910, false, false, () => "");
            book.OnPlayerDown(920, true, false, () => "ar");
            Assert.That(book.Ttd.Count, Is.EqualTo(2));
            book.OnHurt(1000, 40.0, true, false, Never);
            book.OnPlayerRevived();
            Assert.That(book.HurtSince, Is.EqualTo(-1));
        }

        [Test]
        public void ARoundsEntryHasItsLengthWinnerAndGuns()
        {
            var book = new MatchBook();
            book.RoundBegins(600, new long[] { 0, 1 });
            book.RoundEnds(2, 600 + 3606, new long[] { 1, 1 }, "smg", new List<object> { "ar", "sniper" }, true);
            Assert.That(GodotJson.Stringify(book.Rounds[0]),
                Is.EqualTo("{\"alive\":true,\"foes\":[\"ar\",\"sniper\"],\"gun\":\"smg\",\"round\":2,\"s\":60.1,\"won\":1}"));
        }

        [Test]
        public void TheRowIsWrittenAsGodotWritesIt()
        {
            var book = new MatchBook();
            book.PressStarted("flick");
            book.OnHit(10, "bot", false, 30.0, true, () => 170.0);
            book.OnFired();
            book.PressEnded();
            GDict allies = MatchBook.Side();
            GDict enemies = MatchBook.Side();
            MatchBook.AddTo(enemies, 12, 5, 1, 99.5);
            MatchBook.AddTo(enemies, 3, 1, 0, 10.0);
            GDict row = book.Row("solo", 1, "", 0, true, 61.25, 60.0, new long[] { 2, 0 }, MatchBook.PlayerRow(1, 1, 1, 30.4, 2, 0, 0, 120.5, 0.0),
                allies, enemies);
            Assert.That(MatchLabRules.JsonLine(row), Is.EqualTo(
                "{\"all\":{\"down_shots\":0,\"head1\":1,\"heads\":1,\"hits\":1,\"presses\":1,\"shots\":1}," +
                "\"allies\":{\"damage\":0.0,\"heads\":0,\"hits\":0,\"shots\":0}," +
                "\"ended\":true," +
                "\"enemies\":{\"damage\":109.5,\"heads\":1,\"hits\":6,\"shots\":15}," +
                "\"fam\":{\"flick\":{\"down_shots\":0,\"head1\":1,\"heads\":1,\"hits\":1,\"presses\":1,\"shots\":1}}," +
                "\"game_s\":61.3,\"gun\":\"\",\"level\":1,\"match\":0,\"mode\":\"solo\"," +
                "\"player\":{\"damage\":30,\"heads\":1,\"healed\":0,\"hits\":1,\"kills\":2,\"knocks\":0,\"revives\":0,\"shots\":1,\"taken\":121}," +
                "\"rounds\":[],\"score\":[2,0],\"speed\":1.02,\"ttd\":[],\"ttk\":[],\"wall_s\":60.0,\"won\":true}"));
            // the row is a copy: the numbers going on do not change it
            book.PressStarted("flick");
            book.OnFired();
            Assert.That(GV.Int(((GDict)((GDict)row["fam"])["flick"])["shots"]), Is.EqualTo(1));
        }

        [Test]
        public void AMatchsStartForgetsTheLastOnesNumbers()
        {
            var book = new MatchBook();
            book.PressStarted("spray");
            book.OnHit(10, "bot", false, 30.0, false, () => 170.0);
            book.OnFired();
            book.OnHurt(20, 30.0, true, false, () => 170.0);
            book.RoundEnds(1, 100, new long[] { 1, 0 }, "ar", new List<object>(), true);
            book.Reset();
            Assert.That(book.Fam.Count, Is.EqualTo(0));
            Assert.That(book.Family, Is.EqualTo(""));
            Assert.That(book.Rounds, Is.Empty);
            Assert.That(book.HurtSince, Is.EqualTo(-1));
            Assert.That(book.HurtLast, Is.EqualTo(MatchLabRules.LONG_AGO));
            Assert.That(book.HurtHp, Is.EqualTo(MatchLabRules.MAX_HP));
            book.OnFoeDown(30, "bot", true, false, () => "ar", () => 1.0, () => false);
            Assert.That(book.Ttk, Is.Empty, "its hits were the last match's");
        }
    }
}
