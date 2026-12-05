// CONTRACT (relay lane fills it): Assets/WolfArena/Scripts/Core.Crypto/GodotCrypto.cs, assembly WolfArena.Core.Crypto
// (engine-free; references WolfArena.Core only). Implemented over System.Security.Cryptography plus the relay
// lane's own DER / PEM codec behind an internal backend interface (no third-party code; BouncyCastle only if
// the system RSA fails a golden or the IL2CPP golden runner: owner decision 3).
// Godot's Crypto, CryptoKey, AESContext, HashingContext and HMACContext with Godot's exact outputs: a key's
// PEM text must be the same characters Godot writes (a player id is the SHA-256 of that text), RSA is
// PKCS#1 v1.5, AES has no padding (the GDScript pads), errors come back the way Godot returns them.
using System;

namespace WolfArena.Core.Crypto
{
    public enum HashType { Md5 = 0, Sha1 = 1, Sha256 = 2 }   // HashingContext.HashType values

    public sealed class CryptoKey
    {
        public bool IsPublicOnly() => throw new NotImplementedException();
        public string SaveToString(bool publicOnly = false) => throw new NotImplementedException();
        public int LoadFromString(string pem, bool publicOnly = false) => throw new NotImplementedException();   // 0 = OK
    }

    public static class GCrypto
    {
        public static byte[] GenerateRandomBytes(int size) => throw new NotImplementedException();
        public static CryptoKey GenerateRsa(int bits) => throw new NotImplementedException();
        public static byte[] Sign(HashType hash, byte[] digest, CryptoKey key) => throw new NotImplementedException();
        public static bool Verify(HashType hash, byte[] digest, byte[] signature, CryptoKey key) => throw new NotImplementedException();
        public static byte[] Encrypt(CryptoKey key, byte[] plaintext) => throw new NotImplementedException();
        public static byte[] Decrypt(CryptoKey key, byte[] ciphertext) => throw new NotImplementedException();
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
