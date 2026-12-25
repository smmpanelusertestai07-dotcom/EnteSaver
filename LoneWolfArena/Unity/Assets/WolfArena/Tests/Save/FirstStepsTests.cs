// The profile's own keys of a player's first evenings (GameState.First.cs): the led first round comes once, before the first match,
// and never to somebody who has played; the day of the first win is written down once.
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    public class FirstStepsTests
    {
        static GameState Load(MemoryFiles files)
        {
            CarryOver.ResetForTests();
            return ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
        }

        [Test]
        public void TheLessonIsDueOnceBeforeTheFirstMatch()
        {
            var files = new MemoryFiles();
            GameState gs = Load(files);
            Assert.That(gs.LessonDue(), Is.True, "a new player");
            Assert.That(gs.Profile.Has("lesson_done"), Is.False, "the profile is the one it always was");
            gs.FinishLesson();
            Assert.That(gs.LessonDue(), Is.False);

            GameState again = Load(files);
            Assert.That(again.ProfileVerified && !again.ProfileReadOnly, Is.True, "signed with it");
            Assert.That(again.LessonDue(), Is.False, "after a restart");
            Assert.That(again.Profile.Get("lesson_done"), Is.EqualTo(true));
            Assert.That(again.Profile.Get("matches"), Is.EqualTo(0L), "no match was played");
        }

        [Test]
        public void WhoHasPlayedNeverMeetsIt()
        {
            var files = new MemoryFiles();
            GameState gs = Load(files);
            gs.CountMatch();
            Assert.That(gs.LessonDue(), Is.False);
            Assert.That(Load(files).LessonDue(), Is.False, "after a restart");
        }

        [TestCase(false)]
        [TestCase(1L)]
        [TestCase("true")]
        [TestCase(null)]
        public void WhatIsNoYesGoesFromTheProfile(object saved)
        {
            GameState gs = Load(new MemoryFiles());
            gs.Profile["lesson_done"] = saved;
            Assert.That(gs.LessonDue(), Is.True);
            gs.SanitizeProfile();
            Assert.That(gs.Profile.Has("lesson_done"), Is.False);
        }

        static GDict Match(bool won) => new GDict
        {
            ["mode_id"] = "lonewolf", ["won"] = won, ["kills"] = 1L, ["damage"] = 0L, ["score_player"] = won ? 5L : 0L, ["score_bot"] = 1L,
            ["headshots"] = 0L, ["xp"] = 0L, ["enemy"] = "Rex", ["enemy_id"] = "",
        };

        [Test]
        public void TheFirstWinIsWrittenDownOnce()
        {
            var files = new MemoryFiles();
            GameState gs = Load(files);
            GDict lost = Match(false), won = Match(true), again = Match(true);
            gs.Today();                                 // (the lobby's card)
            gs.CountMatch();
            gs.RecordMatch(lost);
            Assert.That((gs.FirstWin(), lost.Has("first_win")), Is.EqualTo((0L, false)));
            gs.CountMatch();
            gs.RecordMatch(won);
            long day = gs.FirstWin();
            Assert.That(day, Is.GreaterThan(0L));
            Assert.That(won.Get("first_win"), Is.EqualTo(true), "a word for the results page");
            GameState later = Load(files);
            Assert.That(later.FirstWin(), Is.EqualTo(day), "after a restart");
            later.CountMatch();
            later.RecordMatch(again);
            Assert.That((later.FirstWin(), again.Has("first_win")), Is.EqualTo((day, false)));
        }

        [Test]
        public void AProfileThatNeverStoodInTheLobbyKeepsTheKeysItHas()
        {
            GameState gs = Load(new MemoryFiles());
            GDict won = Match(true);
            gs.RecordMatch(won);
            Assert.That((gs.Profile.Has("first_win"), won.Has("first_win")), Is.EqualTo((false, false)));
        }

        [Test]
        public void AProfileThatHadWinsBeforeHasNoDayForTheFirst()
        {
            GameState gs = Load(new MemoryFiles());
            gs.Today();
            gs.Profile["wins"] = 7L;
            GDict won = Match(true);
            gs.RecordMatch(won);
            Assert.That((gs.FirstWin(), won.Has("first_win")), Is.EqualTo((0L, false)));
        }

        [TestCase("soon")]
        [TestCase(-5L)]
        [TestCase(null)]
        public void ADayThatIsNoneGoesFromTheProfile(object saved)
        {
            GameState gs = Load(new MemoryFiles());
            gs.Profile["first_win"] = saved;
            Assert.That(gs.FirstWin(), Is.Zero);
            gs.SanitizeProfile();
            Assert.That(gs.Profile.Has("first_win"), Is.False);
        }
    }
}
