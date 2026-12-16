// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudCardsGoldenTests.cs (NUnit; dotnet and Unity).
// STEP 2c, Cloud.Cards.cs held to Godot's own answers (make_social.gd, Godot 4.7.2 at the pin 19eeff1): cloud_social.txt's
// player cards (what each card version and a waiting friend request sign, the career summary and its text, a career off
// the wire, card_key, card_json with its signatures as placeholders) and signed.txt's cloud.check_card: 18 cards signed
// by Godot with that run's key (their signatures real), each listed or not as Cloud._check_card did at that time.
// [Category("Golden")]: plain .NET and files under Goldens/ only.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudCardsGoldenTests
    {
        const string FILE = "cloud_social.txt";
        const string SIGNED = "signed.txt";

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
        }

        static string S(GoldenCase c, int i) => (string)c.Args[i];

        static long L(GoldenCase c, int i) => (long)c.Args[i];

        static GDict D(GoldenCase c, int i) => (GDict)SocialGolden.ToGodot(c.Args[i]);

        [Test]
        public void SignedTexts()
        {
            Assert.That(SocialGolden.Check(FILE, "card_text", c => Cloud.CardText(S(c, 0), S(c, 1), S(c, 2), L(c, 3))), Is.EqualTo(3));
            Assert.That(SocialGolden.Check(FILE, "card2_text", c =>
                Cloud.Card2Text(S(c, 0), S(c, 1), S(c, 2), S(c, 3), S(c, 4), L(c, 5), S(c, 6), L(c, 7))), Is.EqualTo(3));
            Assert.That(SocialGolden.Check(FILE, "card3_text", c =>
                Cloud.Card3Text(S(c, 0), S(c, 1), S(c, 2), S(c, 3), S(c, 4), L(c, 5), S(c, 6), S(c, 7), L(c, 8))), Is.EqualTo(3));
            Assert.That(SocialGolden.Check(FILE, "waiting_text", c => Cloud.WaitingText(S(c, 0), S(c, 1), S(c, 2), L(c, 3))), Is.EqualTo(3));
        }

        [Test]
        public void CareerSummaryTextAndFromTheWire()
        {
            Assert.That(SocialGolden.Check(FILE, "career_summary", c => SocialGolden.FromGodot(Cloud.CareerSummary(D(c, 0)))), Is.EqualTo(9));
            Assert.That(SocialGolden.Check(FILE, "career_text", c => Cloud.CareerText(D(c, 0))), Is.EqualTo(3));
            Assert.That(SocialGolden.Check(FILE, "career_from", c => SocialGolden.FromGodot(Cloud.CareerFrom(SocialGolden.ToGodot(c.Args[0])))),
                Is.EqualTo(21));
        }

        [Test]
        public void CardKey()
        {
            Assert.That(SocialGolden.Check(FILE, "card_key", c => Cloud.CardKey(D(c, 0))), Is.EqualTo(3));
        }

        /// card_json signed with Godot's test key 1 (make_social.gd's run had a key of its own): each signature checks out
        /// over the text it should sign, which then stands in its place, as make_social.gd's _placeholders writes it.
        [Test]
        public void CardJson()
        {
            CryptoKey key = RelayGolden.Key(1);
            string pk = key.SaveToString(true);
            int n = SocialGolden.Check(FILE, "card_json", c =>
            {
                string text = Cloud.CardJson(D(c, 0), S(c, 1), S(c, 2), L(c, 3), key);
                var p = (GDict)GodotJson.ParseString(text);
                string id = GV.Str(p["id"]), who = GV.Str(p["name"]), bundle = GV.Str(p["bundle"]), avatar = GV.Str(p["avatar"]);
                string banner = GV.Str(p["banner"]), signature = GV.Str(p["signature"]);
                long level = GV.Int(p["level"]), ts = GV.Int(p["ts"]);
                var signs = new List<string[]>
                {
                    new[] { "sig", Cloud.CardText(id, who, bundle, ts) },
                    new[] { "sig2", Cloud.Card2Text(id, who, bundle, avatar, banner, level, signature, ts) },
                };
                if (p.Has("sig3"))
                {
                    signs.Add(new[] { "sig3", Cloud.Card3Text(id, who, bundle, avatar, banner, level, signature,
                        Cloud.CareerText((GDict)p["career"]), ts) });
                }
                foreach (string[] s in signs)
                {
                    string sig = GV.Str(p[s[0]]);
                    Assert.That(Cloud.VerifySigned(pk, s[1], sig), Is.True, c + ": " + s[0] + " signs " + s[1]);
                    string quoted = GodotJson.Stringify(sig);
                    Assert.That(text.IndexOf(quoted, StringComparison.Ordinal), Is.EqualTo(text.LastIndexOf(quoted, StringComparison.Ordinal)),
                        c + ": the signature of " + s[0] + " is in the text once");
                    text = text.Replace(quoted, GodotJson.Stringify("<signs: " + s[1] + ">"));
                }
                return text;
            });
            Assert.That(n, Is.EqualTo(8));
        }

        /// signed.txt's cloud.check_card: Godot's Cloud._check_card at the run's wall clock (args [name, payload, now]) on
        /// a Cloud with no key (my_id ""), a new install's game: the directory entry of the run's id, {} when the card was
        /// not listed. The cards carry Godot's own signatures: they check out over the texts the port builds.
        [Test]
        public void CheckCard()
        {
            GoldenCase keyCase = SocialGolden.Of(SIGNED, "key")[0];
            string id = (string)((GoldenObject)keyCase.Out)["id"];
            int n = SocialGolden.Check(SIGNED, "cloud.check_card", c =>
            {
                var clock = new FakeClock { UnixTime = L(c, 2) };
                var game = new GameState(new MemoryFileStore(), clock, null, new RecordingLog());
                var cl = new Cloud(new FakeNetFactory(), clock, new MemoryFileStore(), game, new FakeServerLink(), new RecordingLog());
                cl.CheckCard(GStr.Utf8(S(c, 1)));
                return SocialGolden.FromGodot(cl.Directory.Get(id) ?? new GDict());
            });
            Assert.That(n, Is.EqualTo(18));
        }
    }
}
