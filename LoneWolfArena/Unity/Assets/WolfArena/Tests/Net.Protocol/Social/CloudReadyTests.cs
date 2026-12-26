// Who of a team in the lobby is ready, and the bell (Net.Protocol/Cloud/Cloud.Ready.cs, not in the Godot game): three phones in one
// team, A leads it. A member says it with his beat, the leader's roster carries it to everybody; who says nothing is ready.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("NotOnThePhone")]
    public class CloudReadyTests
    {
        MemRelay r;
        MemRelay.Phone a, b, c;
        readonly List<string> rung = new List<string>();        // "<on>:<who>"

        [SetUp]
        public void AThreesome()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            var link = new TestSocialLink();
            NetRooms.Link = link;
            NetGroup.Link = link;
            NetChat.Link = link;
            NetMatch.Link = link;
            rung.Clear();
            r = new MemRelay { Opens = true, SilentS = 10.0 };
            a = r.Add("A", 1, "ALPHA");
            b = r.Add("B", 2, "BRAVO");
            c = r.Add("C", 3, "CHARLIE");
            r.Online();
            foreach (MemRelay.Phone p in r.Phones)
                p.C.BellRung += from => rung.Add(p.Name + ":" + Name(from));
            Join(b, 2);
            Join(c, 3);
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
        }

        string Name(string id) => id == a.Id ? "A" : id == b.Id ? "B" : id == c.Id ? "C" : "?";

        void Join(MemRelay.Phone p, int n)
        {
            string code = a.C.GroupCode();
            a.C.SetCodeJoin(true);
            r.Run(0.5);
            Assert.That(p.C.JoinGroupCode(code), Is.EqualTo(""));
            r.Until(() => r.Phones.Count(q => q.C.GroupMembers().Count == n) == n && !GV.Truthy(p.C.Grp.Get("joining")), 0.016, 900);
        }

        // who is not ready, as `p` sees his team
        string Not(MemRelay.Phone p) =>
            string.Concat(p.C.GroupMembers().Cast<GDict>().Where(m => m.Get("ready") is bool on && !on).Select(m => Name(GV.Str(m["id"]))).OrderBy(n => n));

        string All() => Not(a) + "/" + Not(b) + "/" + Not(c);

        [Test]
        public void EverybodyComesReadyAndSaysHimselfWhenHeIsNot()
        {
            Assert.That(All(), Is.EqualTo("//"));
            Assert.That(a.C.RosterMsg().Has("nr"), Is.False, "nothing is said while all are ready");
            b.C.SetReady(false);
            Assert.That(Not(b), Is.EqualTo("B"), "his own phone at once");
            r.Run(1.0);
            Assert.That(All(), Is.EqualTo("B/B/B"), "the leader, and the third through him");
            c.C.SetReady(false);
            r.Run(1.0);
            Assert.That(All(), Is.EqualTo("BC/BC/BC"));
            b.C.SetReady(true);
            r.Run(1.0);
            Assert.That(All(), Is.EqualTo("C/C/C"));
            r.Run(20.0);
            Assert.That(All(), Is.EqualTo("C/C/C"), "each beat says it again");
            a.C.SetReady(false);
            r.Run(1.0);
            Assert.That(All(), Is.EqualTo("C/C/C"), "the leader is always ready: he starts");
        }

        [Test]
        public void AnotherPagePausesItAndHisWordStays()
        {
            b.C.PauseReady(true);
            r.Run(1.0);
            Assert.That(All(), Is.EqualTo("B/B/B"));
            Assert.That(b.C.ReadyWord(), Is.True);
            b.C.PauseReady(false);
            r.Run(1.0);
            Assert.That(All(), Is.EqualTo("//"));
            b.C.SetReady(false);
            b.C.PauseReady(true);
            b.C.PauseReady(false);
            r.Run(1.0);
            Assert.That(All(), Is.EqualTo("B/B/B"), "he said no himself");
            // out of the team and in again: ready
            b.C.LeaveGroup();
            r.Until(() => a.C.GroupMembers().Count == 2, 0.016, 900);
            Join(b, 3);
            r.Run(1.0);
            Assert.That(All(), Is.EqualTo("//"));
        }

        [Test]
        public void AnAppThatSaysNothingIsReady()
        {
            b.C.SetReady(false);
            r.Run(1.0);
            Assert.That(Not(a), Is.EqualTo("B"));
            b.C.GroupSend(new GDict { { "k", "gbeat" } });
            r.Run(0.3);
            Assert.That(Not(a), Is.EqualTo(""), "a beat without a word about it");
            foreach (object rd in new object[] { "0", 1L, 2.5, null, new List<object>() })
            {
                b.C.GroupSend(new GDict { { "k", "gbeat" }, { "rd", rd } });
                r.Run(0.1);
                Assert.That(Not(a), Is.EqualTo(""), "only a plain 0 says no");
            }
            // a roster's list with something else in it
            GDict odd = a.C.RosterMsg();
            foreach (object nr in new object[] { "B", 7L, new List<object> { 1L, null, "nobody" } })
            {
                odd["nr"] = nr;
                a.C.GroupSend(odd.Duplicate());
                r.Run(0.1);
                Assert.That(Not(c), Is.EqualTo(""));
            }
        }

        [Test]
        public void TheBellRingsForThoseItIsForOnceInTenSeconds()
        {
            Assert.That(a.C.BellIn(), Is.EqualTo(0.0));
            Assert.That(a.C.RingBell(new[] { b.Id }), Is.EqualTo(""));
            r.Run(0.5);
            Assert.That(rung, Is.EqualTo(new[] { "B:A" }), "nobody else hears it");
            Assert.That(a.C.RingBell(new[] { c.Id }), Is.EqualTo("WAIT"));
            Assert.That(a.C.BellIn(), Is.InRange(8.0, 10.0));
            Assert.That(b.C.RingBell(new[] { a.Id, c.Id }), Is.EqualTo(""), "a member rings too");
            r.Run(0.5);
            Assert.That(rung, Is.EquivalentTo(new[] { "B:A", "A:B", "C:B" }));
            // more often than the button lets it: heard once
            for (int i = 0; i < 5; i++)
                a.C.GroupSend(new GDict { { "k", "gbell" }, { "to", new List<object> { b.Id } } });
            r.Run(0.5);
            Assert.That(rung.Count, Is.EqualTo(3));
            r.Run(10.0);
            rung.Clear();
            Assert.That(a.C.RingBell(new[] { b.Id }), Is.EqualTo(""));
            r.Run(0.5);
            Assert.That(rung, Is.EqualTo(new[] { "B:A" }));
        }

        [Test]
        public void TheBellNeedsATeamAndSomebodyInIt()
        {
            Assert.That(a.C.RingBell(new string[0]), Is.EqualTo("NO GROUP"));
            Assert.That(a.C.RingBell(new[] { a.Id, "somebody else" }), Is.EqualTo("NO GROUP"));
            Assert.That(a.C.RingBell(null), Is.EqualTo("NO GROUP"));
            a.C.LeaveGroup();
            Assert.That(a.C.RingBell(new[] { b.Id }), Is.EqualTo("NO GROUP"));
            Assert.That(a.C.ReadyNow(), Is.True, "alone there is nothing to wait for");
        }
    }
}
