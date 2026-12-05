// CONTRACT (relay lane fills it): Assets/WolfArena/Scripts/Core.Crypto/GodotCrypto.cs, assembly WolfArena.Core.Crypto
// (engine-free; references WolfArena.Core only). Implemented over System.Security.Cryptography plus the relay
// lane's own DER / PEM codec behind an internal backend interface (no third-party code; BouncyCastle only if
// the system RSA fails a golden or the IL2CPP golden runner: owner decision 3).
// Godot's Crypto, CryptoKey, AESContext, HashingContext and HMACContext with Godot's exact outputs: a key's
// PEM text must be the same characters Godot writes (a player id is the SHA-256 of that text), RSA is
// PKCS#1 v1.5, AES has no padding (the GDScript pads), errors come back the way Godot returns them.
// STEP 1c: CryptoKey and GCrypto's RSA (Rsa.cs, SystemRsa.cs); STEP 1d: AES, hashing, HMAC, random bytes, compare.
using System;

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

        /// <summary>load(path): the file's bytes (and a 0 byte) through IFileStore, as Godot's FileAccess reads
        /// user:// (cloud.gd _begin_identity: saved.load(_key_path())). A file that cannot be opened:
        /// ERR_INVALID_PARAMETER, and nothing changes.</summary>
        public int Load(string path, bool publicOnly = false)
        {
            byte[] file = null;
            if (!string.IsNullOrEmpty(path) && Services.TryGet(out IFileStore files))
                file = files.ReadBytes(path);
            if (file == null)
            {
                loadError = "no file";
                return ERR_INVALID_PARAMETER;
            }
            byte[] buffer = KeyCodec.FileBuffer(file);
            int err = Parse(buffer, publicOnly);
            // (Godot zeroizes what it read: mbedtls_platform_zeroize)
            Array.Clear(buffer, 0, buffer.Length);
            Array.Clear(file, 0, file.Length);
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
        }
    }

    /// <summary>Godot's Crypto (CryptoMbedTLS). RSA is PKCS#1 v1.5 (signatures over SHA-256, MD5 or SHA-1
    /// digests; encryption with random padding) on the system's library (SystemRsa), with mbedtls's rules
    /// around it (Rsa): a failure gives what Godot gives, an empty array, false or null.</summary>
    public static class GCrypto
    {
        static readonly byte[] Nothing = new byte[0];

        /// <summary>The RSA operations that need the private key, and making keys: the system's.</summary>
        internal static readonly IRsaBackend Backend = new SystemRsa();

        public static byte[] GenerateRandomBytes(int size) => throw new NotImplementedException();

        /// <summary>generate_rsa(bits): mbedtls_rsa_gen_key(bits, 65537), null for a size it refuses (an odd
        /// number of bits, fewer than 1024: Goldens/Crypto "generate_size"; and here, more than 8192, which Godot
        /// could neither load nor save). The key is checked as mbedtls checks the keys it makes: e 65537, n of
        /// exactly `bits` bits, its private text loads again, its CRT numbers work. Slow, and slower than Godot's
        /// (a random prime search: for a 2048-bit key about a second in the Editor's Mono, where mbedtls takes
        /// about 0.1 s): cloud.gd makes it on a worker thread.</summary>
        public static CryptoKey GenerateRsa(int bits)
        {
            if (bits < 1024 || bits > KeyCodec.MpiMaxSize * 8 || bits % 2 != 0)
                return null;
            RsaKeyData made = Backend.Generate(bits);
            if (made == null || made.E.Length != 3 || made.E[0] != 1 || made.E[1] != 0 || made.E[2] != 1)
                return null;
            if (made.N.Length != (bits + 7) / 8 || (made.N[0] >> ((bits - 1) % 8)) != 1)
                return null;
            if (KeyCodec.ParsePrivate(KeyCodec.TextBuffer(KeyCodec.PrivatePem(made)), out _) == null || Rsa.CrtKey(made) == null)
                return null;
            return new CryptoKey(made);
        }

        /// <summary>sign(hash type, digest, key): the PKCS#1 v1.5 signature of a digest of the hash type's size,
        /// with a key that is not public only; mbedtls checks it with the public key before it gives it (and so
        /// does this). Empty on any failure.</summary>
        public static byte[] Sign(HashType hash, byte[] digest, CryptoKey key)
        {
            if (key == null || key.IsPublicOnly())
                return Nothing;
            RsaKeyData k = key.Key;
            if (k == null || !k.IsPrivate)
                return Nothing;
            byte[] block = Rsa.SignatureBlock(hash, digest, k.N.Length);
            RsaKeyData crt = block == null ? null : key.CrtKey;
            if (crt == null)
                return Nothing;
            byte[] signature = Backend.Sign(crt, hash, digest, block);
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
        /// modulus's size and below n, padded as mbedtls reads it; the message, or empty.</summary>
        public static byte[] Decrypt(CryptoKey key, byte[] ciphertext)
        {
            if (key == null || key.IsPublicOnly())
                return Nothing;
            RsaKeyData k = key.Key;
            if (k == null || !k.IsPrivate || ciphertext == null || ciphertext.Length != k.N.Length)
                return Nothing;
            RsaKeyData crt = Rsa.Below(ciphertext, k.N) ? key.CrtKey : null;
            if (crt == null)
                return Nothing;
            return Backend.Decrypt(crt, ciphertext) ?? Nothing;
        }

        public static byte[] HmacDigest(HashType hash, byte[] key, byte[] msg) => throw new NotImplementedException();
        public static bool ConstantTimeCompare(byte[] a, byte[] b) => throw new NotImplementedException();
    }

    public sealed class AesContext
    {
        public enum Mode { EcbEncrypt = 0, EcbDecrypt = 1, CbcEncrypt = 2, CbcDecrypt = 3 }
        public int Start(Mode mode, byte[] key, byte[] iv = null) => throw new NotImplementedException();
        public byte[] Update(byte[] src) => throw new NotImplementedException();   // a multiple of 16 bytes, else empty
        public byte[] GetIvState() => throw new NotImplementedException();
        public void Finish() => throw new NotImplementedException();
    }

    public sealed class HashingContext
    {
        public int Start(HashType type) => throw new NotImplementedException();
        public int Update(byte[] chunk) => throw new NotImplementedException();
        public byte[] Finish() => throw new NotImplementedException();
    }

    public sealed class HmacContext
    {
        public int Start(HashType type, byte[] key) => throw new NotImplementedException();
        public int Update(byte[] data) => throw new NotImplementedException();
        public byte[] Finish() => throw new NotImplementedException();
    }
}
