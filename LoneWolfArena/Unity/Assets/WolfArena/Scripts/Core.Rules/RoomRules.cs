// Foundation lane: Assets/WolfArena/Scripts/Core.Rules/RoomRules.cs, assembly WolfArena.Core.Rules (engine-free).
// Ported from the Godot game at the pin 19eeff1: scripts/room_rules.gd (its last commit there: 3635fbe), with the
// one function of autoload/game.gd it reads, clean_text (ab0fb96), and the gun names of scripts/weapons.gd's DEFS
// (2657aef; CATCH-UP guns, below). Goldens/Rules/room_rules.json (Goldens/Rules/make_rules.gd: the game's own code
// run by Godot 4.7.2) holds what Godot answers for every function here, with the errors it reports:
// RoomRulesGoldenTests checks each row, RoomRulesTests the cases of tests/room_rules_unit.gd that are RoomRules' own.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// A CUSTOM ROOM's rules: the one object every arena plays them by (arena.gd 1 vs 1, team_arena.gd DUO /
    /// SQUAD). The host sets them on the room's create page (GAME tab, LobbyFriends); they travel to every phone in
    /// the room with the room's own messages, tagged by the host (Cloud: "rin" / the room group's roster carry
    /// `Text()`, the 1 vs 1's start carries it too), and each phone reads them back with `Parse()`. A match that is
    /// not a room's (training, QUICK MATCH, a duel, a group's own match, PLAY WITHOUT INTERNET) has none:
    /// `Active()` is then DEFAULTS, today's rules exactly.
    ///
    /// Keys (DEFAULTS = today's rules):
    ///   rounds  the rounds a side needs to win (1-7; 5 = the 1 vs 1's own, a team room starts on 4)
    ///   ammo    unlimited reserve ammo           walls / frags  unlimited walls / frags (up to a cap)
    ///   throw   walls and frags at all (false: none in the round)
    ///   hp      every fighter's health (200 = today's; 150, 100 or 50 = lower, heals stop there)
    ///   speed   movement speed, % (100 = today's)        jump  jump height, % (100 = today's)
    ///   gun     "pick" (today's: the pick panel), "fixed" (`gun_id` the whole match) or "random"
    ///           (a gun drawn for every pick, alike on every phone: Cloud.match_seed)
    ///   gun_id  the gun of "fixed"                       zone  the safe zone closes (false: never)
    ///   aim     aim assist allowed (false: manual aim for everyone, whatever their setting)
    ///   name    the room's name (shown in the room's lobby)
    ///   map     not Godot's: the number of the hall its host picked (Core.Rules.Map.Maps), only when it is another than the
    ///           first; the last word of the rules' line of text, which an older build leaves out
    /// Older builds (1.8.0) read only rounds / ammo / walls / frags (Cloud.rules_from) and play a DUO / SQUAD room
    /// by today's rules whatever the room's: a SOLO room whose other rules are not the defaults (`NeedsNew()`), and
    /// a team room whose rules are not CLASSIC (`IsClassic(r, true)`), do not let such a phone in
    /// (Cloud._on_room_ask).
    ///
    /// Godot's types: a GDScript int is a long here and a float a double, as in a GDict. Rules that Godot's
    /// sanitize cannot even read (a non-bool "ammo", "walls" or "frags": Godot has no == between it and true) make
    /// a GDScript runtime error there: sanitize gives {} and every function that reads its result errors in turn
    /// and gives its own default ("" / false / [] / 0); the port does the same, error lines included (ScriptError),
    /// as Godot's editor and a debug build do. A release export goes on past those errors instead; no build of the
    /// game writes such rules (Text() writes true / false), and which build the port follows for them is an open
    /// point for the integrator (ScriptError.cs).
    public sealed class RoomRules
    {
        const string FILE = "res://scripts/room_rules.gd";

        /// DEFAULTS: today's rules, in Godot's key order. A new GDict at every read: Godot's const Dictionary is
        /// read-only, so nobody can change the shared one.
        public static GDict DEFAULTS => Defaults.Duplicate();
        public static readonly ReadOnlyCollection<long> ROUNDS = Array.AsReadOnly(new[] { 1L, 3L, 4L, 5L, 7L });
        public static readonly ReadOnlyCollection<long> HP = Array.AsReadOnly(new[] { 200L, 150L, 100L, 50L });
        public static readonly ReadOnlyCollection<long> SPEED = Array.AsReadOnly(new[] { 100L, 50L, 75L, 125L, 150L });
        public static readonly ReadOnlyCollection<long> JUMP = Array.AsReadOnly(new[] { 100L, 150L, 200L });
        public static readonly ReadOnlyCollection<string> GUNS = Array.AsReadOnly(new[] { "pick", "fixed", "random" });
        /// The one more way of `gun`, which the Godot game has not: GUN COUNTER, guns and armour bought before every round
        /// (Core.Rules/Shop), in a room of four against four. An older build reads it as "pick".
        public const string COUNTER = "counter";
        public const long TEXT_V = 1;                  // the first field of Text(): its layout
        public const long NAME_MAX = 24;
        /// The keys an older build does not know: any of them off its default needs this build.
        public static readonly ReadOnlyCollection<string> NEW_KEYS = Array.AsReadOnly(new[] {
            "throw", "hp", "speed", "jump", "gun", "zone", "aim" });

        static readonly GDict Defaults = new GDict {
            { "rounds", 5L }, { "ammo", false }, { "walls", false }, { "frags", false }, { "throw", true }, { "hp", 200L },
            { "speed", 100L }, { "jump", 100L }, { "gun", "pick" }, { "gun_id", "ar" }, { "zone", true }, { "aim", true },
            { "name", "" },
        };

        /// Text()'s fields after TEXT_V, and Parse()'s keys for them, in that order.
        static readonly string[] TextKeys = {
            "rounds", "ammo", "walls", "frags", "throw", "hp", "speed", "jump", "gun", "gun_id", "zone", "aim", "name" };
        /// The hall's key in a room's rules (none: the first).
        public const string MAP = Map.Maps.MATCH_KEY;
        /// Sanitize: the switches that are on only when true, and those that are on unless false.
        static readonly string[] Unlimited = { "ammo", "walls", "frags" };
        static readonly string[] OnUnlessOff = { "throw", "zone", "aim" };

        /// rules: the room's rules, sanitized (DEFAULTS for a normal match).
        public GDict Rules { get; }
        /// custom: a room's rules (false: a normal match, DEFAULTS).
        public bool Custom { get; }

        /// RoomRules.new(from): a room's rules from `from` when it is a GDict with something in it, else today's.
        public RoomRules(object from = null)
        {
            if (from is GDict d && !d.IsEmpty())
            {
                Rules = Sanitize(d);
                Custom = true;
            }
            else
            {
                Rules = DEFAULTS;
            }
        }

        /// The rules the match being played goes by: the room's (Game.room_rules, set when a room's session starts)
        /// online, else today's. Godot reads Game.online and Game.room_rules itself; Core.Rules sits below the Save
        /// layer, so the caller passes them (GameState.Online, GameState.RoomRules).
        public static RoomRules Active(bool online, GDict roomRules)
        {
            if (online && roomRules != null && !roomRules.IsEmpty())
                return new RoomRules(roomRules);
            return new RoomRules();
        }

        /// Rules from untrusted data: known keys only, each value one of its choices (else the default).
        public static GDict Sanitize(object v)
        {
            GDict output = DEFAULTS;
            if (!(v is GDict d))
                return output;
            object r = d.Get("rounds", 5L);
            if (GV.IsNum(r))
                output["rounds"] = GMath.Clampi(GV.Int(r), 1, 7);
            foreach (string k in Unlimited)
            {
                // `d.get(k, false) == true`: Godot has == between a bool and only a bool or null, so any other value
                // here is a script error: sanitize stops and gives {}.
                bool on;
                try
                {
                    on = GV.Equal(d.Get(k, false), true);
                }
                catch (InvalidOperationException e)
                {
                    ScriptError.Report(e.Message, "sanitize", FILE, "66");
                    return new GDict();
                }
                output[k] = on;
            }
            foreach (string k in OnUnlessOff)
                output[k] = !(d.Get(k) is bool b && !b);
            output["hp"] = Choice(d.Get("hp"), HP, 200);
            output["speed"] = Choice(d.Get("speed"), SPEED, 100);
            output["jump"] = Choice(d.Get("jump"), JUMP, 100);
            output["gun"] = d.Get("gun") is string gun && (GUNS.Contains(gun) || gun == COUNTER) ? gun : "pick";
            output["gun_id"] = d.Get("gun_id") is string id && SaveTables.PICKABLE.Contains(id) ? id : SaveTables.DEFAULT_PICK;
            output["name"] = d.Get("name") is string name ? CleanName(name) : "";
            object map = d.Get(MAP);
            if (GV.IsNum(map) && GV.Int(map) > 1 && GV.Int(map) <= 255 && GV.Float(map) == (double)GV.Int(map))
                output[MAP] = GV.Int(map);
            return output;
        }

        /// A room's name as every phone shows it: the letters Game.clean_text keeps and the apostrophe, NAME_MAX
        /// characters at most (a player's name is cut at Game.NAME_MAX, a room's is not: before this,
        /// "NIGHTFOX21'S ROOM" read "NIGHTFOX21S RO").
        public static string CleanName(string t)
        {
            var parts = GStr.Split((t ?? "").Replace("\u2019", "'"), "'");
            var cleaned = new string[parts.Count];
            for (int i = 0; i < parts.Count; i++)
                cleaned[i] = CleanText(parts[i], (int)NAME_MAX);
            string joined = GStr.Left(string.Join("'", cleaned), (int)NAME_MAX);
            while (joined.StartsWith("'", StringComparison.Ordinal) || joined.EndsWith("'", StringComparison.Ordinal)
                   || joined.EndsWith(" ", StringComparison.Ordinal))
            {
                joined = GStr.StripEdges(TrimSuffix(TrimPrefix(joined, "'"), "'"));
            }
            return joined;
        }

        /// The name of a room its host left unnamed.
        public static string DefaultName(string who) => (who ?? "") + "'S ROOM";

        /// _choice: an int, or a float with no fraction, that is one of `choices`; else `fallback`.
        static long Choice(object v, ReadOnlyCollection<long> choices, long fallback)
        {
            if (GV.IsNum(v) && choices.Contains(GV.Int(v)) && GV.Float(v) == (double)GV.Int(v))
                return GV.Int(v);
            return fallback;
        }

        /// The rules as one line of text (what the host tags and the room's messages carry).
        public static string Text(GDict r)
        {
            GDict s = Sanitize(r);
            if (s.IsEmpty())
                return Refused("rounds", "text", "105", "");
            var fields = new List<object>(TextKeys.Length + 1) { TEXT_V };
            foreach (string k in TextKeys)
                fields.Add(s[k]);
            if (s.Has(MAP))
                fields.Add(s[MAP]);
            return GodotJson.Stringify(fields);
        }

        /// Text() read back ({} when it is not one: too long, another layout, wrong types).
        public static GDict Parse(object t)
        {
            if (!(t is string text) || GStr.Length(text) > 400 || !text.StartsWith("[", StringComparison.Ordinal))
                return new GDict();          // (a free text, a paid card's rules typed by hand: not ours)
            if (!(GodotJson.ParseString(text) is List<object> a) || a.Count < 14 || !GV.IsNum(a[0]) || GV.Int(a[0]) != TEXT_V)
                return new GDict();
            var d = new GDict();
            for (int i = 0; i < TextKeys.Length; i++)
                d[TextKeys[i]] = a[i + 1];
            if (a.Count > TextKeys.Length + 1)
                d[MAP] = a[TextKeys.Length + 1];
            return Sanitize(d);
        }

        /// Whether an older build (which knows only rounds / ammo / walls / frags) would play these differently.
        public static bool NeedsNew(GDict r)
        {
            GDict s = Sanitize(r);
            if (s.IsEmpty())
                return Refused("throw", "needs_new", "128", false);
            foreach (string k in NEW_KEYS)
            {
                if (!GV.Equal(s[k], Defaults[k]))
                    return true;
            }
            return false;
        }

        /// Whether these are today's rules (rounds aside: `team` picks the default it is compared with).
        public static bool IsClassic(GDict r, bool team = false)
        {
            GDict s = Sanitize(r);
            if (s.IsEmpty())
                return Refused("rounds", "is_classic", "140", false);
            foreach (KeyValuePair<string, object> kv in Defaults)
            {
                if (kv.Key == "name")
                    continue;
                object want = kv.Key == "rounds" ? (team ? 4L : 5L) : kv.Value;
                if (!GV.Equal(s[kv.Key], want))
                    return false;
            }
            return true;
        }

        /// The CLASSIC preset (today's rules) for a room of `size` (SOLO 1, DUO 2, SQUAD 4), keeping its name.
        public static GDict Classic(long size, string roomName = "")
        {
            GDict d = DEFAULTS;
            d["rounds"] = size <= 1 ? 5L : 4L;
            d["name"] = roomName ?? "";
            return d;
        }

        // ---------------------------------------------------------------- what the arenas read

        public long GetRounds() => Read("rounds", "get_rounds", "156", out object v) ? GV.Int(v) : 0;

        /// Movement speed factor (Fighter.rule_speed).
        public double SpeedMult() => Read("speed", "speed_mult", "161", out object v) ? GV.Float(v) / 100.0 : 0.0;

        /// Jump take-off speed factor (Fighter.rule_jump): the height grows with its square.
        public double JumpMult() => Read("jump", "jump_mult", "166", out object v) ? Math.Sqrt(GV.Float(v) / 100.0) : 0.0;

        /// Every fighter's health at a round's start and the most a heal brings back (Fighter.hp_max).
        public double Hp() => Read("hp", "hp", "171", out object v) ? GV.Float(v) : 0.0;

        public bool Throwables() => Read("throw", "throwables", "175", out object v) && GV.Truthy(v);

        public bool Zone() => Read("zone", "zone", "179", out object v) && GV.Truthy(v);

        public bool AimAssist() => Read("aim", "aim_assist", "183", out object v) && GV.Truthy(v);

        public bool UnlimitedAmmo() => Read("ammo", "unlimited_ammo", "187", out object v) && GV.Truthy(v);

        /// The walls ("wall") or frags ("grenade") one fighter may use in a round: `start` normally, none without
        /// throwables, `cap` when they are unlimited.
        public long ThrowCap(string kind, long start, long cap)
        {
            if (!Throwables())
                return 0;
            if (GV.Truthy(Rules.Get(kind == "wall" ? "walls" : "frags", false)))
                return cap;
            return start;
        }

        /// Whether a pick round gives a gun without the pick panel (ONE GUN or RANDOM).
        public bool GunForced() => Custom && Read("gun", "gun_forced", "202", out object v) && GV.Str(v) != "pick" && GV.Str(v) != COUNTER;

        /// The gun the round's pick gives without the pick panel: "fixed" its gun, "random" one drawn from `draw`
        /// (the same on every phone), "" = the pick panel as today.
        public string ForcedGun(long draw)
        {
            if (!Read("gun", "forced_gun", "208", out object gun))
                return "";
            switch (GV.Str(gun))
            {
                case "fixed":
                    return Read("gun_id", "forced_gun", "210", out object id) ? GV.Str(id) : "";
                case "random":
                    // rng.seed = draw (Godot's seed is a uint64: a negative draw is its two's complement);
                    // rng.randi() % Weapons.PICKABLE.size()
                    var rng = new Pcg32(unchecked((ulong)draw));
                    return SaveTables.PICKABLE[(int)(rng.Randi() % (uint)SaveTables.PICKABLE.Count)];
            }
            return "";
        }

        /// One row of the RULE TABLE: [key, label, value, differs] in Godot.
        public readonly struct TableRow : IEquatable<TableRow>
        {
            public readonly string Key;
            public readonly string Label;
            public readonly string Value;
            /// The value is not the CLASSIC preset's (the table shows it yellow).
            public readonly bool Differs;

            public TableRow(string key, string label, string value, bool differs)
            {
                Key = key;
                Label = label;
                Value = value;
                Differs = differs;
            }

            public bool Equals(TableRow o) => string.Equals(Key, o.Key, StringComparison.Ordinal)
                && string.Equals(Label, o.Label, StringComparison.Ordinal)
                && string.Equals(Value, o.Value, StringComparison.Ordinal) && Differs == o.Differs;

            public override bool Equals(object obj) => obj is TableRow o && Equals(o);

            public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Key ?? "") ^ (Differs ? 1 : 0);

            /// str(row), Godot's text: ["hp", "HP", "200", false].
            public override string ToString() => GV.Str(new List<object> { Key, Label, Value, Differs });
        }

        /// The rules as the room's RULE TABLE shows them (RoomPage, the list's rules sheet): rows [key, label, value,
        /// differs] in the table's order (ROUNDS TO WIN, HP, MOVEMENT SPEED, JUMP HEIGHT first: the four the folded
        /// table shows); `differs` = the value is not the CLASSIC preset's (yellow). WALLS AND FRAGS off: WALLS and
        /// FRAGS say NONE too (what the match gives, whatever their own switches hold).
        public static List<TableRow> Table(GDict r, bool team = false)
        {
            GDict s = Sanitize(r);
            GDict c = Classic(team ? 2 : 1);
            if (s.IsEmpty())
                return Refused("gun", "table", "227", new List<TableRow>());
            string gun = "YOUR PICK";
            switch (GV.Str(s["gun"]))
            {
                case "fixed":
                    string name = GunName(GV.Str(s["gun_id"]));
                    gun = name != null ? GStr.ToUpper(name) : "ONE GUN";
                    break;
                case "random":
                    gun = "RANDOM";
                    break;
                case COUNTER:
                    gun = "COUNTER";
                    break;
            }
            bool thrown = GV.Truthy(s["throw"]);
            bool walls = GV.Truthy(s["walls"]), frags = GV.Truthy(s["frags"]), ammo = GV.Truthy(s["ammo"]);
            bool zone = GV.Truthy(s["zone"]), aim = GV.Truthy(s["aim"]);
            long rounds = GV.Int(s["rounds"]), hp = GV.Int(s["hp"]), speed = GV.Int(s["speed"]), jump = GV.Int(s["jump"]);
            bool classicThrown = GV.Truthy(c["throw"]);
            return new List<TableRow> {
                new TableRow("rounds", "ROUNDS TO WIN", GV.Str(rounds), rounds != GV.Int(c["rounds"])),
                new TableRow("hp", "HP", GV.Str(hp), hp != GV.Int(c["hp"])),
                new TableRow("speed", "MOVEMENT SPEED", GV.Str(speed) + "%", speed != GV.Int(c["speed"])),
                new TableRow("jump", "JUMP HEIGHT", GV.Str(jump) + "%", jump != GV.Int(c["jump"])),
                new TableRow("gun", "GUNS", gun, GV.Str(s["gun"]) != GV.Str(c["gun"])),
                new TableRow("throw", "WALLS AND FRAGS", thrown ? "YES" : "NONE", thrown != classicThrown),
                new TableRow("walls", "WALLS", thrown ? (walls ? "UNLIMITED" : "NORMAL") : "NONE",
                    walls != GV.Truthy(c["walls"]) || thrown != classicThrown),
                new TableRow("frags", "FRAGS", thrown ? (frags ? "UNLIMITED" : "NORMAL") : "NONE",
                    frags != GV.Truthy(c["frags"]) || thrown != classicThrown),
                new TableRow("ammo", "AMMO", ammo ? "UNLIMITED" : "NORMAL", ammo != GV.Truthy(c["ammo"])),
                new TableRow("zone", "FLOOD", zone ? "COMES" : "NEVER", zone != GV.Truthy(c["zone"])),
                new TableRow("aim", "AIM ASSIST", aim ? "ALLOWED" : "OFF", aim != GV.Truthy(c["aim"])),
            };
        }

        /// The last round of a match to `goal` wins that can end before a side has them (first to 7: round 9, 5-4 then wins it:
        /// ArenaRules.LastRound), 0 for a goal whose rounds are all played. The pages say it beside the goal. Not in Godot
        /// (Tools/ported_from/gap_money.txt FIRST TO 7): Table and Summary stay Godot's, a room's card carries them to other phones.
        public static long MostRounds(long goal)
        {
            long last = ArenaRules.LastRound(goal);
            return last < 2 * goal - 1 ? last : 0;
        }

        /// Summary as this phone's own pages show it: a goal that may not be reached says how many rounds there are at most.
        public static List<string> Lines(GDict r, bool team = false)
        {
            List<string> lines = Summary(r, team);
            long most = lines.Count != 0 ? MostRounds(GV.Int(Sanitize(r)["rounds"])) : 0;
            if (most > 0)
                lines[0] += " (AT MOST " + GV.Str(most) + " ROUNDS)";
            return lines;
        }

        /// The rules as short lines for the room's lobby (SlotPanel's RULES strip, the room tab).
        public static List<string> Summary(GDict r, bool team = false)
        {
            GDict s = Sanitize(r);
            if (s.IsEmpty())
                return Refused("rounds", "summary", "255", new List<string>());
            var output = new List<string>();
            long rounds = GV.Int(s["rounds"]);
            output.Add("FIRST TO " + GV.Str(rounds));
            if (IsClassic(s, team) && rounds == (team ? 4 : 5))
            {
                output.Add("CLASSIC RULES");
                return output;
            }
            long hp = GV.Int(s["hp"]), speed = GV.Int(s["speed"]), jump = GV.Int(s["jump"]);
            if (hp != 200)
                output.Add("HP " + GV.Str(hp));
            if (speed != 100)
                output.Add("SPEED " + GV.Str(speed) + "%");
            if (jump != 100)
                output.Add("JUMP " + GV.Str(jump) + "%");
            switch (GV.Str(s["gun"]))
            {
                case "fixed":
                    string name = GunName(GV.Str(s["gun_id"]));
                    output.Add(name != null ? "GUN: " + name : "ONE GUN");
                    break;
                case "random":
                    output.Add("RANDOM GUNS");
                    break;
                case COUNTER:
                    output.Add("GUN COUNTER");
                    break;
            }
            if (!GV.Truthy(s["throw"]))
            {
                output.Add("NO WALLS OR FRAGS");
            }
            else
            {
                if (GV.Truthy(s["walls"]))
                    output.Add("UNLIMITED WALLS");
                if (GV.Truthy(s["frags"]))
                    output.Add("UNLIMITED FRAGS");
            }
            if (GV.Truthy(s["ammo"]))
                output.Add("UNLIMITED AMMO");
            if (!GV.Truthy(s["zone"]))
                output.Add("NO FLOOD");
            if (!GV.Truthy(s["aim"]))
                output.Add("NO AIM ASSIST");
            return output;
        }

        // ---------------------------------------------------------------- the rest of the game it reads

        /// A plain letter for an accented capital (Latin-1 and Latin Extended-A): game.gd's FOLD, in its order.
        static readonly string[][] Fold = {
            new[] { "A", "\u00c0\u00c1\u00c2\u00c3\u00c4\u00c5\u0100\u0102\u0104" },
            new[] { "C", "\u00c7\u0106\u0108\u010a\u010c" },
            new[] { "D", "\u00d0\u010e\u0110" },
            new[] { "E", "\u00c8\u00c9\u00ca\u00cb\u0112\u0114\u0116\u0118\u011a" },
            new[] { "G", "\u011c\u011e\u0120\u0122" },
            new[] { "H", "\u0124\u0126" },
            new[] { "I", "\u00cc\u00cd\u00ce\u00cf\u0128\u012a\u012c\u012e\u0130" },
            new[] { "J", "\u0134" },
            new[] { "K", "\u0136" },
            new[] { "L", "\u0139\u013b\u013d\u013f\u0141" },
            new[] { "N", "\u00d1\u0143\u0145\u0147" },
            new[] { "O", "\u00d2\u00d3\u00d4\u00d5\u00d6\u00d8\u014c\u014e\u0150" },
            new[] { "R", "\u0154\u0156\u0158" },
            new[] { "S", "\u015a\u015c\u015e\u0160" },
            new[] { "T", "\u0162\u0164\u0166" },
            new[] { "U", "\u00d9\u00da\u00db\u00dc\u0168\u016a\u016c\u016e\u0170\u0172" },
            new[] { "W", "\u0174" },
            new[] { "Y", "\u00dd\u0176\u0178" },
            new[] { "Z", "\u0179\u017b\u017d" },
            new[] { "AE", "\u00c6" },
            new[] { "OE", "\u0152" },
            new[] { "SS", "\u00df" },
            new[] { "TH", "\u00de" },
        };

        /// Game.clean_text(t, max_len) (autoload/game.gd): text a player types for others to see, upper-case A-Z,
        /// 0-9, space, _ - . and at most max_len characters; accented Latin letters become their plain letter
        /// (JOSÉ -> JOSE, MÜLLER -> MULLER, ß -> SS), anything else (other scripts, symbols) is dropped. Core.Rules
        /// sits below the Save layer, where the data lane's GameState.CleanText is the same function: this copy is
        /// checked against Godot through CleanName's golden rows, and when game.gd's clean_text or FOLD change at a
        /// pin move, both copies change.
        static string CleanText(string t, int maxLen)
        {
            string up = GStr.ToUpper(GStr.StripEdges(t));
            var sb = new StringBuilder(up.Length);
            for (int i = 0; i < up.Length; i++)
            {
                // `for ch in ...`: one code point at a time (Godot's strings are UTF-32)
                char ch = up[i];
                if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == ' ' || ch == '_' || ch == '-' || ch == '.')
                {
                    sb.Append(ch);
                }
                else if (ch >= '\u00c0')
                {
                    if (char.IsHighSurrogate(ch) && i + 1 < up.Length && char.IsLowSurrogate(up[i + 1]))
                        i++;                 // past U+FFFF: no plain letter (FOLD holds Latin-1 and Latin Extended-A)
                    else
                        sb.Append(FoldLetter(ch));
                }
            }
            return GStr.Substr(GStr.StripEdges(sb.ToString()), 0, maxLen);
        }

        /// game.gd _fold_letter: the plain letter of an accented capital, "" for anything else.
        static string FoldLetter(char ch)
        {
            foreach (string[] f in Fold)
            {
                if (f[1].IndexOf(ch) >= 0)
                    return f[0];
            }
            return "";
        }

        /// Weapons.DEFS[id].name, or null where DEFS has no `id` (scripts/weapons.gd at the pin). CATCH-UP guns
        /// (PLAN 0.2): the guns lane is rewriting weapons.gd; when the pin moves past that merge, foundation STEP 2d
        /// ports it with its DEFS, this reads Weapons.DEFS and the table goes (Goldens/Rules regenerated: the table
        /// and summary rows of every pickable gun check each name).
        static string GunName(string id) => GunNames.TryGetValue(id ?? "", out string name) ? name : null;

        static readonly Dictionary<string, string> GunNames = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "ar", "M4A1" }, { "smg", "MP40" }, { "lever", "M1887" }, { "sg", "M1014" }, { "pistol", "BRUTE .50" },
            { "sniper", "FALCON SR" }, { "ak", "AK47" }, { "groza", "GROZA" }, { "bizon", "BIZON" }, { "m1917", "M1917" },
            { "sks", "SKS" }, { "kar98k", "KAR98K" }, { "sidearm", "WREN 9" }, { "fists", "FISTS" },
        };

        // ---------------------------------------------------------------- Godot's errors

        /// rules.<key> in one of the methods: the value, or (the key is not there: rules Sanitize refused) Godot's
        /// error, after which the method gives its return type's default. Godot names a method "RoomRules.<name>".
        bool Read(string key, string method, string line, out object v)
        {
            if (Rules.TryGetValue(key, out v))
                return true;
            ScriptError.Report(ScriptError.NoKey(key), "RoomRules." + method, FILE, line);
            return false;
        }

        /// A static function reading the {} of rules Sanitize refused: Godot's error at the first key it reads, and
        /// the function's default. (Sanitize gives every key or none.)
        static T Refused<T>(string firstKey, string function, string line, T result)
        {
            ScriptError.Report(ScriptError.NoKey(firstKey), function, FILE, line);
            return result;
        }

        static string TrimPrefix(string s, string prefix) =>
            s.StartsWith(prefix, StringComparison.Ordinal) ? s.Substring(prefix.Length) : s;

        static string TrimSuffix(string s, string suffix) =>
            s.EndsWith(suffix, StringComparison.Ordinal) ? s.Substring(0, s.Length - suffix.Length) : s;
    }
}
