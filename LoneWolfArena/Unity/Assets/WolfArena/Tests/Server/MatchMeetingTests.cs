// rooms-search lane, tests only: Assets/WolfArena/Tests/Server/MatchMeetingTests.cs, assembly WolfArena.Server.Tests (dotnet
// and Unity). Whom the player may meet, as every ask for a seat says it (MatchMeeting.cs, MatchSearch): the BLOCKED list's
// ids with a quick match and a free custom room, DUEL CHALLENGES FROM and the friends with a quick match only (the friends
// only for FRIENDS); 200 blocked ids and 50 friends' at most and only account ids, as the server takes them (one more, or one
// that is none, and the whole ask is "bad"); as they are when the ask goes (a player blocked while the search waits); nothing with a paid
// room's ask and {leave: true}, in the fields MatchResume saves or in the log. That the server keeps two players apart with
// them: MatchSearchLocalTests (the real wa-api and match host).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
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
        public void TwoHundredBlockedAndFiftyFriendsAtMostAndOnlyIds()
        {
            var saved = new List<object> { new GDict { { "id", "NOT AN ID" } }, new GDict(), 7L, null, Id(900) };
            for (int i = 1; i <= 210; i++)
                saved.Add(new GDict { { "id", Id(i) }, { "name", "P" } });
            saved.Add(new GDict { { "id", Id(210) } });
            game.Profile["blocked"] = saved;                    // (a list no build writes: 216 entries)
            var blocked = (List<object>)Quick()["blocked"];
            Assert.That(blocked, Has.Count.EqualTo(MatchMeeting.BLOCKED_MAX).And.Count.EqualTo(200));
            Assert.That(MatchMeeting.BLOCKED_MAX, Is.EqualTo(GameState.MAX_BLOCKED), "everyone this player blocked");
            Assert.That(blocked[0], Is.EqualTo(Id(210)), "the last blocked first");
            Assert.That(blocked, Does.Not.Contain(Id(10)).And.Contains(Id(11)));
            Assert.That(new HashSet<object>(blocked), Has.Count.EqualTo(200), "each once");

            game.Profile["blocked"] = new List<object> { "x", 5L };
            Assert.That(Quick().Has("blocked"), Is.False);
            var friends = new GDict { { "no id", new GDict() } };
            for (int i = 1; i <= 60; i++)
                friends[Id(i)] = new GDict { { "name", "P" } };
            game.Profile["friends"] = friends;
            game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            Assert.That((List<object>)Quick()["friends"], Has.Count.EqualTo(MatchMeeting.FRIENDS_MAX).And.Count.EqualTo(50).And.No.Member("no id"));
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
        public void TheLargestAskFitsTheServersTicket_WithFiftyBlockedAServerFromBeforeTheListsToo()
        {
            // One byte more than a server reads and every ask of a player with long lists would be refused: 16 KB a match ticket
            // (server/src/match.js TICKET_MAX); before the lists it was 4,096 bytes a body (server/src/config.js MAX_BODY).
            const int TICKET_MAX = 16 * 1024, OLD_MAX = 4096;
            string outfit = "";
            foreach (string b in SaveTables.BUNDLE_INFO_IDS)
                outfit = b.Length > outfit.Length ? b : outfit;
            game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            for (int i = 1; i <= 60; i++)
                game.AddFriend(Id(1000 + i), "PAL");
            int blocks = 0;
            foreach (int blocked in new[] { 50, MatchMeeting.BLOCKED_MAX })
            {
                while (blocks < blocked + (blocked == 50 ? 0 : 10))        // (ten more than the list keeps)
                    game.Block(Id(++blocks), "RUDE ONE");
                int most = blocked == 50 ? OLD_MAX : TICKET_MAX;
                var search = new MatchSearch((body, done) => asked.Add(body), MatchSearch.NewQ);
                search.Quick(4, 99, 99, new List<string> { Id(1), Id(2), Id(3), Id(4) }, outfit);
                GDict ask = asked[asked.Count - 1];
                Assert.That(((List<object>)ask["blocked"]).Count, Is.EqualTo(blocked));
                Assert.That(((List<object>)ask["friends"]).Count, Is.EqualTo(50));
                int integrity = ",\"integrity\":\"\"".Length + 80;       // (IntegrityReport's line at its longest: not sent by a test)
                Assert.That(Encoding.UTF8.GetByteCount(GodotJson.Stringify(ask)) + integrity, Is.LessThanOrEqualTo(most), "quick, " + blocked);
                search.Start(new GDict { { "code", "new" }, { "rules", new string('\u6f22', 400) }, { "proto", 99L }, { "numbers", 99L }, { "outfit", outfit } });
                ask = asked[asked.Count - 1];
                Assert.That(((List<object>)ask["blocked"]).Count, Is.EqualTo(blocked), "a custom room's: the blocked ids and its rules' text (400 letters)");
                Assert.That(Encoding.UTF8.GetByteCount(GodotJson.Stringify(ask)) + integrity, Is.LessThanOrEqualTo(most), "custom, " + blocked);
            }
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

        [Test]
        public void TheIdsAreInTheAskAlone_NoLogLineAndNoFileOfTheServersClientHoldsThem()
        {
            // the game's own client (its queue, its retries, its log), whatever the server says to the ask
            using var env = new ServerUrlEnv("http://127.0.0.1:47841");         // (FakeHttp: nothing is sent anywhere)
            game.Block(Id(0xb10c), "RUDE ONE");
            game.AddFriend(Id(0xf41e), "PAL");
            game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            var http = new FakeHttp();
            var files = new MemoryFiles();
            var said = new TestLog();
            var api = new ServerApi(http, new TestClock(), files, null, said) { Cloud = new TestCloud(), ShownForTests = () => true };
            var answers = new (int code, object body)[]
            {
                (200, new GDict { { "ok", true }, { "wait", true }, { "retry_ms", 500L } }), (400, new GDict { { "ok", false }, { "err", "bad" } }),
                (403, new GDict { { "ok", false }, { "err", "nobody" } }), (413, "<html>too large</html>"), (429, new GDict { { "ok", false }, { "err", "rate" } }),
                (500, "not json"), (503, new GDict { { "ok", false }, { "err", "match_off" } }), (0, null),
            };
            int asks = 0;
            foreach ((int code, object body) in answers)
            {
                http.Clear();
                if (code != 0)
                    http.Answer(code, body);                                    // (0: no answer at all)
                var s = new MatchSearch(api);
                s.Quick(1, 1, 2);
                for (int i = 0; i < 40; i++)
                {
                    api.Process(0.5);
                    s.Process(0.5);
                }
                s.Leave();
                api.Process(0.5);
                foreach (HttpReq r in http.Sent)
                {
                    bool ask = r.Body.Contains(Id(0xb10c)) && r.Body.Contains(Id(0xf41e));
                    asks += ask ? 1 : 0;
                    Assert.That(ask || !(r.Body.Contains(Id(0xb10c)) || r.Body.Contains(Id(0xf41e))), Is.True, "both or none");
                    Assert.That(!ask || (r.Method == "POST" && FakeHttp.PathOf(r) == "/v1/match/ticket"), Is.True, "in a ticket's ask alone: " + r.Url);
                    Assert.That(r.Url + string.Join("\n", r.Headers), Does.Not.Contain(Id(0xb10c)).And.Not.Contain(Id(0xf41e)));
                }
            }
            Assert.That(asks, Is.GreaterThanOrEqualTo(answers.Length), "(each search asked)");
            foreach (string line in said.Lines)
                Assert.That(line, Does.Not.Contain(Id(0xb10c)).And.Not.Contain(Id(0xf41e)));
            foreach (string path in files.Files.Keys)
                Assert.That(files.Text(path), Does.Not.Contain(Id(0xb10c)).And.Not.Contain(Id(0xf41e)), path);
        }
    }
}
