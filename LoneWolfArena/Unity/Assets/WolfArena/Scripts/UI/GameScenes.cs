using System;
using WolfArena.Core;
using WolfArena.Save;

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

        /// <summary>Where goto_arena goes in a build that may not have every arena yet: ArenaScene's scene once it can
        /// be played (its entry: `hasEntry`; null: every scene has one), else the 1 vs 1 Arena (a scene with no entry
        /// stays empty, a dead end: a TRAINING GROUND DUO / SQUAD plays there until the team arena is in).</summary>
        public static string ArenaWayOn(GDict teamMatch, Predicate<string> hasEntry)
        {
            string scene = ArenaScene(teamMatch);
            return hasEntry == null || hasEntry(scene) ? scene : SceneNames.Arena;
        }

        /// <summary>The log line when goto_arena does not go to the arena game.gd would open (ArenaWayOn's Arena),
        /// saying why; null when it does.</summary>
        public static string ArenaNote(GDict teamMatch, Predicate<string> hasEntry)
        {
            string scene = ArenaScene(teamMatch);
            if (hasEntry == null || hasEntry(scene) || scene == SceneNames.Arena)
                return null;
            return "WolfArena: scene flow: the match goes on in the " + SceneNames.Arena + " (the " + scene
                + " scene has no entry yet)";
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
