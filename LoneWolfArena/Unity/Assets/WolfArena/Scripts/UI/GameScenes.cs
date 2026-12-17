using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// autoload/game.gd (pin 19eeff1): which scene each of its scene changes opens (goto_login, arena_scene), as
    /// Unity scene names (SceneNames). App's SceneFlow (ISceneFlow) opens what these name; they are here, without
    /// SceneManager, so EditMode tests check them.
    /// </summary>
    public static class GameScenes
    {
        /// <summary>
        /// goto_login: "Where a session starts once the boot screen is done: the guest login (scenes/login.tscn:
        /// PLAY AS GUEST, then the first profile setup) until the player has passed it (profile.guest_ok), the
        /// lobby after that." (Its automated runs, Game.autotest, have no Unity counterpart.)
        /// </summary>
        public static string LoginScene(bool guestOk)
        {
            return guestOk ? SceneNames.Lobby : SceneNames.Login;
        }

        /// <summary>
        /// Where LOADING goes on (goto_login, which only loading.gd calls) in a build that may not have every screen
        /// yet: LoginScene's scene once it can be played on, else the Arena (TRAINING GROUND, where the bootstrap went
        /// before the scene flow), as the bootstrap goes to the Arena while Loading has no entry: a scene with no
        /// entry stays empty, a dead end. A scene can be played on when it has its entry (`hasEntry`: SceneEntry
        /// knows one; null: every scene has one) and so has every scene it goes on to (WayOn: the login's is the
        /// lobby). `trainingOnly` (SceneFlow.TrainingOnly): the Arena, whatever is in.
        /// </summary>
        public static string WayOnFromLoading(bool guestOk, bool trainingOnly, Predicate<string> hasEntry)
        {
            if (trainingOnly)
                return SceneNames.Arena;
            string scene = LoginScene(guestOk);
            return Missing(scene, hasEntry) == null ? scene : SceneNames.Arena;
        }

        /// <summary>The log line when LOADING does not go on to the screen game.gd would open (WayOnFromLoading's
        /// Arena), saying why; null when it does.</summary>
        public static string WayOnNote(bool guestOk, bool trainingOnly, Predicate<string> hasEntry)
        {
            if (trainingOnly)
                return "WolfArena: scene flow: LOADING goes on to the " + SceneNames.Arena + " (SceneFlow.TrainingOnly)";
            string scene = LoginScene(guestOk);
            string missing = Missing(scene, hasEntry);
            if (missing == null)
                return null;
            if (missing == scene)
                return "WolfArena: scene flow: LOADING goes on to the " + SceneNames.Arena + " (the " + scene
                    + " scene has no entry yet)";
            return "WolfArena: scene flow: LOADING goes on to the " + SceneNames.Arena + " (the " + scene
                + " goes on to the " + missing + ", whose scene has no entry yet)";
        }

        /// <summary>The scene a screen goes on to when it is done, in the game's flow (game.gd): the login (once the
        /// profile is made, login.gd _welcome) to the lobby; null for the others (the lobby and the arenas go on to
        /// each other, both ways).</summary>
        public static string WayOn(string scene)
        {
            return string.Equals(scene, SceneNames.Login, StringComparison.Ordinal) ? SceneNames.Lobby : null;
        }

        /// <summary>The first scene without an entry on the way from `scene` (itself, then where it goes on to);
        /// null when they all have theirs.</summary>
        static string Missing(string scene, Predicate<string> hasEntry)
        {
            if (hasEntry == null)
                return null;
            for (string s = scene; s != null; s = WayOn(s))
                if (!hasEntry(s))
                    return s;
            return null;
        }

        /// <summary>arena_scene: "The scene the next match runs in: a team match on this phone (team_arena) or between
        /// two phones (team_arena_net), else the 1 vs 1 arena." `teamMatch`: Game.team_match (null or empty: a 1 vs 1).</summary>
        public static string ArenaScene(GDict teamMatch)
        {
            if (teamMatch == null || teamMatch.IsEmpty())
                return SceneNames.Arena;
            return GV.Truthy(teamMatch.Get("online", false)) ? SceneNames.TeamArenaNet : SceneNames.TeamArena;
        }

        /// <summary>Where goto_arena goes: ArenaScene's scene once it can be played (its entry: `hasEntry`; null: every
        /// scene has one), else null: a match never falls back to another arena (an online match's players are in that
        /// match, and a team match is no 1 vs 1). The lobby's START does not start a team match whose arena is not in
        /// (ArenaIn); SceneFlow, asked anyway, logs ArenaNote and goes back to the lobby, which says ArenaMissing.</summary>
        public static string ArenaWayOn(GDict teamMatch, Predicate<string> hasEntry)
        {
            string scene = ArenaScene(teamMatch);
            return hasEntry == null || hasEntry(scene) ? scene : null;
        }

        /// <summary>The log line when goto_arena cannot go to the arena game.gd would open (ArenaWayOn's null), saying
        /// why; null when it can.</summary>
        public static string ArenaNote(GDict teamMatch, Predicate<string> hasEntry)
        {
            string scene = ArenaScene(teamMatch);
            if (hasEntry == null || hasEntry(scene))
                return null;
            return "WolfArena: scene flow: the match cannot start: the " + scene + " scene has no entry yet (back to the "
                + SceneNames.Lobby + ")";
        }

        /// <summary>Whether a scene's content is in this build (App's SceneFlow sets it: the scene's entry is
        /// registered); null: every scene's is (tests, a build without the scene flow).</summary>
        public static Predicate<string> SceneIn;

        /// <summary>Whether `scene` is in this build (SceneIn).</summary>
        public static bool SceneIsIn(string scene) => SceneIn == null || SceneIn(scene);

        /// <summary>Whether the arena a match of `teamMatch` plays in (ArenaScene) is in this build (SceneIn).</summary>
        public static bool ArenaIn(GDict teamMatch) => SceneIsIn(ArenaScene(teamMatch));

        /// <summary>
        /// The notice when a match's arena is not in this build (ArenaIn false): [title, text]. An online team match
        /// ("LONE WOLF DUO" / "LONE WOLF SQUAD"): NOT AVAILABLE RIGHT NOW (ServerApi.CLOSED_TEXT); a team match on this
        /// phone (its mode's name and type: "TRAINING GROUND DUO"): NOT IN THIS BUILD YET (LobbyHooks.STUB_TEXT).
        /// </summary>
        public static (string title, string text) ArenaMissing(GDict teamMatch)
        {
            long size = teamMatch != null ? GV.Int(teamMatch.Get("size", 2L)) : 2L;
            string word = LobbyRules.TypeName(GameState.SIZE_TYPES.TryGetValue(size, out string t) ? t : "duo");
            if (teamMatch != null && GV.Truthy(teamMatch.Get("online", false)))
                return (GStr.Format("LONE WOLF %s", word), ServerApi.CLOSED_TEXT);
            string mode = teamMatch != null ? GV.Str(teamMatch.Get("mode_id", GameState.DEFAULT_MODE)) : GameState.DEFAULT_MODE;
            string name = GameState.MODE_NAMES.TryGetValue(mode, out string n) ? n : GameState.MODE_NAMES[GameState.DEFAULT_MODE];
            return (GStr.Format("%s %s", name, word), LobbyHooks.STUB_TEXT);
        }

        /// <summary>A notice the lobby shows once it is up (its Ready takes it): SceneFlow's ArenaMissing when a match
        /// could not start; null none. The other one it takes is the match's (Arena.MatchNotice: TakePendingNotice).</summary>
        public static (string title, string text)? PendingNotice;

        /// <summary>
        /// The notice the lobby shows as it opens, taken: PendingNotice, else the match notice (game.gd match_notice:
        /// Arena.MatchNotice, [title, text]: an online match that ended before its result or was called off, the line
        /// lost, the room's refusals, as arena.gd, team_arena_net.gd and OnlineEnd say them); null none. Both are emptied
        /// whatever they held (lobby_friends.gd on_lobby_ready: `if Game.match_notice.size() == 2:
        /// lobby.dialogs.notice(...)`, then `Game.match_notice = []`).
        /// </summary>
        public static (string title, string text)? TakePendingNotice()
        {
            var n = PendingNotice;
            PendingNotice = null;
            List<object> m = WolfArena.Game.Arena.MatchNotice;
            if (m == null || m.Count == 0)
                return n;
            WolfArena.Game.Arena.MatchNotice = new List<object>();
            if (n == null && m.Count == 2)
                n = (GV.Str(m[0]), GV.Str(m[1]));
            return n;
        }

        /// <summary>bool(profile.get("guest_ok", false)) of the app's GameState (the data lane's): false without one
        /// (no profile yet: a first run), and false while GameState's profile half is not in (the data lane's next
        /// step; its Profile throws NotImplementedException until then).</summary>
        public static bool GuestOk(GameState game)
        {
            if (game == null)
                return false;
            try
            {
                return GV.Truthy(game.Profile.Get("guest_ok", false));
            }
            catch (NotImplementedException)
            {
                return false;
            }
        }

        /// <summary>Game.team_match of the app's GameState: null without one.</summary>
        public static GDict TeamMatch(GameState game) => game?.TeamMatch;
    }
}
