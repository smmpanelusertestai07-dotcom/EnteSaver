// rematch lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudMatchRematchTests.cs (NUnit; dotnet and Unity).
// Cloud.MatchTalk.Rematch.cs: REMATCH asked in the talk room of a 1 vs 1 on the match server, between two phones on a relay
// in memory (MemRelay, frame by frame on one clock; golden TEST KEYS, no account ever uses them): ALPHA on seat 0, BRAVO on
// seat 1. Held: the ask reaches the other player's phone in Godot's own form once the match is over there, an ask before
// that comes again, what the other takes is told, a "bye" counts at the match's end only (one that came before is kept,
// one taken back by a new seat claim is not), an ask is answered so that a player who is there is never taken for gone, a
// silent one is gone after Godot's grace (this phone's own link down too), a LEFT on the match server's ROSTER neither
// hides an ask nor leaves the asker waiting, and nobody but a player of the match is heard: not a third phone with the
// room's keys, not one that speaks under the other player's id, not a blocked player, not a packet played again.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudMatchRematchTests
    {
        const string TalkRoom = "5a1e2d3c4b5a69788796a5b4c3d2e1f7";
        static readonly string Topic = Cloud.ROOT + "/r/" + TalkRoom;
        static readonly byte[] Aes = Bytes(32, 11);
        static readonly byte[] Mac = Bytes(32, 13);

        MemRelay r;
        MemRelay.Phone a, b;
        readonly List<string> asked = new List<string>();     // "<hears>:<asks>:<takes>"
        readonly List<string> left = new List<string>();      // "<hears>:<left>"

        [SetUp]
        public void TwoPhonesInTheirMatchsTalk()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            RematchRelay.ResetForTests();
            asked.Clear();
            left.Clear();
            r = new MemRelay();
            a = r.Add("A", 1, "ALPHA");
            b = r.Add("B", 2, "BRAVO");
            r.Online();
            RematchRelay.Asked += (c, id, takes) => asked.Add(NameOf(c) + ":" + NameOf(id) + ":" + (takes ? "takes" : "not"));
            RematchRelay.Left += (c, id) => left.Add(NameOf(c) + ":" + NameOf(id));
            foreach (MemRelay.Phone p in r.Phones)
                p.C.EnterMatchTalk(TalkRoom, Aes, Mac, 1, Seats(p));
            r.Until(() => a.C.MatchTalkIdOf(1) == b.Id && b.C.MatchTalkIdOf(0) == a.Id, 0.016, 600);
            r.Until(() => Keyed(a, b) && Keyed(b, a), 0.016, 600);
        }

        [TearDown]
        public void Forget()
        {
            RematchRelay.ResetForTests();
            Services.Reset();
            CarryOver.ResetForTests();
        }

        static byte[] Bytes(int n, int seed)
        {
            var x = new byte[n];
            for (int i = 0; i < n; i++)
                x[i] = (byte)(seed * 31 + i);
            return x;
        }

        string NameOf(Cloud c) => c == a.C ? "A" : c == b.C ? "B" : "?";

        string NameOf(string id) => id == a.Id ? "A" : id == b.Id ? "B" : "?";

        // the pair key of `of` is on `p`: what it sends is proven there
        static bool Keyed(MemRelay.Phone p, MemRelay.Phone of) => ((GDict)p.C.Mk()["kin"]).Has(of.Id);

        List<object> Seats(MemRelay.Phone p, bool alphaLeft = false, bool bravoLeft = false) => new List<object>
        {
            new GDict { { "slot", 0L }, { "id", p == a ? p.Id : "" }, { "name", "ALPHA" }, { "bundle", "default" }, { "team", 0L }, { "left", alphaLeft } },
            new GDict { { "slot", 1L }, { "id", p == b ? p.Id : "" }, { "name", "BRAVO" }, { "bundle", "default" }, { "team", 1L }, { "left", bravoLeft } },
        };

        void Over(params MemRelay.Phone[] phones)
        {
            foreach (MemRelay.Phone p in phones)
                p.C.TalkMatchOver();
        }

        // frames of the relay with the results' own tick (OnlineRematch's) on each phone that runs
        void Run(double seconds, double dt = 0.05)
        {
            int n = (int)Math.Ceiling(seconds / dt);
            for (int i = 0; i < n; i++)
                Step(dt);
        }

        void Step(double dt)
        {
            r.Frame(dt);
            foreach (MemRelay.Phone p in r.Phones)
                if (!p.Stopped)
                    p.C.TickTalkRematch();
        }

        double RunUntil(Func<bool> done, double most, double dt = 0.05)
        {
            for (double t = 0; t <= most; t += dt)
            {
                Step(dt);
                if (done())
                    return t;
            }
            Assert.Fail("not within " + most + " s");
            return -1;
        }

        // what `p` said in the room, opened with its keys: "<kind>" or "ev:<event>"
        List<string> Said(MemRelay.Phone p, int from = 0)
        {
            var said = new List<string>();
            List<(string topic, byte[] payload, bool retain)> all = p.Said.FindAll(s => s.topic == Topic);
            for (int i = from; i < all.Count; i++)
            {
                GDict d = p.C.Unseal(all[i].payload, Aes, Mac);
                string k = GV.Str(d.Get("k", ""));
                said.Add(k == "ev" ? "ev:" + GV.Str(d.Get("e", "")) : k);
            }
            return said;
        }

        int SaidCount(MemRelay.Phone p) => p.Said.FindAll(s => s.topic == Topic).Count;

        [Test]
        public void AnAskReachesTheOtherPlayerInGodotsOwnForm()
        {
            Assert.That(a.C.TalkAskRematch(b.Id, true), Is.False, "not before the match is over (arena.gd: phase END)");
            Over(a, b);
            int before = SaidCount(a);
            Assert.That(a.C.TalkAskRematch(b.Id, true), Is.True);
            Assert.That(a.C.TalkRematchAsked(), Is.True);
            RunUntil(() => asked.Count > 0, 1.0);
            Assert.That(asked, Is.EqualTo(new[] { "B:A:takes" }));
            List<(string topic, byte[] payload, bool retain)> sent = a.Said.FindAll(s => s.topic == Topic).GetRange(before, 1);
            Assert.That(sent[0].retain, Is.False);
            Assert.That(GStr.FromUtf8(sent[0].payload), Does.Not.Contain("\"rm\""), "sealed in the match's talk");
            GDict d = a.C.Unseal(sent[0].payload, Aes, Mac);
            Assert.That(d.Get("k"), Is.EqualTo("ev"), "cloud.gd send_event's packet");
            Assert.That(d.Get("e"), Is.EqualTo("rm"), "arena.gd ask_rematch's event");
            Assert.That(((List<object>)d.Get("d")).Count, Is.EqualTo(1));
            Assert.That(((List<object>)d.Get("d"))[0], Is.EqualTo(true), "[whether this player takes a challenge]");
            Assert.That(left, Is.Empty);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WhetherTheAskerTakesAChallengeIsTold()
        {
            Over(a, b);
            Assert.That(b.C.TalkAskRematch(a.Id, false), Is.True);
            RunUntil(() => asked.Count > 0, 1.0);
            Assert.That(asked[0], Is.EqualTo("A:B:not"));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AnAskBeforeTheOtherPhonesResultComesAgain()
        {
            Over(a);
            Assert.That(a.C.TalkAskRematch(b.Id, true), Is.True);
            Run(1.0);
            Assert.That(asked, Is.Empty, "BRAVO's match is not over yet: nothing counts there");
            Over(b);
            double t = RunUntil(() => asked.Count > 0, 2.5);
            Assert.That(asked[0], Is.EqualTo("B:A:takes"));
            Assert.That(t, Is.LessThan(2.1), "asked again every AGAIN_MS");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void BothAtTheSameMomentEachHearsTheOther()
        {
            Over(a, b);
            a.C.TalkAskRematch(b.Id, true);
            b.C.TalkAskRematch(a.Id, true);
            RunUntil(() => asked.Contains("B:A:takes") && asked.Contains("A:B:takes"), 1.0);
            Assert.That(left, Is.Empty);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AByeCountsOnceTheMatchIsOver()
        {
            Over(a);
            b.C.LeaveMatchTalk();
            RunUntil(() => left.Count > 0, 1.0);
            Assert.That(left, Is.EqualTo(new[] { "A:B" }));
            Assert.That(a.C.InSession && a.C.InMatchTalk(), Is.True, "what this phone does then is the match's to say");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AByeBeforeThisPhonesResultIsKeptUntilThen()
        {
            b.C.LeaveMatchTalk();
            Run(1.0);
            Assert.That(left, Is.Empty, "the match still runs here: who LEFT is the match server's ROSTER");
            Assert.That(a.C.InSession, Is.True);
            Over(a);
            Assert.That(left, Is.EqualTo(new[] { "A:B" }));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void APlayerBackInTheRoomSinceItsByeHasNotLeft()
        {
            b.C.LeaveMatchTalk();
            Run(1.0);
            b.C.EnterMatchTalk(TalkRoom, Aes, Mac, 1, Seats(b));      // (the app started again: the match rejoined)
            Run(3.0);
            Over(a, b);
            Run(0.5);
            Assert.That(left, Is.Empty);
            a.C.TalkAskRematch(b.Id, true);
            RunUntil(() => asked.Contains("B:A:takes"), 3.0);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ThePlayerAskedIsThereAsLongAsItsPhoneAnswers()
        {
            Run(31.0, 0.1);                           // (past the room's first 30 s: no claims, no pair keys due any more)
            Over(a, b);
            a.C.TalkAskRematch(b.Id, true);
            int before = SaidCount(b);
            Run(Cloud.AWAY_GRACE_MS / 1000.0 + 40.0, 0.1);
            Assert.That(left, Is.Empty, "BRAVO reads its results: ALPHA waits as long as BRAVO's phone is there");
            Assert.That(a.C.TalkRematchAsked(), Is.True);
            List<string> answers = Said(b, before);
            Assert.That(answers, Is.All.EqualTo("ka"), "Godot's keep-alive, nothing else");
            Assert.That(answers.Count, Is.InRange(50, 70), "one an ask (every 2 s)");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ASilentPlayerIsGoneAfterGodotsGrace()
        {
            Over(a, b);
            Run(200.0, 0.1);
            Assert.That(left, Is.Empty, "a quiet room ends nothing while nobody asks");
            b.Stopped = true;                         // (the app closed, or in the background)
            a.C.TalkAskRematch(b.Id, true);
            Run(Cloud.AWAY_GRACE_MS / 1000.0 - 2.0, 0.1);
            Assert.That(left, Is.Empty);
            double t = RunUntil(() => left.Count > 0, 4.0);
            Assert.That(left, Is.EqualTo(new[] { "A:B" }));
            Assert.That(t, Is.InRange(1.5, 2.6), "cloud.gd AWAY_GRACE_MS from the ask");
            Assert.That(a.C.TalkRematchAsked(), Is.False, "asked no more");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ThisPhonesOwnLinkGoneEndsTheWaitToo()
        {
            Over(a, b);
            a.C.TalkAskRematch(b.Id, true);
            Run(1.0);
            r.Cut(a);
            for (int i = 0; i < 1000; i++)            // (no way back: each new socket is refused at once)
            {
                Step(0.1);
                if (a.Ws.State != WsState.Closed)
                    r.Cut(a);
                if (left.Count > 0)
                    break;
            }
            Assert.That(left, Is.EqualTo(new[] { "A:B" }), "nobody waits for ever without a link");
        }

        [Test]
        public void AnAskAndAByeStillCountWhenTheServersRosterSaidLeftFirst()
        {
            Over(a, b);
            a.C.TalkAskRematch(b.Id, true);
            Run(0.5);
            asked.Clear();
            // BRAVO takes the rematch and leaves both rooms at once: the match server's ROSTER is here first
            a.C.MatchTalkRoster(Seats(a, false, true));
            Assert.That(((GDict)a.C.Multi["left"]).Has(b.Id), Is.True);
            b.C.TalkAskRematch(a.Id, true);
            b.C.LeaveMatchTalk();
            RunUntil(() => left.Count > 0, 1.0);
            Assert.That(asked, Is.EqualTo(new[] { "A:B:takes" }), "the ask counts, before the bye");
            Assert.That(left, Is.EqualTo(new[] { "A:B" }));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ALeftPlayerWithoutAByeIsGoneSoon()
        {
            Over(a, b);
            a.C.TalkAskRematch(b.Id, true);
            Run(0.5);
            b.Stopped = true;                         // (its relay link is gone: no "bye")
            a.C.MatchTalkRoster(Seats(a, false, true));
            Run(Cloud.BYE_WAIT_MS / 1000.0 - 0.3);
            Assert.That(left, Is.Empty, "its bye may be on the way");
            RunUntil(() => left.Count > 0, 1.0);
            Assert.That(left, Is.EqualTo(new[] { "A:B" }));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ALeftPlayersTalkStaysOut()
        {
            Over(a, b);
            a.C.MatchTalkRoster(Seats(a, false, true));
            long seq = GV.Int(((GDict)a.C.Multi["seq"])[b.Id]);
            b.C.RoomSend(new GDict { ["k"] = "tc", ["s"] = "AAAA" });
            Run(0.3);
            Assert.That(GV.Int(((GDict)a.C.Multi["seq"])[b.Id]), Is.EqualTo(seq), "only its rematch words are heard");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void NobodyButAPlayerOfTheMatchIsHeard()
        {
            MemRelay.Phone x = r.Add("X", 3, "XRAY");
            x.C.StartLobby();
            x.Ws.State = WsState.Open;
            r.Until(() => x.C.Connected, 0.016, 60);
            Over(a, b);
            GDict Ask() => new GDict { ["k"] = "ev", ["e"] = "rm", ["d"] = new List<object> { true } };
            GDict Bye() => new GDict { ["k"] = "ev", ["e"] = "bye", ["d"] = new List<object>() };
            // a third phone that holds the room's keys, under its own id
            x.C.Publish(Topic, x.C.Seal(Ask(), x.Id, 5L, Aes, Mac));
            x.C.Publish(Topic, x.C.Seal(Bye(), x.Id, 6L, Aes, Mac));
            Run(0.5);
            Assert.That(asked, Is.Empty, "no seat of this match is X's");
            Assert.That(left, Is.Empty);
            // under BRAVO's id, with a counter ahead of BRAVO's
            x.C.Publish(Topic, x.C.Seal(Ask(), b.Id, 9000000000000000L, Aes, Mac));
            x.C.Publish(Topic, x.C.Seal(Bye(), b.Id, 9000000000000001L, Aes, Mac));
            Run(0.5);
            Assert.That(asked, Is.Empty, "it does not carry BRAVO's tag");
            Assert.That(left, Is.Empty);
            // sealed with other keys
            x.C.Publish(Topic, x.C.Seal(Ask(), b.Id, 9000000000000002L, Bytes(32, 1), Bytes(32, 2)));
            Run(0.5);
            Assert.That(asked, Is.Empty);
            // BRAVO's own ask counts, and the same packet again does not
            int from = b.Said.Count;
            b.C.TalkAskRematch(a.Id, true);
            RunUntil(() => asked.Count > 0, 1.0);
            Assert.That(asked, Is.EqualTo(new[] { "A:B:takes" }));
            byte[] played = b.Said.Find(s => s.topic == Topic && b.Said.IndexOf(s) >= from).payload;
            x.C.Publish(Topic, played);
            Run(0.5);
            Assert.That(asked.Count, Is.EqualTo(1), "a packet counts once");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ABlockedPlayerIsNotHeard()
        {
            Over(a, b);
            a.Game.Block(b.Id, "BRAVO");
            b.C.TalkAskRematch(a.Id, true);
            Run(5.0);
            Assert.That(asked, Is.Empty);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AnEventThatIsNotTheRematchsDoesNothing()
        {
            Over(a, b);
            foreach (GDict d in new[]
            {
                new GDict { ["k"] = "ev", ["e"] = "hit", ["d"] = new List<object> { 1L } },
                new GDict { ["k"] = "ev", ["e"] = 5L, ["d"] = new List<object>() },
                new GDict { ["k"] = "ev", ["e"] = "rm", ["d"] = "x" },
                new GDict { ["k"] = "ev", ["e"] = "rm", ["d"] = new List<object> { new GDict() } },
                new GDict { ["k"] = "ev", ["e"] = "rm", ["d"] = new List<object> { true, true } },
            })
            {
                b.C.RoomSend(d);
                Run(0.2);
            }
            Assert.That(asked, Is.Empty);
            Assert.That(left, Is.Empty);
            // an older Godot build's ask says nothing about challenges: it takes them (arena.gd _on_net_event)
            b.C.RoomSend(new GDict { ["k"] = "ev", ["e"] = "rm", ["d"] = new List<object>() });
            Run(0.3);
            Assert.That(asked, Is.EqualTo(new[] { "A:B:takes" }));
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void TheResultsFrameMakesNothing()
        {
            Over(a, b);
            a.C.TalkAskRematch(b.Id, true);
            Run(0.5);
            long sum = 0;
            void Frame()
            {
                sum += a.C.TalkIsOver() ? 1 : 0;
                sum += a.C.TalkRematchAsked() ? 1 : 0;
                a.C.TickTalkRematch();
            }
            for (int i = 0; i < 50; i++)
                Frame();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                Frame();
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L), "1000 frames that wait (" + sum + ")");
        }
    }
}
