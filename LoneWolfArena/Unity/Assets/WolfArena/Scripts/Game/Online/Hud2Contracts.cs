// netarena lane: Assets/WolfArena/Scripts/Game/Online/Hud2Contracts.cs, assembly WolfArena.Game (namespace WolfArena.Game).
// TODO(hud2): a stand-in for the hud lane's own contract files, Scripts/Game/Contracts/HudKitContracts.cs,
// HudTeamContracts.cs and HudNetContracts.cs, which are not on this lane's base. The views below carry the names and
// members those contracts give them, in the namespace the HUD looks them up in (WolfArena.Game), so the online match's
// controls, fighters, arena view and session (MatchControls, OnlineFighterView, OnlineArenaView, OnlineNetView)
// implement them now. Delete this file when hud2's contracts merge: they declare the same types, so the merge fails to
// compile until this one goes (nothing else changes: the members are the same; HudNetContracts.cs also brings
// HudNetRules, whose Hub() OnlineNetView.Voice then returns).
// What each member means is player.gd's, fighter.gd's, team_arena.gd's and cloud.gd's (the HUD reads them as hud.gd,
// hud_team.gd and hud_net.gd do):
//   IKitView          weapons.size(), weapons[i].ammo / .reserve, awaiting_pick (the weapon panel, SWITCH)
//   IHudFighterView   hp_max, healing, heal_left, head_position(), chest_position(), aim_yaw, velocity
//   IHudPlayerView    spectating_now(), kit_at_death, last_shot_time, can_see(point), grenade_arc(), arc_normal
//   ITeamArenaView    team_size, my_team, members(t), team_leader(t), status_of(f), revive_candidate(f),
//                     revive_progress(target), spectated(), start_revive(f, target), cancel_revive(f), spectate_next()
//   ITeamFighterView  knocked, knock_hp, reviving
//   IHudNetLink       Game.session (cloud.gd) as hud_net.gd and hud.gd's online parts read and call it
//   IHudVoice         NetVoice.hub()'s instance half
//   IAwayFighterView  RemoteFighter.away (hud.gd _draw_away)
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game
{
    /// The player's kit for the HUD (kit index: GUN 0, FISTS 1, SIDE 2). TODO(hud2): hud2's contract replaces this.
    public interface IKitView
    {
        int KitSize { get; }
        int AmmoOf(int index);
        int ReserveOf(int index);
        bool AwaitingPick { get; }
    }

    /// A fighter for the HUD beyond IFighterView. TODO(hud2): hud2's contract replaces this.
    public interface IHudFighterView
    {
        float HpMax { get; }
        bool Healing { get; }
        float HealLeft { get; }
        Vector3 HeadPosition { get; }
        Vector3 ChestPosition { get; }
        float AimYawGodot { get; }
        Vector3 Velocity { get; }
    }

    /// The player for the HUD beyond IPlayerControls. TODO(hud2): hud2's contract replaces this.
    public interface IHudPlayerView
    {
        IFighterView SpectatingNow();
        GDict KitAtDeath { get; }
        double LastShotTime { get; }
        bool CanSee(Vector3 point);
        Vector3[] GrenadeArc();
        Vector3 ArcNormal { get; }
    }

    /// team_arena.gd's API the HUD reads and calls (hud_team.gd). TODO(hud2): hud2's contract replaces this.
    public interface ITeamArenaView
    {
        /// team_size: players a team (2 DUO, 4 SQUAD): more than 1 gives the HUD its team layer.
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

    /// A fighter in DUO / SQUAD (fighter.gd). TODO(hud2): hud2's contract replaces this.
    public interface ITeamFighterView
    {
        /// knocked: down on the floor, waiting for a revive.
        bool Knocked { get; }
        /// knock_hp: what is left of Fighter.KNOCK_HP (100) while knocked.
        float KnockHp { get; }
        /// reviving: the knocked teammate it revives now (null: none).
        IFighterView Reviving { get; }
    }

    /// Game.session (cloud.gd) as the match HUD reads and calls it. TODO(hud2): hud2's contract replaces this.
    public interface IHudNetLink
    {
        /// in_session: this phone is in a match session.
        bool InSession { get; }
        /// my_id: this phone's player id.
        string MyId { get; }
        /// session_multi: an all-human DUO / SQUAD match (a roster), not the 1 vs 1 session.
        bool SessionMulti { get; }
        /// session_roster: the all-human match's players, each {"id", "name", "team"}.
        IReadOnlyList<GDict> SessionRoster { get; }
        /// opponent: the 1 vs 1's other player {"id", "name", "bundle"}.
        GDict Opponent { get; }
        /// voice_mate(id): that player counts as GROUP for voice (a teammate of this match).
        bool VoiceMate(string id);
        /// voice_mates(): how many players count as GROUP in the match.
        long VoiceMates();
        /// team_line_mates(): the live teammates and how many of them take TEAM lines.
        (long Mates, long Takers) TeamLineMates();
        /// match_ping(): the round trip of the path the match state takes, ms (-1: offline or not measured).
        long MatchPing();
        /// link_tag(): "DIRECT", "DIRECT n/m" or "RELAY".
        string LinkTag();
        /// rejoining(): this phone is rejoining its match (RECONNECTING...).
        bool Rejoining();
        /// signal chat_from(text, from_id, team_only): a chat line of another player.
        event Action<string, string, bool> ChatFrom;
        /// signal sticker_from(id, from_id): a sticker (NetChat.STICKERS id) of another player.
        event Action<long, string> StickerFrom;
        /// send_chat(text, team_only): "" when it went out, else why not ("WAIT", "OFF", "EMPTY", "NO TEAM", "OLD TEAM").
        string SendChat(string text, bool teamOnly = false);
        /// send_quick(id, team_only): a quick phrase by id, the same answers.
        string SendQuick(long id, bool teamOnly = false);
        /// send_sticker(id): "" when it went out, else "WAIT", "OFF" or "EMPTY".
        string SendSticker(long id);
        /// send_marker(pos): the player's map marker to the own team; "" when placed, else "WAIT", "OFF", "NO TEAM".
        string SendMarker(Vector3 pos);
        /// live_markers(): the team's markers still live, each player id with its point, into `into` (cleared first).
        void LiveMarkers(List<KeyValuePair<string, Vector3>> into);
        /// friend_asked(id) (Game.cloud_service()): a friend request to that player is waiting.
        bool FriendAsked(string id);
        /// request_friend(id) (Game.cloud_service()): sends a friend request; true when it went out.
        bool RequestFriend(string id);
        /// NetVoice.hub() while this session has voice (null: none).
        IHudVoice Voice { get; }
    }

    /// NetVoice.hub(): the voice's instance half the match HUD reads and calls. TODO(hud2): hud2's contract replaces this.
    public interface IHudVoice
    {
        bool PttHeld { get; set; }
        bool Capturing { get; }
        bool NoInput { get; }
        event Action MicRefused;
        void ToggleSpeaker();
        bool AskMic();
        void SetMicMode(int m);
        void SetSpeakerMode(int m);
        void SetPushToTalk(bool on);
        bool Speaking(string id);
    }

    /// RemoteFighter.away: the fighter's player is away (frozen until it is back: RECONNECTING). TODO(hud2): hud2's
    /// contract replaces this.
    public interface IAwayFighterView
    {
        bool Away { get; }
    }
}
