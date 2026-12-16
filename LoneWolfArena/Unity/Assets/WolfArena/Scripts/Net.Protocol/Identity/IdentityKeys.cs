// Assets/WolfArena/Scripts/Net.Protocol/Identity/IdentityKeys.cs (the usec lane): THE SWITCH for keeping a new account's
// key in the phone's key store, and the rules of that key (IdentityKey.cs says what it is). Cloud.Identity asks them:
//  - which key a first run makes: StoreForNewKey (the registered IIdentityKeystore, only while the switch is on and the
//    phone has a key store; else none: a key file, as always), Make (on the identity's worker thread; a key that does
//    not sign and decrypt as its public key says is deleted, not used: Proves);
//  - which account a run finds: the key file first (every account so far, and every one the Godot game carries over:
//    they keep net_identity.key until the game's server can move an account to a new key), else the key store's note
//    (NotePath), whose key Load checks against the store. A note is read whether the switch is on or off (an account
//    made while it was on stays that account), and one that does not give its key is quarantined as an unreadable key
//    file is (CarryOver: a copy, the line, the identity absent, no key made over it while the migration window lasts).
//    Where it is not known that the note gives no account (Load's `gone` false: it could not be read, no key store, a
//    store that could not be asked) no key is ever made over it, window or not: the account may come back at the next ask;
//  - what the match-resume keys come from (IIdentityKey.ResumeSecret) and how the account's file is written (WriteWhole,
//    as Cloud's key file always was);
//  - DELETE MY DATA (SettingsAccount.EraseAll: NotedAlias before the files go, Erase after them): the store's keys of
//    the game's accounts, each with its note.
// With the switch off and no note on the phone (every build so far) none of this calls the key store: the identity is
// what it always was.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    public static class IdentityKeys
    {
        /// <summary>THE SWITCH: a new account keeps its key in the phone's key store (IIdentityKeystore) instead of the
        /// key file. Off in every build until the key store has passed its tests on real phones (at the integration):
        /// the release that turns it on changes this line, nothing else does.</summary>
        public const bool KEYSTORE_FOR_NEW_ACCOUNTS = false;

        /// <summary>The switch for this run only: a test build launched to try the key store (WolfArena.Net's
        /// AndroidKeys.AskedAtLaunch, from the launch's intent; never in a release build). The tests set it too.</summary>
        public static bool KeystoreAsked;

        /// <summary>CarryOver.MIGRATION_WINDOW as Cloud's identity reads it (BeginIdentity, SettleIdentity: no key made
        /// over an account's file while it lasts). The tests set MigrationWindowForTests to try the rules of a build whose
        /// window has ended (null: the build's).</summary>
        internal static bool? MigrationWindowForTests;

        internal static bool MigrationWindow() => MigrationWindowForTests ?? CarryOver.MIGRATION_WINDOW;

        /// <summary>Every alias the game gives a key in the store begins so (Erase finds them by it).</summary>
        public const string ALIAS_PREFIX = "wa_identity_";

        /// <summary>The random bytes of an alias after its prefix, and of an account's resume secret.</summary>
        public const int ALIAS_BYTES = 8, SECRET_BYTES = 32;

        /// <summary>The note's own version ("v").</summary>
        public const long NOTE_VERSION = 1;

        static Regex pkRx;

        /// <summary>Whether a first run keeps its key in the key store (the switch, or this run's KeystoreAsked).</summary>
        public static bool KeystoreOn()
        {
            bool on = KEYSTORE_FOR_NEW_ACCOUNTS;   // (a local: the const alone would make the rest unreachable code)
            return on || KeystoreAsked;
        }

        /// <summary>The registered key store (WolfArena.Net registers AndroidKeys on an Android phone), else null.</summary>
        public static IIdentityKeystore Store() => Services.TryGet(out IIdentityKeystore store) ? store : null;

        /// <summary>Where a first run's key goes: the registered key store while the switch is on and the phone has one;
        /// null for a key file (the switch off, no store, a store that cannot make keys).</summary>
        public static IIdentityKeystore StoreForNewKey()
        {
            if (!KeystoreOn())
                return null;
            IIdentityKeystore store = Store();
            return store != null && store.Available ? store : null;
        }

        /// <summary>The key store's note of the account whose key file would be `keyPath` (Cloud.KeyPath()): next to it,
        /// "net_identity[_role]_keystore.json" (a .json: DELETE MY DATA's erase_files deletes it with the saves).</summary>
        public static string NotePath(string keyPath)
        {
            keyPath ??= "";
            string stem = keyPath.EndsWith(".key", StringComparison.Ordinal) ? keyPath.Substring(0, keyPath.Length - 4) : keyPath;
            return stem + "_keystore.json";
        }

        /// <summary>The key store's note of this run's account: next to its key file (Cloud.KeyPath()).</summary>
        public static string NotePath() => NotePath(Cloud.KeyPath());

        /// <summary>What the note holds: {"v": NOTE_VERSION, "alias": the key's alias, "pk": its public text (Godot's
        /// PEM, what the player id is the hash of), "resume": the account's resume secret (base64)}.</summary>
        public static GDict Note(KeystoreIdentityKey key) => new GDict
        {
            { "v", NOTE_VERSION },
            { "alias", key.Alias },
            { "pk", key.Key.SaveToString(true) },
            { "resume", Convert.ToBase64String(key.Secret) },
        };

        /// <summary>On the identity's worker thread: a new key in `store` under a new alias, with a new resume secret
        /// (both random). Null when the store made none, or one that is not RSA-2048 with e 65537 in Godot's one public
        /// text (Cloud.PK_LEN, PK_PATTERN), or one that does not sign and decrypt as its public key says (Proves): then
        /// the store's key is deleted.</summary>
        public static KeystoreIdentityKey Make(IIdentityKeystore store)
        {
            if (store == null)
                return null;
            string alias = ALIAS_PREFIX + GStr.HexEncode(GCrypto.GenerateRandomBytes(ALIAS_BYTES));
            byte[] publicKey = store.Make(alias);
            if (publicKey == null)
                return null;
            var made = new KeystoreIdentityKey(store, alias, publicKey, GCrypto.GenerateRandomBytes(SECRET_BYTES));
            if (made.Key != null && Standard(made.Key.SaveToString(true)) && Proves(made.Key))
                return made;
            store.Delete(alias);
            return null;
        }

        /// <summary>Whether a key that is not public only signs and decrypts as an account's key must, before an account
        /// is made with it: a signature of a random SHA-256 digest (RSASSA-PKCS1-v1_5: GCrypto.Sign gives one only when
        /// the public key verifies it) and a random secret sealed for its public key (RSAES-PKCS1-v1_5, as the game's
        /// sealed secrets are) that comes back whole. A key store's key is asked once for each.</summary>
        public static bool Proves(CryptoKey key)
        {
            if (key == null || key.IsPublicOnly())
                return false;
            if (GCrypto.Sign(HashType.Sha256, GCrypto.GenerateRandomBytes(32), key).Length == 0)
                return false;
            byte[] secret = GCrypto.GenerateRandomBytes(SECRET_BYTES);
            byte[] box = GCrypto.Encrypt(key, secret);
            return box.Length > 0 && GCrypto.ConstantTimeCompare(secret, GCrypto.Decrypt(key, box));
        }

        /// <summary>The account a key store's note names: its key in `store`, checked against the note (the same public
        /// text). Null when it is not that, with `why` (for the quarantine's line): the note could not be read or is not
        /// a note, no store in this build, the store could not be asked, the store has no such key, or another one.</summary>
        public static KeystoreIdentityKey Load(IFileStore files, string notePath, IIdentityKeystore store, out string why) =>
            Load(files, notePath, store, out why, out _);

        /// <summary>Load, and when it gives no account whether that is known for certain (`gone`): the note does not read
        /// as a note of this version, or the store said for certain that it has no key under the note's alias, or has
        /// another one there. Not known (`gone` false): the note could not be read, this build has no key store, or the
        /// store could not be asked (a failure that may pass: the account may come back at the next ask, so nothing may
        /// ever be written over its note; Cloud.Identity).</summary>
        public static KeystoreIdentityKey Load(IFileStore files, string notePath, IIdentityKeystore store, out string why, out bool gone)
        {
            gone = false;
            string text = files?.ReadText(notePath);
            if (text == null)
            {
                why = "could not be read";
                return null;
            }
            GDict note = GodotJson.ParseString(text) as GDict;
            string alias = note != null ? GV.Str(note.Get("alias", "")) : "";
            string pk = note != null ? GV.Str(note.Get("pk", "")) : "";
            byte[] secret = note != null ? Base64(GV.Str(note.Get("resume", ""))) : null;
            if (note == null || GV.Int(note.Get("v", 0L)) != NOTE_VERSION || !alias.StartsWith(ALIAS_PREFIX, StringComparison.Ordinal)
                || !Standard(pk) || secret == null || secret.Length != SECRET_BYTES)
            {
                why = "does not read: not a key store's note of this version";
                gone = true;
                return null;
            }
            if (store == null)
            {
                why = "has a key in the phone's key store, and this build has none";
                return null;
            }
            byte[] publicKey = store.PublicKey(alias, out bool failed);
            if (publicKey == null)
            {
                why = failed ? "has a key the phone's key store could not be asked for" : "has a key the phone's key store does not have";
                gone = !failed;
                return null;
            }
            var key = new KeystoreIdentityKey(store, alias, publicKey, secret);
            if (key.Key == null || key.Key.SaveToString(true) != pk)
            {
                why = "has a key the phone's key store has another of";
                gone = true;
                return null;
            }
            why = "";
            return key;
        }

        /// <summary>The IIdentityKey of a key Cloud uses: a key store's (its keeper) or the key file's; null for none.</summary>
        public static IIdentityKey Of(CryptoKey key)
        {
            if (key == null)
                return null;
            return key.Keeper as IIdentityKey ?? new FileIdentityKey(key);
        }

        /// <summary>DELETE MY DATA reads it before the files go (SettingsAccount.EraseAll): the alias this phone's key
        /// store note names ("" for a note that names none of the game's), null when there is no note.</summary>
        public static string NotedAlias(IFileStore files)
        {
            string notePath = NotePath();
            if (files == null || !files.Exists(notePath))
                return null;
            string alias = GodotJson.ParseString(files.ReadText(notePath) ?? "") is GDict note ? GV.Str(note.Get("alias", "")) : "";
            return alias.StartsWith(ALIAS_PREFIX, StringComparison.Ordinal) ? alias : "";
        }

        /// <summary>DELETE MY DATA, once the files went (SettingsAccount.EraseAll): the key store's keys of the game's
        /// accounts. The note's key (`noted`: NotedAlias before the files went) goes with its note: while the note is
        /// still there (it could not be deleted) its key stays, and that account with it, as with a key file that could
        /// not be deleted. Every other of the game's keys goes (ALIAS_PREFIX: one a first run made and never noted). The
        /// store is asked nothing when there was no note and the switch is off (no such key was ever made). Returns how
        /// many keys went.</summary>
        public static int Erase(IFileStore files, string noted)
        {
            IIdentityKeystore store = Store();
            if (store == null || files == null || (noted == null && !KeystoreOn()))
                return 0;
            string kept = noted != null && files.Exists(NotePath()) ? noted : "";
            var aliases = new List<string>();
            if (!string.IsNullOrEmpty(noted) && kept == "")
                aliases.Add(noted);
            foreach (string alias in store.Aliases() ?? Array.Empty<string>())
            {
                if (alias != null && alias.StartsWith(ALIAS_PREFIX, StringComparison.Ordinal) && alias != kept && !aliases.Contains(alias))
                    aliases.Add(alias);
            }
            int gone = 0;
            foreach (string alias in aliases)
            {
                if (store.Delete(alias))
                    gone++;
            }
            return gone;
        }

        /// <summary>A file written so that it is whole or not there (the account's file: the key file, the note): to
        /// `path`.tmp, read back (a write that failed or came back otherwise leaves no .tmp), then renamed into place
        /// (Cloud.Identity's first run: none is there). False when any of it failed; a rename that fails leaves the
        /// .tmp, as game.gd write_json's.</summary>
        public static bool WriteWhole(IFileStore files, string path, byte[] bytes)
        {
            string tmp = path + ".tmp";
            bool whole = files.WriteBytes(tmp, bytes) && GCrypto.ConstantTimeCompare(bytes, files.ReadBytes(tmp));
            if (!whole && files.Exists(tmp))
                files.Remove(tmp);
            return whole && files.Rename(tmp, path);
        }

        /// <summary>Godot's one public text of an RSA-2048 key with e 65537 (cloud.gd's strict key_text_ok, whatever
        /// Cloud.KeyTextsStrict is now).</summary>
        static bool Standard(string pk)
        {
            pkRx ??= new Regex(Cloud.PK_PATTERN, RegexOptions.CultureInvariant);
            return pk != null && GStr.Length(pk) == Cloud.PK_LEN && pkRx.IsMatch(pk);
        }

        static byte[] Base64(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;
            try
            {
                return Convert.FromBase64String(text);
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
