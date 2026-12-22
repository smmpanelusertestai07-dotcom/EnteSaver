// rooms-search lane, tests only: Assets/WolfArena/Tests/Server/MatchMeetingTests.cs, assembly WolfArena.Server.Tests (dotnet
// and Unity). Whom the player may meet, as every ask for a seat says it (MatchMeeting.cs, MatchSearch): the BLOCKED list's
// ids with a quick match and a free custom room, DUEL CHALLENGES FROM and the friends with a quick match only (the friends
// only for FRIENDS); 50 ids at most and only account ids, as the server takes them (one more, or one that is none, and the
// whole ask is "bad"); as they are when the ask goes (a player blocked while the search waits); nothing with a paid
// room's ask and {leave: true}, in the fields MatchResume saves or in the log. That the server keeps two players apart with
// them: MatchSearchLocalTests (the real wa-api and match host).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    public class MatchMeetingTests
    {
        readonly List<GDict> asked = new List<GDict>();
        readonly List<Action<ServerReply>> pending = new List<Action<ServerReply>>();
        readonly TestLog log = new TestLog();
        GameState game;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            asked.Clear();
            pending.Clear();
            log.Lines.Clear();
            game = new GameState(new MemoryFiles(), new TestClock(), null, log);
            Services.Register(game);
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        MatchSearch NewSearch() => new MatchSearch((body, done) =>
        {
            asked.Add(body);
            pending.Add(done);
        }, () => "q1");

        static string Id(int i) => i.ToString("x32", CultureInfo.InvariantCulture);

        static List<object> Ids(params int[] of)
        {
            var ids = new List<object>();
            foreach (int i in of)
                ids.Add(Id(i));
            return ids;
        }

        GDict Quick()
        {
            NewSearch().Quick(1, 1, 2);
            return asked[asked.Count - 1];
        }

        GDict Ask(GDict fields)
        {
            NewSearch().Start(fields);
            return asked[asked.Count - 1];
        }

        [Test]
        public void ANewPlayersAskSaysNothingMore()
        {
            GDict ask = Quick();
            Assert.That(ask.Has("blocked") || ask.Has("challenges_from") || ask.Has("friends"), Is.False,
                "nobody blocked, DUEL CHALLENGES FROM = EVERYONE: the ask as it was");
            Services.Reset();
            Assert.That(Quick().Has("blocked"), Is.False, "no GameState");
        }

        [Test]
        public void TheBlockedListGoesWithAQuickMatchAndACustomRoom_AsItIsWhenTheAskGoes()
        {
            game.Block(Id(1), "RUDE ONE");
            game.Block(Id(2));
            Assert.That(Quick()["blocked"], Is.EqualTo(Ids(2, 1)));
            Assert.That(Ask(new GDict { { "code", "new" }, { "rules", "" } })["blocked"], Is.EqualTo(Ids(2, 1)));
            Assert.That(Ask(new GDict { { "code", "123456" }, { "team", 1L } })["blocked"], Is.EqualTo(Ids(2, 1)));
            Assert.That(Ask(new GDict { { "tid", "0123456789abcdef" } }).Has("blocked"), Is.False, "a paid room's roster decides");
            foreach (GDict ask in asked)
                Assert.That(GodotJson.Stringify(ask), Does.Not.Contain("RUDE"), "ids only");

            // a player blocked while the search waits
            asked.Clear();
            pending.Clear();
            MatchSearch s = NewSearch();
            s.Quick(1, 1, 2);
            game.Block(Id(3));
            pending[0](new ServerReply { Ok = true, Data = new GDict { { "wait", true }, { "retry_ms", 500L } } });
            s.Process(0.6);
            Assert.That(asked, Has.Count.EqualTo(2));
            Assert.That(asked[0]["blocked"], Is.EqualTo(Ids(2, 1)));
            Assert.That(asked[1]["blocked"], Is.EqualTo(Ids(3, 2, 1)));
            Assert.That(s.Fields.Has("blocked"), Is.False, "MatchResume saves the search's own fields: not these");
            s.Leave();
            Assert.That(GodotJson.Stringify(asked[2]), Is.EqualTo("{\"leave\":true}"));
            game.Unblock(Id(1));
            game.Unblock(Id(2));
            game.Unblock(Id(3));
            Assert.That(Quick().Has("blocked"), Is.False, "nobody blocked any more");
        }

        [Test]
        public void FiftyIdsAtMostAndOnlyIds()
        {
            var saved = new List<object> { new GDict { { "id", "NOT AN ID" } }, new GDict(), 7L, null, Id(200) };
            for (int i = 1; i <= 60; i++)
                saved.Add(new GDict { { "id", Id(i) }, { "name", "P" } });
            saved.Add(new GDict { { "id", Id(60) } });
            game.Profile["blocked"] = saved;                    // (a list no build writes: 66 entries)
            var blocked = (List<object>)Quick()["blocked"];
            Assert.That(blocked, Has.Count.EqualTo(MatchMeeting.BLOCKED_MAX).And.Count.EqualTo(50));
            Assert.That(blocked[0], Is.EqualTo(Id(60)), "the last blocked first");
            Assert.That(blocked, Does.Not.Contain(Id(10)).And.Contains(Id(11)));
            Assert.That(new HashSet<object>(blocked), Has.Count.EqualTo(50), "each once");

            game.Profile["blocked"] = new List<object> { "x", 5L };
            Assert.That(Quick().Has("blocked"), Is.False);
            var friends = new GDict { { "no id", new GDict() } };
            for (int i = 1; i <= 60; i++)
                friends[Id(i)] = new GDict { { "name", "P" } };
            game.Profile["friends"] = friends;
            game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            Assert.That((List<object>)Quick()["friends"], Has.Count.EqualTo(MatchMeeting.FRIENDS_MAX).And.No.Member("no id"));
        }

        [Test]
        public void DuelChallengesFromGoesWithAQuickMatch_TheFriendsOnlyForFriends()
        {
            game.AddFriend(Id(5), "PAL");
            game.AddFriend(Id(6), "PAL TWO");
            GDict ask = Quick();
            Assert.That(ask.Has("friends") || ask.Has("challenges_from"), Is.False, "EVERYONE: the friends stay on the phone");

            game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            ask = Quick();
            Assert.That(ask["challenges_from"], Is.EqualTo(1L));
            Assert.That(ask["friends"], Is.EquivalentTo(Ids(5, 6)));
            Assert.That(GodotJson.Stringify(ask), Does.Not.Contain("PAL"));
            ask = Ask(new GDict { { "code", "123456" } });
            Assert.That(ask.Has("friends") || ask.Has("challenges_from"), Is.False, "a custom room is joined on purpose");
            ask = Ask(new GDict { { "tid", "0123456789abcdef" } });
            Assert.That(ask.Has("friends") || ask.Has("challenges_from"), Is.False);

            game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            ask = Quick();
            Assert.That(ask["challenges_from"], Is.EqualTo(2L));
            Assert.That(ask.Has("friends"), Is.False);
            game.Settings["challenges_from"] = 9L;
            Assert.That(Quick().Has("challenges_from"), Is.False, "no such choice: the server would call the ask bad");
        }

        [Test]
        public void NothingOfItIsLogged()
        {
            game.Block(Id(0xabcdef), "RUDE ONE");
            game.AddFriend(Id(5), "PAL");
            game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            log.Lines.Clear();
            Quick();
            pending[0](new ServerReply { Ok = false, Err = "bad", Data = new GDict() });
            Assert.That(log.Lines, Is.Empty);
        }
    }
}
