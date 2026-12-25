// The profile's "emotes" (this game's own key): the wheel as the player laid it, saved at once and signed, there again after a
// restart; none in the profile while it is the game's own order; what is no wheel reads as one.
using NUnit.Framework;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Save.Tests
{
    public class EmoteWheelSaveTests
    {
        const string OWN = "wave come clap laugh salute dhol rain champion";

        static string Wheel(GameState gs) => EmoteWheel.Write(gs.EmoteWheelNow());

        [Test]
        public void TheWheelIsKeptAsItWasLaid()
        {
            var files = new MemoryFiles();
            GameState gs = ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
            Assert.That(Wheel(gs), Is.EqualTo(OWN));
            Assert.That(gs.Profile.Has("emotes"), Is.False, "the profile is the one it always was");
            Assert.That(gs.LayEmote(0, Emotes.Wave), Is.False, "it lies there");
            Assert.That(gs.Profile.Has("emotes"), Is.False);
            Assert.That(gs.LayEmote(0, Emotes.Dhol), Is.True);
            Assert.That(gs.LayEmote(9, Emotes.Dhol), Is.False);
            Assert.That(gs.LayEmote(1, 77), Is.False);
            Assert.That(Wheel(gs), Is.EqualTo("dhol come clap laugh salute wave rain champion"));

            CarryOver.ResetForTests();
            GameState again = ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
            Assert.That(again.ProfileVerified && !again.ProfileReadOnly, Is.True, "signed with it");
            Assert.That(Wheel(again), Is.EqualTo("dhol come clap laugh salute wave rain champion"), "after a restart");
            Assert.That(again.LayEmote(0, Emotes.Wave), Is.True);
            again = ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
            Assert.That(again.Profile.Has("emotes"), Is.False, "the game's own order again: the key goes with it");
        }

        [Test]
        public void TheEmoteAfterAWinIsKeptAsItWasChosen()
        {
            var files = new MemoryFiles();
            GameState gs = ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
            Assert.That(gs.VictoryEmoteNow(), Is.EqualTo(Emotes.Champion), "the game's own choice");
            Assert.That(gs.SetVictoryEmote(Emotes.Champion), Is.False, "it is that one");
            Assert.That(gs.Profile.Has("victory_emote"), Is.False, "the profile is the one it always was");
            Assert.That(gs.SetVictoryEmote(Emotes.Dhol), Is.True);
            GameState again = ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
            Assert.That(again.ProfileVerified && !again.ProfileReadOnly, Is.True, "signed with it");
            Assert.That(again.VictoryEmoteNow(), Is.EqualTo(Emotes.Dhol), "after a restart");
            Assert.That(again.SetVictoryEmote(Emotes.None), Is.True);
            again = ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
            Assert.That(again.VictoryEmoteNow(), Is.EqualTo(Emotes.None), "the cheer is a choice too");
            Assert.That(again.SetVictoryEmote(Emotes.Champion), Is.True);
            again = ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
            Assert.That(again.Profile.Has("victory_emote"), Is.False, "the game's own choice again: the key goes with it");
        }

        [TestCase("somersault")]
        [TestCase(5L)]
        [TestCase(null)]
        public void WhatIsNoEmoteReadsAsTheGamesChoice(object saved)
        {
            GameState gs = ProfileTests.Loaded(new MemoryFiles(), ProfileTests.TestGuard(null), null);
            gs.Profile["victory_emote"] = saved;
            Assert.That(gs.VictoryEmoteNow(), Is.EqualTo(Emotes.Champion));
            gs.SanitizeProfile();
            Assert.That(gs.Profile.Has("victory_emote"), Is.False);
        }

        [TestCase("dhol dhol 7 rain", "dhol wave come rain clap laugh salute champion")]
        [TestCase("", OWN)]
        [TestCase(5L, OWN)]
        [TestCase(null, OWN)]
        [TestCase("\u0000{}[]", OWN)]
        public void WhatIsNoWheelReadsAsOne(object saved, string means)
        {
            GameState gs = ProfileTests.Loaded(new MemoryFiles(), ProfileTests.TestGuard(null), null);
            gs.Profile["emotes"] = saved;
            Assert.That(Wheel(gs), Is.EqualTo(means));
            gs.SanitizeProfile();
            Assert.That(Wheel(gs), Is.EqualTo(means));
            Assert.That(gs.Profile.Has("emotes"), Is.EqualTo(means != OWN));
        }
    }
}
