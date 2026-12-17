// unity/sp-start, tests only: Assets/WolfArena/Tests/Game.Online/OnlineRematchTogetherTests.cs (PlayMode,
// WolfArena.Game.Online.Tests). OnlineRematch.Together, PLAY AGAIN TOGETHER on a group's results: the group as the results
// show (OnlineRematch.GroupNow: the app's, App/MatchmakeHooks.cs InLobbyGroup), unless the results' maker set it.
using System;
using NUnit.Framework;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineRematchTogetherTests
    {
        Func<bool> was;

        [SetUp]
        public void KeepTheAppsHook() => was = OnlineRematch.GroupNow;

        [TearDown]
        public void PutItBack() => OnlineRematch.GroupNow = was;

        [Test]
        public void TogetherIsTheGroupAsTheResultsShowUnlessSet()
        {
            bool group = false;
            OnlineRematch.GroupNow = () => group;
            var r = new OnlineRematch(null);
            Assert.That(r.Together, Is.False, "no group: PLAY AGAIN alone");
            group = true;
            Assert.That(r.Together, Is.True, "read as the results show: the group then");
            r.Together = false;
            Assert.That(r.Together, Is.False, "set: as set");
            r.Together = true;
            group = false;
            Assert.That(r.Together, Is.True);
            OnlineRematch.GroupNow = null;
            Assert.That(new OnlineRematch(null).Together, Is.False, "nothing says it: PLAY AGAIN alone");
        }
    }
}
