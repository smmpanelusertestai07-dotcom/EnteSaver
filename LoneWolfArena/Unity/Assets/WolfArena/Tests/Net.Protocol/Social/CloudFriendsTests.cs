// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudFriendsTests.cs (NUnit; dotnet and Unity).
// STEP 2b, Cloud.Friends.cs (cloud.gd "friends", 2801-2880 at the pin 19eeff1), held to the Godot tests of friend
// requests: tests/run_tests.gd _test_blocking (its friend-request half: a request taken back offline and online, its
// deletion owed until the next CONNACK, a new request that cancels it; what drop_player does around it is
// Cloud.QuickMatch.cs's, STEP 2d) and _test_lobby_ui_rules (its Cloud half: lobby and inbox messages without their id,
// a request not answered offline). The signed request and answer themselves ("frq" / "fra": _publish_waiting,
// waiting_msg, _on_waiting) are Cloud.Cards.cs's (STEP 2c), and so are the cases of net_security_unit.gd that send
// and read them (CloudCardsTests.cs); relay_e2e_check.gd and room_check.gd ask and answer between two phones over the
// mock relay (STEP 2e). The carry-over window (a read-only profile: Cloud.Friends.cs's top) is the port's own: what
// request_friend and answer_friend do then is checked here, what waits on the relay then in CloudCardsTests.cs (the
// requests and answers) and CloudChatTests.cs (a message from a player asked).
// The phones are LobbyPhone's (CloudLobbyTests.cs): Godot's test keys, "connected" on a FakeWebSocketPeer with no
// relay behind it. Not [Category("Golden")]: no value is checked against a golden.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    public class CloudFriendsTests
    {
        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static FakeClock NewClock() => new FakeClock { TicksUs = 1000L * 1000 * 1000 };

        /// "<text>".sha256_text().left(32): the id the "public key" <text> makes (the Godot tests' players).
        static string Sha(string text) => GStr.Left(GStr.Sha256Text(text), 32);

        static GDict Map(LobbyPhone p, string key) => (GDict)p.Game.Profile[key];

        static List<object> Withdrawn(LobbyPhone p) => (List<object>)p.Game.Profile["withdrawn"];

        /// The profile as user://profile.json holds it now (what a restart reads).
        static GDict Saved(LobbyPhone p) =>
            GodotJson.ParseString(GStr.FromUtf8(p.Files.Files[GameState.PROFILE_PATH])) as GDict ?? new GDict();

        /// The relay's copies this phone deleted on `topic` (retained empty payloads).
        static int Deletes(LobbyPhone p, string topic)
        {
            int n = 0;
            foreach ((bool retained, byte[] payload) in p.Writes(topic))
                n += retained && payload.Length == 0 ? 1 : 0;
            return n;
        }

        // ---------------------------------------------------------------- run_tests.gd _test_blocking

        /// tests/run_tests.gd _test_blocking (ab0fb96), its friend-request half: drop_player's withdraw_request(x, false)
        /// offline (drop_player itself: Cloud.QuickMatch.cs, STEP 2d), the deletion that waits for the CONNACK, a
        /// request taken back online, a new request that cancels a deletion still owed.
        [Test]
        public void Blocking_RunTests()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false, saves: true);
            string x = Sha("blocked-x"), z = Sha("player-z");
            int friends = 0;
            me.C.FriendsChanged += () => friends++;
            Map(me, "friend_out")[x] = new GDict { { "name", "XENA" }, { "t", 1L } };
            me.C.Connected = false;                          // (the relay is not connected)
            me.Forget();
            me.C.WithdrawRequest(x, false);
            Assert.That(!me.C.FriendAsked(x) && Withdrawn(me).Count == 1 && (string)Withdrawn(me)[0] == x && friends == 0, Is.True,
                "drop_player takes the friend request back without a friend-request alert; offline its deletion waits");
            Assert.That(me.PublishCount(), Is.EqualTo(0), "... nothing goes out offline");
            Assert.That(Saved(me)["withdrawn"], Is.EqualTo(new List<object> { x }),
                "... and the deletion owed is saved: it survives a restart (Game.save_profile)");
            Assert.That(((GDict)Saved(me)["friend_out"]).Has(x), Is.False, "... without the request");

            me.C.Rx.AddRange(new byte[] { 0x20, 0x02, 0x00, 0x00 });     // CONNACK: the relay answers again
            me.C.Parse();
            Assert.That(me.C.Status == "online" && Withdrawn(me).Count == 0, Is.True,
                "the deletion of a request taken back offline goes out on the next connection");
            Assert.That(Deletes(me, Cloud.ROOT + "/fr/" + x + "/" + me.Id), Is.EqualTo(1),
                "... a retained empty message on the request's own topic (fr/<them>/<me>) deletes the relay's copy");
            Assert.That(Saved(me)["withdrawn"], Is.EqualTo(new List<object>()), "... and the profile saved without it");

            me.Forget();
            me.C.WithdrawRequest(x, false);
            Assert.That(Withdrawn(me), Is.Empty, "online a request is taken back at once (nothing left waiting)");
            Assert.That(Deletes(me, Cloud.ROOT + "/fr/" + x + "/" + me.Id), Is.EqualTo(1), "... its copy on the relay deleted now");

            me.Game.Profile["withdrawn"] = new List<object> { z };
            me.C.Directory[z] = new GDict { { "name", "ZED" }, { "bundle", "default" }, { "pk", "" }, { "ts", 1L } };
            Assert.That(me.C.RequestFriend(z) && me.C.FriendAsked(z) && Withdrawn(me).Count == 0, Is.True,
                "a new request to a player cancels the deletion still waiting for them");
        }

        // ---------------------------------------------------------------- run_tests.gd _test_lobby_ui_rules

        /// tests/run_tests.gd _test_lobby_ui_rules (ab0fb96), its Cloud half: a lobby or inbox message without its id is
        /// dropped; a friend request is not answered while the relay is not connected (the relay's copy would bring it
        /// back). (Game.clean_name's half: the data lane's; the settings panel's: the ui lane's.)
        [Test]
        public void LobbyUiRules_RunTests()
        {
            FakeClock clock = NewClock();
            var cl = new LobbyPhone(clock, 1, lobby: false);
            cl.C.Connected = false;
            cl.C.OnPublish(Cloud.ROOT + "/lobby", GStr.Utf8("{\"t\": \"hi\", \"from\": \"abc\"}"));
            cl.C.OnPublish(Cloud.ROOT + "/u/" + cl.Id, GStr.Utf8("{\"t\": \"frq\", \"id\": \"abc\"}"));
            cl.C.OnPublish(Cloud.ROOT + "/lobby", GStr.Utf8("[1, 2]"));
            Assert.That(cl.C.Peers.IsEmpty() && cl.C.FriendRequests.IsEmpty(), Is.True, "lobby and inbox messages without their id are dropped");
            string x = Sha("asker-x");
            cl.C.FriendRequests[x] = new GDict { { "name", "XENA" }, { "t", 1L } };
            cl.C.AnswerFriend(x, false);
            Assert.That(cl.C.FriendRequests.Has(x), Is.True, "a friend request is not answered while the relay is not connected");
        }

        // ---------------------------------------------------------------- not in the Godot tests

        /// request_friend's rules, each one (relay_e2e_check.gd and room_check.gd send requests between two phones:
        /// STEP 2e): online only, a player id that is not this phone's nor a friend's, listed in the lobby or ALL
        /// PLAYERS (the lobby's name first), MAX_REQUESTS sent at most (one asked again still goes); the request is kept
        /// in the profile, saved, and FRIENDS hears of it.
        [Test]
        public void RequestFriendAsCloudGdDoes()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false, saves: true);
            int friends = 0;
            me.C.FriendsChanged += () => friends++;
            string p = Sha("player-p"), d = Sha("player-d"), pal = Sha("player-pal"), nobody = Sha("player-nobody");
            me.C.Peers[p] = new GDict { { "name", "PEER" }, { "bundle", "default" }, { "pk", "" }, { "seen", 0L }, { "ts", 0L } };
            me.C.Directory[p] = new GDict { { "name", "CARD NAME" }, { "bundle", "default" }, { "pk", "" }, { "ts", 1L } };
            me.C.Directory[d] = new GDict { { "name", "DEE" }, { "bundle", "default" }, { "pk", "" }, { "ts", 1L } };
            me.C.Directory[pal] = new GDict { { "name", "PAL" }, { "bundle", "default" }, { "pk", "" }, { "ts", 1L } };
            me.Game.AddFriend(pal, "PAL");
            me.C.Directory[me.Id] = new GDict { { "name", "ME" }, { "bundle", "default" }, { "pk", "" }, { "ts", 1L } };
            me.C.Directory["not-an-id"] = new GDict { { "name", "X" }, { "bundle", "default" }, { "pk", "" }, { "ts", 1L } };

            me.C.Connected = false;
            Assert.That(me.C.RequestFriend(p), Is.False, "offline: no request");
            me.C.Connected = true;
            Assert.That(me.C.RequestFriend(me.Id) || me.C.RequestFriend("not-an-id") || me.C.RequestFriend(pal) || me.C.RequestFriend(nobody),
                Is.False, "never to this phone, to what is not a player id, to a friend, or to a player listed nowhere");
            Assert.That(Map(me, "friend_out").IsEmpty() && friends == 0, Is.True, "... and nothing is kept for them");

            clock.UnixTime = 1765000000.75;
            Assert.That(me.C.RequestFriend(p), Is.True, "a player in the lobby");
            Assert.That(GodotJson.Stringify(Map(me, "friend_out")[p]), Is.EqualTo("{\"name\":\"PEER\",\"t\":1765000000}"),
                "kept with the lobby's name (before the card's) and the time in whole seconds");
            Assert.That(me.C.FriendAsked(p) && friends == 1, Is.True, "asked; FRIENDS hears of it");
            Assert.That(((GDict)Saved(me)["friend_out"]).Has(p), Is.True, "saved: the request survives a restart");
            Assert.That(me.C.RequestFriend(d) && GV.Str(((GDict)Map(me, "friend_out")[d])["name"]) == "DEE", Is.True,
                "a player of ALL PLAYERS, with the card's name");

            GDict asked = Map(me, "friend_out");
            asked.Clear();
            for (int i = 0; i < GameState.MAX_REQUESTS; i++)
                asked[Sha("asked-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))] = new GDict { { "name", "A" }, { "t", 1L } };
            friends = 0;
            Assert.That(me.C.RequestFriend(p), Is.False, "with " + GameState.MAX_REQUESTS + " requests waiting, no new one");
            asked[p] = new GDict { { "name", "OLD" }, { "t", 1L } };
            asked.Erase(Sha("asked-0"));
            Assert.That(me.C.RequestFriend(p) && GV.Int(((GDict)asked[p])["t"]) == 1765000000L && asked.Count == GameState.MAX_REQUESTS
                && friends == 1, Is.True, "... but one asked already is asked again (its time renewed)");
        }

        /// answer_friend online: the waiting request leaves the list and the profile (saved), its copy on the relay is
        /// deleted (fr/<me>/<them>), ACCEPT makes the friend under the request's name, FRIENDS hears of it; a request
        /// that is not waiting is not answered.
        [Test]
        public void AnswerFriendAsCloudGdDoes()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false, saves: true);
            int friends = 0;
            me.C.FriendsChanged += () => friends++;
            string x = Sha("asker-x"), y = Sha("asker-y"), w = Sha("asker-w");
            me.C.FriendRequests[x] = new GDict { { "name", "XENA" }, { "t", 1L } };
            me.C.FriendRequests[y] = new GDict { { "name", "YURI" }, { "t", 1L } };
            me.C.AnswerFriend(x, true);
            Assert.That(!me.C.FriendRequests.Has(x) && me.Game.IsFriend(x) && friends == 1, Is.True, "ACCEPT: a friend now, the request gone");
            Assert.That(GV.Str(((GDict)Map(me, "friends")[x])["name"]), Is.EqualTo("XENA"), "... under the request's name");
            Assert.That(Deletes(me, Cloud.ROOT + "/fr/" + me.Id + "/" + x), Is.EqualTo(1), "... the waiting request deleted on the relay");
            GDict saved = Saved(me);
            Assert.That(((GDict)saved["friends"]).Has(x) && !((GDict)saved["friend_in"]).Has(x), Is.True, "... and saved");
            me.C.AnswerFriend(y, false);
            Assert.That(!me.C.FriendRequests.Has(y) && !me.Game.IsFriend(y) && friends == 2, Is.True, "DECLINE: no friend, the request gone");
            Assert.That(Deletes(me, Cloud.ROOT + "/fr/" + me.Id + "/" + y), Is.EqualTo(1), "... deleted on the relay, unanswered");
            Assert.That(((GDict)Saved(me)["friend_in"]).Has(y), Is.False, "... and saved");
            int writes = me.PublishCount();
            me.C.AnswerFriend(w, true);
            Assert.That(me.Game.IsFriend(w) || friends != 2 || me.PublishCount() != writes, Is.False, "a request that is not waiting is not answered");
        }

        /// _became_friends: a request this phone sent was accepted (its "fra": _on_waiting, STEP 2c): not asked any
        /// more, a friend under the name the answer gave ("PLAYER" for none), saved, FRIENDS hears of it.
        [Test]
        public void BecameFriendsAsCloudGdDoes()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false, saves: true);
            int friends = 0;
            me.C.FriendsChanged += () => friends++;
            string x = Sha("asked-x"), y = Sha("asked-y");
            Map(me, "friend_out")[x] = new GDict { { "name", "XENA" }, { "t", 1L } };
            me.C.BecameFriends(x, "XENA");
            Assert.That(!me.C.FriendAsked(x) && me.Game.IsFriend(x) && friends == 1, Is.True, "the friend request answered: a friend now");
            Assert.That(((GDict)Saved(me)["friends"]).Has(x) && !((GDict)Saved(me)["friend_out"]).Has(x), Is.True, "... saved");
            Map(me, "friend_out")[y] = new GDict { { "name", "YURI" }, { "t", 1L } };
            me.C.BecameFriends(y, "");
            Assert.That(GV.Str(((GDict)Map(me, "friends")[y])["name"]), Is.EqualTo("PLAYER"), "an answer without a name: PLAYER");
        }

        /// withdraw_request: only a player id; the owed deletions are kept once each, MAX_REQUESTS at most (the oldest
        /// goes); notify (the default) tells FRIENDS.
        [Test]
        public void WithdrawRequestAsCloudGdDoes()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false, saves: true);
            int friends = 0;
            me.C.FriendsChanged += () => friends++;
            me.C.Connected = false;
            me.C.WithdrawRequest("not-an-id");
            Assert.That(Withdrawn(me).Count == 0 && friends == 0 && !me.Files.Files.ContainsKey(GameState.PROFILE_PATH), Is.True,
                "not a player id: nothing at all");
            string x = Sha("asked-x");
            me.C.WithdrawRequest(x);
            me.C.WithdrawRequest(x);
            Assert.That(Withdrawn(me), Is.EqualTo(new List<object> { x }), "the same deletion is owed once");
            Assert.That(friends, Is.EqualTo(2), "notify (the default): FRIENDS hears of each");
            var ids = new List<object>();
            for (int i = 0; i < GameState.MAX_REQUESTS; i++)
                ids.Add(Sha("owed-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            me.Game.Profile["withdrawn"] = new List<object>(ids);
            me.C.WithdrawRequest(x, false);
            List<object> owed = Withdrawn(me);
            Assert.That(owed.Count == GameState.MAX_REQUESTS && (string)owed[owed.Count - 1] == x && !owed.Contains(ids[0])
                && (string)owed[0] == (string)ids[1], Is.True, "at most " + GameState.MAX_REQUESTS + " owed: one more drops the oldest");
            Assert.That(friends, Is.EqualTo(2), "notify false: FRIENDS is not told");
        }

        /// [C#] A Cloud without a GameState (the relay lane's test rigs) has no friends: the relay's CONNACK and a
        /// friend's chat line (Cloud.Chat.cs) reach Cloud.Friends / Cloud.Chat and do nothing there, and it asks nobody.
        [Test]
        public void ACloudWithoutAGameStateHasNoFriends()
        {
            FakeClock clock = NewClock();
            var files = new MemoryFileStore();
            var ws = new FakeWebSocketPeer { State = WsState.Open };
            var c = new Cloud(new FakeNetFactory(), clock, files, null, new FakeServerLink(), new RecordingLog());
            c.UseKey(RelayGolden.Key(1));
            c.Ws = ws;
            c.Connected = true;
            Assert.DoesNotThrow(() => c.SendWithdrawals());
            Assert.DoesNotThrow(() => c.OnFriendChat(Sha("someone"), new GDict { { "t", "fchat" } }));
            c.Peers[Sha("player-p")] = new GDict { { "name", "PEER" }, { "bundle", "default" }, { "pk", "" }, { "seen", 0L }, { "ts", 0L } };
            Assert.That(c.FriendChangesKept() || c.RequestFriend(Sha("player-p")), Is.False, "nor does it ask anyone");
            Assert.That(c.OutQ.Count + ws.Sent.Count, Is.EqualTo(0), "nothing goes out");
        }

        /// [C#] The carry-over window (Cloud.Friends.cs's top; PLAN 2.5b): while the profile is read-only (here a
        /// profile.json that did not verify), request_friend and answer_friend change nothing, here or on the relay:
        /// what they would change here could not be saved, so after a restart this phone would not know the friend the
        /// other phone counts, nor the request whose copy on the relay was deleted. FriendChangesKept tells the
        /// friends' screens (STEP 4), which grey ADD FRIEND, ACCEPT and DECLINE out then. Once the profile can be saved
        /// again (DELETE MY DATA, its file gone: GameState.AfterDeleteMyData), both work again.
        [Test]
        public void FriendRequestsAreNeitherMadeNorAnsweredWhileTheProfileIsReadOnly()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            int friends = 0;
            me.C.FriendsChanged += () => friends++;
            string x = Sha("asker-x"), p = Sha("player-p");
            Assert.That(me.C.FriendChangesKept(), Is.True, "(a new install's profile, writable)");
            byte[] file = GStr.Utf8("{\"name\": \"OLD TIMER\", \"friend_in\": {\"" + x + "\": {\"name\": \"XENA\", \"t\": 1}}, \"_sig\": \"0000\"}");
            me.Files.Files[GameState.PROFILE_PATH] = file;
            me.Game.LoadAll();
            Assert.That(me.Game.ProfileReadOnly && me.C.FriendRequests.Has(x), Is.True,
                "(the edited file did not verify: read-only, its friend request listed as it reads)");
            Assert.That(me.C.FriendChangesKept(), Is.False, "what a friend request changes now would not be kept");
            me.C.Peers[p] = new GDict { { "name", "PEER" }, { "bundle", "default" }, { "pk", "" }, { "seen", 0L }, { "ts", 0L } };
            me.Forget();
            Assert.That(me.C.RequestFriend(p) || me.C.FriendAsked(p), Is.False, "no request goes out: its answer would find none here after a restart");
            me.C.AnswerFriend(x, true);
            me.C.AnswerFriend(x, false);
            Assert.That(me.C.FriendRequests.Has(x), Is.True, "no request is answered, ACCEPT nor DECLINE: still waiting");
            Assert.That(me.Game.IsFriend(x), Is.False, "... nobody a friend");
            Assert.That(friends, Is.EqualTo(0), "... FRIENDS told nothing");
            Assert.That(me.PublishCount(), Is.EqualTo(0), "... nothing sent, nothing deleted on the relay");
            Assert.That(me.Files.Files[GameState.PROFILE_PATH], Is.EqualTo(file), "(the file as it was)");
            Assert.That(new LobbyPhone(clock, 2, lobby: false, saves: false).C.FriendChangesKept(), Is.False,
                "a GameState without a Guard keeps nothing either (its profile is read-only)");

            me.Files.Files.Remove(GameState.PROFILE_PATH);           // DELETE MY DATA
            me.Game.Profile = null;
            me.Game.AfterDeleteMyData();
            Assert.That(!me.Game.ProfileReadOnly && me.C.FriendChangesKept(), Is.True, "once the profile can be saved again, it is kept");
            Assert.That(me.C.RequestFriend(p) && me.C.FriendAsked(p) && ((GDict)Saved(me)["friend_out"]).Has(p), Is.True,
                "... a request goes out again, saved");
            me.C.FriendRequests[x] = new GDict { { "name", "XENA" }, { "t", 1L } };
            me.C.AnswerFriend(x, true);
            Assert.That(me.Game.IsFriend(x) && ((GDict)Saved(me)["friends"]).Has(x) && Deletes(me, Cloud.ROOT + "/fr/" + me.Id + "/" + x) == 1,
                Is.True, "... and a request is answered: a friend, saved, the request deleted on the relay");
        }
    }
}
