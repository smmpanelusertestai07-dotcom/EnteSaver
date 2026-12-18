// Data lane: Assets/WolfArena/Scripts/Core.Rules/SaveTables/SaveTables.cs, assembly WolfArena.Core.Rules (engine-free).
// Ported from the Godot game at the pin 19eeff1 (Tools/ported_from/data.txt): scripts/character_model.gd,
// lobby_profile.gd, weapons.gd, hud.gd, hud_hits.gd (with hud_draw.gd's DMG_BODY), cloud.gd and perf_governor.gd.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// The tables autoload/game.gd's settings and profile sanitizers read from other classes (grep game.gd for
    /// "\w+\.[A-Z_]+"), under their Godot names, so the Save layer (GameState) never needs the Game, UI or Net
    /// layer, and no Unity-side copy of a table can make GameState reset a valid outfit, avatar, colour or gun
    /// (PLAN 2.1, 2.5e). The Game, UI and Net ports read these from here instead of declaring their own.
    /// Goldens/Save/save_tables.json (Goldens/Save/make_save.gd, run by Godot 4.7.2 on the game's own classes)
    /// holds every value as Godot has it; SaveTablesTests checks each one. Like GDScript consts, they cannot be
    /// changed at run time. game.gd's SETTING_RANGES end at each table's last index (GameState), so a clamped
    /// setting always indexes inside its table.
    public static class SaveTables
    {
        // ---------------------------------------------------------------- CharacterModel (scripts/character_model.gd)
        // CATCH-UP hero (PLAN 0.2): character_model.gd is being rewritten; when the pin moves past that merge,
        // regenerate Goldens/Save and bring these two tables along.

        /// The ids of CharacterModel.BUNDLE_INFO: the outfits in the wardrobe's order. A game that does not know an
        /// id (an older one, or this one hearing a newer one) shows ROOKIE: bundle_info() falls back to the first
        /// entry. (The rest of each entry, its name, rarity, text and aura, is the world lane's CharacterModel.)
        /// BLAZE RUNNER, VOID PHANTOM and GOLD STRIKE came after the pin: Goldens/Save/wardrobe_save.json
        /// (make_wardrobe_save.gd, at the commit whose wardrobe the port keeps) holds all nine; save_tables.json keeps
        /// the pin's six, the first six here. Without them a saved one read as ROOKIE at the next start.
        public static readonly ReadOnlyCollection<string> BUNDLE_INFO_IDS = Array.AsReadOnly(new[] {
            "default", "desert", "neon", "shadow", "royal", "wolf", "blaze", "phantom", "strike" });

        /// CharacterModel.bundle_info(id).id: `id` when an outfit has exactly that id (Godot's == on Strings:
        /// ordinal, case and spaces count), else the first outfit's, "default". GameState._sanitize_profile keeps a
        /// profile's "bundle" with it.
        public static string BundleInfoId(string id)
        {
            for (int i = 0; i < BUNDLE_INFO_IDS.Count; i++)
            {
                if (string.Equals(BUNDLE_INFO_IDS[i], id, StringComparison.Ordinal))
                    return BUNDLE_INFO_IDS[i];
            }
            return BUNDLE_INFO_IDS[0];
        }

        /// CharacterModel.OUTLINE_COLORS: the enemy outline's colours (setting outline_color, by value): RED
        /// (default), YELLOW, PURPLE, WHITE, CYAN.
        public static readonly ReadOnlyCollection<GColor> OUTLINE_COLORS = Array.AsReadOnly(new[] {
            Rgb(1.0, 0.13, 0.1), Rgb(1.0, 0.86, 0.1), Rgb(0.72, 0.3, 1.0), Rgb(1, 1, 1), Rgb(0.15, 0.92, 1.0) });

        // ---------------------------------------------------------------- LobbyProfile (scripts/lobby_profile.gd)

        /// LobbyProfile.AVATAR_NAMES: the drawn profile pictures' names (game.gd's AVATAR_ART), in Godot's order
        /// (a Dictionary that is only ever added to enumerates in insertion order, as Godot's does).
        public static readonly ReadOnlyDictionary<string, string> AVATAR_NAMES = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(StringComparer.Ordinal) {
                { "night_mask", "NIGHT MASK" }, { "howler", "HOWLER" }, { "frostbite", "FROSTBITE" },
                { "neon_fang", "NEON FANG" }, { "feral", "FERAL" }, { "claw_mark", "CLAW MARK" }, { "visor", "VISOR" },
                { "toxic", "TOXIC" },
            });

        // ---------------------------------------------------------------- Weapons (scripts/weapons.gd)
        // CATCH-UP guns (PLAN 0.2): weapons.gd is being rewritten; when the pin moves past that merge, regenerate
        // Goldens/Save and bring these along (the foundation lane's Weapons reads them from here).

        /// Weapons.PICKABLE: the guns a player can pick (the setting last_pick is one of them, else DEFAULT_PICK).
        public static readonly ReadOnlyCollection<string> PICKABLE = Array.AsReadOnly(new[] {
            "ar", "smg", "lever", "sg", "pistol", "sniper", "ak", "groza", "bizon", "m1917", "sks", "kar98k" });
        public const string DEFAULT_PICK = "ar";

        // ---------------------------------------------------------------- HUD (scripts/hud.gd)

        public const int LEFT_FIRE_OFF = 2;           // setting left_fire: 0 always, 1 while aiming, 2 off

        // ---------------------------------------------------------------- HudHits (scripts/hud_hits.gd)
        // game.gd's comments call these HUD.*: they are HudHits'. Every colour is a setting (an index into a list).

        /// HIT MARKER COLOR (setting hit_marker_color): a body hit's ticks. WHITE, RED, YELLOW, GREEN, CYAN.
        public static readonly ReadOnlyCollection<GColor> MARKER_COLORS = Array.AsReadOnly(new[] {
            Rgb(1, 1, 1), Rgb(1.0, 0.22, 0.18), Rgb(1.0, 0.86, 0.16), Rgb(0.4, 1.0, 0.42), Rgb(0.22, 0.92, 1.0) });
        /// HEADSHOT COLOR (setting headshot_color): a headshot's ticks and its damage numbers. YELLOW, ORANGE, RED,
        /// PINK, CYAN.
        public static readonly ReadOnlyCollection<GColor> HEAD_COLORS = Array.AsReadOnly(new[] {
            Rgb(1.0, 0.86, 0.12), Rgb(1.0, 0.55, 0.12), Rgb(1.0, 0.2, 0.16), Rgb(1.0, 0.42, 0.8), Rgb(0.22, 0.92, 1.0) });
        /// DAMAGE COLOR (setting damage_color): a body hit's damage number. YELLOW, WHITE, ORANGE, CYAN, GREEN. The
        /// first is HudDraw.DMG_BODY (scripts/hud_draw.gd).
        public static readonly ReadOnlyCollection<GColor> DAMAGE_COLORS = Array.AsReadOnly(new[] {
            Rgb(0.93, 0.86, 0.36), Rgb(1, 1, 1), Rgb(1.0, 0.62, 0.22), Rgb(0.36, 0.9, 1.0), Rgb(0.5, 1.0, 0.45) });
        /// DAMAGE NUMBERS STYLE (setting damage_style): FLOAT, every hit its own number rising from where it hit;
        /// STACK, one number by the target's head adding up a burst.
        public const int DMG_FLOAT = 0;
        public const int DMG_STACK = 1;

        // ---------------------------------------------------------------- Cloud (scripts/cloud.gd)

        /// Cloud.ROOM_RULES: a custom room's rules as builds up to 1.8.0 know them, with their defaults, in Godot's
        /// key order; Godot's int is a long here, as in a GDict. (Today's rules: RoomRules, scripts/room_rules.gd.)
        public static readonly ReadOnlyDictionary<string, object> ROOM_RULES = new ReadOnlyDictionary<string, object>(
            new Dictionary<string, object>(StringComparer.Ordinal) {
                { "rounds", 5L }, { "ammo", false }, { "walls", false }, { "frags", false },
            });

        /// Cloud.is_id_text: a player id as cloud.gd makes it (my_id: sha256_text's first 32 characters): exactly 32
        /// of 0-9 a-f. Ids out of other phones' messages go into topics (u/&lt;id&gt;, fr/&lt;to&gt;/&lt;from&gt;...):
        /// this is the check (Game.is_player_id); String.is_valid_hex_number takes a sign and capitals. Godot counts
        /// code points where C# counts UTF-16 units: the answer is the same, as every character it takes is one
        /// unit (null, which Godot cannot pass, is not an id).
        public static bool IsIdText(string s)
        {
            if (s == null || s.Length != 32)
                return false;
            for (int i = 0; i < 32; i++)
            {
                int c = s[i];
                if (!((c >= 48 && c <= 57) || (c >= 97 && c <= 102)))
                    return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- PerfGovernor (scripts/perf_governor.gd)

        public const int AUTO_MAX = 2;                // AUTO picks LOW..HIGH, never EXTREME

        /// Godot's Color(r, g, b): GDScript reads each literal as a 64-bit float and Color keeps it as a 32-bit one,
        /// so the same narrowing here gives the very same components; alpha 1.
        static GColor Rgb(double r, double g, double b) => new GColor((float)r, (float)g, (float)b, 1f);
    }
}
