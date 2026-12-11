using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// GameScenes against autoload/game.gd (pin 19eeff1): where goto_login goes (the guest login until
    /// profile.guest_ok, then the lobby; the Arena in a TrainingOnly build or while that screen is not in) and
    /// arena_scene (the 1 vs 1 arena, or a team arena on this phone or between two).
    /// </summary>
    public class GameScenesTests
    {
        /// <summary>A user:// with no files (a first run).</summary>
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
            public string[] List(string userDirPath) => new string[0];
        }

        [Test]
        public void GotoLoginOpensTheLoginUntilTheGuestHasPassedIt()
        {
            Assert.That(GameScenes.LoginScene(false), Is.EqualTo(SceneNames.Login), "PLAY AS GUEST, then the first profile setup");
            Assert.That(GameScenes.LoginScene(true), Is.EqualTo(SceneNames.Lobby), "profile.guest_ok: the lobby");
        }

        [Test]
        public void LoadingGoesOnToTheLoginOrTheLobbyOnceTheirScreensAreIn()
        {
            Assert.That(GameScenes.WayOnFromLoading(false, false, _ => true), Is.EqualTo(SceneNames.Login));
            Assert.That(GameScenes.WayOnFromLoading(true, false, _ => true), Is.EqualTo(SceneNames.Lobby));
            Assert.That(GameScenes.WayOnFromLoading(false, false, null), Is.EqualTo(SceneNames.Login), "null: every scene is in");
            Assert.That(GameScenes.WayOnNote(false, false, _ => true), Is.Null, "nothing to say: game.gd's way");
            Assert.That(GameScenes.WayOnNote(true, false, null), Is.Null);
        }

        [Test]
        public void ATrainingOnlyBuildGoesOnToTheArena()
        {
            Assert.That(GameScenes.WayOnFromLoading(false, true, _ => true), Is.EqualTo(SceneNames.Arena));
            Assert.That(GameScenes.WayOnFromLoading(true, true, _ => true), Is.EqualTo(SceneNames.Arena));
            Assert.That(GameScenes.WayOnNote(true, true, _ => true),
                Is.EqualTo("WolfArena: scene flow: LOADING goes on to the Arena (SceneFlow.TrainingOnly)"));
        }

        [Test]
        public void WithoutTheLoginScreenLoadingGoesOnToTheArenaNotAnEmptyScene()
        {
            // The ui lane ports the login (STEP 2) before the lobby (STEP 3): each one with no entry yet is skipped.
            bool OnlyLogin(string scene) => scene == SceneNames.Login;
            Assert.That(GameScenes.WayOnFromLoading(false, false, _ => false), Is.EqualTo(SceneNames.Arena));
            Assert.That(GameScenes.WayOnNote(false, false, _ => false),
                Is.EqualTo("WolfArena: scene flow: LOADING goes on to the Arena (the Login scene has no entry yet)"));
            Assert.That(GameScenes.WayOnFromLoading(true, false, OnlyLogin), Is.EqualTo(SceneNames.Arena), "no lobby yet");
            Assert.That(GameScenes.WayOnNote(true, false, OnlyLogin),
                Is.EqualTo("WolfArena: scene flow: LOADING goes on to the Arena (the Lobby scene has no entry yet)"));
            // the login goes on to the lobby (login.gd _welcome): without the lobby a new player would be stuck on it
            Assert.That(GameScenes.WayOnFromLoading(false, false, OnlyLogin), Is.EqualTo(SceneNames.Arena), "a new player: no lobby after the login yet");
            Assert.That(GameScenes.WayOnNote(false, false, OnlyLogin),
                Is.EqualTo("WolfArena: scene flow: LOADING goes on to the Arena (the Login goes on to the Lobby, whose scene has no entry yet)"));
            bool LoginAndLobby(string scene) => scene == SceneNames.Login || scene == SceneNames.Lobby;
            Assert.That(GameScenes.WayOnFromLoading(false, false, LoginAndLobby), Is.EqualTo(SceneNames.Login), "a new player: the login");
            Assert.That(GameScenes.WayOnNote(false, false, LoginAndLobby), Is.Null);
            bool OnlyLobby(string scene) => scene == SceneNames.Lobby;
            Assert.That(GameScenes.WayOnFromLoading(true, false, OnlyLobby), Is.EqualTo(SceneNames.Lobby), "a returning player: the lobby");
            Assert.That(GameScenes.WayOnFromLoading(false, false, OnlyLobby), Is.EqualTo(SceneNames.Arena), "a new player: no login yet");
        }

        [Test]
        public void TheLoginGoesOnToTheLobby()
        {
            Assert.That(GameScenes.WayOn(SceneNames.Login), Is.EqualTo(SceneNames.Lobby), "login.gd _welcome: Game.goto_lobby()");
            Assert.That(GameScenes.WayOn(SceneNames.Lobby), Is.Null);
            Assert.That(GameScenes.WayOn(SceneNames.Arena), Is.Null);
            Assert.That(GameScenes.WayOn(SceneNames.Loading), Is.Null);
        }

        [Test]
        public void TheArenaSceneIsTheOneVsOneArenaOrATeamArena()
        {
            Assert.That(GameScenes.ArenaScene(null), Is.EqualTo(SceneNames.Arena), "no team match: 1 vs 1");
            Assert.That(GameScenes.ArenaScene(new GDict()), Is.EqualTo(SceneNames.Arena), "team_match {}: 1 vs 1");
            var local = new GDict { ["size"] = 2L, ["online"] = false };
            Assert.That(GameScenes.ArenaScene(local), Is.EqualTo(SceneNames.TeamArena), "a team match on this phone");
            var noFlag = new GDict { ["size"] = 4L };
            Assert.That(GameScenes.ArenaScene(noFlag), Is.EqualTo(SceneNames.TeamArena), "online is false unless set");
            var online = new GDict { ["size"] = 2L, ["online"] = true };
            Assert.That(GameScenes.ArenaScene(online), Is.EqualTo(SceneNames.TeamArenaNet), "between two phones");
        }

        [Test]
        public void ATeamArenaWithNoEntryYetPlaysInTheArena()
        {
            var local = new GDict { ["size"] = 2L, ["online"] = false };
            Assert.That(GameScenes.ArenaWayOn(local, null), Is.EqualTo(SceneNames.TeamArena), "null: every scene is in");
            Assert.That(GameScenes.ArenaWayOn(local, s => s == SceneNames.TeamArena), Is.EqualTo(SceneNames.TeamArena));
            Assert.That(GameScenes.ArenaNote(local, s => s == SceneNames.TeamArena), Is.Null);
            // the lobby's TRAINING GROUND DUO / SQUAD before the team arena is in: the 1 vs 1 Arena, said in the log
            Assert.That(GameScenes.ArenaWayOn(local, s => s == SceneNames.Arena), Is.EqualTo(SceneNames.Arena));
            Assert.That(GameScenes.ArenaNote(local, s => s == SceneNames.Arena),
                Is.EqualTo("WolfArena: scene flow: the match goes on in the Arena (the TeamArena scene has no entry yet)"));
            var online = new GDict { ["size"] = 4L, ["online"] = true };
            Assert.That(GameScenes.ArenaWayOn(online, s => s == SceneNames.Arena), Is.EqualTo(SceneNames.Arena));
            Assert.That(GameScenes.ArenaNote(online, s => s == SceneNames.Arena),
                Is.EqualTo("WolfArena: scene flow: the match goes on in the Arena (the TeamArenaNet scene has no entry yet)"));
            Assert.That(GameScenes.ArenaWayOn(new GDict(), _ => false), Is.EqualTo(SceneNames.Arena), "the 1 vs 1");
            Assert.That(GameScenes.ArenaNote(new GDict(), _ => false), Is.Null, "the 1 vs 1's own Arena: nothing to say");
        }

        [Test]
        public void WithoutAProfileTheGuestHasNotPassedTheLogin()
        {
            Assert.That(GameScenes.GuestOk(null), Is.False, "no game state: a first run");
            var game = new GameState(new NoFiles(), null, null, null);
            Assert.That(GameScenes.GuestOk(game), Is.False, "a game state with no profile read");
        }

        [Test]
        public void TheTeamMatchIsTheGameStates()
        {
            Assert.That(GameScenes.TeamMatch(null), Is.Null);
            var game = new GameState(new NoFiles(), null, null, null);
            var tm = new GDict { ["size"] = 2L, ["online"] = true };
            game.TeamMatch = tm;
            Assert.That(GameScenes.TeamMatch(game), Is.SameAs(tm));
            Assert.That(GameScenes.ArenaScene(GameScenes.TeamMatch(game)), Is.EqualTo(SceneNames.TeamArenaNet));
        }
    }
}
