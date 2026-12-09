// World lane (lanes/world.txt STEP 3): autoload/game.gd's AUTO graphics block at the pin 19eeff1 (auto_graphics_pending,
// _auto_passes, start_auto_graphics, stop_auto_graphics, auto_graphics_first_pass, finish_auto_graphics), the engine
// half of game.gd's settings that GameState (the data lane's, engine-free) leaves to it: GameState's
// StartAutoGraphicsHook runs StartAutoGraphics where game.gd calls start_auto_graphics() (_ready's first run,
// reset_settings), and the SETTINGS panel's graphics row (the ui lane's settings_panel.gd port) calls
// StartAutoGraphics / StopAutoGraphics through the service. PerfGovernor measures and answers (FinishAutoGraphics).
// Test: Tests/Game/World/AutoGraphicsTests.cs (run_tests.gd _test_auto_graphics).
using System;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Game.World
{
    /// AUTO graphics (graphics_auto): the game picks LOW..HIGH for this phone. start_auto_graphics()
    /// sets a first guess from the hardware (PerfGovernor.device_level) and asks for a measurement:
    /// while auto_graphics_pending the lobby's or the arena's PerfGovernor measures the frame times for
    /// a few seconds and finish_auto_graphics() takes its level. A lowered level is measured once more
    /// (it may go lower still, never back up); then graphics_auto_done keeps the result until AUTO is
    /// picked again, the frame rate changes or BASIC is reset. Automated runs keep a fixed level.
    public sealed class AutoGraphics
    {
        readonly GameState game;
        readonly Action saveSettings;
        readonly Func<int> deviceLevel;
        int autoPasses;

        /// game: whose settings AUTO picks (graphics, graphics_auto, graphics_auto_done); saveSettings: game.gd
        /// save_settings() (default GameState.SaveSettings: written, applied, SettingsChanged); deviceLevel: the
        /// first guess (default PerfGovernor.ThisDeviceLevel: this device's GPU, cores, memory and screen).
        public AutoGraphics(GameState game, Action saveSettings = null, Func<int> deviceLevel = null)
        {
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            this.saveSettings = saveSettings ?? game.SaveSettings;
            this.deviceLevel = deviceLevel ?? PerfGovernor.ThisDeviceLevel;
        }

        /// game.gd autotest: the automated run's name ("" in the game; an automated run keeps a fixed level and scale).
        public string Autotest { get; set; } = "";

        /// game.gd auto_graphics_pending: a measurement is wanted (the scene's PerfGovernor makes it).
        public bool AutoGraphicsPending { get; set; }

        /// int(settings.graphics): the level now.
        public int Graphics => (int)GV.Int(game.Settings.Get("graphics", GameState.DEFAULT_SETTINGS["graphics"]));

        public void StartAutoGraphics()
        {
            GDict settings = game.Settings;
            settings["graphics_auto"] = true;
            settings["graphics_auto_done"] = false;
            autoPasses = 0;
            AutoGraphicsPending = Autotest == "";
            if (AutoGraphicsPending)
                settings["graphics"] = (long)deviceLevel();
        }

        /// A level picked by hand: AUTO is off and stops measuring.
        public void StopAutoGraphics()
        {
            game.Settings["graphics_auto"] = false;
            AutoGraphicsPending = false;
        }

        /// True for AUTO's first measurement (it may go a level up; the second one only down).
        public bool AutoGraphicsFirstPass() => autoPasses == 0;

        /// A measurement's answer (PerfGovernor): the level is applied and saved; a lowered one is
        /// measured once more.
        public void FinishAutoGraphics(int picked)
        {
            if (!AutoGraphicsPending)
                return;
            GDict settings = game.Settings;
            bool lowered = picked < Graphics;
            autoPasses += 1;
            settings["graphics"] = (long)Math.Max(0, Math.Min(picked, PerfGovernor.AUTO_MAX));
            AutoGraphicsPending = GV.Truthy(settings["graphics_auto"]) && lowered && autoPasses < 2;
            settings["graphics_auto_done"] = !AutoGraphicsPending;
            saveSettings();
        }

        /// AppRoot's world step (App/RegisterWorld.cs): AutoGraphics becomes the service (PerfGovernor.Attach takes it,
        /// the SETTINGS panel calls it) and GameState's StartAutoGraphicsHook. GameState loaded the settings in the data
        /// step before this one, so the first run's guess game.gd _ready makes there (graphics_auto and not
        /// graphics_auto_done) is made here. Null, and nothing done, without a GameState.
        public static AutoGraphics Register()
        {
            if (!Services.TryGet<GameState>(out GameState game))
                return null;
            var auto = new AutoGraphics(game);
            Services.Register(auto);
            game.StartAutoGraphicsHook = auto.StartAutoGraphics;
            if (GV.Truthy(game.Settings.Get("graphics_auto")) && !GV.Truthy(game.Settings.Get("graphics_auto_done")))
                auto.StartAutoGraphics();        // the first run: a guess now, measured in the lobby
            return auto;
        }
    }
}
