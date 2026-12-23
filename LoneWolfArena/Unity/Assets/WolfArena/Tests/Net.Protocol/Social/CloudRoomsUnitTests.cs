// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudRoomsUnitTests.cs (NUnit; dotnet and Unity).
// Cloud.Rooms.cs and Cloud.Groups.cs held to the Godot unit tests of the custom rooms on main 25416e0, check by check
// (each check's message is Godot's; a check of several things asserts each on its own, under that message):
// - tests/weapons_unit.gd _room_guard, 13 of its 14 checks: the guard of the gun numbers (Weapons.NUMBERS_V in the
//   ask, in the host's answers and roster, signed with them; the card's "sv" SIGNS 3). The 14th, PAID CUSTOM's JOIN
//   on an older version's row, is the lobby's (LobbyFriends.join_paid); two checks leave out a part another lane owns
//   (the fee that comes back, ServerApi.paid_alive: the server lane's; the row's UPDATE, RoomDetails.free_state: the
//   rooms lane's).
// - tests/menus_unit.gd _room_signed, all 23 checks: the host's signed answers (tied to the card's key, to the ask's
//   nonce, to the password's proof for a typed ID; an unsigned answer held ANSWER_WAIT_MS), the room's signed KICK,
//   CLOSE, roster and START (forged in the host's name: nothing), the roster's signature kept while it says the same,
//   the 1 vs 1 START from the host only, and the biggest signed roster within a message.
// - tests/menus_unit.gd _room_held, all 13 checks: a room whose match started (room_keep): its host away still
//   hears the room's asks and answers its players "rwait" (signed; a wrong password, an ask without a nonce, a
//   KICKed player: nothing), a player's join held HELD_GAP_MS after the host's last word, past REJOIN_TIMEOUT_MS
//   while the host keeps saying so; the host back opens the same room (its KICKs kept), or tells the players who
//   asked "rend" (signed) when it will not. (Godot's SpyCloud.left, the topics it unsubscribed: Cloud.Subs here.)
// The phones: Godot makes a key for each; here the golden test keys 1 to 3 and TestKeys' three (made once a run).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudRoomsUnitTests
    {
        static readonly string R = Cloud.ROOT;
        FakeClock clock;
        TestSocialLink link;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            Services.Register<IClock>(clock);   // (NetRooms' clock: the app's)
            link = new TestSocialLink();
            NetRooms.Link = link;
            NetGroup.Link = link;
            NetChat.Link = link;
            NetMatch.Link = link;
        }

        [TearDown]
        public void Forget()
        {
            NetRooms.Link = null;
            NetGroup.Link = null;
            NetChat.Link = null;
            NetMatch.Link = null;
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        /// A connected phone with golden test key 1 to 3, or (4 to 6) TestKeys' key 0 to 2.
        LobbyPhone Phone(int key)
        {
            var p = new LobbyPhone(clock, key <= 3 ? key : 1, lobby: false);
            if (key > 3)
                p.C.UseKey(TestKeys.Get(key - 4));
            return p;
        }

        /// The last message `c` published to `to`'s inbox ({} when none: _room_guard's answer_to).
        static GDict AnswerTo(LobbyPhone c, string to)
        {
            List<GDict> said = c.Published(R + "/u/" + to);
            return said.Count > 0 ? said[said.Count - 1] : new GDict();
        }

        static string T(GDict d) => GV.Str(d.Get("t", ""));

        [Test]
        public void RoomGuard_WeaponsUnit()
        {
            LobbyPhone host = Phone(1), guest = Phone(2), old = Phone(3);
            string code = host.C.OpenRoom("", new GDict { { "name", "GATE" } }, "654399", 2, true);
            byte[] key = Cloud.RoomKey(code, "");
            guest.C.JoinRoom(code, "", new GDict { { "id", host.Id }, { "pk", host.C.PkPem } });
            guest.C.TickRoom(0.1);
            var ask = new GDict();
            foreach (GDict m in guest.Published(R + "/c/" + code))
            {
                if (T(m) == "ask")
                    ask = m;
            }
            Assert.That(Cloud.SameNumbers(ask), Is.True, "a room's join ask carries this build's gun numbers (" + GV.Str(ask.Get("wv")) + ")");

            // an older build's ask (1.13.0: "rv", "an", "hv", no "wv") at a DUO room and at a SOLO one
            const string oldAn = "0011223344556677";
            var oldAsk = new GDict
            {
                { "t", "ask" }, { "from", old.Id }, { "name", "OLD" }, { "bundle", "default" }, { "pk", old.C.PkPem },
                { "mac", Cloud.RoomTag(key, "ask", old.Id) }, { "rv", Core.Rules.RoomRules.TEXT_V }, { "an", oldAn }, { "hv", 1L },
            };
            host.C.InboxBudget = 8.0;
            host.C.OnRoomAsk(oldAsk);
            GDict no = AnswerTo(host, old.Id);
            string why = "a build with the numbers before is not let into the room: ROOM IS FULL, signed as it checks it (" + T(no) + ")";
            Assert.That(T(no), Is.EqualTo("rno"), why);
            Assert.That(GV.Truthy(no.Get("full", false)), Is.True, why);
            Assert.That(no.Has("wv"), Is.False, why);
            Assert.That((host.C.Grp.Get("invited") as GDict ?? new GDict()).Has(old.Id), Is.False, why);
            Assert.That(Cloud.VerifySigned(host.C.PkPem, Cloud.RoomAnswerText("rno", code, old.Id, oldAn, true, ""), GV.Str(no.Get("sig", ""))),
                Is.True, why);
            LobbyPhone solo = Phone(4);
            string soloCode = solo.C.OpenRoom("", new GDict(), "654398", 1, true);
            GDict soloAsk = oldAsk.Duplicate();
            soloAsk["mac"] = Cloud.RoomTag(Cloud.RoomKey(soloCode, ""), "ask", old.Id);
            solo.C.InboxBudget = 8.0;
            solo.C.OnRoomAsk(soloAsk);
            why = "... nor into a SOLO room: no 1 vs 1 to START (its fee is never at stake)";
            Assert.That(solo.C.RoomGuest.IsEmpty(), Is.True, why);
            Assert.That(T(AnswerTo(solo, old.Id)), Is.EqualTo("rno"), why);
            Assert.That(solo.C.StartRoomMatch(), Is.False, why);
            solo.C.CloseRoom();

            // this build's ask: let in, the answer with the host's numbers, signed with them
            host.C.InboxBudget = 8.0;
            host.C.OnRoomAsk(ask);
            GDict yes = AnswerTo(host, guest.Id);
            GDict forged = yes.Duplicate();
            forged.Erase("wv");
            guest.C.OnRoomAnswer(host.Id, forged);
            why = "this build's ask: YES with the host's numbers, which its signature covers (a copy without them is not the host's answer)";
            Assert.That(T(yes), Is.EqualTo("rin"), why);
            Assert.That(Cloud.SameNumbers(yes), Is.True, why);
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), why);
            Assert.That(guest.C.InRoom(), Is.False, why);
            guest.C.OnRoomAnswer(host.Id, yes);
            Assert.That(guest.C.JoinState, Is.EqualTo("in"), "... and the YES lets the player in");
            Assert.That(guest.C.InRoom(), Is.True, "... and the YES lets the player in");
            host.C.OnGroup(guest.C.GroupPacket(new GDict { { "k", "gjoin" }, { "name", "GUEST" }, { "bundle", "default" } }));
            guest.C.OnGroup(host.C.GroupPacket(host.C.RosterMsg()));
            why = "the room's roster says the host's numbers, and seats the player";
            Assert.That(GV.Truthy(guest.C.Grp.Get("joining")), Is.False, why);
            Assert.That(Cloud.SameNumbers(host.C.RosterMsg()), Is.True, why);
            GDict other = host.C.RosterMsg();
            other["wv"] = Cloud.NumbersV() + 1;
            other["status"] = "searching";
            guest.C.OnGroup(host.C.GroupPacket(other));
            why = "a roster of the host with other numbers puts the player out: ANOTHER VERSION (a second line)";
            Assert.That(guest.C.InRoom(), Is.False, why);
            Assert.That(guest.C.JoinState, Is.EqualTo(""), why);
            Assert.That(guest.C.RoomNotice, Does.Contain("ANOTHER VERSION"), why);
            guest.C.RoomNotice = "";

            // a host of the numbers before (1.13.0: signed answers, no "wv"): never joined from here
            LobbyPhone ohost = Phone(5);
            string ocode = ohost.C.OpenRoom("", new GDict { { "name", "OLDER" } }, "654397", 2, true);
            byte[] okey = Cloud.RoomKey(ocode, "");
            Func<string, GDict> oldYes = an =>     // (an "" nonce: the answer goes unsigned, as a 1.10.x host's)
            {
                GDict msg = ohost.C.RoomYes(guest.C.PkPem, okey, true);
                ohost.C.RoomAnswer(guest.Id, msg, an);
                return msg;
            };
            guest.C.JoinRoom(ocode, "", new GDict { { "id", ohost.Id }, { "pk", ohost.C.PkPem } });
            guest.C.OnRoomAnswer(ohost.Id, oldYes(GV.Str(guest.C.Join["an"])));
            why = "an older version's YES: no keys taken, the join ends (ROOM ... ANOTHER VERSION) [and a fee paid for it comes back: "
                + "ServerApi.paid_alive, the server lane's]";
            Assert.That(guest.C.JoinState, Is.EqualTo("version"), why);
            Assert.That(guest.C.InRoom(), Is.False, why);
            guest.C.JoinRoom(code, "", new GDict { { "id", host.Id }, { "pk", host.C.PkPem } });
            var noNew = new GDict { { "t", "rno" }, { "from", host.Id }, { "code", code }, { "full", true }, { "wv", Cloud.NumbersV() + 1 } };
            host.C.RoomAnswer(guest.Id, noNew, GV.Str(guest.C.Join["an"]));
            guest.C.OnRoomAnswer(host.Id, noNew);
            Assert.That(guest.C.JoinState, Is.EqualTo("version"), "a NO that says other numbers (a newer host's) reads ANOTHER VERSION, not FULL");

            // a typed ID: only the older host's YES that proves the password ends the join
            guest.C.JoinRoom(ocode, "");
            LobbyPhone thief = Phone(6);
            thief.C.OpenRoom("9999", new GDict { { "name", "THIEF" } }, ocode, 2, true);     // (its own group's keys, another password)
            string tsec = thief.C.RoomSec(guest.C.PkPem);
            var bad = new GDict
            {
                { "t", "rin" }, { "from", thief.Id }, { "code", ocode }, { "sec", tsec },
                { "rt", Cloud.RoomTag(Cloud.RoomKey(ocode, "9999"), "rin" + tsec, thief.Id) },
            };
            thief.C.RoomAnswer(guest.Id, bad, GV.Str(guest.C.Join["an"]));
            guest.C.OnRoomAnswer(thief.Id, bad);
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), "a typed ID: another version's YES without the password's proof changes nothing");
            guest.C.OnRoomAnswer(ohost.Id, oldYes(GV.Str(guest.C.Join["an"])));
            why = "... the real older host's YES ends it: ANOTHER VERSION, tied to nothing";
            Assert.That(guest.C.JoinState, Is.EqualTo("version"), why);
            Assert.That(guest.C.InRoom(), Is.False, why);
            Assert.That(GV.Str(guest.C.Join.Get("host", "")), Is.EqualTo(""), why);

            // a 1.10.x host (unsigned, no "wv"): after the wait for a signed answer, ANOTHER VERSION
            guest.C.JoinRoom(ocode, "");
            guest.C.OnRoomAnswer(ohost.Id, oldYes(""));
            guest.C.RoomAnswerLate(clock.TicksMs + Cloud.ANSWER_WAIT_MS + 50);
            why = "an unsigned YES without the numbers (a 1.10.x host's): ANOTHER VERSION after the wait";
            Assert.That(guest.C.JoinState, Is.EqualTo("version"), why);
            Assert.That(guest.C.InRoom(), Is.False, why);
            guest.C.LeaveJoin();

            // the list: an older version's card (its "sv" below SIGNS) is UPDATE, not OPEN, never QUICK JOIN's
            var mine = GodotJson.ParseString(NetRooms.CardJson(new GDict
            {
                { "host", "H" }, { "name", "R" }, { "size", 1L }, { "filled", 1L }, { "total", 2L }, { "rules", "X" }, { "pw", false },
                { "code", "123456" },
            }, "id", "pk", 1, TestKeys.Get(0))) as GDict ?? new GDict();
            var hub = new NetRooms();
            long tk = clock.TicksMs;
            var e13 = new GDict
            {
                { "id", GStr.Left(GStr.Sha256Text("h13"), 32) }, { "name", "R13" }, { "host", "H" }, { "size", 1L }, { "filled", 1L },
                { "total", 2L }, { "rules", "" }, { "pw", false }, { "code", "131313" }, { "ts", (long)clock.UnixTime }, { "seen", tk + 600000 },
                { "first", 1L }, { "sv", 2L }, { "rank", 2L }, { "playing", false },
            };
            hub.Cards[GV.Str(e13["id"])] = e13;
            why = "the room's card says this version (sv " + GV.Str(mine.Get("sv", 0L)) + "); a 1.13.0 host's room (sv 2) is UPDATE: not OPEN, "
                + "not QUICK JOIN's [RoomDetails.free_state's UPDATE: the rooms lane's]";
            Assert.That(NetRooms.SIGNS, Is.EqualTo(3L), why);
            Assert.That(GV.Int(mine.Get("sv", 0L)), Is.EqualTo(NetRooms.SIGNS), why);
            Assert.That(NetRooms.Joinable(e13), Is.False, why);
            Assert.That(hub.QuickPick(tk).IsEmpty(), Is.True, why);
            Assert.That(GV.Int(hub.Count(tk).Get("open", -1L)), Is.EqualTo(0L), why);
            foreach (LobbyPhone c in new[] { host, guest, old, ohost, thief })
                c.C.CloseRoom();
        }

        /// String.repeat(n)
        static string Rep(string s, int n)
        {
            var sb = new System.Text.StringBuilder(s.Length * n);
            for (int i = 0; i < n; i++)
                sb.Append(s);
            return sb.ToString();
        }

        static int Members(LobbyPhone p) => (p.C.Group.Get("members") as List<object>)?.Count ?? 0;

        [Test]
        public void RoomSigned_MenusUnit()
        {
            LobbyPhone host = Phone(1), guest = Phone(2), thief = Phone(3);
            string code = host.C.OpenRoom("", new GDict { { "name", "MINE" } }, "654321", 2, true);
            thief.C.OpenRoom("", new GDict { { "name", "MINE" } }, code, 2, true);     // (a second "room" with the same ID, to answer in the host's place)
            byte[] key = Cloud.RoomKey(code, "");
            // the answer a host gives to a join ask, as _on_room_ask makes it (with the host's gun numbers, "wv", signed:
            // this build's ask says its own; without them it is another version's YES)
            Func<LobbyPhone, string, GDict> bare = (from, nonce) =>     // (a 1.10.x host's: no gun numbers)
            {
                string sec = from.C.RoomSec(guest.C.PkPem);
                var msg = new GDict { { "t", "rin" }, { "from", from.Id }, { "code", code }, { "sec", sec }, { "rt", Cloud.RoomTag(key, "rin" + sec, from.Id) } };
                from.C.RoomAnswer(guest.Id, msg, nonce);
                return msg;
            };
            Func<LobbyPhone, string, GDict> rin = (from, nonce) =>
            {
                string sec = from.C.RoomSec(guest.C.PkPem);
                var msg = new GDict
                {
                    { "t", "rin" }, { "from", from.Id }, { "code", code }, { "sec", sec }, { "rt", Cloud.RoomTag(key, "rin" + sec, from.Id) },
                    { "wv", Cloud.NumbersV() },
                };
                from.C.RoomAnswer(guest.Id, msg, nonce);
                return msg;
            };
            Func<long> late = () => clock.TicksMs + Cloud.ANSWER_WAIT_MS + 50;
            // a join from the list is tied to the host its card names
            guest.C.JoinRoom(code, "", new GDict { { "id", host.Id }, { "pk", host.C.PkPem } });
            string an = GV.Str(guest.C.Join["an"]);
            guest.C.OnRoomAnswer(thief.Id, new GDict { { "t", "rno" }, { "from", thief.Id }, { "code", code } });
            guest.C.RoomAnswerLate(late());
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), "an unsigned NO from anyone does not end a join from the list");
            guest.C.OnRoomAnswer(thief.Id, rin(thief, an));
            guest.C.OnRoomAnswer(host.Id, rin(thief, an));
            guest.C.RoomAnswerLate(late());
            string why = "another host's signed YES (even in the host's name) does not let it into another room";
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), why);
            Assert.That(guest.C.InRoom(), Is.False, why);
            guest.C.OnRoomAnswer(host.Id, rin(host, "00ff00ff00ff00ff"));
            why = "the host's answer to another ask (an old one sent again) does not count";
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), why);
            Assert.That(guest.C.InRoom(), Is.False, why);
            host.C.RoomLetIn(guest.Id);
            guest.C.OnRoomAnswer(host.Id, rin(host, an));
            why = "the host's signed YES lets it in, tied to the host's key";
            Assert.That(guest.C.JoinState, Is.EqualTo("in"), why);
            Assert.That(guest.C.InRoom(), Is.True, why);
            Assert.That(GV.Str(guest.C.Group.Get("leader", "")), Is.EqualTo(host.Id), why);
            Assert.That(GV.Str(guest.C.Grp.Get("host_pk", "")), Is.EqualTo(host.C.PkPem), why);

            // in the room: the host's roster counts with its signature only
            host.C.OnGroup(guest.C.GroupPacket(new GDict { { "k", "gjoin" }, { "name", "GUEST" }, { "bundle", "default" } }));
            byte[] roster = host.C.GroupPacket(host.C.RosterMsg());
            guest.C.OnGroup(roster);
            why = "the host's signed roster puts the player in the room";
            Assert.That(Members(host), Is.EqualTo(2), why);
            Assert.That(Members(guest), Is.EqualTo(2), why);
            Assert.That(GV.Truthy(guest.C.Grp.Get("joining")), Is.False, why);
            string hs = GV.Str(host.C.Grp.Get("hs", ""));
            Func<GDict, byte[]> forge = msg =>       // (what any player in the room could send in the host's name)
                guest.C.Seal(msg, host.Id, clock.UnixMs + 500000, guest.C.Grp["aes"] as byte[], guest.C.Grp["mac"] as byte[]);
            guest.C.OnGroup(forge(new GDict { { "k", "gkick" }, { "id", guest.Id } }));
            guest.C.OnGroup(forge(new GDict { { "k", "gend" } }));
            guest.C.OnGroup(forge(new GDict
            {
                { "k", "groster" }, { "members", new List<object> { new List<object> { host.Id, "HOST", "default", 0L, 0L } } }, { "mode", "lonewolf" },
                { "size", 2L }, { "status", "idle" }, { "found", 0L },
            }));
            guest.C.OnGroup(forge(new GDict
            {
                { "k", "gstart" }, { "room", Rep("ab", 16) }, { "aes", "" }, { "mac", "" }, { "size", 2L }, { "roster", new List<object>() },
            }));
            why = "a KICK, CLOSE, roster or START in the host's name without its signature changes nothing";
            Assert.That(guest.C.InRoom(), Is.True, why);
            Assert.That(Members(guest), Is.EqualTo(2), why);
            Assert.That(guest.C.JoinState, Is.EqualTo("in"), why);
            Assert.That(guest.C.SessionMulti, Is.False, why);
            guest.C.Grp["leader_ms"] = 0L;
            guest.C.OnGroup(forge(new GDict { { "k", "gbeat" } }));
            Assert.That(GV.Int(guest.C.Grp["leader_ms"]), Is.EqualTo(0L), "... and does not pass for a sign of life of the host");
            guest.C.OnGroup(host.C.GroupPacket(host.C.RosterMsg()));
            why = "the roster's beat (the same roster again) costs the host no new signature and counts";
            Assert.That(GV.Int(guest.C.Grp["leader_ms"]), Is.GreaterThan(0L), why);
            Assert.That(GV.Str(host.C.Grp.Get("hs", "")), Is.EqualTo(hs), why);
            host.C.Group["status"] = "searching";
            guest.C.OnGroup(host.C.GroupPacket(host.C.RosterMsg()));
            why = "a changed roster is signed anew and counts";
            Assert.That(GV.Str(guest.C.Group.Get("status", "")), Is.EqualTo("searching"), why);
            Assert.That(GV.Str(host.C.Grp.Get("hs", "")), Is.Not.EqualTo(hs), why);
            guest.C.OnGroup(roster);
            Assert.That(GV.Str(guest.C.Group.Get("status", "")), Is.EqualTo("searching"), "an old signed roster sent again changes nothing");
            byte[] packet = host.C.GroupPacket(host.C.RosterMsg());
            Assert.That(packet.Length, Is.LessThanOrEqualTo(Cloud.MAX_MESSAGE),
                "the signed roster of a DUO room fits a message (" + packet.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes)");
            guest.C.OnGroup(host.C.GroupPacket(new GDict { { "k", "gkick" }, { "id", guest.Id } }));
            why = "the host's signed KICK puts the player out";
            Assert.That(guest.C.InRoom(), Is.False, why);
            Assert.That(guest.C.JoinState, Is.EqualTo(""), why);
            Assert.That(guest.C.RoomNotice, Does.Contain("REMOVED"), why);
            guest.C.RoomNotice = "";

            // the 1 vs 1 START of a room: only from the host the join is tied to, with its signed challenge
            guest.C.JoinRoom(code, "", new GDict { { "id", host.Id }, { "pk", host.C.PkPem } });
            var proven = new GDict { { "pk", host.C.PkPem }, { "sec", "c2Vj" }, { "sig", host.C.Sign(Cloud.InviteText(host.Id, guest.Id, "c2Vj")) } };
            why = "a room's START counts from its host only, with the host's signature";
            Assert.That(guest.C.RoomHostSays(host.Id, proven), Is.True, why);
            Assert.That(guest.C.RoomHostSays(host.Id, new GDict { { "sec", "c2Vj" } }), Is.False, why);
            Assert.That(guest.C.RoomHostSays(thief.Id, new GDict
            {
                { "pk", thief.C.PkPem }, { "sec", "c2Vj" }, { "sig", thief.C.Sign(Cloud.InviteText(thief.Id, guest.Id, "c2Vj")) },
            }), Is.False, why);
            guest.C.LeaveJoin();

            // a typed ID (no card): the first host that proves itself is the join's host; an unsigned answer waits for a signed one
            guest.C.JoinRoom(code, "");
            an = GV.Str(guest.C.Join["an"]);
            guest.C.OnRoomAnswer(thief.Id, new GDict { { "t", "rno" }, { "from", thief.Id }, { "code", code } });
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), "a typed ID: an unsigned NO is held back (ANSWER_WAIT_MS)");
            guest.C.OnRoomAnswer(host.Id, rin(host, an));
            guest.C.RoomAnswerLate(late());
            why = "... and the host's signed YES that comes meanwhile wins: the join is tied to that host";
            Assert.That(guest.C.JoinState, Is.EqualTo("in"), why);
            Assert.That(guest.C.InRoom(), Is.True, why);
            Assert.That(GV.Str(guest.C.Grp.Get("host_pk", "")), Is.EqualTo(host.C.PkPem), why);
            Assert.That(GV.Str(guest.C.Join.Get("host", "")), Is.EqualTo(host.Id), why);
            guest.C.LeaveJoin();
            // Review of 1.11.0: a typed ID's join was tied to the first SIGNED YES before the password's proof, so anyone
            // who heard the ask could hold every private room's joins with a YES signed by a key of its own. Now only a
            // YES whose keys open the room (the password's tag) ties it; any other changes nothing.
            LobbyPhone ph = Phone(4);
            string pcode = ph.C.OpenRoom("4821", new GDict { { "name", "PRIV" } }, "", 2, false);
            thief.C.CloseRoom();
            thief.C.OpenRoom("", new GDict { { "name", "PRIV" } }, pcode, 2, false);     // (it does not know the password)
            guest.C.JoinRoom(pcode, "4821");
            an = GV.Str(guest.C.Join["an"]);
            guest.C.Join["t"] = 1000L;                // (a forged answer must not renew the join's patience)
            var noKeys = new GDict { { "t", "rin" }, { "from", thief.Id }, { "code", pcode } };
            thief.C.RoomAnswer(guest.Id, noKeys, an);
            string tsec = thief.C.RoomSec(guest.C.PkPem);
            var badTag = new GDict
            {
                { "t", "rin" }, { "from", thief.Id }, { "code", pcode }, { "sec", tsec }, { "rt", Cloud.RoomTag(Cloud.RoomKey(pcode, ""), "rin" + tsec, thief.Id) },
            };
            thief.C.RoomAnswer(guest.Id, badTag, an);
            guest.C.OnRoomAnswer(thief.Id, noKeys);
            guest.C.OnRoomAnswer(thief.Id, badTag);
            why = "a typed ID: a YES signed by another key without the password's proof ties nothing, lets nobody in, renews no patience";
            Assert.That(noKeys.Has("sig"), Is.True, why);
            Assert.That(badTag.Has("sig"), Is.True, why);
            Assert.That(GV.Str(guest.C.Join.Get("host", "")), Is.EqualTo(""), why);
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), why);
            Assert.That(guest.C.InRoom(), Is.False, why);
            Assert.That(GV.Int(guest.C.Join["t"]), Is.EqualTo(1000L), why);
            string psec = ph.C.RoomSec(guest.C.PkPem);
            var real = new GDict
            {
                { "t", "rin" }, { "from", ph.Id }, { "code", pcode }, { "sec", psec }, { "rt", Cloud.RoomTag(Cloud.RoomKey(pcode, "4821"), "rin" + psec, ph.Id) },
                { "wv", Cloud.NumbersV() },
            };
            ph.C.RoomAnswer(guest.Id, real, an);
            guest.C.OnRoomAnswer(ph.Id, real);
            why = "... and the real host's answer, with the password's proof, still lets the player in, tied to that host";
            Assert.That(guest.C.JoinState, Is.EqualTo("in"), why);
            Assert.That(guest.C.InRoom(), Is.True, why);
            Assert.That(GV.Str(guest.C.Join.Get("host", "")), Is.EqualTo(ph.Id), why);
            Assert.That(GV.Str(guest.C.Grp.Get("host_pk", "")), Is.EqualTo(ph.C.PkPem), why);
            guest.C.LeaveJoin();
            ph.C.CloseRoom();
            thief.C.CloseRoom();
            thief.C.OpenRoom("", new GDict { { "name", "MINE" } }, code, 2, true);
            // An unsigned answer (an answer over the host's signing budget; a 1.10.x host's) counts after the wait (nothing
            // is provable there). Changed on purpose (1.14, the guns' numbers): a 1.10.x host's YES says no gun numbers, so
            // its room is not joined any more (ANOTHER VERSION: its match would never start here); an unsigned YES with
            // this build's numbers is joined by its ID as before.
            guest.C.JoinRoom(code, "");
            GDict plain = rin(host, "");
            Assert.That(plain.Has("sig"), Is.False, "an ask without a nonce (a 1.10.x player's) is answered as before, unsigned");
            guest.C.OnRoomAnswer(host.Id, plain);
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), "an unsigned YES waits for a signed one");
            guest.C.RoomAnswerLate(late());
            why = "... then counts: the room is joined by its ID as before";
            Assert.That(guest.C.JoinState, Is.EqualTo("in"), why);
            Assert.That(guest.C.InRoom(), Is.True, why);
            Assert.That(GV.Str(guest.C.Grp.Get("host_pk", "")), Is.EqualTo(""), why);
            guest.C.OnGroup(forge(new GDict { { "k", "gend" } }));
            why = "(in such a room the host's messages are not provable: as in 1.10.x)";
            Assert.That(guest.C.InRoom(), Is.False, why);
            Assert.That(guest.C.RoomNotice, Does.Contain("CLOSED"), why);
            guest.C.RoomNotice = "";
            guest.C.JoinRoom(code, "");
            guest.C.OnRoomAnswer(host.Id, bare(host, ""));
            guest.C.RoomAnswerLate(late());
            why = "a 1.10.x host's unsigned YES (no gun numbers): ANOTHER VERSION, not joined";
            Assert.That(guest.C.JoinState, Is.EqualTo("version"), why);
            Assert.That(guest.C.InRoom(), Is.False, why);
            guest.C.LeaveJoin();

            // the biggest roster (a full SQUAD room, long names, CUSTOM rules) signed still fits a message
            LobbyPhone big = Phone(5);
            big.C.OpenRoom("2468", new GDict
            {
                { "name", Rep("W", (int)Core.Rules.RoomRules.NAME_MAX) }, { "hp", 150L }, { "speed", 120L }, { "zone", false },
            }, "111111", 4, true);
            string longAvatar = "", longBanner = "";
            foreach (string a in big.Game.AvatarIds())
                longAvatar = a.Length > longAvatar.Length ? a : longAvatar;
            foreach (string b in GameState.BANNERS)
                longBanner = b.Length > longBanner.Length ? b : longBanner;
            var members = (List<object>)big.C.Group["members"];
            for (int i = 1; i < 8; i++)
            {
                members.Add(new GDict
                {
                    { "id", Rep(i.ToString("x2", System.Globalization.CultureInfo.InvariantCulture), 16) }, { "name", Rep("W", 16) },
                    { "bundle", Rep("W", 16) }, { "team", (long)(i % 2) }, { "slot", (long)i },
                    { "lk", new List<object> { longAvatar, longBanner, Cloud.CARD_LEVEL_MAX } },     // (each seat's look too, 1.12)
                });
            }
            byte[] bigPacket = big.C.GroupPacket(big.C.RosterMsg());
            why = "the signed roster of a full SQUAD room fits a message with room to spare ("
                + bigPacket.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of 4096 bytes)";
            Assert.That(Members(big), Is.EqualTo(8), why);
            Assert.That(bigPacket.Length, Is.LessThanOrEqualTo(Cloud.MAX_MESSAGE * 3 / 4), why);
            foreach (LobbyPhone c in new[] { host, guest, thief, big })
                c.C.CloseRoom();
        }

        [Test, Category("NotOnThePhone")]   // (it opens a room by an ID it chose: never in a player's build)
        public void RoomHeld_MenusUnit()
        {
            LobbyPhone host = Phone(1), guest = Phone(2), thief = Phone(3);
            string code = host.C.OpenRoom("2468", new GDict { { "name", "MINE" } }, "654322", 1, false);
            string kickedId = Rep("ab", 16);
            host.C.RoomKicked[kickedId] = true;
            string topic = R + "/c/" + code;
            guest.C.JoinRoom(code, "2468", new GDict { { "id", host.Id }, { "pk", host.C.PkPem } });     // (tied to its host, as a join from the list is)
            guest.C.JoinState = "in";
            guest.C.HostReopens = true;
            guest.C.Join["started"] = true;
            // the room's match starts on both
            host.C.RoomKeep();
            host.C.CloseRoom();
            string why = "the room's match starts: the room closes, but its host still hears the room's asks";
            Assert.That(host.C.AwayCode(), Is.EqualTo(code), why);
            Assert.That(host.C.Subs.Has(topic), Is.True, why);
            Assert.That(host.C.RoomCode, Is.EqualTo(""), why);
            guest.C.RoomKeep();
            guest.C.LeaveJoin();
            // the player quits the match: back in the lobby it asks to be let in again
            why = "the player who left the match asks to be let back in";
            Assert.That(guest.C.RoomResume(), Is.True, why);
            Assert.That(guest.C.RoomWaitingHost(), Is.True, why);
            Assert.That(guest.C.RoomHeld(), Is.False, why);
            Func<LobbyPhone, byte[], string, byte[]> askOf = (c, k, an) => GStr.Utf8(GodotJson.Stringify(new GDict
            {
                { "t", "ask" }, { "from", c.Id }, { "name", "GUEST" }, { "bundle", "default" }, { "pk", c.C.PkPem },
                { "mac", Cloud.RoomTag(k, "ask", c.Id) }, { "rv", Core.Rules.RoomRules.TEXT_V }, { "an", an },
            }));
            Func<string, List<GDict>> answers = to => host.Published(R + "/u/" + to);
            host.C.OnPublish(topic, askOf(guest, guest.C.Join["key"] as byte[], GV.Str(guest.C.Join["an"])));
            List<GDict> said = answers(guest.Id);
            why = "the host away in the room's match answers its player's ask: wait (signed)";
            Assert.That(said.Count, Is.EqualTo(1), why);
            Assert.That(T(said[0]), Is.EqualTo("rwait"), why);
            Assert.That(said[0].Has("sig"), Is.True, why);
            Assert.That(GV.Str(said[0].Get("code", "")), Is.EqualTo(code), why);
            host.C.OnPublish(topic, askOf(thief, Cloud.RoomKey(code, "0000"), "00ff00ff00ff00ff"));
            host.C.OnPublish(topic, askOf(thief, Cloud.RoomKey(code, "2468"), ""));
            Assert.That(answers(thief.Id), Is.Empty, "... a wrong password, or an ask that could not check a signature, is not answered meanwhile");
            LobbyPhone kicked = Phone(4);
            kickedId = kicked.Id;
            ((GDict)host.C.RoomAgain["kicked"])[kickedId] = true;
            host.C.OnPublish(topic, askOf(kicked, Cloud.RoomKey(code, "2468"), "00ff00ff00ff00ff"));
            Assert.That(answers(kickedId), Is.Empty, "... nor a player its host KICKed from the room");
            GDict wait = said[0];
            // a wait in the host's name signed by another key, or without a signature: nothing
            var forged = new GDict { { "t", "rwait" }, { "from", host.Id }, { "code", code } };
            thief.C.RoomAnswer(guest.Id, forged, GV.Str(guest.C.Join["an"]), code);
            guest.C.OnInbox(forged);
            guest.C.OnInbox(new GDict { { "t", "rwait" }, { "from", host.Id }, { "code", code } });
            guest.C.RoomAnswerLate(clock.TicksMs + Cloud.ANSWER_WAIT_MS + 50);
            why = "a wait in the host's name that its key did not sign holds nothing";
            Assert.That(guest.C.RoomHeld(), Is.False, why);
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), why);
            long t0 = clock.TicksMs;
            guest.C.OnInbox(wait);
            why = "the host's signed wait holds the player's join";
            Assert.That(guest.C.RoomHeld(), Is.True, why);
            Assert.That(guest.C.RoomWaitingHost(), Is.True, why);
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), why);
            guest.C.TickRoom(0.1, t0 + Cloud.HELD_GAP_MS - 1000);
            guest.C.Join["t"] = t0 + Cloud.REJOIN_TIMEOUT_MS;               // (its host kept saying so, every ask, for a minute)
            guest.C.TickRoom(0.1, t0 + Cloud.REJOIN_TIMEOUT_MS + Cloud.HELD_GAP_MS - 1000);
            Assert.That(guest.C.JoinState, Is.EqualTo("asking"), "... past REJOIN_TIMEOUT_MS for as long as its host keeps saying so");
            guest.C.TickRoom(0.1, t0 + Cloud.REJOIN_TIMEOUT_MS + Cloud.HELD_GAP_MS + 1000);
            Assert.That(guest.C.JoinState, Is.EqualTo("none"),
                "... and gives up HELD_GAP_MS after the host's last word (the host's phone gone): NO ROOM FOUND");
            // the host back in the lobby: the same room opens again, its KICKs kept; its asks go to the open room
            why = "back in the lobby the host opens the same room again, its KICKs still kept";
            Assert.That(host.C.RoomResume(), Is.True, why);
            Assert.That(host.C.RoomCode, Is.EqualTo(code), why);
            Assert.That(host.C.RoomKicked.Has(kickedId), Is.True, why);
            Assert.That(host.C.AwayCode(), Is.EqualTo(""), why);
            // the room will not open again (another match starts on the host first): every player who asked hears it
            host.C.CloseRoom();
            host.C.RoomAgain = new GDict();
            host.C.OpenRoom("2468", new GDict { { "name", "MINE" } }, code, 1, false);
            host.C.RoomKeep();
            host.C.CloseRoom();
            guest.C.LeaveJoin();
            guest.C.RoomAgain = new GDict
            {
                { "host", false }, { "code", code }, { "key", Cloud.RoomKey(code, "2468") }, { "hid", host.Id }, { "pk", host.C.PkPem },
            };
            guest.C.RoomResume();
            host.C.OnPublish(topic, askOf(guest, guest.C.Join["key"] as byte[], GV.Str(guest.C.Join["an"])));
            List<GDict> back = answers(guest.Id);
            guest.C.OnInbox(back[back.Count - 1]);
            Assert.That(guest.C.RoomHeld(), Is.True, "(a player waits for the room's host again)");
            host.Forget();
            host.C.RoomKeep();                  // (a match that no room started)
            List<GDict> ends = answers(guest.Id);
            why = "the room will not open again: its host leaves its asks and tells the player who asked (signed)";
            Assert.That(host.C.AwayCode(), Is.EqualTo(""), why);
            Assert.That(host.C.Subs.Has(topic), Is.False, why);
            Assert.That(ends.Count, Is.EqualTo(1), why);
            Assert.That(T(ends[0]), Is.EqualTo("rend"), why);
            Assert.That(ends[0].Has("sig"), Is.True, why);
            guest.C.OnInbox(ends[0]);
            why = "... whose join ends at once: ROOM WAS CLOSED BY ITS HOST";
            Assert.That(guest.C.JoinState, Is.EqualTo("closed"), why);
            Assert.That(guest.C.RoomHeld(), Is.False, why);
        }
    }
}
