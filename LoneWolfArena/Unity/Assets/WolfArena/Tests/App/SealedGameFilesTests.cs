// The sp-secure lane: the secret files' sealing layer (Save/SealedFileStore.cs) over the files folder's own store
// (FileStore, in a test folder) as a phone has it, with a fake cipher in place of the key store's (App's
// AndroidSecretCipher runs only on a phone): a secret file is sealed on the disk and read open, the other files stay as
// the Godot game writes them, DELETE MY DATA's erase still reaches the first-run snapshot, and the Editor registers the
// files folder's store itself (no key store there).
using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public sealed class SealedGameFilesTests
    {
        const long Version = 1001;
        const string Recovery = "user://server_recovery.json";
        const string RecoveryText = "{\"code\":\"ABCD-EFGH-JKLM\"}";

        /// A stand-in for the key store's AES-GCM: 12 IV bytes, the bytes XOR 0xA5; Open refuses another IV start.
        sealed class XorCipher : ISecretCipher
        {
            public byte[] Seal(byte[] plain)
            {
                var body = new byte[12 + plain.Length];
                body[0] = 0x42;
                for (int i = 0; i < plain.Length; i++)
                    body[12 + i] = (byte)(plain[i] ^ 0xA5);
                return body;
            }

            public byte[] Open(byte[] body)
            {
                if (body.Length < 12 || body[0] != 0x42)
                    return null;
                var plain = new byte[body.Length - 12];
                for (int i = 0; i < plain.Length; i++)
                    plain[i] = (byte)(body[12 + i] ^ 0xA5);
                return plain;
            }
        }

        string dir;
        TestLines log;
        StillClock clock;

        [SetUp]
        public void MakeFolder()
        {
            dir = PlatformTestKit.NewFolder();
            log = new TestLines();
            clock = new StillClock { UnixTime = 1780000000.5 };
        }

        [TearDown]
        public void RemoveFolder()
        {
            SealedFileStore.SealAsked = false;
            PlatformTestKit.RemoveFolder(dir);
        }

        [Test]
        public void ASecretFileIsSealedOnTheDiskAndReadOpenTheOthersStayAsGodotWritesThem()
        {
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            var files = new SealedFileStore(store, new XorCipher(), log, FileStore.GodotText);
            SealedFileStore.SealAsked = true;

            Assert.That(files.WriteText(Recovery, RecoveryText), Is.True);
            byte[] onDisk = File.ReadAllBytes(Path.Combine(dir, "server_recovery.json"));
            Assert.That(SealedFileStore.IsSealed(onDisk), Is.True);
            Assert.That(Encoding.UTF8.GetString(onDisk), Does.Not.Contain("ABCD"), "the code is not on the disk as text");
            Assert.That(files.ReadText(Recovery), Is.EqualTo(RecoveryText));
            Assert.That(store.ReadText(Recovery), Is.Not.EqualTo(RecoveryText), "the store under it reads the sealed bytes");

            Assert.That(files.WriteText("user://settings.json", "{\"settings_version\": 11}"), Is.True);
            Assert.That(File.ReadAllText(Path.Combine(dir, "settings.json")), Is.EqualTo("{\"settings_version\": 11}"));

            SealedFileStore.SealAsked = false;
            Assert.That(files.ReadText(Recovery), Is.EqualTo(RecoveryText), "read open with the switch off too");
            Assert.That(log.Lines.Where(l => l.Contains("SealedFiles")), Is.Empty, "nothing failed: nothing said");
        }

        [Test]
        public void DeleteMyDataStillErasesTheGodotSnapshotThroughIt()
        {
            PlatformTestKit.Put(dir, "settings.json", "{\n\t\"settings_version\": 11\n}");
            PlatformTestKit.Put(dir, "net_identity.key", "-----BEGIN PRIVATE KEY-----\nTEST\n-----END PRIVATE KEY-----\n");
            PlatformTestKit.Put(dir, "chat.json", "{}");
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.SnapshotFolder, Is.Not.Null, "the first start's snapshot of the Godot files");
            string snapshot = Path.Combine(dir, store.SnapshotFolder);
            Assert.That(Directory.Exists(snapshot), Is.True);

            var files = new SealedFileStore(store, new XorCipher(), log, FileStore.GodotText);
            Assert.That(CarryOver.EraseSnapshot(files), Is.EqualTo(3), "its three files went");
            Assert.That(Directory.Exists(snapshot), Is.False);
            Assert.That(File.Exists(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Is.True, "its marker stays");
        }

        [Test]
        public void TheEditorHasNoKeyStoreAndRegistersTheFilesFoldersStoreItself()
        {
            Assert.That(AndroidSecretCipher.ForThisPhone(log), Is.Null);
            Assert.That(SealedFileStore.SEAL_SECRETS, Is.False, "off until the key store has passed its tests on real phones");
        }
    }
}
