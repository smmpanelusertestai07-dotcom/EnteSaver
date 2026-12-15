// WolfArena.Core.Crypto, not Godot's: an RSA key whose private part the game never holds. It stays where it was made
// (the phone's key store: WolfArena.Net's AndroidKeys over Android Keystore, for an account key behind
// WolfArena.Net.Protocol's IdentityKeys), and a CryptoKey made with CryptoKey.Held signs and decrypts through the
// IHeldRsaKey that keeps it. GCrypto takes it as a key it holds itself: the same PKCS#1 v1.5 block for a signature
// (the keeper is given its DigestInfo and pads it as EMSA-PKCS1-v1_5 does), the signature checked with the public key
// before it is given (as mbedtls checks its own), the same ciphertext checks before a decryption; so every signature
// and message is what the key file's would be for the game's server, the relay and the other phones (Goldens/Crypto:
// Tests/Core.Crypto/HeldKeyTests). Its public text is Godot's (SaveToString(true)); its private text is ""
// (SaveToString(false)): nothing of the private key is ever in the game's memory or files.
namespace WolfArena.Core.Crypto
{
    /// <summary>The keeper of a private RSA key the game cannot read (CryptoKey.Held): its two private-key operations,
    /// each answered on the calling thread. A failure is null (GCrypto also takes an exception as a failure: an empty
    /// array, as for any other).</summary>
    public interface IHeldRsaKey
    {
        /// <summary>RSASSA-PKCS1-v1_5's private-key operation over `digestInfo` (the DER DigestInfo of a digest, which the
        /// keeper pads as EMSA-PKCS1-v1_5: 0x00 0x01, 0xFF bytes, 0x00, then these bytes): the signature, as many bytes as
        /// the modulus; null when it could not sign.</summary>
        byte[] SignDigestInfo(byte[] digestInfo);

        /// <summary>RSAES-PKCS1-v1_5 decryption of `cipher` (as many bytes as the modulus, below it): the message; null
        /// when it could not, or when the block is not padded so (0x00 0x02, at least 8 bytes that are not 0, a 0).</summary>
        byte[] DecryptPkcs1(byte[] cipher);
    }
}
