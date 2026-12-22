// WolfArena.Core.Crypto, not Godot's: the seam for a system that makes the game's RSA keys faster than its own code does
// (GCrypto.KeyMaker, used by GCrypto.GenerateRsa). Godot's keys come from mbedtls in C, about 0.1 s for 2048 bits; the
// game's own code searches the two primes with big numbers in C#, about 1 s in the Editor's Mono and about a minute on
// the phone of the 21 Dec test, while the login shows CREATING... An Android phone's system has a native generator
// (WolfArena.Net's AndroidRsa over java.security.KeyPairGenerator); the Editor, a desktop and dotnet have none here and
// go on as before.
// The key is the same kind of key either way, and a player's account like any other: GenerateRsa reads the maker's answer
// with the codec that reads the key file and holds it to the checks its own keys pass (the size, e 65537, the CRT
// numbers) and to a signature, and everything after that (the key file's text, the player ID, the signatures, the sealed
// messages) is made from its numbers by the code that serves every other key. No answer, a wrong one or an exception:
// the game's own code makes the key, as without a maker.
namespace WolfArena.Core.Crypto
{
    /// <summary>A system that makes RSA keys (GCrypto.KeyMaker). Asked on the thread that called GCrypto.GenerateRsa (the
    /// Cloud's worker).</summary>
    public interface IRsaKeyMaker
    {
        /// <summary>A new RSA key of `bits` bits with the public exponent 65537, from the system's own cryptographic
        /// generator: its private key as an unencrypted PKCS#8 PrivateKeyInfo's DER (what Java's Key.getEncoded gives), in
        /// an array nothing else keeps: GenerateRsa overwrites it once it has read the key. Null when none was made.
        /// Nothing of the key goes into a log line, an exception or a file.</summary>
        byte[] MakePkcs8(int bits);
    }
}
