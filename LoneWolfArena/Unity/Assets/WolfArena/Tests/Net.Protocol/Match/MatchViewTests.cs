// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchViewTests.cs. MatchView call by call
// (design/MATCH_SERVER.txt ROOM -> CLIENT, EVENTS, INTEREST, ROUND and ROOM LIFECYCLE on lane/matchsrv at 5678864;
// rules.js _nextRound, _out and _zoneStep there; round_rules.gd at 19eeff1): the room's own vectors (protocol_v1.json)
// told as typed events in the game's units, each field; what is about you told as it arrives and what is about the
// others on the frame whose drawing passes its snapshot (a SHOT on the frame of its shooter's muzzle flash), in the
// room's order; the shield walls up, hit, down, taken down by a new round and dropped when their life passed without a
// word; kills and deaths from the DOWNs told; the top clock and the zone from ROUND's numbers through the prep, both
// stages, the break and the end; ROSTER, RESULT, KICK and ERROR; a reconnect keeps everything, a restarted room tells
// what waited at once and takes its YOUR STATE; a burst past the queue's room; a snapshot before a WELCOME, and one whose
// place or speed is no number of the room's; Reset; and nothing allocated per snapshot or frame. MatchViewSimTests plays
// whole matches.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core.Rules;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchViewTests
    {
        const double TickMs = 1000.0 / 60;
        const double Eps = 1e-9;
        const double Tau = 2 * Math.PI;
        static byte[] sink;
        static long allTold;

        static string S(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        static string I(long v) => v.ToString(CultureInfo.InvariantCulture);

        static MatchWelcome Welcome(uint tick, byte you = 0, byte team = 0, MatchMode mode = MatchMode.Squad, byte snapEvery = 2) => new MatchWelcome {
            Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = you, Team = team, Mode = (byte)mode,
            Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = snapEvery,
            InputBatch = (byte)(snapEvery == 2 ? 2 : 4), MaxPlayers = (byte)(snapEvery == 2 ? 8 : 50), Tick = tick, NextSeq = 0,
            Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100, Gun = MatchProtocol.None,
        };

        // ------------------------------------------------------------------------------------- the room's events

        static MatchEvent Shot(int shooter, double x, double y, double z, ShotWhat what = ShotWhat.Map, int weapon = 0) => new MatchEvent {
            Kind = (byte)MatchEventKind.Shot, Shooter = (byte)shooter, Weapon = (byte)weapon,
            X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z), What = (byte)what };

        static MatchEvent Hit(int victim, HitZone zone, double damage, byte flags = 0) => new MatchEvent {
            Kind = (byte)MatchEventKind.Hit, Victim = (byte)victim, Zone = (byte)zone, Damage = MatchQuant.Hp10(damage), Flags = flags };

        static MatchEvent Hurt(HurtCause cause, byte dir, double damage, HitZone zone, int from) => new MatchEvent {
            Kind = (byte)MatchEventKind.Hurt, Cause = (byte)cause, Dir = dir, Damage = MatchQuant.Hp10(damage), Zone = (byte)zone, From = (byte)from };

        static MatchEvent Down(int victim, int by, int weapon, byte flags) => new MatchEvent {
            Kind = (byte)MatchEventKind.Down, Victim = (byte)victim, By = (byte)by, Weapon = (byte)weapon, Flags = flags };

        static MatchEvent Revived(int slot, int by) => new MatchEvent { Kind = (byte)MatchEventKind.Revived, Slot = (byte)slot, By = (byte)by };

        static MatchEvent Frag(int id, int thrower, double x, double y, double z, double vx, double vy, double vz) => new MatchEvent {
            Kind = (byte)MatchEventKind.Frag, Id = (byte)id, Thrower = (byte)thrower,
            X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z),
            Vx = MatchQuant.Vel16(vx), Vy = MatchQuant.Vel16(vy), Vz = MatchQuant.Vel16(vz) };

        static MatchEvent Boom(int id, double x, double y, double z) => new MatchEvent {
            Kind = (byte)MatchEventKind.Boom, Id = (byte)id, X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z) };

        static MatchEvent Wall(int id, int team, double x, double z, double yaw, int hp = 600) => new MatchEvent {
            Kind = (byte)MatchEventKind.Wall, Id = (byte)id, Team = (byte)team, X = MatchQuant.Pos16(x), Y = 0, Z = MatchQuant.Pos16(z),
            Yaw = MatchQuant.Yaw16(yaw), Hp = (ushort)hp };

        static MatchEvent WallHp(int id, int hp) => new MatchEvent { Kind = (byte)MatchEventKind.WallHp, Id = (byte)id, Hp = (ushort)hp };

        static MatchEvent WallGone(int id) => new MatchEvent { Kind = (byte)MatchEventKind.WallGone, Id = (byte)id };

        static MatchEvent Noise(NoiseWhat what, double x, double y, double z) => new MatchEvent {
            Kind = (byte)MatchEventKind.Noise, What = (byte)what, X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z) };

        static MatchOther O(int slot, double x, bool fired = false) => new MatchOther {
            Slot = (byte)slot, X = MatchQuant.Pos16(x), Flags = (ushort)(OtherFlags.Seen | OtherFlags.OnFloor | (fired ? OtherFlags.Fired : 0)), Hp = 200 };

        readonly MatchSnapshot snap = new MatchSnapshot();

        MatchSnapshot Snap(uint tick, MatchOther[] others, params MatchEvent[] events)
        {
            snap.Clear();
            snap.Tick = tick;
            snap.Phase = (byte)MatchPhase.Fight;
            snap.Me.Hp = 2000;
            snap.Me.Flags = MeFlags.Alive | MeFlags.OnFloor;
            snap.OtherCount = others?.Length ?? 0;
            for (int i = 0; i < snap.OtherCount; i++) snap.Others[i] = others[i];
            snap.EventCount = events.Length;
            for (int i = 0; i < events.Length; i++) snap.Events[i] = events[i];
            return snap;
        }

        static readonly MatchOther[] None = new MatchOther[0];

        readonly MatchRoomMessage room = new MatchRoomMessage();

        MatchRoomMessage Round(MatchPhase phase, int round, uint start, uint end, uint fightStart = 0, byte flags = RoundFlags.Zone,
            double fromX = 0, double fromZ = 0, double toX = 0, double toZ = 0, double startR = 40, ushort stage2 = 90,
            byte s0 = 0, byte s1 = 0)
        {
            room.Clear();
            room.Type = RoomMsg.Round;
            MatchRound r = room.Round;
            r.Phase = (byte)phase;
            r.Round = (byte)round;
            r.PhaseStart = start;
            r.PhaseEnd = end;
            r.Teams = 2;
            r.Scores[0] = s0;
            r.Scores[1] = s1;
            r.LastWinner = MatchProtocol.None;
            r.Flags = flags;
            r.Gun = 3;
            r.Picker = MatchProtocol.None;
            r.ZoneFromX = MatchQuant.Pos16(fromX);
            r.ZoneFromZ = MatchQuant.Pos16(fromZ);
            r.ZoneToX = MatchQuant.Pos16(toX);
            r.ZoneToZ = MatchQuant.Pos16(toZ);
            r.ZoneStartR = MatchQuant.ZoneR16(startR);
            r.Stage2 = stage2;
            r.FightStart = fightStart;
            return room;
        }

        MatchRoomMessage Roster(params (int slot, int team, string name)[] players)
        {
            room.Clear();
            room.Type = RoomMsg.Roster;
            foreach ((int slot, int team, string name) in players)
                room.Roster.Players[room.Roster.Count++] = new MatchRosterPlayer {
                    Slot = (byte)slot, Team = (byte)team, Flags = RosterFlags.Connected, Name = name, Outfit = "default" };
            return room;
        }

        static MatchRoomMessage Decoded(string vector)
        {
            var m = new MatchRoomMessage();
            Assert.That(MatchCodec.DecodeRoom(MatchVectors.Message(vector).Bytes, m), Is.EqualTo(MatchDecodeError.None), vector);
            return m;
        }

        /// Everything a view tells, as lines in the order told, with the last of each kind.
        sealed class Told
        {
            public readonly List<string> Lines = new List<string>();
            public MatchShot Shot;
            public MatchHit Hit;
            public MatchHurt Hurt;
            public MatchDown Down;
            public MatchRevived Revived;
            public MatchFragThrown Frag;
            public MatchBoom Boom;
            public MatchWall Wall;
            public MatchWallHp WallHp;
            public MatchWallGone WallGone;
            public MatchNoise Noise;
            public MatchWelcomed Welcomed;
            public MatchRoundInfo Round;
            public MatchEnded Ended;
            public MatchKicked Kicked;
            public MatchRefused Refused;
            public int Rosters, Rounds;

            public Told(MatchView v)
            {
                v.Shot += (in MatchShot e) => { Shot = e; Lines.Add("shot " + e.Tick + " " + e.Shooter); };
                v.Hit += (in MatchHit e) => { Hit = e; Lines.Add("hit " + e.Tick + " " + e.Victim); };
                v.Hurt += (in MatchHurt e) => { Hurt = e; Lines.Add("hurt " + e.Tick); };
                v.Down += (in MatchDown e) => { Down = e; Lines.Add("down " + e.Tick + " " + e.Victim + " " + e.By); };
                v.Revived += (in MatchRevived e) => { Revived = e; Lines.Add("revived " + e.Tick + " " + e.Slot + " " + e.By); };
                v.FragThrown += (in MatchFragThrown e) => { Frag = e; Lines.Add("frag " + e.Tick + " " + e.Id + " " + e.Thrower); };
                v.Boom += (in MatchBoom e) => { Boom = e; Lines.Add("boom " + e.Tick + " " + e.Id); };
                v.WallUp += (in MatchWall e) => { Wall = e; Lines.Add("wall " + e.Tick + " " + e.Id); };
                v.WallHp += (in MatchWallHp e) => { WallHp = e; Lines.Add("wall_hp " + e.Tick + " " + e.Id + " " + e.Hp); };
                v.WallGone += (in MatchWallGone e) => { WallGone = e; Lines.Add("wall_gone " + e.Tick + " " + e.Id + " " + e.Why); };
                v.Noise += (in MatchNoise e) => { Noise = e; Lines.Add("noise " + e.Tick + " " + e.What + " " + S(e.X)); };
                v.Welcomed += (in MatchWelcomed e) => { Welcomed = e; Lines.Add("welcome " + e.Welcome.Tick + (e.Again ? " again" : "") + (e.Restarted ? " restarted" : "")); };
                v.RosterChanged += () => { Rosters++; Lines.Add("roster"); };
                v.RoundChanged += (in MatchRoundInfo e) => { Round = e; Rounds++; Lines.Add("round " + e.Phase + " " + e.Round + (e.NewRound ? " new" : "")); };
                v.Ended += (in MatchEnded e) => { Ended = e; Lines.Add("ended " + e.Winner); };
                v.Kicked += (in MatchKicked e) => { Kicked = e; Lines.Add("kicked " + e.Reason); };
                v.Refused += (in MatchRefused e) => { Refused = e; Lines.Add("refused " + e.Code); };
            }

            /// The lines told since the last Take.
            public string[] Take()
            {
                string[] a = Lines.ToArray();
                Lines.Clear();
                return a;
            }
        }

        /// The phone's time at which a drawing that started at render tick r0 at t0 is at rt (60 ticks a second, as long
        /// as the snapshots come on time).
        static double When(double rt, double r0, double t0) => t0 + (rt - r0) * TickMs;

        /// interp_ticks at 30 snapshots a second (snap_every 2): a drawing starts this far behind its first snapshot.
        static readonly int Interp = MatchProtocol.InterpTicks(2);

        /// The tests below whose first snapshot is 100, arriving at 1000: where their drawing starts, the phone's time at
        /// which it is at rt, and the time at which the snapshot of `tick` arrives on time (interp_ticks before the drawing
        /// reaches it).
        static readonly double R100 = 100 - Interp;

        static double At(double rt) => When(rt, R100, 1000);

        static double OnTime(uint tick) => At(tick - Interp);

        // --- the room's vectors ----------------------------------------------------------------------------------------

        [Test]
        public void TheRoomsSnapshotVectorIsToldEventByEventInTheGamesUnits()
        {
            // WELCOME: you are slot 1 of team 1, a 1 v 1; ROSTER: slot 0 is team 0
            var v = new MatchView();
            var t = new Told(v);
            Assert.That(v.OnMessage(Decoded("welcome"), 1000), Is.True);
            Assert.That(v.OnMessage(Decoded("roster"), 1000), Is.True);
            t.Take();
            Assert.That(v.OnMessage(Decoded("snapshot"), 1100), Is.True);
            // as it arrives, in the room's order: your own SHOT (shooter 1), your HIT and HURT, the DOWN you made, the walls
            Assert.That(t.Take(), Is.EqualTo(new[] {
                "shot 7202 1", "hit 7202 0", "hurt 7202", "down 7202 0 1", "wall 7202 1", "wall_hp 7202 1 350", "wall_gone 7202 1 Room" }));
            Assert.That(v.Waiting, Is.EqualTo(4), "the others' REVIVED, a FRAG, a BOOM, a NOISE wait for the drawing");
            Assert.That(v.ToldAsArrived, Is.EqualTo(7));

            Assert.That(t.Shot.Tick, Is.EqualTo(7202));
            Assert.That(t.Shot.Shooter, Is.EqualTo(1));
            Assert.That(t.Shot.Weapon, Is.EqualTo(0));
            Assert.That(t.Shot.X, Is.EqualTo(20.5));
            Assert.That(t.Shot.Y, Is.EqualTo(1.40625));
            Assert.That(t.Shot.Z, Is.EqualTo(-3.203125));
            Assert.That(t.Shot.What, Is.EqualTo(ShotWhat.Fighter));
            Assert.That(t.Shot.Mine, Is.True);

            Assert.That(t.Hit.Victim, Is.EqualTo(0));
            Assert.That(t.Hit.Zone, Is.EqualTo(HitZone.Head));
            Assert.That(t.Hit.Damage, Is.EqualTo(77.0));
            Assert.That(t.Hit.Flags, Is.EqualTo(0));
            Assert.That(t.Hit.Headshot, Is.True);
            Assert.That(t.Hit.Killed || t.Hit.Knocked || t.Hit.Finished || t.Hit.Wall, Is.False);

            Assert.That(t.Hurt.Cause, Is.EqualTo(HurtCause.Gun));
            Assert.That(t.Hurt.Dir, Is.EqualTo(Math.PI).Within(Eps), "dir 128 of 256: the source is behind a look of yaw 0");
            Assert.That(t.Hurt.Damage, Is.EqualTo(27.0));
            Assert.That(t.Hurt.Zone, Is.EqualTo(HitZone.Body));
            Assert.That(t.Hurt.From, Is.EqualTo(0));
            Assert.That(t.Hurt.HasSource, Is.True);

            Assert.That(t.Down.Victim, Is.EqualTo(0));
            Assert.That(t.Down.By, Is.EqualTo(1));
            Assert.That(t.Down.Weapon, Is.EqualTo(0));
            Assert.That(t.Down.Headshot && t.Down.Out && !t.Down.Knocked && !t.Down.ByNobody, Is.True, "flags 5: a headshot, out");
            Assert.That(t.Down.Mine, Is.True);

            Assert.That(t.Wall.Id, Is.EqualTo(1));
            Assert.That(t.Wall.Team, Is.EqualTo(0));
            Assert.That(t.Wall.X, Is.EqualTo(-20.0));
            Assert.That(t.Wall.Y, Is.EqualTo(0.0));
            Assert.That(t.Wall.Z, Is.EqualTo(2.0));
            Assert.That(t.Wall.Yaw, Is.EqualTo(1.5 * Math.PI).Within(Eps));
            Assert.That(t.Wall.Hp, Is.EqualTo(600));
            Assert.That(t.WallHp.Hp, Is.EqualTo(350));
            Assert.That(t.WallGone.Why, Is.EqualTo(MatchWallGoneWhy.Room));
            Assert.That(v.WallCount, Is.EqualTo(0), "up, hit and down in one snapshot");

            // the counts: slot 0 (team 0) out by you (team 1)
            Assert.That(v.Deaths(0), Is.EqualTo(1));
            Assert.That(v.Kills(1), Is.EqualTo(1));
            Assert.That(v.Kills(0) + v.Deaths(1), Is.EqualTo(0));
            Assert.That(v.MyDamage, Is.EqualTo(77.0));

            // YOUR STATE in units
            Assert.That(v.HasMe, Is.True);
            ref readonly MatchSelf me = ref v.Me;
            Assert.That(me.Tick, Is.EqualTo(7202));
            Assert.That(me.X, Is.EqualTo(-23.25));
            Assert.That(me.Z, Is.EqualTo(1.5));
            Assert.That(me.FloorNy, Is.EqualTo(1.0));
            Assert.That(me.OnFloor && me.Alive && !me.Ads && !me.Knocked, Is.True, "flags 9: on the floor, alive");
            Assert.That(me.SinceShotS, Is.EqualTo(0.12).Within(Eps));
            Assert.That(me.Hp, Is.EqualTo(183.5));
            Assert.That(me.GunMag, Is.EqualTo(27));
            Assert.That(me.GunReserve, Is.EqualTo(120));
            Assert.That(me.CooldownS, Is.EqualTo(0.033).Within(Eps));
            Assert.That(me.BloomDeg, Is.EqualTo(0.75).Within(Eps));
            Assert.That(me.Burst, Is.EqualTo(3));
            Assert.That(me.RecoilPitchDeg, Is.EqualTo(0.31).Within(Eps));
            Assert.That(me.RecoilYawDeg, Is.EqualTo(-0.04).Within(Eps));
            Assert.That(me.Partner, Is.EqualTo(MatchProtocol.None));
            Assert.That(me.MovedByRoom || me.FlickSpent || me.Reloading || me.Healing, Is.False);

            // with the drawing: it starts interp_ticks behind the snapshot and passes it interp_ticks later
            v.Advance(1100);
            Assert.That(v.Others.RenderTick, Is.EqualTo(7202 - Interp).Within(Eps));
            v.Advance(When(7201.9, 7202 - Interp, 1100));
            Assert.That(t.Take(), Is.Empty, "not before the drawing passes the snapshot");
            v.Advance(When(7202.1, 7202 - Interp, 1100));
            Assert.That(t.Take(), Is.EqualTo(new[] { "revived 7202 2 3", "frag 7202 3 255", "boom 7202 2", "noise 7202 Gunshot 10" }));
            Assert.That(v.Waiting, Is.EqualTo(0));
            Assert.That(v.ToldWithDrawing, Is.EqualTo(4));
            Assert.That(v.Told, Is.EqualTo(11));

            Assert.That(t.Revived.Slot, Is.EqualTo(2));
            Assert.That(t.Revived.By, Is.EqualTo(3));
            Assert.That(t.Revived.Mine, Is.False);
            Assert.That(t.Frag.Id, Is.EqualTo(3));
            Assert.That(t.Frag.Thrower, Is.EqualTo(MatchProtocol.None), "a thrower you cannot see");
            Assert.That(new[] { t.Frag.X, t.Frag.Y, t.Frag.Z, t.Frag.Vx, t.Frag.Vy, t.Frag.Vz }, Is.EqualTo(new[] { 1.0, 2.5, -1.0, -8.5, 4.0, 14.75 }));
            Assert.That(t.Boom.Id, Is.EqualTo(2));
            Assert.That(new[] { t.Boom.X, t.Boom.Y, t.Boom.Z }, Is.EqualTo(new[] { -4.0, 0.25, 7.0 }));
            Assert.That(t.Noise.What, Is.EqualTo(NoiseWhat.Gunshot));
            Assert.That(new[] { t.Noise.X, t.Noise.Y, t.Noise.Z }, Is.EqualTo(new[] { 10.0, 2.0, -6.0 }));
            Assert.That(t.Noise.Tick, Is.EqualTo(7202));
        }

        [Test]
        public void TheRoomsOtherVectorsAreKeptAndTold()
        {
            var v = new MatchView();
            var t = new Told(v);
            Assert.That(v.Slot + v.Team, Is.EqualTo(-2), "no slot nor team before a WELCOME");
            Assert.That(v.OnMessage(Decoded("welcome"), 0), Is.True);
            Assert.That(t.Welcomed.Again || t.Welcomed.Restarted, Is.False);
            Assert.That(t.Welcomed.Welcome.Tick, Is.EqualTo(600));
            Assert.That(v.HasWelcome, Is.True);
            Assert.That(v.Slot, Is.EqualTo(1));
            Assert.That(v.Team, Is.EqualTo(1));
            Assert.That(v.Mode, Is.EqualTo(MatchMode.Solo));
            Assert.That(v.TeamMode, Is.False);
            Assert.That(v.MaxHp, Is.EqualTo(200));
            Assert.That(v.Rule(RuleFlags.Zone) && v.Rule(RuleFlags.Throw) && v.Rule(RuleFlags.Aim), Is.True, "rule flags 56");
            Assert.That(v.Rule(RuleFlags.Ammo), Is.False);

            Assert.That(v.OnMessage(Decoded("roster"), 0), Is.True);
            Assert.That(t.Rosters, Is.EqualTo(1));
            Assert.That(v.RosterCount, Is.EqualTo(2));
            Assert.That(v.Player(1).Outfit, Is.EqualTo("outfit_2"));
            Assert.That(v.NameOf(0), Is.EqualTo("PLAYER ONE"));
            Assert.That(v.NameOf(1), Is.EqualTo("ÆSIR Ω"));
            Assert.That(v.NameOf(7), Is.EqualTo(""));
            Assert.That(v.TeamOf(0), Is.EqualTo(0));
            Assert.That(v.TeamOf(1), Is.EqualTo(1));
            Assert.That(v.TeamOf(7), Is.EqualTo(-1));
            Assert.That(v.IsMate(0) || v.IsMate(1), Is.False);
            Assert.That(v.TryGetPlayer(0, out MatchRosterPlayer p0) && p0.Flags == 3, Is.True);
            Assert.That(v.TryGetPlayer(2, out _) || v.TryGetPlayer(-1, out _) || v.TryGetPlayer(256, out _), Is.False);
            Assert.Catch<ArgumentOutOfRangeException>(() => v.Player(2));

            Assert.That(v.OnMessage(Decoded("round"), 0), Is.True);
            Assert.That(t.Rounds, Is.EqualTo(1));
            ref readonly MatchRoundInfo r = ref v.Round;
            Assert.That(r.Phase, Is.EqualTo(MatchPhase.Prep));
            Assert.That(v.Phase, Is.EqualTo(MatchPhase.Prep));
            Assert.That(r.Round, Is.EqualTo(3));
            Assert.That(r.PhaseStart, Is.EqualTo(9000));
            Assert.That(r.PhaseEnd, Is.EqualTo(9900));
            Assert.That(r.Teams, Is.EqualTo(2));
            Assert.That(v.Score(0) + v.Score(1), Is.EqualTo(2));
            Assert.That(v.Score(2) + v.Score(-1), Is.EqualTo(0));
            Assert.That(r.LastWinner, Is.EqualTo(0));
            Assert.That(r.Barriers && r.ZoneCloses, Is.True);
            Assert.That(r.Gun, Is.EqualTo(MatchProtocol.None));
            Assert.That(r.Picker, Is.EqualTo(1));
            Assert.That(r.MayPick(0) || r.MayPick(12) || r.MayPick(-1), Is.False, "pick mask 4094: guns 1 .. 11");
            Assert.That(r.MayPick(1) && r.MayPick(11), Is.True);
            Assert.That(new[] { r.ZoneFromX, r.ZoneFromZ, r.ZoneToX, r.ZoneToZ, r.ZoneStartR }, Is.EqualTo(new[] { 0.0, 0.0, -6.5, 4.25, 47.0 }));
            Assert.That(r.Stage2S, Is.EqualTo(90));
            Assert.That(r.NewRound, Is.True, "a PREP begins a round");
            Assert.That(v.PhaseLeftS(9450), Is.EqualTo(7.5).Within(Eps));
            Assert.That(v.PhaseLeftS(9950), Is.EqualTo(0));

            Assert.That(v.OnMessage(Decoded("result"), 0), Is.True);
            Assert.That(v.HasEnded, Is.True);
            Assert.That(t.Ended.Winner, Is.EqualTo(1));
            Assert.That(t.Ended.Reason, Is.EqualTo(ResultReason.RoundsWon));
            Assert.That(t.Ended.Tick, Is.EqualTo(40000));
            Assert.That(t.Ended.Won, Is.True, "team 1 is yours");
            Assert.That(t.Ended.Draw || t.Ended.Void, Is.False);
            Assert.That(v.End.Count, Is.EqualTo(2));
            Assert.That(v.ResultPlayer(1).Kills, Is.EqualTo(5));
            Assert.That(v.ResultPlayer(0).Damage, Is.EqualTo(1543));
            Assert.That(v.ResultPlayer(1).Headshots, Is.EqualTo(4));
            Assert.That(v.ResultPlayer(0).Shots, Is.EqualTo(61), "everybody's shots, hits, knocks and revives");
            Assert.That(v.ResultPlayer(0).Hits, Is.EqualTo(19));
            Assert.That(v.ResultPlayer(1).Shots, Is.EqualTo(300));
            Assert.That(v.ResultPlayer(1).Hits, Is.EqualTo(27));
            Assert.That(v.ResultPlayer(1).Knocks, Is.EqualTo(4));
            Assert.That(v.ResultPlayer(1).Revives, Is.EqualTo(1));
            Assert.Catch<ArgumentOutOfRangeException>(() => v.ResultPlayer(2));

            Assert.That(v.Kick, Is.EqualTo(MatchKick.None));
            Assert.That(v.OnMessage(Decoded("kick"), 0), Is.True);
            Assert.That(t.Kicked.Reason, Is.EqualTo(MatchKick.Flood));
            Assert.That(t.Kicked.Bans, Is.True);
            Assert.That(v.Kick, Is.EqualTo(MatchKick.Flood));

            Assert.That(v.OnMessage(Decoded("error"), 0), Is.True);
            Assert.That(t.Refused.Code, Is.EqualTo(MatchErrorCode.BadPick));
            Assert.That(t.Refused.About, Is.EqualTo(5));

            // PING and PONG are the clock's
            Assert.That(v.OnMessage(Decoded("server_ping"), 0), Is.False);
            Assert.That(v.OnMessage(Decoded("server_pong"), 0), Is.False);
            Assert.That(v.OnMessage(new MatchRoomMessage(), 0), Is.False, "nothing decoded");
            Assert.Catch<ArgumentNullException>(() => v.OnMessage(null, 0));
            Assert.That(t.Take(), Is.EqualTo(new[] { "welcome 600", "roster", "round Prep 3 new", "ended 1", "kicked Flood", "refused BadPick" }));
        }

        [Test]
        public void ADrawAVoidAndALossAreNotWon()
        {
            var v = new MatchView();
            var t = new Told(v);
            v.OnWelcome(Welcome(0, you: 2, team: 1), 0);
            MatchRoomMessage m = Decoded("result");
            m.Result.Winner = 0;
            v.OnMessage(m, 0);
            Assert.That(t.Ended.Won || t.Ended.Draw || t.Ended.Void, Is.False, "team 0 won: a loss");
            m.Result.Winner = MatchProtocol.None;
            v.OnMessage(m, 0);
            Assert.That(t.Ended.Draw, Is.True);
            Assert.That(t.Ended.Won || t.Ended.Void, Is.False);
            m.Result.Reason = (byte)ResultReason.Void;
            v.OnMessage(m, 0);
            Assert.That(t.Ended.Void, Is.True);
            Assert.That(t.Ended.Won || t.Ended.Draw, Is.False, "a void is no draw");
        }

        // --- two times ---------------------------------------------------------------------------------------------------

        [Test]
        public void YoursAreToldAsTheyArriveTheOthersWithTheDrawingAndTheirShotWithItsFlash()
        {
            var v = new MatchView();
            var t = new Told(v);
            v.OnWelcome(Welcome(0, you: 0), 0);
            v.OnMessage(Roster((0, 0, "ME"), (1, 0, "MATE"), (3, 1, "ENEMY"), (5, 1, "OTHER")), 0);
            t.Take();
            // the drawing starts interp_ticks behind snapshot 100 when it arrives at 1000, and runs on as the next ones come
            // on time
            v.OnSnapshot(Snap(100, new[] { O(3, 0) }), 1000);
            v.Advance(1000);
            Assert.That(v.Others.RenderTick, Is.EqualTo(R100).Within(Eps));
            v.OnSnapshot(Snap(102, new[] { O(3, 1, fired: true) },
                Shot(3, 5, 1, 5, ShotWhat.Fighter, 2), Shot(0, 1, 1, 1), Hit(3, HitZone.Body, 30), Down(5, 3, 2, DownFlags.Out),
                Noise(NoiseWhat.Footsteps, 4, 0, 4), Hurt(HurtCause.Gun, 64, 12.5, HitZone.Limb, 3)), OnTime(102));
            Assert.That(t.Take(), Is.EqualTo(new[] { "shot 102 0", "hit 102 3", "hurt 102" }), "yours, at once");
            Assert.That(v.Waiting, Is.EqualTo(3));
            v.OnSnapshot(Snap(104, new[] { O(3, 2) },
                Down(0, 3, 4, DownFlags.Knocked), Revived(1, 0), Frag(9, 0, 0, 1, 0, 1, 2, 3), Boom(8, 1, 0, 1), Revived(5, 3)),
                OnTime(104));
            Assert.That(t.Take(), Is.EqualTo(new[] { "down 104 0 3", "revived 104 1 0" }), "a DOWN and a REVIVED you are in, at once");
            Assert.That(t.Down.Mine && t.Revived.Mine, Is.True);
            Assert.That(v.Waiting, Is.EqualTo(6), "your own FRAG waits with the frags drawn in the air");

            v.Advance(At(101.9));
            Assert.That(t.Take(), Is.Empty);
            Assert.That(v.Others.TryGet(3, out MatchShownFighter f) && !f.Fired, Is.True);
            v.Advance(At(102.4));
            Assert.That(t.Take(), Is.EqualTo(new[] { "shot 102 3", "down 102 5 3", "noise 102 Footsteps 4" }), "in the room's order");
            Assert.That(v.Others.TryGet(3, out f) && f.Fired, Is.True, "the tracer on the frame of the shooter's muzzle flash");
            Assert.That(t.Shot.Mine, Is.False);
            Assert.That(t.Shot.Weapon, Is.EqualTo(2));
            Assert.That(t.Down.Mine, Is.False);
            v.Advance(At(103));
            Assert.That(t.Take(), Is.Empty);
            Assert.That(v.Others.TryGet(3, out f) && f.Fired, Is.False, "one flash");
            v.Advance(At(104.05));
            Assert.That(t.Take(), Is.EqualTo(new[] { "frag 104 9 0", "boom 104 8", "revived 104 5 3" }), "on the first frame past 104");
            Assert.That(v.Waiting, Is.EqualTo(0));
            Assert.That(v.ToldAsArrived, Is.EqualTo(5));
            Assert.That(v.ToldWithDrawing, Is.EqualTo(6));
            Assert.That(v.ToldAtRestart, Is.EqualTo(0));
            Assert.That(v.Told, Is.EqualTo(11));
            Assert.That(t.Hurt.Dir, Is.EqualTo(Math.PI / 2).Within(Eps));
            Assert.That(t.Hurt.From, Is.EqualTo(3));
            Assert.That(t.Hurt.Damage, Is.EqualTo(12.5));
        }

        [Test]
        public void ADrawingPastTheNewestTellsASnapshotsEventsOnTheFrameItArrives()
        {
            // the line held snapshot 104 up: the drawing went past 102 to its limit; 104 arrives behind it
            var v = new MatchView();
            var t = new Told(v);
            v.OnWelcome(Welcome(0), 0);
            t.Take();
            v.OnSnapshot(Snap(100, None), 1000);
            v.OnSnapshot(Snap(102, None), OnTime(102));
            v.Advance(At(104.5));
            double r = v.Others.RenderTick;
            Assert.That(r, Is.GreaterThan(104));
            v.OnSnapshot(Snap(104, None, Noise(NoiseWhat.Gunshot, 2, 0, 2)), At(104.6));
            Assert.That(t.Take(), Is.Empty, "with the drawing, never as it arrives");
            v.Advance(At(104.6));
            Assert.That(t.Take(), Is.EqualTo(new[] { "noise 104 Gunshot 2" }));
        }

        // --- the walls ---------------------------------------------------------------------------------------------------

        [Test]
        public void TheWallsStandAsTheRoomSaysUntilANewRoundOrTheirLifeEnds()
        {
            var v = new MatchView();
            var t = new Told(v);
            v.OnWelcome(Welcome(0), 0);
            v.OnMessage(Round(MatchPhase.Fight, 1, 10, 6610, 10), 0);
            Assert.That(t.Round.NewRound, Is.False, "a FIGHT begins no round (a phone that joins in it keeps nothing it had)");
            t.Take();

            v.OnSnapshot(Snap(20, None, Wall(5, 1, 3, -4, Math.PI / 2)), 0);
            Assert.That(t.Take(), Is.EqualTo(new[] { "wall 20 5" }));
            Assert.That(v.WallCount, Is.EqualTo(1));
            Assert.That(v.TryGetWall(5, out MatchWall w), Is.True);
            Assert.That(w.Tick, Is.EqualTo(20));
            Assert.That(w.Team, Is.EqualTo(1));
            Assert.That(w.X, Is.EqualTo(3.0));
            Assert.That(w.Z, Is.EqualTo(-4.0));
            Assert.That(w.Yaw, Is.EqualTo(Math.PI / 2).Within(1e-4));
            Assert.That(w.Hp, Is.EqualTo(600));

            v.OnSnapshot(Snap(22, None, WallHp(5, 350), Wall(7, 0, -1, -1, 0)), 0);
            Assert.That(v.WallCount, Is.EqualTo(2));
            Assert.That(v.Wall(0).Id, Is.EqualTo(5));
            Assert.That(v.Wall(0).Hp, Is.EqualTo(350));
            Assert.That(v.Wall(1).Id, Is.EqualTo(7));
            v.OnSnapshot(Snap(24, None, WallGone(5)), 0);
            Assert.That(v.WallCount, Is.EqualTo(1));
            Assert.That(v.Wall(0).Id, Is.EqualTo(7));
            Assert.That(v.TryGetWall(5, out _), Is.False);
            Assert.Catch<ArgumentOutOfRangeException>(() => v.Wall(1));
            // WALL_HP and WALL_GONE of a wall the view never had (its WALL came while the phone was away): told, counted
            v.OnSnapshot(Snap(26, None, WallHp(9, 100), WallGone(9)), 0);
            Assert.That(v.UnknownWalls, Is.EqualTo(2));
            Assert.That(v.WallCount, Is.EqualTo(1));
            // the same id up again (the room reuses an id only once the wall is gone; a missed WALL_GONE): in its place
            v.OnSnapshot(Snap(28, None, Wall(7, 1, 6, 6, 0)), 0);
            Assert.That(v.WallCount, Is.EqualTo(1));
            Assert.That(v.Wall(0).X, Is.EqualTo(6.0));
            Assert.That(v.Wall(0).Hp, Is.EqualTo(600));
            Assert.That(t.Take(), Is.EqualTo(new[] {
                "wall_hp 22 5 350", "wall 22 7", "wall_gone 24 5 Room", "wall_hp 26 9 100", "wall_gone 26 9 Room", "wall 28 7" }));

            // a new round's PREP: the room took every wall down without a word (rules.js _nextRound)
            v.OnMessage(Round(MatchPhase.Break, 1, 30, 660), 0);
            Assert.That(v.WallCount, Is.EqualTo(1), "the break keeps them");
            v.OnMessage(Round(MatchPhase.Prep, 2, 660, 960), 0);
            Assert.That(t.Take(), Is.EqualTo(new[] { "round Break 1", "wall_gone 28 7 NewRound", "round Prep 2 new" }));
            Assert.That(v.WallCount, Is.EqualTo(0));
            Assert.That(v.WallsCleared, Is.EqualTo(1));
            v.OnSnapshot(Snap(700, None, Wall(3, 0, 0, 0, 0)), 0);
            v.OnMessage(Round(MatchPhase.Prep, 2, 660, 960), 0);
            Assert.That(t.Round.NewRound, Is.False, "the same PREP again (a pick): no new round");
            Assert.That(v.WallCount, Is.EqualTo(1));

            // a wall whose WALL_GONE never came leaves 45 s + 2 s after its WALL's snapshot
            v.OnSnapshot(Snap(700 + 47 * 60, None), 0);
            Assert.That(v.WallCount, Is.EqualTo(1), "not yet");
            t.Take();
            v.OnSnapshot(Snap(700 + 47 * 60 + 2, None), 0);
            Assert.That(v.WallCount, Is.EqualTo(0));
            Assert.That(v.WallsExpired, Is.EqualTo(1));
            Assert.That(t.Take(), Is.EqualTo(new[] { "wall_gone 3522 3 Expired" }));

            // a phone away for a round's PREP: the next ROUND it hears is another round's, whose PREP took the walls down
            v.OnSnapshot(Snap(3530, None, Wall(6, 1, 0, 0, 0)), 0);
            v.OnMessage(Round(MatchPhase.Fight, 2, 960, 960 + 6600, 960), 0);
            Assert.That(v.WallCount, Is.EqualTo(1), "the same round's FIGHT keeps them");
            v.OnMessage(Round(MatchPhase.Fight, 3, 4000, 4000 + 6600, 4000), 0);
            Assert.That(t.Round.NewRound, Is.True);
            Assert.That(v.WallCount, Is.EqualTo(0));
            Assert.That(v.WallsCleared, Is.EqualTo(2));
            Assert.That(t.Take(), Is.EqualTo(new[] { "wall 3530 6", "round Fight 2", "wall_gone 3530 6 NewRound", "round Fight 3 new" }));
        }

        // --- the counts --------------------------------------------------------------------------------------------------

        [Test]
        public void KillsAndDeathsAreCountedFromTheDownsAsTheRoomCountsThem()
        {
            var v = new MatchView();
            v.OnWelcome(Welcome(0, you: 0, team: 0), 0);
            v.OnMessage(Roster((0, 0, "A"), (1, 0, "B"), (2, 1, "C"), (3, 1, "D")), 0);
            v.OnSnapshot(Snap(100, None,
                Down(2, 0, 1, DownFlags.Knocked),                                       // knocked: nobody out yet
                Down(2, 0, 1, DownFlags.Out | DownFlags.Headshot),                      // finished by you
                Down(1, 3, 4, DownFlags.Out),                                           // your mate, by an enemy
                Down(3, MatchProtocol.None, MatchProtocol.DownByZone, DownFlags.Out),   // the zone: nobody's kill
                Down(0, 1, MatchProtocol.DownByFrag, DownFlags.Out),                    // your mate's frag: no kill
                Down(9, 0, 1, DownFlags.Out),                                           // a slot the roster does not have
                Hit(2, HitZone.Body, 45.5), Hit(2, HitZone.Head, 20, HitFlags.Killed), Hit(4, HitZone.Body, 30, HitFlags.Wall)), 1000);
            v.Advance(At(110));
            Assert.That(v.Told, Is.EqualTo(9));
            Assert.That(v.Kills(0), Is.EqualTo(1));
            Assert.That(v.Kills(3), Is.EqualTo(1));
            Assert.That(v.Kills(1) + v.Kills(2) + v.Kills(MatchProtocol.None), Is.EqualTo(0));
            Assert.That(v.Deaths(2), Is.EqualTo(1));
            Assert.That(v.Deaths(1), Is.EqualTo(1));
            Assert.That(v.Deaths(3), Is.EqualTo(1));
            Assert.That(v.Deaths(0), Is.EqualTo(1));
            Assert.That(v.Deaths(9), Is.EqualTo(1));
            Assert.That(v.Kills(-1) + v.Deaths(300), Is.EqualTo(0));
            Assert.That(v.MyDamage, Is.EqualTo(65.5), "a wall's HP is no damage to a fighter");
            Assert.That(v.IsMate(1), Is.True);
            Assert.That(v.IsMate(0) || v.IsMate(2), Is.False);
            Assert.That(v.TeamMode, Is.True);
        }

        // --- the round's clocks and the zone -----------------------------------------------------------------------------

        [Test]
        public void TheTopClockAndTheZoneComeFromTheRoundsNumbersAsTheRoomStepsThem()
        {
            var v = new MatchView();
            v.OnWelcome(Welcome(0), 0);
            Assert.That(v.ZoneAt(100, out _, out _, out _), Is.False, "no ROUND yet");
            Assert.That(v.InZone(1000, 1000, 100), Is.True);
            Assert.That(v.PhaseLeftS(100) + v.PhaseElapsedS(100) + v.StageLeftS(100), Is.EqualTo(0));
            Assert.That(double.IsNaN(v.FightElapsedS(100)), Is.True);

            double x, z, r;
            // the prep: the start circle, the top clock not running yet (stage 1)
            v.OnMessage(Round(MatchPhase.Prep, 1, 600, 900, fromX: 2, fromZ: -2, toX: 2, toZ: -2), 0);
            Assert.That(v.PhaseLeftS(750), Is.EqualTo(2.5).Within(Eps));
            Assert.That(v.PhaseElapsedS(750), Is.EqualTo(2.5).Within(Eps));
            Assert.That(v.ZoneAt(800, out x, out z, out r), Is.True);
            Assert.That(new[] { x, z, r }, Is.EqualTo(new[] { 2.0, -2.0, 40.0 }));
            Assert.That(v.Stage(800), Is.EqualTo(1));
            Assert.That(v.StageLeftS(800), Is.EqualTo(0));

            // the fight from tick 900: stage 1 for 20 s, then the zone closes evenly over stage 2's 90 s
            v.OnMessage(Round(MatchPhase.Fight, 1, 900, 900 + 110 * 60, 900, RoundFlags.Zone, 2, -2, -6, 6, 40), 0);
            Assert.That(v.FightElapsedS(1500), Is.EqualTo(10).Within(Eps));
            Assert.That(v.Stage(1500), Is.EqualTo(1));
            Assert.That(v.StageLeftS(1500), Is.EqualTo(10).Within(Eps));
            v.ZoneAt(1500, out x, out z, out r);
            Assert.That(new[] { x, z, r }, Is.EqualTo(new[] { 2.0, -2.0, 40.0 }), "through stage 1 it stays put");
            Assert.That(v.Stage(900 + 20 * 60), Is.EqualTo(2));
            Assert.That(v.StageLeftS(900 + 20 * 60), Is.EqualTo(90).Within(Eps));
            uint half = 900 + 65 * 60;
            v.ZoneAt(half, out x, out z, out r);
            Assert.That(x, Is.EqualTo(-2).Within(Eps), "half of stage 2: half way");
            Assert.That(z, Is.EqualTo(2).Within(Eps));
            Assert.That(r, Is.EqualTo(20.25).Within(Eps), "lerp(40, 0.5, 0.5)");
            Assert.That(v.StageLeftS(half), Is.EqualTo(45).Within(Eps));
            Assert.That(v.InZone(-2 + 20.25, 2, half), Is.True, "on the edge counts inside");
            Assert.That(v.InZone(-2 + 20.26, 2, half), Is.False);
            v.ZoneAt(half + 0.5, out double x2, out _, out double r2);
            Assert.That(r - r2, Is.EqualTo(39.5 / 90 / 120).Within(1e-9), "half a tick of the room's tick, with its fraction");
            Assert.That(x2, Is.LessThan(x));
            v.ZoneAt(900 + 200 * 60, out x, out z, out r);
            Assert.That(new[] { x, z, r }, Is.EqualTo(new[] { -6.0, 6.0, 0.5 }), "ZONE_FINAL_R at the end of stage 2, and so it stays");
            Assert.That(v.StageLeftS(900 + 200 * 60), Is.EqualTo(0));
            Assert.That(v.PhaseLeftS(900 + 100 * 60), Is.EqualTo(10).Within(Eps));

            // decided at 65 s: the break; the zone stands where the room's last step put it, the top clock too
            v.OnMessage(Round(MatchPhase.Break, 1, half, half + 630, 900, RoundFlags.Zone, 2, -2, -6, 6, 40, s0: 1), 0);
            v.ZoneAt(half + 300, out x, out z, out r);
            Assert.That(r, Is.EqualTo(20.25).Within(Eps));
            Assert.That(x, Is.EqualTo(-2).Within(Eps));
            Assert.That(v.StageLeftS(half + 300), Is.EqualTo(45).Within(Eps));
            Assert.That(v.PhaseElapsedS(half + 150), Is.EqualTo(2.5).Within(Eps), "the break's one timer");
            Assert.That(v.Score(0), Is.EqualTo(1));
            Assert.That(v.Score(1), Is.EqualTo(0));

            // the next prep: the start circle again; a fight with no zone (a custom room's rule): the start circle all along
            v.OnMessage(Round(MatchPhase.Prep, 2, half + 630, half + 930, 900, RoundFlags.Barriers, 1, 1, 1, 1, 40, s0: 1), 0);
            v.ZoneAt(half + 700, out x, out z, out r);
            Assert.That(new[] { x, z, r }, Is.EqualTo(new[] { 1.0, 1.0, 40.0 }));
            uint f2 = half + 930;
            v.OnMessage(Round(MatchPhase.Fight, 2, f2, f2 + 110 * 60, f2, 0, 1, 1, 5, 5, 40, s0: 1), 0);
            v.ZoneAt(f2 + 100 * 60, out x, out z, out r);
            Assert.That(new[] { x, z, r }, Is.EqualTo(new[] { 1.0, 1.0, 40.0 }));
            Assert.That(v.StageLeftS(f2 + 100 * 60), Is.EqualTo(10).Within(Eps), "the top clock runs all the same");

            // the match's end right after a fight, and a VOID after it, stop the clock where the fight ended
            v.OnMessage(Round(MatchPhase.Fight, 2, f2, f2 + 110 * 60, f2, RoundFlags.Zone, 1, 1, 5, 5, 40, s0: 1), 0);
            uint end = f2 + 30 * 60;
            v.OnMessage(Round(MatchPhase.End, 2, end, end + 600, f2, RoundFlags.Zone, 1, 1, 5, 5, 40, s0: 2), 0);
            Assert.That(v.FightElapsedS(end + 500), Is.EqualTo(30).Within(Eps));
            Assert.That(v.StageLeftS(end + 500), Is.EqualTo(80).Within(Eps));
            v.OnMessage(Round(MatchPhase.Void, 2, end + 10, 0, f2, RoundFlags.Zone, 1, 1, 5, 5, 40, s0: 2), 0);
            Assert.That(v.FightElapsedS(end + 500), Is.EqualTo(30).Within(Eps));
            Assert.That(v.PhaseLeftS(end + 500), Is.EqualTo(0), "no set end");
            v.ZoneAt(end + 500, out _, out _, out r);
            Assert.That(r, Is.EqualTo(40 + (0.5 - 40) * (10 / 90.0)).Within(Eps), "30 s into the fight: 10 s into stage 2");
        }

        [Test]
        public void TheClocksAndTheZoneAreThePortsRoundRulesWithTheRoundsNumbers()
        {
            // the room's ROUND (gen/weapons.js at c59ec9c, the same at lane/matchsrv's 0cd0ab8) is round_rules.gd's
            Assert.That(RoundRules.STAGE1_S, Is.EqualTo(20.0), "the room's ROUND.STAGE1_S");
            Assert.That(RoundRules.ZONE_FINAL_R, Is.EqualTo(0.5), "the room's ROUND.ZONE_FINAL_R");
            foreach (ushort stage2 in new ushort[] { 90, 120, 7, 0 })
            {
                var v = new MatchView();
                v.OnWelcome(Welcome(0), 0);
                v.OnMessage(Round(MatchPhase.Fight, 1, 900, 900 + 200 * 60, 900, RoundFlags.Zone, 3.3, -4.4, -6.6, 7.7, 37.3, stage2), 0);
                ref readonly MatchRoundInfo info = ref v.Round;
                Assert.That(info.Stage2S, Is.EqualTo((double)stage2));
                for (double t = 900; t <= 900 + 160 * 60; t += 7.25)
                {
                    double e = v.FightElapsedS(t);
                    string at = "stage 2 of " + I(stage2) + " s, " + S(e) + " s into the fight";
                    Assert.That(v.Stage(t), Is.EqualTo(RoundRules.StageAt(e)), at);
                    Assert.That(v.StageLeftS(t), Is.EqualTo(RoundRules.StageLeft(e, stage2)), at);
                    v.ZoneAt(t, out double x, out double z, out double r);
                    double k = RoundRules.ZoneT(e, stage2);
                    Assert.That(r, Is.EqualTo(RoundRules.ZoneRadiusAt(e, info.ZoneStartR, stage2)), at);
                    Assert.That(x, Is.EqualTo(info.ZoneFromX + (info.ZoneToX - info.ZoneFromX) * k), at + ": in double, as rules.js");
                    Assert.That(z, Is.EqualTo(info.ZoneFromZ + (info.ZoneToZ - info.ZoneFromZ) * k), at);
                }
            }
        }

        // --- a reconnect, a restarted room -------------------------------------------------------------------------------

        [Test]
        public void AReconnectKeepsEverythingARestartedRoomTellsWhatWaitedAtOnce()
        {
            var v = new MatchView();
            var t = new Told(v);
            v.OnWelcome(Welcome(0), 0);
            for (uint k = 100; k <= 120; k += 2)
            {
                if (k == 104) v.OnSnapshot(Snap(k, None, Wall(4, 1, 0, 0, 0), Noise(NoiseWhat.Gunshot, k, 0, 0)), OnTime(k));
                else v.OnSnapshot(Snap(k, None, Noise(NoiseWhat.Gunshot, k, 0, 0)), OnTime(k));
                v.Advance(OnTime(k));
            }
            // the drawing is interp_ticks behind 120: the snapshots after it wait (118 and 120 at 2 snapshot intervals,
            // 116 too at 3)
            double r = 120 - Interp;
            var waiting = new List<string>();
            for (uint k = 120 - (uint)Interp + 2; k <= 120; k += 2) waiting.Add("noise " + k + " Gunshot " + k);
            Assert.That(v.Others.RenderTick, Is.EqualTo(r).Within(1e-6));
            Assert.That(v.Waiting, Is.EqualTo(waiting.Count), "those after " + S(r) + " wait");
            Assert.That(v.WallCount, Is.EqualTo(1));
            Assert.That(v.Me.Tick, Is.EqualTo(120));
            t.Take();

            // a new socket (RECONNECT): its WELCOME's tick went on; nothing is lost, nothing told early
            v.OnWelcome(Welcome(126), At(r + 1));
            Assert.That(t.Take(), Is.EqualTo(new[] { "welcome 126 again" }));
            v.Advance(At(r + 1.5));
            Assert.That(t.Take(), Is.Empty);
            Assert.That(v.Waiting, Is.EqualTo(waiting.Count));
            Assert.That(v.WallCount, Is.EqualTo(1));

            // the room restarted from its save at tick 60: a new timeline; the walls went with the round it plays again
            v.OnWelcome(Welcome(60), At(r + 1.6));
            Assert.That(t.Take(), Is.EqualTo(new[] { "wall_gone 120 4 NewRound", "welcome 60 again restarted" }));
            Assert.That(v.WallCount, Is.EqualTo(0));
            Assert.That(v.Others.Restarts, Is.EqualTo(1));
            v.Advance(At(r + 1.7));
            Assert.That(t.Take(), Is.EqualTo(waiting.ToArray()), "told at once, in order");
            Assert.That(v.ToldAtRestart, Is.EqualTo(waiting.Count));
            Assert.That(v.Waiting, Is.EqualTo(0));
            // its first snapshot is behind the YOUR STATE the view had: taken all the same (the room's word now)
            v.OnSnapshot(Snap(62, None, Noise(NoiseWhat.Gunshot, 62, 0, 0)), At(r + 2));
            Assert.That(v.Me.Tick, Is.EqualTo(62));
            v.Advance(At(r + 3));
            Assert.That(v.Others.RenderTick, Is.EqualTo(62 - Interp + 1).Within(1e-6));
            Assert.That(t.Take(), Is.Empty, "the new drawing starts interp_ticks behind 62 and has not reached it");
            v.OnSnapshot(Snap(64, None), At(r + 4));
            Assert.That(v.Me.Tick, Is.EqualTo(64));
            v.Advance(At(r + 2 + Interp + 0.1));
            Assert.That(t.Take(), Is.EqualTo(new[] { "noise 62 Gunshot 62" }));
            Assert.That(v.Welcomes, Is.EqualTo(3));
        }

        [Test]
        public void AnOlderYourStateIsNotTakenWithoutARestart()
        {
            var v = new MatchView();
            v.OnWelcome(Welcome(0), 0);
            MatchSnapshot s = Snap(100, None);
            s.Me.Hp = 1500;
            v.OnSnapshot(s, 1000);
            s = Snap(98, None);
            s.Me.Hp = 900;
            v.OnSnapshot(s, 1001);
            Assert.That(v.Me.Tick, Is.EqualTo(100));
            Assert.That(v.Me.Hp, Is.EqualTo(150));
            Assert.That(v.Others.Stale, Is.EqualTo(1));
        }

        // --- before a WELCOME, a burst, Reset ----------------------------------------------------------------------------

        [Test]
        public void ASnapshotBeforeAWelcomeIsRefusedAndTellsNothing()
        {
            var v = new MatchView();
            var t = new Told(v);
            Assert.That(v.OnSnapshot(Snap(10, None, Hit(1, HitZone.Head, 10), Noise(NoiseWhat.Gunshot, 1, 1, 1)), 0), Is.False);
            Assert.Catch<ArgumentNullException>(() => v.OnSnapshot(null, 0));
            v.Advance(100);
            Assert.That(t.Take(), Is.Empty);
            Assert.That(v.RefusedMessages, Is.EqualTo(1));
            Assert.That(v.HasMe, Is.False);
            Assert.That(v.OnWelcome(Welcome(0, snapEvery: 0), 0), Is.False, "a WELCOME no drawing can run on");
            Assert.That(v.HasWelcome, Is.False);
            Assert.That(v.RefusedMessages, Is.EqualTo(2));
            Assert.That(t.Take(), Is.Empty);
        }

        [Test]
        public void ASnapshotWhosePlaceOrSpeedIsNoNumberOfTheRoomsIsNotTaken()
        {
            var v = new MatchView();
            var t = new Told(v);
            v.OnWelcome(Welcome(0), 0);
            MatchSnapshot At(uint tick, float x)
            {
                MatchSnapshot s = Snap(tick, new[] { O(1, x) }, Hit(1, HitZone.Head, 10));
                s.Me.X = x;
                return s;
            }
            Assert.That(v.OnSnapshot(At(10, 1.5f), 100), Is.True);
            t.Take();
            uint at = 10;
            int refused = 0;
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e30f, -600f })
                for (int field = 0; field < 6; field++)
                {
                    at += 2;
                    MatchSnapshot s = At(at, 2);
                    ref MatchMe me = ref s.Me;
                    if (field == 0) me.X = bad;
                    else if (field == 1) me.Y = bad;
                    else if (field == 2) me.Z = bad;
                    else if (field == 3) me.Vx = bad;
                    else if (field == 4) me.Vy = bad;
                    else me.Vz = bad;
                    string what = S(bad) + " in field " + I(field);
                    Assert.That(v.OnSnapshot(s, 100 + at), Is.False, what);
                    Assert.That(v.RefusedMessages, Is.EqualTo(++refused), what);
                    Assert.That(v.Me.Tick, Is.EqualTo(10), what + ": YOUR STATE stays the last good one");
                    Assert.That(v.Me.X, Is.EqualTo(1.5), what);
                    Assert.That(v.Others.KeptCount, Is.EqualTo(1), what + ": nothing of it is drawn");
                    Assert.That(t.Take(), Is.Empty, what + ": and nothing told");
                }
            // the next good one goes on as ever
            Assert.That(v.OnSnapshot(At(at + 2, 3), 200 + at), Is.True);
            Assert.That(v.Me.X, Is.EqualTo(3));
            Assert.That(t.Take(), Has.Length.EqualTo(1));
            // the edge of what a place on the wire can be
            MatchSnapshot far = At(at + 4, 512);
            far.Me.Vy = -512;
            Assert.That(v.OnSnapshot(far, 300 + at), Is.True);
        }

        [Test]
        public void ABurstPastTheQueuesRoomIsKeptAndToldInOrder()
        {
            // 6 snapshots of 255 NOISEs each arrive in one frame (a frozen line let go): 1530 wait, more than 1024
            var v = new MatchView();
            var noises = new List<double>();
            v.Noise += (in MatchNoise e) => noises.Add(e.X + e.Tick * 1000);
            v.OnWelcome(Welcome(0), 0);
            var events = new MatchEvent[MatchProtocol.MaxItems];
            for (uint k = 100; k <= 110; k += 2)
            {
                for (int i = 0; i < events.Length; i++) events[i] = Noise(NoiseWhat.Footsteps, i / 64.0, 0, 0);
                v.OnSnapshot(Snap(k, None, events), 1000);
            }
            Assert.That(v.Waiting, Is.EqualTo(6 * 255));
            Assert.That(v.QueueGrown, Is.EqualTo(1));
            v.Advance(1500);
            Assert.That(noises.Count, Is.EqualTo(6 * 255));
            for (int i = 1; i < noises.Count; i++) Assert.That(noises[i], Is.GreaterThan(noises[i - 1]), "in the room's order, " + i);
            Assert.That(v.Waiting, Is.EqualTo(0));
        }

        [Test]
        public void ResetForgetsTheMatchButKeepsTheHandlers()
        {
            var v = new MatchView();
            var t = new Told(v);
            v.OnMessage(Decoded("welcome"), 0);
            v.OnMessage(Decoded("roster"), 0);
            v.OnMessage(Decoded("round"), 0);
            v.OnMessage(Decoded("snapshot"), 1000);
            v.OnSnapshot(Snap(7204, None, Wall(9, 0, 0, 0, 0)), 1001);
            v.OnMessage(Decoded("result"), 0);
            v.OnMessage(Decoded("kick"), 0);
            v.Reset();
            Assert.That(v.HasWelcome || v.HasRound || v.HasMe || v.HasEnded, Is.False);
            Assert.That(v.Slot, Is.EqualTo(-1));
            Assert.That(v.RosterCount + v.WallCount + v.Waiting + v.Kills(1) + v.Deaths(0), Is.EqualTo(0));
            Assert.That(v.TryGetPlayer(0, out _) || v.TryGetWall(9, out _), Is.False);
            Assert.That(v.MyDamage, Is.EqualTo(0));
            Assert.That(v.Kick, Is.EqualTo(MatchKick.None));
            Assert.That(v.Told + v.ToldAsArrived + v.ToldWithDrawing + v.ToldAtRestart + v.Welcomes + v.Snapshots, Is.EqualTo(0));
            Assert.That(v.Others.KeptCount + v.Others.Snapshots, Is.EqualTo(0));
            t.Take();
            v.Advance(5000);
            Assert.That(t.Take(), Is.Empty, "what waited went with the match");
            // a new match tells through the same handlers
            v.OnWelcome(Welcome(0), 0);
            v.OnSnapshot(Snap(10, None, Hit(2, HitZone.Limb, 5)), 0);
            Assert.That(t.Take(), Is.EqualTo(new[] { "welcome 0", "hit 10 2" }));
            Assert.That(t.Welcomed.Again, Is.False, "the new match's first WELCOME");
        }

        // --- no garbage --------------------------------------------------------------------------------------------------

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocatedPerSnapshotOrFrame()
        {
            // A squad's frames with every handler listening: a snapshot every other frame with 7 others and 8 to 11 events
            // (one of each kind but the walls'; every 10th a wall up and hit, and the one before it taken down, but for
            // every 3rd, which leaves when its life passed), Advance every frame; a ROUND every 1000 frames (a new round's
            // PREP every 5000th: the walls go), the ROSTER again every 1000th; every 300th frame the line stops for 40.
            var v = new MatchView();
            v.Shot += (in MatchShot e) => allTold += e.Tick;
            v.Hit += (in MatchHit e) => allTold += e.Tick;
            v.Hurt += (in MatchHurt e) => allTold += e.Tick;
            v.Down += (in MatchDown e) => allTold += e.Tick;
            v.Revived += (in MatchRevived e) => allTold += e.Tick;
            v.FragThrown += (in MatchFragThrown e) => allTold += e.Tick;
            v.Boom += (in MatchBoom e) => allTold += e.Tick;
            v.WallUp += (in MatchWall e) => allTold += e.Tick;
            v.WallHp += (in MatchWallHp e) => allTold += e.Tick;
            v.WallGone += (in MatchWallGone e) => allTold += e.Tick;
            v.Noise += (in MatchNoise e) => allTold += e.Tick;
            v.RoundChanged += (in MatchRoundInfo e) => allTold++;
            v.RosterChanged += () => allTold++;
            v.OnWelcome(Welcome(0), 0);
            MatchRoomMessage roster = Roster((0, 0, "A"), (1, 0, "B"), (2, 1, "C"), (3, 1, "D"));
            v.OnMessage(roster, 0);
            var rm = new MatchRoomMessage { Type = RoomMsg.Round };
            rm.Round.Teams = 2;
            rm.Round.Flags = RoundFlags.Zone;
            rm.Round.ZoneStartR = 640;
            rm.Round.Stage2 = 90;
            var s = new MatchSnapshot();
            int k = 0, walls = 0;
            uint tick = 100;
            double now = 0, sum = 0;
            Action frame = () =>
            {
                k++;
                now += TickMs;
                bool frozen = k % 300 >= 260;
                if (k % 1000 == 0)
                {
                    rm.Round.Phase = (byte)(k % 5000 == 0 ? MatchPhase.Prep : MatchPhase.Fight);
                    rm.Round.Round = (byte)(k / 5000 + 1);
                    rm.Round.PhaseStart = tick;
                    rm.Round.FightStart = tick;
                    v.OnMessage(rm, now);
                    v.OnMessage(roster, now);
                }
                if (k % 2 == 0 && !frozen)
                {
                    tick = (uint)(now / TickMs) + 100;
                    s.Clear();
                    s.Tick = tick;
                    s.Me.Hp = (ushort)(k % 2000);
                    for (int i = 0; i < 7; i++)
                    {
                        ref MatchOther o = ref s.Others[s.OtherCount++];
                        o.Slot = (byte)(i + 1);
                        o.X = (short)(tick * 6 + i * 100);
                        o.Flags = (ushort)(OtherFlags.Seen | (k % 7 == i ? OtherFlags.Fired : 0));
                    }
                    s.Events[s.EventCount++] = Shot(k % 4, 1, 1, 1);
                    s.Events[s.EventCount++] = Hit(2, HitZone.Body, 10);
                    s.Events[s.EventCount++] = Hurt(HurtCause.Gun, 3, 4, HitZone.Head, 2);
                    s.Events[s.EventCount++] = Down(k % 5, (k + 2) % 5, 1, DownFlags.Out);
                    s.Events[s.EventCount++] = Revived((k + 1) % 5, k % 3);
                    s.Events[s.EventCount++] = Frag(k & 0xff, 2, 0, 1, 0, 1, 1, 1);
                    s.Events[s.EventCount++] = Boom((k - 60) & 0xff, 0, 0, 0);
                    if (k % 20 == 0)
                    {
                        walls++;
                        s.Events[s.EventCount++] = Wall(walls & 0xff, 1, 2, 2, 0);
                        s.Events[s.EventCount++] = WallHp(walls & 0xff, 300);
                        if ((walls - 1) % 3 != 0) s.Events[s.EventCount++] = WallGone((walls - 1) & 0xff);
                    }
                    s.Events[s.EventCount++] = Noise(NoiseWhat.Footsteps, 2, 0, 2);
                    v.OnSnapshot(s, now);
                }
                v.Advance(now);
                sum += v.WallCount + v.Me.Hp + v.Waiting;
                if (v.TryGetWall(k & 0xff, out MatchWall w) && w.Hp > 1e9) throw new InvalidOperationException();
            };
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(frame, 10000), Is.EqualTo(0), "bytes allocated by 10000 frames");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono (its Boehm collector) counts no thread's bytes: the Test Framework's GC.Alloc recorder
                // does, if the profiler records here at all (it must see the 1 KB array first, else its "nothing" below
                // would prove nothing). (Unity's Is and its extension method are named in full: a `using` of their
                // namespace would make every Is in this file ambiguous.)
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + S(probe) + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                frame();
                Assert.That(() => { for (int i = 0; i < 10000; i++) frame(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "10000 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + S(probe) + " of 4096 bytes on this runtime");
#endif
            }
            // (and the frames did what a match's do)
            TestContext.WriteLine(I(v.Told) + " events told (" + I(v.ToldAsArrived) + " as they arrived, " + I(v.ToldWithDrawing)
                + " with the drawing), walls cleared " + I(v.WallsCleared) + ", expired " + I(v.WallsExpired) + ", unknown " + I(v.UnknownWalls));
            Assert.That(v.Snapshots, Is.GreaterThan(4000));
            Assert.That(v.Told, Is.GreaterThan(30000));
            Assert.That(v.ToldAsArrived, Is.GreaterThan(12000));
            Assert.That(v.ToldWithDrawing, Is.GreaterThan(15000));
            Assert.That(v.WallsExpired, Is.GreaterThan(30));
            Assert.That(v.WallsCleared, Is.GreaterThan(5));
            Assert.That(v.QueueGrown, Is.EqualTo(0));
            Assert.That(sum, Is.GreaterThan(0));
            Assert.That(v.Others.RenderTick, Is.GreaterThan(10000));
        }
    }
}
