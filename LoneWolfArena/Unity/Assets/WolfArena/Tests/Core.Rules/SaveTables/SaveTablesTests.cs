// Data lane: WolfArena.Core.Rules.SaveTables against Goldens/Save/save_tables.json, which Goldens/Save/make_save.gd
// wrote with the Godot game's own classes at the pin 19eeff1 (Godot 4.7.2): every table, value for value, in
// Godot's order, with Godot's types (colours as their exact 32-bit floats).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public class SaveTablesTests
    {
        static GoldenObject golden, settingRanges;

        static GoldenObject Golden => golden ??= (GoldenObject)GoldenJson.Load("Save", "save_tables.json");

        /// game.gd's SETTING_RANGES as Godot has them (Goldens/Save/game_constants.json): setting -> [low, high].
        static GoldenObject SettingRanges => settingRanges ??= (GoldenObject)((GoldenObject)((GoldenObject)
            ((GoldenObject)GoldenJson.Load("Save", "game_constants.json"))["constants"])["SETTING_RANGES"])["value"];

        [Test]
        public void EveryTableOfTheGoldenIsCheckedHere()
        {
            // A table make_save.gd adds (a new pin: PLAN 0.1) fails here until SaveTables and this test have it.
            Assert.That(Golden.Keys, Is.EqualTo(new[] {
                "about", "pin", "CharacterModel.BUNDLE_INFO.id", "CharacterModel.bundle_info(id).id",
                "CharacterModel.OUTLINE_COLORS", "LobbyProfile.AVATAR_NAMES", "Weapons.PICKABLE", "Weapons.DEFAULT_PICK",
                "HUD.LEFT_FIRE_OFF", "HudHits.MARKER_COLORS", "HudHits.HEAD_COLORS", "HudHits.DAMAGE_COLORS",
                "HudHits.DMG_FLOAT", "HudHits.DMG_STACK", "Cloud.ROOM_RULES", "Cloud.is_id_text", "PerfGovernor.AUTO_MAX",
            }));
            Assert.That(Golden["pin"], Is.TypeOf<string>().And.Not.Empty);
        }

        [Test]
        public void BundleInfoIdsAreCharacterModelsInTheWardrobesOrder()
        {
            // The pin's six first, in its order; then the three the Godot game added after the pin (BLAZE RUNNER, VOID
            // PHANTOM, GOLD STRIKE), as Goldens/Save/wardrobe_save.json has all nine (make_wardrobe_save.gd, at the later
            // commit whose wardrobe the port keeps; Save.Tests' WardrobeSaveTests checks the rest of it); then this game's own.
            var pin = (List<object>)Golden["CharacterModel.BUNDLE_INFO.id"];
            Assert.That(new List<string>(SaveTables.BUNDLE_INFO_IDS).GetRange(0, pin.Count), Is.EqualTo(pin), "the pin's");
            var later = (GoldenObject)GoldenJson.Load("Save", "wardrobe_save.json");
            var nine = (List<object>)later["CharacterModel.BUNDLE_INFO.id"];
            Assert.That(nine.Count, Is.EqualTo(9));
            var ids = new List<string>(SaveTables.BUNDLE_INFO_IDS);
            Assert.That(ids.GetRange(0, 9), Is.EqualTo(nine), "at " + later["pin"]);
            Assert.That(ids.GetRange(9, ids.Count - 9), Is.EqualTo(new[] { "w_jugnu", "w_koel", "m_garaj", "m_cheel" }), "then this game's own");
        }

        [Test]
        public void BundleInfoIdKeepsAKnownIdExactlyAndElseIsTheFirstOutfit()
        {
            // CharacterModel.bundle_info(id).id on the known ids, "", other capitals, spaces, an avatar's id.
            var cases = (List<object>)Golden["CharacterModel.bundle_info(id).id"];
            Assert.That(cases.Count, Is.EqualTo(14));
            foreach (List<object> c in cases)
                Assert.That(SaveTables.BundleInfoId((string)c[0]), Is.EqualTo((string)c[1]), "bundle_info(\"" + c[0] + "\").id");
            Assert.That(SaveTables.BundleInfoId(null), Is.EqualTo("default"));
        }

        [Test]
        public void OutlineColorsAreCharacterModelsExactly()
        {
            AssertColors(SaveTables.OUTLINE_COLORS, "CharacterModel.OUTLINE_COLORS");
        }

        [Test]
        public void HitColorsAreHudHitsExactly()
        {
            AssertColors(SaveTables.MARKER_COLORS, "HudHits.MARKER_COLORS");
            AssertColors(SaveTables.HEAD_COLORS, "HudHits.HEAD_COLORS");
            AssertColors(SaveTables.DAMAGE_COLORS, "HudHits.DAMAGE_COLORS");
        }

        [Test]
        public void AvatarNamesAreLobbyProfilesInItsOrder()
        {
            var want = (GoldenObject)Golden["LobbyProfile.AVATAR_NAMES"];
            Assert.That(new List<string>(SaveTables.AVATAR_NAMES.Keys), Is.EqualTo(want.Keys));
            foreach (string id in want.Keys)
                Assert.That(SaveTables.AVATAR_NAMES[id], Is.EqualTo((string)want[id]), "AVATAR_NAMES[\"" + id + "\"]");
        }

        [Test]
        public void PickableGunsAndTheDefaultPickAreWeapons()
        {
            Assert.That(SaveTables.PICKABLE, Is.EqualTo(Golden["Weapons.PICKABLE"]));
            Assert.That(SaveTables.DEFAULT_PICK, Is.EqualTo(Golden["Weapons.DEFAULT_PICK"]));
            Assert.That(SaveTables.PICKABLE, Does.Contain(SaveTables.DEFAULT_PICK));
        }

        [Test]
        public void SettingIndexesAreTheHudsHudHitsAndPerfGovernors()
        {
            AssertIndex(SaveTables.LEFT_FIRE_OFF, "HUD.LEFT_FIRE_OFF");
            AssertIndex(SaveTables.DMG_FLOAT, "HudHits.DMG_FLOAT");
            AssertIndex(SaveTables.DMG_STACK, "HudHits.DMG_STACK");
            AssertIndex(SaveTables.AUTO_MAX, "PerfGovernor.AUTO_MAX");
        }

        static void AssertIndex(int mine, string key)
        {
            // A whole number in Godot: the golden spells it as an integer, so it reads back as a long.
            Assert.That(Golden[key], Is.TypeOf<long>(), key + " is a Godot int");
            Assert.That(mine, Is.EqualTo((long)Golden[key]), key);
        }

        [Test]
        public void SettingRangesEndAtEachTablesLastIndex()
        {
            // game.gd _sanitize_settings clamps these settings into SETTING_RANGES, and the outline, the HUD and the
            // graphics levels index these tables with them: a table shorter than its range would let a valid
            // setting index past its end, a longer one hold a colour no setting can pick (PLAN 2.5e).
            AssertRange("outline_color", 0, SaveTables.OUTLINE_COLORS.Count - 1);
            AssertRange("hit_marker_color", 0, SaveTables.MARKER_COLORS.Count - 1);
            AssertRange("headshot_color", 0, SaveTables.HEAD_COLORS.Count - 1);
            AssertRange("damage_color", 0, SaveTables.DAMAGE_COLORS.Count - 1);
            AssertRange("damage_style", SaveTables.DMG_FLOAT, SaveTables.DMG_STACK);
            AssertRange("left_fire", 0, SaveTables.LEFT_FIRE_OFF);
            // finish_auto_graphics: clampi(picked, 0, PerfGovernor.AUTO_MAX) must be a level the setting can hold.
            var graphics = (List<object>)SettingRanges["graphics"];
            Assert.That((long)SaveTables.AUTO_MAX, Is.InRange((long)graphics[0], (long)graphics[1]),
                "AUTO_MAX inside SETTING_RANGES.graphics");
        }

        /// [low, high] (the first index and the table's last) is SETTING_RANGES[setting] as Godot has it.
        static void AssertRange(string setting, long low, long high)
        {
            Assert.That(new object[] { low, high }, Is.EqualTo(SettingRanges[setting]), "SETTING_RANGES." + setting);
        }

        [Test]
        public void RoomRulesAreCloudsInItsOrderWithGodotsTypes()
        {
            var table = (GoldenObject)Golden["Cloud.ROOM_RULES"];
            var value = (GoldenObject)table["value"];
            var types = (GoldenObject)table["types"];
            Assert.That(new List<string>(SaveTables.ROOM_RULES.Keys), Is.EqualTo(value.Keys));
            foreach (string k in value.Keys)
            {
                object mine = SaveTables.ROOM_RULES[k];
                switch ((string)types[k])
                {
                    case "int":     // a GDict holds Godot's int as long
                        Assert.That(mine, Is.TypeOf<long>().And.EqualTo(value[k]), "ROOM_RULES[\"" + k + "\"]");
                        break;
                    case "bool":
                        Assert.That(mine, Is.TypeOf<bool>().And.EqualTo(value[k]), "ROOM_RULES[\"" + k + "\"]");
                        break;
                    default:
                        Assert.Fail("ROOM_RULES[\"" + k + "\"]: a Godot type this test does not know: " + types[k]);
                        break;
                }
            }
        }

        [Test]
        public void IsIdTextTakesExactly32LowercaseHexCharacters()
        {
            // Cloud.is_id_text on 30 texts: ids, capitals, 31 and 33 characters, "", a sign, "0x", a space, a line
            // feed, the relay's wildcards, fullwidth and Arabic-Indic digits, an accent, an emoji (32 code points
            // in Godot, 33 UTF-16 units in C#: refused either way).
            var cases = (List<object>)Golden["Cloud.is_id_text"];
            Assert.That(cases.Count, Is.EqualTo(30));
            for (int i = 0; i < cases.Count; i++)
            {
                var c = (List<object>)cases[i];
                Assert.That(SaveTables.IsIdText((string)c[0]), Is.EqualTo((bool)c[1]),
                    "is_id_text case " + i.ToString(CultureInfo.InvariantCulture) + ": \"" + c[0] + "\"");
            }
            Assert.That(SaveTables.IsIdText(null), Is.False);
        }

        [Test]
        public void TheTablesCannotBeChanged()
        {
            // Like a GDScript const: no other port can change what the sanitizers check against.
            Assert.Throws<NotSupportedException>(() => ((IList<string>)SaveTables.BUNDLE_INFO_IDS)[0] = "x");
            Assert.Throws<NotSupportedException>(() => ((IList<string>)SaveTables.PICKABLE).Add("x"));
            Assert.Throws<NotSupportedException>(() => ((IList<GColor>)SaveTables.MARKER_COLORS).Clear());
            Assert.Throws<NotSupportedException>(() => ((IDictionary<string, string>)SaveTables.AVATAR_NAMES)["x"] = "X");
            Assert.Throws<NotSupportedException>(() => ((IDictionary<string, object>)SaveTables.ROOM_RULES).Remove("rounds"));
            Assert.That(SaveTables.OUTLINE_COLORS, Is.InstanceOf<ReadOnlyCollection<GColor>>());
        }

        /// The table's colours are the golden's [r, g, b, a]: Godot's Color components are 32-bit floats, written
        /// as the doubles they widen to, so each must be the very same float.
        static void AssertColors(IReadOnlyList<GColor> table, string key)
        {
            var want = (List<object>)Golden[key];
            Assert.That(table.Count, Is.EqualTo(want.Count), key + ": the number of colours");
            for (int i = 0; i < want.Count; i++)
            {
                var rgba = (List<object>)want[i];
                Assert.That(rgba.Count, Is.EqualTo(4), key + ": r, g, b, a");
                GColor c = table[i];
                float[] got = { c.r, c.g, c.b, c.a };
                for (int k = 0; k < 4; k++)
                {
                    Assert.That(rgba[k], Is.TypeOf<double>(), key + ": Godot writes a colour's component as a float");
                    Assert.That(got[k], Is.EqualTo((float)(double)rgba[k]),
                        key + "[" + i.ToString(CultureInfo.InvariantCulture) + "]." + "rgba"[k]);
                }
            }
        }
    }
}
