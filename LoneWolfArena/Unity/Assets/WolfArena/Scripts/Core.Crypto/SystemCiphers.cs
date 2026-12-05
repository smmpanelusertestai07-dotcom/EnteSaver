// WolfArena.Core.Crypto: the block cipher, the hashes, HMAC and the random generator behind AesContext,
// HashingContext, HmacContext and GCrypto, on the system's library (System.Security.Cryptography), as SystemRsa is
// for RSA. No third-party code (PLAN 12 decision 3). Godot's own rules around these calls (which sizes, which hash
// types, which error for which misuse, CBC's chaining and its IV state) are GodotCrypto.cs's; here only the
// primitives, the same bytes on every runtime the game meets: CoreCLR (OpenSSL) under dotnet test, Mono's managed
// classes in the Unity Editor and under IL2CPP on the phone (Assets/WolfArena/link.xml keeps the classes these
// factories make there: IL2CPP strips them otherwise).
using System;
using System.Security.Cryptography;

namespace WolfArena.Core.Crypto
{
    internal static class SystemCiphers
    {
        static readonly RandomNumberGenerator Rng = RandomNumberGenerator.Create();

        /// <summary>AES (FIPS-197) block by block with a key of 16 or 32 bytes: ECB without padding, encrypting or
        /// decrypting; null when the system refuses the key. GodotCrypto chains CBC itself over it, as mbedtls does,
        /// so its IV state is always its own.</summary>
        internal static AesBlocks AesEcb(byte[] key, bool encrypt)
        {
            System.Security.Cryptography.Aes aes = null;
            try
            {
                aes = System.Security.Cryptography.Aes.Create();
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                ICryptoTransform blocks = encrypt ? aes.CreateEncryptor(key, new byte[16]) : aes.CreateDecryptor(key, new byte[16]);
                return new AesBlocks(aes, blocks);
            }
            catch (Exception)
            {
                aes?.Dispose();
                return null;
            }
        }

        /// <summary>A new MD5, SHA-1 or SHA-256; null for a value that is no hash type (or one the system lacks).</summary>
        internal static HashAlgorithm Hash(HashType type)
        {
            try
            {
                switch (type)
                {
                    case HashType.Md5: return MD5.Create();
                    case HashType.Sha1: return SHA1.Create();
                    case HashType.Sha256: return SHA256.Create();
                    default: return null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>A new HMAC-SHA1 or HMAC-SHA256 with `key` (RFC 2104: a key longer than the hash's 64-byte block is
        /// hashed first); null for another hash type.</summary>
        internal static HMAC Hmac(HashType type, byte[] key)
        {
            try
            {
                switch (type)
                {
                    case HashType.Sha1: return new HMACSHA1(key);
                    case HashType.Sha256: return new HMACSHA256(key);
                    default: return null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>`data` added to a hash or an HMAC; false if the system failed.</summary>
        internal static bool Feed(HashAlgorithm hash, byte[] data)
        {
            try
            {
                hash.TransformBlock(data, 0, data.Length, null, 0);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>A hash's or an HMAC's digest of all it was given, the object freed; null if the system failed.</summary>
        internal static byte[] Digest(HashAlgorithm hash)
        {
            using (hash)
            {
                try
                {
                    hash.TransformFinalBlock(new byte[0], 0, 0);
                    return hash.Hash;
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        /// <summary>Fills `into` from the system's cryptographic generator (any thread).</summary>
        internal static void RandomBytes(byte[] into)
        {
            lock (Rng)
                Rng.GetBytes(into);
        }
    }

    /// <summary>One AES key's ECB transform, and the algorithm object it came from, kept alive and freed with it
    /// (Mono's transform reads the algorithm's mode at every block).</summary>
    internal sealed class AesBlocks : IDisposable
    {
        readonly SymmetricAlgorithm aes;
        readonly ICryptoTransform blocks;

        internal AesBlocks(SymmetricAlgorithm aes, ICryptoTransform blocks)
        {
            this.aes = aes;
            this.blocks = blocks;
        }

        /// <summary>`count` bytes (whole 16-byte blocks) of `input` from `inAt`, each block alone, into `output` at
        /// `outAt`; false if the system failed (never seen: then the caller answers as Godot does on an error).</summary>
        internal bool Transform(byte[] input, int inAt, int count, byte[] output, int outAt)
        {
            try
            {
                return blocks.TransformBlock(input, inAt, count, output, outAt) == count;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public void Dispose()
        {
            blocks.Dispose();
            aes.Dispose();
        }
    }
}
