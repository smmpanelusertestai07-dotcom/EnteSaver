// The sp-release lane: THE UPDATE OVER THE GODOT GAME, a phone's files. Goldens/Update/phone/ is user:// as the Godot
// game 1.14.1 itself wrote it for a test player (Goldens/Update/make_godot_phone.gd: the settings and the profile
// each saved twice, so the first save is the .bak beside it; the profile signed on a test device; a new identity key
// that never went to any server), and phone.json is what the Godot game read back from those files with its own
// readers. The Unity release that updates the game in place opens the same files with its own readers (GameState
// LoadAll, Cloud's identity) and finds all of it: every setting, every profile value with its signature verified on
// the same device, the same player id (the account's coins, friends and progress on the server are found by that
// id), nothing quarantined, and not a byte of a file changed by reading it. The account's other files (the recovery
// code, a coin order not finished, the bonus shown): Tests/Server/GodotPhoneTests.cs. [Category("Golden")]: it reads
// Goldens/Update and writes nothing but MemoryFileStore, so the goldens APK runs it on a phone too.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests
{
    [Category("Golden")]
    public class GodotPhoneTests
    {
        /// make_godot_phone.gd's test device: its Guard signs with "lw-arena|" + this + "|dev".
        const string TestDevice = "test-device-0001";

        MemoryFileStore files;
        Dictionary<string, byte[]> written;
        GDict expected;
        /// net_identity.key.txt is never in the repository (Unity/.gitignore): without it the run makes one key, as a
        /// first run of the Godot game does, and expects its sha, id and public text (Cloud.UseKey's rule). Null while
        /// the file is there (Phone() forgets a key made before it came, in the same Editor domain).
        static CryptoKey madeKey;
        FakeClock clock;
        RecordingLog log;

        [SetUp]
        public void OpenThePhone()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            files = new MemoryFileStore();
            written = Phone();
            foreach (var file in written)
                files.Files[file.Key] = (byte[])file.Value.Clone();
            expected = Expected();
            clock = new FakeClock();
            log = new RecordingLog();
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
        }

        [Test]
        public void ThePhoneIsWhatTheGodotGameWrote()
        {
            var sums = (GDict)expected["files"];
            Assert.That(expected["game_version"], Is.EqualTo("1.14.1"));
            Assert.That(sums.Keys(), Is.EquivalentTo(new List<string>(written.Keys).ConvertAll(p => p.Substring("user://".Length))),
                "every file the game left in user://");
            foreach (var file in written)
                Assert.That(Sha256(file.Value), Is.EqualTo(sums[file.Key.Substring("user://".Length)]), file.Key);
        }

        [Test]
        public void EverySettingComesOverAsTheGodotGameReadsIt()
        {
            GameState game = LoadAll();
            var settings = (GDict)expected["settings"];
            Assert.That(settings.Count, Is.GreaterThan(40), "the whole settings file");
            foreach (var setting in settings)
                if (setting.Key != "settings_version")
                    Assert.That(Text(game.Settings.Get(setting.Key)), Is.EqualTo(Text(setting.Value)), "settings." + setting.Key);
            Assert.That(Text(settings.Get("settings_version")), Is.EqualTo("12"));
            Assert.That(Text(game.Settings.Get("settings_version")), Is.EqualTo("13"));
            foreach (var row in NewRows)
                Assert.That(game.Settings.Get(row.Key), Is.EqualTo(row.Value), row.Key + ", a row the Godot game did not have, stands on its default");
            Assert.That(game.SettingsReadOnly, Is.False, "read whole: the game may save it again");
            game.PersistSettings();
            string was = Encoding.UTF8.GetString(written["user://settings.json"]), now = Encoding.UTF8.GetString(files.Files["user://settings.json"]);
            Assert.That(Lines(now), Is.EqualTo(Lines(was.Replace("\"settings_version\": 12", "\"settings_version\": 13"))),
                "its next save writes the file as the Godot game wrote it, with today's number and the new rows");
        }

        // the settings' rows that came after the Godot game's version 12
        static readonly Dictionary<string, object> NewRows = new Dictionary<string, object>
        {
            { "enemy_outline", true }, { "team_names", true }, { "auto_calls", true }, { "kill_feed_full", true }, { "scoreboard_hold", false }, { "bay_landing", -1L }, { "vibrate_enemy_shots", false },
        };

        // the lines of a settings file but the new rows (the last line's missing comma does not count)
        static string[] Lines(string json) => Array.ConvertAll(
            Array.FindAll(json.Split('\n'), l => !NewRows.ContainsKey(l.Split(':')[0].Trim().Trim('"'))), l => l.TrimEnd(','));

        [Test]
        public void TheProfileComesOverWholeAndItsSignatureVerifiesOnTheSamePhone()
        {
            GameState game = LoadAll();
            Assert.That(expected["profile_verified"], Is.True, "the Godot game verified it");
            Assert.That(game.ProfileVerified, Is.True, "the Unity game verifies the Godot game's signature");
            var profile = (GDict)expected["profile"];
            foreach (var value in profile)
                Assert.That(Text(game.Profile.Get(value.Key)), Is.EqualTo(Text(value.Value)), "profile." + value.Key);
            Assert.That(game.Profile.Get("name"), Is.EqualTo("TESTER"));
            Assert.That(Text(game.Profile.Get("xp")), Is.EqualTo("1250"), "the level and XP");
            Assert.That(game.ProfileReadOnly, Is.False);
        }

        [Test]
        public void TheIdentityKeyIsTheSamePlayerSoTheAccountAndItsCoinsStay()
        {
            GameState game = LoadAll();
            var cloud = new Cloud(null, clock, files, game, null, log) { Restore = new FakeRestoreLink() };
            cloud.PrepareIdentity();
            var identity = (GDict)expected["identity"];
            Assert.That(cloud.HasIdentity(), Is.True, "the Godot game's key file loads: no new key, no restore look-up");
            Assert.That(cloud.MyId, Is.EqualTo(identity["my_id"]), "the same player id");
            Assert.That(cloud.PkPem, Is.EqualTo(identity["public_key"]), "the same public key");
        }

        [Test]
        public void OpeningThePhoneChangesNoFileAndQuarantinesNothing()
        {
            GameState game = LoadAll();
            new Cloud(null, clock, files, game, null, log) { Restore = new FakeRestoreLink() }.PrepareIdentity();
            Assert.That(CarryOver.Lines(), Is.Empty, "no file the Unity game could not read");
            Assert.That(files.Files.Keys, Is.EquivalentTo(written.Keys), "no file made or deleted");
            foreach (var file in written)
                Assert.That(files.Files[file.Key], Is.EqualTo(file.Value), file.Key + ": not a byte changed");
        }

        GameState LoadAll()
        {
            var game = new GameState(files, clock, new Guard(TestDevice, null, null, clock, log), log);
            game.LoadAll();
            return game;
        }

        /// A value as Godot's JSON writes it once whole floats are ints (guard.gd _canonical): ints and floats that
        /// hold the same number read the same, as Godot compares them.
        static string Text(object value) => GodotJson.Stringify(Canonical(value), "", true);

        static object Canonical(object value)
        {
            switch (value)
            {
                case double d when Math.Abs(d) < 1.0e15 && d == Math.Round(d):
                    return (long)d;
                case float f when Math.Abs(f) < 1.0e15 && f == Math.Round(f):
                    return (long)f;
                case int i:
                    return (long)i;
                case GDict dict:
                    var copy = new GDict();
                    foreach (var kv in dict)
                        copy[kv.Key] = Canonical(kv.Value);
                    return copy;
                case string _:
                    return value;
                case IList list:
                    var items = new List<object>();
                    foreach (object item in list)
                        items.Add(Canonical(item));
                    return items;
                default:
                    return value;
            }
        }

        /// Goldens/Update/phone/'s files as user:// holds them on the phone. net_identity.key.txt (made by
        /// make_godot_phone.gd on a machine whose runs need it; never in the repository: Unity/.gitignore) is the
        /// key file net_identity.key after its first line, TEST KEY FOR GOLDENS ONLY; without it the key file is
        /// madeKey's bytes.
        static Dictionary<string, byte[]> Phone()
        {
            var phone = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(Path.Combine(Dir(), "phone")))
            {
                string name = Path.GetFileName(path);
                if (name.EndsWith(".key.txt", StringComparison.Ordinal))
                    phone["user://" + name.Substring(0, name.Length - ".txt".Length)] = RelayGolden.AfterTestKeyLine(path);
                else
                    phone["user://" + name] = File.ReadAllBytes(path);
            }
            if (!phone.ContainsKey("user://net_identity.key"))
            {
                madeKey ??= GCrypto.GenerateRsa(2048);
                phone["user://net_identity.key"] = Encoding.UTF8.GetBytes(madeKey.SaveToString());   // (CryptoKey.save's bytes)
            }
            else
                madeKey = null;                 // (the file is there: phone.json's own sha, id and key are expected)
            return phone;
        }

        static GDict Expected()
        {
            string text = File.ReadAllText(Path.Combine(Dir(), "phone.json"), new UTF8Encoding(false, true));
            Assert.That(GodotJson.TryParse(text, out object data, out int line, out string message), Is.True,
                "phone.json line " + line + ": " + message);
            var d = (GDict)data;
            if (madeKey != null)
            {
                string pem = madeKey.SaveToString(true);
                ((GDict)d["files"])["net_identity.key"] = Sha256(Encoding.UTF8.GetBytes(madeKey.SaveToString()));
                d["identity"] = new GDict { ["my_id"] = GStr.Left(GStr.Sha256Text(pem), 32), ["public_key"] = pem };
            }
            return d;
        }

        static string Sha256(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                var hex = new StringBuilder();
                foreach (byte b in sha.ComputeHash(bytes))
                    hex.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }

        /// LoneWolfArena/Unity/Goldens/Update: under the first folder up from the working folder (the project folder
        /// in Unity) or from the test assembly's folder (its bin folder under dotnet) that has Goldens/.
        static string Dir()
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                if (string.IsNullOrEmpty(start))
                    continue;
                for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                {
                    string goldens = Path.Combine(d.FullName, "Goldens");
                    if (Directory.Exists(goldens))
                        return Path.Combine(goldens, "Update");
                }
            }
            throw new DirectoryNotFoundException("no Goldens folder above the working folder or the test assembly");
        }
    }
}
