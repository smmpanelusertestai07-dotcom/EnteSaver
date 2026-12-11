using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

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
        public void AMatchWhoseArenaHasNoEntryNeverPlaysInAnotherArena()
        {
            var local = new GDict { ["size"] = 2L, ["online"] = false, ["mode_id"] = "training" };
            Assert.That(GameScenes.ArenaWayOn(local, null), Is.EqualTo(SceneNames.TeamArena), "null: every scene is in");
            Assert.That(GameScenes.ArenaWayOn(local, s => s == SceneNames.TeamArena), Is.EqualTo(SceneNames.TeamArena));
            Assert.That(GameScenes.ArenaNote(local, s => s == SceneNames.TeamArena), Is.Null);
            // TRAINING GROUND DUO / SQUAD before the team arena is in: no 1 vs 1 in its place, back to the lobby
            Assert.That(GameScenes.ArenaWayOn(local, s => s == SceneNames.Arena), Is.Null);
            Assert.That(GameScenes.ArenaNote(local, s => s == SceneNames.Arena),
                Is.EqualTo("WolfArena: scene flow: the match cannot start: the TeamArena scene has no entry yet (back to the Lobby)"));
            Assert.That(GameScenes.ArenaMissing(local), Is.EqualTo(("TRAINING GROUND DUO", LobbyHooks.STUB_TEXT)));
            var squad = new GDict { ["size"] = 4L, ["online"] = false, ["mode_id"] = "training" };
            Assert.That(GameScenes.ArenaMissing(squad), Is.EqualTo(("TRAINING GROUND SQUAD", "NOT IN THIS BUILD YET")));
            // an online team match: never the local 1 vs 1 Arena
            var online = new GDict { ["size"] = 4L, ["online"] = true, ["mode_id"] = "squad" };
            Assert.That(GameScenes.ArenaWayOn(online, s => s == SceneNames.Arena), Is.Null);
            Assert.That(GameScenes.ArenaNote(online, s => s == SceneNames.Arena),
                Is.EqualTo("WolfArena: scene flow: the match cannot start: the TeamArenaNet scene has no entry yet (back to the Lobby)"));
            Assert.That(GameScenes.ArenaMissing(online), Is.EqualTo(("LONE WOLF SQUAD", ServerApi.CLOSED_TEXT)));
            Assert.That(GameScenes.ArenaWayOn(online, s => s == SceneNames.TeamArenaNet), Is.EqualTo(SceneNames.TeamArenaNet));
            // the 1 vs 1
            Assert.That(GameScenes.ArenaWayOn(new GDict(), s => s == SceneNames.Arena), Is.EqualTo(SceneNames.Arena));
            Assert.That(GameScenes.ArenaNote(new GDict(), s => s == SceneNames.Arena), Is.Null);
        }

        [Test]
        public void TheScreensKnowWhichScenesAreInAndTheLobbyGetsThePendingNotice()
        {
            try
            {
                GameScenes.SceneIn = null;
                Assert.That(GameScenes.SceneIsIn(SceneNames.TeamArena), Is.True, "no scene flow: every scene");
                GameScenes.SceneIn = s => s != SceneNames.TeamArena;
                Assert.That(GameScenes.SceneIsIn(SceneNames.TeamArena), Is.False);
                Assert.That(GameScenes.ArenaIn(new GDict { ["size"] = 2L }), Is.False, "a team match on this phone");
                Assert.That(GameScenes.ArenaIn(new GDict { ["size"] = 2L, ["online"] = true }), Is.True, "TeamArenaNet");
                Assert.That(GameScenes.ArenaIn(new GDict()), Is.True, "the 1 vs 1");
                GameScenes.PendingNotice = ("LONE WOLF DUO", ServerApi.CLOSED_TEXT);
                Assert.That(GameScenes.TakePendingNotice(), Is.EqualTo(("LONE WOLF DUO", ServerApi.CLOSED_TEXT)));
                Assert.That(GameScenes.TakePendingNotice(), Is.Null, "taken once");
            }
            finally
            {
                GameScenes.SceneIn = null;
                GameScenes.PendingNotice = null;
            }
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
