// Data lane: Platform (Core's IPlatform), the OS and Android calls of the Godot game, answered as Godot 4.7.2 answers
// them: the Editor against Godot's editor binary on the desktop (Goldens/Save/platform.json, make_platform.gd), a phone
// through a stand-in for the Java calls, rule by rule as Godot's Android code (GodotIO, Godot, GodotNativeBridge,
// PermissionsUtil) and the game's own (guard.gd _signature_state, device_restore.gd per_app_ids, net_voice.gd).
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public class PlatformTests
    {
        const string TestPackage = "com.lonewolf.arena.unity";

        static GDict Golden => (GDict)PlatformTestKit.Golden("Save", "platform.json");

        internal static PlatformFacts Phone(Architecture arch = Architecture.Arm64, string package = TestPackage) => new PlatformFacts
        {
            Runtime = RuntimePlatform.Android,
            IsEditor = false,
            IsPlaying = true,
            PackageId = package,
            ProcessArchitecture = arch,
            Is64Bit = arch == Architecture.Arm64 || arch == Architecture.X64,
        };

        static PlatformFacts LinuxEditor(bool playing = true) => new PlatformFacts
        {
            Runtime = RuntimePlatform.LinuxEditor,
            IsEditor = true,
            IsPlaying = playing,
            PackageId = TestPackage,
            ProcessArchitecture = Architecture.X64,
            Is64Bit = true,
        };

        // ---------------------------------------------------------------- what the app is

        [Test]
        public void OsNamesAreGodots()
        {
            Assert.That(Platform.OsNameOf(RuntimePlatform.Android), Is.EqualTo("Android"));
            Assert.That(Platform.OsNameOf(RuntimePlatform.LinuxEditor), Is.EqualTo("Linux"));
            Assert.That(Platform.OsNameOf(RuntimePlatform.LinuxPlayer), Is.EqualTo("Linux"));
            Assert.That(Platform.OsNameOf(RuntimePlatform.WindowsEditor), Is.EqualTo("Windows"));
            Assert.That(Platform.OsNameOf(RuntimePlatform.WindowsPlayer), Is.EqualTo("Windows"));
            Assert.That(Platform.OsNameOf(RuntimePlatform.OSXEditor), Is.EqualTo("macOS"));
            Assert.That(Platform.OsNameOf(RuntimePlatform.OSXPlayer), Is.EqualTo("macOS"));
            Assert.That(Platform.OsNameOf(RuntimePlatform.IPhonePlayer), Is.EqualTo("iOS"));
            Assert.That(Platform.OsNameOf(RuntimePlatform.WebGLPlayer), Is.EqualTo("Web"));
        }

        [Test]
        public void ArchitectureNamesAreGodots()
        {
            Assert.That(Platform.ArchitectureNameOf(Architecture.Arm64), Is.EqualTo("arm64"));
            Assert.That(Platform.ArchitectureNameOf(Architecture.Arm), Is.EqualTo("arm32"));
            Assert.That(Platform.ArchitectureNameOf(Architecture.X64), Is.EqualTo("x86_64"));
            Assert.That(Platform.ArchitectureNameOf(Architecture.X86), Is.EqualTo("x86_32"));
        }

        /// Godot's editor binary running the game on a Linux x86_64 desktop is the Unity Editor running it: every tag,
        /// the names, and the off-Android answers of guard.gd, device_restore.gd and net_voice.gd's seams.
        [Test]
        public void TheEditorAnswersAsGodotsEditorOnTheDesktop()
        {
            GDict golden = Golden;
            var os = new FakeOs { Facts = LinuxEditor(), MachineIdText = "0123456789abcdef0123456789abcdef", UnityHz = 0.0 };
            var platform = new Platform(os, new TestLines());
            var features = (GDict)golden["features"];
            Assert.That(features.Count, Is.GreaterThanOrEqualTo(40), "the golden's tags");
            var wrong = new List<string>();
            foreach (KeyValuePair<string, object> tag in features)
            {
                if (platform.HasFeature(tag.Key) != (bool)tag.Value)
                    wrong.Add(tag.Key + " (Godot " + tag.Value + ")");
            }
            Assert.That(wrong, Is.Empty, "OS.has_feature");
            Assert.That(platform.OsName, Is.EqualTo((string)golden["os_name"]));
            Assert.That(platform.Model, Is.EqualTo((string)golden["model_name"]));
            Assert.That(platform.ArchitectureName, Is.EqualTo((string)golden["architecture"]));
            Assert.That((bool)golden["unique_id_is_machine_id"], Is.True);
            Assert.That(platform.UniqueId, Is.EqualTo(os.MachineIdText), "OS.get_unique_id() on Linux: the machine id");
            Assert.That(platform.VirtualKeyboardHeight, Is.EqualTo(Convert.ToInt32(golden["keyboard_height"])));
            Assert.That(platform.ScreenRefreshRate, Is.EqualTo((float)Convert.ToDouble(golden["refresh_rate_no_screen"])),
                "screen_get_refresh_rate() where it cannot tell");
            Assert.That(platform.PerAppIds(), Is.EqualTo((bool)golden["per_app_ids"]));
            Assert.That((string)golden["phone_id"], Is.Empty, "device_restore.gd phone_id(): off Android");
            Assert.That(Convert.ToInt32(golden["cert_input_sha256"]), Is.EqualTo(Platform.CERT_INPUT_SHA256));
            Assert.That((long)Platform.CERT_INPUT_SHA256, Is.EqualTo(Guard.CERT_INPUT_SHA256));
            var guard = new Guard("test-device-0001", "dev", new[] { new string('a', 64) }, null, null);
            Assert.That(guard.SignatureStateNow(platform), Is.EqualTo((string)golden["signature_state"]));
            var granted = (List<object>)golden["granted"];
            Assert.That(platform.MicGranted, Is.EqualTo(granted.Contains(Platform.MIC_PERMISSION)));
            bool? now = null;
            platform.RequestMic(g => now = g);
            Assert.That(now, Is.EqualTo((bool)golden["request_permission"]), "request_permission's answer, at once");
            Assert.That(os.AndroidCalls, Is.Zero, "no Java call off Android");
        }

        [Test]
        public void FeatureTagsOfPhonesAndTheEditor()
        {
            string[] testPhone = { "android", "mobile", "template", "template_debug", "debug", "64", "arm64", "arm",
                "arm64-v8a", "threads", "single" };
            string[] releasePhone32 = { "android", "mobile", "template", "template_release", "release", "32", "arm32", "arm",
                "armv7a", "armv7", "armeabi-v7a", "armeabi", "threads", "single" };
            var all = new List<string>();
            foreach (KeyValuePair<string, object> tag in (GDict)Golden["features"])
                all.Add(tag.Key);
            foreach (string tag in all)
            {
                Assert.That(Platform.HasFeatureOf(tag, Phone()), Is.EqualTo(Array.IndexOf(testPhone, tag) >= 0),
                    "a test build (" + TestPackage + ", arm64): " + tag);
                Assert.That(Platform.HasFeatureOf(tag, Phone(Architecture.Arm, BuildInfo.ReleasePackage)),
                    Is.EqualTo(Array.IndexOf(releasePhone32, tag) >= 0), "a release build (armv7): " + tag);
            }
            Assert.That(Platform.HasFeatureOf("template_release", Phone(Architecture.Arm64, BuildInfo.ReleasePackage)), Is.True);
            Assert.That(Platform.HasFeatureOf("template_release", Phone(Architecture.Arm64, BuildInfo.ReleasePackage + ".unity")),
                Is.False, "only the real game's package is a release");
            Assert.That(Platform.HasFeatureOf("template_release", Phone(Architecture.Arm64,
                BuildInfo.ReleasePackage.ToUpperInvariant())), Is.False, "and that to the letter");
            var editorRelease = LinuxEditor();
            editorRelease.PackageId = BuildInfo.ReleasePackage;
            Assert.That(Platform.HasFeatureOf("template_release", editorRelease), Is.False, "the Editor is never a release");
            Assert.That(Platform.HasFeatureOf("debug", editorRelease), Is.True);
            Assert.That(Platform.HasFeatureOf("editor_hint", LinuxEditor(false)), Is.True, "the Editor, the game not running");
            Assert.That(Platform.HasFeatureOf("editor_runtime", LinuxEditor(false)), Is.False);
            Assert.That(Platform.HasFeatureOf(null, Phone()), Is.False);
            Assert.That(Platform.HasFeatureOf("s3tc", Phone()), Is.False, "a tag the game never asks");
            Assert.That(Platform.HasFeatureOf("ANDROID", Phone()), Is.False, "tags are exact");
        }

        // ---------------------------------------------------------------- the device

        [Test]
        public void UniqueIdOnAPhoneIsTheRawAndroidIdReadOnce()
        {
            var os = new FakeOs { Facts = Phone(), AndroidIdText = " 9774D56D682E549C\n" };
            var platform = new Platform(os, null);
            Assert.That(platform.UniqueId, Is.EqualTo(" 9774D56D682E549C\n"), "as Settings.Secure gives it: no trim, no case change");
            os.AndroidIdText = "ffffffffffffffff";
            Assert.That(platform.UniqueId, Is.EqualTo(" 9774D56D682E549C\n"), "read once, as GodotIO at start");
            Assert.That(os.AndroidIdReads, Is.EqualTo(1));

            Assert.That(new Platform(new FakeOs { Facts = Phone(), AndroidIdText = null }, null).UniqueId, Is.EqualTo(""),
                "no ANDROID_ID: \"\"");
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Throws = true }, null).UniqueId, Is.EqualTo(""));
            var phone = new FakeOs { Facts = Phone(), AndroidIdText = "a1b2c3d4e5f60718", UniqueIdentifier = "unity-id" };
            Assert.That(new Platform(phone, null).UniqueId, Is.EqualTo("a1b2c3d4e5f60718"),
                "never SystemInfo.deviceUniqueIdentifier on a phone");

            var windows = LinuxEditor();
            windows.Runtime = RuntimePlatform.WindowsEditor;
            Assert.That(new Platform(new FakeOs { Facts = windows, UniqueIdentifier = "unity-id" }, null).UniqueId,
                Is.EqualTo("unity-id"), "desktops other than Linux: Unity's id");
        }

        /// OS_LinuxBSD::get_unique_id on this machine (when it is a Linux machine): the same id Godot reads. The id itself
        /// is never printed.
        [Test]
        public void UniqueIdOnLinuxIsTheMachineIdGodotReads()
        {
            Assume.That(File.Exists(OsCalls.MACHINE_ID), "a Linux machine");
            string godots = "";
            foreach (string line in File.ReadAllText(OsCalls.MACHINE_ID, new UTF8Encoding(false)).Split('\n'))
            {
                godots = line.Trim(' ', '\t', '\r', '\n', '\v', '\f');
                if (godots.Length > 0)
                    break;
            }
            string ours = new OsCalls().MachineId();
            Assert.That(ours == godots, Is.True, "the machine id as Godot reads it");
            Assert.That(ours.Length, Is.EqualTo(Convert.ToInt32(Golden["unique_id_length"])), "a machine id's 32 hex digits");
            Assert.That(OsCalls.StripEdges(" \t\u0001abc def\r\n "), Is.EqualTo("abc def"), "strip_edges: up to the space");
            Assert.That(OsCalls.StripEdges("   "), Is.EqualTo(""));
        }

        [Test]
        public void ModelOnAPhoneIsBuildModel()
        {
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Model = "Pixel 7", DeviceModelText = "Google Pixel 7" }, null).Model,
                Is.EqualTo("Pixel 7"), "Build.MODEL, not Unity's maker-and-model");
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Model = "" }, null).Model, Is.EqualTo("GenericDevice"));
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Model = null }, null).Model, Is.EqualTo("GenericDevice"));
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Throws = true }, null).Model, Is.EqualTo("GenericDevice"));
            Assert.That(new Platform(new FakeOs { Facts = LinuxEditor(), DeviceModelText = "Some PC" }, null).Model,
                Is.EqualTo("GenericDevice"), "Godot's Linux desktop");
        }

        [Test]
        public void PerAppIdsAsDeviceRestore()
        {
            var off = new FakeOs { Facts = LinuxEditor(), Sdk = 34 };
            Assert.That(new Platform(off, null).PerAppIds(), Is.False, "off Android");
            Assert.That(off.AndroidCalls, Is.Zero);
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Sdk = 34, Context = false }, null).PerAppIds(), Is.False, "no context");
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Sdk = 34, PackageManager = false }, null).PerAppIds(), Is.False);
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Sdk = 25 }, null).PerAppIds(), Is.False, "Android 7.1: one id for all apps");
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Sdk = 26 }, null).PerAppIds(), Is.True, "Android 8: canRequestPackageInstalls");
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Sdk = 36 }, null).PerAppIds(), Is.True);
            Assert.That(new Platform(new FakeOs { Facts = Phone(), Sdk = 36, Throws = true }, null).PerAppIds(), Is.False);
        }

        [Test]
        public void SigningCheckSaysWhatGuardGdSays()
        {
            byte[] a = Digest(0xaa), b = Digest(0xbb);
            var listed = new List<byte[]> { a, b };
            Assert.That(new Platform(new FakeOs { Facts = LinuxEditor() }, null).SigningCheck(listed),
                Is.EqualTo("unknown (no android runtime)"));
            Assert.That(Check(new FakeOs { Context = false }, listed), Is.EqualTo("unknown (no context)"));
            Assert.That(Check(new FakeOs { PackageManager = false }, listed), Is.EqualTo("unknown (android < 9)"));
            Assert.That(Check(new FakeOs { Sdk = 27 }, listed), Is.EqualTo("unknown (android < 9)"));

            var os = new FakeOs { Signed = { SigningAnswer.No, SigningAnswer.Yes } };
            Assert.That(Check(os, listed), Is.EqualTo("ok"), "the second certificate is the APK's");
            Assert.That(os.AskedDigests.Count, Is.EqualTo(2));
            Assert.That(os.AskedDigests[0], Is.EqualTo(a));
            Assert.That(os.AskedDigests[1], Is.EqualTo(b));
            Assert.That(Check(new FakeOs { Signed = { SigningAnswer.Yes } }, listed), Is.EqualTo("ok"));
            Assert.That(Check(new FakeOs { Signed = { SigningAnswer.No, SigningAnswer.No } }, listed), Is.EqualTo("mismatch"));
            var stops = new FakeOs { Signed = { SigningAnswer.NoAnswer, SigningAnswer.Yes } };
            Assert.That(Check(stops, listed), Is.EqualTo("unknown (no answer)"));
            Assert.That(stops.AskedDigests.Count, Is.EqualTo(1), "Godot stops at the first call that fails");
            Assert.That(Check(new FakeOs { Signed = { SigningAnswer.JavaError, SigningAnswer.Yes } }, listed), Is.EqualTo("unknown (java error)"));
            Assert.That(Check(new FakeOs { SigningThrows = true }, listed), Is.EqualTo("unknown (java error)"));
            Assert.That(Check(new FakeOs(), new List<byte[]>()), Is.EqualTo("mismatch"), "no certificate confirmed");
        }

        /// guard.gd _check_signature through this platform: STEP 2e's line on a debug-key test build is
        /// "[LoneWolf] signature unknown (no signer list)", and only a mismatch flags.
        [Test]
        public void GuardChecksTheApkThroughThePlatform()
        {
            var lines = new TestLines();
            var guard = new Guard("test-device-0001", "dev", null, null, lines);
            guard.CheckSignature(new Platform(new FakeOs { Facts = Phone() }, null));
            Assert.That(guard.SignatureState, Is.EqualTo("unknown (no signer list)"));
            Assert.That(lines.Lines, Is.EqualTo(new[] { "print: [LoneWolf] signature unknown (no signer list)" }));
            Assert.That(guard.Flags, Is.Empty);

            lines = new TestLines();
            guard = new Guard("test-device-0001", "dev", null, null, lines);
            guard.CheckSignature(new Platform(new FakeOs { Facts = Phone(Architecture.Arm64, BuildInfo.ReleasePackage) }, null));
            Assert.That(guard.SignatureState, Is.EqualTo("mismatch (no signer list)"), "a release build without its list was altered");
            Assert.That(guard.Flags, Is.EqualTo(new[] { "signature" }));

            string signer = new string('c', 64);
            lines = new TestLines();
            guard = new Guard("test-device-0001", "dev", new[] { signer }, null, lines);
            var os = new FakeOs { Facts = Phone(Architecture.Arm64, BuildInfo.ReleasePackage), Signed = { SigningAnswer.Yes } };
            guard.CheckSignature(new Platform(os, null));
            Assert.That(guard.SignatureState, Is.EqualTo("ok"));
            Assert.That(lines.Lines, Is.EqualTo(new[] { "print: [LoneWolf] signature ok" }));
            Assert.That(os.AskedDigests[0], Is.EqualTo(Digest(0xcc)), "the listed SHA-256, decoded");

            guard = new Guard("test-device-0001", "dev", new[] { signer }, null, new TestLines());
            guard.CheckSignature(new Platform(new FakeOs { Facts = Phone(), Signed = { SigningAnswer.No } }, null));
            Assert.That(guard.SignatureState, Is.EqualTo("mismatch"));
            Assert.That(guard.Flags, Is.EqualTo(new[] { "signature" }));

            lines = new TestLines();
            guard = new Guard("test-device-0001", "dev", new[] { signer }, null, lines);
            guard.CheckSignature(new Platform(new FakeOs { Facts = LinuxEditor() }, null));
            Assert.That(guard.SignatureState, Is.EqualTo("not android"));
            Assert.That(lines.Lines, Is.Empty, "printed on Android only");
        }

        [Test]
        public void VibrateAsGodotNativeBridge()
        {
            var off = new FakeOs { Facts = LinuxEditor() };
            new Platform(off, null).Vibrate(250);
            Assert.That(off.Buzzes, Is.Empty, "Godot's desktops do not buzz");
            Assert.That(off.AndroidCalls, Is.Zero);

            var os = new FakeOs { Sdk = 30 };
            var platform = new Platform(os, null);
            platform.Vibrate(250);
            platform.Vibrate(0);
            platform.Vibrate(-5);
            platform.Vibrate(120);
            Assert.That(os.Buzzes, Is.EqualTo(new[] { "one shot 250 ms, amplitude -1", "one shot 120 ms, amplitude -1" }),
                "VibrationEffect.createOneShot(ms, DEFAULT_AMPLITUDE); nothing for 0 or less");
            Assert.That(os.PermissionChecks, Is.EqualTo(new[] { Platform.VIBRATE_PERMISSION }), "asked once a run");

            var old = new FakeOs { Sdk = 25 };
            new Platform(old, null).Vibrate(120);
            Assert.That(old.Buzzes, Is.EqualTo(new[] { "legacy 120 ms" }), "vibrate(ms) before Android 8");

            var refused = new FakeOs();
            refused.Granted.Clear();
            var p = new Platform(refused, null);
            p.Vibrate(250);
            p.Vibrate(250);
            Assert.That(refused.Buzzes, Is.Empty, "no VIBRATE permission: nothing");
            Assert.That(refused.PermissionChecks.Count, Is.EqualTo(1));

            var none = new FakeOs { Vibrator = false };
            new Platform(none, null).Vibrate(250);
            Assert.That(none.Buzzes, Is.Empty, "no vibrator: nothing");

            var lines = new TestLines();
            var security = new FakeOs { BuzzThrowsSecurity = true };
            new Platform(security, lines).Vibrate(250);
            Assert.That(lines.Lines, Is.EqualTo(new[] { "warn: " + Platform.NO_VIBRATE_PERMISSION }));
            Assert.That(Platform.NO_VIBRATE_PERMISSION, Is.EqualTo("SecurityException: VIBRATE permission not found. Make sure it is "
                + "declared in the manifest or enabled in the export preset."), "GodotNativeBridge's words");
        }

        // ---------------------------------------------------------------- the screen

        static int KeyboardOf(FakeOs os) => new Platform(os, null).VirtualKeyboardHeight;

        /// Android 11 and up: the keyboard's own insets of the window.
        [Test]
        public void KeyboardHeightInScreenPixels()
        {
            Assert.That(KeyboardOf(new FakeOs { Sdk = 30, Height = 960, WindowPx = 960, InsetPx = 645 }), Is.EqualTo(645), "645 of 960 pixels");
            Assert.That(KeyboardOf(new FakeOs { Sdk = 36, Height = 1080, WindowPx = 1080, InsetPx = 600, Safe = new Rect(96, 0, 2304, 1080) }),
                Is.EqualTo(600), "a camera cutout at a short side: the window has the whole height");
            Assert.That(KeyboardOf(new FakeOs { InsetPx = 0 }), Is.Zero, "closed, or a keyboard that floats");
            Assert.That(KeyboardOf(new FakeOs { InsetPx = -3 }), Is.Zero);
            Assert.That(KeyboardOf(new FakeOs { InsetPx = 40 }), Is.EqualTo(40), "a strip of suggestions over a keyboard of keys");
            Assert.That(KeyboardOf(new FakeOs { InsetPx = 5000 }), Is.EqualTo(1080), "no more than the window");
            Assert.That(KeyboardOf(new FakeOs { WindowPx = 0, InsetPx = 645 }), Is.Zero, "no window");
            Assert.That(KeyboardOf(new FakeOs { Throws = true, InsetPx = 645 }), Is.Zero, "a Java call that failed");
            Assert.That(KeyboardOf(new FakeOs { Facts = LinuxEditor(), InsetPx = 500 }), Is.Zero, "Godot's desktops have no on-screen keyboard");
        }

        /// The text input wants no keyboard any more once the app has put it away (for its done key, and for the phone's back
        /// that came as a key: KeyboardLiftPhoneTests); it still wants one that went by itself.
        [Test]
        public void WhatClosedTheKeyboard()
        {
            Assert.That(new Platform(new FakeOs { Wanted = false }, null).KeyboardDoneKey, Is.True, "the done key");
            Assert.That(new Platform(new FakeOs { Wanted = true }, null).KeyboardDoneKey, Is.False, "the phone's back, which the keyboard took, or its own hide key");
            Assert.That(new Platform(new FakeOs { Wanted = null }, null).KeyboardDoneKey, Is.False, "not known: nothing is submitted");
            Assert.That(new Platform(new FakeOs { Throws = true }, null).KeyboardDoneKey, Is.False, "nor when a call fails");
            Assert.That(new Platform(new FakeOs { Facts = LinuxEditor(), Wanted = true }, null).KeyboardDoneKey, Is.True, "no keyboard on the screen at all");
        }

        /// Before Android 11 it is the part of the window that is not to be seen, where that is no navigation bar.
        [TestCase(25)]
        [TestCase(29)]
        public void KeyboardHeightBeforeAndroid11(int sdk)
        {
            Assert.That(KeyboardOf(new FakeOs { Sdk = sdk, Height = 960, WindowPx = 960, VisiblePx = 315 }), Is.EqualTo(645));
            Assert.That(KeyboardOf(new FakeOs { Sdk = sdk, Height = 960, WindowPx = 960, VisiblePx = 960 }), Is.Zero, "all of it is to be seen: closed");
            Assert.That(KeyboardOf(new FakeOs { Sdk = sdk, Height = 720, WindowPx = 720, VisiblePx = 612 }), Is.Zero,
                "48 dp of 320: a navigation bar that came for a moment");
            Assert.That(KeyboardOf(new FakeOs { Sdk = sdk, Height = 720, WindowPx = 720, VisiblePx = 480 }), Is.EqualTo(240), "a third: a low keyboard");
            Assert.That(KeyboardOf(new FakeOs { Sdk = sdk, VisiblePx = 1200 }), Is.Zero);
            Assert.That(KeyboardOf(new FakeOs { Sdk = sdk, VisiblePx = 0 }), Is.Zero, "no answer");
            Assert.That(KeyboardOf(new FakeOs { Sdk = sdk, Throws = true, VisiblePx = 300 }), Is.Zero, "a Java call that failed");
        }

        /// The game's picture in fewer pixels than the window's (Screen.SetResolution): the height is the picture's, which
        /// KeyboardLift compares with Screen.height.
        [Test]
        public void KeyboardHeightInThePicturesPixels()
        {
            Assert.That(KeyboardOf(new FakeOs { Height = 720, WindowPx = 1440, InsetPx = 900 }), Is.EqualTo(450));
            Assert.That(KeyboardOf(new FakeOs { Height = 720, WindowPx = 1080, InsetPx = 1000 }), Is.EqualTo(667), "to the nearest");
            Assert.That(KeyboardOf(new FakeOs { Sdk = 28, Height = 720, WindowPx = 1440, VisiblePx = 540 }), Is.EqualTo(450));
        }

        [Test]
        public void RefreshRateAsGodotIO()
        {
            Assert.That(new Platform(new FakeOs { DisplayHz = 120.0 }, null).ScreenRefreshRate, Is.EqualTo(120f));
            Assert.That(new Platform(new FakeOs { DisplayHz = 59.94 }, null).ScreenRefreshRate, Is.EqualTo(59.94f));
            Assert.That(new Platform(new FakeOs { DisplayHz = null }, null).ScreenRefreshRate, Is.EqualTo(-1f), "no display");
            Assert.That(new Platform(new FakeOs { DisplayHz = 0.0 }, null).ScreenRefreshRate, Is.EqualTo(-1f));
            Assert.That(new Platform(new FakeOs { Throws = true }, null).ScreenRefreshRate, Is.EqualTo(-1f));
            Assert.That(new Platform(new FakeOs { DisplayHz = 90.0, UnityHz = 60.0 }, null).ScreenRefreshRate, Is.EqualTo(90f),
                "the display's own rate on a phone");
            Assert.That(new Platform(new FakeOs { Facts = LinuxEditor(), UnityHz = 144.0 }, null).ScreenRefreshRate, Is.EqualTo(144f));
            Assert.That(new Platform(new FakeOs { Facts = LinuxEditor(), UnityHz = double.NaN }, null).ScreenRefreshRate, Is.EqualTo(-1f));
        }

        /// The settings offer 90 and 120 FPS where the screen can show them. The game's own frame rate sets the rate it
        /// runs at: Android's frame pacing asks for a screen that fits it, so at 60 FPS a 120 Hz phone goes to 60 Hz, and
        /// the settings, which went by the rate of now, no longer offered the faster ones. (Godot's game asks the screen
        /// for nothing: there the rate of now is the screen's own.)
        [Test]
        public void AScreenSlowedForTheGameStillOffersItsFasterFrameRates()
        {
            var phone = new Platform(new FakeOs { DisplayHz = 60.0, TopHz = 120.0 }, null);
            Assert.That(phone.ScreenRefreshRate, Is.EqualTo(120f));
            Assert.That(GameState.FpsOptionsFor(phone.ScreenRefreshRate), Is.EqualTo(new[] { 30L, 60L, 90L, 120L }));
            Assert.That(phone.ScreenRateNow, Is.EqualTo(60f), "what the governor and the log go by");
            Assert.That(new Platform(new FakeOs { DisplayHz = 60.0, TopHz = null }, null).ScreenRefreshRate, Is.EqualTo(60f),
                "a phone that does not tell its screen's other rates: the one it runs at");
            Assert.That(new Platform(new FakeOs { DisplayHz = null, TopHz = 90.0 }, null).ScreenRefreshRate, Is.EqualTo(90f));
            Assert.That(new Platform(new FakeOs { DisplayHz = 60.0, TopHz = 120.0, TopThrows = true }, null).ScreenRefreshRate, Is.EqualTo(60f));
        }

        [Test]
        public void SafeAreaInsetsLeftTopRightBottom()
        {
            // A landscape phone 2400 x 1080 with a punch-hole on the left: Unity's safe area starts 110 pixels in.
            var os = new FakeOs { Width = 2400, Height = 1080, Safe = new Rect(110, 0, 2290, 1080) };
            var platform = new Platform(os, null);
            Assert.That(platform.SafeAreaInsets, Is.EqualTo(new[] { 110f, 0f, 0f, 0f }));
            Assert.That(platform.SafeAreaInsets, Is.Not.SameAs(platform.SafeAreaInsets), "a new array each time");
            os.Safe = new Rect(0, 50, 2300, 1000);   // y up from the bottom: 50 below, 30 above, 100 right
            Assert.That(platform.SafeAreaInsets, Is.EqualTo(new[] { 0f, 30f, 100f, 50f }));
            os.Width = 0;
            Assert.That(platform.SafeAreaInsets, Is.EqualTo(new[] { 0f, 0f, 0f, 0f }));
        }

        // ---------------------------------------------------------------- clipboard and links

        [Test]
        public void ClipboardAsGodot()
        {
            var os = new FakeOs { ClipboardText = null };
            var platform = new Platform(os, null);
            Assert.That(platform.ClipboardGet(), Is.EqualTo(""), "no text on the clipboard");
            platform.ClipboardSet("WOLF-1234");
            Assert.That(os.ClipboardText, Is.EqualTo("WOLF-1234"));
            Assert.That(platform.ClipboardGet(), Is.EqualTo("WOLF-1234"));
            platform.ClipboardSet(null);
            Assert.That(os.ClipboardText, Is.EqualTo(""));
            Assert.That(new Platform(new FakeOs { Throws = true }, null).ClipboardGet(), Is.EqualTo(""));
        }

        [Test]
        public void OpenUrlNeverLogsTheLink()
        {
            const string link = "https://downloads.example.invalid/wolf-arena?build=31&order=order-123";
            var os = new FakeOs();
            new Platform(os, null).OpenUrl(link);
            new Platform(os, null).OpenUrl("");
            new Platform(os, null).OpenUrl(null);
            Assert.That(os.Opened, Is.EqualTo(new[] { link }), "the link as given; nothing for an empty one");
            var lines = new TestLines();
            new Platform(new FakeOs { Throws = true }, lines).OpenUrl(link);
            Assert.That(lines.Lines.Count, Is.EqualTo(1));
            Assert.That(lines.Lines[0], Does.Not.Contain("example").And.Not.Contain("order-123").And.Not.Contain("https"),
                "a link can carry an account's or an order's numbers");
        }

        [Test]
        public void TheShareSheetOpensOnAPhoneOnlyAndNeverLogsTheText()
        {
            const string invite = "JOIN MY CUSTOM ROOM! ROOM ID: 123456 PASSWORD: 9999";
            var os = new FakeOs();
            var platform = new Platform(os, null);
            Assert.That(platform, Is.InstanceOf<IShareSheet>(), "the app's platform has the share sheet");
            Assert.That(platform.ShareText(invite, "INVITE YOUR FRIENDS"), Is.True);
            Assert.That(platform.ShareText("", "INVITE YOUR FRIENDS"), Is.False, "nothing to share");
            Assert.That(platform.ShareText(null, null), Is.False);
            Assert.That(os.Shared, Is.EqualTo(new[] { "INVITE YOUR FRIENDS: " + invite }), "one sheet, the text as given");

            var desktop = new FakeOs { Facts = new PlatformFacts { Runtime = RuntimePlatform.LinuxPlayer } };
            Assert.That(new Platform(desktop, null).ShareText(invite, "INVITE YOUR FRIENDS"), Is.False, "no share sheet off Android");
            var editor = new FakeOs();
            editor.Facts = new PlatformFacts { Runtime = RuntimePlatform.Android, IsEditor = true };
            Assert.That(new Platform(editor, null).ShareText(invite, "INVITE YOUR FRIENDS"), Is.False, "nor in the Editor");
            Assert.That(desktop.AndroidCalls + editor.AndroidCalls, Is.EqualTo(0));

            var lines = new TestLines();
            Assert.That(new Platform(new FakeOs { Throws = true }, lines).ShareText(invite, "INVITE YOUR FRIENDS"), Is.False,
                "a failed call: the caller copies the text instead");
            Assert.That(lines.Lines.Count, Is.EqualTo(1));
            Assert.That(lines.Lines[0], Does.Not.Contain("9999").And.Not.Contain("123456"), "an invite carries the room's password");
        }

        // ---------------------------------------------------------------- the microphone

        [Test]
        public void MicOffAndroidIsAllowedAtOnce()
        {
            var os = new FakeOs { Facts = LinuxEditor() };
            var platform = new Platform(os, null);
            Assert.That(platform.MicGranted, Is.False, "get_granted_permissions() lists nothing on a desktop");
            var answers = new List<bool>();
            platform.RequestMic(answers.Add);
            Assert.That(answers, Is.EqualTo(new[] { true }), "request_permission() is true on a desktop, at once");
            Assert.That(os.AndroidCalls, Is.Zero);
        }

        [Test]
        public void MicOnAPhoneAsNetVoiceSeesIt()
        {
            var os = new FakeOs { Granted = { Platform.MIC_PERMISSION } };
            var platform = new Platform(os, null);
            Assert.That(platform.MicGranted, Is.True);
            var answers = new List<bool>();
            platform.RequestMic(answers.Add);
            Assert.That(answers, Is.EqualTo(new[] { true }), "granted already: true at once");
            Assert.That(os.Requests, Is.Empty, "no question shown");

            os = new FakeOs();
            platform = new Platform(os, null);
            Assert.That(platform.MicGranted, Is.False);
            answers.Clear();
            platform.RequestMic(answers.Add);
            Assert.That(os.Requests, Is.EqualTo(new[] { Platform.MIC_PERMISSION }), "Android's question");
            Assert.That(answers, Is.Empty, "request_permission() false: the answer comes later");
            os.Answer(0, PermissionAnswer.Granted);
            Assert.That(answers, Is.Empty, "never on Android's thread");
            platform.Process(0.016);
            Assert.That(answers, Is.EqualTo(new[] { true }), "on_request_permissions_result, in the frame loop");
            platform.Process(0.016);
            Assert.That(answers.Count, Is.EqualTo(1), "once");

            answers.Clear();
            platform.RequestMic(answers.Add);
            platform.RequestMic(g => answers.Add(!g));
            os.Answer(1, PermissionAnswer.Denied);
            os.Answer(2, PermissionAnswer.Denied);
            platform.Process(0.016);
            Assert.That(answers, Is.EqualTo(new[] { false, true }), "a refusal (also \"don't ask again\"), each to its own");

            answers.Clear();
            platform.RequestMic(answers.Add);
            os.Answer(3, PermissionAnswer.Dismissed);
            platform.Process(0.016);
            Assert.That(answers, Is.Empty, "an interrupted question: no answer, as Godot");

            var lines = new TestLines();
            os = new FakeOs();
            platform = new Platform(os, lines);
            answers.Clear();
            platform.RequestMic(_ => throw new InvalidOperationException("a handler that fails"));
            platform.RequestMic(answers.Add);
            os.Answer(0, PermissionAnswer.Granted);
            os.Answer(1, PermissionAnswer.Granted);
            platform.Process(0.016);
            Assert.That(answers, Is.EqualTo(new[] { true }), "one handler's failure does not lose the next answer");
            Assert.That(lines.Lines.Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- the real calls, in the Editor

        /// The Editor's own Platform (no stand-in): Godot's editor-binary answers where they do not depend on the machine.
        /// Nothing here touches the machine's clipboard or opens a link.
        [Test]
        public void TheRealPlatformInTheEditor()
        {
            Assume.That(Application.isEditor, "the Unity Editor");
            var lines = new TestLines();
            var platform = Platform.ForThisApp(lines);
            Assert.That(platform.HasFeature("editor"), Is.True);
            Assert.That(platform.HasFeature("template"), Is.False);
            Assert.That(platform.HasFeature("mobile"), Is.False);
            Assert.That(platform.HasFeature("template_release"), Is.False);
            Assert.That(platform.SigningCheck(new List<byte[]> { Digest(1) }), Is.EqualTo("unknown (no android runtime)"));
            Assert.That(platform.PerAppIds(), Is.False);
            Assert.That(platform.MicGranted, Is.False);
            Assert.That(platform.VirtualKeyboardHeight, Is.Zero);
            platform.Vibrate(100);
            Assert.That(platform.SafeAreaInsets.Length, Is.EqualTo(4));
            float hz = platform.ScreenRefreshRate;
            Assert.That(hz == -1f || hz > 0f, Is.True, "a rate, or -1");
            if (Application.platform == RuntimePlatform.LinuxEditor)
            {
                Assert.That(platform.OsName, Is.EqualTo("Linux"));
                Assert.That(platform.Model, Is.EqualTo("GenericDevice"));
                Assert.That(platform.UniqueId == new OsCalls().MachineId(), Is.True, "the machine id");
            }
            Assert.That(platform.ArchitectureName, Is.EqualTo(Environment.Is64BitProcess ? "x86_64" : "x86_32").Or.EqualTo("arm64"));

            // OS.has_feature from another thread (Unity answers Application.isPlaying on the main thread only).
            bool? hint = null;
            Exception failed = null;
            var worker = new Thread(() =>
            {
                try
                {
                    hint = platform.HasFeature("editor_hint");
                }
                catch (Exception e)
                {
                    failed = e;
                }
            });
            worker.Start();
            Assert.That(worker.Join(10000), Is.True);
            Assert.That(failed, Is.Null, "OS.has_feature off the main thread");
            Assert.That(hint, Is.EqualTo(platform.HasFeature("editor_hint")));
            Assert.That(hint, Is.EqualTo(!Application.isPlaying));
            Assert.That(lines.Lines, Is.Empty);
        }

        // ---------------------------------------------------------------- the stand-in

        static byte[] Digest(int fill)
        {
            var d = new byte[32];
            for (int i = 0; i < d.Length; i++)
                d[i] = (byte)fill;
            return d;
        }

        static string Check(FakeOs os, IList<byte[]> listed)
        {
            os.Facts = Phone();
            return new Platform(os, null).SigningCheck(listed);
        }

        /// A phone (arm64 test build, Android 14) unless the test says otherwise: every Java call is counted, and off
        /// Android a Java call is a test failure (AndroidCalls).
        internal sealed class FakeOs : IOsCalls
        {
            public PlatformFacts Facts { get; set; } = Phone();
            public int Sdk = 34;
            public string AndroidIdText = "a1b2c3d4e5f60718";
            public string Model = "Pixel 7";
            public bool Context = true;
            public bool PackageManager = true;
            public bool Vibrator = true;
            public bool Throws;
            public bool SigningThrows;
            public bool BuzzThrowsSecurity;
            public readonly List<SigningAnswer> Signed = new List<SigningAnswer>();
            public readonly HashSet<string> Granted = new HashSet<string> { Platform.VIBRATE_PERMISSION };
            public double? DisplayHz = 60.0;
            public double? TopHz;                // the fastest of the screen's rates (null: it does not tell them)
            public bool TopThrows;
            public string MachineIdText = "";
            public string UniqueIdentifier = "unity-id";
            public string DeviceModelText = "Unity Model";
            public string ClipboardText = "";
            public int WindowPx = 1080;          // the window's height, what its keyboard covers, where its visible part ends
            public int InsetPx;
            public int VisiblePx = 1080;
            public bool? Wanted = true;          // the text input still wants its keyboard
            public Rect Safe = new Rect(0, 0, 2400, 1080);
            public int Width = 2400;
            public int Height = 1080;
            public double UnityHz = 60.0;

            public int AndroidCalls;
            public int AndroidIdReads;
            public readonly List<byte[]> AskedDigests = new List<byte[]>();
            public readonly List<string> PermissionChecks = new List<string>();
            public readonly List<string> Requests = new List<string>();
            readonly List<Action<PermissionAnswer>> pending = new List<Action<PermissionAnswer>>();
            public readonly List<string> Buzzes = new List<string>();
            public readonly List<string> Opened = new List<string>();

            void Java()
            {
                AndroidCalls++;
                if (Facts.Runtime != RuntimePlatform.Android || Facts.IsEditor)
                    Assert.Fail("a Java call off Android");
                if (Throws)
                    throw new InvalidOperationException("java.lang.RuntimeException");
            }

            /// Android answers the n-th request (from its own thread in the app).
            public void Answer(int n, PermissionAnswer a) => pending[n](a);

            public int SdkInt() { Java(); return Sdk; }
            public string AndroidId() { Java(); AndroidIdReads++; return AndroidIdText; }
            public string BuildModel() { Java(); return Model; }
            public bool HasContext() { Java(); return Context; }
            public bool HasPackageManager() { Java(); return PackageManager; }

            public SigningAnswer HasSigningCertificate(byte[] sha256)
            {
                Java();
                if (SigningThrows)
                    throw new InvalidOperationException("java.lang.IllegalStateException");
                AskedDigests.Add((byte[])sha256.Clone());
                return AskedDigests.Count <= Signed.Count ? Signed[AskedDigests.Count - 1] : SigningAnswer.No;
            }

            public bool HasPermission(string name) { Java(); PermissionChecks.Add(name); return Granted.Contains(name); }

            public void RequestPermission(string name, Action<PermissionAnswer> answer)
            {
                Java();
                Requests.Add(name);
                pending.Add(answer);
            }

            public bool HasVibrator() { Java(); return Vibrator; }

            public void VibrateOneShot(long ms, int amplitude)
            {
                Java();
                if (BuzzThrowsSecurity)
                    throw new System.Security.SecurityException("VIBRATE");
                Buzzes.Add("one shot " + ms + " ms, amplitude " + amplitude);
            }

            public void VibrateLegacy(long ms)
            {
                Java();
                if (BuzzThrowsSecurity)
                    throw new System.Security.SecurityException("VIBRATE");
                Buzzes.Add("legacy " + ms + " ms");
            }

            public double? DisplayRefreshRate() { Java(); return DisplayHz; }

            public double? DisplayTopRate()
            {
                Java();
                if (TopThrows)
                    throw new InvalidOperationException("java.lang.NoSuchMethodError");
                return TopHz;
            }

            public string MachineId() => MachineIdText;
            public string DeviceUniqueIdentifier => UniqueIdentifier;
            public string DeviceModel => DeviceModelText;

            public string Clipboard
            {
                get
                {
                    if (Throws)
                        throw new InvalidOperationException("no clipboard");
                    return ClipboardText;
                }
                set => ClipboardText = value;
            }

            public int WindowHeight() { Java(); return WindowPx; }

            public int KeyboardInset()
            {
                Java();
                Assert.That(Sdk, Is.GreaterThanOrEqualTo(30), "WindowInsets.Type is Android 11's");
                return InsetPx;
            }

            public int VisibleFrameBottom()
            {
                Java();
                Assert.That(Sdk, Is.LessThan(30), "Android 11 has the keyboard's own word");
                return VisiblePx;
            }

            public bool? KeyboardWanted() { Java(); return Wanted; }
            public Rect SafeArea => Safe;
            public int ScreenWidth => Width;
            public int ScreenHeight => Height;
            public double UnityRefreshRate => UnityHz;

            public void OpenUrl(string url)
            {
                if (Throws)
                    throw new InvalidOperationException("no browser for " + url);
                Opened.Add(url);
            }

            public readonly List<string> Shared = new List<string>();

            public void ShareText(string text, string title)
            {
                Java();
                Shared.Add(title + ": " + text);
            }
        }
    }
}
