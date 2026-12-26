// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudChatTests.cs (NUnit; dotnet and Unity).
// STEP 2b, Cloud.Chat.cs (cloud.gd "friends chat (NetChat)", 3217-3314 at the pin 19eeff1), held to the Godot tests of
// the chat that go through Cloud: tests/net_feature_check.gd _friend_chat (its Cloud half: _on_friend_chat and
// send_friend_chat; its NetChat half is NetChatTests.FriendChat_NetFeatureCheck) and group_lobby_unit.gd _group_code's
// TEAM chat (its Cloud half, on a group set by hand: send_group_chat and _on_gchat; the group's own messages, _on_group,
// _seal, the roster and the replay they drop, are Cloud.Groups.cs / Cloud.Seek.cs's, STEP 3). room_check.gd and
// relay_e2e_check.gd chat between two phones over the mock relay (STEP 2e); relay_unit.gd _topics' retained writes
// need the card, the request and the room card too (STEP 2c, 3). The phones are LobbyPhone's (CloudLobbyTests.cs),
// NetChat's store the one of the whole test (its statics: Godot's NetChat is one for the app), on SocialFiles.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudChatTests
    {
        FakeClock clock;
        SocialFiles files;
        TestSocialLink link;

        [SetUp]
        public void Fresh()
        {
            NetChatTests.Forget();
            Cloud.KeyTextsStrict = true;
            clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            files = new SocialFiles();
            Services.Register<IFileStore>(files);
            Services.Register<IClock>(clock);
            Services.Register<ILog>(new SocialLog());
            NetChat.Link = link = new TestSocialLink();      // (a player's game: chat.json is read and written)
            NetChat.ResetForTest();
        }

        [TearDown]
        public void Forget()
        {
            NetChatTests.Forget();
            Cloud.KeyTextsStrict = true;
        }

        static string Id(string pem) => GStr.Left(GStr.Sha256Text(pem), 32);

        static GDict Friends(params string[] idsAndNames)
        {
            var d = new GDict();
            for (int i = 0; i < idsAndNames.Length; i += 2)
                d[idsAndNames[i]] = new GDict { { "name", idsAndNames[i + 1] } };
            return d;
        }

        /// The relay's copies this phone deleted on `topic` (retained empty payloads).
        static int Deletes(LobbyPhone p, string topic)
        {
            int n = 0;
            foreach ((bool retained, byte[] payload) in p.Writes(topic))
                n += retained && payload.Length == 0 ? 1 : 0;
            return n;
        }

        static List<object> Line(params object[] items) => new List<object>(items);

        static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- net_feature_check.gd _friend_chat

        /// tests/net_feature_check.gd _friend_chat (4ee92fe), its Cloud half: a message received by the service (friends
        /// only, never a blocked one, FRIENDS CHAT on; kept with its unread mark, the sender's key remembered, a replay
        /// dropped) and what sending needs. The phone is Godot's key 2, the friend its key 1.
        [Test]
        public void FriendChat_NetFeatureCheck()
        {
            var cl = new LobbyPhone(clock, 2, lobby: false);
            CryptoKey ka = RelayGolden.Key(1);
            string pa = ka.SaveToString(true), ida = Id(pa), pb = cl.C.PkPem, idb = cl.Id;
            long now = GV.Int(clock.UnixTime);
            string text = "SEE YOU AT 9? " + new string('X', 86);
            GDict d = NetChat.Seal(text, ida, idb, now, pb, ka, pa);
            var heard = new List<string>();
            cl.C.FriendChatChanged += id => heard.Add(id);
            string topic = Cloud.ROOT + "/fm/" + idb + "/" + ida;
            cl.Game.Settings["friend_chat"] = true;
            cl.Game.Profile["friends"] = new GDict();
            cl.C.OnFriendChat(ida, d);
            Assert.That(heard.Count == 0 && NetChat.Messages(ida).Count == 0, Is.True, "a message from someone who is not a friend is dropped unread");
            Assert.That(Deletes(cl, topic), Is.EqualTo(1), "... and deleted from the relay");
            cl.Game.Profile["friends"] = Friends(ida, "ACE");
            cl.C.OnFriendChat(ida, d);
            Assert.That(heard, Is.EqualTo(new[] { ida }), "a friend's message is kept, marked unread, and their key remembered: heard");
            Assert.That(NetChat.Messages(ida), Is.EqualTo(new List<object> { Line(now, false, text) }), "... kept");
            Assert.That(NetChat.Unread(ida) == 1 && NetChat.CachedKey(ida) == pa, Is.True, "... unread, the key remembered");
            Assert.That(Deletes(cl, topic), Is.EqualTo(2), "... and deleted from the relay once read");
            Assert.That(files.Text(NetChat.CHAT_PATH), Does.Contain(text), "... kept in user://chat.json (NetChat)");
            cl.C.OnFriendChat(ida, d);
            Assert.That(heard.Count == 1 && NetChat.Messages(ida).Count == 1, Is.True, "the same message again (a replay) is dropped");
            GDict d2 = NetChat.Seal("TWO", ida, idb, now + 1, pb, ka, pa);
            cl.Game.Settings["friend_chat"] = false;
            cl.C.OnFriendChat(ida, d2);
            cl.Game.Settings["friend_chat"] = true;
            cl.Game.Profile["blocked"] = new List<object> { new GDict { { "id", ida }, { "name", "" }, { "t", 0L } } };
            cl.C.OnFriendChat(ida, d2);
            Assert.That(heard.Count, Is.EqualTo(1), "with FRIENDS CHAT off, or from a blocked friend, nothing comes in");
            Assert.That(NetChat.Messages(ida).Count, Is.EqualTo(1), "... nothing kept");
            cl.Game.Profile["blocked"] = new List<object>();
            cl.C.Connected = false;                          // (Godot's Cloud.new() never connected)
            Assert.That(cl.C.SendFriendChat(ida, "hi") == "OFFLINE" && cl.C.SendFriendChat(new string('c', 32), "hi") == "NOT A FRIEND", Is.True,
                "sending needs the relay and a friend");
        }

        // ---------------------------------------------------------------- not in the Godot tests: friends chat

        /// send_friend_chat's answers, in its order: "OFF", "NOT A FRIEND", "OFFLINE", "EMPTY", "WAIT" (one a second), "NO
        /// KEY", "" (gone: sealed for the friend's key, signed, retained on fm/<friend>/<me>, kept here as this phone's,
        /// each message later than the last).
        [Test]
        public void SendFriendChatAsCloudGdDoes()
        {
            var me = new LobbyPhone(clock, 1, lobby: false);
            var pal = new LobbyPhone(clock, 2, lobby: false);
            string stranger = Id("stranger"), foe = Id("foe");
            me.Game.Profile["friends"] = Friends(pal.Id, "PAL", foe, "FOE");
            me.Game.Profile["blocked"] = new List<object> { new GDict { { "id", foe }, { "name", "FOE" }, { "t", 0L } } };
            me.Game.Settings["friend_chat"] = false;
            Assert.That(me.C.SendFriendChat(pal.Id, "hello"), Is.EqualTo("OFF"), "FRIENDS CHAT off: nothing goes");
            me.Game.Settings["friend_chat"] = true;
            Assert.That(me.C.SendFriendChat(stranger, "hello") == "NOT A FRIEND" && me.C.SendFriendChat(foe, "hello") == "NOT A FRIEND",
                Is.True, "only to a friend, never a blocked one");
            me.C.Connected = false;
            Assert.That(me.C.SendFriendChat(pal.Id, "hello"), Is.EqualTo("OFFLINE"), "not on the relay");
            me.C.Connected = true;
            CryptoKey key = me.C.Key;
            me.C.Key = null;
            Assert.That(me.C.SendFriendChat(pal.Id, "hello"), Is.EqualTo("OFFLINE"), "no key yet");
            me.C.Key = key;
            Assert.That(me.C.SendFriendChat(pal.Id, "   ") == "EMPTY" && me.C.SendFriendChat(pal.Id, "日本") == "EMPTY", Is.True,
                "nothing left once cleaned: EMPTY");
            Assert.That(me.C.SendFriendChat(pal.Id, "hello"), Is.EqualTo("NO KEY"), "the friend's key not known yet (it comes with their card)");
            Assert.That(me.PublishCount(), Is.EqualTo(0), "none of these went out");

            me.C.Peers[pal.Id] = new GDict { { "name", "PAL" }, { "bundle", "default" }, { "pk", pal.C.PkPem }, { "seen", 0L }, { "ts", 0L } };
            long now = GV.Int(clock.UnixTime);
            Assert.That(me.C.SendFriendChat(pal.Id, "  see you at 9? "), Is.EqualTo(""), "with the key from the lobby it goes");
            string topic = Cloud.ROOT + "/fm/" + pal.Id + "/" + me.Id;
            List<(bool retained, byte[] payload)> sent = me.Writes(topic);
            Assert.That(sent.Count == 1 && sent[0].retained, Is.True, "a retained message on fm/<friend>/<me>: it waits there while they are offline");
            var d = (GDict)GodotJson.ParseString(GStr.FromUtf8(sent[0].payload));
            Assert.That(GStr.FromUtf8(sent[0].payload), Does.Not.Contain("SEE YOU"), "... encrypted");
            Assert.That(GV.Str(d["t"]) == "fchat" && GV.Str(d["from"]) == me.Id && GV.Str(d["to"]) == pal.Id && GV.Int(d["ts"]) == now
                && GV.Str(d["pk"]) == me.C.PkPem, Is.True, "... sealed by NetChat for that friend, signed with this phone's key");
            Assert.That(NetChat.OpenMessage(d, me.Id, pal.Id, pal.C.Key, now, 0), Is.EqualTo("SEE YOU AT 9?"), "the friend's phone opens it");
            Assert.That(NetChat.Messages(pal.Id), Is.EqualTo(new List<object> { Line(now, true, "SEE YOU AT 9?") }),
                "kept here as this phone's own line, cleaned");
            Assert.That(NetChat.LastSent(pal.Id), Is.EqualTo(now));

            Assert.That(me.C.SendFriendChat(pal.Id, "again"), Is.EqualTo("WAIT"), "one message a second");
            clock.TicksUs += 999 * 1000;
            Assert.That(me.C.SendFriendChat(pal.Id, "again"), Is.EqualTo("WAIT"), "... 999 ms later still");
            clock.TicksUs += 1000;
            Assert.That(me.C.SendFriendChat(pal.Id, "again"), Is.EqualTo(""), "... a second later it goes");
            Assert.That(NetChat.LastSent(pal.Id), Is.EqualTo(now + 1), "in the same second of the wall clock: a second later than the last (a newer one is never taken for a replay)");
            List<(bool retained, byte[] payload)> both = me.Writes(topic);
            Assert.That(GV.Int(((GDict)GodotJson.ParseString(GStr.FromUtf8(both[1].payload)))["ts"]), Is.EqualTo(now + 1), "... as it went");
        }

        /// What send_friend_chat put on the relay reaches the friend's phone (the relay's _on_publish hands it to
        /// _on_friend_chat): opened, kept unread, the sender's key remembered, deleted from the relay.
        [Test]
        public void AFriendsPhoneReadsWhatSendFriendChatPublished()
        {
            var me = new LobbyPhone(clock, 1, lobby: false);
            var pal = new LobbyPhone(clock, 2, lobby: false);
            me.Game.Profile["friends"] = Friends(pal.Id, "PAL");
            pal.Game.Profile["friends"] = Friends(me.Id, "ME");
            me.C.Directory[pal.Id] = new GDict { { "name", "PAL" }, { "bundle", "default" }, { "pk", pal.C.PkPem }, { "ts", 1L } };
            var heard = new List<string>();
            pal.C.FriendChatChanged += id => heard.Add(id);
            Assert.That(me.C.SendFriendChat(pal.Id, "Meet at the gate!"), Is.EqualTo(""), "with the key from ALL PLAYERS it goes");
            string topic = Cloud.ROOT + "/fm/" + pal.Id + "/" + me.Id;
            pal.C.OnPublish(topic, me.Writes(topic)[0].payload, true);
            long now = GV.Int(clock.UnixTime);
            Assert.That(heard, Is.EqualTo(new[] { me.Id }), "the friend's phone hears of it");
            Assert.That(NetChat.Messages(me.Id), Is.EqualTo(new List<object> { Line(now, false, "MEET AT THE GATE!") }), "... kept, unread");
            Assert.That(NetChat.Unread(me.Id) == 1 && NetChat.CachedKey(me.Id) == me.C.PkPem, Is.True, "... the sender's key remembered");
            Assert.That(Deletes(pal, topic), Is.EqualTo(1), "... and deleted from the relay");
        }

        /// _on_friend_chat's other rules: a sender that is not a player id, or this phone, is nobody (not even deleted);
        /// one that is read costs the inbox budget (none left: it stays on the relay for the next connection); one that
        /// does not open is deleted, never kept.
        [Test]
        public void OnFriendChatAsCloudGdDoes()
        {
            var me = new LobbyPhone(clock, 2, lobby: false);
            CryptoKey ka = RelayGolden.Key(1), kc = RelayGolden.Key(3);
            string pa = ka.SaveToString(true), ida = Id(pa), pc = kc.SaveToString(true), idc = Id(pc);
            me.Game.Profile["friends"] = Friends(ida, "ACE", idc, "CEE");
            long now = GV.Int(clock.UnixTime);
            var heard = new List<string>();
            me.C.FriendChatChanged += id => heard.Add(id);
            GDict d = NetChat.Seal("HELLO", ida, me.Id, now, me.C.PkPem, ka, pa);
            me.C.OnFriendChat("not-an-id", d);
            me.C.OnFriendChat(me.Id, d);
            Assert.That(me.PublishCount() == 0 && heard.Count == 0, Is.True, "a sender that is not a player id, or this phone itself: nothing at all");

            me.C.InboxBudget = 0.5;
            me.C.OnFriendChat(ida, d);
            Assert.That(me.PublishCount() == 0 && heard.Count == 0 && me.C.InboxBudget == 0.5, Is.True,
                "the inbox's budget spent: the message stays on the relay (read at the next connection)");
            me.C.InboxBudget = 8.0;
            me.C.OnFriendChat(ida, d);
            Assert.That(heard.Count == 1 && me.C.InboxBudget == 7.0, Is.True, "a message read costs one of the inbox's budget");

            GDict forOther = NetChat.Seal("NOT YOURS", idc, ida, now, pa, kc, pc);
            me.C.OnFriendChat(idc, forOther);
            Assert.That(heard.Count == 1 && NetChat.Messages(idc).Count == 0 && NetChat.CachedKey(idc) == "", Is.True,
                "a message that does not open here (sealed for another player) is not kept, nor its key");
            Assert.That(Deletes(me, Cloud.ROOT + "/fm/" + me.Id + "/" + idc), Is.EqualTo(1), "... but deleted from the relay");
        }

        /// [C#] The carry-over window (Cloud.Chat.cs's top): while the profile is read-only, a message from a player this
        /// phone asked to be friends is left on the relay unread, not deleted as a stranger's: their answer, which then
        /// stays on the relay too (Cloud.Cards.cs), makes them a friend here only until the next start. A stranger's, or
        /// any with FRIENDS CHAT off, is deleted unread as in Godot; once the answer has made them a friend, the message
        /// is read, kept and deleted as a friend's. With a profile that can be saved: Godot's rule, deleted unread.
        [Test]
        public void AMessageFromAPlayerAskedWaitsOnTheRelayWhileTheProfileIsReadOnly()
        {
            var me = new LobbyPhone(clock, 2, lobby: false);
            CryptoKey ka = RelayGolden.Key(1), kc = RelayGolden.Key(3);
            string pa = ka.SaveToString(true), ida = Id(pa), pc = kc.SaveToString(true), idc = Id(pc), idd = Id("player-d");
            string pb = me.C.PkPem, idb = me.Id;
            long now = GV.Int(clock.UnixTime);
            me.Files.Files[GameState.PROFILE_PATH] = GStr.Utf8("{\"name\": \"OLD TIMER\", \"friend_out\": {\"" + ida + "\": {\"name\": \"ACE\", \"t\": "
                + N(now) + "}, \"" + idd + "\": {\"name\": \"DEE\", \"t\": " + N(now) + "}}, \"_sig\": \"0000\"}");
            me.Game.LoadAll();
            Assert.That(me.Game.ProfileReadOnly && me.C.FriendAsked(ida) && me.C.FriendAsked(idd) && !me.Game.IsFriend(ida), Is.True,
                "(an edited file: read-only; ACE and DEE asked, no friends yet)");
            var heard = new List<string>();
            me.C.FriendChatChanged += id => heard.Add(id);
            string topic = Cloud.ROOT + "/fm/" + idb + "/" + ida, other = Cloud.ROOT + "/fm/" + idb + "/" + idc;
            byte[] d = GStr.Utf8(GodotJson.Stringify(NetChat.Seal("HI FROM ACE", ida, idb, now, pb, ka, pa)));
            me.C.OnPublish(topic, d, true);
            Assert.That(heard.Count == 0 && NetChat.Messages(ida).Count == 0 && me.PublishCount() == 0, Is.True,
                "a message from a player asked: left on the relay unread, not deleted");
            me.C.OnPublish(other, GStr.Utf8(GodotJson.Stringify(NetChat.Seal("HI", idc, idb, now, pb, kc, pc))), true);
            Assert.That(Deletes(me, other) == 1 && NetChat.Messages(idc).Count == 0, Is.True, "a stranger's: deleted unread, as in Godot");
            me.Game.Settings["friend_chat"] = false;
            me.C.OnFriendChat(idd, new GDict { { "t", "fchat" } });
            Assert.That(Deletes(me, Cloud.ROOT + "/fm/" + idb + "/" + idd), Is.EqualTo(1),
                "with FRIENDS CHAT off a player asked's is deleted unread too, as in Godot (a friend's would be)");
            me.Game.Settings["friend_chat"] = true;

            var yes = new GDict
            {
                { "t", "fra" }, { "from", ida }, { "to", idb }, { "name", "ACE" }, { "pk", pa }, { "ts", now },
                { "sig", Cloud.SignWith(ka, Cloud.WaitingText("fra", ida, idb, now)) },
            };
            me.C.OnPublish(Cloud.ROOT + "/fa/" + idb + "/" + ida, GStr.Utf8(GodotJson.Stringify(yes)), true);
            Assert.That(me.Game.IsFriend(ida), Is.True, "(their answer, read: a friend here)");
            me.C.OnPublish(topic, d, true);
            Assert.That(heard, Is.EqualTo(new[] { ida }), "the message, still on the relay, is read now as a friend's");
            Assert.That(NetChat.Messages(ida), Is.EqualTo(new List<object> { Line(now, false, "HI FROM ACE") }), "... kept");
            Assert.That(Deletes(me, topic), Is.EqualTo(1), "... and deleted from the relay once read");

            var saves = new LobbyPhone(clock, 3, lobby: false);
            ((GDict)saves.Game.Profile["friend_out"])[ida] = new GDict { { "name", "ACE" }, { "t", now } };
            saves.C.OnFriendChat(ida, new GDict { { "t", "fchat" } });
            Assert.That(Deletes(saves, Cloud.ROOT + "/fm/" + saves.Id + "/" + ida), Is.EqualTo(1),
                "with a profile that can be saved, Godot's rule: a player asked is no friend yet, deleted unread");
        }

        /// friend_key: the friend's public key from the lobby, else their player card, else their last message.
        [Test]
        public void FriendKeyAsCloudGdDoes()
        {
            var me = new LobbyPhone(clock, 1, lobby: false);
            string pk = RelayGolden.Key(2).SaveToString(true), id = Id(pk);
            Assert.That(me.C.FriendKey(id), Is.EqualTo(""), "not known yet");
            NetChat.CacheKey(id, pk);
            Assert.That(me.C.FriendKey(id), Is.EqualTo(pk), "from their last message (NetChat)");
            me.C.Directory[id] = new GDict { { "name", "PAL" }, { "bundle", "default" }, { "pk", "CARD" }, { "ts", 1L } };
            Assert.That(me.C.FriendKey(id), Is.EqualTo("CARD"), "their card before that");
            me.C.Peers[id] = new GDict { { "name", "PAL" }, { "bundle", "default" }, { "pk", "LOBBY" }, { "seen", 0L }, { "ts", 0L } };
            Assert.That(me.C.FriendKey(id), Is.EqualTo("LOBBY"), "the lobby's first");
        }

        // ---------------------------------------------------------------- group_lobby_unit.gd _group_code: TEAM chat

        /// tests/group_lobby_unit.gd _group_code (ab0fb96), its TEAM chat over the group room ("gchat"), the Cloud half
        /// on a group set by hand: the member's line reaches the leader with its name, counts as unread, a flood is
        /// dropped, the sender keeps its own line. (The group's join, roster and room packets, and the replay _on_group
        /// drops, are STEP 3's: Cloud.GroupCode.cs, Cloud.Groups.cs, Cloud.Seek.cs.)
        [Test]
        public void TeamChat_GroupLobbyUnit()
        {
            var host = new LobbyPhone(clock, 1, lobby: false);
            var guest = new LobbyPhone(clock, 2, lobby: false);
            string gid = "cd" + new string('e', 30);
            NetChat.ResetForTest();
            guest.C.Grp = new GDict { { "gid", gid }, { "joining", true } };      // (the leader's "gin" came, its roster not yet)
            Assert.That(guest.C.SendGroupChat("too soon"), Is.EqualTo("NO GROUP"), "TEAM chat: not before the leader's roster has the member");
            guest.C.Grp.Erase("joining");                                       // (guest._on_groster(host._roster_msg()): STEP 3)
            Assert.That(guest.C.SendGroupChat("meet at 9!") == "" && NetChat.GroupMessages(gid).Count == 1
                && (bool)((List<object>)NetChat.GroupMessages(gid)[0])[1], Is.True, "TEAM chat: a member's SEND keeps its own line");
            Assert.That(guest.C.SendGroupChat("again") == "WAIT" && guest.C.SendGroupChat("   ") == "EMPTY", Is.True,
                "TEAM chat: one message a second, never an empty one");
            NetChat.ResetForTest();
            host.C.Grp = new GDict { { "gid", gid } };
            host.C.Group = new GDict
            {
                { "leader", host.Id },
                { "members", new List<object> { new GDict { { "id", host.Id }, { "name", "HOST" } }, new GDict { { "id", guest.Id }, { "name", "GUEST" } } } },
            };
            host.C.OnGchat(guest.Id, new GDict { { "k", "gchat" }, { "x", "meet at 9!" }, { "ts", 0L } });
            List<object> gm = NetChat.GroupMessages(gid);
            Assert.That(gm.Count == 1 && GV.Str(((List<object>)gm[0])[2]) == "GUEST" && GV.Str(((List<object>)gm[0])[3]) == "MEET AT 9!"
                && !(bool)((List<object>)gm[0])[1] && NetChat.GroupUnread(gid) == 1, Is.True,
                "TEAM chat: the leader gets the member's line with its name, unread");
            for (int n = 0; n < 6; n++)
                host.C.OnGchat(guest.Id, new GDict { { "k", "gchat" }, { "x", "spam " + N(n) }, { "ts", 0L } });
            Assert.That(NetChat.GroupMessages(gid).Count, Is.LessThan(5), "TEAM chat: a flood is dropped");
            Assert.That(NetChat.GroupMessages(gid).Count, Is.EqualTo(3), "... (3 at once from a member, then one a second)");
            clock.TicksUs += 10L * 1000 * 1000;                                // (its bucket full again)
            host.C.OnGchat(guest.Id, new GDict { { "k", "gchat" }, { "x", 42L }, { "ts", 0L } });
            Assert.That(NetChat.GroupMessages(gid).Count, Is.EqualTo(3), "TEAM chat: a line that is not text is dropped");
            host.C.OnGchat(guest.Id, new GDict { { "k", "gchat" }, { "x", "ok" }, { "ts", 0L } });
            Assert.That(NetChat.GroupMessages(gid).Count, Is.EqualTo(4), "... (not for its rate: a text line goes now)");
            NetChat.GroupMarkRead(gid);
            Assert.That(NetChat.GroupUnread(gid) == 0 && NetChat.GroupMessages("another").Count == 0, Is.True,
                "TEAM chat: read marks; another group starts empty");
        }

        // ---------------------------------------------------------------- not in the Godot tests: TEAM / ROOM chat

        /// send_group_chat's answers: "NO GROUP" (none, or not in it yet), "OFFLINE", "EMPTY", "WAIT", "" (the line kept
        /// with this phone's name and id at the wall clock's second, the lobby told). What goes to the group room
        /// (_group_send) is STEP 3's.
        [Test]
        public void SendGroupChatAsCloudGdDoes()
        {
            var me = new LobbyPhone(clock, 1, lobby: false);
            me.Game.Profile["name"] = "LONEWOLF";
            int changed = 0;
            me.C.GroupChatChanged += () => changed++;
            Assert.That(me.C.SendGroupChat("hello"), Is.EqualTo("NO GROUP"), "no group: NO GROUP");
            string gid = new string('a', 32);
            me.C.Grp = new GDict { { "gid", gid }, { "joining", false } };
            me.C.Connected = false;
            Assert.That(me.C.SendGroupChat("hello"), Is.EqualTo("OFFLINE"), "not on the relay");
            me.C.Connected = true;
            Assert.That(me.C.SendGroupChat("日本"), Is.EqualTo("EMPTY"), "nothing left once cleaned");
            Assert.That(changed, Is.EqualTo(0));
            clock.UnixTime = 1765000123.9;
            Assert.That(me.C.SendGroupChat("go go go!"), Is.EqualTo(""), "it goes");
            Assert.That(NetChat.GroupMessages(gid), Is.EqualTo(new List<object> { Line(1765000123L, true, "LONEWOLF", "GO GO GO!", me.Id) }),
                "kept: [ts, mine, this player's name, the line, this phone's id]");
            Assert.That(NetChat.GroupUnread(gid) == 0 && changed == 1, Is.True, "this phone's own line is not unread; the lobby is told");
            Assert.That(me.C.SendGroupChat("go"), Is.EqualTo("WAIT"));
            clock.TicksUs += 1000 * 1000;
            Assert.That(me.C.SendGroupChat("go"), Is.EqualTo(""), "a second later the next one");
        }

        /// [Unity only] A muted member's lines leave the TEAM / ROOM chat at once and are not counted, and what comes meanwhile is
        /// not kept; once the mute is lifted what was said before it is there again. A blocked member's lines go too.
        [Test]
        public void AMutedMembersLinesAreNeitherShownNorCounted()
        {
            var me = new LobbyPhone(clock, 1, lobby: false);
            string gid = new string('c', 32), loud = Id("m1"), quiet = Id("m2");
            me.C.Grp = new GDict { { "gid", gid } };
            me.C.Group = new GDict
            {
                { "members", new List<object> { new GDict { { "id", loud }, { "name", "LOUD" } }, new GDict { { "id", quiet }, { "name", "QUIET" } } } },
            };
            NetVoice.Hub = new NetVoice(me.Game, null, clock, null, null, () => me.C);
            int changed = 0;
            me.C.GroupChatChanged += () => changed++;
            string Shown() => string.Join(" ", NetChat.GroupMessages(gid).ConvertAll(l => GV.Str(((List<object>)l)[3])));
            try
            {
                me.C.OnGchat(loud, new GDict { { "x", "one" } });
                me.C.OnGchat(quiet, new GDict { { "x", "two" } });
                me.C.OnGchat(loud, new GDict { { "x", "three" } });
                NetChat.GroupAdd(gid, 1, true, "ME", "MINE", me.Id);
                Assert.That((Shown(), NetChat.GroupUnread(gid)), Is.EqualTo(("ONE TWO THREE MINE", 3L)));
                NetVoice.SetMuted(loud, true);
                Assert.That((Shown(), NetChat.GroupUnread(gid)), Is.EqualTo(("TWO MINE", 1L)), "gone from the chat and its count");
                Assert.That(((GDict)((List<object>)me.Game.Profile["muted"])[0])["name"], Is.EqualTo("LOUD"), "kept with the member's name");
                me.C.OnGchat(loud, new GDict { { "x", "four" } });
                Assert.That(changed, Is.EqualTo(3), "a line while he is muted: nobody is told");
                me.C.OnGchat(quiet, new GDict { { "x", "five" } });
                Assert.That((Shown(), NetChat.GroupUnread(gid), changed), Is.EqualTo(("TWO MINE FIVE", 2L, 4)));
                NetVoice.SetMuted(loud, false);
                Assert.That((Shown(), NetChat.GroupUnread(gid)), Is.EqualTo(("ONE TWO THREE MINE FIVE", 4L)), "UNMUTE: what he said before is there again");
                NetVoice.SetMuted(loud, true);
                NetChat.GroupMarkRead(gid);
                NetVoice.SetMuted(loud, false);
                Assert.That(NetChat.GroupUnread(gid), Is.EqualTo(0), "the chat was read meanwhile");
                link.Blocked.Add(quiet);
                Assert.That(Shown(), Is.EqualTo("ONE THREE MINE"), "a blocked member's");
            }
            finally
            {
                NetVoice.ResetForTests();
            }
        }

        /// _on_gchat's other rules: text only, at most FRIEND_MAX * 4 characters as Godot counts them (code points: an
        /// emoji is one), cleaned to FRIEND_MAX; the sender's name from the group's members ("PLAYER" when it is not one,
        /// or has none); 3 lines at once from a member, then one a second; the wall clock's second; the lobby told.
        [Test]
        public void OnGchatAsCloudGdDoes()
        {
            var host = new LobbyPhone(clock, 1, lobby: false);
            string gid = new string('b', 32), m1 = Id("m1"), m2 = Id("m2"), m3 = Id("m3");
            host.C.Grp = new GDict { { "gid", gid } };
            host.C.Group = new GDict
            {
                { "members", new List<object> { new GDict { { "id", m1 }, { "name", "ONE" } }, new GDict { { "id", m2 } } } },
            };
            int changed = 0;
            host.C.GroupChatChanged += () => changed++;
            host.C.OnGchat(m1, new GDict { { "x", new string('A', 401) } });
            Assert.That(NetChat.GroupMessages(gid).Count == 0 && changed == 0, Is.True, "more than 400 characters: dropped");
            var many = new System.Text.StringBuilder();
            for (int i = 0; i < 399; i++)
                many.Append("😀");
            many.Append('a');
            host.C.OnGchat(m1, new GDict { { "x", many.ToString() } });
            Assert.That(NetChat.GroupMessages(gid), Is.EqualTo(new List<object> { Line(GV.Int(clock.UnixTime), false, "ONE", "A", m1) }),
                "400 characters as Godot counts them (399 emoji and a letter) are read, then cleaned");
            Assert.That(changed, Is.EqualTo(1), "the lobby is told");
            host.C.OnGchat(m1, new GDict { { "x", new string('B', 400) } });
            Assert.That(GV.Str(((List<object>)NetChat.GroupMessages(gid)[1])[3]), Is.EqualTo(new string('B', (int)NetChat.FRIEND_MAX)),
                "cut to " + N(NetChat.FRIEND_MAX) + " characters");
            host.C.OnGchat(m2, new GDict { { "x", "no name" } });
            host.C.OnGchat(m3, new GDict { { "x", "not a member" } });
            List<object> gm = NetChat.GroupMessages(gid);
            Assert.That(GV.Str(((List<object>)gm[2])[2]) == "PLAYER" && GV.Str(((List<object>)gm[3])[2]) == "PLAYER", Is.True,
                "a member without a name, or a sender who is not a member: PLAYER");
            host.C.OnGchat(m1, new GDict { { "x", "three" } });
            host.C.OnGchat(m1, new GDict { { "x", "four" } });
            Assert.That(NetChat.GroupMessages(gid).Count, Is.EqualTo(5), "m1's fourth line at once is dropped (3 at once)");
            clock.TicksUs += 1000 * 1000;
            host.C.OnGchat(m1, new GDict { { "x", "later" } });
            host.C.OnGchat(m1, new GDict { { "x", "too soon" } });
            Assert.That(NetChat.GroupMessages(gid).Count == 6 && changed == 6, Is.True, "... then one a second");
        }
    }
}
