// netarena lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineFightersTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// OnlineFighters, the other fighters of an online match as character models (remote_fighter.gd's puppets), with a model
// that writes down what it is told in place of the chars lane's CharacterModel (OnlineFighters.NewModel, Gait), on a
// MatchSession whose client hears the room's word from the test (WELCOME, ROSTER, ROUND by hand; SNAPSHOTs on time, each
// state sent four times so the drawing, two snapshots behind, falls between two of them: three would put it on the
// first one exactly, where the render clock's last rounding decides which state it draws), MatchSession's own capsules
// drawn (Draw) before the puppets' frame, and the sounds as OnlineArenaViewTests' audio fake hears them. As remote_fighter.gd, fighter.gd and
// arena.gd drive a fighter's model:
// - no model maker: no puppets, the capsules stay the bodies;
// - a model for each other fighter drawn (never the player's own), in its ROSTER outfit (a new outfit put on it), at its
//   feet facing its aim's yaw, the capsule not drawn under it, its muzzle the view's (remote_shot); put away while the
//   room does not send it;
// - apply_outlines: every enemy outlined, never a teammate; apply_graphics: the glow from MEDIUM up (a new install's
//   graphics 1), the outlines put again;
// - the hands: a new gun in them at once (set_loadout), a switch as switch_weapon (play_swap over the weapon's equip time,
//   "weapon_draw" at -10 dB), none while knocked, the round's first hand of fists as await_pick (empty_hands);
// - out and back: play_death once, nothing more while dead, a new round's revive();
// - the edges: the take-off (on_jump), the landing's sound, the heal's motion (a revive's too), a reload over the gun's
//   time, a throw;
// - the run: sprint and aiming (Gait) before update_locomotion, the velocity in the body's frame (x right, y ahead), no
//   run for a jump of more than 4 m or a move the room made; the aim along aim_forward;
// - another's SHOT and your HIT on its model: on_fire (the fists too), play_hit when it took damage;
// - its steps (fighter.gd _footsteps, with or without a model): at a run's pace on the floor, a run's loud and shown to
//   the other team (on_footstep's reveal and footprints), a crouch's and a walk's quiet; none under 1.4 m/s (the pace
//   starts again), in the air (the pace kept), for a jump, while out or away;
// - a frame allocating nothing.
// Nothing here leaves the machine (no socket: the room's word is the test's).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.Game.Online.Tests
{
    // The match protocol's zone (HIT's and HURT's): inside WolfArena.Game the name alone is Game's HitZone, the hit box
    // component main has now.
    using HitZone = WolfArena.Net.Protocol.Match.HitZone;

    public class OnlineFightersTests
    {
        const double TickMs = 1000.0 / MatchProtocol.TickHz;
        const ushort Up = OtherFlags.Seen | OtherFlags.OnFloor;
        const int On = RosterFlags.Connected;
        const string Draw = "PlayAt weapon_draw -10";
        /// The snapshots of one state before a frame draws it: the drawing is interp_ticks (two snapshots) behind the
        /// newest, so after three it is on the first of them, and the render clock's rounding (a few 1e-15 of a tick
        /// either way, MatchOthers' steering) decides whether that is the new state or the one before; after four it is
        /// between two of the new state's.
        internal const int SnapsAFrame = 4;

        double now, tick;
        uint snapTick;
        MatchSession session;
        OnlineArenaView arena;
        OnlineFighters fighters;
        OnlineArenaViewTests.HeardAudio audio;
        readonly List<FakeModel> made = new List<FakeModel>();
        readonly List<MatchOther> others = new List<MatchOther>();
        readonly MatchRoomMessage msg = new MatchRoomMessage();
        readonly MatchSnapshot snap = new MatchSnapshot();

        [SetUp]
        public void PuppetsOverASessionThatHearsTheTest()
        {
            Services.Reset();                       // no GameState: a new install's settings (graphics 1)
            audio = new OnlineArenaViewTests.HeardAudio();
            Services.Register<IAudio>(audio);
            now = 0;
            tick = 0;
            snapTick = 0;
            made.Clear();
            others.Clear();
            OnlineFighters.NewModel = (parent, bundle) =>
            {
                var m = new FakeModel(parent, bundle);
                made.Add(m);
                return m;
            };
            OnlineFighters.Gait = (m, sprint, aiming) => ((FakeModel)m).Gait(sprint, aiming);
            var go = new GameObject("Online fighters (test)");
            session = go.AddComponent<MatchSession>();
            session.Clock = () => now;
            // a client and its view, no socket (not a match url): the room's word comes from the test
            Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
            session.enabled = false;
            var controls = go.AddComponent<MatchControls>();
            controls.Session = session;
            arena = go.AddComponent<OnlineArenaView>();
            arena.enabled = false;
            arena.Session = session;
            arena.Controls = controls;
            arena.TickClock = () => tick;
            controls.Arena = arena;
            arena.Bind();
            fighters = go.AddComponent<OnlineFighters>();
            fighters.enabled = false;
            fighters.Arena = arena;
        }

        [TearDown]
        public void NothingLeft()
        {
            OnlineFighters.NewModel = null;
            OnlineFighters.Gait = null;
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

        void Welcome(MatchMode mode)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)mode,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 8,
                Tick = 0, NextSeq = 0, Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100,
                Jump = 100, GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(View.OnWelcome(in w, now), Is.True);
        }

        // a DUO's ROSTER: the player WOLF (slot 0) and MATE (1) on team 0, FOE1 (2) and FOE2 (3) on team 1; `mate` MATE's
        // outfit, `foe1` FOE1's flags
        void DuoRoster(string mate = "default", int foe1 = On)
        {
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            Add(0, 0, "WOLF", "default");
            Add(1, 0, "MATE", mate);
            Add(2, 1, "FOE1", "default", foe1);
            Add(3, 1, "FOE2", "default");
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        void Add(int slot, int team, string name, string outfit, int flags = On) =>
            msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
            {
                Slot = (byte)slot, Team = (byte)team, Flags = (byte)flags, Name = name, Outfit = outfit,
            };

        void Round(MatchPhase phase, int round, uint start, uint end, uint fightStart = 0)
        {
            msg.Clear();
            msg.Type = RoomMsg.Round;
            MatchRound r = msg.Round;
            r.Phase = (byte)phase;
            r.Round = (byte)round;
            r.PhaseStart = start;
            r.PhaseEnd = end;
            r.Teams = 2;
            r.Scores[0] = 0;
            r.Scores[1] = 0;
            r.LastWinner = MatchProtocol.None;
            r.Flags = RoundFlags.Zone;
            r.Gun = MatchProtocol.None;
            r.Picker = MatchProtocol.None;
            r.PickMask = 0;
            r.ZoneStartR = MatchQuant.ZoneR16(40);
            r.Stage2 = 90;
            r.FightStart = fightStart;
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        // a DUO in round 1's fight (PREP 0 .. 600, the fight from 600)
        void DuoFighting()
        {
            Welcome(MatchMode.Duo);
            DuoRoster();
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
        }

        // another fighter as a SNAPSHOT carries it (seen, on the floor unless `flags` says otherwise), Godot space, radians
        static MatchOther O(int slot, double x, double z, ushort flags = Up, int hp = 200, int weapon = 0, double yaw = 0,
            double y = 0, double pitch = 0) =>
            new MatchOther
            {
                Slot = (byte)slot, X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z),
                Yaw = MatchQuant.Yaw16(yaw), Pitch = MatchQuant.Pitch8(pitch), Flags = flags, Hp = (byte)hp, Weapon = (byte)weapon,
            };

        // one SNAPSHOT on time (YOUR STATE up at the origin, `others`) and the client's share of the phone's frame
        void Snap()
        {
            snapTick += 2;
            now += 2 * TickMs;
            snap.Clear();
            snap.Tick = snapTick;
            snap.Phase = (byte)MatchPhase.Fight;
            snap.Me.Flags = MeFlags.Alive | MeFlags.OnFloor;
            snap.Me.Hp = MatchQuant.Hp10(200);
            snap.Me.Partner = MatchProtocol.None;
            snap.OtherCount = others.Count;
            for (int i = 0; i < others.Count; i++)
                snap.Others[i] = others[i];
            Assert.That(View.OnSnapshot(snap, now), Is.True);
            session.Client.Own.OnSnapshot(in View.Me, now);
            View.Advance(now);
        }

        // what the room says now, as the next frame (of `delta` s) draws it: SnapsAFrame snapshots of it (the drawing runs
        // two behind), the capsules (MatchSession.Draw), the match's view (its fighters' newest), then the puppets
        void Frame(float delta = 0.05f)
        {
            for (int i = 0; i < SnapsAFrame; i++)
                Snap();
            session.Draw();
            arena.Step(delta);
            fighters.Step(delta);
        }

        FakeModel Model(int slot) => (FakeModel)fighters.ModelOf(slot);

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

        // ------------------------------------------------------------------ the models

        [Test]
        public void WithoutAModelMakerTheCapsulesStayTheBodies()
        {
            OnlineFighters.NewModel = null;
            DuoFighting();
            others.Add(O(1, 2, 0));
            others.Add(O(2, -3, 4));
            Frame();
            Assert.That(fighters.ModelOf(1), Is.Null);
            Assert.That(fighters.PlaceOf(1), Is.Null, "nothing made");
            Assert.That(session.OtherOf(1).GetComponent<MeshRenderer>().enabled, Is.True, "the capsule is the body");
            Assert.That(arena.FighterAt(1).Model, Is.Null);
        }

        [Test]
        public void EachOtherIsAModelInItsOutfitAtItsFeetFacingItsAim()
        {
            DuoFighting();
            others.Add(O(1, 2, -3, yaw: Math.PI / 2));
            others.Add(O(2, -4, 5));
            Frame();
            Assert.That(made.Count, Is.EqualTo(2), "one for each other fighter drawn, none for the player's own");
            Assert.That(fighters.ModelOf(0), Is.Null);
            FakeModel mate = Model(1);
            Assert.That(mate, Is.Not.Null);
            Assert.That(mate.Made, Is.EqualTo("default"), "the ROSTER's outfit");
            Transform place = fighters.PlaceOf(1);
            Assert.That(mate.Root.transform.parent, Is.SameAs(place), "under the slot's own place");
            Assert.That(place.gameObject.activeSelf, Is.True);
            Assert.That(place.gameObject.layer, Is.EqualTo(Layers.Actors));
            Assert.That(Vector3.Distance(place.position, GodotSpace.ToUnity(new GVec3(2f, 0f, -3f))), Is.LessThan(1e-4f), "at its feet");
            Assert.That(View.Others.TryGet(1, out MatchShownFighter shown), Is.True);
            Quaternion facing = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg((float)shown.Yaw), 0f);
            Assert.That(Quaternion.Angle(place.rotation, facing), Is.LessThan(0.01f), "facing the aim's yaw");
            Assert.That(session.OtherOf(1).GetComponent<MeshRenderer>().enabled, Is.False, "the capsule not drawn under the model");
            Assert.That(arena.FighterAt(1).Model, Is.SameAs(mate));
            Assert.That(arena.FighterAt(1).MuzzlePosition, Is.EqualTo(FakeModel.Muzzle), "remote_shot: the model's muzzle_position");
            Assert.That(Vector3.Distance(mate.LastAimDir, arena.FighterAt(1).AimForward), Is.LessThan(1e-4f), "set_aim along the aim");
        }

        [Test]
        public void EnemiesAreOutlinedTeammatesNeverAndTheGlowIsOnFromMedium()
        {
            DuoFighting();
            others.Add(O(1, 2, 0));
            others.Add(O(2, -4, 5));
            Frame();
            FakeModel mate = Model(1), foe = Model(2);
            Assert.That(mate.Calls, Has.Member("SetOutline 0"), "never a teammate");
            Assert.That(foe.Calls, Has.Member("SetOutline 1"), "every enemy");
            Assert.That(mate.Calls, Has.Member("SetGlow 1"), "a new install's graphics 1: MEDIUM");
            Assert.That(foe.Calls, Has.Member("SetGlow 1"));
            mate.Calls.Clear();
            Frame();
            Assert.That(mate.Calls, Has.No.Member("SetOutline 0"), "put once");
            fighters.ApplyGraphics();
            Assert.That(mate.Calls, Has.Member("SetGlow 1"), "apply_graphics: the glow again");
            Frame();
            Assert.That(mate.Calls, Has.Member("SetOutline 0"), "and the outlines");
        }

        [Test]
        public void ANewOutfitIsPutOnTheModel()
        {
            DuoFighting();
            others.Add(O(1, 2, 0));
            Frame();
            DuoRoster(mate: "fox");
            Frame();
            Assert.That(Model(1).Calls, Has.Member("ApplyBundle fox"));
            Assert.That(made.Count, Is.EqualTo(1), "the same model");
        }

        [Test]
        public void AFighterNotSentIsPutAwayUntilItIsAgain()
        {
            DuoFighting();
            others.Add(O(1, 2, 0));
            others.Add(O(2, -4, 5));
            Frame();
            others.RemoveAt(1);
            Frame();
            Assert.That(fighters.PlaceOf(2).gameObject.activeSelf, Is.False, "out of sight");
            Assert.That(fighters.PlaceOf(1).gameObject.activeSelf, Is.True);
            others.Add(O(2, -4, 5));
            Frame();
            Assert.That(fighters.PlaceOf(2).gameObject.activeSelf, Is.True);
            Assert.That(made.Count, Is.EqualTo(2), "the same model again");
        }

        // ------------------------------------------------------------------ the hands

        [Test]
        public void TheHandsFollowTheWeaponAsSetLoadoutAndSwitchWeaponDo()
        {
            DuoFighting();
            others.Add(O(1, 2, 0, weapon: 0));
            Frame();
            FakeModel mate = Model(1);
            Assert.That(mate.Calls, Has.Member("EquipWeapon weapon_ar"), "the round's gun in the hands at once (set_loadout)");
            Assert.That(audio.Calls, Has.No.Member(Draw));

            mate.Calls.Clear();
            others[0] = O(1, 2, 0, weapon: OnlineGuns.SidearmIndex);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlaySwap weapon_sidearm"), "switch_weapon: play_swap");
            Assert.That(mate.LastSwapSeconds, Is.EqualTo(0.15f).Within(1e-6f), "over the sidearm's equip time");
            Assert.That(Count(audio.Calls, Draw), Is.EqualTo(1), "weapon_draw, another's: -10 dB");

            mate.Calls.Clear();
            others[0] = O(1, 2, 0, weapon: 0);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlaySwap weapon_ar"), "back to the gun: a switch, not a new loadout");
            Assert.That(mate.LastSwapSeconds, Is.EqualTo(0.35f).Within(1e-6f));

            mate.Calls.Clear();
            others[0] = O(1, 2, 0, weapon: OnlineGuns.FistsIndex);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlaySwap "), "the fists: no model");
            Assert.That(Count(audio.Calls, Draw), Is.EqualTo(3));

            mate.Calls.Clear();
            others[0] = O(1, 2, 0, weapon: 1);
            Frame();
            Assert.That(mate.Calls, Has.Member("EquipWeapon weapon_smg"), "a new gun (a pick): in the hands at once");
            Assert.That(Count(audio.Calls, Draw), Is.EqualTo(3), "without a draw");

            mate.Calls.Clear();
            others[0] = O(1, 2, 0, Up | OtherFlags.Knocked, hp: 100, weapon: OnlineGuns.SidearmIndex);
            Frame();
            Assert.That(mate.Calls, Has.No.Member("PlaySwap weapon_sidearm"), "switch_weapon refuses while knocked");
            others[0] = O(1, 2, 0, weapon: OnlineGuns.SidearmIndex);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlaySwap weapon_sidearm"), "once it is up");
        }

        [Test]
        public void OutItDiesOnceAndANewRoundRevivesItEmptyHandedUntilItPicks()
        {
            DuoFighting();
            others.Add(O(1, 2, 0));
            Frame();
            FakeModel mate = Model(1);
            mate.Calls.Clear();
            others[0] = O(1, 2, 0, Up | OtherFlags.Dead, hp: 0);
            Frame();
            Frame();
            Assert.That(Count(mate.Calls, "PlayDeath"), Is.EqualTo(1), "die: play_death once");
            Assert.That(mate.Calls, Has.No.Member("UpdateLocomotion"), "not alive: nothing more");
            Assert.That(fighters.PlaceOf(1).gameObject.activeSelf, Is.True, "the body rests where it fell while the room sends it");

            mate.Calls.Clear();
            Round(MatchPhase.Prep, 2, 7200, 7800);
            others[0] = O(1, 2, 0, weapon: OnlineGuns.FistsIndex);
            Frame();
            Assert.That(Count(mate.Calls, "Revive"), Is.EqualTo(1), "reset_for_round: revive()");
            Assert.That(mate.Calls, Has.Member("EmptyHands"), "await_pick: the fists until the pick");
            Assert.That(mate.Calls, Has.No.Member("PlaySwap "));
            others[0] = O(1, 2, 0, weapon: 5);
            Frame();
            Assert.That(mate.Calls, Has.Member("EquipWeapon weapon_sniper"), "the pick in the hands at once");
        }

        // ------------------------------------------------------------------ the edges

        [Test]
        public void TheTakeOffTheLandingTheHealAReloadAndAThrow()
        {
            DuoFighting();
            others.Add(O(1, 2, 0));
            Frame();
            FakeModel mate = Model(1);
            mate.Calls.Clear();
            others[0] = O(1, 2, 0, OtherFlags.Seen, y: 0.5);
            Frame();
            Assert.That(mate.Calls, Has.Member("OnJump"), "off the floor, going up: on_jump");
            others[0] = O(1, 2, 0);
            Frame();
            Assert.That(audio.Calls, Has.Member("PlayAt land -9"), "the landing's sound");

            others[0] = O(1, 2, 0, Up | OtherFlags.Healing);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlayHeal 1"));
            others[0] = O(1, 2, 0);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlayHeal 0"));
            mate.Calls.Clear();
            others[0] = O(1, 2, 0, Up | OtherFlags.Reviving);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlayHeal 1"), "a revive plays the healing motion");

            mate.Calls.Clear();
            others[0] = O(1, 2, 0, Up | OtherFlags.Reloading);
            Frame();
            Frame();
            Assert.That(Count(mate.Calls, "PlayReload"), Is.EqualTo(1), "start_reload: once");
            Assert.That(mate.LastReload, Is.EqualTo((float)OnlineGuns.Of(0).Reload), "over the gun's reload time");
            others[0] = O(1, 2, 0, Up | OtherFlags.Throwing);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlayThrow"), "throw_grenade: play_throw");
        }

        // ------------------------------------------------------------------ the run

        [Test]
        public void TheRunIsTheVelocityInTheBodysFrameAfterSprintAndAiming()
        {
            DuoFighting();
            others.Add(O(1, 0, 0, yaw: Math.PI / 2));
            Frame(0.5f);
            FakeModel mate = Model(1);
            mate.Calls.Clear();
            // facing -X (yaw a quarter turn), 1 m along -X in half a second: 2 m/s ahead
            others[0] = O(1, -1, 0, Up | OtherFlags.Sprinting, yaw: Math.PI / 2);
            Frame(0.5f);
            Assert.That(mate.Calls, Is.EqualTo(new[] { "Gait 10", "UpdateLocomotion", "SetAim" }),
                "sprint and aiming, then update_locomotion, then the aim");
            Assert.That(mate.LastMove.x, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(mate.LastMove.y, Is.EqualTo(2f).Within(1e-3f), "ahead");
            Assert.That(mate.LastStance, Is.EqualTo((int)MatchStance.Stand));
            Assert.That(mate.LastOnFloor, Is.True);

            // crouched and aiming, 1 m along -Z in half a second: 2 m/s to its right (facing -X, its right is -Z)
            others[0] = O(1, -1, -1, Up | OtherFlags.Ads | (ushort)MatchStance.Crouch, yaw: Math.PI / 2);
            Frame(0.5f);
            Assert.That(mate.Calls[mate.Calls.Count - 3], Is.EqualTo("Gait 01"), "aiming");
            Assert.That(mate.LastMove.x, Is.EqualTo(2f).Within(1e-3f), "to its right");
            Assert.That(mate.LastMove.y, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(mate.LastStance, Is.EqualTo((int)MatchStance.Crouch));

            others[0] = O(1, 5, -1, yaw: Math.PI / 2);
            Frame(0.5f);
            Assert.That(mate.LastMove, Is.EqualTo(Vector2.zero), "6 m at once: a jump, no run");
            others[0] = O(1, 5, -2, Up | OtherFlags.MovedByRoom, yaw: Math.PI / 2);
            Frame(0.5f);
            Assert.That(mate.LastMove, Is.EqualTo(Vector2.zero), "a move the room made: no run");
        }

        // the footsteps heard since the calls were cleared, as their dB (each one of footstep_1 .. footstep_4)
        List<string> StepsHeard()
        {
            const string step = "PlayAt footstep_";
            var heard = new List<string>();
            foreach (string c in audio.Calls)
            {
                if (!c.StartsWith(step, StringComparison.Ordinal))
                    continue;
                Assert.That(c[step.Length] >= '1' && c[step.Length] <= '4', Is.True, c);
                heard.Add(c.Substring(c.LastIndexOf(' ') + 1));
            }
            return heard;
        }

        // `n` frames of 0.1 s, FOE1 (slot 2) moving `perFrame` m along -Z a frame from `z` (on the floor unless `flags`
        // says otherwise), MATE (slot 1) standing still where its run ended (x 10, z -1.5); FOE1's z after them
        double Run(int n, double z, double perFrame, ushort flags = Up)
        {
            for (int k = 0; k < n; k++)
            {
                z -= perFrame;
                others[0] = O(1, 10, -1.5);
                others[1] = O(2, 0, z, flags);
                Frame(0.1f);
            }
            return z;
        }

        [Test]
        public void AnothersStepsFollowItsRunAndALoudOneShowsAnEnemy()
        {
            OnlineFighters.NewModel = null;          // the steps are heard with or without a model
            var hud = new OnlineArenaViewTests.ArenaHud();
            arena.BindHud(hud);
            DuoFighting();
            others.Add(O(1, 10, 0));
            others.Add(O(2, 0, 0));
            Frame(0.1f);
            audio.Calls.Clear();
            hud.Calls.Clear();

            // both run standing at 5 m/s (0.5 m a 0.1 s frame): 0.109 of a run's pace (4.6 m/s) a frame, a step past 0.3
            for (int k = 1; k <= 3; k++)
            {
                others[0] = O(1, 10, -0.5 * k);
                others[1] = O(2, 0, -0.5 * k);
                Frame(0.1f);
                if (k < 3)
                    Assert.That(StepsHeard(), Is.Empty, "not yet");
            }
            Assert.That(StepsHeard(), Is.EqualTo(new[] { "1", "1" }), "a run's step for each, loud (1 dB)");
            Assert.That(hud.Calls, Has.Member("Reveal FOE1|1"), "on_footstep: the enemy shows for a second");
            Assert.That(hud.Calls, Has.Member("Footstep FOE1"), "its footprints on the minimap");
            Assert.That(hud.Calls, Has.No.Member("Reveal MATE|1"), "never a teammate");
            Assert.That(hud.Calls, Has.No.Member("Footstep MATE"));

            // crouched, the same run: a quiet step (-11 dB) every 0.5 s of the pace, nobody shown
            audio.Calls.Clear();
            hud.Calls.Clear();
            double z = Run(4, -1.5, 0.5, Up | (ushort)MatchStance.Crouch);
            Assert.That(StepsHeard(), Is.Empty, "0.43 of the pace");
            z = Run(1, z, 0.5, Up | (ushort)MatchStance.Crouch);
            Assert.That(StepsHeard(), Is.EqualTo(new[] { "-11" }));
            Assert.That(hud.Calls, Has.No.Member("Footstep FOE1"), "a quiet step shows nobody");

            // a walk standing at 1.875 m/s (under WALK_SPEED + 0.3): quiet, every 0.3 s of the pace (8 frames)
            audio.Calls.Clear();
            hud.Calls.Clear();
            z = Run(7, z, 0.1875);
            Assert.That(StepsHeard(), Is.Empty);
            z = Run(9, z, 0.1875);
            Assert.That(StepsHeard(), Is.EqualTo(new[] { "-11", "-11" }), "frames 8 and 16");
            Assert.That(hud.Calls, Has.No.Member("Footstep FOE1"));

            // under 1.4 m/s the pace starts again; in the air it is kept
            audio.Calls.Clear();
            z = Run(2, z, 0.5);
            z = Run(1, z, 0.125);
            z = Run(2, z, 0.5);
            Assert.That(StepsHeard(), Is.Empty, "the slow frame started the pace again");
            z = Run(1, z, 0.5, OtherFlags.Seen);
            Assert.That(StepsHeard(), Is.Empty, "no step in the air");
            z = Run(1, z, 0.5);
            Assert.That(StepsHeard(), Is.EqualTo(new[] { "1" }), "the pace kept through the air");

            // a jump of more than 4 m is no step; out, or away (its line dropped), it makes none
            audio.Calls.Clear();
            z = Run(1, z, 6);
            Assert.That(StepsHeard(), Is.Empty, "a jump");
            Run(6, z, 0.5, Up | OtherFlags.Dead);
            Assert.That(StepsHeard(), Is.Empty, "out");
            DuoRoster(foe1: 0);
            Assert.That(arena.FighterAt(2).Away, Is.True);
            Run(6, z, 0.5);
            Assert.That(StepsHeard(), Is.Empty, "away");
        }

        [Test]
        public void LocalVelocityIsTheBodysFrameAndAimForwardFighterGds()
        {
            Vector2 v = OnlineFighters.LocalVelocity(0, -3, 0);
            Assert.That(v.x, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(v.y, Is.EqualTo(3f).Within(1e-6f), "yaw 0 faces -Z: ahead");
            v = OnlineFighters.LocalVelocity(3, 0, 0);
            Assert.That(v.x, Is.EqualTo(3f).Within(1e-6f), "+X is to its right");
            Assert.That(v.y, Is.EqualTo(0f).Within(1e-6f));
            Vector3 aim = OnlineFighters.AimForward(0, 0);
            Assert.That(Vector3.Distance(aim, GodotSpace.ToUnity(new GVec3(0f, 0f, -1f))), Is.LessThan(1e-6f), "Godot's -Z");
            aim = OnlineFighters.AimForward(Math.PI / 2, Math.PI / 4);
            Vector3 want = GodotSpace.ToUnity(new GVec3(-Mathf.Sqrt(0.5f), Mathf.Sqrt(0.5f), 0f));
            Assert.That(Vector3.Distance(aim, want), Is.LessThan(1e-6f), "a quarter turn faces -X, up 45 degrees");
        }

        // ------------------------------------------------------------------ shots and hits

        [Test]
        public void AnothersShotAndYourHitPlayOnItsModel()
        {
            DuoFighting();
            others.Add(O(1, 2, 0));
            others.Add(O(2, -4, 5));
            Frame();
            FakeModel foe = Model(2);
            foe.Calls.Clear();
            arena.TellShot(new MatchShot { Shooter = 2, Weapon = 0, X = 0, Y = 1, Z = 0, What = ShotWhat.Nothing });
            Assert.That(foe.Calls, Is.EqualTo(new[] { "OnFire" }), "remote_shot: on_fire, from the model's muzzle");
            arena.TellShot(new MatchShot { Shooter = 2, Weapon = OnlineGuns.FistsIndex, X = -4, Y = 1, Z = 4, What = ShotWhat.Nothing });
            Assert.That(Count(foe.Calls, "OnFire"), Is.EqualTo(2), "the fists too (on_fire comes before the melee's return)");
            arena.TellHit(new MatchHit { Victim = 2, Zone = HitZone.Body, Damage = 30 });
            Assert.That(foe.Calls, Has.Member("PlayHit"), "take_damage: the flinch");
            foe.Calls.Clear();
            arena.TellHit(new MatchHit { Victim = 2, Zone = HitZone.Body, Damage = 0 });
            Assert.That(foe.Calls, Has.No.Member("PlayHit"), "no damage, no flinch");
        }

        // ------------------------------------------------------------------ a frame

        [Test]
        public void APuppetsFrameAllocatesNothing()
        {
            DuoFighting();
            others.Add(O(1, 2, 0, Up | OtherFlags.Sprinting));
            others.Add(O(2, -4, 5));
            Frame();
            Frame();
            Model(1).Quiet = true;
            Model(2).Quiet = true;
            Assert.That(() => fighters.Step(0.05f), Is.Not.AllocatingGCMemory());
        }

        // ------------------------------------------------------------------ the model's stand-in

        /// A character model that writes down what it is told (a line a call; Quiet: not), its muzzle at a place of its
        /// own, the last run, aim, swap and reload it was given.
        internal sealed class FakeModel : ICharacterModel
        {
            public static readonly Vector3 Muzzle = new Vector3(7f, 8f, 9f);
            public readonly List<string> Calls = new List<string>();
            public readonly string Made;
            public bool Quiet;
            public Vector2 LastMove;
            public int LastStance = -1;
            public bool LastOnFloor;
            public float LastAimPitch;
            public Vector3 LastAimDir;
            public float LastSwapSeconds = -1f;
            public float LastReload = -1f;

            public FakeModel(Transform parent, string bundle)
            {
                Made = bundle;
                Root = new GameObject("Model (test)");
                Root.transform.SetParent(parent, false);
            }

            void Say(string line)
            {
                if (!Quiet)
                    Calls.Add(line);
            }

            public GameObject Root { get; }
            public void Setup(string bundleId, bool withWeapon = true) => Say("Setup " + bundleId);
            public void ApplyBundle(string bundleId) => Say("ApplyBundle " + bundleId);
            public void SetOutline(bool on) => Say(on ? "SetOutline 1" : "SetOutline 0");
            public void SetGlow(bool on) => Say(on ? "SetGlow 1" : "SetGlow 0");

            public void UpdateLocomotion(Vector2 v, int stance, bool onFloor, float delta)
            {
                LastMove = v;
                LastStance = stance;
                LastOnFloor = onFloor;
                Say("UpdateLocomotion");
            }

            public bool GunUp() => true;
            public void RaiseGun() { }
            public bool StandingUp() => false;
            public float LandDip() => 0f;

            public void SetAim(float pitch, Vector3 aimDir)
            {
                LastAimPitch = pitch;
                LastAimDir = aimDir;
                Say("SetAim");
            }

            /// Gait: model.sprint and model.aiming, as they are set before update_locomotion.
            public void Gait(bool sprint, bool aiming) => Say(sprint ? (aiming ? "Gait 11" : "Gait 10") : (aiming ? "Gait 01" : "Gait 00"));

            public void OnFire() => Say("OnFire");
            public void OnPunch() => Say("OnPunch");
            public void OnJump() => Say("OnJump");

            public void PlayReload(float seconds)
            {
                LastReload = seconds;
                Say("PlayReload");
            }

            public void PlayHeal(bool on) => Say(on ? "PlayHeal 1" : "PlayHeal 0");

            public void PlaySwap(string modelName, float seconds)
            {
                LastSwapSeconds = seconds;
                Say("PlaySwap " + modelName);
            }

            public void PlayHit() => Say("PlayHit");
            public void PlayThrow() => Say("PlayThrow");
            public void PlayDeath() => Say("PlayDeath");
            public void Revive() => Say("Revive");
            public void PlayVictory(string clip = "victory") => Say("PlayVictory");
            public void PlayLobby(bool cheer = false) => Say("PlayLobby");
            public Vector3 HeadUp() => Vector3.up;
            public void EmptyHands() => Say("EmptyHands");
            public void EquipWeapon(string modelName) => Say("EquipWeapon " + modelName);
            public Vector3 MuzzlePosition() => Muzzle;
            public bool ArmsUp() => false;
            public void PlaceGun() { }
            public Vector3 BonePosition(string role) => Vector3.zero;
        }
    }
}
