// Not in Godot (Tools/ported_from/unity_only.txt, the sp-secure lane): the game's secret files sealed at rest with the
// phone's key store. On an Android phone the registered IFileStore (App's PlatformServices) is this layer over the files
// folder's store; the Editor and the tests keep that store itself (there is no key store there):
//   - SECRET FILES: the account's key (user://net_identity*: the key file, a role's, the key store's note), the recovery
//     code (server_recovery.json), the open order (server_last_order.json), the carry-over's restore state
//     (restore_state.json) and the chats (chat.json); every file whose name begins with one of them (its .tmp and .bak,
//     a quarantine copy) is one too. Every other file, and every other call, passes through as it is;
//   - THE SWITCH (SEAL_SECRETS, off: the phone's key store has not yet passed its tests on real phones): while it is off
//     nothing is sealed and a file is written as the Godot game writes it. While it is on (or SealAsked: tests), a secret
//     file is written sealed: SealedMagic, then what the cipher (ISecretCipher: App's AndroidSecretCipher, an AES-256-GCM
//     key made in Android's key store that never leaves it) gives for the bytes;
//   - a sealed file is read open whatever the switch says (a file sealed while it was on stays readable after a build
//     turns it off), as long as the cipher opens it. One the cipher cannot open (no key store in this run, another key, a
//     changed byte) is read as its raw bytes: what reads it finds a file it cannot read and keeps it as the carry-over
//     rules keep such a file (GameState.Quarantine copies it byte for byte; SaveFiles and the identity hold it and make
//     nothing over it in the migration window), so a key store that comes back in a later run opens it again. Its bytes
//     never reach a log;
//   - the safe fallback: a cipher that fails to seal (or none: a phone without a key store) leaves the file written as
//     it would have been without the switch, said once in the log; bytes that already begin with SealedMagic (a
//     quarantine copy of a file that could not be opened) are written as they are, never sealed twice;
//   - the Godot game's files on the same package are plain, and are read as they are: nothing changes them until the game
//     writes the file again. Every check of the saves stays the same (the profile's signature, the .tmp read back, the
//     carry-over rules): they read and write the plain bytes, as before;
//   - DELETE MY DATA's erase of the first-run snapshot reaches the store under this layer (IFileStoreLayer:
//     CarryOver.EraseSnapshot), which alone keeps the snapshot (FileStore, PLAN 2.5a: as the Godot game wrote it).
// Tests: Tests/Save/SealedFileStoreTests.cs (dotnet and the Editor), Tests/App/SealedGameFilesTests.cs (the files
// folder's own store under it).
using System;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Save
{
    /// <summary>The cipher of the game's secret files (App's AndroidSecretCipher). Either call may throw or answer null
    /// when it cannot (no key store, another key, a changed byte).</summary>
    public interface ISecretCipher
    {
        /// <summary>`plain` sealed: what Open takes back (an AES-GCM cipher's IV, then its ciphertext with the tag).</summary>
        byte[] Seal(byte[] plain);

        /// <summary>What Seal gave, opened; null when it cannot be.</summary>
        byte[] Open(byte[] sealedBody);
    }

    /// <summary>A store that lies over another (the game's files folder's): CarryOver.EraseSnapshot reaches the one under
    /// it, which keeps the first-run snapshot.</summary>
    public interface IFileStoreLayer
    {
        /// <summary>The store under this one.</summary>
        IFileStore Inner { get; }
    }

    /// <summary>The file store that seals the game's secret files: see the file's head.</summary>
    public sealed class SealedFileStore : IFileStore, IFileStoreLayer
    {
        /// <summary>THE SWITCH: write the secret files sealed. Off in every build until the phone's key store has passed its
        /// tests on real phones (at the integration): the release that turns it on changes this line, nothing else does.</summary>
        public const bool SEAL_SECRETS = false;

        /// <summary>The switch for this run only (tests).</summary>
        public static bool SealAsked;

        /// <summary>What a sealed file begins with (never the start of a file the Godot game writes: JSON, a PEM key, a
        /// match-resume record).</summary>
        public static readonly byte[] SealedMagic = Encoding.ASCII.GetBytes("WA-SEALED-1\n");

        /// <summary>The secret files' names at the top of user://: a file whose name begins with one of them is one.</summary>
        public static readonly string[] SecretNames =
        {
            "net_identity", "server_recovery.json", "server_last_order.json", "restore_state.json", "chat.json",
        };

        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        readonly IFileStore inner;
        readonly ISecretCipher cipher;
        readonly ILog log;
        readonly Func<byte[], string> text;
        bool saidNoSeal, saidNoOpen;

        /// <summary>
        /// The store over `inner` with `cipher` (null: none on this phone), `log` for the fallbacks' one line each, and
        /// `text` the inner store's reading of bytes as text (the files folder's: FileStore.GodotText; null: UTF-8).
        /// </summary>
        public SealedFileStore(IFileStore inner, ISecretCipher cipher, ILog log, Func<byte[], string> text)
        {
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
            this.cipher = cipher;
            this.log = log;
            this.text = text ?? (b => Utf8.GetString(b));
        }

        /// <summary>The store it seals for.</summary>
        public IFileStore Inner => inner;

        /// <summary>Whether this run writes the secret files sealed (the switch, or SealAsked).</summary>
        public static bool SealingOn()
        {
            bool on = SEAL_SECRETS;   // (a local: the const alone would make the rest unreachable code)
            return on || SealAsked;
        }

        /// <summary>Whether `userPath` is a secret file: at the top of user://, its name beginning with a SecretNames entry.</summary>
        public static bool IsSecret(string userPath)
        {
            const string user = "user://";
            if (userPath == null || !userPath.StartsWith(user, StringComparison.Ordinal))
                return false;
            string name = userPath.Substring(user.Length);
            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0)
                return false;
            foreach (string secret in SecretNames)
            {
                if (name.StartsWith(secret, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>Whether `bytes` begin with SealedMagic.</summary>
        public static bool IsSealed(byte[] bytes)
        {
            if (bytes == null || bytes.Length < SealedMagic.Length)
                return false;
            for (int i = 0; i < SealedMagic.Length; i++)
            {
                if (bytes[i] != SealedMagic[i])
                    return false;
            }
            return true;
        }

        public string Root => inner.Root;

        public string Abs(string userPath) => inner.Abs(userPath);

        public bool Exists(string userPath) => inner.Exists(userPath);

        public string ReadText(string userPath)
        {
            if (!IsSecret(userPath))
                return inner.ReadText(userPath);
            byte[] bytes = ReadBytes(userPath);
            return bytes == null ? null : text(bytes);
        }

        public byte[] ReadBytes(string userPath)
        {
            byte[] bytes = inner.ReadBytes(userPath);
            if (!IsSecret(userPath) || !IsSealed(bytes))
                return bytes;
            byte[] opened = null;
            try
            {
                var body = new byte[bytes.Length - SealedMagic.Length];
                Buffer.BlockCopy(bytes, SealedMagic.Length, body, 0, body.Length);
                opened = cipher?.Open(body);
            }
            catch (Exception)
            {
                opened = null;
            }
            if (opened != null)
                return opened;
            if (!saidNoOpen)
            {
                saidNoOpen = true;
                log?.Warn("[SealedFiles] a sealed file could not be opened (" + (cipher == null ? "no key store in this run" : "the key store did not open it")
                          + "): it is read as it is, so the carry-over rules keep it");
            }
            return bytes;
        }

        public bool WriteText(string userPath, string text)
        {
            if (text == null)
                return false;                   // (IFileStore's contract: no text, nothing written)
            if (!IsSecret(userPath) || !SealingOn())
                return inner.WriteText(userPath, text);
            return WriteBytes(userPath, Utf8.GetBytes(text));
        }

        public bool WriteBytes(string userPath, byte[] data)
        {
            if (data == null || !IsSecret(userPath) || !SealingOn() || IsSealed(data))
                return inner.WriteBytes(userPath, data);
            byte[] sealedBody = null;
            try
            {
                sealedBody = cipher?.Seal(data);
            }
            catch (Exception)
            {
                sealedBody = null;
            }
            if (sealedBody == null)
            {
                if (!saidNoSeal)
                {
                    saidNoSeal = true;
                    log?.Warn("[SealedFiles] a secret file could not be sealed (" + (cipher == null ? "no key store on this phone" : "the key store did not seal it")
                              + "): it is written as before");
                }
                return inner.WriteBytes(userPath, data);
            }
            var all = new byte[SealedMagic.Length + sealedBody.Length];
            Buffer.BlockCopy(SealedMagic, 0, all, 0, SealedMagic.Length);
            Buffer.BlockCopy(sealedBody, 0, all, SealedMagic.Length, sealedBody.Length);
            return inner.WriteBytes(userPath, all);
        }

        public bool Rename(string fromUserPath, string toUserPath) => inner.Rename(fromUserPath, toUserPath);

        public bool Remove(string userPath) => inner.Remove(userPath);

        public string[] List(string userDirPath) => inner.List(userDirPath);
    }
}
