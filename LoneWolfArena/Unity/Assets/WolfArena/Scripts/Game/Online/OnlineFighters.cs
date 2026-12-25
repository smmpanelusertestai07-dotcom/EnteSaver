// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineFighters.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The other fighters of an online match as character models: remote_fighter.gd's puppet, its model following what the
// room shows of the fighter (MatchOthers: drawn a little in the past, at the render time) as remote_fighter.gd's follows
// its phone's states, with fighter.gd's model calls on the way:
//   the body        at the feet, facing as his own phone draws him (the room sends the aim alone: Face, FacingMode): into the
//                   way he runs, his gun low; along the aim in the sight, throwing, healing, knocked and FACE_RUN_DELAY s after a shot;
//                   standing it keeps its facing while he looks round, at most STAND_OFF from the aim, the head after it. Lying
//                   along the aim, on a slope along it (_lean_on_floor: LeanOnFloor). update_locomotion with
//                   the velocity in the body's own frame (Basis(UP, drawn_yaw).inverse() * velocity: x right, y ahead),
//                   the stance and the floor, after sprint and aiming (Gait); set_aim along the aim (_set_model_aim), a
//                   body turned off it its own way. A move of more than 4 m in a frame, or one the room made
//                   (MOVED_BY_ROOM), is a jump: no run. Out, he falls the way he faced.
//   the edges       apply_state's: the landing's sound ("land", -9 dB, where it touched down), on_jump on the take-off
//                   (off the floor going up 2 cm or more), play_heal while it heals or revives (a revive plays the
//                   healing motion); a hand switched (gun, sidearm, fists) as switch_weapon: play_swap with the
//                   weapon's model and equip time and "weapon_draw" at -10 dB (never while knocked: once it is up); a
//                   new gun (the round's, a pick) as set_loadout and the first hand of a round as await_pick: in the
//                   hands at once (the fists: empty_hands)
//   the room's bits RELOADING and THROWING (remote_fighter.gd's states carry neither; the room's do): play_reload over
//                   the gun's reload time and play_throw, as fighter.gd start_reload and throw_grenade play them
//   out and back    play_death once the room says it is dead (the body rests where it fell while the room sends it); a
//                   new round (ROUND's round) or alive again: reset_for_round's revive(), the heal's motion off and the
//                   round's gun in the hands
//   its shots, hits OnlineArenaView: remote_shot's on_fire on its SHOT (from the model's muzzle: OnlineFighterView.Model),
//                   take_damage's play_hit on your HIT
//   its steps       fighter.gd _footsteps (remote_fighter.gd: its phone sends no steps, they follow its movement here), with
//                   or without a model, never while out or away: on the floor, a step at the pace of its horizontal speed
//                   (every 0.3 s of a run's pace standing, 0.5 s lower; none under 1.4 m/s), a run's loud (1 dB, heard to
//                   48 m) and showing it (on_footstep: OnlineArenaView.Footstep), a walk's or a crouch's only close by
//                   (-11 dB, to 16 m); a jump of more than 4 m or a move the room made is no step
//   the outline     arena.gd apply_outlines on main: every enemy is told so, never a teammate (the line: CharacterModel.Line.cs)
//                   (team_arena.gd is_enemy: another team; the 1 vs 1's: anyone but the player). TODO(brain): the brain
//                   lane's ApplyOutlines / IsEnemy is the rule; this follows it until there is one to call.
//   the glow        arena.gd apply_graphics: set_glow from MEDIUM up (graphics >= 1), again when the settings change.
// THE MODEL is NewModel's (the game's: CharacterModel.Create), wearing the ROSTER's outfit (team_arena.gd _spawn_fighters:
// an empty one is BundleBody.pick_bot_bundle's, drawn once for the slot), under the slot's own place (never under
// MatchSession's capsule, which is scaled to the body); while a slot has a model its capsule is not drawn. Gait sets the
// model's sprint and aiming before update_locomotion (fighter.gd: model.sprint = sprinting, model.aiming = ads; the game's:
// CharacterModel.Locomotion). Without a model (NewModel null, or the character's GLB missing) MatchSession's capsules stay
// the bodies.
// MADE BEFORE THE FIGHT (Make). Godot's arena has every fighter's model from its _ready; the room shows an enemy only once
// he is in sight, and his model made in that very frame (the whole character copied, his outfit baked or his body's pictures
// read, a graph of some fifty clips) stopped the picture of a weak phone just as he stepped round a corner. So every player
// of the ROSTER gets his model as soon as it names him: in the lobby and the PREP, at most one a frame, the player's own
// first, then who is in sight, then the rest; who joins later the same way. A model nobody sees yet is made whole (its glow
// and outline as it will be drawn), lies under the map for the one frame in which its animator starts, and is off then until
// the room shows its fighter; who is in sight before his turn is drawn with his model, a few frames later, never as a capsule.
// Once all are made, one a frame again: each gun's file read (a hidden model holds it for a moment; in a team match nobody
// is told an unseen one's gun) and the round's gun in the hands of those out of sight, in every round (a pick holds for two);
// where each has a gun of his own (a team match) the one he had in the round before: he keeps it unless he picks another.
// OwnReady and AllMade say how far that is: the cover over the join (OnlineCurtain) waits for them, so nobody sees the player's
// body in the one frame before its animator has run (spread arms, no gun), in another outfit than his, or the long frames in
// which the others are made.
// THE PLAYER'S OWN FIGHTER is a model too (player.gd's own, fighter.gd setup_fighter in the ROSTER's outfit, which the
// room has from the player's ticket): at MatchOwnFighter's place (YOUR STATE as the screen shows it), driven by YOUR STATE
// as fighter.gd drives the player's model:
//   the facing      player.gd facing_mode and _update_body_turn: the drawn body faces the aim ("aim": knocked, the
//                   victory pose, acting along the aim (MatchControls.ActsAlongAim: firing, ADS, the sniper's hold, an
//                   item in hand or thrown) or moving within FACE_RUN_DELAY s after it), where the stick runs ("run":
//                   run_turn, camera-relative) or keeps its facing while the camera goes round ("hold", standing
//                   still), turning at BODY_TURN_RATE and at most BODY_TURN_MAX; the held body's head toward the camera
//                   (aim_mod.twist, at most HEAD_FOLLOW); a new round faces the aim again (reset_for_round: face_aim);
//                   lying, the body faces as on its feet (the lying turn, Fighter._turn_prone, is the room's: BODIES)
//   the motion      update_locomotion with YOUR STATE's velocity in the drawn body's frame, its stance and floor, after
//                   sprint and aiming (YOUR STATE's); _set_model_aim with the look (the gun along the body when it is
//                   turned off the aim, the chest's bend fading with the turn)
//   the edges       fighter.gd's for the player: the take-off (on_jump and "jump" at -9 dB), the landing ("land",
//                   -9 dB), switch_weapon's play_swap and "weapon_draw" at -6 dB (the player's), the gun of a round or a
//                   pick at once, the heal's motion (a revive's too), a reload over the gun's time, a throw; its own
//                   steps (_footsteps: -12 dB heard to 40 m, at a run's pace from YOUR STATE's speed)
//   out and back    play_death once YOUR STATE says it is out; a new round's revive()
//   the victory     arena.gd / team_arena.gd _conclude: the match won (OnlineArenaView.VictoryCam), play_victory() once
//   out of the way  player.gd _update_fade: hidden while the sniper's scope is up, and with pixels left out of what is close to
//                   the camera or on the crosshair's line: PlayerCamera.UpdateFade's answer (Thinning), the offline match's
//                   own, for the view as this frame draws it (OnlineCamera's rig; Fade, in LateUpdate). Out, its fall is shown
// never outlined (the player is nobody's enemy on its own phone); its capsule (MatchSession.Me) not drawn under it.
// THE ORDER: after MatchSession (the client's frame, the capsules) and OnlineArenaView, before the models' own frame
// (CharacterModel animates at order 100); Fade after the frame's view (OnlineCamera's LateUpdate, order 5). Nothing is
// allocated per frame: a slot's place and model are made once, before the fight.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;

namespace WolfArena.Game.Online
{
    /// The other fighters of an online match as character models (see the file's head).
    [DefaultExecutionOrder(20)]
    public sealed class OnlineFighters : MonoBehaviour
    {
        /// remote_fighter.gd _physics_process: further than this from the place drawn before is a jump, not a run (m).
        public const float JUMP_M = 4f;
        /// apply_state: off the floor and this much higher than before is a take-off (m).
        public const double TAKE_OFF_M = 0.02;
        /// The landing's sound (apply_state) and a hand switched (switch_weapon, another fighter's), dB.
        public const double LAND_DB = -9.0, DRAW_DB = -10.0;
        /// fighter.gd RUN_SPEED and WALK_SPEED (m/s): the steps' pace, and a walk's quiet step under WALK_SPEED + 0.3.
        public const double RUN_SPEED = 4.05, WALK_SPEED = 1.85;
        /// _footsteps: no step under this horizontal speed (m/s); a step after this much of a run's pace (s), standing or lower.
        public const double STEP_SPEED = 1.4, STEP_STAND_S = 0.3, STEP_LOW_S = 0.5;
        /// _footsteps for anyone but the player: a run's step (dB, heard to m) and a walk's or a crouch's.
        public const double STEP_LOUD_DB = 1.0, STEP_LOUD_M = 48.0, STEP_QUIET_DB = -11.0, STEP_QUIET_M = 16.0;

        /// fighter.gd _footsteps for the player's own steps: dB, heard to m (soft: "your own steps stay soft").
        public const double OWN_STEP_DB = -12.0, OWN_STEP_M = 40.0;
        /// switch_weapon's "weapon_draw" for the player (another's is DRAW_DB); fighter.gd's take-off "jump".
        public const double OWN_DRAW_DB = -6.0, JUMP_DB = -9.0;

        /// A character model under `parent` wearing `bundle` (null: none, the capsule stays): the game's is the chars
        /// lane's CharacterModel.Create (fighter.gd setup_fighter: CharacterModel.new(), setup(bundle)); tests put their
        /// own (ResetSeams puts the game's back).
        public static Func<Transform, string, ICharacterModel> NewModel = GameModel;

        /// model.sprint and model.aiming, set before update_locomotion (ICharacterModel has neither): the game's sets
        /// CharacterModel.Locomotion's Sprint and Aiming.
        public static Action<ICharacterModel, bool, bool> Gait = GameGait;

        /// model.visible (player.gd _update_fade, the player's own model): the game's is CharacterModel.SetVisible.
        public static Action<ICharacterModel, bool> Visible = GameVisible;

        /// The game's seams again (a test that put its own calls this in its teardown).
        public static void ResetSeams()
        {
            NewModel = GameModel;
            Gait = GameGait;
            Visible = GameVisible;
        }

        static ICharacterModel GameModel(Transform parent, string bundle)
        {
            CharacterModel m = CharacterModel.Create(parent, bundle);
            FighterFootShade.Add(m);
            return m;
        }

        static void GameGait(ICharacterModel m, bool sprint, bool aiming)
        {
            if (m is CharacterModel c)
            {
                c.Locomotion.Sprint = sprint;
                c.Locomotion.Aiming = aiming;
            }
        }

        static void GameVisible(ICharacterModel m, bool on)
        {
            if (m is CharacterModel c)
                c.SetVisible(on);
        }

        /// Another's drawn body: over this horizontal speed (m/s) he runs and faces the way he goes, until he is slower than this;
        /// standing he is never drawn farther than this off his aim (rad: a third of a half turn), and with more than this between
        /// the two his shots leave from the aim and not from his gun.
        public const double RUNS_AT = 0.3, STANDS_AT = 0.15, STAND_OFF = Math.PI / 3.0, TURNED_AWAY = 0.35;
        /// For so long (s) after a shot of another's his FIRE counts as held: on his own phone he turns to his aim fast while it is.
        const double FIRE_HELD = 0.12;

        /// The match's view: its Session (the room's word, the capsules) and its fighters (their models).
        public OnlineArenaView Arena;

        const int Ids = 256;

        /// Where a model lies in the frame it is made in, with nobody to see it (Effects.WarmUp's place, under the map).
        public static readonly Vector3 OutOfSight = new Vector3(0f, -50f, 0f);

        // one slot's model and what it last showed (remote_fighter.gd's _net_* state)
        sealed class Puppet
        {
            public Transform Place;
            public ICharacterModel Model;
            public string Bundle;
            public bool NoModel;                // NewModel gave none for Bundle
            public MeshRenderer Capsule;        // MatchSession's, not drawn while the model is
            public int Drawn;
            public bool Shown;
            public int Waking;                  // the frame (stamp) it was made in, out of sight; 0: off or shown since
            public int Held = -1;               // the gun put in its hands out of sight (-1: what Weapon says)
            public bool Dead;
            public int Round = -1;
            public int Weapon = -1;             // the weapon index in its hands (-1: none yet)
            public int Gun = -1;                // the round's gun as last seen in its hands (-1: none yet)
            public bool Floor = true;           // _net_floor
            public double Y = double.PositiveInfinity;   // _net_y
            public bool Heal;                   // _net_heal
            public bool Reload, Throw;
            public bool HasLast;
            public double LastX, LastY, LastZ;
            public bool Outlined, OutlineSet;
            public bool Lies;                   // another's, lying when it was drawn last (LeanOnFloor)
            public Slope Slope;
            public bool Hidden;                 // the player's own: hidden in the scope or at the camera (Fade)
            public bool Victory;                // the player's own: play_victory() played this round
            public int Emote = Emotes.None;     // another's emote on its way to his figure (PlayEmote)
            public float EmoteLeft;             // how much longer it waits for him to stand, s

            // another's facing (Face): the drawn body's turn off his aim and the head's after it, the aim the frame before (NaN:
            // none), s since he aimed, shot or threw and since his last shot, how long shots in a row keep him on his aim, his
            // shots told so far, the yaw he was drawn at; Fresh: he has just come into sight, nobody has seen him turn
            public double Turn, Twist, Aim = double.NaN, SinceAim = 99.0, SinceShot = 99.0, Row, Faces;
            public double Vx, Vz;               // (how he goes over the floor, smoothed)
            public int Shots;
            public bool Fresh = true, Runs;
        }

        // the slope a lying body is on (fighter.gd): _floor_n, the floor under it, smoothed (Godot space; zero: none yet, level);
        // _prone_tilt and _tilt_drawn, its lean on it and the lean as drawn (x and z)
        struct Slope
        {
            public Vector3 FloorN;
            public Vector2 Lean, Drawn;
        }

        readonly Puppet[] puppets = new Puppet[Ids];
        int gunsRead;                           // the guns a hidden model has held (their files are read)

        // one slot's steps (fighter.gd _step_timer, and where it was drawn last), kept with or without a model
        struct Pace
        {
            public int Drawn;
            public bool Has;
            public double X, Y, Z;
            public double Timer;
        }

        readonly Pace[] paces = new Pace[Ids];
        static readonly string[] StepSounds = { "footstep_1", "footstep_2", "footstep_3", "footstep_4" };
        int stamp;
        GameState watched;
        Action onSettings;

        // the outfit drawn for a slot whose ROSTER outfit is empty (pick_bot_bundle, once a slot)
        readonly string[] drawnOutfit = new string[Ids];
        readonly Pcg32 rng = new Pcg32();

        // the player's own fighter: player.gd's facing (body_turn, _turn_aim, _since_aim), the head's turn (aim_mod.twist),
        // its steps' pace (_step_timer) and the slot it plays (a new one starts them again)
        int ownSlot = -1;
        double bodyTurn, turnAim = double.PositiveInfinity, sinceAim = 99.0, twist, ownStepTimer;
        // the player's own lying body (fighter.gd): prone_yaw, the way it lies (NaN: on its feet), and its slope
        double lieYaw = double.NaN;
        Slope slope;
        MeshRenderer ownCapsule;
        Transform ownCapsuleOf;

        // fighter.gd's sounds of the player's own reload and med kit, off YOUR STATE
        readonly OnlineOwnSounds ownSounds = new OnlineOwnSounds();

        int ownDressed;                         // frames in a row the player's own body was drawn as he is (2: enough)

        /// The player's own body can be shown: his model was drawn in the ROSTER's outfit in the frame before this one too (so its
        /// animator has run), or its capsule where there is no model to wait for.
        public bool OwnReady => ownDressed > 1;

        /// Nothing is left to be made ahead of the fight (MADE BEFORE THE FIGHT): the newest frame had no such work.
        public bool AllMade { get; private set; }

        /// Whether the player's own med kit's loop plays (fighter.gd: is_instance_valid(_heal_sound)).
        public bool HealSoundPlaying => ownSounds.HealSoundPlaying;
        /// Whether the player's own reload is heard (tests).
        public bool ReloadSoundPlaying => ownSounds.ReloadSoundPlaying;

        // team_arena.gd _update_shadow_cut: the far fighters' shadows at LOW and MEDIUM (the offline team match's own)
        readonly ShadowCut shadowCut = new ShadowCut(Ids);

        /// Whether the shadow of the fighter in `slot` is cut now (team_arena.gd _shadow_cut).
        public bool ShadowCutOf(int slot) => shadowCut.IsCut(slot);

        /// player.gd body_turn of the player's own model now (the drawn yaw is the aim's plus this, Godot radians).
        public double OwnBodyTurn => bodyTurn;
        /// The player's own lying body's lean on a slope as drawn (fighter.gd _tilt_drawn), radians.
        public Vector2 OwnLean => slope.Drawn;

        /// player.gd's aim_mod.twist of the player's own model now (the held body's head toward the camera, radians).
        public double OwnTwist => twist;

        /// player.gd facing_mode() of the player's own model at its last frame: "aim", "run", "hold" or "" (out).
        public string OwnFacing { get; private set; } = "";

        void Awake() => rng.Randomize();

        /// The model drawn for slot `slot` (null: none, its capsule is the body).
        public ICharacterModel ModelOf(int slot) => (uint)slot < Ids && puppets[slot] != null ? puppets[slot].Model : null;

        /// The place slot `slot`'s model is under (null: none made).
        public Transform PlaceOf(int slot) => (uint)slot < Ids && puppets[slot] != null ? puppets[slot].Place : null;

        void Update() => Step(Time.deltaTime);

        void LateUpdate() => Fade();

        /// player.gd _update_fade for the player's own model, on the view this frame draws (LateUpdate's; the tests call it):
        /// hidden in the sniper's scope; close to the camera, or on the crosshair's line, with pixels of it left out, as offline
        /// (Player.Draw); out of the round, the fall is shown.
        public void Fade()
        {
            ThinOthers(Arena != null && Arena.Controls != null && Arena.Controls.Eye != null ? Arena.Controls.Eye.Rig : null);
            Puppet p = ownSlot >= 0 ? puppets[ownSlot] : null;
            MatchSession session = Arena != null ? Arena.Session : null;
            MatchClient client = session != null ? session.Client : null;
            if (p == null || p.Model == null || !p.Shown || client == null || !client.Own.Has)
                return;
            bool alive = client.Own.Me.Alive;
            MatchControls controls = Arena.Controls;
            PlayerCamera rig = controls != null && controls.Eye != null ? controls.Eye.Rig : null;
            bool gone = controls != null && controls.IsScoped();
            if (rig != null)
            {
                Vector3 head = HitZone.CentreOnModel(p.Model, HitZone.HeadIndex);
                gone = rig.UpdateFade(head, alive && rig.ShoulderIn && HitZone.CoversCrosshair(p.Model, rig.Camera.transform, head,
                    rig.Own.OnLine > 0f ? 2f * Player.COVER_GAP : Player.COVER_GAP), p.Model);
            }
            gone &= alive;                      // (fighter.gd die: the sight is down)
            if (!gone && rig != null && p.Model is CharacterModel own)
                own.SetThinned(rig.Own);
            if (gone == p.Hidden)
                return;
            p.Hidden = gone;
            Visible?.Invoke(p.Model, !gone);
        }

        bool othersThinned;                         // the last frame's view was one of who watches

        // while the player watches: the men near the lens, as offline (Player.ThinOthers)
        void ThinOthers(PlayerCamera rig)
        {
            if (rig == null || !rig.OutView && !othersThinned)
                return;
            othersThinned = rig.OutView;
            for (int s = 0; s < Ids; s++)
                if (s != ownSlot && puppets[s] != null && puppets[s].Shown && puppets[s].Model is CharacterModel man)
                    rig.ThinWatched(man);
        }

        /// One frame of `delta` seconds (Update's; the tests call it): every other fighter the room shows now, and the
        /// ones it no longer sends put away.
        public void Step(float delta)
        {
            Watch();
            stamp++;
            MatchSession session = Arena != null ? Arena.Session : null;
            MatchClient client = session != null ? session.Client : null;
            bool dressed = false;
            AllMade = false;
            if (client != null && client.View.HasWelcome)
            {
                MatchView view = client.View;
                int round = view.HasRound ? view.Round.Round : 0;
                MatchOthers drawn = client.Others;
                AllMade = NewModel == null || !Make(view, drawn, round);
                for (int i = 0; i < drawn.Count; i++)
                {
                    ref readonly MatchShownFighter f = ref drawn[i];
                    Steps(view, in f, delta);
                    Drive(view, session, in f, round, delta);
                }
                DriveOwn(view, session, round, delta);
                dressed = OwnDressed(view, client.Own);
                ownSounds.Step(client, round, delta);
                if (view.TeamMode)
                    CutShadows(view.Slot, delta);
            }
            else
                ownSounds.Quiet();
            ownDressed = dressed ? Math.Min(ownDressed + 1, 2) : 0;
            for (int s = 0; s < Ids; s++)
            {
                if (paces[s].Drawn != stamp)
                    paces[s].Has = false;
                Puppet p = puppets[s];
                if (p == null)
                    continue;
                if (p.Shown && p.Drawn != stamp)
                    PutAway(p);
                else if (p.Waking != 0 && p.Waking != stamp)
                    Sleep(p);
            }
        }

        // ------------------------------------------------------------------ before the fight

        // one piece of a frame's work ahead of the fight (MADE BEFORE THE FIGHT): a missing model, or a new outfit on one;
        // when none is missing a gun's file, then the round's gun in the hands of a fighter out of sight. Whether there was one
        bool Make(MatchView view, MatchOthers drawn, int round)
        {
            int me = view.Slot;
            // (not before the ROSTER names him: it says what he wears)
            if ((uint)me < Ids && (view.HasMe || view.TryGetPlayer(me, out _)) && Lacks(view, me))
            {
                Dress(view, me);
                return true;
            }
            for (int i = 0; i < drawn.Count; i++)
            {
                int slot = drawn[i].Slot;
                if (slot != me && Lacks(view, slot))
                {
                    Dress(view, slot);
                    return true;
                }
            }
            Puppet hidden = null, unarmed = null;
            int gun = view.HasRound ? view.Round.Gun : MatchProtocol.None, arm = -1;
            for (int i = 0; i < view.RosterCount; i++)
            {
                ref readonly MatchRosterPlayer r = ref view.Player(i);
                int slot = r.Slot;
                if ((r.Flags & RosterFlags.Left) != 0)
                    continue;
                if (Lacks(view, slot))
                {
                    Dress(view, slot);
                    return true;
                }
                Puppet p = puppets[slot];
                if (slot == me || p.Model == null || p.Shown || p.Drawn == stamp)
                    continue;
                hidden ??= p;
                int his = IsGun(gun) || !view.TeamMode ? gun : p.Gun;
                if (unarmed == null && IsGun(his) && p.Held != his && (p.Gun != his || p.Round != round))
                {
                    unarmed = p;
                    arm = his;
                }
            }
            if (hidden == null)
                return false;
            for (int w = 0; w <= OnlineGuns.SidearmIndex; w++)
            {
                if ((gunsRead & (1 << w)) != 0)
                    continue;
                gunsRead |= 1 << w;
                Hold(hidden, w, round);
                return true;
            }
            if (unarmed == null)
                return false;
            Hold(unarmed, arm, round);
            return true;
        }

        // whether a slot has no model yet, or one in another outfit than the ROSTER's
        bool Lacks(MatchView view, int slot)
        {
            Puppet p = puppets[slot];
            return p == null || !string.Equals(BundleOf(view, slot), p.Bundle, StringComparison.Ordinal);
        }

        // whether this frame drew the player's own body as he is (OwnReady): YOUR STATE read, the ROSTER's word on what he wears,
        // and his model in it; a body without a model (its capsule is the body) waits for nothing more
        bool OwnDressed(MatchView view, MatchOwnFighter own)
        {
            int me = view.Slot;
            if (!own.Has || (uint)me >= Ids || !view.TryGetPlayer(me, out _))
                return false;
            Puppet p = puppets[me];
            if (NewModel == null || (p != null && p.NoModel))
                return true;
            return p != null && p.Model != null && p.Shown && p.Drawn == stamp && !Lacks(view, me);
        }

        // gun `w` in the hands of a model out of sight; what it held before is forgotten (Hands takes it from here when he is
        // seen), and in a new round it is on its feet again first (reset_for_round)
        static void Hold(Puppet p, int w, int round)
        {
            if (p.Round >= 0 && p.Round != round)
            {
                p.Round = round;
                Revive(p);
            }
            Equip(p.Model, OnlineGuns.Of(w).Model);
            p.Held = w;
            p.Weapon = -1;
            p.Gun = -1;
        }

        // the frame it was made in is over and nobody has seen it: off until the room shows its fighter
        static void Sleep(Puppet p)
        {
            p.Waking = 0;
            if (!p.Shown)
                p.Place.gameObject.SetActive(false);
        }

        // _update_shadow_cut (ShadowCut) over the other fighters' models, from the match's camera
        void CutShadows(int me, float delta)
        {
            if (!shadowCut.Due(delta))
                return;
            Camera view = Arena.Controls != null ? Arena.Controls.ViewCamera : null;
            OnlineFighterView own = view == null ? Arena.FighterAt(me) : null;
            if (view == null && own == null)
                return;
            Vector3 eye = view != null ? view.transform.position : own.Position;
            bool wanted = ShadowCut.Wanted;
            for (int s = 0; s < Ids; s++)
            {
                Puppet p = puppets[s];
                if (p != null && s != me && p.Model != null)
                    shadowCut.Look(s, p.Place, p.Place.position, eye, wanted);
            }
        }

        // remote_fighter.gd apply_state and _physics_process for one fighter drawn now
        void Drive(MatchView view, MatchSession session, in MatchShownFighter f, int round, float delta)
        {
            int slot = f.Slot;
            if (slot == view.Slot)
                return;
            Puppet p = puppets[slot];
            if (p == null)
            {
                if (NewModel == null)
                    return;                     // (no models: MatchSession's capsules are the bodies)
                p = puppets[slot] = new Puppet();
            }
            p.Drawn = stamp;
            ICharacterModel m = p.Model;
            if (m == null && p.NoModel)
                return;                         // (the character's GLB missing: the same)
            if (p.Capsule == null)
            {
                Transform capsule = session.OtherOf(slot);
                if (capsule != null)
                    p.Capsule = capsule.GetComponent<MeshRenderer>();
            }
            if (p.Capsule != null && p.Capsule.enabled)
                p.Capsule.enabled = false;
            if (m == null)
                return;                         // (his model is made in one of the next frames, and he is drawn with it: Make)
            bool seen = p.Shown;                // (in the frame before this one too)
            Show(p, slot);
            Vector3 feet = GodotSpace.ToUnity(new GVec3((float)f.X, (float)f.Y, (float)f.Z));
            Outline(view, p, slot);

            // a new round (reset_for_round), out (die), back alive
            bool dead = f.Dead;
            if (round != p.Round)
            {
                bool first = p.Round < 0;
                p.Round = round;
                if (!first && !dead)
                    Revive(p);
            }
            if (p.Dead && !dead)
                Revive(p);
            if (!dead || !seen)
                LeanOnFloor(p, in f, feet, seen, delta);
            double vx = 0, vz = 0;
            if (!dead)
            {
                p.Fresh |= !seen;
                bool ran = Ran(p, in f, delta, out vx, out vz);
                Face(p, in f, ran, vx, vz, delta);
            }
            if (!dead || !seen)
                p.Faces = f.Yaw + (dead ? 0.0 : p.Turn);
            p.Place.SetPositionAndRotation(feet, Facing(p.Faces, p.Slope.Drawn));
            if (dead)
            {
                if (!p.Dead)
                {
                    p.Dead = true;
                    m.PlayDeath();
                }
                p.HasLast = false;
                return;                         // (_physics_process: not alive, nothing more: it lies as it fell)
            }

            // the hand: a new gun (set_loadout), the round's first hand (await_pick: the fists), a switch (switch_weapon)
            int w = f.Weapon;
            Hands(p, m, w, f.Knocked, feet, DRAW_DB);

            // the floor: the landing's sound, the take-off
            bool onFloor = (f.Flags & OtherFlags.OnFloor) != 0;
            if (onFloor && !p.Floor)
                PlayAt("land", feet, LAND_DB);
            else if (p.Floor && !onFloor && f.Y > p.Y + TAKE_OFF_M)
                m.OnJump();
            p.Floor = onFloor;
            p.Y = f.Y;

            // the heal's motion (a revive's too), a reload, a throw
            bool heal = (f.Flags & (OtherFlags.Healing | OtherFlags.Reviving)) != 0;
            if (heal != p.Heal)
            {
                p.Heal = heal;
                m.PlayHeal(heal);
            }
            bool reload = (f.Flags & OtherFlags.Reloading) != 0;
            if (reload && !p.Reload)
            {
                OnlineGun held = OnlineGuns.Of(w);
                if (held != null && !held.Infinite)
                    m.PlayReload((float)held.Reload, held.ReloadOver((f.Flags & OtherFlags.RoundsLeft) != 0));
            }
            else if (p.Reload && !reload && f.Knocked)
                m.StopReload();                 // (knocked down while he loaded: FighterBase.Knock)
            p.Reload = reload;
            bool thrown = (f.Flags & OtherFlags.Throwing) != 0;
            if (thrown && !p.Throw)
                m.PlayThrow();
            p.Throw = thrown;

            // the run: the velocity in the body's frame, the aim
            if (m is CharacterModel cm)
            {
                cm.Twist = p.Twist;
                cm.ZonesTurn = p.Turn;          // (the room has his hit zones along his aim)
            }
            Gait?.Invoke(m, (f.Flags & OtherFlags.Sprinting) != 0, (f.Flags & OtherFlags.Ads) != 0);
            m.UpdateLocomotion(LocalVelocity(vx, vz, p.Faces), (int)f.Stance, onFloor, delta);
            AimOff(m, f.Yaw, f.Pitch, p.Turn);
            if (p.Emote != Emotes.None)
            {
                p.EmoteLeft -= delta;
                if (m.PlayEmote(p.Emote) || p.EmoteLeft <= 0f)
                    p.Emote = Emotes.None;
            }
        }

        // how fast he goes over the floor since the frame before (m/s, Godot's x and z). False: not known (he was not drawn, a
        // jump of more than JUMP_M, a move the room made)
        static bool Ran(Puppet p, in MatchShownFighter f, float delta, out double vx, out double vz)
        {
            vx = vz = 0;
            bool known = false;
            if (p.HasLast && delta > 0f && (f.Flags & OtherFlags.MovedByRoom) == 0)
            {
                double dx = f.X - p.LastX, dy = f.Y - p.LastY, dz = f.Z - p.LastZ;
                if (dx * dx + dy * dy + dz * dz <= JUMP_M * JUMP_M)
                {
                    vx = dx / delta;
                    vz = dz / delta;
                    known = true;
                }
            }
            p.HasLast = true;
            p.LastX = f.X;
            p.LastY = f.Y;
            p.LastZ = f.Z;
            return known;
        }

        // another's facing, as his own phone has it (FacingMode; see the file's head): the turn of his drawn body off his aim. In
        // the first frame that knows how he runs he faces that way at once: nobody saw him before
        void Face(Puppet p, in MatchShownFighter f, bool ran, double vx, double vz, double delta)
        {
            OnlineFighterView who = Arena != null ? Arena.FighterAt(f.Slot) : null;
            bool told = who != null && who.Shots != p.Shots, shot = f.Fired || told;
            p.SinceShot += delta;
            if (told)
            {
                // (shots in a row from a slow gun: he does not turn away and back between two)
                p.Shots = who.Shots;
                p.Row = CharacterLocomotion.InARow(p.SinceShot);
                p.SinceShot = 0.0;
            }
            bool acts = shot || p.SinceShot < FIRE_HELD || (f.Flags & (OtherFlags.Ads | OtherFlags.Throwing)) != 0;
            double k = p.Fresh ? 1.0 : 1.0 - Math.Exp(-25.0 * delta), least = p.Runs ? STANDS_AT : RUNS_AT;
            p.Vx += (vx - p.Vx) * k;
            p.Vz += (vz - p.Vz) * k;
            p.Runs = p.Vx * p.Vx + p.Vz * p.Vz > least * least;
            bool aims = f.Knocked || f.Stance == MatchStance.Prone || (f.Flags & (OtherFlags.Healing | OtherFlags.Reviving)) != 0;
            string mode = FacingMode(true, aims, false, acts, p.Runs, p.SinceShot < p.Row ? 0.0 : p.SinceAim);
            p.SinceAim = acts ? 0.0 : p.SinceAim + delta;
            if (mode != "aim" && !double.IsNaN(p.Aim))
                p.Turn = GMath.Wrapf(p.Turn - GMath.Wrapf(f.Yaw - p.Aim, -Math.PI, Math.PI), -Math.PI, Math.PI);
            p.Aim = f.Yaw;
            double goal = mode == "run" ? GMath.Wrapf(Math.Atan2(-p.Vx, -p.Vz) - f.Yaw, -Math.PI, Math.PI)
                : mode == "hold" ? GMath.Clampf(p.Turn, -STAND_OFF, STAND_OFF) : 0.0;
            p.Turn = p.Fresh ? goal : Turned(p.Turn, goal, acts, delta);
            p.Fresh &= !ran;
            double want = mode == "hold" ? GMath.Clampf(-p.Turn, -Player.HEAD_FOLLOW, Player.HEAD_FOLLOW) : 0.0;
            p.Twist = GMath.Lerp(p.Twist, want, 1.0 - Math.Exp(-6.0 * delta));
            if (who != null)
                who.TurnedAway = Math.Abs(p.Turn) > TURNED_AWAY;
        }

        // player.gd _update_body_turn's way to `goal` for a body turned by `turn` off the aim (rad): BODY_TURN_RATE, at most
        // BODY_TURN_MAX rad/s; for a shot, the sight or an item as fast as the model comes round in practice (ComesRound)
        static double Turned(double turn, double goal, bool acts, double delta)
        {
            double left = GMath.Wrapf(goal - turn, -Math.PI, Math.PI);
            double step = acts ? left : left * (1.0 - Math.Exp(-Player.BODY_TURN_RATE * delta));
            double most = (acts ? CharacterModel.ComesRound : Player.BODY_TURN_MAX) * delta;
            turn = GMath.Wrapf(turn + GMath.Clampf(step, -most, most), -Math.PI, Math.PI);
            return Math.Abs(GMath.Wrapf(goal - turn, -Math.PI, Math.PI)) < 0.003 ? goal : turn;
        }

        const float EMOTE_WAIT_S = 0.8f;        // (he is drawn a little later than he is, and gets up from a crouch for it)

        /// Another player of the match, on slot `slot`, makes emote `e` (Emotes.None: he stops the one that goes on): it plays on
        /// his figure as soon as that stands, and whatever he does ends it (CharacterModel.EmoteFits). One not drawn makes none.
        public void PlayEmote(int slot, int e)
        {
            Puppet p = (uint)slot < Ids && slot != ownSlot ? puppets[slot] : null;
            if (p == null || p.Model == null)
                return;
            p.Emote = Emotes.Known(e) ? e : Emotes.None;
            p.EmoteLeft = EMOTE_WAIT_S;
            if (p.Emote == Emotes.None)
                p.Model.EndEmote();
        }

        // remote_fighter.gd _lean_on_floor and fighter.gd _draw_offsets: another's lying body leans with the slope it is on. The
        // room sends no lean: the floor's normal comes from a short ray down at its feet, while it lies on the floor. Lying
        // down it takes the slope's lean whole (set_stance's plan), drawn eased; who comes into sight lying (`seen` false: not
        // drawn the frame before) is drawn along the slope at once.
        static void LeanOnFloor(Puppet p, in MatchShownFighter f, Vector3 feet, bool seen, float delta)
        {
            bool prone = f.Stance == MatchStance.Prone;
            if (!prone && (!seen || p.Slope.Drawn == Vector2.zero))
            {
                p.Slope = default;
                p.Lies = false;
                return;
            }
            Vector3 n = Vector3.up;
            if (prone && (f.Flags & OtherFlags.OnFloor) != 0 && Physics.Raycast(feet + Vector3.up * 0.4f, Vector3.down,
                    out RaycastHit hit, 0.8f, 1 << Layers.World, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.1f)
            {
                GVec3 up = GodotSpace.ToGodot(hit.normal);
                n = new Vector3(up.x, up.y, up.z);
            }
            if (prone && (!p.Lies || !seen))
            {
                p.Slope.FloorN = n;
                p.Slope.Lean = LeanFor(f.Yaw, n);
            }
            p.Lies = prone;
            Lean(ref p.Slope, prone, f.Yaw, n, delta);
            if (!seen)
                p.Slope.Drawn = p.Slope.Lean;
        }

        // the hand of a fighter drawn now (fighter.gd set_loadout, await_pick, switch_weapon): a new gun of the round or a
        // pick in the hands at once, the round's first hand of fists as empty_hands, a switch as play_swap over the
        // weapon's equip time with "weapon_draw" at `drawDb` (never while knocked: once it is up)
        // (a model given its gun out of sight has it already: Hold)
        static void Hands(Puppet p, ICharacterModel m, int w, bool knocked, Vector3 feet, double drawDb)
        {
            if (w == p.Weapon)
                return;
            OnlineGun gun = OnlineGuns.Of(w);
            if (gun == null)
                p.Weapon = w;
            else if (IsGun(w) && w != p.Gun)
            {
                if (w != p.Held)
                    Equip(m, gun.Model);
                p.Held = -1;
                p.Gun = w;
                p.Weapon = w;
            }
            else if (p.Weapon < 0)
            {
                if (gun.Melee)
                    m.EmptyHands();
                else if (w != p.Held)
                    Equip(m, gun.Model);
                p.Held = -1;
                p.Weapon = w;
            }
            else if (!knocked)
            {
                Swap(m, gun.Model, (float)gun.Equip);
                PlayAt("weapon_draw", feet, drawDb);
                p.Weapon = w;
            }
        }

        // ------------------------------------------------------------------ the player's own fighter

        // fighter.gd's _physics_process and player.gd's _process for the player's own model (see the file's head), from
        // YOUR STATE as MatchOwnFighter shows it and the player's look (Wish)
        void DriveOwn(MatchView view, MatchSession session, int round, float delta)
        {
            MatchOwnFighter own = session.Client.Own;
            int slot = view.Slot;
            if ((uint)slot >= Ids || !own.Has)
                return;                         // (nothing to show: put away with the slots not drawn)
            if (slot != ownSlot)
            {
                ownSlot = slot;
                FaceAim();
                sinceAim = Player.FACE_RUN_DELAY;
                ownStepTimer = 0;
            }
            Puppet p = puppets[slot];
            ICharacterModel m = p?.Model;
            if (m == null)
                return;                         // (none: its capsule is the body; the player's own is the first made)
            p.Drawn = stamp;
            HideOwnCapsule(session);
            Show(p, slot);
            ref readonly MatchSelf me = ref own.Me;
            Vector3 feet = GodotSpace.ToUnity(new GVec3((float)own.X, (float)own.Y, (float)own.Z));
            Outline(view, p, slot);
            double aimYaw = session.Wish.Yaw, aimPitch = session.Wish.Pitch;

            // a new round (reset_for_round: revive(), face_aim, the victory pose over), out (die), back alive
            bool dead = !me.Alive;
            if (round != p.Round)
            {
                bool first = p.Round < 0;
                p.Round = round;
                p.Victory = false;
                FaceAim();
                sinceAim = Player.FACE_RUN_DELAY;
                if (!first && !dead)
                    Revive(p);
            }
            if (dead)
            {
                OwnFacing = "";
                p.Place.position = feet;        // (the fall plays where the body faced: no turn)
                if (!p.Dead)
                {
                    p.Dead = true;
                    m.PlayDeath();
                }
                return;
            }
            if (p.Dead)
                Revive(p);

            // the hand in YOUR STATE's kit: the round's gun (none yet: the fists, await_pick), the fists, the sidearm
            Hands(p, m, OwnWeapon(in me), me.Knocked, feet, OWN_DRAW_DB);

            // the floor: the take-off (on_jump and its sound), the landing's sound; the movement as drawn
            // (MatchOwnFighter's: the prediction's, else YOUR STATE's)
            bool onFloor = own.OnFloor;
            if (onFloor && !p.Floor)
                PlayAt("land", feet, LAND_DB);
            else if (p.Floor && !onFloor && own.Vy > 0)
            {
                m.OnJump();
                PlayAt("jump", feet, JUMP_DB);
            }
            p.Floor = onFloor;
            p.Y = me.Y;

            // the heal's motion (a revive's too), a reload, a throw
            bool heal = me.Healing || (me.ReviveS > 0 && !me.Knocked && me.Partner != MatchProtocol.None);
            if (heal != p.Heal)
            {
                p.Heal = heal;
                m.PlayHeal(heal);
            }
            bool reload = me.Reloading;
            if (reload && !p.Reload)
            {
                OnlineGun held = OnlineGuns.Of(p.Weapon);
                if (held != null && !held.Infinite)
                    m.PlayReload((float)held.Reload, held.ReloadOver((me.Hand == MatchKit.Side ? me.SideMag : me.GunMag) > 0));
            }
            else if (p.Reload && !reload && me.Knocked)
                m.StopReload();
            p.Reload = reload;
            bool thrown = me.ThrowS > 0;
            if (thrown && !p.Throw)
                m.PlayThrow();
            p.Throw = thrown;

            // the facing, the body drawn at the aim's yaw and body_turn, the steps, the run, the aim
            bool victory = Arena != null && Arena.VictoryCam;
            Lie(own, aimYaw, delta);
            UpdateBodyTurn(delta, aimYaw, me.Knocked, victory, m);
            double drawnYaw = aimYaw + bodyTurn;
            p.Place.SetPositionAndRotation(feet, Facing(drawnYaw, slope.Drawn));
            OwnSteps(own, feet, delta);
            Gait?.Invoke(m, own.Sprinting, own.Ads);
            m.UpdateLocomotion(LocalVelocity(own.Vx, own.Vz, drawnYaw), (int)own.Stance, onFloor, delta);
            OwnAim(m, aimYaw, aimPitch);

            // arena.gd _conclude: the match won, the victory pose (once)
            if (victory && !p.Victory)
            {
                p.Victory = true;
                m.PlayVictory();
            }
        }

        // YOUR STATE's hand as a weapon index (OnlineGuns): the kit's gun (none yet: the fists), the fists, the sidearm
        static int OwnWeapon(in MatchSelf me)
        {
            switch (me.Hand)
            {
                case MatchKit.Fists:
                    return OnlineGuns.FistsIndex;
                case MatchKit.Side:
                    return OnlineGuns.SidearmIndex;
                default:
                    return me.Gun == MatchProtocol.None ? OnlineGuns.FistsIndex : me.Gun;
            }
        }

        // MatchSession's capsule of the player is not drawn while its model is (found once, kept)
        void HideOwnCapsule(MatchSession session)
        {
            Transform t = session.Me;
            if (t == null)
                return;
            if (!ReferenceEquals(t, ownCapsuleOf))
            {
                ownCapsuleOf = t;
                ownCapsule = t.GetComponent<MeshRenderer>();
            }
            if (ownCapsule != null && ownCapsule.enabled)
                ownCapsule.enabled = false;
        }

        // player.gd face_aim's facing: body_turn 0, the aim turned to now
        void FaceAim()
        {
            bodyTurn = 0.0;
            turnAim = double.PositiveInfinity;
            twist = 0.0;
            lieYaw = double.NaN;
            slope.Lean = slope.Drawn = Vector2.zero;
        }

        /// The way the player's own lying body lies after `delta` s, from the way it lay (`lay`; NaN: it lies down now, along
        /// its aim, as the room lays it): the prediction's (MatchPrediction.BodyYaw, the room's bodies.js turnProne) while
        /// it runs, else turned to the aim at PRONE_TURN_RATE here.
        public static double LieYaw(double lay, double aimYaw, bool predicted, double bodyYaw, double delta)
        {
            if (predicted)
                return bodyYaw;
            if (double.IsNaN(lay))
                return aimYaw;
            double most = FighterBodies.PRONE_TURN_RATE * delta;
            return GMath.Wrapf(lay + GMath.Clampf(GMath.Wrapf(aimYaw - lay, -Math.PI, Math.PI), -most, most), -Math.PI, Math.PI);
        }

        // the player's own lying body: the way it lies (LieYaw: the room turns it at PRONE_TURN_RATE and shoots at it so),
        // and fighter.gd _update_lean and _draw_offsets, its lean on the floor under it, eased in and out
        void Lie(MatchOwnFighter own, double aimYaw, float delta)
        {
            bool prone = own.Stance == MatchStance.Prone;
            bool predicted = own.Predicted;
            lieYaw = prone ? LieYaw(lieYaw, aimYaw, predicted, predicted ? own.Prediction.BodyYaw : 0.0, delta) : double.NaN;
            Vector3 n = Vector3.up;
            if (own.OnFloor)
            {
                if (predicted)
                {
                    GVec3 f = own.Prediction.State.FloorNormal;
                    n = new Vector3(f.x, f.y, f.z);
                }
                else
                {
                    ref readonly MatchSelf me = ref own.Me;
                    n = new Vector3((float)me.FloorNx, (float)me.FloorNy, (float)me.FloorNz);
                }
                if (n.sqrMagnitude < 0.25f)
                    n = Vector3.up;             // (none told)
            }
            Lean(ref slope, prone, lieYaw, n, delta);
        }

        // fighter.gd _update_lean and _draw_offsets: the lean of a body lying along `yaw` on a floor of normal `n` (Godot
        // space), at most 2 rad/s, and the drawn lean eased after it; off prone upright, eased too
        static void Lean(ref Slope s, bool prone, double yaw, Vector3 n, float delta)
        {
            s.FloorN = Vector3.LerpUnclamped(s.FloorN == Vector3.zero ? Vector3.up : s.FloorN, n,
                (float)(1.0 - Math.Exp(-12.0 * delta))).normalized;
            Vector2 want = Vector2.zero;
            if (prone)
            {
                want = LeanFor(yaw, s.FloorN);
                if (Vector2.Distance(want, s.Lean) >= 0.002f)
                    s.Lean = Vector2.MoveTowards(s.Lean, want, 2f * delta);
                want = s.Lean;
            }
            else
                s.Lean = Vector2.zero;
            if (want != s.Drawn)
                s.Drawn = Vector2.Distance(s.Drawn, want) > 0.001f
                    ? Vector2.LerpUnclamped(s.Drawn, want, (float)(1.0 - Math.Exp(-8.0 * delta))) : want;
        }

        // _tilt_for's x and z: the lean that lays a body along `yaw` on a floor of normal `n` (Godot space)
        static Vector2 LeanFor(double yaw, Vector3 n)
        {
            GVec3 t = FighterBodies.TiltFor(yaw, new GVec3(n.x, n.y, n.z));
            return new Vector2(t.x, t.z);
        }

        // the drawn body turned to `yaw` and leaning (FighterBase.DrawnBodyRotation)
        static Quaternion Facing(double yaw, Vector2 lean) =>
            Quaternion.Euler(-lean.x * Mathf.Rad2Deg, GodotSpace.YawToUnityDeg((float)yaw), lean.y * Mathf.Rad2Deg);

        // fighter.gd prone_twist(): lying, how far the chest and the gun turn off the body toward the aim
        double ProneTwist() => double.IsNaN(lieYaw) ? 0.0
            : GMath.Clampf(-bodyTurn, -FighterBodies.PRONE_FIRE_CONE, FighterBodies.PRONE_FIRE_CONE);

        /// player.gd facing_mode() for the player's own fighter: "" out, "aim" knocked, in the victory pose, acting along
        /// the aim or moving within FACE_RUN_DELAY s of it, "run" moving, else "hold".
        public static string FacingMode(bool alive, bool knocked, bool victory, bool actsAlongAim, bool stickMoves, double sinceAim)
        {
            if (!alive)
                return "";
            if (knocked || victory || actsAlongAim || (stickMoves && sinceAim < Player.FACE_RUN_DELAY))
                return "aim";
            return stickMoves ? "run" : "hold";
        }

        // player.gd _update_body_turn(delta) for the player's own model (Player.UpdateBodyTurn's rule, on the online
        // controls): holding, the aim's turn since the last frame goes into body_turn; otherwise body_turn goes to its
        // goal (0, or run_turn() running) at BODY_TURN_RATE, at most BODY_TURN_MAX rad/s; the held body's head toward the
        // camera's look (aim_mod.twist, up to HEAD_FOLLOW). A shot, the sight or an item turns it to the aim as fast as the
        // model comes round to it in practice (CharacterModel.ComesRound): the gun is on the aim for the first bullet
        void UpdateBodyTurn(double delta, double aimYaw, bool knocked, bool victory, ICharacterModel m)
        {
            if (double.IsPositiveInfinity(turnAim))
                turnAim = aimYaw;
            double d = GMath.Wrapf(aimYaw - turnAim, -Math.PI, Math.PI);
            turnAim = aimYaw;
            MatchControls c = Arena != null ? Arena.Controls : null;
            bool acts = c != null && c.ActsAlongAim;
            Vector2 move = c != null ? c.MoveDir : Vector2.zero;
            bool stick = move.magnitude > Player.MOVE_FACE_MIN;
            string mode = FacingMode(true, knocked, victory, acts, stick, sinceAim);
            OwnFacing = mode;
            sinceAim = acts ? 0.0 : sinceAim + delta;
            bool lies = !double.IsNaN(lieYaw);
            if (lies)
                bodyTurn = GMath.Wrapf(lieYaw - aimYaw, -Math.PI, Math.PI);     // (it faces the way it lies: Lie)
            else if (mode == "hold")
                bodyTurn = GMath.Wrapf(bodyTurn - d, -Math.PI, Math.PI);
            else
            {
                double goal = mode == "run" ? Math.Atan2(-move.x, move.y) : 0.0;
                bodyTurn = Turned(bodyTurn, goal, acts, delta);
            }
            double want = mode == "hold" && Math.Abs(bodyTurn) < 1.9 ? GMath.Clampf(-bodyTurn, -Player.HEAD_FOLLOW, Player.HEAD_FOLLOW) : 0.0;
            if (lies)
                want = ProneTwist();            // (the chest toward the aim, as far as it turns, the gun with it)
            twist = GMath.Lerp(twist, want, 1.0 - Math.Exp(-6.0 * delta));
            if (m is CharacterModel cm)
                cm.Twist = twist;
        }

        // fighter.gd _set_model_aim for the player's own model: along the aim; a body turned off it points its gun the
        // way it faces, the chest's bend after the pitch fading out with the turn; lying, the chest and the gun turn toward
        // the aim as far as PRONE_FIRE_CONE (within it the gun is along the aim)
        void OwnAim(ICharacterModel m, double aimYaw, double aimPitch) => AimOff(m, aimYaw, aimPitch, bodyTurn + ProneTwist());

        // (the same for another: `off` is his body's turn off his aim)
        static void AimOff(ICharacterModel m, double aimYaw, double aimPitch, double off)
        {
            if (Math.Abs(off) <= 0.01)
            {
                m.SetAim((float)aimPitch, AimForward(aimYaw, aimPitch));
                return;
            }
            double pitch = aimPitch * Math.Max(Math.Cos(off), 0.0);
            m.SetAim((float)pitch, AimForward(aimYaw + off, pitch));
        }

        // fighter.gd _footsteps for the player's own fighter (its speed as drawn): soft, never shown to anyone
        void OwnSteps(MatchOwnFighter me, Vector3 feet, float delta)
        {
            if (!me.OnFloor)
                return;
            double hs = Math.Sqrt(me.Vx * me.Vx + me.Vz * me.Vz);
            if (hs < STEP_SPEED)
            {
                ownStepTimer = 0;
                return;
            }
            ownStepTimer += delta * (hs / RUN_SPEED);
            if (ownStepTimer < (me.Stance == MatchStance.Stand ? STEP_STAND_S : STEP_LOW_S))
                return;
            ownStepTimer = 0;
            PlayAt(StepSounds[UnityEngine.Random.Range(0, StepSounds.Length)], feet, OWN_STEP_DB, UnityEngine.Random.Range(0.9f, 1.1f),
                OWN_STEP_M);
        }

        // fighter.gd _footsteps for another fighter drawn now (see the file's head): not while out or away (remote_fighter.gd
        // _physics_process returns first); in the air the pace is kept, under STEP_SPEED it starts again
        void Steps(MatchView view, in MatchShownFighter f, float delta)
        {
            int slot = f.Slot;
            if (slot == view.Slot || (uint)slot >= Ids)
                return;
            ref Pace p = ref paces[slot];
            p.Drawn = stamp;
            OnlineFighterView who = Arena != null ? Arena.FighterAt(slot) : null;
            if (f.Dead || (who != null && who.Away))
            {
                p.Has = false;
                return;
            }
            double hs = 0;
            if (p.Has && delta > 0f && (f.Flags & OtherFlags.MovedByRoom) == 0)
            {
                double dx = f.X - p.X, dy = f.Y - p.Y, dz = f.Z - p.Z;
                if (dx * dx + dy * dy + dz * dz <= JUMP_M * JUMP_M)
                    hs = Math.Sqrt(dx * dx + dz * dz) / delta;
            }
            p.Has = true;
            p.X = f.X;
            p.Y = f.Y;
            p.Z = f.Z;
            if ((f.Flags & OtherFlags.OnFloor) == 0)
                return;
            if (hs < STEP_SPEED)
            {
                p.Timer = 0;
                return;
            }
            p.Timer += delta * (hs / RUN_SPEED);
            bool stand = f.Stance == MatchStance.Stand;
            if (p.Timer < (stand ? STEP_STAND_S : STEP_LOW_S))
                return;
            p.Timer = 0;
            bool quiet = !stand || hs < WALK_SPEED + 0.3;
            Vector3 feet = GodotSpace.ToUnity(new GVec3((float)f.X, (float)f.Y, (float)f.Z));
            PlayAt(StepSounds[UnityEngine.Random.Range(0, StepSounds.Length)], feet, quiet ? STEP_QUIET_DB : STEP_LOUD_DB,
                UnityEngine.Random.Range(0.9f, 1.1f), quiet ? STEP_QUIET_M : STEP_LOUD_M);
            if (!quiet && who != null)
                Arena.Footstep(who);
        }

        // reset_for_round on the model: revive(), the heal's motion off, the round's gun in the hands (the next drawn)
        static void Revive(Puppet p)
        {
            p.Model.Revive();
            if (p.Heal)
                p.Model.PlayHeal(false);
            p.Heal = false;
            p.Dead = false;
            p.Weapon = -1;
            p.Gun = -1;
            p.Reload = false;
            p.Throw = false;
            p.Emote = Emotes.None;
            p.HasLast = false;
            p.Slope = default;                  // (upright)
            p.Lies = false;
            p.Turn = p.Twist = p.Vx = p.Vz = 0.0;       // (reset_for_round: on his aim)
            p.Runs = false;
            p.Aim = double.NaN;
            p.SinceAim = p.SinceShot = Player.FACE_RUN_DELAY;
            p.Row = 0.0;
            p.Fresh = true;
        }

        // a slot's model in its outfit (Make): made the first time (NewModel), out of sight and whole, the outfit changed on it
        // after (apply_bundle)
        void Dress(MatchView view, int slot)
        {
            Puppet p = puppets[slot] ??= new Puppet();
            string bundle = p.Bundle = BundleOf(view, slot);
            if (p.Model != null)
            {
                p.Model.ApplyBundle(bundle);
                return;
            }
            if (p.Place == null)
            {
                var go = new GameObject("Fighter " + slot.ToString(CultureInfo.InvariantCulture)) { layer = Layers.Actors };
                go.transform.SetParent(transform, false);
                go.SetActive(false);
                go.transform.position = OutOfSight;
                p.Place = go.transform;
            }
            p.Model = NewModel?.Invoke(p.Place, bundle);
            p.NoModel = p.Model == null;
            if (p.Model == null)
            {
                if (p.Capsule != null)
                    p.Capsule.enabled = true;   // (it waited for the model)
                return;
            }
            p.Model.SetGlow(GlowWanted());
            Outline(view, p, slot);
            p.Place.gameObject.SetActive(true);     // (its animator starts in this frame, wherever it is: Sleep)
            p.Waking = stamp;
        }

        // a fighter drawn now after he was not: his model on, and from now on the one his places are taken from (his head's and
        // chest's hit boxes, his muzzle: OnlineFighterView.Model)
        void Show(Puppet p, int slot)
        {
            if (p.Shown)
                return;
            p.Shown = true;
            p.Waking = 0;
            p.Place.gameObject.SetActive(true);
            OnlineFighterView view = Arena != null ? Arena.FighterAt(slot) : null;
            if (view != null)
                view.Model = p.Model;
        }

        // apply_outlines: whose side each is on (CharacterModel.Line.cs gives an enemy his line while he is up, near and not watched)
        static void Outline(MatchView view, Puppet p, int slot)
        {
            bool enemy = slot != view.Slot && (!view.TeamMode || view.TeamOf(slot) != view.Team);
            if (p.OutlineSet && p.Outlined == enemy)
                return;
            p.Model.SetOutline(enemy);
            p.Outlined = enemy;
            p.OutlineSet = true;
        }

        // the ROSTER's outfit for a slot; an empty one is BundleBody.pick_bot_bundle's (team_arena.gd _spawn_fighters),
        // drawn once for the slot
        string BundleOf(MatchView view, int slot)
        {
            if (view.TryGetPlayer(slot, out MatchRosterPlayer r) && !string.IsNullOrEmpty(r.Outfit))
                return r.Outfit;
            return drawnOutfit[slot] ??= DrawBundle(view, slot);
        }

        // from the drawn one on, the first that nobody of his team, and then nobody of the match, wears (Arena.Team.cs does
        // the same for the bots of a practice match)
        string DrawBundle(MatchView view, int slot)
        {
            var team = new List<string>();
            var others = new List<string>();
            for (int s = 0; s < Ids; s++)
            {
                string worn = view.TryGetPlayer(s, out MatchRosterPlayer p) && !string.IsNullOrEmpty(p.Outfit) ? p.Outfit : drawnOutfit[s];
                if (s != slot && !string.IsNullOrEmpty(worn))
                    (view.TeamMode && view.TeamOf(s) == view.TeamOf(slot) ? team : others).Add(worn);
            }
            return CharacterBundles.PickBotBundle(rng, (int)GV.Int(WolfArena.Game.Arena.Setting("graphics")), team, others);
        }

        // not sent now: put away, and its floor and place forgotten (back, it starts again as a new state would)
        static void PutAway(Puppet p)
        {
            p.Place.gameObject.SetActive(false);
            p.Shown = false;
            p.HasLast = false;
            p.Floor = true;
            p.Y = double.PositiveInfinity;
        }

        /// arena.gd apply_graphics's part for the fighters: the glow from MEDIUM up, the outlines again.
        public void ApplyGraphics()
        {
            bool glow = GlowWanted();
            for (int s = 0; s < Ids; s++)
            {
                Puppet p = puppets[s];
                if (p == null || p.Model == null)
                    continue;
                p.Model.SetGlow(glow);
                p.OutlineSet = false;
            }
        }

        // Game.settings_changed -> apply_graphics, once there is a GameState to hear
        void Watch()
        {
            if (watched != null || !Services.TryGet(out GameState game))
                return;
            watched = game;
            onSettings ??= ApplyGraphics;
            game.SettingsChanged += onSettings;
        }

        void OnDestroy()
        {
            if (watched != null && onSettings != null)
                watched.SettingsChanged -= onSettings;
            watched = null;
            ownSounds.Quiet();
            for (int s = 0; s < Ids; s++)
            {
                Puppet p = puppets[s];
                if (p == null)
                    continue;
                if (p.Capsule != null)
                    p.Capsule.enabled = true;
                if (s == ownSlot && ownCapsule != null)
                    ownCapsule.enabled = true;
                OnlineFighterView view = p.Model != null && Arena != null ? Arena.FighterAt(s) : null;
                if (view != null && ReferenceEquals(view.Model, p.Model))
                    view.Model = null;
            }
        }

        // ------------------------------------------------------------------ helpers

        /// The weapons a kit's first hand holds (PICKABLE: every index before the sidearm).
        static bool IsGun(int weapon) => weapon >= 0 && weapon < OnlineGuns.SidearmIndex;

        /// Basis(UP, yaw).inverse() * velocity as update_locomotion takes it (Vector2(local.x, -local.z): x to the
        /// right, y ahead), the velocity's x and z and the yaw Godot's.
        public static Vector2 LocalVelocity(double vx, double vz, double yaw)
        {
            double c = Math.Cos(yaw), s = Math.Sin(yaw);
            return new Vector2((float)(vx * c - vz * s), (float)-(vx * s + vz * c));
        }

        /// fighter.gd aim_forward() in Unity space: -(Basis(UP, yaw) * Basis(RIGHT, pitch)).z, z mirrored.
        public static Vector3 AimForward(double yaw, double pitch)
        {
            double c = Math.Cos(pitch);
            return new Vector3((float)(-c * Math.Sin(yaw)), (float)Math.Sin(pitch), (float)(c * Math.Cos(yaw)));
        }

        // arena.gd apply_graphics: set_glow(g >= 1)
        static bool GlowWanted() => GV.Int(WolfArena.Game.Arena.Setting("graphics")) >= 1;

        // play_swap and equip_weapon, as main's ICharacterModel has them (no tint: PlaySwap(model, seconds),
        // EquipWeapon(model)); set_loadout's back_model is main's SetLoadout.
        static void Swap(ICharacterModel m, string model, float seconds) => m.PlaySwap(model, seconds);

        static void Equip(ICharacterModel m, string model) => m.EquipWeapon(model);

        static void PlayAt(string sound, Vector3 at, double db, double pitch = 1.0, double reach = 90.0)
        {
            if (Services.TryGet(out IAudio audio))
                audio.PlayAt(sound, GodotSpace.ToGodot(at), db, pitch, reach);
        }
    }
}
