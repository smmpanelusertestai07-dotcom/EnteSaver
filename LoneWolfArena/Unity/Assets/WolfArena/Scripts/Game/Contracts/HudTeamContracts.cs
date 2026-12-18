// CONTRACT (the hud lane's own): Assets/WolfArena/Scripts/Game/Contracts/HudTeamContracts.cs
// What the HUD's DUO / SQUAD layer (HudTeam: scripts/hud_team.gd) and the scoreboard's team rows (HudPanels) use of a
// team arena (scripts/team_arena.gd) and of its fighters (fighter.gd), beyond IArenaView and IFighterView, by the
// mirror rule (snake_case -> PascalCase, the same parameters). The arena lane's team arena may implement
// ITeamArenaView, and its fighters ITeamFighterView; until one does, the HUD has no team layer (the 1 vs 1's HUD).
// The calls (StartRevive, CancelRevive, SpectateNext) are the HUD's REVIVE / STOP and NEXT buttons.
using System.Collections.Generic;

namespace WolfArena.Game
{
    /// team_arena.gd's API the HUD reads and calls (hud_team.gd reads nothing else of it).
    public interface ITeamArenaView
    {
        /// team_size: players a team (2 DUO, 4 SQUAD): more than 1 gives the HUD its team layer (HudTeam.wanted).
        int TeamSize { get; }
        /// my_team: the player's team (0 / 1).
        int MyTeam { get; }
        /// members(t): team `t`'s fighters in slot order (the player too).
        IReadOnlyList<IFighterView> Members(int team);
        /// team_leader(t): the leader the team list flags (null: no flag).
        IFighterView TeamLeader(int team);
        /// status_of(f): "up" | "knocked" | "out" | "left" this round.
        string StatusOf(IFighterView f);
        /// revive_candidate(f): a knocked teammate in reach of `f` (who is up), nearest first; null: none.
        IFighterView ReviveCandidate(IFighterView f);
        /// revive_progress(target): 0..1 while a teammate revives `target`, -1 when nobody does.
        float ReviveProgress(IFighterView target);
        /// spectated(): whom the camera follows while the player is out (null: the player's own view).
        IFighterView Spectated();
        /// start_revive(f, target): REVIVE (false when it cannot start).
        bool StartRevive(IFighterView f, IFighterView target);
        /// cancel_revive(f): REVIVE's second tap (STOP).
        void CancelRevive(IFighterView f);
        /// spectate_next(): out of the round, the camera to the next teammate still up (NEXT).
        void SpectateNext();
    }

    /// [sp-voice, Unity only] Whose voice a fighter of the team list is: the team HUD's speaking indicators (HudTeam) ask
    /// the voice (IHudVoice.Speaking, IVoiceLevels, the session's mutes) by this id. The fighter views carry no player id
    /// (IFighterView.PlayerId is "" online: the match server never says whose account plays a seat), so a team arena whose
    /// fighters are other phones' players implements this next to ITeamArenaView (online: the ids the match's talk room
    /// heard on the seats, the ones the HUD's SessionRoster and the voice's frames carry). A match against bots does not:
    /// only this phone's own row shows its voice. Asked every frame: nothing allocates.
    public interface ITeamVoiceIds
    {
        /// The voice's id of `f`'s player; "" when not known (a bot, a seat nobody heard yet) and for this phone's own
        /// fighter (the HUD asks for that one as HudNetRules.ME, which is "").
        string VoiceIdOf(IFighterView f);
    }

    /// A fighter in DUO / SQUAD (fighter.gd): knocked and what is left of its knock HP, the teammate it revives.
    public interface ITeamFighterView
    {
        /// knocked: down on the floor, waiting for a revive.
        bool Knocked { get; }
        /// knock_hp: what is left of Fighter.KNOCK_HP (100) while knocked.
        float KnockHp { get; }
        /// reviving: the knocked teammate it revives now (null: none).
        IFighterView Reviving { get; }
    }
}
