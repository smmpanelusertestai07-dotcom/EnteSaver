// Brain lane: scripts/fighter.gd's _footsteps on main (b2353d6; the file's last commit 65f9cbc), its sums FighterSteps'
// (Core.Rules). fighter.gd's _physics_process runs it after the move and the landing, while the fighter is up:
// FighterBase.Landing (_land, then this tick's steps), which Player.Tick and Bot.Tick call after the movement's step.
// A step plays footstep_1..4 where the fighter stands, its sound and pitch drawn from the fighter's own generator in
// fighter.gd's order (the sound, then the pitch); a loud one (someone's run, not a walk or a crouch) tells the arena
// (arena.on_footstep(self): Footstep, which Arena.OnFootstep takes: the bots hear it, the HUD shows another's).
// TODO(duelnet): remote_fighter.gd calls _footsteps(delta, _net_floor) from its own tick: RemoteFighter calls Footsteps.
// Two seams the checks use as Godot's set the fighter's own fields: SeedRng (f.rng.seed) and SetHp (the hp setter).
using System;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game
{
    public abstract partial class FighterBase
    {
        double stepTimer;               // _step_timer (reset_for_round leaves it, as fighter.gd's)

        /// <summary>
        /// arena.on_footstep(self): a step that gives the fighter away (not quiet: a run, standing). Arena.OnFootstep takes
        /// it (the bots' ears, the HUD's reveal and footprint).
        /// </summary>
        public event Action<FighterBase> Footstep;

        /// <summary>_step_timer: the count toward the next step (tests).</summary>
        public double StepTimer => stepTimer;

        /// <summary>
        /// fighter.gd _footsteps(delta, on_floor): the step sounds (and, for anyone but this phone's player, the minimap's
        /// footprints) at the pace of the horizontal speed; `onFloor`: the fighter stands on something. A step falling in
        /// this tick (FighterSteps.Step) plays one of footstep_1..4 where the fighter stands, as loud and as far as
        /// FighterSteps says (this phone's player's soft, another's run loud, a walk or a crouch only close by), its pitch
        /// 0.9 to 1.1; a loud one tells the arena (Footstep).
        /// </summary>
        protected void Footsteps(double delta, bool onFloor)
        {
            if (!FighterSteps.Step(ref stepTimer, delta, onFloor, FighterRules.HorizontalSpeed(motion.Velocity), motion.Stance,
                    out bool quiet))
                return;
            bool me = IsPlayerSelf;
            string sound = FighterSteps.Sound(rng.Randi());
            PlayAt(sound, FighterSteps.Volume(me, quiet), rng.RandfRange(FighterSteps.PITCH_MIN, FighterSteps.PITCH_MAX),
                FighterSteps.Reach(me, quiet));
            if (!quiet)
                Footstep?.Invoke(this);
        }

        /// <summary>
        /// The physics tick's steps (fighter.gd _physics_process: _footsteps(delta, now_floor) after the move and the
        /// landing): only a fighter that is up (an eliminated one's tick returns before them). A fall that eliminates in
        /// this very tick leaves the count where it was (Godot's steps still run then, at no speed, and zero it; the
        /// next round's first tick on the floor zeroes it all the same, so no step differs).
        /// </summary>
        void StepTick()
        {
            if (motion.Alive)
                Footsteps(FighterMotion.Dt, motion.OnFloor);
        }

        /// <summary>
        /// f.rng.seed = seed: the fighter's own generator (the spread, the kick, the steps; a bot's choices) seeded, so a
        /// check draws the same numbers every run (head_share_check.gd's SEED, the bot checks' seeds).
        /// </summary>
        public void SeedRng(ulong seed) => rng.Seed = seed;

        /// <summary>
        /// fighter.gd's hp setter (_hp.set_value(v), no clamp): a check puts a fighter's HP back (bot_check.gd _check_zone:
        /// b.hp = Fighter.MAX_HP).
        /// </summary>
        public void SetHp(double value) => hp.SetValue(value);
    }
}
