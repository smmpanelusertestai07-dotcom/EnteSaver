// netarena lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineArenaViewTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// OnlineArenaView, the online match as the HUD, the pause menu and the effects read it, on a MatchSession whose client
// hears the room's word from the test (WELCOME, ROSTER, ROUND and ERROR put into its MatchView by hand; the session's own
// frame off), the room's tick the test's (TickClock), a HUD and the screens over the match as fakes that write down what
// they are told, and the sounds as the audio fake hears them. As arena.gd and team_arena.gd show the match:
// - the room's phases as arena.gd's (the LOBBY and a PREP 0, the FIGHT 1, END and VOID 2, the BREAK 3) and its clocks at
//   the room's tick (the PREP's seconds, the fight's, the fight's time left);
// - a team match's PREP: the pick panel on last_pick for the PREP less a second, "EVERY FIGHTER PICKS A GUN", the pick
//   going out as PICK; a panel still open closed by the fight; a room's fixed gun as "WEAPON: <GUN>" with no panel; under
//   the match's cover (OnlineCurtain) the panel, or the other side's pick, waits until it goes;
// - the 1 vs 1's picker (the panel on preselected_pick, the cooldowns of the picks seen, the rounds' strip) and the one
//   who watches ("<NAME> IS PICKING THE WEAPON", "<NAME> PICKED: <GUN>"), a round that keeps its gun ("WEAPON: <GUN>");
// - ERROR BAD_PICK opening the panel again on the first gun the room allows with the refused gun marked, NOT_NOW closing
//   it, an ERROR about anything else saying nothing;
// - the first fight counted once, round 1's banded; a phone that first hears of the match in a fight shows none of the start;
//   one back in the next round's fight has its HUD on and the round before forgotten;
// - the round's end: the pause closed, the HUD let go and stopped, the break's show with the scores and the next round's
//   sub-line, the stings;
// - the pause (the HUD's gear): once, never at the match's end, the controls let go and deaf under it, back to normal
//   when it closes; opened in a BREAK it stays through it (pause_menu.gd _process) until the next round's end;
// - the kill feed: the 1 vs 1's lines and its kill or out banner once whichever of the DOWN and the ROUND comes last,
//   ELIMINATED BY with the damage taken from the killer; the team feed's KNOCKED, BLED OUT, a frag of one's own, the
//   zone, REVIVED with the reviver's gun, the knock and kill banners for the player's own, the scoreboard's rows;
// - HIT and HURT to the controls' hit_landed and damaged (a hidden attacker put where the room says the hurt came from);
// - another's shot heard and an enemy's revealed (never an ally's), NOISE's sound and marks, a frag's throw and blast;
//   the player's own shot (the kick's kept share in the aim, perform_shot's sound, _melee's swish and hit); the same shown on
//   its own input tick, a round trip ahead of the room's word (flash, sound, tracers, kick), and with the word only what it
//   met; one the room refused taken back;
// - the match result's keys (team_arena.gd's in a team match), the mode's name;
// - a frame allocating nothing; after the LOADING's warm-up a shot making no object and allocating nothing;
// - and on the loopback room (Tests/Net.Protocol/Match), with the session's own frames: the view moved over to a new
//   client, round 1 followed from the lobby, a PICK reaching the room, the pause over a match that never stands still, and
//   every shot of a held trigger seen and heard in the frame its input leaves in, once.
// Nothing here leaves the machine (the loopback is in memory).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;

namespace WolfArena.Game.Online.Tests
{
    // The match protocol's zone (HIT's and HURT's): inside WolfArena.Game the name alone is Game's HitZone, the hit box
    // component main has now.
    using HitZone = WolfArena.Net.Protocol.Match.HitZone;

    public class OnlineArenaViewTests
    {
        const double FrameMs = 1000.0 / 60;
        const ushort AllGuns = 0x0FFF;               // ROUND's pick mask: every pickable gun
        static readonly ushort NoSks = (ushort)(AllGuns & ~(1 << 10));

        double now, tick;
        MatchSession session;
        MatchControls controls;
        OnlineArenaView arena;
        ArenaHud hud;
        PauseScreens screens;
        HeardAudio audio;
        readonly MatchRoomMessage msg = new MatchRoomMessage();

        [SetUp]
        public void AnArenaViewOnASessionThatHearsTheTest()
        {
            Services.Reset();                       // no GameState: a new install (nothing counted or saved here)
            audio = new HeardAudio();
            Services.Register<IAudio>(audio);
            now = 0;
            tick = 0;
            var go = new GameObject("Online arena view (test)");
            session = go.AddComponent<MatchSession>();
            session.Clock = () => now;
            // a client and its view, no socket (not a match url): the room's word comes from the test
            Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
            session.enabled = false;
            controls = go.AddComponent<MatchControls>();
            controls.Session = session;
            arena = go.AddComponent<OnlineArenaView>();
            arena.enabled = false;
            arena.Session = session;
            arena.Controls = controls;
            arena.TickClock = () => tick;
            controls.Arena = arena;
            screens = new PauseScreens();
            arena.Screens = screens;
            hud = new ArenaHud();
            arena.BindHud(hud);
            arena.Bind();
        }

        [TearDown]
        public void NothingLeft()
        {
            if (session != null)
                UnityEngine.Object.DestroyImmediate(session.gameObject);
            foreach (EffectsRunner r in UnityEngine.Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                UnityEngine.Object.DestroyImmediate(r.gameObject);
            }
            Services.Reset();
        }

        // ------------------------------------------------------------------ the room's word, by hand

        MatchView View => session.Client.View;

        void Welcome(MatchMode mode, byte you = 0, byte team = 0, byte rounds = 5, GunMode gunMode = GunMode.Pick,
            byte gun = MatchProtocol.None)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = you, Team = team, Mode = (byte)mode,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 8,
                Tick = 0, NextSeq = 0, Rounds = rounds, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100,
                Jump = 100, GunMode = (byte)gunMode, Gun = gun,
            };
            Assert.That(View.OnWelcome(in w, now), Is.True);
        }

        void Roster(params (int slot, int team, string name)[] players)
        {
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            foreach ((int slot, int team, string name) in players)
                msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
                {
                    Slot = (byte)slot, Team = (byte)team, Flags = RosterFlags.Connected, Name = name, Outfit = "default",
                };
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        // the 1 vs 1's two, or a DUO of two teams of two (the player WOLF in slot 0, team 0)
        void Solo(byte rounds = 5)
        {
            Welcome(MatchMode.Solo, rounds: rounds);
            Roster((0, 0, "WOLF"), (1, 1, "RIVAL"));
        }

        void Duo()
        {
            Welcome(MatchMode.Duo);
            Roster((0, 0, "WOLF"), (1, 0, "MATE"), (2, 1, "FOE1"), (3, 1, "FOE2"));
        }

        void Round(MatchPhase phase, int round, uint start, uint end, byte winner = MatchProtocol.None, byte gun = MatchProtocol.None,
            byte picker = MatchProtocol.None, ushort mask = 0, int score0 = 0, int score1 = 0, uint fightStart = 0, bool closes = true)
        {
            msg.Clear();
            msg.Type = RoomMsg.Round;
            MatchRound r = msg.Round;
            r.Phase = (byte)phase;
            r.Round = (byte)round;
            r.PhaseStart = start;
            r.PhaseEnd = end;
            r.Teams = 2;
            r.Scores[0] = (byte)score0;
            r.Scores[1] = (byte)score1;
            r.LastWinner = winner;
            r.Flags = closes ? RoundFlags.Zone : default;
            r.Gun = gun;
            r.Picker = picker;
            r.PickMask = mask;
            r.ZoneStartR = MatchQuant.ZoneR16(40);
            r.Stage2 = 90;
            r.FightStart = fightStart;
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        void Refused(MatchErrorCode code, byte about = ClientMsg.Pick)
        {
            msg.Clear();
            msg.Type = RoomMsg.Error;
            msg.Code = (byte)code;
            msg.About = about;
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        // round 1 from the lobby to its fight (PREP 0 .. 600, the fight from 600), the room's tick at the fight's start
        void ToRoundOnesFight(byte gun = MatchProtocol.None, byte picker = MatchProtocol.None)
        {
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600, gun: gun, picker: picker, mask: picker == MatchProtocol.None ? (ushort)0 : AllGuns);
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, gun: gun, picker: picker, fightStart: 600);
        }

        static int Count(List<string> lines, string line)
        {
            int n = 0;
            foreach (string l in lines)
            {
                if (l == line)
                    n++;
            }
            return n;
        }

        static string N(double d) => d.ToString(CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ the room waits for its players

        // the 1 vs 1's room before the other one is in: the room has his seat, and no name for him yet
        void AloneInTheRoom()
        {
            Welcome(MatchMode.Solo);
            OtherIs("", 0);
            Round(MatchPhase.Lobby, 0, 0, 0);
        }

        void OtherIs(string name, byte flags)
        {
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer { Slot = 0, Team = 0, Flags = RosterFlags.Connected, Name = "WOLF", Outfit = "default" };
            msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer { Slot = 1, Team = 1, Flags = flags, Name = name, Outfit = "default" };
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        [Test]
        public void TheFasterPhoneSaysWhomItsMatchWaitsForAndNobodyReconnects()
        {
            AloneInTheRoom();
            Assert.That(arena.Phase, Is.EqualTo(0));
            Assert.That(arena.PrepLeft, Is.EqualTo(0f), "no countdown yet");
            Assert.That(((OnlineFighterView)arena.Bot).Away, Is.False, "he has not been there: no RECONNECTING...");
            Assert.That(arena.PickNote, Is.EqualTo("WAITING FOR YOUR OPPONENT..."), "nobody told this phone his name");
            Assert.That(arena.PickNote, Is.SameAs(arena.PickNote), "made once: the HUD asks every frame");

            OtherIs("RIVAL", RosterFlags.Connected);
            Assert.That(arena.PickNote, Is.EqualTo("WAITING FOR RIVAL..."), "in, and still loading");

            Round(MatchPhase.Prep, 1, 0, 600, gun: 3);
            Assert.That(arena.PickNote, Is.EqualTo("WEAPON: M1014"), "the round's own line");
            OtherIs("RIVAL", 0);
            Assert.That(((OnlineFighterView)arena.Bot).Away, Is.True, "his line drops in the match: RIVAL RECONNECTING...");
        }

        [Test]
        public void TheNameTheLobbyKnowsIsSaidBeforeTheRoomKnowsIt()
        {
            Services.Register(new GameState(new SocialFiles(), new SocialClock(), null, new SocialLog()) { TeamMatch = new GDict { ["vs"] = "RAVI" } });
            AloneInTheRoom();
            Assert.That(arena.PickNote, Is.EqualTo("WAITING FOR RAVI..."), "as the loading page named him");
            OtherIs("RAVI", RosterFlags.Left);
            Assert.That(arena.PickNote, Is.EqualTo("RAVI LEFT"), "for good: nobody to wait for any more");
        }

        /// Both in at once: the round begins with the last one's own READY, and his phone says WAITING in none of the pictures before.
        [Test]
        public void WhoComesLastReadsNoWaiting()
        {
            Welcome(MatchMode.Solo);
            OtherIs("RIVAL", RosterFlags.Connected | RosterFlags.Ready);
            Round(MatchPhase.Lobby, 0, 0, 0);
            Assert.That(arena.PickNote, Is.EqualTo(""), "RIVAL is in and ready");
            OtherIs("RIVAL", RosterFlags.Ready);
            Assert.That(arena.PickNote, Is.EqualTo("WAITING FOR RIVAL..."), "he was ready, and his line dropped");
            Assert.That(((OnlineFighterView)arena.Bot).Away, Is.False, "that says it: no RECONNECTING... beside it");
        }

        // ------------------------------------------------------------------ the phases, the clocks, the PREP's note

        [Test]
        public void TheRoomsPhasesAreArenaGdsPhasesOnTheRoomsClock()
        {
            Solo();
            Assert.That(arena.Phase, Is.EqualTo(0), "before any ROUND: the PREP's");
            Assert.That(arena.RoundIndex, Is.EqualTo(1));
            Round(MatchPhase.Lobby, 0, 0, 0);
            Assert.That(arena.Phase, Is.EqualTo(0), "the LOBBY");
            Assert.That(arena.RoundIndex, Is.EqualTo(1), "round 0 shows as 1");
            tick = 60;
            Round(MatchPhase.Prep, 1, 0, 300, gun: 3);
            Assert.That(arena.Phase, Is.EqualTo(0));
            Assert.That(arena.PrepLeft, Is.EqualTo(4f), "(300 - 60) / 60 s");
            Assert.That(arena.Elapsed, Is.EqualTo(0f), "no fight yet");
            Assert.That(arena.PickNote, Is.EqualTo("WEAPON: M1014"), "a round whose gun is set and nobody picks");
            Assert.That(hud.TipsTime, Is.EqualTo(HudTips.SECONDS), "round 1 of a profile's first match: the tips");
            Assert.That(hud.MatchOver, Is.False);

            tick = 360;
            Round(MatchPhase.Fight, 1, 300, 300 + 110 * 60, gun: 3, fightStart: 300);
            Assert.That(arena.Phase, Is.EqualTo(1));
            Assert.That(arena.PrepLeft, Is.EqualTo(0f));
            Assert.That(arena.Elapsed, Is.EqualTo(1f), "(360 - 300) / 60 s into the fight");
            Assert.That(arena.TimeLeft, Is.EqualTo(109f), "round_rules.gd fight_time: stage 1's 20 s and ROUND's stage2 90 s, less 1 s");
            tick = 420;
            Assert.That(arena.Elapsed, Is.EqualTo(2f), "the clocks run with the room's tick");
            Assert.That(arena.TimeLeft, Is.EqualTo(108f));
            Assert.That(arena.PickedWeapon, Is.EqualTo("sg"), "the 1 vs 1's round gun (ROUND's)");
            Assert.That(arena.MatchTime, Is.EqualTo(2f));

            tick = 600;
            Round(MatchPhase.Break, 1, 600, 900, winner: 0, gun: 3, score0: 1, fightStart: 300);
            Assert.That(arena.Phase, Is.EqualTo(3));
            Assert.That(arena.ScorePlayer, Is.EqualTo(1));
            Assert.That(arena.ScoreBot, Is.EqualTo(0));
            Assert.That(arena.MatchTime, Is.EqualTo(5f), "the fight's 300 ticks kept once it ended");
            tick = 900;
            Round(MatchPhase.End, 1, 900, 1500, winner: 0, gun: 3, score0: 2, fightStart: 300);
            Assert.That(arena.Phase, Is.EqualTo(2));
            Round(MatchPhase.Void, 1, 1000, 0, winner: 0, gun: 3, score0: 2, fightStart: 300);
            Assert.That(arena.Phase, Is.EqualTo(2), "a voided match ends too");
            Assert.That(arena.RoundsToWin, Is.EqualTo(5), "WELCOME's rounds");
            Assert.That(arena.Online, Is.True);
            Assert.That(arena.Practice, Is.False);
        }

        // ------------------------------------------------------------------ the zone: the flood

        /// The flood lies round the room's own circle and follows it every frame, in the 1 vs 1 and in a team match; none of it is seen in the PREP,
        /// in the first seconds, and in a room whose zone never closes.
        [Test]
        public void TheFloodLiesRoundTheRoomsCircle([Values(MatchMode.Solo, MatchMode.Duo)] MatchMode mode)
        {
            var map = new MapBuilder();
            map.Build(arena.transform);
            ZoneWall flood = null;
            try
            {
                arena.Map = map;
                arena.Bind();
                flood = arena.Flood;
                Assert.That(flood, Is.Not.Null, "made with the map, not in the first fight");
                if (mode == MatchMode.Solo)
                    Solo();
                else
                    Duo();
                void At(uint now, int pictures = 1)
                {
                    tick = now;
                    for (int i = 0; i < pictures; i++)
                    {
                        arena.Step(1f / 60f);
                        flood.Frame(1f / 60f);
                    }
                }
                Round(MatchPhase.Prep, 1, 0, 300, gun: 3);
                At(60, 6);
                Assert.That(flood.AnyWater || flood.Water.Drawn, Is.False, "the PREP");
                const uint FIGHT = 300, END = FIGHT + 110 * 60;
                Round(MatchPhase.Fight, 1, FIGHT, END, gun: 3, fightStart: FIGHT);
                At(FIGHT + 60, 2);
                Assert.That(flood.Visible, Is.True);
                Assert.That(flood.AnyWater || flood.Water.Drawn, Is.False, "the first seconds: the hall is dry");
                float was = 40f;
                foreach (uint s in new uint[] { 70, 71, 100 })
                {
                    At(FIGHT + s * 60);
                    Assert.That(View.ZoneAt(tick, out double x, out double z, out double r), Is.True);
                    Assert.That((flood.Center, flood.Radius), Is.EqualTo((new Vector3((float)x, 0f, -(float)z), (float)r)), s + " s: the room's circle");
                    Assert.That(flood.AnyWater && flood.Water.Drawn, Is.True, s + " s");
                    Assert.That(flood.Radius, Is.LessThan(was));
                    was = flood.Radius;
                }
                Round(MatchPhase.Fight, 2, FIGHT, END, gun: 3, fightStart: FIGHT, closes: false);
                At(FIGHT + 100 * 60, 2);
                Assert.That(flood.AnyWater || flood.Water.Drawn, Is.False, "a room without it");
            }
            finally
            {
                flood?.Dispose();
                map.Dispose();
            }
        }

        /// The horn sounds once, as the room's flood starts to come, in the 1 vs 1 too; not for who comes back long after.
        [Test]
        public void TheHornSoundsOnceAsTheRoomsFloodStarts([Values(MatchMode.Solo, MatchMode.Duo)] MatchMode mode)
        {
            if (mode == MatchMode.Solo)
                Solo();
            else
                Duo();
            int Horns() => audio.Calls.FindAll(c => c == "Play " + WaterSounds.HORN + " -12").Count;
            void At(uint now)
            {
                tick = now;
                arena.Step(1f / 60f);
            }
            const uint FIGHT = 300, LONG = 110 * 60, NEXT = FIGHT + LONG + 600;
            Round(MatchPhase.Fight, 1, FIGHT, FIGHT + LONG, gun: 3, fightStart: FIGHT);
            for (uint s = 1; s < 20; s++)
                At(FIGHT + s * 60);
            Assert.That(Horns(), Is.Zero, "the hall is dry");
            for (uint t = 0; t < 180; t++)
                At(FIGHT + 20 * 60 + t);
            Assert.That(Horns(), Is.EqualTo(1));
            Round(MatchPhase.Prep, 2, FIGHT + LONG, NEXT, gun: 3);
            At(NEXT - 60);
            Round(MatchPhase.Fight, 2, NEXT, NEXT + LONG, gun: 3, fightStart: NEXT);
            At(NEXT + 60 * 60);
            At(NEXT + 60 * 60 + 1);
            Assert.That(Horns(), Is.EqualTo(1), "a phone that was away while this round's came");
        }

        // ------------------------------------------------------------------ the pick

        /// Everyone has picked: the room ends the PREP sooner (the server's rules.js). The phone's count follows, and nothing of
        /// the PREP begins again.
        [Test]
        public void WhenEveryoneHasPickedTheCountFollowsTheRoom()
        {
            Duo();
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            hud.Pick("groza");
            tick = 120;
            Assert.That(arena.PrepLeft, Is.EqualTo(8f));
            int calls = hud.Calls.Count, sounds = audio.Calls.Count;
            Round(MatchPhase.Prep, 1, 0, 120 + 336);
            Assert.That(arena.PrepLeft, Is.EqualTo(5.6f).Within(1e-6), "0.6 s to see it, then PREPARE 5");
            Assert.That(hud.Calls.Count, Is.EqualTo(calls), "no second panel, no tips again");
            Assert.That(audio.Calls.Count, Is.EqualTo(sounds));
            Assert.That(arena.PickedWeapon, Is.EqualTo("groza"));
            Assert.That(arena.Phase, Is.EqualTo(0));
            tick = 456;
            Round(MatchPhase.Fight, 1, 456, 456 + 110 * 60, fightStart: 456);
            Assert.That(arena.Phase, Is.EqualTo(1));
        }

        [Test]
        public void ATeamPrepOpensThePanelOnLastPickAndThePickGoesOut()
        {
            Duo();
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            Assert.That(hud.Calls, Has.Member("OpenWeaponPick ar|9|-|-"),
                "the panel on last_pick (a new install's: DEFAULT_PICK) for the PREP's 10 s less 1, no cooldowns, no strip");
            Assert.That(hud.Options, Is.EqualTo(OnlineGuns.Pickable()), "weapons.gd PICKABLE");
            Assert.That(arena.PickNote, Is.EqualTo(OnlineArenaView.TEAM_PICK_NOTE));
            Assert.That(arena.PickedWeapon, Is.EqualTo(""), "nothing picked yet");
            Assert.That(arena.PickCooldowns(), Is.Empty);
            Assert.That(arena.LegalPick("sks"), Is.EqualTo("sks"), "any pickable gun in a team match");
            Assert.That(arena.LegalPick("fists"), Is.EqualTo(OnlineGuns.DEFAULT_PICK));

            long failed = session.Client.Socket.SendsFailed;
            hud.Pick("groza");
            Assert.That(arena.PickedWeapon, Is.EqualTo("groza"), "the pick sent this PREP");
            Assert.That(session.Client.Socket.SendsFailed, Is.EqualTo(failed + 1), "PICK went to the socket (none is open here)");

            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, fightStart: 600);
            Assert.That(hud.Calls, Has.No.Member("CloseWeaponPick"), "the panel closed itself on the pick");
            Assert.That(arena.PickNote, Is.EqualTo(""));
            Assert.That(arena.Counted, Is.True, "round 1's fight, seen from its PREP: the match counts");
            Assert.That(hud.Calls, Has.Member("ShowRoundBanner 1||"), "round 1's band (no map here: no area's name)");
            Assert.That(audio.Calls, Has.Member("Play countdown_go 0"));
        }

        [Test]
        public void TheFightClosesAPanelStillOpen()
        {
            Duo();
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            Assert.That(hud.WeaponPicking(), Is.EqualTo("pick"));
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, fightStart: 600);
            Assert.That(Count(hud.Calls, "CloseWeaponPick"), Is.EqualTo(1), "the room took the gun the fighter had: a PICK now is NOT_NOW");
            Assert.That(hud.WeaponPicking(), Is.EqualTo(""));
        }

        [Test]
        public void ARoomsFixedGunIsSaidAndNobodyPicks()
        {
            Welcome(MatchMode.Duo, gunMode: GunMode.Fixed, gun: 5);
            Roster((0, 0, "WOLF"), (1, 0, "MATE"), (2, 1, "FOE1"), (3, 1, "FOE2"));
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600, gun: 5);
            Assert.That(arena.PickNote, Is.EqualTo("WEAPON: FALCON SR"));
            Assert.That(hud.WeaponPicking(), Is.EqualTo(""), "no panel");
            Assert.That(hud.Calls, Has.No.Member("OpenWeaponPick ar|9|-|-"));
        }

        [Test]
        public void TheSoloPickerPicksWithTheCooldownsOfThePicksSeen()
        {
            Solo(rounds: 2);
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600, picker: 0, mask: AllGuns);
            // the strip of the match's 3 rounds: the player picks rounds 1-2, the other one round 3
            Assert.That(hud.Calls, Has.Member("OpenWeaponPick ar|9||TTF"), "the panel on preselected_pick, nothing on cooldown yet");
            Assert.That(arena.PickNote, Is.EqualTo(""), "the picker's own panel says it");
            hud.Pick("sks");
            Assert.That(arena.PickedWeapon, Is.EqualTo(""), "ROUND's gun: not taken by the room yet");
            Round(MatchPhase.Prep, 1, 0, 600, gun: 10, picker: 0, mask: AllGuns);
            Assert.That(arena.PickedWeapon, Is.EqualTo("sks"));
            Assert.That(arena.PickNote, Is.EqualTo(""), "the player's own pick: no line");
            Assert.That(arena.Picks[1], Is.EqualTo("sks"), "the pick of rounds 1-2");

            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, gun: 10, picker: 0, fightStart: 600);
            tick = 1200;
            Round(MatchPhase.Break, 1, 1200, 1500, winner: 0, gun: 10, score0: 1, fightStart: 600);
            Assert.That(hud.Calls, Has.Member("ShowBreak ROUND WON|1|0|1|2||MATCH POINT!"));
            tick = 1500;
            Round(MatchPhase.Prep, 2, 1500, 2100, gun: 10, score0: 1);
            Assert.That(arena.PickNote, Is.EqualTo("WEAPON: SKS"), "round 2 keeps round 1's pick");
            tick = 2100;
            Round(MatchPhase.Fight, 2, 2100, 2100 + 110 * 60, gun: 10, score0: 1, fightStart: 2100);
            tick = 2700;
            Round(MatchPhase.Break, 2, 2700, 3000, winner: 1, gun: 10, score0: 1, score1: 1, fightStart: 2100);
            Assert.That(hud.Calls, Has.Member("ShowBreak ROUND LOST|1|1|-1|3||FINAL ROUND"));
            arena.Step(0.6f);
            Assert.That(audio.Calls, Has.Member("Play round_lost -2.5"));
            arena.Step(4.7f);
            Assert.That(audio.Calls, Has.Member("Play match_point -3"), "with FINAL ROUND on the break's band");

            // round 3, the second pair's first round, and the room names the player its picker: the strip marks round 3
            // alone as the player's, the SKS of rounds 1-2 is on cooldown and the room's mask leaves it out
            hud.Calls.Clear();
            tick = 3000;
            Round(MatchPhase.Prep, 3, 3000, 3600, picker: 0, mask: NoSks, score0: 1, score1: 1);
            Assert.That(hud.Calls, Has.Member("OpenWeaponPick ar|9|sks=4|FFT"),
                "round 1's SKS on cooldown for 4 more rounds (its pair and COOLDOWN_ROUNDS 4)");
            Assert.That(arena.PickCooldowns()["sks"], Is.EqualTo(4));
            Assert.That(arena.LegalPick("sks"), Is.EqualTo("ar"), "not allowed: the first gun the room allows");
            Assert.That(arena.LegalPick("smg"), Is.EqualTo("smg"));
        }

        [Test]
        public void TheOtherSideWatchesThePickThenSeesIt()
        {
            Solo(rounds: 2);
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600, picker: 1, mask: AllGuns);
            Assert.That(arena.PickNote, Is.EqualTo("RIVAL IS PICKING THE WEAPON"));
            Assert.That(hud.Calls, Has.Member("WatchWeaponPick RIVAL|9||FFT"));
            Round(MatchPhase.Prep, 1, 0, 600, gun: 6, picker: 1, mask: AllGuns);
            Assert.That(arena.PickNote, Is.EqualTo("RIVAL PICKED: AK47"));
            Assert.That(arena.PickedWeapon, Is.EqualTo("ak"));
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, gun: 6, picker: 1, fightStart: 600);
            Assert.That(Count(hud.Calls, "CloseWeaponPick"), Is.EqualTo(1), "the watching panel closes at the fight");
            Assert.That(arena.PickNote, Is.EqualTo(""));
        }

        [Test]
        public void BadPickOpensThePanelAgainAndNotNowClosesIt()
        {
            Solo(rounds: 2);
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600, picker: 0, mask: NoSks);
            Assert.That(arena.SendPick("sks"), Is.False, "no socket open here: nothing went, but it was asked");
            hud.Calls.Clear();
            tick = 120;
            Refused(MatchErrorCode.BadPick);
            Assert.That(hud.Calls, Is.EqualTo(new[] { "OpenWeaponPick ar|7|sks=1|TTF" }),
                "the panel again on the first gun the room allows, for the PREP left less 1 s, the refused gun marked");
            hud.Calls.Clear();
            Refused(MatchErrorCode.NotNow);
            Assert.That(hud.Calls, Is.EqualTo(new[] { "CloseWeaponPick" }));
            Refused(MatchErrorCode.NotNow);
            Refused(MatchErrorCode.BadPick, ClientMsg.Ready);
            Assert.That(hud.Calls.Count, Is.EqualTo(1), "nothing open to close; an ERROR about anything but PICK says nothing here");
            tick = 570;
            Refused(MatchErrorCode.BadPick);
            Assert.That(hud.Calls.Count, Is.EqualTo(1), "half a second left: no panel again");
        }

        [Test]
        public void UnderTheMatchsCoverTheGunPageWaitsForThePrepThatIsLeft()
        {
            Duo();
            arena.Covered = true;
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            Assert.That(hud.Calls, Has.None.StartsWith("OpenWeaponPick"), "no page behind the cover for a finger to press");
            Assert.That(hud.WeaponPicking(), Is.EqualTo(""));
            tick = 120;
            arena.Covered = false;
            Assert.That(hud.Calls, Has.Member("OpenWeaponPick ar|7|-|-"), "as the cover goes: the PREP's 8 s left, less 1");
            Assert.That(arena.PickNote, Is.EqualTo(OnlineArenaView.TEAM_PICK_NOTE));
            hud.Pick("groza");
            arena.Covered = true;
            arena.Covered = false;
            Assert.That(hud.Calls.FindAll(c => c.StartsWith("OpenWeaponPick", StringComparison.Ordinal)).Count, Is.EqualTo(1), "once a PREP");
        }

        [Test]
        public void UnderTheMatchsCoverTheOtherSidesPickIsSaidAsItGoes()
        {
            Solo(rounds: 2);
            arena.Covered = true;
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600, picker: 1, mask: AllGuns);
            Assert.That(hud.Calls, Has.None.StartsWith("WatchWeaponPick"));
            Round(MatchPhase.Prep, 1, 0, 600, gun: 6, picker: 1, mask: AllGuns);
            tick = 120;
            arena.Covered = false;
            Assert.That(arena.PickNote, Is.EqualTo("RIVAL PICKED: AK47"));
            Assert.That(hud.WeaponPicking(), Is.EqualTo(""), "nothing left to watch");
            Assert.That(arena.PickedWeapon, Is.EqualTo("ak"));
        }

        [Test]
        public void AFightThatBeganUnderTheCoverOpensNoGunPage()
        {
            Duo();
            arena.Covered = true;
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, fightStart: 600);
            arena.Covered = false;
            Assert.That(hud.Calls, Has.None.StartsWith("OpenWeaponPick"));
            Assert.That(arena.PickNote, Is.EqualTo(""));
            Assert.That(arena.Counted, Is.True, "the match counts as ever");
        }

        // ------------------------------------------------------------------ round 1's count, the round's end, the pause

        [Test]
        public void APhoneThatFirstHearsOfTheMatchInAFightShowsNoneOfRoundOnesStart()
        {
            Duo();
            tick = 900;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, fightStart: 600);
            Assert.That(arena.Phase, Is.EqualTo(1));
            Assert.That(arena.Counted, Is.True, "it plays this fight: the match counts (what the room decides is its result)");
            Assert.That(hud.Calls, Has.No.Member("ShowRoundBanner 1||"));
            Assert.That(audio.Calls, Has.No.Member("Play countdown_go 0"));
        }

        [Test]
        public void ALineLostInTheFirstPrepAndBackInALaterFightCountsTheMatchOnce()
        {
            Duo();
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            Assert.That(arena.Counted, Is.False);
            tick = 3000;
            Round(MatchPhase.Fight, 2, 3000, 3000 + 110 * 60, score0: 1, fightStart: 3000);
            Assert.That(arena.Counted, Is.True);
            Assert.That(hud.Calls, Has.No.Member("ShowRoundBanner 1||"), "round 1's band is round 1's");
        }

        [Test]
        public void BackInTheNextRoundsFightAfterALineLostInTheBreakTheHudGoesOn()
        {
            Solo();
            ToRoundOnesFight();
            arena.TellDown(new MatchDown { Victim = 1, By = 0, Weapon = 5, Flags = DownFlags.Out });
            Assert.That(((OnlineFighterView)arena.Bot).Alive, Is.False);
            tick = 1200;
            Round(MatchPhase.Break, 1, 1200, 1560, winner: 0, score0: 1, fightStart: 600);
            Assert.That(hud.MatchOver, Is.True, "the BREAK stops the HUD");
            tick = 2000;                            // (round 2's PREP went by without this phone)
            Round(MatchPhase.Fight, 2, 1900, 1900 + 110 * 60, score0: 1, fightStart: 1900);
            Assert.That(hud.MatchOver, Is.False, "stick, buttons and crosshair again");
            Assert.That(((OnlineFighterView)arena.Bot).Alive, Is.True, "everyone is in again");
            Assert.That(arena.EliminatedBy.Count, Is.EqualTo(0));
            hud.Calls.Clear();
            tick = 2400;
            Round(MatchPhase.Break, 2, 2400, 2760, winner: 0, score0: 2, fightStart: 1900);
            Assert.That(hud.Calls.Exists(c => c.StartsWith("KillBanner", StringComparison.Ordinal)), Is.False, "round 1's kill is not told again");
        }

        [Test]
        public void TheRoundsEndClosesThePauseAndShowsTheBreak()
        {
            Duo();
            ToRoundOnesFight();
            session.Wish.MoveX = 0.7;
            hud.Press();                            // the gear
            Assert.That(screens.Opens, Is.EqualTo(1));
            Assert.That(arena.PauseOpen, Is.True);
            Assert.That(controls.Deaf, Is.True, "the controls take nothing while it is open");
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.0), "the stick let go");
            Assert.That(hud.Calls, Has.Member("ReleaseAll"), "hud.release_all");
            controls.MoveDir = new Vector2(1f, 0f);
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.0), "deaf: a move under the menu is not taken");
            hud.Press();
            Assert.That(screens.Opens, Is.EqualTo(1), "once");
            Assert.That(Time.timeScale, Is.EqualTo(1f), "online the match never stands still");

            tick = 1200;
            Round(MatchPhase.Break, 1, 1200, 1500, winner: 0, score0: 1, fightStart: 600);
            Assert.That(screens.PauseOpen, Is.False, "the round's end closes it (close_pause)");
            Assert.That(screens.Closes, Is.EqualTo(1));
            Assert.That(controls.Deaf, Is.False, "closed: the controls take input again");
            Assert.That(hud.Calls, Has.Member("ReloadLayout"));
            Assert.That(hud.MatchOver, Is.True, "the HUD stops");
            Assert.That(hud.Calls, Has.Member("ShowBreak ROUND WON|1|0|1|2||"));
            arena.Step(0.6f);
            Assert.That(audio.Calls, Has.Member("Play round_won -2.5"));
            Assert.That(audio.Calls, Has.No.Member("Play victory_sting 0"), "the sting is the match's");

            // a PREP: it opens; the match's end closes it, and it never opens at the end
            tick = 1500;
            Round(MatchPhase.Prep, 2, 1500, 2100, score0: 1);
            Assert.That(hud.MatchOver, Is.False, "a new round: the HUD goes on");
            hud.Press();
            Assert.That(screens.PauseOpen, Is.True);
            tick = 2100;
            Round(MatchPhase.Fight, 2, 2100, 2100 + 110 * 60, score0: 1, fightStart: 2100);
            Assert.That(screens.PauseOpen, Is.True, "the fight does not close it");
            tick = 2700;
            Round(MatchPhase.End, 2, 2700, 3300, winner: 0, score0: 2, fightStart: 2100);
            Assert.That(screens.PauseOpen, Is.False, "the match's end closes it");
            Assert.That(hud.Calls, Has.No.Member("ShowBreak ROUND WON|2|0|1|3||"), "the match's end has no break (its results are STEP 3's)");
            hud.Press();
            arena.GoBack();
            Assert.That(screens.Opens, Is.EqualTo(2), "never at the match's end, by the gear or back");
        }

        [Test]
        public void ADrawAndADefeatShowAsTheirBreaks()
        {
            Duo();
            ToRoundOnesFight();
            tick = 1200;
            Round(MatchPhase.Break, 1, 1200, 1500, winner: MatchProtocol.Draw, fightStart: 600);
            Assert.That(hud.Calls, Has.Member("ShowBreak DRAW|0|0|0|2||"));
            Assert.That(audio.Calls, Has.No.Member("Play victory_sting 0"));
            Assert.That(audio.Calls, Has.No.Member("Play defeat_sting 0"));
            tick = 1500;
            Round(MatchPhase.Prep, 2, 1500, 2100);
            tick = 2100;
            Round(MatchPhase.Fight, 2, 2100, 2100 + 110 * 60, fightStart: 2100);
            tick = 2700;
            Round(MatchPhase.Break, 2, 2700, 3000, winner: 1, score1: 1, fightStart: 2100);
            Assert.That(hud.Calls, Has.Member("ShowBreak ROUND LOST|0|1|-1|3||"));
            arena.Step(0.6f);
            Assert.That(audio.Calls, Has.Member("Play round_lost -2.5"));
        }

        [Test]
        public void BackOpensThePauseAndAnOpenOneTakesIt()
        {
            Duo();
            ToRoundOnesFight();
            arena.GoBack();
            Assert.That(screens.PauseOpen, Is.True, "back opens it (NOTIFICATION_WM_GO_BACK_REQUEST)");
            arena.GoBack();
            Assert.That(screens.Backs, Is.EqualTo(1), "an open menu takes back itself");
            arena.AppPaused();
            Assert.That(screens.AppPauses, Is.EqualTo(1), "the menu saves its settings");
            screens.Resume();
            Assert.That(controls.Deaf, Is.False);
            Assert.That(arena.PauseOpen, Is.False);
        }

        [UnityTest]
        public IEnumerator APauseOpenedInTheBreakStaysThroughItUntilTheNextRoundsEnd()
        {
            controls.enabled = false;
            arena.enabled = true;                   // its frames: pause_menu.gd _process's online rule
            Duo();
            ToRoundOnesFight();
            tick = 1200;
            Round(MatchPhase.Break, 1, 1200, 1500, winner: 1, score1: 1, fightStart: 600);
            hud.Press();
            Assert.That(screens.PauseOpen, Is.True, "a BREAK: it opens");
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.That(screens.PauseOpen, Is.True, "opened in the BREAK, the BREAK does not close it");
            tick = 1500;
            Round(MatchPhase.Prep, 2, 1500, 2100, score1: 1);
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.That(screens.PauseOpen, Is.True, "nor the next PREP");
            tick = 2100;
            Round(MatchPhase.Fight, 2, 2100, 2100 + 110 * 60, score1: 1, fightStart: 2100);
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.That(screens.PauseOpen, Is.True, "nor its fight");
            tick = 2700;
            Round(MatchPhase.Break, 2, 2700, 3000, winner: 0, score0: 1, score1: 1, fightStart: 2100);
            yield return null;
            Assert.That(screens.PauseOpen, Is.False, "the next round's end closes it");
            Assert.That(screens.Closes, Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ the kill feed and the banners

        [Test]
        public void TheSoloKillFeedAndItsBannerOnceWhicheverComesLast()
        {
            Solo();
            ToRoundOnesFight();
            // round 1: the DOWN, then the room's round end
            arena.TellDown(new MatchDown { Victim = 1, By = 0, Weapon = 6, Flags = DownFlags.Headshot | DownFlags.Out, Mine = true });
            Assert.That(hud.Calls, Has.Member("AddKillFeed WOLF|RIVAL|AK47|weapon_ak|1|1|"));
            Assert.That(((OnlineFighterView)arena.Bot).Alive, Is.False);
            Assert.That(hud.Calls, Has.No.Member("KillBanner RIVAL|1"), "not before the round is the player's");
            tick = 1200;
            Round(MatchPhase.Break, 1, 1200, 1500, winner: 0, score0: 1, fightStart: 600);
            Assert.That(Count(hud.Calls, "KillBanner RIVAL|1"), Is.EqualTo(1), "arena.gd _end_round: the player's kill");

            // round 2: the room's round end first, then the DOWN
            tick = 1500;
            Round(MatchPhase.Prep, 2, 1500, 2100, score0: 1);
            Assert.That(arena.Bot.Alive, Is.True, "a new round's PREP: everyone in again");
            tick = 2100;
            Round(MatchPhase.Fight, 2, 2100, 2100 + 110 * 60, score0: 1, fightStart: 2100);
            tick = 2700;
            Round(MatchPhase.Break, 2, 2700, 3000, winner: 0, score0: 2, fightStart: 2100);
            Assert.That(hud.Calls, Has.No.Member("KillBanner RIVAL|0"));
            arena.TellDown(new MatchDown { Victim = 1, By = 0, Weapon = 0, Flags = DownFlags.Out, Mine = true });
            Assert.That(Count(hud.Calls, "KillBanner RIVAL|0"), Is.EqualTo(1), "told once its last DOWN came");
            Assert.That(Count(hud.Calls, "KillBanner RIVAL|1"), Is.EqualTo(1));

            // round 3: the zone takes the opponent
            tick = 3000;
            Round(MatchPhase.Prep, 3, 3000, 3600, score0: 2);
            tick = 3600;
            Round(MatchPhase.Fight, 3, 3600, 3600 + 110 * 60, score0: 2, fightStart: 3600);
            arena.TellDown(new MatchDown { Victim = 1, By = MatchProtocol.None, Weapon = MatchProtocol.DownByZone, Flags = DownFlags.Out });
            Assert.That(hud.Calls, Has.Member("AddKillFeed RIVAL||||0|0|ELIMINATED"));
            tick = 4200;
            Round(MatchPhase.Break, 3, 4200, 4500, winner: 0, score0: 3, fightStart: 3600);
            Assert.That(hud.Calls, Has.Member("OutBanner RIVAL|zone"));

            // round 4: the opponent takes the player, who took 87.4 from them
            tick = 4500;
            Round(MatchPhase.Prep, 4, 4500, 5100, score0: 3);
            tick = 5100;
            Round(MatchPhase.Fight, 4, 5100, 5100 + 110 * 60, score0: 3, fightStart: 5100);
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Dir = 0, Damage = 87.4, Zone = HitZone.Body, From = 1 });
            arena.TellDown(new MatchDown { Victim = 0, By = 1, Weapon = 5, Flags = DownFlags.Out });
            Assert.That(hud.Calls, Has.Member("AddKillFeed RIVAL|WOLF|FALCON SR|weapon_sniper|0|0|"));
            GDict by = arena.EliminatedBy;
            Assert.That(by.Get("cause"), Is.EqualTo("gun"));
            Assert.That(by.Get("name"), Is.EqualTo("RIVAL"));
            Assert.That(by.Get("gun"), Is.EqualTo("FALCON SR"));
            Assert.That(by.Get("gun_id"), Is.EqualTo("sniper"));
            Assert.That(by.Get("damage"), Is.EqualTo(87L), "roundi of the damage taken from the killer this round");
            tick = 5700;
            Round(MatchPhase.Break, 4, 5700, 6000, winner: 1, score0: 3, score1: 1, fightStart: 5100);
            Assert.That(hud.Calls, Has.Member("ShowBreak ROUND LOST|3|1|-1|5||"));
            Assert.That(Count(hud.Calls, "KillBanner RIVAL|1") + Count(hud.Calls, "KillBanner RIVAL|0"), Is.EqualTo(2), "no banner for a round lost");
        }

        [Test]
        public void TheSoloFeedOfAFragOfOnesOwn()
        {
            Solo();
            ToRoundOnesFight();
            arena.TellDown(new MatchDown { Victim = 1, By = MatchProtocol.None, Weapon = MatchProtocol.DownByFrag, Flags = DownFlags.Out });
            Assert.That(hud.Calls, Has.Member("AddKillFeed RIVAL|RIVAL|FRAG|item_grenade|0|0|"));
            tick = 1200;
            Round(MatchPhase.Break, 1, 1200, 1500, winner: 0, score0: 1, fightStart: 600);
            Assert.That(hud.Calls, Has.Member("OutBanner RIVAL|self"));
        }

        /// The player's card of a team's round: who took him down and who finished him, each with the damage since the row before; a
        /// mate who helps him up begins it anew.
        [Test]
        public void TheCardOfATeamFallHasItsTwoRows()
        {
            Duo();
            ToRoundOnesFight();
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Damage = 150, From = 2 });
            arena.TellDown(new MatchDown { Victim = 0, By = 2, Weapon = 0, Flags = DownFlags.Knocked });
            Assert.That(arena.EliminatedBy.IsEmpty(), Is.True, "down is not out");
            Assert.That(audio.Calls.FindAll(c => c.Contains("down")), Is.EqualTo(new[] { "Play down_self -2" }));
            arena.TellRevived(new MatchRevived { Slot = 0, By = 1 });
            Assert.That(audio.Calls, Has.Member("Play revived -4"));
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Damage = 120, From = 2 });
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Damage = 5, From = 3 });
            arena.TellDown(new MatchDown { Victim = 0, By = 2, Weapon = 0, Flags = DownFlags.Knocked });
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Damage = 25, From = 3 });
            arena.TellDown(new MatchDown { Victim = 0, By = 3, Weapon = 1, Flags = DownFlags.Out });
            GDict fall = arena.EliminatedBy;
            Assert.That(fall.Get("name"), Is.EqualTo("FOE2"));
            Assert.That(fall.Get("gun"), Is.EqualTo("MP40"));
            Assert.That(fall.Get("damage"), Is.EqualTo(25L), "what he did after the knock");
            var knock = (GDict)fall.Get("knock");
            Assert.That(knock.Get("name"), Is.EqualTo("FOE1"));
            Assert.That(knock.Get("gun_id"), Is.EqualTo("ar"));
            Assert.That(knock.Get("damage"), Is.EqualTo(120L), "since he stood up again");
        }

        [Test]
        public void TheTeamFeedKnocksBleedsFragsTheZoneAndRevives()
        {
            Duo();
            ToRoundOnesFight();
            // the player knocks FOE1, then finishes it with a headshot
            arena.TellDown(new MatchDown { Victim = 2, By = 0, Weapon = 0, Flags = DownFlags.Knocked, Mine = true });
            Assert.That(hud.Calls, Has.Member("KnockBanner FOE1"));
            Assert.That(hud.Calls, Has.Member("AddTeamFeed WOLF|1|FOE1|0|M4A1|weapon_ar|0|1|KNOCKED"));
            Assert.That((hud.Who.by?.DisplayName, hud.Who.victim?.DisplayName), Is.EqualTo(("WOLF", "FOE1")), "and the fighters of that line");
            Assert.That(arena.FighterAt(2).Knocked, Is.True);
            Assert.That(arena.FighterAt(2).Alive, Is.True);
            IReadOnlyList<GDict> rows = arena.ScoreboardRows();
            Assert.That(rows.Count, Is.EqualTo(4));
            Assert.That(rows[0].Get("name"), Is.EqualTo("WOLF"), "the player first");
            Assert.That(rows[0].Get("me"), Is.EqualTo(true));
            Assert.That(rows[0].Get("knocks"), Is.EqualTo(1L));
            Assert.That(rows[1].Get("name"), Is.EqualTo("MATE"), "then the player's team");
            Assert.That(rows[1].Get("ally"), Is.EqualTo(true));
            Assert.That(rows[2].Get("name"), Is.EqualTo("FOE1"), "then the others");
            Assert.That(rows[2].Get("status"), Is.EqualTo("knocked"));
            Assert.That(rows[2].Get("ally"), Is.EqualTo(false));
            Assert.That(rows[3].Get("status"), Is.EqualTo("up"));
            arena.TellDown(new MatchDown { Victim = 2, By = 0, Weapon = 0, Flags = DownFlags.Out | DownFlags.Headshot, Mine = true });
            Assert.That(hud.Calls, Has.Member("KillBanner FOE1|1"));
            Assert.That(hud.Calls, Has.Member("AddTeamFeed WOLF|1|FOE1|0|M4A1|weapon_ar|1|1|"));
            Assert.That(arena.FighterAt(2).Alive, Is.False);

            // MATE knocks FOE2, who bleeds out
            arena.TellDown(new MatchDown { Victim = 3, By = 1, Weapon = 1, Flags = DownFlags.Knocked });
            Assert.That(hud.Calls, Has.Member("AddTeamFeed MATE|1|FOE2|0|MP40|weapon_smg|0|0|KNOCKED"));
            Assert.That(hud.Calls, Has.No.Member("KnockBanner FOE2"), "the banners are the player's own");
            arena.TellDown(new MatchDown { Victim = 3, By = MatchProtocol.None, Weapon = MatchProtocol.DownByBleeding, Flags = DownFlags.Out });
            Assert.That(hud.Calls, Has.Member("AddTeamFeed FOE2|0||0|||0|0|BLED OUT"));

            // MATE's own frag knocks it; the player revives it with the MP40 in hand
            Assert.That(audio.Calls.Exists(c => c.Contains("down_self") || c.Contains("mate_down")), Is.False, "none of his side fell so far");
            arena.TellDown(new MatchDown { Victim = 1, By = 1, Weapon = MatchProtocol.DownByFrag, Flags = DownFlags.Knocked });
            Assert.That(audio.Calls, Has.Member("Play mate_down -5"));
            Assert.That(audio.Calls, Has.No.Member("Play revived -4"));
            Assert.That(hud.Calls, Has.Member("AddTeamFeed MATE|1|MATE|1|FRAG|item_grenade|0|0|KNOCKED"));
            controls.StateOverride = new MatchSelf { Gun = 1, Hand = MatchKit.Gun };
            arena.TellRevived(new MatchRevived { Slot = 1, By = 0, Mine = true });
            Assert.That(hud.Calls, Has.Member("AddTeamFeed WOLF|1|MATE|1|MP40|weapon_smg|0|1|REVIVED"));
            Assert.That(audio.Calls, Has.Member("Play revived -4"));
            Assert.That(arena.FighterAt(1).Knocked, Is.False);

            // the zone takes MATE; the player's own frag takes the player (nobody's: "SELF")
            arena.TellDown(new MatchDown { Victim = 1, By = MatchProtocol.None, Weapon = MatchProtocol.DownByZone, Flags = DownFlags.Out });
            Assert.That(hud.Calls, Has.Member("AddTeamFeed ZONE|0|MATE|1|||0|0|"));
            arena.TellDown(new MatchDown { Victim = 0, By = 0, Weapon = MatchProtocol.DownByFrag, Flags = DownFlags.Out });
            Assert.That(hud.Calls, Has.Member("AddTeamFeed SELF|0|WOLF|1|||0|0|"));
            Assert.That(Count(hud.Calls, "KillBanner FOE1|1"), Is.EqualTo(1));

            GDict result = arena.MatchResult(false, 0L, 0L);
            Assert.That(result.Get("team"), Is.EqualTo(true));
            Assert.That(result.Get("team_size"), Is.EqualTo(2L));
            Assert.That(result.Get("knocks"), Is.EqualTo(1L));
            Assert.That(result.Get("revives"), Is.EqualTo(1L));
            Assert.That(result.Get("bots"), Is.EqualTo(0L));
            Assert.That(result.Get("enemy"), Is.EqualTo(OnlineArenaView.ENEMY_TEAM_NAME));
            Assert.That(result.Get("mode_id"), Is.EqualTo("duo"));
            Assert.That(result.Get("difficulty"), Is.EqualTo("ONLINE"));
            Assert.That(result.Get("local"), Is.EqualTo(false));
            Assert.That(((List<object>)result.Get("rows")).Count, Is.EqualTo(4));
        }

        // ------------------------------------------------------------------ HIT and HURT

        [Test]
        public void HitsAndHurtsGoToTheControlsEvents()
        {
            Duo();
            ToRoundOnesFight();
            var hits = new List<string>();
            IFighterView hitTarget = null;
            Vector3 hitAt = default;
            controls.HitLanded += (t, amount, hs, pos, killed) =>
            {
                hits.Add(t.DisplayName + "|" + N(amount) + "|" + (hs ? "head" : "body") + "|" + (killed ? "killed" : ""));
                hitTarget = t;
                hitAt = pos;
            };
            arena.TellHit(new MatchHit { Victim = 2, Zone = HitZone.Head, Damage = 46.5 });
            Assert.That(hitTarget, Is.SameAs(arena.FighterAt(2)));
            Assert.That(hitAt, Is.EqualTo(arena.FighterAt(2).HeadPosition), "a head's hit at its head");
            arena.TellHit(new MatchHit { Victim = 2, Zone = HitZone.Body, Damage = 30, Flags = HitFlags.Killed });
            Assert.That(hitAt, Is.EqualTo(arena.FighterAt(2).ChestPosition));
            arena.TellHit(new MatchHit { Victim = 4, Zone = HitZone.Body, Damage = 12, Flags = HitFlags.Wall });
            Assert.That(hits, Is.EqualTo(new[] { "FOE1|46.5|head|", "FOE1|30|body|killed" }), "a wall's hit is the shield's own");
            Assert.That(arena.MatchResult(false, 0L, 0L).Get("headshots"), Is.EqualTo(1L));

            var hurts = new List<string>();
            var froms = new List<Vector3>();
            var by = new List<IFighterView>();
            controls.Damaged += (amount, from, hs, attacker) =>
            {
                hurts.Add(N(amount) + "|" + (hs ? "head" : ""));
                froms.Add(from);
                by.Add(attacker);
            };
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Zone, Damage = 3, Zone = HitZone.Storm, From = MatchProtocol.None });
            Assert.That(by[0], Is.Null, "the zone: no attacker (the edge's glow)");
            Assert.That(froms[0], Is.EqualTo(arena.Player.Position));
            // a gun out of sight: put HIDDEN_FROM_M from the player along the direction the room says (yaw 0 faces -Z)
            GVec3 me = GodotSpace.ToGodot(arena.Player.Position);
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Dir = 0, Damage = 25, Zone = HitZone.Head, From = MatchProtocol.None });
            Vector3 want = GodotSpace.ToUnity(new GVec3(me.x, me.y, me.z - OnlineArenaView.HIDDEN_FROM_M));
            Assert.That(Vector3.Distance(froms[1], want), Is.LessThan(1e-4f), "from " + froms[1] + ", not " + want);
            Assert.That(by[1], Is.Not.Null, "someone nobody can name, there");
            Assert.That(Vector3.Distance(by[1].Position, want), Is.LessThan(1e-4f));
            Assert.That(by[1].DisplayName, Is.EqualTo(""));
            // FOE1's frag (FOE1 not shown): FRAG_FROM_M along the direction, the attacker FOE1
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Frag, Dir = Math.PI / 2, Damage = 40, Zone = HitZone.Body, From = 2 });
            want = GodotSpace.ToUnity(new GVec3(me.x - OnlineArenaView.FRAG_FROM_M, me.y, me.z));
            Assert.That(Vector3.Distance(froms[2], want), Is.LessThan(1e-4f), "from " + froms[2] + ", not " + want);
            Assert.That(by[2], Is.SameAs(arena.FighterAt(2)));
            Assert.That(hurts, Is.EqualTo(new[] { "3|", "25|head", "40|" }));
            Assert.That(arena.MatchResult(false, 0L, 0L).Get("taken"), Is.EqualTo(68L));
        }

        // ------------------------------------------------------------------ shots, noises, frags

        [Test]
        public void AnEnemysShotIsRevealedAnAllysOnlyHeard()
        {
            Duo();
            ToRoundOnesFight();
            arena.TellShot(new MatchShot { Shooter = 1, Weapon = 0, X = 5, Y = 1, Z = 5, What = ShotWhat.Map });
            Assert.That(audio.Calls, Has.Member("PlayAt ar_shot 2"), "the shot's sound where it was fired, 2 dB");
            Assert.That(hud.Calls, Has.No.Member("Reveal MATE|2.5"), "team_arena.gd on_gunshot: not an ally");
            arena.TellShot(new MatchShot { Shooter = 2, Weapon = 1, X = -5, Y = 1, Z = 5, What = ShotWhat.Nothing });
            Assert.That(audio.Calls, Has.Member("PlayAt smg_shot 2"), "the MP40's own sound");
            Assert.That(hud.Calls, Has.Member("Reveal FOE1|2.5"));
            Assert.That(hud.Calls, Has.Member("ShotHeard FOE1"));
            Assert.That(Count(audio.Calls, "PlayAt ar_shot 2"), Is.EqualTo(1));

            hud.Calls.Clear();
            arena.TellNoise(new MatchNoise { What = NoiseWhat.Footsteps, X = 8, Y = 0, Z = -4 });
            // (the fake HUD writes "Footstep " and "ShotHeard " with the name alone: hud.footstep(f) and hud.shot_heard(f)
            // take the fighter alone)
            Assert.That(hud.Calls, Is.EqualTo(new[] { "Reveal |1", "Footstep " }), "on_footstep's marks on someone nobody can name");
            Assert.That(Vector3.Distance(hud.LastMarked.Position, GodotSpace.ToUnity(new GVec3(8f, 0f, -4f))), Is.LessThan(1e-4f), "where the room heard it");
            int steps = 0;
            foreach (string c in audio.Calls)
            {
                if (c.StartsWith("PlayAt footstep_", StringComparison.Ordinal) && c.EndsWith(" 1", StringComparison.Ordinal))
                    steps++;
            }
            Assert.That(steps, Is.EqualTo(1), "a loud run's footstep there, 1 dB");
            hud.Calls.Clear();
            arena.TellNoise(new MatchNoise { What = NoiseWhat.Gunshot, X = -8, Y = 0, Z = 4 });
            Assert.That(hud.Calls, Is.EqualTo(new[] { "Reveal |2.5", "ShotHeard " }));
            Assert.That(Count(audio.Calls, "PlayAt " + OnlineArenaView.NOISE_SHOT_SOUND + " 2"), Is.EqualTo(2),
                "the noise's shot sound (the room does not say the gun), 2 dB");

            arena.TellFrag(new MatchFragThrown { Id = 3, Thrower = 2, X = 1, Y = 1.5, Z = 1 });
            Assert.That(audio.Calls, Has.Member("PlayAt grenade_throw -4"));
            arena.TellBoom(new MatchBoom { Id = 3, X = 2, Y = 0, Z = 2 });
            Assert.That(audio.Calls, Has.Member("PlayAt explosion 4"));
        }

        [Test]
        public void WhereAllHaveTheSameGunAShotOutOfSightIsHeardAsThatGuns([Values(false, true)] bool roomsOneGun)
        {
            if (roomsOneGun)
                Welcome(MatchMode.Duo, gunMode: GunMode.Fixed, gun: 11);
            else
                Welcome(MatchMode.Solo);
            Roster((0, 0, "WOLF"), (1, 1, "RIVAL"));
            ToRoundOnesFight(gun: 11);
            arena.TellNoise(new MatchNoise { What = NoiseWhat.Gunshot, X = -8, Y = 0, Z = 4 });
            Assert.That(audio.Calls, Has.Member("PlayAt kar98k_shot 2"));
            Assert.That(audio.Calls, Has.No.Member("PlayAt " + OnlineArenaView.NOISE_SHOT_SOUND + " 2"));
        }

        [Test]
        public void TheOwnShotKicksTheAimAndSoundsAsPerformShotDoes()
        {
            Duo();
            ToRoundOnesFight();
            double pitch = session.Wish.Pitch;
            arena.TellShot(new MatchShot { Shooter = 0, Weapon = (byte)OnlineGuns.IndexOf("groza"), X = 0, Y = 1, Z = -20, What = ShotWhat.Nothing, Mine = true });
            Assert.That(audio.Calls, Has.Member("Play groza_shot -1"), "fighter.gd perform_shot: the player's own at -1 dB");
            Assert.That(session.Wish.Pitch, Is.GreaterThan(pitch), "the kick's kept share in the aim (MatchControls.OwnShot)");
            Assert.That(controls.LastShotTime, Is.GreaterThan(-99.0), "the HUD's noise clock");
            Assert.That(hud.Calls, Has.No.Member("ShotHeard WOLF"), "no mark of the player's own shot");

            arena.TellShot(new MatchShot { Shooter = 0, Weapon = OnlineGuns.FistsIndex, X = 0, Y = 1, Z = -1, What = ShotWhat.Fighter, Mine = true });
            Assert.That(audio.Calls, Has.Member("PlayAt punch_swish -8"), "_melee: the swish");
            Assert.That(audio.Calls, Has.Member("PlayAt punch_hit -4"), "and the hit on a fighter");
        }

        static EffectsRunner Drawn()
        {
            EffectsRunner[] all = UnityEngine.Object.FindObjectsByType<EffectsRunner>(FindObjectsSortMode.None);
            return all.Length > 0 ? all[0] : null;
        }

        static int Splashes(EffectsRunner r)
        {
            int n = 0;
            foreach (GameObject s in r.SplashSprites)
                n += s != null && s.activeSelf ? 1 : 0;
            return n;
        }

        [Test]
        public void TheOwnHitSplashesRedAndAHeadshotThrowsMoreStreaks()
        {
            double share = Effects.ParticleShare;
            Effects.ParticleShare = 1.0;                // (a hit's own counts)
            try
            {
                Duo();
                ToRoundOnesFight();
                var at = new MatchShot { Shooter = 0, Weapon = 0, X = 0, Y = 1.2, Z = -10, What = ShotWhat.Fighter, Mine = true };

                // as the room sends them: your HIT, then your SHOT, both of one tick
                arena.TellHit(new MatchHit { Tick = 700, Victim = 2, Zone = HitZone.Body, Damage = 30 });
                at.Tick = 700;
                arena.TellShot(at);
                EffectsRunner r = Drawn();
                Assert.That(r, Is.Not.Null);
                Assert.That(r.Bursts.Count, Is.EqualTo(1));
                Assert.That(r.Bursts[0].Amount, Is.EqualTo(Effects.HIT_STREAKS), "off a body: a body's streaks");
                Assert.That(Splashes(r), Is.EqualTo(1), "and the player's red splash where the bullet landed");

                arena.TellHit(new MatchHit { Tick = 706, Victim = 2, Zone = HitZone.Head, Damage = 90 });
                at.Tick = 706;
                at.Y = 1.6;
                arena.TellShot(at);
                Assert.That(r.Bursts.Count, Is.EqualTo(2));
                Assert.That(r.Bursts[1].Amount, Is.EqualTo(Effects.HEAD_STREAKS), "off a head: more of them");
                Assert.That(Splashes(r), Is.EqualTo(2));

                at.Tick = 712;                          // a teammate, or one nothing can hurt now: no HIT
                arena.TellShot(at);
                Assert.That(r.Bursts[2].Amount, Is.EqualTo(Effects.HIT_STREAKS), "the head's hit was the shot before");
                Assert.That(Splashes(r), Is.EqualTo(3));

                // the fists on a head
                arena.TellHit(new MatchHit { Tick = 720, Victim = 2, Zone = HitZone.Head, Damage = 40 });
                at.Tick = 720;
                at.Weapon = OnlineGuns.FistsIndex;
                at.Z = -1;
                arena.TellShot(at);
                Assert.That(r.Bursts[3].Amount, Is.EqualTo(Effects.HEAD_STREAKS), "_melee: the head's too");
                Assert.That(Splashes(r), Is.EqualTo(4));

                // another's hit on somebody, and your own shot into the map: no splash
                arena.TellShot(new MatchShot { Tick = 730, Shooter = 0, Weapon = 0, X = 0, Y = 1, Z = -20, What = ShotWhat.Map, Mine = true });
                Assert.That(Splashes(r), Is.EqualTo(4));
            }
            finally
            {
                Effects.ParticleShare = share;
            }
        }

        static int Tracers(EffectsRunner r)
        {
            int n = 0;
            foreach (Transform t in r.transform)
                n += t.name == "Tracer" ? 1 : 0;
            return n;
        }

        [Test]
        public void TheOwnShotgunDrawsEveryPellet()
        {
            var wall = new GameObject("OnlineArenaViewTests wall") { layer = Layers.World };
            var behind = new GameObject("OnlineArenaViewTests behind") { layer = Layers.World };
            try
            {
                Duo();
                ToRoundOnesFight();
                wall.transform.position = new Vector3(0f, 0f, 12.5f);       // its face 12 m ahead (Godot -Z)
                wall.AddComponent<BoxCollider>().size = new Vector3(60f, 60f, 1f);
                Physics.SyncTransforms();
                int sg = OnlineGuns.IndexOf("sg");
                arena.TellShot(new MatchShot { Tick = 700, Shooter = 0, Weapon = (byte)sg, X = 0, Y = 1.2, Z = -12, What = ShotWhat.Map, Mine = true });
                EffectsRunner r = Drawn();
                Assert.That(OnlineGuns.Of(sg).Pellets, Is.EqualTo(8));
                Assert.That(r.NextHole, Is.EqualTo(8), "perform_shot: each pellet's impact where it landed");
                Assert.That(Tracers(r), Is.EqualTo(3), "the first's tracer and every third's");
                Assert.That(Count(audio.Calls, "Play sg_shot -1"), Is.EqualTo(1), "one shot's sound");
                for (int i = 0; i < 8; i++)
                {
                    Vector3 at = r.HoleSlot(i).GetColumn(3);
                    Assert.That(Mathf.Abs(at.z), Is.EqualTo(12f).Within(0.05f), "on the wall");
                    Assert.That(new Vector2(at.x, at.y - 1.2f).magnitude, Is.LessThan(1.5f), "in the cone round the aim");
                }

                // his back to something, the camera beyond it: the shot starts level with his eye, not at the camera
                behind.transform.position = new Vector3(0f, 0f, -1.5f);
                behind.AddComponent<BoxCollider>().size = new Vector3(60f, 60f, 0.4f);
                var eye = new GameObject("eye (test)").AddComponent<Camera>();
                eye.transform.SetParent(session.transform, false);
                eye.transform.position = new Vector3(0.5f, 1.7f, -3f);
                controls.ViewCamera = eye;
                Physics.SyncTransforms();
                arena.TellShot(new MatchShot { Tick = 705, Shooter = 0, Weapon = (byte)sg, X = 0, Y = 1.2, Z = -12, What = ShotWhat.Map, Mine = true });
                Assert.That(r.NextHole, Is.EqualTo(16));
                for (int i = 8; i < 16; i++)
                    Assert.That(((Vector3)r.HoleSlot(i).GetColumn(3)).z, Is.EqualTo(12f).Within(0.05f), "ahead of him, not at his back");

                // a rifle's one bullet is the room's alone; another's shotgun shows its first pellet (remote_shot)
                arena.TellShot(new MatchShot { Tick = 710, Shooter = 0, Weapon = 0, X = 0, Y = 1.2, Z = -12, What = ShotWhat.Map, Mine = true });
                Assert.That(r.NextHole, Is.EqualTo(17));
                arena.TellShot(new MatchShot { Tick = 720, Shooter = 2, Weapon = (byte)sg, X = 0, Y = 1.2, Z = -12, What = ShotWhat.Map });
                Assert.That(r.NextHole, Is.EqualTo(18));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(behind);
                UnityEngine.Object.DestroyImmediate(wall);
            }
        }

        // fighter.gd _after_shot: a shot that took HP is a hit, whichever of its pellets it was. The room tells it as HITs, then the
        // SHOT, whose `what` is the first pellet's end alone.
        [Test]
        public void AShellThatHitsWithAnyOfItsPelletsIsAHitInTheAccuracy()
        {
            Duo();
            ToRoundOnesFight();
            var shot = new MatchShot { Shooter = 0, Weapon = (byte)OnlineGuns.IndexOf("sg"), X = 0, Y = 1.2, Z = -12, Mine = true };

            // the first pellet past him into the wall behind, three others on his body
            arena.TellHit(new MatchHit { Tick = 700, Victim = 2, Zone = HitZone.Body, Damage = 36 });
            shot.Tick = 700;
            shot.What = ShotWhat.Map;
            arena.TellShot(shot);
            GDict r = arena.MatchResult(false, 0L, 0L);
            Assert.That(r.Get("shots"), Is.EqualTo(1L));
            Assert.That(r.Get("hits"), Is.EqualTo(1L), "it took HP: a hit");

            // on his head and his body in one shell: one hit
            arena.TellHit(new MatchHit { Tick = 730, Victim = 2, Zone = HitZone.Head, Damage = 24 });
            arena.TellHit(new MatchHit { Tick = 730, Victim = 2, Zone = HitZone.Body, Damage = 36 });
            shot.Tick = 730;
            shot.What = ShotWhat.Fighter;
            arena.TellShot(shot);
            // past everybody; and into a shield wall, whose HIT is no fighter's
            shot.Tick = 760;
            shot.What = ShotWhat.Map;
            arena.TellShot(shot);
            arena.TellHit(new MatchHit { Tick = 790, Victim = 4, Zone = HitZone.Body, Damage = 48, Flags = HitFlags.Wall });
            shot.Tick = 790;
            shot.What = ShotWhat.Wall;
            arena.TellShot(shot);
            // on a teammate, or on one nothing can hurt now: no HIT, no hit
            shot.Tick = 820;
            shot.What = ShotWhat.Fighter;
            arena.TellShot(shot);

            r = arena.MatchResult(false, 0L, 0L);
            Assert.That(r.Get("shots"), Is.EqualTo(5L));
            Assert.That(r.Get("hits"), Is.EqualTo(2L));
            Assert.That(r.Get("accuracy"), Is.EqualTo(40.0), "the results' ACCURACY");
            Assert.That(arena.ScoreboardRows()[0].Get("accuracy"), Is.EqualTo(40L), "and the table's");
            for (int i = 1; i < arena.ScoreboardRows().Count; i++)
                Assert.That(arena.ScoreboardRows()[i].Has("accuracy"), Is.False, "nobody tells this phone how often the others hit");
        }

        static int[] Things() => new[]
        {
            Resources.FindObjectsOfTypeAll<Transform>().Length, Resources.FindObjectsOfTypeAll<Mesh>().Length,
            Resources.FindObjectsOfTypeAll<Material>().Length, Resources.FindObjectsOfTypeAll<Component>().Length,
        };

        // Effects.WarmUp while LOADING (App/NetarenaHooks) keeps a match's effects ready: from then on the player's shell into a
        // wall, one that meets a fighter and another's shell make no object, no mesh, no material and nothing on the heap.
        // (The sounds and the HUD aside: these two fakes write down what they are told.)
        [Test]
        public void AfterTheLoadingAShellMakesNothingAndAllocatesNothing()
        {
            var wall = new GameObject("OnlineArenaViewTests wall") { layer = Layers.World };
            try
            {
                Services.Reset();
                Services.Register<IAudio>(new SilentAudio());
                arena.BindHud(null);
                Duo();
                ToRoundOnesFight();
                wall.transform.position = new Vector3(0f, 0f, 12.5f);
                wall.AddComponent<BoxCollider>().size = new Vector3(60f, 60f, 1f);
                Physics.SyncTransforms();
                Effects.WarmUp(arena);
                EffectsRunner r = Drawn();
                byte sg = (byte)OnlineGuns.IndexOf("sg");
                uint at = 700;
                TestDelegate shells = () =>
                {
                    for (int k = 0; k < 3; k++)
                    {
                        at += 20;
                        var e = new MatchShot { Tick = at, Shooter = 0, Weapon = sg, X = 0, Y = 1.2, Z = -12, What = ShotWhat.Map, Mine = true };
                        arena.TellShot(e);
                        arena.TellHit(new MatchHit { Tick = at + 1, Victim = 2, Zone = HitZone.Body, Damage = 30 });
                        e.Tick = at + 1;
                        e.What = ShotWhat.Fighter;
                        arena.TellShot(e);
                        e.Tick = at + 2;
                        e.Shooter = 2;
                        e.What = ShotWhat.Map;
                        e.Mine = false;
                        arena.TellShot(e);
                        for (int f = 0; f < 18; f++)
                            r.Tick(1.0 / 60);
                    }
                };
                TestDelegate settled = () =>
                {
                    for (int f = 0; f < 150; f++)
                        r.Tick(1.0 / 60);
                };
                settled();                              // (the warm-up's own are over)
                int[] before = Things();
                shells();
                Assert.That(Things(), Is.EqualTo(before), "while they are in the air");
                settled();
                Assert.That(Things(), Is.EqualTo(before), "and after them");
                Assert.That(r.NextHole, Is.GreaterThan(0), "(they were drawn)");
                QuietFrame.AllocatesNothing(shells, "three shells, three that met a fighter and three of another's");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
            }
        }

        // SQUAD at its loudest: all eight hold the trigger for two seconds, the quickest gun and the one with the most pellets among
        // theirs, and a frag goes off; at the lowest and the highest graphics.
        [Test]
        public void ASquadsFireMakesNothingAndAllocatesNothing([Values(0, 3)] int level)
        {
            double share = Effects.ParticleShare;
            bool lights = Effects.LightsEnabled;
            GameObject wall = WallAhead();
            try
            {
                Effects.Configure(level, true);
                Services.Reset();
                Services.Register<IAudio>(new SilentAudio());
                arena.BindHud(null);
                Welcome(MatchMode.Squad);
                Roster((0, 0, "WOLF"), (1, 0, "MATE1"), (2, 0, "MATE2"), (3, 0, "MATE3"), (4, 1, "FOE1"), (5, 1, "FOE2"), (6, 1, "FOE3"), (7, 1, "FOE4"));
                ToRoundOnesFight();
                Effects.WarmUp(arena);
                EffectsRunner r = Drawn();
                byte lever = (byte)OnlineGuns.IndexOf("lever"), smg = (byte)OnlineGuns.IndexOf("smg"), ar = (byte)OnlineGuns.IndexOf("ar");
                byte[] guns = { lever, smg, ar, smg, lever, smg, ar, smg };
                int[] every = { 20, 4, 10, 4, 20, 4, 10, 4 };     // (ticks: weapons.gd's interval, 0.332, 0.066 and 0.166 s)
                uint at = 700;
                int shots = 0;
                TestDelegate fight = () =>
                {
                    for (int f = 0; f < 120; f++)
                    {
                        at++;
                        for (int s = 0; s < guns.Length; s++)
                        {
                            if (f % every[s] != 0)
                                continue;
                            shots++;
                            arena.TellShot(new MatchShot
                            {
                                Tick = at, Shooter = (byte)s, Weapon = guns[s], X = -10 + 3 * s, Y = 1.2, Z = -12, Mine = s == 0,
                                What = f % 3 == 0 ? ShotWhat.Fighter : ShotWhat.Map,
                            });
                            if (s == 0)
                                arena.TellHit(new MatchHit { Tick = at, Victim = 4, Zone = HitZone.Body, Damage = 30 });
                        }
                        if (f == 60)
                            arena.TellBoom(new MatchBoom { Id = 1, X = 4, Y = 0, Z = -8 });
                        arena.Step(1f / 60);
                        r.Tick(1.0 / 60);
                    }
                };
                TestDelegate settled = () =>
                {
                    for (int f = 0; f < 150; f++)
                        r.Tick(1.0 / 60);
                };
                settled();                              // (the warm-up's own are over)
                int[] before = Things();
                fight();
                Assert.That(Things(), Is.EqualTo(before), "while they are in the air");
                settled();
                Assert.That(Things(), Is.EqualTo(before), "and after them");
                Assert.That(shots, Is.GreaterThan(100), "(all of them fired)");
                Assert.That(r.NextHole, Is.GreaterThan(0), "(and were drawn)");
                QuietFrame.AllocatesNothing(fight, "two seconds of eight guns and a frag");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
                Effects.ParticleShare = share;
                Effects.LightsEnabled = lights;
            }
        }

        // The room's word of a shot comes a round trip after it: by then the player has turned and walked on, and the recoil on
        // his view is another. The shell's marks lie round the line the room shot along: the aim and the place of the shot's
        // own input tick, with the recoil that was left on it before the shot's own kick.
        [Test]
        public void AnOwnShellsMarksLieRoundTheLineOfItsOwnInputTick([Values(0.0, 0.4)] double turned)
        {
            const double Deg = Math.PI / 180.0;
            const uint Shot = 2;
            var others = new OtherColliders();
            others.PutAside();
            var wall = new GameObject("OnlineArenaViewTests wall") { layer = Layers.World };
            try
            {
                Duo();
                ToRoundOnesFight();
                wall.transform.position = new Vector3(0f, 0f, 12.5f);       // its face 12 m ahead (Godot -Z)
                wall.AddComponent<BoxCollider>().size = new Vector3(80f, 80f, 1f);
                Physics.SyncTransforms();
                OnlineCamera view = session.gameObject.AddComponent<OnlineCamera>();
                view.enabled = false;
                var eye = new GameObject("eye (test)", typeof(Camera));
                eye.transform.SetParent(session.transform, false);
                view.ViewCamera = controls.ViewCamera = eye.GetComponent<Camera>();
                view.Session = session;
                view.Controls = controls;

                // a shell with 5 degrees up and 2 to the left still on the line from the shots before it
                int sg = OnlineGuns.IndexOf("sg");
                MatchOwnFighter own = session.Client.Own;
                var me = new MatchSelf
                {
                    X = -10, Y = 0.001, FloorNy = 1, Flags = (byte)(MeFlags.Alive | MeFlags.OnFloor), Hp = 200, SinceShotS = 0.4,
                    Hand = MatchKit.Gun, Gun = (byte)sg, GunMag = 4, GunReserve = 20, SideMag = 12, SideReserve = -1,
                    Partner = MatchProtocol.None, RecoilPitchDeg = 5, RecoilYawDeg = 2,
                };
                controls.StateOverride = me;            // (the gun in hand and its cone)
                var t = new MatchInputTick { Hand = (byte)MatchKit.Gun };
                own.Sent(1, in t, now);
                own.OnSnapshot(in me, 1, MatchPhase.Fight, now);
                t.Buttons = MatchButtons.Fire;
                own.Sent(Shot, in t, now);
                Assert.That(own.Prediction.Mag, Is.EqualTo(3), "the shell went with that input tick");
                // the line the room shot along (OnlineCameraTests hold this rig to the room's own), level with his eye
                view.Show(new GVec3(-10f, 0.001f, 0f), MatchStance.Stand, 0, 0, 2 * Deg, 5 * Deg, false, OnlineGuns.Of(sg), 1f / 60);
                Vector3 along = eye.transform.forward, from = eye.transform.position;
                from += along * Vector3.Dot(new Vector3(-10f, 1.6f, 0f) - from, along);

                // ... and what the phone shows when the room's word of it comes
                session.Wish.Yaw = turned;
                t.Buttons = 0;
                t.MoveY = 127;
                for (uint seq = Shot + 1; seq <= Shot + 10; seq++)
                    own.Sent(seq, in t, now);
                own.Advance(now, 1);
                view.Step(1f / 60);
                Assert.That(own.Z, Is.LessThan(-0.3), "he ran on");
                Assert.That(Math.Abs(own.RecoilPitchDeg - 5), Is.GreaterThan(1), "another recoil on the view by now");
                double cone = controls.CurrentSpread();
                Assert.That(cone, Is.InRange(1.5, 3.5));
                Assert.That(Vector3.Angle(((OnlineFighterView)arena.Player).AimForward, along), Is.GreaterThan(1.5 * cone), "his aim now is another line");
                arena.TellShot(new MatchShot
                {
                    Tick = (uint)(Shot + session.Client.Clock.D), Shooter = 0, Weapon = (byte)sg, X = -10, Y = 1.2, Z = -12,
                    What = ShotWhat.Map, Mine = true,
                });
                EffectsRunner r = Drawn();
                Assert.That(r.NextHole, Is.EqualTo(8));
                for (int i = 1; i < 8; i++)
                {
                    Vector3 at = r.HoleSlot(i).GetColumn(3);
                    Assert.That(at.z, Is.EqualTo(12f).Within(0.05f), "on the wall");
                    Assert.That(Vector3.Angle(at - from, along), Is.LessThan(cone + 0.1), "pellet " + i + " at " + at.ToString("F2"));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
                others.PutBack();
            }
        }

        // ------------------------------------------------------------------ the own shot ahead of the room's word

        // the shown ones of the effects' kept nodes of a name
        static int Active(EffectsRunner r, string name)
        {
            int n = 0;
            if (r != null)
                foreach (Transform t in r.transform)
                    n += t.name == name && t.gameObject.activeSelf ? 1 : 0;
            return n;
        }

        // the player on his feet with a gun or his fists (`gun` "fists") up, ready to fire, where nothing of the map stands near him
        static MatchSelf Armed(string gun)
        {
            bool fists = gun == "fists";
            OnlineGun d = OnlineGuns.Of(fists ? 0 : OnlineGuns.IndexOf(gun));
            return new MatchSelf
            {
                X = -10, Y = 0.001, FloorNy = 1, Flags = (byte)(MeFlags.Alive | MeFlags.OnFloor), Hp = 200, SinceShotS = 5,
                Hand = fists ? MatchKit.Fists : MatchKit.Gun, Gun = (byte)(fists ? 0 : OnlineGuns.IndexOf(gun)), GunMag = d.Mag, GunReserve = 90,
                SideMag = 12, SideReserve = -1, Partner = MatchProtocol.None,
            };
        }

        uint seq;       // the last input tick sent (Heard, Pull)

        // MatchClient.Frame by hand: 40 input ticks with the trigger up, then a snapshot of `me` that has them all (a shot that waited for
        // the room's word till now was refused)
        void Heard(in MatchSelf me)
        {
            MatchClient client = session.Client;
            controls.StateOverride = me;
            MatchInputTick t = Trigger(in me, false);
            for (int i = 0; i < 40; i++)
                client.Own.Sent(++seq, in t, now);
            client.Own.OnSnapshot(in me, seq, MatchPhase.Fight, now);
            client.OwnShots.Taken(seq);
            while (client.OwnShots.Refused(out MatchOwnShot gone))
                arena.TellRefusedShot(in gone);
        }

        // ... then the tick with the trigger down: the prediction fires on it, and the shot is told
        MatchOwnShot Pull(in MatchSelf me)
        {
            Heard(in me);
            MatchClient client = session.Client;
            MatchInputTick t = Trigger(in me, true);
            client.Own.Sent(++seq, in t, now);
            if (!client.OwnShots.Sent(seq, out MatchOwnShot shot))
                Assert.Fail("the prediction fires on that tick");
            client.Own.Advance(now, 1);
            arena.TellPredicted(in shot);
            return shot;
        }

        MatchInputTick Trigger(in MatchSelf me, bool down) => new MatchInputTick
        {
            Hand = (byte)me.Hand, Yaw = MatchQuant.Yaw16(session.Wish.Yaw), Pitch = MatchQuant.Pitch16(session.Wish.Pitch),
            Buttons = down ? MatchButtons.Fire : (ushort)0,
        };

        // the room's SHOT of it, a round trip later
        MatchShot Word(in MatchOwnShot s, ShotWhat what, double x = -10, double y = 1.2, double z = -12) => new MatchShot
        {
            Tick = (uint)(s.Seq + session.Client.Clock.D), Shooter = 0, Weapon = s.Weapon, X = x, Y = y, Z = z, What = what, Mine = true,
        };

        // what one's own shot throws up at a wall in the picture of its flash: a bullet's chips and dust, or the chips of the shotgun's
        // three pellets that are drawn and the blast's one cloud
        static int Answer(OnlineGun d) => d.Pellets > 1 ? 3 + 1 : 2;

        // how many bullets were heard on a wall
        int WallsHeard()
        {
            int n = 0;
            foreach (string c in audio.Calls)
                n += c.StartsWith("PlayAt impact_", StringComparison.Ordinal) ? 1 : 0;
            return n;
        }

        static long sounds = 1L << 40;

        // the impacts' clock is the test's until `real` is put back (two bullets on a wall within 0.07 s are heard as one)
        void OnTheTestsClock(out Func<long> real)
        {
            real = Effects.TicksMsec;
            long from = sounds += 1000000;
            Effects.TicksMsec = () => from + (long)now;
        }

        // a wall across the map, its face 12 m ahead of the player (Godot -Z)
        static GameObject WallAhead()
        {
            var wall = new GameObject("OnlineArenaViewTests wall") { layer = Layers.World };
            wall.transform.position = new Vector3(0f, 0f, 12.5f);
            wall.AddComponent<BoxCollider>().size = new Vector3(80f, 80f, 1f);
            Physics.SyncTransforms();
            return wall;
        }

        /// Cover before the gun (MuzzleCover): a small crate on the way from the muzzle to the wall, which the crosshair sees past.
        [Test]
        public void ACrateBeforeTheGunIsToldToTheHud()
        {
            var others = new OtherColliders();
            others.PutAside();
            GameObject wall = WallAhead(), crate = new GameObject("OnlineArenaViewTests crate") { layer = Layers.World };
            var eye = new GameObject("OnlineArenaViewTests eye", typeof(Camera));
            Camera before = controls.ViewCamera;
            try
            {
                Duo();
                ToRoundOnesFight();
                Heard(Armed("ar"));
                arena.Step(1f / 60);
                var me = (OnlineFighterView)arena.Player;
                eye.transform.SetPositionAndRotation(me.Position + new Vector3(0.45f, 1.9f, -2.2f), Quaternion.identity);
                controls.ViewCamera = eye.GetComponent<Camera>();
                void Frames(int n)
                {
                    for (int i = 0; i < n; i++)
                        controls.Step(1f / 60);
                }
                Frames(20);
                Assert.That(controls.CrosshairBlocked, Is.False, "the gun sees the wall too");
                Vector3 muzzle = me.MuzzleNow, end = new Vector3(eye.transform.position.x, eye.transform.position.y, 12f);
                crate.transform.position = muzzle + (end - muzzle).normalized * 0.8f;
                crate.AddComponent<BoxCollider>().size = Vector3.one * 0.08f;
                Physics.SyncTransforms();
                Frames(20);
                Assert.That(controls.CrosshairBlocked, Is.True);
                Assert.That(Vector3.Distance(controls.CrosshairBlockedAt, crate.transform.position), Is.LessThan(0.1f));
                controls.StateOverride = Armed("fists");
                Frames(1);
                Assert.That(controls.CrosshairBlocked, Is.False, "the fists");
            }
            finally
            {
                controls.ViewCamera = before;
                UnityEngine.Object.DestroyImmediate(eye);
                UnityEngine.Object.DestroyImmediate(crate);
                UnityEngine.Object.DestroyImmediate(wall);
                others.PutBack();
            }
        }

        [Test]
        public void AShotThroughAScopeShowsNoFlash()
        {
            Duo();
            ToRoundOnesFight();
            arena.Step(1f / 60);
            var armed = Armed("sniper");
            Heard(in armed);                    // (the rifle is in his hands: only it has the scope)
            controls.ToggleAds();
            Assert.That(controls.IsScoped(), Is.True, "through the scope");
            Pull(armed);
            Assert.That(controls.IsScoped(), Is.True, "a bolt action: the scope is still up when the shot is drawn");
            arena.Step(1f / 60);
            Assert.That(Active(Drawn(), "Tracer"), Is.EqualTo(1), "the shot is shown");
            Assert.That(Active(Drawn(), "MuzzleFlash"), Is.EqualTo(0), "with no fire in the picture's middle");
        }

        [Test]
        public void TheOwnShotIsShownOnItsInputTickAndTheRoomsWordAddsOnlyWhatItMet([Values("groza", "sg", "sniper")] string gun)
        {
            var others = new OtherColliders();
            others.PutAside();
            GameObject wall = WallAhead();
            OnTheTestsClock(out Func<long> real);
            try
            {
                Duo();
                ToRoundOnesFight();
                OnlineCamera view = session.gameObject.AddComponent<OnlineCamera>();
                view.enabled = false;
                controls.Eye = view;
                OnlineGun d = OnlineGuns.Of(OnlineGuns.IndexOf(gun));
                string sound = "Play " + d.Sound + " -1";
                double pitch = session.Wish.Pitch;
                arena.Step(1f / 60);
                audio.Calls.Clear();                    // (the fight's start)

                MatchOwnShot shot = Pull(Armed(gun));
                arena.Step(1f / 60);
                EffectsRunner r = Drawn();
                Assert.That(r, Is.Not.Null, "drawn in the frame it leaves in");
                Assert.That(Active(r, "MuzzleFlash"), Is.EqualTo(1), "the flash");
                Assert.That(Active(r, "Tracer"), Is.EqualTo(d.Pellets > 1 ? 3 : 1), "the tracers");
                Assert.That(Count(audio.Calls, sound), Is.EqualTo(1), "the sound");
                double kicked = session.Wish.Pitch, shaken = view.Shake, heard = controls.LastShotTime;
                Assert.That(kicked, Is.GreaterThan(pitch), "the kick's kept share in the aim");
                Assert.That(session.Client.Input.Pitch, Is.EqualTo(kicked - pitch).Within(1e-9), "and in what the next tick sends");
                Assert.That(shaken, Is.EqualTo(d.Pellets > 1 ? 0.35 : 0.1).Within(1e-9), "the view's shake");
                Assert.That(heard, Is.GreaterThan(-99.0), "the HUD's noise clock");
                Assert.That(r.NextHole, Is.EqualTo(0), "no mark: where its bullet went is the room's to say");
                Assert.That(r.Bursts.Count, Is.EqualTo(Answer(d)), "the wall's dust: nobody stands before it");
                Assert.That(Splashes(r), Is.EqualTo(0));
                Assert.That(WallsHeard(), Is.EqualTo(1), "and its sound");
                Assert.That(audio.Calls.Count, Is.EqualTo(2), "nothing else is heard: " + string.Join(", ", audio.Calls));

                for (int i = 0; i < 8; i++)             // the round trip
                {
                    now += FrameMs;
                    r.Tick(1.0 / 60);
                    arena.Step(1f / 60);
                }
                int flashes = Active(r, "MuzzleFlash"), tracers = Active(r, "Tracer");      // (a freed node goes with the engine's frame)
                int dust = r.Bursts.Count;
                arena.TellShot(Word(in shot, ShotWhat.Map));
                arena.Step(1f / 60);
                Assert.That(r.NextHole, Is.EqualTo(d.Pellets), "the marks, with the room's word");
                Assert.That(((Vector3)r.HoleSlot(0).GetColumn(3)).x, Is.EqualTo(-10f).Within(0.01f), "the first where the room says");
                Assert.That(Active(r, "MuzzleFlash"), Is.EqualTo(flashes), "no second flash");
                Assert.That(Active(r, "Tracer"), Is.EqualTo(tracers), "no second tracer");
                Assert.That(r.Bursts.Count, Is.EqualTo(dust), "no second dust");
                Assert.That(WallsHeard(), Is.EqualTo(1), "and the wall is not heard again");
                Assert.That(Count(audio.Calls, sound), Is.EqualTo(1), "no second sound");
                Assert.That(session.Wish.Pitch, Is.EqualTo(kicked), "no second kick");
                Assert.That(view.Shake, Is.EqualTo(shaken), "no second shake");
                Assert.That(controls.LastShotTime, Is.EqualTo(heard));

                // a second SHOT is another shot, one that was not shown: all of it now
                arena.TellShot(Word(in shot, ShotWhat.Map));
                Assert.That(Active(r, "MuzzleFlash"), Is.EqualTo(flashes + 1));
                Assert.That(Active(r, "Tracer"), Is.GreaterThan(tracers));
                Assert.That(r.Bursts.Count, Is.EqualTo(dust + (d.Pellets > 1 ? d.Pellets + 1 : 2)), "a few chips a pellet and one cloud");
                Assert.That(WallsHeard(), Is.EqualTo(2));
                Assert.That(Count(audio.Calls, sound), Is.EqualTo(2));
                Assert.That(session.Wish.Pitch, Is.GreaterThan(kicked));
            }
            finally
            {
                Effects.TicksMsec = real;
                UnityEngine.Object.DestroyImmediate(wall);
                others.PutBack();
            }
        }

        /// The wall answers in the picture of the flash however far away the room is, and once: one dust and one sound a shot.
        [Test]
        public void AWallAnswersInTheFlashsPictureHoweverLongTheRoomTakes([Values("ar", "sg")] string gun, [Values(0, 80, 300)] int awayMs)
        {
            var others = new OtherColliders();
            others.PutAside();
            GameObject wall = WallAhead();
            OnTheTestsClock(out Func<long> real);
            try
            {
                Duo();
                ToRoundOnesFight();
                arena.Step(1f / 60);
                audio.Calls.Clear();
                OnlineGun d = OnlineGuns.Of(OnlineGuns.IndexOf(gun));
                MatchOwnShot shot = Pull(Armed(gun));
                arena.Step(1f / 60);
                EffectsRunner r = Drawn();
                Assert.That(Active(r, "MuzzleFlash"), Is.EqualTo(1), "the flash");
                Assert.That(r.Bursts.Count, Is.EqualTo(Answer(d)), "the dust in its picture");
                Assert.That(WallsHeard(), Is.EqualTo(1), "and the sound");
                for (double until = now + awayMs; now < until;)
                {
                    now += FrameMs;
                    r.Tick(1.0 / 60);
                    arena.Step(1f / 60);
                }
                int dust = r.Bursts.Count;
                arena.TellShot(Word(in shot, ShotWhat.Map));
                arena.Step(1f / 60);
                Assert.That(r.NextHole, Is.EqualTo(d.Pellets), "the room's word brings the marks");
                Assert.That(r.Bursts.Count, Is.EqualTo(dust), "and no dust");
                Assert.That(WallsHeard(), Is.EqualTo(1), "nor a sound");
            }
            finally
            {
                Effects.TicksMsec = real;
                UnityEngine.Object.DestroyImmediate(wall);
                others.PutBack();
            }
        }

        /// Somebody alive in the line, or a shield wall: what the bullet met is the room's to say, and the wall's dust and its sound wait
        /// with it.
        [Test]
        public void WithSomebodyInTheLineTheWallWaitsForTheRoomsWord([Values("ar", "sg")] string gun)
        {
            var others = new OtherColliders();
            others.PutAside();
            GameObject wall = WallAhead();
            OnTheTestsClock(out Func<long> real);
            try
            {
                Duo();
                ToRoundOnesFight();
                arena.Step(1f / 60);
                Effects.Scene(arena).Keep();                    // (as in a match: what is over is put by at once, and not freed with the frame)
                OnlineGun d = OnlineGuns.Of(OnlineGuns.IndexOf(gun));
                var snap = new MatchSnapshot();
                // the room sends FOE1, `aside` metres beside the line and 6 m before the wall, and the drawing has come to it
                void Foe1(double aside, ushort flags)
                {
                    snap.Tick += 30;
                    snap.OtherCount = 1;
                    snap.Others[0] = new MatchOther { Slot = 2, X = MatchQuant.Pos16(-10 + aside), Z = MatchQuant.Pos16(-6), Flags = flags, Hp = 200 };
                    Assert.That(session.Client.Others.OnSnapshot(snap, now), Is.True);
                    now += 500;
                    session.Client.Others.Advance(now);
                }
                // one shot in its first picture: how much dust it has, how often the wall is heard
                (int dust, int heard) Shoots(out MatchOwnShot shot)
                {
                    EffectsRunner r = Effects.Scene(arena);
                    for (int f = 0; f < 90; f++)
                        r.Tick(1.0 / 60);                   // (the shot before is over)
                    audio.Calls.Clear();
                    shot = Pull(Armed(gun));
                    arena.Step(1f / 60);
                    Assert.That(Active(r, "MuzzleFlash"), Is.EqualTo(1), "the shot is shown");
                    return (r.Bursts.Count, WallsHeard());
                }
                Foe1(0.0, OtherFlags.Seen);
                Assert.That(Shoots(out MatchOwnShot past), Is.EqualTo((0, 0)), "FOE1 is in the way");
                arena.TellShot(Word(in past, ShotWhat.Map));
                EffectsRunner drawn = Drawn();
                Assert.That(drawn.Bursts.Count, Is.EqualTo(d.Pellets > 1 ? d.Pellets + 1 : 2), "it went past FOE1: the dust with the room's word");
                Assert.That(WallsHeard(), Is.EqualTo(1), "and the sound");
                Assert.That(drawn.NextHole, Is.EqualTo(d.Pellets));

                Foe1(2.5, OtherFlags.Seen);
                Assert.That(Shoots(out _), Is.EqualTo((Answer(d), 1)), "FOE1 beside the line");
                Foe1(0.0, OtherFlags.Seen | OtherFlags.Dead);
                Assert.That(Shoots(out _), Is.EqualTo((Answer(d), 1)), "FOE1 out");
                wall.AddComponent<ShieldWall>();
                Assert.That(Shoots(out _), Is.EqualTo((0, 0)), "a shield wall");
            }
            finally
            {
                Effects.TicksMsec = real;
                UnityEngine.Object.DestroyImmediate(wall);
                others.PutBack();
            }
        }

        // another's shotgun: the room tells its first pellet alone
        [Test]
        public void AnothersShellIsOneCloudToo()
        {
            var others = new OtherColliders();
            others.PutAside();
            GameObject wall = WallAhead();
            try
            {
                Duo();
                ToRoundOnesFight();
                Effects.Scene(arena).Keep();                    // (as in a match: what is over is put by at once)
                foreach ((string gun, bool cloud) in new[] { ("sg", true), ("ar", false) })
                {
                    EffectsRunner r = Effects.Scene(arena);
                    for (int f = 0; f < 90; f++)
                        r.Tick(1.0 / 60);
                    arena.TellShot(new MatchShot { Shooter = 2, Weapon = (byte)OnlineGuns.IndexOf(gun), X = 3, Y = 1, Z = -12, What = ShotWhat.Map });
                    Assert.That(r.Bursts.Count, Is.EqualTo(2), gun + ": chips and dust");
                    Assert.That(r.Bursts[1].Thins, Is.EqualTo(cloud), gun + ": the dust is a blast's cloud");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
                others.PutBack();
            }
        }

        [Test]
        public void TheHitsSparkAndTheFistsHitWaitForTheRoomsWord()
        {
            Duo();
            ToRoundOnesFight();
            MatchOwnShot shot = Pull(Armed("ar"));
            arena.Step(1f / 60);
            EffectsRunner r = Drawn();
            Assert.That(r.Bursts, Is.Empty);
            Assert.That(Splashes(r), Is.EqualTo(0));
            arena.TellHit(new MatchHit { Tick = (uint)(shot.Seq + session.Client.Clock.D), Victim = 2, Zone = HitZone.Body, Damage = 30 });
            arena.TellShot(Word(in shot, ShotWhat.Fighter));
            Assert.That(r.Bursts.Count, Is.EqualTo(1), "the sparks off the body");
            Assert.That(Splashes(r), Is.EqualTo(1), "and its splash");
            Assert.That(Count(audio.Calls, "Play ar_shot -1"), Is.EqualTo(1));

            audio.Calls.Clear();
            shot = Pull(Armed("fists"));
            arena.Step(1f / 60);
            Assert.That(audio.Calls, Is.EqualTo(new[] { "PlayAt punch_swish -8" }), "_melee: the swish with the jab");
            arena.TellShot(Word(in shot, ShotWhat.Fighter, z: -1));
            Assert.That(audio.Calls, Is.EqualTo(new[] { "PlayAt punch_swish -8", "PlayAt punch_hit -4" }), "the hit with the room's word");
            Assert.That(r.Bursts.Count, Is.EqualTo(2));
        }

        // The room draws no cone of a shell for the phone: the tracers of the third and the sixth pellet are this phone's own guess, a round
        // trip before the marks. He has turned and run on by then, and each mark still comes where its tracer went.
        [Test]
        public void AShellsMarksComeWhereItsTracersWent()
        {
            var others = new OtherColliders();
            others.PutAside();
            GameObject wall = WallAhead();
            try
            {
                Duo();
                ToRoundOnesFight();
                MatchSelf me = Armed("sg");
                MatchOwnShot shot = Pull(in me);
                arena.Step(1f / 60);
                EffectsRunner r = Drawn();
                Vector3 muzzle = ((OnlineFighterView)arena.Player).MuzzleNow;
                var ends = new List<Vector3>();
                foreach (Transform t in r.transform)
                    if (t.name == "Tracer" && t.gameObject.activeSelf)
                        ends.Add(muzzle + (t.position - muzzle) / ((Effects.TRAIL_FROM + Effects.TRAIL_TO) * 0.5f));       // (its middle, as new)
                Assert.That(ends.Count, Is.EqualTo(3));
                foreach (Vector3 end in ends)
                    Assert.That(end.z, Is.EqualTo(12f).Within(0.02f), "on the wall");

                session.Wish.Yaw = 0.5;
                me.X = -7;
                me.SinceShotS = 0;
                controls.StateOverride = me;
                session.Client.Own.OnSnapshot(in me, shot.Seq, MatchPhase.Fight, now);
                session.Client.Own.Advance(now, 1);
                arena.Step(1f / 60);
                Assert.That(((OnlineFighterView)arena.Player).MuzzleNow.x, Is.GreaterThan(muzzle.x + 1.5f), "(he is somewhere else)");
                arena.TellShot(Word(in shot, ShotWhat.Map, x: -9.9));
                Assert.That(r.NextHole, Is.EqualTo(8));
                Assert.That(((Vector3)r.HoleSlot(0).GetColumn(3)).x, Is.EqualTo(-9.9f).Within(0.01f), "the first pellet's: the room's");
                foreach (int pellet in new[] { 3, 6 })
                {
                    Vector3 mark = r.HoleSlot(pellet).GetColumn(3);
                    float nearest = float.MaxValue;
                    foreach (Vector3 end in ends)
                        nearest = Mathf.Min(nearest, new Vector2(end.x - mark.x, end.y - mark.y).magnitude);
                    Assert.That(nearest, Is.LessThan(0.02f), "pellet " + pellet + ": its mark at " + mark.ToString("F2"));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
                others.PutBack();
            }
        }

        [Test]
        public void AShotTheRoomRefusedIsTakenBackQuietly()
        {
            Duo();
            ToRoundOnesFight();
            session.Wish.Pitch = 0.1;
            MatchSelf me = Armed("sniper");
            Pull(in me);
            arena.Step(1f / 60);
            double kick = session.Wish.Pitch - 0.1;
            Assert.That(kick, Is.GreaterThan(0.001));
            int calls = audio.Calls.Count;
            for (int i = 0; i < 40; i++)
                arena.Step(1f / 60);
            Assert.That(session.Wish.Pitch, Is.EqualTo(0.1 + kick), "it stays while the room may still tell it");

            Heard(in me);                               // the room went past it without a shot
            Assert.That(session.Client.OwnShots.RefusedCount, Is.EqualTo(1));
            session.Wish.Pitch += 0.2;                  // (the thumb goes on meanwhile)
            double last = session.Wish.Pitch;
            for (int i = 0; i < 60; i++)
            {
                arena.Step(1f / 60);
                Assert.That(last - session.Wish.Pitch, Is.InRange(0.0, 0.2 * kick), "no jolt: frame " + i);
                last = session.Wish.Pitch;
            }
            Assert.That(session.Wish.Pitch, Is.EqualTo(0.3).Within(1e-9), "the kick is out of the aim again, the thumb's own turn stays");
            Assert.That(audio.Calls.Count, Is.EqualTo(calls), "nothing is heard of it");
            Assert.That(Drawn().NextHole, Is.EqualTo(0));

            // at the lowest the aim goes, it stays there
            Pull(in me);
            Heard(in me);
            Assert.That(session.Client.OwnShots.RefusedCount, Is.EqualTo(2));
            double lowest = GMath.DegToRad(PlayerCamera.PITCH_MIN);
            session.Wish.Pitch = lowest;
            for (int i = 0; i < 60; i++)
                arena.Step(1f / 60);
            Assert.That(session.Wish.Pitch, Is.EqualTo(lowest));
        }

        // Effects.WarmUp while LOADING, then shots as the client tells them: on their input tick, with the room's word and one refused.
        [Test]
        public void AShotShownAheadMakesNothingAndAllocatesNothing()
        {
            GameObject wall = WallAhead();
            try
            {
                Services.Reset();
                Services.Register<IAudio>(new SilentAudio());
                arena.BindHud(null);
                Duo();
                ToRoundOnesFight();
                Effects.WarmUp(arena);
                EffectsRunner r = Drawn();
                MatchSelf sg = Armed("sg"), ar = Armed("ar"), fists = Armed("fists");
                TestDelegate shots = () =>
                {
                    for (int k = 0; k < 6; k++)
                    {
                        MatchOwnShot shot = Pull(k % 3 == 0 ? sg : k % 3 == 1 ? ar : fists);
                        for (int f = 0; f < 18; f++)
                        {
                            arena.Step(1f / 60);
                            r.Tick(1.0 / 60);
                            if (f == 6 && k < 5)        // (the last one the room never tells)
                                arena.TellShot(Word(in shot, k % 2 == 0 ? ShotWhat.Map : ShotWhat.Fighter));
                        }
                    }
                };
                TestDelegate settled = () =>
                {
                    for (int f = 0; f < 150; f++)
                        r.Tick(1.0 / 60);
                };
                settled();                              // (the warm-up's own are over)
                shots();
                settled();
                int[] before = Things();
                shots();
                Assert.That(Things(), Is.EqualTo(before), "while they are in the air");
                settled();
                Assert.That(Things(), Is.EqualTo(before), "and after them");
                Assert.That(session.Client.OwnShots.ToldShown, Is.EqualTo(10), "(they were shown ahead)");
                Assert.That(session.Client.OwnShots.RefusedCount, Is.EqualTo(1));
                QuietFrame.AllocatesNothing(shots, "shells, bullets and jabs shown ahead, told and one refused");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
            }
        }

        // ------------------------------------------------------------------ the mode, a frame

        [Test]
        public void TheModesNameIsTeamArenaGds()
        {
            Welcome(MatchMode.Squad);
            Assert.That(arena.Mode, Is.EqualTo("squad"));
            Assert.That(arena.ModeName, Is.EqualTo("LONE WOLF · SQUAD"));
            arena.ModeId = "training";
            Assert.That(arena.Mode, Is.EqualTo("training"), "team_match's mode_id first");
            Assert.That(arena.ModeName, Is.EqualTo("TRAINING GROUND · SQUAD"));
            Assert.That(arena.QuietStageChange(), Is.False, "the team modes say when stage 2 begins");
        }

        [Test]
        public void TheSoloModeIsLoneWolf()
        {
            Solo();
            Assert.That(arena.Mode, Is.EqualTo("lonewolf"));
            Assert.That(arena.ModeName, Is.EqualTo("LONE WOLF"));
            Assert.That(arena.QuietStageChange(), Is.True, "the 1 vs 1 says nothing");
            Assert.That(arena.Player.DisplayName, Is.EqualTo("WOLF"));
            Assert.That(arena.Player.IsPlayer, Is.True);
            Assert.That(arena.Bot.DisplayName, Is.EqualTo("RIVAL"), "the opponent");
            Assert.That(arena.Fighters.Count, Is.EqualTo(2));
            Assert.That(arena.Fighters[0], Is.SameAs(arena.Player), "the player first");
            Assert.That(arena.Bot.Team, Is.EqualTo(-1), "fighter.gd's team in the 1 vs 1");
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            Duo();
            ToRoundOnesFight();
            tick = 660;
            arena.Step();
            QuietFrame.AllocatesNothing(() =>
            {
                tick += 1;
                arena.Step();
            }, "a frame of the fight");
        }

        // ------------------------------------------------------------------ on the loopback room

        IEnumerator Run(LoopbackRoom room, double ms)
        {
            int frames = (int)Math.Round(ms / FrameMs);
            for (int i = 0; i < frames; i++)
            {
                now += FrameMs;
                room.Pump(now);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator OnTheLoopbackRoomTheViewFollowsRoundOneAndThePickGoesOut()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true, PrepTicks = 180 };
            controls.enabled = false;
            arena.TickClock = null;                 // the client's clock (MatchClock.TickNow at the session's time)
            session.AllowLocalWs = true;
            session.enabled = true;
            arena.enabled = true;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            yield return Run(room, 500);
            Assert.That(arena.View, Is.SameAs(session.Client.View), "the view moved over to the new client");
            Assert.That(arena.Player, Is.Not.Null);
            Assert.That(arena.Player.DisplayName, Is.EqualTo("Wolf"), "the room's ROSTER");
            Assert.That(arena.Bot.DisplayName, Is.EqualTo("Other"));
            Assert.That(arena.Phase, Is.EqualTo(0), "the LOBBY");
            Assert.That(arena.RoundsToWin, Is.EqualTo(2), "the room's WELCOME");

            session.Ready(true);
            yield return Run(room, 1000);
            Assert.That(session.Client.View.Phase, Is.EqualTo(MatchPhase.Prep));
            Assert.That(arena.Phase, Is.EqualTo(0));
            Assert.That(arena.SendPick("smg"), Is.True, "PICK on the open socket");
            yield return Run(room, 100);
            Assert.That(room.Picks, Is.EqualTo(1), "the room has it");

            yield return Run(room, 3000);
            Assert.That(session.Client.View.Phase, Is.EqualTo(MatchPhase.Fight));
            Assert.That(arena.Phase, Is.EqualTo(1));
            Assert.That(arena.Counted, Is.True, "round 1's fight, seen from its PREP");
            Assert.That(hud.Calls, Has.Member("ShowRoundBanner 1||"));
            Assert.That(audio.Calls, Has.Member("Play countdown_go 0"));
            Assert.That(arena.Elapsed, Is.GreaterThan(0f), "the fight's clock at the room's tick");

            // the pause over the match: the gear opens it and the match runs on under it
            long frames = session.Frames;
            float elapsed = arena.Elapsed;
            hud.Press();
            Assert.That(screens.PauseOpen, Is.True);
            yield return Run(room, 500);
            Assert.That(session.Frames - frames, Is.EqualTo(30), "the match never stands still");
            Assert.That(arena.Elapsed, Is.GreaterThan(elapsed + 0.3f));
            Assert.That(screens.PauseOpen, Is.True, "the fight does not close it");
            screens.Resume();
            Assert.That(screens.PauseOpen, Is.False);
            Assert.That(controls.Deaf, Is.False);
        }

        // The session, the room and the arena's own frames: the trigger held, and every shot is seen and heard in the very frame its input
        // tick leaves in (it was the frame the room's SHOT came: a round trip later), once, for each one the room made.
        [UnityTest]
        public IEnumerator OnTheLoopbackRoomEveryOwnShotIsShownInTheFrameItLeavesInAndOnce()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true, PrepTicks = 60, OtherShown = false };
            var referee = new MatchReferee(room, (byte)OnlineGuns.IndexOf("ar"));
            controls.enabled = false;
            arena.TickClock = null;
            session.AllowLocalWs = true;
            session.enabled = true;
            arena.enabled = true;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            int told = 0;
            session.Client.View.Shot += (in MatchShot e) => told += e.Mine ? 1 : 0;
            session.Ready(true);
            yield return Run(room, 2500);
            Assert.That(session.Client.View.Phase, Is.EqualTo(MatchPhase.Fight));

            const string Sound = "Play ar_shot -1";
            int left = 0, ahead = 0;
            uint sent = session.Client.Packer.LastSeq;
            for (int i = 0; i < 120; i++)
            {
                session.Wish.Held = (ushort)(i < 90 ? MatchButtons.Fire : 0);
                yield return Run(room, FrameMs);
                // the shots on the ticks that left in this frame
                for (uint s = sent + 1; s <= session.Client.Packer.LastSeq; s++)
                    left += session.Client.Own.Prediction.ShotAt(s, out _) ? 1 : 0;
                sent = session.Client.Packer.LastSeq;
                int heard = Count(audio.Calls, Sound);
                Assert.That(heard, Is.EqualTo(left), "frame " + i + ": heard as it leaves");
                ahead += heard > told ? 1 : 0;
            }
            TestContext.WriteLine(referee.Shots.Count + " shots in the room, " + left + " heard; in " + ahead
                + " of 120 frames one was shown that the room had not told yet");
            Assert.That(referee.Shots.Count, Is.GreaterThan(8));
            Assert.That(Count(audio.Calls, Sound), Is.EqualTo(referee.Shots.Count), "each once");
            Assert.That(told, Is.EqualTo(referee.Shots.Count));
            Assert.That(ahead, Is.GreaterThan(referee.Shots.Count), "ahead of the room's word");
            Assert.That(session.Client.OwnShots.RefusedCount, Is.EqualTo(0));
        }

        // ------------------------------------------------------------------ the fakes (OnlineTeamViewTests' too)

        /// The match's HUD as the view calls it: each call as one line (the numbers in the invariant culture), the pick
        /// panel's state and callback, the properties set. Press is the gear (pause_pressed); Pick a gun chosen on the
        /// panel (it closes itself, as hud.gd's does).
        internal sealed class ArenaHud : IHud
        {
            public readonly List<string> Calls = new List<string>();
            /// The words with their sub-lines: "ShowCenter <text>|<sub>", "ShowResult <title>|<sub>" (OnlineEndTests').
            public readonly List<string> Words = new List<string>();
            public IReadOnlyList<string> Options;
            public IFighterView LastMarked;
            public int Binds;
            string picking = "";
            Action<string> onPick;

            static string N(float f) => f.ToString(CultureInfo.InvariantCulture);
            static string B(bool b) => b ? "1" : "0";

            static string Cool(IReadOnlyDictionary<string, int> cooldown)
            {
                if (cooldown == null)
                    return "-";
                var keys = new List<string>(cooldown.Keys);
                keys.Sort(StringComparer.Ordinal);
                var parts = new List<string>();
                foreach (string k in keys)
                    parts.Add(k + "=" + cooldown[k].ToString(CultureInfo.InvariantCulture));
                return string.Join(",", parts);
            }

            static string Strip(IReadOnlyList<bool> strip)
            {
                if (strip == null)
                    return "-";
                var s = new char[strip.Count];
                for (int i = 0; i < s.Length; i++)
                    s[i] = strip[i] ? 'T' : 'F';
                return new string(s);
            }

            public event Action PausePressed;

            public void Press() => PausePressed?.Invoke();

            public void Pick(string id)
            {
                picking = "";
                Action<string> cb = onPick;
                onPick = null;
                cb?.Invoke(id);
            }

            public void Bind(IPlayerControls player, IArenaView arena) => Binds++;
            public void ReloadLayout() => Calls.Add("ReloadLayout");
            public void ReleaseAll() => Calls.Add("ReleaseAll");
            public bool ControlsShown() => true;

            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "")
            {
                Calls.Add("ShowCenter " + text + "|" + N(seconds) + "|" + fsize.ToString(CultureInfo.InvariantCulture));
                Words.Add("ShowCenter " + text + "|" + sub);
            }

            public void ShowRoundBanner(int roundIndex, string area, string sub = "") =>
                Calls.Add("ShowRoundBanner " + roundIndex.ToString(CultureInfo.InvariantCulture) + "|" + area + "|" + sub);

            public void SkipRoundBanner() => Calls.Add("SkipRoundBanner");

            public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") =>
                Calls.Add("ShowBreak " + title + "|" + mine.ToString(CultureInfo.InvariantCulture) + "|"
                    + theirs.ToString(CultureInfo.InvariantCulture) + "|" + won.ToString(CultureInfo.InvariantCulture) + "|"
                    + nextRound.ToString(CultureInfo.InvariantCulture) + "|" + area + "|" + sub);

            public string BreakStep() => "";
            public int BreakScore(bool mine) => 0;
            public void ShowResult(string title, string sub = "", float delay = -1f)
            {
                Calls.Add("ShowResult " + title);
                Words.Add("ShowResult " + title + "|" + sub);
            }
            public string ResultTitle() => "";
            public bool ResultWon() => false;

            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null)
            {
                Options = options;
                picking = "pick";
                this.onPick = onPick;
                Calls.Add("OpenWeaponPick " + preselect + "|" + N(seconds) + "|" + Cool(cooldown) + "|" + Strip(strip));
            }

            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null)
            {
                Options = options;
                picking = "watch";
                Calls.Add("WatchWeaponPick " + picker + "|" + N(seconds) + "|" + Cool(cooldown) + "|" + Strip(strip));
            }

            public void CloseWeaponPick()
            {
                picking = "";
                onPick = null;
                Calls.Add("CloseWeaponPick");
            }

            public string WeaponPicking() => picking;

            public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "") =>
                Calls.Add("AddKillFeed " + killer + "|" + victim + "|" + weaponName + "|" + weaponIcon + "|" + B(headshot) + "|" + B(mine) + "|" + verb);

            public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName,
                string weaponIcon, bool headshot, bool mine, string verb = "") =>
                Calls.Add("AddTeamFeed " + killer + "|" + B(killerAlly) + "|" + victim + "|" + B(victimAlly) + "|" + weaponName + "|"
                    + weaponIcon + "|" + B(headshot) + "|" + B(mine) + "|" + verb);

            public (IFighterView by, IFighterView victim) Who;
            public void FeedFighters(IFighterView killer, IFighterView victim) => Who = (killer, victim);

            public void KnockBanner(string victimName) => Calls.Add("KnockBanner " + victimName);
            public void KillBanner(string victimName, bool headshot) => Calls.Add("KillBanner " + victimName + "|" + B(headshot));
            public void OutBanner(string victimName, string cause) => Calls.Add("OutBanner " + victimName + "|" + cause);
            public string BannerKind() => "";
            public void ConfirmKill(Vector3 pos) => Calls.Add("ConfirmKill");

            public void Reveal(IFighterView f, float seconds = 2.5f)
            {
                LastMarked = f;
                Calls.Add("Reveal " + f.DisplayName + "|" + N(seconds));
            }

            public void ShotHeard(IFighterView f) => Calls.Add("ShotHeard " + f.DisplayName);
            public void GunAlert(IFighterView f) => Calls.Add("GunAlert " + f.DisplayName);
            public void Footstep(IFighterView f) => Calls.Add("Footstep " + f.DisplayName);
            public bool OnScreen(Vector3 p) => true;
            public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) => Calls.Add("AddDamageDir");
            public float ButtonDistance(Vector2 pos) => 999f;
            public float FireScale() => 1f;
            public string HitKind() => "";
            public Rect ScoreRect() => default;
            public string SpectateFriendState(IFighterView who) => "";
            public bool SpectateAddFriend() => false;
            public bool MatchOver { get; set; }
            public float TipsTime { get; set; }
            public int FeedLines { get; set; }
            public bool EditorMode { get; set; }
            public string SelectedId { get; set; } = "";
            public GDict Layout { get; } = new GDict();
            public Rect EditorPanel { get; set; }
        }

        /// The screens over the match: the pause menu open or not; Resume is its own RESUME (or the end of its close).
        internal sealed class PauseScreens : IMatchScreens
        {
            public int Opens, Closes, AppPauses, Backs;
            /// The results opened over the match, each with its result (OnlineEndTests').
            public readonly List<GDict> Results = new List<GDict>();
            Action closed;

            public bool PauseOpen { get; private set; }

            public void ShowResults(GDict result, Arena arena) => Results.Add(result);

            public void OpenPause(Arena arena, Action closed)
            {
                Opens++;
                PauseOpen = true;
                this.closed = closed;
            }

            public void ClosePause()
            {
                if (!PauseOpen)
                    return;
                Closes++;
                Resume();
            }

            public void Resume()
            {
                PauseOpen = false;
                Action c = closed;
                closed = null;
                c?.Invoke();
            }

            public void AppPaused() => AppPauses++;
            public void Back() => Backs++;
        }

        // hears nothing (a call allocates nothing of its own)
        sealed class SilentAudio : IAudio
        {
            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) { }
            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) { }
            public void PlayMusic(string soundName, double volumeDb = -3.0) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb = -10.0) { }
            public void StopAmbience() { }
        }

        /// autoload/audio.gd as the view calls it: "Play name db" and "PlayAt name db".
        internal sealed class HeardAudio : IAudio
        {
            public readonly List<string> Calls = new List<string>();

            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) => Calls.Add("Play " + soundName + " " + N(volumeDb));

            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) =>
                Calls.Add("PlayAt " + soundName + " " + N(volumeDb));

            public void PlayMusic(string soundName, double volumeDb = -3.0) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb = -10.0) { }
            public void StopAmbience() { }
        }
    }
}
