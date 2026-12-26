// HudPlayer (hud lane): the player as hud.gd drives and reads it (its `player`: IPlayerControls, and IKitView when the
// player has it), safe from the members whose Godot code comes later. The arena lane's Player fills IPlayerControls
// in steps, and until a member's step it throws NotSupportedException ("comes with unity/arena STEP ..."); the HUD
// binds the player before that, so from the first time a member throws so, the HUD goes without it: a call is
// dropped, a read gives what the HUD editor's preview shows (the default pick's full magazine, no items, standing).
// The stick, the look and the stance work meanwhile. Only NotSupportedException is taken so: any other error goes on
// as it would from the player. Per frame nothing is allocated.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.UI.Hud
{
    public sealed class HudPlayer
    {
        /// The members the HUD uses, one bit each in `missing`.
        enum M
        {
            MoveDir, SetSprint, AddLook, LookBegin, LookEnd, SetFiring, ToggleAds, DoJump, ToggleCrouch, ToggleProne,
            DoReload, SelectWeapon, UseMedkit, UseShield, UseGrenade, StartFreeLook, AddFreeLook, EndFreeLook,
            IsFreeLooking, CancelInput, Alive, Hp, Ammo, Mag, Reserve, Infinite, Reloading, ReloadProgress, Current,
            WeaponId, Stance, Sprinting, Ads, IsScoped, ScopeType, Healing, HealProgress, Medkits, Shields, Grenades,
            ReadyItem, CrosshairOnTarget, CurrentSpread, Firing, HoldFire, Camera, KitSize, AmmoOf, ReserveOf,
            AwaitingPick, HpMax, HealLeft, HeadPosition, ChestPosition, SpectatingNow, KitAtDeath, LastShotTime, CanSee,
            GrenadeArc, ArcNormal, AimYaw, PutAwayItem, CrosshairBlocked, CrosshairBlockedAt,
        }

        /// Fighter.Stance
        public const int STAND = 0;
        public const int CROUCH = 1;
        public const int PRONE = 2;
        /// Fighter.MAX_HP
        public const float MAX_HP = 200f;
        /// fighter.gd: a medkit heals HEAL_AMOUNT at HEAL_RATE HP/s after its wind-up.
        public const float HEAL_RATE = 25f;
        public const float HEAL_AMOUNT = 75f;

        readonly IPlayerControls p;
        readonly IKitView kit;
        // (asked for each time: online the room gives the player his body after the HUD is bound, and a new one after a comeback)
        IHudFighterView body => p as IHudFighterView ?? SafeFighter(p) as IHudFighterView;
        readonly IHudPlayerView view;
        readonly Player concrete;
        ulong missing;

        public HudPlayer(IPlayerControls controls)
        {
            p = controls ?? throw new ArgumentNullException(nameof(controls));
            kit = controls as IKitView;
            view = controls as IHudPlayerView;
            concrete = controls as Player;
        }

        static IFighterView SafeFighter(IPlayerControls c)
        {
            try
            {
                return c.Fighter;
            }
            catch (NotSupportedException)
            {
                return null;
            }
        }

        /// The player bound.
        public IPlayerControls Controls => p;

        /// Whether the HUD went without `member` (a name of IPlayerControls or IKitView) since it threw
        /// NotSupportedException (for the tests).
        public bool Lacks(string member) => Enum.TryParse(member, out M m) && !Has(m);

        bool Has(M m) => (missing & (1UL << (int)m)) == 0;

        void Lose(M m, NotSupportedException e)
        {
            missing |= 1UL << (int)m;
            Debug.Log("WolfArena: the HUD goes without Player." + m + " for now (" + e.Message + ")");
        }

        // A call without arguments, a read: their lambdas capture nothing (made once).
        void Call(M m, Action<IPlayerControls> call)
        {
            if (!Has(m))
                return;
            try
            {
                call(p);
            }
            catch (NotSupportedException e)
            {
                Lose(m, e);
            }
        }

        T Read<T>(M m, Func<IPlayerControls, T> read, T fallback)
        {
            if (Has(m))
            {
                try
                {
                    return read(p);
                }
                catch (NotSupportedException e)
                {
                    Lose(m, e);
                }
            }
            return fallback;
        }

        // ------------------------------------------------------------------ the controls (player.gd's API)

        public Vector2 MoveDir
        {
            get => Read(M.MoveDir, c => c.MoveDir, Vector2.zero);
            set
            {
                if (!Has(M.MoveDir))
                    return;
                try
                {
                    p.MoveDir = value;
                }
                catch (NotSupportedException e)
                {
                    Lose(M.MoveDir, e);
                }
            }
        }

        public void SetSprint(bool on)
        {
            if (!Has(M.SetSprint))
                return;
            try
            {
                p.SetSprint(on);
            }
            catch (NotSupportedException e)
            {
                Lose(M.SetSprint, e);
            }
        }

        public void AddLook(Vector2 relPx, bool fromFireButton)
        {
            if (!Has(M.AddLook))
                return;
            try
            {
                p.AddLook(relPx, fromFireButton);
            }
            catch (NotSupportedException e)
            {
                Lose(M.AddLook, e);
            }
        }

        public void LookBegin() => Call(M.LookBegin, c => c.LookBegin());
        public void LookEnd() => Call(M.LookEnd, c => c.LookEnd());

        public void SetFiring(bool on)
        {
            if (!Has(M.SetFiring))
                return;
            try
            {
                p.SetFiring(on);
            }
            catch (NotSupportedException e)
            {
                Lose(M.SetFiring, e);
            }
        }

        public void ToggleAds() => Call(M.ToggleAds, c => c.ToggleAds());
        public void DoJump() => Call(M.DoJump, c => c.DoJump());
        /// toggle_crouch() / toggle_prone(): false when the body has no room for the new stance (a member still to come:
        /// true, nothing to tell).
        public bool ToggleCrouch() => Read(M.ToggleCrouch, c => c.ToggleCrouch(), true);
        public bool ToggleProne() => Read(M.ToggleProne, c => c.ToggleProne(), true);
        public void DoReload() => Call(M.DoReload, c => c.DoReload());

        public void SelectWeapon(int index)
        {
            if (!Has(M.SelectWeapon))
                return;
            try
            {
                p.SelectWeapon(index);
            }
            catch (NotSupportedException e)
            {
                Lose(M.SelectWeapon, e);
            }
        }

        public void UseMedkit() => Call(M.UseMedkit, c => c.UseMedkit());
        public void UseShield() => Call(M.UseShield, c => c.UseShield());
        public void UseGrenade() => Call(M.UseGrenade, c => c.UseGrenade());
        public void PutAwayItem() => Call(M.PutAwayItem, c => c.PutAwayItem());
        public void StartFreeLook() => Call(M.StartFreeLook, c => c.StartFreeLook());

        public void AddFreeLook(Vector2 relPx)
        {
            if (!Has(M.AddFreeLook))
                return;
            try
            {
                p.AddFreeLook(relPx);
            }
            catch (NotSupportedException e)
            {
                Lose(M.AddFreeLook, e);
            }
        }

        public void EndFreeLook() => Call(M.EndFreeLook, c => c.EndFreeLook());
        public bool IsFreeLooking() => Read(M.IsFreeLooking, c => c.IsFreeLooking(), false);
        public void CancelInput() => Call(M.CancelInput, c => c.CancelInput());

        // ------------------------------------------------------------------ what the HUD shows

        public bool Alive => Read(M.Alive, c => c.Alive, true);
        public float Hp => Read(M.Hp, c => c.Hp, MAX_HP);
        public bool Infinite => Read(M.Infinite, c => c.Infinite, false);
        public bool Reloading => Read(M.Reloading, c => c.Reloading, false);
        public float ReloadProgress() => Read(M.ReloadProgress, c => c.ReloadProgress(), 0f);
        public int Current => Read(M.Current, c => c.Current, HudKit.GUN);
        public int Stance => Read(M.Stance, c => c.Stance, STAND);
        public bool Sprinting => Read(M.Sprinting, c => c.Sprinting, false);
        public bool Ads => Read(M.Ads, c => c.Ads, false);
        public bool IsScoped() => Read(M.IsScoped, c => c.IsScoped(), false);
        public string ScopeType() => Read(M.ScopeType, c => c.ScopeType(), "none") ?? "none";
        public bool Healing => Read(M.Healing, c => c.Healing, false);
        public float HealProgress() => Read(M.HealProgress, c => c.HealProgress(), 0f);
        public int Medkits => Read(M.Medkits, c => c.Medkits, 0);
        /// He stands in the water: no med kit is begun there.
        public bool InFlood => view != null && view.InFlood;
        public int Shields => Read(M.Shields, c => c.Shields, 0);
        public int Grenades => Read(M.Grenades, c => c.Grenades, 0);
        public string ReadyItem => Read(M.ReadyItem, c => c.ReadyItem, "") ?? "";
        public bool CrosshairOnTarget => Read(M.CrosshairOnTarget, c => c.CrosshairOnTarget, false);
        public bool CrosshairBlocked => Read(M.CrosshairBlocked, c => c.CrosshairBlocked, false);
        public Vector3 CrosshairBlockedAt => Read(M.CrosshairBlockedAt, c => c.CrosshairBlockedAt, Vector3.zero);
        public float CurrentSpread() => Read(M.CurrentSpread, c => c.CurrentSpread(), 0f);
        public bool Firing => Read(M.Firing, c => c.Firing, false);
        public bool HoldFire => Read(M.HoldFire, c => c.HoldFire, false);
        public Camera Camera => Read<Camera>(M.Camera, c => c.Camera, null);

        /// weapons[index].def id ("" when none; the default loadout's while the player does not tell).
        public string WeaponId(int index)
        {
            if (Has(M.WeaponId))
            {
                try
                {
                    return p.WeaponId(index) ?? "";
                }
                catch (NotSupportedException e)
                {
                    Lose(M.WeaponId, e);
                }
            }
            return HudKit.LoadoutId(index);
        }

        /// The weapon in hand's id (player.weapon().def).
        public string CurrentId => WeaponId(Current);

        /// weapons[current].ammo (a full magazine while the player does not tell).
        public int Ammo
        {
            get
            {
                if (Has(M.Ammo))
                {
                    try
                    {
                        return p.Ammo;
                    }
                    catch (NotSupportedException e)
                    {
                        Lose(M.Ammo, e);
                    }
                }
                return HudKit.Mag(CurrentId);
            }
        }

        public int Mag
        {
            get
            {
                if (Has(M.Mag))
                {
                    try
                    {
                        return p.Mag;
                    }
                    catch (NotSupportedException e)
                    {
                        Lose(M.Mag, e);
                    }
                }
                return HudKit.Mag(CurrentId);
            }
        }

        public int Reserve
        {
            get
            {
                if (Has(M.Reserve))
                {
                    try
                    {
                        return p.Reserve;
                    }
                    catch (NotSupportedException e)
                    {
                        Lose(M.Reserve, e);
                    }
                }
                return HudKit.Reserve(CurrentId);
            }
        }

        /// weapon_state.gd can_reload() of the weapon in hand.
        public bool CanReload() => !Infinite && !Reloading && Ammo < Mag && Reserve > 0;

        // ------------------------------------------------------------------ the fighter and the player (IHudFighterView,
        // IHudPlayerView): what the HP block, the hits, the minimap and the cards read

        /// The player as a fighter (player.fighter: the player itself).
        public IFighterView Fighter => SafeFighter(p);

        /// Where the player's feet are (global_position), Unity space.
        public Vector3 Position => Fighter?.Position ?? Vector3.zero;

        /// The player's own body (its transform: the controls' component), which HudNet's marker ray skips; null when
        /// the controls are no component (the tests' stand-ins).
        public Transform Body => (p as Component) != null ? ((Component)p).transform : null;

        /// hp_max (Fighter.MAX_HP while the player does not tell).
        public float HpMax => body != null ? ReadOf(M.HpMax, body, b => b.HpMax, MAX_HP) : MAX_HP;

        /// His feet are off the floor, and how fast he goes up (m/s): a jump, a step off an edge.
        public bool InAir => body?.InAir ?? false;
        public float Rise => body?.Velocity.y ?? 0f;

        /// heal_left (0 while the player does not tell).
        public float HealLeft => body != null ? ReadOf(M.HealLeft, body, b => b.HealLeft, 0f) : 0f;

        /// chest_position() (a standing fighter's chest over the feet while the player does not tell).
        public Vector3 ChestPosition =>
            body != null ? ReadOf(M.ChestPosition, body, b => b.ChestPosition, HudFighters.ChestOf(Position)) : HudFighters.ChestOf(Position);

        /// aim_yaw (Godot radians): Player.AimYaw, else the view's, else the yaw the body is drawn at.
        public double AimYaw
        {
            get
            {
                if (concrete != null)
                    return concrete.AimYaw;
                float drawn = Fighter?.DrawnYawGodot ?? 0f;
                return body != null ? ReadOf(M.AimYaw, body, b => b.AimYawGodot, drawn) : drawn;
            }
        }

        /// spectating_now() (null while the player does not tell).
        public IFighterView SpectatingNow() => view != null ? ReadOf(M.SpectatingNow, view, v => v.SpectatingNow(), null) : null;

        /// kit_at_death ({} while the player does not tell).
        public GDict KitAtDeath => (view != null ? ReadOf(M.KitAtDeath, view, v => v.KitAtDeath, null) : null) ?? NoKit;

        static readonly GDict NoKit = new GDict();

        /// last_shot_time (-99, never, while the player does not tell).
        public double LastShotTime => view != null ? ReadOf(M.LastShotTime, view, v => v.LastShotTime, -99.0) : -99.0;

        /// can_see(point): true while the player does not tell (the HUD then asks only in front of the camera).
        public bool CanSee(Vector3 point)
        {
            if (view == null || !Has(M.CanSee))
                return true;
            try
            {
                return view.CanSee(point);
            }
            catch (NotSupportedException e)
            {
                Lose(M.CanSee, e);
                return true;
            }
        }

        /// grenade_arc() (empty while the player does not tell).
        public Vector3[] GrenadeArc() => (view != null ? ReadOf(M.GrenadeArc, view, v => v.GrenadeArc(), null) : null) ?? NoArc;

        static readonly Vector3[] NoArc = new Vector3[0];

        /// arc_normal (up while the player does not tell).
        public Vector3 ArcNormal => view != null ? ReadOf(M.ArcNormal, view, v => v.ArcNormal, Vector3.up) : Vector3.up;

        T ReadOf<TView, T>(M m, TView v, Func<TView, T> read, T fallback)
        {
            if (Has(m))
            {
                try
                {
                    return read(v);
                }
                catch (NotSupportedException e)
                {
                    Lose(m, e);
                }
            }
            return fallback;
        }

        // ------------------------------------------------------------------ the kit (IKitView)

        /// weapons.size() (the whole loadout while the player does not tell).
        public int KitSize => kit != null ? Read(M.KitSize, c => ((IKitView)c).KitSize, 3) : 3;

        /// weapons[index].ammo (its full magazine while the player does not tell).
        public int AmmoOf(int index)
        {
            if (kit != null && Has(M.AmmoOf))
            {
                try
                {
                    return kit.AmmoOf(index);
                }
                catch (NotSupportedException e)
                {
                    Lose(M.AmmoOf, e);
                }
            }
            return index == Current ? Ammo : HudKit.Mag(WeaponId(index));
        }

        /// weapons[index].reserve (its full reserve while the player does not tell).
        public int ReserveOf(int index)
        {
            if (kit != null && Has(M.ReserveOf))
            {
                try
                {
                    return kit.ReserveOf(index);
                }
                catch (NotSupportedException e)
                {
                    Lose(M.ReserveOf, e);
                }
            }
            return index == Current ? Reserve : HudKit.Reserve(WeaponId(index));
        }

        /// Fighter.awaiting_pick (false while the player does not tell).
        public bool AwaitingPick => kit != null && Read(M.AwaitingPick, c => ((IKitView)c).AwaitingPick, false);

        /// fighter.gd can_draw(index): in the kit, and before the pick only the fists.
        public bool CanDraw(int index) => index >= 0 && index < KitSize && (!AwaitingPick || index == HudKit.FISTS);

        /// What SWITCH draws next, the fighter's own rule (FighterBase.NextOf): the two guns change places.
        public int NextWeapon() => FighterBase.NextOf(Current, Loaded(HudKit.GUN), Loaded(HudKit.SIDE));

        bool Loaded(int index) => CanDraw(index) && AmmoOf(index) + ReserveOf(index) > 0;
    }
}

namespace WolfArena.UI.Hud
{
    /// What the HUD reads of any fighter (the bot, a remote player, the one watched), safe from the members whose Godot
    /// code comes later: a member that throws NotSupportedException for a kind of fighter is not asked of that kind again
    /// (logged once), and its stand-in is used, as HudPlayer does for the player. Per frame nothing is allocated.
    public static class HudFighters
    {
        /// A standing fighter's hit boxes over its feet (fighter.gd's skeleton at rest): what the HUD uses while a
        /// fighter does not tell (IHudFighterView).
        public const float HEAD_Y = 1.62f;
        public const float CHEST_Y = 1.28f;

        static readonly HashSet<Type> NoHp = new HashSet<Type>();

        public static Vector3 HeadOf(Vector3 feet) => feet + Vector3.up * HEAD_Y;

        public static Vector3 ChestOf(Vector3 feet) => feet + Vector3.up * CHEST_Y;

        /// hp (hp_max while the fighter does not tell).
        public static float Hp(IFighterView f)
        {
            if (f == null)
                return 0f;
            Type t = f.GetType();
            if (!NoHp.Contains(t))
            {
                try
                {
                    return f.Hp;
                }
                catch (NotSupportedException e)
                {
                    NoHp.Add(t);
                    Debug.Log("WolfArena: the HUD goes without " + t.Name + ".Hp for now (" + e.Message + ")");
                }
            }
            return HpMax(f);
        }

        /// hp_max (Fighter.MAX_HP while the fighter does not tell).
        public static float HpMax(IFighterView f) => f is IHudFighterView h ? h.HpMax : HudPlayer.MAX_HP;

        /// healing (false while the fighter does not tell).
        public static bool Healing(IFighterView f) => f is IHudFighterView h && h.Healing;

        /// heal_left (0 while the fighter does not tell).
        public static float HealLeft(IFighterView f) => f is IHudFighterView h ? h.HealLeft : 0f;

        /// head_position()
        public static Vector3 Head(IFighterView f) => f is IHudFighterView h ? h.HeadPosition : HeadOf(f.Position);

        /// chest_position()
        public static Vector3 Chest(IFighterView f) => f is IHudFighterView h ? h.ChestPosition : ChestOf(f.Position);

        /// aim_yaw (Godot radians; the drawn yaw while the fighter does not tell)
        public static double AimYaw(IFighterView f) => f is IHudFighterView h ? h.AimYawGodot : f.DrawnYawGodot;

        /// Where a footstep's footprint points, Godot X / Z, unit length: the fighter's velocity on the ground
        /// (footstep(): Vector2.UP below 0.1 m/s); while the fighter does not tell its velocity, where it looks.
        public static GVec2 StepDir(IFighterView f)
        {
            if (f is IHudFighterView h)
            {
                Vector3 v = h.Velocity;
                var g = new GVec2(v.x, -v.z);
                return g.Length() > 0.1f ? g.Normalized() : GVec2.UP;
            }
            double yaw = f.DrawnYawGodot;
            return new GVec2((float)-Math.Sin(yaw), (float)-Math.Cos(yaw));
        }
    }
}
