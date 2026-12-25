// The profile's own keys of a player's first evenings (GameState.First.cs): the led first round comes once, before the first match,
// and never to somebody who has played.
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
    }
}
