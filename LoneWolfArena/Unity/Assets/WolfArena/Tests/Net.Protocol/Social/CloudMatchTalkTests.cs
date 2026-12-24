// sp-talk lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudMatchTalkTests.cs (NUnit; dotnet and Unity).
// Cloud.MatchTalk.cs, a match's talk room, as three phones play it through a relay in memory (MemRelay, frame by frame on
// one clock; golden TEST KEYS 1 to 3, no account ever uses them): a 2 vs 2 on the match server whose fourth seat's phone
// never comes. Seats: 0 ALPHA (team 0), 1 CHARLIE (team 1), 2 BRAVO (team 0), 3 nobody (team 1). Held: each phone learns
// the others' ids on their seats (the seat claims), the TEAM lines, markers and GROUP voice reach the teammate only (the
// first TEAM line too, sent before the pair keys came), talk to everyone stays off while TalkReach.STRANGERS is (owner
// question Q15), a packet under another member's id is dropped (the pair keys' tags, S-07), a seat two ids claim gives
// neither (and the GROUP key of the team it was on is made again), a quiet room is neither ended nor kept busy, what the
// match HUD reads every frame makes nothing, leaving ends this phone's session only, a seat LEFT is no teammate more (in
// a SQUAD of three: a teammate the match server put out cannot open the team's talk any more), the match room topic's
// two handlers ignore each other's messages, and NetVoice's channel is "match" in it. The order things arrive in (review
// round 1): seats that come a frame after the entry, and a SQUAD's late joiner whose teammate's GROUP key comes before
// that teammate's claim. Talk to everyone while strangers' talk is off: with no stranger playing it reaches every player,
// sealed under each sender's ALL key; one stranger (or one seat nobody is known on) keeps it off, and a 1 vs 1 always.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules.Net;
using WolfArena.Save;

// (the online match's tests play the talk room's phones on MemRelay: Tests/Game.Online/OnlineTeamViewTests.cs)
[assembly: InternalsVisibleTo("WolfArena.Game.Online.Tests")]

namespace WolfArena.Net.Protocol.Tests.Social
{
    /// For the online match's tests (WolfArena.Game.Online.Tests, which does not reference WolfArena.Save): the carry-over
    /// cleared, and a MemRelay phone's game state as the app's (Services: game.gd is_player_id for the results' ids).
    internal static class TalkPhones
    {
        internal static void Fresh() => CarryOver.ResetForTests();

        internal static void UseGameOf(MemRelay.Phone p) => Services.Register(p.Game);
    }

    [Category("Golden")]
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

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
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

        /// cloud.gd send_chat's answers to a TEAM line, asked in its order (OFF, EMPTY, WAIT, NO TEAM, OLD TEAM, ""), in the
        /// room a match on the match server talks in.
        [Test]
        public void ATeamLineGetsSendChatsAnswers()
        {
            Match m = Enter();
            Cloud a = m.A.C, c = m.C.C;
            var bravo = (GDict)a.Vkeys[m.B.Id];
            bravo["v2"] = false;                                // (a build before 1.10: it takes no TEAM lines)
            Assert.That(a.TeamLineMates().Takers, Is.EqualTo(0L));
            Assert.That(a.SendChat("hold here", true), Is.EqualTo("OLD TEAM"));
            bravo["v2"] = true;
            Assert.That(a.SendChat("   ", true), Is.EqualTo("EMPTY"));
            Assert.That(a.SendChat("hold here", true), Is.EqualTo(""), "nothing went before it: no wait");
            Assert.That(a.SendChat("now", true), Is.EqualTo("WAIT"));
            Assert.That(a.SendChat("   ", true), Is.EqualTo("EMPTY"), "an empty line is told so first");
            m.R.Run(NetChat.RATE_S - 0.2);
            Assert.That(a.SendChat("now", true), Is.EqualTo("WAIT"));
            m.A.Game.Settings["chat"] = false;
            Assert.That(a.SendChat("now", true), Is.EqualTo("OFF"), "CHAT off in SETTINGS");
            m.A.Game.Settings["chat"] = true;
            m.R.Run(0.3);
            Assert.That(a.SendChat("now", true), Is.EqualTo(""));
            Assert.That(c.SendChat("anyone", true), Is.EqualTo("NO TEAM"), "CHARLIE's teammate never came");
            m.R.Run(0.3);
            Assert.That(m.Chat, Is.EqualTo(new[] { "B:A:team:HOLD HERE", "B:A:team:NOW" }), "BRAVO alone reads the two that went");
            a.LeaveMatchTalk();
            Assert.That(a.SendChat("gone", true), Is.EqualTo("OFF"), "out of the match");
        }

        /// (hud_net.gd send) The line this phone's own feed shows as YOU (NetChat.Clean) is the one the teammate reads: emoji
        /// left out, at most MATCH_MAX characters, no space left where the cut falls on one.
        [Test]
        public void ATeamLineWithEmojiOrTooLongIsReadAsItsSenderSeesIt()
        {
            Match m = Enter();
            Assert.That(m.A.C.SendChat("\U0001F43A \U0001F525", true), Is.EqualTo("EMPTY"), "nothing but emoji");
            string whole = new string('W', (int)NetChat.MATCH_MAX), less = whole.Substring(1);
            string[] typed = { "rush \U0001F525\U0001F525 b!", whole, whole + "ait", less + " \U0001F525 and more" };
            string[] read = { "RUSH B!", whole, whole, less };
            for (int i = 0; i < typed.Length; i++)
            {
                Assert.That(m.A.C.SendChat(typed[i], true), Is.EqualTo(""), typed[i]);
                Assert.That(NetChat.Clean(typed[i], NetChat.MATCH_MAX), Is.EqualTo(read[i]), "the sender's own feed");
                m.R.Run(NetChat.RATE_S + 0.1);
                Assert.That(m.Chat.Count, Is.EqualTo(i + 1), "BRAVO alone reads it");
                Assert.That(m.Chat[i], Is.EqualTo("B:A:team:" + read[i]));
            }
        }

        [Test]
        public void TeamLinesMarkersAndTeamVoiceReachTheTeammateOnly()
        {
            Match m = Enter();
            // the first TEAM line goes before ALPHA's pair key reached BRAVO: it waits there for the key, then counts
            Assert.That(((GDict)m.B.C.Mk()["kin"]).Has(m.A.Id), Is.False, "(sent before ALPHA's next \"mk\")");
            Assert.That(m.A.C.SendChat("PUSH LEFT", true), Is.EqualTo(""));
            m.R.Until(() => m.Chat.Count > 0, 0.016, 120);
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

        /// BRAVO mutes ALPHA on his own phone (`v`: its voice): ALPHA's typed and quick lines and his marks stay away from him, the
        /// mark that stood there already too; ALPHA reads BRAVO as before; and the mute is lifted whenever he likes.
        [Test]
        public void AMutedTeammatesLinesAndMarksStayAway()
        {
            Match m = Enter();
            var marks = new List<KeyValuePair<string, GVec3>>();
            NetVoice.Hub = new NetVoice(m.B.Game, null, m.R.Clock, m.B.Log, null, () => m.B.C);
            try
            {
                Assert.That(m.A.C.SendChat("READY", true), Is.EqualTo(""));
                m.R.Until(() => m.Chat.Count > 0, 0.016, 120);      // (ALPHA's key has reached BRAVO: a mark does not wait for it)
                Assert.That(m.Chat, Is.EqualTo(new[] { "B:A:team:READY" }));
                m.Chat.Clear();
                Assert.That(m.A.C.SendMarker(new GVec3(1f, 0f, 2f)), Is.EqualTo(""));
                m.R.Run(0.3);
                m.B.C.LiveMarkers(marks);
                Assert.That(marks.Count, Is.EqualTo(1), "BRAVO sees ALPHA's mark");
                NetVoice.SetMuted(m.A.Id, true);
                m.B.C.LiveMarkers(marks);
                Assert.That(marks, Is.Empty, "muted: the mark goes at once");
                Assert.That(((GDict)((List<object>)m.B.Game.Profile["muted"])[0])["name"], Is.EqualTo("ALPHA"), "kept with the name on his seat");

                m.R.Run(2.1);
                Assert.That(m.A.C.SendMarker(new GVec3(3f, 0f, 4f)), Is.EqualTo(""));
                Assert.That(m.A.C.SendChat("PUSH LEFT", true), Is.EqualTo(""));
                m.R.Run(2.1);
                Assert.That(m.A.C.SendQuick(1, true), Is.EqualTo(""));
                m.R.Run(0.3);
                Assert.That(m.Chat, Is.Empty, "neither his typed nor his quick lines");
                Assert.That(m.B.C.Markers.Has(m.A.Id), Is.False, "nor his marks");
                Assert.That(m.B.C.SendChat("HOLD", true), Is.EqualTo(""));
                m.R.Run(0.3);
                Assert.That(m.Chat, Is.EqualTo(new[] { "A:B:team:HOLD" }), "ALPHA is not told, and reads BRAVO as before");

                NetVoice.SetMuted(m.A.Id, false);
                m.R.Run(2.1);
                Assert.That(m.A.C.SendMarker(new GVec3(5f, 0f, 6f)), Is.EqualTo(""));
                Assert.That(m.A.C.SendChat("NOW", true), Is.EqualTo(""));
                m.R.Run(0.3);
                Assert.That(m.Chat, Is.EqualTo(new[] { "A:B:team:HOLD", "B:A:team:NOW" }), "UNMUTE");
                Assert.That(m.B.C.LiveMarkers().Get(m.A.Id), Is.EqualTo(new GVec3(5f, 0f, 6f)));
            }
            finally
            {
                NetVoice.ResetForTests();
            }
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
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

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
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

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ASeatTwoIdsClaimGivesNeither()
        {
            Match m = Enter(false);
            CryptoKey x = TestKeys.Get(0);           // (two more players' keys: 2048 bits, as verify_signed takes)
            CryptoKey y = TestKeys.Get(1);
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

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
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

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void WhatTheMatchHudReadsEveryFrameMakesNothing()
        {
            Match m = Enter();
            m.R.Run(31.0);                            // (past the first 30 s: no claims or pair keys due any more)
            Cloud a = m.A.C;
            var markers = new List<KeyValuePair<string, GVec3>>();
            long sum = 0;
            void Frame()
            {
                long now = m.R.Clock.TicksMs;
                a.TickMatchTalk(now);
                a.CheckMembers(now);
                sum += a.InMatchTalk() ? 1 : 0;
                for (long s = 0; s < 4; s++)
                    sum += a.MatchTalkIdOf(s).Length;
                sum += a.VoiceMate(m.B.Id) ? 1 : 0;
                sum += a.VoiceMates();
                sum += a.TalkToAll() ? 1 : 0;
                (long mates, long takers) = a.TeamLineMates();
                sum += mates + takers;
                a.LiveMarkers(now, markers);
                sum += markers.Count;
            }
            for (int i = 0; i < 50; i++)
                Frame();                              // (warm: the first calls' own costs)
            Assert.That(a.TeamLineMates(), Is.EqualTo((1L, 1L)), "BRAVO takes TEAM lines");
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                Frame();
            long made = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(made, Is.EqualTo(0L), "1000 frames of the HUD's reads (" + sum + ")");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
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

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ASeatLeftForGoodIsNoTeammateMore()
        {
            Match m = Enter();
            m.A.C.MatchTalkRoster(Seats(m.A.Id, 0, bravoLeft: true));
            Assert.That(m.A.C.VoiceMates(), Is.EqualTo(0));
            Assert.That(m.A.C.SendChat("ANYONE?", true), Is.EqualTo("NO TEAM"));
            Assert.That(m.A.C.MatchTalkIdOf(2), Is.EqualTo(m.B.Id), "its id stays known (the results' REPORT, ADD FRIEND)");
        }

        /// A SQUAD of three on one side (seats 0 to 2, team 0; seat 3 the other side's), this phone's id on its own seat;
        /// `charlieLeft`: CHARLIE's seat (1) LEFT for good, as the match server's ROSTER says it after a KICK.
        static List<object> SquadSeats(string me, long mine, bool charlieLeft = false)
        {
            var seats = new List<object>();
            string[] names = { "ALPHA", "CHARLIE", "BRAVO", "DELTA" };
            for (long s = 0; s < 4; s++)
            {
                seats.Add(new GDict
                {
                    { "slot", s }, { "id", s == mine ? me : "" }, { "name", names[s] }, { "bundle", "default" },
                    { "team", s < 3 ? 0L : 1L }, { "left", s == 1 && charlieLeft },
                });
            }
            return seats;
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ATeammatePutOutCannotOpenTheTeamsTalkAnyMore()
        {
            var m = new Match { R = new MemRelay() };
            m.A = m.R.Add("A", 1, "ALPHA");
            m.C = m.R.Add("C", 3, "CHARLIE");
            m.B = m.R.Add("B", 2, "BRAVO");
            m.R.Online();
            foreach (MemRelay.Phone p in m.R.Phones)
            {
                m.Listen(p);
                p.C.EnterMatchTalk(TalkRoom, Aes, Mac, 3, SquadSeats(p.Id, m.SlotOf(p)));
            }
            m.R.Until(m.AllKnown, 0.016, 600);
            m.R.Until(() => m.A.C.TeamLineMates() == (2L, 2L) && m.B.C.TeamLineMates() == (2L, 2L)
                && m.C.C.TeamLineMates() == (2L, 2L), 0.016, 600);
            Assert.That(m.C.C.SendChat("GO B SITE", true), Is.EqualTo(""));
            m.R.Until(() => m.Chat.Count == 2, 0.016, 200);
            Assert.That(m.Chat, Is.EquivalentTo(new[] { "A:C:team:GO B SITE", "B:C:team:GO B SITE" }), "one team of three");
            var keyBefore = (byte[])m.A.C.Vk["raw"];

            // the match server KICKs CHARLIE (a cheat): its seat is LEFT on the next ROSTER; its phone stays in the room
            m.A.C.MatchTalkRoster(SquadSeats(m.A.Id, 0, charlieLeft: true));
            m.B.C.MatchTalkRoster(SquadSeats(m.B.Id, 2, charlieLeft: true));
            Assert.That(GCrypto.ConstantTimeCompare(keyBefore, m.A.C.Vk["raw"] as byte[]), Is.False, "ALPHA's GROUP key: made again");
            Assert.That(m.A.C.VoiceMates(), Is.EqualTo(1L), "BRAVO only");
            m.R.Until(() => m.A.C.TeamLineMates() == (1L, 1L) && m.B.C.TeamLineMates() == (1L, 1L), 0.016, 200);
            m.Chat.Clear();
            m.R.Run(2.1);
            Assert.That(m.A.C.SendChat("NEW PLAN", true), Is.EqualTo(""));
            m.A.C.SendVoice(VoiceFrame(), true);
            m.R.Run(1.0);
            Assert.That(m.Chat, Is.EqualTo(new[] { "B:A:team:NEW PLAN" }), "CHARLIE cannot open the TEAM line");
            Assert.That(m.Voice.FindAll(v => v.StartsWith("C:", StringComparison.Ordinal)), Is.Empty, "nor the team's voice");
            Assert.That(m.Voice, Does.Contain("B:A:mate"));
            Assert.That(m.A.C.MatchTalkIdOf(1), Is.EqualTo(m.C.Id), "its id stays known (REPORT)");
            m.C.C.SendChat("STILL HERE", true);
            m.R.Run(1.0);
            Assert.That(m.Chat.Count, Is.EqualTo(1), "nor is CHARLIE heard");
        }

        // ---------------------------------------------------------------- the order things arrive in (review round 1)

        static Match Phones()
        {
            var m = new Match { R = new MemRelay() };
            m.A = m.R.Add("A", 1, "ALPHA");
            m.C = m.R.Add("C", 3, "CHARLIE");
            m.B = m.R.Add("B", 2, "BRAVO");
            m.R.Online();
            foreach (MemRelay.Phone p in m.R.Phones)
                m.Listen(p);
            return m;
        }

        /// R2-1: the match server sends WELCOME and ROSTER as two messages, and a phone can read them in two frames. ALPHA
        /// enters with no seat (and its pair keys made meanwhile), its seats a frame later: it says nothing before them, and
        /// once they came its tags' layout is the match's four seats and the TEAM lines go both ways.
        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void SeatsThatComeAfterTheEntryStillTalkBothWays()
        {
            Match m = Phones();
            m.A.C.EnterMatchTalk(TalkRoom, Aes, Mac, 2, new List<object>());
            m.A.C.Mk();                               // (any read of the pair keys makes them: here before the seats)
            m.R.Run(0.5);
            Assert.That(m.A.SaidOn(Topic), Is.Empty, "no seat of its own known: no claim, no pair keys");
            Assert.That(GV.Truthy(m.A.C.Multi["claim_dirty"]), Is.True, "its claim stays due");
            m.A.C.MatchTalkRoster(Seats(m.A.Id, 0));
            Assert.That(((List<object>)m.A.C.Mk()["order"]).Count, Is.EqualTo(4), "the tags' layout: the match's four seats");
            m.C.C.EnterMatchTalk(TalkRoom, Aes, Mac, 2, Seats(m.C.Id, 1));
            m.B.C.EnterMatchTalk(TalkRoom, Aes, Mac, 2, Seats(m.B.Id, 2));
            m.R.Until(m.AllKnown, 0.016, 600);
            m.R.Until(m.TeamReady, 0.016, 600);
            m.R.Until(() => ((GDict)m.B.C.Mk()["kin"]).Has(m.A.Id) && ((GDict)m.A.C.Mk()["kin"]).Has(m.B.Id), 0.016, 600);
            Assert.That(m.B.C.SendChat("PUSH LEFT", true), Is.EqualTo(""));
            m.R.Run(2.1);
            Assert.That(m.A.C.SendChat("ROGER", true), Is.EqualTo(""));
            m.R.Run(1.0);
            Assert.That(m.Chat, Is.EquivalentTo(new[] { "A:B:team:PUSH LEFT", "B:A:team:ROGER" }), "both ways, tagged and taken");
            m.A.C.MatchTalkRoster(new List<object>());
            Assert.That(m.A.C.MatchTalkIdOf(2), Is.EqualTo(m.B.Id), "a seat list with no seat (no ROSTER says that) changes nothing");
        }

        /// R2-2: a SQUAD's late joiner. ALPHA and CHARLIE (seats 0 and 1) sit in the room long before BRAVO (seat 2), all three
        /// on one team; BRAVO enters `sinceMs` after CHARLIE's last claim, so CHARLIE's claim answer waits (CLAIM_ANSWER_MS)
        /// while its GROUP key goes at once and can reach BRAVO before CHARLIE's claim (dropped there: nobody's packet counts
        /// before its claim). BRAVO still gets both teammates' GROUP keys: it says "vp" as it learns each one.
        [TestCase(60)]
        [TestCase(150, Category = "NotOnThePhone")]   // (repeats: the app's other tests run its code)
        [TestCase(250, Category = "NotOnThePhone")]
        [TestCase(350, Category = "NotOnThePhone")]
        [TestCase(600, Category = "NotOnThePhone")]
        public void ALateJoinerGetsEveryTeammatesGroupKey(int sinceMs)
        {
            Match m = Phones();
            m.A.C.EnterMatchTalk(TalkRoom, Aes, Mac, 3, SquadSeats(m.A.Id, 0));
            m.R.Run(20.0);
            m.C.C.EnterMatchTalk(TalkRoom, Aes, Mac, 3, SquadSeats(m.C.Id, 1));
            m.R.Run(19.0);
            for (int frames = 0; ; frames++)
            {
                long since = m.R.Clock.TicksMs - GV.Int(m.C.C.Multi["claim_t"]);
                if (since >= sinceMs && since < sinceMs + 16)
                    break;
                Assert.That(frames, Is.LessThan(400), "CHARLIE's claims' phase");
                m.R.Frame();
            }
            m.B.C.EnterMatchTalk(TalkRoom, Aes, Mac, 3, SquadSeats(m.B.Id, 2));
            m.R.Until(m.AllKnown, 0.016, 900);
            m.R.Until(() => m.B.C.TeamLineMates() == (2L, 2L) && m.A.C.TeamLineMates() == (2L, 2L)
                && m.C.C.TeamLineMates() == (2L, 2L), 0.016, 600);
            Assert.That(m.B.C.Vkeys.Has(m.A.Id) && m.B.C.Vkeys.Has(m.C.Id), Is.True, "BRAVO holds both teammates' GROUP keys");
            m.R.Run(2.1);
            Assert.That(m.C.C.SendChat("ROTATE B", true), Is.EqualTo(""));
            m.R.Run(1.0);
            Assert.That(m.Chat, Is.EquivalentTo(new[] { "A:C:team:ROTATE B", "B:C:team:ROTATE B" }), "CHARLIE's TEAM line: both");
            m.C.C.SendVoice(VoiceFrame(), true);
            m.R.Run(0.3);
            Assert.That(m.Voice, Is.EquivalentTo(new[] { "A:C:mate", "B:C:mate" }), "and its team voice");
        }

        // ---------------------------------------------------------------- talk to everyone with no stranger (Cloud.MatchTalk.All.cs)

        /// A custom room's 2 vs 1 (a team's size 2): ALPHA and BRAVO (seats 0 and 2) on team 0, CHARLIE (seat 1) on team 1.
        static List<object> TwoVsOne(string me, long mine)
        {
            var seats = new List<object>();
            string[] names = { "ALPHA", "CHARLIE", "BRAVO" };
            for (long s = 0; s < 3; s++)
            {
                seats.Add(new GDict
                {
                    { "slot", s }, { "id", s == mine ? me : "" }, { "name", names[s] }, { "bundle", "default" },
                    { "team", s == 1 ? 1L : 0L }, { "left", false },
                });
            }
            return seats;
        }

        /// `p`'s lobby group as its own phone sees it: `members`, the first one leading.
        static void InGroup(MemRelay.Phone p, params MemRelay.Phone[] members)
        {
            var list = new List<object>();
            foreach (MemRelay.Phone q in members)
                list.Add(new GDict { ["id"] = q.Id, ["name"] = q.Name });
            p.C.Group = new GDict { ["members"] = list, ["leader"] = members[0].Id };
        }

        // the kinds `p` sent in the talk room, opened with the room's keys
        static List<string> KindsSaid(MemRelay.Phone p, MemRelay.Phone reader)
        {
            var kinds = new List<string>();
            foreach ((string topic, byte[] payload, bool _) in p.Said)
            {
                if (topic == Topic)
                    kinds.Add(GV.Str(reader.C.Unseal(payload, Aes, Mac).Get("k", "")));
            }
            return kinds;
        }

        [Test]
        public void WithNoStrangerTalkToEveryoneReachesEveryPlayerSealed()
        {
            Match m = Phones();
            foreach (MemRelay.Phone p in m.R.Phones)
                InGroup(p, m.A, m.C, m.B);           // (one group: CHARLIE, on the other team, is a group mate)
            var stickers = new List<string>();
            m.C.C.StickerFrom += (id, from) => stickers.Add("C:" + m.Name(from) + ":" + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (MemRelay.Phone p in m.R.Phones)
                p.C.EnterMatchTalk(TalkRoom, Aes, Mac, 2, TwoVsOne(p.Id, m.SlotOf(p)));
            m.R.Until(m.AllKnown, 0.016, 600);
            m.R.Until(() => m.R.Phones.TrueForAll(p => p.C.TalkToAll() && p.C.Akeys.Count == 2), 0.016, 600);
            m.R.Run(0.5);
            Assert.That(m.A.C.SendChat("GG ALL"), Is.EqualTo(""));
            m.R.Run(0.5);
            Assert.That(m.Chat, Is.EquivalentTo(new[] { "B:A:all:GG ALL", "C:A:all:GG ALL" }),
                "everyone: the teammate and the group mate on the other team");
            m.R.Run(2.1);
            Assert.That(m.A.C.SendQuick(1), Is.EqualTo(""));
            m.R.Run(0.5);
            Assert.That(m.Chat.Count, Is.EqualTo(4), "a quick phrase to everyone");
            Assert.That(m.B.C.SendSticker(0), Is.EqualTo(""));
            m.R.Run(0.5);
            Assert.That(stickers, Is.EqualTo(new[] { "C:B:0" }), "a sticker");
            m.A.C.SendVoice(VoiceFrame());
            m.R.Run(0.3);
            Assert.That(m.Voice, Is.EquivalentTo(new[] { "B:A:mate", "C:A:all" }), "voice on ALL");
            List<string> kinds = KindsSaid(m.A, m.B);
            Assert.That(kinds, Does.Contain("ac").And.Contain("ao").And.Contain("ak"));
            Assert.That(kinds, Does.Not.Contain("chat").And.Not.Contain("vo"), "nothing to everyone under the room's keys alone");

            m.R.Run(31.0);                            // (the HUD's frame: nothing made)
            Cloud a = m.A.C;
            long sum = 0;
            for (int i = 0; i < 50; i++)
                sum += a.TalkToAll() && a.NoStrangerInTalk() ? 1 : 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                a.TickMatchTalk(m.R.Clock.TicksMs + i * 16L);
                sum += a.TalkToAll() && a.NoStrangerInTalk() ? 1 : 0;
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L), "1000 frames (" + sum + ")");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AStrangerInTheMatchKeepsTalkToEveryoneOff()
        {
            Match m = Phones();
            InGroup(m.A, m.A, m.B);
            InGroup(m.B, m.A, m.B);
            InGroup(m.C, m.A, m.C, m.B);             // (CHARLIE's phone counts everyone a group mate; to ALPHA and BRAVO it is a stranger)
            foreach (MemRelay.Phone p in m.R.Phones)
                p.C.EnterMatchTalk(TalkRoom, Aes, Mac, 2, TwoVsOne(p.Id, m.SlotOf(p)));
            m.R.Until(m.AllKnown, 0.016, 600);
            m.R.Until(m.TeamReady, 0.016, 600);
            m.R.Until(() => m.C.C.TalkToAll() && m.C.C.Ak.Get("given") is GDict given && given.Count == 2, 0.016, 600);
            m.R.Run(1.0);
            Assert.That(m.A.C.TalkToAll() || m.B.C.TalkToAll(), Is.False, "CHARLIE is a stranger to ALPHA and BRAVO");
            Assert.That(m.A.C.SendChat("HI ALL"), Is.EqualTo("OFF"));
            Assert.That(m.A.C.SendQuick(1), Is.EqualTo("OFF"));
            Assert.That(m.A.C.SendSticker(0), Is.EqualTo("OFF"));
            Assert.That(m.C.C.Akeys.Count, Is.EqualTo(0), "no ALL key goes to a stranger");
            Assert.That(m.A.C.Akeys.Has(m.C.Id) || m.B.C.Akeys.Has(m.C.Id), Is.False, "nor is a stranger's taken");
            Assert.That(m.C.C.SendChat("GG EZ"), Is.EqualTo(""), "(CHARLIE's own phone sends it)");
            m.C.C.SendVoice(VoiceFrame());
            m.R.Run(1.0);
            Assert.That(m.Chat, Is.Empty, "nobody takes a stranger's talk to everyone");
            Assert.That(m.Voice, Is.Empty);
            m.R.Run(2.1);
            Assert.That(m.A.C.SendChat("PUSH", true), Is.EqualTo(""), "TEAM lines go on");
            m.R.Run(0.5);
            Assert.That(m.Chat, Is.EqualTo(new[] { "B:A:team:PUSH" }));

            // one seat with no id (its phone never came) is a stranger's too, whoever the others are
            Match n = Enter();
            foreach (MemRelay.Phone p in n.R.Phones)
                InGroup(p, n.A, n.C, n.B);
            n.R.Run(1.0);
            Assert.That(n.A.C.TalkToAll() || n.B.C.TalkToAll() || n.C.C.TalkToAll(), Is.False, "seat 3: nobody known");
            Assert.That(n.A.C.SendChat("HI ALL"), Is.EqualTo("OFF"));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AOneVsOneKeepsTalkToEveryoneOffWithAGroupMate()
        {
            Match m = Phones();
            InGroup(m.A, m.A, m.C);
            InGroup(m.C, m.A, m.C);
            var duel = new List<object>[2];
            for (int i = 0; i < 2; i++)
            {
                MemRelay.Phone p = i == 0 ? m.A : m.C;
                duel[i] = new List<object>
                {
                    new GDict { { "slot", 0L }, { "id", i == 0 ? p.Id : "" }, { "name", "ALPHA" }, { "team", 0L }, { "left", false } },
                    new GDict { { "slot", 1L }, { "id", i == 1 ? p.Id : "" }, { "name", "CHARLIE" }, { "team", 1L }, { "left", false } },
                };
            }
            m.A.C.EnterMatchTalk(TalkRoom, Aes, Mac, 1, duel[0]);
            m.C.C.EnterMatchTalk(TalkRoom, Aes, Mac, 1, duel[1]);
            m.R.Until(() => m.A.C.MatchTalkIdOf(1) == m.C.Id && m.C.C.MatchTalkIdOf(0) == m.A.Id, 0.016, 600);
            m.R.Run(1.0);
            Assert.That(m.A.C.TalkToAll() || m.C.C.TalkToAll(), Is.False, "a 1 vs 1's opponent is a stranger, a group mate too");
            Assert.That(m.A.C.SendChat("GL HF"), Is.EqualTo("OFF"));
            Assert.That(m.C.C.SendSticker(0), Is.EqualTo("OFF"));
            Assert.That(m.A.C.Akeys.Count + m.C.C.Akeys.Count, Is.EqualTo(0), "no ALL key at all");
        }

        // ---------------------------------------------------------------- the match room topic's two handlers

        // The match room topic (ROOT/r/<room>) has two handlers on the online Cloud (Cloud.Mqtt.cs): sp-start's
        // OnMatchRoomCode (an accepted challenge's code, out of a session) and this lane's OnRoom (a match's talk room,
        // only while InMatchTalk). Each one ignores the other's messages.

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void InATalkRoomNoMatchCodeOrByeReachesTheLobby()
        {
            var heard = new List<string>();
            var gone = new List<string>();
            Action<Cloud, string, string, string> onHeard = (c, kind, code, from) => heard.Add(kind + ":" + code);
            Action<Cloud, string, string> onLeft = (c, room, name) => gone.Add(room);
            CodeRelay.ResetForTests();
            CodeRelay.CodeHeard += onHeard;
            CodeRelay.ChallengeLeft += onLeft;
            try
            {
                Match m = Enter();
                // CHARLIE, a member of the room, sends what an accepted challenge's room carries: a code, then "bye"
                m.C.C.RoomSend(new GDict { ["k"] = CodeRelay.ROOM_KIND, ["code"] = "123456" });
                m.R.Run(0.3);
                m.C.C.RoomSend(new GDict { ["k"] = "ev", ["e"] = "bye", ["d"] = new List<object>() });
                m.R.Run(0.3);
                Assert.That(heard, Is.Empty, "no lobby hears a code in a talk room");
                Assert.That(gone, Is.Empty, "a bye in a talk room tells no lobby OPPONENT LEFT");
                foreach (MemRelay.Phone p in m.R.Phones)
                {
                    Assert.That(p.C.InSession && p.C.InMatchTalk(), Is.True, p.Name + " stays in the talk room");
                    Assert.That(p.C.Room, Is.EqualTo(TalkRoom));
                }
                Assert.That(m.A.C.SendChat("STILL TALKING", true), Is.EqualTo(""));
                m.R.Run(0.3);
                Assert.That(m.Chat, Is.EqualTo(new[] { "B:A:team:STILL TALKING" }), "the talk goes on");
            }
            finally
            {
                CodeRelay.ResetForTests();
            }
        }

        [Test]
        public void InAChallengesRoomTheTalkTakesNothingAndTheCodeStillComes()
        {
            var heard = new List<string>();
            ChallengePhones.Fresh();
            try
            {
                CodeRelay.CodeHeard += (c, kind, code, from) => heard.Add((c.MyId) + ":" + kind + ":" + code);
                (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = ChallengePhones.TwoPhones();
                var chat = new List<string>();
                b.C.ChatFrom += (text, from, team) => chat.Add(text);
                ChallengePhones.Challenge(r, a, b);
                r.Run(2.0);
                b.C.Answer(true);
                r.Until(() => b.C.AcceptMs > 0 && a.C.Room != "" && a.C.Room == b.C.Room, 0.016, 200);
                string room = b.C.Room;
                // the challenger sends talk room kinds in the challenge's room: a seat claim, a TEAM line, an ALL line
                a.C.Publish(Cloud.ROOT + "/r/" + room, a.C.RoomPacket(new GDict
                {
                    ["k"] = MatchTalkRoom.SEAT, ["s"] = 0L, ["pk"] = a.C.PkPem, ["has"] = new List<object>(), ["sg"] = "x",
                }));
                a.C.Publish(Cloud.ROOT + "/r/" + room, a.C.RoomPacket(new GDict { ["k"] = "tc", ["s"] = "AAAA" }));
                a.C.Publish(Cloud.ROOT + "/r/" + room, a.C.RoomPacket(new GDict { ["k"] = "chat", ["x"] = "HELLO" }));
                r.Run(0.3);
                Assert.That(b.C.InMatchTalk() || b.C.SessionMulti || b.C.InSession, Is.False, "no talk room, no session");
                Assert.That(b.C.Multi.IsEmpty(), Is.True, "the talk room's handler took nothing");
                Assert.That(chat, Is.Empty);
                Assert.That(b.C.AcceptMs, Is.GreaterThan(0L), "B still waits for its code");
                // the challenger's code: the code handler takes it as before
                a.C.HoldChallenge();
                Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.True);
                r.Until(() => heard.Count > 0, 0.016, 100);
                Assert.That(heard, Is.EqualTo(new[] { b.Id + ":challenge:123456" }));
            }
            finally
            {
                ChallengePhones.Forget();
            }
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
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
