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

            internal Party(bool room, long size = 2)
            {
                Room = room;
                A = R.Add("A", 1, "HOSTA");
                B = R.Add("B", 2, "JOINB");
                C = R.Add("C", 3, "THIRDC");
                R.Online();
                if (room)
                    Code = A.C.OpenRoom(Pin, new GDict(), "", size);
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
