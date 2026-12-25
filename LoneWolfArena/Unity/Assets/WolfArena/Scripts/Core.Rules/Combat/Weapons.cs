// Combat lane: scripts/weapons.gd on main (041233d; the file's last commit 65f9cbc), all of it, engine-free (the match
// server can use the same numbers). Golden: Goldens/Combat/combat.json (Goldens/Combat/make_combat.gd: the game's own
// weapons.gd run by Godot 4.7.2); tests: Tests/Core.Rules/Combat/WeaponsGoldenTests.cs, WeaponsTests.cs.
// GDScript floats are doubles here; a Vector2 / Vector3 is float32 as Godot's (GVec2, GVec3), so hit_rate() and
// spread_dir() round where Godot's round.
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>
    /// One entry of weapons.gd DEFS: a weapon's numbers, under their GDScript keys' names. Never change a DEFS entry:
    /// Copy() it first (stats_of takes "a DEFS entry, or a copy with other numbers").
    /// </summary>
    public sealed class WeaponDef
    {
        public string Id = "";
        public string Name = "", Class = "", Icon = "", Model = "", Sound = "";
        /// <summary>"pitch": the shot sound's pitch (d.get("pitch", 1.0)).</summary>
        public double Pitch = 1.0;
        public double Damage, MinDamage, FalloffStart, Range;
        public double HeadMult, HeadFarMult, LimbMult = 1.0, Pen;
        /// <summary>The shortest time between two trigger pulls (every weapon fires again while the trigger is held).</summary>
        public double Interval;
        /// <summary>"auto" only describes the gun: nothing reads it.</summary>
        public bool Auto;
        public int Mag, Reserve;
        /// <summary>"mag_base": the bare gun's rounds where its kit has a MAGAZINE (null: none, d.get("mag_base", d.mag)).</summary>
        public int? MagBase;
        /// <summary>The seconds of a reload, and of one with rounds left in the magazine ("reload_short": a new one is all it needs, the
        /// bolt stays as it is; the same for a gun loaded shell by shell or by its bolt).</summary>
        public double Reload, ReloadShort;
        public int Pellets = 1;
        public double SpreadHip, SpreadAds, SpreadMove, SpreadAir, SpreadPerShot, SpreadMax, SpreadRecover;
        /// <summary>"spread_free": the growth begins with this bullet of a burst (0: with the first).</summary>
        public int SpreadFree;
        public double RecoilV, RecoilH, RecoilRamp;
        public string Scope = "none";
        public double AdsFov;
        public double FireMove = 0.85;
        public double Equip;
        public double Assist = 1.0;
        public string Crosshair = "";
        /// <summary>"move": the run speed with it in hand (null: none, the fists: their class's CLASS_MOVE).</summary>
        public double? Move;
        public bool Melee;
        public string[] Attach = new string[0];

        /// <summary>The gun's own reload sound, as long as its reload (Unity only: Godot has one for the magazines and one for the shells).</summary>
        public string ReloadSound => reloadSound ??= Melee ? "" : "reload_" + Id;
        string reloadSound;

        /// <summary>d.get("mag_base", d.mag).</summary>
        public int MagBaseOrMag => MagBase ?? Mag;

        /// <summary>A copy to change (DEFS entries stay as they are).</summary>
        public WeaponDef Copy()
        {
            var c = (WeaponDef)MemberwiseClone();
            c.Attach = (string[])Attach.Clone();
            return c;
        }
    }

    /// <summary>ATTACH_EFFECT's entry: the pick's chip line and the numbers of a gun it lies in.</summary>
    public sealed class AttachEffectDef
    {
        public readonly string Text;
        public readonly string[] Moves;

        public AttachEffectDef(string text, params string[] moves)
        {
            Text = text;
            Moves = moves;
        }
    }

    /// <summary>
    /// weapons.gd: "Weapon data and shared ballistic helpers. Lone Wolf rules: before the round one gun is picked and
    /// BOTH fighters get it, with the sidearm and the fists (the kit: GUN, FISTS, SIDE)." Damage = base x zone (head /
    /// body / limb) x range falloff x armour; arms count as body, and so do legs and feet ("limb": limb_mult 1.0 on every
    /// weapon). `pen` is the share of armour a gun ignores; `move` the run speed with it in hand (move_mult).
    /// </summary>
    public static class Weapons
    {
        /// <summary>The version of the numbers that decide a hit (phones play each other only with the same one).</summary>
        public const int NUMBERS_V = 4;

        public const string DEFAULT_PICK = "ar";
        /// <summary>The kit (Fighter.set_loadout): the weapon indexes every fighter carries, in every mode.</summary>
        public const int GUN = 0;
        public const int FISTS = 1;
        public const int SIDE = 2;
        /// <summary>The sidearm's weapon id: the same whatever the round's gun is.</summary>
        public const string SIDEARM = "sidearm";
        /// <summary>The SMGs' pace: no gun makes anyone faster (move_mult caps `move` there).</summary>
        public const double GUN_MOVE_MAX = 1.16;
        /// <summary>Armour: Lone Wolf gives level 2 of both every round (helmet 45 %, vest 35 % of a hit).</summary>
        public const double HELMET_REDUCTION = 0.45;
        public const double VEST_REDUCTION = 0.35;
        /// <summary>Of an explosion the level 2 vest stops only this much (a frag's damage goes out x blast_mult).</summary>
        public const double VEST_EXPLOSION = 0.25;

        /// <summary>Order of the weapon-pick grid (the classic picks first).</summary>
        public static readonly IReadOnlyList<string> PICKABLE = new[]
        {
            "ar", "smg", "lever", "sg", "pistol", "sniper", "ak", "groza", "bizon", "m1917", "sks", "kar98k",
        };

        /// <summary>SWITCH's order through the kit: the gun, the sidearm, the fists, and round again.</summary>
        public static readonly IReadOnlyList<int> CYCLE = new[] { GUN, SIDE, FISTS };

        /// <summary>The movement factor of a weapon without its own `move` (the fists), by class.</summary>
        public static readonly IReadOnlyDictionary<string, double> CLASS_MOVE = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            { "MELEE", 1.2 }, { "SMG", 1.06 }, { "AR", 1.0 }, { "PISTOL", 1.0 }, { "SG", 0.97 }, { "DMR", 0.95 }, { "SNIPER", 0.92 },
        };

        /// <summary>ATTACH_EFFECT's keys in their order.</summary>
        public static readonly IReadOnlyList<string> ATTACH_ORDER = new[]
        {
            "MUZZLE", "FOREGRIP", "STOCK", "MAGAZINE", "SCOPE 2X", "SCOPE 4X", "SCOPE 8X",
        };

        /// <summary>What each attachment of a kit does: the pick's chip line and the numbers it moves.</summary>
        public static readonly IReadOnlyDictionary<string, AttachEffectDef> ATTACH_EFFECT = new Dictionary<string, AttachEffectDef>(StringComparer.Ordinal)
        {
            { "MUZZLE", new AttachEffectDef("LONGER RANGE", "falloff_start", "range") },
            { "FOREGRIP", new AttachEffectDef("STEADIER LONG BURSTS", "recoil_v", "recoil_h", "spread_per_shot") },
            { "STOCK", new AttachEffectDef("STEADIER ON THE MOVE", "spread_move", "fire_move") },
            { "MAGAZINE", new AttachEffectDef("%d -> %d ROUNDS", "mag") },
            { "SCOPE 2X", new AttachEffectDef("ZOOM WHEN AIMING", "ads_fov") },
            { "SCOPE 4X", new AttachEffectDef("ZOOM WHEN AIMING", "ads_fov") },
            { "SCOPE 8X", new AttachEffectDef("ZOOM WHEN AIMING", "ads_fov") },
        };

        /// <summary>THE STAT PANEL: the reference roster's eight armoury stats, in its order.</summary>
        public static readonly IReadOnlyList<string> STATS = new[]
        {
            "DAMAGE", "RATE OF FIRE", "RANGE", "RELOAD SPEED", "MAGAZINE", "ACCURACY", "MOVEMENT SPEED", "ARMOR PENETRATION",
        };

        /// <summary>DAMAGE_CURVE and RATE_CURVE: Vector2 points (float32), [x, y] each.</summary>
        public static readonly float[,] DAMAGE_CURVE = { { 0f, 0f }, { 36f, 39.4f }, { 90f, 66.2f }, { 220f, 100f } };
        public static readonly float[,] RATE_CURVE = { { 0f, 0f }, { 0.5f, 16.2f }, { 2f, 32.4f }, { 6f, 56.1f }, { 12f, 79.3f }, { 16f, 91.6f } };

        /// <summary>DEFS' keys in their order (the guns, the sidearm, the fists).</summary>
        public static readonly IReadOnlyList<string> DEF_ORDER;

        /// <summary>weapons.gd DEFS: every weapon's numbers.</summary>
        public static readonly IReadOnlyDictionary<string, WeaponDef> DEFS;

        static Weapons()
        {
            var list = new List<WeaponDef>
            {
                new WeaponDef
                {
                    Id = "ar", Name = "M4A1", Class = "AR", Icon = "weapon_ar", Model = "weapon_ar", Sound = "ar_shot",
                    Damage = 36.0, MinDamage = 21.6, FalloffStart = 45.1, Range = 112.9,
                    HeadMult = 3.6, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.08,
                    Interval = 0.166, Auto = true, Mag = 30, Reserve = 120,
                    Reload = 1.6, ReloadShort = 1.216, Pellets = 1, SpreadHip = 0.35, SpreadAds = 0.25, SpreadMove = 0.35, SpreadAir = 0.4,
                    SpreadPerShot = 0.25, SpreadMax = 0.5, SpreadFree = 8, SpreadRecover = 8.5,
                    RecoilV = 0.0, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "reddot", AdsFov = 50.0,
                    FireMove = 0.86, Equip = 0.45, Assist = 1.0, Crosshair = "ring", Move = 1.05,
                    Attach = new[] { "MUZZLE", "FOREGRIP", "STOCK" },
                },
                new WeaponDef
                {
                    Id = "smg", Name = "MP40", Class = "SMG", Icon = "weapon_smg", Model = "weapon_smg", Sound = "smg_shot",
                    Damage = 24.0, MinDamage = 9.6, FalloffStart = 10.9, Range = 27.1,
                    HeadMult = 3.8, HeadFarMult = 0.8, LimbMult = 1.0, Pen = 0.1,
                    Interval = 0.066, Auto = true, Mag = 28, MagBase = 20, Reserve = 160,
                    Reload = 1.6, ReloadShort = 1.216, Pellets = 1, SpreadHip = 0.7, SpreadAds = 0.504, SpreadMove = 0.3, SpreadAir = 0.4,
                    SpreadPerShot = 0.309, SpreadMax = 0.9, SpreadFree = 10, SpreadRecover = 9.0,
                    RecoilV = 0.0, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "reddot", AdsFov = 56.0,
                    FireMove = 0.85, Equip = 0.38, Assist = 1.15, Crosshair = "ring", Move = 1.16,
                    Attach = new[] { "MAGAZINE" },
                },
                new WeaponDef
                {
                    Id = "lever", Name = "M1887", Class = "SG", Icon = "weapon_lever", Model = "weapon_lever", Sound = "lever_shot",
                    Damage = 23.75, MinDamage = 7.125, FalloffStart = 8.0, Range = 16.0,
                    HeadMult = 2.2, HeadFarMult = 0.8, LimbMult = 1.0, Pen = 0.08,
                    Interval = 0.332, Auto = false, Mag = 2, Reserve = 24,
                    Reload = 1.7, ReloadShort = 1.7, Pellets = 8, SpreadHip = 2.8, SpreadAds = 2.2, SpreadMove = 1.0, SpreadAir = 1.4,
                    SpreadPerShot = 0.0, SpreadMax = 0.0, SpreadFree = 0, SpreadRecover = 8.0,
                    RecoilV = 2.2, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "none", AdsFov = 58.0,
                    FireMove = 0.8, Equip = 0.45, Assist = 1.2, Crosshair = "wide", Move = 1.052,
                },
                new WeaponDef
                {
                    Id = "sg", Name = "M1014", Class = "SG", Icon = "weapon_sg", Model = "weapon_sg", Sound = "sg_shot",
                    Damage = 21.3, MinDamage = 6.39, FalloffStart = 5.7, Range = 14.3,
                    HeadMult = 2.0, HeadFarMult = 0.8, LimbMult = 1.0, Pen = 0.0,
                    Interval = 0.399, Auto = false, Mag = 6, Reserve = 30,
                    Reload = 2.4, ReloadShort = 2.4, Pellets = 8, SpreadHip = 2.8, SpreadAds = 2.2, SpreadMove = 0.9, SpreadAir = 1.4,
                    SpreadPerShot = 0.0, SpreadMax = 0.0, SpreadFree = 0, SpreadRecover = 8.0,
                    RecoilV = 1.8, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "none", AdsFov = 58.0,
                    FireMove = 0.8, Equip = 0.45, Assist = 1.2, Crosshair = "wide", Move = 1.031,
                    Attach = new[] { "STOCK" },
                },
                new WeaponDef
                {
                    Id = "pistol", Name = "BRUTE .50", Class = "PISTOL", Icon = "weapon_pistol", Model = "weapon_pistol", Sound = "pistol_shot",
                    Damage = 90.0, MinDamage = 45.0, FalloffStart = 46.29, Range = 115.71,
                    HeadMult = 4.1, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.0,
                    Interval = 0.533, Auto = false, Mag = 7, Reserve = 35,
                    Reload = 1.43, ReloadShort = 1.0868, Pellets = 1, SpreadHip = 0.5, SpreadAds = 0.368, SpreadMove = 0.35, SpreadAir = 0.4,
                    SpreadPerShot = 0.564, SpreadMax = 0.6, SpreadFree = 0, SpreadRecover = 7.0,
                    RecoilV = 0.0, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "reddot", AdsFov = 58.0,
                    FireMove = 0.85, Equip = 0.3, Assist = 1.0, Crosshair = "ring", Move = 1.103,
                },
                new WeaponDef
                {
                    Id = "sniper", Name = "FALCON SR", Class = "SNIPER", Icon = "weapon_sniper", Model = "weapon_sniper", Sound = "sniper_shot",
                    Damage = 241.0, MinDamage = 192.8, FalloffStart = 55.94, Range = 139.86,
                    HeadMult = 2.5, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.1,
                    Interval = 1.799, Auto = false, Mag = 7, MagBase = 5, Reserve = 21,
                    Reload = 2.7, ReloadShort = 2.052, Pellets = 1, SpreadHip = 6.0, SpreadAds = 0.0, SpreadMove = 3.0, SpreadAir = 8.0,
                    SpreadPerShot = 0.0, SpreadMax = 0.0, SpreadFree = 0, SpreadRecover = 8.0,
                    RecoilV = 3.0, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "sniper", AdsFov = 14.0,
                    FireMove = 0.55, Equip = 0.6, Assist = 0.5, Crosshair = "dot", Move = 0.923,
                    Attach = new[] { "SCOPE 8X", "MAGAZINE" },
                },
                new WeaponDef
                {
                    Id = "ak", Name = "AK47", Class = "AR", Icon = "weapon_ak", Model = "weapon_ak", Sound = "ak_shot",
                    Damage = 44.0, MinDamage = 26.4, FalloffStart = 41.7, Range = 104.3,
                    HeadMult = 3.5, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.1,
                    Interval = 0.183, Auto = true, Mag = 30, Reserve = 120,
                    Reload = 1.8, ReloadShort = 1.368, Pellets = 1, SpreadHip = 0.4, SpreadAds = 0.299, SpreadMove = 0.4, SpreadAir = 0.5,
                    SpreadPerShot = 0.426, SpreadMax = 0.85, SpreadFree = 6, SpreadRecover = 7.5,
                    RecoilV = 0.0, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "reddot", AdsFov = 50.0,
                    FireMove = 0.76, Equip = 0.45, Assist = 1.0, Crosshair = "ring", Move = 1.0,
                    Attach = new[] { "MUZZLE", "FOREGRIP" },
                },
                new WeaponDef
                {
                    Id = "groza", Name = "GROZA", Class = "AR", Icon = "weapon_groza", Model = "weapon_groza", Sound = "groza_shot",
                    Damage = 38.0, MinDamage = 22.8, FalloffStart = 44.0, Range = 110.0,
                    HeadMult = 3.4, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.3,
                    Interval = 0.166, Auto = true, Mag = 30, Reserve = 120,
                    Reload = 1.6, ReloadShort = 1.216, Pellets = 1, SpreadHip = 0.35, SpreadAds = 0.08, SpreadMove = 0.4, SpreadAir = 0.5,
                    SpreadPerShot = 0.085, SpreadMax = 0.4, SpreadFree = 8, SpreadRecover = 8.0,
                    RecoilV = 0.6, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "reddot", AdsFov = 37.27,
                    FireMove = 0.76, Equip = 0.45, Assist = 1.0, Crosshair = "ring", Move = 1.0,
                    Attach = new[] { "MUZZLE", "FOREGRIP", "SCOPE 2X" },
                },
                new WeaponDef
                {
                    Id = "bizon", Name = "BIZON", Class = "SMG", Icon = "weapon_bizon", Model = "weapon_bizon", Sound = "bizon_shot",
                    Damage = 31.0, MinDamage = 16.0, FalloffStart = 11.4, Range = 33.0,
                    HeadMult = 3.2, HeadFarMult = 0.8, LimbMult = 1.0, Pen = 0.0,
                    Interval = 0.099, Auto = true, Mag = 25, Reserve = 150,
                    Reload = 1.8, ReloadShort = 1.368, Pellets = 1, SpreadHip = 0.6, SpreadAds = 0.302, SpreadMove = 0.3, SpreadAir = 0.4,
                    SpreadPerShot = 0.228, SpreadMax = 0.7, SpreadFree = 10, SpreadRecover = 9.0,
                    RecoilV = 0.0, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "reddot", AdsFov = 56.0,
                    FireMove = 0.85, Equip = 0.38, Assist = 1.15, Crosshair = "ring", Move = 1.16,
                    Attach = new[] { "MUZZLE", "STOCK" },
                },
                new WeaponDef
                {
                    Id = "m1917", Name = "M1917", Class = "PISTOL", Icon = "weapon_m1917", Model = "weapon_m1917", Sound = "m1917_shot",
                    Damage = 41.5, MinDamage = 20.75, FalloffStart = 6.0, Range = 30.0,
                    HeadMult = 3.5, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.2,
                    Interval = 0.166, Auto = false, Mag = 12, Reserve = 60,
                    Reload = 2.25, ReloadShort = 2.25, Pellets = 1, SpreadHip = 0.55, SpreadAds = 0.431, SpreadMove = 0.35, SpreadAir = 0.4,
                    SpreadPerShot = 0.337, SpreadMax = 0.7, SpreadFree = 4, SpreadRecover = 7.5,
                    RecoilV = 0.9, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "reddot", AdsFov = 58.0,
                    FireMove = 0.85, Equip = 0.3, Assist = 1.0, Crosshair = "ring", Move = 1.103,
                    Attach = new[] { "FOREGRIP", "STOCK" },
                },
                new WeaponDef
                {
                    Id = "sks", Name = "SKS", Class = "DMR", Icon = "weapon_sks", Model = "weapon_sks", Sound = "sks_shot",
                    Damage = 95.0, MinDamage = 71.25, FalloffStart = 53.89, Range = 134.71,
                    HeadMult = 3.8, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.1,
                    Interval = 0.449, Auto = false, Mag = 10, Reserve = 40,
                    Reload = 2.15, ReloadShort = 2.15, Pellets = 1, SpreadHip = 0.5, SpreadAds = 0.014, SpreadMove = 0.5, SpreadAir = 0.8,
                    SpreadPerShot = 0.046, SpreadMax = 0.3, SpreadFree = 0, SpreadRecover = 7.0,
                    RecoilV = 0.0, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "reddot", AdsFov = 37.27,
                    FireMove = 0.62, Equip = 0.5, Assist = 0.8, Crosshair = "ring", Move = 0.948,
                    Attach = new[] { "SCOPE 2X", "MUZZLE" },
                },
                new WeaponDef
                {
                    Id = "kar98k", Name = "KAR98K", Class = "SNIPER", Icon = "weapon_kar98k", Model = "weapon_kar98k", Sound = "kar98k_shot",
                    Damage = 157.5, MinDamage = 126.0, FalloffStart = 48.0, Range = 120.0,
                    HeadMult = 2.5, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.54,
                    Interval = 1.449, Auto = false, Mag = 5, Reserve = 20,
                    Reload = 3.0, ReloadShort = 3.0, Pellets = 1, SpreadHip = 5.5, SpreadAds = 0.0, SpreadMove = 3.0, SpreadAir = 8.0,
                    SpreadPerShot = 0.0, SpreadMax = 0.0, SpreadFree = 0, SpreadRecover = 8.0,
                    RecoilV = 2.6, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "sniper", AdsFov = 14.0,
                    FireMove = 0.55, Equip = 0.6, Assist = 0.5, Crosshair = "dot", Move = 0.923,
                    Attach = new[] { "SCOPE 8X" },
                },
                // The kit's sidearm (SIDEARM): every fighter carries it besides the round's gun and the fists, whatever
                // gun was picked; it is never in the pick grid.
                new WeaponDef
                {
                    Id = "sidearm", Name = "WREN 9", Class = "PISTOL", Icon = "weapon_sidearm", Model = "weapon_sidearm", Sound = "sidearm_shot",
                    Damage = 23.0, MinDamage = 13.0, FalloffStart = 10.0, Range = 44.0,
                    HeadMult = 3.2, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.0,
                    Interval = 0.199, Auto = false, Mag = 17, Reserve = 34,
                    Reload = 1.15, ReloadShort = 0.874, Pellets = 1, SpreadHip = 0.5, SpreadAds = 0.385, SpreadMove = 0.3, SpreadAir = 0.4,
                    SpreadPerShot = 0.3, SpreadMax = 0.6, SpreadFree = 4, SpreadRecover = 8.0,
                    RecoilV = 0.8, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "reddot", AdsFov = 58.0,
                    FireMove = 0.9, Equip = 0.3, Assist = 1.0, Crosshair = "ring", Move = 1.103,
                },
                // The fists: 31 a punch before the armour (the vest leaves 65 %: the 20 a body punch always did).
                new WeaponDef
                {
                    Id = "fists", Name = "FISTS", Class = "MELEE", Icon = "v_fist", Model = "", Sound = "hit_body",
                    Damage = 31.0, MinDamage = 31.0, FalloffStart = 2.0, Range = 2.0,
                    HeadMult = 1.9, HeadFarMult = 1.0, LimbMult = 1.0, Pen = 0.0,
                    Interval = 0.45, Auto = true, Mag = -1, Reserve = -1,
                    Reload = 0.0, ReloadShort = 0.0, Pellets = 1, SpreadHip = 0.0, SpreadAds = 0.0, SpreadMove = 0.0, SpreadAir = 0.0,
                    SpreadPerShot = 0.0, SpreadMax = 0.0, SpreadFree = 0, SpreadRecover = 8.0,
                    RecoilV = 0.0, RecoilH = 0.0, RecoilRamp = 0.0, Scope = "none", AdsFov = 68.0,
                    FireMove = 1.0, Equip = 0.2, Assist = 1.0, Crosshair = "dot",
                    Melee = true,
                },
            };
            var defs = new Dictionary<string, WeaponDef>(StringComparer.Ordinal);
            var order = new List<string>();
            foreach (var d in list)
            {
                defs.Add(d.Id, d);
                order.Add(d.Id);
            }
            DEFS = defs;
            DEF_ORDER = order;
        }

        /// <summary>DEFS[id] (an unknown id throws, as a missing key does in GDScript).</summary>
        public static WeaponDef Def(string id)
        {
            if (id != null && DEFS.TryGetValue(id, out var d))
                return d;
            throw new KeyNotFoundException("WolfArena: no weapon \"" + id + "\" in Weapons.DEFS");
        }

        /// <summary>DEFS.get(id, DEFS[DEFAULT_PICK]): an unknown id reads as the default pick.</summary>
        public static WeaponDef DefOrDefault(string id) =>
            id != null && DEFS.TryGetValue(id, out var d) ? d : DEFS[DEFAULT_PICK];

        /// <summary>Every gun a fighter can hold: the pick grid's and the sidearm.</summary>
        public static List<string> GunIds()
        {
            var out_ = new List<string>(PICKABLE);
            out_.Add(SIDEARM);
            return out_;
        }

        /// <summary>The guns' 3D models (assets/props/&lt;name&gt;.glb), each once.</summary>
        public static List<string> Models() => FieldOfGuns(d => d.Model);

        /// <summary>The guns' icons (assets/ui/icons/&lt;name&gt;.png), each once.</summary>
        public static List<string> Icons() => FieldOfGuns(d => d.Icon);

        static List<string> FieldOfGuns(Func<WeaponDef, string> field)
        {
            var out_ = new List<string>();
            foreach (string id in GunIds())
            {
                string v = field(DEFS[id]) ?? "";
                if (v != "" && !out_.Contains(v))
                    out_.Add(v);
            }
            return out_;
        }

        /// <summary>
        /// The most one reported hit can do in `zone` with any of `defs` (the weapons the sender may be holding): one
        /// bullet (one pellet) at point-blank range, before the armour.
        /// </summary>
        public static double HitCap(IReadOnlyList<WeaponDef> defs, string zone)
        {
            double best = 0.0;
            foreach (var d in defs)
                best = GMath.Maxf(best, d.Damage * ZoneMult(d, zone, 0.0) * PenMult(d, zone));
            return best;
        }

        /// <summary>
        /// How fast hit reports may come from a sender holding any of `defs`: x the token bucket's refill per second (1.5
        /// x the fastest's pellets per second, at least a punch's, + 3), y its burst (a Vector2: float32).
        /// </summary>
        public static GVec2 HitRate(IReadOnlyList<WeaponDef> defs)
        {
            double rate = 1.0 / 0.45;
            double burst = 12.0;
            foreach (var d in defs)
            {
                rate = GMath.Maxf(rate, d.Pellets / GMath.Maxf(d.Interval, 0.05));
                burst = GMath.Maxf(burst, d.Pellets * 3.0);
            }
            return new GVec2((float)(rate * 1.5 + 3.0), (float)burst);
        }

        /// <summary>The shortest time between two trigger pulls of any of `defs` (INF for none).</summary>
        public static double MinInterval(IReadOnlyList<WeaponDef> defs)
        {
            double best = double.PositiveInfinity;
            foreach (var d in defs)
                best = GMath.Minf(best, d.Interval);
            return best;
        }

        /// <summary>damage_at(def, base, dist): `base` up to falloff_start, then down to min_damage's share at `range`.</summary>
        public static double DamageAt(WeaponDef def, double @base, double dist)
        {
            double r = def.Range;
            double fs = def.FalloffStart;
            if (dist <= fs)
                return @base;
            double t = GMath.Clampf((dist - fs) / GMath.Maxf(r - fs, 0.001), 0.0, 1.0);
            return GMath.Lerp(@base, @base * def.MinDamage / def.Damage, t);
        }

        /// <summary>
        /// Part multiplier: head x head_mult, legs and feet x limb_mult, the rest (arms too) x 1. The headshot bonus of
        /// SMGs and shotguns decays with distance (to head_far_mult of itself at the end of the range).
        /// </summary>
        public static double ZoneMult(WeaponDef def, string zone, double dist = 0.0)
        {
            if (zone == "limb")
                return def.LimbMult;
            if (zone != "head")
                return 1.0;
            double far = GMath.Clampf((dist - def.FalloffStart) / GMath.Maxf(def.Range - def.FalloffStart, 0.001), 0.0, 1.0);
            return def.HeadMult * GMath.Lerp(1.0, def.HeadFarMult, far);
        }

        /// <summary>
        /// Armour penetration as a damage factor before the armour: the target's armour then stops only (1 - pen) of its
        /// share (the hit is sent before the armour, so both phones agree).
        /// </summary>
        public static double PenMult(WeaponDef def, string zone)
        {
            double pen = GMath.Clampf(def.Pen, 0.0, 1.0);
            if (pen <= 0.0 || zone == "zone" || zone == "fall")
                return 1.0;
            double r = zone == "head" ? HELMET_REDUCTION : VEST_REDUCTION;
            return (1.0 - r * (1.0 - pen)) / GMath.Maxf(1.0 - r, 0.01);
        }

        /// <summary>
        /// The stat panel of gun `id` (STATS order): every bar 0..100 from its numbers, "MAGAZINE" its rounds (a long).
        /// An unknown id reads as the default pick.
        /// </summary>
        public static GDict StatBars(string id) => StatsOf(DefOrDefault(id));

        /// <summary>stat_bars of a weapon's numbers (`d`: a DEFS entry, or a copy with other numbers).</summary>
        public static GDict StatsOf(WeaponDef d)
        {
            double cone = d.SpreadAds + GMath.Minf(d.SpreadPerShot, d.SpreadMax);
            var o = new GDict(8);
            o["DAMAGE"] = Curve(d.Damage * d.Pellets, DAMAGE_CURVE);
            o["RATE OF FIRE"] = Curve(1.0 / GMath.Maxf(d.Interval, 0.01), RATE_CURVE);
            o["RANGE"] = GMath.Clampf((d.FalloffStart + d.Range) * 0.5, 0.0, 100.0);
            o["RELOAD SPEED"] = GMath.Clampf(111.8 / GMath.Maxf(d.Reload, 0.1), 0.0, 100.0);
            o["MAGAZINE"] = (long)d.Mag;
            o["ACCURACY"] = GMath.Clampf(100.0 * Math.Exp(-cone / 0.75), 0.0, 100.0);
            o["MOVEMENT SPEED"] = GMath.Clampf(68.3 + (MoveMult(d) - 1.0) * 21.8 / 0.16, 0.0, 100.0);
            o["ARMOR PENETRATION"] = GMath.Clampf(d.Pen * 100.0, 0.0, 100.0);
            return o;
        }

        /// <summary>_curve: a piecewise-linear scale through `points` (x rising), flat past both ends.</summary>
        public static double Curve(double x, float[,] points)
        {
            double ax = points[0, 0], ay = points[0, 1];
            if (x <= ax)
                return ay;
            int n = points.GetLength(0);
            for (int i = 1; i < n; i++)
            {
                double bx = points[i, 0], by = points[i, 1];
                if (x <= bx)
                    return GMath.Lerp(ay, by, (x - ax) / GMath.Maxf(bx - ax, 0.0001));
                ax = bx;
                ay = by;
            }
            return ay;
        }

        /// <summary>The magazine as the pick shows it: "30", or "5 -> 7" for a gun whose kit has the MAGAZINE.</summary>
        public static string MagazineText(string id)
        {
            var d = DefOrDefault(id);
            if (Array.IndexOf(d.Attach, "MAGAZINE") >= 0 && d.MagBaseOrMag != d.Mag)
                return Int(d.MagBaseOrMag) + " -> " + Int(d.Mag);
            return Int(d.Mag);
        }

        /// <summary>An attachment's one-line effect on gun `id` (ATTACH_EFFECT): "STEADIER LONG BURSTS", "5 -> 7 ROUNDS".</summary>
        public static string AttachEffect(string attachment, string id)
        {
            string text = attachment != null && ATTACH_EFFECT.TryGetValue(attachment, out var e) ? e.Text : "";
            if (attachment == "MAGAZINE")
            {
                var d = DefOrDefault(id);
                // text % [mag_base, mag]: "%d -> %d ROUNDS"
                return Int(d.MagBaseOrMag) + " -> " + Int(d.Mag) + " ROUNDS";
            }
            return text;
        }

        static string Int(long v) => v.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Random direction inside a cone of `angleDeg` (uniform over the disc) around `forward`: two rng.randf() draws
        /// (the radius, then the turn), turned into the frame Basis.looking_at(forward, up) gives (up: +Y unless
        /// forward is within 0.98 of it, then -Z), normalized; `forward` as it is for a cone of 0.001 degrees or less.
        /// </summary>
        public static GVec3 SpreadDir(GVec3 forward, double angleDeg, Pcg32 rng)
        {
            if (angleDeg <= 0.001)
                return forward;
            double a = GMath.DegToRad(angleDeg) * Math.Sqrt(rng.Randf());
            double phi = rng.Randf() * GMath.TAU;
            GVec3 up = Math.Abs(forward.y) < 0.98 ? GVec3.UP : GVec3.FORWARD;
            LookingAt(forward, up, out GVec3 bx, out GVec3 by, out GVec3 bz);
            var local = new GVec3((float)(Math.Sin(a) * Math.Cos(phi)), (float)(Math.Sin(a) * Math.Sin(phi)), (float)-Math.Cos(a));
            // basis * local: the rows' dot products, the columns being bx, by, bz
            var v = new GVec3(
                (float)((float)((float)(bx.x * local.x) + (float)(by.x * local.y)) + (float)(bz.x * local.z)),
                (float)((float)((float)(bx.y * local.x) + (float)(by.y * local.y)) + (float)(bz.y * local.z)),
                (float)((float)((float)(bx.z * local.x) + (float)(by.z * local.y)) + (float)(bz.z * local.z)));
            return v.Normalized();
        }

        /// <summary>
        /// Basis.looking_at(target, up) (Basis::looking_at, use_model_front false) as its three columns: -Z along the
        /// target, X = up x Z normalized, Y = Z x X (float32, as real_t).
        /// </summary>
        public static void LookingAt(GVec3 target, GVec3 up, out GVec3 x, out GVec3 y, out GVec3 z)
        {
            z = -target.Normalized();
            x = up.Cross(z).Normalized();
            y = z.Cross(x);
        }

        /// <summary>
        /// An explosion's damage factor before the armour: the target's vest then stops VEST_EXPLOSION of it instead of
        /// VEST_REDUCTION (x 1.15 with level 2).
        /// </summary>
        public static double BlastMult() => (1.0 - VEST_EXPLOSION) / (1.0 - VEST_REDUCTION);

        /// <summary>Final damage after armour for a hit zone (vest / helmet reduce damage by a fraction).</summary>
        public static double AfterArmor(double amount, string zone, double vest, double helmet)
        {
            if (zone == "zone" || zone == "fall")
                return amount;
            return amount * (1.0 - (zone == "head" ? helmet : vest));
        }

        /// <summary>
        /// The movement multiplier of a weapon in hand: its own `move` (at most GUN_MOVE_MAX), else its class's
        /// CLASS_MOVE (the fists); 1 for a class it does not know.
        /// </summary>
        public static double MoveMult(WeaponDef def)
        {
            if (def.Move.HasValue && !IsMelee(def))
                return GMath.Minf(def.Move.Value, GUN_MOVE_MAX);
            return def.Class != null && CLASS_MOVE.TryGetValue(def.Class, out double m) ? m : 1.0;
        }

        public static bool IsMelee(WeaponDef def) => def.Melee;
    }
}
