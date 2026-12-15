// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudGroupCodeTests.cs (NUnit; dotnet and Unity).
// Cloud.GroupCode.cs as two (or three) phones play it through a relay (MemRelay, as CloudRoomFlowTests): JOIN BY CODE
// with the leader's switch on (the tagged "gask" on the code's bucket, the leader's "gin" with the group's keys, the
// joiner's "gjoin" and the roster), with it off (the leader asked: code_asked and "gwait", ACCEPT, DECLINE, no answer in
// time), a code nobody holds, a full group, a leader the joiner blocked, a player the leader REMOVEd, the notices of
// join_group_code; and the group's DUEL (group_duel): a GROUP INVITE taken, then the leader's duel that the member's phone
// takes at once (its "gd" tag), and a duel from anyone else that it does not. What went on the wire is checked as
// cloud.gd on main makes and reads it. Not [Category("Golden")]: the keys are only the phones' identities.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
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

        [Test]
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

        [Test]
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

        [Test]
        public void ACodeNobodyHolds_NoGroupAfterTheWait_AndTheAsksEveryCodeAskS()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            string other = code.Substring(0, 2) + (code.Substring(2, 1) == "9" ? "0" : "9") + code.Substring(3);   // A's bucket, not A's code
            Assert.That(b.C.JoinGroupCode(other), Is.EqualTo(""));
            r.Run(Cloud.CODE_WAIT_MS / 1000.0 - 0.5);
            Assert.That(b.C.CodeState, Is.EqualTo("asking"), "still asking before CODE_WAIT_MS");
            int asks = a.HeardOn(Cloud.CodeTopic(code)).Count;
            Assert.That(asks, Is.InRange(5, 6), "an ask every CODE_ASK_S (1.5 s) for 7.5 s");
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

        [Test]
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

        [Test]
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

        [Test]
        public void APlayerTheLeaderRemoved_HearsNothing_AndBlockedOrNobodyNeither()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = CodeOf(r, a);
            a.C.SetCodeJoin(true);
            a.C.CodeKicked[b.Id] = true;
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Run(Cloud.CODE_WAIT_MS / 1000.0 + 0.5);
            Assert.That(b.C.CodeState, Is.EqualTo("none"), "a REMOVEd player's asks are never answered");

            a.C.CodeKicked.Clear();
            a.Game.Block(b.Id, "JOINB");
            b.C.CodeTries.Clear();
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Run(Cloud.CODE_WAIT_MS / 1000.0 + 0.5);
            Assert.That(b.C.CodeState, Is.EqualTo("none"), "nor a blocked one's");

            a.Game.Unblock(b.Id);
            a.Game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            b.C.CodeTries.Clear();
            Assert.That(b.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Run(Cloud.CODE_WAIT_MS / 1000.0 + 0.5);
            Assert.That(b.C.CodeState, Is.EqualTo("none"), "nor anyone's with DUEL CHALLENGES FROM: NOBODY");
            Assert.That(a.C.InGroup(), Is.False);
        }

        [Test]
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

        [Test]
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

        [Test]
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

        [Test]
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

        [Test]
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
    }
}
