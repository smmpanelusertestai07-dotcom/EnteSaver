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
    /// Tools/ported_from/ui3.txt). The arena's shader warm-up holds a phone up for a second or two, in long frames. Before the login,
    /// a page that covers everything, it waits for that page's first picture: the page is there that much earlier. Before the lobby it
    /// runs under the boot screen, as loading.gd has it: the yard and the hall share one look (MapLook), and the hall's programs are made
    /// with the hall's. And one line in the log says when the files were in, when the page was built and when it was seen first, in
    /// seconds since the app's start.
    /// </summary>
    public sealed class StartWatch : MonoBehaviour
    {
        /// <summary>The page has had this many frames when the warm-up may begin: its first picture is on the screen by then.</summary>
        public const int FRAMES = 2;

        /// <summary>Seconds since the app's start (tests put theirs in).</summary>
        public static Func<double> Now = () => Time.realtimeSinceStartupAsDouble;

        Scene boot;                 // the boot screen's
        double files, built;
        bool warmLater;
        int frames;

        /// <summary>The files are in: from here on it watches, under the root, until the next page has been seen.</summary>
        public static void Begin()
        {
            var go = new GameObject("StartWatch");
            DontDestroyOnLoad(go);
            var watch = go.AddComponent<StartWatch>();
            watch.boot = SceneManager.GetActiveScene();
            watch.files = Now();
            watch.warmLater = string.Equals(SceneFlow.AfterTheBoot, SceneNames.Login, StringComparison.Ordinal);
            if (!watch.warmLater)
                Loading.StartShaderWarmup?.Invoke();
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
                GameMarks.Mark(GStr.Format("start: files in at %.1f s, %s built at %.1f s, seen at %.1f s", files,
                    GStr.ToLower(page.name), built, Now()));
            if (frames++ < FRAMES)
                return;
            if (warmLater && ShaderWarmup.IsMissing())
                Loading.StartShaderWarmup?.Invoke();
            Destroy(gameObject);
        }
    }
}
