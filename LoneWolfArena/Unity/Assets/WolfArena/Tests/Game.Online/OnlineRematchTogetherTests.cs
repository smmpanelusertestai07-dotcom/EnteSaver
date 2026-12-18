// unity/sp-start, tests only: Assets/WolfArena/Tests/Game.Online/OnlineRematchTogetherTests.cs (PlayMode,
// WolfArena.Game.Online.Tests). OnlineRematch.Together, PLAY AGAIN TOGETHER on a group's results: asked of the match the
// results are for (OnlineRematch.GroupMatch: the app's, App/MatchmakeHooks.cs GroupsMatch: where its seat came from),
// unless the results' maker set it.
using System;
using NUnit.Framework;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineRematchTogetherTests
    {
        Func<OnlineMatch, bool> was;

        [SetUp]
        public void KeepTheAppsHook() => was = OnlineRematch.GroupMatch;

        [TearDown]
        public void PutItBack() => OnlineRematch.GroupMatch = was;

        [Test]
        public void TogetherIsAskedOfTheMatchUnlessSet()
        {
            bool group = false;
            int asked = 0;
            OnlineRematch.GroupMatch = m =>
            {
                asked++;
                Assert.That(m, Is.Null, "the match the results are for (none here)");
                return group;
            };
            var r = new OnlineRematch(null);
            Assert.That(r.Together, Is.False, "not the group's match: PLAY AGAIN alone");
            group = true;
            Assert.That(r.Together, Is.True, "the group's match: PLAY AGAIN TOGETHER");
            Assert.That(asked, Is.EqualTo(2), "asked as the results show it");
            r.Together = false;
            Assert.That(r.Together, Is.False, "set: as set");
            r.Together = true;
            group = false;
            Assert.That(r.Together, Is.True);
            Assert.That(asked, Is.EqualTo(2), "set: not asked");
            OnlineRematch.GroupMatch = null;
            Assert.That(new OnlineRematch(null).Together, Is.False, "nothing says it: PLAY AGAIN alone");
        }
    }
}
