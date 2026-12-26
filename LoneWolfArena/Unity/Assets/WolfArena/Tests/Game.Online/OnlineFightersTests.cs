// netarena lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineFightersTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// OnlineFighters, the fighters of an online match as character models (remote_fighter.gd's puppets, and the player's own
// as player.gd drives it), with a model that writes down what it is told in place of the chars lane's CharacterModel
// (OnlineFighters.NewModel, Gait, Visible; the game's are CharacterModel's: ResetSeams), on a
// MatchSession whose client hears the room's word from the test (WELCOME, ROSTER, ROUND by hand; SNAPSHOTs on time, each
// state sent five times so the drawing, three snapshots behind, falls between two of them: four would put it on the
// first one exactly, where the render clock's last rounding decides which state it draws), MatchSession's own capsules
// drawn (Draw) before the puppets' frame, and the sounds as OnlineArenaViewTests' audio fake hears them. As remote_fighter.gd, fighter.gd and
// arena.gd drive a fighter's model:
// - no model maker: no puppets, the capsules stay the bodies;
// - every player of the ROSTER has his model before anybody shoots: one a frame, the player's own first, then who is in
//   sight, then the rest, out of sight until the room shows him (a player who joins later the same way; who is in sight
//   before his turn is not drawn, no capsule either); the guns read and the round's gun put in the hands while hidden; with
//   the game's own model the frame an enemy appears in makes no object, mesh, material or graph;
// - a model for each other fighter drawn, in its ROSTER outfit (a new outfit put on it; an empty one a bot's outfit,
//   drawn once), at its feet facing its aim's yaw, the capsule not drawn under it, its muzzle the view's (remote_shot);
//   put away while the room does not send it;
// - the player's own fighter a model too, where YOUR STATE is as the screen shows it, in its ROSTER outfit, never
//   outlined, its capsule not drawn: player.gd's facing (holding while the camera goes round, turning to where the stick
//   runs, facing the aim while it fires and a moment after), the gait and run from YOUR STATE, its edges (the take-off
//   and its sound, the landing, a switch at -6 dB, the heal, a reload, a throw), its soft steps, play_death and a new
//   round's revive, the victory pose once the match is won (and the camera's VictoryCam); _update_fade: hidden in the
//   sniper's scope and while the camera is at its head (OnlineCamera's own rig: a corner behind and beside it, in every
//   stance, the game's own model with its gun too), its fall always shown, and whoever is watched always drawn;
// - a lying body along the slope it is on (the player's own from the floor YOUR STATE tells, another's from a ray down at
//   its feet, remote_fighter.gd _lean_on_floor): eased over and up again, at once for who comes into sight lying, as it
//   fell once out, upright in a new round, level in the air;
// - apply_outlines: every enemy told so, never a teammate; apply_graphics: the glow from MEDIUM up (a new install's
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
// - the hit boxes on its model's bones (fighter.gd _update_hitboxes: the head's zone HEAD_LIFT along head_up() over the
//   head bone, the chest between spine2 and spine3; a standing body's without a model), and the aim assist's body line
//   from between the feet bones to over the head along its up (player.gd _body_miss_angle, on a body lying across the
//   view: the red crosshair by its feet, the head's zone on its head);
// - the player's own reload, a shotgun's pump, the med kit's loop and its end (fighter.gd), a frag's first bounce
//   (grenade.gd): each once, none again after a reconnect or for a new round;
// - a team match's far fighters at MEDIUM: no shadow past 15 m of the camera (team_arena.gd _update_shadow_cut);
// - a frame allocating nothing.
// Nothing here leaves the machine (no socket: the room's word is the test's).
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;

namespace WolfArena.Game.Online.Tests
{
    // The match protocol's zone (HIT's and HURT's): inside WolfArena.Game the name alone is Game's HitZone, the hit box
    // component main has now.
    using HitZone = WolfArena.Net.Protocol.Match.HitZone;

    public partial class OnlineFightersTests
    {
        const double TickMs = 1000.0 / MatchProtocol.TickHz;
        const ushort Up = OtherFlags.Seen | OtherFlags.OnFloor;
        const int On = RosterFlags.Connected;
        const string Draw = "PlayAt weapon_draw -10";
        /// The snapshots of one state before a frame draws it: the drawing is interp_ticks (MatchProtocol.InterpSnaps
        /// snapshots, three) behind the newest, so after four it is on the first of them, and the render clock's rounding
        /// (a few 1e-15 of a tick either way, MatchOthers' steering) decides whether that is the new state or the one
        /// before; after five it is between two of the new state's.
        internal const int SnapsAFrame = MatchProtocol.InterpSnaps + 2;

        double now, tick;
        uint snapTick;
        MatchMe me;                     // YOUR STATE the next snapshots carry (up at the origin, standing, gun 0 in hand)
        MatchSession session;
        OnlineArenaView arena;
        OnlineFighters fighters;
        OnlineCamera eye;               // the player's own view, in the tests that have one (AnEye)
        readonly OtherColliders walls = new OtherColliders();
        OnlineArenaViewTests.HeardAudio audio;
        readonly List<FakeModel> made = new List<FakeModel>();
        readonly List<MatchOther> others = new List<MatchOther>();
        readonly List<MatchFrag> frags = new List<MatchFrag>();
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
            frags.Clear();
            OnlineFighters.NewModel = (parent, bundle) =>
            {
                var m = new FakeModel(parent, bundle);
                made.Add(m);
                return m;
            };
            OnlineFighters.Gait = (m, sprint, aiming) => ((FakeModel)m).Gait(sprint, aiming);
            OnlineFighters.Visible = (m, on) => ((FakeModel)m).Shown(on);
            me = new MatchMe { Flags = MeFlags.Alive | MeFlags.OnFloor, Hp = MatchQuant.Hp10(200), Partner = MatchProtocol.None };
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
            eye = null;
        }

        [TearDown]
        public void NothingLeft()
        {
            OnlineFighters.ResetSeams();
            if (session != null)
                UnityEngine.Object.DestroyImmediate(session.gameObject);
            walls.PutBack();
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

        void Round(MatchPhase phase, int round, uint start, uint end, uint fightStart = 0, int gun = MatchProtocol.None)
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
            r.Gun = (byte)gun;
            r.Picker = MatchProtocol.None;
            r.PickMask = 0;
            r.ZoneStartR = MatchQuant.ZoneR16(40);
            r.Stage2 = 90;
            r.FightStart = fightStart;
            Assert.That(View.OnMessage(msg, now), Is.True);
        }

        // a DUO in round 1's fight (PREP 0 .. 600, in whose frames every model is made; the fight from 600)
        void DuoFighting(string mate = "default")
        {
            Welcome(MatchMode.Duo);
            DuoRoster(mate);
            Round(MatchPhase.Lobby, 0, 0, 0);
            Round(MatchPhase.Prep, 1, 0, 600);
            PrepFrames();
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
        }

        // more frames of the PREP than there are models and guns to make ready (one a frame)
        void PrepFrames()
        {
            for (int i = 0; i < 40; i++)
                fighters.Step(0.016f);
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
            snap.Me = me;
            snap.OtherCount = others.Count;
            for (int i = 0; i < others.Count; i++)
                snap.Others[i] = others[i];
            snap.FragCount = frags.Count;
            for (int i = 0; i < frags.Count; i++)
                snap.Frags[i] = frags[i];
            Assert.That(View.OnSnapshot(snap, now), Is.True);
            session.Client.Own.OnSnapshot(in View.Me, now);
            View.Advance(now);
        }

        // what the room says now, as the next frame (of `delta` s) draws it: SnapsAFrame snapshots of it (the drawing runs
        // three behind), the capsules (MatchSession.Draw), the match's view (its fighters' newest), then the puppets
        void Frame(float delta = 0.05f)
        {
            for (int i = 0; i < SnapsAFrame; i++)
                Snap();
            session.Draw();
            arena.Step(delta);
            fighters.Step(delta);
            if (eye != null)
                eye.Step(delta);                    // (LateUpdate, before the puppets' own)
            fighters.Fade();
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
            Assert.That(made.Count, Is.EqualTo(4), "one for each player of the ROSTER (made in the PREP), nobody a second one");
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
            Assert.That(made.Count, Is.EqualTo(4), "the same model (and the three others')");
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
            Assert.That(made.Count, Is.EqualTo(4), "the same model again (and the three others')");
        }

        // ------------------------------------------------------------------ before the fight

        [Test]
        public void EveryPlayersModelIsMadeInThePrepOneAFrameAndHiddenUntilHeIsSeen()
        {
            Welcome(MatchMode.Duo);
            DuoRoster(mate: "fox");
            Round(MatchPhase.Lobby, 0, 0, 0);
            for (int n = 1; n <= 4; n++)
            {
                fighters.Step(0.016f);
                Assert.That(made.Count, Is.EqualTo(n), "one a frame");
            }
            Assert.That(Model(0), Is.SameAs(made[0]), "the player's own first");
            Assert.That(Model(1).Made, Is.EqualTo("fox"), "in the ROSTER's outfit");
            Round(MatchPhase.Prep, 1, 0, 600);
            PrepFrames();
            Assert.That(made.Count, Is.EqualTo(4), "each once");
            for (int slot = 0; slot < 4; slot++)
            {
                Assert.That(fighters.PlaceOf(slot).gameObject.activeSelf, Is.False, "nobody is in sight yet");
                Assert.That(arena.FighterAt(slot).Model, Is.Null, "his places are his own until he is drawn, not a waiting model's");
                Assert.That(Model(slot).Calls, Has.Member("SetGlow 1"), "as he will be drawn: the glow");
                Assert.That(Model(slot).Calls, Has.Member(slot < 2 ? "SetOutline 0" : "SetOutline 1"), "and the outline");
                Assert.That(Model(slot).Calls, Has.No.Member("UpdateLocomotion"), "nothing drives him");
            }
            Assert.That(audio.Calls, Is.Empty, "nothing is heard of it");

            others.Add(O(2, -4, 5));
            FakeModel foe = Model(2);
            foe.Calls.Clear();
            Frame();
            Assert.That(made.Count, Is.EqualTo(4), "the frame he steps into sight makes nothing");
            Assert.That(Model(2), Is.SameAs(foe));
            Assert.That(fighters.PlaceOf(2).gameObject.activeSelf, Is.True);
            Assert.That(arena.FighterAt(2).Model, Is.SameAs(foe), "his hit boxes and his muzzle are the model's now");
            Assert.That(foe.Calls, Has.No.Member("SetGlow 1").And.No.Member("SetOutline 1"), "his materials were made before");
            Assert.That(foe.Calls, Has.Member("UpdateLocomotion"));
            Assert.That(audio.Calls, Has.No.Member(Draw));
        }

        [Test]
        public void TheRoundsGunIsInAHiddenFightersHandsBeforeHeIsSeen()
        {
            Welcome(MatchMode.Duo);
            DuoRoster();
            Round(MatchPhase.Prep, 1, 0, 600);
            PrepFrames();
            FakeModel foe = Model(2);
            for (int w = 0; w <= OnlineGuns.SidearmIndex; w++)
                Assert.That(ReadOnce("EquipWeapon " + OnlineGuns.Of(w).Model), Is.True, "every gun's file is read before the fight: " + w);
            Round(MatchPhase.Prep, 1, 0, 600, gun: 3);
            PrepFrames();
            string gun = "EquipWeapon " + OnlineGuns.Of(3).Model;
            Assert.That(foe.Calls[foe.Calls.Count - 1], Is.EqualTo(gun), "the round's gun, picked in the PREP");
            foe.Calls.Clear();
            others.Add(O(2, -4, 5, weapon: 3));
            Frame();
            Assert.That(foe.Calls, Has.No.Member(gun), "nothing is put in his hands in the frame he appears in");
            Assert.That(foe.Calls, Has.No.Member("PlaySwap " + OnlineGuns.Of(3).Model));

            // seen with the sidearm out first: that one is in his hands at once, without a draw
            FakeModel other = Model(3);
            other.Calls.Clear();
            others.Add(O(3, -4, 8, weapon: OnlineGuns.SidearmIndex));
            Frame();
            Assert.That(other.Calls, Has.Member("EquipWeapon weapon_sidearm"));
            Assert.That(audio.Calls, Has.No.Member(Draw));

            // out of sight again as the next round's gun is picked: his model gets it there, on its feet
            others.Clear();
            Frame();
            foe.Calls.Clear();
            Round(MatchPhase.Prep, 2, 7200, 7800, gun: 5);
            PrepFrames();
            Assert.That(foe.Calls, Is.EqualTo(new[] { "Revive", "EquipWeapon weapon_sniper" }), "reset_for_round and the pick, once");
            foe.Calls.Clear();
            others.Add(O(2, -4, 5, weapon: 5));
            Frame();
            Assert.That(foe.Calls, Has.No.Member("Revive").And.No.Member("EquipWeapon weapon_sniper"));
            Assert.That(audio.Calls, Has.No.Member(Draw));
        }

        // round_rules.gd PICK_ROUNDS: one pick holds for two rounds, so every second round's gun is the one he was last seen with
        [Test]
        public void TheSameGunInTheNextRoundIsInHisHandsBeforeHeIsSeenAgainToo()
        {
            Welcome(MatchMode.Duo);
            DuoRoster();
            Round(MatchPhase.Prep, 1, 0, 600, gun: 3);
            PrepFrames();
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600, gun: 3);
            others.Add(O(2, -4, 5, weapon: 3));
            others.Add(O(3, -4, 8, weapon: 3));
            Frame();
            FakeModel foe = Model(2), other = Model(3);
            others[1] = O(3, -4, 8, OtherFlags.Seen | OtherFlags.Dead, hp: 0, weapon: 3);
            Frame();
            Assert.That(other.Calls, Has.Member("PlayDeath"));
            others.Clear();
            Frame();
            foe.Calls.Clear();
            other.Calls.Clear();
            Round(MatchPhase.Prep, 2, 7200, 7800, gun: 3);
            PrepFrames();
            string gun = "EquipWeapon " + OnlineGuns.Of(3).Model;
            Assert.That(foe.Calls, Is.EqualTo(new[] { "Revive", gun }), "reset_for_round while nobody sees him, once");
            Assert.That(other.Calls, Is.EqualTo(new[] { "Revive", gun }), "the one who fell too");
            foe.Calls.Clear();
            other.Calls.Clear();
            others.Add(O(2, -4, 5, weapon: 3));
            others.Add(O(3, -4, 8, weapon: 3));
            Frame();
            foreach (FakeModel m in new[] { foe, other })
                Assert.That(m.Calls, Has.No.Member("Revive").And.No.Member(gun), "nothing is put in his hands in the frame he appears in");
            Assert.That(audio.Calls, Has.No.Member(Draw));
        }

        // round_rules.gd: every third round of a 1 v 1 waits for a new pick; until it is made nobody has a gun
        [Test]
        public void AnUnseenFightersHandsWaitForTheNewPick()
        {
            Welcome(MatchMode.Solo);
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            Add(0, 0, "WOLF", "default");
            Add(1, 1, "FOE", "default");
            Assert.That(View.OnMessage(msg, now), Is.True);
            Round(MatchPhase.Prep, 2, 0, 180, gun: 3);
            PrepFrames();
            tick = 180;
            Round(MatchPhase.Fight, 2, 180, 180 + 110 * 60, 180, gun: 3);
            others.Add(O(1, -4, 5, weapon: 3));
            Frame();
            FakeModel foe = Model(1);
            others.Clear();
            Frame();
            foe.Calls.Clear();
            Round(MatchPhase.Prep, 3, 7200, 7800);
            PrepFrames();
            Assert.That(foe.Calls, Is.Empty, "nothing for a gun that is not picked yet");
            Round(MatchPhase.Prep, 3, 7200, 7800, gun: 5);
            PrepFrames();
            Assert.That(foe.Calls, Is.EqualTo(new[] { "Revive", "EquipWeapon " + OnlineGuns.Of(5).Model }));
        }

        // a team match: each has a gun of his own (ROUND names none), and keeps it into the next round unless he picks another
        [Test]
        public void WhereEachHasHisOwnGunAnUnseenOneHasLastRoundsInHisHands()
        {
            DuoFighting();
            others.Add(O(2, -4, 5, weapon: 3));
            others.Add(O(3, -4, 8, weapon: 5));
            Frame();
            FakeModel foe = Model(2), other = Model(3), mate = Model(1);
            others.Clear();
            Frame();
            foe.Calls.Clear();
            other.Calls.Clear();
            mate.Calls.Clear();
            PrepFrames();
            Assert.That(foe.Calls, Is.Empty, "the same round: he has it in his hands still");
            Round(MatchPhase.Prep, 2, 7200, 7800);
            PrepFrames();
            Assert.That(foe.Calls, Is.EqualTo(new[] { "Revive", "EquipWeapon " + OnlineGuns.Of(3).Model }));
            Assert.That(other.Calls, Is.EqualTo(new[] { "Revive", "EquipWeapon " + OnlineGuns.Of(5).Model }));
            Assert.That(mate.Calls, Is.Empty, "one never seen: nobody knows his gun");
            foe.Calls.Clear();
            other.Calls.Clear();
            others.Add(O(2, -4, 5, weapon: 3));
            others.Add(O(3, -4, 8, weapon: 0));         // (this one picked another)
            Frame();
            Assert.That(foe.Calls, Has.No.Member("Revive").And.No.Member("EquipWeapon " + OnlineGuns.Of(3).Model));
            Assert.That(other.Calls, Has.Member("EquipWeapon " + OnlineGuns.Of(0).Model).And.No.Member("Revive"));
            Assert.That(audio.Calls, Has.No.Member(Draw));
        }

        [Test]
        public void ThePlayersOwnModelWaitsForTheRosterToSayWhatHeWears()
        {
            Welcome(MatchMode.Duo);
            Round(MatchPhase.Lobby, 0, 0, 0);
            fighters.Step(0.016f);
            Assert.That(made, Is.Empty, "a frame between the WELCOME and the ROSTER: nobody knows his outfit yet");
            DuoRoster();
            fighters.Step(0.016f);
            Assert.That(made.Count, Is.EqualTo(1));
            Assert.That(Model(0).Made, Is.EqualTo("default"));
            PrepFrames();
            Assert.That(Model(0).Calls, Has.No.Member("ApplyBundle default"), "dressed once");
        }

        bool ReadOnce(string line)
        {
            int n = 0;
            foreach (FakeModel m in made)
                n += Count(m.Calls, line);
            return n == 1;
        }

        [Test]
        public void WhoJoinsLaterIsMadeInOneOfTheNextFramesBeforeHeIsShown()
        {
            DuoFighting();
            others.Add(O(1, 2, 0));
            Frame();
            Assert.That(made.Count, Is.EqualTo(4));
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            Add(0, 0, "WOLF", "default");
            Add(1, 0, "MATE", "default");
            Add(2, 1, "FOE1", "default");
            Add(3, 1, "FOE2", "default");
            Add(4, 1, "FOE3", "royal");
            Add(5, 0, "GONE", "royal", RosterFlags.Left);
            Assert.That(View.OnMessage(msg, now), Is.True);
            fighters.Step(0.016f);
            Assert.That(made.Count, Is.EqualTo(5), "the newcomer's, not the one's who left for good");
            Assert.That(Model(4).Made, Is.EqualTo("royal"));
            fighters.Step(0.016f);
            Assert.That(fighters.PlaceOf(4).gameObject.activeSelf, Is.False, "out of sight");
            Assert.That(made.Count, Is.EqualTo(5));
            others.Add(O(4, -4, 5));
            Frame();
            Assert.That(made.Count, Is.EqualTo(5));
            Assert.That(fighters.PlaceOf(4).gameObject.activeSelf, Is.True);
        }

        [Test]
        public void BackInARunningFightTheModelsComeOneAFrameWhoIsInSightFirst()
        {
            Welcome(MatchMode.Duo);
            DuoRoster();
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            others.Add(O(3, 2, 0));
            others.Add(O(2, -4, 5));
            Frame();
            Assert.That(made.Count, Is.EqualTo(1), "one a frame, however many are in sight");
            Assert.That(Model(0), Is.Not.Null, "the player's own first");
            Assert.That(session.OtherOf(3).GetComponent<MeshRenderer>().enabled, Is.False, "nobody is a capsule meanwhile");
            Assert.That(session.OtherOf(2).GetComponent<MeshRenderer>().enabled, Is.False);
            Assert.That(arena.FighterAt(3).Model, Is.Null);
            Frame();
            Assert.That(Model(3), Is.Not.Null, "then who is in sight");
            Assert.That(fighters.PlaceOf(3).gameObject.activeSelf, Is.True, "drawn in the frame his model is made in");
            Assert.That(Model(2), Is.Null);
            Frame();
            Assert.That(Model(2), Is.Not.Null);
            Assert.That(Model(1), Is.Null);
            Frame();
            Assert.That(Model(1), Is.Not.Null, "the one nobody sees last");
            Assert.That(made.Count, Is.EqualTo(4));
        }

        [Test]
        public void ACharacterThatCannotBeMadeKeepsItsCapsule()
        {
            int asked = 0;
            OnlineFighters.NewModel = (parent, bundle) =>
            {
                asked++;
                return null;                            // (character.glb missing)
            };
            DuoFighting();
            others.Add(O(1, 2, 0));
            Frame();
            Frame();
            Assert.That(asked, Is.EqualTo(4), "asked once for each");
            Assert.That(session.OtherOf(1).GetComponent<MeshRenderer>().enabled, Is.True, "the capsule is the body");
            Assert.That(session.Me.GetComponent<MeshRenderer>().enabled, Is.True);
        }

        // everything a frame may not make in a fight
        static int[] Things() => new[]
        {
            Resources.FindObjectsOfTypeAll<Transform>().Length, Resources.FindObjectsOfTypeAll<Mesh>().Length,
            Resources.FindObjectsOfTypeAll<Material>().Length, Resources.FindObjectsOfTypeAll<Texture>().Length,
            Resources.FindObjectsOfTypeAll<Renderer>().Length,
        };

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator TheFrameAnEnemyAppearsInMakesNothingWithTheGamesOwnModel()
        {
            OnlineFighters.ResetSeams();                // (the game's CharacterModel)
            Welcome(MatchMode.Duo);
            DuoRoster();
            Round(MatchPhase.Prep, 1, 0, 600, gun: 2);
            var clock = new System.Diagnostics.Stopwatch();
            double worst = 0;
            for (int i = 0; i < 40; i++)
            {
                clock.Restart();
                fighters.Step(0.016f);
                yield return null;
                worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
            }
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Frame();
            yield return null;
            Frame();
            yield return null;
            // (the capsules of the two, MatchSession's: made by the room's first word of them)
            others.Add(O(2, -4, 5, weapon: 2));
            for (int i = 0; i < SnapsAFrame; i++)
                Snap();
            session.Draw();
            arena.Step(0.016f);
            int[] before = Things();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            clock.Restart();
            fighters.Step(0.016f);
            double step = clock.Elapsed.TotalMilliseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            yield return null;
            double frame = clock.Elapsed.TotalMilliseconds;
            int[] after = Things();
            TestContext.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "the frame he appears in: {0:0.0} ms in Step, {1:0.0} ms with the models' own frame, {2} bytes; the PREP's longest frame {3:0.0} ms",
                step, frame, bytes, worst));
            var foe = fighters.ModelOf(2) as CharacterModel;
            Assert.That(foe, Is.Not.Null);
            Assert.That(foe.gameObject.activeInHierarchy, Is.True, "in sight");
            Assert.That(foe.Animating, Is.True);
            Assert.That(foe.WeaponId, Is.EqualTo(OnlineGuns.Of(2).Model));
            Assert.That(after, Is.EqualTo(before), "no object, mesh, material, picture or renderer is made for him");
            Assert.That(fighters.GetComponentInChildren<FighterFootShade>()?.Followed, Is.GreaterThan(1), "a shade under everybody's feet");
        }

        // every model of a match is made now, whoever is seen: with the match they go, all they were made of too
        [UnityEngine.TestTools.UnityTest]
        public IEnumerator OneMatchAfterAnotherLeavesNoMoreOfItsModelsThanOne()
        {
            int[] first = null;
            for (int match = 0; match < 3; match++)
            {
                OnlineFighters.ResetSeams();            // (the game's CharacterModel)
                Welcome(MatchMode.Duo);
                DuoRoster();
                Round(MatchPhase.Prep, 1, 0, 600, gun: 2);
                for (int i = 0; i < 30; i++)
                {
                    fighters.Step(0.016f);
                    yield return null;
                }
                tick = 600;
                Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600, gun: 2);
                others.Add(O(2, -4, 5, weapon: 2));     // (only one of the three is ever seen)
                Frame();
                yield return null;
                Assert.That(fighters.ModelOf(3), Is.Not.Null);
                NothingLeft();
                yield return null;                      // (what is destroyed at a frame's end)
                yield return null;
                int[] left = Things();
                TestContext.WriteLine("after match " + (match + 1) + ": " + string.Join(" ", left));
                PuppetsOverASessionThatHearsTheTest();
                first ??= left;
                Assert.That(left, Is.EqualTo(first), "objects, meshes, materials, pictures, renderers after match " + (match + 1));
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator TheFrameHeAppearsInInTheNextRoundMakesNothingWithTheGamesOwnModelEither()
        {
            OnlineFighters.ResetSeams();                // (the game's CharacterModel)
            Welcome(MatchMode.Duo);
            DuoRoster();
            Round(MatchPhase.Prep, 1, 0, 600, gun: 2);
            for (int i = 0; i < 40; i++)
            {
                fighters.Step(0.016f);
                yield return null;
            }
            tick = 600;
            Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600, gun: 2);
            others.Add(O(2, -4, 5, weapon: 2));
            Frame();
            yield return null;
            others[0] = O(2, -4, 5, OtherFlags.Seen | OtherFlags.Dead, hp: 0, weapon: 2);     // (he falls, and is out of sight)
            for (int i = 0; i < 5; i++)
            {
                Frame();
                yield return null;
            }
            others.Clear();
            Frame();
            yield return null;
            Round(MatchPhase.Prep, 2, 7200, 7800, gun: 2);
            for (int i = 0; i < 40; i++)
            {
                fighters.Step(0.016f);
                yield return null;
            }
            others.Add(O(2, -4, 5, weapon: 2));
            for (int i = 0; i < SnapsAFrame; i++)
                Snap();
            session.Draw();
            arena.Step(0.016f);
            var had = new HashSet<int>();
            foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
                had.Add(t.GetInstanceID());
            var clock = System.Diagnostics.Stopwatch.StartNew();
            fighters.Step(0.016f);
            double step = clock.Elapsed.TotalMilliseconds;
            string news = "";
            foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
                if (!had.Contains(t.GetInstanceID()))
                    news += t.name + " ";
            TestContext.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "the frame he appears in, the next round: {0:0.0} ms in Step", step));
            yield return null;
            var foe = fighters.ModelOf(2) as CharacterModel;
            Assert.That(foe, Is.Not.Null);
            Assert.That(foe.gameObject.activeInHierarchy, Is.True, "in sight");
            Assert.That(foe.Animating, Is.True, "on his feet again");
            Assert.That(foe.WeaponId, Is.EqualTo(OnlineGuns.Of(2).Model));
            Assert.That(news, Is.Empty, "no object is made in that frame");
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
            Assert.That(mate.LastSwapSeconds, Is.EqualTo(0.3f).Within(1e-6f), "over the sidearm's equip time");
            Assert.That(Count(audio.Calls, Draw), Is.EqualTo(1), "weapon_draw, another's: -10 dB");

            mate.Calls.Clear();
            others[0] = O(1, 2, 0, weapon: 0);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlaySwap weapon_ar"), "back to the gun: a switch, not a new loadout");
            Assert.That(mate.LastSwapSeconds, Is.EqualTo(0.45f).Within(1e-6f));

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
            Assert.That(mate.LastReloadOver, Is.EqualTo(1f), "all of it: the room told of an empty magazine");
            others[0] = O(1, 2, 0);
            Frame();
            others[0] = O(1, 2, 0, Up | OtherFlags.Reloading | OtherFlags.RoundsLeft);
            Frame();
            Assert.That(Count(mate.Calls, "PlayReload"), Is.EqualTo(2));
            Assert.That(mate.LastReloadOver, Is.EqualTo(0.76f).Within(1e-4f), "rounds left: over once the new magazine is in");
            // (the player's own: his magazine says it)
            me.GunMag = 0;
            me.Reload = 1600;
            Frame();
            Assert.That(Model(0).LastReloadOver, Is.EqualTo(1f));
            me.Reload = 0;
            Frame();
            me.GunMag = 12;
            me.Reload = 1216;
            Frame();
            Assert.That(Count(Model(0).Calls, "PlayReload"), Is.EqualTo(2));
            Assert.That(Model(0).LastReloadOver, Is.EqualTo(0.76f).Within(1e-4f));
            me.Reload = 0;
            others[0] = O(1, 2, 0, Up | OtherFlags.Throwing);
            Frame();
            Assert.That(mate.Calls, Has.Member("PlayThrow"), "throw_grenade: play_throw");
        }

        /// <summary>The room ends a reload with the knock-down: nobody's hands go on loading while he crawls.</summary>
        [Test]
        public void AKnockDownEndsTheReloadThatIsDrawn()
        {
            DuoFighting();
            others.Add(O(1, 2, 0));
            Frame();
            FakeModel mate = Model(1), own = Model(0);
            others[0] = O(1, 2, 0, Up | OtherFlags.Reloading);
            me.Reload = 1200;
            Frame();
            Assert.That(mate.Calls, Has.Member("PlayReload"));
            Assert.That(own.Calls, Has.Member("PlayReload"));
            others[0] = O(1, 2, 0);
            me.Reload = 0;
            Frame();
            Assert.That(mate.Calls, Has.No.Member("StopReload"), "loaded: the motion ends by itself");
            Assert.That(own.Calls, Has.No.Member("StopReload"));
            others[0] = O(1, 2, 0, Up | OtherFlags.Reloading);
            me.Reload = 1200;
            Frame();
            others[0] = O(1, 2, 0, Up | OtherFlags.Knocked, hp: 100);
            me.Reload = 0;
            me.Flags = MeFlags.Alive | MeFlags.OnFloor | MeFlags.Knocked;
            Frame();
            Frame();
            Assert.That(Count(mate.Calls, "StopReload"), Is.EqualTo(1), "a team-mate");
            Assert.That(Count(own.Calls, "StopReload"), Is.EqualTo(1), "the player");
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

        // `n` frames of 0.05 s in which MATE (slot 1; his aim along -Z) goes on by `dx`, `dz` m a frame from where he is
        void Go(int n, double dx, double dz, ushort flags = Up, double yaw = 0, double pitch = 0)
        {
            for (int k = 0; k < n; k++)
            {
                goX += dx;
                goZ += dz;
                others[0] = O(1, goX, goZ, flags, yaw: yaw, pitch: pitch);
                Frame(0.05f);
            }
        }

        double goX, goZ;

        // how far MATE's drawn body is turned off his aim (degrees, + = to his left)
        float OffAim(int slot = 1)
        {
            Assert.That(View.Others.TryGet((byte)slot, out MatchShownFighter shown), Is.True);
            return Mathf.DeltaAngle(fighters.PlaceOf(slot).eulerAngles.y, GodotSpace.YawToUnityDeg((float)shown.Yaw));
        }

        // The room sends no turn of the body, so another who backed off or ran to the side was drawn gliding backward with his face
        // and his gun along his aim, while on his own phone he turned round and ran.
        [TestCase(0.0, 0.2, 180.0)]
        [TestCase(-0.2, 0.0, 90.0)]
        [TestCase(0.2, 0.0, -90.0)]
        [TestCase(0.14, 0.14, -135.0)]
        [TestCase(0.0, -0.2, 0.0)]
        public void AnotherTurnsIntoTheWayHeRuns(double dx, double dz, double off)
        {
            DuoFighting();
            goX = goZ = 0;
            others.Add(O(1, 0, 0));
            Frame();
            Go(8, dx, dz, pitch: 0.4);
            FakeModel mate = Model(1);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(OffAim(), (float)off)), Is.LessThan(3f), "0.4 s later he faces the way he runs");
            // (the room tells places in whole 64ths of a metre: 4 m/s are 12 or 13 of them in a twentieth of a second)
            Assert.That(mate.LastMove.y, Is.EqualTo((float)(Math.Sqrt(dx * dx + dz * dz) / 0.05)).Within(0.32f), "he runs ahead");
            Assert.That(mate.LastMove.x, Is.EqualTo(0f).Within(0.25f), "not to the side");
            Assert.That(Vector3.Angle(mate.LastAimDir, fighters.PlaceOf(1).forward), Is.LessThan(off == 0.0 ? 24f : 3f),
                "his gun goes round with him, his chest no longer up or down after the aim");
            Assert.That(arena.FighterAt(1).AimYawGodot, Is.EqualTo(0f).Within(1e-3f), "his aim is where it was");
        }

        [Test]
        public void AnotherWhoAimsOrHasJustShotFacesHisAimWhileHeBacksOff()
        {
            DuoFighting();
            goX = goZ = 0;
            others.Add(O(1, 0, 0));
            Frame();
            Go(8, 0, 0.2, Up | OtherFlags.Ads);
            Assert.That(OffAim(), Is.EqualTo(0f).Within(0.5f), "in the sight he backs off");
            Assert.That(Model(1).LastMove.y, Is.EqualTo(-4f).Within(0.32f), "backward");
            Go(18, 0, 0.2);
            Assert.That(Mathf.Abs(OffAim()), Is.GreaterThan(170f), "out of the sight for half a second he turns round and runs");
            arena.TellShot(new MatchShot { Shooter = 1, Weapon = 0, X = 0, Y = 1, Z = -9, What = ShotWhat.Nothing });
            Go(4, 0, 0.2);
            Assert.That(OffAim(), Is.EqualTo(0f).Within(4f), "a shot turns him to his aim, a half turn in two tenths of a second");
            Go(4, 0, 0.2);
            Assert.That(OffAim(), Is.EqualTo(0f).Within(0.5f), "where he stays for a moment");
            Go(12, 0, 0.2);
            Assert.That(Mathf.Abs(OffAim()), Is.GreaterThan(170f), "then he runs on");
            Go(6, 0, 0.2, Up | OtherFlags.Throwing);
            Assert.That(OffAim(), Is.EqualTo(0f).Within(0.5f), "a throw goes along the aim");
        }

        [Test]
        public void AnotherWhoStandsKeepsHisFacingButNeverFarOffHisAim()
        {
            DuoFighting();
            goX = goZ = 0;
            others.Add(O(1, 0, 0));
            Frame();
            Go(3, 0, 0, yaw: 0.5);
            Assert.That(OffAim(), Is.EqualTo(-0.5f * Mathf.Rad2Deg).Within(0.5f), "he looks round: his feet stay");
            Assert.That(Model(1).LastMove, Is.EqualTo(Vector2.zero));
            Go(8, 0, 0, yaw: 1.6);
            Assert.That(OffAim(), Is.EqualTo(-60f).Within(1f), "farther than that he comes along");
            Go(8, 0, 0.2);
            Go(12, 0, 0);
            Assert.That(Mathf.Abs(OffAim()), Is.EqualTo(60f).Within(1f), "stopped after a run away from his aim he turns back toward it");
        }

        [Test]
        public void OutHeFallsTheWayHeRanAndTheNextRoundHasHimOnHisAim()
        {
            DuoFighting();
            goX = goZ = 0;
            others.Add(O(1, 0, 0));
            Frame();
            Go(8, 0, 0.2);
            Quaternion ran = fighters.PlaceOf(1).rotation;
            others[0] = O(1, goX, goZ, OtherFlags.Dead | OtherFlags.OnFloor | OtherFlags.Seen, hp: 0);
            Frame();
            Assert.That(Model(1).Calls, Has.Member("PlayDeath"));
            Assert.That(Quaternion.Angle(fighters.PlaceOf(1).rotation, ran), Is.LessThan(0.5f), "he does not spin round as he falls");
            Round(MatchPhase.Prep, 2, (uint)tick, (uint)tick + 600);
            others[0] = O(1, 0, 0, Up | OtherFlags.MovedByRoom);
            Frame();
            Assert.That(OffAim(), Is.EqualTo(0f).Within(0.5f));
        }

        [Test]
        public void WhoComesIntoSightRunningAwayIsDrawnRunningAtOnce()
        {
            DuoFighting();
            goX = goZ = 0;
            others.Add(O(1, 0, 0));
            Frame();
            Go(1, 0, 0.2);
            Go(1, 0, 0.2);
            Assert.That(Mathf.Abs(OffAim()), Is.GreaterThan(170f), "no swing round in front of whoever sees him");
        }

        // A shot is told before the picture has the man on his aim: it leaves from there all the same.
        [Test]
        public void AShotOfOneWhoStillTurnsLeavesFromHisAim()
        {
            DuoFighting();
            goX = goZ = 0;
            others.Add(O(1, 0, 0));
            Frame();
            OnlineFighterView mate = arena.FighterAt(1);
            Assert.That(mate.MuzzlePosition, Is.EqualTo(FakeModel.Muzzle), "on his aim: the model's muzzle");
            Go(8, 0, 0.2);
            Vector3 off = mate.MuzzlePosition - GodotSpace.ToUnity(new GVec3((float)goX, 0f, (float)goZ));
            Assert.That(off.z, Is.GreaterThan(0.2f), "ahead of him along the aim (-Z is Unity's +Z), not behind his back");
            Assert.That(off.y, Is.EqualTo(OnlineFighterView.MUZZLE_Y).Within(0.05f));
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

            // both run standing at 4.5 m/s (0.45 m a 0.1 s frame): 0.111 of a run's pace (4.05 m/s) a frame. The small map has them
            // past 0.3 of it, as in the first game; the foot of the drawn legs lands, and is heard, past 0.37
            for (int k = 1; k <= 4; k++)
            {
                others[0] = O(1, 10, -0.45 * k);
                others[1] = O(2, 0, -0.45 * k);
                Frame(0.1f);
                if (k < 3)
                    Assert.That(hud.Calls, Has.No.Member("Footstep FOE1"), "not yet");
                if (k == 3)
                {
                    Assert.That(hud.Calls, Has.Member("Reveal FOE1|1"), "on_footstep: the enemy shows for a second");
                    Assert.That(hud.Calls, Has.Member("Footstep FOE1"), "its footprints on the minimap");
                }
                if (k < 4)
                    Assert.That(StepsHeard(), Is.Empty, "not yet");
            }
            Assert.That(StepsHeard(), Is.EqualTo(new[] { "1", "1" }), "a run's step for each, loud (1 dB)");
            Assert.That(hud.Calls, Has.No.Member("Reveal MATE|1"), "never a teammate");
            Assert.That(hud.Calls, Has.No.Member("Footstep MATE"));

            // (under 1.4 m/s both counts start again)
            double z = Run(1, -1.8, 0.125);

            // crouched, a run of 5 m/s: a quiet step (-11 dB) every 0.5 s of the pace, nobody shown
            audio.Calls.Clear();
            hud.Calls.Clear();
            z = Run(4, z, 0.5, Up | (ushort)MatchStance.Crouch);
            Assert.That(StepsHeard(), Is.Empty, "0.49 of the pace");
            z = Run(1, z, 0.5, Up | (ushort)MatchStance.Crouch);
            Assert.That(StepsHeard(), Is.EqualTo(new[] { "-11" }));
            Assert.That(hud.Calls, Has.No.Member("Footstep FOE1"), "a quiet step shows nobody");

            // a walk standing at 1.875 m/s (under WALK_SPEED + 0.3): quiet, and as slow as his legs, which go no slower than at
            // 2.43 m/s: 0.06 of the pace a frame
            z = Run(1, z, 0.125);
            audio.Calls.Clear();
            hud.Calls.Clear();
            z = Run(6, z, 0.1875);
            Assert.That(StepsHeard(), Is.Empty);
            z = Run(9, z, 0.1875);
            Assert.That(StepsHeard(), Is.EqualTo(new[] { "-11", "-11" }), "frames 7 and 13");
            Assert.That(hud.Calls, Has.No.Member("Footstep FOE1"));

            // under 1.4 m/s the pace starts again; in the air it is kept
            z = Run(1, z, 0.125);
            audio.Calls.Clear();
            z = Run(3, z, 0.45);
            z = Run(1, z, 0.125);
            z = Run(3, z, 0.45);
            Assert.That(StepsHeard(), Is.Empty, "the slow frame started the pace again");
            z = Run(1, z, 0.45, OtherFlags.Seen);
            Assert.That(StepsHeard(), Is.Empty, "no step in the air");
            z = Run(1, z, 0.45);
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

        /// His steps are heard as often as his feet land, at a run and at a sprint; the small map has him as often as before.
        [Test]
        public void AnothersStepsAreHeardAsHisFeetLand()
        {
            OnlineFighters.NewModel = null;
            var hud = new OnlineArenaViewTests.ArenaHud();
            arena.BindHud(hud);
            DuoFighting();
            others.Add(O(1, 10, -1.5));
            others.Add(O(2, 0, 0));
            Frame(0.1f);
            foreach ((string how, double perFrame, ushort flags, int least, int most) in new[]
            {
                ("a run", FighterMotion.RUN_SPEED * 0.1, Up, 8, 8), ("a sprint", FighterMotion.SPRINT_SPEED * 0.1, (ushort)(Up | OtherFlags.Sprinting), 9, 10),
            })
            {
                Run(1, 0, 6);                                        // (a jump: both counts start again)
                audio.Calls.Clear();
                hud.Calls.Clear();
                Run(30, -6, perFrame, flags);
                Assert.That(StepsHeard().Count, Is.InRange(least, most), how + ": heard in 3 s");
                Assert.That(StepsHeard(), Is.All.EqualTo("1"), how + ": loud");
                Assert.That(hud.Calls.FindAll(c => c == "Footstep FOE1").Count, Is.InRange(8, 10), how + ": footprints on the small map in 3 s");
            }
        }

        /// In the flood each of those steps, and each of the player's own, splashes too, in the same picture and as quiet: after a crouch,
        /// a jump, a run over a box and a move of the room's as well, so that nobody sounds like two.
        [Test]
        public void InTheFloodEveryStepSplashesInItsOwnPicture()
        {
            DuoFighting();
            others.Add(O(1, 10, 0));
            others.Add(O(2, 0, 0));
            for (int i = 0; i < 8; i++)
                Frame(0.1f);                                         // (a model a frame)
            ZoneWall flood = ZoneWall.Build(arena.transform, null, arena);
            try
            {
                flood.Visible = true;
                flood.Place(new Vector3(500f, 0f, 0f), 1f);          // (everybody stands outside)
                double z = 0;
                int Go(int pictures, double perFrame, ushort flags = Up, double y = 0, double x = 0, bool wet = true)
                {
                    int splashes = 0;
                    for (int k = 0; k < pictures; k++)
                    {
                        z -= perFrame;
                        others[1] = O(2, x, z, flags, y: y);
                        audio.Calls.Clear();
                        Frame(0.07f);
                        flood.Frame(0.07f);
                        var want = new List<string>();
                        foreach (string db in StepsHeard())
                            want.Add((double.Parse(db, System.Globalization.CultureInfo.InvariantCulture) + WaterSounds.STEP_DB).ToString(
                                System.Globalization.CultureInfo.InvariantCulture));
                        var got = new List<string>();
                        foreach (string c in audio.Calls)
                            if (c.StartsWith("PlayAt " + WaterSounds.DIR, StringComparison.Ordinal))
                                got.Add(c.Substring(c.LastIndexOf(' ') + 1));
                        if (!wet)
                            want.RemoveAll(db => db == "-4" || db == "-16");      // (his; the player's own is -17)
                        Assert.That(got, Is.EquivalentTo(want), "picture " + k + " at " + z);
                        splashes += got.Count;
                    }
                    return splashes;
                }
                const ushort AIR = OtherFlags.Seen;
                Go(1, 0);                                            // (in the game the flood is there before anybody runs)
                Assert.That(Go(25, 0.35), Is.GreaterThan(4), "a run");
                Assert.That(Go(32, 0.2, Up | (ushort)MatchStance.Crouch), Is.GreaterThan(1), "crouched");
                Go(1, 0.35, AIR, 0.06);                              // a jump: off the floor, and still as low as the water
                Go(4, 0.35, AIR, 0.8);
                Go(1, 0.35, AIR, 0.06);
                Assert.That(Go(9, 0.35), Is.GreaterThan(1), "and on");
                Assert.That(Go(10, 0.35, Up, 2.6, wet: false), Is.Zero, "on a box");
                Assert.That(Go(9, 0.35), Is.GreaterThan(1), "down again");
                Go(1, 6);
                Go(2, 0.35, Up | OtherFlags.MovedByRoom);
                Assert.That(Go(32, 0.12), Is.GreaterThan(1), "a walk");
                me.Vz = -4.6f;
                Assert.That(Go(20, 0.35), Is.GreaterThan(7), "both of them");
                me.Vz = 0f;
                flood.Place(new Vector3(500f, 0f, 0f), 497f);        // the hall's middle is wet, x 60 is 50 m inside
                Assert.That(flood.AnyWater, Is.True);
                Assert.That(Go(12, 0.35, Up, -0.01, 60, wet: false), Is.Zero, "on dry ground, his feet a hair under the floor");
            }
            finally
            {
                flood.Dispose();
            }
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

        // fighter.gd perform_shot's model.on_fire and _melee's on_punch, which the own model online never got: with the shot as it is
        // shown, from its muzzle where this frame has the fighter (the model itself is moved after the arena's frame).
        [Test]
        public void TheOwnShotKicksTheOwnModelAndLeavesItsMuzzleWhereItIsNow()
        {
            DuoFighting();
            Frame();
            FakeModel own = Model(0);
            own.Calls.Clear();
            arena.TellPredicted(new MatchOwnShot { Seq = 5, Id = 1, Weapon = 0 });
            Assert.That(own.Calls, Is.Empty, "with the frame");
            me.X = 0.25f;                               // (and he runs)
            Frame();
            Assert.That(Count(own.Calls, "OnFire"), Is.EqualTo(1), "perform_shot: on_fire");
            Assert.That(own.Calls, Has.No.Member("OnPunch"));
            Transform flash = null;
            foreach (EffectsRunner r in UnityEngine.Object.FindObjectsByType<EffectsRunner>(FindObjectsSortMode.None))
                foreach (Transform t in r.transform)
                    if (t.name == "MuzzleFlash")
                        flash = t;
            Assert.That(flash, Is.Not.Null);
            Vector3 at = FakeModel.Muzzle + new Vector3(0.25f, 0f, 0f) + arena.FighterAt(0).AimForward * 0.08f;
            Assert.That(Vector3.Distance(flash.position, at), Is.LessThan(0.001f), "at " + flash.position.ToString("F3"));
            Assert.That(arena.FighterAt(0).MuzzleNow, Is.EqualTo(FakeModel.Muzzle), "the model moved on: its own again");
            Frame();
            Assert.That(Count(own.Calls, "OnFire"), Is.EqualTo(1), "once");

            own.Calls.Clear();
            arena.TellPredicted(new MatchOwnShot { Seq = 60, Id = 2, Weapon = OnlineGuns.FistsIndex });
            Frame();
            Assert.That(own.Calls, Has.Member("OnPunch").And.No.Member("OnFire"), "_melee: on_punch");

            // one that was not shown ahead: with the room's word
            own.Calls.Clear();
            arena.TellShot(new MatchShot { Tick = 400, Shooter = 0, Weapon = 0, X = 0, Y = 1, Z = -9, What = ShotWhat.Nothing, Mine = true });
            Assert.That(own.Calls, Is.EqualTo(new[] { "OnFire" }));
        }

        [Test]
        public void AnEmptyOutfitIsABotsOutfitDrawnOnceForTheSlot()
        {
            DuoFighting(mate: "");
            others.Add(O(1, 2, 0));
            Frame();
            string drawn = Model(1).Made;
            Assert.That(Array.IndexOf(CharacterModel.BundleIds, drawn), Is.GreaterThanOrEqualTo(0),
                "team_arena.gd: BundleBody.pick_bot_bundle's outfit");
            Assert.That(drawn, Is.Not.EqualTo("default"), "one that nobody of the match wears: the three others are in the first look");
            Frame();
            Frame();
            Assert.That(Model(1).Calls, Has.No.Member("ApplyBundle " + drawn).And.No.Member("ApplyBundle default"), "drawn once for the slot");
        }

        [Test]
        public void TheGamesSeamsAreTheCharacterModels()
        {
            OnlineFighters.ResetSeams();
            Assert.That(OnlineFighters.NewModel, Is.Not.Null, "CharacterModel.Create");
            Assert.That(OnlineFighters.Gait, Is.Not.Null, "its Locomotion's Sprint and Aiming");
            Assert.That(OnlineFighters.Visible, Is.Not.Null, "its SetVisible");
        }

        // ------------------------------------------------------------------ the player's own fighter

        static Quaternion Yawed(double godotYaw) => Quaternion.Euler(0f, GodotSpace.YawToUnityDeg((float)godotYaw), 0f);

        [Test]
        public void ThePlayersOwnFighterIsAModelWhereYourStateIsNeverOutlinedItsCapsuleNotDrawn()
        {
            DuoFighting();
            me.X = 3f;
            me.Z = -2f;
            Frame();
            FakeModel own = Model(0);
            Assert.That(own, Is.Not.Null, "the player's own fighter is a model too");
            Assert.That(own.Made, Is.EqualTo("default"), "the ROSTER's outfit (the player's, from its ticket)");
            MatchOwnFighter shown = session.Client.Own;
            Transform place = fighters.PlaceOf(0);
            Assert.That(place.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Distance(place.position, GodotSpace.ToUnity(new GVec3((float)shown.X, (float)shown.Y, (float)shown.Z))),
                Is.LessThan(1e-4f), "where the screen shows YOUR STATE");
            Assert.That(shown.X, Is.EqualTo(3.0).Within(1e-6));
            Assert.That(own.Calls, Has.Member("SetOutline 0"));
            Assert.That(own.Calls, Has.No.Member("SetOutline 1"), "never outlined");
            Assert.That(session.Me.GetComponent<MeshRenderer>().enabled, Is.False, "its capsule not drawn under it");
            Assert.That(arena.FighterAt(0).Model, Is.SameAs(own), "its muzzle the model's");
            Assert.That(own.Calls, Has.Member("EquipWeapon weapon_ar"), "YOUR STATE's gun in the hands at once");
            Assert.That(own.Calls, Has.Member("Gait 00"), "YOUR STATE's sprint and ADS before update_locomotion");
            Assert.That(own.Calls, Has.Member("UpdateLocomotion"));
            Assert.That(own.Calls, Has.Member("SetAim"));

            me.Flags = MeFlags.Alive | MeFlags.OnFloor | MeFlags.Sprinting;
            me.Vz = -5.5f;
            Frame();
            Assert.That(own.Calls, Has.Member("Gait 10"), "sprinting");
            Assert.That(own.LastMove.y, Is.EqualTo(5.5f).Within(1e-3f), "YOUR STATE's velocity in the body's frame: ahead");
        }

        [Test]
        public void ThePlayersOwnBodyHoldsTurnsToTheRunAndFacesTheAimWhileItFires()
        {
            DuoFighting();
            session.Wish.Yaw = 1.0;
            Frame();
            Transform place = fighters.PlaceOf(0);
            Assert.That(fighters.OwnFacing, Is.EqualTo("hold"), "standing still");
            Assert.That(Quaternion.Angle(place.rotation, Yawed(1.0)), Is.LessThan(0.01f));

            // the look goes round: the body holds its facing (body_turn takes the turn), its head toward the look
            session.Wish.Yaw = 1.5;
            Frame();
            Assert.That(fighters.OwnBodyTurn, Is.EqualTo(-0.5).Within(1e-9));
            Assert.That(Quaternion.Angle(place.rotation, Yawed(1.0)), Is.LessThan(0.01f), "the body where it faced");
            Assert.That(fighters.OwnTwist, Is.GreaterThan(0.0), "aim_mod.twist toward the camera's look");

            // the stick to the right: the body turns to where it runs (run_turn: -PI/2), quickly but not at once
            session.Wish.MoveX = 1;
            session.Wish.MoveY = 0;
            Frame();
            Assert.That(fighters.OwnFacing, Is.EqualTo("run"));
            Assert.That(fighters.OwnBodyTurn, Is.LessThan(-0.5).And.GreaterThan(-Math.PI / 2), "on its way");
            for (int i = 0; i < 30; i++)
                Frame();
            Assert.That(fighters.OwnBodyTurn, Is.EqualTo(-Math.PI / 2).Within(1e-9), "facing where it runs");
            Assert.That(Quaternion.Angle(place.rotation, Yawed(1.5 - Math.PI / 2)), Is.LessThan(0.01f));

            // FIRE held: the body faces the aim; let go while it runs, it keeps facing it FACE_RUN_DELAY s, then runs
            arena.Controls.SetFiring(true);
            Assert.That(arena.Controls.ActsAlongAim, Is.True);
            for (int i = 0; i < 30; i++)
                Frame();
            Assert.That(fighters.OwnFacing, Is.EqualTo("aim"));
            Assert.That(fighters.OwnBodyTurn, Is.EqualTo(0.0).Within(1e-9), "facing the crosshair");
            arena.Controls.SetFiring(false);
            Frame(0.2f);
            Assert.That(fighters.OwnFacing, Is.EqualTo("aim"), "let go: still along the aim");
            Frame(0.3f);
            Assert.That(fighters.OwnFacing, Is.EqualTo("aim"), "0.2 s after: still along the aim");
            Frame();
            Assert.That(fighters.OwnFacing, Is.EqualTo("run"), "0.5 s after, past FACE_RUN_DELAY: where it runs again");
        }

        /// <summary>The first bullet leaves about 8 pictures (at 60 a second) after the finger.</summary>
        [TestCase(-1f, 0f)]
        [TestCase(1f, 0f)]
        [TestCase(0.7f, -0.7f)]
        [TestCase(0f, -1f)]
        public void AShotHasTheRunningPlayersBodyOnTheAimInTimeForItsFirstBullet(float x, float y)
        {
            DuoFighting();
            session.Wish.Yaw = 0.4;
            session.Wish.MoveX = x;
            session.Wish.MoveY = y;
            for (int i = 0; i < 60; i++)
                Frame(1f / 60f);
            Assert.That(fighters.OwnFacing, Is.EqualTo("run"));
            Assert.That(Math.Abs(fighters.OwnBodyTurn), Is.GreaterThan(1.5), "he runs another way than he looks");
            double before = fighters.OwnBodyTurn;
            arena.Controls.SetFiring(true);
            Frame(1f / 60f);
            Assert.That(Math.Abs(GMath.Wrapf(fighters.OwnBodyTurn - before, -Math.PI, Math.PI)), Is.LessThan(0.35), "he comes round to it: no jump");
            for (int i = 1; i < 8; i++)
                Frame(1f / 60f);
            Assert.That(Math.Abs(fighters.OwnBodyTurn), Is.LessThan(0.5), "on the aim, or nearly, when the bullet leaves");
            Frame(1f / 60f);
            Frame(1f / 60f);
            Assert.That(fighters.OwnBodyTurn, Is.EqualTo(0.0).Within(1e-9));
        }

        [Test]
        public void ThePlayersOwnLyingBodyTurnsOverAtItsRateAndItsGunFollowsTheAimInTheCone()
        {
            DuoFighting();
            session.Wish.Yaw = 1.0;
            me.Stance = (byte)MatchStance.Prone;
            Frame();
            Transform place = fighters.PlaceOf(0);
            FakeModel own = Model(0);
            Assert.That(Quaternion.Angle(place.rotation, Yawed(1.0)), Is.LessThan(0.01f), "it lies down along its aim");

            // a quarter turn of the look: the body turns over at 3.5 rad/s, not with the look
            session.Wish.Yaw = 2.5;
            Frame(0.1f);
            Assert.That(fighters.OwnBodyTurn, Is.EqualTo(-1.15).Within(1e-6), "PRONE_TURN_RATE x 0.1 s of the 1.5 rad");
            Assert.That(Quaternion.Angle(place.rotation, Yawed(1.35)), Is.LessThan(0.01f));
            // the chest and the gun turn off the body as far as PRONE_FIRE_CONE: 0.6 rad of the 1.15
            float gunYaw = Mathf.Atan2(-own.LastAimDir.x, -GodotSpace.ToGodot(own.LastAimDir).z);
            Assert.That(gunYaw, Is.EqualTo(1.95f).Within(1e-3f), "_set_model_aim: the body's way and prone_twist");
            Frame(0.2f);                                // 0.45 rad left: within the cone
            gunYaw = Mathf.Atan2(-own.LastAimDir.x, -GodotSpace.ToGodot(own.LastAimDir).z);
            Assert.That(gunYaw, Is.EqualTo(2.5f).Within(1e-3f), "along the aim: a lying body shoots now");
            for (int i = 0; i < 10; i++)
                Frame();
            Assert.That(fighters.OwnBodyTurn, Is.EqualTo(0.0).Within(1e-9), "turned over");

            Assert.That(OnlineFighters.LieYaw(0.2, 3.0, true, 0.9, 0.1), Is.EqualTo(0.9),
                "predicted: the way the prediction has it (MatchPrediction.BodyYaw, the room's own)");
            Assert.That(OnlineFighters.LieYaw(3.0, -3.0, false, 0.0, 0.01), Is.EqualTo(3.035).Within(1e-9), "the short way round");
        }

        [Test]
        public void ThePlayersOwnLyingBodyLiesAlongARampAndUprightAgain()
        {
            DuoFighting();
            me.Stance = (byte)MatchStance.Prone;
            Frame();
            Transform place = fighters.PlaceOf(0);
            Assert.That(fighters.OwnLean, Is.EqualTo(Vector2.zero), "level on a level floor");
            // a floor rising ahead of it (Godot -Z) by 20 degrees
            float rise = 20f * Mathf.Deg2Rad;
            me.Fnx = 0;
            me.Fny = MatchQuant.N16(Mathf.Cos(rise));
            me.Fnz = MatchQuant.N16(Mathf.Sin(rise));
            Frame();
            Assert.That(fighters.OwnLean.x, Is.GreaterThan(0f).And.LessThan(rise * 0.5f), "eased in");
            for (int i = 0; i < 60; i++)
                Frame();
            Assert.That(fighters.OwnLean.x, Is.EqualTo(rise).Within(2e-3f), "_tilt_for: the body on the slope");
            Vector3 ahead = place.rotation * Vector3.forward;
            Assert.That(ahead.y, Is.EqualTo(Mathf.Sin(rise)).Within(3e-3f), "its head up the ramp");
            QuietFrame.AllocatesNothing(() => fighters.Step(0.016f), "a frame of a body on a slope");
            me.Stance = (byte)MatchStance.Stand;
            for (int i = 0; i < 60; i++)
                Frame();
            Assert.That(Quaternion.Angle(place.rotation, Yawed(0.0)), Is.LessThan(0.01f), "on its feet: upright");
        }

        // ------------------------------------------------------------------ another's body on a slope

        const ushort Lying = Up | (ushort)MatchStance.Prone;

        // a ramp of the map as steep as CARGO's (28.6 degrees), rising along Unity's +z (Godot's yaw 0 faces up it), through
        // `at`; gives its normal
        Vector3 Ramp(Vector3 at)
        {
            var box = new GameObject("ramp (test)", typeof(BoxCollider)) { layer = Layers.World };
            box.transform.SetParent(session.transform, false);
            box.transform.rotation = Quaternion.Euler(-28.6f, 0f, 0f);
            box.transform.position = at - box.transform.up * 0.1f;
            box.GetComponent<BoxCollider>().size = new Vector3(2.4f, 0.2f, 6f);
            Physics.SyncTransforms();
            return box.transform.up;
        }

        [Test]
        public void AnothersLyingBodyLiesAlongTheRampUnderIt([Values(0.0, 90.0, 180.0, 215.0)] double faces)
        {
            DuoFighting();
            double yaw = faces * Math.PI / 180.0;
            Vector3 ramp = Ramp(new Vector3(0f, 0f, 6f));
            others.Add(O(2, 0, -6, yaw: yaw));
            Frame();
            Transform place = fighters.PlaceOf(2);
            Assert.That(Quaternion.Angle(place.rotation, Yawed(yaw)), Is.LessThan(0.02f), "on his feet: upright, on a ramp too");

            others[0] = O(2, 0, -6, Lying, yaw: yaw);
            Frame();
            Assert.That(Vector3.Angle(place.up, ramp), Is.GreaterThan(5f).And.LessThan(28f), "lying down: eased over");
            for (int i = 0; i < 60; i++)
                Frame();
            Assert.That(Vector3.Angle(place.up, ramp), Is.LessThan(0.2f),
                "_lean_on_floor: along the ramp, his head not in it and his feet not over it");
            Vector3 ahead = Quaternion.Inverse(Yawed(yaw)) * place.forward;
            Assert.That(Mathf.Abs(Mathf.Atan2(ahead.x, ahead.z)) * Mathf.Rad2Deg, Is.LessThan(0.1f), "still facing his aim");
            Model(2).Quiet = true;
            QuietFrame.AllocatesNothing(() => fighters.Step(0.016f), "a frame of another's body lying on a slope");

            others[0] = O(2, 0, -6, yaw: yaw);
            Frame();
            Assert.That(Vector3.Angle(place.up, Vector3.up), Is.GreaterThan(5f).And.LessThan(28f), "getting up: eased too");
            for (int i = 0; i < 60; i++)
                Frame();
            Assert.That(Quaternion.Angle(place.rotation, Yawed(yaw)), Is.LessThan(0.02f), "on his feet: upright again");
        }

        [Test]
        public void WhoComesIntoSightLyingOnARampLiesAlongItInHisFirstFrame()
        {
            DuoFighting();
            Vector3 ramp = Ramp(new Vector3(0f, 0f, 6f));
            others.Add(O(2, 0, -6, Lying));
            others.Add(O(3, 0, 20, Lying));
            Frame();
            Transform place = fighters.PlaceOf(2);
            Assert.That(Vector3.Angle(place.up, ramp), Is.LessThan(0.2f), "drawn along the ramp at once");
            Assert.That(Quaternion.Angle(fighters.PlaceOf(3).rotation, Yawed(0.0)), Is.LessThan(0.02f), "no slope under him: level");
            others.Clear();
            Frame();
            Assert.That(place.gameObject.activeSelf, Is.False);
            others.Add(O(2, 0, -6));
            Frame();
            Assert.That(Quaternion.Angle(place.rotation, Yawed(0.0)), Is.LessThan(0.02f), "back on his feet: upright at once");
            others.Clear();
            Frame();
            others.Add(O(2, 0, -6, Lying | OtherFlags.Dead, hp: 0));
            Frame();
            Assert.That(Vector3.Angle(place.up, ramp), Is.LessThan(0.2f), "who went out lying there: along it too");
        }

        [Test]
        public void OutHeLiesAsHeFellAndTheNextRoundHasHimUprightAtOnce()
        {
            DuoFighting();
            Vector3 ramp = Ramp(new Vector3(0f, 0f, 6f));
            others.Add(O(2, 0, -6, Lying | OtherFlags.Knocked, hp: 100));
            Frame();
            Transform place = fighters.PlaceOf(2);
            Assert.That(Vector3.Angle(place.up, ramp), Is.LessThan(0.2f), "knocked: he lies along the ramp");
            others[0] = O(2, 0, -6, (Lying | OtherFlags.Dead) & ~OtherFlags.OnFloor, hp: 0);
            for (int i = 0; i < 10; i++)
                Frame();
            Assert.That(Vector3.Angle(place.up, ramp), Is.LessThan(0.2f), "out: he stays as he fell");
            Assert.That(Count(Model(2).Calls, "PlayDeath"), Is.EqualTo(1));
            Round(MatchPhase.Prep, 2, 7200, 7800);
            others[0] = O(2, 0, -6);
            Frame();
            Assert.That(Quaternion.Angle(place.rotation, Yawed(0.0)), Is.LessThan(0.02f), "reset_for_round: upright, not eased");
        }

        [Test]
        public void CrawlingOffTheRampsEdgeHeIsLevelInTheAir()
        {
            DuoFighting();
            Vector3 ramp = Ramp(new Vector3(0f, 0f, 6f));
            others.Add(O(2, 0, -6, Lying));
            Frame();
            Transform place = fighters.PlaceOf(2);
            Assert.That(Vector3.Angle(place.up, ramp), Is.LessThan(0.2f));
            others[0] = O(2, 0, -6, OtherFlags.Seen | (ushort)MatchStance.Prone, y: 0.2);
            for (int i = 0; i < 60; i++)
                Frame();
            Assert.That(Quaternion.Angle(place.rotation, Yawed(0.0)), Is.LessThan(0.2f), "off the floor: no slope under him");
        }

        [Test]
        public void ThePlayersOwnModelFlinchesWhenItIsHitAndStaysUp()
        {
            DuoFighting();
            Frame();
            FakeModel own = Model(0);
            own.Calls.Clear();
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Damage = 30, Zone = HitZone.Body, From = 2 });
            Assert.That(own.Calls, Is.EqualTo(new[] { "PlayHit" }), "take_damage: model.play_hit()");
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Zone, Damage = 3, Zone = HitZone.Storm, From = MatchProtocol.None });
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Damage = 0, Zone = HitZone.Body, From = 2 });
            Assert.That(own.Calls.Count, Is.EqualTo(1), "nobody's hit (the zone) and one that took nothing: no flinch");
            me.Flags = MeFlags.Alive | MeFlags.OnFloor | MeFlags.Knocked;
            Snap();
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Damage = 30, Zone = HitZone.Body, From = 2 });
            me.Flags = MeFlags.OnFloor;
            Snap();
            arena.TellHurt(new MatchHurt { Cause = HurtCause.Gun, Damage = 30, Zone = HitZone.Body, From = 2 });
            Assert.That(own.Calls.Count, Is.EqualTo(1), "the hit that knocks or kills: down, no flinch");
        }

        [Test]
        public void ThePlayersOwnModelPlaysItsEdgesItsStepsItsDeathAndANewRoundsRevive()
        {
            DuoFighting();
            Frame();
            FakeModel own = Model(0);
            own.Calls.Clear();
            audio.Calls.Clear();

            // the take-off (off the floor going up) and its sound, then the landing
            me.Flags = MeFlags.Alive;
            me.Y = 0.3f;
            me.Vy = 4.6f;
            Frame();
            Assert.That(own.Calls, Has.Member("OnJump"));
            Assert.That(audio.Calls, Has.Member("PlayAt jump -9"));
            me.Flags = MeFlags.Alive | MeFlags.OnFloor;
            me.Y = 0f;
            me.Vy = 0f;
            Frame();
            Assert.That(audio.Calls, Has.Member("PlayAt land -9"), "the landing");

            // a switch to the sidearm: play_swap over its equip time, weapon_draw at -6 dB (the player's)
            me.Hand = (byte)MatchKit.Side;
            Frame();
            Assert.That(own.Calls, Has.Member("PlaySwap weapon_sidearm"));
            Assert.That(audio.Calls, Has.Member("PlayAt weapon_draw -6"));
            me.Hand = (byte)MatchKit.Gun;
            Frame();

            // the heal's motion, a reload over the gun's time, a throw
            me.Heal = 2000;
            Frame();
            Assert.That(own.Calls, Has.Member("PlayHeal 1"));
            me.Heal = 0;
            Frame();
            Assert.That(own.Calls, Has.Member("PlayHeal 0"));
            me.Reload = 1500;
            Frame();
            Assert.That(own.LastReload, Is.EqualTo((float)OnlineGuns.Of(0).Reload).Within(1e-6f), "play_reload over the gun's reload");
            me.Reload = 0;
            me.Throw = 400;
            Frame();
            Assert.That(own.Calls, Has.Member("PlayThrow"));
            me.Throw = 0;

            // its own steps: soft (-12 dB), one in 0.4 s of a run's pace (every 0.3 s of it standing)
            audio.Calls.Clear();
            me.Vz = -4.6f;
            for (int i = 0; i < 8; i++)
                Frame(0.05f);
            Assert.That(StepsHeard(), Is.EqualTo(new[] { "-12" }), "your own steps stay soft");
            me.Vz = 0f;

            // out: play_death once; a new round: revive()
            own.Calls.Clear();
            me.Flags = MeFlags.OnFloor;
            Frame();
            Frame();
            Assert.That(Count(own.Calls, "PlayDeath"), Is.EqualTo(1), "die: play_death once");
            Assert.That(own.Calls, Has.No.Member("UpdateLocomotion"), "out: nothing more");
            me.Flags = MeFlags.Alive | MeFlags.OnFloor;
            Round(MatchPhase.Prep, 2, 7200, 7800);
            Frame();
            Assert.That(Count(own.Calls, "Revive"), Is.EqualTo(1), "reset_for_round: revive()");
        }

        [Test]
        public void TheMatchWonPlaysTheOwnModelsVictoryPoseOnceAndHoldsTheCamera()
        {
            DuoFighting();
            Frame();
            FakeModel own = Model(0);
            Assert.That(arena.VictoryCam, Is.False);
            arena.TellEnded(new MatchEnded { Winner = 0, Reason = ResultReason.RoundsWon, Won = true });
            Assert.That(arena.VictoryCam, Is.True, "_conclude: the winner's victory_cam");
            Frame();
            Frame();
            Assert.That(Count(own.Calls, "PlayVictory"), Is.EqualTo(1), "play_victory() once");
            Assert.That(fighters.OwnFacing, Is.EqualTo("aim"), "the victory pose faces the crosshair");
        }

        [Test]
        public void NoVictoryPoseForATeamWonWhileThePlayerIsKnocked()
        {
            DuoFighting();
            me.Flags = MeFlags.Alive | MeFlags.OnFloor | MeFlags.Knocked;
            Frame();
            arena.TellEnded(new MatchEnded { Winner = 0, Reason = ResultReason.RoundsWon, Won = true });
            Assert.That(arena.VictoryCam, Is.False, "team_arena.gd _conclude: only a player up");
            Frame();
            Assert.That(Model(0).Calls, Has.No.Member("PlayVictory"));
        }

        [Test]
        public void ThePlayersOwnModelHidesInTheSnipersScope()
        {
            DuoFighting();
            me.Gun = 5;
            Frame();
            FakeModel own = Model(0);
            Assert.That(own.Calls, Has.Member("EquipWeapon weapon_sniper"));
            arena.Controls.ToggleAds();
            Assert.That(arena.Controls.IsScoped(), Is.True);
            Frame();
            Assert.That(own.Calls, Has.Member("Visible 0"), "_update_fade: hidden in the scope");
            arena.Controls.ToggleAds();
            Frame();
            Assert.That(own.Calls, Has.Member("Visible 1"), "shown again");
        }

        // the player's own view (OnlineCamera, stepped by Frame), with nothing solid in the world but what the test builds
        Camera AnEye()
        {
            walls.PutAside();
            eye = session.gameObject.AddComponent<OnlineCamera>();
            eye.enabled = false;
            var view = new GameObject("view (test)", typeof(Camera));
            view.transform.SetParent(session.transform, false);
            eye.ViewCamera = view.GetComponent<Camera>();
            eye.Session = session;
            eye.Arena = arena;
            eye.Controls = arena.Controls;
            return eye.ViewCamera;
        }

        // a box of the map (Unity space), under the match's object: gone with it
        void Wall(Vector3 at, Vector3 size)
        {
            var box = new GameObject("wall (test)", typeof(BoxCollider)) { layer = Layers.World };
            box.transform.SetParent(session.transform, false);
            box.transform.position = at;
            box.GetComponent<BoxCollider>().size = size;
            Physics.SyncTransforms();
        }

        static List<string> Seen(FakeModel m) => m.Calls.FindAll(c => c.StartsWith("Visible", StringComparison.Ordinal));

        [Test]
        public void ThePlayersOwnModelStaysWithTheCameraAtItsHead()
        {
            DuoFighting();
            Frame();
            FakeModel own = Model(0);
            Transform cam = AnEye().transform;
            own.Bones["head"] = fighters.PlaceOf(0).position + Vector3.up * 1.6f;
            Vector3 head = own.Bones["head"] + own.Up * OnlineFighterView.HEAD_LIFT;
            void At(float m)
            {
                cam.position = head + new Vector3(0.6f, 0f, -0.8f) * m;
                fighters.Fade();
            }
            foreach (float m in new[] { 0.36f, 0.34f, 0.1f, 0.41f, 2f })
            {
                At(m);
                Assert.That(Seen(own), Is.Empty, m + " m from the head: what is near is left out, not he");
            }
        }

        [Test]
        public void InACornerTheOwnModelIsOutOfTheOnlineCamerasWay()
        {
            DuoFighting();
            AnEye();
            Frame();
            FakeModel own = Model(0);
            own.Bones["head"] = fighters.PlaceOf(0).position + Vector3.up * 1.6f;
            Frame();
            Assert.That(Seen(own), Is.Empty, "in the open: shown");
            // a wall close behind (the player looks along Unity's +Z): the camera beside the head
            Wall(new Vector3(0f, 1.5f, -1.45f), new Vector3(20f, 6f, 2f));
            Frame();
            Frame();                                // (the arm is in within 0.07 s)
            Assert.That(Vector3.Distance(eye.ViewCamera.transform.position, own.Bones["head"]), Is.InRange(0.5f, 1f));
            Assert.That(Seen(own), Is.Empty, "the shoulder's step keeps it clear of the head");
            // and one at the right shoulder: the camera at the head
            Wall(new Vector3(1.4f, 1.5f, 0f), new Vector3(2f, 6f, 20f));
            for (int i = 0; i < Thinned; i++)
                Frame();
            Assert.That(Vector3.Distance(eye.ViewCamera.transform.position, own.Bones["head"]), Is.LessThan(0.45f));
            Assert.That(Seen(own), Is.Empty, "a wall behind and beside it: he is there");
            Assert.That(eye.Rig.Own.On, Is.True, "... with pixels left out");
            Assert.That(eye.Rig.Own.Share(0.1f), Is.LessThan(Thinning.LEAST), "no view from inside the head");
            // out of the round there: the fall is shown
            own.Calls.Clear();
            me.Flags = MeFlags.OnFloor;
            Frame();
            Assert.That(own.Calls, Has.Member("PlayDeath"));
            Assert.That(Seen(own), Is.Empty, "dead: the camera is on the fall");
            // the next round, still in that corner: at the head again
            own.Calls.Clear();
            me.Flags = MeFlags.Alive | MeFlags.OnFloor;
            Round(MatchPhase.Prep, 2, 7200, 7800);
            Frame();
            Assert.That(Seen(own), Is.Empty);
            Assert.That(eye.Rig.Own.On, Is.True);
        }

        [Test]
        public void TakenOutInTheScopeTheOwnFallIsShown([Values(false, true)] bool withTheView)
        {
            DuoFighting();
            if (withTheView)
                AnEye();
            me.Gun = 5;
            Frame();
            FakeModel own = Model(0);
            arena.Controls.ToggleAds();
            Frame();
            Assert.That(Seen(own), Is.EqualTo(new[] { "Visible 0" }));
            me.Flags = MeFlags.OnFloor;
            Frame();
            Assert.That(own.Calls, Has.Member("PlayDeath"));
            Assert.That(Seen(own), Is.EqualTo(new[] { "Visible 0", "Visible 1" }), "fighter.gd die: the sight is down, the fall seen");
        }

        // so many pictures until a man at the lens is thinned: a long one counts as Thinning.PICTURE_S (and two for the arm's way in)
        const int Thinned = 2 + (int)((Thinning.REST_M - Thinning.FULL_M) / (Thinning.SPEED * Thinning.PICTURE_S) + 1f);

        // two walls close behind and beside a fighter at `at` that looks along Unity's +Z: the camera is held at its head
        void Corner(Vector3 at)
        {
            Wall(at + new Vector3(0f, 1.5f, -1.4f), new Vector3(20f, 6f, 2f));
            Wall(at + new Vector3(1.4f, 1.5f, 0f), new Vector3(2f, 6f, 20f));
        }

        void NoWalls()
        {
            foreach (BoxCollider b in session.GetComponentsInChildren<BoxCollider>())
            {
                if (b.name == "wall (test)")
                    UnityEngine.Object.DestroyImmediate(b.gameObject);
            }
            Physics.SyncTransforms();
        }

        float FromHead(FakeModel m) =>
            Vector3.Distance(eye.ViewCamera.transform.position, m.Bones["head"] + m.Up * OnlineFighterView.HEAD_LIFT);

        [Test]
        public void InEveryStanceTheOwnModelIsThinnedInACornerAndWholeInTheOpen([Values(0, 1, 2)] int stance)
        {
            DuoFighting();
            AnEye();
            me.Gun = 5;
            me.Stance = (byte)stance;
            Frame();
            FakeModel own = Model(0);
            own.Bones["head"] = fighters.PlaceOf(0).position + Vector3.up * (stance == 0 ? 1.6f : stance == 1 ? 1.12f : 0.4f);
            Frame();
            Assert.That(Seen(own), Is.Empty, "in the open: shown");
            for (int turn = 0; turn < 2; turn++)
            {
                own.Calls.Clear();
                Corner(fighters.PlaceOf(0).position);
                for (int i = 0; i < Thinned; i++)
                    Frame();
                Assert.That(FromHead(own), Is.LessThan(0.45f));
                Assert.That(Seen(own), Is.Empty);
                Assert.That(eye.Rig.Own.Share(0.1f), Is.LessThan(Thinning.LEAST), "what is at the lens is gone");
                // the scope up and down there: hidden while it is up
                arena.Controls.ToggleAds();
                Assert.That(arena.Controls.IsScoped(), Is.True);
                Frame();
                Assert.That(Seen(own), Is.EqualTo(new[] { "Visible 0" }));
                arena.Controls.ToggleAds();
                Frame();
                Assert.That(Seen(own), Is.EqualTo(new[] { "Visible 0", "Visible 1" }), "down: he is there again");
                NoWalls();
                for (int i = 0; i < 20; i++)
                    Frame();
                Assert.That(FromHead(own), Is.GreaterThan(2f), "the arm is out again");
                Assert.That(eye.Rig.Own.On, Is.False, "whole");
                Assert.That(Seen(own).Count, Is.EqualTo(2));
            }
        }

        [Test]
        public void ALineLostInTheScopeLeavesTheOwnModelShownOnceItIsBackOutOfIt()
        {
            DuoFighting();
            AnEye();
            me.Gun = 5;
            Frame();
            FakeModel own = Model(0);
            arena.Controls.ToggleAds();
            Frame();
            Assert.That(Seen(own), Is.EqualTo(new[] { "Visible 0" }));
            // a new socket: nothing of the own fighter until its YOUR STATE
            session.Client.Own.OnWelcome();
            Assert.That(session.Client.Own.Has, Is.False);
            arena.Step(0.05f);
            fighters.Step(0.05f);
            eye.Step(0.05f);
            fighters.Fade();
            Assert.That(fighters.PlaceOf(0).gameObject.activeSelf, Is.False, "nothing to show: put away");
            arena.Controls.ToggleAds();             // (the sight let go meanwhile)
            Frame();
            Assert.That(fighters.PlaceOf(0).gameObject.activeSelf, Is.True);
            Assert.That(Seen(own), Is.EqualTo(new[] { "Visible 0", "Visible 1" }));
        }

        [Test]
        public void TheOneWatchedInACornerIsSeenFromFarEnough()
        {
            DuoFighting();
            AnEye();
            others.Add(O(1, 3, 3));                 // MATE, looking along Unity's +Z as the player does
            Frame();
            FakeModel own = Model(0), mate = Model(1);
            Vector3 at = fighters.PlaceOf(1).position;
            mate.Bones["head"] = at + Vector3.up * 1.6f;
            Corner(at);
            arena.TellDown(new MatchDown { Victim = 0, By = 2, Weapon = 0, Flags = DownFlags.Out });
            me.Flags = MeFlags.OnFloor;
            for (int i = 0; i < 40; i++)
            {
                Frame();
                arena.PlaceDeadView(eye.ViewCamera, 0.05f);         // (LateUpdate, before the puppets' own)
                fighters.Fade();
            }
            Assert.That(arena.Spectated(), Is.SameAs(arena.FighterAt(1)));
            Assert.That(FromHead(mate), Is.GreaterThan(PlayerCamera.WATCH_ROOM), "the view has swung to where there is room (PlayerCamera.Out.cs)");
            Assert.That(Seen(mate), Is.Empty, "he is there");
            Assert.That(Seen(own), Is.Empty, "the own fall is drawn too");
        }

        static int Drawn(CharacterModel m)
        {
            int n = 0;
            foreach (Renderer r in m.GetComponentsInChildren<Renderer>(false))
                n += r.enabled ? 1 : 0;
            return n;
        }

        [Test]
        public void TheGamesOwnModelHidesWithItsGunAndComesBackWithTheOneInHand()
        {
            OnlineFighters.ResetSeams();            // (the game's CharacterModel, not the one that writes down)
            DuoFighting();
            AnEye();
            me.Gun = 5;
            Frame();
            var own = fighters.ModelOf(0) as CharacterModel;
            Assert.That(own, Is.Not.Null);
            int whole = Drawn(own);
            Assert.That(whole, Is.GreaterThanOrEqualTo(2), "a body and its gun");
            arena.Controls.ToggleAds();
            Assert.That(arena.Controls.IsScoped(), Is.True);
            Frame();
            Assert.That(Drawn(own), Is.EqualTo(0), "nothing of it in the scope's picture");
            // the sidearm taken there: the sight is down, the body back with it
            arena.Controls.SelectWeapon(OnlineGuns.SIDE);
            me.Hand = (byte)MatchKit.Side;
            for (int i = 0; i < 40; i++)
                Frame();
            Assert.That(arena.Controls.IsScoped(), Is.False);
            Assert.That(Drawn(own), Is.GreaterThanOrEqualTo(2), "a body and the sidearm");
            arena.Controls.SelectWeapon(OnlineGuns.GUN);
            me.Hand = (byte)MatchKit.Gun;
            for (int i = 0; i < 40; i++)
                Frame();
            Assert.That(Drawn(own), Is.EqualTo(whole), "all of it again");
            // a wall behind, a step away: pixels of him are left out; whole again in the open
            Assert.That(own.IsThinned, Is.False);
            Wall(fighters.PlaceOf(0).position + new Vector3(0f, 1.5f, -1.6f), new Vector3(20f, 6f, 2f));
            Frame();
            Frame();
            Assert.That(own.IsThinned, Is.True, "the camera close behind him");
            Assert.That(Drawn(own), Is.EqualTo(whole), "all of him is drawn so");
            NoWalls();
            for (int i = 0; i < 20; i++)
                Frame();
            Assert.That(own.IsThinned, Is.False);
            Corner(fighters.PlaceOf(0).position);
            Frame();
            Frame();
            Assert.That(Vector3.Distance(eye.ViewCamera.transform.position, WolfArena.Game.HitZone.CentreOnModel(own, 0)),
                Is.LessThan(0.45f));
            Assert.That(Drawn(own), Is.EqualTo(whole), "the camera at its head: he is there");
            Assert.That(own.IsThinned, Is.True);
            me.Heal = 2000;
            Frame();
            Frame();
            Assert.That(Drawn(own), Is.GreaterThanOrEqualTo(2), "with the med kit in its hand");
            foreach (Renderer r in own.GetComponentsInChildren<Renderer>(false))
                if (r.enabled)
                    Assert.That(r.sharedMaterial.shader.name, Is.EqualTo("WolfArena/Thinned"), r.name);
        }

        // ------------------------------------------------------------------ the hit boxes

        [Test]
        public void TheHitBoxesSitOnTheModelsBonesAsFighterGdPutsThem()
        {
            DuoFighting();
            others.Add(O(2, -4, 5));
            Frame();
            OnlineFighterView foe = arena.FighterAt(2);
            FakeModel m = Model(2);
            Assert.That(foe.Model, Is.SameAs(m));
            m.Bones["head"] = new Vector3(1f, 1.6f, 2f);
            m.Bones["spine2"] = new Vector3(1f, 1.2f, 2f);
            m.Bones["spine3"] = new Vector3(1f, 1.4f, 2.2f);
            m.Bones["foot_l"] = new Vector3(0.8f, 0.05f, 2f);
            m.Bones["foot_r"] = new Vector3(1.2f, 0.07f, 2.4f);
            m.Up = new Vector3(0f, 0.6f, 0.8f);
            Assert.That(OnlineFighterView.HEAD_LIFT, Is.EqualTo(0.025f));
            Assert.That(Vector3.Distance(foe.HeadPosition, new Vector3(1f, 1.6f + 0.6f * 0.025f, 2f + 0.8f * 0.025f)), Is.LessThan(1e-5f),
                "_update_hitboxes: the head's zone HEAD_LIFT along head_up() over the head bone");
            Assert.That(Vector3.Distance(foe.ChestPosition, new Vector3(1f, 1.3f, 2.1f)), Is.LessThan(1e-5f),
                "the chest's capsule from spine2 to spine3: its middle");
            Assert.That(foe.HeadUp, Is.EqualTo(m.Up), "model.head_up()");
            Assert.That(Vector3.Distance(foe.FeetMiddle, new Vector3(1f, 0.06f, 2.2f)), Is.LessThan(1e-5f),
                "_body_miss_angle's bottom: between the feet bones");
            foe.Model = null;
            Assert.That(Vector3.Distance(foe.HeadPosition, foe.Position + Vector3.up * OnlineFighterView.HEAD_Y), Is.LessThan(1e-5f),
                "no model: a standing body's head over the feet");
            Assert.That(Vector3.Distance(foe.ChestPosition, foe.Position + Vector3.up * OnlineFighterView.CHEST_Y), Is.LessThan(1e-5f));
            Assert.That(foe.HeadUp, Is.EqualTo(Vector3.up));
            Assert.That(foe.FeetMiddle, Is.EqualTo(foe.Position));
        }

        [Test]
        public void TheAimAssistsBodyLineRunsFromTheFeetBonesToOverTheHeadAlongItsUp()
        {
            DuoFighting();
            others.Add(O(2, 0, -10));
            Frame();
            OnlineFighterView foe = arena.FighterAt(2);
            FakeModel m = Model(2);
            MatchControls controls = arena.Controls;
            Camera eye = new GameObject("eye (test)").AddComponent<Camera>();
            eye.transform.SetParent(session.transform, false);
            eye.transform.position = new Vector3(0f, 1.55f, 0f);
            controls.ViewCamera = eye;
            // lying across the view (prone): the feet bones on its left, the head on its right, the head's up along it
            Vector3 p = foe.Position;
            Vector3 ahead = p - eye.transform.position;
            ahead.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, ahead.normalized);
            m.Bones["foot_l"] = p - side * 0.85f + Vector3.up * 0.1f;
            m.Bones["foot_r"] = p - side * 0.75f + Vector3.up * 0.1f;
            m.Bones["spine2"] = p + side * 0.25f + Vector3.up * 0.2f;
            m.Bones["spine3"] = p + side * 0.45f + Vector3.up * 0.2f;
            m.Bones["head"] = p + side * 0.8f + Vector3.up * 0.25f;
            m.Up = side;
            Vector3 byTheFeet = p - side * 0.7f + Vector3.up * 0.15f;
            Look(eye, byTheFeet);
            controls.Step(0.05f);
            Assert.That(controls.CrosshairOnTarget, Is.True, "_body_miss_angle: the line from between the feet bones");
            Assert.That(controls.AimZone, Is.EqualTo("body"));
            Assert.That(controls.AssistTarget, Is.SameAs(foe));
            Look(eye, foe.HeadPosition);
            controls.Step(0.05f);
            Assert.That(controls.AimZone, Is.EqualTo("head"), "the head's zone over its bone, lying too");
            // its feet straight up (no model): nothing there
            foe.Model = null;
            Look(eye, byTheFeet);
            controls.Step(0.05f);
            Assert.That(controls.CrosshairOnTarget, Is.False, "0.7 m beside a standing body's line");
        }

        static void Look(Camera eye, Vector3 at) => eye.transform.rotation = Quaternion.LookRotation(at - eye.transform.position);

        // ------------------------------------------------------------------ a frame

        [Test]
        public void APuppetsFrameAllocatesNothing()
        {
            DuoFighting();
            others.Add(O(1, 2, 0, Up | OtherFlags.Sprinting));
            others.Add(O(2, -4, 5));
            Frame();
            Frame();
            Model(0).Quiet = true;
            Model(1).Quiet = true;
            Model(2).Quiet = true;
            QuietFrame.AllocatesNothing(() => fighters.Step(0.05f), "the fighters' frame");
            Transform cam = AnEye().transform;
            OnlineFighterView own = arena.FighterAt(0);
            void HiddenAndShown()
            {
                cam.position = own.HeadPosition;
                fighters.Fade();
                cam.position += Vector3.right;
                fighters.Fade();
            }
            QuietFrame.AllocatesNothing(HiddenAndShown, "its own model hidden before the eye and shown again");
        }

        // ------------------------------------------------------------------ the player's own reload, med kit and frags heard

        static int Shotgun()
        {
            for (int i = 0; i < OnlineGuns.SidearmIndex; i++)
            {
                if (OnlineGuns.Of(i).Pellets > 1)
                    return i;
            }
            throw new InvalidOperationException("WolfArena: no shotgun among the round's guns");
        }

        List<string> Heard(params string[] sounds)
        {
            var heard = new List<string>();
            foreach (string c in audio.Calls)
            {
                foreach (string s in sounds)
                {
                    if (c.StartsWith("PlayAt " + s + " ", StringComparison.Ordinal))
                        heard.Add(c);
                }
            }
            return heard;
        }

        List<string> OwnHands() => Heard("reload_ar", "reload_lever", "heal", "heal_done");      // (the first gun and the first shotgun)

        [Test]
        public void TheOwnReloadIsHeardOnceAsTheGunsOwn()
        {
            DuoFighting();
            me.GunMag = 12;
            Frame();
            for (int left = 1500; left > 0; left -= 500)
            {
                me.Reload = (ushort)left;
                Frame();
                fighters.Step(0.05f);                   // (a frame with no new YOUR STATE)
            }
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt reload_ar -4" }), "start_reload, once for the whole reload");
            me.Reload = 0;
            me.GunMag = 30;
            Frame();
            Assert.That(OwnHands().Count, Is.EqualTo(1), "a magazine's end is silent");

            // the shotgun: its shells and its pump, one sound
            audio.Calls.Clear();
            me.Gun = (byte)Shotgun();
            me.GunMag = 2;
            Frame();
            me.Reload = 900;
            Frame();
            me.Reload = 400;
            Frame();
            me.Reload = 0;
            me.GunMag = 7;
            Frame();
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt reload_lever -4" }), "the pump is in it");

            // put somewhere by the room on the tick it starts: heard all the same
            audio.Calls.Clear();
            me.GunMag = 3;
            me.Reload = 900;
            me.Extra = MeFlags.ExtraMovedByRoom;
            Frame();
            me.Extra = 0;
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt reload_lever -4" }));
            me.Reload = 0;
            me.GunMag = 7;
            Frame();

            // given up for the sidearm, then for a knock
            audio.Calls.Clear();
            me.GunMag = 3;
            me.Reload = 900;
            Frame();
            me.Reload = 0;
            me.Hand = (byte)MatchKit.Side;
            me.SideMag = 12;
            Frame();
            me.Hand = (byte)MatchKit.Gun;
            Frame();
            me.Reload = 900;
            Frame();
            me.Reload = 0;
            me.Flags = MeFlags.Alive | MeFlags.OnFloor | MeFlags.Knocked;
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt reload_lever -4", "PlayAt reload_lever -4" }), "each its start alone");
        }

        [Test]
        public void TheOwnMedKitIsHeardUntilItEndsAndItsEndOnlyWhenItRanOut()
        {
            DuoFighting();
            me.Hp = MatchQuant.Hp10(80);
            Frame();
            for (int left = 4000; left > 0; left -= 1000)
            {
                me.Heal = (ushort)left;
                me.Hp = MatchQuant.Hp10(80 + (4000 - left) / 100);
                Frame();
            }
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt heal -6" }), "start_heal: one loop for the whole heal");
            me.Heal = 30;                               // the last YOUR STATE of it, then the next one
            Frame();
            me.Heal = 0;
            me.Hp = MatchQuant.Hp10(155);
            Frame();
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt heal -6", "PlayAt heal_done -4" }), "_update_heal: its time over");

            audio.Calls.Clear();
            me.Heal = 2000;
            Frame();
            me.Heal = 0;                                // MEDKIT again, a jump or a hit: given up
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt heal -6" }), "cancel_heal: no heal_done");

            audio.Calls.Clear();
            me.Heal = 2000;
            Frame();
            me.Heal = 0;
            me.Hp = MatchQuant.Hp10(200);
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt heal -6", "PlayAt heal_done -4" }), "_update_heal: the HP full before its time");
        }

        [Test]
        public void AReconnectAndANewRoundRepeatNoneOfThem()
        {
            DuoFighting();
            me.Gun = (byte)Shotgun();
            me.GunMag = 2;
            Frame();
            me.Reload = 900;
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt reload_lever -4" }));

            // the connection lost and back in the middle of it: the same reload goes on
            audio.Calls.Clear();
            Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
            arena.Step(0.05f);
            fighters.Step(0.05f);
            snapTick = 0;
            DuoFighting();
            me.Reload = 500;
            Frame();
            Assert.That(OwnHands(), Is.Empty, "a reload under way is no new one");
            me.Reload = 0;
            me.GunMag = 7;
            Frame();
            Assert.That(OwnHands(), Is.Empty, "its end is in the sound that began it");

            // a round's end in the middle of a reload and of a med kit: the next round starts with full hands, unheard
            audio.Calls.Clear();
            me.GunMag = 1;
            me.Reload = 900;
            Frame();
            Round(MatchPhase.Prep, 2, 7200, 7800);
            fighters.Step(0.05f);                       // (ROUND comes before the first YOUR STATE of it)
            me.Reload = 0;
            me.GunMag = 7;
            Frame();
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt reload_lever -4" }), "reset_for_round is no reload done");
        }

        [Test]
        public void TheOwnReloadsSoundStopsWhenItIsGivenUp()
        {
            Audio sounds = Audio.CreateForTests();
            try
            {
                Services.Register<IAudio>(sounds);
                DuoFighting();
                me.GunMag = 3;
                Frame();
                Assert.That(fighters.ReloadSoundPlaying, Is.False);
                me.Reload = 900;
                Frame();
                Assert.That(fighters.ReloadSoundPlaying, Is.True);
                me.Reload = 0;
                me.Hand = (byte)MatchKit.Side;
                me.SideMag = 12;
                Frame();
                Assert.That(fighters.ReloadSoundPlaying, Is.False, "a switch");
                me.Hand = (byte)MatchKit.Gun;
                Frame();
                me.Reload = 900;
                Frame();
                Assert.That(fighters.ReloadSoundPlaying, Is.True);
                me.Reload = 0;
                me.Flags = MeFlags.OnFloor;
                Frame();
                Assert.That(fighters.ReloadSoundPlaying, Is.False, "out");
                me.Flags = MeFlags.Alive | MeFlags.OnFloor;
                Frame();
                me.Reload = 900;
                Frame();
                me.Reload = 0;
                me.GunMag = 30;
                Frame();
                Assert.That(fighters.ReloadSoundPlaying, Is.False, "done with rounds left in the gun: over before its bolt");
                me.GunMag = 0;
                Frame();
                me.Reload = 900;
                Frame();
                me.Reload = 0;
                me.GunMag = 30;
                Frame();
                Assert.That(fighters.ReloadSoundPlaying, Is.True, "done with an empty one: it is heard to its end");
            }
            finally
            {
                sounds.Shutdown();
                UnityEngine.Object.DestroyImmediate(sounds.gameObject);
                Services.Register<IAudio>(audio);
            }
        }

        [Test]
        public void TheMedKitsLoopStopsHoweverItEnds()
        {
            Audio sounds = Audio.CreateForTests();
            try
            {
                Services.Register<IAudio>(sounds);
                DuoFighting();
                me.Hp = MatchQuant.Hp10(80);
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.False);
                me.Heal = 3000;
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.True, "it loops as long as the heal goes on");
                me.Heal = 0;
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.False, "given up");
                me.Heal = 3000;
                Frame();
                me.Flags = MeFlags.OnFloor;
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.False, "out");
                me.Flags = MeFlags.Alive | MeFlags.OnFloor;
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.True);
                Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
                fighters.Step(0.05f);
                Assert.That(fighters.HealSoundPlaying, Is.False, "the connection lost: nothing known of it");
                snapTick = 0;
                DuoFighting();
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.True, "back: it still goes on");
                UnityEngine.Object.DestroyImmediate(fighters);
                Assert.That(sounds.GetComponentsInChildren<AudioSource>(), Has.None.Matches<AudioSource>(
                    s => s.isPlaying && s.clip != null && s.clip.name == "heal"), "the match left");
            }
            finally
            {
                sounds.Shutdown();
                UnityEngine.Object.DestroyImmediate(sounds.gameObject);
            }
        }

        // the way back after a lost line as the game goes it (OnlineMatch.Reconnect.cs, never MatchSession.Begin): a new
        // socket of the same client, whose WELCOME, ROSTER, ROUND and first SNAPSHOT the room sends together, so one frame
        // reads them all and draws no moment without YOUR STATE
        void BackOnANewSocket()
        {
            MatchSocket socket = session.Client.Socket;
            int before = socket.Connects;
            socket.Close();
            Assert.That(socket.Connect("wss://match.invalid/v1/match/r-1", "TEST TICKET ONLY", now), Is.EqualTo(MatchConnect.Ok));
            Assert.That(socket.Connects, Is.EqualTo(before + 1));
            Welcome(MatchMode.Duo);
            session.Client.Own.OnWelcome();
            DuoRoster();
        }

        [Test]
        public void TheWayBackOnANewSocketRepeatsAndInventsNoSound()
        {
            DuoFighting();
            BackOnANewSocket();                         // (the match's own socket)
            me.Gun = (byte)Shotgun();
            me.GunMag = 2;
            Frame();
            me.Reload = 900;
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt reload_lever -4" }));

            // the line lost and back while the room went on: that reload is long done
            audio.Calls.Clear();
            snapTick += 300;
            tick += 300;
            BackOnANewSocket();
            me.Reload = 0;
            me.GunMag = 7;
            Frame();
            Assert.That(OwnHands(), Is.Empty, "done seconds ago: nothing now");

            // and one that began meanwhile (an empty magazine): under way already
            BackOnANewSocket();
            me.GunMag = 0;
            me.Reload = 600;
            Frame();
            Assert.That(OwnHands(), Is.Empty, "no late start");
            me.Reload = 0;
            me.GunMag = 7;
            Frame();
            Assert.That(OwnHands(), Is.Empty, "its end is in the sound that began it");

            // a med kit that ended meanwhile
            me.Hp = MatchQuant.Hp10(80);
            me.Heal = 3000;
            Frame();
            audio.Calls.Clear();
            snapTick += 300;
            tick += 300;
            BackOnANewSocket();
            me.Heal = 0;
            me.Hp = MatchQuant.Hp10(155);
            Frame();
            Assert.That(OwnHands(), Is.Empty, "no heal_done seconds after it");
        }

        [Test]
        public void TheMedKitsLoopEndsWithItsTimeWhileTheLineIsLost()
        {
            Audio sounds = Audio.CreateForTests();
            try
            {
                Services.Register<IAudio>(sounds);
                DuoFighting();
                me.Hp = MatchQuant.Hp10(80);
                me.Heal = 2000;
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.True);
                for (int i = 0; i < 20; i++)
                    fighters.Step(0.1f);                // no word from the room: RECONNECTING... for up to 30 s
                Assert.That(fighters.HealSoundPlaying, Is.True, "as long as the med kit had left");
                for (int i = 0; i < 4; i++)
                    fighters.Step(0.1f);
                Assert.That(fighters.HealSoundPlaying, Is.False, "over by now, whatever the room said meanwhile");

                me.Heal = 3000;
                snapTick += 300;
                tick += 300;
                BackOnANewSocket();
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.True, "back in the middle of one: it is heard");
                BackOnANewSocket();
                me.Heal = 2500;
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.True, "a short loss: the loop goes on");
                me.Heal = 0;
                Frame();
                Assert.That(fighters.HealSoundPlaying, Is.False);
            }
            finally
            {
                sounds.Shutdown();
                UnityEngine.Object.DestroyImmediate(sounds.gameObject);
            }
        }

        [Test]
        public void AMedKitsEndIsHeardWhenTheRoomsWordsComeTogether()
        {
            DuoFighting();
            me.Hp = MatchQuant.Hp10(80);
            me.Heal = 150;                              // (a frame here is ten ticks: 0.167 s of the room's words at once)
            Frame();
            me.Heal = 0;
            me.Hp = MatchQuant.Hp10(155);
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt heal -6", "PlayAt heal_done -4" }), "its time was over by then");
        }

        [Test]
        public void TheOldRoundsLastWordStartsNoReloadInTheNewOne()
        {
            DuoFighting();
            me.GunMag = 1;
            Frame();
            me.Reload = 900;
            Frame();
            Assert.That(OwnHands(), Is.EqualTo(new[] { "PlayAt reload_ar -4" }));
            // the round's last YOUR STATE (still reloading) and the next ROUND, read in one frame
            for (int i = 0; i < SnapsAFrame; i++)
                Snap();
            Round(MatchPhase.Prep, 2, snapTick + 1, snapTick + 601);
            session.Draw();
            arena.Step(0.05f);
            fighters.Step(0.05f);
            me.Reload = 0;
            me.GunMag = 30;
            Frame();
            Assert.That(OwnHands().Count, Is.EqualTo(1), "heard once");
            me.GunMag = 12;
            me.Reload = 900;
            Frame();
            Assert.That(OwnHands().Count, Is.EqualTo(2), "the new round's own is");
        }

        // one frag's flight as the room flies it (gravity, a bounce at a third off the floor), a snapshot a frame
        void Fly(byte id, double y, double vy, double vz, int snaps, List<int> heardAt = null)
        {
            const double Dt = 1.0 / MatchProtocol.TickHz;
            double z = 0;
            for (int i = 0; i < snaps; i++)
            {
                frags.Clear();
                frags.Add(new MatchFrag { Id = id, X = MatchQuant.Pos16(1), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z) });
                Snap();
                session.Draw();
                int before = Heard("land").Count;
                arena.Step(0.033f);
                if (Heard("land").Count > before)
                    heardAt?.Add(i);
                for (int k = 0; k < 2; k++)
                {
                    vy -= 9.8 * Dt;
                    y += vy * Dt;
                    z += vz * Dt;
                    if (y < 0.07)
                    {
                        y = 0.07;
                        vy *= -0.35;
                        vz *= 0.6;
                    }
                }
            }
        }

        [Test]
        public void AFragsFirstBounceIsHeardOnceWhereItLands()
        {
            DuoFighting();
            Frame();
            audio.Calls.Clear();
            // thrown up at 4 m/s from 1.5 m: down after 1.09 s, the 33rd snapshot (drawn three behind)
            var at = new List<int>();
            Fly(7, 1.5, 4, -12, 80, at);
            Assert.That(Heard("land"), Is.EqualTo(new[] { "PlayAt land -14" }), "body_entered: the first touch alone, of all its bounces");
            Assert.That(at[0], Is.InRange(33, 38), "as it is drawn touching the floor");
            Fly(8, 1.5, 4, -12, 80);
            Assert.That(Heard("land").Count, Is.EqualTo(2), "the next frag's own");
            QuietFrame.AllocatesNothing(() => arena.Step(0.033f), "a frame with a frag on the floor");

            // the connection lost and back while it still bounces: heard already
            Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
            arena.Step(0.033f);
            snapTick = 0;
            DuoFighting();
            Fly(8, 1.0, 2, -4, 60);
            Assert.That(Heard("land").Count, Is.EqualTo(2), "no second first bounce");
        }

        /// grenade.gd's first spin: in the match as it runs a frag turns as it flies and rolls (how: OnlineFragTurnTests).
        [Test]
        public void AFragTurnsAsItFlies()
        {
            DuoFighting();
            Frame();
            Fly(7, 1.5, 4, -12, 12);
            Transform frag = session.FragOf(7);
            Quaternion flying = frag.rotation;
            Assert.That(Quaternion.Angle(flying, Quaternion.identity), Is.GreaterThan(1f), "in the air");
            Fly(7, 0.07, 0, -6, 12);
            Assert.That(Quaternion.Angle(frag.rotation, flying), Is.GreaterThan(1f), "and on the floor");
        }

        [Test]
        public void ALateLineIsNoBounce()
        {
            DuoFighting();
            Frame();
            audio.Calls.Clear();
            Fly(9, 1.5, 4, -12, 12);
            for (int i = 0; i < 20; i++)
            {
                now += 25;                              // nothing comes: carried on, then held where it was
                View.Advance(now);
                session.Draw();
                arena.Step(0.025f);
            }
            Assert.That(Heard("land"), Is.Empty);
        }

        // ------------------------------------------------------------------ the far fighters' shadows

        static MeshRenderer Part(FakeModel m, ShadowCastingMode mode)
        {
            var go = new GameObject("Part (test)");
            go.transform.SetParent(m.Root.transform, false);
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = mode;
            return r;
        }

        [Test]
        public void FarFightersOfATeamMatchCastNoShadowAtMedium()
        {
            DuoFighting();                          // (a new install's graphics 1: MEDIUM)
            others.Add(O(1, 2, 0));
            others.Add(O(2, -4, 14));               // 14.6 m from the player (no camera here: from where he stands)
            others.Add(O(3, -20, 5));
            Frame();
            MeshRenderer mate = Part(Model(1), ShadowCastingMode.On), near = Part(Model(2), ShadowCastingMode.On);
            MeshRenderer far = Part(Model(3), ShadowCastingMode.On), glass = Part(Model(3), ShadowCastingMode.Off);
            Frame(0.25f);
            Assert.That(fighters.ShadowCutOf(3), Is.True, "past SHADOW_CUT_M");
            Assert.That(far.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "no shadow drawn for it");
            Assert.That(fighters.ShadowCutOf(1) || fighters.ShadowCutOf(2) || fighters.ShadowCutOf(0), Is.False);
            Assert.That(mate.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
            Assert.That(near.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
            MeshRenderer gun = Part(Model(3), ShadowCastingMode.On);
            Frame(0.05f);
            Assert.That(gun.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On), "looked at SHADOW_CUT_S apart");
            Frame(0.25f);
            Assert.That(gun.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "a gun taken later too");
            Model(1).Quiet = Model(2).Quiet = Model(3).Quiet = Model(0).Quiet = true;
            QuietFrame.AllocatesNothing(() => fighters.Step(0.25f), "a frame that looks who is past SHADOW_CUT_M");

            // the match's camera next to it: its shadow back, only where there was one
            var eye = new GameObject("eye (test)").AddComponent<Camera>();
            eye.transform.SetParent(session.transform, false);
            eye.transform.position = GodotSpace.ToUnity(new GVec3(-18f, 1.5f, 5f));
            arena.Controls.ViewCamera = eye;
            Frame(0.25f);
            Assert.That(fighters.ShadowCutOf(3), Is.False);
            Assert.That(far.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
            Assert.That(gun.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
            Assert.That(glass.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "never cast one");
            Assert.That(fighters.ShadowCutOf(1), Is.True, "the camera away from the others: theirs cut");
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
            public float LastReload = -1f, LastReloadOver = 1f;
            /// The bones where a test puts them (BonePosition; any other one metre over the model, as CharacterModel's
            /// fallback) and the head's up (HeadUp).
            public readonly Dictionary<string, Vector3> Bones = new Dictionary<string, Vector3>();
            public Vector3 Up = Vector3.up;

            public FakeModel(Transform parent, string bundle)
            {
                Made = bundle;
                Root = new GameObject("Model (test)");
                Root.transform.SetParent(parent, false);
            }

            /// model.visible (the player's own: _update_fade).
            public void Shown(bool on) => Say(on ? "Visible 1" : "Visible 0");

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

            public void PlayReload(float seconds, float over)
            {
                PlayReload(seconds);
                LastReloadOver = over;
            }

            public void PlayReload(float seconds)
            {
                LastReload = seconds;
                Say("PlayReload");
            }

            public void StopReload() => Say("StopReload");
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
            public Vector3 HeadUp() => Up;
            public void EmptyHands() => Say("EmptyHands");
            public void EquipWeapon(string modelName) => Say("EquipWeapon " + modelName);
            public Vector3 MuzzlePosition() => Muzzle;
            public bool ArmsUp() => false;
            public void PlaceGun() { }

            /// An emote is taken while a test lets him stand for it.
            public bool Stands = true;
            public int Emote { get; private set; } = -1;

            public bool PlayEmote(int emote)
            {
                if (Stands)
                    Emote = emote;
                return Stands;
            }

            public void EndEmote() => Emote = -1;

            public Vector3 BonePosition(string role) =>
                Bones.TryGetValue(role, out Vector3 at) ? at : Root.transform.position + Vector3.up;
        }
    }
}
