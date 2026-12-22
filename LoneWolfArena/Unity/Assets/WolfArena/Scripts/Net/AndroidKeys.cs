// The usec lane: the phone's key store for the account key (Net.Protocol's IIdentityKeystore; Identity/IdentityKey.cs and
// IdentityKeys.cs say what it is for): Android Keystore ("AndroidKeyStore") through Unity's JNI, no plugin and no other
// library. Its keys are RSA-2048 with e 65537, made in the phone's secure hardware (StrongBox where the phone has one,
// else its TEE; a phone without either keeps them in software; a key StrongBox made that does not sign and decrypt as an
// account's key must, IdentityKeys.Proves, is deleted and the TEE makes one), never exportable: they sign with
// NONEwithRSA and PKCS#1 v1.5 padding (the game gives the SHA-256 DigestInfo: the RSASSA-PKCS1-v1_5 / SHA-256 signature
// the game's server checks) and decrypt with RSA/ECB/PKCS1Padding (RSAES-PKCS1-v1_5, what the game's sealed secrets
// use). Every call that takes or is made on a key goes by its exact JNI signature on the public class that declares it
// (a key store's key is of a class the SDK does not name: nothing is looked up on it). Register (NetHost.Register,
// AppRoot's RegisterNet step) registers it on an Android phone, always (an account made while IdentityKeys' switch was
// on is found by its note whatever the switch is now), and sets IdentityKeys.KeystoreAsked from the launch
// (LAUNCH_EXTRA: a test build launched with `adb shell am start ... --ez wa_keystore true`; never in a release build).
// Elsewhere (the Editor, a desktop) there is none. Calls answer on the calling thread: the main thread, or Cloud's own
// key thread for Make (attached to Java for the call: AndroidJNI.InvokeAttached). Nothing throws: a failure is null or
// false, and the log says why. PublicKey says a key is not there only when the store is sure (SurelyNone: from Android
// 12; before it a store that was not reached answers the same, so such a key is "could not be asked for", and no
// account's note is ever taken for gone there). Tests: Tests/Net/AndroidKeysTests (the Editor's side); the phone's side
// at the integration (device steps in the lane's notes).
using System;
using System.Threading;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol;
#if UNITY_ANDROID && !UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine.Android;
using WolfArena.Core.Crypto;
#endif

namespace WolfArena.Net
{
    public sealed class AndroidKeys : IIdentityKeystore
    {
        /// <summary>The launch intent's boolean extra that turns the key store on for new accounts in this run of a test
        /// build (IdentityKeys.KeystoreAsked).</summary>
        public const string LAUNCH_EXTRA = "wa_keystore";

        /// <summary>Android's key store provider.</summary>
        public const string STORE = "AndroidKeyStore";

        /// <summary>The keys' size (the game's RSA-2048: Cloud.PK_LEN's public text).</summary>
        public const int KEY_BITS = 2048;

        /// <summary>Make keys in StrongBox where the phone has one (else, or when StrongBox makes none, in the TEE).</summary>
        public const bool STRONGBOX = true;

        /// <summary>Tests only: stands for the launch's extra (null: the launch intent is read).</summary>
        public static bool? AskedForTests;

        readonly ILog log;
        readonly int mainThread;
        bool? available;

        /// <summary>Made on the main thread (Register): calls from it go straight to Java, others attached for the call.</summary>
        public AndroidKeys(ILog log)
        {
            this.log = log;
            mainThread = Thread.CurrentThread.ManagedThreadId;
        }

        /// <summary>RegisterNet's step (NetHost.Register): on an Android phone the key store as the game's
        /// IIdentityKeystore, and this run's IdentityKeys.KeystoreAsked (AskedAtLaunch); elsewhere nothing.</summary>
        public static void Register()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            Services.TryGet(out ILog log);
            Services.TryGet(out IPlatform platform);
            Services.Register<IIdentityKeystore>(new AndroidKeys(log));
            IdentityKeys.KeystoreAsked = AskedAtLaunch(platform);
            if (IdentityKeys.KeystoreAsked)
                log?.Print("AndroidKeys: a new account keeps its key in the phone's key store in this run (" + LAUNCH_EXTRA + ")");
#endif
        }

        /// <summary>Whether this launch asked for the key store for new accounts: never in a release build
        /// (IPlatform.HasFeature("template_release")), else the launch intent's LAUNCH_EXTRA (false off Android and in the
        /// Editor).</summary>
        public static bool AskedAtLaunch(IPlatform platform)
        {
            if (platform == null || platform.HasFeature("template_release"))
                return false;
            return AskedForTests ?? ExtraAtLaunch();
        }

        /// <summary>Where a key is kept, for the log: KeyInfo.getSecurityLevel's `level` (Android 12 and up: 2 StrongBox,
        /// 1 the TEE, 0 software, else not known), or before that only whether it is inside secure hardware
        /// (`level` null: "hardware", TEE or StrongBox, or "software").</summary>
        public static string LevelName(int? level, bool insideSecureHardware)
        {
            if (level == null)
                return insideSecureHardware ? "hardware" : "software";
            switch (level.Value)
            {
                case 2:
                    return "strongbox";
                case 1:
                    return "tee";
                case 0:
                    return "software";
                default:
                    return "unknown";
            }
        }

        /// <summary>Android 6 and up with a key store that loads (asked once).</summary>
        public bool Available
        {
            get
            {
                if (available == null)
                    available = Java("look for the key store", AvailableHere, false);
                return available.Value;
            }
        }

        public byte[] Make(string alias) => Java("make a key", () => MakeHere(alias), null);

        public byte[] PublicKey(string alias, out bool failed)
        {
            bool notAsked = true;
            byte[] got = Java("read a public key", () =>
            {
                byte[] der = PublicKeyHere(alias, out bool fail);
                notAsked = fail;
                return der;
            }, null);
            failed = got == null && notAsked;
            return got;
        }

        public byte[] SignDigestInfo(string alias, byte[] digestInfo) => Java("sign", () => SignHere(alias, digestInfo), null);

        public byte[] DecryptPkcs1(string alias, byte[] cipher) => Java("decrypt", () => DecryptHere(alias, cipher), null);

        public bool Delete(string alias) => Java("delete a key", () => DeleteHere(alias), false);

        public string[] Aliases() => Java("list the keys", AliasesHere, Array.Empty<string>());

        public string Where(string alias) => Java("ask where a key is", () => WhereHere(alias), "unknown");

        /// <summary>One call to Java: on the main thread at once, on another attached for the call. A failure is
        /// `failed`, logged with what it was.</summary>
        T Java<T>(string what, Func<T> call, T failed)
        {
            T got = failed;
            void Run()
            {
                try
                {
                    got = call();
                }
                catch (Exception e)
                {
                    got = failed;
                    log?.Warn("AndroidKeys: could not " + what + ": " + e.Message);
                }
            }
            if (Thread.CurrentThread.ManagedThreadId == mainThread)
                Run();
            else
                Attached(Run);
            return got;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // ---------------------------------------------------------------- Android (Java)

        const int KEYSTORE_SDK = 23;              // KeyGenParameterSpec (Android 6)
        const int STRONGBOX_SDK = 28;             // setIsStrongBoxBacked, PackageManager.FEATURE_STRONGBOX_KEYSTORE (Android 9)
        const int LEVEL_SDK = 31;                 // KeyInfo.getSecurityLevel (Android 12)
        const int SURE_SDK = 31;                  // Android 12's key store: getKey's null means no such key (SurelyNone)
        const int PURPOSE_DECRYPT = 2, PURPOSE_SIGN = 4;   // KeyProperties.PURPOSE_*
        const int DECRYPT_MODE = 2;               // Cipher.DECRYPT_MODE
        const string STRONGBOX_FEATURE = "android.hardware.strongbox_keystore";

        static void Attached(Action run) => AndroidJNI.InvokeAttached(run);

        /// <summary>The launch intent's LAUNCH_EXTRA (false when missing or unreadable).</summary>
        static bool ExtraAtLaunch()
        {
            try
            {
                var activity = AndroidApplication.currentActivity;   // Unity's own: not disposed here
                using (var intent = activity != null ? activity.Call<AndroidJavaObject>("getIntent") : null)
                    return intent != null && intent.Call<bool>("getBooleanExtra", LAUNCH_EXTRA, false);
            }
            catch (Exception e)
            {
                Debug.LogWarning("AndroidKeys: the launch's " + LAUNCH_EXTRA + " could not be read (" + e.Message + ")");
                return false;
            }
        }

        static int Sdk()
        {
            using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                return version.GetStatic<int>("SDK_INT");
        }

        static bool AvailableHere()
        {
            if (Sdk() < KEYSTORE_SDK)
                return false;
            using (Loaded())
                return true;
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

        static bool Contains(AndroidJavaObject keys, string alias)
        {
            IntPtr name = AndroidJNI.NewStringUTF(alias);
            try
            {
                bool there = AndroidJNI.CallBooleanMethod(keys.GetRawObject(),
                    MethodOf("java/security/KeyStore", "containsAlias", "(Ljava/lang/String;)Z"), new[] { new jvalue { l = name } });
                Thrown("KeyStore.containsAlias");
                return there;
            }
            finally
            {
                AndroidJNI.DeleteLocalRef(name);
            }
        }

        /// <summary>The private key under `alias` (a local reference the caller deletes), or IntPtr.Zero.</summary>
        static IntPtr PrivateKey(AndroidJavaObject keys, string alias)
        {
            IntPtr name = AndroidJNI.NewStringUTF(alias);
            try
            {
                return CallObject(keys.GetRawObject(), "java/security/KeyStore", "getKey", "(Ljava/lang/String;[C)Ljava/security/Key;",
                    new jvalue { l = name }, new jvalue { l = IntPtr.Zero });
            }
            finally
            {
                AndroidJNI.DeleteLocalRef(name);
            }
        }

        byte[] MakeHere(string alias)
        {
            using (AndroidJavaObject keys = Loaded())
            {
                if (Contains(keys, alias))
                    CallString(keys, "deleteEntry", alias);
            }
            bool wanted = STRONGBOX;                  // (a local: the const alone would make code unreachable)
            if (wanted && HasStrongBox())
            {
                byte[] strong = Generate(alias, true);
                if (strong != null && IdentityKeys.Proves(CryptoKey.Held(strong, new Here(alias))))
                    return strong;
                if (strong != null)
                {
                    log?.Warn("AndroidKeys: StrongBox's key does not sign and decrypt as an account's key must; the TEE makes it");
                    DeleteHere(alias);
                }
            }
            return Generate(alias, false);
        }

        /// <summary>A key being made (MakeHere's proof), asked on this thread as it is: MakeHere is a call to Java already.</summary>
        sealed class Here : IHeldRsaKey
        {
            readonly string alias;

            internal Here(string alias)
            {
                this.alias = alias;
            }

            public byte[] SignDigestInfo(byte[] digestInfo) => SignHere(alias, digestInfo);

            public byte[] DecryptPkcs1(byte[] cipher) => DecryptHere(alias, cipher);
        }

        /// <summary>KeyPairGenerator("RSA", AndroidKeyStore) with the key's spec: its public key's DER, or null (the
        /// log says why; a key left half made is deleted).</summary>
        byte[] Generate(string alias, bool strongBox)
        {
            try
            {
                using (var builder = new AndroidJavaObject("android.security.keystore.KeyGenParameterSpec$Builder", alias, PURPOSE_SIGN | PURPOSE_DECRYPT))
                using (var rsaType = new AndroidJavaClass("java.security.spec.RSAKeyGenParameterSpec"))
                using (AndroidJavaObject f4 = rsaType.GetStatic<AndroidJavaObject>("F4"))
                using (var rsa = new AndroidJavaObject("java.security.spec.RSAKeyGenParameterSpec", KEY_BITS, f4))
                {
                    using (builder.Call<AndroidJavaObject>("setAlgorithmParameterSpec", rsa))
                    using (builder.Call<AndroidJavaObject>("setDigests", new object[] { new[] { "NONE", "SHA-256" } }))
                    using (builder.Call<AndroidJavaObject>("setSignaturePaddings", new object[] { new[] { "PKCS1" } }))
                    using (builder.Call<AndroidJavaObject>("setEncryptionPaddings", new object[] { new[] { "PKCS1Padding" } }))
                    {
                    }
                    if (strongBox)
                    {
                        using (builder.Call<AndroidJavaObject>("setIsStrongBoxBacked", true))
                        {
                        }
                    }
                    using (AndroidJavaObject spec = builder.Call<AndroidJavaObject>("build"))
                    using (var generatorType = new AndroidJavaClass("java.security.KeyPairGenerator"))
                    using (AndroidJavaObject generator = generatorType.CallStatic<AndroidJavaObject>("getInstance", "RSA", STORE))
                    {
                        CallVoid(generator.GetRawObject(), "java/security/KeyPairGenerator", "initialize",
                            "(Ljava/security/spec/AlgorithmParameterSpec;)V", new jvalue { l = spec.GetRawObject() });
                        IntPtr pair = CallObject(generator.GetRawObject(), "java/security/KeyPairGenerator", "generateKeyPair", "()Ljava/security/KeyPair;");
                        try
                        {
                            IntPtr pub = CallObject(pair, "java/security/KeyPair", "getPublic", "()Ljava/security/PublicKey;");
                            try
                            {
                                return Bytes(CallObject(pub, "java/security/Key", "getEncoded", "()[B"));
                            }
                            finally
                            {
                                AndroidJNI.DeleteLocalRef(pub);
                            }
                        }
                        finally
                        {
                            AndroidJNI.DeleteLocalRef(pair);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                log?.Warn("AndroidKeys: no key made" + (strongBox ? " in StrongBox" : "") + ": " + e.Message);
                try
                {
                    DeleteHere(alias);
                }
                catch (Exception)
                {
                    // (nothing more to do: an entry left is the game's, and DELETE MY DATA deletes it)
                }
                return null;
            }
        }

        static bool HasStrongBox()
        {
            if (Sdk() < STRONGBOX_SDK)
                return false;
            using (AndroidJavaObject context = AndroidApplication.currentContext?.Call<AndroidJavaObject>("getApplicationContext"))
            using (AndroidJavaObject packages = context?.Call<AndroidJavaObject>("getPackageManager"))
            {
                if (packages == null)
                    return false;
                IntPtr feature = AndroidJNI.NewStringUTF(STRONGBOX_FEATURE);
                try
                {
                    bool has = AndroidJNI.CallBooleanMethod(packages.GetRawObject(),
                        MethodOf("android/content/pm/PackageManager", "hasSystemFeature", "(Ljava/lang/String;)Z"), new[] { new jvalue { l = feature } });
                    Thrown("PackageManager.hasSystemFeature");
                    return has;
                }
                finally
                {
                    AndroidJNI.DeleteLocalRef(feature);
                }
            }
        }

        static byte[] PublicKeyHere(string alias, out bool failed)
        {
            failed = true;
            using (AndroidJavaObject keys = Loaded())
            {
                if (!Contains(keys, alias))
                {
                    failed = !SurelyNone(keys, alias);
                    return null;
                }
                IntPtr name = AndroidJNI.NewStringUTF(alias);
                IntPtr cert = IntPtr.Zero;
                try
                {
                    cert = CallObject(keys.GetRawObject(), "java/security/KeyStore", "getCertificate",
                        "(Ljava/lang/String;)Ljava/security/cert/Certificate;", new jvalue { l = name });
                    if (cert == IntPtr.Zero)
                        return null;
                    IntPtr pub = CallObject(cert, "java/security/cert/Certificate", "getPublicKey", "()Ljava/security/PublicKey;");
                    try
                    {
                        byte[] der = Bytes(CallObject(pub, "java/security/Key", "getEncoded", "()[B"));
                        failed = der == null;
                        return der;
                    }
                    finally
                    {
                        AndroidJNI.DeleteLocalRef(pub);
                    }
                }
                finally
                {
                    if (cert != IntPtr.Zero)
                        AndroidJNI.DeleteLocalRef(cert);
                    AndroidJNI.DeleteLocalRef(name);
                }
            }
        }

        /// <summary>Whether the key store has no key under `alias` for certain, once containsAlias said no: containsAlias
        /// also says no when the store could not be reached (it hides that failure), and so does getKey before Android 12;
        /// from Android 12 getKey gives null only for a key that is not there and throws for every other failure (then
        /// this throws too: not known). False also when the key is there after all (asked again the next time).</summary>
        static bool SurelyNone(AndroidJavaObject keys, string alias)
        {
            if (Sdk() < SURE_SDK)
                return false;
            IntPtr key = PrivateKey(keys, alias);
            if (key == IntPtr.Zero)
                return true;
            AndroidJNI.DeleteLocalRef(key);
            return false;
        }

        static byte[] SignHere(string alias, byte[] digestInfo)
        {
            if (digestInfo == null)
                return null;
            using (AndroidJavaObject keys = Loaded())
            {
                IntPtr key = PrivateKey(keys, alias);
                if (key == IntPtr.Zero)
                    return null;
                IntPtr input = AndroidJNI.ToSByteArray(Signed(digestInfo));
                try
                {
                    using (var type = new AndroidJavaClass("java.security.Signature"))
                    using (AndroidJavaObject signer = type.CallStatic<AndroidJavaObject>("getInstance", "NONEwithRSA"))
                    {
                        CallVoid(signer.GetRawObject(), "java/security/Signature", "initSign", "(Ljava/security/PrivateKey;)V", new jvalue { l = key });
                        CallVoid(signer.GetRawObject(), "java/security/Signature", "update", "([B)V", new jvalue { l = input });
                        return Bytes(CallObject(signer.GetRawObject(), "java/security/Signature", "sign", "()[B"));
                    }
                }
                finally
                {
                    AndroidJNI.DeleteLocalRef(input);
                    AndroidJNI.DeleteLocalRef(key);
                }
            }
        }

        static byte[] DecryptHere(string alias, byte[] cipher)
        {
            if (cipher == null)
                return null;
            using (AndroidJavaObject keys = Loaded())
            {
                IntPtr key = PrivateKey(keys, alias);
                if (key == IntPtr.Zero)
                    return null;
                IntPtr input = AndroidJNI.ToSByteArray(Signed(cipher));
                try
                {
                    using (var type = new AndroidJavaClass("javax.crypto.Cipher"))
                    using (AndroidJavaObject rsa = type.CallStatic<AndroidJavaObject>("getInstance", "RSA/ECB/PKCS1Padding"))
                    {
                        CallVoid(rsa.GetRawObject(), "javax/crypto/Cipher", "init", "(ILjava/security/Key;)V",
                            new jvalue { i = DECRYPT_MODE }, new jvalue { l = key });
                        return Bytes(CallObject(rsa.GetRawObject(), "javax/crypto/Cipher", "doFinal", "([B)[B", new jvalue { l = input }));
                    }
                }
                finally
                {
                    AndroidJNI.DeleteLocalRef(input);
                    AndroidJNI.DeleteLocalRef(key);
                }
            }
        }

        static bool DeleteHere(string alias)
        {
            using (AndroidJavaObject keys = Loaded())
            {
                if (Contains(keys, alias))
                    CallString(keys, "deleteEntry", alias);
                return !Contains(keys, alias);
            }
        }

        static string[] AliasesHere()
        {
            var found = new List<string>();
            using (AndroidJavaObject keys = Loaded())
            {
                IntPtr all = CallObject(keys.GetRawObject(), "java/security/KeyStore", "aliases", "()Ljava/util/Enumeration;");
                try
                {
                    IntPtr more = MethodOf("java/util/Enumeration", "hasMoreElements", "()Z");
                    IntPtr next = MethodOf("java/util/Enumeration", "nextElement", "()Ljava/lang/Object;");
                    while (true)
                    {
                        bool any = AndroidJNI.CallBooleanMethod(all, more, Array.Empty<jvalue>());
                        Thrown("Enumeration.hasMoreElements");
                        if (!any)
                            break;
                        IntPtr alias = AndroidJNI.CallObjectMethod(all, next, Array.Empty<jvalue>());
                        Thrown("Enumeration.nextElement");
                        if (alias != IntPtr.Zero)
                        {
                            found.Add(AndroidJNI.GetStringUTFChars(alias));
                            AndroidJNI.DeleteLocalRef(alias);
                        }
                    }
                }
                finally
                {
                    if (all != IntPtr.Zero)
                        AndroidJNI.DeleteLocalRef(all);
                }
            }
            return found.ToArray();
        }

        static string WhereHere(string alias)
        {
            using (AndroidJavaObject keys = Loaded())
            {
                IntPtr key = PrivateKey(keys, alias);
                if (key == IntPtr.Zero)
                    return "unknown";
                try
                {
                    using (var factoryType = new AndroidJavaClass("java.security.KeyFactory"))
                    using (AndroidJavaObject factory = factoryType.CallStatic<AndroidJavaObject>("getInstance", "RSA", STORE))
                    using (var infoType = new AndroidJavaClass("android.security.keystore.KeyInfo"))
                    {
                        IntPtr info = CallObject(factory.GetRawObject(), "java/security/KeyFactory", "getKeySpec",
                            "(Ljava/security/Key;Ljava/lang/Class;)Ljava/security/spec/KeySpec;", new jvalue { l = key }, new jvalue { l = infoType.GetRawClass() });
                        try
                        {
                            if (Sdk() >= LEVEL_SDK)
                            {
                                int level = AndroidJNI.CallIntMethod(info, MethodOf("android/security/keystore/KeyInfo", "getSecurityLevel", "()I"), Array.Empty<jvalue>());
                                Thrown("KeyInfo.getSecurityLevel");
                                return LevelName(level, false);
                            }
                            bool inside = AndroidJNI.CallBooleanMethod(info, MethodOf("android/security/keystore/KeyInfo", "isInsideSecureHardware", "()Z"), Array.Empty<jvalue>());
                            Thrown("KeyInfo.isInsideSecureHardware");
                            return LevelName(null, inside);
                        }
                        finally
                        {
                            AndroidJNI.DeleteLocalRef(info);
                        }
                    }
                }
                finally
                {
                    AndroidJNI.DeleteLocalRef(key);
                }
            }
        }

        // ---------------------------------------------------------------- JNI by exact signatures (AndroidRsa's too)

        /// <summary>The method `method` with JNI's `signature` of the public class or interface `owner` (a slash-separated
        /// name). Its id stays good after the class's reference goes (a class of the system is never unloaded).</summary>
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

        internal static void CallVoid(IntPtr target, string owner, string method, string signature, params jvalue[] args)
        {
            AndroidJNI.CallVoidMethod(target, MethodOf(owner, method, signature), args);
            Thrown(owner + "." + method);
        }

        /// <summary>The object the call gives: a local reference the caller deletes (IntPtr.Zero for null).</summary>
        internal static IntPtr CallObject(IntPtr target, string owner, string method, string signature, params jvalue[] args)
        {
            IntPtr got = AndroidJNI.CallObjectMethod(target, MethodOf(owner, method, signature), args);
            Thrown(owner + "." + method);
            return got;
        }

        /// <summary>A KeyStore method that takes the alias and gives nothing (deleteEntry).</summary>
        static void CallString(AndroidJavaObject keys, string method, string alias)
        {
            IntPtr name = AndroidJNI.NewStringUTF(alias);
            try
            {
                CallVoid(keys.GetRawObject(), "java/security/KeyStore", method, "(Ljava/lang/String;)V", new jvalue { l = name });
            }
            finally
            {
                AndroidJNI.DeleteLocalRef(name);
            }
        }

        /// <summary>What Java threw in the call before, as an exception here (cleared in Java), with Java's words.</summary>
        internal static void Thrown(string where)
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
        // ---------------------------------------------------------------- not a phone: no key store

        static void Attached(Action run) => run();

        static bool ExtraAtLaunch() => false;

        static bool AvailableHere() => false;

        static byte[] MakeHere(string alias) => null;

        static byte[] PublicKeyHere(string alias, out bool failed)
        {
            failed = false;
            return null;
        }

        static byte[] SignHere(string alias, byte[] digestInfo) => null;

        static byte[] DecryptHere(string alias, byte[] cipher) => null;

        static bool DeleteHere(string alias) => false;

        static string[] AliasesHere() => Array.Empty<string>();

        static string WhereHere(string alias) => "unknown";
#endif
    }
}
