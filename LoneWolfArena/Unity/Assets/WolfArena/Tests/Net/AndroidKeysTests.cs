// The usec lane: the phone's key store for the account key (Scripts/Net/AndroidKeys.cs), the Editor's side: off a phone
// there is no key store (every call answers none, quietly, and Register registers nothing), the launch asks for the key
// store for new accounts only in a test build, and the log's words for where a key is kept. The phone's side (Android
// Keystore itself: StrongBox or the TEE, the signatures and plain texts against the golden test keys' answers) runs on
// a phone at the integration (the lane's device steps); the rules the key store serves are engine-free
// (Tests/Net.Protocol/Identity, with a fake key store).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.Net.Tests
{
    public class AndroidKeysTests
    {
        const string Alias = IdentityKeys.ALIAS_PREFIX + "0011223344556677";

        RecordingLog log;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            AndroidKeys.AskedForTests = null;
            IdentityKeys.KeystoreAsked = false;
            log = new RecordingLog();
        }

        [TearDown]
        public void TearDown()
        {
            Services.Reset();
            AndroidKeys.AskedForTests = null;
            IdentityKeys.KeystoreAsked = false;
        }

        [Test]
        public void OffAPhoneThereIsNoKeyStore()
        {
            var keys = new AndroidKeys(log);
            Assert.That(keys.Available, Is.False, "no keys can be made here");
            Assert.That(keys.Make(Alias), Is.Null);
            Assert.That(keys.PublicKey(Alias, out bool failed), Is.Null);
            Assert.That(failed, Is.False, "no such key (nothing failed)");
            Assert.That(keys.SignDigestInfo(Alias, new byte[51]), Is.Null);
            Assert.That(keys.DecryptPkcs1(Alias, new byte[256]), Is.Null);
            Assert.That(keys.Delete(Alias), Is.False);
            Assert.That(keys.Aliases(), Is.Empty);
            Assert.That(keys.Where(Alias), Is.EqualTo("unknown"));
            Assert.That(log.Lines, Is.Empty, "nothing to say: nothing was asked");
        }

        [Test]
        public void RegisterRegistersNoKeyStoreOffAPhone()
        {
            Services.Register<IPlatform>(new Platform());
            Services.Register<ILog>(log);
            AndroidKeys.AskedForTests = true;
            AndroidKeys.Register();
            Assert.That(Services.TryGet(out IIdentityKeystore _), Is.False, "the Editor and desktops have none");
            Assert.That(IdentityKeys.KeystoreAsked, Is.False, "this run's switch comes from a phone's launch only");
            Assert.That(IdentityKeys.Store(), Is.Null);
            Assert.That(IdentityKeys.StoreForNewKey(), Is.Null, "a new account keeps its key in a file");
        }

        [Test]
        public void TheLaunchAsksForTheKeyStoreOnlyInATestBuild()
        {
            var test = new Platform();
            var release = new Platform { Release = true };
            Assert.That(AndroidKeys.AskedAtLaunch(test), Is.False, "the Editor's launch has no intent");
            AndroidKeys.AskedForTests = true;
            Assert.That(AndroidKeys.AskedAtLaunch(test), Is.True, "a test build launched with " + AndroidKeys.LAUNCH_EXTRA);
            Assert.That(AndroidKeys.AskedAtLaunch(release), Is.False, "never in a release build");
            Assert.That(AndroidKeys.AskedAtLaunch(null), Is.False);
            AndroidKeys.AskedForTests = false;
            Assert.That(AndroidKeys.AskedAtLaunch(test), Is.False);
            Assert.That(AndroidKeys.LAUNCH_EXTRA, Is.EqualTo("wa_keystore"));
        }

        [Test]
        public void TheLogSaysWhereAKeyIsKept()
        {
            // KeyInfo.getSecurityLevel (Android 12 and up): KeyProperties.SECURITY_LEVEL_STRONGBOX 2,
            // SECURITY_LEVEL_TRUSTED_ENVIRONMENT 1, SECURITY_LEVEL_SOFTWARE 0, SECURITY_LEVEL_UNKNOWN_SECURE -1,
            // SECURITY_LEVEL_UNKNOWN -2; before it, KeyInfo.isInsideSecureHardware only
            Assert.That(AndroidKeys.LevelName(2, false), Is.EqualTo("strongbox"));
            Assert.That(AndroidKeys.LevelName(1, false), Is.EqualTo("tee"));
            Assert.That(AndroidKeys.LevelName(0, true), Is.EqualTo("software"));
            Assert.That(AndroidKeys.LevelName(-1, true), Is.EqualTo("unknown"));
            Assert.That(AndroidKeys.LevelName(-2, false), Is.EqualTo("unknown"));
            Assert.That(AndroidKeys.LevelName(null, true), Is.EqualTo("hardware"));
            Assert.That(AndroidKeys.LevelName(null, false), Is.EqualTo("software"));
        }

        [Test]
        public void TheKeysAreTheGamesAccountKeys()
        {
            Assert.That(AndroidKeys.KEY_BITS, Is.EqualTo(2048), "RSA-2048: the public text of Cloud.PK_LEN");
            Assert.That(AndroidKeys.STORE, Is.EqualTo("AndroidKeyStore"));
        }

        /// <summary>A platform that is a test build or a release build (only what AskedAtLaunch reads).</summary>
        sealed class Platform : IPlatform
        {
            public bool Release;

            public string OsName => "Android";
            public string UniqueId => "";
            public string Model => "";
            public bool HasFeature(string tag) => Release ? tag == "template_release" || tag == "template" : tag == "debug";
            public void Vibrate(int ms) { }
            public int VirtualKeyboardHeight => 0;
            public string ClipboardGet() => "";
            public void ClipboardSet(string text) { }
            public void OpenUrl(string url) { }
            public float ScreenRefreshRate => 60f;
            public float[] SafeAreaInsets => new float[4];
            public bool MicGranted => false;
            public void RequestMic(Action<bool> done) { }
            public string SigningCheck(IList<byte[]> acceptedCertSha256) => "unknown (tests)";
            public string ArchitectureName => "arm64";
            public bool PerAppIds() => false;
        }
    }
}
