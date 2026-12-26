// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineGuns.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The rows of weapons.gd's DEFS (Godot main, NUMBERS_V 2) that an online match's phone shows and aims with, by the
// match protocol's weapon index (MatchProtocol.WeaponIds: PICKABLE's order, then the sidearm 12 and the fists 13): the
// name and icon (the kill feed, the weapon panel), the shot's sound and pitch, the magazine, the reserve and the reload
// (the ammo text, the reload ring), the pellets, the spread (fighter.gd current_spread: the crosshair), the recoil's
// kick (player.gd _apply_recoil), the scope and the aim's field of view, whether it is the fists, and the model held and its
// equip time (character_model.gd play_swap: the other fighters' models, OnlineFighters). The room decides
// every shot with its own copy of these numbers (design/MATCH_SERVER.txt COMBAT); nothing here decides a hit.
// TODO(combat): the combat lane's port of weapons.gd (Core.Rules Combat Weapons) replaces this table when it merges;
// Of(index) then reads Weapons.Def(id). The values are weapons.gd's as they stand on main; OnlineGunsTests checks them.
using System;
using WolfArena.Core.Rules.Bay;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// One weapon of weapons.gd's DEFS as the online phone uses it (see the file's head).
    public sealed class OnlineGun
    {
        public readonly string Id, Name, Icon, Sound, Scope, Class;
        public readonly double Pitch;           // the shot sound's pitch ("pitch", 1.0 when not given)
        public readonly int Mag, Reserve;       // -1: the fists (no magazine, never reloads)
        public readonly double Reload;          // seconds
        public readonly double ReloadShort;     // with rounds left in the magazine ("reload_short")
        public readonly string ReloadSound;     // its own, as long as its reload ("": the fists); Unity only, as WeaponDef.ReloadSound
        public readonly int Pellets;
        public readonly double SpreadHip, SpreadAds, SpreadMove, SpreadAir;     // degrees
        public readonly double RecoilV, RecoilRamp;                             // degrees a shot, the burst's ramp
        public readonly double AdsFov;          // degrees: the view's field of view through the sight
        public readonly bool Melee;
        public readonly bool Scope2x;           // "SCOPE 2X" among its attachments (Player.sight_of: "2x")
        public readonly string Model;           // the model in the hands ("": the fists)
        public readonly double Equip;           // seconds: the swap's time ("equip")

        public OnlineGun(string id, string name, string cls, string icon, string sound, double pitch, int mag, int reserve,
            double reload, double reloadShort, int pellets, double hip, double ads, double move, double air, double recoilV, double ramp,
            string scope, double adsFov, string model, double equip, bool melee = false, bool scope2x = false)
        {
            Id = id;
            Name = name;
            Class = cls;
            Icon = icon;
            Sound = sound;
            Pitch = pitch;
            Mag = mag;
            Reserve = reserve;
            Reload = reload;
            ReloadShort = reloadShort;
            ReloadSound = melee ? "" : "reload_" + id;
            Pellets = pellets;
            SpreadHip = hip;
            SpreadAds = ads;
            SpreadMove = move;
            SpreadAir = air;
            RecoilV = recoilV;
            RecoilRamp = ramp;
            Scope = scope;
            AdsFov = adsFov;
            Melee = melee;
            Scope2x = scope2x;
            Model = model;
            Equip = equip;
        }

        /// The share of a reload's seconds at which it is done: all of them, or fewer with rounds left in the magazine.
        public float ReloadOver(bool roundsLeft) => roundsLeft && Reload > 0.0 ? (float)(ReloadShort / Reload) : 1f;

        /// WeaponState.infinite(): no magazine (the fists).
        public bool Infinite => Mag < 0;

        /// Player.sight_of(def): "sniper", "2x" (a red dot with SCOPE 2X), "reddot" or "none".
        public string Sight => Scope == "reddot" && Scope2x ? "2x" : Scope;
    }

    /// weapons.gd's DEFS by the protocol's weapon index (see the file's head). TODO(combat).
    public static class OnlineGuns
    {
        /// Weapons.GUN, FISTS, SIDE: the kit's indexes (MatchKit).
        public const int GUN = 0, FISTS = 1, SIDE = 2;
        /// The protocol's index of the kit's sidearm and of the fists (MatchProtocol.WeaponIds).
        public const int SidearmIndex = 12, FistsIndex = 13;
        /// fighter.gd HEAL_TIME: the med kit's wind-up and heal (1 + 75 / 25 s).
        public const double HEAL_TIME = 4.0;
        /// fighter.gd RUN_SPEED: the speed at which the move's spread is whole (current_spread).
        public const double RUN_SPEED = 4.05;
        /// The share of each recoil kick the phone keeps in its own aim (design/MATCH_SERVER.txt RECOIL, the room's
        /// PLAYER.RECOIL_KEEP: the room adds the rest to the shot itself). player.gd on main keeps 0.1 offline.
        public const double RECOIL_KEEP = 0.2;
        /// weapons.gd DEFAULT_PICK.
        public const string DEFAULT_PICK = "ar";

        static readonly OnlineGun[] Defs =
        {
            new OnlineGun("ar", "M4A1", "AR", "weapon_ar", "ar_shot", 1.0, 30, 120, 1.6, 1.216, 1, 0.35, 0.25, 0.35, 0.4, 0.0, 0.0, "reddot", 50.0, "weapon_ar", 0.45),
            new OnlineGun("smg", "MP40", "SMG", "weapon_smg", "smg_shot", 1.0, 28, 160, 1.6, 1.216, 1, 0.7, 0.504, 0.3, 0.4, 0.0, 0.0, "reddot", 56.0, "weapon_smg", 0.38),
            new OnlineGun("lever", "M1887", "SG", "weapon_lever", "lever_shot", 1.0, 2, 24, 1.7, 1.7, 8, 2.8, 2.2, 1.0, 1.4, 2.2, 0.0, "none", 58.0, "weapon_lever", 0.45),
            new OnlineGun("sg", "M1014", "SG", "weapon_sg", "sg_shot", 1.0, 6, 30, 2.4, 2.4, 8, 2.8, 2.2, 0.9, 1.4, 1.8, 0.0, "none", 58.0, "weapon_sg", 0.45),
            new OnlineGun("pistol", "BRUTE .50", "PISTOL", "weapon_pistol", "pistol_shot", 1.0, 7, 35, 1.43, 1.0868, 1, 0.5, 0.368, 0.35, 0.4, 0.0, 0.0, "reddot", 58.0, "weapon_pistol", 0.3),
            new OnlineGun("sniper", "FALCON SR", "SNIPER", "weapon_sniper", "sniper_shot", 1.0, 7, 21, 2.7, 2.052, 1, 6.0, 0.0, 3.0, 8.0, 3.0, 0.0, "sniper", 14.0, "weapon_sniper", 0.6),
            new OnlineGun("ak", "AK47", "AR", "weapon_ak", "ak_shot", 1.0, 30, 120, 1.8, 1.368, 1, 0.4, 0.299, 0.4, 0.5, 0.0, 0.0, "reddot", 50.0, "weapon_ak", 0.45),
            new OnlineGun("groza", "GROZA", "AR", "weapon_groza", "groza_shot", 1.0, 30, 120, 1.6, 1.216, 1, 0.35, 0.08, 0.4, 0.5, 0.6, 0.0, "reddot", 37.27, "weapon_groza", 0.45, scope2x: true),
            new OnlineGun("bizon", "BIZON", "SMG", "weapon_bizon", "bizon_shot", 1.0, 25, 150, 1.8, 1.368, 1, 0.6, 0.302, 0.3, 0.4, 0.0, 0.0, "reddot", 56.0, "weapon_bizon", 0.38),
            new OnlineGun("m1917", "M1917", "PISTOL", "weapon_m1917", "m1917_shot", 1.0, 12, 60, 2.25, 2.25, 1, 0.55, 0.431, 0.35, 0.4, 0.9, 0.0, "reddot", 58.0, "weapon_m1917", 0.3),
            new OnlineGun("sks", "SKS", "DMR", "weapon_sks", "sks_shot", 1.0, 10, 40, 2.15, 2.15, 1, 0.5, 0.014, 0.5, 0.8, 0.0, 0.0, "reddot", 37.27, "weapon_sks", 0.5, scope2x: true),
            new OnlineGun("kar98k", "KAR98K", "SNIPER", "weapon_kar98k", "kar98k_shot", 1.0, 5, 20, 3.0, 3.0, 1, 5.5, 0.0, 3.0, 8.0, 2.6, 0.0, "sniper", 14.0, "weapon_kar98k", 0.6),
            new OnlineGun("sidearm", "WREN 9", "PISTOL", "weapon_sidearm", "sidearm_shot", 1.0, 17, 34, 1.15, 0.874, 1, 0.5, 0.385, 0.3, 0.4, 0.8, 0.0, "reddot", 58.0, "weapon_sidearm", 0.3),
            new OnlineGun("fists", "FISTS", "MELEE", "v_fist", "hit_body", 1.0, -1, -1, 0.0, 0.0, 1, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, "none", 68.0, "", 0.2, melee: true),
        };

        /// The weapons the table knows (the protocol's 14).
        public static int Count => Defs.Length;

        /// The weapon of protocol index `index`; null for none (MatchProtocol.None, a DOWN's cause, an unknown index).
        public static OnlineGun Of(int index) => (uint)index < (uint)Defs.Length ? Defs[index] : null;

        /// The weapon whose weapons.gd id is `id` (null: none).
        public static OnlineGun Of(string id)
        {
            int i = IndexOf(id);
            return i >= 0 ? Defs[i] : null;
        }

        /// The protocol's index of weapons.gd id `id` (-1: none).
        public static int IndexOf(string id)
        {
            if (id == null) return -1;
            for (int i = 0; i < Defs.Length; i++)
                if (string.Equals(Defs[i].Id, id, StringComparison.Ordinal))
                    return i;
            return -1;
        }

        /// The protocol's weapon index of kit index `hand` (MatchKit) when the kit's gun is `gun`: the gun, the fists,
        /// the sidearm (MatchProtocol.None: the kit has no gun yet), or what the second hand holds in its place (SideOf).
        public static int IndexOfHand(int hand, int gun, int side = SidearmIndex)
        {
            switch (hand)
            {
                case FISTS: return FistsIndex;
                case SIDE: return side;
                default: return gun;
            }
        }

        /// Whether the match in `view` is played on the big map: a hand may be empty there, and the second one holds any gun.
        public static bool OnBigMap(MatchView view) => view != null && view.HasWelcome && view.Welcome.Map == BayOnline.MAP;

        /// The gun in the second hand: the sidearm; on the big map what the room says of it (MatchProtocol.None: none).
        public static int SideOf(MatchView view) => OnBigMap(view) ? view.Bay.Side : SidearmIndex;

        /// weapons.gd PICKABLE: the pick panel's guns, in the grid's order (the protocol's first 12).
        public static string[] Pickable()
        {
            var ids = new string[MatchProtocol.PickableCount];
            for (int i = 0; i < ids.Length; i++)
                ids[i] = Defs[i].Id;
            return ids;
        }
    }
}
