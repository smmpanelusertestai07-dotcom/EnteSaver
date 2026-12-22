// CONTRACT (relay lane fills it): Assets/WolfArena/Scripts/Core.Crypto/GodotCrypto.cs, assembly WolfArena.Core.Crypto
// (engine-free; references WolfArena.Core only). Implemented over System.Security.Cryptography plus the relay
// lane's own DER / PEM codec behind an internal backend interface (no third-party code; BouncyCastle only if
// the system RSA fails a golden or the IL2CPP golden runner: owner decision 3).
// Godot's Crypto, CryptoKey, AESContext, HashingContext and HMACContext with Godot's exact outputs: a key's
// PEM text must be the same characters Godot writes (a player id is the SHA-256 of that text), RSA is
// PKCS#1 v1.5, AES has no padding (the GDScript pads), errors come back the way Godot returns them.
// STEP 1c: CryptoKey and GCrypto's RSA (Rsa.cs, SystemRsa.cs); STEP 1d: AES, hashing, HMAC, random bytes, compare
// (SystemCiphers.cs). Not Godot's: CryptoKey.Held (HeldKey.cs), a key whose private part stays in the phone's key
// store; GCrypto signs and decrypts with it through its keeper, with the same rules and answers. And GCrypto.KeyMaker
// (KeyMaker.cs): the phone's system, asked for a new key before the game's own slow code.
// Ported from the Godot Engine 4.7.2 (MIT, Copyright (c) 2014-present Godot Engine contributors; Copyright (c)
// 2007-2014 Juan Linietsky, Ariel Manzur) and, for CBC's chaining, Mbed TLS 3.6's aes.c (Apache License 2.0,
// Copyright The Mbed TLS Contributors), changed: rewritten in C#. Their notices: Assets/WolfArena/Licences.txt.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;

namespace WolfArena.Core.Crypto
{
    public enum HashType { Md5 = 0, Sha1 = 1, Sha256 = 2 }   // HashingContext.HashType values

    /// <summary>Godot's CryptoKey (CryptoKeyMbedTLS): an RSA key, read and written as Godot's PEM text by
    /// KeyCodec. A new CryptoKey holds nothing and is public only; a load that works sets is_public_only to the
    /// loader used; one that fails leaves it. Like Godot's, a CryptoKey that holds a key takes no other: the load
    /// fails, and mbedtls frees the key on its way out unless it stopped before (Goldens/Crypto "reload").
    /// CryptoKey.save is not here: Cloud.Identity writes the key file itself, by the carry-over rules
    /// (PLAN 2.5b), with SaveToString's text (the bytes CryptoKey.save writes: Goldens key&lt;n&gt;_saved_file).</summary>
    public sealed class CryptoKey
    {
        /// <summary>Godot's Error values these calls return: OK, FAILED, ERR_INVALID_PARAMETER.</summary>
        public const int OK = 0, FAILED = 1, ERR_INVALID_PARAMETER = 31;

        static readonly RsaKeyData NoCrt = new RsaKeyData();

        RsaKeyData key;                 // null: the mbedtls context holds no key (a new CryptoKey, or one freed)
        bool publicOnly = true;         // (CryptoKeyMbedTLS::public_only starts true)
        RsaKeyData crtKey;              // Rsa.CrtKey of the key, worked out once (null: not yet; NoCrt: none)
        string loadError = "";
        IHeldRsaKey keeper;             // not Godot's: the private key's keeper (Held); null for a key held here

        /// <summary>CryptoKey.new(): no key, public only.</summary>
        public CryptoKey()
        {
        }

        /// <summary>A key GCrypto.GenerateRsa made (generate_rsa: public_only false).</summary>
        internal CryptoKey(RsaKeyData made)
        {
            key = made;
            publicOnly = false;
        }

        /// <summary>Not Godot's: how GCrypto.GenerateRsa made this key, for the log ("in 1.03 s by the game's own
        /// code", "in 0.21 s by the phone's system"): the seconds a new player waits for the player ID. Nothing of the
        /// key itself; "" for a key that was loaded or is held.</summary>
        public string MadeHow { get; internal set; } = "";

        /// <summary>Not Godot's (HeldKey.cs): a key whose private part `keeper` keeps (the phone's key store), with its
        /// public key: a SubjectPublicKeyInfo's DER (what a key store gives) or Godot's "PUBLIC KEY" text (UTF-8, as
        /// SaveToString(true) writes it). Not public only: GCrypto.Sign and GCrypto.Decrypt go through the keeper;
        /// Verify and Encrypt use the public key as for any key; SaveToString(true) is Godot's public text, and
        /// SaveToString(false) "" (no private text). Null without a keeper or when the public key does not load.</summary>
        public static CryptoKey Held(byte[] publicKey, IHeldRsaKey keeper)
        {
            if (keeper == null || publicKey == null || publicKey.Length == 0)
                return null;
            RsaKeyData parsed = KeyCodec.ParsePublic(publicKey, out _);
            if (parsed == null)
                return null;
            return new CryptoKey(parsed.PublicPart()) { keeper = keeper };
        }

        /// <summary>Held with Godot's "PUBLIC KEY" text (as SaveToString(true) wrote it).</summary>
        public static CryptoKey Held(string publicPem, IHeldRsaKey keeper) => Held(KeyCodec.TextBuffer(publicPem), keeper);

        /// <summary>Not Godot's: the keeper of a key made with Held (it signs and decrypts); null for any other key.</summary>
        public IHeldRsaKey Keeper => keeper;

        /// <summary>Not Godot's: whether the private key is kept by a keeper (Held), never here.</summary>
        public bool IsHeld() => keeper != null;

        /// <summary>The key's numbers (null: none).</summary>
        internal RsaKeyData Key => key;

        /// <summary>The private key as mbedtls signs and decrypts with it (Rsa.CrtKey), worked out once per key; null
        /// when it cannot (no key, a public key, CRT numbers that do not work). (Like Godot's, a CryptoKey may be
        /// used from several threads once loaded, not while it loads.)</summary>
        internal RsaKeyData CrtKey
        {
            get
            {
                RsaKeyData known = crtKey;
                if (known == null)
                    crtKey = known = Rsa.CrtKey(key) ?? NoCrt;
                return ReferenceEquals(known, NoCrt) ? null : known;
            }
        }

        public bool IsPublicOnly() => publicOnly;

        /// <summary>save_to_string: the public key's "PUBLIC KEY" text, or the private key's "RSA PRIVATE KEY"
        /// text; "" when there is none (a public key's private text, an empty CryptoKey).</summary>
        public string SaveToString(bool publicOnly = false) =>
            publicOnly ? KeyCodec.PublicPem(key) : KeyCodec.PrivatePem(key);

        /// <summary>load_from_string: the text's UTF-8 (and a 0 byte) to mbedtls's private or public loader.</summary>
        public int LoadFromString(string pem, bool publicOnly = false) => Parse(KeyCodec.TextBuffer(pem), publicOnly);

        /// <summary>load(path): the file's bytes (and a 0 byte) through Services' IFileStore, as Godot's FileAccess
        /// reads user://: Load(files, path) with the store the app registered (none: no file).</summary>
        public int Load(string path, bool publicOnly = false) =>
            Load(Services.TryGet(out IFileStore files) ? files : null, path, publicOnly);

        /// <summary>load(path) through the IFileStore given (cloud.gd _begin_identity: saved.load(_key_path()), with
        /// Cloud's own store): the file's bytes and a 0 byte to the private or public loader. A file that cannot be
        /// opened (no store, no path, no such file, a read that fails): ERR_INVALID_PARAMETER, and nothing changes.
        /// The array ReadBytes gives is left as it is: it may be the store's own (the contract does not give it to
        /// the caller), and clearing it would wipe the key file's bytes there (CryptoKeyTests
        /// LoadLeavesTheBytesTheFileStoreGaveAsTheyWere).</summary>
        public int Load(IFileStore files, string path, bool publicOnly = false)
        {
            byte[] file = files != null && !string.IsNullOrEmpty(path) ? files.ReadBytes(path) : null;
            if (file == null)
            {
                loadError = "no file";
                return ERR_INVALID_PARAMETER;
            }
            byte[] buffer = KeyCodec.FileBuffer(file);
            int err = Parse(buffer, publicOnly);
            // (Godot zeroizes the buffer it read the file into, its own: mbedtls_platform_zeroize of `out`)
            Array.Clear(buffer, 0, buffer.Length);
            return err;
        }

        /// <summary>Not Godot's (it only prints "Error parsing key"): why the last load failed, in words, for the
        /// log line of a key file that does not load (PLAN 2.5b); "" after a load that worked.</summary>
        public string LoadError => loadError;

        int Parse(byte[] buffer, bool asPublic)
        {
            RsaKeyData parsed = asPublic ? KeyCodec.ParsePublic(buffer, out KeyError why) : KeyCodec.ParsePrivate(buffer, out why);
            if (key != null)
            {
                // Godot parses into the mbedtls context it has: mbedtls_pk_setup refuses one that holds a key. The
                // private loader (mbedtls_pk_parse_key) frees it on its way out, unless it stopped before setting
                // up (an empty text, a key block that does not decode); the public loader never frees it.
                if (!asPublic && why != KeyError.Empty && why != KeyError.PemBad && why != KeyError.PemEncrypted)
                    SetKey(null);
                loadError = "the CryptoKey already holds a key";
                return FAILED;
            }
            if (parsed == null)
            {
                loadError = KeyCodec.Why(why);
                return FAILED;
            }
            SetKey(parsed);
            publicOnly = asPublic;
            loadError = "";
            return OK;
        }

        void SetKey(RsaKeyData k)
        {
            key = k;
            crtKey = null;
            if (k == null)
                keeper = null;          // (a held key freed: nothing left to sign with)
        }
    }

    /// <summary>Godot's Crypto (CryptoMbedTLS). RSA is PKCS#1 v1.5 (signatures over SHA-256, MD5 or SHA-1
    /// digests; encryption with random padding) on the system's library (SystemRsa), with mbedtls's rules
    /// around it (Rsa); HMAC, the random bytes and the compare on SystemCiphers: a failure gives what Godot
    /// gives, an empty array, false or null.</summary>
    public static class GCrypto
    {
        static readonly byte[] Nothing = new byte[0];

        /// <summary>The RSA operations that need the private key, and making keys: the system's.</summary>
        internal static readonly IRsaBackend Backend = new SystemRsa();

        static volatile IRsaKeyMaker keyMaker;

        /// <summary>Not Godot's (KeyMaker.cs): what GenerateRsa asks for a key first: an Android phone's system, set once at
        /// the app's start (WolfArena.Net's AndroidRsa); null elsewhere: the game's own code makes them.</summary>
        public static IRsaKeyMaker KeyMaker
        {
            get => keyMaker;
            set => keyMaker = value;
        }

        /// <summary>generate_random_bytes(size): `size` bytes from a cryptographic generator (the system's; Godot's
        /// is mbedtls's CTR_DRBG); an empty array for a negative size.</summary>
        public static byte[] GenerateRandomBytes(int size)
        {
            if (size < 0)
                return Nothing;
            var bytes = new byte[size];
            if (size > 0)
                SystemCiphers.RandomBytes(bytes);
            return bytes;
        }

        /// <summary>generate_rsa(bits): mbedtls_rsa_gen_key(bits, 65537), null for a size it refuses (an odd
        /// number of bits, fewer than 1024: Goldens/Crypto "generate_size"; and here, more than 8192, which Godot
        /// could neither load nor save). The key is checked as mbedtls checks the keys it makes: e 65537, n of
        /// exactly `bits` bits, its private text loads again, its CRT numbers work. Slow, and slower than Godot's
        /// (a random prime search: for a 2048-bit key about a second in the Editor's Mono, up to a minute on a slow
        /// phone, where mbedtls takes about 0.1 s): cloud.gd makes it on a worker thread, and [not Godot's] where the
        /// phone's system makes keys (KeyMaker), it is asked first.</summary>
        public static CryptoKey GenerateRsa(int bits)
        {
            if (bits < 1024 || bits > KeyCodec.MpiMaxSize * 8 || bits % 2 != 0)
                return null;
            var watch = Stopwatch.StartNew();
            IRsaKeyMaker maker = KeyMaker;
            string who = "the phone's system";
            CryptoKey key = maker != null ? AskMaker(maker, bits) : null;
            if (key == null)
            {
                RsaKeyData made = Backend.Generate(bits);
                if (!Sound(made, bits))
                    return null;
                key = new CryptoKey(made);
                who = maker == null ? "the game's own code" : "the game's own code (the phone's system made none that works)";
            }
            key.MadeHow = "in " + watch.Elapsed.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + " s by " + who;
            return key;
        }

        /// <summary>GenerateRsa's checks of a new key: e 65537, n of exactly `bits` bits, its private text loads again,
        /// its CRT numbers work.</summary>
        static bool Sound(RsaKeyData made, int bits)
        {
            if (made == null || made.E.Length != 3 || made.E[0] != 1 || made.E[1] != 0 || made.E[2] != 1)
                return false;
            if (made.N.Length != (bits + 7) / 8 || (made.N[0] >> ((bits - 1) % 8)) != 1)
                return false;
            return KeyCodec.ParsePrivate(KeyCodec.TextBuffer(KeyCodec.PrivatePem(made)), out _) != null && Rsa.CrtKey(made) != null;
        }

        /// <summary>Not Godot's: a key `maker` made, read by the codec that reads the key file. It has to pass the checks
        /// of the game's own keys (Sound), its d has to belong to its p and q (a load and a signature do not look at d:
        /// Rsa.CrtKey), and it has to sign (Sign gives only a signature its public key verifies: none when p or q is not
        /// prime). Null for no key, a wrong one or an exception (its words are not said: they are about a private key).
        /// The maker's array, a private key, is overwritten whatever came of it.</summary>
        static CryptoKey AskMaker(IRsaKeyMaker maker, int bits)
        {
            byte[] der = null;
            try
            {
                der = maker.MakePkcs8(bits);
                RsaKeyData made = KeyCodec.ParsePrivate(der, out _);
                if (!Sound(made, bits) || !Rsa.Same(Rsa.CrtKey(made).D, made.D))
                    return null;
                var key = new CryptoKey(made);
                return Sign(HashType.Sha256, GenerateRandomBytes(32), key).Length > 0 ? key : null;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (der != null)
                    Array.Clear(der, 0, der.Length);
            }
        }

        /// <summary>sign(hash type, digest, key): the PKCS#1 v1.5 signature of a digest of the hash type's size,
        /// with a key that is not public only; mbedtls checks it with the public key before it gives it (and so
        /// does this). Empty on any failure. [Not Godot's: a held key (CryptoKey.Held) signs through its keeper.]</summary>
        public static byte[] Sign(HashType hash, byte[] digest, CryptoKey key)
        {
            if (key == null || key.IsPublicOnly())
                return Nothing;
            RsaKeyData k = key.Key;
            if (k == null)
                return Nothing;
            if (key.Keeper != null)
                return HeldSign(key.Keeper, k, hash, digest);
            if (!k.IsPrivate)
                return Nothing;
            byte[] block = Rsa.SignatureBlock(hash, digest, k.N.Length);
            RsaKeyData crt = block == null ? null : key.CrtKey;
            if (crt == null)
                return Nothing;
            byte[] signature = Backend.Sign(crt, hash, digest, block);
            byte[] check = signature == null ? null : Rsa.PublicOp(k, signature);
            return check != null && Rsa.Same(check, block) ? signature : Nothing;
        }

        /// <summary>Not Godot's: Sign with a held key. The same block, the keeper's private-key operation over the
        /// block's DigestInfo (it pads it so again), and the same check with the public key before the signature is
        /// given: a keeper that answers with another key's signature, or none, gives nothing.</summary>
        static byte[] HeldSign(IHeldRsaKey keeper, RsaKeyData k, HashType hash, byte[] digest)
        {
            byte[] block = Rsa.SignatureBlock(hash, digest, k.N.Length);
            if (block == null)
                return Nothing;
            byte[] signature;
            try
            {
                signature = keeper.SignDigestInfo(Rsa.DigestInfo(block, hash));
            }
            catch (Exception)
            {
                return Nothing;                 // (a keeper that throws: a failure, as any other)
            }
            byte[] check = signature == null ? null : Rsa.PublicOp(k, signature);
            return check != null && Rsa.Same(check, block) ? signature : Nothing;
        }

        /// <summary>verify(hash type, digest, signature, key): with the public part of a public or private key,
        /// mbedtls's rules (Rsa.Verify).</summary>
        public static bool Verify(HashType hash, byte[] digest, byte[] signature, CryptoKey key)
        {
            RsaKeyData k = key?.Key;
            return k != null && Rsa.Verify(k, hash, digest, signature);
        }

        /// <summary>encrypt(key, plaintext): with the key's public part (a public-only key does), at most the
        /// modulus's size - 11 bytes (245 for RSA-2048); a ciphertext of the modulus's size, or empty.</summary>
        public static byte[] Encrypt(CryptoKey key, byte[] plaintext)
        {
            RsaKeyData k = key?.Key;
            plaintext = plaintext ?? Nothing;
            if (k == null || plaintext.Length > k.N.Length - 11)
                return Nothing;
            byte[] cipher = Backend.Encrypt(k, plaintext);
            return cipher != null && cipher.Length == k.N.Length ? cipher : Nothing;
        }

        /// <summary>decrypt(key, ciphertext): with a key that is not public only, a ciphertext of exactly the
        /// modulus's size and below n, padded as mbedtls reads it; the message, or empty. [Not Godot's: a held key
        /// (CryptoKey.Held) decrypts through its keeper, after the same checks.]</summary>
        public static byte[] Decrypt(CryptoKey key, byte[] ciphertext)
        {
            if (key == null || key.IsPublicOnly())
                return Nothing;
            RsaKeyData k = key.Key;
            if (k == null || ciphertext == null || ciphertext.Length != k.N.Length)
                return Nothing;
            if (key.Keeper != null)
                return Rsa.Below(ciphertext, k.N) ? HeldDecrypt(key.Keeper, ciphertext) : Nothing;
            if (!k.IsPrivate)
                return Nothing;
            RsaKeyData crt = Rsa.Below(ciphertext, k.N) ? key.CrtKey : null;
            if (crt == null)
                return Nothing;
            return Backend.Decrypt(crt, ciphertext) ?? Nothing;
        }

        /// <summary>Not Godot's: Decrypt with a held key: the keeper's message, or empty.</summary>
        static byte[] HeldDecrypt(IHeldRsaKey keeper, byte[] ciphertext)
        {
            try
            {
                return keeper.DecryptPkcs1((byte[])ciphertext.Clone()) ?? Nothing;
            }
            catch (Exception)
            {
                return Nothing;                 // (a keeper that throws: a failure, as any other)
            }
        }

        /// <summary>hmac_digest(hash type, key, msg) (core/crypto/crypto.cpp): an HmacContext started, given `msg`
        /// and finished; an empty array where any of the three fails (MD5, an empty key, an empty message).</summary>
        public static byte[] HmacDigest(HashType hash, byte[] key, byte[] msg)
        {
            var ctx = new HmacContext();
            if (ctx.Start(hash, key) != HmacContext.OK)
                return Nothing;
            if (ctx.Update(msg) != HmacContext.OK)
            {
                ctx.Discard();
                return Nothing;
            }
            return ctx.Finish();
        }

        /// <summary>constant_time_compare(trusted, received): false at once for another length (nothing else
        /// matters then), else whether every byte is the same, looking at every byte whatever it finds.</summary>
        public static bool ConstantTimeCompare(byte[] trusted, byte[] received)
        {
            trusted = trusted ?? Nothing;
            received = received ?? Nothing;
            if (trusted.Length != received.Length)
                return false;
            int v = 0;
            for (int i = 0; i < trusted.Length; i++)
                v |= trusted[i] ^ received[i];
            return v == 0;
        }
    }

    /// <summary>Godot's AESContext (core/crypto/aes_context.cpp over mbedtls): AES-128 or AES-256 (a key of 16 or 32
    /// bytes), ECB or CBC, encrypting or decrypting, with NO padding (the GDScript pads: cloud.gd _seal). Update
    /// takes whole 16-byte blocks only. In CBC the IV state moves on with every update (the last ciphertext block),
    /// so a message may come in several updates; GetIvState gives it. Misuse answers as Godot's: an error code from
    /// Start, an empty array from Update and GetIvState.</summary>
    public sealed class AesContext
    {
        public const int OK = 0, ERR_ALREADY_IN_USE = 22, ERR_INVALID_PARAMETER = 31;

        public enum Mode { EcbEncrypt = 0, EcbDecrypt = 1, CbcEncrypt = 2, CbcDecrypt = 3 }

        const Mode NotStarted = (Mode)4;    // (Godot's MODE_MAX)
        static readonly byte[] Nothing = new byte[0];

        Mode mode = NotStarted;
        AesBlocks blocks;
        byte[] iv = Nothing;

        /// <summary>start(mode, key, iv = []): ERR_ALREADY_IN_USE until Finish; ERR_INVALID_PARAMETER for a mode out
        /// of range, a key that is not 16 or 32 bytes, or (CBC) an IV that is not 16 bytes; else OK. ECB takes no IV
        /// (one given is not used).</summary>
        public int Start(Mode mode, byte[] key, byte[] iv = null)
        {
            if (this.mode != NotStarted)
                return ERR_ALREADY_IN_USE;
            if (mode < Mode.EcbEncrypt || mode > Mode.CbcDecrypt)
                return ERR_INVALID_PARAMETER;
            key = key ?? Nothing;
            if (key.Length != 16 && key.Length != 32)
                return ERR_INVALID_PARAMETER;
            bool cbc = mode == Mode.CbcEncrypt || mode == Mode.CbcDecrypt;
            if (cbc && (iv == null || iv.Length != 16))
                return ERR_INVALID_PARAMETER;
            // (Godot sets the key, mbedtls_aes_setkey_enc or _dec, and ignores its answer: with these sizes it has none)
            AesBlocks made = SystemCiphers.AesEcb(key, mode == Mode.EcbEncrypt || mode == Mode.CbcEncrypt);
            if (made == null)
                return ERR_INVALID_PARAMETER;
            if (cbc)
                this.iv = (byte[])iv.Clone();
            blocks = made;
            this.mode = mode;
            return OK;
        }

        /// <summary>update(src): `src` encrypted or decrypted, as many bytes as it has; an empty array before Start
        /// or for a size that is not a multiple of 16 (nothing changes then).</summary>
        public byte[] Update(byte[] src)
        {
            if (mode == NotStarted)
                return Nothing;
            src = src ?? Nothing;
            int len = src.Length;
            if (len % 16 != 0)
                return Nothing;
            var output = new byte[len];
            if (len == 0)
                return output;
            switch (mode)
            {
                case Mode.EcbEncrypt:
                case Mode.EcbDecrypt:
                    return blocks.Transform(src, 0, len, output, 0) ? output : Nothing;
                case Mode.CbcEncrypt:
                {
                    // (mbedtls_aes_crypt_cbc: each block XOR the IV, encrypted; the result is the next IV)
                    var block = new byte[16];
                    for (int at = 0; at < len; at += 16)
                    {
                        for (int i = 0; i < 16; i++)
                            block[i] = (byte)(src[at + i] ^ iv[i]);
                        if (!blocks.Transform(block, 0, 16, output, at))
                            return Nothing;
                        Buffer.BlockCopy(output, at, iv, 0, 16);
                    }
                    Array.Clear(block, 0, 16);
                    return output;
                }
                default:
                {
                    // (CBC decrypt: each block decrypted, XOR the block before it, the IV for the first; the last
                    // ciphertext block is the next IV)
                    if (!blocks.Transform(src, 0, len, output, 0))
                        return Nothing;
                    for (int i = 0; i < 16; i++)
                        output[i] ^= iv[i];
                    for (int at = 16; at < len; at++)
                        output[at] ^= src[at - 16];
                    Buffer.BlockCopy(src, len - 16, iv, 0, 16);
                    return output;
                }
            }
        }

        /// <summary>get_iv_state(): the IV the next CBC update starts from (the IV given to Start, then the last
        /// ciphertext block); an empty array in ECB or when not started.</summary>
        public byte[] GetIvState() =>
            mode == Mode.CbcEncrypt || mode == Mode.CbcDecrypt ? (byte[])iv.Clone() : Nothing;

        /// <summary>finish(): the context is free for another Start (Godot: mode MODE_MAX, the IV emptied).</summary>
        public void Finish()
        {
            mode = NotStarted;
            if (iv.Length > 0)
                Array.Clear(iv, 0, iv.Length);
            iv = Nothing;
            blocks?.Dispose();
            blocks = null;
        }
    }

    /// <summary>Godot's HashingContext (core/crypto/hashing_context.cpp): MD5, SHA-1 or SHA-256 over chunks given one
    /// by one. Misuse answers as Godot's: ERR_ALREADY_IN_USE for a second Start, ERR_UNAVAILABLE for a value that is
    /// no hash type, ERR_UNCONFIGURED for Update before Start, FAILED for an empty chunk, an empty array from Finish
    /// before Start.</summary>
    public sealed class HashingContext
    {
        public const int OK = 0, FAILED = 1, ERR_UNAVAILABLE = 2, ERR_UNCONFIGURED = 3, ERR_ALREADY_IN_USE = 22;

        static readonly byte[] Nothing = new byte[0];

        HashAlgorithm ctx;

        public int Start(HashType type)
        {
            if (ctx != null)
                return ERR_ALREADY_IN_USE;
            ctx = SystemCiphers.Hash(type);
            return ctx != null ? OK : ERR_UNAVAILABLE;
        }

        public int Update(byte[] chunk)
        {
            if (ctx == null)
                return ERR_UNCONFIGURED;
            if (chunk == null || chunk.Length == 0)
                return FAILED;
            return SystemCiphers.Feed(ctx, chunk) ? OK : FAILED;
        }

        /// <summary>finish(): the digest of everything given since Start (16, 20 or 32 bytes); the context is free
        /// for another Start.</summary>
        public byte[] Finish()
        {
            if (ctx == null)
                return Nothing;
            HashAlgorithm done = ctx;
            ctx = null;
            return SystemCiphers.Digest(done) ?? Nothing;
        }
    }

    /// <summary>Godot's HMACContext (modules/mbedtls/crypto_mbedtls.cpp HMACContextMbedTLS): HMAC-SHA1 or
    /// HMAC-SHA256 with a key of any size but 0, over data given one by one. Misuse answers as Godot's:
    /// ERR_FILE_ALREADY_IN_USE for a second Start, ERR_INVALID_PARAMETER for an empty key, for MD5 ("not a secure
    /// hash function") and for a value that is no hash type, and for an empty Update; ERR_INVALID_DATA for Update
    /// before Start; an empty array from Finish before Start.</summary>
    public sealed class HmacContext
    {
        public const int OK = 0, FAILED = 1, ERR_FILE_ALREADY_IN_USE = 11, ERR_INVALID_DATA = 30, ERR_INVALID_PARAMETER = 31;

        static readonly byte[] Nothing = new byte[0];

        HMAC ctx;

        public int Start(HashType type, byte[] key)
        {
            if (ctx != null)
                return ERR_FILE_ALREADY_IN_USE;
            if (key == null || key.Length == 0)
                return ERR_INVALID_PARAMETER;
            if (type != HashType.Sha1 && type != HashType.Sha256)
                return ERR_INVALID_PARAMETER;
            ctx = SystemCiphers.Hmac(type, key);
            return ctx != null ? OK : FAILED;
        }

        public int Update(byte[] data)
        {
            if (ctx == null)
                return ERR_INVALID_DATA;
            if (data == null || data.Length == 0)
                return ERR_INVALID_PARAMETER;
            return SystemCiphers.Feed(ctx, data) ? OK : FAILED;
        }

        /// <summary>finish(): the HMAC of everything given since Start (20 or 32 bytes); the context is free for
        /// another Start.</summary>
        public byte[] Finish()
        {
            if (ctx == null)
                return Nothing;
            HMAC done = ctx;
            ctx = null;
            return SystemCiphers.Digest(done) ?? Nothing;
        }

        /// <summary>Frees a started context without its digest (Godot's destructor: GCrypto.HmacDigest after an Update
        /// it refused).</summary>
        internal void Discard()
        {
            ctx?.Dispose();
            ctx = null;
        }
    }
}
