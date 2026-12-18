// The tours lane (STEP 2): the MENUS tour's own helpers (tests/shots_menus.gd main 8dca1cd: _check, _settle,
// _wait_scene, _tap, _tap_at, _back, _find_text, _find_label, _label_text, _texts, _find_overlay, _caption_lum, and
// _tour_mode_help's swipe) and the lines of a part another lane makes (Skip) or the port does differently (Note). Taps
// and swipes are real: AutoTour.Touch (and Drag) at the control, in window pixels (UI Toolkit's pointer events, and the
// HUD's fingers).
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public sealed partial class MenusTour
    {
        /// <summary>WaitScene's answer: the scene was there in time.</summary>
        bool sceneFound;

        /// <summary>The match card this tour opened itself (the online one): run each frame its waits pass (its host's
        /// frame, as the lobby runs its own START card), until it leaves the screen.</summary>
        Loading ownCard;

        bool noRendererSaid;
        double lum;

        static readonly WaitForEndOfFrame EndOfFrame = new WaitForEndOfFrame();

        // ------------------------------------------------------------------ the lines

        /// <summary>_check(ok, what).</summary>
        void Check(bool ok, string what)
        {
            if (!ok)
                fails++;
            at.LogLine(MenusRules.CheckLine(ok, what));
        }

        /// <summary>A check of a part only `lane` makes: not made, its line says so.</summary>
        void Skip(string lane, string what) => at.LogLine(MenusRules.Skipped(lane, what));

        /// <summary>A PNG of a part only `lane` makes: not saved, its line says so.</summary>
        void SkipShot(string lane, string shot, string what) => at.LogLine(MenusRules.SkippedShot(lane, shot, what));

        void Note(string what) => at.LogLine(MenusRules.Note(what));

        static bool NoRenderer => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        /// <summary>at.shot(name); without a renderer one line says no PNG is saved (once).</summary>
        IEnumerator Shot(string shotName)
        {
            if (NoRenderer)
            {
                if (!noRendererSaid)
                {
                    noRendererSaid = true;
                    at.LogLine(MenusRules.NO_RENDERER);
                }
                yield break;
            }
            yield return at.Shot(shotName);
        }

        // ------------------------------------------------------------------ time

        /// <summary>at.wait(sec): real time, at least one frame (the tour's own match card run each frame).</summary>
        IEnumerator Wait(double sec)
        {
            double left = sec;
            do
            {
                yield return null;
                DriveCard();
                left -= Time.unscaledDeltaTime;
            }
            while (left > 0.0);
        }

        /// <summary>_settle(sec): at least `sec` of the frames' time and at least 3 frames (the frames' real time: the
        /// in-match settings stop the time scale, as Godot's tree pause leaves the tour's process running).</summary>
        IEnumerator Settle(double sec)
        {
            double t = 0.0;
            int frames = 0;
            while (t < sec || frames < 3)
            {
                yield return null;
                DriveCard();
                t += Time.unscaledDeltaTime;
                frames++;
            }
        }

        void DriveCard()
        {
            if (ownCard == null)
                return;
            if (ownCard.panel == null)
            {
                ownCard = null;
                return;
            }
            ownCard.Process(Time.unscaledDeltaTime);
        }

        /// <summary>_wait_scene(name, timeout): the scene `sceneName` on the screen, looked at every 0.1 s; its screen
        /// built (the lobby: `lobby`). FAIL "scene &lt;name&gt; within &lt;n&gt;s" when it is not there in time.</summary>
        IEnumerator WaitScene(string sceneName, double timeout)
        {
            sceneFound = false;
            if (sceneName == SceneNames.Lobby)
                lobby = null;
            double t = 0.0;
            while (t < timeout)
            {
                if (SceneReady(sceneName))
                {
                    sceneFound = true;
                    yield break;
                }
                yield return Wait(0.1);
                t += 0.1;
            }
            Check(false, GStr.Format("scene %s within %.0fs", sceneName, timeout));
        }

        bool SceneReady(string sceneName)
        {
            Scene s = SceneManager.GetActiveScene();
            if (!s.IsValid() || !s.isLoaded || s.name != sceneName)
                return false;
            if (sceneName == SceneNames.Lobby)
            {
                LobbyEntry entry = AutoTour.Find<LobbyEntry>();
                if (entry == null || entry.View == null || entry.View.StartButton == null || entry.View.panel == null)
                    return false;
                lobby = entry.View;
                return true;
            }
            if (sceneName == SceneNames.Arena)
                return AutoTour.CurrentArena() != null;
            return true;
        }

        // ------------------------------------------------------------------ taps and back

        /// <summary>_tap(c, hold): a real tap on a control's middle; FAIL "tap target exists" without one.</summary>
        IEnumerator Tap(VisualElement c, double hold = 0.08)
        {
            if (c == null || c.panel == null || float.IsNaN(c.worldBound.width))
            {
                Check(false, "tap target exists");
                yield break;
            }
            yield return TapAt(c.worldBound.center, hold);
        }

        /// <summary>_tap_at(p, hold): a finger down at canvas point `p`, `hold` s, up, then 0.12 s.</summary>
        IEnumerator TapAt(Vector2 p, double hold = 0.08)
        {
            Vector2 w = at.Win(p);
            at.Touch(0, w, true);
            yield return Wait(hold);
            at.Touch(0, w, false);
            yield return Wait(0.12);
        }

        /// <summary>_tour_mode_help's swipe: a finger down a quarter of `c`'s width right of its middle, 0.05 s, moved to
        /// a quarter left of it, 0.05 s, up there (at.touch, at.drag, at.touch in window pixels); FAIL "tap target
        /// exists" without a control, as a tap.</summary>
        IEnumerator SwipeLeft(VisualElement c)
        {
            if (c == null || c.panel == null || float.IsNaN(c.worldBound.width))
            {
                Check(false, "tap target exists");
                yield break;
            }
            Rect r = c.worldBound;
            Vector2 w0 = at.Win(r.center + new Vector2(r.width * 0.25f, 0f));
            Vector2 w1 = at.Win(r.center - new Vector2(r.width * 0.25f, 0f));
            at.Touch(0, w0, true);
            yield return Wait(0.05);
            at.Drag(0, w1, w1 - w0);
            yield return Wait(0.05);
            at.Touch(0, w1, false);
        }

        /// <summary>_tap_art(c): a tap on a SELECT MODE card's art (its upper middle: the mode, never the DUEL tick or
        /// the "?").</summary>
        IEnumerator TapArt(VisualElement c)
        {
            if (c == null || c.panel == null)
            {
                Check(false, "tap target exists");
                yield break;
            }
            Rect r = c.worldBound;
            yield return TapAt(r.position + new Vector2(r.width * 0.5f, (float)MenusRules.TAP_ART_Y));
        }

        /// <summary>
        /// _back(): Android back as the app delivers it: the back button is KeyCode.Escape, which each screen's scene
        /// entry hands to its screen (LobbyEntry, LoadingEntry, the arena's own Update), and the results host here.
        /// Godot sends the request down the whole tree; the port's screens take it at their top (their GoBack decides
        /// which layer answers), so a menu a back opens does not get that same back.
        /// </summary>
        void Back()
        {
            LobbyEntry lobbyEntry = AutoTour.Find<LobbyEntry>();
            if (lobbyEntry != null && lobbyEntry.View != null)
                lobbyEntry.View.GoBack();
            LoadingEntry loadingEntry = AutoTour.Find<LoadingEntry>();
            if (loadingEntry != null && loadingEntry.View != null)
                loadingEntry.View.GoBack();
            Arena arena = AutoTour.CurrentArena();
            if (arena != null)
                arena.GoBack();
            MenusResultsHost host = AutoTour.Find<MenusResultsHost>();
            if (host != null && host.View != null)
                host.View.GoBack();
        }

        // ------------------------------------------------------------------ finding things

        /// <summary>is_visible_in_tree(): on a panel, it and every parent shown.</summary>
        static bool Shown(VisualElement e)
        {
            if (e == null || e.panel == null)
                return false;
            if (e.resolvedStyle.visibility == Visibility.Hidden)
                return false;
            for (VisualElement v = e; v != null; v = v.hierarchy.parent)
                if (!UiLayout.IsVisible(v) || v.resolvedStyle.display == DisplayStyle.None)
                    return false;
            return true;
        }

        /// <summary>_find_text(root, text): a shown button with exactly `text` under `root`, or null.</summary>
        static Button FindText(VisualElement root, string text)
        {
            if (root == null)
                return null;
            foreach (Button b in root.Query<Button>().ToList())
                if (b.text == text && Shown(b))
                    return b;
            return null;
        }

        /// <summary>_find_label(root, text): a shown label with exactly `text` under `root`, or null.</summary>
        static Label FindLabel(VisualElement root, string text)
        {
            if (root == null)
                return null;
            foreach (Label l in root.Query<Label>().ToList())
                if (l.text == text && Shown(l))
                    return l;
            return null;
        }

        /// <summary>_label_text(root, name): the text of the label `name` under `root` ("" when there is none).</summary>
        static string LabelText(VisualElement root, string labelName)
        {
            Label l = root?.Q<Label>(labelName);
            return l != null ? l.text ?? "" : "";
        }

        /// <summary>_texts(root): every label's text under `root`, joined with "|".</summary>
        static string Texts(VisualElement root)
        {
            var parts = new List<string>();
            if (root != null)
                foreach (Label l in root.Query<Label>().ToList())
                    parts.Add(l.text ?? "");
            return string.Join("|", parts);
        }

        /// <summary>How many elements under `root` have a name starting with `prefix`.</summary>
        static int CountNamed(VisualElement root, string prefix)
        {
            int n = 0;
            if (root != null)
                foreach (VisualElement e in root.Query<VisualElement>().ToList())
                    if (e != root && e.name != null && e.name.StartsWith(prefix, StringComparison.Ordinal))
                        n++;
            return n;
        }

        /// <summary>The panel the app's screens share (every UIDocument's), or null.</summary>
        static IPanel AnyPanel()
        {
            foreach (UIDocument doc in UnityEngine.Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                IPanel panel = doc.rootVisualElement?.panel;
                if (panel != null)
                    return panel;
            }
            return null;
        }

        /// <summary>_find_overlay(): a match card (or boot screen) on the screen, or null.</summary>
        static Loading FindOverlay() => AnyPanel()?.visualTree.Q<Loading>();

        /// <summary>The pause menu on the screen, or null (Godot: arena.find_child("PauseMenu")).</summary>
        static PauseMenu FindPauseMenu() => AnyPanel()?.visualTree.Q<PauseMenu>();

        /// <summary>get_viewport().get_visible_rect().size: the canvas the screens are laid out in.</summary>
        static Vector2 Canvas()
        {
            IPanel panel = AnyPanel();
            if (panel != null)
            {
                Rect r = panel.visualTree.layout;
                if (!float.IsNaN(r.width) && r.width > 0f && r.height > 0f)
                    return r.size;
            }
            return AutoTour.ViewSize();
        }

        // ------------------------------------------------------------------ the drawn screen

        /// <summary>_caption_lum(c) into `lum`: the brightest pixel (luminance 0..255) of a bar caption's start, from
        /// (60, 8) to (130, height - 8) of the control, once the frame is drawn. 0 without a control.</summary>
        IEnumerator CaptionLum(VisualElement c)
        {
            lum = 0.0;
            if (c == null || c.panel == null)
                yield break;
            if (Application.isBatchMode)
                yield return null;
            else
                yield return EndOfFrame;
            lum = MeasureLum(c.worldBound);
        }

        double MeasureLum(Rect r)
        {
            Texture2D img = ScreenCapture.CaptureScreenshotAsTexture();
            if (img == null)
                return 0.0;
            try
            {
                Vector2 a = at.Win(r.position + new Vector2(60f, 8f));
                Vector2 b = at.Win(r.position + new Vector2(130f, r.height - 8f));
                int w = img.width;
                int h = img.height;
                double best = 0.0;
                for (int y = (int)a.y; y < (int)b.y; y++)
                {
                    // (window rows go down from the top, the capture's up from the bottom)
                    int row = Mathf.Clamp(h - 1 - y, 0, h - 1);
                    for (int x = (int)a.x; x < (int)b.x; x++)
                    {
                        Color col = img.GetPixel(Mathf.Clamp(x, 0, w - 1), row);
                        best = Math.Max(best, MenusRules.Luminance(col.r, col.g, col.b));
                    }
                }
                return best * 255.0;
            }
            finally
            {
                UnityEngine.Object.Destroy(img);
            }
        }
    }
}
