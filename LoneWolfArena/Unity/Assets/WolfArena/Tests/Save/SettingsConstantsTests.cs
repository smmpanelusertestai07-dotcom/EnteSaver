// Data lane: every constant of autoload/game.gd at the pin 19eeff1 against Goldens/Save/game_constants.json (made by
// make_save.gd with Godot 4.7.2: each value with its Godot types, in the file's order). GameState holds each under its
// Godot name, unchangeable (a const, or a static readonly read-only collection), with Godot's types (ints as long)
// and, for dictionaries, Godot's key order (the profile's too: DEFAULT_PROFILE's dictionaries and lists, read-only all
// the way down). The settings constants settings v12 changed (game.gd 1.14) are checked against
// Goldens/Save/settings_v12/constants.json (make_settings_v12.gd, the game at 1.14.1) instead. [sp-release]
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public class SettingsConstantsTests
    {
        /// game.gd's settings constants as settings v12 (1.14) has them, past the pin: Goldens/Save/settings_v12/
        /// constants.json (make_settings_v12.gd) holds them, the list v12 added (REMOVED_V12) and two it kept, each
        /// checked there with the same types (TheSettingsConstantsAreGameGdsAtVersion12). [sp-release]
        static readonly string[] SettingsV12 = { "SETTINGS_VERSION", "DEFAULT_SETTINGS", "BOOL_SETTINGS_R8", "SETTING_RANGES" };

        static GoldenObject V12Constants =>
            (GoldenObject)((GoldenObject)GoldenJson.Load("Save", "settings_v12/constants.json"))["constants"];

        /// The constants GameState keeps as a later commit of game.gd has them, not the pin (the port caught up with
        /// them: Goldens/Save/wardrobe_save.json, make_wardrobe_save.gd): name -> that file's key. Each is checked
        /// there, with the same types.
        static readonly Dictionary<string, string> PastThePin = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "LOBBY_POSES", "Game.LOBBY_POSES" },          // RANDOM (1.14): sp-fixnow, the wardrobe save
        };

        /// The constants whose value is this game's own, on purpose (Tools/ported_from/gap_social.txt): name -> the value. The
        /// golden keeps Godot's, which this one differs from.
        static readonly Dictionary<string, object> OwnValues = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            { "MAX_BLOCKED", 200 },                         // 50 in game.gd
        };

        [Test]
        public void EveryConstantOfGameGdIsAGameStateMemberWithGodotsValueAndTypes()
        {
            var golden = (GoldenObject)GoldenJson.Load("Save", "game_constants.json");
            Assert.That(golden["pin"], Is.EqualTo("19eeff1"));
            var v12 = V12Constants;
            var later = (GoldenObject)GoldenJson.Load("Save", "wardrobe_save.json");
            var constants = (GoldenObject)golden["constants"];
            Assert.That(constants.Keys.Count, Is.EqualTo(48));
            var ported = new List<string>();
            foreach (string name in constants.Keys)
            {
                FieldInfo f = typeof(GameState).GetField(name, BindingFlags.Public | BindingFlags.Static);
                Assert.That(f, Is.Not.Null, "GameState." + name);
                Assert.That(f.IsLiteral || f.IsInitOnly, Is.True, name + " cannot be changed (const or static readonly)");
                if (OwnValues.TryGetValue(name, out object own))
                {
                    Assert.That(f.GetValue(null), Is.EqualTo(own), name + ": this game's own");
                    Assert.That(((GoldenObject)constants[name])["value"], Is.Not.EqualTo(own), name + ": not Godot's any more");
                    ported.Add(name);
                    continue;
                }
                var entry = (GoldenObject)(Array.IndexOf(SettingsV12, name) >= 0 ? v12[name]
                    : PastThePin.TryGetValue(name, out string key) ? later[key] : constants[name]);
                AssertSame(AsV12(name, f.GetValue(null)), entry["value"], entry["types"], name, true);
                ported.Add(name);
            }
            Assert.That(ported.Count, Is.EqualTo(48), string.Join(", ", ported));
        }

        [Test]
        public void TheSettingsConstantsAreGameGdsAtVersion12()
        {
            var golden = (GoldenObject)GoldenJson.Load("Save", "settings_v12/constants.json");
            Assert.That(golden["game_version"], Is.EqualTo("1.14.1"));
            var constants = (GoldenObject)golden["constants"];
            Assert.That(constants.Keys, Is.EqualTo(new[] { "SETTINGS_VERSION", "DEFAULT_SETTINGS", "BOOL_SETTINGS_R8", "REMOVED_V12",
                "SETTING_RANGES", "FIXED_SETTINGS", "BOOL_SETTINGS" }));
            foreach (string name in constants.Keys)
            {
                FieldInfo f = typeof(GameState).GetField(name, BindingFlags.Public | BindingFlags.Static);
                Assert.That(f, Is.Not.Null, "GameState." + name);
                Assert.That(f.IsLiteral || f.IsInitOnly, Is.True, name + " cannot be changed (const or static readonly)");
                var entry = (GoldenObject)constants[name];
                AssertSame(AsV12(name, f.GetValue(null)), entry["value"], entry["types"], name, true);
            }
            Assert.That(GameState.SETTINGS_VERSION, Is.EqualTo(13));
            foreach (string k in GameState.REMOVED_V12)
            {
                Assert.That(GameState.DEFAULT_SETTINGS.ContainsKey(k) || GameState.SETTING_RANGES.ContainsKey(k)
                    || GameState.BOOL_SETTINGS_R8.Contains(k) || GameState.BOOL_SETTINGS.Contains(k), Is.False, k + " is no setting");
            }
        }

        // a constant without what version 13 added (SettingsV13.Added), which is checked here: Godot's game is at version 12
        static object AsV12(string name, object value)
        {
            var added = new List<string>();
            foreach ((string key, object _) in SettingsV13.Added)
                added.Add(key);
            switch (name)
            {
                case "SETTINGS_VERSION":
                    return (int)value - 1;
                case "DEFAULT_SETTINGS":
                    var d = new Dictionary<string, object>();
                    foreach (KeyValuePair<string, object> e in GameState.DEFAULT_SETTINGS)
                        if (!added.Contains(e.Key))
                            d[e.Key] = e.Key == "settings_version" ? 12L : e.Value;
                    Assert.That(GameState.DEFAULT_SETTINGS.Count, Is.EqualTo(d.Count + added.Count), "each added key has its default");
                    return new System.Collections.ObjectModel.ReadOnlyDictionary<string, object>(d);
                case "BOOL_SETTINGS_R8":
                    var on = new List<string>();
                    foreach (string k in GameState.BOOL_SETTINGS_R8)
                        if (!added.Contains(k))
                            on.Add(k);
                    return on.AsReadOnly();
                case "VIBRATE_KEYS":                // (this game's own row: an enemy's shot)
                    var buzz = new Dictionary<string, string>(GameState.VIBRATE_KEYS);
                    Assert.That(buzz["enemy_shots"], Is.EqualTo("vibrate_enemy_shots"));
                    buzz.Remove("enemy_shots");
                    return new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(buzz);
                case "LOBBY_POSES":                 // (STAND TALL by its own name, the last: the game's own pose is AT EASE here)
                    var poses = new List<string>(GameState.LOBBY_POSES);
                    Assert.That(poses[poses.Count - 1], Is.EqualTo("lobby_stance"));
                    poses.RemoveAt(poses.Count - 1);
                    return poses.AsReadOnly();
                case "REMOVED_V12":                 // (the ENEMY OUTLINE's switch came back: Godot's list names it second)
                    var gone = new List<string>(GameState.REMOVED_V12);
                    gone.Insert(1, "enemy_outline");
                    return gone.AsReadOnly();
            }
            return value;
        }

        [Test]
        public void TheDefaultsLieInsideTheirRangesAndTheRangesInsideTheirTables()
        {
            foreach (KeyValuePair<string, System.Collections.ObjectModel.ReadOnlyCollection<long>> e in GameState.SETTING_RANGES)
            {
                Assert.That(GameState.DEFAULT_SETTINGS[e.Key], Is.TypeOf<long>(), e.Key);
                long v = (long)GameState.DEFAULT_SETTINGS[e.Key];
                Assert.That(v, Is.InRange(e.Value[0], e.Value[1]), e.Key);
            }
            foreach (string k in GameState.BOOL_SETTINGS)
                Assert.That(GameState.DEFAULT_SETTINGS[k], Is.TypeOf<bool>(), k);
            foreach (string k in GameState.BOOL_SETTINGS_R8)
                Assert.That(GameState.DEFAULT_SETTINGS[k], Is.TypeOf<bool>(), k);
            foreach (string k in GameState.VIBRATE_KEYS.Values)
                Assert.That(GameState.DEFAULT_SETTINGS[k], Is.TypeOf<bool>(), k);
            Assert.That(GameState.FPS_OPTIONS, Does.Contain((long)GameState.DEFAULT_SETTINGS["fps"]));
            Assert.That(SaveTables.PICKABLE, Does.Contain(GameState.DEFAULT_SETTINGS["last_pick"]));
            Assert.That(GameState.MODE_NAMES.ContainsKey((string)GameState.DEFAULT_SETTINGS["mode"]), Is.True);
            Assert.That(GameState.DEFAULT_SETTINGS["settings_version"], Is.EqualTo((long)GameState.SETTINGS_VERSION));
            // A clamped setting always indexes inside its table (PLAN 2.5e). (v12 dropped the hit look's colour and style
            // settings and their ranges: REMOVED_V12.) [sp-release]
            Assert.That(GameState.SETTING_RANGES["left_fire"][1], Is.EqualTo(SaveTables.LEFT_FIRE_OFF));
            Assert.That(GameState.SETTING_RANGES["graphics"][1], Is.EqualTo(GameState.GRAPHICS_NAMES.Count - 1));
            Assert.That(GameState.SETTING_RANGES["difficulty"][1], Is.EqualTo(GameState.DIFFICULTY_NAMES.Count - 1));
        }

        /// mine (a GameState constant) is the golden's value with the golden's Godot types: ints as long (a top-level
        /// const may be an int: the contract's), floats as the same double, lists and dictionaries read-only with the
        /// same items and keys in the same order (an int key spelled "(int)1" in the types, "1" in the value).
        static void AssertSame(object mine, object value, object types, string where, bool topLevel)
        {
            if (types is GoldenObject keys)
            {
                Assert.That(mine, Is.InstanceOf<IDictionary>(), where);
                var d = (IDictionary)mine;
                Assert.That(d.IsReadOnly, Is.True, where + " is read-only");
                var values = (GoldenObject)value;
                var mineKeys = new List<string>();
                var entries = new List<DictionaryEntry>();
                foreach (DictionaryEntry e in d)
                {
                    entries.Add(e);
                    mineKeys.Add(e.Key is long l ? "(int)" + l.ToString(CultureInfo.InvariantCulture) : (string)e.Key);
                }
                Assert.That(mineKeys, Is.EqualTo(keys.Keys), where + ": the keys in Godot's order");
                for (int i = 0; i < entries.Count; i++)
                {
                    object k = entries[i].Key;
                    string valueKey = k is long l ? l.ToString(CultureInfo.InvariantCulture) : (string)k;
                    AssertSame(entries[i].Value, values[valueKey], keys[mineKeys[i]], where + "." + valueKey, false);
                }
                return;
            }
            if (types is List<object> items)
            {
                Assert.That(mine, Is.InstanceOf<IList>(), where);
                var list = (IList)mine;
                Assert.That(list.IsReadOnly, Is.True, where + " is read-only");
                Assert.That(list.Count, Is.EqualTo(items.Count), where + ": the size");
                for (int i = 0; i < items.Count; i++)
                    AssertSame(list[i], ((List<object>)value)[i], items[i], where + "[" + i.ToString(CultureInfo.InvariantCulture) + "]", false);
                return;
            }
            switch ((string)types)
            {
                case "int":
                    if (topLevel && mine is int small)
                        mine = (long)small;
                    Assert.That(mine, Is.TypeOf<long>().And.EqualTo((long)value), where);
                    break;
                case "float":
                    Assert.That(mine, Is.TypeOf<double>(), where);
                    Assert.That(GuardTests.Bits((double)mine), Is.EqualTo(GuardTests.Bits(GuardTests.Num(value))), where);
                    break;
                case "String":
                    Assert.That(mine, Is.TypeOf<string>().And.EqualTo(value), where);
                    break;
                case "bool":
                    Assert.That(mine, Is.TypeOf<bool>().And.EqualTo(value), where);
                    break;
                default:
                    Assert.Fail(where + ": a golden type this test does not know: " + types);
                    break;
            }
        }
    }
}
