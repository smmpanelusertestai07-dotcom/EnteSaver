// WolfArena.Core.Crypto: its tests reach the internal DER / PEM codec (KeyCodec, Pem, Der) and, from STEP 1c,
// the RSA backend: they are checked against Godot's goldens directly, not only through CryptoKey.
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("WolfArena.Core.Crypto.Tests")]
