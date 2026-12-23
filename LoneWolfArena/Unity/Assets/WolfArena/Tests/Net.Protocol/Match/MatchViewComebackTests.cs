// Tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchViewComebackTests.cs. A PHONE THAT COMES BACK is told in the first
// snapshot after its WELCOME what still lasts of the round (design/MATCH_SERVER.txt RECONNECT): every wall that stands, and the
// round's DOWNs and REVIVEDs from a little before its line went. What it had already is told once and counted once, what it
// missed is told; only that snapshot is read so, and a new round, a restarted room and a new match begin with everyone up.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core.Rules;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    public class MatchViewComebackTests
    {
        static MatchWelcome Welcome(uint tick) => new MatchWelcome {
            Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)MatchMode.Squad,
            Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 8, Tick = tick,
            Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100, Gun = MatchProtocol.None,
        };

        static MatchEvent Knocked(int victim, int by) => Down(victim, by, DownFlags.Knocked);

        static MatchEvent Out(int victim, int by) => Down(victim, by, DownFlags.Out);

        static MatchEvent Down(int victim, int by, byte flags) => new MatchEvent {
            Kind = (byte)MatchEventKind.Down, Victim = (byte)victim, By = (byte)by, Weapon = 1, Flags = flags };

        static MatchEvent Revived(int slot, int by) => new MatchEvent { Kind = (byte)MatchEventKind.Revived, Slot = (byte)slot, By = (byte)by };

        static MatchSnapshot Snap(uint tick, params MatchEvent[] events)
        {
            var s = new MatchSnapshot();
            s.Clear();
            s.Tick = tick;
            s.Phase = (byte)MatchPhase.Fight;
            s.Me.Hp = 2000;
            s.Me.Flags = MeFlags.Alive | MeFlags.OnFloor;
            s.EventCount = events.Length;
            for (int i = 0; i < events.Length; i++) s.Events[i] = events[i];
            return s;
        }

        static MatchRoomMessage Round(MatchPhase phase, int round)
        {
            var m = new MatchRoomMessage();
            m.Clear();
            m.Type = RoomMsg.Round;
            m.Round.Phase = (byte)phase;
            m.Round.Round = (byte)round;
            m.Round.Teams = 2;
            m.Round.LastWinner = m.Round.Picker = MatchProtocol.None;
            return m;
        }

        // two against two in the fight of round 1; the feed as it is told
        static MatchView Fighting(List<string> feed)
        {
            var v = new MatchView();
            v.Down += (in MatchDown e) => feed.Add(e.By + (e.Out ? " out " : " knocked ") + e.Victim);
            v.Revived += (in MatchRevived e) => feed.Add(e.By + " revived " + e.Slot);
            v.OnWelcome(Welcome(0), 0);
            var m = new MatchRoomMessage();
            m.Clear();
            m.Type = RoomMsg.Roster;
            for (int slot = 0; slot < 4; slot++)
                m.Roster.Players[m.Roster.Count++] = new MatchRosterPlayer { Slot = (byte)slot, Team = (byte)(slot & 1), Name = "P", Outfit = "default" };
            v.OnMessage(m, 0);
            v.OnMessage(Round(MatchPhase.Fight, 1), 0);
            return v;
        }

        // everything that waits for the drawing told
        static void Drawn(MatchView v, double nowMs)
        {
            for (int i = 0; i < 60; i++) v.Advance(nowMs + i * 16);
        }

        [Test]
        public void WhatItHadIsToldAndCountedOnceAndWhatItMissedIsTold()
        {
            var feed = new List<string>();
            MatchView v = Fighting(feed);
            v.OnSnapshot(Snap(100, Knocked(1, 0)), 1000);
            v.OnSnapshot(Snap(102, Out(1, 0), Knocked(3, 2)), 1033);        // (3 and 1 the others', 2 the mate)
            Drawn(v, 1040);
            Assert.That(feed, Is.EqualTo(new[] { "0 knocked 1", "0 out 1", "2 knocked 3" }));

            // the line went; the room tells on from before the last snapshot, and what came since
            v.OnWelcome(Welcome(400), 6000);
            v.OnMessage(Round(MatchPhase.Fight, 1), 6000);
            v.OnSnapshot(Snap(400, Knocked(1, 0), Out(1, 0), Knocked(3, 2), Revived(3, 1), Knocked(2, 3)), 6000);
            Drawn(v, 6010);
            Assert.That(feed.GetRange(3, feed.Count - 3), Is.EqualTo(new[] { "1 revived 3", "3 knocked 2" }));
            Assert.That(v.DownsAgain, Is.EqualTo(3));
            Assert.That((v.Kills(0), v.Deaths(1), v.Deaths(3)), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void WhatStillWaitsForTheDrawingAsTheLineGoesIsNotToldTwiceEither()
        {
            var feed = new List<string>();
            MatchView v = Fighting(feed);
            v.OnSnapshot(Snap(100), 1000);
            v.OnSnapshot(Snap(102, Out(3, 2)), 1033);                       // (told as the drawing passes it)
            Assert.That(feed, Is.Empty);
            v.OnWelcome(Welcome(110), 1160);
            v.OnMessage(Round(MatchPhase.Fight, 1), 1160);
            v.OnSnapshot(Snap(110, Out(3, 2)), 1160);
            Drawn(v, 1170);
            Assert.That(feed, Is.EqualTo(new[] { "2 out 3" }));
            Assert.That((v.Kills(2), v.Deaths(3)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void OnlyTheFirstSnapshotAfterAWelcomeIsReadSoAndANewRoundBeginsWithEveryoneUp()
        {
            var feed = new List<string>();
            MatchView v = Fighting(feed);
            v.OnSnapshot(Snap(100, Out(1, 0)), 1000);
            v.OnSnapshot(Snap(102, Out(1, 0)), 1033);                       // no comeback: the room's word stands
            Assert.That((v.Deaths(1), v.DownsAgain), Is.EqualTo((2, 0)));

            // away over the round's end: the next round's own
            v.OnWelcome(Welcome(1000), 16000);
            v.OnMessage(Round(MatchPhase.Fight, 2), 16000);
            v.OnSnapshot(Snap(1000, Out(1, 0)), 16000);
            Assert.That((v.Deaths(1), v.DownsAgain), Is.EqualTo((3, 0)));
            Assert.That(feed, Is.EqualTo(new[] { "0 out 1", "0 out 1", "0 out 1" }));

            // the room restarted (its tick behind the newest snapshot): the round again from its start
            v.OnWelcome(Welcome(600), 20000);
            v.OnSnapshot(Snap(600, Knocked(1, 0)), 20000);
            Assert.That((feed.Count, feed[^1], v.DownsAgain), Is.EqualTo((4, "0 knocked 1", 0)));
            v.Reset();
            Assert.That(v.DownsAgain, Is.EqualTo(0));
        }
    }
}
