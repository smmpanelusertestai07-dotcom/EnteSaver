// Brain lane: Assets/WolfArena/Scripts/Game/Fighters/BotTeam.cs, assembly WolfArena.Game. What scripts/bot.gd (main
// b2353d6; its last commit 3508844) asks of team_arena.gd in DUO / SQUAD: the teams (team_of, ally, members,
// team_leader), the knocked teammates (a fighter's knocked, revived_by and slot) and the revives (revive_candidate,
// start_revive, cancel_revive). The squad lane's team arena implements it and hands it to each of its bots
// (Bot.JoinTeam, as team_arena.gd _spawn_fighters sets b.enemies and b.allies); a bot without one plays the 1 vs 1:
// no enemies or allies, its target the one opponent configure gave it.
using System.Collections.Generic;

namespace WolfArena.Game
{
    /// team_arena.gd as a bot reads it (offline every fighter runs on this phone; online the team arena answers for the
    /// fighters it runs).
    public interface IBotTeam
    {
        /// team_of(f): f's team, 0 or 1 (-1 for null).
        int TeamOf(FighterBase f);

        /// ally(f): on the player's team (the player too).
        bool Ally(FighterBase f);

        /// members(t): team t's fighters, in roster slot order.
        IReadOnlyList<FighterBase> Members(int team);

        /// team_leader(t): the flag in the HUD's team list (null when this phone knows none).
        FighterBase TeamLeader(int team);

        /// revive_candidate(f): a KNOCKED teammate within Fighter.REVIVE_RANGE of `f` (who is UP), nearest first; null
        /// when none.
        FighterBase ReviveCandidate(FighterBase f);

        /// start_revive(f, target): `f` starts reviving `target` (Fighter.REVIVE_S standing still next to it).
        bool StartRevive(FighterBase f, FighterBase target);

        /// cancel_revive(f): `f`'s revive stops.
        void CancelRevive(FighterBase f);

        /// f.knocked: down on the floor, waiting for a revive.
        bool Knocked(FighterBase f);

        /// f.revived_by: the teammate reviving the knocked `f` now (null: nobody; it bleeds).
        FighterBase RevivedBy(FighterBase f);

        /// f.slot: its roster slot (Game.team_match).
        int SlotOf(FighterBase f);

        /// [Unity only] The one bot that helps the knocked player `down` up now: it goes to him, the others stay at their work. Null: he is
        /// not down, or nobody could do it in time (BotRules.HelpsInTime).
        FighterBase HelperOf(FighterBase down);
    }
}
