// rooms-search lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudRoomCodeTests.cs (NUnit; dotnet and Unity).
// A CUSTOM ROOM's START on its way to its players (Cloud.MatchCodes.cs), as two or three phones play it through a relay
// in memory (MemRelay, as CloudRoomFlowTests): the match server's 6-digit code goes from the room's host to the players
// in the room, in the room's own group message, signed by the host; nobody else's counts (another player's, one in the
// host's name, one recorded and sent again after the host said more), nor one for a phone that is not in the room any
// more, or whose match runs; the code is the room's START too, for a phone that missed "gstart". A SOLO room starts the
// same way, with no challenge ("rc") between its two phones, so no DUEL CANCELLED and no OPPONENT LEFT can come of it.
// Once the START came, THE HOST CLOSED ROOM (its host closes it for the match) waits for the lobby (HeldRoomNotice,
// SayRoomNotice); a KICK, a plain CLOSE ROOM and a room whose START did not go say it at once, as before.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudRoomCodeTests
    {
        const string Pin = "4321";
        const string Code = "246813";
        static readonly string R = Cloud.ROOT;
        readonly List<(Cloud c, string kind, string code, string from)> heard = new List<(Cloud, string, string, string)>();
        readonly List<string> challenged = new List<string>();

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            ChallengePhones.Fresh();
            heard.Clear();
            challenged.Clear();
            CodeRelay.CodeHeard += (c, kind, code, from) => heard.Add((c, kind, code, from));
            CodeRelay.ChallengeTaken += (c, id, name) => challenged.Add(name);
            CodeRelay.ChallengeLeft += (c, room, name) => challenged.Add(name);
        }

        [TearDown]
        public void TearDown()
        {
            ChallengePhones.Forget();
            Services.Reset();
        }

        static bool Seated(MemRelay.Phone p) => p.C.JoinState == "in" && p.C.InRoom() && !GV.Truthy(p.C.Grp.Get("joining"));

        static int Members(MemRelay.Phone p) => p.C.Group.Get("members") is List<object> m ? m.Count : 0;

        static string Status(MemRelay.Phone p) => GV.Str(p.C.Group.Get("status", ""));

        /// A hosts a room of `size` and B sits in it (and C, with `third`): every roster heard, the host may START.
        static (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c) Room(long size, bool third = false)
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "HOSTA");
            MemRelay.Phone b = r.Add("B", 2, "JOINB");
            MemRelay.Phone c = third ? r.Add("C", 3, "THIRDC") : null;
            r.Online();
            string code = a.C.OpenRoom(Pin, new GDict(), "", size, false);
            r.Run(0.2);
            var players = third ? new[] { b, c } : new[] { b };
            foreach (MemRelay.Phone p in players)
            {
                p.C.JoinRoom(code, Pin);
                r.Until(() => Seated(p), 0.016, 600);
            }
            r.Until(() => Members(a) == players.Length + 1 && Members(b) == Members(a) && (!third || Members(c) == Members(a)), 0.016, 300);
            r.Run(0.3);
            Assert.That(a.C.RoomStartWhy(), Is.EqualTo(""), "the host may START");
            return (r, a, b, c);
        }

        static void Start(MemRelay r, MemRelay.Phone a, MemRelay.Phone b)
        {
            Assert.That(a.C.RoomStartWith(() => ""), Is.EqualTo(""), "START");
            r.Until(() => b.C.RoomStartedCode() != "", 0.016, 200);
        }

        // ---------------------------------------------------------------- the START and the code

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void SoloRoom_StartIsTheRoomsOwnMessage_NoChallengeAndNoWordOfOne()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(1);
            string id = a.C.RoomCode;
            var said = new List<string>();
            foreach (MemRelay.Phone p in new[] { a, b })
            {
                p.C.Invited += who => said.Add("invited " + who);
                p.C.InviteAnswered += (yes, who) => said.Add("answered " + who);
                p.C.InviteFailed += who => said.Add("failed " + who);
            }
            Start(r, a, b);
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(id), "B's join knows its room started");
            Assert.That(a.C.RoomStarting() && b.C.RoomStarting(), Is.True, "both room pages say STARTING...");
            Assert.That(a.C.RoomStartWhy(), Is.EqualTo("A MATCH IS ALREADY STARTING"));
            Assert.That(a.C.SendMatchCode("room", Code), Is.True);
            r.Run(Cloud.JOIN_TIMEOUT_MS / 1000.0 + 5.0, 0.05);
            Assert.That(heard, Is.EqualTo(new[] { (b.C, "room", Code, "HOSTA") }), "the guest hears the room's code");
            Assert.That(b.HeardOn(R + "/u/" + b.Id).FindAll(d => GV.Str(d.Get("t", "")) == "inv"), Is.Empty, "no challenge between the two");
            Assert.That(a.C.Outgoing.IsEmpty(), Is.True);
            Assert.That(ChallengePhones.RoomOf(b.C), Is.EqualTo(""), "no match room of a challenge");
            Assert.That(ChallengePhones.AcceptMsOf(b.C), Is.EqualTo(0));
            Assert.That(challenged, Is.Empty, "no lobby hears of a challenge");
            Assert.That(said, Is.Empty, "no DUEL CANCELLED on either phone, however long the match loads");
            Assert.That(a.C.RoomNotice + b.C.RoomNotice, Is.EqualTo(""));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void DuoRoom_TheHostsCodeReachesEveryPlayerInTheRoom()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c) = Room(2, true);
            Start(r, a, b);
            Assert.That(a.C.SendMatchCode("room", Code), Is.True);
            r.Run(0.3);
            Assert.That(heard, Is.EquivalentTo(new[] { (b.C, "room", Code, "HOSTA"), (c.C, "room", Code, "HOSTA") }), "the players, not the host");
            // on the wire: sealed with the room's keys, never the code in the clear, signed by the host as its other words
            foreach ((string topic, byte[] payload, bool _) in a.Said)
                Assert.That(GStr.FromUtf8(payload), Does.Not.Contain(Code), topic);
            Assert.That(a.C.SendMatchCode("group", Code) || a.C.SendMatchCode("duel", Code), Is.False, "a room's code is the room's alone");
            Assert.That(a.C.SendMatchCode("room", "24681"), Is.False, "no code");
            Assert.That(b.C.SendMatchCode("room", Code), Is.False, "only the host sends it");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void TheCodeIsTheStartToo_ForAPhoneThatMissedIt()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(2);
            MissedStart(r, a, b);
            Assert.That(a.C.SendMatchCode("room", Code), Is.True);
            r.Run(0.3);
            Assert.That(heard, Is.EqualTo(new[] { (b.C, "room", Code, "HOSTA") }), "the code goes again while the room waits: B hears it once it is back");
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(b.C.JoiningCode()), "and that its room started");
            Assert.That(Status(b), Is.EqualTo("in_match"));
        }

        /// A presses START while B's phone is away for a moment: nothing of it reaches B.
        static void MissedStart(MemRelay r, MemRelay.Phone a, MemRelay.Phone b)
        {
            string topic = R + "/g/" + GV.Str(b.C.Grp["gid"]);
            Assert.That(b.Filters.Remove(topic), Is.True);
            Assert.That(a.C.RoomStartWith(() => ""), Is.EqualTo(""));
            r.Run(0.3);
            b.Filters.Add(topic);
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(""), "B heard no START");
            Assert.That(Status(b), Is.Not.EqualTo("in_match"));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void OnlyTheHostsOwnWordCounts()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c) = Room(2, true);
            Start(r, a, b);
            r.Run(0.3);
            string topic = R + "/g/" + GV.Str(c.C.Grp["gid"]);
            byte[] aes = (byte[])c.C.Grp["aes"], mac = (byte[])c.C.Grp["mac"];

            // another player in the room says a code, signed with its own key
            c.C.GroupSend(new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", "room" }, { "code", "111111" } });
            r.Run(0.2);
            // it says one in the host's name (it holds the room's keys): unsigned, and with a signature of its own
            long seq = GV.Int(a.C.Grp["seq"]) + 50;
            var forged = new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", "room" }, { "code", "222222" } };
            c.C.Publish(topic, c.C.Seal(forged.Duplicate(), a.Id, seq, aes, mac));
            string ct = GodotJson.Stringify(forged);
            var signed = forged.Duplicate();
            signed["ct"] = ct;
            signed["sn"] = seq + 1;
            signed["hs"] = c.C.Sign(Cloud.RoomCtlText(GV.Str(c.C.Grp["gid"]), seq + 1, ct));
            c.C.Publish(topic, c.C.Seal(signed, a.Id, seq + 1, aes, mac));
            r.Run(0.3);
            Assert.That(heard, Is.Empty, "a code counts only from the room's host");

            // the host's own still counts after those, and a recorded one never again once the host said more
            int before = a.Said.Count;
            Assert.That(a.C.SendMatchCode("room", Code), Is.True);
            r.Run(0.2);
            Assert.That(heard, Has.Count.EqualTo(2), "B and C");
            byte[] recorded = null;
            for (int i = before; i < a.Said.Count; i++)
                if (a.Said[i].topic == topic)
                    recorded = a.Said[i].payload;
            Assert.That(recorded, Is.Not.Null);
            Assert.That(a.C.SendMatchCode("room", "135792"), Is.True, "a second START's code");
            r.Run(0.2);
            Assert.That(heard, Has.Count.EqualTo(4));
            c.C.Publish(topic, recorded);
            r.Run(0.2);
            Assert.That(heard, Has.Count.EqualTo(4), "the old code sent again counts for nothing");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ACodeCountsOnlyForAPlayerStillInThatRoom()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, MemRelay.Phone c) = Room(2, true);
            Start(r, a, b);
            r.Run(0.3);
            b.C.LeaveJoin();
            r.Run(0.3);
            Assert.That(a.C.SendMatchCode("room", Code), Is.True);
            r.Run(0.3);
            Assert.That(heard, Is.EqualTo(new[] { (c.C, "room", Code, "HOSTA") }), "B left: it hears nothing");

            // a match running there (its seat came): no code is taken any more
            heard.Clear();
            c.C.InSession = true;
            Assert.That(a.C.SendMatchCode("room", "135792"), Is.True);
            r.Run(0.3);
            c.C.InSession = false;
            Assert.That(heard, Is.Empty);

            // the group's kinds say nothing in a room, and the room's nothing outside one
            a.C.GroupSend(new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", "group" }, { "code", "111111" } });
            r.Run(0.3);
            Assert.That(heard, Is.Empty);
            Assert.That(b.C.SendMatchCode("room", Code), Is.False, "out of the room");
        }

        // ---------------------------------------------------------------- who the START is for

        /// C's phone comes online and asks for a place in A's room.
        static MemRelay.Phone Late(MemRelay r, MemRelay.Phone a)
        {
            MemRelay.Phone c = r.Add("C", 3, "THIRDC");
            c.C.StartLobby();
            c.Ws.State = WsState.Open;
            r.Until(() => c.C.Connected, 0.016, 60);
            r.Run(0.3);
            c.C.JoinRoom(a.C.RoomCode, Pin);
            return c;
        }

        [Test]
        public void APlayerWhoComesAfterTheStart_IsNotInItsMatch()
        {
            // _on_gjoin while session_multi: the match is the players' START was for, and waits for those alone
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(2);
            Start(r, a, b);
            MemRelay.Phone c = Late(r, a);
            r.Run(3.0);
            Assert.That(Members(a), Is.EqualTo(2), "the room as START had it");
            Assert.That(Seated(c), Is.False);
            Assert.That(a.C.SendMatchCode("room", Code), Is.True);
            r.Run(0.3);
            Assert.That(heard, Is.EqualTo(new[] { (b.C, "room", Code, "HOSTA") }), "the code is not for the one who came late");

            // that START did not go: its place in the room is there now, and the next START is for it too
            a.C.Group["status"] = "idle";
            a.C.SendGroupRoster();
            r.Until(() => Seated(c) && Members(a) == 3, 0.016, 200);
            Start(r, a, c);
            Assert.That(a.C.SendMatchCode("room", "135792"), Is.True);
            r.Run(0.3);
            Assert.That(heard, Does.Contain((c.C, "room", "135792", "HOSTA")));
        }

        [Test]
        public void APlayerWhoComesAfterTheStart_ReadsThatTheRoomClosed()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(2);
            string id = a.C.RoomCode;
            Start(r, a, b);
            MemRelay.Phone c = Late(r, a);
            r.Run(1.5);
            a.C.RoomKeep();
            a.C.CloseRoom();                    // (the host's seat came: LobbyOnline.OnRoomFound)
            r.Until(() => c.C.RoomNotice != "", 0.016, 200);
            Assert.That(c.C.RoomNotice, Is.EqualTo("THE HOST CLOSED ROOM " + id), "at once: no match of its own is on the way");
            Assert.That(c.C.HeldRoomNotice(), Is.EqualTo(""));
        }

        [Test]
        public void ASoloRoomsPlayerStillOnItsWayInAsStartGoes_IsLetIn()
        {
            // SOLO's START needs its player's ask alone (room_guest), a moment before that player is in the room's group
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "HOSTA");
            MemRelay.Phone b = r.Add("B", 2, "JOINB");
            r.Online();
            b.C.JoinRoom(a.C.OpenRoom(Pin, new GDict(), "", 1, false), Pin);
            r.Until(() => a.C.RoomStartWhy() == "", 0.016, 600);
            Assert.That(Members(a), Is.EqualTo(1), "its ask came, not yet its place");
            Assert.That(a.C.RoomStartWith(() => ""), Is.EqualTo(""));
            r.Until(() => Seated(b) && Members(a) == 2, 0.016, 200);
            Assert.That(a.C.SendMatchCode("room", Code), Is.True);
            r.Run(0.3);
            Assert.That(heard, Is.EqualTo(new[] { (b.C, "room", Code, "HOSTA") }));
        }

        [Test]
        public void ThePlacesStayAsStartHadThem()
        {
            // the match's sides are those of the START (_group_launch's roster); a CHANGE PLACE? answered a moment later is not in it
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(2);
            Assert.That(SideOf(a, b) + ", " + SideOf(b, b), Is.EqualTo("1, 1"));
            Assert.That(b.C.RoomTake(0, 1), Is.True, "asked before the START reached this phone");
            Assert.That(a.C.RoomStartWith(() => ""), Is.EqualTo(""));
            r.Until(() => b.C.RoomStartedCode() != "", 0.016, 200);
            r.Run(0.3);
            Assert.That(SideOf(a, b) + ", " + SideOf(b, b), Is.EqualTo("1, 1"), "on its side of the START");
            Assert.That(b.C.RoomTake(0, 1), Is.False, "and once it knows of the START it asks no more");
            Assert.That(a.C.RoomTake(1, 1), Is.False, "nor does the host move");
            Assert.That(SideOf(a, a) + ", " + SideOf(b, a), Is.EqualTo("0, 0"));

            a.C.Group["status"] = "idle";       // (that START did not go)
            a.C.SendGroupRoster();
            r.Until(() => Status(b) == "idle", 0.016, 200);
            Assert.That(b.C.RoomTake(0, 1), Is.True);
            r.Until(() => SideOf(a, b) == 0 && SideOf(b, b) == 0, 0.016, 200);
        }

        /// The side `who` has in its room as `at`'s phone shows it (-1 none).
        static long SideOf(MemRelay.Phone at, MemRelay.Phone who)
        {
            foreach (object o in (List<object>)at.C.Group["members"])
                if (o is GDict m && GV.Str(m.Get("id", "")) == who.Id)
                    return GV.Int(m.Get("team", -1L));
            return -1;
        }

        // ---------------------------------------------------------------- the room's end once it started

        [Test]
        public void TheHostClosesTheRoomForItsMatch_ThePlayerIsNotToldTheRoomIsGone()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(2);
            string id = a.C.RoomCode;
            Start(r, a, b);
            int changed = 0;
            b.C.RoomChanged += () => changed++;
            a.C.RoomKeep();
            a.C.CloseRoom();
            r.Until(() => !b.C.InRoom(), 0.016, 200);
            Assert.That(changed, Is.GreaterThanOrEqualTo(1), "the lobby hears the room changed");
            Assert.That(b.C.RoomNotice, Is.EqualTo(""), "no THE HOST CLOSED ROOM while the match loads");
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(id));
            // the lobby decides: the match came (nothing is said), or it did not (the words as Godot has them)
            Assert.That(b.C.HeldRoomNotice(), Is.EqualTo("THE HOST CLOSED ROOM " + id));
            changed = 0;
            b.C.SayRoomNotice(true);
            Assert.That(b.C.RoomNotice, Is.EqualTo("THE HOST CLOSED ROOM " + id));
            Assert.That(changed, Is.EqualTo(1), "the lobby shows it");
            Assert.That(b.C.HeldRoomNotice(), Is.EqualTo(""), "once");
            b.C.SayRoomNotice(true);
            Assert.That(changed, Is.EqualTo(1));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void TheRoomItsHostClosedForTheMatch_KeepsItsRulesTheHostsNameAndThisPhonesSide()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(1);
            string id = a.C.RoomCode;
            Assert.That(b.C.RoomClosedForMatch(id).IsEmpty(), Is.True, "still in it");
            GDict rules = b.C.JoinedRules.Duplicate(true);
            Assert.That(rules.IsEmpty(), Is.False);
            Start(r, a, b);
            a.C.CloseRoom();
            r.Until(() => !b.C.InRoom(), 0.016, 200);
            GDict was = b.C.RoomClosedForMatch(id);
            Assert.That(GV.Equal(was.Get("rules"), rules), Is.True, "the match card's FIRST TO");
            Assert.That(was.Get("host"), Is.EqualTo("HOSTA"));
            Assert.That(b.C.RoomClosedForMatch("999999").IsEmpty() && b.C.RoomClosedForMatch("").IsEmpty(), Is.True, "another room's");
            b.C.RoomKeep();                     // (this phone's own seat, a moment later)
            Assert.That(GV.Int(b.C.RoomAgain.Get("team", -1L)), Is.EqualTo(1), "ORANGE: the results name the sides as the room's page did");
        }

        [Test]
        public void ARoomClosedWithoutAStart_IsNoMatchs()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(1);
            string id = a.C.RoomCode;
            a.C.CloseRoom();
            r.Until(() => !b.C.InRoom(), 0.016, 200);
            Assert.That(b.C.RoomClosedForMatch(id).IsEmpty(), Is.True);
        }

        [Test]
        public void AMatchThatCame_NothingIsSaidOfTheRoom()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(1);
            Start(r, a, b);
            a.C.CloseRoom();
            r.Until(() => !b.C.InRoom(), 0.016, 200);
            b.C.SayRoomNotice(false);
            Assert.That(b.C.HeldRoomNotice() + b.C.RoomNotice, Is.EqualTo(""));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AKickAfterTheStartIsSaidAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(2);
            string id = a.C.RoomCode;
            Start(r, a, b);
            a.C.KickFromGroup(b.Id);
            r.Until(() => !b.C.InRoom(), 0.016, 200);
            Assert.That(b.C.RoomNotice, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM " + id));
            Assert.That(b.C.HeldRoomNotice(), Is.EqualTo(""));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AStartThatDidNotGo_TheRoomIsAsBefore()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(2);
            string id = a.C.RoomCode;
            Start(r, a, b);
            // the host's ticket ended without a match (LobbyOnline.GroupMatchOver): the group idle again, its roster at once
            a.C.Group["status"] = "idle";
            a.C.SendGroupRoster();
            r.Until(() => Status(b) == "idle", 0.016, 200);
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(""), "no START is on its way any more");
            Assert.That(b.C.RoomStarting(), Is.False);
            Start(r, a, b);
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(id), "a second START");
            a.C.Group["status"] = "idle";
            a.C.SendGroupRoster();
            r.Until(() => Status(b) == "idle", 0.016, 200);
            a.C.CloseRoom();
            r.Until(() => !b.C.InRoom(), 0.016, 200);
            Assert.That(b.C.RoomNotice, Is.EqualTo("THE HOST CLOSED ROOM " + id), "a plain CLOSE ROOM is said at once");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ARosterThatSaysTheMatchStarted_IsTheStartForAPhoneThatMissedIt()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b, _) = Room(1);
            string id = a.C.RoomCode;
            MissedStart(r, a, b);               // (a paid room sends no code: its players ask with the challenge's tid)
            r.Run(Cloud.GROUP_SLOW_BEAT_S + 1.0, 0.05);
            Assert.That(b.C.RoomStartedCode(), Is.EqualTo(id));
            Assert.That(Status(b), Is.EqualTo("in_match"));
        }
    }
}
