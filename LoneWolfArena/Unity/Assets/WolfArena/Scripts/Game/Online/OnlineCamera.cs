// Assets/WolfArena/Scripts/Game/Online/OnlineCamera.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The living player's own view in an online match: player.gd's camera (PlayerCamera: the eyes of the stance, the
// shoulder, the distance of the hip, the sight and the scope, the gun's zoom, the pull-in at walls), driven by what the
// phone knows of its own fighter (MatchClient.Own: the predicted place and stance, so a crouch lowers the view at once)
// and by the controls (MatchControls: the aim in Wish, the free look round it, the sight, the gun in hand).
// THE CROSSHAIR IS WHERE THE ROOM SHOOTS. The match server decides every shot from its own copy of that camera
// (server/match/src/core/combat.js aimRig: "player.gd's rig at rest"; design/MATCH_SERVER.txt COMBAT), so the line
// through the middle of this picture must be that line: PlayerCamera.RoomRig pulls the pivot in as the room does, and
// Goldens/Match/aim_rig.json (made by aimRig itself) holds it (Tests/Game.Online/OnlineCameraTests.cs).
// Not here: the view of a player who is out (OnlineTeamView places it over this one in its LateUpdate, order 10).
// THE ORDER: LateUpdate at order 5, after every Update of the frame (MatchControls -100, MatchSession 0, OnlineArenaView
// 10, OnlineFighters 20). A new round, and any other move the room makes, is a cut: the view stands at rest there at
// once. Nothing is allocated per frame.
using UnityEngine;
using WolfArena.Core;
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

        MatchSession session;
        PlayerCamera rig;
        bool cut = true;            // the next frame stands the rig at rest at once
        int cutsSeen;               // MatchOwnFighter.Cuts as last seen: another one is the room's move
        double heldYaw, heldPitch;  // the view as last drawn (held while the victory pose plays)

        /// The controls whose aim, sight and gun the view follows (null: the hip's view along Wish).
        public MatchControls Controls;
        /// The match's view (VictoryCam: the turn holds).
        public OnlineArenaView Arena;

        /// The match whose own fighter is shown.
        public MatchSession Session
        {
            get => session;
            set
            {
                if (session != null)
                    session.RoundReset -= Cut;
                session = value;
                if (session != null)
                    session.RoundReset += Cut;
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

        void OnDestroy() => Session = null;

        void LateUpdate() => Step(Time.deltaTime);

        /// One frame of `delta` seconds (LateUpdate's; the tests may call it).
        public void Step(float delta)
        {
            MatchClient client = session != null ? session.Client : null;
            if (rig == null || client == null || !client.Own.Has)
                return;
            MatchOwnFighter own = client.Own;
            if (own.Cuts != cutsSeen)
            {
                cutsSeen = own.Cuts;
                cut = true;
            }
            // player.gd victory_cam: the view stays as it was (the rig goes with the body, its turn holds)
            if (Arena == null || !Arena.VictoryCam)
            {
                // (the eye button's and the run's free look turn only this view: the aim stays, and FIRE takes it up)
                heldYaw = session.Wish.Yaw + (Controls != null ? Controls.FreeYaw : 0.0);
                heldPitch = session.Wish.Pitch + (Controls != null ? Controls.FreePitch : 0.0);
            }
            bool sees = Controls != null;
            Show(new GVec3((float)own.X, (float)own.Y, (float)own.Z), own.Stance, heldYaw, heldPitch, 0.0, 0.0,
                sees && Controls.Ads, sees ? Controls.Gun : null, delta);
        }

        /// The view from the fighter at `feet` (Godot space) in `stance`, along `yaw` and `pitch` (Godot radians, the
        /// aim) with `recoilYaw` and `recoilPitch` (radians) on it, `ads` through the sight of `gun` (null: none), a
        /// frame of `delta` seconds on (0: nothing eases; the first frame and the one after Cut: at rest at once).
        public void Show(GVec3 feet, MatchStance stance, double yaw, double pitch, double recoilYaw, double recoilPitch,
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
            rig.AdsFov = gun != null ? (float)gun.AdsFov : PlayerCamera.FOV_HIP;
            rig.PitchAdd = recoilPitch;
            rig.Follow(GodotSpace.ToUnity(feet), FighterMotion.EyeHeight((MotionStance)(int)stance) + 0.02,
                yaw + recoilYaw, pitch, stance == MatchStance.Prone, ads, delta);
            rig.SweepNow();                 // (no physics tick sweeps for this view: from where it stands now)
        }
    }
}
