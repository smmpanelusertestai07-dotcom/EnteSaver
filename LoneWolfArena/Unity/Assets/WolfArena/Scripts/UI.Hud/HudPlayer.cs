// HudPlayer (hud lane): the player as hud.gd drives and reads it (its `player`: IPlayerControls, and IKitView when the
// player has it), safe from the members whose Godot code comes later. The arena lane's Player fills IPlayerControls
// in steps, and until a member's step it throws NotSupportedException ("comes with unity/arena STEP ..."); the HUD
// binds the player before that, so from the first time a member throws so, the HUD goes without it: a call is
// dropped, a read gives what the HUD editor's preview shows (the default pick's full magazine, no items, standing).
// The stick, the look and the stance work meanwhile. Only NotSupportedException is taken so: any other error goes on
// as it would from the player. Per frame nothing is allocated.
using System;
using UnityEngine;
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
            AwaitingPick,
        }

        /// Fighter.Stance
        public const int STAND = 0;
        public const int CROUCH = 1;
        public const int PRONE = 2;
        /// Fighter.MAX_HP
        public const float MAX_HP = 200f;

        readonly IPlayerControls p;
        readonly IKitView kit;
        ulong missing;

        public HudPlayer(IPlayerControls controls)
        {
            p = controls ?? throw new ArgumentNullException(nameof(controls));
            kit = controls as IKitView;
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
        public void ToggleCrouch() => Call(M.ToggleCrouch, c => c.ToggleCrouch());
        public void ToggleProne() => Call(M.ToggleProne, c => c.ToggleProne());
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
        public int Shields => Read(M.Shields, c => c.Shields, 0);
        public int Grenades => Read(M.Grenades, c => c.Grenades, 0);
        public string ReadyItem => Read(M.ReadyItem, c => c.ReadyItem, "") ?? "";
        public bool CrosshairOnTarget => Read(M.CrosshairOnTarget, c => c.CrosshairOnTarget, false);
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

        /// fighter.gd next_weapon(): what SWITCH draws next (HudKit.CYCLE: gun -> sidearm -> fists -> gun), past what
        /// cannot be drawn now.
        public int NextWeapon()
        {
            int current = Current;
            int n = HudKit.CYCLE.Length;
            int at = Array.IndexOf(HudKit.CYCLE, current);
            for (int k = 1; k <= n; k++)
            {
                int i = HudKit.CYCLE[(at + k) % n];
                if (CanDraw(i))
                    return i;
            }
            return current;
        }
    }
}
