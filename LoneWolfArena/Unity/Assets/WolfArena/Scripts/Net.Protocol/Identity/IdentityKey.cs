// Assets/WolfArena/Scripts/Net.Protocol/Identity/IdentityKey.cs (the usec lane): the account key and where it is kept,
// assembly WolfArena.Net.Protocol (engine-free). Every account so far keeps its key in a file, user://net_identity.key
// (Godot's CryptoKey.save of the private key: Cloud.Identity; every account the Godot game carries over keeps it so). A
// new account may keep it in the phone's key store instead (Android Keystore, through WolfArena.Net's AndroidKeys, while
// IdentityKeys' switch is on): the key is made there, signs and decrypts there, and never leaves it (it cannot be
// exported, and no copy of the app's files carries it). Cloud signs and decrypts with IIdentityKey.Key either way (a key
// store's key is a CryptoKey.Held), so nothing the game's server, the relay or another phone sees changes: the same
// RSASSA-PKCS1-v1_5 / SHA-256 signatures (what wa-api checks), the same RSAES-PKCS1-v1_5 for the secrets sealed for
// this phone, the player id the SHA-256 of the same public text. What the next run finds such an account by is the key
// store's note next to where the key file would be (IdentityKeys.NotePath: the key's alias, its public text and the
// account's own random secret for the match-resume keys). Tests: Tests/Net.Protocol/Identity (a fake key store with the
// golden test keys) and Tests/Core.Crypto/HeldKeyTests.
using System.Text;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    /// <summary>The phone's key store as the account key uses it (WolfArena.Net's AndroidKeys over Android Keystore on a
    /// phone; the tests' fakes). Its keys are RSA-2048 with e 65537 under an alias, made to sign (PKCS#1 v1.5 over a
    /// DigestInfo the game gives) and to decrypt (PKCS#1 v1.5), never exportable, in StrongBox where the phone has one.
    /// Every call answers on the calling thread and never throws: a failure is null or false.</summary>
    public interface IIdentityKeystore
    {
        /// <summary>Whether keys can be made here (an Android phone with a key store).</summary>
        bool Available { get; }

        /// <summary>A new key under `alias` (one there is replaced): its public key, a SubjectPublicKeyInfo's DER; null
        /// when none could be made. Slow (seconds on some phones): never on the main thread.</summary>
        byte[] Make(string alias);

        /// <summary>The public key (DER) of the key under `alias`; null when there is none, or when the store could not
        /// be asked (`failed`: then nothing is known of the key). Null with `failed` false only when the store says for
        /// certain that it has no such key: an answer that could also come from a store that was not reached is `failed`
        /// (a key of an account is never taken for gone on such an answer).</summary>
        byte[] PublicKey(string alias, out bool failed);

        /// <summary>RSASSA-PKCS1-v1_5's private-key operation over `digestInfo` (the store pads it) with the key under
        /// `alias`: the signature, or null.</summary>
        byte[] SignDigestInfo(string alias, byte[] digestInfo);

        /// <summary>RSAES-PKCS1-v1_5 decryption of `cipher` with the key under `alias`: the message, or null.</summary>
        byte[] DecryptPkcs1(string alias, byte[] cipher);

        /// <summary>Deletes the key under `alias` (none there: nothing to do); false when the store could not.</summary>
        bool Delete(string alias);

        /// <summary>The aliases of the keys in the store (the game's own: no other app sees them); empty when it cannot
        /// be asked.</summary>
        string[] Aliases();

        /// <summary>Where the key under `alias` is kept, for the log: "strongbox", "tee", "hardware" (one of them: a phone
        /// before Android 12 does not say which), "software" or "unknown".</summary>
        string Where(string alias);
    }

    /// <summary>The account key Cloud uses (Cloud.Key) and where it is kept: the key file (FileIdentityKey) or the phone's
    /// key store (KeystoreIdentityKey). IdentityKeys.Of gives a CryptoKey's.</summary>
    public interface IIdentityKey
    {
        /// <summary>FileIdentityKey.KIND or KeystoreIdentityKey.KIND.</summary>
        string Kind { get; }

        /// <summary>What the account signs and decrypts with.</summary>
        CryptoKey Key { get; }

        /// <summary>The file the next run finds the account by, for the key file's path `keyPath` (Cloud.KeyPath()): the
        /// key file itself, or the key store's note next to it.</summary>
        string FilePath(string keyPath);

        /// <summary>The bytes the match-resume keys are made from (Cloud.SessionFile ResumeKeys): the key file's private
        /// text, as Godot makes them (a session file the Godot game left on the phone is sealed with those); for a key in
        /// the key store, the account's own random secret from its note, never anything of the key.</summary>
        byte[] ResumeSecret();

        /// <summary>Writes what the next run loads the account from at FilePath(keyPath), whole (its .tmp, read back,
        /// then renamed into place); false when it could not.</summary>
        bool Save(IFileStore files, string keyPath);

        /// <summary>A key that is not kept (Cloud.SettleIdentity drops a first run's key when an account turned up
        /// meanwhile): the key store's key is deleted (a key file's key: nothing to do, it was never written).
        /// DELETE MY DATA deletes the store's keys with IdentityKeys.Erase.</summary>
        void Forget();
    }

    /// <summary>The key file's key (user://net_identity.key: every account so far, and every account the Godot game
    /// carries over): what Cloud.Identity always did with it.</summary>
    public sealed class FileIdentityKey : IIdentityKey
    {
        public const string KIND = "file";

        public FileIdentityKey(CryptoKey key)
        {
            Key = key;
        }

        public string Kind => KIND;

        public CryptoKey Key { get; }

        public string FilePath(string keyPath) => keyPath;

        /// <summary>(cloud.gd _resume_keys) The private key's text, as Godot reads it.</summary>
        public byte[] ResumeSecret() => GStr.Utf8(Key.SaveToString(false));

        /// <summary>CryptoKey.save's bytes, the private key's PEM text (Goldens key&lt;n&gt;_saved_file).</summary>
        public bool Save(IFileStore files, string keyPath) =>
            IdentityKeys.WriteWhole(files, keyPath, Encoding.UTF8.GetBytes(Key.SaveToString()));

        public void Forget()
        {
        }
    }

    /// <summary>A key in the phone's key store under its alias (IdentityKeys.Make, IdentityKeys.Load): its Key is a
    /// CryptoKey.Held that signs and decrypts through the store; the account's resume secret is its own.</summary>
    public sealed class KeystoreIdentityKey : IIdentityKey, IHeldRsaKey
    {
        public const string KIND = "keystore";

        readonly IIdentityKeystore store;
        readonly byte[] secret;

        /// <summary>The key under `alias` in `store`, with its public key (DER, or Godot's public text as bytes) and the
        /// account's resume secret. Key is null when the public key does not load.</summary>
        internal KeystoreIdentityKey(IIdentityKeystore store, string alias, byte[] publicKey, byte[] secret)
        {
            this.store = store;
            Alias = alias;
            this.secret = (byte[])secret.Clone();
            Key = CryptoKey.Held(publicKey, this);
        }

        public string Kind => KIND;

        public CryptoKey Key { get; }

        /// <summary>The key's alias in the store (IdentityKeys.ALIAS_PREFIX and random hex digits).</summary>
        public string Alias { get; }

        public string FilePath(string keyPath) => IdentityKeys.NotePath(keyPath);

        public byte[] ResumeSecret() => (byte[])secret.Clone();

        /// <summary>The key store's note (IdentityKeys.Note), as JSON.</summary>
        public bool Save(IFileStore files, string keyPath) =>
            IdentityKeys.WriteWhole(files, FilePath(keyPath), GStr.Utf8(GodotJson.Stringify(IdentityKeys.Note(this), "\t")));

        public void Forget() => store.Delete(Alias);

        /// <summary>Where the store keeps it (IIdentityKeystore.Where), for the log.</summary>
        public string Where() => store.Where(Alias);

        public byte[] SignDigestInfo(byte[] digestInfo) => store.SignDigestInfo(Alias, digestInfo);

        public byte[] DecryptPkcs1(byte[] cipher) => store.DecryptPkcs1(Alias, cipher);

        internal byte[] Secret => secret;
    }
}
