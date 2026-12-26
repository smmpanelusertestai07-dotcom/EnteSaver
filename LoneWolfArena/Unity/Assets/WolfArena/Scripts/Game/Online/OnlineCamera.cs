// Assets/WolfArena/Scripts/Game/Online/OnlineCamera.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The living player's own view in an online match: player.gd's camera (PlayerCamera: the eyes of the stance, the
// shoulder, the distance of the hip, the sight and the scope, the gun's zoom, the pull-in at walls), driven by what the
// phone knows of its own fighter (MatchClient.Own: the predicted place and stance, so a crouch lowers the view at once)
// and by the controls (MatchControls: the aim in Wish, the free look round it, the sight, the gun in hand).
// THE CROSSHAIR IS WHERE THE ROOM SHOOTS. The match server decides every shot from its own copy of that camera
// (server/match/src/core/combat.js aimRig: "player.gd's rig at rest"; design/MATCH_SERVER.txt COMBAT), so the line
// through the middle of this picture must be that line: PlayerCamera.RoomRig pulls the pivot in as the room does, and
// Goldens/Match/aim_rig.json (made by aimRig itself) holds it (Tests/Game.Online/OnlineCameraTests.cs).
// Not here: the view of a player who is out: OnlineTeamView draws it on this rig in its LateUpdate (order 10), and Step
// leaves the frame to it.
// THE RECOIL is the room's: it adds its part of each kick to the line it shoots along (combat.js applyRecoil), so the view
// turns by just that (MatchClient.Own's RecoilPitchDeg and RecoilYawDeg: the own shots' kicks with their own input tick,
// YOUR STATE's word for the kick to the side). player.gd's drawn-only kick (_punch) is not here: all of a kick is in the
// line already, and more of it would take the crosshair off the shot. Its small shake (a shot's, a blast's) is drawn only.
// BETWEEN TWO TICKS. The prediction moves the fighter in whole input ticks (1/60 s). Its place is blended between the last
// two here (Update: MatchOwnFighter.Advance with MatchClock.Fraction), for the view and for the model alike (OnlineFighters
// reads the same place), so that neither trembles at 90 or 120 Hz or in frames of uneven length.
// THE ORDER: Update at order 5, after the client's frame (MatchSession 0) and before whoever draws the fighter
// (OnlineArenaView 10, OnlineFighters 20); the view in LateUpdate, after every Update of the frame. A new round, and
// any other move the room makes, is a cut: the view stands at rest there at once. Nothing is allocated per frame.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game.Online
{
    /// The living player's own view in an online match (see the file's head).
    [DefaultExecutionOrder(5)]
    public sealed class OnlineCamera : MonoBehaviour
    {
        /// A step this long ends every ease of the rig at once: a cut.
        const float CutS = 1000f;
        const double Deg = Math.PI / 180.0;
        const double BLAST_SHAKE_MOST = 1.5;    // player.gd add_shake

        MatchSession session;
        PlayerCamera rig;
        bool cut = true;            // the next frame stands the rig at rest at once
        int cutsSeen;               // MatchOwnFighter.Cuts as last seen: another one is the room's move
        double heldYaw, heldPitch, heldRecoilYaw, heldRecoilPitch;  // the view as last drawn (held while the victory pose plays)
        double shake;               // player.gd shake
        MatchControls controls;
        MatchView heard;            // the view whose blasts are heard (TellBoom)
        MatchHandler<MatchBoom> onBoom;

        /// The controls whose aim, sight and gun the view follows (null: the hip's view along Wish); they take the
        /// crosshair's line from this view, and tell it the own shots (MatchControls.Eye).
        public MatchControls Controls
        {
            get => controls;
            set
            {
                if (controls != null && ReferenceEquals(controls.Eye, this))
                    controls.Eye = null;
                controls = value;
                if (controls != null)
                    controls.Eye = this;
            }
        }
        /// The match's view (VictoryCam: the turn holds).
        public OnlineArenaView Arena;

        /// The match whose own fighter is shown.
        public MatchSession Session
        {
            get => session;
            set
            {
                if (session != null)
                    session.RoundReset -= NewRound;
                session = value;
                if (session != null)
                    session.RoundReset += NewRound;
                cut = true;
            }
        }

        /// The camera this view is drawn with.
        public Camera ViewCamera
        {
            get => rig?.Camera;
            set
            {
                rig = value != null ? new PlayerCamera(value) { RoomRig = true } : null;
                cut = true;
            }
        }

        /// The rig (null without a camera).
        public PlayerCamera Rig => rig;

        /// The next frame stands the rig at rest at once: a new round, a move of the room's.
        public void Cut() => cut = true;

        void NewRound()
        {
            Cut();
            shake = 0.0;
        }

        void OnDestroy()
        {
            Session = null;
            Controls = null;
            Hear(null);
        }

        void Update() => Between();

        /// The own fighter's place this frame, between its last two input ticks (Update's; the tests may call it).
        public void Between()
        {
            MatchClient client = session != null ? session.Client : null;
            if (client != null)
                client.Own.Advance(session.Clock != null ? session.Clock() : Time.realtimeSinceStartupAsDouble * 1000.0, client.Clock.Fraction);
        }

        void LateUpdate() => Step(Time.deltaTime);

        /// One frame of `delta` seconds (LateUpdate's; the tests may call it).
        public void Step(float delta)
        {
            MatchClient client = session != null ? session.Client : null;
            if (rig == null || client == null || !client.Own.Has)
                return;
            Hear(client.View);
            MatchOwnFighter own = client.Own;
            if (own.Cuts != cutsSeen)
            {
                cutsSeen = own.Cuts;
                cut = true;
            }
            shake = Math.Max(shake - delta * 2.5, 0.0);
            if (Arena != null && Arena.OutOfRound)
                return;                             // (player.gd _process, not alive: OnlineTeamView's PlaceDeadView)
            double sx = (Pcg32.Global.Randf() - 0.5) * shake * 0.6;
            double sy = (Pcg32.Global.Randf() - 0.5) * shake * 0.6;
            // player.gd victory_cam: the view stays as it was (the rig goes with the body, its turn holds)
            if (Arena == null || !Arena.VictoryCam || (controls != null && controls.WinsWithEmote))
            {
                // (the eye button's and the run's free look turn only this view: the aim stays, and FIRE takes it up)
                heldYaw = session.Wish.Yaw + (controls != null ? controls.FreeYaw : 0.0);
                heldPitch = session.Wish.Pitch + (controls != null ? controls.FreePitch : 0.0);
                heldRecoilYaw = (own.RecoilYawDeg + sx) * Deg;
                heldRecoilPitch = (own.RecoilPitchDeg + sy) * Deg;
            }
            bool sees = controls != null;
            rig.Middle = sees ? controls.EmoteMiddle : 0f;
            Show(new GVec3((float)own.X, (float)own.Y, (float)own.Z), own.Eye, own.Stance, heldYaw, heldPitch,
                heldRecoilYaw, heldRecoilPitch, sees && controls.Ads, sees ? controls.Gun : null, delta);
        }

        /// PlayerCamera.HasRoom for this view (one not made yet: yes).
        public bool HasRoom(double yaw, double pitch, float metres) => rig == null || rig.HasRoom(yaw, pitch, metres);

        /// player.gd _sync_aim_rig and _shot_ray: the crosshair's line of this moment (Unity space): from where the camera
        /// hangs, along the aim, the free look and the recoil as they are now, before the frame's view is drawn (its shake
        /// left out). False before the view's first frame, and while it stands anew.
        public bool AimLine(out Vector3 camera, out Vector3 forward)
        {
            camera = forward = default;
            MatchClient client = session != null ? session.Client : null;
            if (rig == null || cut || client == null || !client.Own.Has)
                return false;
            rig.PitchAdd = client.Own.RecoilPitchDeg * Deg;
            rig.SyncAim(session.Wish.Yaw + (controls != null ? controls.FreeYaw : 0.0) + client.Own.RecoilYawDeg * Deg,
                session.Wish.Pitch + (controls != null ? controls.FreePitch : 0.0));
            rig.CameraRay(out camera, out forward);
            return true;
        }

        /// The line the room shot along on an input tick of the phone's own (MatchPrediction.ShotAt; Unity space): from where
        /// the camera hung for it (this view's arm and sight as they are now), along its aim with the recoil that was on it.
        /// False like AimLine.
        public bool ShotLine(in MatchShotLine s, out Vector3 camera, out Vector3 forward)
        {
            camera = forward = default;
            if (rig == null || cut)
                return false;
            rig.PitchAdd = s.RecoilPitchDeg * Deg;
            rig.SyncAim(s.Yaw + s.RecoilYawDeg * Deg, s.Pitch);
            rig.CameraRay(out camera, out forward);
            camera += GodotSpace.ToUnity(s.At) + Vector3.up * (float)(s.Eye + 0.02) - rig.RigPosition + rig.RaisedMore(s.Eye);
            return true;
        }

        // ------------------------------------------------------------------ the shake

        /// player.gd's shake: `amount` more of it, `most` at most (the own shots': MatchControls.OwnShot; a blast's).
        public void AddShake(double amount, double most) => shake = Math.Min(shake + amount, most);

        /// The shake now (player.gd shake): it eases by 2.5 a second and turns the view by up to 0.3 of it, degrees.
        public double Shake => shake;

        void Hear(MatchView view)
        {
            if (ReferenceEquals(view, heard))
                return;
            onBoom ??= TellBoom;
            if (heard != null)
                heard.Boom -= onBoom;
            heard = view;
            if (heard != null)
                heard.Boom += onBoom;
        }

        /// arena.gd shake_camera(pos, 1.0), a grenade's blast (grenade.gd; the view's Boom; the tests may call it): less with
        /// the distance, only while alive.
        public void TellBoom(in MatchBoom e)
        {
            MatchOwnFighter own = session != null && session.Client != null ? session.Client.Own : null;
            if (own == null || !own.Has || !own.Me.Alive)
                return;
            double dx = own.X - e.X, dy = own.Y - e.Y, dz = own.Z - e.Z;
            double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            AddShake(GMath.Clampf(1.0 - d / GrenadeRules.SHAKE_RANGE, 0.0, 1.0), BLAST_SHAKE_MOST);
        }

        /// The same with the eye at rest at its stance's height.
        public void Show(GVec3 feet, MatchStance stance, double yaw, double pitch, double recoilYaw, double recoilPitch,
            bool ads, OnlineGun gun, float delta) =>
            Show(feet, FighterMotion.EyeHeight((MotionStance)(int)stance), stance, yaw, pitch, recoilYaw, recoilPitch, ads, gun, delta);

        /// The view from the fighter at `feet` (Godot space) whose eye is `eye` up (MatchOwnFighter.Eye: eased already) in
        /// `stance`, along `yaw` and `pitch` (Godot radians, the
        /// aim) with `recoilYaw` and `recoilPitch` (radians) on it, `ads` through the sight of `gun` (null: none), a
        /// frame of `delta` seconds on (0: nothing eases; the first frame and the one after Cut: at rest at once).
        public void Show(GVec3 feet, double eye, MatchStance stance, double yaw, double pitch, double recoilYaw, double recoilPitch,
            bool ads, OnlineGun gun, float delta)
        {
            if (rig == null)
                return;
            if (cut)
            {
                cut = false;
                delta = CutS;
            }
            rig.Scoped = ads && gun != null && gun.Scope == "sniper";
            rig.Sighted = ads && gun != null && gun.Scope2x;
            rig.AdsFov = (float)(gun != null ? PlayerCamera.SightFov(gun.AdsFov) : PlayerCamera.HipFov);
            rig.PitchAdd = recoilPitch;
            rig.Follow(GodotSpace.ToUnity(feet), eye + 0.02,
                yaw + recoilYaw, pitch, (MotionStance)(int)stance, ads, delta);
            rig.SweepNow();                 // (no physics tick sweeps for this view: from where it stands now)
        }
    }
}
