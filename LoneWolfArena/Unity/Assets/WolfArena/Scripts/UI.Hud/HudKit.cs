// HudKit (hud lane): what the HUD reads of scripts/weapons.gd (main) while there is no port of Weapons in Unity: the
// kit's indexes and SWITCH's cycle, the default pick and the sidearm, and of each weapon its icon and its magazine
// and reserve (the HUD editor's preview and a slot whose rounds the player does not tell: IKitView). The combat
// lane's Weapons port replaces this table; nothing else here is the game's rules.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.UI.Hud
{
    public static class HudKit
    {
        /// The kit (Fighter.set_loadout): the round's gun, the fists, the sidearm.
        public const int GUN = 0;
        public const int FISTS = 1;
        public const int SIDE = 2;
        /// SWITCH's order (and the weapon panel's small slots): the gun, the sidearm, the fists.
        public static readonly int[] CYCLE = { GUN, SIDE, FISTS };
        public const string DEFAULT_PICK = "ar";
        public const string SIDEARM = "sidearm";
        public const string FISTS_ID = "fists";

        /// id -> {"icon", "mag", "reserve", "scope", "crosshair", "attach"} (weapons.gd DEFS, with of "attach" only the
        /// SCOPE 2X the HUD reads; the fists: "melee" true, mag and reserve -1).
        static readonly GDict Defs = Make();

        static GDict Make()
        {
            var d = new GDict();
            void Gun(string id, string icon, long mag, long reserve, string scope, string crosshair, bool scope2x = false) =>
                d[id] = new GDict
                {
                    ["icon"] = icon, ["mag"] = mag, ["reserve"] = reserve, ["scope"] = scope, ["crosshair"] = crosshair,
                    ["attach"] = scope2x ? new List<object> { "SCOPE 2X" } : new List<object>(),
                };
            Gun("ar", "weapon_ar", 30, 120, "reddot", "ring");
            Gun("smg", "weapon_smg", 20, 100, "reddot", "ring");
            Gun("lever", "weapon_lever", 2, 24, "none", "wide");
            Gun("sg", "weapon_sg", 6, 30, "none", "wide");
            Gun("pistol", "weapon_pistol", 7, 21, "reddot", "ring");
            Gun("sniper", "weapon_sniper", 7, 21, "sniper", "dot");
            Gun("ak", "weapon_ak", 30, 120, "reddot", "ring");
            Gun("groza", "weapon_groza", 30, 120, "reddot", "ring", true);
            Gun("bizon", "weapon_bizon", 25, 100, "reddot", "ring");
            Gun("m1917", "weapon_m1917", 12, 36, "reddot", "ring");
            Gun("sks", "weapon_sks", 10, 40, "reddot", "ring", true);
            Gun("kar98k", "weapon_kar98k", 5, 20, "sniper", "dot");
            Gun(SIDEARM, "weapon_sidearm", 17, 34, "reddot", "ring");
            d[FISTS_ID] = new GDict
            {
                ["icon"] = "v_fist", ["mag"] = -1L, ["reserve"] = -1L, ["scope"] = "none", ["crosshair"] = "dot", ["melee"] = true,
                ["attach"] = new List<object>(),
            };
            return d;
        }

        /// Weapons.DEFS.get(id, DEFS[DEFAULT_PICK]). Read only.
        public static GDict Def(string id) => Defs.Get(id ?? "") as GDict ?? (GDict)Defs[DEFAULT_PICK];

        /// Weapons.DEFS.has(id)
        public static bool Has(string id) => Defs.Has(id ?? "");

        /// Weapons.is_melee(DEFS[id]): the fists.
        public static bool IsMelee(string id) => string.Equals(id, FISTS_ID, StringComparison.Ordinal);

        public static int Mag(string id) => (int)GV.Int(Def(id)["mag"]);

        public static int Reserve(string id) => (int)GV.Int(Def(id)["reserve"]);

        /// def.get("crosshair", "ring"): the crosshair the weapon is aimed with ("ring", "wide" or "dot").
        public static string Crosshair(string id) => GV.Str(Def(id).Get("crosshair", "ring"));

        /// Player.sight_of(def): the sight the weapon aims through: "sniper", "2x" (a red-dot gun with a SCOPE 2X),
        /// "reddot" or "none" (iron sights, the fists).
        public static string Sight(string id)
        {
            GDict def = Def(id);
            string s = GV.Str(def.Get("scope", "none"));
            if (s == "reddot" && def.Get("attach") is List<object> attach && attach.Contains("SCOPE 2X"))
                return "2x";
            return s;
        }

        /// The kit's weapon at `index` as Fighter.set_loadout gives it with the default pick: the gun, the fists, the
        /// sidearm ("" past the kit).
        public static string LoadoutId(int index)
        {
            switch (index)
            {
                case GUN: return DEFAULT_PICK;
                case FISTS: return FISTS_ID;
                case SIDE: return SIDEARM;
                default: return "";
            }
        }

        /// Weapons.icons(): every gun's icon (the boot and the HUD preload them).
        public static List<string> Icons()
        {
            var icons = new List<string>();
            foreach (KeyValuePair<string, object> e in Defs)
            {
                string icon = GV.Str(((GDict)e.Value)["icon"]);
                if (!IsMelee(e.Key) && !icons.Contains(icon))
                    icons.Add(icon);
            }
            return icons;
        }
    }
}
