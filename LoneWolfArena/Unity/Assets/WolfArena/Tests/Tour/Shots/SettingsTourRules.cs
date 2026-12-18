// sp-fixnow R6-2 (the audit's S18: shot pairs as test code for the integration pass): tests/shots_settings.gd (pin
// 524c5cd, its last commit 3935ea0f), the SETTINGS tour, its engine-free half: the pages in the tour's order, the pages
// it also shows scrolled to their end, its PNG names (set_<page>_<tab>, the names tools/qa/capture.sh's script tours
// give, so each pairs with Godot's own PNG of that name), the player's own HUD layout it saves while the HUD page shows,
// its lines and its verdict. SettingsTour runs the tour (the engine side); ShotToursRulesTests check this. It needs
// WolfArena.Core only (it builds under dotnet too: Dotnet/WolfArena.Tour.Tests).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class SettingsTourRules
    {
        /// <summary>The Godot script the tour ports (--autotest=script:res://tests/shots_settings.gd).</summary>
        public const string SCRIPT = "res://tests/shots_settings.gd";

        /// <summary>SettingsPanel.TABS as the tour names them (the page's index: its name). The tour reads the panel's
        /// own TABS; this copy names the PNGs here and is held to TABS by the PlayMode test.</summary>
        public static readonly ReadOnlyCollection<string> TABS = Array.AsReadOnly(new[]
        {
            "DISPLAY", "SENSITIVITY", "CONTROLS", "SOUND", "ONLINE", "ACCOUNT", "HUD", "VIBRATION", "INFORMATION",
        });

        /// <summary>The pages in the tour's order: HUD, CONTROLS, SENSITIVITY, VIBRATION, INFORMATION, DISPLAY, SOUND,
        /// ONLINE, ACCOUNT (the lobby's settings open on IN-MATCH > HUD).</summary>
        public static readonly ReadOnlyCollection<int> PAGES = Array.AsReadOnly(new[] { 6, 2, 1, 7, 8, 0, 3, 4, 5 });

        /// <summary>The long pages also shown scrolled to their end (CONTROLS with freelook_button selected there).</summary>
        public static readonly ReadOnlyCollection<int> LONG_PAGES = Array.AsReadOnly(new[] { 2, 0, 4 });

        /// <summary>SettingsPanel.PREVIEW_TABS (SENSITIVITY, CONTROLS, INFORMATION): the picture of the selected row.</summary>
        public static readonly ReadOnlyCollection<int> PREVIEW_PAGES = Array.AsReadOnly(new[] { 1, 2, 8 });

        public const int HUD_PAGE = 6;
        public const int CONTROLS_PAGE = 2;

        /// <summary>The CONTROLS rows the tour selects: freelook_button on the page's end, then joystick.</summary>
        public const string MORE_ROW = "freelook_button";
        public const string LAST_ROW = "joystick";

        /// <summary>The player's own layout the HUD page must draw: FIRE moved to the bottom middle and made smaller
        /// (fire_r: x 0.5, y 0.82, anchor "c", size 0.18), and the left fire button off (left_fire HUD.LEFT_FIRE_OFF).</summary>
        public const string MOVED_WIDGET = "fire_r";
        public const double MOVED_X = 0.5, MOVED_Y = 0.82, MOVED_S = 0.18;
        public const string MOVED_ANCHOR = "c";
        public const long LEFT_FIRE_OFF = 2;

        /// <summary>at.wait: 1.5 s before the lobby's settings open, 0.6 after; 0.5 after each page, 0.4 after a scroll,
        /// 0.3 after a selection; 0.3 after the HUD page, 0.4 after the layout's save and after joystick; 0.3 after the
        /// panel closes.</summary>
        public const double START_S = 1.5, OPEN_S = 0.6, PAGE_S = 0.5, SCROLL_S = 0.4, SELECT_S = 0.3, HUD_S = 0.3,
            SAVED_S = 0.4, LAST_S = 0.4, CLOSE_S = 0.3;

        /// <summary>_scroll.scroll_vertical = 100000: the page's end.</summary>
        public const float SCROLL_END = 100000f;

        /// <summary>"set_%d_%s": page `page`, its tab's name in lower case (String.to_lower: GStr.ToLower).</summary>
        public static string PageShot(int page, string tab) => GStr.Format("set_%d_%s", (long)page, GStr.ToLower(tab ?? ""));

        /// <summary>"set_%d_%s_more": a long page scrolled to its end.</summary>
        public static string MoreShot(int page, string tab) => PageShot(page, tab) + "_more";

        public const string HUD_MOVED_SHOT = "set_6_hud_moved";
        public const string JOYSTICK_SHOT = "set_2_controls_joystick";

        /// <summary>Every PNG the tour saves, in the order it saves them.</summary>
        public static readonly ReadOnlyCollection<string> SHOTS = Array.AsReadOnly(BuildShots());

        static string[] BuildShots()
        {
            var s = new List<string>();
            foreach (int page in PAGES)
            {
                s.Add(PageShot(page, TABS[page]));
                if (LONG_PAGES.Contains(page))
                    s.Add(MoreShot(page, TABS[page]));
            }
            s.Add(HUD_MOVED_SHOT);
            s.Add(JOYSTICK_SHOT);
            return s.ToArray();
        }

        // ------------------------------------------------------------------ the lines

        /// <summary>_check's line: "ok   &lt;what&gt;" or "FAIL &lt;what&gt;".</summary>
        public static string CheckLine(bool ok, string what) => (ok ? "ok   " : "FAIL ") + (what ?? "");

        public const string DONE_PREFIX = "SETTINGS TOUR fails=";

        /// <summary>The last line: "SETTINGS TOUR fails=%d".</summary>
        public static string DoneLine(long fails) => GStr.Format("SETTINGS TOUR fails=%d", fails);

        /// <summary>The run's line when there is no renderer (the Editor under -nographics): no PNG, the checks run.</summary>
        public const string NO_RENDERER = "settings: no renderer: no PNG is saved, the checks run";

        // the checks' words, as shots_settings.gd writes them (%s: the tab's name in lower case)
        public const string OPENS = "the settings open";
        public static string NothingPastTheEdge(string tab) => GStr.Format("%s: nothing runs past the right edge", GStr.ToLower(tab ?? ""));
        public static string PictureOfTheRow(string tab) => GStr.Format("%s: the picture of the selected row", GStr.ToLower(tab ?? ""));
        public const string HUD_FOLLOWS = "hud: the picture follows the saved layout";

        /// <summary>The check's count on a run that reaches its end: the opening, one edge check a page, one picture check
        /// a preview page, the HUD layout's.</summary>
        public static int Checks => 1 + PAGES.Count + PREVIEW_PAGES.Count + 1;

        /// <summary>
        /// "Nothing runs past the right edge": the right edges (global rect end.x) of a page's shown controls, against the
        /// screen's width `width`: true when one passes it by more than a pixel (wide).
        /// </summary>
        public static bool Wide(IEnumerable<double> rightEdges, double width)
        {
            foreach (double x in rightEdges ?? Array.Empty<double>())
                if (x > width + 1.0)
                    return true;
            return false;
        }
    }
}
