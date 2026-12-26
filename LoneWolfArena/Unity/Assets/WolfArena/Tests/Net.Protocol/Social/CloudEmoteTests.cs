// An emote on its way to the others (Net.Protocol/Cloud/Cloud.Emotes.cs): a number on the line the match's talk room and a
// group have anyway. First what an app without emotes does with that number (nothing: these two tests also pass on the app as
// it was before them), then the emotes themselves: who sees them, how often, which numbers count.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("NotOnThePhone")]
    public class CloudEmoteTests
    {
        const string TalkRoom = "0f1e2d3c4b5a69788796a5b4c3d2e1f0";

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            var link = new TestSocialLink();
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
        }

        static byte[] Bytes(int seed)
        {
            var b = new byte[32];
            for (int i = 0; i < b.Length; i++)
                b[i] = (byte)(seed * 31 + i);
            return b;
        }

        /// Three phones in one match's talk room (A and B a team, C against them) or, `group`, A and B in one team in the lobby.
        sealed class Party
        {
            internal readonly MemRelay R = new MemRelay { Opens = true, SilentS = 10.0 };
            internal readonly MemRelay.Phone A, B, C;
            internal readonly List<string> Talk = new List<string>();
            internal readonly List<string> Seen = new List<string>();     // "<on>:<who>:<emote>", a team's in the lobby "<on>:<who>:team <emote>"

            internal Party(bool group)
            {
                A = R.Add("A", 1, "ALPHA");
                B = R.Add("B", 2, "BRAVO");
                C = R.Add("C", 3, "CHARLIE");
                R.Online();
                foreach (MemRelay.Phone p in R.Phones)
                {
                    p.C.ChatFrom += (text, from, team) => Talk.Add(p.Name + ":" + Name(from) + ":" + text);
                    p.C.StickerFrom += (id, from) => Talk.Add(p.Name + ":" + Name(from) + ":sticker " + id);
                    p.C.MarkerFrom += (from, at) => Talk.Add(p.Name + ":" + Name(from) + ":mark");
                    p.C.EmoteFrom += (e, from) => Seen.Add(p.Name + ":" + Name(from) + ":" + e);
                    p.C.GroupEmoteFrom += (e, from) => Seen.Add(p.Name + ":" + Name(from) + ":team " + e);
                }
                if (group)
                {
                    string code = A.C.GroupCode();
                    A.C.SetCodeJoin(true);
                    R.Run(0.5);
                    Assert.That(B.C.JoinGroupCode(code), Is.EqualTo(""));
                    R.Until(() => B.C.GroupMembers().Count == 2 && !GV.Truthy(B.C.Grp.Get("joining")), 0.016, 900);
                    return;
                }
                foreach (MemRelay.Phone p in R.Phones)
                    p.C.EnterMatchTalk(TalkRoom, Bytes(7), Bytes(9), 2, Seats(p));
                R.Until(() => A.C.TeamLineMates().Takers == 1 && B.C.TeamLineMates().Takers == 1 && B.C.MatchTalkIdOf(1) == C.Id
                    && C.C.MatchTalkIdOf(0) == A.Id && A.C.MatchTalkIdOf(1) == C.Id && C.C.MatchTalkIdOf(2) == B.Id, 0.016, 900);
            }

            internal string Name(string id) => id == A.Id ? "A" : id == B.Id ? "B" : id == C.Id ? "C" : "?";

            List<object> Seats(MemRelay.Phone me)
            {
                var seats = new List<object>();
                for (long s = 0; s < 3; s++)
                    seats.Add(new GDict
                    {
                        { "slot", s }, { "id", (s == 0 ? A : s == 1 ? C : B) == me ? me.Id : "" }, { "name", "P" + s }, { "bundle", "default" },
                        { "team", s % 2 }, { "left", false },
                    });
                return seats;
            }
        }

        [Test]
        public void AnAppWithoutThemTakesNoNoticeInAMatch()
        {
            var m = new Party(false);
            int errors = m.B.Log.Lines.Count;
            foreach (object i in new object[] { 0L, 5L, 99L, -1L, 1.5, "7", null, new List<object> { 1L } })
            {
                m.A.C.RoomSend(new GDict { ["k"] = "em", ["i"] = i });
                m.R.Run(0.4);
            }
            Assert.That(m.Talk, Is.Empty, "no line, no sticker, no mark");
            Assert.That(m.B.Log.Lines.Count, Is.EqualTo(errors), "nothing to complain of");
            Assert.That(m.B.C.InSession && m.C.C.InSession, Is.True, "still in the room");
            Assert.That(m.A.C.SendQuick(1, true), Is.EqualTo(""));
            m.R.Run(0.4);
            Assert.That(m.Talk.Count == 1 && m.Talk[0].StartsWith("B:A:"), Is.True, "and what he says next is heard");
        }

        [Test]
        public void AnAppWithoutThemTakesNoNoticeInAGroup()
        {
            var m = new Party(true);
            NetChat.ResetForTest();
            int errors = m.A.Log.Lines.Count;
            string gid = GV.Str(m.A.C.Grp.Get("gid", ""));
            foreach (object i in new object[] { 0L, 5L, 99L, -1L, 1.5, "7", null, new List<object> { 1L } })
            {
                m.B.C.GroupSend(new GDict { ["k"] = "gem", ["i"] = i });
                m.R.Run(0.4);
            }
            Assert.That(NetChat.GroupMessages(gid), Is.Empty);
            Assert.That(m.A.Log.Lines.Count, Is.EqualTo(errors));
            Assert.That(m.A.C.GroupMembers().Count == 2 && m.B.C.GroupMembers().Count == 2, Is.True, "still a team");
            Assert.That(m.B.C.SendGroupChat("hello"), Is.EqualTo(""));
            m.R.Run(0.4);
            Assert.That(NetChat.GroupMessages(gid), Is.Not.Empty, "and what he says next is heard");
        }

        // ------------------------------------------------------------------ the emotes

        [Test]
        public void EverybodyInTheMatchSeesIt()
        {
            var m = new Party(false);
            Assert.That(m.A.C.SendEmote(Emotes.Dhol), Is.EqualTo(""));
            m.R.Run(0.4);
            Assert.That(m.Seen, Is.EquivalentTo(new[] { "B:A:5", "C:A:5" }), "the other team too, though talk to it is off");
            Assert.That(m.Talk, Is.Empty);
            Assert.That(m.A.C.SendEmote(Emotes.Wave), Is.EqualTo("WAIT"), "one in 1.5 s");
            m.R.Run(1.2);
            Assert.That(m.A.C.SendEmote(Emotes.None), Is.EqualTo(""), "he stops");
            m.R.Run(0.4);
            Assert.That(m.Seen, Is.EquivalentTo(new[] { "B:A:5", "C:A:5", "B:A:-1", "C:A:-1" }));
            Assert.That(m.A.C.SendEmote(Emotes.Count), Is.EqualTo("EMPTY"));
            Assert.That(m.A.C.SendEmote(-2), Is.EqualTo("EMPTY"));
            Assert.That(m.A.C.SendGroupEmote(0), Is.EqualTo("NO GROUP"));
            m.A.C.LeaveMatchTalk();
            Assert.That(m.A.C.SendEmote(0), Is.EqualTo("OFF"));
        }

        [Test]
        public void OnlyAnEmotesNumberCountsAndOneInAWhile()
        {
            var m = new Party(false);
            foreach (object i in new object[] { (long)Emotes.Count, 99L, -2L, 1.5, double.MaxValue, "3", true, null, new List<object> { 1L }, new GDict() })
            {
                m.A.C.RoomSend(new GDict { ["k"] = "em", ["i"] = i });
                m.R.Run(0.1);
            }
            Assert.That(m.Seen, Is.Empty);
            double from = m.R.Clock.TicksMs;
            for (int n = 0; n < 60; n++)
            {
                m.A.C.RoomSend(new GDict { ["k"] = "em", ["i"] = (long)(n % 8) });
                m.R.Run(0.1);
            }
            int most = 1 + (int)((m.R.Clock.TicksMs - from) / 1500.0 + 0.25);
            int seen = m.Seen.FindAll(x => x.StartsWith("B:")).Count;
            Assert.That(seen, Is.GreaterThan(1).And.LessThanOrEqualTo(most), "a flood is thinned out");
            m.B.Game.Mute(m.A.Id, "ALPHA");
            m.R.Run(3.0);
            m.Seen.Clear();
            Assert.That(m.A.C.SendEmote(Emotes.Clap), Is.EqualTo(""));
            m.R.Run(0.4);
            Assert.That(m.Seen, Is.EqualTo(new[] { "C:A:2" }), "B muted him");
        }

        [Test]
        public void InTheLobbyTheTeamSeesIt()
        {
            var m = new Party(true);
            Assert.That(m.B.C.SendGroupEmote(Emotes.Champion), Is.EqualTo(""));
            Assert.That(m.B.C.SendGroupEmote(Emotes.Champion), Is.EqualTo("WAIT"));
            m.R.Run(0.4);
            Assert.That(m.Seen, Is.EqualTo(new[] { "A:B:team 7" }), "his team, nobody else");
            m.R.Run(1.5);
            Assert.That(m.A.C.SendGroupEmote(Emotes.Wave), Is.EqualTo(""));
            m.R.Run(0.4);
            Assert.That(m.Seen, Is.EqualTo(new[] { "A:B:team 7", "B:A:team 0" }));
            Assert.That(m.A.C.SendGroupEmote(Emotes.Count), Is.EqualTo("EMPTY"));
            Assert.That(m.C.C.SendGroupEmote(0), Is.EqualTo("NO GROUP"));
            Assert.That(m.A.C.SendEmote(0), Is.EqualTo("OFF"), "no match");
        }
    }
}
