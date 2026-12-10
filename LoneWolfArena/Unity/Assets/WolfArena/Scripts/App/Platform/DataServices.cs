// The data lane's RegisterData (App/RegisterData.cs), the step after RegisterPlatform: the Guard and Game autoloads
// (autoload/guard.gd, autoload/game.gd at the pin 19eeff1). Save/DataStart.cs makes, registers and loads them; this adds
// their engine half: guard.gd _process in App's Pump (PROCESS_MODE_ALWAYS: every frame, paused or not), its
// _notification and _check_signature.call_deferred() (DataAppEvents), and game.gd apply_settings' Engine.max_fps and
// buses (ApplySettings). Tests: Tests/App/AppRootDataStepsTests.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.App
{
    public static class DataServices
    {
        /// AppRoot's RegisterData: the Guard (BuildKeys' secret and signers) and the GameState as services, the settings
        /// and profile loaded (DataStart.Start), the Guard's speed check in the Pump and its ties to the app's life. With
        /// any of the platform's services missing (RegisterPlatform could not open the files folder) nothing is started
        /// and the log says what is missing (an error: the player's files are not read in this run). Returns the
        /// GameState (null then).
        public static GameState Register()
        {
            string missing = DataStart.Missing();
            if (missing.Length > 0)
            {
                Debug.LogError(DataStart.MissingLine(missing));
                return null;
            }
            GameState game = DataStart.Start(BuildKeys.SAVE_SECRET, BuildKeys.SIGNERS, ApplySettings, out Guard guard);
            Pump.Add(guard.Process);
            DataAppEvents.Attach(guard, Services.Get<IPlatform>());
            return game;
        }

        /// game.gd apply_settings(), the GameState's ApplySettingsHook (it runs where game.gd calls apply_settings: at the
        /// end of the load, after save_settings and reset_settings): Engine.max_fps = int(settings.fps) is
        /// Application.targetFrameRate (Bootstrap applies the default, 60, before AppRoot.Start; this one stays), and the
        /// buses are the app's Audio's (Audio.ApplySettings) once RegisterAudio has made it; it takes them then.
        public static void ApplySettings(GameState game)
        {
            Application.targetFrameRate = (int)GV.Int(game.Settings.Get("fps", (long)Bootstrap.TargetFps));
            if (Services.TryGet(out Audio audio))
                audio.ApplySettings(game.Settings);
        }
    }
}
