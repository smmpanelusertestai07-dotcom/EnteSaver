// The flow and combat lanes' meeting point: what arena.gd's round flow (Arena.Round.cs: _timeout, _on_fighter_died,
// _note_eliminated_by, _freeze_all, _next_round, scoreboard_rows, _final_result, _match_result, _conclude) reads of
// fighter.gd's fighters, read from the combat lane's FighterBase (the Player and the Bot). Arena.Create sets it as the
// arena's Combat; the arena's own DefaultCombat (MatchSeams.cs) stays for an arena without the combat lane's fighters.
using System.Collections.Generic;

namespace WolfArena.Game
{
    /// <summary>
    /// IMatchCombat over the combat lane's fighters: hp, hp_max, stats, last_hit_cause, gun() and weapon() (the id, the
    /// def's name and icon), round_over and round_taken as fighter.gd keeps them (FighterBase). The winner cheers on its
    /// character model (player.model.play_victory()) and the victory camera holds (Player.VictoryCam).
    /// </summary>
    public sealed class FighterMatchCombat : IMatchCombat
    {
        // One MatchStats a fighter, refreshed from its FighterStats at each read (the HUD's scoreboard may read every
        // frame: nothing is allocated after a fighter's first read).
        readonly Dictionary<FighterBase, MatchStats> stats = new Dictionary<FighterBase, MatchStats>();

        // The fighters of an arena are the Player and the Bot, both FighterBase.
        static FighterBase F(IFighterView f) => (FighterBase)f;

        public float Hp(IFighterView f) => F(f).Hp;

        public float HpMax(IFighterView f) => (float)F(f).HpMax;

        /// <summary>f.stats: kills, damage, headshots, shots, hits and taken (they carry over the rounds).</summary>
        public MatchStats Stats(IFighterView f)
        {
            FighterBase fighter = F(f);
            if (!stats.TryGetValue(fighter, out MatchStats s))
            {
                s = new MatchStats();
                stats[fighter] = s;
            }
            FighterStats from = fighter.Stats;
            s.Kills = from.Kills;
            s.Damage = from.Damage;
            s.Headshots = from.Headshots;
            s.Shots = from.Shots;
            s.Hits = from.Hits;
            s.Taken = from.Taken;
            return s;
        }

        public string LastHitCause(IFighterView f) => F(f).LastHitCause;

        public string GunName(IFighterView f) => F(f).Gun().Def.Name;

        public string GunId(IFighterView f) => F(f).Gun().Id;

        public string GunIcon(IFighterView f) => F(f).Gun().Def.Icon;

        public string WeaponName(IFighterView f) => F(f).Weapon().Def.Name;

        public string WeaponId(IFighterView f) => F(f).Weapon().Id;

        public string WeaponIcon(IFighterView f) => F(f).Weapon().Def.Icon;

        public void SetRoundOver(IFighterView f, bool over) => F(f).RoundOver = over;

        /// <summary>victim.round_taken.get(by, 0.0): the HP `by` took from `victim` this round.</summary>
        public double RoundTaken(IFighterView victim, IFighterView by) =>
            by is FighterBase attacker && F(victim).RoundTaken.TryGetValue(attacker, out double taken) ? taken : 0.0;

        /// <summary>
        /// arena.gd _conclude: player.model.play_victory(), the model's "victory" clip (character_model.gd), then
        /// player.victory_cam = true: the camera holds where the last kill left it (Player.Spectate.cs,
        /// PlayerCamera.Out.cs). A fighter drawn as the stand-in capsule (no model) has no pose to play.
        /// </summary>
        public void PlayVictory(IFighterView f)
        {
            if (f is Player p)
            {
                p.Win();                    // (with the emote he chose for it: Player.Emote.cs)
                return;
            }
            CharacterModel model = F(f).Model;
            if (model != null)
                model.PlayVictory();
        }
    }
}
