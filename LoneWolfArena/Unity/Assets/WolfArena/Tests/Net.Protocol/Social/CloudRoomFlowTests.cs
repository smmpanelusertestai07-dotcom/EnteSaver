// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudRoomFlowTests.cs (NUnit; dotnet and Unity).
// Cloud.Rooms.cs and Cloud.Groups.cs as two (or three) phones play them through a relay (MemRelay: in memory, MQTT as
// the game's relay speaks it), frame by frame on one clock, each phone a whole Cloud on its own GameState with a golden
// TEST KEY (1 to 3: no account ever uses them): a room opened, joined by its ID and password (the tagged ask, the
// host's signed YES with the room group's keys, "gjoin", the roster), its places, START (the match server's ticket
// first: RoomStartWith), CLOSE, KICK and a host that goes away; a wrong password, another build's gun numbers, and the
// times a join waits: JOIN_TIMEOUT_MS with its asks again, ANSWER_WAIT_MS for an answer without a host tied,
// HELD_GAP_MS while the host holds it ("rwait"), and its end ("rend"). What went on the wire is checked as Godot's
// code makes and reads it (cloud.gd on main: the ask's fields, the signed answer's text, the tags). Unity only: the room's
// new keys when the host KICKs somebody (Tools/ported_from/gap_social.txt), for those in it, on the way in, or away then.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudRoomFlowTests
    {
        const string Pin = "4321";
        static readonly string R = Cloud.ROOT;
        TestSocialLink link;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            link = new TestSocialLink();
            NetRooms.Link = link;
            NetGroup.Link = link;
            NetChat.Link = link;
            NetMatch.Link = link;
        }

        [TearDown]
        public void Forget()
        {
            NetRooms.Frames = null;
            NetRooms.Link = null;
            NetGroup.Link = null;
            NetChat.Link = null;
            NetMatch.Link = null;
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) TwoPhones()
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "HOSTA");
            MemRelay.Phone b = r.Add("B", 2, "JOINB");
            r.Online();
            return (r, a, b);
        }

        /// A opens a room of `size` with Pin; the relay has its ask topic.
        static string Open(MemRelay r, MemRelay.Phone a, long size, bool isPublic = false)
        {
            string code = a.C.OpenRoom(Pin, new GDict(), "", size, isPublic);
            Assert.That(Cloud.IsRoomCode(code), Is.True, "a 6-digit room ID");
            r.Run(0.2);
            Assert.That(a.Filters, Does.Contain(R + "/c/" + code), "the host listens on its room's ask topic");
            return code;
        }

        /// p joins the room by its ID and password (a typed ID: no host tied yet) and sits in its group.
        static void Join(MemRelay r, MemRelay.Phone p, string code, string pin = Pin)
        {
            p.C.JoinRoom(code, pin);
            r.Until(() => Seated(p), 0.016, 600);
        }

        static bool Seated(MemRelay.Phone p) => p.C.JoinState == "in" && p.C.InRoom() && !GV.Truthy(p.C.Grp.Get("joining"));

        static GDict MemberOf(MemRelay.Phone p, string id)
        {
            foreach (object o in (List<object>)p.C.Group["members"])
            {
                if (o is GDict m && GV.Str(m.Get("id", "")) == id)
                    return m;
            }
            return null;
        }

        static int Members(MemRelay.Phone p) => p.C.Group.Get("members") is List<object> m ? m.Count : 0;

        // ---------------------------------------------------------------- open, join by code, the seats, START

        [Test]
        public void OpenJoinByCodeStart_DuoRoom_OverTheRelay()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            Assert.That(a.C.InRoom() && a.C.RoomCode == code && a.C.RoomPin == Pin, Is.True, "A hosts the room");
            Assert.That(a.C.RoomStartWhy(), Is.EqualTo("BOTH TEAMS NEED A PLAYER"), "alone: no START");

            Join(r, b, code);

            // The ask as Godot's _tick_room makes it, on the room's topic.
            List<GDict> asks = a.HeardOn(R + "/c/" + code);
            Assert.That(asks.Count, Is.GreaterThanOrEqualTo(1), "A heard B's ask");
            GDict ask = asks[0];
            Assert.That(ask.Keys(), Is.EquivalentTo(new[] { "t", "from", "name", "bundle", "pk", "mac", "rv", "an", "hv", "wv" }));
            Assert.That(GV.Str(ask["t"]), Is.EqualTo("ask"));
            Assert.That(GV.Str(ask["from"]), Is.EqualTo(b.Id));
            Assert.That(GV.Str(ask["name"]), Is.EqualTo("JOINB"));
            Assert.That(GV.Str(ask["pk"]), Is.EqualTo(b.C.PkPem));
            Assert.That(GV.Str(ask["mac"]), Is.EqualTo(Cloud.RoomTag(Cloud.RoomKey(code, Pin), "ask", b.Id)), "tagged with the password's key");
            Assert.That(ask["rv"], Is.EqualTo(Core.Rules.RoomRules.TEXT_V));
            Assert.That(ask["hv"], Is.EqualTo(1L));
            Assert.That(ask["wv"], Is.EqualTo((long)Cloud.NumbersV()));
            Assert.That(GV.Str(ask["an"]), Has.Length.EqualTo(16).And.Match("^[0-9a-f]+$"), "the ask's nonce: 8 random bytes in hex");

            // The host's YES: signed over room_answer_text, with the room group's keys tagged with the password's key.
            GDict yes = b.HeardOn(R + "/u/" + b.Id).Find(d => GV.Str(d.Get("t", "")) == "rin");
            Assert.That(yes, Is.Not.Null, "B heard A's YES");
            string sec = GV.Str(yes["sec"]);
            Assert.That(GV.Str(yes["from"]), Is.EqualTo(a.Id));
            Assert.That(GV.Str(yes["code"]), Is.EqualTo(code));
            Assert.That(GV.Str(yes["an"]), Is.EqualTo(GV.Str(ask["an"])));
            Assert.That(GV.Str(yes["rt"]), Is.EqualTo(Cloud.RoomTag(Cloud.RoomKey(code, Pin), "rin" + sec, a.Id)));
            Assert.That(yes["wv"], Is.EqualTo((long)Cloud.NumbersV()), "B's ask said its gun numbers: the YES says A's");
            Assert.That(GV.IsNum(yes.Get("hn")), Is.True, "B's ask said hv: the YES carries A's counter");
            string text = Cloud.RoomAnswerText("rin", code, b.Id, GV.Str(ask["an"]), false, sec, GV.Int(yes["hn"]), GV.Int(yes["wv"]));
            Assert.That(Cloud.VerifySigned(GV.Str(yes["pk"]), text, GV.Str(yes["sig"])), Is.True, "signed by A's key");
            Assert.That(GV.Str(yes["pk"]), Is.EqualTo(a.C.PkPem));

            // Both phones see the same room: A leads, B in it; B's seat its first free place (BLUE first).
            Assert.That(GV.Str(b.C.Group["leader"]), Is.EqualTo(a.Id));
            Assert.That(GV.Str(b.C.Group["room"]), Is.EqualTo(code));
            Assert.That(b.C.JoiningCode(), Is.EqualTo(code));
            r.Until(() => Members(a) == 2 && Members(b) == 2, 0.016, 200);
            Assert.That(GV.Str(MemberOf(a, b.Id)["name"]), Is.EqualTo("JOINB"), "the host's roster names B as B said");
            Assert.That(GV.Str(MemberOf(b, a.Id)["name"]), Is.EqualTo("HOSTA"), "B's roster names A as A's roster says");
            Assert.That(GV.Int(MemberOf(a, b.Id)["team"]), Is.EqualTo(1L), "a room's newcomer: the side with fewer players (room_side)");
            Assert.That(GV.Int(MemberOf(b, b.Id)["team"]), Is.EqualTo(1L));
            Assert.That(a.C.RoomStartWhy(), Is.EqualTo(""), "a player on each side: the host may START");
            Assert.That(b.C.RoomStartWhy(), Is.EqualTo("ONLY THE HOST CAN START"));

            // B takes BLUE's second place: it asks the host ("gslot"), the host's roster shows the move; then back.
            Assert.That(b.C.RoomTake(0, 1), Is.True);
            r.Until(() => GV.Int(MemberOf(b, b.Id)["team"]) == 0, 0.016, 200);
            Assert.That(GV.Int(MemberOf(a, b.Id)["team"]), Is.EqualTo(0L));
            Assert.That(GV.Int(MemberOf(a, b.Id)["slot"]), Is.EqualTo(1L));
            Assert.That(a.C.RoomStartWhy(), Is.EqualTo("BOTH TEAMS NEED A PLAYER"));
            Assert.That(b.C.RoomTake(0, 0), Is.False, "the host's place is not a free one");
            Assert.That(b.C.RoomTake(1, 0), Is.True);
            r.Until(() => GV.Int(MemberOf(a, b.Id)["team"]) == 1, 0.016, 200);
            Assert.That(a.C.RoomStartWhy(), Is.EqualTo(""));
            Assert.That(a.C.RoomStarting(), Is.False);

            // START: the match server's ticket first; when it fails nothing is sent.
            int tickets = 0;
            Assert.That(b.C.RoomStartWith(() => { tickets++; return ""; }), Is.EqualTo("ONLY THE HOST CAN START"));
            Assert.That(tickets, Is.EqualTo(0), "the checks first: no ticket for a player's START");
            Assert.That(a.C.RoomStartWith(() => { tickets++; return "CANNOT START"; }), Is.EqualTo("CANNOT START"));
            Assert.That(tickets, Is.EqualTo(1));
            r.Run(1.0);
            Assert.That(GV.Str(a.C.Group.Get("status", "")), Is.Not.EqualTo("in_match"), "no START went out");
            Assert.That(GV.Str(b.C.Group.Get("status", "")), Is.Not.EqualTo("in_match"));
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(""));

            Assert.That(a.C.RoomStartWith(() => { tickets++; return ""; }), Is.EqualTo(""));
            Assert.That(tickets, Is.EqualTo(2));
            Assert.That(GV.Str(a.C.Group["status"]), Is.EqualTo("in_match"));
            Assert.That(a.C.RoomStarting(), Is.True, "the room page says STARTING...");
            r.Until(() => GV.Str(b.C.Group.Get("status", "")) == "in_match", 0.016, 200);
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(code), "B's join knows its room started (room_keep)");
            Assert.That(b.C.RoomStarting(), Is.True);
            Assert.That(a.C.RoomStartWith(() => { tickets++; return ""; }), Is.EqualTo("A MATCH IS ALREADY STARTING"), "one START a match");
            Assert.That(tickets, Is.EqualTo(2), "no second ticket");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void SoloRoom_Start_TellsTheGuestInTheRoomsOwnMessage()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 1);
            Assert.That(a.C.RoomStartWhy(), Is.EqualTo("WAITING FOR A PLAYER"));
            Join(r, b, code);
            r.Until(() => !a.C.RoomGuest.IsEmpty(), 0.016, 100);
            Assert.That(GV.Str(a.C.RoomGuest["id"]), Is.EqualTo(b.Id), "SOLO: the player who joined is the 1 vs 1's other player");
            Assert.That(GV.Str(a.C.RoomGuest["name"]), Is.EqualTo("JOINB"));
            Assert.That(a.C.RoomStartWhy(), Is.EqualTo(""));

            // (the match server's 1 vs 1: "gstart" from the host in place of the relay's challenge "rc", Cloud.MatchCodes.cs;
            // CloudRoomCodeTests has the rest)
            Assert.That(a.C.RoomStartWith(() => ""), Is.EqualTo(""));
            Assert.That(a.C.RoomStarting(), Is.True, "the room page says STARTING...");
            r.Run(0.3);
            Assert.That(b.HeardOn(R + "/u/" + b.Id).Find(d => GV.Str(d.Get("t", "")) == "inv"), Is.Null, "no challenge to B");
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(code), "B's join knows its room started");
            Assert.That(b.C.RoomStarting(), Is.True);
            Assert.That(a.C.RoomStartWhy(), Is.EqualTo("A MATCH IS ALREADY STARTING"));
        }

        [Test]
        public void SoloRoom_APlayerWhoNeverCameIn_IsNotItsOtherPlayerAnyMore()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 1);
            b.C.JoinRoom(code, Pin);
            r.Until(() => b.SaidOn(R + "/c/" + code).Count > 0, 0.016, 200);
            b.Stopped = true;                    // (CANCEL before the host's answer is there)
            r.Until(() => !a.C.RoomGuest.IsEmpty(), 0.016, 200);
            Assert.That(b.C.InRoom(), Is.False);
            b.C.LeaveJoin();
            b.Stopped = false;
            int changed = 0;
            a.C.RoomChanged += () => changed++;
            r.Run(Cloud.INVITE_TIMEOUT_MS / 1000.0 + 2.0, 0.05);
            Assert.That((a.C.RoomGuest.IsEmpty(), changed > 0), Is.EqualTo((true, true)), "the place is free again, and the page hears it");
            Join(r, b, code);
            r.Run(0.5);
            Assert.That(GV.Str(a.C.RoomGuest["id"]), Is.EqualTo(b.Id), "who joins then is the other player");
        }

        // ---------------------------------------------------------------- CLOSE, KICK, the host gone

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void Close_EveryPlayerHearsTheRoomIsClosed()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            Join(r, b, code);
            int changed = 0;
            b.C.RoomChanged += () => changed++;
            a.C.CloseRoom();
            Assert.That(a.C.RoomCode, Is.EqualTo(""));
            Assert.That(a.C.InRoom(), Is.False);
            r.Until(() => !b.C.InRoom(), 0.016, 200);
            Assert.That(a.Filters, Does.Not.Contain(R + "/c/" + code), "the host stops listening on the room's ask topic");
            Assert.That(b.C.JoinState, Is.EqualTo(""));
            Assert.That(b.C.RoomNotice, Is.EqualTo("THE HOST CLOSED ROOM " + code));
            Assert.That(changed, Is.GreaterThanOrEqualTo(1), "the lobby is told");
            Assert.That(b.C.Group.IsEmpty(), Is.True);
            r.Run(0.2);
            Assert.That(b.Filters, Has.None.StartsWith(R + "/g/"), "B left the room's group topics (its voice's too)");

            // Asked again, the closed room answers nobody: the join gives up after JOIN_TIMEOUT_MS.
            b.C.JoinRoom(code, Pin);
            r.Run(Cloud.JOIN_TIMEOUT_MS / 1000.0 - 1.0, 0.1);
            Assert.That(b.C.JoinState, Is.EqualTo("asking"));
            r.Run(2.0, 0.1);
            Assert.That(b.C.JoinState, Is.EqualTo("none"));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void Kick_ThePlayerIsOutAndNotLetInAgain()
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "HOSTA");
            MemRelay.Phone b = r.Add("B", 2, "JOINB");
            MemRelay.Phone c = r.Add("C", 3, "THIRDC");
            r.Online();
            string code = Open(r, a, 2);
            Join(r, b, code);
            Join(r, c, code);
            r.Until(() => Members(a) == 3 && Members(b) == 3 && Members(c) == 3, 0.016, 200);

            b.C.KickFromGroup(c.Id);
            r.Run(0.5);
            Assert.That(Members(a), Is.EqualTo(3), "only the host KICKs");
            Assert.That(c.C.InRoom(), Is.True);

            a.C.KickFromGroup(c.Id);
            Assert.That(a.C.RoomKicked.Has(c.Id), Is.True, "the host remembers the KICK");
            r.Until(() => !c.C.InRoom(), 0.016, 200);
            Assert.That(c.C.RoomNotice, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM " + code));
            r.Until(() => Members(b) == 2, 0.016, 200);
            Assert.That(MemberOf(b, c.Id), Is.Null, "the others' roster loses C");
            Assert.That(Members(a), Is.EqualTo(2));

            // C asks again with the right password: the host does not answer a KICKed player.
            int answers = c.HeardOn(R + "/u/" + c.Id).Count;
            c.C.JoinRoom(code, Pin);
            r.Run(6.0, 0.05);
            Assert.That(a.HeardOn(R + "/c/" + code).FindAll(d => GV.Str(d.Get("from", "")) == c.Id).Count, Is.GreaterThanOrEqualTo(2), "C asked again");
            Assert.That(c.HeardOn(R + "/u/" + c.Id).Count, Is.EqualTo(answers), "no answer");
            Assert.That(c.C.JoinState, Is.EqualTo("asking"));
            r.Run(Cloud.JOIN_TIMEOUT_MS / 1000.0, 0.1);
            Assert.That(c.C.JoinState, Is.EqualTo("none"));
            Assert.That(c.C.InRoom(), Is.False);
        }

        // ---------------------------------------------------------------- new keys when somebody is put out (Unity only)

        /// The room's keys as `p` has them, in hex.
        static string Keys(MemRelay.Phone p) => GStr.HexEncode((byte[])p.C.Grp["aes"]) + " " + GStr.HexEncode((byte[])p.C.Grp["mac"]);

        /// What `p` said in the room from its message `from` on that `keys` open: the kinds.
        static List<string> OpenedWith(string keys, MemRelay.Phone p, int from)
        {
            string[] k = keys.Split(' ');
            var kinds = new List<string>();
            for (int i = from; i < p.Said.Count; i++)
            {
                if (!p.Said[i].topic.StartsWith(R + "/g/", StringComparison.Ordinal))
                    continue;
                GDict d = p.C.Unseal(p.Said[i].payload, GStr.HexDecode(k[0]), GStr.HexDecode(k[1]));
                if (!d.IsEmpty())
                    kinds.Add(GV.Str(d["k"]));
            }
            return kinds;
        }

        /// Where `of` sits in the room as `on` shows it: the team and the slot ((-1, -1): not in it).
        static (long, long) SeatOf(MemRelay.Phone on, MemRelay.Phone of)
        {
            GDict m = MemberOf(on, of.Id);
            return m == null ? (-1L, -1L) : (GV.Int(m["team"]), GV.Int(m["slot"]));
        }

        /// `p`'s link is back: its Cloud makes a new socket, and the relay takes it.
        static void Back(MemRelay r, MemRelay.Phone p) =>
            r.Until(() =>
            {
                if (p.Ws.State == WsState.Connecting)
                    p.Ws.State = WsState.Open;
                return p.C.Connected;
            }, 0.05, 2000);

        /// A hosts a SQUAD room, B and C sit in it.
        static (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c, string code) RoomOfThree()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            MemRelay.Phone c = r.Add("C", 3, "THIRDC");
            r.Online();
            string code = Open(r, a, 4);
            Join(r, b, code);
            Join(r, c, code);
            r.Until(() => Members(a) == 3 && Members(b) == 3 && Members(c) == 3, 0.016, 200);
            return (r, a, b, c, code);
        }

        [Test]
        public void AfterAKick_TheRoomHasNewKeys_AndTheOthersGoOn()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c, string code) = RoomOfThree();
            MemRelay.Phone d = r.Add("D", 0, "FOURTHD");
            r.Online();
            Join(r, d, code);
            r.Until(() => Members(b) == 4 && Members(c) == 4 && Members(d) == 4, 0.016, 200);
            string before = Keys(a);
            Assert.That((Keys(b), Keys(c), Keys(d)), Is.EqualTo((before, before, before)), "one room, one pair of keys");
            int said = a.Said.Count;

            Assert.That(b.C.RoomTake(0, 3), Is.True);     // (B asks for a place in the very moment of the KICK)
            long asked = GV.Int(b.C.Grp["seq"]);
            a.C.KickFromGroup(c.Id);
            r.Until(() => !c.C.InRoom() && Members(b) == 3 && Members(d) == 3, 0.016, 200);
            Assert.That(c.C.RoomNotice, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM " + code));
            Assert.That(Keys(a), Is.Not.EqualTo(before));
            Assert.That((Keys(b), Keys(d)), Is.EqualTo((Keys(a), Keys(a))), "everyone who stays has the new ones");
            List<string> last = OpenedWith(before, a, said);
            Assert.That(last.GetRange(0, 2), Is.EqualTo(new[] { "gkick", "gkey" }), "the KICK, and the new keys, wrapped for each of the others");
            Assert.That(last.GetRange(2, last.Count - 2), Is.All.EqualTo("gkey"), "and once more for one who spoke under the former ones");
            r.Until(() => SeatOf(b, b) == (0L, 3L) && SeatOf(d, b) == (0L, 3L), 0.016, 200);
            Assert.That(GV.Int(((GDict)d.C.Grp["their"]).Get(b.Id, -1L)), Is.GreaterThanOrEqualTo(asked), "what was on its way then still counts");

            // the room goes on under the new keys: nobody falls silent, a place taken shows on every phone
            var from = new Dictionary<MemRelay.Phone, int> { [a] = a.Said.Count, [b] = b.Said.Count, [d] = d.Said.Count };
            r.Run((Cloud.GROUP_SLOW_TIMEOUT_MS + 5000) / 1000.0, 0.05);
            Assert.That((Members(a), Members(b), Members(d)), Is.EqualTo((3, 3, 3)));
            Assert.That(d.C.RoomTake(1, 3), Is.True);
            r.Until(() => SeatOf(a, d) == (1L, 7L) && SeatOf(b, d) == (1L, 7L), 0.016, 200);
            foreach (KeyValuePair<MemRelay.Phone, int> p in from)
                Assert.That(OpenedWith(before, p.Key, p.Value), Is.Empty, p.Key.Name + ": nothing is said under the former ones");
            long heard = GV.Int(((GDict)b.C.Grp["their"]).Get(a.Id, -1L));
            string[] k = before.Split(' ');
            b.C.OnGroup(c.C.Seal(new GDict { { "k", "gchat" }, { "x", "HELLO" } }, a.Id, heard + 1000, GStr.HexDecode(k[0]), GStr.HexDecode(k[1])));
            Assert.That(GV.Int(((GDict)b.C.Grp["their"]).Get(a.Id, -1L)), Is.EqualTo(heard), "nor taken");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AfterAKick_WhatComesUnderTheFormerKeysHasABudgetOfItsOwn()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c, string _) = RoomOfThree();
            string[] k = Keys(a).Split(' ');
            a.C.KickFromGroup(c.Id);
            r.Until(() => !c.C.InRoom() && Members(b) == 2 && Keys(b) == Keys(a), 0.016, 200);
            long n = GV.Int(((GDict)a.C.Grp["their"]).Get(b.Id, -1L)) + 1000;
            r.Turn = p =>                       // (every frame more comes under the former keys than is checked in it, none of it signed)
            {
                for (int i = 0; p == a && i < 5; i++)
                    a.C.OnGroup(c.C.Seal(new GDict { { "k", "gbeat" }, { "sg", "none" } }, b.Id, n++, GStr.HexDecode(k[0]), GStr.HexDecode(k[1])));
            };
            r.Run(1.0);
            Assert.That(b.C.RoomTake(0, 3), Is.True);
            r.Until(() => SeatOf(a, b) == (0L, 3L) && SeatOf(b, b) == (0L, 3L), 0.016, 30);     // (what is said under the keys of now counts at once)
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AFullRoomsNewKeys_FitOneMessage()
        {
            (MemRelay r, MemRelay.Phone a, _) = TwoPhones();
            Open(r, a, 4);
            var wraps = new GDict();
            for (int i = 1; i < NetGroup.Cap(4, true); i++)
                wraps[new string((char)('a' + i), 32)] = new string('A', 344);     // (64 bytes under a 2048-bit key, as base64)
            Assert.That(a.C.GroupPacket(a.C.GroupKeysMsg(1000, wraps)).Length, Is.LessThanOrEqualTo((int)Cloud.MAX_MESSAGE));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void APlayerAwayDuringAKick_HasTheNewKeysOnceBack()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c, string code) = RoomOfThree();
            string before = Keys(a);
            r.Cut(b);
            r.Frame();
            a.C.KickFromGroup(c.Id);
            r.Run(1.0);
            Assert.That(Keys(b), Is.EqualTo(before), "B has heard nothing");
            Back(r, b);
            r.Until(() => Members(b) == 2, 0.016, 200);
            Assert.That(Keys(b), Is.EqualTo(Keys(a)).And.Not.EqualTo(before));
            Assert.That(b.C.InRoom() && b.C.JoinState == "in" && b.C.RoomNotice == "", Is.True);
            Assert.That(b.C.RoomTake(0, 3), Is.True);
            r.Until(() => SeatOf(a, b) == (0L, 3L) && SeatOf(b, b) == (0L, 3L), 0.016, 200);

            // two KICKs while B is away: the keys of now, not those between
            MemRelay.Phone d = r.Add("D", 0, "FOURTHD");
            r.Online();
            Join(r, d, code);
            r.Until(() => Members(b) == 3, 0.016, 200);
            string then = Keys(a);
            a.C.RoomKicked.Erase(c.Id);
            Join(r, c, code);
            r.Until(() => Members(b) == 4, 0.016, 200);
            r.Cut(b);
            r.Frame();
            a.C.KickFromGroup(c.Id);
            r.Run(0.2);
            a.C.KickFromGroup(d.Id);
            Back(r, b);
            r.Until(() => Members(b) == 2, 0.016, 200);
            Assert.That(Keys(b), Is.EqualTo(Keys(a)).And.Not.EqualTo(then));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void APlayerOnTheWayInDuringAKick_GetsIn()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            MemRelay.Phone c = r.Add("C", 3, "THIRDC");
            r.Online();
            string code = Open(r, a, 2);
            Join(r, c, code);
            string before = Keys(a);
            b.C.JoinRoom(code, Pin);
            r.Until(() => b.C.InRoom(), 0.016, 600);
            Assert.That(Keys(b) == before && MemberOf(a, b.Id) == null, Is.True, "B has the keys, its place is not taken yet");
            a.C.KickFromGroup(c.Id);
            r.Until(() => Seated(b) && Members(a) == 2, 0.016, 200);
            Assert.That(Keys(b), Is.EqualTo(Keys(a)).And.Not.EqualTo(before));
            r.Until(() => Members(b) == 2, 0.016, 200);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AKickOfOneOnTheWayIn_ChangesTheKeysToo()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            string before = Keys(a);
            a.C.KickFromGroup(new string('e', 32));
            Assert.That(Keys(a), Is.EqualTo(before), "one who never had them");
            b.C.JoinRoom(code, Pin);
            r.Until(() => b.C.InRoom(), 0.016, 600);
            a.C.KickFromGroup(b.Id);
            Assert.That(Keys(a), Is.Not.EqualTo(before));
            before = Keys(a);
            a.C.KickFromGroup(b.Id);
            Assert.That(Keys(a), Is.EqualTo(before), "once");
            r.Run(2.0);
            Assert.That(Members(a), Is.EqualTo(1), "he does not get in");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ABlockOfOneWhoIsNotInTheRoom_ChangesTheKeysHeWasLetInWith()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c, string code) = RoomOfThree();
            string before = Keys(a);
            a.C.DropPlayer(new string('e', 32));
            Assert.That(Keys(a), Is.EqualTo(before), "one who never had them");
            c.C.LeaveJoin();
            r.Until(() => Members(a) == 2 && Members(b) == 2, 0.016, 200);
            Assert.That(Keys(a), Is.EqualTo(before), "he has gone by himself");
            a.C.DropPlayer(c.Id);
            r.Until(() => Keys(a) != before && Keys(b) == Keys(a), 0.016, 200);
            before = Keys(a);
            a.C.DropPlayer(c.Id);
            Assert.That(Keys(a), Is.EqualTo(before), "once");

            // the same for one on the way in, whose place is free again
            MemRelay.Phone d = r.Add("D", 0, "FOURTHD");
            r.Online();
            d.C.JoinRoom(code, Pin);
            r.Until(() => d.C.InRoom(), 0.016, 600);
            Assert.That(MemberOf(a, d.Id), Is.Null);
            a.C.DropPlayer(d.Id);
            Assert.That(((GDict)a.C.Grp["invited"]).Has(d.Id), Is.False);
            r.Until(() => Keys(a) != before && Keys(b) == Keys(a), 0.016, 200);
            r.Run(1.0);
            Assert.That((Members(a), Members(b)), Is.EqualTo((2, 2)));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void APlayerKickedWhileAway_HearsItOnceBack()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c, string code) = RoomOfThree();
            r.Cut(c);
            r.Frame();
            a.C.KickFromGroup(c.Id);
            r.Run(1.0);
            Assert.That(c.C.InRoom(), Is.True);
            Back(r, c);
            r.Until(() => !c.C.InRoom(), 0.016, 200);
            Assert.That(c.C.RoomNotice, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM " + code));
            Assert.That((Members(a), Members(b)), Is.EqualTo((2, 2)));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void HostGoesAway_ThePlayerHearsItAfterTheGroupsTimeout()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            Join(r, b, code);
            r.Run(1.0);
            // (both phones of this version: they beat GROUP_SLOW_BEAT_S, and a silent one has left after
            // GROUP_SLOW_TIMEOUT_MS: _group_timeout_ms)
            Assert.That(b.C.GroupTimeoutMs(a.Id), Is.EqualTo(Cloud.GROUP_SLOW_TIMEOUT_MS));
            Assert.That(b.C.GroupBeatS(), Is.EqualTo(Cloud.GROUP_SLOW_BEAT_S));
            a.Stopped = true;                   // (the host's app is killed: no frame, no beat, no goodbye)
            r.Cut(a);
            r.Run(Cloud.GROUP_SLOW_TIMEOUT_MS / 1000.0 - Cloud.GROUP_SLOW_BEAT_S - 1.0, 0.05);
            Assert.That(b.C.InRoom(), Is.True, "before GROUP_SLOW_TIMEOUT_MS the room is still there");
            r.Until(() => !b.C.InRoom(), 0.05, 300);
            Assert.That(b.C.RoomNotice, Is.EqualTo("THE HOST OF ROOM " + code + " LEFT"));
            Assert.That(b.C.JoinState, Is.EqualTo(""));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void PlayerLeaves_TheHostsRosterLosesIt()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            Join(r, b, code);
            r.Until(() => Members(a) == 2, 0.016, 200);
            b.C.LeaveJoin();
            Assert.That(b.C.InRoom(), Is.False);
            r.Until(() => Members(a) == 1, 0.016, 200);
            Assert.That(a.C.InRoom(), Is.True, "the room stays open");
        }

        // ---------------------------------------------------------------- the answers a join can get

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WrongPassword_IsAnsweredWrongOnceTheAnswerWaitIsOver()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            b.C.JoinRoom(code, "0000");
            r.Until(() => b.HeardOn(R + "/u/" + b.Id).Count > 0, 0.016, 300);
            GDict no = b.HeardOn(R + "/u/" + b.Id)[0];
            Assert.That(GV.Str(no["t"]), Is.EqualTo("rno"));
            Assert.That(no.Has("full"), Is.False, "a wrong password is not a full room");
            Assert.That(no.Has("sec"), Is.False, "no keys for a wrong password");
            Assert.That(no["wv"], Is.EqualTo((long)Cloud.NumbersV()));
            Assert.That(Cloud.VerifySigned(GV.Str(no["pk"]),
                Cloud.RoomAnswerText("rno", code, b.Id, GV.Str(no["an"]), false, "", -1, GV.Int(no["wv"])), GV.Str(no["sig"])), Is.True);
            // A typed ID ties no host yet: a NO waits ANSWER_WAIT_MS for a YES of another phone that knows the room.
            Assert.That(b.C.JoinState, Is.EqualTo("asking"));
            r.Run((Cloud.ANSWER_WAIT_MS - 300) / 1000.0, 0.02);
            Assert.That(b.C.JoinState, Is.EqualTo("asking"), "still within ANSWER_WAIT_MS");
            r.Until(() => b.C.JoinState != "asking", 0.02, 100);
            Assert.That(b.C.JoinState, Is.EqualTo("wrong"));
            Assert.That(b.C.InRoom(), Is.False);
            Assert.That(Members(a), Is.EqualTo(1));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WrongPassword_ToAJoinTiedToTheHost_CountsAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            b.C.JoinRoom(code, "0000", new GDict { { "id", a.Id }, { "pk", a.C.PkPem } });
            r.Until(() => b.C.JoinState != "asking", 0.016, 300);
            Assert.That(b.C.JoinState, Is.EqualTo("wrong"));
            Assert.That(b.C.JoinCard()["id"], Is.EqualTo(a.Id), "TRY ANOTHER PASSWORD asks the same host");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void FullRoom_IsAnsweredFull()
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "HOSTA");
            MemRelay.Phone b = r.Add("B", 2, "JOINB");
            MemRelay.Phone c = r.Add("C", 3, "THIRDC");
            r.Online();
            string code = Open(r, a, 1);        // SOLO: two players
            Join(r, b, code);
            c.C.JoinRoom(code, Pin, new GDict { { "id", a.Id }, { "pk", a.C.PkPem } });
            r.Until(() => c.C.JoinState != "asking", 0.016, 300);
            Assert.That(c.C.JoinState, Is.EqualTo("full"));
            Assert.That(c.C.InRoom(), Is.False);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void OtherGunNumbers_HostRefusesAndPlayerReadsAnotherVersion()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            // An ask of a build with other gun numbers (as B's own, with another "wv"): ROOM IS FULL, signed with A's.
            b.C.JoinRoom(code, Pin);
            string an = GV.Str(b.C.Join["an"]);
            b.C.Join["ask_t"] = 1000.0;         // (B's own asks wait: this one goes instead)
            b.C.PublishJson(R + "/c/" + code, new GDict
            {
                { "t", "ask" }, { "from", b.Id }, { "name", "JOINB" }, { "bundle", "default" }, { "pk", b.C.PkPem },
                { "mac", Cloud.RoomTag(Cloud.RoomKey(code, Pin), "ask", b.Id) }, { "rv", Core.Rules.RoomRules.TEXT_V },
                { "an", an }, { "hv", 1L }, { "wv", Cloud.NumbersV() + 1L },
            });
            r.Until(() => b.HeardOn(R + "/u/" + b.Id).Count > 0, 0.016, 300);
            GDict no = b.HeardOn(R + "/u/" + b.Id)[0];
            Assert.That(GV.Str(no["t"]), Is.EqualTo("rno"));
            Assert.That(no["full"], Is.EqualTo(true));
            Assert.That(no["wv"], Is.EqualTo((long)Cloud.NumbersV()));
            Assert.That(Members(a), Is.EqualTo(1), "not let in");

            // An ask without "wv" (every build up to 1.13.0): ROOM IS FULL, without A's numbers.
            b.Heard.Clear();
            a.C.InboxBudget = 10.0;
            b.C.PublishJson(R + "/c/" + code, new GDict
            {
                { "t", "ask" }, { "from", b.Id }, { "name", "JOINB" }, { "bundle", "default" }, { "pk", b.C.PkPem },
                { "mac", Cloud.RoomTag(Cloud.RoomKey(code, Pin), "ask", b.Id) }, { "rv", Core.Rules.RoomRules.TEXT_V }, { "an", an },
            });
            r.Until(() => b.HeardOn(R + "/u/" + b.Id).Count > 0, 0.016, 300);
            GDict old = b.HeardOn(R + "/u/" + b.Id)[0];
            Assert.That(old["full"], Is.EqualTo(true));
            Assert.That(old.Has("wv"), Is.False);

            // A host of other gun numbers says YES (signed, its "wv" another): the join ends, "version", no keys taken.
            (MemRelay r2, MemRelay.Phone h, MemRelay.Phone p) = TwoPhones();
            p.C.JoinRoom("246802", Pin, new GDict { { "id", h.Id }, { "pk", h.C.PkPem } });
            string an2 = GV.Str(p.C.Join["an"]);
            h.C.RoomAnswer(p.Id, new GDict { { "t", "rin" }, { "from", h.Id }, { "code", "246802" }, { "wv", Cloud.NumbersV() + 1L } }, an2, "246802");
            r2.Until(() => p.C.JoinState != "asking", 0.016, 100);
            Assert.That(p.C.JoinState, Is.EqualTo("version"));
            Assert.That(p.C.InRoom(), Is.False);
        }

        // ---------------------------------------------------------------- the times a join waits

        /// (Not as in the Godot game, where such a join ends after JOIN_TIMEOUT_MS: its host may be in another app, Rooms/GroupAway.cs.)
        [Test]
        public void NobodyHostsTheId_TheJoinAsksEveryTwoSecondsThenGivesUp()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            int changed = 0;
            b.C.RoomChanged += () => changed++;
            b.C.JoinRoom("777777", Pin);
            Assert.That(b.C.JoinState, Is.EqualTo("asking"));
            Assert.That(changed, Is.EqualTo(1));
            r.Run(Cloud.JOIN_TIMEOUT_MS / 1000.0 - 0.5, 0.05);
            Assert.That(b.SaidOn(R + "/c/777777").Count, Is.InRange(7, 8), "an ask at once, then every 2 s");
            r.Run((GroupAway.WAIT_MS - Cloud.JOIN_TIMEOUT_MS) / 1000.0, 0.05);
            Assert.That(b.C.JoinState, Is.EqualTo("asking"), "within GroupAway.WAIT_MS");
            int asks = b.SaidOn(R + "/c/777777").Count;
            r.Run(1.0, 0.05);
            Assert.That(b.C.JoinState, Is.EqualTo("none"), "past GroupAway.WAIT_MS: no such room");
            Assert.That(changed, Is.EqualTo(2));
            r.Run(4.0, 0.05);
            Assert.That(b.SaidOn(R + "/c/777777").Count, Is.EqualTo(asks), "no more asks once it ended");
        }

        [Test]
        public void NotARoomId_IsNeverAsked()
        {
            (MemRelay r, MemRelay.Phone _, MemRelay.Phone b) = TwoPhones();
            b.C.JoinRoom("12345", Pin);
            Assert.That(b.C.JoinState, Is.EqualTo("none"));
            Assert.That(b.C.Join.IsEmpty(), Is.True);
            r.Run(3.0, 0.05);
            Assert.That(b.Said.FindAll(s => s.topic.StartsWith(R + "/c/", StringComparison.Ordinal)), Is.Empty);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void SeatedPlayer_AsksNoMore_ItsGroupsBeatsTellTheRoomIsThere()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            Join(r, b, code);
            int asks = b.SaidOn(R + "/c/" + code).Count;
            r.Run(30.0, 0.05);
            Assert.That(b.SaidOn(R + "/c/" + code).Count, Is.EqualTo(asks), "seated: no asks");
            Assert.That(b.C.JoinState, Is.EqualTo("in"), "the join does not time out while seated");
            Assert.That(b.C.InRoom(), Is.True);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void HeldJoin_WaitsHeldGap_ThenRendEndsIt()
        {
            (MemRelay r, MemRelay.Phone h, MemRelay.Phone p) = TwoPhones();
            const string code = "135790";
            p.C.JoinRoom(code, Pin, new GDict { { "id", h.Id }, { "pk", h.C.PkPem } });
            string an = GV.Str(p.C.Join["an"]);
            // The host plays its room's match: it holds the join ("rwait", signed), the join waits HELD_GAP_MS from it.
            h.C.RoomAnswer(p.Id, new GDict { { "t", "rwait" }, { "from", h.Id }, { "code", code } }, an, code, "rsig-k");
            r.Until(() => p.C.RoomHeld(), 0.016, 100);
            Assert.That(p.C.JoinState, Is.EqualTo("asking"));
            r.Run(Cloud.JOIN_TIMEOUT_MS / 1000.0 + 1.0, 0.1);
            Assert.That(p.C.JoinState, Is.EqualTo("asking"), "held: JOIN_TIMEOUT_MS does not end it");
            r.Run((Cloud.HELD_GAP_MS - Cloud.JOIN_TIMEOUT_MS) / 1000.0, 0.1);
            Assert.That(p.C.JoinState, Is.EqualTo("none"), "HELD_GAP_MS after the last rwait: it ends");

            // A host's "rend": the room will not open again.
            p.C.JoinRoom(code, Pin, new GDict { { "id", h.Id }, { "pk", h.C.PkPem } });
            an = GV.Str(p.C.Join["an"]);
            h.C.RoomAnswer(p.Id, new GDict { { "t", "rend" }, { "from", h.Id }, { "code", code } }, an, code, "rsig-k");
            r.Until(() => p.C.JoinState != "asking", 0.016, 100);
            Assert.That(p.C.JoinState, Is.EqualTo("closed"));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void HeldJoin_FromAnyoneButTheTiedHost_CountsForNothing()
        {
            var r = new MemRelay();
            MemRelay.Phone h = r.Add("H", 1, "HOSTA");
            MemRelay.Phone p = r.Add("P", 2, "JOINB");
            MemRelay.Phone x = r.Add("X", 3, "OTHERX");
            r.Online();
            const string code = "135791";
            p.C.JoinRoom(code, Pin, new GDict { { "id", h.Id }, { "pk", h.C.PkPem } });
            string an = GV.Str(p.C.Join["an"]);
            x.C.RoomAnswer(p.Id, new GDict { { "t", "rend" }, { "from", x.Id }, { "code", code } }, an, code, "rsig-k");
            x.C.RoomAnswer(p.Id, new GDict { { "t", "rno" }, { "from", x.Id }, { "code", code } }, an, code);
            r.Run(Cloud.ANSWER_WAIT_MS / 1000.0 + 1.0, 0.05);
            Assert.That(p.C.JoinState, Is.EqualTo("asking"), "another phone cannot end a join tied to its host");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void UnsignedAnswer_CountsOnlyWhenNoSignedOneCameWithinTheAnswerWait()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = Open(r, a, 2);
            MemRelay.Phone x = r.Add("X", 3, "OTHERX");
            x.C.StartLobby();
            x.Ws.State = WsState.Open;
            r.Until(() => x.C.Connected, 0.016, 60);
            // Another phone answers first, without a signature (as a 1.10.x host would): a NO.
            b.C.JoinRoom(code, Pin);
            b.C.Join["ask_t"] = 1000.0;         // (B's ask waits a moment: X answers first)
            x.C.RoomAnswer(b.Id, new GDict { { "t", "rno" }, { "from", x.Id }, { "code", code } }, "");
            r.Run(0.3);
            Assert.That(b.C.JoinState, Is.EqualTo("asking"), "held ANSWER_WAIT_MS");
            b.C.Join["ask_t"] = 0.0;            // B asks; the real host's signed YES comes within the wait
            r.Until(() => Seated(b), 0.016, 300);
            Assert.That(GV.Str(b.C.Group["leader"]), Is.EqualTo(a.Id), "the signed YES won");
            r.Run(Cloud.ANSWER_WAIT_MS / 1000.0 + 0.5, 0.05);
            Assert.That(b.C.JoinState, Is.EqualTo("in"), "the held NO counts for nothing");
        }

        // ---------------------------------------------------------------- a public room's card

        [Test]
        public void PublicRoom_ItsCardIsOnTheListWhileOpen()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            Services.Register<IClock>(r.Clock);  // (NetRooms' clock: the app's)
            b.C.StartRooms("lobby");
            r.Run(0.3);
            Assert.That(b.Filters, Does.Contain(R + "/rm/+"), "B listens to the room cards");
            string code = Open(r, a, 2, true);
            for (int i = 0; i < 40; i++)
            {
                NetRooms.Hub().Process(0.05, a.C, r.Clock.TicksMs);
                r.Frame(0.05);
            }
            Assert.That(a.SaidOn(R + "/rm/" + a.Id).Count, Is.GreaterThanOrEqualTo(1), "A's card went out");
            Assert.That(NetRooms.Hub().ByCode(code).IsEmpty(), Is.False, "the list has the room by its ID");
            a.C.CloseRoom();
            NetRooms.Hub().Stop(a.C);
            r.Run(0.5);
        }

        /// net_rooms.gd process runs once a frame (Engine.get_process_frames()), whoever calls: the lobby's call and
        /// Cloud's (the host away in its room's match) in one frame count its delta once, though they read the clock
        /// on either side of a millisecond; two frames in one millisecond count both deltas.
        [Test]
        public void PublicRoom_ItsCardCountsOnceAFrame_WhoeverCalls()
        {
            (MemRelay r, MemRelay.Phone a, _) = TwoPhones();
            Services.Register<IClock>(r.Clock);  // (NetRooms' clock: the app's)
            Open(r, a, 2, true);
            long frame = 1;
            NetRooms.Frames = () => frame;
            NetRooms hub = NetRooms.Hub();
            long ms = r.Clock.TicksMs;
            hub.Process(0.05, a.C, ms);
            Assert.That(hub.Every, Is.EqualTo(NetRooms.CARD_EVERY_S), "the card went out (online)");
            hub.Process(0.05, a.C, ms + 1);
            Assert.That(hub.Every, Is.EqualTo(NetRooms.CARD_EVERY_S), "the same frame a millisecond later: not again");
            frame++;
            hub.Process(0.05, a.C, ms + 1);
            Assert.That(hub.Every, Is.EqualTo(NetRooms.CARD_EVERY_S - 0.05).Within(1e-9), "the next frame in the same millisecond counts");
            hub.Process(0.05, a.C, ms + 2);
            Assert.That(hub.Every, Is.EqualTo(NetRooms.CARD_EVERY_S - 0.05).Within(1e-9), "once a frame");
            NetRooms.Frames = null;              // none: once a tick time (a test's, a tool's)
            hub.Process(0.05, a.C, ms + 2);
            hub.Process(0.05, a.C, ms + 2);
            Assert.That(hub.Every, Is.EqualTo(NetRooms.CARD_EVERY_S - 0.1).Within(1e-9));
            a.C.CloseRoom();
            hub.Stop(a.C);
        }

        /// The card's host is ShareName() (ProfileToShare: the profile's name while it verified, else cleaned): a
        /// profile that verifies again with the same name object (GameState.Profile set to itself) is a new card at
        /// once, not when something else changes.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void PublicRoom_TheCardsHostFollowsTheShareRule()
        {
            (MemRelay r, MemRelay.Phone a, _) = TwoPhones();
            Services.Register<IClock>(r.Clock);  // (NetRooms' clock: the app's)
            Open(r, a, 2, true);
            NetRooms hub = NetRooms.Hub();
            string Host() => GV.Str(a.SaidOn(R + "/rm/" + a.Id).FindLast(d => d.Has("host"))?.Get("host", "") ?? "");
            // A profile.json whose signature fails, and a name the profile holds that only a verified one shares as it is.
            a.Files.Files[GameState.PROFILE_PATH] = GStr.Utf8("{\"name\": \"LEADA\", \"profile_version\": 3, \"_sig\": \"0000\"}");
            a.Game.LoadAll();
            Assert.That(a.Game.ProfileVerified, Is.False, "(the edited file did not verify)");
            a.Game.Profile["name"] = " lead a ";
            Assert.That(a.C.ShareName(), Is.EqualTo("LEAD A"), "(what leaves the phone is cleaned)");
            long ms = r.Clock.TicksMs;
            hub.Process(0.05, a.C, ms);
            r.Frame(0.05);
            Assert.That(Host(), Is.EqualTo(a.C.ShareName()), "the card says the cleaned name");
            a.Game.Profile = a.Game.Profile;    // (the same profile, now as a verified one: its name object unchanged)
            Assert.That(a.Game.ProfileVerified && a.C.ShareName() == " lead a ", Is.True, "(the profile's own name may leave the phone)");
            hub.Process(0.05, a.C, ms + 50);
            r.Frame(0.05);
            Assert.That(Host(), Is.EqualTo(" lead a "), "a new card at once");
            a.C.CloseRoom();
            hub.Stop(a.C);
        }
    }
}
