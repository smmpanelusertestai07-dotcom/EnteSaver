// World lane (lanes/world.txt STEP 3): AUTO graphics, tests/run_tests.gd _test_auto_graphics at the pin 19eeff1, every
// check of it with Godot's words: PerfGovernor's first guess from the device (device_level, gpu_tier), its measured
// step (refine_level) and game.gd's flow (start_auto_graphics, auto_graphics_first_pass, finish_auto_graphics,
// stop_auto_graphics; automated, as Godot's: nothing measured, no device guess). Its last check (the settings file
// keeps graphics_auto_done) is game.gd _apply_saved_settings, the data lane's GameState (Tests/Save). Then what the
// port adds: the guess from this device, the answer saved as Godot's save_settings(), and AppRoot's world step
// (AutoGraphics.Register: the service, GameState's hook and the first run's guess).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using static WolfArena.Game.Tests.World.GodotChecks;

namespace WolfArena.Game.Tests.World
{
    public class AutoGraphicsTests
    {
        [SetUp]
        public void SetUp() => Services.Reset();

        [TearDown]
        public void TearDown() => Services.Reset();

        /// run_tests.gd _test_auto_graphics.
        [Test]
        public void TestAutoGraphics()
        {
            const long gib = 1024L * 1024L * 1024L;
            var phone = new Vector2Int(2400, 1080);
            var small = new Vector2Int(1600, 720);
            GodotChecks.All(() =>
            {
                Check(PerfGovernor.DeviceLevel("llvmpipe (LLVM 20.1.2, 256 bits)", 16, 32 * gib, new Vector2Int(1920, 1080), false) == 0
                    && PerfGovernor.DeviceLevel("Google SwiftShader", 8, 8 * gib, phone, true) == 0, "a software renderer gets LOW");
                Check(PerfGovernor.DeviceLevel("NVIDIA GeForce RTX 3060", 12, 32 * gib, new Vector2Int(2560, 1440), false) == 2
                    && PerfGovernor.DeviceLevel("Intel(R) HD Graphics", 2, 4 * gib, new Vector2Int(1366, 768), false) == 1,
                    "a desktop gets HIGH (MEDIUM on 2 cores)");
                Check(PerfGovernor.DeviceLevel("Adreno (TM) 740", 8, 8 * gib, new Vector2Int(3088, 1440), true) == 2,
                    "a flagship phone gets HIGH, even on a big screen");
                Check(PerfGovernor.DeviceLevel("Adreno (TM) 619", 8, 6 * gib, phone, true) == 1
                    && PerfGovernor.DeviceLevel("Mali-G57 MC2", 8, 4 * gib, small, true) == 1, "a mid-range phone gets MEDIUM");
                Check(PerfGovernor.DeviceLevel("Adreno (TM) 610", 8, 4 * gib, small, true) == 0
                    && PerfGovernor.DeviceLevel("Mali-G52 MC2", 8, 4 * gib, small, true) == 0
                    && PerfGovernor.DeviceLevel("PowerVR Rogue GE8320", 8, 3 * gib, small, true) == 0, "an entry-level GPU gets LOW");
                Check(PerfGovernor.DeviceLevel("Mali-G57 MC2", 4, 4 * gib, phone, true) == 0
                    && PerfGovernor.DeviceLevel("Mali-G57 MC2", 8, 2 * gib, phone, true) == 0
                    && PerfGovernor.DeviceLevel("Mali-G57 MC2", 8, 6 * gib, new Vector2Int(3200, 1440), true) == 0,
                    "4 cores, under 3 GiB of memory or a huge screen take a level off");
                Check(PerfGovernor.DeviceLevel("Mali-G710 MC10", 8, 8 * gib, phone, true) == 2
                    && PerfGovernor.DeviceLevel("Mali-G710 MC10", 4, 8 * gib, phone, true) == 1, "a flagship GPU with 4 cores gets MEDIUM");
                Check(PerfGovernor.DeviceLevel("Maleoon 910", 0, 0, phone, true) == 1, "an unknown phone starts at MEDIUM");
                var tiers = new (string gpu, int tier)[]
                {
                    ("Adreno (TM) 506", -1), ("Adreno (TM) 540", 0), ("Adreno (TM) 612", -1), ("Adreno (TM) 618", 0),
                    ("Adreno (TM) 650", 1), ("Adreno (TM) 702", -1), ("Adreno (TM) 710", 0), ("Adreno (TM) 750", 1),
                    ("Adreno (TM) 830", 1), ("Mali-T830 MP2", -1), ("Mali-G31 MP2", -1), ("Mali-G68 MC4", 0), ("Mali-G76 MP12", 1),
                    ("Mali-G615 MC6", 0), ("Mali-G720 MC7", 1), ("Immortalis-G925", 1), ("Samsung Xclipse 940", 1),
                    ("PowerVR B-Series BXM-8-256", -1), ("", 0),
                };
                var wrong = new List<string>();
                foreach ((string gpu, int tier) in tiers)
                    if (PerfGovernor.GpuTier(gpu) != tier)
                        wrong.Add(gpu);
                Check(wrong.Count == 0, "GPU classes from the driver's name (wrong: [" + string.Join(", ", wrong) + "])");
                // The measured step at 60 FPS (16.7 ms a frame).
                double t = 1000.0 / 60.0;
                Check(PerfGovernor.RefineLevel(1, Frames(60, t), 5.0, t) == 2,
                    "frames on target with the CPU and GPU idle most of the time: a level up");
                Check(PerfGovernor.RefineLevel(2, Frames(60, t), 5.0, t) == 2, "AUTO never goes past HIGH");
                Check(PerfGovernor.RefineLevel(1, Frames(60, t), 5.0, t, false) == 1, "a second measurement never goes up");
                Check(PerfGovernor.RefineLevel(1, Frames(60, t), 0.0, t) == 1 && PerfGovernor.RefineLevel(1, Frames(60, t), 12.0, t) == 1,
                    "no level up without clear room (or when the driver does not tell)");
                Check(PerfGovernor.RefineLevel(2, Frames(60, t * 1.25), 15.0, t) == 1, "frames a quarter too long: a level down");
                Check(PerfGovernor.RefineLevel(2, Frames(60, t * 1.8), 25.0, t) == 0, "far too slow: two levels down");
                Check(PerfGovernor.RefineLevel(1, Join(Frames(52, t), Frames(8, t * 2.5)), 5.0, t) == 0,
                    "one frame in ten over twice the target: a level down");
                Check(PerfGovernor.RefineLevel(0, Frames(60, t * 3.0), 40.0, t) == 0, "LOW is the floor");
                Check(PerfGovernor.RefineLevel(2, Frames(3, t * 3.0), 40.0, t) == 2, "too few frames tell nothing");
                Check(PerfGovernor.RefineLevel(1, Frames(60, 1000.0 / 30.0), 9.0, 1000.0 / 30.0) == 2, "at 30 FPS the budget is 33 ms a frame");
                // The flow (automated: nothing is saved and no device guess is made).
                GameState game = NewGame();
                var auto = new AutoGraphics(game, () => { }) { Autotest = "unit" };
                auto.StartAutoGraphics();
                Check(!auto.AutoGraphicsPending && Graphics(game) == 1 && GV.Truthy(game.Settings["graphics_auto"]),
                    "automated runs keep their level (no measuring)");
                game.Settings["graphics"] = 2L;
                auto.AutoGraphicsPending = true;        // as on a phone whose first guess was HIGH
                Check(auto.AutoGraphicsFirstPass(), "the first measurement may go up");
                auto.FinishAutoGraphics(1);
                Check(Graphics(game) == 1 && auto.AutoGraphicsPending && !Done(game) && !auto.AutoGraphicsFirstPass(),
                    "a lowered level is measured once more");
                auto.FinishAutoGraphics(0);
                Check(Graphics(game) == 0 && !auto.AutoGraphicsPending && Done(game), "the second answer is kept");
                auto.FinishAutoGraphics(2);
                Check(Graphics(game) == 0, "nothing changes once AUTO is done");
                auto.StartAutoGraphics();
                auto.AutoGraphicsPending = true;
                game.Settings["graphics"] = 1L;
                auto.FinishAutoGraphics(2);
                Check(Graphics(game) == 2 && !auto.AutoGraphicsPending && Done(game), "a raised level is kept at once");
                auto.StartAutoGraphics();
                auto.AutoGraphicsPending = true;
                auto.StopAutoGraphics();
                game.Settings["graphics"] = 3L;
                auto.FinishAutoGraphics(0);
                Check(Graphics(game) == 3 && !GV.Truthy(game.Settings["graphics_auto"]), "a level picked by hand stops AUTO's measuring");
            });
        }

        /// start_auto_graphics on a phone (not automated): the first guess is device_level's for this device, saved only
        /// when a measurement answers; each answer finish_auto_graphics takes is saved (save_settings), one it ignores is not.
        [Test]
        public void TheFirstGuessIsTheDevicesAndEachAnswerIsSaved()
        {
            GameState game = NewGame();
            game.Settings["graphics_auto_done"] = true;
            int saves = 0;
            var auto = new AutoGraphics(game, () => saves++, () => 0);
            auto.StartAutoGraphics();
            Assert.That(auto.AutoGraphicsPending, Is.True, "a phone is measured");
            Assert.That(Graphics(game), Is.EqualTo(0), "the guess (device_level) is the level until the measurement");
            Assert.That(GV.Truthy(game.Settings["graphics_auto"]) && !Done(game), Is.True, "AUTO on, not done");
            Assert.That(auto.AutoGraphicsFirstPass(), Is.True);
            Assert.That(saves, Is.EqualTo(0), "start_auto_graphics saves nothing");
            auto.FinishAutoGraphics(1);
            Assert.That(Graphics(game) == 1 && !auto.AutoGraphicsPending && Done(game), Is.True, "a raised level is kept at once");
            Assert.That(saves, Is.EqualTo(1), "the answer is saved");
            auto.FinishAutoGraphics(0);
            Assert.That(saves, Is.EqualTo(1), "an answer after AUTO is done changes and saves nothing");
            Assert.That(Graphics(game), Is.EqualTo(1));
            auto.StartAutoGraphics();
            auto.FinishAutoGraphics(7);
            Assert.That(Graphics(game), Is.EqualTo(PerfGovernor.AUTO_MAX), "clampi(picked, 0, PerfGovernor.AUTO_MAX)");
            Assert.That(PerfGovernor.AUTO_MAX, Is.EqualTo(WolfArena.Core.Rules.SaveTables.AUTO_MAX), "one AUTO_MAX (SaveTables')");

            var here = new AutoGraphics(game, () => { });
            here.StartAutoGraphics();
            Assert.That(Graphics(game), Is.EqualTo(PerfGovernor.ThisDeviceLevel()), "the guess from this device's own facts");
            Assert.That(PerfGovernor.ThisDeviceLevel(), Is.InRange(0, PerfGovernor.AUTO_MAX));
        }

        /// AppRoot's world step: AutoGraphics is the service, GameState's StartAutoGraphics (LoadAll, ResetSettings) runs
        /// it, and the first run's guess that LoadAll asked for before this step is made here (game.gd _ready).
        [Test]
        public void RegisterIsTheServiceAndGameStatesHookAndMakesTheFirstRunsGuess()
        {
            Assert.That(AutoGraphics.Register(), Is.Null, "no GameState registered: nothing to do");
            Assert.That(Services.TryGet<AutoGraphics>(out _), Is.False);

            GameState game = NewGame();
            Services.Register(game);
            AutoGraphics auto = AutoGraphics.Register();
            Assert.That(auto, Is.Not.Null);
            Assert.That(Services.Get<AutoGraphics>(), Is.SameAs(auto));
            Assert.That(auto.AutoGraphicsPending, Is.True, "a new install (AUTO on, not done): measured");
            Assert.That(Graphics(game), Is.EqualTo(PerfGovernor.ThisDeviceLevel()), "the first guess");
            auto.StopAutoGraphics();
            Assert.That(auto.AutoGraphicsPending, Is.False);
            game.StartAutoGraphics();
            Assert.That(auto.AutoGraphicsPending && GV.Truthy(game.Settings["graphics_auto"]), Is.True, "GameState's hook is AutoGraphics");

            Services.Reset();
            GameState measured = NewGame();
            measured.Settings["graphics_auto_done"] = true;
            measured.Settings["graphics"] = 3L;
            Services.Register(measured);
            Assert.That(AutoGraphics.Register().AutoGraphicsPending, Is.False, "measured before: no new guess");
            Assert.That(Graphics(measured), Is.EqualTo(3));
        }

        // ---------------------------------------------------------------- what a phone can hold (Unity's own)

        /// AUTO's guess and its measurement stay within what the phone can hold (Core.Rules PhoneHolds): a phone sold with 4 GB
        /// gets MEDIUM at most, one with 3 GB or with a weak chip LOW, however well three seconds in the lobby ran.
        [Test]
        public void AutoPicksNothingThePhoneCannotHold()
        {
            const long mib = 1024L * 1024L;
            var phone = new Vector2Int(2400, 1080);
            double t = 1000.0 / 60.0;
            GodotChecks.All(() =>
            {
                Check(PerfGovernor.DeviceLevel("Adreno (TM) 740", 8, 3700 * mib, phone, true) == 1, "a strong chip with 4 GB: MEDIUM");
                Check(PerfGovernor.DeviceLevel("Adreno (TM) 740", 8, 2800 * mib, phone, true) == 0, "with 3 GB: LOW");
                Check(PerfGovernor.DeviceLevel("Mali-G57 MC2", 8, 3700 * mib, phone, true) == 1, "a middle chip with 4 GB: MEDIUM");
                Check(PerfGovernor.DeviceLevel("Mali-G57 MC2", 8, 2800 * mib, phone, true) == 0, "with 3 GB: LOW");
                Check(PerfGovernor.DeviceLevel("Adreno (TM) 740", 8, 5600 * mib, phone, true) == 2, "a strong chip with 6 GB: HIGH");
                Check(PerfGovernor.RefineLevel(1, Frames(60, t), 5.0, t, true, false, 1) == 1, "MEDIUM runs well: no level up with 4 GB");
                Check(PerfGovernor.RefineLevel(0, Frames(60, t), 5.0, t, true, false, 0) == 0, "LOW runs well: no level up with 3 GB");
                Check(PerfGovernor.RefineLevel(0, Frames(60, t), 5.0, t, true, false, 1) == 1, "but up to what it holds");
                Check(PerfGovernor.RefineLevel(1, Frames(60, t * 1.25), 15.0, t, true, false, 1) == 0, "and down as ever");
                Check(PerfGovernor.RefineLevel(1, Frames(60, t), 5.0, t, true, false, 3) == 2, "never past HIGH");
            });
        }

        static AutoGraphics Start(GameState game)
        {
            Services.Reset();
            Services.Register(game);
            return AutoGraphics.Register();
        }

        /// A level picked by hand that a match was too slow for: one step down, saved; the pick is tried again at the next start of
        /// the app, and not a third time. A new pick starts afresh.
        [Test]
        public void ALevelPickedByHandThatIsTooSlowIsTriedOnceMore()
        {
            GameState game = NewGame();
            AutoGraphics auto = Start(game);
            auto.StopAutoGraphics();
            game.Settings["graphics"] = 3L;                        // EXTREME, by hand
            int changes = 0;
            game.SettingsChanged += () => changes++;
            auto.LowerForSlow();
            Assert.That((Graphics(game), game.GraphicsPick, game.GraphicsPickFailed), Is.EqualTo((2L, 3L, 1L)), "HIGH for now");
            Assert.That(changes, Is.EqualTo(1), "saved, and the match follows at once");
            Assert.That(GV.Truthy(game.Settings["graphics_auto"]), Is.False, "AUTO stays off");
            auto.LowerForSlow();                                   // the next match of the same run
            Assert.That((Graphics(game), game.GraphicsPick, game.GraphicsPickFailed), Is.EqualTo((1L, 3L, 1L)), "one failure a run");

            auto = Start(game);
            Assert.That(Graphics(game), Is.EqualTo(3), "the next start: the player's own again");
            auto.LowerForSlow();
            Assert.That((Graphics(game), game.GraphicsPick, game.GraphicsPickFailed), Is.EqualTo((2L, 3L, 2L)), "too slow again");
            auto = Start(game);
            Assert.That(Graphics(game), Is.EqualTo(2), "twice is enough: it stays down");

            auto.StopAutoGraphics();
            game.Settings["graphics"] = 3L;                        // the player picks it once more
            Assert.That((game.GraphicsPick, game.GraphicsPickFailed), Is.EqualTo((-1L, 0L)), "a new pick starts afresh");
            auto.LowerForSlow();
            Start(game).StartAutoGraphics();
            Assert.That((game.GraphicsPick, game.GraphicsPickFailed), Is.EqualTo((-1L, 0L)), "AUTO too");
            game.Settings["graphics"] = 0L;
            auto.LowerForSlow();
            Assert.That((Graphics(game), game.GraphicsPick), Is.EqualTo((0L, -1L)), "nothing under LOW");
        }

        /// AUTO's own pick that was too slow in a match stays down: it was a guess, no wish. And an older version's pick that is
        /// more than the phone can hold comes down as the app starts.
        [Test]
        public void AutosPickStaysWhereAMatchTookIt()
        {
            GameState game = NewGame();
            game.Settings["graphics_auto_done"] = true;
            game.Settings["graphics"] = 2L;
            Start(game).LowerForSlow();
            Assert.That((Graphics(game), game.GraphicsPick, Done(game)), Is.EqualTo((1L, -1L, true)));
            Assert.That(Start(game).AutoGraphicsPending, Is.False);
            Assert.That(Graphics(game), Is.EqualTo(1), "the next start too");
            game.Settings["graphics"] = 2L;
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => 3700;
            ThisPhone.Gpu = () => "Mali-G57 MC2";
            try
            {
                Start(game);
                Assert.That(Graphics(game), Is.EqualTo(1), "a phone with 4 GB holds MEDIUM");
                game.Settings["graphics_auto"] = false;
                game.Settings["graphics"] = 3L;
                AutoGraphics auto = Start(game);
                Assert.That(Graphics(game), Is.EqualTo(3), "a level picked by hand is the player's");
                auto.LowerForSlow();
                Assert.That((Graphics(game), game.GraphicsPick, game.GraphicsPickFailed), Is.EqualTo((1L, 3L, 1L)), "too slow: at once what it can hold");
                ThisPhone.MemoryMb = () => 7400;
                game.Settings["graphics"] = 3L;
                Assert.That((ThisPhone.Most(), auto.LevelUnder()), Is.EqualTo((2, 1)), "HIGH would be the same picture: EXTREME is drawn as HIGH here");
                game.Settings["graphics"] = 2L;
                Assert.That(auto.LevelUnder(), Is.EqualTo(1));
            }
            finally
            {
                ThisPhone.AskTheDevice();
            }
        }

        /// Unity's own: one name of a graphics chip stands for one core in some cheap phones and for two to five in others. The
        /// processor's name tells them apart; without it the graphics chip's name counts, as in Godot.
        [TestCase("Mali-G57", "Unisoc T612", -1)]
        [TestCase("Mali-G57", "Spreadtrum T606", -1)]
        [TestCase("Mali-G57", "UNISOC T7250", -1)]
        [TestCase("Mali-G57", "ums9230_hulk ums9230_hulk", -1)]        // (before Android 12: the board's name)
        [TestCase("Mali-G57", "Unisoc T740", 0)]                       // (their chips for 5G have more cores)
        [TestCase("Mali-G57", "Unisoc T760", 0)]
        [TestCase("Mali-G57", "Unisoc T820", 0)]
        [TestCase("Mali-G57", "Unisoc T8100", 0)]
        [TestCase("Mali-G57", "Unisoc T9100", 0)]
        [TestCase("Mali-G57", "ums9620_1h10 ums9620_1h10", 0)]
        [TestCase("Mali-G57", "Mediatek MT6789", 0)]
        [TestCase("Mali-G57 MC2", "mt6789 k6789v1_64", 0)]
        [TestCase("Mali-G57", "", 0)]
        [TestCase("Mali-G57", null, 0)]
        [TestCase("Mali-G52 MC2", "Unisoc T618", -1)]
        [TestCase("Adreno (TM) 619", "QTI SM6375", 0)]
        public void AGraphicsChipIsAsStrongAsItsProcessorHasCoresOfIt(string gpu, string chip, int tier) =>
            Assert.That(PerfGovernor.GpuTier(gpu, chip), Is.EqualTo(tier));

        /// AUTO's guess and what the phone can hold go by it.
        [Test]
        public void APhoneWithOneCoreOfAMiddleChipStartsOnLow()
        {
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => 5600;
            ThisPhone.Gpu = () => "Mali-G57";
            ThisPhone.Cores = () => 8;
            ThisPhone.Chip = () => "Mediatek MT6789";
            try
            {
                Assert.That((ThisPhone.Most(), PerfGovernor.ThisDeviceLevel()), Is.EqualTo((2, 1)), "two cores");
                ThisPhone.Chip = () => "Unisoc T612";
                Assert.That((ThisPhone.Most(), PerfGovernor.ThisDeviceLevel()), Is.EqualTo((0, 0)), "one core");
                GameState game = NewGame();
                new AutoGraphics(game, () => { }).StartAutoGraphics();
                Assert.That(Graphics(game), Is.Zero);
            }
            finally
            {
                ThisPhone.AskTheDevice();
            }
            Assert.That(ThisPhone.Chip(), Is.EqualTo(""), "a computer tells none");
        }

        // ---------------------------------------------------------------- helpers

        /// run_tests.gd _frames: n frame times of ms each (a PackedFloat32Array).
        internal static List<float> Frames(int n, double ms)
        {
            var a = new List<float>(n);
            for (int i = 0; i < n; i++)
                a.Add((float)ms);
            return a;
        }

        static List<float> Join(List<float> a, List<float> b)
        {
            var c = new List<float>(a);
            c.AddRange(b);
            return c;
        }

        /// A GameState with a new install's settings (Game.DEFAULT_SETTINGS.duplicate(true)) and no files.
        internal static GameState NewGame()
        {
            var game = new GameState(new NoFiles(), null, null, null);
            foreach (KeyValuePair<string, object> e in GameState.DEFAULT_SETTINGS)
                game.Settings[e.Key] = e.Value;
            return game;
        }

        static long Graphics(GameState game) => GV.Int(game.Settings["graphics"]);

        static bool Done(GameState game) => GV.Truthy(game.Settings["graphics_auto_done"]);

        /// user:// with nothing in it (these tests never read or write a file).
        sealed class NoFiles : IFileStore
        {
            public string Root => "";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => false;
            public string ReadText(string userPath) => null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text) => false;
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => Array.Empty<string>();
        }
    }
}
