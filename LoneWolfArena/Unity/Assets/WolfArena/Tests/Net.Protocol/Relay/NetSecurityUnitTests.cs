// tests/net_security_unit.gd at the pin 19eeff1, the relay lane's part: _key_texts' Cloud half (STEP 2b,
// Cloud.Identity): one key, one id. A player id is the hash of a public key's TEXT, and the engine's loader takes
// the same key in many spellings: key_text_ok takes only the one spelling the engine writes, and verify_signed
// only signatures under such a text, so the same key in any other spelling is nobody's identity. The crypto
// under it is Core.Crypto's NetSecurityUnitTests.KeyTexts; the rest of _key_texts (the lobby's list of those
// spellings, "(listed)", and the friend search by ID) comes with the social and ui lanes' ports of the same test.
// The test's phone is Godot's test key 1 (the GDScript makes a key for it: _phone). [Category("Golden")]: it
// reads the crypto goldens (the key, and _fake's text as Godot made it).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    [Category("Golden")]
    public class NetSecurityUnitTests
    {
        const string Head = "-----BEGIN PUBLIC KEY-----\n";
        const string Foot = "-----END PUBLIC KEY-----\n";

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        /// _phone(i): a Cloud with a test identity (_use_key), connected to nothing: here Godot's test key n.
        static Cloud Phone(int n)
        {
            var key = new CryptoKey();
            Assert.That(key.LoadFromString(RelayGolden.KeyText("key" + RelayGolden.Number(n) + "_private")), Is.EqualTo(CryptoKey.OK));
            var c = new Cloud(null, new FakeClock(), new MemoryFileStore(), null, null, new RecordingLog());
            c.UseKey(key);
            return c;
        }

        /// _fake(seed_text, below): an id with a text that reads as a key and is none: a key's fixed start and end
        /// around made-up bytes (what a made-up announce or search carries; it passes every cheap test, no
        /// signature check). [id, the text]; with `below`, the first whose id sorts before it.
        internal static string[] Fake(string seedText, string below = "")
        {
            for (int i = 0; ; i++)
            {
                var der = new List<byte>(RelayGolden.Hex("30820122300d06092a864886f70d01010105000382010f003082010a0282010100"));
                for (int k = 0; k < 8; k++)
                    der.AddRange(GStr.Sha256Buffer(seedText + "-" + i.ToString(CultureInfo.InvariantCulture) + "-" + k.ToString(CultureInfo.InvariantCulture)));
                der[33] = (byte)(der[33] | 0x80);
                der[288] = (byte)(der[288] | 1);
                der.AddRange(RelayGolden.Hex("0203010001"));
                string b64 = GStr.Base64(der.ToArray());
                var pk = new StringBuilder(Head);
                for (int at = 0; at < b64.Length; at += 64)
                    pk.Append(b64, at, Math.Min(64, b64.Length - at)).Append('\n');
                pk.Append(Foot);
                string text = pk.ToString();
                string id = GStr.Left(GStr.Sha256Text(text), 32);
                if (below == "" || string.CompareOrdinal(id, below) < 0)
                    return new[] { id, text };
            }
        }

        [Test]
        public void KeyTexts()
        {
            Cloud real = Phone(1);
            string pk = real.PkPem;
            Assert.That(pk, Does.StartWith(Head).And.EndWith(Foot));
            string body = pk.Substring(Head.Length, pk.Length - Head.Length - Foot.Length);
            string oneLine = body.Replace("\n", "");
            var shortLines = new StringBuilder();
            for (int i = 0; i < oneLine.Length; i += 32)
                shortLines.Append(oneLine, i, Math.Min(32, oneLine.Length - i)).Append('\n');
            var spellings = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["text before the header"] = "note 1\n" + pk,
                ["text after the footer"] = pk + "note 1\n",
                ["blank lines at the end"] = pk + "\n\n",
                ["no last newline"] = pk.Substring(0, pk.Length - 1),
                ["CRLF line ends"] = pk.Replace("\n", "\r\n"),
                ["one long line"] = Head + oneLine + "\n" + Foot,
                ["lines of 32"] = Head + shortLines + Foot,
                ["spaces at line ends"] = pk.Replace("\n", " \n"),
                ["another exponent's end"] = pk.Replace("IDAQAB\n", "IDAQAD\n"),
            };
            const string text = "anything";
            string sig = real.Sign(text);
            Assert.That(Cloud.KeyTextOk(pk) && Cloud.VerifySigned(pk, text, sig), Is.True, "a key's text as the game writes it is taken");
            var taken = new List<string>();
            foreach (KeyValuePair<string, string> spelling in spellings)
            {
                Assert.That(spelling.Value, Is.Not.EqualTo(pk), spelling.Key);
                if (Cloud.KeyTextOk(spelling.Value) || Cloud.VerifySigned(spelling.Value, text, sig))
                    taken.Add(spelling.Key);
            }
            Assert.That(taken, Is.Empty, "the same key in any other spelling is nobody's identity (" + string.Join(", ", taken) + ")");
            Assert.That(!Cloud.KeyTextOk(new string('x', 451)) && !Cloud.KeyTextOk("") && !Cloud.KeyTextOk(GStr.ToLower(pk)), Is.True,
                "nor is a text that only has a key's length");
            string madeUp = Fake("nobody")[1];
            Assert.That(Cloud.KeyTextOk(madeUp) && !Cloud.VerifySigned(madeUp, text, sig), Is.True,
                "a made-up text in a key's form passes the cheap test and no signature check");

            // (_fake's text is the one Godot made: make_crypto.gd's "text" case of it)
            GoldenLine godot = RelayGolden.CryptoCases("text").Find(c => (c.Get("name") ?? "").StartsWith("a made-up text", StringComparison.Ordinal));
            Assert.That(godot, Is.Not.Null);
            Assert.That(madeUp, Is.EqualTo(RelayGolden.TextOf(godot, "text_hex")), "_fake(\"nobody\") as Godot makes it");
            string[] lower = Fake("nobody", "8");
            Assert.That(string.CompareOrdinal(lower[0], "8"), Is.LessThan(0), "below: an id that sorts before it");
            Assert.That(lower[0], Is.EqualTo(GStr.Left(GStr.Sha256Text(lower[1]), 32)));
        }
    }
}
