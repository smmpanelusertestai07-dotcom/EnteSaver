// HudKit (hud lane): what the HUD reads of scripts/weapons.gd (main) while there is no port of Weapons in Unity: the
// kit's indexes and SWITCH's cycle, the default pick, the pick grid's guns and the sidearm, and of each weapon its
// name, class, icon, magazine and reserve, its attachments and the numbers of the pick's stat panel (stat_bars,
// magazine_text, attach_effect: HudPanels). The HUD editor's preview and a slot whose rounds the player does not tell
// (IKitView) read it too. The combat lane's Weapons port replaces this table and these functions (the same names);
// nothing else here is the game's rules.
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
        /// Weapons.PICKABLE: the weapon pick's grid in its order (the classic picks first).
        public static readonly string[] PICKABLE =
        {
            "ar", "smg", "lever", "sg", "pistol", "sniper", "ak", "groza", "bizon", "m1917", "sks", "kar98k",
        };

        /// Weapons.CLASS_MOVE: the movement factor of a weapon without its own `move` (the fists), by class.
        static readonly Dictionary<string, double> CLASS_MOVE = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["MELEE"] = 1.15, ["SMG"] = 1.06, ["AR"] = 1.0, ["PISTOL"] = 1.0, ["SG"] = 0.97, ["DMR"] = 0.95, ["SNIPER"] = 0.92,
        };
        public const double GUN_MOVE_MAX = 1.06;

        /// Weapons.ATTACH_EFFECT's texts: the pick's chip line of each attachment ("%d -> %d ROUNDS" for the MAGAZINE).
        static readonly Dictionary<string, string> ATTACH_EFFECT = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MUZZLE"] = "LONGER RANGE", ["FOREGRIP"] = "LESS RECOIL", ["STOCK"] = "STEADIER ON THE MOVE",
            ["MAGAZINE"] = "%d -> %d ROUNDS", ["SCOPE 2X"] = "ZOOM WHEN AIMING", ["SCOPE 4X"] = "ZOOM WHEN AIMING",
            ["SCOPE 8X"] = "ZOOM WHEN AIMING",
        };

        /// Weapons.STATS: the stat panel's eight armoury stats, in the reference roster's order.
        public static readonly string[] STATS =
        {
            "DAMAGE", "RATE OF FIRE", "RANGE", "RELOAD SPEED", "MAGAZINE", "ACCURACY", "MOVEMENT SPEED", "ARMOR PENETRATION",
        };
        static readonly double[,] DAMAGE_CURVE = { { 0.0, 0.0 }, { 60.0, 60.0 }, { 220.0, 100.0 } };
        static readonly double[,] RATE_CURVE = { { 0.0, 0.0 }, { 0.75, 27.0 }, { 10.0, 57.0 }, { 14.5, 85.0 } };

        /// id -> weapons.gd's DEFS entry with the keys the HUD reads: "name", "class", "icon", "mag", "reserve", "scope",
        /// "crosshair", "attach", the stat panel's numbers ("damage", "pellets", "interval", "falloff_start", "range",
        /// "reload", "spread_ads", "spread_per_shot", "spread_max", "pen", "mag_base" where the kit has a MAGAZINE,
        /// "move" but for the fists) and the fists' "melee".
        static readonly GDict Defs = Make();

        static GDict Make()
        {
            var d = new GDict();
            string[] none = new string[0];
            void Def(string id, string name, string cls, string icon, long mag, long reserve, string scope, string crosshair,
                string[] attach, double damage, long pellets, double interval, double falloffStart, double range, double reload,
                double spreadAds, double spreadPerShot, double spreadMax, double pen, long magBase = -1, double move = double.NaN,
                bool melee = false)
            {
                var e = new GDict
                {
                    ["name"] = name, ["class"] = cls, ["icon"] = icon, ["mag"] = mag, ["reserve"] = reserve, ["scope"] = scope,
                    ["crosshair"] = crosshair, ["attach"] = new List<object>(attach), ["damage"] = damage, ["pellets"] = pellets,
                    ["interval"] = interval, ["falloff_start"] = falloffStart, ["range"] = range, ["reload"] = reload,
                    ["spread_ads"] = spreadAds, ["spread_per_shot"] = spreadPerShot, ["spread_max"] = spreadMax, ["pen"] = pen,
                };
                if (magBase >= 0)
                    e["mag_base"] = magBase;
                if (!double.IsNaN(move))
                    e["move"] = move;
                if (melee)
                    e["melee"] = true;
                d[id] = e;
            }
            // (weapons.gd's DEFS at 041233d, the values as written there)
            Def("ar", "M4A1", "AR", "weapon_ar", 30, 120, "reddot", "ring", new[] { "MUZZLE", "FOREGRIP", "STOCK" },
                54.0, 1, 0.1, 45.1, 112.9, 2.5, 0.25, 0.25, 2.6, 0.08, move: 1.0);
            Def("smg", "MP40", "SMG", "weapon_smg", 20, 100, "reddot", "ring", none,
                48.0, 1, 0.0705, 10.9, 27.1, 2.5, 0.504, 0.309, 4.0, 0.1, move: 1.06);
            Def("lever", "M1887", "SG", "weapon_lever", 2, 24, "none", "wide", none,
                23.75, 8, 0.21, 9.4, 23.6, 2.6, 2.2, 0.0, 0.0, 0.08, move: 1.019);
            Def("sg", "M1014", "SG", "weapon_sg", 6, 30, "none", "wide", new[] { "STOCK" },
                21.3, 8, 0.225, 5.7, 14.3, 3.1, 2.2, 0.0, 0.0, 0.0, move: 1.012);
            Def("pistol", "BRUTE .50", "PISTOL", "weapon_pistol", 7, 21, "reddot", "ring", none,
                150.0, 1, 0.344, 46.29, 115.71, 2.3, 0.368, 0.564, 3.0, 0.0, move: 1.039);
            Def("sniper", "FALCON SR", "SNIPER", "weapon_sniper", 7, 21, "sniper", "dot", new[] { "SCOPE 8X", "MAGAZINE" },
                200.0, 1, 1.4, 55.94, 139.86, 3.2, 0.0, 0.0, 0.0, 0.1, magBase: 5, move: 0.971);
            Def("ak", "AK47", "AR", "weapon_ak", 30, 120, "reddot", "ring", new[] { "MUZZLE", "FOREGRIP" },
                66.0, 1, 0.1066, 41.7, 104.3, 2.7, 0.299, 0.426, 3.4, 0.1, move: 1.0);
            Def("groza", "GROZA", "AR", "weapon_groza", 30, 120, "reddot", "ring", new[] { "MUZZLE", "FOREGRIP", "SCOPE 2X" },
                63.0, 1, 0.0984, 44.0, 110.0, 2.5, 0.08, 0.085, 3.0, 0.3, move: 1.0);
            Def("bizon", "BIZON", "SMG", "weapon_bizon", 25, 100, "reddot", "ring", new[] { "MUZZLE", "STOCK" },
                53.0, 1, 0.0776, 11.4, 28.6, 2.7, 0.302, 0.228, 4.0, 0.0, move: 1.06);
            Def("m1917", "M1917", "PISTOL", "weapon_m1917", 12, 36, "reddot", "ring", new[] { "FOREGRIP", "STOCK" },
                66.0, 1, 0.1, 10.29, 25.71, 3.05, 0.431, 0.337, 2.6, 0.2, move: 1.039);
            Def("sks", "SKS", "DMR", "weapon_sks", 10, 40, "reddot", "ring", new[] { "SCOPE 2X", "MUZZLE" },
                131.5, 1, 0.2934, 53.89, 134.71, 2.95, 0.014, 0.046, 2.5, 0.1, move: 0.981);
            Def("kar98k", "KAR98K", "SNIPER", "weapon_kar98k", 5, 20, "sniper", "dot", new[] { "SCOPE 8X" },
                157.5, 1, 1.3, 48.0, 120.0, 3.35, 0.0, 0.0, 0.0, 0.54, move: 0.971);
            Def(SIDEARM, "WREN 9", "PISTOL", "weapon_sidearm", 17, 34, "reddot", "ring", none,
                39.0, 1, 0.167, 10.0, 28.0, 1.8, 0.385, 0.3, 2.2, 0.0, move: 1.039);
            Def(FISTS_ID, "FISTS", "MELEE", "v_fist", -1, -1, "none", "dot", none,
                39.0, 1, 0.45, 2.0, 2.0, 0.0, 0.0, 0.0, 0.0, 0.0, melee: true);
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

        /// def.name: the gun's name on its pick card ("M4A1").
        public static string Name(string id) => GV.Str(Def(id)["name"]);

        /// def["class"]: "AR", "SMG", "SG", "PISTOL", "DMR", "SNIPER" or "MELEE".
        public static string Class(string id) => GV.Str(Def(id)["class"]);

        /// def.get("attach", []): the attachments of the gun's kit, in their order. Read only.
        public static List<object> Attach(string id) => Def(id).Get("attach") as List<object> ?? new List<object>();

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

        // ------------------------------------------------------------------ the pick's stat panel (weapons.gd)

        /// Weapons.stat_bars(id): the stat panel of gun `id` in STATS' order: every bar 0..100 on the one scale all guns
        /// share, MAGAZINE its rounds (a count, not a bar). An unknown id reads as the default pick.
        public static double[] StatBars(string id)
        {
            GDict d = Def(id);
            double cone = F(d, "spread_ads") + GMath.Minf(F(d, "spread_per_shot"), F(d, "spread_max"));
            return new[]
            {
                Curve(F(d, "damage") * GV.Int(d["pellets"]), DAMAGE_CURVE),
                Curve(1.0 / GMath.Maxf(F(d, "interval"), 0.01), RATE_CURVE),
                GMath.Clampf((F(d, "falloff_start") + F(d, "range")) * 0.5, 0.0, 100.0),
                GMath.Clampf(170.4 - 40.0 * F(d, "reload"), 0.0, 100.0),
                GV.Int(d["mag"]),
                GMath.Clampf(100.0 * Math.Exp(-cone / 0.75), 0.0, 100.0),
                GMath.Clampf(68.3 + (MoveMult(d) - 1.0) * 21.8 / 0.06, 0.0, 100.0),
                GMath.Clampf(GV.Float(d.Get("pen", 0.0)) * 100.0, 0.0, 100.0),
            };
        }

        static double F(GDict d, string key) => GV.Float(d[key]);

        /// Weapons._curve: a piecewise-linear scale through `points` (x rising), flat past both ends.
        static double Curve(double x, double[,] points)
        {
            double ax = points[0, 0], ay = points[0, 1];
            if (x <= ax)
                return ay;
            for (int i = 1; i < points.GetLength(0); i++)
            {
                double bx = points[i, 0], by = points[i, 1];
                if (x <= bx)
                    return GMath.Lerp(ay, by, (x - ax) / GMath.Maxf(bx - ax, 0.0001));
                ax = bx;
                ay = by;
            }
            return ay;
        }

        /// Weapons.move_mult(def): its own `move` (at most GUN_MOVE_MAX), else its class's CLASS_MOVE (the fists).
        public static double MoveMult(GDict def)
        {
            if (def.Has("move") && !GV.Truthy(def.Get("melee", false)))
                return GMath.Minf(GV.Float(def["move"]), GUN_MOVE_MAX);
            return CLASS_MOVE.TryGetValue(GV.Str(def.Get("class", "")), out double m) ? m : 1.0;
        }

        /// Weapons.magazine_text(id): the magazine as the pick shows it: "30", or "5 -> 7" for a gun whose kit has the
        /// MAGAZINE (the bare gun's rounds, then the kit's).
        public static string MagazineText(string id)
        {
            GDict d = Def(id);
            long mag = GV.Int(d["mag"]);
            long magBase = GV.Int(d.Get("mag_base", mag));
            if (Attach(id).Contains("MAGAZINE") && magBase != mag)
                return GV.Str(magBase) + " -> " + GV.Str(mag);
            return GV.Str(mag);
        }

        /// Weapons.attach_effect(attachment, id): an attachment's one-line effect on gun `id` ("LESS RECOIL", "5 -> 7
        /// ROUNDS"); "" for one it does not know.
        public static string AttachEffect(string attachment, string id)
        {
            string text = ATTACH_EFFECT.TryGetValue(attachment ?? "", out string t) ? t : "";
            if (attachment == "MAGAZINE")
            {
                GDict d = Def(id);
                long mag = GV.Int(d["mag"]);
                return GStr.Format(text, GV.Int(d.Get("mag_base", mag)), mag);
            }
            return text;
        }
    }
}
