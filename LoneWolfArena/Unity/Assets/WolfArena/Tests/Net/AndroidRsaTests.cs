// A new account's RSA key from the phone's own system (Scripts/Net/AndroidRsa.cs), the Editor's side: off a phone there is
// none (no answer, quietly, and neither AndroidRsa.Register nor NetHost.Register sets one), so the game's own code makes
// the key as before. The phone's side (java.security.KeyPairGenerator over JNI) runs on a phone; what GenerateRsa takes
// from it, and that everything else is refused, is engine-free (Tests/Core.Crypto/KeyMakerTests).
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Tests
{
    public class AndroidRsaTests
    {
        IRsaKeyMaker was;
        RecordingLog log;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            was = GCrypto.KeyMaker;
            GCrypto.KeyMaker = null;
            log = new RecordingLog();
        }

        [TearDown]
        public void TearDown()
        {
            NetHost.ResetForTests();
            Services.Reset();
            GCrypto.KeyMaker = was;
        }

        [Test]
        public void OffAPhoneTheSystemMakesNoKey()
        {
            Assert.That(new AndroidRsa(log).MakePkcs8(2048), Is.Null);
            Assert.That(new AndroidRsa(null).MakePkcs8(2048), Is.Null, "with no log either");
            Assert.That(log.Lines, Is.Empty, "nothing to say: nothing was asked");
        }

        [Test]
        public void RegisterSetsNoMakerOffAPhone()
        {
            Services.Register<ILog>(log);
            AndroidRsa.Register();
            Assert.That(GCrypto.KeyMaker, Is.Null, "the Editor and desktops: the game's own code");
            NetHost.Register(null);
            Assert.That(GCrypto.KeyMaker, Is.Null, "nor does the app's start");
        }

        [Test]
        public void WithTheClassSetTheGamesOwnCodeStillMakesTheKeyHere()
        {
            // (as on a phone whose system gives none: a player gets a key all the same)
            GCrypto.KeyMaker = new AndroidRsa(log);
            CryptoKey key = GCrypto.GenerateRsa(1024);
            Assert.That(key, Is.Not.Null);
            Assert.That(key.MadeHow, Does.EndWith("by the game's own code (the phone's system made none that works)"));
        }
    }
}
