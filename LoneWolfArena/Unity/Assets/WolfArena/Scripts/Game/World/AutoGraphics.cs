// World lane (lanes/world.txt STEP 3): autoload/game.gd's AUTO graphics block at the pin 19eeff1 (auto_graphics_pending,
// _auto_passes, start_auto_graphics, stop_auto_graphics, auto_graphics_first_pass, finish_auto_graphics), the engine
// half of game.gd's settings that GameState (the data lane's, engine-free) leaves to it: GameState's
// StartAutoGraphicsHook runs StartAutoGraphics where game.gd calls start_auto_graphics() (_ready's first run,
// reset_settings), and the SETTINGS panel's graphics row (the ui lane's settings_panel.gd port) calls
// StartAutoGraphics / StopAutoGraphics through the service. PerfGovernor measures and answers (FinishAutoGraphics).
// Test: Tests/Game/World/AutoGraphicsTests.cs (run_tests.gd _test_auto_graphics).
//
// speed (Unity's own: Tools/ported_from/world.txt): a level whose pictures stay too slow in a match goes down between two
// rounds (LowerForSlow), and one picked by hand is tried again at the next start (AtTheStart).
using System;
using WolfArena.Core;
using WolfArena.Core.Rules;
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
        bool failed;                     // the level picked by hand was too slow in this run of the app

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

        /// What the last fight at each graphics level left for the next one, while the app runs (PerfGovernor.BetweenFights).
        internal readonly PerfGovernor.Fight[] LastFights = new PerfGovernor.Fight[GameState.GRAPHICS_NAMES.Count];

        /// int(settings.graphics): the level now.
        public int Graphics => (int)GV.Int(game.Settings.Get("graphics", GameState.DEFAULT_SETTINGS["graphics"]));

        public void StartAutoGraphics()
        {
            GDict settings = game.Settings;
            settings["graphics_auto"] = true;
            settings["graphics_auto_done"] = false;
            ForgetThePick();
            autoPasses = 0;
            AutoGraphicsPending = Autotest == "";
            if (AutoGraphicsPending)
                settings["graphics"] = (long)deviceLevel();
        }

        /// A level picked by hand: AUTO is off and stops measuring.
        public void StopAutoGraphics()
        {
            game.Settings["graphics_auto"] = false;
            ForgetThePick();
            AutoGraphicsPending = false;
        }

        // another pick: what was too slow before says nothing about it
        void ForgetThePick()
        {
            game.GraphicsPick = -1;
            game.GraphicsPickFailed = 0;
            failed = false;
        }

        /// The level a match that is too slow for the one in use goes down to on this phone (SlowPictures.Under), from the one that
        /// is drawn: under an EXTREME that is drawn as HIGH, HIGH would be the same picture.
        public int LevelUnder() =>
            SlowPictures.Under(ThisPhone.Draws(Graphics), ThisPhone.Most(), GraphicsLevels.ShortSide(), ThisPhone.HoldsTheBigShadow());

        /// The pictures of a match stayed too slow at the level in use (SlowPictures, PerfGovernor): down to LevelUnder, applied
        /// and saved as SETTINGS does it. AUTO's own pick stays down there. A level picked by hand is kept beside it
        /// (GameState.GraphicsPick) for the next start.
        public void LowerForSlow()
        {
            int level = Graphics;
            if (level <= 0)
                return;
            GDict settings = game.Settings;
            if (!GV.Truthy(settings.Get("graphics_auto")))
            {
                game.GraphicsPick = Math.Max(game.GraphicsPick, level);
                if (!failed)
                    game.GraphicsPickFailed += 1;        // (once a run, however many levels it goes down)
                failed = true;
            }
            settings["graphics"] = (long)LevelUnder();
            saveSettings();
        }

        /// The app starts with the settings of the last run: a level picked by hand that was too slow then is tried again,
        /// unless it was so in SlowPictures.TRIES runs. AUTO's pick of an older version is held to what the phone can hold.
        public void AtTheStart()
        {
            GDict settings = game.Settings;
            if (GV.Truthy(settings.Get("graphics_auto")))
                settings["graphics"] = (long)Math.Min(Graphics, ThisPhone.Most());
            else if (game.GraphicsPick > Graphics && game.GraphicsPickFailed < SlowPictures.TRIES)
                settings["graphics"] = game.GraphicsPick;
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
            else
                auto.AtTheStart();
            return auto;
        }
    }
}
