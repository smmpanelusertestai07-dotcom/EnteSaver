// WolfArena.Core.Crypto: RSA on the system's library (System.Security.Cryptography) behind IRsaBackend: making a
// key, and the operations that need the private key. No third-party code (PLAN 12 decision 3). Two runtimes:
//  - Mono's class library, in the Unity Editor and under IL2CPP on the phone (the game itself):
//    RSACryptoServiceProvider is Mono.Security's RSAManaged (e = 65537 for a new key), whose RSA.DecryptValue is
//    the bare private-key operation (CRT, the input blinded). The game's own blocks go around it
//    (Rsa.SignatureBlock, Rsa.EncryptionMessage): Mono's PKCS#1 code reads paddings mbedtls refuses (a 0 among
//    the first 8 padding bytes, a short ciphertext) and finds hash names through CryptoConfig.
//  - CoreCLR under `dotnet test` has no bare operation (NotSupportedException): SignHash and Decrypt with PKCS#1
//    v1.5 go through OpenSSL there, whose rules for both are mbedtls's.
// GCrypto's checks before and after each call (Rsa) make the answers mbedtls's whatever the runtime.
using System;
using System.Security.Cryptography;

namespace WolfArena.Core.Crypto
{
    /// <summary>RSA with a key's numbers, PKCS#1 v1.5, as GCrypto needs it. Every call answers null on a failure
    /// (Godot gives null or an empty array, never an exception). Sign and Decrypt take the key as Rsa.CrtKey gives
    /// it (numbers that agree with each other, dp, dq and qinv reduced).</summary>
    internal interface IRsaBackend
    {
        /// <summary>A new key of `bits` bits with the public exponent 65537.</summary>
        RsaKeyData Generate(int bits);

        /// <summary>The private-key operation on `block` (Rsa.SignatureBlock of `digest`): the signature.</summary>
        byte[] Sign(RsaKeyData crtKey, HashType hash, byte[] digest, byte[] block);

        /// <summary>The message in `cipher` (the modulus's size, below n) by mbedtls's padding rules.</summary>
        byte[] Decrypt(RsaKeyData crtKey, byte[] cipher);

        /// <summary>`message` (at most the modulus's size - 11 bytes) encrypted with the key's public part,
        /// random padding.</summary>
        byte[] Encrypt(RsaKeyData key, byte[] message);
    }

    internal sealed class SystemRsa : IRsaBackend
    {
        /// <summary>Set once the runtime showed it has no bare private-key operation (CoreCLR).</summary>
        static volatile bool noBareOperation;

        /// <summary>Whether Sign and Decrypt use the bare private-key operation (RSA.DecryptValue: Mono), as far as
        /// the calls so far showed.</summary>
        internal static bool BareOperation => !noBareOperation;

        public RsaKeyData Generate(int bits)
        {
            try
            {
                using (var rsa = new RSACryptoServiceProvider(bits))
                {
                    RSAParameters made = rsa.ExportParameters(true);
                    return new RsaKeyData
                    {
                        N = Rsa.Trimmed(made.Modulus), E = Rsa.Trimmed(made.Exponent), D = Rsa.Trimmed(made.D),
                        P = Rsa.Trimmed(made.P), Q = Rsa.Trimmed(made.Q), DP = Rsa.Trimmed(made.DP),
                        DQ = Rsa.Trimmed(made.DQ), QP = Rsa.Trimmed(made.InverseQ),
                    };
                }
            }
            catch (Exception)
            {
                return null;        // (a size the system does not make)
            }
        }

        public byte[] Sign(RsaKeyData crtKey, HashType hash, byte[] digest, byte[] block)
        {
            try
            {
                using (RSACryptoServiceProvider rsa = Import(crtKey))
                {
                    if (Bare(rsa, block, out byte[] signature))
                        return signature;
                    return rsa.SignHash(digest, HashName(hash), RSASignaturePadding.Pkcs1);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public byte[] Decrypt(RsaKeyData crtKey, byte[] cipher)
        {
            try
            {
                using (RSACryptoServiceProvider rsa = Import(crtKey))
                {
                    if (Bare(rsa, cipher, out byte[] block))
                    {
                        // (mbedtls_rsa_private checks its answer with e and n before it uses it)
                        byte[] back = Rsa.PublicOp(crtKey, block);
                        return back != null && Rsa.Same(back, cipher) ? Rsa.EncryptionMessage(block) : null;
                    }
                    return rsa.Decrypt(cipher, RSAEncryptionPadding.Pkcs1);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public byte[] Encrypt(RsaKeyData key, byte[] message)
        {
            try
            {
                using (RSACryptoServiceProvider rsa = Import(key.PublicPart()))
                    return rsa.Encrypt(message, RSAEncryptionPadding.Pkcs1);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Mono's bare private-key operation (RSA.DecryptValue): true with its answer (the modulus's size),
        /// false where the runtime has none.</summary>
        static bool Bare(RSA rsa, byte[] input, out byte[] output)
        {
            output = null;
            if (noBareOperation)
                return false;
            try
            {
                output = rsa.DecryptValue(input);
            }
            catch (NotSupportedException)
            {
                noBareOperation = true;
                return false;
            }
            if (output == null || output.Length != input.Length)
                output = null;
            return true;
        }

        static RSACryptoServiceProvider Import(RsaKeyData key)
        {
            var rsa = new RSACryptoServiceProvider();
            try
            {
                rsa.ImportParameters(Parameters(key));
                return rsa;
            }
            catch
            {
                rsa.Dispose();
                throw;
            }
        }

        /// <summary>A key's numbers as ImportParameters wants them: d as long as the modulus, the CRT numbers half
        /// as long (rounded up), 0 bytes in front (CoreCLR refuses other lengths, so a key whose primes differ in
        /// length imports on Mono only; mbedtls_rsa_gen_key and the system libraries make them alike).</summary>
        static RSAParameters Parameters(RsaKeyData key)
        {
            var p = new RSAParameters { Modulus = key.N, Exponent = key.E };
            if (!key.IsPrivate)
                return p;
            int k = key.N.Length, half = (k + 1) / 2;
            p.D = Rsa.Padded(key.D, k);
            p.P = Rsa.Padded(key.P, half);
            p.Q = Rsa.Padded(key.Q, half);
            p.DP = Rsa.Padded(key.DP, half);
            p.DQ = Rsa.Padded(key.DQ, half);
            p.InverseQ = Rsa.Padded(key.QP, half);
            return p;
        }

        static HashAlgorithmName HashName(HashType hash) =>
            hash == HashType.Md5 ? HashAlgorithmName.MD5 : hash == HashType.Sha1 ? HashAlgorithmName.SHA1 : HashAlgorithmName.SHA256;
    }
}
