// Assembly WolfArena.Save.Tests (engine-free, also under dotnet): the game's secret files sealed at rest (Save/
// SealedFileStore.cs, the sp-secure lane) over an in-memory store with a fake cipher: which files are secret, the switch,
// a sealed file read open, the fallbacks (no cipher, a cipher that fails to seal or to open), and that the saves' own
// checks and the carry-over rules (the checked .tmp, the quarantine copy) work through it as before. The phone's key
// store (App's AndroidSecretCipher): the integration's phone steps.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public sealed class SealedFileStoreTests
    {
        /// A stand-in for the key store's AES-GCM: a 12-byte IV, the bytes XOR 0x5A, a 4-byte check; Open refuses a
        /// changed byte. Fails on request.
        sealed class FakeCipher : ISecretCipher
        {
            public bool FailSeal, ThrowSeal, FailOpen, ThrowOpen;
            public int Sealed, Opened;
            byte counter;

            public byte[] Seal(byte[] plain)
            {
                if (ThrowSeal)
                    throw new InvalidOperationException("key store gone");
                if (FailSeal)
                    return null;
                Sealed++;
                var body = new byte[12 + plain.Length + 4];
                for (int i = 0; i < 12; i++)
                    body[i] = (byte)(counter + i);
                counter++;
                for (int i = 0; i < plain.Length; i++)
                    body[12 + i] = (byte)(plain[i] ^ 0x5A);
                Check(plain).CopyTo(body, 12 + plain.Length);
                return body;
            }

            public byte[] Open(byte[] body)
            {
                if (ThrowOpen)
                    throw new InvalidOperationException("key store gone");
                if (FailOpen || body.Length < 16)
                    return null;
                var plain = new byte[body.Length - 16];
                for (int i = 0; i < plain.Length; i++)
                    plain[i] = (byte)(body[12 + i] ^ 0x5A);
                if (!Check(plain).SequenceEqual(body.Skip(12 + plain.Length)))
                    return null;
                Opened++;
                return plain;
            }

            static byte[] Check(byte[] plain)
            {
                uint h = 2166136261;
                foreach (byte b in plain)
                    h = (h ^ b) * 16777619;
                return BitConverter.GetBytes(h);
            }
        }

        const string Recovery = "user://server_recovery.json";
        const string RecoveryText = "{\"code\":\"ABCD-EFGH-JKLM\",\"id\":\"3f2a9c4b\"}";

        MemoryFiles disk;
        FakeCipher cipher;
        RecordingLog log;
        SealedFileStore files;

        [SetUp]
        public void MakeStore()
        {
            disk = new MemoryFiles();
            cipher = new FakeCipher();
            log = new RecordingLog();
            files = new SealedFileStore(disk, cipher, log, null);
            SealedFileStore.SealAsked = false;
        }

        [TearDown]
        public void SwitchOff() => SealedFileStore.SealAsked = false;

        static bool Holds(byte[] haystack, string needle)
        {
            byte[] n = Encoding.UTF8.GetBytes(needle);
            for (int i = 0; i + n.Length <= haystack.Length; i++)
            {
                if (haystack.Skip(i).Take(n.Length).SequenceEqual(n))
                    return true;
            }
            return false;
        }

        [Test]
        public void TheSwitchIsOffInEveryBuild()
        {
            Assert.That(SealedFileStore.SEAL_SECRETS, Is.False, "on only after the key store passed its tests on real phones");
            Assert.That(SealedFileStore.SealingOn(), Is.False);
            SealedFileStore.SealAsked = true;
            Assert.That(SealedFileStore.SealingOn(), Is.True);
        }

        [Test]
        public void TheSecretFilesAreTheAccountsTheRecoveryCodesTheOrdersTheRestoresAndTheChats()
        {
            foreach (string secret in new[]
                     {
                         "user://net_identity.key", "user://net_identity_host.key", "user://net_identity_keystore.json",
                         "user://server_recovery.json", "user://server_recovery.json.tmp", "user://server_recovery.json.bak",
                         "user://server_recovery.json.unreadable-1780000000500", "user://server_last_order.json",
                         "user://restore_state.json", "user://chat.json",
                     })
                Assert.That(SealedFileStore.IsSecret(secret), Is.True, secret);
            foreach (string other in new[]
                     {
                         "user://profile.json", "user://settings.json", "user://hud_layout.json", "user://server_bonus.json",
                         "user://sub/chat.json", "user://Chat.json", "chat.json", "", null, "user://",
                     })
                Assert.That(SealedFileStore.IsSecret(other), Is.False, other ?? "null");
        }

        [Test]
        public void WithTheSwitchOffEveryFileIsWrittenAsTheGodotGameWritesIt()
        {
            Assert.That(files.WriteText(Recovery, RecoveryText), Is.True);
            Assert.That(disk.Text(Recovery), Is.EqualTo(RecoveryText));
            Assert.That(cipher.Sealed, Is.Zero);
            Assert.That(files.ReadText(Recovery), Is.EqualTo(RecoveryText));
        }

        [Test]
        public void ASecretFileIsWrittenSealedAndReadOpen()
        {
            SealedFileStore.SealAsked = true;
            Assert.That(files.WriteText(Recovery, RecoveryText), Is.True);
            byte[] onDisk = disk.Files[Recovery];
            Assert.That(SealedFileStore.IsSealed(onDisk), Is.True);
            Assert.That(Holds(onDisk, "ABCD-EFGH-JKLM"), Is.False, "the recovery code is not on the disk as it is");
            Assert.That(files.ReadText(Recovery), Is.EqualTo(RecoveryText));
            Assert.That(files.ReadBytes(Recovery), Is.EqualTo(Encoding.UTF8.GetBytes(RecoveryText)));
            Assert.That(files.WriteText("user://profile.json", "{\"name\":\"Ravi\"}"), Is.True);
            Assert.That(disk.Text("user://profile.json"), Is.EqualTo("{\"name\":\"Ravi\"}"), "not a secret file: as it is");
        }

        [Test]
        public void AFileSealedWhileTheSwitchWasOnIsReadOpenWithItOff()
        {
            SealedFileStore.SealAsked = true;
            files.WriteText(Recovery, RecoveryText);
            SealedFileStore.SealAsked = false;
            Assert.That(files.ReadText(Recovery), Is.EqualTo(RecoveryText));
            files.WriteText(Recovery, RecoveryText);
            Assert.That(disk.Text(Recovery), Is.EqualTo(RecoveryText), "written plain again from then on");
        }

        [Test]
        public void TheGodotGamesPlainFilesAreReadAsTheyAre()
        {
            disk.WriteText("user://net_identity.key", "-----BEGIN PRIVATE KEY-----\nMIIE\n-----END PRIVATE KEY-----\n");
            SealedFileStore.SealAsked = true;
            Assert.That(files.ReadText("user://net_identity.key"), Does.StartWith("-----BEGIN PRIVATE KEY-----"));
            Assert.That(cipher.Opened, Is.Zero);
        }

        [Test]
        public void WhereTheKeyStoreCannotSealTheFileIsWrittenAsBeforeAndTheLogSaysSoOnce()
        {
            SealedFileStore.SealAsked = true;
            cipher.FailSeal = true;
            Assert.That(files.WriteText(Recovery, RecoveryText), Is.True);
            Assert.That(disk.Text(Recovery), Is.EqualTo(RecoveryText));
            cipher.FailSeal = false;
            cipher.ThrowSeal = true;
            Assert.That(files.WriteText("user://chat.json", "{}"), Is.True);
            Assert.That(disk.Text("user://chat.json"), Is.EqualTo("{}"));
            Assert.That(log.Lines.Count(l => l.StartsWith("warn: [SealedFiles] a secret file could not be sealed", StringComparison.Ordinal)), Is.EqualTo(1));

            var none = new SealedFileStore(disk, null, log, null);
            Assert.That(none.WriteText("user://restore_state.json", "{\"a\":1}"), Is.True);
            Assert.That(disk.Text("user://restore_state.json"), Is.EqualTo("{\"a\":1}"), "no key store on the phone");
        }

        [Test]
        public void AFileTheKeyStoreCannotOpenIsReadAsItIsAndNeverInTheLog()
        {
            SealedFileStore.SealAsked = true;
            files.WriteText(Recovery, RecoveryText);
            byte[] raw = disk.Files[Recovery];
            cipher.FailOpen = true;
            Assert.That(files.ReadBytes(Recovery), Is.EqualTo(raw));
            cipher.FailOpen = false;
            cipher.ThrowOpen = true;
            Assert.That(files.ReadBytes(Recovery), Is.EqualTo(raw));
            Assert.That(log.Lines.Count(l => l.StartsWith("warn: [SealedFiles] a sealed file could not be opened", StringComparison.Ordinal)), Is.EqualTo(1));
            Assert.That(log.Lines.Any(l => l.Contains("ABCD")), Is.False);

            cipher.ThrowOpen = false;
            raw[raw.Length - 1] ^= 1;   // (a changed byte)
            disk.Files[Recovery] = raw;
            Assert.That(files.ReadBytes(Recovery), Is.EqualTo(raw));
            Assert.That(new SealedFileStore(disk, null, log, null).ReadBytes(Recovery), Is.EqualTo(raw), "no key store in this run");
        }

        [Test]
        public void TheCarryOverRulesKeepAFileThatCannotBeOpenedByteForByte()
        {
            SealedFileStore.SealAsked = true;
            files.WriteText(Recovery, RecoveryText);
            byte[] raw = (byte[])disk.Files[Recovery].Clone();
            cipher.FailOpen = true;
            var clock = ProfileTests.Clock();
            GDict read = CarryOver.ReadJson(files, clock, log, Recovery, out bool unreadable, out string from);
            Assert.That(unreadable, Is.True, "a file it cannot read");
            Assert.That(read.Count, Is.Zero, "what Godot reads for a file it cannot read");
            Assert.That(disk.Files[Recovery], Is.EqualTo(raw), "the file is left as it is");
            string copy = disk.Files.Keys.Single(k => k.StartsWith(Recovery + CarryOver.COPY_MARK, StringComparison.Ordinal));
            Assert.That(disk.Files[copy], Is.EqualTo(raw), "the quarantine copy holds its bytes, sealed: a later run's key store opens them");

            cipher.FailOpen = false;
            Assert.That(files.ReadText(Recovery), Is.EqualTo(RecoveryText), "the key store back: the file reads again");
            Assert.That(files.ReadText(copy), Is.EqualTo(RecoveryText));
        }

        [Test]
        public void SealedBytesAreNeverSealedTwice()
        {
            SealedFileStore.SealAsked = true;
            files.WriteText(Recovery, RecoveryText);
            byte[] raw = disk.Files[Recovery];
            int before = cipher.Sealed;
            Assert.That(files.WriteBytes(Recovery + ".unreadable-1", raw), Is.True);
            Assert.That(disk.Files[Recovery + ".unreadable-1"], Is.EqualTo(raw));
            Assert.That(cipher.Sealed, Is.EqualTo(before));
        }

        [Test]
        public void TheSavesCheckedWritesWorkThroughIt()
        {
            SealedFileStore.SealAsked = true;
            var data = new GDict { ["code"] = "ABCD-EFGH-JKLM", ["id"] = "3f2a9c4b" };
            Assert.That(GameState.WriteJson(files, Recovery, data), Is.True, "the .tmp read back and compared, then renamed");
            Assert.That(SealedFileStore.IsSealed(disk.Files[Recovery]), Is.True);
            Assert.That(disk.Files.Keys.Any(k => k.EndsWith(".tmp", StringComparison.Ordinal)), Is.False);
            GDict back = CarryOver.ReadJson(files, ProfileTests.Clock(), log, Recovery, out bool unreadable, out string from);
            Assert.That(unreadable, Is.False);
            Assert.That(back.Get("code"), Is.EqualTo("ABCD-EFGH-JKLM"));
            Assert.That(GameState.WriteJson(files, Recovery, data), Is.True, "again: the old file kept as .bak, sealed too");
            Assert.That(SealedFileStore.IsSealed(disk.Files[Recovery + ".bak"]), Is.True);
        }

        [Test]
        public void EverythingElseGoesStraightThrough()
        {
            disk.WriteText("user://a.json", "{}");
            Assert.That(files.Exists("user://a.json"), Is.True);
            Assert.That(files.Abs("user://a.json"), Is.EqualTo(disk.Abs("user://a.json")));
            Assert.That(files.Rename("user://a.json", "user://b.json"), Is.True);
            Assert.That(files.List("user://"), Is.EqualTo(new[] { "b.json" }));
            Assert.That(files.Remove("user://b.json"), Is.True);
            Assert.That(files.ReadText("user://b.json"), Is.Null);
            Assert.That(files.ReadBytes(Recovery), Is.Null);
            Assert.That(files.Inner, Is.SameAs(disk));
            Assert.That(files.Root, Is.EqualTo(disk.Root));
        }

        /// The files folder's store as DELETE MY DATA reaches it (FileStore keeps the first-run snapshot): an in-memory
        /// store that counts the erases.
        sealed class KeeperFiles : IFileStore, ISnapshotKeeper
        {
            public readonly MemoryFiles Disk = new MemoryFiles();
            public int Erased;

            public string Root => Disk.Root;
            public string Abs(string userPath) => Disk.Abs(userPath);
            public bool Exists(string userPath) => Disk.Exists(userPath);
            public string ReadText(string userPath) => Disk.ReadText(userPath);
            public byte[] ReadBytes(string userPath) => Disk.ReadBytes(userPath);
            public bool WriteText(string userPath, string text) => Disk.WriteText(userPath, text);
            public bool WriteBytes(string userPath, byte[] data) => Disk.WriteBytes(userPath, data);
            public bool Rename(string fromUserPath, string toUserPath) => Disk.Rename(fromUserPath, toUserPath);
            public bool Remove(string userPath) => Disk.Remove(userPath);
            public string[] List(string userDirPath) => Disk.List(userDirPath);

            int ISnapshotKeeper.EraseSnapshotForDeleteMyData()
            {
                Erased++;
                return 3;
            }
        }

        [Test]
        public void DeleteMyDatasEraseOfTheSnapshotReachesTheStoreUnderIt()
        {
            var keeper = new KeeperFiles();
            var layered = new SealedFileStore(keeper, cipher, log, null);
            Assert.That(CarryOver.EraseSnapshot(layered), Is.EqualTo(3), "the snapshot's files went, as without the layer");
            Assert.That(keeper.Erased, Is.EqualTo(1));
            Assert.That(CarryOver.EraseSnapshot(files), Is.Zero, "a store that keeps no snapshot under it: nothing");
        }

        [Test]
        public void WithTheSwitchOffTheTextGoesToTheStoreUnderItAsItIs()
        {
            Assert.That(files.WriteText(Recovery, RecoveryText), Is.True);
            Assert.That(disk.Text(Recovery), Is.EqualTo(RecoveryText));
            Assert.That(files.WriteText(Recovery, null), Is.False, "no text: nothing written (IFileStore's contract)");
            Assert.That(files.ReadText(Recovery), Is.EqualTo(RecoveryText));
            Assert.That(cipher.Sealed + cipher.Opened, Is.Zero, "the key store is never asked while the switch is off");
        }
    }
}
