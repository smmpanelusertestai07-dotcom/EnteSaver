using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The start from the moment the boot screen's files are in (Loading.FinishBoot) to the next page's first picture (not in Godot,
    /// Tools/ported_from/ui3.txt). The arena's shader warm-up takes a phone a second or two, and no page can come meanwhile: so it waits
    /// for the next page's first picture and runs behind that page, its work spread over the page's frames (ShaderWarmup.CreateGently).
    /// The lobby's yard has its own look again as soon as the hall is built (LobbyStage.TakeTheLook). And one line in the log says when
    /// the files were in, when the page was built (the lobby's: how long its yard and its page took) and when it was seen first, in
    /// seconds since the app's start.
    /// </summary>
    public sealed class StartWatch : MonoBehaviour
    {
        /// <summary>The page has had this many frames when the warm-up may begin: its first picture is on the screen by then.</summary>
        public const int FRAMES = 2;

        /// <summary>Seconds since the app's start (tests put theirs in).</summary>
        public static Func<double> Now = () => Time.realtimeSinceStartupAsDouble;

        /// <summary>The shader warm-up; what it is given is told when the hall's look has come on (tests put theirs in).</summary>
        public static Action<Action> WarmUp = built =>
        {
            if (ShaderWarmup.CanRun)
                ShaderWarmup.CreateGently(built);
        };

        Scene boot;                 // the boot screen's
        double files, built;
        int frames;

        /// <summary>The files are in: from here on it watches, under the root, until the next page has been seen.</summary>
        public static void Begin()
        {
            var go = new GameObject("StartWatch");
            DontDestroyOnLoad(go);
            var watch = go.AddComponent<StartWatch>();
            watch.boot = SceneManager.GetActiveScene();
            watch.files = Now();
        }

        // (the page's entry builds it in its Start, before the first Update of that frame)
        void Update()
        {
            Scene page = SceneManager.GetActiveScene();
            if (page == boot)
                return;
            if (frames == 0)
                built = Now();
            else if (frames == 1)
                GameMarks.Mark(GStr.Format("start: files in at %.1f s, %s built at %.1f s%s, seen at %.1f s", files,
                    GStr.ToLower(page.name), built, LobbysParts(), Now()));
            if (frames++ < FRAMES)
                return;
            if (ShaderWarmup.IsMissing())                   // (a match's card, faster than this, makes them itself)
            {
                var lobby = FindAnyObjectByType<LobbyEntry>();
                WarmUp(lobby != null && lobby.Stage != null ? lobby.Stage.TakeTheLook : (Action)null);
            }
            Destroy(gameObject);
        }

        // how long the lobby's yard and its page took of that (the login is one small page)
        static string LobbysParts()
        {
            var lobby = FindAnyObjectByType<LobbyEntry>();
            return lobby != null ? GStr.Format(" (yard %.2f s, page %.2f s)", lobby.Took.yard, lobby.Took.page) : "";
        }
    }
}
