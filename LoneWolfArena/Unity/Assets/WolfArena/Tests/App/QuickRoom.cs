// search lane, tests only: Assets/WolfArena/Tests/App/QuickRoom.cs (PlayMode, WolfArena.App.Tests).
// The match server's room of a 1 vs 1 as it speaks to this phone, on one of NetarenaEndTests' sockets (ScriptedPeer): this phone in
// slot 0 of team 0, RIVAL in slot 1 of team 1. For WarmUpTests and SearchAgainTests.
using System;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.App.Tests
{
    internal sealed class QuickRoom
    {
        readonly MatchRoomMessage msg = new MatchRoomMessage();

        public QuickRoom(NetarenaEndTests.ScriptedPeer peer) => Peer = peer;

        public NetarenaEndTests.ScriptedPeer Peer { get; }

        void Say(Action<MatchRoomMessage> fill)
        {
            msg.Clear();
            fill(msg);
            Peer.Say(msg);
        }

        public void Welcome() => Say(m =>
        {
            m.Type = RoomMsg.Welcome;
            m.Welcome = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)MatchMode.Solo,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 2,
                Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100,
                GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
        });

        /// Who is in the room: RIVAL as `other` says (Connected; 0: his socket is not there; Left: out of the match for good).
        public void Roster(byte other = RosterFlags.Connected) => Say(m =>
        {
            m.Type = RoomMsg.Roster;
            m.Roster.Players[m.Roster.Count++] = new MatchRosterPlayer { Slot = 0, Team = 0, Flags = RosterFlags.Connected, Name = "TESTER", Outfit = "default" };
            m.Roster.Players[m.Roster.Count++] = new MatchRosterPlayer { Slot = 1, Team = 1, Flags = other, Name = "RIVAL", Outfit = "default" };
        });

        public void Round(MatchPhase phase, int round, uint start = 0, uint end = 0, uint fight = 0) => Say(m =>
        {
            m.Type = RoomMsg.Round;
            m.Round.Phase = (byte)phase;
            m.Round.Round = (byte)round;
            m.Round.PhaseStart = start;
            m.Round.PhaseEnd = end;
            m.Round.Teams = 2;
            m.Round.LastWinner = MatchProtocol.None;
            m.Round.Flags = RoundFlags.Zone;
            m.Round.Gun = MatchProtocol.None;
            m.Round.Picker = MatchProtocol.None;
            m.Round.ZoneStartR = MatchQuant.ZoneR16(40);
            m.Round.Stage2 = 90;
            m.Round.FightStart = fight;
        });

        /// The room's first PREP: this phone let in, both there.
        public void InTheFirstPrep()
        {
            Welcome();
            Roster();
            Round(MatchPhase.Prep, 1, 0, 600);
        }

        public void Result(ResultReason reason) => Say(m =>
        {
            m.Type = RoomMsg.Result;
            m.Result.Winner = reason == ResultReason.Void ? MatchProtocol.None : (byte)0;
            m.Result.Reason = (byte)reason;
            m.Result.Tick = 300;
        });

        public void Ping(double nowMs) => Say(m =>
        {
            m.Type = RoomMsg.Ping;
            m.Time = (uint)nowMs;
        });
    }
}
