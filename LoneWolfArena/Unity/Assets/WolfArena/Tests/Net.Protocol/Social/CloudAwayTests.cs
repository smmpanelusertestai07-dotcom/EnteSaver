// Tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudAwayTests.cs (NUnit; dotnet and Unity).
// THE HOST GOES TO ANOTHER APP (Scripts/Net.Protocol/Rooms/GroupAway.cs, Tools/ported_from/gap_away.txt; not in the Godot game):
// whoever makes a room or a team taps SHARE, sends the code there and stays a while, and his phone runs no frame of the game
// until he is back. Three phones on the relay in memory (MemRelay: Leave, Return), in a custom room and in a team made with a
// GROUP CODE alike. The relay ends the line of a phone that is silent for 10 seconds, and that phone opens a new one when its
// player is back, as in life.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudAwayTests
    {
        const string Pin = "4321";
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

        /// A room or a team and the phones around it: A made it, B and C are friends of its player.
        sealed class Party
        {
            internal readonly MemRelay R = new MemRelay { Opens = true, SilentS = 10.0 };
            internal readonly MemRelay.Phone A, B, C;
            internal readonly bool Room;
            internal readonly string Code;

            internal Party(bool room, long size = 2, bool isPublic = false)
            {
                Room = room;
                A = R.Add("A", 1, "HOSTA");
                B = R.Add("B", 2, "JOINB");
                C = R.Add("C", 3, "THIRDC");
                R.Online();
                if (room)
                    Code = A.C.OpenRoom(Pin, new GDict(), "", size, isPublic);
                else
                {
                    Code = A.C.GroupCode();
                    A.C.SetCodeJoin(true);
                }
                R.Run(0.5);
            }

            /// `p`'s player types the code.
            internal void Type(MemRelay.Phone p)
            {
                if (Room)
                    p.C.JoinRoom(Code, Pin);
                else
                    Assert.That(p.C.JoinGroupCode(Code), Is.EqualTo(""));
            }

            /// How the join of `p` goes, as its page reads it: "asking", "in", "none", ...; and whether it says why nobody answers.
            internal string Says(MemRelay.Phone p) => Room ? p.C.JoinState : p.C.CodeState;

            internal bool Quiet(MemRelay.Phone p) => Room ? p.C.JoinQuiet() : p.C.CodeQuiet();

            /// How often `p` has asked to be let in.
            internal int Asked(MemRelay.Phone p)
            {
                string topic = Room ? Cloud.ROOT + "/c/" + Code : Cloud.CodeTopic(Code);
                return p.Said.FindAll(s => s.topic == topic).Count;
            }

            /// `p` sits in A's room or team, as its own phone shows it.
            internal bool In(MemRelay.Phone p) =>
                p.C.InRoom() == Room && GV.Str(p.C.Group.Get("leader", "")) == A.Id && !GV.Truthy(p.C.Grp.Get("joining"))
                && (!Room || p == A || p.C.JoinState == "in");

            /// Who is in it, as A's, B's and C's phones show it: "ABC ABC ABC" when it is whole.
            internal string Who() => Who(A) + " " + Who(B) + " " + Who(C);

            internal string Who(MemRelay.Phone on)
            {
                var who = new List<string>();
                foreach (object o in on.C.GroupMembers())
                {
                    string id = GV.Str(((GDict)o)["id"]);
                    who.Add(id == A.Id ? "A" : id == B.Id ? "B" : id == C.Id ? "C" : "?");
                }
                who.Sort(StringComparer.Ordinal);
                return who.Count > 0 ? string.Concat(who) : "-";
            }

            /// Who is in another app, as A's, B's and C's phones show it: "- A A" when only A is.
            internal string Away() => Away(A) + " " + Away(B) + " " + Away(C);

            internal string Away(MemRelay.Phone on)
            {
                string who = "";
                foreach (object o in on.C.GroupMembers())
                {
                    if (!GV.Truthy(((GDict)o).Get("away")))
                        continue;
                    string id = GV.Str(((GDict)o)["id"]);
                    who += id == A.Id ? "A" : id == B.Id ? "B" : "C";
                }
                return who != "" ? who : "-";
            }

            /// B and C come in.
            internal Party Full()
            {
                Type(B);
                Type(C);
                R.Until(() => In(B) && In(C) && Who() == "ABC ABC ABC", 0.016, 900);
                R.Run(1.0);
                return this;
            }

            /// `talks` was heard just now, and what the others said last is 8 s old.
            internal void OnlyJustHeard(MemRelay.Phone talks)
            {
                foreach (MemRelay.Phone p in R.Phones)
                {
                    if (p != talks)
                        p.C.GrpBeatT = 0.0;
                }
                R.Run(8.0, 0.05);
                talks.C.GrpBeatT = 0.0;
                R.Run(0.1, 0.05);
            }

            /// The player of `p` is away for `s` seconds: he goes to another app, or (`call`) his phone only shows him something else,
            /// a call for example, and the game's frames stop without a word to it.
            internal void Away(MemRelay.Phone p, double s, bool call = false)
            {
                Go(p, call);
                R.Run(s, 0.25);
                Come(p, call);
            }

            internal void Go(MemRelay.Phone p, bool call = false)
            {
                if (call)
                    p.Stopped = true;
                else
                    R.Leave(p);
            }

            internal void Come(MemRelay.Phone p, bool call = false)
            {
                if (call)
                    p.Stopped = false;
                else
                    R.Return(p);
            }
        }

        // ---------------------------------------------------------------- who types the code while the host is in another app

        [Test]
        public void WhoTypesTheCodeWhileTheHostIsAway_IsLetInWhenHeIsBack([Values] bool room, [Values(5.0, 40.0, 170.0)] double s)
        {
            var p = new Party(room);
            p.Go(p.A);
            p.R.Run(5.0, 0.05);
            p.Type(p.B);
            p.R.Run(s, 0.05);
            Assert.That(p.Says(p.B), Is.EqualTo("asking"), "after " + s + " s");
            p.Come(p.A);
            p.R.Until(() => p.In(p.B) && p.Who(p.A) == "AB", 0.05, 160);
            Assert.That((p.B.C.RoomNotice, p.Quiet(p.B)), Is.EqualTo(("", false)), "in, without a tap");
        }

        [Test]
        public void TwoWhoTypeTheCodeWhileTheHostIsAway_AreBothLetIn([Values] bool room)
        {
            var p = new Party(room);
            p.Go(p.A);
            p.R.Run(20.0, 0.25);
            p.Type(p.B);
            p.R.Run(3.0, 0.05);
            p.Type(p.C);
            p.R.Run(30.0, 0.05);
            p.Come(p.A);
            p.R.Until(() => p.In(p.B) && p.In(p.C) && p.Who() == "ABC ABC ABC", 0.05, 200);
        }

        /// It asks at once and every 2 s, after 20 s every 3 s, for three minutes; after 10 s its page can say why perhaps nobody
        /// answers.
        [Test]
        public void AJoinThatHearsNothing_AsksForThreeMinutes([Values] bool room)
        {
            var p = new Party(room);
            p.Go(p.A);
            p.Type(p.B);
            p.R.Run(9.5, 0.05);
            Assert.That((p.Says(p.B), p.Quiet(p.B), p.Asked(p.B)), Is.EqualTo(("asking", false, 5)), "9.5 s");
            p.R.Run(1.0, 0.05);
            Assert.That((p.Says(p.B), p.Quiet(p.B)), Is.EqualTo(("asking", true)), "10.5 s");
            p.R.Run(9.0, 0.05);
            Assert.That(p.Asked(p.B), Is.EqualTo(10), "19.5 s");
            p.R.Run(60.0, 0.05);
            Assert.That(p.Asked(p.B), Is.InRange(29, 31), "79.5 s");
            p.R.Run(100.0, 0.05);
            Assert.That((p.Says(p.B), p.Quiet(p.B)), Is.EqualTo(("asking", true)), "179.5 s");
            p.R.Run(1.0, 0.05);
            Assert.That((p.Says(p.B), p.Quiet(p.B)), Is.EqualTo(("none", false)), "180.5 s: no such room, no such group");
            int asked = p.Asked(p.B);
            p.R.Run(10.0, 0.05);
            Assert.That(p.Asked(p.B), Is.EqualTo(asked), "it asks no more");
        }

        /// The one who waits goes to the other app himself, to tell the host: his own absence is not the host's silence, so his join
        /// goes on when he is back, whoever is back first.
        [Test]
        public void WhoWaitsGoesToTellTheHost_AndIsLetInWhenBothAreBack([Values] bool room, [Values] bool hostFirst)
        {
            var p = new Party(room);
            p.Go(p.A);
            p.R.Run(20.0, 0.25);
            p.Type(p.B);
            p.R.Run(15.0, 0.05);
            p.Go(p.B);
            p.R.Run(200.0, 0.25);
            p.Come(hostFirst ? p.A : p.B);
            p.R.Run(20.0, 0.05);
            p.Come(hostFirst ? p.B : p.A);
            p.R.Until(() => p.In(p.B) && p.Who(p.A) == "AB", 0.05, 200);
        }

        /// The host goes in the very moment in which a player is on his way in: that player waits for him too.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void TheHostGoesWhileAPlayerIsOnHisWayIn([Values] bool room)
        {
            var p = new Party(room);
            p.Type(p.B);
            p.R.Until(() => GV.Truthy(p.B.C.Grp.Get("joining")), 0.016, 300);
            p.Go(p.A);
            p.R.Run(60.0, 0.25);
            Assert.That((GV.Truthy(p.B.C.Grp.Get("joining")), p.Away(p.B)), Is.EqualTo((true, "A")), "he waits, and sees where the host is");
            p.Come(p.A);
            p.R.Until(() => p.In(p.B) && p.Who(p.A) == "AB", 0.05, 200);
        }

        /// After any wait an answer that says no ends the join at once.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AnAnswerThatSaysNo_EndsItAtOnce([Values] bool room)
        {
            var p = new Party(room);
            if (!room)
                p.A.C.SetCodeJoin(false);       // (the leader is asked then)
            p.Go(p.A);
            if (room)
                p.B.C.JoinRoom(p.Code, "9999");
            else
                p.Type(p.B);
            p.R.Run(60.0, 0.05);
            Assert.That(p.Says(p.B), Is.EqualTo("asking"));
            p.Come(p.A);
            if (!room)
            {
                p.R.Until(() => p.Says(p.B) == "waiting", 0.05, 160);
                Assert.That(p.Quiet(p.B), Is.False);
                p.A.C.AnswerCodeAsk(p.B.Id, false);
            }
            p.R.Until(() => p.Says(p.B) == (room ? "wrong" : "said_no"), 0.05, 200);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WhoCancels_AsksNoMore([Values] bool room)
        {
            var p = new Party(room);
            p.Go(p.A);
            p.Type(p.B);
            p.R.Run(30.0, 0.05);
            if (room)
                p.B.C.LeaveJoin();
            else
                p.B.C.CancelGroupCode();
            int asked = p.Asked(p.B);
            Assert.That((p.Says(p.B), p.Quiet(p.B)), Is.EqualTo(("", false)));
            p.R.Run(10.0, 0.05);
            p.Come(p.A);
            p.R.Run(10.0, 0.05);
            Assert.That((p.Asked(p.B), p.Says(p.B), p.B.C.Group.IsEmpty()), Is.EqualTo((asked, "", true)));
        }

        /// The leader's line was gone for a moment, with no team yet or one player in it: his code lets in on the new line too.
        [Test]
        public void AfterANewLineTheTeamsCodeStillLetsIn([Values] bool alone)
        {
            var p = new Party(false);
            if (!alone)
            {
                p.Type(p.B);
                p.R.Until(() => p.In(p.B) && p.Who(p.A) == "AB", 0.016, 300);
            }
            var line = p.A.Ws;
            p.R.Cut(p.A);
            p.R.Until(() => p.A.Ws != line && p.A.C.Connected, 0.05, 200);
            p.R.Run(1.0);
            p.Type(p.C);
            p.R.Until(() => p.In(p.C) && p.Who(p.A) == (alone ? "AC" : "ABC"), 0.05, 160);
        }

        /// He typed a digit wrong: the right code takes the place of the wrong one, which would be asked for minutes.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void TheRightCodeAfterAWrongOne([Values] bool room)
        {
            var p = new Party(room);
            string wrong = (p.Code[0] == '9' ? '1' : (char)(p.Code[0] + 1)) + p.Code.Substring(1);
            if (room)
                p.B.C.JoinRoom(wrong, Pin);
            else
                Assert.That(p.B.C.JoinGroupCode(wrong), Is.EqualTo(""));
            p.R.Run(12.0, 0.05);
            Assert.That((p.Says(p.B), p.Quiet(p.B)), Is.EqualTo(("asking", true)));
            if (!room)
                Assert.That(p.B.C.JoinGroupCode(wrong), Is.EqualTo("A JOIN IS ALREADY UNDER WAY"));
            p.Type(p.B);
            p.R.Until(() => p.In(p.B) && p.Who(p.A) == "AB", 0.05, 100);
        }

        /// Who waits for a room's host takes a friend's GROUP INVITE meanwhile: the join ends with that, and the host who comes back does not
        /// take him out of the team again.
        [Test]
        public void WhoGoesIntoATeamWhileHeWaits_StaysInIt()
        {
            var p = new Party(true);
            p.B.Game.AddFriend(p.C.Id, "THIRDC");
            p.C.Game.AddFriend(p.B.Id, "JOINB");
            p.R.Until(() => p.C.C.Peers.Has(p.B.Id), 0.05, 100);
            p.B.C.GroupInvited += who => p.B.C.AnswerGroupInvite(true);
            p.Go(p.A);
            p.Type(p.B);
            p.R.Run(20.0, 0.05);
            Assert.That(p.C.C.GroupInvite(p.B.Id), Is.True);
            p.R.Until(() => p.Who(p.B) == "BC" && p.Who(p.C) == "BC", 0.05, 100);
            p.Come(p.A);
            p.R.Run(15.0, 0.05);
            Assert.That((p.Who(), p.Says(p.B)), Is.EqualTo(("A BC BC", "")));
        }

        /// Whom the leader put out of the team is answered no more: his join has the short wait it always had, and says nothing of
        /// another app. (A room's player: CloudRoomFlowTests, Kick and Close.)
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WhoWasPutOutOfTheTeam_WaitsAsEver()
        {
            Party p = new Party(false).Full();
            p.A.C.KickFromGroup(p.B.Id);
            p.R.Until(() => p.B.C.Group.IsEmpty(), 0.05, 40);
            p.Type(p.B);
            p.R.Run(Cloud.CODE_WAIT_MS / 1000.0 - 0.5, 0.05);
            Assert.That(p.Says(p.B), Is.EqualTo("asking"));
            p.R.Run(1.0, 0.05);
            Assert.That((p.Says(p.B), p.Quiet(p.B)), Is.EqualTo(("none", false)));
        }

        /// A room with an entry fee keeps its own waits.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AJoinOfARoomWithAnEntryFee_WaitsAsEver()
        {
            var p = new Party(true);
            p.B.C.AskFeePaid(code => code == p.Code);
            p.Go(p.A);
            p.Type(p.B);
            p.R.Run(Cloud.JOIN_TIMEOUT_MS / 1000.0 - 0.5, 0.05);
            Assert.That((p.Says(p.B), p.Quiet(p.B)), Is.EqualTo(("asking", false)));
            p.R.Run(1.0, 0.05);
            Assert.That(p.Says(p.B), Is.EqualTo("none"));
        }

        // ---------------------------------------------------------------- the host in another app: the others keep their places

        [Test]
        public void AHostInAnotherApp_TheOthersKeepTheirPlaces([Values] bool room, [Values(10.0, 34.0, 36.0, 179.0)] double s)
        {
            Party p = new Party(room).Full();
            p.OnlyJustHeard(p.A);
            p.Go(p.A);
            p.R.Run(0.5, 0.05);
            Assert.That(p.Away(), Is.EqualTo("- A A"), "B and C see AWAY on A at once");
            p.R.Run(s - 0.5, 0.25);
            Assert.That((p.In(p.B), p.In(p.C), p.Away()), Is.EqualTo((true, true, "- A A")), "after " + s + " s");
            if (s > 178.0)
                return;                         // (his line would not be back within the three minutes)
            p.Come(p.A);
            p.R.Run(3.0, 0.05);
            Assert.That((p.Who(), p.Away()), Is.EqualTo(("ABC ABC ABC", "- - -")), "he is back, and nobody has lost his place");
            p.R.Run(12.0, 0.05);
            Assert.That((p.Who(), p.Away()), Is.EqualTo(("ABC ABC ABC", "- - -")));
        }

        [Test]
        public void AfterThreeMinutesTheHostHasLeft([Values] bool room)
        {
            Party p = new Party(room).Full();
            p.Go(p.A);
            p.R.Run(181.0, 0.25);
            Assert.That((p.Who(p.B), p.Who(p.C)), Is.EqualTo(("-", "-")));
            Assert.That(p.B.C.RoomNotice, Is.EqualTo(room ? "THE HOST OF ROOM " + p.Code + " LEFT" : ""));
        }

        /// A line that is lost, a battery that is empty: no word, so the group's own time stands as before.
        [Test]
        public void WithoutTheWord_TheGroupsOwnTimeStays([Values] bool room)
        {
            Party p = new Party(room).Full();
            p.OnlyJustHeard(p.A);
            p.Go(p.A, true);
            p.R.Run(34.0, 0.25);
            Assert.That((p.In(p.B), p.In(p.C), p.Away()), Is.EqualTo((true, true, "- - -")), "34 s");
            p.R.Run(2.0, 0.25);
            Assert.That((p.Who(p.B), p.Who(p.C)), Is.EqualTo(("-", "-")), "36 s");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AHostWhoCloses_IsHeardAtOnce_AlsoAfterHeWasAway([Values] bool room)
        {
            Party p = new Party(room).Full();
            p.Away(p.A, 50.0);
            p.R.Run(3.0, 0.05);
            if (room)
                p.A.C.CloseRoom();
            else
                p.A.C.LeaveGroup();
            p.R.Run(0.5, 0.05);
            Assert.That((p.Who(p.B), p.Who(p.C)), Is.EqualTo(("-", "-")));
            Assert.That(p.B.C.RoomNotice, Is.EqualTo(room ? "THE HOST CLOSED ROOM " + p.Code : ""));
        }

        /// Twice, and longer than the group's own time, with the clock of his phone set on or back meanwhile.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AHostInAnotherAppTwice_AndHisClockSetMeanwhile([Values] bool room, [Values(-7200.0, 7200.0)] double wall)
        {
            Party p = new Party(room).Full();
            for (int i = 0; i < 2; i++)
            {
                p.Go(p.A);
                p.R.Run(100.0, 0.25);
                Assert.That((p.In(p.B), p.In(p.C), p.Away()), Is.EqualTo((true, true, "- A A")), "time " + (i + 1));
                p.A.WallS = i == 0 ? wall : 0.0;
                p.Come(p.A);
                p.R.Run(3.0, 0.05);
                Assert.That((p.Who(), p.Away()), Is.EqualTo(("ABC ABC ABC", "- - -")), "time " + (i + 1));
            }
        }

        /// What a phone said last in its group's room, as it went over the relay.
        static (string topic, byte[] payload) LastSaid(MemRelay.Phone p)
        {
            string topic = Cloud.ROOT + "/g/" + GV.Str(p.C.Grp["gid"]);
            return (topic, p.Said.FindLast(s => s.topic == topic).payload);
        }

        /// Another player holds the group's keys too. What he makes up in the host's name counts for nothing, and the host's own
        /// word said again keeps no place longer.
        [Test]
        public void NobodyElseSaysItForTheHost_AndHisWordCountsOnce([Values] bool room)
        {
            Party p = new Party(room).Full();
            string topic = Cloud.ROOT + "/g/" + GV.Str(p.B.C.Grp["gid"]);
            void Made(GDict d) => p.B.C.Publish(topic, p.B.C.Seal(d, p.A.Id, GV.Int(p.B.C.Grp["seq"]) + 1000000,
                p.B.C.Grp["aes"] as byte[], p.B.C.Grp["mac"] as byte[]));
            Made(new GDict { { "k", "gaway" }, { "bt", 1L } });
            Made(new GDict { { "k", "gaway" }, { "bt", 1L }, { "sg", p.B.C.Sign("made up") } });
            p.R.Run(1.0, 0.05);
            Assert.That(p.Away(), Is.EqualTo("- - -"), "not the host's");

            p.Go(p.A);
            (string on, byte[] word) = LastSaid(p.A);
            Assert.That(on, Is.EqualTo(topic));
            for (int i = 0; i < 6; i++)
            {
                p.R.Run(29.0, 0.25);
                p.B.C.Publish(topic, word);     // (B says A's word again, as it was)
                p.R.Run(0.5, 0.05);
            }
            Assert.That(p.In(p.C), Is.True, "177 s");
            p.R.Run(5.0, 0.25);
            Assert.That(p.Who(p.C), Is.EqualTo("-"), "182 s after the host said it, however often it was said again");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AnOldWordSaidAgainAfterHeIsBack_ChangesNothing([Values] bool room)
        {
            Party p = new Party(room).Full();
            p.Go(p.A);
            (string topic, byte[] word) = LastSaid(p.A);
            p.R.Run(20.0, 0.25);
            p.Come(p.A);
            p.R.Run(3.0, 0.05);
            p.B.C.Publish(topic, word);
            p.R.Run(1.0, 0.05);
            Assert.That(p.Away(), Is.EqualTo("- - -"));
        }

        /// A full room with an entry fee: A has its challenge, B and C paid.
        static Party PaidParty()
        {
            Party p = new Party(true).Full();
            p.A.C.RoomTid = "tid-of-a-paid-room";
            p.B.C.AskFeePaid(code => code == p.Code);
            p.C.C.AskFeePaid(code => code == p.Code);
            return p;
        }

        /// A room with an entry fee keeps a place for a minute and a half, its host's as a player's, on every phone in it.
        [Test]
        public void ARoomWithAnEntryFeeKeepsAPlaceForAMinuteAndAHalf()
        {
            Party p = PaidParty();
            p.Go(p.B);
            p.R.Run(89.0, 0.25);
            Assert.That((p.Who(p.A), p.Away(p.A)), Is.EqualTo(("ABC", "B")), "89 s: B has his place");
            p.R.Run(2.0, 0.25);
            Assert.That((p.Who(p.A), p.Who(p.C)), Is.EqualTo(("AC", "AC")), "91 s: it is free");
            p.Go(p.A);
            p.R.Run(89.0, 0.25);
            Assert.That((p.In(p.C), p.Away(p.C)), Is.EqualTo((true, "A")), "89 s: the host says it too");
            p.R.Run(2.0, 0.25);
            Assert.That((p.Who(p.C), p.C.C.RoomNotice), Is.EqualTo(("-", "THE HOST OF ROOM " + p.Code + " LEFT")), "91 s");
        }

        [Test]
        public void WhoIsBackInAPaidRoomInTimeHasHisPlace([Values] bool host)
        {
            Party p = PaidParty();
            p.Away(host ? p.A : p.B, 80.0);
            p.R.Run(20.0, 0.05);
            Assert.That((p.Who(), p.Away()), Is.EqualTo(("ABC ABC ABC", "- - -")));
        }

        /// The room that opens again after its paid match is a free one: both phones know it, until their pages said it (Cloud.RoomWasPaid);
        /// after a match of that free room there is nothing to say, nor in a room joined anew.
        [Test]
        public void TheRoomAfterItsPaidMatchIsKnownToBeFree()
        {
            Party p = PaidParty();
            (bool, bool) Known() => (p.A.C.RoomWasPaid(), p.B.C.RoomWasPaid());
            void Match()
            {
                p.A.C.RoomKeep();
                p.B.C.RoomKeep();
                p.A.C.CloseRoom();
                p.B.C.LeaveJoin();
                p.R.Run(1.0, 0.05);
                Assert.That((p.A.C.RoomResume(), p.B.C.RoomResume()), Is.EqualTo((true, true)));
            }
            Assert.That(Known(), Is.EqualTo((false, false)));
            Match();
            Assert.That((Known(), p.A.C.RoomTid), Is.EqualTo(((true, true), "")));
            p.R.Run(10.0, 0.05);
            Assert.That((p.In(p.B), Known()), Is.EqualTo((true, (true, true))), "in it again, not said yet");
            p.A.C.RoomWasPaidSaid();
            Assert.That(Known(), Is.EqualTo((false, true)), "each phone for itself");
            p.B.C.LeaveJoin();
            Assert.That(Known(), Is.EqualTo((false, false)), "out of the room there is nothing to say");
            p.Type(p.B);
            p.R.Run(5.0, 0.05);
            p.B.C.AskFeePaid(null);             // (this one is free)
            Match();
            Assert.That(Known(), Is.EqualTo((false, false)), "a free room's match");
        }

        /// Android ends the game of a phone that is in another app when it needs its memory. The host starts the game anew and is back in the
        /// lobby, but without his room or team: the others need not wait the three minutes out for him, only the group's own time.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AHostWhoseGameWasEndedMeanwhile_HasLeftSoonAfterHeIsInTheLobbyAgain([Values] bool room)
        {
            Party p = new Party(room).Full();
            p.Go(p.A);
            p.R.Run(60.0, 0.25);
            MemRelay.Phone again = p.R.Add("A again", 1, "HOSTA");
            again.C.StartLobby();
            p.R.Until(() => p.B.C.Peers.Has(p.A.Id) && p.C.C.Peers.Has(p.A.Id), 0.05, 100);
            p.R.Run(Cloud.GROUP_SLOW_TIMEOUT_MS / 1000.0 - 2.0, 0.05);
            Assert.That((again.Id, p.In(p.B), p.In(p.C)), Is.EqualTo((p.A.Id, true, true)), "33 s after he is there");
            p.R.Run(4.0, 0.05);
            Assert.That((p.In(p.B), p.In(p.C)), Is.EqualTo((false, false)), "37 s after it");
        }

        // ---------------------------------------------------------------- a member in another app

        [Test]
        public void AMemberInAnotherApp_KeepsHisPlaceForThreeMinutes([Values] bool room)
        {
            Party p = new Party(room).Full();
            p.Go(p.B);
            p.R.Run(0.5, 0.05);
            Assert.That(p.Away(), Is.EqualTo("B - B"), "the host sees AWAY on B at once, and so does C");
            p.R.Run(178.5, 0.25);
            Assert.That((p.Who(p.A), p.Away(p.A)), Is.EqualTo(("ABC", "B")), "179 s");
            p.R.Run(2.0, 0.25);
            Assert.That((p.Who(p.A), p.Who(p.C), p.Away(p.A)), Is.EqualTo(("AC", "AC", "-")), "181 s: his place is free");
            p.Come(p.B);
            p.R.Run(13.0, 0.05);
            Assert.That(p.Who(p.B), Is.EqualTo("-"));
            Assert.That(p.B.C.RoomNotice, Is.EqualTo(room ? "YOU ARE NO LONGER IN ROOM " + p.Code : ""));
        }

        /// A member's game was ended while he was in another app: he opens it again and joins the room once more, with its ID or from
        /// the list. The host has him in the roster still, and lets him in at once.
        [Test]
        public void AMemberWhoseGameWasEnded_JoinsAgainAndIsInAtOnce([Values] bool listed)
        {
            Party p = new Party(true).Full();
            GDict card = p.B.C.JoinCard();
            p.Go(p.B);
            p.R.Run(20.0, 0.25);
            Assert.That(p.Who(p.A), Is.EqualTo("ABC"), "his place is kept");
            MemRelay.Phone again = p.R.Add("B again", 2, "JOINB");
            again.C.StartLobby();
            p.R.Until(() => again.C.Connected, 0.05, 100);
            if (listed)
                again.C.JoinRoom(p.Code, Pin, card);
            else
                p.Type(again);
            p.R.Run(6.0, 0.05);
            Assert.That((again.Id, p.In(again), p.Who(again), p.Who(p.A)), Is.EqualTo((p.B.Id, true, "ABC", "ABC")));
            p.R.Run(40.0, 0.05);
            Assert.That((p.In(again), p.Who(p.A), p.Away(p.A)), Is.EqualTo((true, "ABC", "-")), "and he stays");
        }

        [Test]
        public void AMemberWhoIsBackIsNoLongerAway([Values] bool room)
        {
            Party p = new Party(room).Full();
            p.Away(p.B, 120.0);
            p.R.Run(3.0, 0.05);
            Assert.That((p.Who(), p.Away()), Is.EqualTo(("ABC ABC ABC", "- - -")));
        }

        /// The host and a member in another app at the same time, and either of them comes back first. (B's line is gone by the time
        /// A says that he goes: B never hears it.)
        [Test]
        public void TheHostAndAMemberAwayTogether([Values] bool room, [Values] bool hostFirst)
        {
            Party p = new Party(room).Full();
            p.Go(p.B);
            p.R.Run(15.0, 0.25);
            p.Go(p.A);
            p.R.Run(0.5, 0.05);
            Assert.That(p.Away(p.C), Is.EqualTo("AB"));
            p.R.Run(50.0, 0.25);
            p.Come(hostFirst ? p.A : p.B);
            p.R.Run(50.0, 0.05);
            Assert.That((p.In(p.C), p.Away(p.C)), Is.EqualTo((true, hostFirst ? "B" : "A")));
            Assert.That(p.Away(hostFirst ? p.A : p.B), Is.EqualTo(hostFirst ? "B" : "A"), "who is back sees that the other is not there");
            p.Come(hostFirst ? p.B : p.A);
            p.R.Run(3.0, 0.05);
            Assert.That((p.Who(), p.Away()), Is.EqualTo(("ABC ABC ABC", "- - -")));
        }

        /// Whoever had no line himself does not know why another one is silent. He may have said meanwhile that he goes, so his place is
        /// kept as if he had: three minutes from then on.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WhoeverIsBackFirst_KeepsThePlaceOfTheOther([Values] bool room, [Values] bool hostFirst)
        {
            Party p = new Party(room).Full();
            MemRelay.Phone back = hostFirst ? p.A : p.B, still = hostFirst ? p.B : p.A;
            p.Go(back);
            p.R.Run(15.0, 0.25);
            p.Go(still);
            p.R.Run(15.0, 0.25);
            p.Come(back);
            p.R.Until(() => back.C.Connected, 0.05, 100);
            p.R.Run(12.0, 0.05);
            Assert.That(p.Away(back), Is.EqualTo("-"), "the other one's next word may still come");
            string shown = "";
            back.C.GroupChanged += () => shown = p.Away(back);
            p.R.Run(1.5, 0.05);
            Assert.That((p.Away(back), shown), Is.EqualTo(hostFirst ? ("B", "B") : ("A", "A")), "and who shows the group hears of it");
            p.R.Run(165.0, 0.25);
            Assert.That(p.Who(back), Is.EqualTo("ABC"), "179 s");
            p.R.Run(3.0, 0.25);
            Assert.That(p.Who(back), Is.EqualTo(hostFirst ? "AC" : "-"), "182 s: he has left");
        }

        /// .. but one who is heard in the lobby is there: he left the group meanwhile, or the group is over. The group's own time then.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WhoLeftMeanwhile_IsNotTakenForAway([Values] bool room, [Values] bool hostFirst)
        {
            Party p = new Party(room).Full();
            MemRelay.Phone back = hostFirst ? p.A : p.B;
            p.Go(back);
            p.R.Run(15.0, 0.25);
            if (hostFirst && room)
                p.B.C.LeaveJoin();
            else if (hostFirst)
                p.B.C.LeaveGroup();
            else if (room)
                p.A.C.CloseRoom();
            else
                p.A.C.LeaveGroup();
            p.R.Run(15.0, 0.25);
            p.Come(back);
            p.R.Until(() => back.C.Connected, 0.05, 100);
            p.R.Run(Cloud.GROUP_SLOW_TIMEOUT_MS / 1000.0 - 1.0, 0.05);
            Assert.That((p.Who(back), p.Away(back)), Is.EqualTo(("ABC", "-")), "34 s");
            p.R.Run(2.0, 0.05);
            Assert.That(p.Who(back), Is.EqualTo(hostFirst ? "AC" : "-"), "36 s");
            if (room && !hostFirst)
                Assert.That(p.B.C.RoomNotice, Is.EqualTo("THE HOST OF ROOM " + p.Code + " LEFT"));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void TheHostRemovesOneWhoIsAway_AndTheOtherWhoIsAwayGetsTheNewKeys([Values] bool room)
        {
            Party p = new Party(room).Full();
            p.Go(p.B);
            p.Go(p.C);
            p.R.Run(60.0, 0.25);
            Assert.That((p.Who(p.A), p.Away(p.A)), Is.EqualTo(("ABC", "BC")));
            p.A.C.KickFromGroup(p.C.Id);
            Assert.That((p.Who(p.A), p.Away(p.A)), Is.EqualTo(("AB", "B")));
            p.R.Run(60.0, 0.25);
            p.Come(p.B);
            p.Come(p.C);
            p.R.Run(13.0, 0.05);
            Assert.That((p.Who(), p.Away()), Is.EqualTo(("AB AB -", "- - -")));
            Assert.That(p.C.C.RoomNotice, Is.EqualTo(room ? "THE HOST REMOVED YOU FROM ROOM " + p.Code : ""));
        }

        // ---------------------------------------------------------------- a PUBLIC room in everyone's list

        /// A PUBLIC room leaves the list with its host (who tapped it there would find nobody) and stands there again as soon as he is back:
        /// the same room, with who sits in it, on the line he had or on a new one. C looks at the list. (The list and A's own card are
        /// one object for a whole app, NetRooms.Hub: here A's phone and C's share it. A's lobby runs it, as long as A's game runs.)
        [TestCase(5.0)]
        [TestCase(40.0)]
        [TestCase(170.0)]
        public void APublicRoomIsOffTheListWhileItsHostIsAway_AndBackAtOnce(double s)
        {
            Party p = new Party(true, 2, true);
            Services.Register<IClock>(p.R.Clock);   // (the list's clock: the app's)
            NetRooms list = NetRooms.Hub();
            void Run(double seconds, double step = 0.05)
            {
                for (int i = (int)Math.Round(seconds / step); i > 0; i--)
                {
                    if (!p.A.Stopped)
                        list.Process(step, p.A.C, p.R.Clock.TicksMs);
                    p.R.Frame(step);
                }
            }
            string Listed()
            {
                GDict card = list.ByCode(p.Code);
                return card.IsEmpty() ? "-" : GStr.Format("%s %d/%d", GV.Str(card["host"]), GV.Int(card["filled"]), GV.Int(card["total"]));
            }

            p.C.C.StartRooms("lobby");
            p.Type(p.B);
            Run(3.0);
            Assert.That((p.In(p.B), Listed()), Is.EqualTo((true, "HOSTA 2/4")));
            for (int i = 0; i < 2; i++)
            {
                p.Go(p.A);
                Run(0.5);
                Assert.That(Listed(), Is.EqualTo("-"), "off the list with him, time " + (i + 1));
                Run(s - 0.5, 0.25);
                Assert.That(Listed(), Is.EqualTo("-"), "and for as long as he is away");
                p.Come(p.A);
                Run(2.0);
                Assert.That(Listed(), Is.EqualTo("HOSTA 2/4"), "back with him");
                Run(8.0);
                Assert.That((p.In(p.B), Listed()), Is.EqualTo((true, "HOSTA 2/4")));
            }
        }

        // ---------------------------------------------------------------- who comes back throws nobody out

        [Test]
        public void AHostWhoComesBackThrowsNobodyOut([Values] bool room, [Values] bool call)
        {
            Party p = new Party(room).Full();
            p.OnlyJustHeard(p.A);
            p.Away(p.A, 31.0, call);
            Assert.That((p.In(p.B), p.In(p.C)), Is.EqualTo((true, true)), "half a minute: B and C are still in it");
            p.R.Run(15.0, 0.05);
            Assert.That(p.Who(), Is.EqualTo("ABC ABC ABC"), "and nobody is missing once he is back");
        }

        [Test]
        public void AMemberWhoComesBackStays([Values] bool room, [Values] bool call)
        {
            Party p = new Party(room).Full();
            p.OnlyJustHeard(p.B);
            p.Away(p.B, 31.0, call);
            p.R.Run(15.0, 0.05);
            Assert.That(p.Who(), Is.EqualTo("ABC ABC ABC"));
            Assert.That(p.B.C.RoomNotice, Is.EqualTo(""), "his page says nothing of a host who left");
        }

        /// Two times in a row, and the second time the player set the phone's clock on, or back, meanwhile: only the time that ran counts.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void TwiceInARow_AndThePhonesClockSetMeanwhile([Values] bool room, [Values(-7200.0, 7200.0)] double wall)
        {
            Party p = new Party(room).Full();
            for (int i = 0; i < 2; i++)
            {
                p.OnlyJustHeard(p.A);
                p.Go(p.A);
                p.R.Run(31.0, 0.25);
                p.A.WallS = i * wall;
                p.Come(p.A);
                p.R.Run(12.0, 0.05);
                Assert.That(p.Who(), Is.EqualTo("ABC ABC ABC"), "time " + (i + 1));
            }
        }

        /// Whose phone goes off while the host is away for a moment goes out as ever: the group's own time after the host is back, not
        /// before.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WhoIsGoneForGood_GoesOutTheGroupsTimeAfterTheHostIsBack([Values] bool room)
        {
            Party p = new Party(room).Full();
            p.OnlyJustHeard(p.A);
            p.Go(p.A);
            p.C.Stopped = true;                 // (C's phone: no word, no line)
            p.R.Cut(p.C);
            p.R.Run(9.0, 0.25);
            p.Come(p.A);
            p.R.Run(Cloud.GROUP_SLOW_TIMEOUT_MS / 1000.0 - 1.0, 0.05);
            Assert.That(p.Who(p.A), Is.EqualTo("ABC"), "34 s after he is back C still has his place");
            p.R.Run(2.0, 0.05);
            Assert.That((p.Who(p.A), p.Who(p.B)), Is.EqualTo(("AB", "AB")), "36 s after it C is out, on every phone");
        }
    }
}
