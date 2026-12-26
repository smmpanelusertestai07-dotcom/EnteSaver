// The profile's "bot_rounds" (this game's own key): the rounds a new player has won against bots and the level he picked himself,
// saved and signed, there again after a restart; none in the profile of a player it says nothing about.
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Save.Tests
{
    public class BotStepsSaveTests
    {
        const string KEY = "bot_rounds";

        static GameState Loaded(MemoryFiles files)
        {
            CarryOver.ResetForTests();
            GameState gs = ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
            gs.LoadAll();                   // (the settings too)
            return gs;
        }

        [Test]
        public void TheRoundsWonAreKept()
        {
            var files = new MemoryFiles();
            GameState gs = Loaded(files);
            Assert.That(gs.Profile.Has(KEY), Is.False, "a new profile is the one it always was");
            Assert.That(gs.FirstBot() && gs.OnFirstSteps() && gs.BotLevel() == 0, Is.True, "a new player: the first bot");
            gs.CountBotRound();
            gs.CountBotRound();
            GameState again = Loaded(files);
            Assert.That(again.ProfileVerified && !again.ProfileReadOnly, Is.True, "signed with it");
            Assert.That(again.Profile[KEY], Is.EqualTo(2L), "after a restart");
            Assert.That(again.FirstBot(), Is.True);
            again.CountBotRound();
            Assert.That(again.FirstBot(), Is.False, "three rounds won");
            Assert.That(again.OnFirstSteps() && again.BotLevel() == 0, Is.True, "EASY until the first match won");
            again.CountBotRound();
            Assert.That(again.Profile[KEY], Is.EqualTo(BotLadder.FIRST_ROUNDS), "it counts no further");
            again.CountMatch("training");
            again.RecordMatch(new GDict { { "won", true }, { "mode_id", "training" } });
            Assert.That(again.OnFirstSteps(), Is.False);
            Assert.That(again.BotLevel(), Is.EqualTo(1), "the first match won: NORMAL, his setting");
        }

        [Test]
        public void WhoHasWonAMatchBeforeHasNoFirstSteps()
        {
            var files = new MemoryFiles();
            GameState gs = Loaded(files);
            gs.CountMatch("training");
            gs.RecordMatch(new GDict { { "won", true }, { "mode_id", "training" } });
            gs.CountBotRound();
            gs.PickBotLevel(2);
            Assert.That(gs.BotLevel(), Is.EqualTo(2));
            Assert.That(gs.Profile.Has(KEY), Is.False, "nothing to keep about him");
        }

        [Test]
        public void ALevelHePicksCountsFromThenOn([Values(0, 1, 2)] int level)
        {
            var files = new MemoryFiles();
            GameState gs = Loaded(files);
            gs.PickBotLevel(level);
            gs.SaveSettings();
            Assert.That(gs.Settings["difficulty"], Is.EqualTo((long)level));
            GameState again = Loaded(files);
            Assert.That(again.BotLevel(), Is.EqualTo(level), "after a restart too");
            Assert.That(again.FirstBot() || again.OnFirstSteps(), Is.False);
            again.CountBotRound();
            Assert.That(again.Profile[KEY], Is.EqualTo(BotLadder.PICKED));
        }

        [TestCase(-5L, 0L)]
        [TestCase(2L, 2L)]
        [TestCase(99L, BotLadder.PICKED)]
        [TestCase(2.9, 2L)]
        [TestCase("7", 0L)]
        [TestCase(null, 0L)]
        public void WhatIsNoCountReadsAsOne(object saved, long means)
        {
            GameState gs = Loaded(new MemoryFiles());
            gs.Profile[KEY] = saved;
            gs.SanitizeProfile();
            Assert.That(gs.Profile.Has(KEY), Is.EqualTo(means != 0L));
            if (means != 0L)
                Assert.That(gs.Profile[KEY], Is.EqualTo(means));
        }
    }
}
