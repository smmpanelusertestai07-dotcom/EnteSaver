// sp-talk lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudMatchTalkTests.cs (NUnit; dotnet and Unity).
// Cloud.MatchTalk.cs, a match's talk room, as three phones play it through a relay in memory (MemRelay, frame by frame on
// one clock; golden TEST KEYS 1 to 3, no account ever uses them): a 2 vs 2 on the match server whose fourth seat's phone
// never comes. Seats: 0 ALPHA (team 0), 1 CHARLIE (team 1), 2 BRAVO (team 0), 3 nobody (team 1). Held: each phone learns
// the others' ids on their seats (the seat claims), the TEAM lines, markers and GROUP voice reach the teammate only,
// talk to everyone stays off while TalkReach.STRANGERS is (owner question Q15), a packet under another member's id is
// dropped (the pair keys' tags, S-07), a seat two ids claim gives neither (and the GROUP key of the team it was on is
// made again), a quiet room is neither ended nor kept busy,
// leaving ends this phone's session only, a seat LEFT is no teammate more, and NetVoice's channel is "match" in it.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules.Net;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    public class CloudMatchTalkTests
    {
        const string TalkRoom = "0f1e2d3c4b5a69788796a5b4c3d2e1f0";
        static readonly string Topic = Cloud.ROOT + "/r/" + TalkRoom;
        static readonly byte[] Aes = Bytes(32, 7);
        static readonly byte[] Mac = Bytes(32, 9);

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static byte[] Bytes(int n, int seed)
        {
            var b = new byte[n];
            for (int i = 0; i < n; i++)
                b[i] = (byte)(seed * 31 + i);
            return b;
        }

        sealed class Match
        {
            internal MemRelay R;
            internal MemRelay.Phone A, B, C;
            internal readonly List<string> Chat = new List<string>();     // "<to>:<from>:<team>:<text>"
            internal readonly List<string> Voice = new List<string>();    // "<to>:<from>:<mate>"
            internal readonly List<string> Ended = new List<string>();

            internal long SlotOf(MemRelay.Phone p) => p == A ? 0 : p == C ? 1 : 2;

            internal void Listen(MemRelay.Phone p)
            {
                p.C.ChatFrom += (text, from, team) => Chat.Add(p.Name + ":" + Name(from) + ":" + (team ? "team" : "all") + ":" + text);
                p.C.VoiceFrom += (frame, from, mate) => Voice.Add(p.Name + ":" + Name(from) + ":" + (mate ? "mate" : "all"));
                p.C.SessionEnded += reason => Ended.Add(p.Name + ":" + reason);
            }

            internal string Name(string id) => id == A.Id ? "A" : id == B.Id ? "B" : id == C.Id ? "C" : "?";

            internal bool AllKnown() =>
                A.C.MatchTalkIdOf(1) == C.Id && A.C.MatchTalkIdOf(2) == B.Id && B.C.MatchTalkIdOf(0) == A.Id
                && B.C.MatchTalkIdOf(1) == C.Id && C.C.MatchTalkIdOf(0) == A.Id && C.C.MatchTalkIdOf(2) == B.Id;

            // the teammates hold each other's GROUP keys: TEAM lines go both ways
            internal bool TeamReady() => A.C.TeamLineMates().Takers == 1 && B.C.TeamLineMates().Takers == 1;
        }

        /// The match's four seats as OnlineTalk gives them: this phone's id on its own seat, "" on the others.
        static List<object> Seats(string me, long mine, bool bravoLeft = false)
        {
            var seats = new List<object>();
            string[] names = { "ALPHA", "CHARLIE", "BRAVO", "DELTA" };
            for (long s = 0; s < 4; s++)
            {
                seats.Add(new GDict
                {
                    { "slot", s }, { "id", s == mine ? me : "" }, { "name", names[s] }, { "bundle", "default" },
                    { "team", s % 2 }, { "left", s == 2 && bravoLeft },
                });
            }
            return seats;
        }

        static Match Enter(bool waitForTeam = true)
        {
            var m = new Match { R = new MemRelay() };
            m.A = m.R.Add("A", 1, "ALPHA");
            m.C = m.R.Add("C", 3, "CHARLIE");
            m.B = m.R.Add("B", 2, "BRAVO");
            m.R.Online();
            foreach (MemRelay.Phone p in m.R.Phones)
            {
                m.Listen(p);
                p.C.EnterMatchTalk(TalkRoom, Aes, Mac, 2, Seats(p.Id, m.SlotOf(p)));
            }
            m.R.Until(m.AllKnown, 0.016, 600);
            if (waitForTeam)
                m.R.Until(m.TeamReady, 0.016, 600);
            return m;
        }

        static byte[] VoiceFrame()
        {
            var samples = new float[NetVoice.FRAME_SAMPLES];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (float)(0.3 * Math.Sin(i * 0.35));
            return NetVoice.Encode(samples);
        }

        [Test]
        public void EachPhoneLearnsTheOthersIdsOnTheirSeats()
        {
            Match m = Enter(false);
            foreach (MemRelay.Phone p in m.R.Phones)
            {
                Assert.That(p.C.InSession && p.C.InMatchTalk() && p.C.SessionMulti, Is.True, p.Name + " is in the talk room");
                Assert.That(p.C.MatchTalkIdOf(3), Is.EqualTo(""), "the seat whose phone never came has no id");
                Assert.That(p.C.MatchTalkIdOf(m.SlotOf(p)), Is.EqualTo(p.Id), "its own seat: its own id");
                Assert.That(p.Filters, Does.Contain(Topic), p.Name + " listens on the talk room");
            }
            Assert.That(m.A.C.VoiceMate(m.B.Id) && m.B.C.VoiceMate(m.A.Id), Is.True, "ALPHA and BRAVO: one team");
            Assert.That(m.A.C.VoiceMate(m.C.Id) || m.C.C.VoiceMate(m.A.Id), Is.False, "CHARLIE: the other team");
            Assert.That(m.A.C.VoiceMates(), Is.EqualTo(1));
            Assert.That(m.C.C.VoiceMates(), Is.EqualTo(0), "CHARLIE's teammate never came");
        }

        [Test]
        public void TeamLinesMarkersAndTeamVoiceReachTheTeammateOnly()
        {
            Match m = Enter();
            Assert.That(m.A.C.SendChat("PUSH LEFT", true), Is.EqualTo(""));
            m.R.Run(0.3);
            Assert.That(m.Chat, Is.EqualTo(new[] { "B:A:team:PUSH LEFT" }), "the TEAM line: BRAVO only");

            m.R.Run(2.1);
            Assert.That(m.B.C.SendQuick(1, true), Is.EqualTo(""));
            m.R.Run(0.3);
            Assert.That(m.Chat.Count, Is.EqualTo(2), "a team quick phrase: ALPHA only");
            Assert.That(m.Chat[1], Does.StartWith("A:B:team:"));

            Assert.That(m.A.C.SendMarker(new GVec3(1f, 0f, 2f)), Is.EqualTo(""));
            m.R.Run(0.3);
            Assert.That(m.B.C.LiveMarkers().Has(m.A.Id), Is.True, "BRAVO sees ALPHA's marker");
            Assert.That(m.C.C.LiveMarkers().Has(m.A.Id), Is.False, "CHARLIE never does");

            m.A.C.SendVoice(VoiceFrame(), true);
            m.R.Run(0.3);
            Assert.That(m.Voice, Is.EqualTo(new[] { "B:A:mate" }), "GROUP voice: the teammate only");
            Assert.That(m.C.C.SendChat("HELLO", true), Is.EqualTo("NO TEAM"), "CHARLIE has no teammate in the room");
        }

        [Test]
        public void TalkWithStrangersIsOffUntilTheOwnerAnswers()
        {
            bool strangers = TalkReach.STRANGERS;
            Assert.That(strangers, Is.False, "Q15: talk with strangers stays off");
            Match m = Enter();
            Assert.That(m.A.C.TalkToAll(), Is.False);
            Assert.That(m.A.C.SendChat("HI ALL"), Is.EqualTo("OFF"), "ALL chat");
            Assert.That(m.A.C.SendQuick(1), Is.EqualTo("OFF"), "a quick phrase to all");
            Assert.That(m.A.C.SendSticker(0), Is.EqualTo("OFF"), "a sticker");
            m.A.C.SendVoice(VoiceFrame());          // (the mic on ALL: to the teammates only)
            m.R.Run(0.3);
            Assert.That(m.Voice, Is.EqualTo(new[] { "B:A:mate" }), "voice on ALL reaches the teammate, never CHARLIE");

            // CHARLIE's own build sends to everyone anyway: nobody takes it
            m.C.C.RoomSend(new GDict { ["k"] = "chat", ["x"] = "GG EZ" });
            m.R.Run(2.1);
            m.C.C.RoomSend(new GDict { ["k"] = "chat", ["x"] = "SEE THIS", ["stk"] = 1L });
            m.R.Run(2.1);
            m.C.C.RoomSend(new GDict { ["k"] = "vo", ["au"] = GStr.Base64(VoiceFrame()) });
            m.R.Run(0.3);
            Assert.That(m.Chat, Is.Empty, "no ALL line, no sticker from a stranger");
            Assert.That(m.Voice.Count, Is.EqualTo(1), "no voice to everyone from a stranger");
        }

        [Test]
        public void APacketUnderAnotherMembersIdIsDropped()
        {
            Match m = Enter();
            m.R.Until(() => ((GDict)m.B.C.Mk()["kin"]).Has(m.A.Id), 0.016, 600);     // (BRAVO holds ALPHA's pair key)
            long trueSeq = GV.Int(((GDict)m.B.C.Multi["seq"])[m.A.Id]);
            const long huge = 9000000000000000L;
            // CHARLIE holds the room's keys: it seals a packet under ALPHA's id, with a counter that would silence ALPHA
            byte[] forged = m.C.C.Seal(new GDict { ["k"] = "tc", ["s"] = "AAAA" }, m.A.Id, huge, Aes, Mac);
            m.C.C.Publish(Topic, forged);
            m.R.Run(0.3);
            long seq = GV.Int(((GDict)m.B.C.Multi["seq"])[m.A.Id]);
            Assert.That(seq, Is.LessThan(huge), "the forged counter did not count");
            Assert.That(seq, Is.GreaterThanOrEqualTo(trueSeq));
            Assert.That(m.A.C.SendChat("STILL HERE", true), Is.EqualTo(""));
            m.R.Run(0.3);
            Assert.That(m.Chat, Does.Contain("B:A:team:STILL HERE"), "ALPHA is still heard");
        }

        [Test]
        public void ASeatTwoIdsClaimGivesNeither()
        {
            Match m = Enter(false);
            Cloud.KeyTextsStrict = false;            // (two quick keys of 1024 bits for the claimers)
            CryptoKey x = GCrypto.GenerateRsa(1024);
            CryptoKey y = GCrypto.GenerateRsa(1024);
            Claim(m, x, 3, 8000000000000L);
            m.R.Run(0.3);
            string idX = GStr.Left(GStr.Sha256Text(x.SaveToString(true)), 32);
            Assert.That(m.A.C.MatchTalkIdOf(3), Is.EqualTo(idX), "a signed claim of a free seat counts");
            Assert.That(m.C.C.VoiceMate(idX), Is.True, "on CHARLIE's team");
            m.R.Until(() => m.C.C.Vk.Get("raw") is byte[], 0.016, 120);
            var keyBefore = (byte[])m.C.C.Vk["raw"];
            Claim(m, y, 3, 8000000000001L);
            m.R.Run(0.3);
            Assert.That(m.A.C.MatchTalkIdOf(3), Is.EqualTo(""), "two ids for one seat: neither");
            Assert.That(m.C.C.VoiceMate(idX), Is.False);
            Assert.That(GCrypto.ConstantTimeCompare(keyBefore, m.C.C.Vk["raw"] as byte[]), Is.False,
                "CHARLIE's GROUP key is made again: the one that lost the seat cannot open what comes next");
            Claim(m, x, 3, 8000000000002L);
            m.R.Run(0.3);
            Assert.That(m.A.C.MatchTalkIdOf(3), Is.EqualTo(""), "and it stays so");
            Claim(m, y, 1, 8000000000003L);
            m.R.Run(0.3);
            Assert.That(m.A.C.MatchTalkIdOf(1), Is.EqualTo(""), "a liar costs a seat its id, never gives it the liar's");
            Assert.That(m.A.C.MatchTalkIdOf(2), Is.EqualTo(m.B.Id));
        }

        // a seat claim of `key`'s id for seat `slot`, sealed with the room's keys (anyone in the match could send it)
        static void Claim(Match m, CryptoKey key, long slot, long n)
        {
            string pem = key.SaveToString(true);
            string id = GStr.Left(GStr.Sha256Text(pem), 32);
            var d = new GDict
            {
                ["k"] = MatchTalkRoom.SEAT, ["s"] = slot, ["pk"] = pem, ["has"] = new List<object>(),
                ["sg"] = Cloud.SignWith(key, MatchTalkRoom.SeatText(TalkRoom, id, n, slot)),
            };
            m.C.C.Publish(Topic, m.C.C.Seal(d, id, n, Aes, Mac));
        }

        [Test]
        public void AQuietRoomIsNeitherEndedNorKeptBusy()
        {
            Match m = Enter();
            Assert.That(m.A.C.Seq, Is.GreaterThan(1700000000000L), "the counter starts at the wall clock (a restart counts on)");
            m.R.Run(31.0);
            int said = 0;
            foreach (MemRelay.Phone p in m.R.Phones)
                said += p.Said.FindAll(s => s.topic == Topic).Count;
            m.R.Run(40.0);
            int after = 0;
            foreach (MemRelay.Phone p in m.R.Phones)
                after += p.Said.FindAll(s => s.topic == Topic).Count;
            Assert.That(after, Is.EqualTo(said), "nothing more in a quiet room after its first 30 s (no claims, keys, keep-alives)");
            foreach (MemRelay.Phone p in m.R.Phones)
                Assert.That(p.C.InSession && p.C.InMatchTalk(), Is.True, p.Name + " is still in the room");
            Assert.That(m.Ended, Is.Empty, "silence ends nothing: who left is the match server's ROSTER");
        }

        [Test]
        public void LeavingEndsThisPhonesSessionOnly()
        {
            Match m = Enter();
            m.A.C.LeaveMatchTalk();
            Assert.That(m.A.C.InSession || m.A.C.SessionMulti || m.A.C.InMatchTalk(), Is.False);
            Assert.That(m.A.C.Room, Is.EqualTo(""));
            Assert.That(m.A.C.MatchTalkIdOf(2), Is.EqualTo(""));
            Assert.That(m.Ended, Is.EqualTo(new[] { "A:left" }));
            m.R.Run(5.0);
            Assert.That(m.B.C.InSession && m.C.C.InSession, Is.True, "ALPHA's bye ends nobody else's room");
            Assert.That(m.A.Filters, Does.Not.Contain(Topic));
            Assert.That(m.A.C.SendChat("BYE", true), Is.EqualTo("OFF"));
        }

        [Test]
        public void ASeatLeftForGoodIsNoTeammateMore()
        {
            Match m = Enter();
            m.A.C.MatchTalkRoster(Seats(m.A.Id, 0, bravoLeft: true));
            Assert.That(m.A.C.VoiceMates(), Is.EqualTo(0));
            Assert.That(m.A.C.SendChat("ANYONE?", true), Is.EqualTo("NO TEAM"));
            Assert.That(m.A.C.MatchTalkIdOf(2), Is.EqualTo(m.B.Id), "its id stays known (the results' REPORT, ADD FRIEND)");
        }

        [Test]
        public void TheVoiceChannelIsMatchInTheRoom()
        {
            Match m = Enter();
            var voice = new NetVoice(m.A.Game, null, m.R.Clock, m.A.Log, null, () => m.A.C);
            Assert.That(voice.Channel(), Is.EqualTo("match"));
            Assert.That(voice.SessionCloud(), Is.SameAs(m.A.C));
            Assert.That(voice.Mates(), Is.EqualTo(1), "BRAVO");
            m.A.C.LeaveMatchTalk();
            Assert.That(voice.Channel(), Is.Not.EqualTo("match"));
            Assert.That(voice.SessionCloud(), Is.Null);
        }
    }
}
