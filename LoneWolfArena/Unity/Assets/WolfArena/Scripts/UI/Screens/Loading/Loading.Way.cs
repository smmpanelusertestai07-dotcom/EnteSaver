using System;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>A scene flow that knows how far the scene it was asked for is loaded (App's SceneFlow).</summary>
    public interface ISceneComing
    {
        /// <summary>0..1; 1 once nothing is on its way.</summary>
        double Coming { get; }
    }

    // The boot screen's way (not in Godot, Tools/ported_from/ui3.txt): the files fill the water to FILES_SHARE, the next page goes on
    // from there to PAGE_SHARE as far as its scene is loaded. The page is asked for in the moment the files are in: no sentence that
    // has to stand for a while first.
    public sealed partial class Loading
    {
        /// <summary>Where the files' part of the boot ends, and the next page's.</summary>
        public const double FILES_SHARE = 0.7, PAGE_SHARE = 0.95;

        /// <summary>Who starts the arena's shader warm-up when the files are in, if not StartShaderWarmup at once (LoadingEntry).</summary>
        public Action WarmUp;

        static bool wentOn;                     // the boot screen has gone on to its next page

        /// <summary>Whether the page that opens now follows the boot screen (said once): it is there at once then, with a cut.</summary>
        public static bool TakeBoot()
        {
            bool was = wentOn;
            wentOn = false;
            return was;
        }

        double way;

        /// <summary>How far the water stands and the percent says: the boot's way with the next page's part, else Progress.</summary>
        public double Stand => Mode == "boot" ? way : Progress;

        /// <summary>The boot's way at Progress of the files (0..1), or with `coming` of the next page's scene loaded once it is on its
        /// way: never back.</summary>
        public static double WayOf(double files, bool leaving, double coming) =>
            leaving ? FILES_SHARE + (PAGE_SHARE - FILES_SHARE) * Clamp01(coming) : FILES_SHARE * Clamp01(files);

        void GoOn(double delta)
        {
            double coming = leaving && Services.TryGet<ISceneFlow>(out var flow) && flow is ISceneComing page ? page.Coming : 0.0;
            double goal = WayOf(Progress, leaving, coming);
            way = leaving ? StepProgress(way, goal, delta, BOOT_RATE) : Math.Max(way, goal);
        }
    }
}
