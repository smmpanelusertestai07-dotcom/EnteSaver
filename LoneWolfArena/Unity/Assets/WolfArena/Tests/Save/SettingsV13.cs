// Settings lane: the Godot game's settings files are version 12 (Goldens/Save: its own writing, never changed here); this game's are
// version 13, which has rows of its own (Added). A test that holds what this game keeps or writes against Godot's golden takes them out
// first (AsV12), each one checked on the way: its default, or what the phone's file had chosen.
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Save.Tests
{
    static class SettingsV13
    {
        /// The settings version 13 added, with their defaults.
        public static readonly (string key, object value)[] Added = 
        {
            ("enemy_outline", true), ("team_names", true), ("auto_calls", true), ("kill_feed_full", true), ("scoreboard_hold", false), ("bay_landing", -1L), ("vibrate_enemy_shots", false),
        };

        /// This game's settings as version 12 holds them. `file`: the phone's file they were read from, which may name an added key
        /// (a 1.13 phone's ENEMY OUTLINE: its choice counts).
        public static GDict AsV12(GDict settings, string where, string file = null)
        {
            GDict v12 = settings.Duplicate();
            Assert.That(v12["settings_version"], Is.EqualTo(13L), where + ": this game's version");
            v12["settings_version"] = 12L;
            GDict had = file != null ? GodotJson.ParseString(file) as GDict : null;
            foreach ((string key, object value) in Added)
            {
                object want = had != null && had.Has(key) && had[key].GetType() == value.GetType() ? had[key] : value;
                Assert.That(v12.Get(key), Is.EqualTo(want), where + ": " + key);
                v12.Erase(key);
            }
            return v12;
        }

        /// The text of a settings file this game wrote as version 12 has it: every line but the added keys', byte for byte.
        public static byte[] AsV12(byte[] text, string where)
        {
            byte[] v12 = TextAsV12(text, out int taken);
            Assert.That(taken, Is.EqualTo(Added.Length), where + ": the rows of version 13 are written");
            return v12;
        }

        /// The same for a text that may be cut short or older (what an interrupted save left).
        public static byte[] TextAsV12(byte[] text) => TextAsV12(text, out int _);

        static byte[] TextAsV12(byte[] text, out int taken)
        {
            taken = 0;
            if (!new UTF8Encoding(false).GetString(text).Contains("\t\"settings_version\": 13,"))
                return text;                        // (an older file, as it was found)
            var kept = new List<string>();
            foreach (string line in new UTF8Encoding(false).GetString(text).Split('\n'))
            {
                bool added = false;
                foreach ((string key, object _) in Added)
                    added |= line.StartsWith("\t\"" + key + "\": ", System.StringComparison.Ordinal);
                if (added)
                    taken++;
                else
                    kept.Add(line == "\t\"settings_version\": 13," ? "\t\"settings_version\": 12," : line);
            }
            return new UTF8Encoding(false).GetBytes(string.Join("\n", kept));
        }
    }
}
