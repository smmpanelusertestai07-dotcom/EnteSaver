// The account key in the phone's key store (Scripts/Net.Protocol/Identity: IIdentityKey, KeystoreIdentityKey,
// IdentityKeys), against the golden vectors (Goldens/Crypto, make_crypto.gd; Goldens/Relay/relay_login.txt): a key the
// store keeps gives the player id, the signatures and the relay password Godot's key file gives for the same key, and
// opens what Godot sealed for it; its note brings the same account back, and every other note does not; the
// match-resume keys come from the account's own random secret; DELETE MY DATA deletes the store's keys; THE SWITCH is
// off. The key store is FakeKeystore (Android Keystore's answers with the golden TEST KEYS). [Category("Golden")]: it
// reads the goldens.
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;

namespace WolfArena.Net.Protocol.Tests.Identity
{
    [Category("Golden")]
    public class IdentityKeyTests
    {
        /// <summary>The DER that starts every SHA-256 DigestInfo (then the 32 bytes of the digest).</summary>
        const string Sha256InfoHead = "3031300d060960864801650304020105000420";

        MemoryFileStore files;
        FakeKeystore store;

        [SetUp]
        public void Fresh()
        {
            files = new MemoryFileStore();
            store = new FakeKeystore();
            Services.Reset();
            IdentityKeys.KeystoreAsked = false;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            IdentityKeys.KeystoreAsked = false;
        }

        static string Public(int n) => RelayGolden.KeyText("key" + RelayGolden.Number(n) + "_public");

        static string Id(int n) => RelayGolden.KeyCase(n).Get("id");

        static string NotePath => IdentityKeys.NotePath(Cloud.KeyPath());

        /// <summary>A key the store made with golden key n's numbers (IdentityKeys.Make).</summary>
        KeystoreIdentityKey Made(int n)
        {
            store.Next.Enqueue(n);
            KeystoreIdentityKey key = IdentityKeys.Make(store);
            Assert.That(key, Is.Not.Null, "key " + RelayGolden.Number(n) + " made in the store");
            return key;
        }

        // ---------------------------------------------------------------- the switch

        [Test]
        public void TheSwitchIsOffSoNoNewKeyGoesToTheKeyStore()
        {
            bool on = IdentityKeys.KEYSTORE_FOR_NEW_ACCOUNTS;
            Assert.That(on, Is.False, "off until the key store has passed its tests on real phones");
            Assert.That(IdentityKeys.KeystoreOn(), Is.False);
            Assert.That(IdentityKeys.StoreForNewKey(), Is.Null, "no store registered");
            Services.Register<IIdentityKeystore>(store);
            Assert.That(IdentityKeys.Store(), Is.SameAs(store));
            Assert.That(IdentityKeys.StoreForNewKey(), Is.Null, "a store, and the switch off: a key file");
            IdentityKeys.KeystoreAsked = true;            // (a test build launched to try it)
            Assert.That(IdentityKeys.KeystoreOn(), Is.True);
            Assert.That(IdentityKeys.StoreForNewKey(), Is.SameAs(store));
            store.Available = false;
            Assert.That(IdentityKeys.StoreForNewKey(), Is.Null, "a phone without a key store: a key file");
            Assert.That(store.Calls, Is.Empty, "the store is never asked for a key here");
        }

        // ---------------------------------------------------------------- a key in the store signs and decrypts as the key file

        [Test]
        public void AKeyInTheStoreGivesGodotsPlayerIdSignaturesAndRelayPassword()
        {
            foreach (int n in new[] { 1, 2, 3 })
            {
                string say = "key " + RelayGolden.Number(n);
                KeystoreIdentityKey key = Made(n);
                Assert.That(key.Kind, Is.EqualTo(KeystoreIdentityKey.KIND), say);
                Assert.That(key.Alias, Does.StartWith(IdentityKeys.ALIAS_PREFIX), say);
                Assert.That(key.Alias.Length, Is.EqualTo(IdentityKeys.ALIAS_PREFIX.Length + 2 * IdentityKeys.ALIAS_BYTES), say);
                Assert.That(store.Calls, Does.Contain("make " + key.Alias), say);
                Assert.That(key.Key.IsHeld() && !key.Key.IsPublicOnly(), Is.True, say);
                Assert.That(key.Key.SaveToString(true), Is.EqualTo(Public(n)), say + ": Godot's public text");
                Assert.That(key.Key.SaveToString(false), Is.EqualTo(""), say + ": nothing of the private key here");
                Assert.That(GStr.Left(GStr.Sha256Text(key.Key.SaveToString(true)), 32), Is.EqualTo(Id(n)), say + ": Godot's player id");
                Assert.That(Cloud.KeyTextOk(key.Key.SaveToString(true)), Is.True, say);
                Assert.That(IdentityKeys.Of(key.Key), Is.SameAs(key), say + ": the key's IIdentityKey is the store's");

                int signed = 0;
                foreach (GoldenLine s in RelayGolden.CryptoCases("sign"))
                {
                    if (s.Get("key") != RelayGolden.Number(n))
                        continue;
                    string text = RelayGolden.TextOf(s, "text_hex");
                    store.Signed.Clear();
                    Assert.That(Cloud.SignWith(key.Key, text), Is.EqualTo(s.Get("sig_b64")), say + ", " + s);
                    Assert.That(store.Signed.Count, Is.EqualTo(1), say + ", " + s + ": signed once in the store");
                    Assert.That(RelayGolden.HexOf(store.Signed[0]), Is.EqualTo(Sha256InfoHead + RelayGolden.HexOf(GStr.Sha256Buffer(text))),
                        say + ", " + s + ": the store is given the SHA-256 DigestInfo (it pads it as PKCS#1 v1.5)");
                    signed++;
                }
                Assert.That(signed, Is.GreaterThan(0), say);
                foreach (GoldenLine c in RelayGolden.LoginCases("relay_password"))
                {
                    if (c.Get("key") == RelayGolden.Number(n))
                        Assert.That(Cloud.RelayPassword(RelayGolden.Long(c, "ts"), key.Key), Is.EqualTo(c.Get("password")),
                            say + ": the relay's login, Godot's password");
                }
            }
        }

        [Test]
        public void AKeyInTheStoreOpensWhatGodotSealedForItsPublicKey()
        {
            KeystoreIdentityKey key = Made(1);
            int opened = 0;
            foreach (GoldenLine c in RelayGolden.CryptoCases("encrypt"))
            {
                if (c.Get("key") != "1" || c.Get("cipher_hex") == "")
                    continue;
                Assert.That(RelayGolden.HexOf(GCrypto.Decrypt(key.Key, RelayGolden.Hex(c.Get("cipher_hex")))), Is.EqualTo(c.Get("plain_hex")), c.ToString());
                opened++;
            }
            Assert.That(opened, Is.GreaterThan(0));
            foreach (GoldenLine c in RelayGolden.CryptoCases("decrypt"))
            {
                if (c.Get("key_kind") == "public")
                    continue;
                Assert.That(RelayGolden.HexOf(GCrypto.Decrypt(key.Key, RelayGolden.Hex(c.Get("cipher_hex")))), Is.EqualTo(c.Get("plain_hex")),
                    c + ": refused as Godot refuses it");
            }
        }

        [Test]
        public void AStoreThatMakesNoKeyOrAnotherKindOfKeyGivesNone()
        {
            Assert.That(IdentityKeys.Make(store), Is.Null, "nothing made (the store's key could not be made)");
            Assert.That(store.Held, Is.Empty);
            Assert.That(IdentityKeys.Make(null), Is.Null);
            store.Next.Enqueue(1);
            store.MakeGives = Encoding.ASCII.GetBytes("not a public key");
            Assert.That(IdentityKeys.Make(store), Is.Null, "a public key that does not load");
            Assert.That(store.Held, Is.Empty, "and its key is deleted from the store");
            store.MakeGives = null;
            store.Broken = true;
            store.Next.Enqueue(1);
            Assert.That(IdentityKeys.Make(store), Is.Null, "a store that fails");
        }

        // ---------------------------------------------------------------- the resume secret

        [Test]
        public void TheMatchResumeKeysOfAKeyInTheStoreComeFromItsOwnSecret()
        {
            KeystoreIdentityKey first = Made(1);
            KeystoreIdentityKey second = Made(1);
            byte[] a = first.ResumeSecret();
            Assert.That(a, Has.Length.EqualTo(IdentityKeys.SECRET_BYTES));
            Assert.That(first.ResumeSecret(), Is.EqualTo(a), "the account's, every time");
            Assert.That(second.ResumeSecret(), Is.Not.EqualTo(a), "random: another account's is another");
            Assert.That(first.Alias, Is.Not.EqualTo(second.Alias), "and so is its alias");
            string keyText = Encoding.UTF8.GetString(a);
            Assert.That(keyText.Contains("PRIVATE"), Is.False);
            a[0] ^= 0xFF;
            Assert.That(first.ResumeSecret()[0], Is.Not.EqualTo(a[0]), "a copy: the account's secret is not changed through it");

            // the key file's: its private text, as Godot's _resume_keys (the Godot game's session file is sealed so)
            CryptoKey file = RelayGolden.Key(1);
            IIdentityKey fileKey = IdentityKeys.Of(file);
            Assert.That(fileKey, Is.InstanceOf<FileIdentityKey>());
            Assert.That(fileKey.Kind, Is.EqualTo(FileIdentityKey.KIND));
            Assert.That(fileKey.Key, Is.SameAs(file));
            Assert.That(Encoding.UTF8.GetString(fileKey.ResumeSecret()), Is.EqualTo(file.SaveToString(false)));
            Assert.That(fileKey.FilePath(Cloud.KeyPath()), Is.EqualTo(Cloud.KeyPath()));
            Assert.That(IdentityKeys.Of(null), Is.Null);
        }

        // ---------------------------------------------------------------- the note

        [Test]
        public void TheNoteIsNextToTheKeyFileAndErasedWithTheSaves()
        {
            Assert.That(IdentityKeys.NotePath("user://net_identity.key"), Is.EqualTo("user://net_identity_keystore.json"));
            Assert.That(IdentityKeys.NotePath("user://net_identity_b.key"), Is.EqualTo("user://net_identity_b_keystore.json"));
            Assert.That(NotePath, Does.EndWith(".json"), "a .json: DELETE MY DATA's erase_files deletes it with the saves");
            Assert.That(Made(1).FilePath(Cloud.KeyPath()), Is.EqualTo(NotePath));
        }

        [Test]
        public void ANoteSavedBringsTheSameAccountBack()
        {
            KeystoreIdentityKey key = Made(2);
            Assert.That(key.Save(files, Cloud.KeyPath()), Is.True);
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + NotePath + ".tmp", "rename " + NotePath + ".tmp " + NotePath }),
                "written whole: its .tmp, then renamed into place");
            Assert.That(files.Exists(Cloud.KeyPath()), Is.False, "no key file");
            string text = Encoding.UTF8.GetString(files.Files[NotePath]);
            Assert.That(text.Contains("PRIVATE"), Is.False, "nothing of the private key in it");
            var note = (GDict)GodotJson.ParseString(text);
            Assert.That(GV.Str(note.Get("alias", "")), Is.EqualTo(key.Alias));
            Assert.That(GV.Str(note.Get("pk", "")), Is.EqualTo(Public(2)));

            KeystoreIdentityKey again = IdentityKeys.Load(files, NotePath, store, out string why);
            Assert.That(why, Is.EqualTo(""));
            Assert.That(again, Is.Not.Null);
            Assert.That(again.Alias, Is.EqualTo(key.Alias));
            Assert.That(again.Key.SaveToString(true), Is.EqualTo(Public(2)), "the same public key: the same player id");
            Assert.That(again.ResumeSecret(), Is.EqualTo(key.ResumeSecret()), "the same resume secret");
            GoldenLine s = RelayGolden.CryptoCases("sign").Find(c => c.Get("key") == "2");
            Assert.That(Cloud.SignWith(again.Key, RelayGolden.TextOf(s, "text_hex")), Is.EqualTo(s.Get("sig_b64")), "it signs as before");

            files.FailWrite.Add(NotePath + ".tmp");
            Assert.That(key.Save(files, Cloud.KeyPath()), Is.False, "a write that fails");
            Assert.That(files.Exists(NotePath + ".tmp"), Is.False, "leaves no .tmp");
        }

        [Test]
        public void EveryOtherNoteDoesNotGiveAnAccount()
        {
            KeystoreIdentityKey key = Made(1);
            Assert.That(key.Save(files, Cloud.KeyPath()), Is.True);
            byte[] good = files.Files[NotePath];
            string goodText = Encoding.UTF8.GetString(good);
            var cases = new List<(string name, Action change, string why)>
            {
                ("a note that cannot be read", () => files.FailRead.Add(NotePath), "could not be read"),
                ("no JSON", () => files.Files[NotePath] = Encoding.UTF8.GetBytes("{"), "does not read"),
                ("another version", () => files.Files[NotePath] = Encoding.UTF8.GetBytes(goodText.Replace("\"v\": 1", "\"v\": 2")), "does not read"),
                ("an alias that is not the game's", () => files.Files[NotePath] = Encoding.UTF8.GetBytes(goodText.Replace(IdentityKeys.ALIAS_PREFIX, "other_")), "does not read"),
                ("no resume secret", () => files.Files[NotePath] = Encoding.UTF8.GetBytes(goodText.Replace("\"resume\"", "\"resumed\"")), "does not read"),
                ("a public text cut short", () => files.Files[NotePath] = Encoding.UTF8.GetBytes(goodText.Replace("-----END PUBLIC KEY-----", "")), "does not read"),
                ("no key store in this build", () => store = null, "this build has none"),
                ("a store that cannot be asked", () => store.Broken = true, "could not be asked"),
                ("a store without the key", () => store.Delete(key.Alias), "does not have"),
                ("a store with another key under the alias", () => store.Put(key.Alias, 3), "has another"),
            };
            foreach ((string name, Action change, string why) in cases)
            {
                files.FailRead.Clear();
                files.Files[NotePath] = (byte[])good.Clone();
                store = new FakeKeystore();
                store.Put(key.Alias, 1);
                change();
                Assert.That(IdentityKeys.Load(files, NotePath, store, out string said), Is.Null, name);
                Assert.That(said, Does.Contain(why), name);
            }
            store = new FakeKeystore();
            store.Put(key.Alias, 1);
            files.Files[NotePath] = (byte[])good.Clone();
            Assert.That(IdentityKeys.Load(files, NotePath, store, out string none), Is.Not.Null, "the note as it was");
            Assert.That(none, Is.EqualTo(""));
        }

        // ---------------------------------------------------------------- DELETE MY DATA

        [Test]
        public void DeleteMyDataDeletesTheStoresKeysOfTheGamesAccounts()
        {
            Assert.That(IdentityKeys.Erase(files), Is.EqualTo(0), "no store registered: nothing");
            Services.Register<IIdentityKeystore>(store);
            store.Put("someone_else", 3);
            Assert.That(IdentityKeys.Erase(files), Is.EqualTo(0), "no note and the switch off");
            Assert.That(store.Calls, Is.Empty, "the store is not asked: no such key was ever made");

            KeystoreIdentityKey key = Made(1);
            Assert.That(key.Save(files, Cloud.KeyPath()), Is.True);
            string orphan = IdentityKeys.ALIAS_PREFIX + "0000000000000000";
            store.Put(orphan, 2);                             // (a first run cut short before its note was written)
            store.Calls.Clear();
            Assert.That(IdentityKeys.Erase(files), Is.EqualTo(2), "the note's key and the one no note names");
            Assert.That(store.Held, Is.EqualTo(new[] { "someone_else" }), "a key that is not the game's account key stays");
            Assert.That(store.Calls, Does.Contain("delete " + key.Alias).And.Contain("delete " + orphan));

            // without a note, while the switch is on: what a first run left
            files.Files.Remove(NotePath);
            store.Put(orphan, 2);
            IdentityKeys.KeystoreAsked = true;
            Assert.That(IdentityKeys.Erase(files), Is.EqualTo(1));
            Assert.That(store.Held, Is.EqualTo(new[] { "someone_else" }));

            // the key itself, through its IIdentityKey (Cloud's DELETE MY DATA does both)
            KeystoreIdentityKey other = Made(3);
            other.Forget();
            Assert.That(store.Held, Is.EqualTo(new[] { "someone_else" }));
            IdentityKeys.Of(RelayGolden.Key(1)).Forget();     // (a key file's: nothing to delete here)
        }
    }
}
