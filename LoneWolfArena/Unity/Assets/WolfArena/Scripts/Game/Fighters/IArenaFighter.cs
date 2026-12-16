namespace WolfArena.Game
{
    /// <summary>
    /// fighter.gd's state that the arena sets and reads on the fighters it runs itself (scripts/arena.gd at the pin 19eeff1:
    /// the player and the bot; Player and Bot implement it): what the phases hold them to (frozen, hold_fire), whether the
    /// round is decided for them (round_over) and what last hurt them (last_hit_cause, which death_cause() reads). The
    /// HUD reads a fighter through IFighterView (the contract); this is the arena's own side of it, not a contract.
    /// </summary>
    public interface IArenaFighter : IFighterView
    {
        /// <summary>frozen: the stick is held at rest and the fighter does not think (the bot's brain, the player's aim).</summary>
        bool Frozen { get; set; }

        /// <summary>hold_fire: the prep: may move, may not shoot or use items (the shots and the items read it, STEP 2c).</summary>
        bool HoldFire { get; set; }

        /// <summary>
        /// round_over: the round is decided: no more shots or damage (a grenade in the air; the shots and the damage read
        /// it, STEP 2c). arena.gd _freeze_all sets it; reset_for_round clears it.
        /// </summary>
        bool RoundOver { get; set; }

        /// <summary>
        /// last_hit_cause: the last damage's cause when not a gun ("frag", "zone", "fall", "self", "left", "bleed"; "" for a
        /// gun): take_damage sets it (the fighters' health, STEP 2c); a new round keeps it, as Godot's reset_for_round does.
        /// </summary>
        string LastHitCause { get; set; }
    }
}
