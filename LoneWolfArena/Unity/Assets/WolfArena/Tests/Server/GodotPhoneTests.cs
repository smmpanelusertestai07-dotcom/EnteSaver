// The sp-release lane: THE UPDATE OVER THE GODOT GAME, the account's files on a phone. Goldens/Update/phone/ is
// user:// as the Godot game 1.14.1 itself wrote it for a test player (Goldens/Update/make_godot_phone.gd), and
// phone.json what the Godot game read back from it: here the files server_api.gd keeps beside the identity key (the
// coins themselves are on the server, found by the key's player id: Tests/Net.Protocol/GodotPhoneTests.cs): the
// recovery code kept until the player taps I SAVED IT, a coin order not finished (the COINS page and the app's start
// still ask the server about it, so a payment made and left still counts), and the welcome bonus already shown (not
// shown twice). The Unity release that updates the game reads each of them for the same account, and changes none.
// [Category("Golden")]: it reads Goldens/Update and writes nothing but MemoryFiles (the goldens APK runs it too).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public class GodotPhoneTests
    {
        static readonly string[] AccountFiles = { "server_recovery.json", "server_last_order.json", "server_bonus.json" };

        [Test]
        public void TheAccountsFilesComeOverForTheSamePlayer()
        {
            GDict expected = Expected();
            var files = new MemoryFiles();
            var written = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string name in AccountFiles)
            {
                written["user://" + name] = File.ReadAllBytes(Path.Combine(Dir(), "phone", name));
                files.Files["user://" + name] = (byte[])written["user://" + name].Clone();
            }
            long now = Number(expected["orders_now_ms"]);
            var api = new ServerApi(null, new TestClock { UnixMs = now }, files, null, new TestLog());
            string id = (string)((GDict)expected["identity"])["my_id"];
            var bonus = (GDict)expected["bonus"];

            Assert.That(api.KeptRecovery(id), Is.EqualTo(expected["recovery_code"]), "the recovery code, for this account");
            Assert.That(api.KeptRecovery(new string('0', 32)), Is.EqualTo(""), "never for another account");
            Assert.That(Text(api.KeptOrders(now)), Is.EqualTo(Text(expected["orders"])), "the coin order not finished");
            Assert.That(api.BonusSeen(id, Number(bonus["at"])), Is.True, "the welcome bonus was shown: not again");
            Assert.That(files.Files.Keys, Is.EquivalentTo(written.Keys), "no file made or deleted");
            foreach (var file in written)
                Assert.That(files.Files[file.Key], Is.EqualTo(file.Value), file.Key + ": not a byte changed");
        }

        static long Number(object value) => Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);

        /// A value as Godot's JSON writes it once whole floats are ints (guard.gd _canonical).
        static string Text(object value) => GodotJson.Stringify(Canonical(value), "", true);

        static object Canonical(object value)
        {
            switch (value)
            {
                case double d when Math.Abs(d) < 1.0e15 && d == Math.Round(d):
                    return (long)d;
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

        static GDict Expected()
        {
            string text = File.ReadAllText(Path.Combine(Dir(), "phone.json"), new UTF8Encoding(false, true));
            Assert.That(GodotJson.TryParse(text, out object data, out int line, out string message), Is.True,
                "phone.json line " + line + ": " + message);
            return (GDict)data;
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
