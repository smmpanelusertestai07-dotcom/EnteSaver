using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;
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
    public sealed class SceneFlow : ISceneFlow, ISceneComing
    {
        /// <summary>
        /// Off by default. On (a build the integrator wants to open on TRAINING GROUND: today's phone build), LOADING
        /// goes on to the Arena instead of the login or the lobby, with a log line saying so. A build whose login
        /// or lobby screen is not in yet goes there anyway (GameScenes.WayOnFromLoading: never an empty scene).
        /// </summary>
        public static bool TrainingOnly;

        /// <summary>The popup of a start that could not copy the old game's files (StorageGate.Copy; Unity only:
        /// Tools/ported_from/gap_keep.txt): what is so, what is not lost, what to do.</summary>
        public const string NOT_COPIED_TITLE = "NOTHING IS SAVED NOW";
        public const string NOT_COPIED_TEXT = "Your saved game could not be copied, so nothing you do now is saved. "
            + "Nothing is lost: all you had is as it was. Free some space on this phone, then close the game and start it again.";

        bool notCopiedSaid;
        AsyncOperation loading;             // the last load asked for, and its scene
        string loadingScene;

        /// <summary>Whether a scene is on its way: it was asked for and is not on the screen yet.</summary>
        public bool OnItsWay => loading != null && !loading.isDone;

        /// <summary>How far the scene that was asked for last is loaded (0..1): the boot screen's percent goes on with it. (Unity
        /// says 0.9 when all is there but the change itself.)</summary>
        public double Coming => OnItsWay ? Mathf.Clamp01(loading.progress / 0.9f) : 1.0;

        /// <summary>The scene on the screen (one of SceneNames).</summary>
        public string Current => SceneManager.GetActiveScene().name;

        /// <summary>The app's scene flow; the screens learn from it which scenes are in this build (GameScenes.SceneIn:
        /// the lobby's START plays no team match whose arena is not in), and the server's client, before any page is on
        /// the screen, what this phone could not keep (ServerApi.FollowStorage: BUY and the paid rooms shut).</summary>
        public SceneFlow()
        {
            GameScenes.SceneIn = HasEntry;
            if (Services.TryGet<ServerApi>(out var api))
                api.FollowStorage();
        }

        /// <summary>The page GotoLogin goes to now: the login until the guest has passed it, the lobby after that (GameScenes).</summary>
        public static string AfterTheBoot => GameScenes.WayOnFromLoading(GameScenes.GuestOk(Game()), TrainingOnly, HasEntry);

        /// <summary>goto_login: to AfterTheBoot.</summary>
        public void GotoLogin()
        {
            bool guestOk = GameScenes.GuestOk(Game());
            string note = GameScenes.WayOnNote(guestOk, TrainingOnly, HasEntry);
            if (note != null)
                Debug.Log(note);
            Load(AfterTheBoot);
        }

        public void GotoLobby() => Load(SceneNames.Lobby);

        /// <summary>goto_arena: the 1 vs 1 arena or a team arena by Game.team_match (GameScenes.ArenaWayOn). Never another
        /// arena in its place: when that arena's scene has no entry, a log error (GameScenes.ArenaNote), no team match
        /// left over, and back to the lobby, which says why (GameScenes.PendingNotice: ArenaMissing).</summary>
        public void GotoArena()
        {
            var game = Game();
            var teamMatch = GameScenes.TeamMatch(game);
            string scene = GameScenes.ArenaWayOn(teamMatch, HasEntry);
            if (scene != null)
            {
                Load(scene);
                return;
            }
            Debug.LogError(GameScenes.ArenaNote(teamMatch, HasEntry));
            GameScenes.PendingNotice = GameScenes.ArenaMissing(teamMatch);
            if (game != null)
                game.TeamMatch = new GDict();
            Load(SceneNames.Lobby);
        }

        public void GotoHudEditor() => Load(SceneNames.HudEditor);

        static GameState Game() => Services.TryGet<GameState>(out var game) ? game : null;

        /// <summary>Whether a scene's content is in this build: its entry is registered (SceneEntry).</summary>
        static bool HasEntry(string scene) => SceneEntry.EntryFor(scene) != null;

        /// <summary>The way to a scene. A scene that is on its way already is not loaded a second time: a second tap on LOBBY
        /// (or on START) built the whole screen, dropped it and built it again. (Godot's change_scene_to_file takes effect
        /// at the frame's end, so its second tap finds no button.)</summary>
        void Load(string scene)
        {
            if (OnItsWay && loadingScene == scene)
                return;
            Time.timeScale = 1f;
            if (scene == SceneNames.Lobby)
                SayNotCopied();
            loadingScene = scene;
            loading = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
        }

        /// <summary>A start that could not copy the old game's files saves nothing (FileStore): the first lobby says it in a
        /// popup, once a run. A notice that waits already (a match that could not start, or ended early) is the player's
        /// first: then the lobby after it says this one. (Load's; the tests call it.)</summary>
        public void SayNotCopied()
        {
            if (notCopiedSaid || StorageGate.Copy.Length == 0 || GameScenes.PendingNotice.HasValue
                || global::WolfArena.Game.Arena.MatchNotice is { Count: > 0 })
                return;
            notCopiedSaid = true;
            GameScenes.PendingNotice = (NOT_COPIED_TITLE, NOT_COPIED_TEXT);
        }
    }
}
