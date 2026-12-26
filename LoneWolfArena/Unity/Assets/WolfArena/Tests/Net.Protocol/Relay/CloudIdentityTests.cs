// Relay lane, STEP 2b: Cloud.Identity, cloud.gd's identity at the pin 19eeff1 (prepare_identity, _begin_identity,
// _settle_identity, _tick_identity, progress_back, _key_path, _use_key, _make_key, _sign, sign_text,
// public_key_pem, has_identity, key_text_ok, verify_signed, unix_ms, in_match_now), held to Godot's own keys, key
// files, signatures and answers (Goldens/Crypto, make_crypto.gd), with THE CARRY-OVER RULES (PLAN 2.5b) in place
// of Godot's fallback: a key file that exists and does not load is quarantined (a copy; the original untouched), a
// "[LoneWolf] unreadable ..." line and the UI's error line say so, the identity stays absent, and no key is ever
// made or written over it; a new key is made only where no key file is (a first run), and used once the restore
// look-up is over (IRestoreLink: FakeRestoreLink). A Godot key file gives Godot's player id, and the key file a
// first run writes is the one Godot's CryptoKey.save writes. THE REVERSE GOLDEN (PLAN 2.5g): Godot reads the key
// file this code wrote (Goldens/Relay/from_unity, read_from_unity.gd) as the same account. [Category("Golden")]:
// carry-over code, for core's IL2CPP golden runner (PLAN 3.6).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    [Category("Golden")]
    public class CloudIdentityTests
    {
        MemoryFileStore files;
        FakeClock clock;
        RecordingLog log;
        FakeRestoreLink restore;

        [SetUp]
        public void Fresh()
        {
            files = new MemoryFileStore();
            clock = new FakeClock();
            log = new RecordingLog();
            restore = new FakeRestoreLink();
            Services.Reset();
            CarryOver.ResetForTests();
            StorageGate.ResetForTests();
            IdentityKeys.MigrationWindowForTests = null;
            Cloud.KeyTextsStrict = true;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            StorageGate.ResetForTests();
            IdentityKeys.MigrationWindowForTests = null;
            Cloud.KeyTextsStrict = true;
        }

        /// A Cloud as RegisterNet makes it, on this test's store, clock and log; `link` is its Restore (null: none
        /// registered, nothing to look up). No network, no server, no GameState unless given: the identity needs
        /// the profile only for a restore copy.
        Cloud NewCloud(IRestoreLink link, GameState game = null) =>
            new Cloud(null, clock, files, game, null, log) { Restore = link };

        static string KeyPath => Cloud.KeyPath();

        /// The key file's name as the lines say it ("net_identity.key").
        static string KeyName => KeyPath.Substring("user://".Length);

        /// Where a first run's key file is written before it is renamed into place (Cloud.Identity SaveKey).
        static string KeyTmp => KeyPath + ".tmp";

        /// What a first run that saves its key file does to the files: the .tmp, then the rename into place.
        static string[] KeySaved => new[] { "write " + KeyTmp, "rename " + KeyTmp + " " + KeyPath };

        /// Godot's error when the key file cannot be saved (CryptoKey.save).
        static string CannotSave => "error: Cannot save CryptoKeyMbedTLS file '" + KeyPath + "'.";

        static string Id(int n) => RelayGolden.KeyCase(n).Get("id");

        static CryptoKey GoldenKey(int n)
        {
            var key = new CryptoKey();
            Assert.That(key.LoadFromString(RelayGolden.KeyText("key" + RelayGolden.Number(n) + "_private")), Is.EqualTo(CryptoKey.OK));
            return key;
        }

        /// The key the worker thread makes (_make_key), waited for; then the next frame takes it.
        static void WaitForTheNewKey(Cloud c)
        {
            Task made = c.Keygen;
            Assert.That(made, Is.Not.Null, "a key is being made");
            Assert.That(made.Wait(TimeSpan.FromSeconds(120)), Is.True, "the key was made within two minutes");
        }

        static string Ascii(byte[] b) => Encoding.ASCII.GetString(b);

        static string Sha256Hex(byte[] b)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return RelayGolden.HexOf(sha.ComputeHash(b));
        }

        // ---------------------------------------------------------------- a key file that is there

        [Test]
        public void AGodotKeyFileGivesGodotsPlayerIdAndSignsAsGodot()
        {
            foreach (int n in new[] { 1, 2, 3 })
            {
                Fresh();
                files.Files[KeyPath] = RelayGolden.SavedKeyFile(n);
                Cloud c = NewCloud(restore);
                c.PrepareIdentity();
                string key = "key " + RelayGolden.Number(n);
                Assert.That(c.HasIdentity(), Is.True, key);
                Assert.That(c.MyId, Is.EqualTo(Id(n)), key + ": the player id Godot gives the same file");
                Assert.That(c.PublicKeyPem(), Is.EqualTo(RelayGolden.KeyText("key" + RelayGolden.Number(n) + "_public")), key);
                Assert.That(files.Ops, Is.Empty, key + ": nothing is written");
                Assert.That(restore.Calls, Is.Empty, key + ": not a first run: no restore look-up");
                Assert.That(c.Keygen, Is.Null, key + ": no new key");
                Assert.That(c.Status, Is.EqualTo(""), key + ": nothing to prepare");
                Assert.That(Cloud.KeyTextsStrict, Is.True, key + ": its public text is of the one form the engine writes");
                foreach (GoldenLine s in RelayGolden.CryptoCases("sign"))
                {
                    if (s.Get("key") == RelayGolden.Number(n))
                        Assert.That(c.SignText(RelayGolden.TextOf(s, "text_hex")), Is.EqualTo(s.Get("sig_b64")), key + ", " + s);
                }
                c.PrepareIdentity();
                Assert.That(files.Ops, Is.Empty, key + ": the key is loaded once");
            }
        }

        // (what a test build's log names when the picture took long: App/SpeedTest/SlowFrames)
        [Test]
        public void ASignatureMarksItsPicture()
        {
            files.Files[KeyPath] = RelayGolden.SavedKeyFile(1);
            Cloud c = NewCloud(null);
            FrameMarks.Take();
            Assert.That(c.SignText("anything"), Is.EqualTo(""));
            Assert.That(FrameMarks.Take() & FrameMarks.Signature, Is.Zero, "no key yet: nothing is signed");
            c.PrepareIdentity();
            FrameMarks.Take();
            Assert.That(c.SignText("anything"), Is.Not.Empty);
            Assert.That(FrameMarks.Take() & FrameMarks.Signature, Is.Not.Zero);
        }

        [Test]
        public void EveryKeyFileGodotLoadsGivesItsIdAndEveryOtherIsQuarantinedAndKept()
        {
            // make_crypto.gd's "key_file" cases: the bytes of a key file and what Godot's CryptoKey.load (as
            // _begin_identity calls it) made of them. Where Godot loads it, the same id; where it does not (Godot
            // would make a new key and save it over the file), PLAN 2.5b
            var failures = new List<string>();
            int cases = 0;
            foreach (GoldenLine k in RelayGolden.CryptoCases("key_file"))
            {
                if (!k.Has("bytes_hex"))
                    continue;                // ("no file": CryptoKey.load's own case, STEP 1c)
                cases++;
                Fresh();
                byte[] bytes = RelayGolden.Hex(k.Get("bytes_hex"));
                files.Files[KeyPath] = bytes;
                Cloud c = NewCloud(restore);
                c.PrepareIdentity();
                string got = c.HasIdentity() ? "id " + c.MyId : "no identity";
                if (k.Get("err") == "0")
                {
                    if (got != "id " + k.Get("id") || c.PublicKeyPem() != RelayGolden.KeyText(k.Get("saves_public")))
                        failures.Add(k + ": " + got + ", Godot id " + k.Get("id"));
                    if (files.Ops.Count != 0)
                        failures.Add(k + ": wrote " + string.Join(", ", files.Ops));
                    continue;
                }
                List<string> copies = files.PathsStarting(KeyPath + ".unreadable-");
                if (c.HasIdentity() || c.MyId != "" || c.Keygen != null || restore.Calls.Count != 0)
                    failures.Add(k + ": " + got + (c.Keygen != null ? ", a new key begun" : "") +
                                 (restore.Calls.Count != 0 ? ", " + string.Join(" ", restore.Calls) : ""));
                if (copies.Count != 1 || Ascii(files.Files[copies[0]]) != Ascii(bytes))
                    failures.Add(k + ": " + RelayGolden.Number(copies.Count) + " quarantine copies of the file's bytes");
                if (Ascii(files.Files[KeyPath]) != Ascii(bytes) || files.Ops.Count != 1)
                    failures.Add(k + ": the file was not left as it was (" + string.Join(", ", files.Ops) + ")");
                if (CarryOver.Lines().Count != 1 || !CarryOver.Lines()[0].StartsWith(KeyName + ": ", StringComparison.Ordinal))
                    failures.Add(k + ": the UI's error lines " + string.Join(" | ", CarryOver.Lines()));
            }
            Assert.That(cases, Is.EqualTo(12), "the key files make_crypto.gd made");
            Assert.That(failures, Is.Empty, failures.Count + " of " + cases + " key files differ:\n" + string.Join("\n", failures));
        }

        [Test]
        public void AKeyFileThatDoesNotLoadIsQuarantinedOnceAndNoKeyIsEverMadeOverIt()
        {
            byte[] bad = Encoding.ASCII.GetBytes("-----BEGIN RSA PRIVATE KEY-----\nbm90IGEga2V5\n-----END RSA PRIVATE KEY-----\n");
            files.Files[KeyPath] = bad;
            clock.UnixTime = 1764950400.25;
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();

            Assert.That(c.HasIdentity(), Is.False, "the identity stays absent: no relay login, no signed request");
            Assert.That(c.MyId, Is.EqualTo(""));
            Assert.That(c.PublicKeyPem(), Is.EqualTo(""));
            Assert.That(c.SignText("anything"), Is.EqualTo(""));
            string copy = KeyPath + ".unreadable-1764950400250";
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + copy }), "only the quarantine copy is written");
            Assert.That(files.Files[copy], Is.EqualTo(bad), "the copy is the file byte for byte");
            Assert.That(files.Files[KeyPath], Is.EqualTo(bad), "the key file is left as it was");
            string why = c.KeyUnreadable;
            Assert.That(why, Does.StartWith("does not load: "), "why, in words");
            Assert.That(log.Starting("[LoneWolf] unreadable "), Is.EqualTo(new[] { "print: [LoneWolf] unreadable " + KeyName + " " + why }));
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { KeyName + ": " + why }), "GameState.Unreadable: the error the UI shows");
            Assert.That(c.Keygen, Is.Null, "no new key is begun");
            Assert.That(c.Made, Is.Null);
            Assert.That(restore.Calls, Is.Empty, "not a first run: no restore look-up");
            Assert.That(c.Status, Is.EqualTo(""), "nothing is prepared");

            // asked again (the lobby, PLAY WITHOUT INTERNET), frames going by, the restore look-up over or not
            for (int i = 0; i < 20; i++)
            {
                restore.BusyNow = i % 2 == 0;
                c.PrepareIdentity();
                c.TickIdentity(0.25);
            }
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + copy }), "quarantined once; nothing else is ever written");
            Assert.That(files.Files[KeyPath], Is.EqualTo(bad));
            Assert.That(log.Starting("[LoneWolf] unreadable ").Count, Is.EqualTo(1), "said once");
            Assert.That(c.HasIdentity() || c.Keygen != null || c.Made != null, Is.False, "never a key");
            Assert.That(restore.Calls, Is.Empty);
        }

        [Test]
        public void AKeyFileThatCannotBeReadIsQuarantinedAsOneThatDoesNotLoad()
        {
            byte[] good = RelayGolden.SavedKeyFile(1);
            files.Files[KeyPath] = good;
            files.FailRead.Add(KeyPath);       // (the file is there; reading it fails)
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Assert.That(c.HasIdentity(), Is.False);
            Assert.That(c.KeyUnreadable, Is.EqualTo("could not be read"));
            Assert.That(c.Keygen, Is.Null, "no key is made over a key file, readable or not");
            Assert.That(files.Files[KeyPath], Is.EqualTo(good));
            Assert.That(restore.Calls, Is.Empty);
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { KeyName + ": could not be read" }));
            Assert.That(log.Starting("[LoneWolf] unreadable " + KeyName + " could not be read").Count, Is.EqualTo(1));

            // readable again later in the run (a passing I/O error): it loads, the error stays said
            files.FailRead.Clear();
            c.PrepareIdentity();
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.MyId, Is.EqualTo(Id(1)));
            Assert.That(c.KeyUnreadable, Is.EqualTo(""));
            Assert.That(files.Files[KeyPath], Is.EqualTo(good));
        }

        // ---------------------------------------------------------------- a first run (no key file)

        [Test]
        public void WithNoKeyFileANewKeyIsMadeAndUsedOnlyOnceTheRestoreLookUpIsOver()
        {
            var flow = new FakeSceneFlow { Current = SceneNames.Lobby };
            Services.Register<ISceneFlow>(flow);
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Assert.That(c.Status, Is.EqualTo("preparing"));
            Assert.That(c.Keygen, Is.Not.Null, "the key is made on a worker thread");
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup" }), "the restore look-up runs meanwhile");
            Assert.That(restore.LookupBy, Is.SameAs(c));
            Assert.That(c.HasIdentity(), Is.False);
            restore.BusyNow = true;        // (the look-up asks the game's server: busy() until it is answered)
            c.PrepareIdentity();
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup" }), "one key and one look-up at a time");

            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.Keygen, Is.Null, "the worker's key is taken");
            Assert.That(c.Made, Is.Not.Null);
            Assert.That(c.HasIdentity(), Is.False, "not used while the look-up runs (busy)");
            Assert.That(files.Ops, Is.Empty, "nor saved");
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.False);
            Assert.That(restore.Ticks, Is.EqualTo(2), "DeviceRestore.tick every frame");

            restore.BusyNow = false;
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True, "settled once the look-up is over");
            Assert.That(c.Made, Is.Null);
            Assert.That(c.MyId, Is.EqualTo(GStr.Left(GStr.Sha256Text(c.PublicKeyPem()), 32)), "the id: the public text's SHA-256, its first 32 hex digits");
            Assert.That(Cloud.KeyTextOk(c.PublicKeyPem()), Is.True, "its public text is of the one form the engine writes");
            Assert.That(Cloud.KeyTextsStrict, Is.True);
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup", "take_copy", "settled" }));
            Assert.That(restore.SettledId, Is.EqualTo(c.MyId));
            Assert.That(restore.SettledCopy, Is.Not.Null.And.Empty, "no copy: no progress to apply");
            Assert.That(files.Ops, Is.EqualTo(KeySaved), "the key file, saved once (through its .tmp)");
            Assert.That(files.PathsStarting(KeyPath), Is.EqualTo(new[] { KeyPath }), "no .tmp left");
            Assert.That(Ascii(files.Files[KeyPath]), Is.EqualTo(c.Key.SaveToString()), "the private key's text, as CryptoKey.save writes it");
            var again = new CryptoKey();
            Assert.That(again.Load(files, KeyPath), Is.EqualTo(CryptoKey.OK));
            Assert.That(again.SaveToString(true), Is.EqualTo(c.PublicKeyPem()), "the file gives the same key: the same id next run");
            c.RunDeferred();
            Assert.That(flow.LobbyLoads, Is.EqualTo(0), "no progress came back: the lobby is not opened again");

            c.PrepareIdentity();
            c.TickIdentity(0.016);
            Assert.That(c.Keygen, Is.Null, "the key exists: nothing more is made");
            Assert.That(files.Ops, Is.EqualTo(KeySaved), "nor saved again");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void TheLogSaysHowLongTheNewKeyTookAndNothingOfIt()
        {
            // [Unity only] the login shows CREATING... while the key is made: its seconds are in the log (CryptoKey.MadeHow)
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            WaitForTheNewKey(c);
            Assert.That(log.Starting("[LoneWolf] player key made "), Is.Empty, "said by the frame that takes the key, on the main thread");
            for (int i = 0; i < 3; i++)
                c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True);
            List<string> said = log.Starting("[LoneWolf] player key made ");
            Assert.That(said.Count, Is.EqualTo(1), "said once");
            Assert.That(said[0], Does.Match("^print: \\[LoneWolf\\] player key made in [0-9]+\\.[0-9][0-9] s by (the game's own code|the phone's system)$"));
            foreach (string line in log.Lines)
            {
                Assert.That(line, Does.Not.Contain(c.MyId.Substring(0, 8)), "no player ID in the log");
                Assert.That(line, Does.Not.Contain("KEY-----"), "nor a key");
            }

            // the next run loads the key file: nothing was made
            log.Lines.Clear();
            Cloud next = NewCloud(restore);
            next.PrepareIdentity();
            next.TickIdentity(0.016);
            Assert.That(next.MyId, Is.EqualTo(c.MyId));
            Assert.That(log.Starting("[LoneWolf] player key made "), Is.Empty);
        }

        /// A phone's system that makes the RSA key (GCrypto.KeyMaker): golden key n, as Java gives one: PrivateKeyInfo's DER
        /// { 0, { rsaEncryption, NULL }, OCTET STRING { the key file's RSAPrivateKey } }.
        sealed class GoldenMaker : IRsaKeyMaker
        {
            readonly int n;
            public byte[] Given;

            public GoldenMaker(int n)
            {
                this.n = n;
            }

            public byte[] MakePkcs8(int bits)
            {
                string pem = RelayGolden.KeyText("key" + RelayGolden.Number(n) + "_private");
                string body = pem.Substring(pem.IndexOf('\n') + 1);
                byte[] key = Convert.FromBase64String(body.Substring(0, body.IndexOf('-')).Replace("\n", ""));
                byte[] head = RelayGolden.Hex("020100" + "300d06092a864886f70d0101010500" + "0482" + key.Length.ToString("x4", CultureInfo.InvariantCulture));
                var all = new List<byte>(RelayGolden.Hex("3082" + (head.Length + key.Length).ToString("x4", CultureInfo.InvariantCulture)));
                all.AddRange(head);
                all.AddRange(key);
                return Given = all.ToArray();
            }
        }

        [Test]
        public void AFirstRunWhoseKeyThePhonesSystemMadeIsAnAccountLikeEveryOther()
        {
            // [Unity only: an Android phone's KeyPairGenerator] with Godot's own test keys: the key file is the one Godot's
            // CryptoKey.save writes for that key, the player id and the signatures are Godot's, the next run loads it
            IRsaKeyMaker was = GCrypto.KeyMaker;
            try
            {
                foreach (int n in new[] { 1, 2, 3 })
                {
                    Fresh();
                    var maker = new GoldenMaker(n);
                    GCrypto.KeyMaker = maker;
                    string key = "key " + RelayGolden.Number(n);
                    Cloud c = NewCloud(restore);
                    c.PrepareIdentity();
                    WaitForTheNewKey(c);
                    c.TickIdentity(0.016);
                    Assert.That(c.HasIdentity(), Is.True, key);
                    Assert.That(c.MyId, Is.EqualTo(Id(n)), key + ": the player id Godot gives this key");
                    Assert.That(files.Ops, Is.EqualTo(KeySaved), key);
                    Assert.That(files.Files[KeyPath], Is.EqualTo(RelayGolden.SavedKeyFile(n)), key + ": the key file as Godot saves it");
                    Assert.That(files.PathsStarting(""), Is.EqualTo(new[] { KeyPath }), key + ": and it is nowhere else");
                    Assert.That(Array.TrueForAll(maker.Given, b => b == 0), Is.True, key + ": the bytes that brought it are overwritten");
                    foreach (GoldenLine s in RelayGolden.CryptoCases("sign"))
                    {
                        if (s.Get("key") == RelayGolden.Number(n))
                            Assert.That(c.SignText(RelayGolden.TextOf(s, "text_hex")), Is.EqualTo(s.Get("sig_b64")), key + ", " + s);
                    }
                    List<string> said = log.Starting("[LoneWolf] player key made ");
                    Assert.That(said.Count, Is.EqualTo(1), key);
                    Assert.That(said[0], Does.Match("^print: \\[LoneWolf\\] player key made in [0-9]+\\.[0-9][0-9] s by the phone's system$"), key);

                    GCrypto.KeyMaker = null;
                    Cloud next = NewCloud(restore);
                    next.PrepareIdentity();
                    Assert.That(next.MyId, Is.EqualTo(Id(n)), key + ": the next run is the same account");
                }
            }
            finally
            {
                GCrypto.KeyMaker = was;
            }
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ALookUpStillRunningHoldsBackTheFirstKey()
        {
            // _begin_identity: nothing begins while DeviceRestore is busy (a look-up of an earlier begin still
            // runs, the key it waited for dropped: forget_me); the key and the look-up begin once it is over
            restore.BusyNow = true;
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Assert.That(c.Keygen, Is.Null);
            Assert.That(c.Status, Is.EqualTo(""));
            Assert.That(restore.Calls, Is.Empty);
            restore.BusyNow = false;
            c.PrepareIdentity();
            Assert.That(c.Keygen, Is.Not.Null);
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup" }));
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void WithNoRestoreLinkTheNewKeyIsUsedAtOnce()
        {
            // Restore is null until RegisterNet gives the server lane's DeviceRestore: nothing to look up
            Cloud c = NewCloud(null);
            c.PrepareIdentity();
            Assert.That(c.Status, Is.EqualTo("preparing"));
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(files.Ops, Is.EqualTo(KeySaved));
        }

        [Test]
        public void TheKeyFileAFirstRunWritesIsTheOneGodotsCryptoKeySaveWrites()
        {
            // _settle_identity's _key.save(_key_path()): Godot wrote key<n>_saved_file for the same keys
            foreach (int n in new[] { 1, 2, 3 })
            {
                Fresh();
                Cloud c = NewCloud(null);
                c.Made = GoldenKey(n);         // (the worker's key, taken: _tick_identity)
                c.TickIdentity(0.016);
                string key = "key " + RelayGolden.Number(n);
                Assert.That(c.MyId, Is.EqualTo(Id(n)), key);
                Assert.That(files.Ops, Is.EqualTo(KeySaved), key);
                Assert.That(files.Files[KeyPath], Is.EqualTo(RelayGolden.SavedKeyFile(n)), key + ": byte for byte what Godot saves");
                Assert.That(files.PathsStarting(KeyPath), Is.EqualTo(new[] { KeyPath }), key + ": no .tmp left");
                Assert.That(log.Lines, Is.Empty, key);
            }
        }

        // ---------------------------------------------------------------- the key file a first run saves: whole or not there

        /// Not as Godot (Tools/ported_from/gap_keep.txt), which uses a key it could not save for the run: the account the
        /// player buys coins on and plays with was gone at the next start. Here a key that is not on the disk is no identity
        /// yet: nothing is signed (ServerApi says no hello, BUY and the paid rooms are shut: ServerStorageTests), the relay is
        /// not asked, the restore copy waits, and the line says why (StorageGate).
        static void NoIdentityYet(Cloud c, FakeRestoreLink link, string why)
        {
            Assert.That(c.HasIdentity(), Is.False, why + ": no identity while the key is not on the disk");
            Assert.That(c.MyId, Is.EqualTo(""), why);
            Assert.That(c.PublicKeyPem(), Is.EqualTo(""), why);
            Assert.That(c.SignText("anything"), Is.EqualTo(""), why + ": nothing is signed");
            Assert.That(c.Made, Is.Not.Null, why + ": the key waits");
            Assert.That(link.Calls, Is.Empty, why + ": the restore copy waits with it");
            Assert.That(StorageGate.Why, Is.EqualTo("STORAGE IS FULL: FREE SOME SPACE"), why + ": and the game says so");
            Assert.That(CarryOver.Lines(), Is.Empty, why + ": nothing to quarantine: no key file is there");
        }

        [Test]
        public void AKeyThatCannotBeWrittenIsNoIdentityUntilThereIsRoomForIt()
        {
            files.FailWrite.Add(KeyTmp);
            restore.Copy = new GDict();
            Cloud c = NewCloud(restore);
            c.Made = GoldenKey(1);
            c.TickIdentity(0.016);
            NoIdentityYet(c, restore, "a write that fails");
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + KeyTmp }));
            Assert.That(files.Files, Is.Empty, "no key file and no .tmp");
            Assert.That(log.Lines, Is.EqualTo(new[] { CannotSave }));

            // tried again RETRY_S later, not every frame; said once in the log
            for (double t = 0.0; t < StorageGate.RETRY_S - 0.5; t += 0.25)
                c.TickIdentity(0.25);
            c.PrepareIdentity();
            Assert.That(files.Ops.Count, Is.EqualTo(1), "not before its time");
            c.TickIdentity(0.5);
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + KeyTmp, "write " + KeyTmp }), "the next try");
            NoIdentityYet(c, restore, "still full");
            Assert.That(log.Lines, Is.EqualTo(new[] { CannotSave }), "said once");
            Assert.That(c.Keygen, Is.Null, "no other key is made meanwhile: the player keeps the first");

            // there is room again: the same key, on the disk, then everything a first run does
            files.FailWrite.Clear();
            files.Ops.Clear();
            c.TickIdentity(StorageGate.RETRY_S);
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.MyId, Is.EqualTo(Id(1)));
            Assert.That(files.Ops, Is.EqualTo(KeySaved));
            Assert.That(files.Files[KeyPath], Is.EqualTo(RelayGolden.SavedKeyFile(1)));
            Assert.That(restore.Calls, Is.EqualTo(new[] { "take_copy", "settled" }));
            Assert.That(StorageGate.Why, Is.EqualTo(""), "nothing is shut any more");
        }

        [Test]
        public void ADiskThatThrowsIsAsOneThatIsFull()
        {
            // (IFileStore's contract says false; the frame must live through a store that breaks it)
            var broken = new ThrowingStore();
            var c = new Cloud(null, clock, broken, null, null, log) { Restore = restore, Made = GoldenKey(1) };
            Assert.DoesNotThrow(() => c.TickIdentity(0.016));
            NoIdentityYet(c, restore, "a store that throws");
        }

        /// A store whose every change throws.
        sealed class ThrowingStore : IFileStore
        {
            public string Root => "broken";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => false;
            public string ReadText(string userPath) => null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text) => throw new IOException("no space left on device");
            public bool WriteBytes(string userPath, byte[] data) => throw new IOException("no space left on device");
            public bool Rename(string fromUserPath, string toUserPath) => throw new IOException("no space left on device");
            public bool Remove(string userPath) => throw new IOException("no space left on device");
            public string[] List(string userDirPath) => new string[0];
        }

        [Test]
        public void AKeyFileWriteCutShortIsCaughtBeforeItIsTheKeyFile()
        {
            // the .tmp is read back before it is renamed into place: a write cut short (a full disk, the bytes not as
            // written) never becomes a key file that does not load (which the carry-over rules would then keep, with
            // no identity, through the migration window)
            files.CutWrite.Add(KeyTmp);
            Cloud c = NewCloud(restore);
            c.Made = GoldenKey(2);
            c.TickIdentity(0.016);
            NoIdentityYet(c, restore, "a write cut short");
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + KeyTmp, "remove " + KeyTmp }));
            Assert.That(files.Files, Is.Empty, "no key file and no .tmp");
            Assert.That(log.Lines, Is.EqualTo(new[] { CannotSave }));
            files.CutWrite.Clear();
            c.TickIdentity(StorageGate.RETRY_S);
            Assert.That(c.MyId, Is.EqualTo(Id(2)), "the same key once it is whole");
        }

        [Test]
        public void ARenameThatFailsLeavesTheTmpAndNoKeyFile()
        {
            // as game.gd write_json: the whole .tmp stays where the rename failed; it is no key file (the next run
            // is a first run, and DELETE MY DATA's erase_files takes the .tmp with the saves)
            files.FailRename.Add(KeyTmp);
            Cloud c = NewCloud(restore);
            c.Made = GoldenKey(3);
            c.TickIdentity(0.016);
            NoIdentityYet(c, restore, "a rename that fails");
            Assert.That(files.Ops, Is.EqualTo(KeySaved));
            Assert.That(files.Exists(KeyPath), Is.False);
            Assert.That(files.Files[KeyTmp], Is.EqualTo(RelayGolden.SavedKeyFile(3)), "the .tmp holds the whole key file");
            Assert.That(log.Lines, Is.EqualTo(new[] { CannotSave }));
            files.FailRename.Clear();
            c.TickIdentity(StorageGate.RETRY_S);
            Assert.That(c.MyId, Is.EqualTo(Id(3)));
            Assert.That(files.PathsStarting(KeyPath), Is.EqualTo(new[] { KeyPath }), "and the .tmp is the key file now");
        }

        [Test]
        public void AKeyFileThatDoesNotReadBackIsNotKept()
        {
            // written and renamed, and the disk gives something else back (a phone's storage that is failing): the next run would
            // find no account there. What was written goes again: it must not lie there as a key file that does not load
            files.FailRead.Add(KeyPath);
            Cloud c = NewCloud(restore);
            c.Made = GoldenKey(1);
            c.TickIdentity(0.016);
            NoIdentityYet(c, restore, "a key file that does not read back");
            Assert.That(files.Files, Is.Empty, "nothing is left that a start would take for the account");
            files.FailRead.Clear();
            c.TickIdentity(StorageGate.RETRY_S);
            Assert.That(c.MyId, Is.EqualTo(Id(1)));
            Assert.That(files.Files[KeyPath], Is.EqualTo(RelayGolden.SavedKeyFile(1)));
        }

        [Test]
        public void DeleteMyDataForgetsAKeyThatWaitsForRoom()
        {
            files.FailWrite.Add(KeyTmp);
            Cloud c = NewCloud(restore);
            c.Made = GoldenKey(1);
            c.TickIdentity(0.016);
            Assert.That(StorageGate.Why, Is.EqualTo(StorageGate.FULL));
            c.DropStoreKeygen();               // (ForgetMe's first step)
            Assert.That(c.Made, Is.Null);
            Assert.That(StorageGate.Why, Is.EqualTo(""), "no key waits for the disk any more");
            files.FailWrite.Clear();
            files.Ops.Clear();
            c.TickIdentity(StorageGate.RETRY_S);
            Assert.That(files.Ops, Is.Empty, "and it is never written");
            Assert.That(c.HasIdentity(), Is.False);
        }

        // ---------------------------------------------------------------- a key file that does not load is never written over

        /// A build whose migration window has ended makes a new key where a key file does not load, as Godot; Godot writes it
        /// over that file. The file may be the account of a player who paid: it is kept under another name first.
        [Test]
        public void OnceTheWindowHasEndedAKeyFileThatDoesNotLoadIsKeptUnderAnotherNameFirst()
        {
            byte[] bad = Encoding.ASCII.GetBytes("a key file that was cut short\n");
            foreach (bool copied in new[] { true, false })
            {
                Fresh();
                IdentityKeys.MigrationWindowForTests = false;
                clock.UnixTime = 1764950400.25;
                string quarantine = KeyPath + ".unreadable-1764950400250";
                files.Files[KeyPath] = bad;
                if (!copied)
                    files.FailWrite.Add(quarantine);        // (a full phone: the copy could not be made)
                string say = copied ? "its copy was made" : "no copy could be made";
                Cloud c = NewCloud(null);
                c.PrepareIdentity();
                WaitForTheNewKey(c);
                Assert.That(files.Files[KeyPath], Is.EqualTo(bad), say + ": untouched while the new key is made");
                clock.UnixTime = 1764950403.5;
                c.TickIdentity(0.016);
                Assert.That(c.HasIdentity(), Is.True, say + ": a new account, as Godot");
                Assert.That(Ascii(files.Files[KeyPath]), Is.EqualTo(c.Key.SaveToString()), say);
                string aside = KeyPath + ".unreadable-1764950403500";
                Assert.That(files.PathsStarting(KeyPath), Is.EqualTo(copied ? new[] { KeyPath, quarantine, aside } : new[] { KeyPath, aside }), say);
                Assert.That(files.Files[aside], Is.EqualTo(bad), say + ": the old key file, byte for byte, under a copy's name");
                Assert.That(files.Ops.FindAll(op => op.StartsWith("rename " + KeyPath, StringComparison.Ordinal))[0],
                    Is.EqualTo("rename " + KeyPath + " " + aside), say + ": renamed (it needs no room), not copied");
            }
        }

        [Test]
        public void AKeyFileThatCannotBeKeptUnderAnotherNameStaysAndNoNewKeyIsUsed()
        {
            IdentityKeys.MigrationWindowForTests = false;
            byte[] bad = Encoding.ASCII.GetBytes("not a key");
            files.Files[KeyPath] = bad;
            files.FailRename.Add(KeyPath);
            Cloud c = NewCloud(null);
            c.PrepareIdentity();
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.False);
            Assert.That(files.Files[KeyPath], Is.EqualTo(bad), "never written over");
            Assert.That(StorageGate.Why, Is.EqualTo(StorageGate.FULL));
            files.FailRename.Clear();
            c.TickIdentity(StorageGate.RETRY_S);
            Assert.That(c.HasIdentity(), Is.True, "once it can: the new account");
        }

        /// A key file that is there and cannot be read now is no broken one: the account may come back at the next ask, so
        /// no key is made in its place, window or not (as for a key store that could not be asked: IdentityKeys.Load).
        [Test]
        public void AKeyFileThatCannotBeReadNowGetsNoNewKeyWindowOrNot()
        {
            foreach (bool window in new[] { true, false })
            {
                Fresh();
                IdentityKeys.MigrationWindowForTests = window;
                byte[] good = RelayGolden.SavedKeyFile(1);
                files.Files[KeyPath] = good;
                files.FailRead.Add(KeyPath);
                Cloud c = NewCloud(restore);
                for (int i = 0; i < 5; i++)
                {
                    c.PrepareIdentity();
                    c.TickIdentity(1.0);
                }
                string say = window ? "in the window" : "after it";
                Assert.That(c.HasIdentity() || c.Keygen != null || c.Made != null, Is.False, say);
                Assert.That(restore.Calls, Is.Empty, say + ": not a first run");
                Assert.That(files.Files[KeyPath], Is.EqualTo(good), say);
                Assert.That(StorageGate.Why, Is.EqualTo("YOUR SAVED DATA COULD NOT BE READ; NOTHING WAS CHANGED"), say + ": why BUY and the paid rooms are shut");
                files.FailRead.Clear();
                c.PrepareIdentity();
                Assert.That(c.MyId, Is.EqualTo(Id(1)), say + ": the account, once it reads");
                Assert.That(StorageGate.Why, Is.EqualTo(""), say);
            }
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ATmpLeftByARunStoppedWhileItSavedIsNoKeyFile()
        {
            // a .tmp cut short (the app killed while it saved) and no key file: a first run, nothing quarantined;
            // the new key's file is written over the .tmp and renamed into place
            byte[] cut = RelayGolden.SavedKeyFile(2);
            Array.Resize(ref cut, cut.Length / 2);
            files.Files[KeyTmp] = cut;
            Cloud c = NewCloud(null);
            c.PrepareIdentity();
            Assert.That(c.Keygen, Is.Not.Null, "a first run: a new key is begun");
            Assert.That(c.Status, Is.EqualTo("preparing"));
            Assert.That(CarryOver.Lines(), Is.Empty, "a .tmp is not the key file: nothing to quarantine");
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(files.Ops, Is.EqualTo(KeySaved));
            Assert.That(files.PathsStarting(KeyPath), Is.EqualTo(new[] { KeyPath }));
            Assert.That(Ascii(files.Files[KeyPath]), Is.EqualTo(c.Key.SaveToString()));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AKeyFileThatAppearsWhileTheNewKeyIsMadeIsNeverWrittenOver()
        {
            // no build writes one meanwhile; were one there, it is the account: the new key is dropped
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup" }));
            byte[] theirs = RelayGolden.SavedKeyFile(2);
            files.Files[KeyPath] = theirs;
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.MyId, Is.EqualTo(Id(2)), "the file's key is used");
            Assert.That(files.Files[KeyPath], Is.EqualTo(theirs), "and never written over");
            Assert.That(files.Ops, Is.Empty);
            Assert.That(c.Made, Is.Null, "the new key is dropped");
            Assert.That(restore.Calls, Is.EqualTo(new[] { "begin_lookup" }), "no copy taken, nothing settled: not a first run after all");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AKeyThatCouldNotBeMadeIsBegunAgainOnTheNextAsk()
        {
            // Godot's generate_rsa gives null where it fails (the next _begin_identity begins again); the system's
            // library may throw instead: the task ends without a key, the frame logs why
            Cloud c = NewCloud(null);
            c.Status = "preparing";
            c.Keygen = Task.FromException(new InvalidOperationException("no random numbers"));
            c.TickIdentity(0.016);
            Assert.That(c.Keygen, Is.Null);
            Assert.That(c.Made, Is.Null);
            Assert.That(c.HasIdentity(), Is.False);
            Assert.That(log.Lines, Has.Some.Contains("no random numbers"), "the failure is logged");
            Assert.That(files.Ops, Is.Empty);
            c.PrepareIdentity();
            WaitForTheNewKey(c);
            c.TickIdentity(0.016);
            Assert.That(c.HasIdentity(), Is.True, "the next ask made one");
        }

        // ---------------------------------------------------------------- a restore copy (DeviceRestore)

        [Test]
        public void ARestoreCopyGivesTheProfileItsProgressAsCloudGdDoes()
        {
            var guard = new Guard("0123456789abcdef", "", new List<string>(), clock, log);
            var game = new GameState(files, clock, guard, log);
            GDict profile;
            try
            {
                game.LoadAll();
                profile = game.Profile;
            }
            catch (NotImplementedException e)
            {
                // (GameState's profile, data STEP 1e, is merged: a stub of it here again is a failure)
                Assert.Fail("the data lane's GameState profile (data STEP 1e: DeviceRestore.apply writes into it) is a stub again: " +
                            (e.TargetSite != null ? e.TargetSite.DeclaringType?.Name + "." + e.TargetSite.Name : e.Message));
                return;
            }
            var flow = new FakeSceneFlow { Current = SceneNames.Lobby };
            Services.Register<ISceneFlow>(flow);
            foreach (bool guestOk in new[] { false, true })
            {
                profile["guest_ok"] = guestOk;
                profile["xp"] = guestOk ? 9000L : 0L;       // (a made one that has played more than the copy says)
                var copy = new GDict { ["name"] = "WOLFIE", ["outfit"] = "default", ["xp"] = 4321L, ["matches"] = 12L };
                var link = new FakeRestoreLink { Copy = copy };
                files.Files.Remove(KeyPath);
                Cloud c = NewCloud(link, game);
                c.Made = GoldenKey(1);
                c.TickIdentity(0.016);
                string when = guestOk ? "a profile the login made (guest_ok)" : "a new install's profile";
                Assert.That(link.Calls, Is.EqualTo(new[] { "take_copy", "apply", "settled" }), when);
                Assert.That(link.AppliedFields, Is.SameAs(copy), when);
                Assert.That(link.AppliedProfile, Is.SameAs(game.Profile), when + ": Game.profile");
                Assert.That(link.AppliedLook, Is.EqualTo(!guestOk), when + ": the name and the look only while the login has not made the profile");
                Assert.That(link.SettledId, Is.EqualTo(Id(1)), when);
                Assert.That(link.SettledCopy, Is.SameAs(copy), when);
                Assert.That(files.Files[KeyPath], Is.EqualTo(RelayGolden.SavedKeyFile(1)), when + ": the key file");
                int lobbies = flow.LobbyLoads;
                c.RunDeferred();
                Assert.That(flow.LobbyLoads, Is.EqualTo(lobbies + 1), when + ": progress came back: the lobby on screen opens again");
            }
        }

        /// Not as in Godot, which gives a made profile (guest_ok) the numbers alone: there a name typed while the look-up was
        /// on its way took the place of the player's own, and the next copy saved it over his. The fuller of the two keeps its
        /// name and look (GameState.PlayedMore).
        [TestCase(false, 0L, 0L, true, TestName = "TheCopysNameAndLook_OnAProfileNotMadeYet")]
        [TestCase(true, 0L, 0L, true, TestName = "TheCopysNameAndLook_OnOneMadeWhileTheAnswerWasOnItsWay")]
        [TestCase(true, 640L, 2L, true, TestName = "TheCopysNameAndLook_OnOneThatHasPlayedLess")]
        [TestCase(true, 4321L, 11L, true, TestName = "TheCopysNameAndLook_OnOneWithTheSameXpAndFewerMatches")]
        [TestCase(true, 4321L, 12L, false, TestName = "TheProfilesOwnNameAndLook_WhenTheCopyIsItsOwn")]
        [TestCase(true, 5000L, 11L, false, TestName = "TheProfilesOwnNameAndLook_WhenItHasPlayedMore")]
        public void TheFullerOneKeepsItsNameAndLook(bool guestOk, long xp, long matches, bool copys)
        {
            var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.LoadAll();
            game.Profile["guest_ok"] = guestOk;
            game.Profile["xp"] = xp;
            game.Profile["matches"] = matches;
            var link = new FakeRestoreLink { Copy = new GDict { ["name"] = "WOLFIE", ["outfit"] = "wolf", ["xp"] = 4321L, ["matches"] = 12L } };
            Cloud c = NewCloud(link, game);
            c.Made = GoldenKey(1);
            c.TickIdentity(0.016);
            Assert.That(link.Calls, Is.EqualTo(new[] { "take_copy", "apply", "settled" }));
            Assert.That(link.AppliedLook, Is.EqualTo(copys));
        }

        [Test]
        public void ProgressBackOpensTheLobbyAgainOnlyWhenItIsOnScreenAndOnlyAfterTheFrame()
        {
            Cloud c = NewCloud(null);
            c.ProgressBack();
            c.RunDeferred();               // no scene flow (a Cloud outside the app: not in the tree): nothing
            var flow = new FakeSceneFlow { Current = SceneNames.Arena };
            Services.Register<ISceneFlow>(flow);
            c.ProgressBack();
            c.RunDeferred();
            Assert.That(flow.LobbyLoads, Is.EqualTo(0), "the arena: nothing");
            flow.Current = SceneNames.Lobby;
            c.ProgressBack();
            Assert.That(flow.LobbyLoads, Is.EqualTo(0), "call_deferred: not in the middle of the frame");
            c.RunDeferred();
            Assert.That(flow.LobbyLoads, Is.EqualTo(1));
            c.RunDeferred();
            Assert.That(flow.LobbyLoads, Is.EqualTo(1), "once");
        }

        [Test]
        public void DeferredCallsRunInOrderWithTheOnesTheyDeferAndAFailureIsLogged()
        {
            // Godot's message queue: a call deferred while the queue runs runs in the same flush; an error in one
            // call does not stop the others
            Cloud c = NewCloud(null);
            var ran = new List<string>();
            c.CallDeferred(() => ran.Add("a"));
            c.CallDeferred(() =>
            {
                ran.Add("b");
                c.CallDeferred(() => ran.Add("d"));
            });
            c.CallDeferred(() => throw new InvalidOperationException("broken"));
            c.CallDeferred(() => ran.Add("c"));
            Assert.That(ran, Is.Empty);
            c.RunDeferred();
            Assert.That(ran, Is.EqualTo(new[] { "a", "b", "c", "d" }));
            Assert.That(log.Lines, Has.Some.Contains("broken"));
            c.RunDeferred();
            Assert.That(ran.Count, Is.EqualTo(4), "each runs once");
        }

        // ---------------------------------------------------------------- the reverse golden (PLAN 2.5g)

        [Test]
        public void GodotReadsTheKeyFileThisCodeWroteAsTheSameAccount()
        {
            // from_unity/net_identity_key.txt: the key file a first run of this code saved (CloudIdentityGoldenMaker:
            // a key of its own making); read_by_godot.txt: what Godot 4.7.2's cloud.gd at the pin made of that file
            // (read_from_unity.gd: prepare_identity, so _begin_identity's file_exists and CryptoKey.load)
            byte[] written = RelayGolden.AfterTestKeyLine(Path.Combine(RelayGolden.FromUnityDir, RelayGolden.FromUnityKeyFile));
            Assert.That(RelayGolden.ReadByGodot("meta")[0].Get("pin"), Is.EqualTo(RelayGolden.Pin), "read at the pin");
            GoldenLine godot = RelayGolden.ReadByGodot("read")[0];
            Assert.That(godot.Get("file"), Is.EqualTo(RelayGolden.FromUnityKeyFile));
            Assert.That(godot.Get("size"), Is.EqualTo(RelayGolden.Number(written.Length)));
            Assert.That(godot.Get("file_sha256"), Is.EqualTo(Sha256Hex(written)), "Godot read this file, byte for byte");
            Assert.That(godot.Get("has_identity"), Is.EqualTo("true"), "Godot loads it as this phone's key");
            Assert.That(godot.Get("made_new_key"), Is.EqualTo("false"), "and begins no new key");
            Assert.That(godot.Get("text_ok"), Is.EqualTo("true"), "its public text is of the one form the engine writes");

            files.Files[KeyPath] = written;
            Cloud c = NewCloud(restore);
            c.PrepareIdentity();
            Assert.That(c.HasIdentity(), Is.True);
            Assert.That(c.MyId, Is.EqualTo(godot.Get("id")), "the same player id in both games");
            Assert.That(RelayGolden.HexOf(Encoding.UTF8.GetBytes(c.PublicKeyPem())), Is.EqualTo(godot.Get("public_text_hex")));
            Assert.That(c.SignText("anything"), Is.EqualTo(godot.Get("sign_anything")), "the same signatures");

            // ... and that file is what this code saves for that key, byte for byte
            Fresh();
            var key = new CryptoKey();
            Assert.That(key.LoadFromString(Encoding.UTF8.GetString(written)), Is.EqualTo(CryptoKey.OK));
            Cloud first = NewCloud(null);
            first.Made = key;
            first.TickIdentity(0.016);
            Assert.That(files.Files[KeyPath], Is.EqualTo(written));
        }

        // ---------------------------------------------------------------- the rest of the identity block

        [Test]
        public void ACloudBeforeItsKeyExistsAsGodots()
        {
            GoldenLine g = RelayGolden.CryptoCases("no_key")[0];
            Cloud c = NewCloud(restore);
            Assert.That(c.SignText("anything"), Is.EqualTo(g.Get("sign_text")));
            Assert.That(c.HasIdentity() ? "true" : "false", Is.EqualTo(g.Get("has_identity")));
            Assert.That(c.PublicKeyPem(), Is.EqualTo(g.Get("public_key_pem")));
            Assert.That(c.MyId, Is.EqualTo(g.Get("my_id")));
        }

        [Test]
        public void KeyTextOkAndVerifySignedGiveGodotsAnswers()
        {
            // make_crypto.gd's "text" cases (key_text_ok strict and as builds up to 1.11.0 took texts, and
            // verify_signed with key 1's signature of "anything") and its "verify_signed" cases
            var failures = new List<string>();
            int cases = 0;
            files.Files[KeyPath] = RelayGolden.SavedKeyFile(1);
            Cloud one = NewCloud(null);
            one.PrepareIdentity();
            string sig = one.SignText("anything");
            foreach (GoldenLine t in RelayGolden.CryptoCases("text"))
            {
                cases++;
                string text = RelayGolden.TextOf(t, "text_hex");
                Cloud.KeyTextsStrict = true;
                Check(failures, t, "ok", Cloud.KeyTextOk(text));
                Check(failures, t, "verify_signed", Cloud.VerifySigned(text, "anything", sig));
                Cloud.KeyTextsStrict = false;
                Check(failures, t, "ok_loose", Cloud.KeyTextOk(text));
            }
            foreach (GoldenLine v in RelayGolden.CryptoCases("verify_signed"))
            {
                cases++;
                Cloud.KeyTextsStrict = v.Get("strict") == "true";
                Check(failures, v, "ok", Cloud.VerifySigned(RelayGolden.TextOf(v, "pk_text_hex"), RelayGolden.TextOf(v, "text_hex"),
                    RelayGolden.TextOf(v, "sig_text_hex")));
            }
            Cloud.KeyTextsStrict = true;
            Assert.That(cases, Is.EqualTo(51 + 25));
            Assert.That(failures, Is.Empty, failures.Count + " of " + cases + " cases differ from Godot:\n" + string.Join("\n", failures));
        }

        static void Check(List<string> failures, GoldenLine c, string field, bool got)
        {
            string want = c.Get(field);
            if (want != (got ? "true" : "false"))
                failures.Add(c + ": " + field + " " + (got ? "true" : "false") + ", Godot " + (want ?? "(none)"));
        }

        [Test]
        public void AnOwnKeyOfAnotherFormMakesKeyTextsLoose()
        {
            // _use_key: never stricter than this phone's own key (no build makes such a key: a 1024-bit one here)
            CryptoKey small = GCrypto.GenerateRsa(1024);
            Assert.That(small, Is.Not.Null);
            Cloud c = NewCloud(null);
            c.UseKey(small);
            Assert.That(Cloud.KeyTextsStrict, Is.False);
            Assert.That(c.MyId, Is.EqualTo(GStr.Left(GStr.Sha256Text(small.SaveToString(true)), 32)));
            Assert.That(Cloud.KeyTextOk(c.PublicKeyPem()), Is.True, "its own text is taken then");
        }

        [Test]
        public void UnixMsIsTheWallClockInMilliseconds()
        {
            Cloud c = NewCloud(null);
            clock.UnixTime = 1764950400.1239;
            Assert.That(c.UnixMs(), Is.EqualTo(1764950400123L), "int(Time.get_unix_time_from_system() * 1000.0)");
        }

        [Test]
        public void InMatchNowIsASessionOrAnAllHumanMatch()
        {
            Cloud c = NewCloud(null);
            Assert.That(c.InMatchNow(), Is.False);
            c.InSession = true;
            Assert.That(c.InMatchNow(), Is.True);
            c.InSession = false;
            c.SessionMulti = true;
            Assert.That(c.InMatchNow(), Is.True);
            ICloudLink link = c;
            Assert.That(link.InMatchNow(), Is.True, "ICloudLink's (ServerApi, DeviceRestore)");
        }
    }

    /// _key_path's role (LW_NET_ROLE): read only where Godot reads it, never in a player build, so not for the IL2CPP
    /// golden runner (no Golden category).
    public class CloudKeyPathTests
    {
        [Test]
        public void TheKeyFileIsTheGamesOrARolesOwnInLocalRuns()
        {
            string was = Environment.GetEnvironmentVariable("LW_NET_ROLE");
            try
            {
                Environment.SetEnvironmentVariable("LW_NET_ROLE", null);
                Assert.That(Cloud.KeyPath(), Is.EqualTo("user://net_identity.key"));
                Environment.SetEnvironmentVariable("LW_NET_ROLE", "host");
                Assert.That(Cloud.KeyPath(), Is.EqualTo("user://net_identity_host.key"), "local test runs share one data folder");
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_NET_ROLE", was);
            }
        }
    }

    /// Makes the reverse golden's input (PLAN 2.5g), only when asked for by name with WA_MAKE_GOLDENS=relay: a
    /// first run of Cloud.Identity with a key of its own making (a TEST KEY: no account ever uses it) saves its key
    /// file, which goes to Goldens/Relay/from_unity/net_identity_key.txt after the TEST KEY line. Then
    /// read_from_unity.gd (Godot) reads it and writes read_by_godot.txt, and CloudIdentityTests compares. It writes
    /// into the Goldens folder: not a golden suite, never run on the phone.
    public class CloudIdentityGoldenMaker
    {
        [Test, Explicit("writes Goldens/Relay/from_unity/net_identity_key.txt (WA_MAKE_GOLDENS=relay)")]
        public void MakeTheKeyFileForGodotToRead()
        {
            if (Environment.GetEnvironmentVariable("WA_MAKE_GOLDENS") != "relay")
                Assert.Ignore("WA_MAKE_GOLDENS=relay makes the reverse golden's key file");
            Services.Reset();
            CarryOver.ResetForTests();
            try
            {
                var files = new MemoryFileStore();
                var c = new Cloud(null, new FakeClock(), files, null, null, new RecordingLog()) { Restore = new FakeRestoreLink() };
                c.PrepareIdentity();
                Assert.That(c.Keygen, Is.Not.Null, "a first run: a new key");
                Assert.That(c.Keygen.Wait(TimeSpan.FromSeconds(120)), Is.True);
                c.TickIdentity(0.016);
                Assert.That(c.HasIdentity(), Is.True);
                Assert.That(Cloud.KeyTextOk(c.PublicKeyPem()), Is.True);
                byte[] head = Encoding.ASCII.GetBytes(RelayGolden.TestKeyLine);
                byte[] key = files.Files[Cloud.KeyPath()];
                var all = new byte[head.Length + key.Length];
                Buffer.BlockCopy(head, 0, all, 0, head.Length);
                Buffer.BlockCopy(key, 0, all, head.Length, key.Length);
                Directory.CreateDirectory(RelayGolden.FromUnityDir);
                File.WriteAllBytes(Path.Combine(RelayGolden.FromUnityDir, RelayGolden.FromUnityKeyFile), all);
                TestContext.WriteLine("wrote from_unity/" + RelayGolden.FromUnityKeyFile + ": player id " + c.MyId);
            }
            finally
            {
                Services.Reset();
                CarryOver.ResetForTests();
            }
        }
    }
}
