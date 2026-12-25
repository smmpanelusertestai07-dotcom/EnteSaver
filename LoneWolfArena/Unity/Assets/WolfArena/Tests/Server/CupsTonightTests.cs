// The lobby's word about the next cup (CupsTonight.cs): which one it names and what stands there. Engine-free.
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    public class CupsTonightTests
    {
        const long MIN = 60000, HOUR = 60 * MIN, DAY = 24 * HOUR;
        /// Friday 1 January 2027, 10:00 PM in India.
        const long FRIDAY = 1798821000000;

        static CupCard Cup(string name, long start, int n = 0, string me = "", int entry = 0, string phase = CupsRules.SIGN, int most = 8) =>
            new CupCard { Cid = name, Name = name, Start = start, Players = n, Me = me, Entry = entry, Phase = phase, Least = 4, Most = most };

        static string Name(long now, bool paid, params CupCard[] cups) => CupsTonight.Of(cups, now, paid)?.Name;

        [Test]
        public void ItIsTheNextOneToBeginThatStillTakesPlayers()
        {
            CupCard a = Cup("A", FRIDAY), b = Cup("B", FRIDAY + DAY), c = Cup("C", FRIDAY + 2 * DAY);
            Assert.AreEqual("A", Name(FRIDAY - 6 * MIN, false, c, a, b));
            Assert.AreEqual("B", Name(FRIDAY - 5 * MIN, false, c, a, b), "its check-in is closed");
            Assert.AreEqual("B", Name(FRIDAY + MIN, false, c, a, b));
            Assert.IsNull(Name(FRIDAY + 3 * DAY, false, c, a, b));
            Assert.IsNull(CupsTonight.Of(null, FRIDAY, true));
            Assert.IsNull(CupsTonight.Of(new List<CupCard>(), FRIDAY, true));
            foreach (string over in new[] { CupsRules.RUN, CupsRules.DONE, CupsRules.PAID, CupsRules.OFF })
                Assert.IsNull(Name(FRIDAY - HOUR, true, Cup("A", FRIDAY, phase: over)), over);
        }

        [Test]
        public void HisOwnIsNamedUntilItBegins()
        {
            Assert.AreEqual("A", Name(FRIDAY - 2 * MIN, false, Cup("A", FRIDAY, 5, CupsRules.IN, 0, CupsRules.SET), Cup("B", FRIDAY + DAY)));
            Assert.AreEqual("B", Name(FRIDAY, false, Cup("A", FRIDAY, 5, CupsRules.IN, 0, CupsRules.SET), Cup("B", FRIDAY + DAY)));
        }

        [Test]
        public void OneWithAnEntryOnlyWhereTheGameShowsThem()
        {
            CupCard paid = Cup("PAID", FRIDAY, entry: 20), free = Cup("FREE", FRIDAY + DAY);
            Assert.AreEqual("PAID", Name(FRIDAY - HOUR, true, paid, free));
            Assert.AreEqual("FREE", Name(FRIDAY - HOUR, false, paid, free));
            paid.Me = CupsRules.IN;
            Assert.AreEqual("PAID", Name(FRIDAY - HOUR, false, paid, free));
        }

        [Test]
        public void TonightTomorrowOrTheDay()
        {
            string When(long start, long now) => CupsTonight.When(Cup("A", start), now);
            Assert.AreEqual("TONIGHT 10:00 PM", When(FRIDAY, FRIDAY - 22 * HOUR), "from midnight on");
            Assert.AreEqual("TOMORROW 10:00 PM", When(FRIDAY, FRIDAY - 22 * HOUR - 1000));
            Assert.AreEqual("TOMORROW 10:00 PM", When(FRIDAY + DAY, FRIDAY + MIN));
            Assert.AreEqual("SUNDAY 9:00 PM", When(FRIDAY + 2 * DAY - HOUR, FRIDAY));
            Assert.AreEqual("TODAY 4:59 PM", When(FRIDAY - 5 * HOUR - MIN, FRIDAY - 8 * HOUR));
            Assert.AreEqual("TONIGHT 5:00 PM", When(FRIDAY - 5 * HOUR, FRIDAY - 8 * HOUR));
            Assert.AreEqual("THURSDAY 10:00 PM", When(FRIDAY + 6 * DAY, FRIDAY));
            Assert.AreEqual("FRI 8 JAN 10:00 PM", When(FRIDAY + 7 * DAY, FRIDAY));
        }

        [Test]
        public void WhatItCostsAndHowManyAreIn()
        {
            Assert.AreEqual("FREE", CupsTonight.Price(Cup("A", FRIDAY)));
            Assert.AreEqual("20 COINS", CupsTonight.Price(Cup("A", FRIDAY, entry: 20)));
            Assert.AreEqual("SIGN UP", CupsTonight.In(Cup("A", FRIDAY)));
            Assert.AreEqual("7 IN", CupsTonight.In(Cup("A", FRIDAY, 7)));
            Assert.AreEqual("FULL", CupsTonight.In(Cup("A", FRIDAY, 8)));
            Assert.AreEqual("YOU'RE IN", CupsTonight.In(Cup("A", FRIDAY, 8, CupsRules.IN)));
            Assert.AreEqual("YOU WAIT", CupsTonight.In(Cup("A", FRIDAY, 8, CupsRules.WAIT)));
        }
    }
}
