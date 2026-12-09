// Godot's CryptoKey in C# (STEP 1c): load_from_string, load, save_to_string and is_public_only as Godot 4.7.2 gave
// them at the pin (Goldens/Crypto, made by make_crypto.gd): every golden key loads and gives the same public text
// and so the same player id (cloud.gd _use_key), the key files CryptoKey.save wrote load, and a CryptoKey answers
// a second load, a wrong loader and a missing file the way Godot's does.
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Crypto.Tests
{
    [Category("Golden")]
    public class CryptoKeyTests
    {
        const string KeyPath = "user://net_identity.key";

        static string Key(int n, string part) => CryptoGoldens.KeyText("key" + CryptoGoldens.Number(n) + "_" + part);

        static int KeyNumber(GoldenCase c) => int.Parse(c.Get("key"), CultureInfo.InvariantCulture);

        /// <summary>cloud.gd _use_key: my_id = the public text's SHA-256 (sha256_text), its first 32 hex digits.</summary>
        internal static string IdOf(string publicText)
        {
            using (SHA256 sha = SHA256.Create())
                return CryptoGoldens.HexOf(sha.ComputeHash(Encoding.UTF8.GetBytes(publicText))).Substring(0, 32);
        }

        static string Err(int err) => CryptoGoldens.Number(err);

        static string Bool(bool b) => b ? "true" : "false";

        [TearDown]
        public void ForgetServices() => Services.Reset();

        [Test]
        public void EveryGoldenKeyLoadsAndGivesGodotsTextsAndPlayerId()
        {
            foreach (GoldenCase c in CryptoGoldens.Cases("key"))
            {
                int n = KeyNumber(c);
                var key = new CryptoKey();
                Assert.That(key.LoadFromString(Key(n, "private")), Is.EqualTo(CryptoKey.OK), c.ToString());
                Assert.That(key.IsPublicOnly(), Is.False);
                string pk = key.SaveToString(true);
                Assert.That(pk, Is.EqualTo(Key(n, "public")), c + ": the public text");
                Assert.That(key.SaveToString(), Is.EqualTo(Key(n, "private")), c + ": the private text");
                Assert.That(IdOf(pk), Is.EqualTo(c.Get("id")), c + ": the player id");
                // another player's key, as verify_signed and the room code load it: the public text only
                var pub = new CryptoKey();
                Assert.That(pub.LoadFromString(pk, true), Is.EqualTo(CryptoKey.OK));
                Assert.That(pub.IsPublicOnly(), Is.True);
                Assert.That(pub.SaveToString(true), Is.EqualTo(pk));
                Assert.That(pub.SaveToString(false), Is.EqualTo(""), "a public key has no private text");
            }
        }

        [Test]
        public void CryptoKeysLoadAsGodotsDo()
        {
            // a new CryptoKey is public only and empty; a failed load leaves is_public_only as it was; a CryptoKey
            // that holds a key takes no other, and mbedtls frees the one it held on its way out
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("load");
            foreach (GoldenCase c in all)
            {
                var key = new CryptoKey();
                string text = "";
                if (c.Has("first_err"))
                {
                    Check(failures, c, "first_err", Err(key.LoadFromString(Key(1, "private"))));
                    text = Key(KeyNumber(c), "private");
                    Check(failures, c, "err", Err(key.LoadFromString(text)));
                }
                else if (c.Has("as_public_only"))
                {
                    text = Key(KeyNumber(c), c.Name.StartsWith("the private text", System.StringComparison.Ordinal) ? "private" : "public");
                    Check(failures, c, "err", Err(key.LoadFromString(text, c.Get("as_public_only") == "true")));
                }
                Check(failures, c, "public_only", Bool(key.IsPublicOnly()));
                CheckText(failures, c, "saves_public", key.SaveToString(true), text);
                if (c.Has("saves_private"))
                    CheckText(failures, c, "saves_private", key.SaveToString(false), text);
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void KeyFilesLoadAsCryptoKeyLoadReadsThem()
        {
            // (cloud.gd _begin_identity: saved.load(_key_path())): the file's bytes and a 0 byte, to the loader;
            // no file: ERR_INVALID_PARAMETER ("Cannot open CryptoKeyMbedTLS file"), and nothing changes
            var files = new MemoryFiles();
            Services.Register<IFileStore>(files);
            var failures = new List<string>();
            int count = 0;
            foreach (string kind in new[] { "key_file", "key_file_public" })
            {
                foreach (GoldenCase c in CryptoGoldens.Cases(kind))
                {
                    count++;
                    files.Clear();
                    if (c.Has("bytes_hex"))
                        files.WriteBytes(KeyPath, CryptoGoldens.Hex(c.Get("bytes_hex")));
                    var key = new CryptoKey();
                    int err = key.Load(KeyPath, kind == "key_file_public");
                    Check(failures, c, "err", Err(err));
                    if (err == CryptoKey.OK)
                    {
                        string pk = key.SaveToString(true);
                        CheckText(failures, c, "saves_public", pk, "");
                        if (c.Has("id"))
                            Check(failures, c, "id", IdOf(pk));
                    }
                    else
                    {
                        Check(failures, c, "public_only after a failed load", Bool(key.IsPublicOnly()), "true");
                    }
                }
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(17));
            CryptoGoldens.AssertNone(failures, count);
        }

        [Test]
        public void TheKeyFilesGodotSavedLoadWithTheirIds()
        {
            // key<n>_saved_file.txt: the bytes CryptoKey.save wrote, as _settle_identity saves net_identity.key
            var files = new MemoryFiles();
            Services.Register<IFileStore>(files);
            foreach (GoldenCase c in CryptoGoldens.Cases("key"))
            {
                int n = KeyNumber(c);
                byte[] saved = CryptoGoldens.KeyFileBytes("key" + CryptoGoldens.Number(n) + "_saved_file.txt");
                files.WriteBytes(KeyPath, saved);
                var key = new CryptoKey();
                Assert.That(key.Load(KeyPath), Is.EqualTo(CryptoKey.OK), c.ToString());
                Assert.That(key.IsPublicOnly(), Is.False);
                Assert.That(IdOf(key.SaveToString(true)), Is.EqualTo(c.Get("id")), c + ": the player id");
                Assert.That(Encoding.UTF8.GetBytes(key.SaveToString()), Is.EqualTo(saved), c + ": written again, the same bytes");
                Assert.That(CryptoGoldens.Number(saved.Length), Is.EqualTo(c.Get("saved_size")));
            }
        }

        [Test]
        public void LoadLeavesTheBytesTheFileStoreGaveAsTheyWere()
        {
            // Godot zeroizes only the buffer it read the file into (CryptoKeyMbedTLS::load: mbedtls_platform_zeroize
            // of its own `out`). The array IFileStore.ReadBytes gives may be the store's own (a store that keeps its
            // files in memory): a Load that cleared it would wipe the account key's bytes there, and the next Load
            // of net_identity.key would fail and quarantine a good key (PLAN 2.5b). A load that works, one that
            // fails, again and again: the store's bytes stay as they were.
            var files = new MemoryFiles(shared: true);
            Services.Register<IFileStore>(files);
            const string BadPath = "user://net_identity_bad.key";
            byte[] good = CryptoGoldens.KeyFileBytes("key1_saved_file.txt");
            byte[] bad = Encoding.UTF8.GetBytes("-----BEGIN RSA PRIVATE KEY-----\n!!!!\n-----END RSA PRIVATE KEY-----\n");
            files.WriteBytes(KeyPath, good);
            files.WriteBytes(BadPath, bad);
            Assert.That(files.ReadBytes(KeyPath), Is.SameAs(files.Stored(KeyPath)), "the store hands out its own array");
            string id = CryptoGoldens.Cases("key")[0].Get("id");
            for (int round = 1; round <= 3; round++)
            {
                string when = "load " + CryptoGoldens.Number(round);
                var key = new CryptoKey();
                Assert.That(key.Load(KeyPath), Is.EqualTo(CryptoKey.OK), when);
                Assert.That(IdOf(key.SaveToString(true)), Is.EqualTo(id), when + ": the player id");
                Assert.That(files.Stored(KeyPath), Is.EqualTo(good), when + ": the store's bytes of the key file after a load that worked");
                Assert.That(new CryptoKey().Load(BadPath), Is.EqualTo(CryptoKey.FAILED), when + " of the bad file");
                Assert.That(files.Stored(BadPath), Is.EqualTo(bad), when + ": the store's bytes of the bad file after a load that failed");
                Assert.That(new CryptoKey().Load(KeyPath, true), Is.EqualTo(CryptoKey.FAILED), when + " as a public key");
                Assert.That(files.Stored(KeyPath), Is.EqualTo(good), when + ": the store's bytes after the public loader refused them");
            }
        }

        [Test]
        public void LoadWithoutAFileStoreOrAPathIsAFileThatCannotBeOpened()
        {
            Assert.That(new CryptoKey().Load(KeyPath), Is.EqualTo(CryptoKey.ERR_INVALID_PARAMETER), "no IFileStore registered");
            Services.Register<IFileStore>(new MemoryFiles());
            Assert.That(new CryptoKey().Load(null), Is.EqualTo(CryptoKey.ERR_INVALID_PARAMETER));
            Assert.That(new CryptoKey().Load(""), Is.EqualTo(CryptoKey.ERR_INVALID_PARAMETER));
        }

        [Test]
        public void LoadThroughAGivenFileStoreReadsThatStoreOnly()
        {
            // Cloud reads its key file through the IFileStore it was given (cloud.gd _begin_identity:
            // saved.load(_key_path())), whatever store Services holds: the same file, the same answers as Load(path)
            var given = new MemoryFiles();
            Assert.That(given.WriteBytes(KeyPath, CryptoGoldens.KeyFileBytes("key1_saved_file.txt")), Is.True);
            Services.Register<IFileStore>(new MemoryFiles());       // (another store, without the file)
            var key = new CryptoKey();
            Assert.That(key.Load(given, KeyPath), Is.EqualTo(CryptoKey.OK));
            Assert.That(key.IsPublicOnly(), Is.False);
            Assert.That(key.SaveToString(true), Is.EqualTo(Key(1, "public")));
            Assert.That(key.LoadError, Is.EqualTo(""));
            Assert.That(new CryptoKey().Load(KeyPath), Is.EqualTo(CryptoKey.ERR_INVALID_PARAMETER), "Services' store has no such file");
            var none = new CryptoKey();
            Assert.That(none.Load((IFileStore)null, KeyPath), Is.EqualTo(CryptoKey.ERR_INVALID_PARAMETER), "no store");
            Assert.That(none.LoadError, Is.EqualTo("no file"));
            Assert.That(new CryptoKey().Load(given, "user://none.key"), Is.EqualTo(CryptoKey.ERR_INVALID_PARAMETER), "no such file");
            Assert.That(new CryptoKey().Load(given, KeyPath, true), Is.EqualTo(CryptoKey.FAILED), "a private key's file as a public key");
        }

        [Test]
        public void ACryptoKeyThatHoldsAKeyAnswersAnotherLoadAsGodotsDoes()
        {
            // (Godot does not reset the mbedtls context it parses into) a CryptoKey holding key 1, loaded again:
            // the load fails; whether the key stays or is freed (and the CryptoKey then takes key 3) depends on how
            // far mbedtls got before mbedtls_pk_setup refused the context
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("reload");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(7));
            foreach (GoldenCase c in all)
            {
                var key = new CryptoKey();
                Check(failures, c, "first_err", Err(key.LoadFromString(Key(1, "private"))));
                string text = CryptoGoldens.TextOf(c, "text_hex");
                Check(failures, c, "err", Err(key.LoadFromString(text, c.Get("as_public_only") == "true")));
                Check(failures, c, "public_only", Bool(key.IsPublicOnly()));
                CheckText(failures, c, "saves_public", key.SaveToString(true), text);
                string third = Key(3, "private");
                Check(failures, c, "then_err", Err(key.LoadFromString(third)));
                CheckText(failures, c, "then_saves_public", key.SaveToString(true), third);
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        static void Check(List<string> failures, GoldenCase c, string field, string got, string want = null)
        {
            want = want ?? c.Get(field);
            if (want == null)
                failures.Add(c + ": no field " + field);
            else if (want != got)
                failures.Add(c + ": " + field + " " + got + ", Godot " + want);
        }

        static void CheckText(List<string> failures, GoldenCase c, string field, string got, string input)
        {
            string want = CryptoGoldens.Expected(c, field, input);
            if (want == null)
                failures.Add(c + ": no field " + field);
            else if (want != got)
                failures.Add(c + ": " + field + " is " + (got.Length > 60 ? got.Substring(0, 60) + "..." : got) + ", Godot wrote "
                    + (want.Length > 60 ? want.Substring(0, 60) + "..." : want));
        }
    }

    /// <summary>user:// files in memory (an IFileStore for tests). ReadBytes gives a copy, or with `shared` the
    /// stored array itself, as a store that keeps its files in memory might (IFileStore's contract does not say
    /// that the caller owns the array).</summary>
    internal sealed class MemoryFiles : IFileStore
    {
        readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(System.StringComparer.Ordinal);
        readonly bool shared;

        internal MemoryFiles(bool shared = false)
        {
            this.shared = shared;
        }

        public void Clear() => files.Clear();

        /// <summary>The stored array itself (what a shared ReadBytes hands out).</summary>
        internal byte[] Stored(string userPath) => files.TryGetValue(userPath, out byte[] b) ? b : null;

        public string Root => "mem";
        public string Abs(string userPath) => Root + "/" + userPath.Substring("user://".Length);
        public bool Exists(string userPath) => files.ContainsKey(userPath);
        public string ReadText(string userPath) => files.TryGetValue(userPath, out byte[] b) ? Encoding.UTF8.GetString(b) : null;

        public byte[] ReadBytes(string userPath)
        {
            if (!files.TryGetValue(userPath, out byte[] b))
                return null;
            return shared ? b : (byte[])b.Clone();
        }
        public bool WriteText(string userPath, string text) => WriteBytes(userPath, Encoding.UTF8.GetBytes(text));

        public bool WriteBytes(string userPath, byte[] data)
        {
            files[userPath] = (byte[])data.Clone();
            return true;
        }

        public bool Rename(string fromUserPath, string toUserPath)
        {
            if (!files.TryGetValue(fromUserPath, out byte[] b))
                return false;
            files.Remove(fromUserPath);
            files[toUserPath] = b;
            return true;
        }

        public bool Remove(string userPath) => files.Remove(userPath);

        public string[] List(string userDirPath)
        {
            var names = new List<string>();
            foreach (string path in files.Keys)
            {
                if (path.StartsWith(userDirPath, System.StringComparison.Ordinal))
                    names.Add(path.Substring(userDirPath.Length).TrimStart('/'));
            }
            names.Sort(System.StringComparer.Ordinal);
            return names.ToArray();
        }
    }
}
