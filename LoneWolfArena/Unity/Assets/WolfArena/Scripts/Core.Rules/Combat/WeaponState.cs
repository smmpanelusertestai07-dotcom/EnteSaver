// Combat lane: scripts/weapon_state.gd on main (041233d; the file's last commit 7ecf593), all of it, engine-free. Its
// ammo and reserve are SecureNums as Godot's (secure_num.gd: thousandths, masked by the Guard). Golden:
// Goldens/Combat/combat.json "weapon_state" (every weapon through one program of shots, ticks and reloads); tests:
// Tests/Core.Rules/Combat/WeaponsGoldenTests.cs, WeaponsTests.cs.
using WolfArena.Core;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>
    /// weapon_state.gd: "Runtime state of one weapon (magazine + reserve ammo, cooldown, reload, spread bloom). Melee
    /// weapons have mag = -1 (infinite, never reload)." Times in seconds, GDScript floats (doubles).
    /// </summary>
    public sealed class WeaponState
    {
        public readonly string Id;
        public readonly WeaponDef Def;
        public double Cooldown;
        public bool Reloading;
        public double ReloadLeft;
        public double Bloom;
        public int Burst;
        public double SinceShot = 99.0;
        readonly SecureNum ammo;
        readonly SecureNum reserve;

        /// <summary>WeaponState.new(weapon_id) with the combat's Guard (CombatGuard.Current): full magazine and reserve.</summary>
        public WeaponState(string weaponId) : this(weaponId, CombatGuard.Current)
        {
        }

        /// <summary>WeaponState.new(weapon_id) whose numbers `guard` masks. An id DEFS does not have throws.</summary>
        public WeaponState(string weaponId, IGuardLink guard)
        {
            Id = weaponId;
            Def = Weapons.Def(weaponId);
            ammo = new SecureNum(guard, 0.0);
            reserve = new SecureNum(guard, 0.0);
            Ammo = Def.Mag;
            Reserve = Def.Reserve;
        }

        /// <summary>The rounds in the magazine (int(_ammo.value())).</summary>
        public int Ammo
        {
            get => (int)ammo.Value();
            set => ammo.SetValue(value);
        }

        /// <summary>The spare rounds (int(_reserve.value())).</summary>
        public int Reserve
        {
            get => (int)reserve.Value();
            set => reserve.SetValue(value);
        }

        /// <summary>A melee weapon: mag -1, never empty, never reloads.</summary>
        public bool Infinite() => Def.Mag < 0;

        /// <summary>Advances timers. Returns true when a reload finished during this tick.</summary>
        public bool Tick(double delta)
        {
            Cooldown = GMath.Maxf(Cooldown - delta, 0.0);
            SinceShot += delta;
            if (SinceShot > GMath.Maxf(0.12, Def.Interval * 1.2))
                Bloom = GMath.Maxf(Bloom - Def.SpreadRecover * delta, 0.0);
            if (SinceShot > 0.3)
                Burst = 0;
            if (Reloading)
            {
                ReloadLeft -= delta;
                if (ReloadLeft <= 0.0)
                {
                    Reloading = false;
                    int need = Def.Mag - Ammo;
                    int take = (int)GMath.Mini(need, Reserve);
                    Ammo += take;
                    Reserve -= take;
                    return true;
                }
            }
            return false;
        }

        public bool CanReload() => !Infinite() && !Reloading && Ammo < Def.Mag && Reserve > 0;

        /// <summary>The seconds a reload takes: with rounds left in the magazine a new one is all it needs ("reload_short").</summary>
        public double ReloadTakes => Ammo > 0 ? Def.ReloadShort : Def.Reload;

        public bool StartReload()
        {
            if (!CanReload())
                return false;
            Reloading = true;
            ReloadLeft = ReloadTakes;
            return true;
        }

        public void CancelReload()
        {
            Reloading = false;
        }

        public bool CanFire() => !Reloading && Cooldown <= 0.0 && (Infinite() || Ammo > 0);

        /// <summary>0..1 through the reload going on (0 when none).</summary>
        public double ReloadProgress()
        {
            if (!Reloading)
                return 0.0;
            return GMath.Clampf(1.0 - ReloadLeft / ReloadTakes, 0.0, 1.0);
        }

        public void OnFire()
        {
            if (!Infinite())
                Ammo -= 1;
            Cooldown = Def.Interval;
            SinceShot = 0.0;
            Burst += 1;
            if (Burst >= Def.SpreadFree)                // the first bullets of a burst stay on the dot
                Bloom = GMath.Minf(Bloom + Def.SpreadPerShot, Def.SpreadMax);
        }
    }
}
