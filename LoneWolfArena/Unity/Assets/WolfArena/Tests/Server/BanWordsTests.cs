// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the ban notice's words (Server/BanWords.cs, new in
// Unity: OWNER CHANGE 15 Dec): the WHY line of every reason code, the end in India's clock whatever the phone's zone
// and language, FOR GOOD.
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class BanWordsTests
    {
        // (unix seconds, UTC)
        const long DEC18_1600 = 1797609600;     // 2026-12-18 16:00 UTC = 21:30 IST
        const long DEC18_1829 = 1797618540;     // 2026-12-18 18:29 UTC = 23:59 IST, the 18th
        const long DEC18_1830 = 1797618600;     // 2026-12-18 18:30 UTC = 00:00 IST, the 19th
        const long DEC18_1831 = 1797618660;     // 2026-12-18 18:31 UTC = 00:01 IST, the 19th
        const long DEC18_0630 = 1797575400;     // 2026-12-18 06:30 UTC = 12:00 IST (noon)
        const long JAN04_2005 = 1799093100;     // 2027-01-04 20:05 UTC = 01:35 IST, the 5th of January
        const long DEC31_182959 = 1798741799;   // 2026-12-31 18:29:59 UTC = 23:59:59 IST, the 31st
        const long DEC31_1830 = 1798741800;     // 2026-12-31 18:30 UTC = 00:00 IST, 1 January 2027

        [Test]
        public void Until_Is_Indias_Clock_In_Words()
        {
            Assert.That(BanWords.Until(DEC18_1600), Is.EqualTo("UNTIL 18 DEC 2026, 9:30 PM IST"));
            Assert.That(BanWords.Until(DEC18_0630), Is.EqualTo("UNTIL 18 DEC 2026, 12:00 PM IST"));
            Assert.That(BanWords.Until(JAN04_2005), Is.EqualTo("UNTIL 5 JAN 2027, 1:35 AM IST"));
        }

        [Test]
        public void A_Minute_Either_Side_Of_Midnight_In_India_Falls_On_Two_Days()
        {
            Assert.That(BanWords.Until(DEC18_1829), Is.EqualTo("UNTIL 18 DEC 2026, 11:59 PM IST"));
            Assert.That(BanWords.Until(DEC18_1830), Is.EqualTo("UNTIL 19 DEC 2026, 12:00 AM IST"));
            Assert.That(BanWords.Until(DEC18_1831), Is.EqualTo("UNTIL 19 DEC 2026, 12:01 AM IST"));
            Assert.That(BanWords.Until(DEC31_182959), Is.EqualTo("UNTIL 31 DEC 2026, 11:59 PM IST"));
            Assert.That(BanWords.Until(DEC31_1830), Is.EqualTo("UNTIL 1 JAN 2027, 12:00 AM IST"));
        }

        [Test]
        public void No_End_Is_For_Good()
        {
            Assert.That(BanWords.Until(0), Is.EqualTo("FOR GOOD"));
            Assert.That(BanWords.Until(-1), Is.EqualTo("FOR GOOD"));
        }

        [Test]
        public void The_Months_And_Digits_Do_Not_Follow_The_Phones_Language()
        {
            CultureInfo was = Thread.CurrentThread.CurrentCulture;
            try
            {
                foreach (string name in new[] { "de-DE", "tr-TR", "fr-FR" })
                {
                    Thread.CurrentThread.CurrentCulture = new CultureInfo(name);
                    Assert.That(BanWords.Until(DEC18_1600), Is.EqualTo("UNTIL 18 DEC 2026, 9:30 PM IST"), name);
                    Assert.That(BanWords.Until(JAN04_2005), Is.EqualTo("UNTIL 5 JAN 2027, 1:35 AM IST"), name);
                }
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = was;
            }
        }

        [Test]
        public void Every_Reason_Has_Its_Line()
        {
            Assert.That(BanWords.Why("aim"), Is.EqualTo("AIM HELP WAS FOUND IN YOUR MATCHES."));
            Assert.That(BanWords.Why("tamper"), Is.EqualTo("YOUR GAME SENT MATCH DATA THAT AN UNCHANGED GAME NEVER SENDS."));
            Assert.That(BanWords.Why("cheat"), Is.EqualTo("CHEATING."));
            Assert.That(BanWords.Why("abuse_chat"), Is.EqualTo("ABUSIVE CHAT."));
            Assert.That(BanWords.Why("abuse_voice"), Is.EqualTo("ABUSIVE VOICE CHAT."));
            Assert.That(BanWords.Why("name"), Is.EqualTo("AN OFFENSIVE NAME."));
            Assert.That(BanWords.Why("leaving"), Is.EqualTo("LEAVING MATCHES AGAIN AND AGAIN."));
            Assert.That(BanWords.Why("other"), Is.EqualTo("BREAKING THE GAME'S RULES."));
            // every report reason the owner bans for has a line of its own but "other"
            foreach (KeyValuePair<string, string> r in ReportRules.REASONS)
                Assert.That(BanWords.WHY.ContainsKey(r.Key), Is.True, r.Key);
        }

        [Test]
        public void A_Missing_Or_Unknown_Reason_Is_The_Rules_Line()
        {
            Assert.That(BanWords.Why(null), Is.EqualTo(BanWords.RULES_LINE));
            Assert.That(BanWords.Why(""), Is.EqualTo(BanWords.RULES_LINE));
            Assert.That(BanWords.Why("speed"), Is.EqualTo(BanWords.RULES_LINE));
            Assert.That(BanWords.Why("AIM"), Is.EqualTo(BanWords.RULES_LINE), "codes are exact");
        }

        [Test]
        public void The_Notice_Reads_Why_Until_Training()
        {
            Assert.That(BanWords.TITLE, Is.EqualTo("ONLINE MATCHES ARE OFF FOR YOUR ACCOUNT"));
            Assert.That(BanWords.Lines(DEC18_1600, "aim"), Is.EqualTo(new[]
            {
                "AIM HELP WAS FOUND IN YOUR MATCHES.", "UNTIL 18 DEC 2026, 9:30 PM IST", "TRAINING STILL WORKS.",
            }));
            Assert.That(BanWords.Lines(0, "x"), Is.EqualTo(new[] { "BREAKING THE GAME'S RULES.", "FOR GOOD", "TRAINING STILL WORKS." }));
            foreach (string line in BanWords.Lines(0, "cheat"))
            {
                Assert.That(line, Does.Not.Contain("HELP"));
                Assert.That(line, Does.Not.Contain("APPEAL"));
            }
        }
    }
}
