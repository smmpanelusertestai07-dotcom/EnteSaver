// HudKit (hud lane): what the HUD reads of scripts/weapons.gd (main): the kit's indexes and SWITCH's cycle, the default
// pick, the pick grid's guns and the sidearm, and of each weapon its name, class, icon, magazine and reserve, its
// attachments and the numbers of the pick's stat panel (stat_bars, magazine_text, attach_effect: HudPanels). The HUD
// editor's preview and a slot whose rounds the player does not tell (IKitView) read it too. The integration
// (unity/integrate): it no longer holds a copy of weapons.gd's DEFS; every value and function here forwards to the combat
// lane's port (Core.Rules Combat/Weapons.cs: DEFS, PICKABLE, CYCLE, STATS, stat_bars, magazine_text, attach_effect,
// icons), under the names the HUD has always read. Nothing here is the game's rules.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.UI.Hud
{
    public static class HudKit
    {
        /// The kit (Fighter.set_loadout): the round's gun, the fists, the sidearm.
        public const int GUN = Weapons.GUN;
        public const int FISTS = Weapons.FISTS;
        public const int SIDE = Weapons.SIDE;
        /// SWITCH's order (and the weapon panel's small slots): the gun, the sidearm, the fists.
        public static readonly int[] CYCLE = new List<int>(Weapons.CYCLE).ToArray();
        public const string DEFAULT_PICK = Weapons.DEFAULT_PICK;
        public const string SIDEARM = Weapons.SIDEARM;
        public const string FISTS_ID = "fists";
        /// Weapons.PICKABLE: the weapon pick's grid in its order (the classic picks first).
        public static readonly string[] PICKABLE = new List<string>(Weapons.PICKABLE).ToArray();

        /// Weapons.GUN_MOVE_MAX: the most a gun's own `move` counts for.
        public const double GUN_MOVE_MAX = Weapons.GUN_MOVE_MAX;

        /// Weapons.STATS: the stat panel's eight armoury stats, in the reference roster's order.
        public static readonly string[] STATS = new List<string>(Weapons.STATS).ToArray();

        /// id -> Weapons.DEFS[id] with the keys the HUD reads (built once from the combat lane's port): "name", "class",
        /// "icon", "mag", "reserve", "scope", "crosshair", "attach", the stat panel's numbers ("damage", "pellets",
        /// "interval", "falloff_start", "range", "reload", "spread_ads", "spread_per_shot", "spread_max", "pen",
        /// "mag_base" where the def has one, "move" but for the fists) and the fists' "melee".
        static readonly GDict Defs = Make();

        static GDict Make()
        {
            var d = new GDict();
            foreach (string id in Weapons.DEF_ORDER)
            {
                WeaponDef w = Weapons.DEFS[id];
                var e = new GDict
                {
                    ["name"] = w.Name, ["class"] = w.Class, ["icon"] = w.Icon, ["mag"] = (long)w.Mag, ["reserve"] = (long)w.Reserve,
                    ["scope"] = w.Scope, ["attach"] = new List<object>(w.Attach), ["damage"] = w.Damage, ["pellets"] = (long)w.Pellets,
                    ["interval"] = w.Interval, ["falloff_start"] = w.FalloffStart, ["range"] = w.Range, ["reload"] = w.Reload,
                    ["spread_ads"] = w.SpreadAds, ["spread_per_shot"] = w.SpreadPerShot, ["spread_max"] = w.SpreadMax, ["pen"] = w.Pen,
                };
                if (!string.IsNullOrEmpty(w.Crosshair))
                    e["crosshair"] = w.Crosshair;
                if (w.MagBase.HasValue)
                    e["mag_base"] = (long)w.MagBase.Value;
                if (w.Move.HasValue)
                    e["move"] = w.Move.Value;
                if (w.Melee)
                    e["melee"] = true;
                d[id] = e;
            }
            return d;
        }

        /// Weapons.DEFS.get(id, DEFS[DEFAULT_PICK]). Read only.
        public static GDict Def(string id) => Defs.Get(id ?? "") as GDict ?? (GDict)Defs[DEFAULT_PICK];

        /// Weapons.DEFS.has(id)
        public static bool Has(string id) => Weapons.DEFS.ContainsKey(id ?? "");

        /// Weapons.is_melee(DEFS[id]): the fists.
        public static bool IsMelee(string id) => Weapons.DEFS.TryGetValue(id ?? "", out WeaponDef w) && Weapons.IsMelee(w);

        public static int Mag(string id) => Weapons.DefOrDefault(id).Mag;

        public static int Reserve(string id) => Weapons.DefOrDefault(id).Reserve;

        /// def.name: the gun's name on its pick card ("M4A1").
        public static string Name(string id) => Weapons.DefOrDefault(id).Name;

        /// def["class"]: "AR", "SMG", "SG", "PISTOL", "DMR", "SNIPER" or "MELEE".
        public static string Class(string id) => Weapons.DefOrDefault(id).Class;

        /// def.get("attach", []): the attachments of the gun's kit, in their order. Read only.
        public static List<object> Attach(string id) => Def(id).Get("attach") as List<object> ?? new List<object>();

        /// def.get("crosshair", "ring"): the crosshair the weapon is aimed with ("ring", "wide" or "dot").
        public static string Crosshair(string id) => GV.Str(Def(id).Get("crosshair", "ring"));

        /// Player.sight_of(def): the sight the weapon aims through: "sniper", "2x" (a red-dot gun with a SCOPE 2X),
        /// "reddot" or "none" (iron sights, the fists).
        public static string Sight(string id)
        {
            WeaponDef w = Weapons.DefOrDefault(id);
            if (w.Scope == "reddot" && Array.IndexOf(w.Attach, "SCOPE 2X") >= 0)
                return "2x";
            return w.Scope;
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
        public static List<string> Icons() => Weapons.Icons();

        // ------------------------------------------------------------------ the pick's stat panel (weapons.gd)

        /// Weapons.stat_bars(id): the stat panel of gun `id` in STATS' order: every bar 0..100 on the one scale all guns
        /// share, MAGAZINE its rounds (a count, not a bar). An unknown id reads as the default pick.
        public static double[] StatBars(string id)
        {
            GDict bars = Weapons.StatBars(id);
            var o = new double[STATS.Length];
            for (int i = 0; i < STATS.Length; i++)
                o[i] = GV.Float(bars[STATS[i]]);
            return o;
        }

        /// Weapons.move_mult(def) of a Def(id) entry: its own `move` (at most GUN_MOVE_MAX), else its class's CLASS_MOVE
        /// (the fists).
        public static double MoveMult(GDict def)
        {
            if (def.Has("move") && !GV.Truthy(def.Get("melee", false)))
                return GMath.Minf(GV.Float(def["move"]), GUN_MOVE_MAX);
            return Weapons.CLASS_MOVE.TryGetValue(GV.Str(def.Get("class", "")), out double m) ? m : 1.0;
        }

        /// Weapons.magazine_text(id): the magazine as the pick shows it: "30", or "5 -> 7" for a gun whose kit has the
        /// MAGAZINE (the bare gun's rounds, then the kit's).
        public static string MagazineText(string id) => Weapons.MagazineText(id);

        /// Weapons.attach_effect(attachment, id): an attachment's one-line effect on gun `id` ("STEADIER LONG BURSTS", "5 -> 7
        /// ROUNDS"); "" for one it does not know.
        public static string AttachEffect(string attachment, string id) => Weapons.AttachEffect(attachment, id);
    }
}
