// CONTRACT: Assets/WolfArena/Scripts/Game/Contracts/ArenaContracts.cs
// Owner: the arena lane. Completed in v1 from design/INTERFACES.txt "Arena" (lines 7-108) and "Player"
// (257-308) at the Godot pin 19eeff1 by the mirror rule (snake_case -> PascalCase, the same parameters and
// defaults). The owner may ADD members; changing one another lane calls goes through the integrator.
// Assembly WolfArena.Game (engine-facing): the seams between the world, arena and hud lanes. Positions are
// Unity space (GodotSpace converts); yaw / pitch values named "Godot" stay Godot radians.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game
{
    /// What the HUD, the minimap, the scoreboard and the menus read from any fighter (fighter.gd's public
    /// state: the player, a bot, a RemoteFighter). The arena lane's Fighter implements it.
    public interface IFighterView
    {
        string DisplayName { get; }                  // display_name
        bool IsPlayer { get; }                       // is_player
        bool Alive { get; }
        float Hp { get; }                            // 0 .. Fighter.MAX_HP (200)
        int Team { get; }                            // -1 the 1 vs 1, else 0 / 1
        string PlayerId { get; }                     // the player id for a friend request; "" for a bot
        Vector3 Position { get; }                    // global_position in Unity space
        float DrawnYawGodot { get; }                 // Fighter.drawn_yaw(), Godot radians
    }

    /// What the HUD and menus read from the arena (INTERFACES.txt "Arena -> read by HUD / menus").
    public interface IArenaView
    {
        int Phase { get; }                           // PREP 0, FIGHT 1, END 2, BREAK 3
        float PrepLeft { get; }
        float TimeLeft { get; }
        float Elapsed { get; }
        float MatchTime { get; }
        int RoundIndex { get; }
        int RoundsToWin { get; }
        int ScorePlayer { get; }                     // score["player"]
        int ScoreBot { get; }                        // score["bot"]
        string PickedWeapon { get; }
        string PickNote { get; }
        string Mode { get; }                         // "training" | "lonewolf" (a key of Game.MODE_NAMES)
        string ModeName { get; }
        bool Practice { get; }                       // the target dummy
        bool Online { get; }
        int Stage();                                 // RoundRules stage(): 1 or 2
        float StageLeft();                           // what the top clock shows
        string ZoneState { get; }                    // "stationary" | "shrinking" | "closed"
        float ZoneRadius { get; }
        Vector3 ZoneCenter { get; }
        /// [Unity only] The middle of the place that stays dry to this round's end; null: not known, or no flood.
        Vector3? ZoneGoal => null;
        string ZoneWarning { get; }                  // text or ""
        /// [Unity only] ZoneWarning is for who stands in the water (the big map's; the halls' HUD sees it by InZone).
        bool ZoneDanger => false;
        float ZoneNext();
        bool InZone(Vector3 pos);
        bool QuietStageChange();
        IReadOnlyDictionary<int, string> Picks { get; }     // pick round -> gun id
        IReadOnlyDictionary<string, int> PickCooldowns();   // gun id -> rounds left (RoundRules.cooldowns)
        string PreselectedPick();
        string LegalPick(string id);
        GDict EliminatedBy { get; }                  // {} or {"cause", "name", "gun", "gun_id", "damage"}; in a team's round also "knock", the same of who took him down
        string WatchedPlayerId(IFighterView f);
        IReadOnlyList<IFighterView> Fighters { get; }
        IFighterView Player { get; }
        IFighterView Bot { get; }                    // null when there is none
        string MapName { get; }
        Rect MapRect { get; }                        // Godot X / Z area of the minimap
        Texture MinimapTexture { get; }              // null for the first frames
        IReadOnlyList<Rect> Obstacles { get; }       // Godot X / Z footprints
        /// [{name, me, alive, hp, kills, damage, headshots, accuracy, rounds, weapon, deaths}]
        IReadOnlyList<GDict> ScoreboardRows();
        void OpenPause();                            // the HUD's pause_pressed
        void RecordLeft();                           // the pause menu's QUIT MATCH
        void Repick();                               // CHANGE GUN (TRAINING GROUND): the weapon pick mid-fight
    }

    /// player.gd's API that the HUD's touch controls call, and the state the HUD shows (INTERFACES.txt
    /// "Player"). Implemented by the arena lane's Player.
    public interface IPlayerControls
    {
        IFighterView Fighter { get; }
        Vector2 MoveDir { get; set; }                // move_dir: joystick, length 0..1, y forward
        void SetSprint(bool on);
        void AddLook(Vector2 relPx, bool fromFireButton = false);    // a drag in screen pixels (y down), not in canvas units
        void LookBegin();
        void LookEnd();
        void SetFiring(bool on);
        void ToggleAds();
        void DoJump();
        bool ToggleCrouch();                         // false: no room for the new stance (the HUD says NO ROOM)
        bool ToggleProne();
        void DoReload();
        void SelectWeapon(int index);                // kit index: GUN 0, FISTS 1, SIDE 2
        void UseMedkit();
        void UseShield();
        void UseGrenade();
        void PutAwayItem();                          // the item in hand goes back; a FIRE that is held then throws nothing
        void ForgetAimHold();
        void StartFreeLook();
        void AddFreeLook(Vector2 relPx);             // the eye button's drag, in screen pixels too
        void EndFreeLook();
        bool IsFreeLooking();
        void CancelInput();
        bool Alive { get; }
        float Hp { get; }
        int Ammo { get; }                            // weapons[current].ammo
        int Mag { get; }                             // weapons[current].def mag size
        int Reserve { get; }
        bool Infinite { get; }
        bool Reloading { get; }
        float ReloadProgress();
        int Current { get; }
        string WeaponId(int index);                  // weapons[i].def id ("" when none)
        int Stance { get; }                          // Fighter.Stance: STAND 0, CROUCH 1, PRONE 2
        bool Sprinting { get; }
        bool Ads { get; }
        bool IsScoped();
        string ScopeType();                          // "reddot" | "sniper" | "none"
        bool Healing { get; }
        float HealProgress();
        int Medkits { get; }
        int Shields { get; }
        int Grenades { get; }
        string ReadyItem { get; }                    // "wall" | "grenade" | ""
        bool CrosshairOnTarget { get; }
        bool CrosshairBlocked { get; }               // cover before the muzzle stops a shot of now ...
        Vector3 CrosshairBlockedAt { get; }          // ... here (MuzzleCover)
        float CurrentSpread();                       // degrees
        bool Firing { get; }
        bool HoldFire { get; }                       // prep: cannot shoot
        /// [Unity only] Whether this player has emotes; plays one (Core.Rules' Emotes; false: not now, he does something
        /// else); the one he makes (Emotes.None: none).
        bool EmotesOn => false;
        bool PlayEmote(int emote) => false;
        int Emote => WolfArena.Core.Rules.Character.Emotes.None;
        Camera Camera { get; }
        /// hit_landed(target, amount, headshot, pos, killed): once for a shot's head part, once for its body part.
        event Action<IFighterView, float, bool, Vector3, bool> HitLanded;
        /// damaged(amount, from_pos, headshot, attacker)
        event Action<float, Vector3, bool, IFighterView> Damaged;
        /// stance_refused(stance): a jump from a crouch or prone found no room to stand up (the HUD says NO ROOM).
        event Action<int> StanceRefused;
        /// [Unity only] There is no room for the shield wall that was asked for (the HUD says NO ROOM).
        event Action WallRefused;
    }
}
