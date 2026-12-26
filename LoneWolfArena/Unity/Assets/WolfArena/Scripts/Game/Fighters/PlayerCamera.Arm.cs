// HOW FAR BACK THE PICTURE HANGS, and how one sees one's own man from there. The line through the middle of the picture is the
// line a shot goes along (the match server's own rig: server/match combat.js aimRig, RoomRig here), so where the pivot stands
// and which way the arm points belong to the aim, and nothing here touches them; the aim keeps the arm's own length too
// (HitLength, CameraRay). Free is how far back on that line the CAMERA hangs: DrawnLength. The Godot game's jumped with the
// spring arm's sweep, from 3 m to 0.4 m and back from one picture to the next, wherever an edge crossed the arm.
//  - IN FAST, OUT SOFTLY: a wall that comes between has the camera in front of it after ARM_IN_S; what changes slower than
//    ARM_IN_SPEED (a step back towards a wall) is followed at once, so the wall never catches up with the camera; out again
//    it swings, 98 % of the way in a quarter of a second, with a soft start and a soft end.
//  - IT LOOKS A TENTH OF A SECOND AHEAD (COMES_S), at the present run and turn: a wall that will stand between then, and stays,
//    has the camera on its way in already, so that it is seldom seen from behind.
//  - WHAT ONLY PASSES DOES NOT PULL IT (LetPass): a post or a pole (THIN), and an edge that is gone within PASS_S at the present
//    speed. Something thin that stays on the line for STAYS_S is in the way of the aim: it counts as a wall then. And never more
//    than FILLS of the picture's width: what is wider there, or nearer to the lens than NEAR_LENS, has the arm in front of it, a
//    thin thing with the very next picture (else the lens would go through it on its way in).
//  - WHAT STANDS BESIDE THE LINE does not pull it either, as long as the lens itself is free (LENS_CLEAR: the corners of the
//    near plane, and a little more). Pulled in once, it goes out only when the line is free by that much: a man who fires
//    beside a crate has an edge that trembles in and out of the line with each shot.
// One's own man, the nearer the camera: whole, then with ever more pixels of what is near left out (Thinning); not at all only in
// the scope and behind a 2x sight: UpdateFade says how much, CharacterModel.Thin.cs draws it.
// Casts: in a picture at most four more than the arm's own sweep (a walk on open ground: two). Nothing is allocated. Tests: Tests/Game/Fighters/CameraAtWallsTests.cs walks the places where the man used to be gone.
using System;
using UnityEngine;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game
{
    public sealed partial class PlayerCamera
    {
        /// <summary>A wall that comes between: the camera is in front of it after this (s), in even steps.</summary>
        public const float ARM_IN_S = 0.07f;

        /// <summary>... and never slower than this (m/s): what changes slower is followed at once.</summary>
        public const float ARM_IN_SPEED = 12f;

        /// <summary>The way out, 1/s: a critically damped swing (71 % of it in 0.1 s, 98 % in 0.25 s).</summary>
        public const float ARM_OUT_RATE = 25f;

        /// <summary>A pull of more than this (m) in one picture is a jump: only there it is asked what stands in the way.</summary>
        public const float ARM_JUMP = 0.4f;

        /// <summary>What the lens keeps free round itself (m): its near plane's corners are 0.11 m away.</summary>
        public const float LENS_CLEAR = 0.12f;

        /// <summary>An edge that is out of the line this long (s) after it came, at the present speed, passes.</summary>
        public const float PASS_S = 0.12f;

        /// <summary>Something thin that has been on the line for this long (s) stays: it counts as a wall.</summary>
        public const float STAYS_S = 0.35f;

        /// <summary>How far beside the line (m) both sides of a thing must be free for it to be thin: a post, a pole.</summary>
        public const float THIN = 0.27f;

        /// <summary>What is let pass takes at most this share of the picture's width ...</summary>
        public const float FILLS = 1f / 6f;

        /// <summary>... and is this far from the lens at least (m).</summary>
        public const float NEAR_LENS = 1f;

        /// <summary>
        /// The layer of what is closed for the picture's arm alone: thin trigger boxes in the open windows of the big map's houses
        /// (Game/Bay/BayPanes). A shot, a body and the aim's own arm know nothing of them.
        /// </summary>
        public const int PANE_LAYER = 14;

        /// <summary>How far ahead (s) the arm looks for a wall that comes between.</summary>
        public const float COMES_S = 0.1f;

        const float SHOULDER_IN = 0.9f;
        const float FREE_BY = 1e-3f;               // (m) nearer to the whole length than this: nothing is in the way
        // a frame this long (s), a step this wide (m), a turn this far (rad, 45 degrees) in one picture: another view altogether,
        // the arm is at rest in it at once
        const float AT_ONCE_S = 1f, LEAP_M = 2f;
        const double LEAP_TURN = Math.PI * 0.25;
        const float SPEED_S = 0.03f;               // the run's and the turn's speed are eased over this (a finger trembles)
        const float MOVES = 1f;                    // m/s at the lens: slower, nothing comes or passes

        bool hung;                                 // a picture was drawn before this one
        Vector3 hungRig;                           // where the rig stood and looked in it
        double hungYaw, hungPitch;
        Vector3 rigSpeed;                          // the run (m/s) and the turn (rad/s) now
        double yawSpeed, pitchSpeed;
        float pulled;                              // how much shorter than the spring the picture's arm is (m)
        float hungFree;                            // how long the spring was in the picture before (m)
        float inSpeed, outSpeed;                   // its way in and out (m/s)
        float nearer;                              // how much shorter it is for his stance (m)
        float letPass;                             // for how long something has been let pass (STAYS_S and more: it counts)
        bool atWall;                               // something holds the arm in: out only when the line is free by LENS_CLEAR
        bool sweptFree = true;                     // the arm's last sweep met nothing
        float sweptBall, sweptLine;                // how far its sphere and its ray came (m)
        float frameS;                              // the frame Follow draws (s)
        bool cutNow;                               // the picture is another view altogether (Moved): nothing eases into it
        Thinning own;

        /// <summary>How far behind the pivot the camera hangs in the picture (m).</summary>
        public float DrawnLength { get; private set; } = Dist;

        /// <summary>What is left out of one's own man in the picture: the camera is close to him, or he stands on the crosshair's line.</summary>
        public ref readonly Thinning Own => ref own;

        /// <summary>
        /// Whether a wall cuts the step to the shoulder short of SHOULDER_IN of its way (or it is not back out yet): only then
        /// his own body can come to lie on the crosshair's line.
        /// </summary>
        public bool ShoulderIn { get; private set; }

        // the camera on the arm as the frame left it, `frameS` seconds after the picture before
        void Hang()
        {
            float free, ball, line;
            if (RoomRig)
            {
                free = springLength;               // (SweepNow's own sweep, from this very place)
                ball = sweptBall;
                line = sweptLine;
            }
            else
            {
                // the sphere of the spring's own sweep, from where the picture before left the rig; the ray looks from here
                free = sweptFree ? hitLength : springLength;
                line = LineFrom(springOrigin, springBack, free);
                ball = sweptFree ? free : Mathf.Min(sweptBall, free);
                if (line < free)
                    ball = Mathf.Min(ball, line + ROOM_MARGIN);
            }
            // a window behind him: it stops the arm as the wall beside it does, and it is never let pass
            float pane = PaneFrom(springOrigin, springBack, free);
            bool shut = pane < free - FREE_BY && pane <= line + FREE_BY;
            if (shut)
            {
                line = pane;
                ball = Mathf.Min(ball, RoomRig ? pane : pane + ROOM_MARGIN);
            }
            bool cut = cutNow = !Moved(frameS);
            // the spring itself gets shorter (he lies down, he aims): a lens that a wall holds stays where it is
            if (!cut)
                pulled = Mathf.Max(pulled - Mathf.Max(hungFree - free, 0f), 0f);
            hungFree = free;
            if (Sighted)
            {
                // through a 2x sight: at the gun with the first picture (after it the arm swings out as from a wall), nearer where a
                // wall is at his shoulder
                DrawnLength = Mathf.Clamp(Mathf.Min(ball, line), 0f, SCOPE_DIST);
                pulled = free - DrawnLength;
                inSpeed = outSpeed = letPass = 0f;
                atWall = false;
                Camera.transform.position = springOrigin + springBack * DrawnLength;
                return;
            }
            float drawn = Drawn(free), stop = free;
            bool comes = false, atOnce = cut;
            if (line < free - FREE_BY)
            {
                if (cut || shut || drawn <= line + ARM_JUMP || !LetPass(line, free, drawn, ref atOnce))
                {
                    stop = RoomRig ? Mathf.Min(ball, line) : ball;
                    atWall = true;
                }
            }
            else
            {
                letPass = 0f;
                if (ball >= free - FREE_BY)
                    atWall = false;
                else if (cut || atWall || Physics.CheckSphere(springOrigin + springBack * drawn, LENS_CLEAR, Layers.CamMask))
                {
                    stop = Mathf.Min(Contact(springOrigin, springBack, free, LENS_CLEAR), free);
                    atWall &= stop < free - FREE_BY;
                }
                if (!cut && stop >= free - FREE_BY)
                    comes = Comes(drawn, free, ball >= free - FREE_BY, ref stop);
            }
            Ease(free - stop, atOnce, comes ? Mathf.Max(COMES_S - frameS, frameS) : ARM_IN_S, comes ? 0f : ARM_IN_SPEED);
            DrawnLength = Drawn(free);
            Camera.transform.position = springOrigin + springBack * DrawnLength;
        }

        // the picture's arm where the aim's is `free` m long: short by what holds it in, or by his stance where that is more
        float Drawn(float free) => Mathf.Max(free - Mathf.Max(pulled, nearer), 0f);

        // `delta` seconds on, for a man in `stance` (aiming down a sight he is seen as standing)
        void Nearer(Stance stance, float delta)
        {
            float want = stance == Stance.Crouch ? CROUCH_NEARER : stance == Stance.Prone ? PRONE_NEARER : 0f;
            nearer += (want - nearer) * (1f - (float)Math.Exp(-NEARER_RATE * delta));
        }

        // the run and the turn since the picture before; false for a cut (the first picture, a place far away, a view all
        // round, a frame that ends every ease): the arm is at rest there at once
        bool Moved(float delta)
        {
            Vector3 step = rigPosition - hungRig;
            double turn = armYaw - hungYaw, tilt = armPitch - hungPitch;
            turn -= 2.0 * Math.PI * Math.Round(turn / (2.0 * Math.PI));
            bool moved = hung && delta < AT_ONCE_S && step.sqrMagnitude < LEAP_M * LEAP_M
                && turn * turn + tilt * tilt < LEAP_TURN * LEAP_TURN;
            if (!moved)
            {
                rigSpeed = Vector3.zero;
                yawSpeed = pitchSpeed = 0.0;
                letPass = 0f;
            }
            else if (delta > 0f)
            {
                float k = 1f - Mathf.Exp(-delta / SPEED_S);
                rigSpeed = Vector3.LerpUnclamped(rigSpeed, step / delta, k);
                yawSpeed += (turn / delta - yawSpeed) * k;
                pitchSpeed += (tilt / delta - pitchSpeed) * k;
            }
            hungRig = rigPosition;
            hungYaw = armYaw;
            hungPitch = armPitch;
            hung = true;
            return moved;
        }

        // the pull goes to `want` (m): in within `inS`, at least at `least` m/s; out as a critically damped spring
        void Ease(float want, bool cut, float inS, float least)
        {
            if (cut)
            {
                pulled = want;
                inSpeed = outSpeed = 0f;
                return;
            }
            float gap = want - pulled;
            if (gap >= 0f)
            {
                outSpeed = 0f;
                inSpeed = Mathf.Max(Mathf.Max(inSpeed, least), gap / inS);     // (Max of three makes an array)
                pulled = Mathf.Min(want, pulled + inSpeed * frameS);
                if (pulled >= want)
                    inSpeed = 0f;
                return;
            }
            inSpeed = 0f;
            float e = Mathf.Exp(-ARM_OUT_RATE * frameS), j = (outSpeed - ARM_OUT_RATE * gap) * frameS;
            pulled = want + (j - gap) * e;
            outSpeed = (outSpeed - ARM_OUT_RATE * j) * e;
            if (pulled - want < 0.005f)
            {
                pulled = want;
                outSpeed = 0f;
            }
        }

        // Something stands `line` m behind him on the line, and the arm, `drawn` m long, would jump: does it only pass? What counted
        // once goes on counting until the line is free. `atOnce`: something thin that is too near to the lens to be let pass.
        bool LetPass(float line, float free, float drawn, ref bool atOnce)
        {
            if (letPass >= STAYS_S)
                return false;
            if (Physics.CheckSphere(springOrigin + springBack * drawn, LENS_CLEAR, Layers.CamMask))
            {
                letPass = STAYS_S;                 // (behind it stands a wall, and the lens in that)
                return false;
            }
            float at = line + CAM_RADIUS + ROOM_MARGIN, gap = drawn - at;
            Vector3 side = Vector3.Cross(springBack, Camera.transform.up);
            if (gap < NEAR_LENS)
            {
                letPass = STAYS_S;
                atOnce = Narrow(springOrigin, springBack, side, at, 2f * THIN);
                return false;
            }
            // how wide a thing may be there (m): FILLS of the picture
            float wide = FILLS * 2f * gap * Mathf.Tan(Camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * Camera.aspect;
            bool passes = Narrow(springOrigin, springBack, side, at, Mathf.Min(wide, 2f * THIN));
            if (!passes && letPass < PASS_S && Moves(free))
            {
                Ahead(PASS_S - letPass, out Vector3 origin, out Vector3 back);
                passes = LineFrom(origin, back, free) >= free - FREE_BY && Narrow(springOrigin, springBack, side, at, wide);
            }
            letPass = passes ? letPass + frameS : STAYS_S;
            return passes;
        }

        // The line is free now: will a wall stand on it a tenth of a second from now, and (with nothing beside the line yet:
        // `clear`) still a tenth later? Something thin with nothing behind it does not count, nor what he runs at himself: that is
        // seen from beyond here. But whatever will be nearer to the lens than NEAR_LENS counts, however soon it is gone: the arm is
        // in front of it before it has come.
        bool Comes(float drawn, float free, bool clear, ref float stop)
        {
            if (!Moves(free))
                return false;
            Ahead(COMES_S, out Vector3 origin, out Vector3 back);
            float line = LineFrom(origin, back, free);
            float at = line + CAM_RADIUS + ROOM_MARGIN;
            if (line >= free - FREE_BY || Physics.Linecast(springOrigin, origin, Layers.CamMask))
                return false;
            float then = line;
            if (drawn - at >= NEAR_LENS)
            {
                if (clear)
                {
                    Ahead(2f * COMES_S, out Vector3 later, out Vector3 laterBack);
                    then = LineFrom(later, laterBack, free);
                    if (then >= free - FREE_BY)
                        return false;
                }
                Vector3 side = Vector3.Cross(back, Camera.transform.up);
                bool rightwards = Vector3.Dot(origin + back * at - (springOrigin + springBack * at), side) > 0f;
                if (!Physics.Raycast(origin + side * (rightwards ? THIN : -THIN), back, drawn, Layers.CamMask))
                    return false;
            }
            // (short enough already: it waits for it there)
            stop = line >= drawn - ARM_JUMP ? Mathf.Max(line, drawn) : then < drawn ? Mathf.Max(line, then) : line;
            return true;
        }

        // Is the thing that stands on the line from `origin`, `at` m along it, at most `wide` m across? Its two ends are looked for, a quarter
        // of that at a time (five rays at most, and only while the arm would jump).
        static bool Narrow(Vector3 origin, Vector3 back, Vector3 side, float at, float wide)
        {
            int right = 1, left = 1;
            while (right < 4 && !Beside(origin, back, side, at, right * wide * 0.25f))
                right++;
            while (right + left <= 4 && !Beside(origin, back, side, at, left * wide * -0.25f))
                left++;
            return right + left <= 4;
        }

        // free from `origin` past the thing that begins `at` m along `back`, `beside` m to the side of the line
        static bool Beside(Vector3 origin, Vector3 back, Vector3 side, float at, float beside)
        {
            Vector3 to = back * at + side * beside;
            float length = to.magnitude;
            return !Physics.Raycast(origin, to / length, length + 0.45f, Layers.CamMask);
        }

        // does the lens move enough for something to come or to pass?
        bool Moves(float free) => rigSpeed.magnitude + (float)Math.Sqrt(yawSpeed * yawSpeed + pitchSpeed * pitchSpeed) * free > MOVES;

        // where the arm will start and point `s` seconds from now, at the present run and turn
        void Ahead(float s, out Vector3 origin, out Vector3 back)
        {
            Quaternion view = ViewRotation(armYaw + yawSpeed * s, armPitch + pitchSpeed * s, PitchAdd);
            origin = rigPosition + rigSpeed * s + view * Unity(pivot + raised);
            back = view * Vector3.back;
        }

        // how far back the line is free from there, a wall's margin off (RoomShare's), `free` m at most: walls and panes
        static float LineFrom(Vector3 origin, Vector3 back, float free) =>
            Mathf.Min(free * RoomShare(origin, back * free, CAM_RADIUS + ROOM_MARGIN), PaneFrom(origin, back, free));

        static float PaneFrom(Vector3 origin, Vector3 back, float free) =>
            Physics.Raycast(origin, back, out RaycastHit hit, free + CAM_RADIUS + ROOM_MARGIN, 1 << PANE_LAYER, QueryTriggerInteraction.Collide)
                ? Mathf.Clamp(hit.distance - CAM_RADIUS - ROOM_MARGIN, 0f, free) : free;
    }
}
