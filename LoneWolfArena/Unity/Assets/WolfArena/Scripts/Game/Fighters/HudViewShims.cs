// TODO(hud2): stand-ins for what main has had since the hud lane's F7 (c13978e) and is not on this lane's base: the hud
// lane's contracts, Scripts/Game/Contracts/HudKitContracts.cs (IKitView, IHudFighterView, IHudPlayerView) and
// HudTeamContracts.cs (ITeamArenaView, ITeamFighterView), with the same members; and the members main's FighterBase.cs
// and Player.cs implement them with, line for line as main has them, so the fighters tell the HUD the same before and
// after the merge: FighterBase's IHudFighterView block (velocity: the motion state's in Unity's axes; the arena's root
// stands unturned at the origin), the player's IKitView, kit_at_death (the property and player.gd die()'s write),
// last_shot_time, can_see and grenade_arc. AT THE MERGE WITH MAIN: delete this file and its .meta (main declares every
// type and member in it; CS0101 / CS0102 / CS8646 while both stand). Keep Player.Views.cs (spectating_now, the one view
// main leaves as a stand-in) and delete main's `IFighterView IHudPlayerView.SpectatingNow() => null;` in Player.cs.
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    /// Read-only view of the player's kit for the HUD (kit index: GUN 0, FISTS 1, SIDE 2).
    public interface IKitView
    {
        /// weapons.size(): the weapons carried (the fists and the sidearm come with the round's gun).
        int KitSize { get; }
        /// weapons[index].ammo (0 for an index not carried).
        int AmmoOf(int index);
        /// weapons[index].reserve (0 for an index not carried).
        int ReserveOf(int index);
        /// Fighter.awaiting_pick: the round's gun is still being picked (only the fists may be drawn).
        bool AwaitingPick { get; }
    }

    /// Read-only view of a fighter for the HUD (fighter.gd), beyond IFighterView.
    public interface IHudFighterView
    {
        /// hp_max: a room's HP rule (Fighter.MAX_HP, 200, otherwise).
        float HpMax { get; }
        /// healing: a medkit is being used.
        bool Healing { get; }
        /// heal_left: the seconds of healing still to come.
        float HealLeft { get; }
        /// head_position(): the head hit box's centre, Unity space.
        Vector3 HeadPosition { get; }
        /// chest_position(): the chest hit box's centre, Unity space.
        Vector3 ChestPosition { get; }
        /// aim_yaw: where it looks, Godot radians about +Y (0 faces Godot's -Z).
        float AimYawGodot { get; }
        /// velocity, Unity space (a footstep's footprint points along it).
        Vector3 Velocity { get; }
    }

    /// Read-only view of the player for the HUD (player.gd), beyond IPlayerControls.
    public interface IHudPlayerView
    {
        /// spectating_now(): out of the round, the fighter the camera follows (null otherwise).
        IFighterView SpectatingNow();
        /// kit_at_death: {"walls", "frags", "medkits"} the player carried when eliminated, {} otherwise.
        GDict KitAtDeath { get; }
        /// last_shot_time: the player's last shot, in seconds of the app's clock (-99 before the first): the
        /// registered IClock's TicksMs / 1000, else Time.realtimeSinceStartupAsDouble.
        double LastShotTime { get; }
        /// can_see(point): nothing solid between the player's eyes and `point` (Unity space).
        bool CanSee(Vector3 point);
        /// grenade_arc(): where a frag thrown now would fly, Unity space, ending where it lands (empty: no grenade).
        Vector3[] GrenadeArc();
        /// arc_normal: the surface the last GrenadeArc() ends on (Unity space, unit length).
        Vector3 ArcNormal { get; }
    }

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

    // main's FighterBase.cs (hud F7): IHudFighterView, what hud.gd reads of a fighter (FighterBase.cs's class line lists the
    // interface, as main's does)
    public abstract partial class FighterBase
    {
        float IHudFighterView.HpMax => (float)HpMax;
        bool IHudFighterView.Healing => motion.Healing;
        float IHudFighterView.HealLeft => (float)HealLeft;
        Vector3 IHudFighterView.HeadPosition => HeadPosition();
        Vector3 IHudFighterView.ChestPosition => ChestPosition();
        float IHudFighterView.AimYawGodot => (float)motion.AimYaw;
        Vector3 IHudFighterView.Velocity => GodotSpace.ToUnity(motion.Velocity);
    }

    // main's Player.cs (hud F7): IKitView and IHudPlayerView but spectating_now (Player.Views.cs), what hud.gd reads of the
    // player
    public sealed partial class Player : IKitView, IHudPlayerView
    {
        int IKitView.KitSize => WeaponCount;
        int IKitView.AmmoOf(int index) => index >= 0 && index < WeaponCount ? WeaponAt(index).Ammo : 0;
        int IKitView.ReserveOf(int index) => index >= 0 && index < WeaponCount ? WeaponAt(index).Reserve : 0;

        /// <summary>
        /// player.gd kit_at_death: {"walls", "frags", "medkits"} the player still carried when eliminated (Die), {} before
        /// its first elimination; the HUD shows it only while the player is out of the round.
        /// </summary>
        public GDict KitAtDeath { get; private set; } = new GDict();

        // player.gd die()'s `if alive: kit_at_death = {...}`, after put_away_item (Player.Spectate.cs NoteDeath calls it at
        // the start of die(); main's Player.Die writes it itself, before the fighter's die)
        partial void KeepKitAtDeath()
        {
            if (motion.Alive)
                KitAtDeath = new GDict { ["walls"] = (long)Shields, ["frags"] = (long)Grenades, ["medkits"] = (long)Medkits };
        }

        // last_shot_time on the app's clock, as the HUD reads it (UiTime.TicksMs / 1000: the registered IClock's, else the
        // whole milliseconds of realtimeSinceStartupAsDouble, as Godot's get_ticks_msec): FighterBase.LastShotTime is on
        // FighterBase.Clock, so the shot's age carries over; -99 before the first shot
        double IHudPlayerView.LastShotTime => LastShotTime <= -99.0 ? -99.0 : AppSeconds() - (Now() - LastShotTime);

        static double AppSeconds() =>
            (Services.TryGet<IClock>(out var clock) ? clock.TicksMs : (long)(Time.realtimeSinceStartupAsDouble * 1000.0)) / 1000.0;

        bool IHudPlayerView.CanSee(Vector3 point) => CanSee(point);

        // grenade_arc() as the HUD's array: GrenadeArc's points, in an array of that length kept for the next call of the
        // same length (the arc is drawn every frame a grenade is in hand: nothing allocated per frame once seen)
        Vector3[][] arcArrays;

        Vector3[] IHudPlayerView.GrenadeArc()
        {
            var points = GrenadeArc();
            int n = points.Count;
            arcArrays ??= new Vector3[GrenadeRules.ARC_STEPS + 2][];
            Vector3[] a = arcArrays[n] ??= new Vector3[n];
            for (int i = 0; i < n; i++)
                a[i] = points[i];
            return a;
        }
    }
}
