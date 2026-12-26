// Brain lane: Assets/WolfArena/Scripts/Core.Rules/Motion/FighterSteps.cs, assembly WolfArena.Core.Rules (engine-free).
// The sums of scripts/fighter.gd's _footsteps on main (b2353d6; the file's last commit 65f9cbc) up to its sound: the
// step's count at the pace of the horizontal speed (half a run cycle between two steps, standing at RUN_SPEED), the
// quiet rule (crouched, prone or at a walk), how loud a step is and how far it carries (this phone's player's own soft,
// someone else's run loud and far: it gives them away; a walk or a crouch only close by) and which of footstep_1..4 it
// plays. The Unity fighter (FighterBase.Steps.cs) plays the step and tells the arena (arena.on_footstep);
// FighterStepsTests checks these.
// Unity only: what is HEARD has a count of its own (Heard), at the pace of the legs as they are drawn. The first game's
// count goes on beside it for all that is played by it: the bots' ears and the footprint on the small map.
using System;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Core.Rules.Motion
{
    /// fighter.gd _footsteps' sums (a GDScript float is a double; the speed is horizontal_speed(), a float32 widened).
    public static class FighterSteps
    {
        /// m/s: on the floor slower than this, no step, and the count starts again.
        public const double MIN_SPEED = 1.4;
        /// s between two steps standing at RUN_SPEED ("half a run cycle (runx_*) at RUN_SPEED") ...
        public const double STAND_INTERVAL = 0.3;
        /// ... and crouched or prone.
        public const double LOW_INTERVAL = 0.5;
        /// m/s over WALK_SPEED: a standing step slower than WALK_SPEED + this is a walk's (quiet).
        public const double WALK_MARGIN = 0.3;
        /// dB: this phone's player's own steps ("Your own steps stay soft") ...
        public const double PLAYER_DB = -12.0;
        /// ... someone else's run ("loud and carries (it gives them away)") ...
        public const double LOUD_DB = 1.0;
        /// ... and someone else's walk or crouch ("only close by").
        public const double QUIET_DB = -11.0;
        /// m: how far each of those is heard (Audio.play_at's max_distance).
        public const double PLAYER_REACH = 40.0;
        public const double LOUD_REACH = 48.0;
        public const double QUIET_REACH = 16.0;
        /// The step's pitch: rng.randf_range(PITCH_MIN, PITCH_MAX).
        public const double PITCH_MIN = 0.9;
        public const double PITCH_MAX = 1.1;

        /// s of a run's pace between two steps that are heard, standing: half a cycle of his legs (runx_fwd's 0.6 s at the
        /// 5 m/s it was made for), so 0.37 s at RUN_SPEED ...
        public static double HEARD_RUN => 0.3 * CharacterGait.RUNX_AUTHORED / FighterMotion.RUN_SPEED;
        /// ... and at a sprint (sprint_fwd's 19 thirtieths at 5.5 m/s): 0.43, so 0.31 s at SPRINT_SPEED.
        public static double HEARD_SPRINT => 19.0 / 60.0 * CharacterGait.SPRINT_AUTHORED / FighterMotion.RUN_SPEED;
        /// s of a run's pace he has of his first step as he starts out of a stand: his legs begin there (CharacterGait.STEP_OFF).
        public static double HEARD_FIRST => (2.0 * CharacterGait.STEP_OFF - 1.0) * HEARD_RUN;
        /// m/s: the legs of one who walks slower than this go no slower (CharacterGait.GaitScale), and so his steps do not.
        public static double HEARD_SLOWEST => FighterMotion.RUN_SPEED * CharacterGait.FULL_BLEND;

        // "footstep_%d" % (rng.randi() % 4 + 1): the four names (no string built per step)
        static readonly string[] Sounds = { "footstep_1", "footstep_2", "footstep_3", "footstep_4" };

        /// <summary>
        /// One physics tick of _footsteps(delta, on_floor) up to its sound; `timer` is _step_timer. Off the floor nothing
        /// changes. On it, slower than MIN_SPEED the count starts again; else it counts delta x (speed / RUN_SPEED) and once
        /// it reaches the stance's interval (STAND_INTERVAL standing, LOW_INTERVAL crouched or prone) a step falls in this
        /// tick: true, the count back to 0, and `quiet` when the fighter is crouched, prone or slower than WALK_SPEED +
        /// WALK_MARGIN (a walk).
        /// </summary>
        public static bool Step(ref double timer, double delta, bool onFloor, double speed, Stance stance, out bool quiet)
        {
            quiet = false;
            if (!onFloor)
                return false;
            if (speed < MIN_SPEED)
            {
                timer = 0.0;
                return false;
            }
            timer += delta * (speed / FighterMotion.RUN_SPEED);
            double interval = stance == Stance.Stand ? STAND_INTERVAL : LOW_INTERVAL;
            if (timer < interval)
                return false;
            timer = 0.0;
            quiet = Quiet(speed, stance);
            return true;
        }

        /// A walk's step, or one crouched or prone: only close by.
        static bool Quiet(double speed, Stance stance) => stance != Stance.Stand || speed < FighterMotion.WALK_SPEED + WALK_MARGIN;

        /// <summary>
        /// One tick, or one picture, of what is heard; `timer` is this count's own. A step sounds each time a foot of the drawn
        /// legs lands: standing after HEARD_RUN of a run's pace, HEARD_SPRINT when he `sprints`; crouched or prone after
        /// LOW_INTERVAL as ever. Off the floor and slower than MIN_SPEED as in Step, but standing the first step has HEARD_FIRST
        /// behind it. What is over goes on to the next step, so that the steps stay with the feet at every rate of pictures; after
        /// a picture as long as two steps it starts again.
        /// </summary>
        public static bool Heard(ref double timer, double delta, bool onFloor, double speed, Stance stance, bool sprints, out bool quiet)
        {
            quiet = false;
            if (!onFloor)
                return false;
            bool stands = stance == Stance.Stand;
            if (speed < MIN_SPEED)
            {
                timer = stands ? HEARD_FIRST : 0.0;
                return false;
            }
            timer += delta * ((stands ? Math.Max(speed, HEARD_SLOWEST) : speed) / FighterMotion.RUN_SPEED);
            double interval = !stands ? LOW_INTERVAL : sprints ? HEARD_SPRINT : HEARD_RUN;
            if (timer < interval)
                return false;
            timer = timer < 2.0 * interval ? timer - interval : 0.0;
            quiet = Quiet(speed, stance);
            return true;
        }

        /// The step's volume (dB): this phone's player's (`isPlayer`) PLAYER_DB, else LOUD_DB, or QUIET_DB when `quiet`.
        public static double Volume(bool isPlayer, bool quiet) => isPlayer ? PLAYER_DB : (!quiet ? LOUD_DB : QUIET_DB);

        /// How far the step is heard (m): PLAYER_REACH, else LOUD_REACH, or QUIET_REACH when `quiet`.
        public static double Reach(bool isPlayer, bool quiet) => isPlayer ? PLAYER_REACH : (!quiet ? LOUD_REACH : QUIET_REACH);

        /// The step's sound for the draw `randi` (rng.randi()): footstep_(randi % 4 + 1).
        public static string Sound(uint randi) => Sounds[randi % 4u];
    }
}
