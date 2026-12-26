// The bots' emotes after a round (Core.Rules/Character/BotEmotes.cs): sometimes one, more often an answer, every one of the
// eight possible, soon after, and the same dice give the same again.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Core.Rules.Tests
{
    public class BotEmotesTests
    {
        const int Rounds = 4000;

        [Test]
        public void AfterARoundSometimesOne()
        {
            var bot = new BotEmotes(7);
            var seen = new HashSet<int>();
            int made = 0;
            for (int i = 0; i < Rounds; i++)
            {
                int e = bot.AfterRound(out double s);
                Assert.That(s, Is.InRange(BotEmotes.SOONEST, BotEmotes.SOONEST + BotEmotes.SPREAD));
                if (e == Emotes.None)
                    continue;
                Assert.That(Emotes.Known(e), Is.True);
                seen.Add(e);
                made++;
            }
            Assert.That(made / (double)Rounds, Is.EqualTo(BotEmotes.AFTER_ROUND).Within(0.03));
            Assert.That(seen.Count, Is.GreaterThanOrEqualTo(5));
        }

        [Test]
        public void HeAnswersMostOfThem()
        {
            var bot = new BotEmotes(11);
            var seen = new HashSet<int>();
            for (int to = 0; to < Emotes.Count; to++)
            {
                int made = 0;
                for (int i = 0; i < Rounds; i++)
                {
                    int e = bot.Answer(to, out _);
                    if (e == Emotes.None)
                        continue;
                    seen.Add(e);
                    made++;
                }
                Assert.That(made / (double)Rounds, Is.EqualTo(BotEmotes.ANSWERS).Within(0.03), Emotes.Name(to));
            }
            Assert.That(seen.Count, Is.EqualTo(Emotes.Count), "each of them is an answer to something");
            Assert.That(bot.Answer(99, out _), Is.EqualTo(Emotes.None));
            Assert.That(bot.Answer(Emotes.None, out _), Is.EqualTo(Emotes.None));
        }

        [Test]
        public void TheSameDiceGiveTheSame()
        {
            BotEmotes a = new BotEmotes(3), b = new BotEmotes(3);
            for (int i = 0; i < 200; i++)
            {
                Assert.That(a.AfterRound(out double s), Is.EqualTo(b.AfterRound(out double t)));
                Assert.That(s, Is.EqualTo(t));
            }
            Assert.That(new BotEmotes(0).AfterRound(out double _), Is.InRange(-1, Emotes.Count - 1), "any seed will do");
        }
    }
}
