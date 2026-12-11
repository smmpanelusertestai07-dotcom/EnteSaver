using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The scene changes of autoload/game.gd (pin 19eeff1): goto_login, goto_lobby, goto_arena and goto_hud_editor
    /// as ISceneFlow (PLAN 2.3), registered by RegisterUi. Each one sets the time scale back to 1 (Engine.time_scale;
    /// Godot also unpauses its tree, which nothing in the port pauses yet) and loads its scene in place of the
    /// current one (change_scene_to_file: SceneManager.LoadSceneAsync, single); which scene is GameScenes': the login
    /// or the lobby by profile.guest_ok, the 1 vs 1 or a team arena by Game.team_match, both read from the data
    /// lane's GameState when the app has one.
    /// </summary>
    public sealed class SceneFlow : ISceneFlow
    {
        /// <summary>
        /// Off by default. On (a build the integrator wants to open on TRAINING GROUND: today's phone build), LOADING
        /// goes on to the Arena instead of the login or the lobby, with a log line saying so. A build whose login
        /// or lobby screen is not in yet goes there anyway (GameScenes.WayOnFromLoading: never an empty scene).
        /// </summary>
        public static bool TrainingOnly;

        /// <summary>The scene on the screen (one of SceneNames).</summary>
        public string Current => SceneManager.GetActiveScene().name;

        /// <summary>goto_login: the login until the guest has passed it, the lobby after that (GameScenes).</summary>
        public void GotoLogin()
        {
            bool guestOk = GameScenes.GuestOk(Game());
            string note = GameScenes.WayOnNote(guestOk, TrainingOnly, HasEntry);
            if (note != null)
                Debug.Log(note);
            Load(GameScenes.WayOnFromLoading(guestOk, TrainingOnly, HasEntry));
        }

        public void GotoLobby() => Load(SceneNames.Lobby);

        /// <summary>goto_arena: the 1 vs 1 arena or a team arena by Game.team_match (GameScenes); while the team arenas
        /// have no entry, the 1 vs 1 Arena with a log line saying so (GameScenes.ArenaWayOn).</summary>
        public void GotoArena()
        {
            var teamMatch = GameScenes.TeamMatch(Game());
            string note = GameScenes.ArenaNote(teamMatch, HasEntry);
            if (note != null)
                Debug.Log(note);
            Load(GameScenes.ArenaWayOn(teamMatch, HasEntry));
        }

        public void GotoHudEditor() => Load(SceneNames.HudEditor);

        static GameState Game() => Services.TryGet<GameState>(out var game) ? game : null;

        /// <summary>Whether a scene's content is in this build: its entry is registered (SceneEntry).</summary>
        static bool HasEntry(string scene) => SceneEntry.EntryFor(scene) != null;

        static void Load(string scene)
        {
            Time.timeScale = 1f;
            SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
        }
    }
}
