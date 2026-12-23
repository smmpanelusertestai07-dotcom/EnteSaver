// Data lane: WolfArena.Save.Guard (autoload/guard.gd at the pin 19eeff1) against Goldens/Save/guard.json and the
// Godot-signed profiles of Goldens/Save/profile/, which Goldens/Save/make_save.gd wrote with the game's own Guard
// (Godot 4.7.2) keyed for the test device: SHA-256("lw-arena|test-device-0001|dev"). Ported Godot tests:
// tests/guard_check.gd (Guard's half; the voided match is the arena lane's), run_tests.gd _test_signer_digests
// and _test_guard's speed checks. The checks that need GDict and GodotJson (signed dictionaries) are GuardDictTests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public class GuardTests
    {
        internal const string TestId = "test-device-0001";     // make_save.gd TEST_ID (secret "dev")
        internal const string OtherId = "test-device-0002";    // make_save.gd OTHER_ID
        static GoldenObject golden, profiles;

        internal static GoldenObject Golden => golden ??= (GoldenObject)GoldenJson.Load("Save", "guard.json");
        internal static GoldenObject Profiles => profiles ??= (GoldenObject)GoldenJson.Load("Save", "profile/expected.json");

        // ------------------------------------------------------------ constants and the key

        [Test]
        public void TheConstantsAreGuardGds()
        {
            var c = (GoldenObject)Golden["constants"];
            // KEYS_SCRIPT (res://build_keys.gd) is not ported: WolfArena.App.BuildKeys gives the secret and the signers.
            Assert.That(c.Keys, Is.EqualTo(new[] { "KEYS_SCRIPT", "SPEED_WINDOW_USEC", "SPEED_FAST", "SPEED_SLOW",
                "SPEED_STRIKES", "CERT_INPUT_SHA256" }));
            Assert.That(Guard.SPEED_WINDOW_USEC, Is.EqualTo(Constant(c, "SPEED_WINDOW_USEC", "int")));
            Assert.That(Bits(Guard.SPEED_FAST), Is.EqualTo(Bits((double)Constant(c, "SPEED_FAST", "float"))));
            Assert.That(Bits(Guard.SPEED_SLOW), Is.EqualTo(Bits((double)Constant(c, "SPEED_SLOW", "float"))));
            Assert.That(Guard.SPEED_STRIKES, Is.EqualTo(Constant(c, "SPEED_STRIKES", "int")));
            Assert.That(Guard.CERT_INPUT_SHA256, Is.EqualTo(Constant(c, "CERT_INPUT_SHA256", "int")));
        }

        [Test]
        public void TheKeyIsTheSha256OfLwArenaTheDeviceIdAndTheSecret()
        {
            var keys = (List<object>)Golden["keys"];
            Assert.That(keys.Count, Is.EqualTo(5));
            foreach (GoldenObject k in keys)
            {
                string id = (string)k["unique_id"], secret = (string)k["secret"];
                Assert.That(k["text"], Is.EqualTo("lw-arena|" + id + "|" + secret));
                Assert.That(Hex(new Guard(id, secret, null).HmacKey), Is.EqualTo(k["sha256_hex"]), (string)k["text"]);
            }
            Assert.That(Hex(new Guard(null, "dev", null).HmacKey), Is.EqualTo(Sha256Hex("lw-arena||dev")), "no device id");
        }

        [Test]
        public void ASecretShorterThan32CodePointsSignsWithDev()
        {
            // guard.gd _ready takes SAVE_SECRET only when it is a String whose length() is 32 or more, and Godot
            // counts code points: a wolf emoji is one there (two UTF-16 units in C#).
            string dev = Hex(new Guard(TestId, "dev", null).HmacKey);
            Assert.That(dev, Is.EqualTo(Sha256Hex("lw-arena|test-device-0001|dev")));
            const string wolf = "\U0001F43A";
            foreach (string secret in new[] { null, "", "dev", "short", new string('s', 31), new string('s', 30) + wolf })
                Assert.That(Hex(new Guard(TestId, secret, null).HmacKey), Is.EqualTo(dev), "secret \"" + secret + "\"");
            foreach (string secret in new[] { new string('s', 32), new string('s', 31) + wolf, "TEST-ONLY-NOT-A-SECRET-0123456789" })
                Assert.That(Hex(new Guard(TestId, secret, null).HmacKey), Is.EqualTo(Sha256Hex("lw-arena|" + TestId + "|" + secret)),
                    "secret \"" + secret + "\"");
        }

        [Test]
        public void HasSaveSecretOnlyWhenTheBuildsOwnSecretKeysTheSigner()
        {
            // PLAN 2.5d: a Guard that signs with "dev" (no SAVE_SECRET, or one shorter than 32 code points, which
            // guard.gd _ready passes over) has no save secret, so a release build with it writes no profile
            // (SaveSecretTests). Both constructors, and the same rule as the key's.
            const string wolf = "\U0001F43A";
            foreach (string secret in new[] { null, "", "dev", "short", new string('s', 31), new string('s', 30) + wolf })
            {
                Assert.That(new Guard(TestId, secret, null).HasSaveSecret, Is.False, "secret \"" + secret + "\"");
                Assert.That(new Guard(TestId, secret, null, null, null).HasSaveSecret, Is.False, "secret \"" + secret + "\"");
            }
            foreach (string secret in new[] { new string('s', 32), new string('s', 31) + wolf, "TEST-ONLY-NOT-A-SECRET-0123456789" })
            {
                Assert.That(new Guard(TestId, secret, null).HasSaveSecret, Is.True, "secret \"" + secret + "\"");
                Assert.That(new Guard(null, secret, null, null, null).HasSaveSecret, Is.True, "secret \"" + secret + "\"");
            }
        }

        // ------------------------------------------------------------ the signer

        [Test]
        public void SignTextIsTheHmacSha256OfTheUtf8TextInLowercaseHex()
        {
            var guard = new Guard(TestId, "dev", null);
            var cases = (List<object>)Golden["sign_text"];
            Assert.That(cases.Count, Is.EqualTo(6));
            InEachCulture(() =>
            {
                foreach (List<object> c in cases)
                    Assert.That(guard.SignText((string)c[0]), Is.EqualTo((string)c[1]), Short((string)c[0]));
            });
        }

        [Test]
        public void AGodotSignedProfileCarriesTheSignatureOfItsSignedText()
        {
            // profile/expected.json "signed_text": the exact text guard.gd's verify_dict signed for each profile file
            // the game read; "verified": whether the file's "_sig" was that signature. The same with this key here.
            var mine = new Guard(TestId, "dev", null);
            var other = new Guard(OtherId, "dev", null);
            var cases = (GoldenObject)Profiles["cases"];
            Assert.That(cases.Keys.Count, Is.EqualTo(21));
            InEachCulture(() =>
            {
                int verified = 0, rejected = 0;
                foreach (string name in cases.Keys)
                {
                    var c = (GoldenObject)cases[name];
                    if (c["signed_text"] == null)
                        continue;                              // nothing read: broken, not an object, empty
                    string file = (string)((GoldenObject)c["phone"])[(string)c["read_from"]];
                    string sig = FileSignature(file);          // null: "_sig" missing or not a String
                    string text = (string)c["signed_text"];
                    bool ok = !string.IsNullOrEmpty(sig) && sig == mine.SignText(text);
                    Assert.That(ok, Is.EqualTo(c["verified"]), name);
                    if (ok)
                        verified++;
                    else
                        rejected++;
                    if (name == "other_device")
                        Assert.That(other.SignText(text), Is.EqualTo(sig), "other_device is signed for " + OtherId);
                }
                Assert.That(verified, Is.EqualTo(12), "verified profiles");
                Assert.That(rejected, Is.EqualTo(6), "rejected profiles");
            });
        }

        [Test]
        public void AProfileSignedForAnotherDeviceOrWithAnotherSecretFailsHere()
        {
            // guard.json verify_dict: the same body, signed by Godot for test-device-0002 and with a 33-character secret.
            const string body = "{\"name\":\"ROOKIE\",\"wins\":3,\"xp\":1250}";
            var cases = new Dictionary<string, GoldenObject>(StringComparer.Ordinal);
            foreach (GoldenObject c in (List<object>)Golden["verify_dict"])
                cases[(string)c["case"]] = c;
            string Sig(string name) => (string)((GoldenObject)((GoldenObject)cases[name]["input"])["value"])["_sig"];
            var mine = new Guard(TestId, "dev", null);
            Assert.That(mine.SignText(body), Is.EqualTo(Sig("signed, through JSON (ints read back as floats)")));
            Assert.That(new Guard(OtherId, "dev", null).SignText(body), Is.EqualTo(Sig("signed for another device")));
            Assert.That(new Guard(TestId, "TEST-ONLY-NOT-A-SECRET-0123456789", null).SignText(body),
                Is.EqualTo(Sig("signed with a 32+ character secret")));
            Assert.That(mine.SignText(body), Is.Not.EqualTo(Sig("signed for another device")));
            Assert.That(mine.SignText(body), Is.Not.EqualTo(Sig("signed with a 32+ character secret")));
        }

        [Test]
        public void CanonicalTurnsAWholeFloatBelow1e15IntoAnInt()
        {
            // guard.gd _canonical on the golden's single numbers (JSON reads every number as a float): a whole one by
            // is_equal_approx (1e-5, relative above 1) becomes int(), which truncates (3.99999 -> 3), below 1e15.
            int numbers = 0;
            foreach (GoldenObject c in (List<object>)Golden["canonical"])
            {
                string json = (string)c["json"];
                var canonical = (GoldenObject)c["canonical"];
                string type = canonical["types"] as string;
                if (type != "int" && type != "float")
                    continue;                                  // text, bool, null, arrays, dictionaries: GuardDictTests
                double read = double.Parse(json, NumberStyles.Float, CultureInfo.InvariantCulture);
                object want = canonical["value"];
                if (type == "float" && Bits(read) != Bits(Num(want)))
                    read = Num(want);  // Godot's own number reader gave another double: "999999999999999.9" -> 1e15
                object got = Guard.Canonical(read);
                if (type == "int")
                {
                    Assert.That(got, Is.TypeOf<long>(), json);
                    Assert.That(got, Is.EqualTo((long)want), json);
                }
                else
                {
                    Assert.That(got, Is.TypeOf<double>(), json);
                    Assert.That(Bits((double)got), Is.EqualTo(Bits(Num(want))), json);
                }
                numbers++;
            }
            Assert.That(numbers, Is.EqualTo(24));
            Assert.That(Guard.Canonical(-5L), Is.TypeOf<long>().And.EqualTo(-5L), "an int stays an int");
            Assert.That(Guard.Canonical("text"), Is.EqualTo("text"));
            Assert.That(Guard.Canonical(true), Is.EqualTo(true));
            Assert.That(Guard.Canonical(null), Is.Null);
            var list = (List<object>)Guard.Canonical(new List<object> { 1.0, 2.5, "x", new List<object> { 4.0 } });
            Assert.That(list, Is.EqualTo(new List<object> { 1L, 2.5, "x", new List<object> { 4L } }));
            Assert.That(list[0], Is.TypeOf<long>());
            Assert.That(((List<object>)list[3])[0], Is.TypeOf<long>(), "a list inside a list");
        }

        // ------------------------------------------------------------ masked values

        [Test]
        public void NextMaskIsXorshift64StarWithWrappingAndArithmeticShifts()
        {
            var guard = new Guard(TestId, "dev", null);
            var cases = (List<object>)Golden["next_mask"];
            Assert.That(cases.Count, Is.EqualTo(8));
            foreach (GoldenObject c in cases)
            {
                guard.MaskState = Long(c["state"]);
                var want = (List<object>)c["masks"];
                Assert.That(want.Count, Is.EqualTo(12));
                for (int i = 0; i < want.Count; i++)
                    Assert.That(guard.NextMask(), Is.EqualTo(Long(want[i])), "from state " + c["state"] + ", mask " + Text(i));
            }
        }

        [Test]
        public void ChecksumMixesTheRawValueTheMaskAndTheSalt()
        {
            var guard = new Guard(TestId, "dev", null);
            var cases = (List<object>)Golden["checksum"];
            Assert.That(cases.Count, Is.EqualTo(21));
            foreach (GoldenObject c in cases)
            {
                guard.Salt = Long(c["salt"]);
                Assert.That(guard.Checksum(Long(c["raw"]), Long(c["mask"])), Is.EqualTo(Long(c["checksum"])),
                    "salt " + c["salt"] + ", raw " + c["raw"] + ", mask " + c["mask"]);
            }
        }

        [Test]
        public void EachGuardStartsFromItsOwnRandomOddMaskStateAndSalt()
        {
            // guard.gd _ready: _salt = randi() | (randi() << 31), _mask_state = randi() | 1 (randi(): 32 random bits).
            var a = new Guard(TestId, "dev", null);
            var b = new Guard(TestId, "dev", null);
            foreach (Guard g in new[] { a, b })
            {
                Assert.That(g.MaskState & 1L, Is.EqualTo(1L), "odd");
                Assert.That(g.MaskState, Is.InRange(1L, 0xFFFFFFFFL), "32 bits");
                Assert.That(g.Salt, Is.GreaterThanOrEqualTo(0L), "63 bits");
            }
            Assert.That(a.Salt != b.Salt || a.MaskState != b.MaskState, "two guards drew the same salt and mask state");
        }

        // ------------------------------------------------------------ detections

        [Test]
        public void FlagRecordsEachReasonOnceWarnsPrintsAndTellsTheListeners()
        {
            var log = new RecordingLog();
            var guard = new Guard(TestId, "dev", null, new FakeClock(), log);
            var heard = new List<string>();
            guard.Tampered += reason =>
            {
                Assert.That(guard.Flags, Does.Contain(reason), "a listener finds the reason in Flags");
                heard.Add(reason);
            };
            guard.Flag("memory");
            guard.Flag("speed");
            guard.Flag("memory");
            Assert.That(guard.Flags, Is.EqualTo(new[] { "memory", "speed" }));
            Assert.That(heard, Is.EqualTo(new[] { "memory", "speed" }));
            Assert.That(log.Lines, Is.EqualTo(new[] {
                "warn: [Guard] integrity check failed: memory", "print: [LoneWolf] integrity flag: memory",
                "warn: [Guard] integrity check failed: speed", "print: [LoneWolf] integrity flag: speed",
            }));
        }

        [Test]
        public void OnlyADebugOrQaBuildLogsTheResults()
        {
            // guard.gd logs_marks = OS.has_feature("debug") or OS.has_feature("qa"): the Editor and every test build
            // ("debug": not the real game's package), never a player's release build.
            Assert.That(Guard.LogsMarksOf(null), Is.False, "no platform: nothing to go by");
            var phone = new FakePlatform { OsName = "Android" };
            Assert.That(Guard.LogsMarksOf(phone), Is.False);
            phone.Features.Add("template_release");
            phone.Features.Add("release");
            Assert.That(Guard.LogsMarksOf(phone), Is.False, "a player's release build");
            foreach (string tag in new[] { "debug", "qa" })
            {
                var build = new FakePlatform { OsName = "Android" };
                build.Features.Add(tag);
                Assert.That(Guard.LogsMarksOf(build), Is.True, tag);
            }
            Assert.That(new Guard(TestId, "dev", null).LogsMarks, Is.False,
                "the game's Guard fails closed: quiet until DataStart sets it from the platform");
            Assert.That(new Guard(TestId, "dev", null, null, new RecordingLog()).LogsMarks, Is.True,
                "the tests' and tools' Guard logs, as it always did");
        }

        [Test]
        public void AQuietGuardFlagsAndTellsTheListenersButLogsNothing()
        {
            // A release build: the same detections, the same flags and signals; only the log lines are gone.
            var log = new RecordingLog();
            var guard = new Guard(TestId, "dev", new[] { Repeat("0123456789abcdef", 4) }, new FakeClock(), log) { LogsMarks = false };
            var heard = new List<string>();
            guard.Tampered += heard.Add;
            guard.Flag("memory");
            guard.Flag("memory");
            Assert.That(guard.Flags, Is.EqualTo(new[] { "memory" }));
            Assert.That(heard, Is.EqualTo(new[] { "memory" }));

            var phone = new FakePlatform { OsName = "Android", SigningAnswer = "mismatch" };
            guard.CheckSignature(phone);
            Assert.That(guard.SignatureState, Is.EqualTo("mismatch"));
            Assert.That(guard.Flags, Is.EqualTo(new[] { "memory", "signature" }), "a mismatch counts the same");
            Assert.That(heard, Is.EqualTo(new[] { "memory", "signature" }));
            phone.Features.Add("template_release");
            var unlisted = new Guard(TestId, "dev", null, new FakeClock(), log) { LogsMarks = false };
            unlisted.CheckSignature(phone);
            Assert.That(unlisted.Flags, Is.EqualTo(new[] { "signature" }), "a release build without the list");
            Assert.That(log.Lines, Is.Empty, "no integrity line in the log");

            guard.LogsMarks = true;
            guard.Flag("speed");
            Assert.That(log.Lines, Is.EqualTo(new[] {
                "warn: [Guard] integrity check failed: speed", "print: [LoneWolf] integrity flag: speed" }));
        }

        [Test]
        public void MarksLoggedFollowsTheRegisteredGuardThenThePlatform()
        {
            Services.Reset();
            try
            {
                Assert.That(Guard.MarksLogged(), Is.True, "no platform, no Guard: a test or a tool");
                var phone = new FakePlatform { OsName = "Android" };
                Services.Register<IPlatform>(phone);
                Assert.That(Guard.MarksLogged(), Is.False, "before the Guard: the platform's rule (a release build here)");
                phone.Features.Add("qa");
                Assert.That(Guard.MarksLogged(), Is.True);
                var guard = new Guard(TestId, "dev", null);
                Services.Register(guard);
                Assert.That(Guard.MarksLogged(), Is.False, "the registered Guard decides");
                guard.LogsMarks = true;
                Assert.That(Guard.MarksLogged(), Is.True);
            }
            finally
            {
                Services.Reset();
            }
        }

        [Test]
        public void GuardCheck_AFlagFromBeforeTheMatchIsThereWhenTheMatchStarts()
        {
            // tests/guard_check.gd: a detection raised before the match (a speed hack switched on in the lobby) must
            // void the next match. Guard's half: the reason stays in Flags for the session, where arena.gd _ready
            // looks for "signature", "speed" and "memory", and it is reported once: the arena that connects to
            // Tampered later is not told again. (The voided match, its results and no XP: the arena lane's port.)
            var guard = new Guard(TestId, "dev", null, new FakeClock(), new RecordingLog());
            int lobbyHeard = 0, arenaHeard = 0;
            guard.Tampered += _ => lobbyHeard++;
            guard.Flag("speed");                               // in the lobby
            guard.Tampered += _ => arenaHeard++;               // the match starts
            string found = null;
            foreach (string reason in new[] { "signature", "speed", "memory" })
            {
                if (guard.Flags.Contains(reason))
                {
                    found = reason;
                    break;
                }
            }
            Assert.That(found, Is.EqualTo("speed"), "the match sees the speed flag raised before it");
            guard.Flag("speed");
            Assert.That(lobbyHeard, Is.EqualTo(1));
            Assert.That(arenaHeard, Is.EqualTo(0), "a reason is reported once per session");
        }

        [Test]
        public void SpeedWindowJudgesOneWindowOfGameClockAgainstWallClock()
        {
            var cases = (List<object>)Golden["speed_window [ticks_s, wall_s, result]"];
            Assert.That(cases.Count, Is.EqualTo(13));
            foreach (List<object> c in cases)
                Assert.That(Guard.SpeedWindow(Num(c[0]), Num(c[1])), Is.EqualTo((int)(long)c[2]),
                    "speed_window(" + Text(Num(c[0])) + ", " + Text(Num(c[1])) + ")");
        }

        [Test]
        public void TestGuard_SpeedCheck()
        {
            // run_tests.gd _test_guard: the speed checks (its signed-profile checks are GuardDictTests.TestGuard_SignedProfile;
            // its SecureNum checks belong to SecureNum, its name and profile checks to GameState).
            Assert.That(Guard.SpeedWindow(3.0, 3.0) == 0 && Guard.SpeedWindow(3.0, 3.3) == 0, "speed check: a normal clock passes");
            Assert.That(Guard.SpeedWindow(3.0, 1.5) == 1 && Guard.SpeedWindow(3.0, 6.0) == 1,
                "speed check: a 2x faster or slower game clock strikes");
            Assert.That(Guard.SpeedWindow(3.0, -2.0) == -1 && Guard.SpeedWindow(3.0, 0.0) == -1,
                "speed check: a wall clock set backwards gives no verdict");
        }

        [Test]
        public void TheSpeedCheckFlagsOnlyTwoOddWindowsInARow()
        {
            var clock = new FakeClock { TicksUs = 5000000, UnixTime = 1780000000.0 };
            var guard = new Guard(TestId, "dev", null, clock, new RecordingLog());
            clock.Advance(2.9, 1.0);
            guard.Process(0.016);                              // not a whole window yet: nothing judged, nothing reset
            clock.Advance(0.1, 2.0);
            guard.Process(0.016);                              // 3 s against 3 s: normal
            clock.Advance(3.0, 1.5);
            guard.Process(0.016);                              // 2x fast: one strike (the wall clock may have been set)
            Assert.That(guard.Flags, Is.Empty);
            clock.Advance(3.0, 3.0);
            guard.Process(0.016);                              // normal: the strike is cleared
            clock.Advance(3.0, 1.5);
            guard.Process(0.016);
            Assert.That(guard.Flags, Is.Empty, "odd, normal, odd: never two in a row");
            clock.Advance(3.0, -10.0);
            guard.Process(0.016);                              // the wall clock went back: no verdict, the strike stays
            Assert.That(guard.Flags, Is.Empty);
            clock.Advance(3.0, 6.0);
            guard.Process(0.016);                              // 2x slow: the second odd window in a row
            Assert.That(guard.Flags, Is.EqualTo(new[] { "speed" }));
            Assert.That(new Guard(TestId, "dev", null, null, null).Flags, Is.Empty);
            Assert.DoesNotThrow(() => new Guard(TestId, "dev", null, null, null).Process(5.0), "no clock: no speed check");
        }

        [Test]
        public void APauseOrResumeStartsANewWindowAndKeepsAStrike()
        {
            // guard.gd _notification: the monotonic clock stops while the phone sleeps, so APPLICATION_PAUSED and
            // RESUMED restart the window (the App calls ResetClock then); a pending strike is kept.
            var clock = new FakeClock { TicksUs = 0, UnixTime = 1780000000.0 };
            var guard = new Guard(TestId, "dev", null, clock, new RecordingLog());
            clock.Advance(1.0, 1.0);
            guard.ResetClock();                                // paused
            clock.Advance(0.0, 600.0);                         // ten minutes asleep: only the wall clock moves
            guard.ResetClock();                                // resumed
            clock.Advance(3.0, 3.0);
            guard.Process(0.016);
            Assert.That(guard.Flags, Is.Empty, "the sleep is not judged");
            clock.Advance(3.0, 1.5);
            guard.Process(0.016);                              // one strike
            guard.ResetClock();
            guard.ResetClock();                                // switched apps and back
            clock.Advance(3.0, 1.5);
            guard.Process(0.016);                              // the second in a row
            Assert.That(guard.Flags, Is.EqualTo(new[] { "speed" }));
        }

        [Test]
        public void TheGamesGuardUsesTheClockAndLogRegisteredAfterIt()
        {
            // Guard(id, secret, signers) uses Services' IClock and ILog as they are when it needs them: one made
            // before the platform registered them is not left without its speed check (guard.gd reads Time itself).
            Services.Reset();
            try
            {
                // (LogsMarks as DataStart sets it in a debug or QA build, so that its lines can be read here.)
                var guard = new Guard(TestId, "dev", null) { LogsMarks = true };
                Assert.DoesNotThrow(() => guard.Process(0.016), "no clock yet: nothing to judge");
                var clock = new FakeClock { TicksUs = 9000000000, UnixTime = 1780000000.0 };    // the phone up 2.5 h
                var log = new RecordingLog();
                Services.Register<IClock>(clock);
                Services.Register<ILog>(log);
                guard.Process(0.016);                          // the first window starts here, not at the clock's zero
                clock.Advance(6.0, 3.0);
                guard.Process(0.016);                          // 2x fast: one strike
                // (Judging the time before the clock came would have made this the second strike in a row.)
                Assert.That(guard.Flags, Is.Empty);
                clock.Advance(6.0, 3.0);
                guard.Process(0.016);
                clock.Advance(6.0, 3.0);
                guard.Process(0.016);
                Assert.That(guard.Flags, Is.EqualTo(new[] { "speed" }));
                Assert.That(log.Lines, Is.EqualTo(new[] {
                    "warn: [Guard] integrity check failed: speed", "print: [LoneWolf] integrity flag: speed" }));

                // A Guard made with the services there: the same.
                var later = new Guard(TestId, "dev", null) { LogsMarks = true };
                for (int i = 0; i < 2; i++)
                {
                    clock.Advance(6.0, 3.0);
                    later.Process(0.016);
                }
                Assert.That(later.Flags, Is.EqualTo(new[] { "speed" }));
                later.CheckSignature(new FakePlatform { OsName = "Android" });
                Assert.That(log.Lines[log.Lines.Count - 1], Is.EqualTo("print: [LoneWolf] signature unknown (no signer list)"));

                // A clock registered anew: the window starts again on it, never judged against the old clock's
                // readings (here 100 s of its ticks against 1 s of wall time, which would be a strike).
                var fresh = new Guard(TestId, "dev", null);
                var other = new FakeClock { TicksUs = clock.TicksUs + 100000000, UnixTime = clock.UnixTime + 1.0 };
                Services.Register<IClock>(other);
                fresh.Process(0.016);
                other.Advance(6.0, 3.0);
                fresh.Process(0.016);                          // one odd window: one strike, no flag
                Assert.That(fresh.Flags, Is.Empty);
                other.Advance(6.0, 3.0);
                fresh.Process(0.016);
                Assert.That(fresh.Flags, Is.EqualTo(new[] { "speed" }), "two in a row on the new clock");
            }
            finally
            {
                Services.Reset();
            }
        }

        // ------------------------------------------------------------ APK signature

        [Test]
        public void SignerDigestsReadOneCertificateSha256PerLine()
        {
            // With Godot's string rules: is_valid_hex_number() takes one leading sign and hex_decode() then fails on
            // it (an empty digest that still counts), strip_edges() strips only characters up to the space, and
            // only ASCII 0-9 a-f A-F are hex digits.
            var cases = (List<object>)Golden["signer_digests [text, hex digests]"];
            Assert.That(cases.Count, Is.EqualTo(15));
            foreach (List<object> c in cases)
                Assert.That(Guard.SignerDigests((string)c[0]).ConvertAll(Hex), Is.EqualTo((List<object>)c[1]), Short((string)c[0]));
            Assert.That(Guard.SignerDigests(null), Is.Empty, "no text is no list");
        }

        [Test]
        public void TestSignerDigests()
        {
            // run_tests.gd _test_signer_digests, check for check.
            string hex = Repeat("0123456789abcdef", 4), upper = Repeat("0123456789ABCDEF", 4);
            var pairs = new List<string>();
            for (int i = 0; i < 64; i += 2)
                pairs.Add(upper.Substring(i, 2));
            string colons = string.Join(":", pairs);
            var d = Guard.SignerDigests(hex);
            Assert.That(d.Count == 1 && d[0].Length == 32 && d[0][0] == 0x01 && d[0][31] == 0xef, "signer file: a hex digest becomes 32 bytes");
            Assert.That(Guard.SignerDigests(colons + "\n"), Is.EqualTo(d), "signer file: keytool's AB:CD:.. form gives the same bytes");
            var two = Guard.SignerDigests(hex + "\n\n" + Repeat("ab", 32) + "\n");
            Assert.That(two.Count == 2 && two[1][0] == 0xab, "signer file: one accepted certificate per line");
            Assert.That(Guard.SignerDigests("").Count == 0 && Guard.SignerDigests(hex.Substring(0, 62)).Count == 0,
                "signer file: empty or short text is rejected");
            Assert.That(Guard.SignerDigests(hex + "\n" + hex.Substring(0, 63) + "z").Count == 0, "signer file: a non-hex line rejects the file");
            Assert.That(new Guard(TestId, "dev", null).SignatureStateNow(new FakePlatform()), Is.EqualTo("not android"),
                "signature check only runs on Android");
        }

        [Test]
        public void TheSignatureCheckAsksTheSystemOnlyOnAndroidAndOnlyWithASignerList()
        {
            string hex = Repeat("0123456789abcdef", 4);
            var log = new RecordingLog();
            var desktop = new FakePlatform { OsName = "Linux" };
            var guard = new Guard(TestId, "dev", new[] { hex }, new FakeClock(), log);
            guard.CheckSignature(desktop);
            Assert.That(guard.SignatureState, Is.EqualTo("not android"));
            Assert.That(log.Lines, Is.Empty, "the state is printed on Android only");
            Assert.That(desktop.SigningAsked, Is.Empty);

            // Android without a signer list: a debug build cannot know; a release build without one was altered.
            var phone = new FakePlatform { OsName = "Android" };
            guard = new Guard(TestId, "dev", null, new FakeClock(), log);
            guard.CheckSignature(phone);
            Assert.That(guard.SignatureState, Is.EqualTo("unknown (no signer list)"));
            Assert.That(guard.Flags, Is.Empty);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] signature unknown (no signer list)" }));
            guard = new Guard(TestId, "dev", new[] { "not a certificate digest" }, new FakeClock(), log);
            Assert.That(guard.SignatureStateNow(phone), Is.EqualTo("unknown (no signer list)"), "a bad list is no list");
            phone.Features.Add("template_release");
            log.Lines.Clear();
            guard = new Guard(TestId, "dev", new string[0], new FakeClock(), log);
            guard.CheckSignature(phone);
            Assert.That(guard.SignatureState, Is.EqualTo("mismatch (no signer list)"));
            Assert.That(guard.Flags, Is.EqualTo(new[] { "signature" }));
            Assert.That(phone.SigningAsked, Is.Empty);

            // With a list, the system decides for those certificates (one per line, joined as guard.gd joins SIGNERS).
            foreach (string answer in new[] { "ok", "unknown (android < 9)", "mismatch" })
            {
                phone.SigningAnswer = answer;
                phone.SigningAsked.Clear();
                log.Lines.Clear();
                guard = new Guard(TestId, "dev", new[] { hex, Repeat("AB:", 31) + "AB" }, new FakeClock(), log);
                guard.CheckSignature(phone);
                Assert.That(guard.SignatureState, Is.EqualTo(answer));
                Assert.That(phone.SigningAsked.Count, Is.EqualTo(1));
                Assert.That(new List<byte[]>(phone.SigningAsked[0]).ConvertAll(Hex), Is.EqualTo(new[] { hex, Repeat("ab", 32) }));
                Assert.That(guard.Flags, Is.EqualTo(answer == "mismatch" ? new[] { "signature" } : new string[0]), answer);
                Assert.That(log.Lines[0], Is.EqualTo("print: [LoneWolf] signature " + answer));
            }
        }

        // ------------------------------------------------------------ helpers

        /// Runs check in the invariant culture and in de-DE (a phone set to German writes 1,5): no signature, key
        /// or mask may depend on the phone's language (PLAN 2.9).
        internal static void InEachCulture(Action check)
        {
            CultureInfo culture = CultureInfo.CurrentCulture, ui = CultureInfo.CurrentUICulture;
            try
            {
                foreach (string name in new[] { "", "de-DE" })
                {
                    CultureInfo.CurrentCulture = new CultureInfo(name);
                    CultureInfo.CurrentUICulture = new CultureInfo(name);
                    check();
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = ui;
            }
        }

        /// The "_sig" of a Godot-written profile file (Goldens/Save/<file>): null when it is missing or not a String.
        internal static string FileSignature(string file)
        {
            string text = File.ReadAllText(Path.Combine(GoldenJson.Dir("Save"), file), new UTF8Encoding(false, true));
            Match m = Regex.Match(text, "^\t\"_sig\": \"([^\"\\\\]*)\",?\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
            return m.Success ? m.Groups[1].Value : null;
        }

        internal static string Hex(byte[] bytes)
        {
            const string digits = "0123456789abcdef";
            var b = new StringBuilder(bytes.Length * 2);
            foreach (byte x in bytes)
                b.Append(digits[x >> 4]).Append(digits[x & 15]);
            return b.ToString();
        }

        static string Sha256Hex(string text)
        {
            using (SHA256 sha = SHA256.Create())
                return Hex(sha.ComputeHash(new UTF8Encoding(false).GetBytes(text)));
        }

        static object Constant(GoldenObject constants, string name, string type)
        {
            var entry = (GoldenObject)constants[name];
            Assert.That(entry["types"], Is.EqualTo(type), name);
            return entry["value"];
        }

        internal static long Long(object decimalText) =>
            long.Parse((string)decimalText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

        internal static double Num(object v) => v is long l ? l : (double)v;

        internal static long Bits(double v) => BitConverter.DoubleToInt64Bits(v);

        internal static string Text(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        static string Repeat(string s, int n)
        {
            var b = new StringBuilder(s.Length * n);
            for (int i = 0; i < n; i++)
                b.Append(s);
            return b.ToString();
        }

        static string Short(string s) => s.Length <= 60 ? "\"" + s + "\"" : "\"" + s.Substring(0, 60) + "...\"";
    }
}
