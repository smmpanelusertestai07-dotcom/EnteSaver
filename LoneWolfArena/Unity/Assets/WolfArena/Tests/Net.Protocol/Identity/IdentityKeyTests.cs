// The account key in the phone's key store (Scripts/Net.Protocol/Identity: IIdentityKey, KeystoreIdentityKey,
// IdentityKeys), against the golden vectors (Goldens/Crypto, make_crypto.gd; Goldens/Relay/relay_login.txt): a key the
// store keeps gives the player id, the signatures and the relay password Godot's key file gives for the same key, and
// opens what Godot sealed for it (a new key that does not, as its public key says, is not used); its note brings the
// same account back, and every other note does not; the match-resume keys come from the account's own random secret;
// DELETE MY DATA deletes the store's keys with their note; THE SWITCH is off. Then Cloud's identity with it
// (Cloud.Identity): the switch off, a first run is what it always was (the store never asked); on, a first run's key is
// the store's and the next run finds it by its note; a Godot key file stays the account; a note that does not give its
// key is quarantined as a key file that does not load is, and one not known to give no account (a store that could not
// be asked) never gets a new key over it, the migration window or not; a store that makes no key leaves a key file;
// DELETE MY DATA does not wait for a key the store is making, and that key is deleted. The key store is FakeKeystore
// (Android Keystore's answers with the golden TEST KEYS). [Category("Golden")]: it reads the goldens.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Identity
{
    [Category("Golden")]
    public class IdentityKeyTests
    {
        /// <summary>The DER that starts every SHA-256 DigestInfo (then the 32 bytes of the digest).</summary>
        const string Sha256InfoHead = "3031300d060960864801650304020105000420";

        MemoryFileStore files;
        FakeKeystore store;
        FakeClock clock;
        RecordingLog log;
        FakeRestoreLink restore;

        [SetUp]
        public void Fresh()
        {
            files = new MemoryFileStore();
            store = new FakeKeystore();
            clock = new FakeClock();
            log = new RecordingLog();
            restore = new FakeRestoreLink();
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            IdentityKeys.MigrationWindowForTests = null;
            IdentityKeys.KeystoreAsked = false;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            IdentityKeys.MigrationWindowForTests = null;
            IdentityKeys.KeystoreAsked = false;
        }

        static string Public(int n) => RelayGolden.KeyText("key" + RelayGolden.Number(n) + "_public");

        static string Id(int n) => RelayGolden.KeyCase(n).Get("id");

        static string KeyPath => Cloud.KeyPath();

        static string NotePath => IdentityKeys.NotePath(Cloud.KeyPath());

        /// <summary>A file written whole (IdentityKeys.WriteWhole): its .tmp, then renamed into place.</summary>
        static string[] Saved(string path) => new[] { "write " + path + ".tmp", "rename " + path + ".tmp " + path };

        /// <summary>Cloud.ResumeKeys as cloud.gd's _resume_keys makes them of `secret` (System.Security.Cryptography's
        /// HMAC-SHA256, not GCrypto's).</summary>
        static byte[][] ResumeKeysOf(byte[] secret, string id)
        {
            using (var hmac = new HMACSHA256(secret))
            {
                return new[]
                {
                    hmac.ComputeHash(Encoding.UTF8.GetBytes("match-file-aes/" + id)),
                    hmac.ComputeHash(Encoding.UTF8.GetBytes("match-file-mac/" + id)),
                };
            }
        }

        /// <summary>A Cloud as RegisterNet makes it, on this test's store, clock and log (CloudIdentityTests' NewCloud).</summary>
        Cloud NewCloud(IRestoreLink link) => new Cloud(null, clock, files, null, null, log) { Restore = link };

        /// <summary>The key the worker thread makes, waited for; then the next frame takes it.</summary>
        static void WaitForTheNewKey(Cloud c)
        {
            Task made = c.Keygen;
            Assert.That(made, Is.Not.Null, "a key is being made");
            Assert.That(made.Wait(TimeSpan.FromSeconds(120)), Is.True, "the key was made within two minutes");
        }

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

        [Test]
        public void ANewKeyIsUsedOnlyWhenItSignsAndDecryptsAsItsPublicKeySays()
        {
            KeystoreIdentityKey good = Made(1);
            Assert.That(store.Calls, Is.EqualTo(new[] { "make " + good.Alias, "sign " + good.Alias, "decrypt " + good.Alias }),
                "a new key signs once and opens one sealed secret before an account is made with it");
            Assert.That(store.Signed.Count, Is.EqualTo(1));
            Assert.That(RelayGolden.HexOf(store.Signed[0]), Does.StartWith(Sha256InfoHead), "a SHA-256 DigestInfo, as every signature");

            store.Calls.Clear();
            store.Next.Enqueue(1);
            store.MakeGives = FakeKeystore.PublicDerOf(2);   // (key 1 kept, key 2's public key told)
            Assert.That(IdentityKeys.Make(store), Is.Null, "its signatures are another key's");
            Assert.That(store.Held, Is.EqualTo(new[] { good.Alias }), "and the new key is deleted from the store");
            Assert.That(store.CallsOf("sign"), Is.EqualTo(1));
            Assert.That(store.CallsOf("decrypt"), Is.EqualTo(0), "nothing more asked of it");
            Assert.That(store.CallsOf("delete"), Is.EqualTo(1));

            store.Calls.Clear();
            store.MakeGives = null;
            store.SignsOnly = true;
            store.Next.Enqueue(1);
            Assert.That(IdentityKeys.Make(store), Is.Null, "it signs but opens nothing sealed for it");
            Assert.That(store.Held, Is.EqualTo(new[] { good.Alias }));
            Assert.That(store.CallsOf("decrypt"), Is.EqualTo(1));
            Assert.That(store.CallsOf("delete"), Is.EqualTo(1));
        }

        [Test]
        public void TheProofHoldsForTheKeyFileAndNotForAPublicKey()
        {
            Assert.That(IdentityKeys.Proves(RelayGolden.Key(1)), Is.True, "the key file's key signs and decrypts");
            Assert.That(IdentityKeys.Proves(RelayGolden.Key(1, true)), Is.False, "a public key does neither");
            Assert.That(IdentityKeys.Proves(null), Is.False);
            Assert.That(IdentityKeys.Proves(Made(2).Key), Is.True, "the store's key, as the key file's");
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
            string resume = Convert.ToBase64String(key.ResumeSecret());
            Assert.That(goodText, Does.Contain("\"resume\": \"" + resume + "\""), "the note's resume secret, as base64");
            Action<string> noteSays = text => files.Files[NotePath] = Encoding.UTF8.GetBytes(text);
            // `gone`: known to give no account here (a new key may be made over it once the migration window has ended);
            // else not known (a failure that may pass: never a key over it)
            var cases = new List<(string name, Action change, string why, bool gone)>
            {
                ("a note that cannot be read", () => files.FailRead.Add(NotePath), "could not be read", false),
                ("no JSON", () => noteSays("{"), "does not read", true),
                ("another version", () => noteSays(goodText.Replace("\"v\": 1", "\"v\": 2")), "does not read", true),
                ("an alias that is not the game's", () => noteSays(goodText.Replace(IdentityKeys.ALIAS_PREFIX, "other_")), "does not read", true),
                ("no resume secret", () => noteSays(goodText.Replace("\"resume\"", "\"resumed\"")), "does not read", true),
                ("a resume secret cut short", () => noteSays(goodText.Replace(resume, Convert.ToBase64String(new byte[] { 7 }))), "does not read", true),
                ("a resume secret one byte short", () => noteSays(goodText.Replace(resume, Convert.ToBase64String(new byte[IdentityKeys.SECRET_BYTES - 1]))), "does not read", true),
                ("a resume secret that is not base64", () => noteSays(goodText.Replace(resume, "not base64!")), "does not read", true),
                ("a public text cut short", () => noteSays(goodText.Replace("-----END PUBLIC KEY-----", "")), "does not read", true),
                ("no key store in this build", () => store = null, "this build has none", false),
                ("a store that cannot be asked", () => store.Broken = true, "could not be asked", false),
                ("a store without the key", () => store.Delete(key.Alias), "does not have", true),
                ("a store with another key under the alias", () => store.Put(key.Alias, 3), "has another", true),
            };
            foreach ((string name, Action change, string why, bool gone) in cases)
            {
                files.FailRead.Clear();
                files.Files[NotePath] = (byte[])good.Clone();
                store = new FakeKeystore();
                store.Put(key.Alias, 1);
                change();
                Assert.That(IdentityKeys.Load(files, NotePath, store, out string said, out bool known), Is.Null, name);
                Assert.That(said, Does.Contain(why), name);
                Assert.That(known, Is.EqualTo(gone), name + (gone ? ": known to give no account" : ": not known (it may pass)"));
                Assert.That(IdentityKeys.Load(files, NotePath, store, out string again), Is.Null, name);
                Assert.That(again, Is.EqualTo(said), name + ": the same through the shorter Load");
            }
            store = new FakeKeystore();
            store.Put(key.Alias, 1);
            files.Files[NotePath] = (byte[])good.Clone();
            Assert.That(IdentityKeys.Load(files, NotePath, store, out string none, out bool lost), Is.Not.Null, "the note as it was");
            Assert.That(none, Is.EqualTo(""));
            Assert.That(lost, Is.False);
        }

        // ---------------------------------------------------------------- DELETE MY DATA

        [Test]
        public void DeleteMyDataDeletesTheStoresKeysOfTheGamesAccountsWithTheirNote()
        {
            Assert.That(IdentityKeys.NotedAlias(files), Is.Null, "no note");
            Assert.That(IdentityKeys.Erase(files, null), Is.EqualTo(0), "no store registered: nothing");
            Services.Register<IIdentityKeystore>(store);
            store.Put("someone_else", 3);
            Assert.That(IdentityKeys.Erase(files, null), Is.EqualTo(0), "no note and the switch off");
            Assert.That(store.Calls, Is.Empty, "the store is not asked: no such key was ever made");

            KeystoreIdentityKey key = Made(1);
            Assert.That(key.Save(files, KeyPath), Is.True);
            string orphan = IdentityKeys.ALIAS_PREFIX + "0000000000000000";
            store.Put(orphan, 2);                             // (a first run cut short before its note was written)
            store.Calls.Clear();
            string noted = IdentityKeys.NotedAlias(files);
            Assert.That(noted, Is.EqualTo(key.Alias), "read before the files go");
            Assert.That(store.Calls, Is.Empty, "from the note alone");

            // erase_files could not delete the note: its key stays, and the account with it (as a key file left)
            Assert.That(IdentityKeys.Erase(files, noted), Is.EqualTo(1), "only the key no note names");
            Assert.That(store.Held, Is.EquivalentTo(new[] { "someone_else", key.Alias }));
            Assert.That(IdentityKeys.Load(files, NotePath, store, out string why), Is.Not.Null, why);

            // erase_files deleted the note: its key goes with it
            files.Files.Remove(NotePath);
            store.Put(orphan, 2);
            store.Calls.Clear();
            Assert.That(IdentityKeys.Erase(files, noted), Is.EqualTo(2), "the note's key and the one no note names");
            Assert.That(store.Held, Is.EqualTo(new[] { "someone_else" }), "a key that is not the game's account key stays");
            Assert.That(store.Calls, Does.Contain("delete " + key.Alias).And.Contain("delete " + orphan));

            // no note, while the switch is on: what a first run left
            store.Put(orphan, 2);
            Assert.That(IdentityKeys.Erase(files, null), Is.EqualTo(0), "the switch off: not asked");
            IdentityKeys.KeystoreAsked = true;
            Assert.That(IdentityKeys.Erase(files, null), Is.EqualTo(1));
            Assert.That(store.Held, Is.EqualTo(new[] { "someone_else" }));

            // a note that names none of the game's keys: it keeps none
            IdentityKeys.KeystoreAsked = false;
            files.Files[NotePath] = Encoding.UTF8.GetBytes("{\"v\": 1, \"alias\": \"someone_else\"}");
            store.Put(orphan, 2);
            Assert.That(IdentityKeys.NotedAlias(files), Is.EqualTo(""));
            Assert.That(IdentityKeys.Erase(files, IdentityKeys.NotedAlias(files)), Is.EqualTo(1));
            Assert.That(store.Held, Is.EqualTo(new[] { "someone_else" }));
            files.Files[NotePath] = Encoding.UTF8.GetBytes("{");
            Assert.That(IdentityKeys.NotedAlias(files), Is.EqualTo(""), "one that does not read");

            // a key that is dropped, through its IIdentityKey (Cloud.SettleIdentity)
            KeystoreIdentityKey other = Made(3);
            other.Forget();
            Assert.That(store.Held, Is.EqualTo(new[] { "someone_else" }));
            IdentityKeys.Of(RelayGolden.Key(1)).Forget();     // (a key file's: nothing to delete here)
        }

        // ---------------------------------------------------------------- Cloud's identity (Cloud.Identity)

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WithTheSwitchOffAFirstRunMakesItsKeyFileAndNeverAsksTheStore()
        {
            Services.Register<IIdentityKeystore>(store);
            store.Next.Enqueue(1);
            Cloud c = NewCloud(null);
            c.PrepareIdentity();
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.Key.IsHeld(), Is.False, "the key file's key");
            Assert.That(files.Ops, Is.EqualTo(Saved(KeyPath)), "the key file, as always");
            Assert.That(store.Calls, Is.Empty, "the store is never asked");
            Assert.That(c.ResumeKeys(), Is.EqualTo(ResumeKeysOf(Encoding.UTF8.GetBytes(c.Key.SaveToString(false)), c.MyId)),
                "the match-resume keys of its private text, as Godot's");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WithTheSwitchOnAFirstRunKeepsItsKeyInTheStoreAndTheNextRunFindsItByItsNote()
        {
            Services.Register<IIdentityKeystore>(store);
            IdentityKeys.KeystoreAsked = true;
            store.Next.Enqueue(2);
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Assert.That(c.Status, Is.EqualTo("preparing"));
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup" }), "a first run: the restore look-up runs meanwhile");
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.Key.IsHeld(), Is.True, "the key the store keeps");
            Assert.That(c.MyId, Is.EqualTo(Id(2)), "Godot's player id of the same key");
            Assert.That(c.PublicKeyPem(), Is.EqualTo(Public(2)));
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup", "take_copy", "settled" }));
            Assert.That(files.Ops, Is.EqualTo(Saved(NotePath)), "the note, written whole");
            Assert.That(files.Exists(KeyPath), Is.False, "no key file");
            Assert.That(Encoding.UTF8.GetString(files.Files[NotePath]).Contains("PRIVATE"), Is.False);
            Assert.That(log.Lines, Does.Contain("print: Cloud: this account's key is in the phone's key store (tee)."));
            GoldenLine s = RelayGolden.CryptoCases("sign").Find(x => x.Get("key") == "2");
            Assert.That(c.SignText(RelayGolden.TextOf(s, "text_hex")), Is.EqualTo(s.Get("sig_b64")), "it signs as Godot's key file");
            byte[] secret = IdentityKeys.Of(c.Key).ResumeSecret();
            Assert.That(secret, Has.Length.EqualTo(IdentityKeys.SECRET_BYTES));
            Assert.That(c.ResumeKeys(), Is.EqualTo(ResumeKeysOf(secret, c.MyId)), "the match-resume keys of the account's own secret");
            Assert.That(store.CallsOf("make"), Is.EqualTo(1));

            // the next run, the switch off: the note gives the same account at once
            IdentityKeys.KeystoreAsked = false;
            files.Ops.Clear();
            var again = new FakeRestoreLink();
            Cloud next = NewCloud(again);
            next.PrepareIdentity();
            Assert.That(next.HasIdentity(), Is.True);
            Assert.That(next.Keygen, Is.Null, "nothing is made");
            Assert.That(next.MyId, Is.EqualTo(Id(2)));
            Assert.That(next.Key.IsHeld(), Is.True);
            Assert.That(next.ResumeKeys(), Is.EqualTo(c.ResumeKeys()), "the same resume keys");
            Assert.That(again.Calls, Is.Empty, "not a first run");
            Assert.That(files.Ops, Is.Empty, "nothing written");
            Assert.That(store.CallsOf("make"), Is.EqualTo(1));

            // DELETE MY DATA (SettingsAccount.EraseAll): the note read, the files gone, then the key: the next run is a
            // first run, the switch off: a key file
            string noted = IdentityKeys.NotedAlias(files);
            files.Files.Clear();
            Assert.That(IdentityKeys.Erase(files, noted), Is.EqualTo(1));
            Assert.That(store.Held, Is.Empty);
            Cloud fresh = NewCloud(null);
            fresh.PrepareIdentity();
            WaitForTheNewKey(fresh);
            fresh.TickIdentity(0.016);
            Assert.That(fresh.HasIdentity() && !fresh.Key.IsHeld(), Is.True);
            Assert.That(fresh.MyId, Is.Not.EqualTo(Id(2)), "a new account");
            Assert.That(files.Exists(KeyPath), Is.True);
        }

        [Test]
        public void AGodotKeyFileStaysTheAccountWithTheSwitchOn()
        {
            files.Files[KeyPath] = RelayGolden.SavedKeyFile(1);
            KeystoreIdentityKey noted = Made(3);
            Assert.That(noted.Save(files, KeyPath), Is.True);     // (a note too, which no phone has: the key file wins)
            files.Ops.Clear();
            store.Calls.Clear();
            Services.Register<IIdentityKeystore>(store);
            IdentityKeys.KeystoreAsked = true;
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.MyId, Is.EqualTo(Id(1)), "the key file's account, as the Godot game carries it over");
            Assert.That(c.Key.IsHeld(), Is.False);
            Assert.That(IdentityKeys.Of(c.Key), Is.InstanceOf<FileIdentityKey>());
            Assert.That(c.ResumeKeys(), Is.EqualTo(ResumeKeysOf(Encoding.UTF8.GetBytes(c.Key.SaveToString(false)), Id(1))),
                "Godot's match-resume keys (a session file the Godot game left opens)");
            Assert.That(c.Keygen, Is.Null);
            Assert.That(store.Calls, Is.Empty, "the store is not asked");
            Assert.That(restore.Calls, Is.Empty, "not a first run");
            Assert.That(files.Ops, Is.Empty);
        }

        [Test]
        public void ANoteThatDoesNotGiveItsKeyIsQuarantinedOnceAndNoKeyIsMadeOverIt()
        {
            KeystoreIdentityKey key = Made(1);
            Assert.That(key.Save(files, KeyPath), Is.True);
            byte[] note = files.Files[NotePath];
            store.Delete(key.Alias);                          // (the store has the key no more)
            files.Ops.Clear();
            store.Calls.Clear();
            Services.Register<IIdentityKeystore>(store);
            IdentityKeys.KeystoreAsked = true;                // (on or off: the same)
            clock.UnixTime = 1764950400.25;
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Assert.That(c.HasIdentity(), Is.False, "the identity stays absent: no relay login, no signed request");
            Assert.That(c.SignText("anything"), Is.EqualTo(""));
            string why = c.KeyUnreadable;
            Assert.That(why, Does.Contain("does not have"));
            string copy = NotePath + ".unreadable-1764950400250";
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + copy }), "only the quarantine copy is written");
            Assert.That(files.Files[copy], Is.EqualTo(note));
            Assert.That(files.Files[NotePath], Is.EqualTo(note), "the note is left as it was");
            string name = NotePath.Substring("user://".Length);
            Assert.That(log.Starting("[LoneWolf] unreadable "), Is.EqualTo(new[] { "print: [LoneWolf] unreadable " + name + " " + why }));
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { name + ": " + why }), "GameState.Unreadable: the error the UI shows");
            Assert.That(c.Keygen, Is.Null, "no new key is begun");
            Assert.That(restore.Calls, Is.Empty, "not a first run");
            for (int i = 0; i < 10; i++)
            {
                c.PrepareIdentity();
                c.TickIdentity(0.25);
            }
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + copy }), "quarantined once; nothing else is ever written");
            Assert.That(c.HasIdentity() || c.Keygen != null || c.Made != null, Is.False, "never a key");
            Assert.That(store.CallsOf("make"), Is.EqualTo(0));

            // the key there again (a store that could not answer for a while): the account
            store.Put(key.Alias, 1);
            c.PrepareIdentity();
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.MyId, Is.EqualTo(Id(1)));
            Assert.That(c.KeyUnreadable, Is.EqualTo(""));

            // a build with no key store at all
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud none = NewCloud(null);
            none.PrepareIdentity();
            Assert.That(none.HasIdentity(), Is.False);
            Assert.That(none.KeyUnreadable, Does.Contain("this build has none"));
            Assert.That(none.Keygen, Is.Null);
        }

        [Test]
        public void AStoreThatMakesNoKeyLeavesTheNewAccountInAKeyFile()
        {
            Services.Register<IIdentityKeystore>(store);      // (nothing queued: the store makes no key)
            IdentityKeys.KeystoreAsked = true;
            Cloud c = NewCloud(null);
            c.PrepareIdentity();
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True, "the key file's key, as ever");
            Assert.That(c.Key.IsHeld(), Is.False);
            Assert.That(files.Ops, Is.EqualTo(Saved(KeyPath)));
            Assert.That(files.Exists(NotePath), Is.False);
            Assert.That(store.CallsOf("make"), Is.EqualTo(1));
            Assert.That(log.Lines, Does.Contain("warn: Cloud: the phone's key store made no key; this account keeps its key in a file."));
        }

        [Test]
        public void AnAccountThatTurnsUpWhileTheStoreMakesTheKeyDropsTheNewKeyFromTheStore()
        {
            Services.Register<IIdentityKeystore>(store);
            IdentityKeys.KeystoreAsked = true;
            store.Next.Enqueue(3);
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            byte[] theirs = RelayGolden.SavedKeyFile(2);
            files.Files[KeyPath] = theirs;                    // (no build writes one meanwhile; were one there, it is the account)
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.MyId, Is.EqualTo(Id(2)), "the key file's account");
            Assert.That(c.Made, Is.Null);
            Assert.That(store.Held, Is.Empty, "the new key is deleted from the store");
            Assert.That(files.Ops, Is.Empty, "nothing written");
            Assert.That(files.Files[KeyPath], Is.EqualTo(theirs));
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup" }), "nothing settled: not a first run after all");
        }

        [Test]
        public void ANoteThatTurnsUpWhileTheStoreMakesTheKeyIsTheAccount()
        {
            KeystoreIdentityKey theirs = Made(2);             // (an account whose key is in the store)
            store.Calls.Clear();
            Services.Register<IIdentityKeystore>(store);
            IdentityKeys.KeystoreAsked = true;
            store.Next.Enqueue(3);
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Assert.That(c.Keygen, Is.Not.Null, "no note yet: a first run");
            Assert.That(theirs.Save(files, KeyPath), Is.True);    // (its note, there now; were one there, it is the account)
            byte[] note = files.Files[NotePath];
            files.Ops.Clear();
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.MyId, Is.EqualTo(Id(2)), "the note's account");
            Assert.That(c.Key.IsHeld(), Is.True);
            Assert.That(c.Made, Is.Null);
            Assert.That(store.CallsOf("make"), Is.EqualTo(1));
            Assert.That(store.Held, Is.EqualTo(new[] { theirs.Alias }), "the new key is deleted from the store; the note's stays");
            Assert.That(files.Ops, Is.Empty, "nothing written");
            Assert.That(files.Files[NotePath], Is.EqualTo(note), "the note as it was");
            Assert.That(files.Exists(KeyPath), Is.False);
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup" }), "nothing settled: not a first run after all");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void OnceTheMigrationWindowHasEndedANewKeyIsMadeOnlyOverANoteKnownToGiveNoAccount()
        {
            IdentityKeys.MigrationWindowForTests = false;            // (a build whose migration window has ended)
            KeystoreIdentityKey key = Made(1);
            Assert.That(key.Save(files, KeyPath), Is.True);
            byte[] note = files.Files[NotePath];
            // `gone`: known to give no account here (Godot's fallback once the window has ended: a new account); else a
            // failure that may pass (never a key over it, window or not: the account once it passes)
            var cases = new List<(string name, Action change, string why, bool gone)>
            {
                ("a note that cannot be read", () => files.FailRead.Add(NotePath), "could not be read", false),
                ("a build with no key store", () => Services.Reset(), "this build has none", false),
                ("a store that cannot be asked", () => store.Broken = true, "could not be asked", false),
                ("a note that does not read", () => files.Files[NotePath] = Encoding.UTF8.GetBytes("{"), "does not read", true),
                ("a store without the key", () => store.Delete(key.Alias), "does not have", true),
                ("a store with another key under the alias", () => store.Put(key.Alias, 3), "has another", true),
            };
            string copies = "write " + NotePath + ".unreadable-";
            foreach (bool on in new[] { false, true })
            {
                foreach ((string name, Action change, string why, bool gone) in cases)
                {
                    string say = name + (on ? " (the switch on)" : " (the switch off)");
                    files = new MemoryFileStore();
                    files.Files[NotePath] = (byte[])note.Clone();
                    store = new FakeKeystore();
                    store.Put(key.Alias, 1);
                    store.Next.Enqueue(2);
                    Services.Reset();
                    Services.Register<IIdentityKeystore>(store);
                    CarryOver.ResetForTests();
                    IdentityKeys.KeystoreAsked = on;
                    restore = new FakeRestoreLink();
                    change();
                    Cloud c = NewCloud(restore);
                    c.PrepareIdentity();
                    Assert.That(c.HasIdentity(), Is.False, say);
                    Assert.That(CarryOver.Lines(), Has.Some.Contains(why), say + ": quarantined, with why");
                    if (!gone)
                    {
                        Assert.That(c.KeyUnreadable, Does.Contain(why), say);
                        for (int i = 0; i < 5; i++)
                        {
                            c.PrepareIdentity();
                            c.TickIdentity(0.25);
                        }
                        Assert.That(c.HasIdentity() || c.Keygen != null || c.Made != null, Is.False, say + ": never a key");
                        Assert.That(store.CallsOf("make"), Is.EqualTo(0), say);
                        Assert.That(restore.Calls, Is.Empty, say + ": not a first run");
                        Assert.That(files.Ops.FindAll(op => !op.StartsWith(copies, StringComparison.Ordinal)), Is.Empty,
                            say + ": nothing written but the quarantine copy");
                        Assert.That(files.Files[NotePath], Is.EqualTo(note), say + ": the note as it was");

                        // the failure passes: the account
                        files.FailRead.Clear();
                        store.Broken = false;
                        Services.Register<IIdentityKeystore>(store);
                        c.PrepareIdentity();
                        Assert.That(c.HasIdentity(), Is.True, say + ": the account once it passes");
                        Assert.That(c.MyId, Is.EqualTo(Id(1)), say);
                        Assert.That(c.KeyUnreadable, Is.EqualTo(""), say);
                        continue;
                    }
                    Assert.That(c.Keygen, Is.Not.Null, say + ": a new key, as Godot once the window has ended");
                    Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup" }), say + ": a first run");
                    WaitForTheNewKey(c);
                    c.TickIdentity(0.016);
                    Assert.That(c.HasIdentity(), Is.True, say);
                    Assert.That(c.MyId, Is.Not.EqualTo(Id(1)), say + ": a new account");
                    if (!on)
                    {
                        Assert.That(c.Key.IsHeld(), Is.False, say + ": the key file's");
                        Assert.That(files.Exists(KeyPath), Is.True, say + ": the key file (looked for first, the next run)");
                        Assert.That(store.CallsOf("make"), Is.EqualTo(0), say);
                        continue;
                    }
                    Assert.That(c.MyId, Is.EqualTo(Id(2)), say + ": the store's new key");
                    Assert.That(c.Key.IsHeld(), Is.True, say);
                    Assert.That(files.Exists(KeyPath), Is.False, say);
                    Assert.That(IdentityKeys.Of(c.Key), Is.InstanceOf<KeystoreIdentityKey>(), say);
                    string alias = GV.Str(((GDict)GodotJson.ParseString(Encoding.UTF8.GetString(files.Files[NotePath]))).Get("alias", ""));
                    Assert.That(alias, Is.EqualTo(((KeystoreIdentityKey)IdentityKeys.Of(c.Key)).Alias), say + ": the note names the new key");
                    Assert.That(alias, Is.Not.EqualTo(key.Alias), say);
                }
            }
        }

        [Test]
        public void DeleteMyDataDoesNotWaitForAKeyTheStoreIsMakingAndThatKeyIsDeleted()
        {
            Services.Register<IIdentityKeystore>(store);
            IdentityKeys.KeystoreAsked = true;
            store.Next.Enqueue(2);
            store.Hold = new ManualResetEventSlim(false);     // (a store that takes its time: StrongBox)
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Task making = c.Keygen;
            Assert.That(making, Is.Not.Null);
            try
            {
                Assert.That(store.Making.Wait(TimeSpan.FromSeconds(30)), Is.True, "the store is making the key");
                Task forget = Task.Run(() => c.ForgetMe());
                Assert.That(forget.Wait(TimeSpan.FromSeconds(30)), Is.True, "DELETE MY DATA does not wait for the store");
                Assert.That(making.IsCompleted, Is.False, "the key is still being made");
                Assert.That(c.Keygen, Is.Null);
            }
            finally
            {
                store.Hold.Set();
            }
            Assert.That(making.Wait(TimeSpan.FromSeconds(120)), Is.True);
            Assert.That(store.CallsOf("make"), Is.EqualTo(1));
            Assert.That(store.Held, Is.Empty, "the key made for nobody is deleted from the store");
            Assert.That(log.Lines, Does.Contain("print: Cloud: DELETE MY DATA came while the phone's key store made a key; that key is deleted."));
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity() || c.Keygen != null || c.Made != null, Is.False, "it never reaches the identity");
            Assert.That(files.Ops, Is.Empty, "nothing written");

            // the key given before DELETE MY DATA, not taken yet (no frame since): deleted from the store as it goes
            store = new FakeKeystore();
            Services.Register<IIdentityKeystore>(store);
            store.Next.Enqueue(2);
            log = new RecordingLog();
            Cloud given = new Cloud(null, clock, files, null, null, log) { Restore = new FakeRestoreLink() };
            given.PrepareIdentity();
            Assert.That(given.Keygen.Wait(TimeSpan.FromSeconds(120)), Is.True);
            Assert.That(store.Held, Has.Count.EqualTo(1), "made and given");
            given.ForgetMe();
            Assert.That(store.Held, Is.Empty, "deleted from the store");
            Assert.That(log.Lines, Has.None.Contains("DELETE MY DATA came"), "the worker had given it");
            given.TickIdentity(0.016);
            Assert.That(given.HasIdentity() || given.Made != null, Is.False);

            // taken, not settled yet (the restore look-up still busy): deleted from the store too
            store.Next.Enqueue(3);
            var busy = new FakeRestoreLink();
            Cloud waiting = new Cloud(null, clock, files, null, null, log) { Restore = busy };
            waiting.PrepareIdentity();
            busy.BusyNow = true;
            WaitForTheNewKey(waiting);
            waiting.TickIdentity(0.016);
            Assert.That(waiting.Made, Is.Not.Null, "taken; the look-up is not over");
            Assert.That(store.Held, Has.Count.EqualTo(1));
            waiting.ForgetMe();
            Assert.That(store.Held, Is.Empty);
            Assert.That(waiting.Made, Is.Null);
            Assert.That(files.Ops, Is.Empty, "nothing written");

            // the key file's key (the switch off): waited for, as forget_me waits for _keygen; never saved
            IdentityKeys.KeystoreAsked = false;
            Cloud file = new Cloud(null, clock, files, null, null, log);
            file.PrepareIdentity();
            Task filed = file.Keygen;
            Assert.That(filed, Is.Not.Null);
            file.ForgetMe();
            Assert.That(filed.IsCompleted, Is.True, "waited for");
            Assert.That(file.Keygen, Is.Null);
            file.TickIdentity(0.016);
            Assert.That(file.HasIdentity() || file.Made != null, Is.False);
            Assert.That(files.Ops, Is.Empty, "never saved");
            Assert.That(store.CallsOf("make"), Is.EqualTo(2), "the store not asked for it");
        }
    }
}
