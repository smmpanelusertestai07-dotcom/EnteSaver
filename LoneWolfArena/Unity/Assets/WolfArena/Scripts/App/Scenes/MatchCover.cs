// The loading page over a match on this phone until the match can be seen (not in the Godot game). A match's scene used to build its
// hall, its men and its HUD in the very frame it came: the glass stood still that long with the last picture on it, the big map for
// seconds, and after PLAY AGAIN that was the page with the button just pressed, as if the tap were lost. Now the page of the match
// card stands again in the scene's first picture (Loading.StartCover: same lesson, same tip, the percent goes on), as it does over the
// match server's matches (NetarenaHooks). The match is built in the frame after it, its first DRAWN pictures are made under the page,
// so that what a first picture costs is not seen either, and the page fades. Until it is gone a match against bots stands still: no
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

        /// <summary>Over the screens of the match (its warm-up's, its lesson's), under the keyboard's lift and the test build's numbers.</summary>
        public const float SORTING_ORDER = 6f;

        readonly CoverFade fade = new CoverFade();
        UIDocument document;
        Action build;
        Func<HUD> hud;
        Func<bool> paused;
        double limit, since, scene, built;
        int pictures;
        bool holds, late, deaf;

        /// <summary>The page (null once it is gone).</summary>
        public Loading Page { get; private set; }

        /// <summary>
        /// The match of `entry`'s scene: with the app's page over it (Loading.CoverAll) `build` makes it one frame later, else at once.
        /// `bay`: the big map's page. `hud`: the match's (null: none to wait for); `paused`: something of the match's own holds the time
        /// (its menu).
        /// </summary>
        public static MatchCover Over(Component entry, bool bay, Action build, Func<HUD> hud, Func<bool> paused)
        {
            if (!Loading.CoverAll || !Services.TryGet(out IUiFonts _))
            {
                build();
                return null;
            }
            var cover = entry.gameObject.AddComponent<MatchCover>();
            cover.build = build;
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
            if (build != null)
            {
                if (pictures++ == 0)
                    Page.Process(delta);
                else
                    Build();                            // (the page's own first picture is on its way to the glass)
                return;
            }
            HUD h = hud();
            if (h == null || h.Minimap != null)         // (its canvas is made, so it is drawn)
                pictures++;
            Fingers(h, false);
            Page.Reached = pictures > 0 ? 3 : 2;
            Page.Process(delta);
            if (late)
                since += delta;
            late = true;                                // (the first frame after it was built is as long as the building)
            if (back)
                Gone();
            else if (pictures >= DRAWN || since >= limit)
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
            Action make = build;
            build = null;
            pictures = 0;
            try
            {
                make();
            }
            finally
            {
                built = Time.realtimeSinceStartupAsDouble;
                if (holds)
                    Time.timeScale = 0f;                // (whatever its making set)
            }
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
