// Not in Godot (Tools/ported_from/unity_only.txt, the sp-secure lane): the cipher of the game's secret files
// (Save/SealedFileStore.cs, ISecretCipher) on an Android phone: AES-256-GCM with a key that Android's key store
// ("AndroidKeyStore", alias KEY_ALIAS) makes and keeps. The key never leaves the key store (it cannot be read out, and
// no backup carries it; nor do the files, which the backup rules keep off every backup and transfer:
// Editor/SecurityManifestSetup.cs).
//   - Seal: the key (made at the first seal when the key store has none; never made over one it has, nor after the key
//     store could not say), a cipher to which the key store gives a fresh random 12-byte IV, then that IV and the
//     ciphertext with its 16-byte tag. Open: the IV and the rest; null when the key is missing, a byte was changed or the
//     key store fails (SealedFileStore then keeps the file as it is: the carry-over rules hold it);
//   - nothing here throws: a failure is null, said in the log once with Java's words (never a file's bytes);
//   - every call runs one at a time, on the main thread at once and on any other thread attached for the call;
//   - nothing is asked of the key store until the first seal or open: while SealedFileStore.SEAL_SECRETS is off, a
//     phone never writes a sealed file, so this is never called;
//   - the Editor and every other platform have none (ForThisPhone: null).
// Tests: the sealing with a fake cipher (Tests/Save/SealedFileStoreTests.cs, Tests/App/SealedGameFilesTests.cs); this
// class's Java runs only on a phone (needs_integrator: the phone tests before the switch is turned on).
using System;
using System.Threading;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App
{
    /// <summary>The secret files' cipher in Android's key store: see the file's head.</summary>
    public sealed class AndroidSecretCipher : ISecretCipher
    {
        /// <summary>Android's key store provider.</summary>
        public const string STORE = "AndroidKeyStore";

        /// <summary>The files' key in the key store (another alias than the account keys': Net/AndroidKeys.cs).</summary>
        public const string KEY_ALIAS = "wa_files_v1";

        /// <summary>AES-GCM's IV the key store gives, and its tag.</summary>
        public const int IV_BYTES = 12, TAG_BITS = 128, KEY_BITS = 256;

        readonly ILog log;
        readonly int mainThread;
        readonly object gate = new object();
        bool said;

        AndroidSecretCipher(ILog log)
        {
            this.log = log;
            mainThread = Thread.CurrentThread.ManagedThreadId;
        }

        /// <summary>On an Android phone (a player build) the cipher, made on the main thread; null anywhere else.</summary>
        public static ISecretCipher ForThisPhone(ILog log)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidSecretCipher(log);
#else
            return null;
#endif
        }

        public byte[] Seal(byte[] plain) => plain == null ? null : Java("seal a file", () => SealHere(plain));

        public byte[] Open(byte[] sealedBody) =>
            sealedBody == null || sealedBody.Length <= IV_BYTES ? null : Java("open a file", () => OpenHere(sealedBody));

        /// <summary>One call to Java, one at a time: on the main thread at once, on another attached for the call. A
        /// failure is null, logged once with what it was.</summary>
        byte[] Java(string what, Func<byte[]> call)
        {
            lock (gate)
            {
                byte[] got = null;
                void Run()
                {
                    try
                    {
                        got = call();
                    }
                    catch (Exception e)
                    {
                        got = null;
                        if (!said)
                        {
                            said = true;
                            log?.Warn("[SealedFiles] the key store could not " + what + ": " + e.GetType().Name + " " + e.Message);
                        }
                    }
                }
                if (Thread.CurrentThread.ManagedThreadId == mainThread)
                    Run();
                else
                    Attached(Run);
                return got;
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // ---------------------------------------------------------------- Android (Java)

        const int KEYSTORE_SDK = 23;                       // KeyGenParameterSpec, AES-GCM in the key store (Android 6)
        const int PURPOSE_ENCRYPT = 1, PURPOSE_DECRYPT = 2;  // KeyProperties.PURPOSE_*
        const int ENCRYPT_MODE = 1, DECRYPT_MODE = 2;      // Cipher.*_MODE
        const string TRANSFORMATION = "AES/GCM/NoPadding";

        static void Attached(Action run) => AndroidJNI.InvokeAttached(run);

        static int Sdk()
        {
            using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                return version.GetStatic<int>("SDK_INT");
        }

        byte[] SealHere(byte[] plain)
        {
            if (Sdk() < KEYSTORE_SDK)
                return null;
            using (AndroidJavaObject keys = Loaded())
            {
                IntPtr key = KeyOf(keys, true);
                if (key == IntPtr.Zero)
                    return null;
                IntPtr input = AndroidJNI.ToSByteArray(Signed(plain));
                try
                {
                    using (var type = new AndroidJavaClass("javax.crypto.Cipher"))
                    using (AndroidJavaObject aes = type.CallStatic<AndroidJavaObject>("getInstance", TRANSFORMATION))
                    {
                        CallVoid(aes.GetRawObject(), "javax/crypto/Cipher", "init", "(ILjava/security/Key;)V",
                            new jvalue { i = ENCRYPT_MODE }, new jvalue { l = key });
                        byte[] iv = Bytes(CallObject(aes.GetRawObject(), "javax/crypto/Cipher", "getIV", "()[B"));
                        if (iv == null || iv.Length != IV_BYTES)
                            throw new InvalidOperationException("the key store gave an IV of " + (iv == null ? "none" : iv.Length + " bytes"));
                        byte[] body = Bytes(CallObject(aes.GetRawObject(), "javax/crypto/Cipher", "doFinal", "([B)[B", new jvalue { l = input }));
                        if (body == null || body.Length < TAG_BITS / 8)
                            return null;
                        var all = new byte[IV_BYTES + body.Length];
                        Buffer.BlockCopy(iv, 0, all, 0, IV_BYTES);
                        Buffer.BlockCopy(body, 0, all, IV_BYTES, body.Length);
                        return all;
                    }
                }
                finally
                {
                    AndroidJNI.DeleteLocalRef(input);
                    AndroidJNI.DeleteLocalRef(key);
                }
            }
        }

        byte[] OpenHere(byte[] sealedBody)
        {
            if (Sdk() < KEYSTORE_SDK)
                return null;
            using (AndroidJavaObject keys = Loaded())
            {
                IntPtr key = KeyOf(keys, false);
                if (key == IntPtr.Zero)
                    return null;
                var iv = new byte[IV_BYTES];
                var body = new byte[sealedBody.Length - IV_BYTES];
                Buffer.BlockCopy(sealedBody, 0, iv, 0, IV_BYTES);
                Buffer.BlockCopy(sealedBody, IV_BYTES, body, 0, body.Length);
                IntPtr ivJava = AndroidJNI.ToSByteArray(Signed(iv));
                IntPtr input = AndroidJNI.ToSByteArray(Signed(body));
                IntPtr spec = IntPtr.Zero;
                try
                {
                    spec = NewObject("javax/crypto/spec/GCMParameterSpec", "(I[B)V", new jvalue { i = TAG_BITS }, new jvalue { l = ivJava });
                    using (var type = new AndroidJavaClass("javax.crypto.Cipher"))
                    using (AndroidJavaObject aes = type.CallStatic<AndroidJavaObject>("getInstance", TRANSFORMATION))
                    {
                        CallVoid(aes.GetRawObject(), "javax/crypto/Cipher", "init", "(ILjava/security/Key;Ljava/security/spec/AlgorithmParameterSpec;)V",
                            new jvalue { i = DECRYPT_MODE }, new jvalue { l = key }, new jvalue { l = spec });
                        return Bytes(CallObject(aes.GetRawObject(), "javax/crypto/Cipher", "doFinal", "([B)[B", new jvalue { l = input }));
                    }
                }
                finally
                {
                    if (spec != IntPtr.Zero)
                        AndroidJNI.DeleteLocalRef(spec);
                    AndroidJNI.DeleteLocalRef(input);
                    AndroidJNI.DeleteLocalRef(ivJava);
                    AndroidJNI.DeleteLocalRef(key);
                }
            }
        }

        /// <summary>The app's key store, loaded (KeyStore.load(null)).</summary>
        static AndroidJavaObject Loaded()
        {
            using (var type = new AndroidJavaClass("java.security.KeyStore"))
            {
                AndroidJavaObject keys = type.CallStatic<AndroidJavaObject>("getInstance", STORE);
                try
                {
                    CallVoid(keys.GetRawObject(), "java/security/KeyStore", "load", "(Ljava/security/KeyStore$LoadStoreParameter;)V",
                        new jvalue { l = IntPtr.Zero });
                    return keys;
                }
                catch
                {
                    keys.Dispose();
                    throw;
                }
            }
        }

        /// <summary>The files' key (a local reference the caller deletes), or IntPtr.Zero. `make`: made when the key store
        /// says surely that it has none (containsAlias false); never when it has one it cannot give, nor when it fails to
        /// say (both throw), so a key that a later run could still use is never replaced.</summary>
        static IntPtr KeyOf(AndroidJavaObject keys, bool make)
        {
            IntPtr name = AndroidJNI.NewStringUTF(KEY_ALIAS);
            try
            {
                bool has = AndroidJNI.CallBooleanMethod(keys.GetRawObject(),
                    MethodOf("java/security/KeyStore", "containsAlias", "(Ljava/lang/String;)Z"), new[] { new jvalue { l = name } });
                Thrown("KeyStore.containsAlias");
                if (has)
                {
                    IntPtr key = CallObject(keys.GetRawObject(), "java/security/KeyStore", "getKey", "(Ljava/lang/String;[C)Ljava/security/Key;",
                        new jvalue { l = name }, new jvalue { l = IntPtr.Zero });
                    if (key == IntPtr.Zero)
                        throw new InvalidOperationException("the key store has the files' key but did not give it");
                    return key;
                }
                if (!make)
                    return IntPtr.Zero;
                using (var builder = new AndroidJavaObject("android.security.keystore.KeyGenParameterSpec$Builder", KEY_ALIAS, PURPOSE_ENCRYPT | PURPOSE_DECRYPT))
                {
                    using (builder.Call<AndroidJavaObject>("setBlockModes", new object[] { new[] { "GCM" } }))
                    using (builder.Call<AndroidJavaObject>("setEncryptionPaddings", new object[] { new[] { "NoPadding" } }))
                    using (builder.Call<AndroidJavaObject>("setKeySize", KEY_BITS))
                    using (builder.Call<AndroidJavaObject>("setRandomizedEncryptionRequired", true))
                    {
                    }
                    using (AndroidJavaObject spec = builder.Call<AndroidJavaObject>("build"))
                    using (var generatorType = new AndroidJavaClass("javax.crypto.KeyGenerator"))
                    using (AndroidJavaObject generator = generatorType.CallStatic<AndroidJavaObject>("getInstance", "AES", STORE))
                    {
                        CallVoid(generator.GetRawObject(), "javax/crypto/KeyGenerator", "init", "(Ljava/security/spec/AlgorithmParameterSpec;)V",
                            new jvalue { l = spec.GetRawObject() });
                        IntPtr made = CallObject(generator.GetRawObject(), "javax/crypto/KeyGenerator", "generateKey", "()Ljavax/crypto/SecretKey;");
                        if (made == IntPtr.Zero)
                            throw new InvalidOperationException("the key store made no key");
                        return made;
                    }
                }
            }
            finally
            {
                AndroidJNI.DeleteLocalRef(name);
            }
        }

        // ---------------------------------------------------------------- JNI by exact signatures (as Net/AndroidKeys.cs)

        static IntPtr MethodOf(string owner, string method, string signature)
        {
            IntPtr type = AndroidJNI.FindClass(owner);
            Thrown("FindClass " + owner);
            try
            {
                IntPtr id = AndroidJNI.GetMethodID(type, method, signature);
                Thrown(owner + "." + method);
                return id;
            }
            finally
            {
                AndroidJNI.DeleteLocalRef(type);
            }
        }

        static void CallVoid(IntPtr target, string owner, string method, string signature, params jvalue[] args)
        {
            AndroidJNI.CallVoidMethod(target, MethodOf(owner, method, signature), args);
            Thrown(owner + "." + method);
        }

        /// <summary>The object the call gives: a local reference the caller deletes (IntPtr.Zero for null).</summary>
        static IntPtr CallObject(IntPtr target, string owner, string method, string signature, params jvalue[] args)
        {
            IntPtr got = AndroidJNI.CallObjectMethod(target, MethodOf(owner, method, signature), args);
            Thrown(owner + "." + method);
            return got;
        }

        /// <summary>A new object of the public class `owner` by its constructor's exact signature: a local reference the
        /// caller deletes.</summary>
        static IntPtr NewObject(string owner, string signature, params jvalue[] args)
        {
            IntPtr type = AndroidJNI.FindClass(owner);
            Thrown("FindClass " + owner);
            try
            {
                IntPtr constructor = AndroidJNI.GetMethodID(type, "<init>", signature);
                Thrown(owner + ".<init>");
                IntPtr made = AndroidJNI.NewObject(type, constructor, args);
                Thrown("new " + owner);
                return made;
            }
            finally
            {
                AndroidJNI.DeleteLocalRef(type);
            }
        }

        /// <summary>What Java threw in the call before, as an exception here (cleared in Java), with Java's words.</summary>
        static void Thrown(string where)
        {
            IntPtr thrown = AndroidJNI.ExceptionOccurred();
            if (thrown == IntPtr.Zero)
                return;
            AndroidJNI.ExceptionClear();
            string what = "";
            IntPtr objectType = AndroidJNI.FindClass("java/lang/Object");
            IntPtr toString = objectType != IntPtr.Zero ? AndroidJNI.GetMethodID(objectType, "toString", "()Ljava/lang/String;") : IntPtr.Zero;
            IntPtr text = toString != IntPtr.Zero ? AndroidJNI.CallObjectMethod(thrown, toString, Array.Empty<jvalue>()) : IntPtr.Zero;
            if (AndroidJNI.ExceptionOccurred() != IntPtr.Zero)
                AndroidJNI.ExceptionClear();
            else if (text != IntPtr.Zero)
                what = AndroidJNI.GetStringUTFChars(text);
            if (text != IntPtr.Zero)
                AndroidJNI.DeleteLocalRef(text);
            if (objectType != IntPtr.Zero)
                AndroidJNI.DeleteLocalRef(objectType);
            AndroidJNI.DeleteLocalRef(thrown);
            throw new InvalidOperationException(where + ": " + what);
        }

        /// <summary>A Java byte[] (a local reference, deleted here) as bytes; null for none.</summary>
        static byte[] Bytes(IntPtr array)
        {
            if (array == IntPtr.Zero)
                return null;
            try
            {
                sbyte[] java = AndroidJNI.FromSByteArray(array);
                if (java == null)
                    return null;
                var bytes = new byte[java.Length];
                Buffer.BlockCopy(java, 0, bytes, 0, java.Length);
                return bytes;
            }
            finally
            {
                AndroidJNI.DeleteLocalRef(array);
            }
        }

        /// <summary>Bytes as Java's signed bytes (the same bits).</summary>
        static sbyte[] Signed(byte[] bytes)
        {
            var java = new sbyte[bytes.Length];
            Buffer.BlockCopy(bytes, 0, java, 0, bytes.Length);
            return java;
        }
#else
        static void Attached(Action run) => run();

        byte[] SealHere(byte[] plain) => null;

        byte[] OpenHere(byte[] sealedBody) => null;
#endif
    }
}
