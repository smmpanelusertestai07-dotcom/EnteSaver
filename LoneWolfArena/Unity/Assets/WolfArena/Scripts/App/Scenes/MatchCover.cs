// The loading page over a match on this phone until the match can be seen (not in the Godot game). A match's scene used to build its
// hall, its men and its HUD in the very frame it came: the glass stood still that long with the last picture on it, the big map for
// seconds, and after PLAY AGAIN that was the page with the button just pressed, as if the tap were lost. Now the page of the match
// card stands again in the scene's first picture (Loading.StartCover: same lesson, same tip, the percent goes on), as it does over the
// match server's matches (NetarenaHooks). The match is built in the frame after it, its first DRAWN pictures are made under the page,
// so that what a first picture costs is not seen either, and the page fades. The big map takes seconds: it is made part after part, a few
// ms of each picture, while the percent goes on with it (BayEntry). Until the page is gone a match against bots stands still: no
// bot moves, no gun page's clock runs. BACK takes the page away at once.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App
{
    /// <summary>A page over a match goes: touches pass through it from the first moment, its picture fades within SECONDS of real
    /// time. Its owner runs it (Step). Nothing is allocated by a frame of it.</summary>
    public sealed class CoverFade
    {
        public const double SECONDS = 0.2;

        VisualElement page;
        double since;

        /// <summary>The page is still to be seen.</summary>
        public bool On => page != null;

        public void Begin(VisualElement goes)
        {
            End();
            if (goes?.parent == null)
                return;
            page = goes;
            since = 0.0;
            page.pickingMode = PickingMode.Ignore;
            page.Query<VisualElement>().ForEach(e => e.pickingMode = PickingMode.Ignore);
        }

        public void Step(double delta)
        {
            if (page == null)
                return;
            since += delta;
            if (since >= SECONDS)
                End();
            else
                page.style.opacity = (float)(1.0 - since / SECONDS);
        }

        /// <summary>The page is gone now.</summary>
        public void End()
        {
            page?.RemoveFromHierarchy();
            page = null;
        }
    }

    [DefaultExecutionOrder(-1000)]          // (before the match's own frame: BACK takes the page away first, then the match hears it)
    public sealed class MatchCover : MonoBehaviour
    {
        /// <summary>So many pictures of the match, its HUD in them, are drawn under the page.</summary>
        public const int DRAWN = 2;

        /// <summary>The longest the page waits for them once the match is built, in s of real time: a hall's, the big map's.</summary>
        public const double HALL_S = 1.0, BAY_S = 6.0;

        /// <summary>A match made in parts takes so many ms of a picture for them.</summary>
        public const double PART_MS = 12.0;

        /// <summary>The big map's page waits besides until so many pictures in a row each came within CALM_S, at most CALM_LIMIT_S.</summary>
        public const int CALM = 3;
        public const double CALM_S = 0.04, CALM_LIMIT_S = 4.0;

        /// <summary>Over the screens of the match (its warm-up's, its lesson's), under the keyboard's lift and the test build's numbers.</summary>
        public const float SORTING_ORDER = 6f;

        readonly CoverFade fade = new CoverFade();
        UIDocument document;
        Func<double> part;                  // (null once all is made)
        Func<HUD> hud;
        Func<bool> paused;
        double limit, since, scene, built;
        int pictures, calm;
        bool holds, late, deaf, big, stays;

        /// <summary>The page (null once it is gone).</summary>
        public Loading Page { get; private set; }

        /// <summary>The app has its page over a match's scene (not: the tests' scenes, a run without the app's fonts).</summary>
        public static bool On => Loading.CoverAll && Services.TryGet(out IUiFonts _);

        /// <summary>
        /// The match of `entry`'s scene: with the app's page over it (On) `build` makes it one frame later, else at once.
        /// `bay`: the big map's page. `hud`: the match's (null: none to wait for); `paused`: something of the match's own holds the time
        /// (its menu).
        /// </summary>
        public static MatchCover Over(Component entry, bool bay, Action build, Func<HUD> hud, Func<bool> paused) =>
            Over(entry, bay, () =>
            {
                build();
                return 1.0;
            }, hud, paused);

        /// <summary>The same for a match made in parts: `part` makes the next one and says how much is done (1: all of it).</summary>
        public static MatchCover Over(Component entry, bool bay, Func<double> part, Func<HUD> hud, Func<bool> paused)
        {
            if (!On)
            {
                while (part() < 1.0) { }
                return null;
            }
            var cover = entry.gameObject.AddComponent<MatchCover>();
            cover.part = part;
            cover.big = bay;
            cover.hud = hud;
            cover.paused = paused;
            cover.limit = bay ? BAY_S : HALL_S;
            cover.scene = Time.realtimeSinceStartupAsDouble;
            cover.document = UiRoot.Create(entry, null, "MatchCover");
            cover.document.sortingOrder = SORTING_ORDER;
            cover.Page = Loading.StartCover(cover.document.rootVisualElement, UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height)), bay);
            // (a match with another phone runs on: its time is not this phone's)
            cover.holds = !(Services.TryGet(out GameState game) && game.Online);
            if (cover.holds)
                Time.timeScale = 0f;
            return cover;
        }

        void Update() => Step(Time.unscaledDeltaTime, Input.GetKeyDown(KeyCode.Escape));

        /// <summary>One frame of `delta` s of real time; `back`: BACK was pressed in it.</summary>
        public void Step(double delta, bool back)
        {
            if (fade.On)
            {
                fade.Step(delta);
                if (!fade.On || back)
                    Gone();
                return;
            }
            if (part != null)
            {
                if (pictures++ > 0)
                    Build();                            // (the page's own first picture is on its way to the glass)
                if (part != null)
                    Page.Process(delta);
                return;
            }
            if (stays)
            {
                Page.Process(delta);
                return;
            }
            HUD h = hud();
            if (h == null || h.Minimap != null)         // (its canvas is made, so it is drawn)
                pictures++;
            Fingers(h, false);
            Page.Reached = pictures > 0 ? 3 : 2;
            Page.Process(delta);
            if (late)
            {
                since += delta;
                calm = delta < CALM_S ? calm + 1 : 0;
            }
            late = true;                                // (the first frame after it was built is as long as the building)
            if (back)
                Gone();
            else if (pictures >= DRAWN && (!big || calm >= CALM || since >= CALM_LIMIT_S) || since >= limit)
            {
                fade.Begin(Page);
                Fingers(h, true);
            }
        }

        // the match's buttons under the page: a tap on the page presses none of them
        void Fingers(HUD h, bool on)
        {
            if (h == null || deaf == !on)
                return;
            deaf = !on;
            h.SetProcessInput(on);
        }

        void Build()
        {
            double done = 1.0;                          // (a part that fails is the last)
            try
            {
                done = part();
            }
            finally
            {
                if (done >= 1.0)
                {
                    part = null;
                    pictures = 0;
                    built = Time.realtimeSinceStartupAsDouble;
                }
                Page.Made = done;
                if (holds)
                    Time.timeScale = 0f;                // (whatever its making set)
            }
        }

        /// <summary>BACK while the match is still made: no more of it is, and the page stays until the next scene is there.</summary>
        public void Stay()
        {
            part = null;
            stays = true;
            if (holds)
                Time.timeScale = 1f;
            holds = false;
        }

        void Gone()
        {
            Release();
            Debug.Log(Loading.WayLine(scene, built, Time.realtimeSinceStartupAsDouble));
            Destroy(this);
        }

        void Release()
        {
            fade.End();
            Fingers(hud(), true);
            Page = null;
            if (document != null)
                Destroy(document.gameObject);
            document = null;
            if (holds && !paused())
                Time.timeScale = 1f;
            holds = false;
        }

        // (the scene goes with the page still up: the next one has its own time)
        void OnDestroy()
        {
            if (holds)
                Time.timeScale = 1f;
        }
    }
}
