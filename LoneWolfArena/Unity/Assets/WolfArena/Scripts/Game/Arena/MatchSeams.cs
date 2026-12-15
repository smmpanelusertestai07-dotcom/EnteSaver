using System;
using WolfArena.Core;

namespace WolfArena.Game
{
    /// <summary>
    /// fighter.gd's `stats` of a fighter: what the match's results and the in-match scoreboard count (kills, damage dealt,
    /// headshots, shots, hits and damage taken). The combat lane's fighters fill them as they fight.
    /// </summary>
    public sealed class MatchStats
    {
        public int Kills;
        public double Damage;
        public int Headshots;
        public int Shots;
        public int Hits;
        public double Taken;

        /// <summary>The accuracy as the results show it: hits over shots in percent, 0 without a shot.</summary>
        public double Accuracy => Shots == 0 ? 0.0 : (double)Hits / Shots * 100.0;
    }

    /// <summary>
    /// What the round's end reads of the fighters that the combat lane owns (fighter.gd: hp, hp_max, stats, last_hit_cause,
    /// gun(), round_taken, the model's victory). The arena works with the default (Arena.Combat: HP through IFighterView,
    /// stats it keeps itself); Arena.Create sets the combat lane's fighters' own (FighterMatchCombat) in its place.
    /// </summary>
    public interface IMatchCombat
    {
        float Hp(IFighterView f);
        float HpMax(IFighterView f);
        MatchStats Stats(IFighterView f);
        /// <summary>fighter.last_hit_cause: "gun", "frag", "left", "zone", "fall", "self" or "".</summary>
        string LastHitCause(IFighterView f);
        string GunName(IFighterView f);       // gun().def.name
        string GunId(IFighterView f);         // gun().id
        string GunIcon(IFighterView f);       // gun().def.icon
        string WeaponName(IFighterView f);    // weapon().def.name (the weapon in hand: gun, fists or sidearm; the kill feed and ELIMINATED BY)
        string WeaponId(IFighterView f);      // weapon().id
        string WeaponIcon(IFighterView f);    // weapon().def.icon
        /// <summary>fighter.round_over: once the round is decided no shot fires and no damage lands (the arena sets it in _freeze_all, clears it for the next round).</summary>
        void SetRoundOver(IFighterView f, bool over);
        /// <summary>player.round_taken[by]: the damage `victim` took from `by` this round.</summary>
        double RoundTaken(IFighterView victim, IFighterView by);
        /// <summary>player.model.play_victory() and the victory camera.</summary>
        void PlayVictory(IFighterView f);
    }

    /// <summary>
    /// The screens over a match that the UI layer draws (arena.gd's pause_layer): the results and the pause menu. The arena
    /// (assembly Game) only calls them; the app's scene entry gives it the UI's.
    /// </summary>
    public interface IMatchScreens
    {
        /// <summary>_show_results: the ResultsScreen over the match with `result` (ResultsScreen.setup).</summary>
        void ShowResults(GDict result, Arena arena);
        /// <summary>open_pause: the PauseMenu; `closed` runs when it goes away.</summary>
        void OpenPause(Arena arena, Action closed);
        /// <summary>close_pause: an open pause menu closes (its `closed` runs).</summary>
        void ClosePause();
        bool PauseOpen { get; }
        /// <summary>NOTIFICATION_APPLICATION_PAUSED: an open pause menu saves its settings now.</summary>
        void AppPaused();
        /// <summary>Android back while a screen of this is up (the pause menu's settings take it).</summary>
        void Back();
    }

    /// <summary>
    /// What the results screen asks of an online match behind it (arena.gd: hosted, ask_rematch, leave_session, the
    /// rematch_asked signal, rematch_wanted, rematch_they_take). The online lanes' arena sets Arena.Rematch; offline there
    /// is none (the results treat the match's session as gone).
    /// </summary>
    public interface IMatchRematch
    {
        /// <summary>hosted(): this phone is the match's host.</summary>
        bool Hosted();
        /// <summary>ask_rematch(takes): tells the other phone ("rm") whether this phone takes their challenges; false when the session is gone.</summary>
        bool AskRematch(bool takes);
        /// <summary>leave_session(): out of the old session (a new match's room is not this one's).</summary>
        void LeaveSession();
        /// <summary>signal rematch_asked: the other player tapped REMATCH.</summary>
        event Action RematchAsked;
        bool RematchWanted { get; }
        bool RematchTheyTake { get; }
    }

    /// <summary>The arena's own IMatchCombat until the combat lane's: HP through IFighterView, stats kept here.</summary>
    sealed class DefaultCombat : IMatchCombat
    {
        readonly MatchStats player = new MatchStats();
        readonly MatchStats bot = new MatchStats();

        // The fighter's own health once the combat lane's fighters have it; until then everyone is at full health.
        public float Hp(IFighterView f)
        {
            try
            {
                return f.Hp;
            }
            catch (NotSupportedException)
            {
                return (float)Core.Rules.ArenaRules.FIGHTER_MAX_HP;
            }
        }

        public float HpMax(IFighterView f) => (float)Core.Rules.ArenaRules.FIGHTER_MAX_HP;
        public MatchStats Stats(IFighterView f) => f.IsPlayer ? player : bot;
        public string LastHitCause(IFighterView f) => "";
        public string GunName(IFighterView f) => "";
        public string GunId(IFighterView f) => "";
        public string GunIcon(IFighterView f) => "";
        public string WeaponName(IFighterView f) => "";
        public string WeaponId(IFighterView f) => "";
        public string WeaponIcon(IFighterView f) => "";
        public void SetRoundOver(IFighterView f, bool over) { }
        public double RoundTaken(IFighterView victim, IFighterView by) => 0.0;
        public void PlayVictory(IFighterView f) { }
    }
}
