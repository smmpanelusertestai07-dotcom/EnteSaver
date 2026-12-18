// sp-fixnow R6-2 (the audit's S18: shot pairs as test code for the integration pass): tests/shots_settings.gd (pin
// 524c5cd, its last commit 3935ea0f), the SETTINGS tour as a script tour: every page of the lobby's settings in the
// tour's order, a selected CONTROLS row, the lower half of the long pages, with its checks on the way: the settings
// open, no row's control runs past the screen's right edge, the preview pages show the picture of their selected row,
// and the HUD page draws the player's own layout (MY HUD, R6-2 item 4): FIRE moved to the bottom middle and made smaller
// and the left fire button off, saved while the page shows (GameState.HudLayout replaced: the panel's Process sees it).
// Its PNGs keep the Godot tour's names (SettingsTourRules.SHOTS: set_<page>_<tab>, ..._more, set_6_hud_moved,
// set_2_controls_joystick), so the integration pass pairs each with Godot's:
// tools/qa/capture.sh <dir> 1280x720 script:res://tests/shots_settings.gd. Returns the number of failed checks; the last
// line "SETTINGS TOUR fails=<n>". The settings, the profile and the HUD layout are put back as they were. Without a
// renderer (the Editor under -nographics) no PNG is saved and one line says so; the checks run. LW_AUTOTEST=
// script:res://tests/shots_settings.gd, or the PlayMode test ShotToursTests.TheSettingsTourPasses.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.UI;
using LobbyScreen = WolfArena.UI.Lobby;

namespace WolfArena.Tour.Tests
{
    [GodotScript(SettingsTourRules.SCRIPT)]
    public sealed class SettingsTour : ScriptTour
    {
        /// <summary>How long the tour waits for the automated boot's lobby (the Godot tour finds it on the screen).</summary>
        public const double LOBBY_WAIT_S = 30.0;

        AutoTour at;
        GameState game;
        int fails;
        bool noRendererSaid;

        static bool NoRenderer => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            game = at.Game;
            LobbyScreen lobby = null;
            double waited = 0.0;
            while (waited < LOBBY_WAIT_S && (lobby = ShownLobby()) == null)
            {
                yield return Wait(0.1);
                waited += 0.1;
            }
            yield return Wait(SettingsTourRules.START_S);
            lobby = ShownLobby();
            lobby?.OpenSettings();                 // lobby.call("_open_settings")
            yield return Wait(SettingsTourRules.OPEN_S);
            SettingsPanel sp = lobby?.FindSettings();
            Check(sp != null, SettingsTourRules.OPENS);
            if (sp == null)
            {
                yield return Gave(fails);
                yield break;
            }
            float width = Canvas(sp).x;
            foreach (int page in SettingsTourRules.PAGES)
            {
                sp.ShowTab(page);
                yield return Wait(SettingsTourRules.PAGE_S);
                string tab = SettingsPanel.TABS[page];
                yield return Shot(SettingsTourRules.PageShot(page, tab));
                Check(!SettingsTourRules.Wide(RightEdges(sp.Body), width), SettingsTourRules.NothingPastTheEdge(tab));
                if (SettingsPanel.PREVIEW_TABS.Contains(page))
                    Check(sp.Pane != null && UiLayout.IsVisible(sp.Pane) && !string.IsNullOrEmpty(sp.Selected),
                        SettingsTourRules.PictureOfTheRow(tab));
                if (SettingsTourRules.LONG_PAGES.Contains(page))
                {
                    if (sp.Scroll != null)
                        sp.Scroll.ScrollVertical = SettingsTourRules.SCROLL_END;
                    yield return Wait(SettingsTourRules.SCROLL_S);
                    if (page == SettingsTourRules.CONTROLS_PAGE)
                    {
                        sp.Select(SettingsTourRules.MORE_ROW);
                        yield return Wait(SettingsTourRules.SELECT_S);
                    }
                    yield return Shot(SettingsTourRules.MoreShot(page, tab));
                }
            }
            // The HUD page shows the player's own layout: FIRE moved to the middle and made smaller, the left fire button
            // off (the picture follows a layout saved while it shows).
            GDict savedLayout = game.HudLayout;
            long savedLeft = GV.Int(game.Settings.Get("left_fire", 0L));
            sp.ShowTab(SettingsTourRules.HUD_PAGE);
            yield return Wait(SettingsTourRules.HUD_S);
            GDict lay = HudLayout.Current(game.HudLayout);
            if (lay.Get(SettingsTourRules.MOVED_WIDGET) is GDict fire)
            {
                fire["x"] = SettingsTourRules.MOVED_X;
                fire["y"] = SettingsTourRules.MOVED_Y;
                fire["a"] = SettingsTourRules.MOVED_ANCHOR;
                fire["s"] = SettingsTourRules.MOVED_S;
            }
            game.Settings["left_fire"] = SettingsTourRules.LEFT_FIRE_OFF;
            game.HudLayout = HudLayout.ToSave(lay);
            yield return Wait(SettingsTourRules.SAVED_S);
            Check(sp.HudTile != null && ReferenceEquals(sp.HudSeen, game.HudLayout), SettingsTourRules.HUD_FOLLOWS);
            yield return Shot(SettingsTourRules.HUD_MOVED_SHOT);
            game.HudLayout = savedLayout;
            game.Settings["left_fire"] = savedLeft;
            sp.ShowTab(SettingsTourRules.CONTROLS_PAGE);
            sp.Select(SettingsTourRules.LAST_ROW);
            yield return Wait(SettingsTourRules.LAST_S);
            yield return Shot(SettingsTourRules.JOYSTICK_SHOT);
            sp.ClosePanel();
            yield return Wait(SettingsTourRules.CLOSE_S);
            at.LogLine(SettingsTourRules.DoneLine(fails));
            yield return Gave(fails);
        }

        /// <summary>The lobby on the screen once its scene is the active one and its screen is built, else null.</summary>
        static LobbyScreen ShownLobby()
        {
            Scene s = SceneManager.GetActiveScene();
            if (!s.IsValid() || !s.isLoaded || s.name != SceneNames.Lobby)
                return null;
            LobbyEntry entry = AutoTour.Find<LobbyEntry>();
            return entry != null && entry.View != null && entry.View.panel != null ? entry.View : null;
        }

        /// <summary>
        /// sp._body.find_children("*", "Control", true, false) that are is_visible_in_tree(): their global rect's right
        /// edges (UI Toolkit's worldBound, in the canvas the screens are laid out in).
        /// </summary>
        static List<double> RightEdges(VisualElement body)
        {
            var edges = new List<double>();
            if (body == null)
                return edges;
            foreach (VisualElement e in body.Query<VisualElement>().ToList())
            {
                if (e == body || !Shown(e))
                    continue;
                Rect r = e.worldBound;
                if (!float.IsNaN(r.xMax))
                    edges.Add(r.xMax);
            }
            return edges;
        }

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

        /// <summary>sp.get_viewport_rect().size: the canvas the panel is laid out in.</summary>
        static Vector2 Canvas(VisualElement e)
        {
            Rect r = e?.panel?.visualTree.layout ?? new Rect(0f, 0f, float.NaN, float.NaN);
            if (!float.IsNaN(r.width) && r.width > 0f && r.height > 0f)
                return r.size;
            return AutoTour.ViewSize();
        }

        // ------------------------------------------------------------------ the tour's helpers

        /// <summary>_check(ok, what, at).</summary>
        void Check(bool ok, string what)
        {
            if (!ok)
                fails++;
            at.LogLine(SettingsTourRules.CheckLine(ok, what));
        }

        /// <summary>at.shot(name); without a renderer one line says no PNG is saved (once).</summary>
        IEnumerator Shot(string shotName)
        {
            if (NoRenderer)
            {
                if (!noRendererSaid)
                {
                    noRendererSaid = true;
                    at.LogLine(SettingsTourRules.NO_RENDERER);
                }
                yield break;
            }
            yield return at.Shot(shotName);
        }

        /// <summary>at.wait(sec): real time, at least one frame.</summary>
        static IEnumerator Wait(double sec)
        {
            double left = sec;
            do
            {
                yield return null;
                left -= Time.unscaledDeltaTime;
            }
            while (left > 0.0);
        }
    }
}
