// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudGroupCodeTests.cs (NUnit; dotnet and Unity).
// Cloud.GroupCode.cs as two (or three) phones play it through a relay (MemRelay, as CloudRoomFlowTests): JOIN BY CODE
// with the leader's switch on (the tagged "gask" on the code's bucket, the leader's "gin" with the group's keys, the
// joiner's "gjoin" and the roster), with it off (the leader asked: code_asked and "gwait", ACCEPT, DECLINE, no answer in
// time), a code nobody holds, a full group, a leader the joiner blocked, a player the leader REMOVEd, the notices of
// join_group_code; and the group's DUEL (group_duel): a GROUP INVITE taken, then the leader's duel that the member's phone
// takes at once (its "gd" tag), and a duel from anyone else that it does not; the search side's roster (SendGroupRoster:
// the member's status and PLAYERS n/N follow at once). What went on the wire is checked as
// cloud.gd on main makes and reads it. Then the Godot tests of the section, as they call Cloud straight (no relay: Clouds
// over one GameState, as Godot's Game is one): tests/group_lobby_unit.gd 65f9cbc _group_code, _code_asks, _code_leftovers
// and _duel's Cloud half, tests/net_security_unit.gd 65f9cbc _code_ask_answer (on the relay in memory: it reads what went
// out); their keypad and GROUP bar texts (LobbySocial.pad_text, LobbyTeam.code_state_text) are the screens' (Tests/UI).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudGroupCodeTests
    {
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
            MemRelay.Phone a = r.Add("A", 1, "LEADA");
            MemRelay.Phone b = r.Add("B", 2, "JOINB");
            r.Online();
            return (r, a, b);
        }

        static int Members(MemRelay.Phone p) => p.C.Group.Get("members") is List<object> m ? m.Count : 0;

        static bool InGroupOf(MemRelay.Phone p, MemRelay.Phone leader) =>
            p.C.InGroup() && GV.Str(p.C.Group.Get("leader", "")) == leader.Id && !GV.Truthy(p.C.Grp.Get("joining", false));

        /// The leader's code (its own: a solo's, made once a run) and the bucket it listens on once its lobby runs.
        static string CodeOf(MemRelay r, MemRelay.Phone a)
        {
            string code = a.C.GroupCode();
            Assert.That(Cloud.IsGroupCode(code), Is.True, "a 10-digit GROUP CODE");
            r.Run(0.2);
            Assert.That(a.Filters, Does.Contain(R + "/gc/" + code.Substring(0, 2)), "the leader listens on its code's bucket");
            return code;
        }

        // ---------------------------------------------------------------- JOIN BY CODE on

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void JoinByCode_TheLeadersSwitchOn_LetsTheJoinerIn()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            a.C.SetCodeJoin(true);
            Assert.That(a.C.CodeOpen(), Is.True);

            Assert.That(b.C.JoinGroupCode(Cloud.CodeDisplay(code)), Is.EqualTo(""), "typed with its spaces: the bare digits go out");
            Assert.That(b.C.CodeState, Is.EqualTo("asking"));
            r.Until(() => InGroupOf(b, a) && Members(a) == 2, 0.016, 400);

            // The ask as Godot's _code_ask_msg makes it, on the code's bucket, tagged with the code's stretched key.
            List<GDict> asks = a.HeardOn(Cloud.CodeTopic(code));
            Assert.That(asks.Count, Is.GreaterThanOrEqualTo(1), "A heard B's ask");
            GDict ask = asks[0];
            Assert.That(ask.Keys(), Is.EquivalentTo(new[] { "t", "from", "name", "bundle", "pk", "mac" }));
            Assert.That(GV.Str(ask["t"]), Is.EqualTo("gask"));
            Assert.That(GV.Str(ask["from"]), Is.EqualTo(b.Id));
            Assert.That(GV.Str(ask["name"]), Is.EqualTo("JOINB"));
            Assert.That(GV.Str(ask["pk"]), Is.EqualTo(b.C.PkPem));
            byte[] key = a.C.CodeKey(code);
            Assert.That(GV.Str(ask["mac"]), Is.EqualTo(Cloud.CodeTag(key, "gask" + b.Id)));

            // The leader's "gin": the group's keys wrapped for B, tagged twice (the keys, and the leader's own key).
            GDict gin = b.HeardOn(R + "/u/" + b.Id).Find(d => GV.Str(d.Get("t", "")) == "gin");
            Assert.That(gin, Is.Not.Null, "B heard A's gin");
            Assert.That(gin.Keys(), Is.EquivalentTo(new[] { "t", "from", "name", "bundle", "sec", "rt", "pk", "rt2" }));
            string sec = GV.Str(gin["sec"]);
            Assert.That(GV.Str(gin["rt"]), Is.EqualTo(Cloud.CodeTag(key, "gin" + sec + a.Id)));
            Assert.That(GV.Str(gin["rt2"]), Is.EqualTo(Cloud.CodeTag(key, "gin2" + sec + a.Id + a.C.PkPem)));
            Assert.That(GV.Str(gin["name"]), Is.EqualTo("LEADA"));

            // Both phones see the same group: A leads, B in it with the leader's code; the join is done.
            Assert.That(GV.Str(b.C.Group["code"]), Is.EqualTo(code), "the leader's roster carries its code");
            Assert.That(b.C.GroupCode(), Is.EqualTo(code), "a member shows the leader's code");
            Assert.That(b.C.CodeOpen(), Is.True, "the roster said JOIN BY CODE is on (cj)");
            Assert.That(b.C.CodeState, Is.EqualTo(""), "in the group: the join by code is over");
            Assert.That(GV.Str(b.C.Grp["lpk"]), Is.EqualTo(a.C.PkPem), "the leader signs in its room: its key kept");
            Assert.That(a.C.IsGroupLeader() && !b.C.IsGroupLeader(), Is.True);
            r.Run(0.3);
            Assert.That(b.Filters.FindAll(f => f.StartsWith(R + "/gc/", StringComparison.Ordinal)), Is.Empty, "a member listens on no bucket");
        }

        [Test]
        public void JoinGroupCode_TheNotices()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            Assert.That(b.C.JoinGroupCode("12345"), Is.EqualTo("A GROUP CODE HAS 10 DIGITS"));
            Assert.That(b.C.JoinGroupCode("12345abcde"), Is.EqualTo("A GROUP CODE HAS 10 DIGITS"));
            Assert.That(a.C.JoinGroupCode(code), Is.EqualTo("THIS IS YOUR OWN GROUP CODE"));
            Assert.That(b.C.JoinGroupCode(" " + code.Substring(0, 4) + "-" + code.Substring(4) + " "), Is.EqualTo(""),
                "spaces and dashes taken out, the edges stripped");
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo("A JOIN IS ALREADY UNDER WAY"));
            b.C.Seeking = true;
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo("CANCEL THE SEARCH FIRST"));
            b.C.Seeking = false;
            b.C.InSession = true;
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo("A MATCH IS ALREADY STARTING"));
            b.C.InSession = false;
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void JoinGroupCode_OfflineAndTooManyTries()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            b.C.Connected = false;
            Assert.That(b.C.JoinGroupCode("1234567890"), Is.EqualTo("OFFLINE: JOINING A GROUP NEEDS THE INTERNET"));
            b.C.Connected = true;
            for (int i = 0; i < Cloud.CODE_TRIES_MAX; i++)
            {
                Assert.That(b.C.JoinGroupCode("12345678" + (10 + i)), Is.EqualTo(""), "try " + i);
                b.C.Cjoin = new GDict();
                b.C.CodeState = "";
            }
            Assert.That(b.C.JoinGroupCode("1234567899"), Is.EqualTo("TOO MANY TRIES: WAIT A MINUTE"));
            r.Run(61.0, 0.25);
            Assert.That(b.C.JoinGroupCode("1234567899"), Is.EqualTo(""), "a minute later: tries again");
        }

        /// (Not as in the Godot game, where such a join asks every CODE_ASK_S and ends after CODE_WAIT_MS: the leader may be in another
        /// app, Rooms/GroupAway.cs.)
        [Test]
        public void ACodeNobodyHolds_NoGroupAfterTheWait_AndTheAsksEveryTwoSeconds()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            string other = code.Substring(0, 2) + (code.Substring(2, 1) == "9" ? "0" : "9") + code.Substring(3);   // A's bucket, not A's code
            Assert.That(b.C.JoinGroupCode(other), Is.EqualTo(""));
            r.Run(7.5);
            int asks = a.HeardOn(Cloud.CodeTopic(code)).Count;
            Assert.That(asks, Is.EqualTo(4), "an ask at once, then every 2 s, for 7.5 s");
            r.Run(GroupAway.WAIT_MS / 1000.0 - 8.0, 0.05);
            Assert.That(b.C.CodeState, Is.EqualTo("asking"), "still asking before GroupAway.WAIT_MS");
            Assert.That(b.HeardOn(R + "/u/" + b.Id).Find(d => GV.Str(d.Get("t", "")).StartsWith("g", StringComparison.Ordinal)), Is.Null,
                "A stays silent: the tag is not its code's");
            r.Run(1.0);
            Assert.That(b.C.CodeState, Is.EqualTo("none"), "NO GROUP WITH THIS CODE");
            Assert.That(b.C.Cjoin.IsEmpty(), Is.True);
            Assert.That(b.C.InGroup(), Is.False);
        }

        // ---------------------------------------------------------------- JOIN BY CODE off: the leader is asked

        [Test]
        public void SwitchOff_TheLeaderIsAsked_AcceptLetsIn()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            Assert.That(a.C.CodeOpen(), Is.False, "JOIN BY CODE is off at the start of every run");
            var asked = new List<(string id, string who)>();
            a.C.CodeAsked += (id, who) => asked.Add((id, who));

            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => b.C.CodeState == "waiting", 0.016, 300);
            Assert.That(asked, Is.EqualTo(new[] { (b.Id, "JOINB") }), "code_asked once");
            Assert.That(a.C.CodeAsks.Has(b.Id), Is.True);
            GDict wait = b.HeardOn(R + "/u/" + b.Id).Find(d => GV.Str(d.Get("t", "")) == "gwait");
            Assert.That(GV.Str(wait["rt"]), Is.EqualTo(Cloud.CodeTag(a.C.CodeKey(code), "gwait" + a.Id)));
            r.Run(3.0);
            Assert.That(asked.Count, Is.EqualTo(1), "the asks again make no second question");
            Assert.That(b.C.CodeState, Is.EqualTo("waiting"));

            GDict answer = a.C.AnswerCodeAsk(b.Id, true);
            Assert.That(GV.Str(answer.Get("t", "")), Is.EqualTo("gin"), "ACCEPT: the normal gin");
            Assert.That(a.C.CodeAsks.IsEmpty(), Is.True);
            r.Until(() => InGroupOf(b, a) && Members(a) == 2, 0.016, 400);
            Assert.That(b.C.CodeOpen(), Is.False, "the leader's switch stays off: a member shows the note");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void SwitchOff_Decline_TheJoinerHearsNo()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => b.C.CodeState == "waiting", 0.016, 300);
            GDict no = a.C.AnswerCodeAsk(b.Id, false);
            Assert.That(no.Keys(), Is.EquivalentTo(new[] { "t", "from", "no", "rt" }));
            Assert.That(no["no"], Is.EqualTo(true));
            r.Until(() => b.C.CodeState == "said_no", 0.016, 100);
            Assert.That(b.C.InGroup() || a.C.InGroup(), Is.False);
            Assert.That(a.C.AnswerCodeAsk(b.Id, true).IsEmpty(), Is.True, "answered once: nothing waits any more");
        }

        [Test]
        public void SwitchOff_NoAnswerInTime_IsANo()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => b.C.CodeState == "waiting", 0.016, 300);
            r.Run(Cloud.CODE_ASK_WAIT_MS / 1000.0 - 1.0, 0.1);
            Assert.That(a.C.CodeAsks.Has(b.Id), Is.True, "the question stands CODE_ASK_WAIT_MS");
            r.Run(1.5, 0.1);
            Assert.That(a.C.CodeAsks.IsEmpty(), Is.True, "not answered in time: no");
            r.Until(() => b.C.CodeState == "said_no", 0.016, 100);
        }

        [Test]
        public void ALeaderThatWasAskedAndWentAway_TheJoinerReadsNoAnswer()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => b.C.CodeState == "waiting", 0.016, 300);
            a.Stopped = true;                    // (the leader's app went away before it answered)
            r.Run((Cloud.CODE_ASK_WAIT_MS + 3000) / 1000.0 - 0.5, 0.1);
            Assert.That(b.C.CodeState, Is.EqualTo("waiting"), "a leader asked is waited for CODE_ASK_WAIT_MS + 3 s");
            r.Run(1.0, 0.1);
            Assert.That(b.C.CodeState, Is.EqualTo("no_answer"), "THE LEADER DID NOT ANSWER, not NO GROUP WITH THIS CODE");
            Assert.That(b.C.Cjoin.IsEmpty(), Is.True);
        }

        [Test]
        public void AskThatCannotGoThroughAnyMore_AcceptGivesTheNoBack()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => b.C.CodeState == "waiting", 0.016, 300);
            a.C.Seeking = true;                  // (A went into QUICK MATCH meanwhile)
            GDict answer = a.C.AnswerCodeAsk(b.Id, true);
            Assert.That(GV.Str(answer.Get("t", "")), Is.EqualTo("gno"));
            Assert.That(answer["no"], Is.EqualTo(true));
            a.C.Seeking = false;
            r.Until(() => b.C.CodeState == "said_no", 0.016, 100);
        }

        // ---------------------------------------------------------------- full, blocked, REMOVEd

        [Test]
        public void AFullGroup_SaysFull()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            a.C.SetCodeJoin(true);
            a.C.GroupCreate(2);
            for (int i = 0; i < 3; i++)
                ((GDict)a.C.Grp["invited"])[new string((char)('a' + i), 32)] = r.Clock.TicksMs;   // (three invites out: 1 + 3)
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => b.C.CodeState == "full", 0.016, 300);
            GDict no = b.HeardOn(R + "/u/" + b.Id).Find(d => GV.Str(d.Get("t", "")) == "gno");
            Assert.That(no["full"], Is.EqualTo(true));
            Assert.That(GV.Str(no["rt"]), Is.EqualTo(Cloud.CodeTag(a.C.CodeKey(code), "gno" + a.Id)));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ALeaderTheJoinerBlocked_IsRefused()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            a.C.SetCodeJoin(true);
            b.Game.Block(a.Id, "LEADA");
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => b.C.CodeState == "blocked", 0.016, 300);
            Assert.That(b.C.InGroup(), Is.False);
            Assert.That(b.C.Group.IsEmpty(), Is.True, "never into the group of a leader this player blocked");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void APlayerTheLeaderRemoved_HearsNothing_AndBlockedOrNobodyNeither()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            a.C.SetCodeJoin(true);
            a.C.CodeKicked[b.Id] = true;
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Run(GroupAway.WAIT_MS / 1000.0 + 0.5, 0.1);
            Assert.That(b.C.CodeState, Is.EqualTo("none"), "a REMOVEd player's asks are never answered");

            a.C.CodeKicked.Clear();
            a.Game.Block(b.Id, "JOINB");
            b.C.CodeTries.Clear();
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Run(GroupAway.WAIT_MS / 1000.0 + 0.5, 0.1);
            Assert.That(b.C.CodeState, Is.EqualTo("none"), "nor a blocked one's");

            a.Game.Unblock(b.Id);
            a.Game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            b.C.CodeTries.Clear();
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Run(GroupAway.WAIT_MS / 1000.0 + 0.5, 0.1);
            Assert.That(b.C.CodeState, Is.EqualTo("none"), "nor anyone's with DUEL CHALLENGES FROM: NOBODY");
            Assert.That(a.C.InGroup(), Is.False);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void TheCodesKey_IsStretchedAndKept()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone _) = TwoPhones();
            byte[] k = a.C.CodeKey("1234567890");
            byte[] want = GStr.Sha256Buffer("lonewolfarena-gcode|1234567890");
            for (int i = 0; i < Cloud.CODE_STRETCH; i++)
                want = GCrypto.HmacDigest(HashType.Sha256, want, GStr.Utf8("1234567890"));
            Assert.That(k, Is.EqualTo(want));
            Assert.That(a.C.CodeKey("1234567890"), Is.SameAs(k), "made once");
            for (int i = 0; i < 9; i++)
                a.C.CodeKey("123456789" + i);
            Assert.That(a.C.CodeKeys.Count, Is.LessThanOrEqualTo(9), "at most nine kept");
            Assert.That(Cloud.CodeTag(k, "gask" + a.Id), Is.EqualTo(GStr.HexEncode(
                GCrypto.HmacDigest(HashType.Sha256, k, GStr.Utf8("gask" + a.Id)))));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void SetCodeJoin_TheRosterCarriesIt()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            a.C.SetCodeJoin(true);
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => InGroupOf(b, a) && Members(a) == 2, 0.016, 400);
            Assert.That(b.C.CodeOpen(), Is.True);
            int changed = 0;
            b.C.GroupChanged += () => changed++;
            a.C.SetCodeJoin(false);
            r.Until(() => !b.C.CodeOpen(), 0.016, 200);
            Assert.That(changed, Is.GreaterThanOrEqualTo(1));
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo("THIS IS YOUR OWN GROUP CODE"), "a member's code is its group's");
            string another = code == "1234567890" ? "1234567891" : "1234567890";
            Assert.That(b.C.JoinGroupCode(another), Is.EqualTo("EXIT YOUR GROUP FIRST"), "in a group already");
        }

        // ---------------------------------------------------------------- the group's DUEL

        /// A and B friends who see each other online; A's GROUP INVITE taken by B: a group of two that A leads.
        static void GroupOfTwo(MemRelay r, MemRelay.Phone a, MemRelay.Phone b)
        {
            a.Game.AddFriend(b.Id, "JOINB");
            b.Game.AddFriend(a.Id, "LEADA");
            // (each listed in the other's lobby, as its presence lists it: its name, outfit and key)
            a.C.Peers[b.Id] = new GDict { { "name", "JOINB" }, { "bundle", "default" }, { "pk", b.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
            b.C.Peers[a.Id] = new GDict { { "name", "LEADA" }, { "bundle", "default" }, { "pk", a.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
            string invitedBy = "";
            b.C.GroupInvited += who => invitedBy = who;
            Assert.That(a.C.GroupInvite(b.Id), Is.True, "the GROUP INVITE goes out");
            r.Until(() => invitedBy != "", 0.016, 200);
            Assert.That(invitedBy, Is.EqualTo("LEADA"));
            b.C.AnswerGroupInvite(true);
            r.Until(() => InGroupOf(b, a) && Members(a) == 2, 0.016, 400);
        }

        // ---------------------------------------------------------------- new keys when the leader REMOVEs somebody (Unity only)

        /// The group's keys as `p` has them, in hex.
        static string Keys(MemRelay.Phone p) => GStr.HexEncode((byte[])p.C.Grp["aes"]) + " " + GStr.HexEncode((byte[])p.C.Grp["mac"]);

        [Test]
        public void AfterARemove_TheGroupHasNewKeys_AndTheOthersStay()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            MemRelay.Phone c = r.Add("C", 3, "THIRDC");
            r.Online();
            string code = CodeOf(r, a);
            a.C.SetCodeJoin(true);
            Assert.That((b.C.JoinGroupCode(code), c.C.JoinGroupCode(code)), Is.EqualTo(("", "")));
            r.Until(() => Members(a) == 3 && Members(b) == 3 && Members(c) == 3, 0.016, 400);
            string before = Keys(a);
            Assert.That((Keys(b), Keys(c)), Is.EqualTo((before, before)));

            a.C.KickFromGroup(c.Id);
            r.Until(() => c.C.Group.IsEmpty() && Members(b) == 2, 0.016, 200);
            Assert.That(Keys(a), Is.Not.EqualTo(before));
            Assert.That(Keys(b), Is.EqualTo(Keys(a)));
            r.Run((Cloud.GROUP_SLOW_TIMEOUT_MS + 5000) / 1000.0, 0.05);
            Assert.That(InGroupOf(b, a) && Members(a) == 2, Is.True, "the group goes on");
            a.C.SetGroupMode("lonewolf", 4);
            r.Until(() => GV.Int(b.C.Group["size"]) == 4, 0.016, 200);
            string now = Keys(a);
            b.C.LeaveGroup();
            r.Until(() => Members(a) <= 1, 0.016, 200);
            Assert.That(a.C.Group.IsEmpty() || Keys(a) == now, Is.True, "EXIT GROUP puts nobody out");
        }

        /// A leads B (by its code), C has A's GROUP INVITE on the screen, and A REMOVEs B.
        static (MemRelay r, MemRelay.Phone a, MemRelay.Phone c) InviteOutDuringARemove()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            MemRelay.Phone c = r.Add("C", 3, "THIRDC");
            r.Online();
            string code = CodeOf(r, a);
            a.C.SetCodeJoin(true);
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => InGroupOf(b, a) && Members(a) == 2, 0.016, 400);
            a.Game.AddFriend(c.Id, "THIRDC");
            c.Game.AddFriend(a.Id, "LEADA");
            r.Until(() => a.C.Peers.Has(c.Id) && c.C.Peers.Has(a.Id), 0.05, 600);
            string invitedBy = "";
            c.C.GroupInvited += who => invitedBy = who;
            Assert.That(a.C.GroupInvite(c.Id), Is.True);
            r.Until(() => invitedBy != "", 0.016, 200);
            string before = Keys(a);
            a.C.KickFromGroup(b.Id);
            Assert.That(Keys(a), Is.Not.EqualTo(before));
            r.Until(() => b.C.Group.IsEmpty(), 0.016, 200);
            Assert.That(a.C.Group.IsEmpty(), Is.False, "the invite is still out");
            return (r, a, c);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AnInviteFromBeforeARemove_StillLetsTheFriendIn()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone c) = InviteOutDuringARemove();
            c.C.AnswerGroupInvite(true);
            r.Until(() => InGroupOf(c, a) && Members(a) == 2, 0.016, 400);
            Assert.That(Keys(c), Is.EqualTo(Keys(a)));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AnInviteFromBeforeARemove_DeclinedFreesItsPlaceAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone c) = InviteOutDuringARemove();
            c.C.AnswerGroupInvite(false);
            r.Until(() => a.C.Group.IsEmpty(), 0.016, 60);
            Assert.That(c.C.Group.IsEmpty(), Is.True);
        }

        // ---------------------------------------------------------------- an outfit changed in the group (Unity only)

        /// What `of` wears in the group as the phone `on` shows it ("" when it is not in it).
        static string OutfitOf(MemRelay.Phone on, MemRelay.Phone of)
        {
            foreach (object o in on.C.GroupMembers())
            {
                if (o is GDict m && GV.Str(m["id"]) == of.Id)
                    return GV.Str(m["bundle"]);
            }
            return "";
        }

        /// Seen on two phones on 23 Dec: who changed the outfit after the group had come together stood there in the old one on the
        /// other phone, for as long as the group lasted.
        [Test]
        public void AnOutfitChangedInTheGroup_IsSeenByTheOthers()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            GroupOfTwo(r, a, b);
            r.Run(2.0, 0.05);
            Assert.That(OutfitOf(a, b) + " " + OutfitOf(b, a), Is.EqualTo("default default"), "as they came in");
            int leaders = 0, members = 0;
            a.C.GroupChanged += () => leaders++;
            b.C.GroupChanged += () => members++;

            b.Game.Profile["bundle"] = "phantom";
            r.Run(Cloud.CARD_CHANGE_S + 0.5, 0.05);
            Assert.That(OutfitOf(a, b), Is.EqualTo("phantom"), "the leader sees the member's new outfit");
            Assert.That(leaders, Is.EqualTo(1), "one change: the leader's line-up is made once");

            a.Game.Profile["bundle"] = "royal";
            r.Run(Cloud.CARD_CHANGE_S + 0.5, 0.05);
            Assert.That(OutfitOf(b, a), Is.EqualTo("royal"), "the member sees the leader's");
            Assert.That(OutfitOf(a, a), Is.EqualTo("royal"), "the leader's list, which its matches begin from, has it too");
            Assert.That(OutfitOf(a, b) + " " + OutfitOf(b, b), Is.EqualTo("phantom phantom"), "the member's stays");
            Assert.That(members, Is.LessThanOrEqualTo(2), "the member's line-up is made once a change");
            Assert.That(InGroupOf(b, a) && Members(a) == 2 && Members(b) == 2, Is.True, "still one group of two");
        }

        [Test]
        public void ARunOfTapsInTheWardrobe_MakesOneMessage()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            GroupOfTwo(r, a, b);
            r.Run((Cloud.GVK_FOR_MS + 1000) / 1000.0, 0.1);      // (the voice keys given and their repeats over)
            string room = R + "/g/" + GV.Str(a.C.Group["gid"]);
            a.C.GrpBeatT = 1e9;                                    // (the group's own beats are silent: what is counted is the change's)
            b.C.GrpBeatT = 1e9;
            int announced = b.SaidOn(R + "/lobby").Count, rosters = a.SaidOn(room).Count, others = b.SaidOn(room).Count;
            foreach (string id in new[] { "desert", "neon", "shadow", "wolf" })
            {
                b.Game.Profile["bundle"] = id;
                r.Run(0.2, 0.05);
            }
            r.Run(Cloud.CARD_CHANGE_S + 0.5, 0.05);
            Assert.That(OutfitOf(a, b), Is.EqualTo("wolf"), "the last one");
            Assert.That(b.SaidOn(R + "/lobby").Count - announced, Is.EqualTo(1), "one announce, which the lobby had before this too");
            Assert.That(a.SaidOn(room).Count - rosters, Is.EqualTo(1), "one roster of the leader's");
            Assert.That(b.SaidOn(room).Count - others, Is.EqualTo(0), "the member says nothing in the group's room");
        }

        /// A leader up to 1.13 keeps in its list what each one wore when it came in.
        [Test]
        public void ALeaderOfAnOlderVersion_DoesNotBringTheOldOutfitBack()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            GroupOfTwo(r, a, b);
            a.Game.Profile["bundle"] = "royal";
            r.Run(Cloud.CARD_CHANGE_S + 1.0, 0.05);
            Assert.That(OutfitOf(b, a), Is.EqualTo("royal"));
            foreach (object o in (List<object>)a.C.Group["members"])
                ((GDict)o)["bundle"] = "default";
            int changed = 0;
            b.C.GroupChanged += () => changed++;
            int heard = b.HeardOn(R + "/g/" + GV.Str(a.C.Group["gid"])).Count;
            a.C.SendGroupRoster();
            r.Run(0.5, 0.05);
            Assert.That(b.HeardOn(R + "/g/" + GV.Str(a.C.Group["gid"])).Count, Is.GreaterThan(heard), "the old list came");
            Assert.That(OutfitOf(b, a), Is.EqualTo("royal"), "what the leader's own announce said stands");
            Assert.That(changed, Is.EqualTo(0), "and nothing is drawn again");
        }

        [Test]
        public void AnAnnounceThatIsNotThePlayersOwn_ChangesNobodysOutfit()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            GroupOfTwo(r, a, b);
            b.Game.Profile["bundle"] = "phantom";
            r.Run(Cloud.CARD_CHANGE_S + 0.5, 0.05);
            GDict own = b.SaidOn(R + "/lobby").FindLast(d => GV.Str(d.Get("t", "")) == "hi");
            Assert.That(own, Is.Not.Null);
            GDict forged = GodotJson.ParseString(GodotJson.Stringify(own)) as GDict;
            forged["bundle"] = "desert";                          // (the member's id and key, its signature over another text)
            forged["ts"] = GV.Int(own["ts"]) + 1;
            a.C.OnLobby(forged);
            r.Run(0.5, 0.05);
            Assert.That(OutfitOf(a, b), Is.EqualTo("phantom"));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void InviteJoinDuel_TheMembersPhoneTakesTheLeadersDuelAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            GroupOfTwo(r, a, b);
            var answered = new List<(bool, string)>();
            a.C.InviteAnswered += (yes, who) => answered.Add((yes, who));
            int shown = 0;
            b.C.Invited += _ => shown++;

            Assert.That(b.C.GroupDuel(), Is.EqualTo("ONLY THE LEADER CAN START"));
            Assert.That(a.C.GroupDuel(), Is.EqualTo(""), "the leader's DUEL goes out");
            Assert.That(a.C.WaitingFor(), Is.EqualTo("JOINB"));
            Assert.That(a.C.GroupDuel(), Is.EqualTo("A MATCH IS ALREADY STARTING"), "one at a time");

            // The duel is a plain challenge carrying the group's tag ("gd"): HMAC with the group's MAC key.
            GDict inv = null;
            r.Until(() => (inv = b.HeardOn(R + "/u/" + b.Id).Find(d => GV.Str(d.Get("t", "")) == "inv")) != null, 0.016, 100);
            Assert.That(GV.Str(inv["gd"]), Is.EqualTo(a.C.GroupDuelTag(a.Id)));
            Assert.That(a.C.GroupDuelTag(a.Id), Is.EqualTo(b.C.GroupDuelTag(a.Id)), "both members make the same tag");
            Assert.That(a.C.GroupDuelTag(a.Id), Is.EqualTo(GStr.HexEncode(GCrypto.HmacDigest(HashType.Sha256,
                (byte[])a.C.Grp["mac"], GStr.Utf8("gduel" + GV.Str(a.C.Grp["gid"]) + a.Id)))));
            Assert.That(a.C.GroupDuelTag(b.Id), Is.Not.EqualTo(a.C.GroupDuelTag(a.Id)), "the tag names its sender");

            // B's phone takes it at once ("acc", no popup): it enters A's room as the guest, and the room handshake
            // follows on A's side (the match itself is the match server's: not here).
            r.Until(() => GV.Truthy(a.C.Outgoing.Get("took", false)), 0.016, 200);
            Assert.That(shown, Is.EqualTo(0), "no challenge popup on the member's phone");
            Assert.That(b.C.Room, Is.EqualTo(GV.Str(a.C.Outgoing["room"])), "B is in A's duel room");
            Assert.That(GV.Str(b.C.Opponent["id"]), Is.EqualTo(a.Id));
            Assert.That(b.C.AcceptMs, Is.GreaterThan(0L), "B accepted: the handshake's wait runs");
            Assert.That(b.C.HasInvite(), Is.False, "nothing waits for B's answer");
            Assert.That(b.SaidOn(R + "/u/" + a.Id).Exists(d => GV.Str(d.Get("t", "")) == "acc"), Is.True, "B said acc in A's inbox");
            Assert.That(answered, Is.Empty, "never DECLINED");
            Assert.That(a.C.InGroup() && b.C.InGroup(), Is.True, "the group stays");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void GroupDuel_TheRefusals()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            Assert.That(a.C.GroupDuel(), Is.EqualTo("A DUEL NEEDS A GROUP OF TWO"), "no group");
            Assert.That(a.C.GroupDuelTag(a.Id), Is.EqualTo(""), "no group: no tag");
            GroupOfTwo(r, a, b);
            a.C.Connected = false;
            Assert.That(a.C.GroupDuel(), Is.EqualTo("OFFLINE: THE MATCH NEEDS THE INTERNET"));
            a.C.Connected = true;
            a.Game.Block(b.Id, "JOINB");
            Assert.That(a.C.GroupDuel(), Is.EqualTo("JOINB CANNOT BE REACHED RIGHT NOW"));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ADuelWithoutTheGroupsTag_IsNotTakenAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            GroupOfTwo(r, a, b);
            var shown = new List<string>();
            b.C.Invited += who => shown.Add(who);
            Assert.That(a.C.Invite(b.Id, new GDict { { "gd", new string('0', 64) } }), Is.True, "a wrong tag");
            r.Until(() => shown.Count > 0, 0.016, 200);
            Assert.That(shown, Is.EqualTo(new[] { "LEADA" }), "shown as a plain challenge");
            Assert.That(b.C.Room, Is.EqualTo(""), "not taken");
            Assert.That(GV.Truthy(a.C.Outgoing.Get("took", false)), Is.False);
            b.C.Answer(false);
            r.Until(() => a.C.Outgoing.IsEmpty(), 0.016, 100);
        }

        // ---------------------------------------------------------------- the search side's word to the group

        /// The online lane's search side (LobbyOnline: the search on the match server) does _search_begin's, _mm_tick's
        /// PLAYERS n and group_search_stop's work on the group itself, then sends the leader's roster as they do: the
        /// member's status and PLAYERS n/N follow at once (no beat waited for). A member's call sends nothing.
        [Test]
        public void TheSearchSidesRoster_TheMemberFollowsAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            GroupOfTwo(r, a, b);
            a.C.SetGroupMode("lonewolf", 2);            // (DUO: group_start's set_group_mode, before _search_begin)
            r.Until(() => GV.Int(b.C.Group.Get("size", 0L)) == 2, 0.016, 60);
            int changed = 0;
            a.C.GroupChanged += () => changed++;

            // _search_begin(2): search_needed 4, search_found the group's 2, status "searching", the roster, changed
            a.C.SearchNeeded = 4;
            a.C.SearchFound = 2;
            a.C.Group["status"] = "searching";
            int sent = a.C.OutQ.Count + a.Ws.Sent.Count;
            a.C.SendGroupRoster();
            Assert.That(a.C.OutQ.Count + a.Ws.Sent.Count, Is.EqualTo(sent + 1), "the roster goes out at once");
            a.C.RaiseGroupChanged();
            Assert.That(changed, Is.EqualTo(1), "group_changed once, the roster says nothing of itself");
            int frames = r.Until(() => b.C.SearchNeeded == 4, 0.016, 60);
            Assert.That(frames, Is.LessThan(30), "well before the next beat (GROUP_BEAT_S)");
            Assert.That(b.C.SearchFound, Is.EqualTo(2L));
            Assert.That(GV.Str(b.C.Group.Get("status", "")), Is.EqualTo("searching"));

            // _mm_tick: PLAYERS 3/4
            a.C.SearchFound = 3;
            a.C.SendGroupRoster();
            r.Until(() => b.C.SearchFound == 3, 0.016, 60);

            // group_search_stop: back to idle, PLAYERS n/N gone
            a.C.SearchNeeded = 0;
            a.C.SearchFound = 0;
            a.C.Group["status"] = "idle";
            a.C.SendGroupRoster();
            r.Until(() => b.C.SearchNeeded == 0, 0.016, 60);
            Assert.That(b.C.SearchFound, Is.EqualTo(0L));
            Assert.That(GV.Str(b.C.Group.Get("status", "")), Is.EqualTo("idle"));

            int bSent = b.C.OutQ.Count + b.Ws.Sent.Count;
            b.C.SendGroupRoster();
            Assert.That(b.C.OutQ.Count + b.Ws.Sent.Count, Is.EqualTo(bSent), "a member has no roster to send");
        }

        // ---------------------------------------------------------------- group_lobby_unit.gd: Clouds without a relay
        // The _duel and _code_leftovers codes start with 1 and 2 where the Godot test's start with 77 and 66: any 10 digits
        // are a code (cloud.gd's my_code), neither test reads the 2 bucket digits, and these cannot read as a phone number.

        /// The Godot tests' Clouds: one GameState for all of them (Godot's Game is one), one clock that moves only when
        /// told (Godot's runs on while keys are made: Wait gives the rate buckets that time).
        sealed class Solos
        {
            internal readonly FakeClock Clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            internal readonly GameState Game;
            readonly RecordingLog log = new RecordingLog();
            int golden;

            internal Solos()
            {
                Game = new GameState(new MemoryFileStore(), Clock, new Guard("0123456789abcdef", "", new List<string>(), Clock, log), log);
                Game.LoadAll();
                Game.Profile["name"] = "SOLO";
            }

            internal long Now => Clock.TicksMs;

            internal void Wait(double s) => Clock.TicksUs += (long)Math.Round(s * 1000000.0);

            /// group_lobby_unit.gd _peer: a key of its own (the 3 golden test keys first, then made ones of 1024 bits, as
            /// Godot's test makes them), "connected" with no relay: what it publishes goes nowhere.
            internal Cloud Peer()
            {
                var c = new Cloud(new FakeNetFactory(), Clock, new MemoryFileStore(), Game, new FakeServerLink { HelloOk = true }, log);
                c.randf = () => 0.5;
                c.UseKey(golden < 3 ? RelayGolden.Key(++golden) : GCrypto.GenerateRsa(1024));
                c.Connected = true;
                Wait(0.5);
                return c;
            }
        }

        static GDict Member(string id, string name, long slot) =>
            new GDict { { "id", id }, { "name", name }, { "bundle", "default" }, { "team", 0L }, { "slot", slot } };

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void CodeAsks_GroupLobbyUnit()
        {
            var s = new Solos();
            Cloud lead = s.Peer();
            lead.MyCode = "5512345678";
            var shown = new List<(string, string)>();
            lead.CodeAsked += (id, who) => shown.Add((id, who));
            Cloud a = s.Peer();
            a.JoinGroupCode("5512345678");
            GDict w = lead.OnCodeAsk(a.CodeAskMsg());
            Assert.That(GV.Str(w.Get("t", "")) == "gwait" && shown.Count == 1 && lead.Group.IsEmpty(), Is.True,
                "a code ask with JOIN BY CODE off asks the leader");
            lead.OnCodeAsk(a.CodeAskMsg());
            Assert.That(shown.Count == 1 && lead.CodeAsks.Count == 1, Is.True, "the joiner's repeated asks are one waiting ask");
            a.OnCodeAnswer(lead.MyId, w);
            Assert.That(a.CodeState, Is.EqualTo("waiting"), "the joiner reads ASKED THE LEADER...");
            GDict forged = w.Duplicate();
            forged["rt"] = new string('0', 64);
            Cloud b = s.Peer();
            b.JoinGroupCode("5512345678");
            b.OnCodeAnswer(lead.MyId, forged);
            Assert.That(b.CodeState, Is.EqualTo("asking"), "a forged \"gwait\" is not taken");
            GDict gin = lead.AnswerCodeAsk(a.MyId, true);
            Assert.That(GV.Str(gin.Get("t", "")) == "gin" && ((GDict)lead.Grp["invited"]).Has(a.MyId) && lead.CodeAsks.IsEmpty(), Is.True,
                "ACCEPT runs the normal join");
            a.OnCodeAnswer(lead.MyId, gin);
            Assert.That(a.CodeState, Is.EqualTo("in"), "the joiner is let in after ACCEPT");
            lead.OnCodeAsk(b.CodeAskMsg());
            GDict no = lead.AnswerCodeAsk(b.MyId, false);
            b.OnCodeAnswer(lead.MyId, no);
            Assert.That(no.Get("no") is bool n && n && b.CodeState == "said_no", Is.True, "DECLINE: THE LEADER SAID NO");
            Cloud c = s.Peer();
            c.JoinGroupCode("5512345678");
            lead.OnCodeAsk(c.CodeAskMsg());
            ((GDict)lead.CodeAsks[c.MyId])["t"] = s.Now - Cloud.CODE_ASK_WAIT_MS - 10;
            lead.TickCode(0.0, s.Now);
            Assert.That(lead.CodeAsks.Has(c.MyId), Is.False, "an ask not answered in 20 s is answered no");
            Cloud bad = s.Peer();
            bad.JoinGroupCode("5512345678");
            s.Game.Block(bad.MyId, "BAD");
            int before = shown.Count;
            Assert.That(lead.OnCodeAsk(bad.CodeAskMsg()).IsEmpty() && shown.Count == before, Is.True, "a blocked player's ask is dropped silently");
            s.Game.Unblock(bad.MyId);
            lead.CodeAskTimes = new List<object>();
            for (int i = 0; i < Cloud.CODE_ASKS_MIN + 1; i++)
            {
                Cloud p = s.Peer();
                p.JoinGroupCode("5512345678");
                lead.OnCodeAsk(p.CodeAskMsg());
            }
            Assert.That(lead.CodeAsks.Count, Is.EqualTo(Cloud.CODE_ASKS_MIN), "at most CODE_ASKS_MIN asks a minute reach the leader");
        }

        [Test]
        public void GroupCode_GroupLobbyUnit()
        {
            var s = new Solos();
            Cloud host = s.Peer();
            Cloud guest = s.Peer();
            Cloud made = s.Peer();
            Assert.That(Cloud.IsGroupCode(made.GroupCode()) && made.GroupCode().Length == 10 && Cloud.CodeDisplay("4213579086") == "42 1357 9086",
                Is.True, "a made GROUP CODE has 10 digits, shown as 42 1357 9086");
            host.MyCode = "4213579086";
            Assert.That(host.GroupCode() == "4213579086" && host.Group.IsEmpty(), Is.True, "a solo has a GROUP CODE of its own");
            Assert.That(Cloud.CodeTopic("4213579086"), Is.EqualTo(Cloud.ROOT + "/gc/42"), "the topic names only the 2 bucket digits");
            string said9 = guest.JoinGroupCode("421357908");
            Assert.That(said9 == "A GROUP CODE HAS 10 DIGITS" && guest.JoinGroupCode("+421357908") == said9 && guest.JoinGroupCode("135790") == said9,
                Is.True, "JOIN BY CODE takes exactly 10 digits");
            string saidOk = guest.JoinGroupCode("42 1357 9086");
            Assert.That(saidOk == "" && guest.CodeState == "asking" && GV.Str(guest.Cjoin.Get("code", "")) == "4213579086", Is.True,
                "JOIN BY CODE takes the code as shown (spaces) and asks");
            GDict asked = host.OnCodeAsk(guest.CodeAskMsg());
            Assert.That(!host.CodeJoin && GV.Str(asked.Get("t", "")) == "gwait" && host.Group.IsEmpty() && host.CodeAsks.Has(guest.MyId), Is.True,
                "JOIN BY CODE OFF: nobody is let in, the leader is asked");
            host.CodeAsks.Clear();
            host.SetCodeJoin(true);
            GDict reply = host.OnCodeAsk(guest.CodeAskMsg());
            Assert.That(GV.Str(reply.Get("t", "")) == "gin" && !host.Group.IsEmpty() && ((GDict)host.Grp["invited"]).Has(guest.MyId), Is.True,
                "the right code: the solo's group is made and a place waits for the joiner");
            GDict forged = reply.Duplicate();
            forged["rt"] = new string('0', 64);
            guest.OnCodeAnswer(host.MyId, forged);
            Assert.That(guest.Group.IsEmpty() && guest.CodeState == "asking", Is.True, "a \"gin\" without the code's tag lets nobody in");
            guest.OnCodeAnswer(host.MyId, reply);
            Assert.That(guest.CodeState == "in" && GV.Str(guest.Group["leader"]) == host.MyId
                && GStr.HexEncode((byte[])guest.Grp["aes"]) == GStr.HexEncode((byte[])host.Grp["aes"]) && GV.Str(guest.Group["code"]) == "4213579086",
                Is.True, "the right \"gin\": the joiner holds the group's keys, no invite needed");
            host.OnGjoin(guest.MyId, new GDict { { "name", "GUEST" }, { "bundle", "default" } });
            Assert.That(host.GroupMembers().Count, Is.EqualTo(2), "the joiner's \"gjoin\" seats it");
            // TEAM chat over the group room ("gchat").
            NetChat.ResetForTest();
            string gid = GV.Str(host.Grp["gid"]);
            Assert.That(guest.SendGroupChat("too soon"), Is.EqualTo("NO GROUP"), "TEAM chat: not before the leader's roster has the member");
            guest.OnGroster(host.RosterMsg());
            Assert.That(guest.SendGroupChat("meet at 9!") == "" && NetChat.GroupMessages(gid).Count == 1
                && GV.Truthy(((List<object>)NetChat.GroupMessages(gid)[0])[1]), Is.True, "TEAM chat: a member's SEND keeps its own line");
            Assert.That(guest.SendGroupChat("again") == "WAIT" && guest.SendGroupChat("   ") == "EMPTY", Is.True,
                "TEAM chat: one message a second, never an empty one");
            NetChat.ResetForTest();
            byte[] pkt = guest.Seal(new GDict { { "k", "gchat" }, { "x", "meet at 9!" }, { "ts", 0L } }, guest.MyId, 900, (byte[])guest.Grp["aes"], (byte[])guest.Grp["mac"]);
            host.OnGroup(pkt);
            List<object> gm = NetChat.GroupMessages(gid);
            Assert.That(gm.Count == 1 && GV.Str(((List<object>)gm[0])[2]) == "GUEST" && GV.Str(((List<object>)gm[0])[3]) == "MEET AT 9!"
                && !GV.Truthy(((List<object>)gm[0])[1]) && NetChat.GroupUnread(gid) == 1, Is.True, "TEAM chat: the leader gets the member's line with its name, unread");
            host.OnGroup(pkt);
            for (int i = 0; i < 6; i++)
                host.OnGroup(guest.Seal(new GDict { { "k", "gchat" }, { "x", "spam " + i }, { "ts", 0L } }, guest.MyId, 901 + i, (byte[])guest.Grp["aes"], (byte[])guest.Grp["mac"]));
            Assert.That(NetChat.GroupMessages(gid).Count, Is.LessThan(5), "TEAM chat: a replayed line and a flood are dropped");
            host.OnGroup(guest.Seal(new GDict { { "k", "gchat" }, { "x", 42L }, { "ts", 0L } }, guest.MyId, 950, (byte[])guest.Grp["aes"], (byte[])guest.Grp["mac"]));
            Assert.That(NetChat.GroupMessages(gid).Count, Is.LessThan(5), "TEAM chat: a line that is not text is dropped");
            NetChat.GroupMarkRead(gid);
            Assert.That(NetChat.GroupUnread(gid) == 0 && NetChat.GroupMessages("another").Count == 0, Is.True, "TEAM chat: read marks; another group starts empty");
            NetChat.ResetForTest();
            Assert.That(guest.JoinGroupCode("1124680211"), Is.EqualTo("EXIT YOUR GROUP FIRST"), "a member cannot join another group by code");
            // A wrong code: nobody answers, and the search gives up with NO GROUP WITH THIS CODE.
            Cloud lost = s.Peer();
            Assert.That(lost.JoinGroupCode("4200000001"), Is.EqualTo(""), "a wrong code still asks");
            Assert.That(host.OnCodeAsk(lost.CodeAskMsg()).IsEmpty(), Is.True, "another code's ask is not answered");
            lost.Cjoin["t"] = s.Now - GroupAway.WAIT_MS - 10;       // (not as in the Godot game: Rooms/GroupAway.cs)
            lost.TickCode(0.0, s.Now);
            Assert.That(lost.CodeState, Is.EqualTo("none"), "a wrong code: NO GROUP WITH THIS CODE");
            // Full: four in the group (members and places waiting) answer "gno".
            var members = (List<object>)host.Group["members"];
            for (int i = 0; i < 2; i++)
                members.Add(Member(GStr.Left(GStr.Sha256Text("filler " + i), 32), "F" + i, -1));
            Cloud late = s.Peer();
            late.JoinGroupCode("4213579086");
            GDict full = host.OnCodeAsk(late.CodeAskMsg());
            late.OnCodeAnswer(host.MyId, full);
            Assert.That(GV.Str(full.Get("t", "")) == "gno" && late.CodeState == "full", Is.True, "a full group answers THE GROUP IS FULL");
            members.RemoveRange(2, members.Count - 2);
            // A blocked player is never answered.
            Cloud shady = s.Peer();
            shady.JoinGroupCode("4213579086");
            s.Game.Block(shady.MyId, "SHADY");
            Assert.That(host.OnCodeAsk(shady.CodeAskMsg()).IsEmpty(), Is.True, "a blocked player never joins (no answer)");
            s.Game.Unblock(shady.MyId);
            // A joiner never enters the group of a leader it blocked.
            Cloud wary = s.Peer();
            wary.JoinGroupCode("4213579086");
            GDict ginWary = host.OnCodeAsk(wary.CodeAskMsg());
            s.Game.Block(host.MyId, "HOST");
            wary.OnCodeAnswer(host.MyId, ginWary);
            Assert.That(GV.Str(ginWary.Get("t", "")) == "gin" && wary.Group.IsEmpty() && wary.CodeState == "blocked", Is.True, "never into a blocked leader's group");
            s.Game.Unblock(host.MyId);
            // DUEL CHALLENGES FROM: NOBODY lets nobody in by code, FRIENDS only friends.
            Cloud odd = s.Peer();
            odd.JoinGroupCode("4213579086");
            s.Game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            GDict nobody = host.OnCodeAsk(odd.CodeAskMsg());
            s.Game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            GDict friends = host.OnCodeAsk(odd.CodeAskMsg());
            s.Game.Settings["challenges_from"] = GameState.CHALLENGES_EVERYONE;
            Assert.That(nobody.IsEmpty() && friends.IsEmpty(), Is.True, "DUEL CHALLENGES FROM NOBODY / FRIENDS: a stranger's code ask is not answered");
            // REMOVE: the removed player's code asks are not answered again this run (an invite still can).
            host.KickFromGroup(guest.MyId);
            guest.GroupClose(false);
            guest.CodeState = "";
            s.Wait(1.0);
            Assert.That(guest.JoinGroupCode("4213579086") == "" && host.OnCodeAsk(guest.CodeAskMsg()).IsEmpty() && host.GroupMembers().Count == 1, Is.True,
                "a REMOVEd player cannot come back by the code");
            // QUICK MATCH: a searching phone neither listens for code joins nor joins by code, and a group made or joined
            // ends its search [C#: seek_start is the match server's: the state it leaves is set here].
            Cloud seeker = s.Peer();
            seeker.MyCode = "5500000001";
            seeker.SetCodeJoin(true);
            seeker.Seeking = true;
            Cloud asker = s.Peer();
            asker.JoinGroupCode("5500000001");
            Assert.That(seeker.JoinGroupCode("4213579086") == "CANCEL THE SEARCH FIRST" && seeker.OnCodeAsk(asker.CodeAskMsg()).IsEmpty(), Is.True,
                "in QUICK MATCH: no join by code, no code joins answered");
            seeker.WantLobby = true;
            seeker.TickCode(0.0, s.Now);
            string quiet = seeker.codeTopic;
            seeker.SeekStop();
            seeker.TickCode(0.0, s.Now);
            Assert.That(quiet == "" && seeker.codeTopic == Cloud.CodeTopic("5500000001"), Is.True,
                "in QUICK MATCH nobody listens on the code's bucket; after it, the leader does");
            seeker.SearchNeeded = 4;
            Assert.That(seeker.JoinGroupCode("4213579086"), Is.EqualTo("CANCEL THE SEARCH FIRST"), "in a DUO / SQUAD search: no join by code");
            seeker.SearchNeeded = 0;
            GDict welcome = seeker.OnCodeAsk(asker.CodeAskMsg());
            asker.Seeking = true;                // (as if QUICK MATCH began while the ask was out)
            asker.OnCodeAnswer(seeker.MyId, welcome);
            Assert.That(asker.CodeState == "in" && !asker.Seeking, Is.True, "joining a group by code ends this phone's QUICK MATCH search");
            Cloud lone = s.Peer();
            lone.Seeking = true;
            lone.GroupCreate(2);
            Assert.That(lone.Seeking, Is.False, "a group made here ends this phone's QUICK MATCH search");
            // The switch off: nobody is answered.
            host.SetCodeJoin(false);
            Cloud shut = s.Peer();
            shut.JoinGroupCode("4213579086");
            Assert.That(GV.Str(host.OnCodeAsk(shut.CodeAskMsg()).Get("t", "")), Is.EqualTo("gwait"), "JOIN BY CODE: OFF lets nobody in (the leader is asked)");
            host.CodeAsks.Clear();
            host.CodeJoin = true;
            // Too many tries in a minute wait.
            Cloud eager = s.Peer();
            string said = "";
            for (int i = 0; i < Cloud.CODE_TRIES_MAX + 1; i++)
            {
                eager.CodeState = "";
                said = eager.JoinGroupCode((4200500000L + i).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            Assert.That(said, Is.EqualTo("TOO MANY TRIES: WAIT A MINUTE"), "join attempts are rate-limited");
        }

        [Test]
        public void Duel_GroupLobbyUnit_TheCloudHalf()
        {
            var s = new Solos();
            Cloud lead = s.Peer();                // (golden test keys: a challenge's signature is checked as a 2048-bit one)
            Cloud mem = s.Peer();
            lead.MyCode = "1700777001";
            lead.CodeJoin = true;
            mem.JoinGroupCode("1700777001");
            mem.OnCodeAnswer(lead.MyId, lead.OnCodeAsk(mem.CodeAskMsg()));
            lead.OnGjoin(mem.MyId, new GDict { { "name", "MEM" }, { "bundle", "default" } });
            mem.Group["members"] = new List<object> { Member(lead.MyId, "LEAD", 0), Member(mem.MyId, "MEM", 1) };
            mem.Grp["joining"] = false;
            Assert.That(lead.InGroup() && mem.InGroup() && lead.GroupDuelTag(lead.MyId) == mem.GroupDuelTag(lead.MyId) && lead.GroupDuelTag(lead.MyId) != "",
                Is.True, "both phones make the same group tag");
            Assert.That(mem.GroupDuel(), Is.EqualTo("ONLY THE LEADER CAN START"), "only the leader starts the duel");
            lead.Peers[mem.MyId] = new GDict { { "name", "MEM" }, { "bundle", "default" }, { "pk", mem.PkPem }, { "seen", s.Now } };
            Assert.That(lead.GroupDuel() == "" && GV.Str(lead.Outgoing.Get("id", "")) == mem.MyId, Is.True, "the leader's START challenges the member");
            // The challenge as it went out (rebuilt: no relay), into the member's inbox.
            var pub = new CryptoKey();
            Assert.That(pub.LoadFromString(mem.PkPem, true), Is.EqualTo(CryptoKey.OK));
            var sec = new List<byte>(GStr.HexDecode(GV.Str(lead.Outgoing["room"])));
            sec.AddRange((byte[])lead.Outgoing["aes"]);
            sec.AddRange((byte[])lead.Outgoing["mac"]);
            string secText = GStr.Base64(GCrypto.Encrypt(pub, sec.ToArray()));
            var inv = new GDict
            {
                { "t", "inv" }, { "from", lead.MyId }, { "name", "LEAD" }, { "bundle", "default" }, { "sec", secText }, { "pk", lead.PkPem },
                { "sig", lead.Sign(Cloud.InviteText(lead.MyId, mem.MyId, secText)) }, { "gd", new string('0', 64) },
            };
            mem.InboxBudget = 8.0;
            mem.OnInbox(inv);
            Assert.That(GV.Str(mem.Opponent.Get("id", "")), Is.Not.EqualTo(lead.MyId), "a challenge with a wrong group tag is not taken at once");
            mem.Incoming = new GDict();
            inv["gd"] = lead.GroupDuelTag(lead.MyId);
            mem.InboxBudget = 8.0;
            mem.OnInbox(inv);
            Assert.That(GV.Str(mem.Opponent.Get("id", "")) == lead.MyId && mem.Incoming.IsEmpty() && !mem.IsHost, Is.True,
                "the member takes the leader's DUEL at once (the usual 1 vs 1 session)");
            Assert.That(mem.InGroup() && lead.InGroup(), Is.True, "both stay in the group");
            // The leader's DUEL rides in its roster ("dl", only with LONE WOLF SOLO); the member keeps it.
            lead.SetGroupMode("lonewolf", 1, false);
            GDict r0 = lead.RosterMsg();
            lead.SetGroupMode("lonewolf", 1, true);
            GDict r1 = lead.RosterMsg();
            lead.SetGroupMode("lonewolf", 2, true);
            GDict r2 = lead.RosterMsg();
            Assert.That(GV.Int(r0["dl"]) == 0 && GV.Int(r1["dl"]) == 1 && GV.Int(r2["dl"]) == 0, Is.True,
                "the leader's roster carries its DUEL, for LONE WOLF SOLO only");
            mem.OnGroster(r0);
            object soloFlag = mem.Group.Get("duel");
            mem.OnGroster(r1);
            object duelFlag = mem.Group.Get("duel");
            GDict older = r1.Duplicate();
            older.Erase("dl");
            mem.OnGroster(older);
            Assert.That(Equals(soloFlag, false) && Equals(duelFlag, true) && !mem.Group.Has("duel"), Is.True,
                "the member keeps the leader's DUEL flag from its roster (none from an older leader's)");
        }

        [Test]
        public void CodeLeftovers_GroupLobbyUnit()
        {
            var s = new Solos();
            Cloud host = s.Peer();
            Cloud guest = s.Peer();
            host.MyCode = "2612345678";
            host.SetCodeJoin(true);
            guest.JoinGroupCode("2612345678");
            guest.OnCodeAnswer(host.MyId, host.OnCodeAsk(guest.CodeAskMsg()));
            Assert.That(guest.CodeState, Is.EqualTo("in"), "a valid answer: JOINING THE GROUP...");
            // The leader never lets the joiner in: the join fails, timed from the join's start even while the leader's
            // rosters without this phone keep coming.
            guest.OnGroster(new GDict { { "size", 2L }, { "members", new List<object> { Member(host.MyId, "HOST", 0) } } });
            guest.Grp["leader_ms"] = s.Now;
            guest.TickGroup(0.0, s.Now);
            Assert.That(guest.CodeState == "in" && GV.Truthy(guest.Grp["joining"]), Is.True, "a roster without this phone: still JOINING THE GROUP...");
            guest.Grp["join_ms"] = s.Now - Cloud.JOIN_TIMEOUT_MS - 10;
            guest.TickGroup(0.0, s.Now);
            Assert.That(guest.CodeState == "failed" && guest.Group.IsEmpty(), Is.True, "never let in: COULD NOT JOIN: TRY AGAIN, out of the half-joined group");
            Assert.That(guest.JoinGroupCode("2612345678") == "" && guest.CodeState == "asking", Is.True, "after COULD NOT JOIN, JOIN asks again");
            // JOIN again while a join waits to be let in: the waiting one is dropped and the ask goes out.
            guest.OnCodeAnswer(host.MyId, host.OnCodeAsk(guest.CodeAskMsg()));
            Assert.That(guest.CodeState == "in" && !guest.Group.IsEmpty(), Is.True, "let in again");
            // The same code again, refused by a check (too many tries, offline): the waiting join stays as it was.
            var tries = new List<object>(guest.CodeTries);
            for (int i = 0; i < Cloud.CODE_TRIES_MAX; i++)
                guest.CodeTries.Add(s.Now);
            string waitingLeader = GV.Str(guest.Group.Get("leader", ""));
            Assert.That(guest.JoinGroupCode("2612345678") == "TOO MANY TRIES: WAIT A MINUTE" && guest.CodeState == "in"
                && GV.Str(guest.Group.Get("leader", "")) == waitingLeader && GV.Truthy(guest.Grp.Get("joining", false)), Is.True,
                "the same code again, refused (too many tries): the waiting join is kept, no stale leader");
            guest.CodeTries = tries;
            guest.Connected = false;
            Assert.That(guest.JoinGroupCode("2612345678").StartsWith("OFFLINE", StringComparison.Ordinal) && guest.CodeState == "in" && !guest.Group.IsEmpty(),
                Is.True, "the same code again, offline: the waiting join is kept");
            guest.Connected = true;
            Assert.That(guest.JoinGroupCode("2612345678") == "" && guest.CodeState == "asking" && guest.Group.IsEmpty(), Is.True,
                "JOIN while still waiting to be let in asks afresh (no EXIT YOUR GROUP FIRST)");
            // An answer this phone cannot take (wrapped for another phone's key): failed, not stuck.
            Cloud other = s.Peer();
            other.JoinGroupCode("2612345678");
            GDict notMine = host.OnCodeAsk(other.CodeAskMsg());
            guest.OnCodeAnswer(host.MyId, notMine);
            Assert.That(guest.CodeState == "failed" && guest.Group.IsEmpty(), Is.True, "an answer that cannot be taken: COULD NOT JOIN");
            // In at last: the roster with this phone in it ends the join (no line left over).
            s.Wait(2.0);
            guest.JoinGroupCode("2612345678");
            guest.OnCodeAnswer(host.MyId, host.OnCodeAsk(guest.CodeAskMsg()));
            host.OnGjoin(guest.MyId, new GDict { { "name", "GUEST" }, { "bundle", "default" } });
            host.SetCodeJoin(false);
            guest.OnGroster(host.RosterMsg());
            Assert.That(guest.InGroup() && guest.CodeState == "", Is.True, "in the group: the join by code is done");
            Assert.That(GV.Str(guest.Group.Get("code", "")) == "2612345678" && guest.GroupCode() == "2612345678", Is.True, "the roster carries the 10-digit code");
            Assert.That(!guest.CodeOpen() && !host.CodeOpen(), Is.True, "the leader's JOIN BY CODE off: the member's code is not open");
            host.SetCodeJoin(true);
            guest.OnGroster(host.RosterMsg());
            Assert.That(guest.CodeOpen() && host.CodeOpen(), Is.True, "the leader turns it on: the member's code is open");
            GDict noCj = host.RosterMsg();
            noCj.Erase("cj");
            guest.OnGroster(noCj);
            Assert.That(guest.CodeOpen(), Is.False, "a roster without the switch reads as off");
        }

        /// net_security_unit.gd _code_ask_answer (the code audit's finding 17): an ACCEPT after the leader's own state
        /// changed tells the joiner no at once, and a leader that never answers ends the joiner's wait in its own words.
        [Test]
        public void CodeAskAnswer_NetSecurityUnit()
        {
            (MemRelay r, MemRelay.Phone lead, MemRelay.Phone joiner) = TwoPhones();
            string code = CodeOf(r, lead);
            lead.C.SetCodeJoin(false);
            int asked = lead.HeardOn(Cloud.CodeTopic(code)).Count;
            Assert.That(joiner.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => lead.C.CodeAsks.Has(joiner.Id), 0.016, 100);
            Assert.That(lead.HeardOn(Cloud.CodeTopic(code)).Count, Is.EqualTo(asked + 1), "a join by code asks on the code's topic");
            r.Until(() => joiner.C.CodeState == "waiting", 0.016, 100);
            lead.C.Seeking = true;               // (the leader started QUICK MATCH meanwhile)
            int told = joiner.HeardOn(R + "/u/" + joiner.Id).Count;
            GDict answer = lead.C.AnswerCodeAsk(joiner.Id, true);
            r.Frame();
            List<GDict> heard = joiner.HeardOn(R + "/u/" + joiner.Id);
            Assert.That(GV.Str(answer.Get("t", "")) == "gno" && heard.Count == told + 1 && GV.Str(heard[told].Get("t", "")) == "gno", Is.True,
                "an ACCEPT that cannot go through any more tells the joiner no at once");
            Assert.That(joiner.C.CodeState, Is.EqualTo("said_no"), "the joiner reads the answer instead of waiting");
            lead.C.Seeking = false;
            // A leader that was asked and then never answers: the joiner's wait ends with its own words.
            Assert.That(joiner.C.JoinGroupCode(code) == "" && !joiner.C.Cjoin.IsEmpty(), Is.True, "after a no the same code can be asked again");
            joiner.C.CodeState = "waiting";
            joiner.C.Cjoin["t"] = r.Clock.TicksMs - Cloud.CODE_ASK_WAIT_MS - 4000;
            joiner.C.TickCode(0.1, r.Clock.TicksMs);
            Assert.That(joiner.C.CodeState, Is.EqualTo("no_answer"), "a leader that never answers: the joiner's keypad says so");
        }

        // ---------------------------------------------------------------- every frame in a group

        static object sink;

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++)
                body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        /// _tick_group runs every frame in a group (Cloud.Connection's frame): on a frame that sends nothing (no beat
        /// due, the voice keys given, nobody silent, no invite waiting) it allocates nothing, the leader's and the
        /// member's alike (AGENTS.txt: nothing allocated a frame; _grp.beat_t and join_t are Cloud fields for it).
        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void TickGroup_AQuietFrame_AllocatesNothing()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            a.C.SetCodeJoin(true);
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => InGroupOf(b, a) && Members(a) == 2, 0.016, 400);
            r.Run((Cloud.GVK_FOR_MS + 1000) / 1000.0, 0.1);      // the voice keys given and their repeats over
            Assert.That(InGroupOf(b, a) && Members(a) == 2 && Members(b) == 2, Is.True, "the group kept beating");
            Assert.That(a.C.Grp.Get("vo") is GDict avo && avo.Has(b.Id) && b.C.Grp.Get("vo") is GDict bvo && bvo.Has(a.Id), Is.True,
                "each phone gave the other its voice key");
            long now = r.Clock.TicksMs;
            a.C.GrpBeatT = 1e9;
            b.C.GrpBeatT = 1e9;
            Action frame = () =>
            {
                a.C.TickGroup(0.001, now);
                b.C.TickGroup(0.001, now);
            };
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(frame, 10000), Is.EqualTo(0), "bytes allocated by 10000 frames of the leader and the member");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono counts no thread's bytes: the Test Framework's GC.Alloc recorder does (MatchOwnFighterTests).
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                frame();
                Assert.That(() => { for (int i = 0; i < 10000; i++) frame(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "10000 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of 4096 bytes on this runtime");
#endif
            }
            Assert.That(InGroupOf(b, a) && Members(a) == 2, Is.True, "still one group of two: nothing timed out, nothing was sent");
            Assert.That(a.C.GrpBeatT < 1e9 && b.C.GrpBeatT < 1e9, Is.True, "the beats were counted down");
        }
    }
}
