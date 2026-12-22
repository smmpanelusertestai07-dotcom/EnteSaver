// A new account's RSA key made by the phone's own system (Core.Crypto's IRsaKeyMaker, which GCrypto.GenerateRsa asks
// first; KeyMaker.cs there says why): java.security.KeyPairGenerator through Unity's JNI, no plugin, no other library, no
// permission. Android's default RSA generator is native code with its own cryptographic random numbers (Conscrypt over
// BoringSSL: what the phone makes its TLS keys with), e 65537. The key is the game's as before: its PKCS#8 bytes come over
// JNI, the array in Java and the copy in between are overwritten here and the last one by GenerateRsa once it has read the
// key; nothing of it is logged, thrown or kept in Java, and it goes to the player's key file and nowhere else, as a key
// the game's own code made does. (AndroidKeys.cs is another thing: keys that stay in the phone's key store.)
// Register (NetHost.Register, AppRoot's RegisterNet step) sets it on an Android phone; the Editor and desktops have none.
// Asked on the Cloud's worker thread, which is attached to Java for the call and let go after it
// (AndroidJNI.InvokeAttached). A failure is null and one log line; the game's own code then makes the key.
// Tests: Tests/Net/AndroidRsaTests (the Editor's side), Tests/Core.Crypto/KeyMakerTests (what GenerateRsa takes).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net
{
    public sealed class AndroidRsa : IRsaKeyMaker
    {
        readonly ILog log;

        public AndroidRsa(ILog log)
        {
            this.log = log;
        }

        /// <summary>RegisterNet's step (NetHost.Register): on an Android phone GCrypto.KeyMaker is the phone's system;
        /// elsewhere nothing.</summary>
        public static void Register()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            Services.TryGet(out ILog log);
            GCrypto.KeyMaker = new AndroidRsa(log);
#endif
        }

        public byte[] MakePkcs8(int bits)
        {
            byte[] made = null;
            Attached(() =>
            {
                try
                {
                    made = Make(bits);
                }
                catch (Exception e)
                {
                    log?.Warn("AndroidRsa: the phone's system made no key: " + e.Message);
                }
            });
            return made;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        const string GENERATOR = "java/security/KeyPairGenerator";

        static void Attached(Action run) => AndroidJNI.InvokeAttached(run);

        /// <summary>KeyPairGenerator.getInstance("RSA"), initialize(bits), generateKeyPair().getPrivate().getEncoded(), by
        /// their exact JNI signatures, in a local frame of its own (every Java object of the call is let go at its end).</summary>
        static byte[] Make(int bits)
        {
            if (AndroidJNI.PushLocalFrame(16) != 0)
            {
                AndroidKeys.Thrown("PushLocalFrame");
                return null;
            }
            try
            {
                IntPtr type = AndroidJNI.FindClass(GENERATOR);
                AndroidKeys.Thrown("FindClass " + GENERATOR);
                IntPtr getInstance = AndroidJNI.GetStaticMethodID(type, "getInstance", "(Ljava/lang/String;)Ljava/security/KeyPairGenerator;");
                AndroidKeys.Thrown(GENERATOR + ".getInstance");
                IntPtr rsa = AndroidJNI.NewStringUTF("RSA");
                AndroidKeys.Thrown("NewStringUTF");
                IntPtr generator = AndroidJNI.CallStaticObjectMethod(type, getInstance, new[] { new jvalue { l = rsa } });
                AndroidKeys.Thrown(GENERATOR + ".getInstance");
                AndroidKeys.CallVoid(There(generator), GENERATOR, "initialize", "(I)V", new jvalue { i = bits });
                IntPtr pair = AndroidKeys.CallObject(generator, GENERATOR, "generateKeyPair", "()Ljava/security/KeyPair;");
                IntPtr key = AndroidKeys.CallObject(There(pair), "java/security/KeyPair", "getPrivate", "()Ljava/security/PrivateKey;");
                return Taken(There(AndroidKeys.CallObject(There(key), "java/security/Key", "getEncoded", "()[B")));
            }
            finally
            {
                AndroidJNI.PopLocalFrame(IntPtr.Zero);
            }
        }

        /// <summary>The object a call gave (JNI takes no null target).</summary>
        static IntPtr There(IntPtr got) => got != IntPtr.Zero ? got : throw new InvalidOperationException("Java gave none");

        /// <summary>The bytes of the Java byte[] that holds the private key; that array is overwritten (Arrays.fill), and so
        /// is the copy JNI gives.</summary>
        static byte[] Taken(IntPtr array)
        {
            sbyte[] java = AndroidJNI.FromSByteArray(array);
            AndroidKeys.Thrown("FromSByteArray");
            try
            {
                IntPtr arrays = AndroidJNI.FindClass("java/util/Arrays");
                AndroidKeys.Thrown("FindClass java/util/Arrays");
                IntPtr fill = AndroidJNI.GetStaticMethodID(arrays, "fill", "([BB)V");
                AndroidKeys.Thrown("java/util/Arrays.fill");
                AndroidJNI.CallStaticVoidMethod(arrays, fill, new[] { new jvalue { l = array }, new jvalue { b = 0 } });
                AndroidKeys.Thrown("java/util/Arrays.fill");
                var der = new byte[java.Length];
                Buffer.BlockCopy(java, 0, der, 0, java.Length);
                return der;
            }
            finally
            {
                Array.Clear(java, 0, java.Length);
            }
        }
#else
        // ---------------------------------------------------------------- not a phone: the game's own code makes the key

        static void Attached(Action run) => run();

        static byte[] Make(int bits) => null;
#endif
    }
}
