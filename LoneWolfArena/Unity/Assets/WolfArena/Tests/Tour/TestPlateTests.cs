// The test plate's place (App/DebugOverlay: a test build's line with the frame rate and the server's answer; the Godot
// game has none): nothing a player reads, taps or looks at is where it is drawn, on every screen a test build shows it
// over: the login, LOADING, the lobby and its pages, SETTINGS, the pause menu, the HUD editor, the match and the results.
// Each screen is the app's own, built as its scene builds it, on Godot's 16:9 window, the narrowest canvas the checks of
// the HUD have (run_tests.gd _test_hud_touch_areas), and on the widest one. A run of the harness (AutoTour: the app
// started as an automated run, no live server, nothing kept) under its verdict. PlayMode.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Net;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;
using LobbyScreen = WolfArena.UI.Lobby;
using Object = UnityEngine.Object;

namespace WolfArena.Tour.Tests
{
    public class TestPlateTests
    {
        const int TourMs = 600000;

        AutoTour at;
        string shots;

        [SetUp]
        public void Prepare()
        {
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-testplate-" + Guid.NewGuid().ToString("N"));
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            if (Directory.Exists(shots))
                Directory.Delete(shots, true);
        }

        [UnityTest, Timeout(TourMs)]
        public IEnumerator NothingOfTheGameIsWhereTheTestPlateIsDrawn()
        {
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + TestPlateTour.SCRIPT, shots);
            yield return at.Run();
            string log = at.OutputText;
            Assert.That(at.LogLines.Count(l => l.StartsWith("FAIL ", StringComparison.Ordinal)), Is.Zero, log);
            Assert.That(at.LogLines, Has.Member(TestPlateTour.Done(TestPlateTour.STOPS * TestPlateTour.CANVASES.Length, 0)), log);
            Assert.That(at.ExitCode, Is.Zero, log);
        }
    }

    /// <summary>The walk over the screens (the file's head). A stop is one screen; a line "FAIL ..." names what lies under
    /// the plate there.</summary>
    [GodotScript(SCRIPT)]
    public sealed class TestPlateTour : ScriptTour
    {
        /// <summary>The harness finds a tour by a path of Godot's tests; this one is the port's own, with no script there.</summary>
        public const string SCRIPT = "res://tests/unity_test_plate.gd";

        public static readonly Vector2Int[] CANVASES = { new Vector2Int(1280, 720), new Vector2Int(1760, 720) };

        /// <summary>The stops on one canvas, a page's own tabs not counted (a screen that no longer opens is a FAIL).</summary>
        public static readonly int STOPS = 25 + SettingsPanel.TABS.Count;

        /// <summary>The longest the plate says: a first frame that took a second, and an answer that was an error.</summary>
        const string FPS = "120 FPS  1000.0 ms";
        static readonly string PARTS = DebugOverlay.PartsText(1000.0, 1000.0, "EXTREME");
        static readonly StatusResult ANSWER = new StatusResult(false, 503, 8000, "");

        /// <summary>An online match's network numbers in the server line's place, on two lines, as the build for tests with
        /// two phones shows them.</summary>
        const string TWO_LINES = "ping 238 ms  tick 123456 60/s\nsnap 30/s  lost 100  late 100";

        /// <summary>Friends enough to fill every list of them down to its end, and the one to chat with.</summary>
        const int FRIENDS = 20;
        static string FriendId(int i) => i.ToString("x32", CultureInfo.InvariantCulture);

        AutoTour at;
        DebugOverlay overlay;
        Vector2 size;
        PanelSettings settings;
        VisualElement root;
        LobbyScreen lobby;
        Action<double> frame;           // the shown screen's own work of a frame
        int stops, fails;

        public static string Done(int stops, int fails) => "TEST PLATE DONE stops=" + stops.ToString(CultureInfo.InvariantCulture)
            + " fails=" + fails.ToString(CultureInfo.InvariantCulture);

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            overlay = DebugOverlay.Instance;
            overlay.ShowStatus(ANSWER);
            at.Game.Profile["name_set"] = true;             // (no name asked for over the lobby)
            for (int i = 1; i <= FRIENDS; i++)
                at.Game.AddFriend(FriendId(i), "WOLF " + i.ToString(CultureInfo.InvariantCulture));
            Loading.HoldForTest = true;
            try
            {
                foreach (Vector2Int c in CANVASES)
                    yield return Walk(c);
            }
            finally
            {
                Loading.HoldForTest = false;
            }
            at.LogLine(Done(stops, fails));
            yield return Gave(fails);
        }

        /// <summary>Every screen on a canvas of `c`, one screen pixel to a canvas pixel: a UI document that draws into a
        /// texture of that size, in an empty scene; the match's HUD, which is drawn by numbers, at the end.</summary>
        IEnumerator Walk(Vector2Int c)
        {
            size = c;
            yield return AutoTour.ClearStage("Test plate");
            var host = new GameObject("Test plate");
            RenderTexture screen = UiCompositor.MakeTarget(c.x, c.y);
            settings = UiRoot.MakePanelSettings();
            settings.targetTexture = screen;
            UIDocument doc = UiRoot.Create(host.transform);
            doc.panelSettings = settings;
            root = doc.rootVisualElement;
            try
            {
                yield return Login();
                yield return LoadingScreen();
                yield return LobbyAndItsPages();
                yield return PauseMenuAndHudEditor(host.transform);
                yield return Results();
            }
            finally
            {
                Object.Destroy(host);
                Object.Destroy(settings);
                screen.Release();
                Object.Destroy(screen);
            }
            yield return Match();
        }

        // ------------------------------------------------------------------ the screens

        IEnumerator Login()
        {
            var login = new Login();
            root.Add(login);
            login.Ready(size);
            frame = login.Process;
            yield return Stop("the login");
            login.OpenDoc("TERMS OF USE", new List<(string, string)> { ("1. THE GAME", string.Concat(Enumerable.Repeat("These are its rules. ", 200))) });
            yield return Stop("the login's terms");
            login.RemoveFromHierarchy();
        }

        IEnumerator LoadingScreen()
        {
            var loading = new Loading();
            root.Add(loading);
            loading.Ready(new BootLoads(), size);
            frame = loading.Process;
            yield return Stop("LOADING");
            loading.RemoveFromHierarchy();
            var match = new Loading { Mode = "match" };
            root.Add(match);
            match.Ready(null, size);
            frame = null;                                   // (its own would start the match)
            yield return Stop("a match's LOADING");
            match.RemoveFromHierarchy();
        }

        IEnumerator LobbyAndItsPages()
        {
            lobby = new LobbyScreen();
            root.Add(lobby);
            lobby.Ready(size);
            frame = lobby.Process;
            yield return Stop("the lobby");
            yield return Page("the chat", () => SocialHooks.OpenChat(FriendId(1), "WOLF 1"));
            yield return Page("the chat's quick words", () =>
            {
                SocialHooks.OpenChat(FriendId(1), "WOLF 1");
                Press("ChatQuickButton");
            });
            yield return Page("the friends' panel", () => SocialHooks.OpenPanel("friends"));
            yield return Page("the name editor", () => lobby.Dialogs.EditName());
            yield return Page("SELECT MODE", () => Press("ModeCard"));
            yield return Page("a mode's help", () =>
            {
                Press("ModeCard");
                Press("Help_training");
            });
            yield return Page("the TEAM box", () => Press("SizeBoxButton"));
            yield return Page("PROFILE", lobby.OpenProfile);
            yield return Page("FRIENDS", () => lobby.OpenFriends("friends"));
            yield return Page("CUSTOM ROOM", () => lobby.OpenFriends("rooms"));
            yield return Page("COINS", () => lobby.OpenCoins());
            yield return Page("WARDROBE", lobby.OpenWardrobe);
            lobby.GoBack();
            yield return Stop("the quit question");
            lobby.GoBack();
            lobby.OpenSettings();
            SettingsPanel panel = lobby.FindSettings();
            for (int i = 0; i < SettingsPanel.TABS.Count; i++)
            {
                panel.ShowTab(i);
                yield return Stop("SETTINGS, " + SettingsPanel.TABS[i]);
            }
            panel.OpenHelp();
            yield return Stop("HOW TO PLAY");
            lobby.RemoveFromHierarchy();
            lobby = null;
        }

        IEnumerator PauseMenuAndHudEditor(Transform owner)
        {
            var pause = new PauseMenu();
            root.Add(pause);
            pause.Ready(size, () => new PauseMenu.QuitState("training", false, false, true), null, null);
            frame = pause.Process;
            yield return Stop("the pause menu");
            pause.RemoveFromHierarchy();
            frame = null;
            var editor = new HudEditor();
            root.Add(editor);
            editor.Ready(size, owner);
            foreach (UIDocument own in owner.GetComponentsInChildren<UIDocument>())
                own.panelSettings = settings;               // (its panel has a document of its own, over the HUD's)
            yield return Stop("the HUD editor");
            editor.RemoveFromHierarchy();
        }

        IEnumerator Results()
        {
            foreach (string kind in new[] { "victory", "online" })
            {
                GDict r = MenusRules.Sample(kind, m => at.Game.ModeName(m), "AK");
                var results = new ResultsScreen { Scoreboard = () => MenusRules.ScoreRows(r) };
                root.Add(results);
                results.Setup(r, null, size);
                frame = results.Process;
                yield return Stop("the results, " + kind);
                results.ShowPage(2);
                yield return Stop("the results' tables, " + kind);
                results.RemoveFromHierarchy();
            }
        }

        /// <summary>The match: what the HUD draws in a running one on a canvas of `size`, and every widget the player can have
        /// on it, at its first place. An online match's two lines are free there as well.</summary>
        IEnumerator Match()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            yield return at.Wait(1.0);
            HUD hud = AutoTour.Find<HUD>();
            Check(hud != null, "the match has its HUD");
            if (hud == null)
                yield break;
            var drawn = new RecordingCanvas(new FontMetrics(Services.Get<IUiFonts>())) { Size = size };
            hud.Size = size;
            hud.DrawOn(drawn);
            List<(string, Rect)> on = Drawn(drawn, size);
            Check(on.Count > 20, "the HUD draws its widgets (" + on.Count + ")");
            GDict layout = HudLayout.Resolve(new GDict());
            var vs = new GVec2(size.x, size.y);
            foreach (string id in HudLayout.DEFAULTS.Keys())
            {
                GRect2 r = HudLayout.HitRect(id, (GDict)layout[id], vs);
                on.Add((id, new Rect(r.position.x, r.position.y, r.size.x, r.size.y)));
            }
            Clear("the match", PlateOn(FPS, null), on);
            Clear("an online match", PlateOn(FPS, TWO_LINES), on);
        }

        // ------------------------------------------------------------------ a stop

        /// <summary>A page over the lobby, opened, looked at with each of its own tabs, and closed with Android back.</summary>
        IEnumerator Page(string name, Action open)
        {
            int before = root.Query<VisualElement>().ToList().Count;
            open();
            yield return Stop(name);
            Check(root.Query<VisualElement>().ToList().Count != before, name + " opens");
            foreach (string tab in root.Query<UiButton>().ToList().Select(b => b.name).Where(IsTab).ToList())
            {
                UiButton b = root.Q<UiButton>(tab);
                if (b == null || b.Disabled || !Shown(b))
                    continue;
                b.EmitPressed();
                yield return Stop(name + ", " + tab, false);
            }
            bool asked = false;
            for (int i = 0; i < 8 && !asked; i++)
            {
                lobby.GoBack();                             // (with nothing left open, back asks whether to quit)
                yield return Frames(0.2);
                asked = lobby.Q("QuitDialog") != null;
            }
            Check(asked, name + " closes with back");
            lobby.GoBack();
            yield return Frames(0.2);
        }

        static bool IsTab(string name) => !string.IsNullOrEmpty(name) && name.Contains("Tab_");

        void Press(string name)
        {
            UiButton b = lobby.Q<UiButton>(name);
            Check(b != null, "the lobby has its " + name);
            b?.EmitPressed();
        }

        /// <summary>The screen as it stands once its way in is over, and what of it is under the plate.</summary>
        IEnumerator Stop(string name, bool counted = true)
        {
            yield return Frames(0.4);
            if (counted)
                stops++;
            var on = new List<(string, Rect)>();
            Seen(root.panel.visualTree, new Rect(Vector2.zero, size), on);
            Check(on.Count > 0, name + " shows something");
            Clear(name, PlateOn(FPS, null), on);
        }

        IEnumerator Frames(double seconds)
        {
            double left = seconds;
            do
            {
                frame?.Invoke(Time.unscaledDeltaTime);
                yield return null;
                left -= Time.unscaledDeltaTime;
            }
            while (left > 0.0);
        }

        void Clear(string name, Rect plate, List<(string what, Rect at)> on)
        {
            foreach ((string what, Rect at) o in on)
                Check(!o.at.Overlaps(plate), name + " at " + size.x + " x " + size.y + ": the plate " + Text(plate) + " lies over " + o.what + " " + Text(o.at));
        }

        void Check(bool ok, string what)
        {
            if (ok)
                return;
            fails++;
            at.LogLine("FAIL  " + what);
        }

        static string Text(Rect r) => string.Format(CultureInfo.InvariantCulture, "({0:0}..{1:0}, {2:0}..{3:0})", r.xMin, r.xMax, r.yMin, r.yMax);

        // ------------------------------------------------------------------ where the plate is, and what is where

        /// <summary>The plate with these lines on a canvas of `size` (y down from the top, as the UI's own places): its size
        /// is the most it is on a phone of 720, 1080 or 1440 lines (a text is measured in whole pixels), its place its
        /// corner's.</summary>
        Rect PlateOn(string fps, string server)
        {
            var plate = (RectTransform)overlay.FpsLabel.transform.parent;
            overlay.FpsLabel.text = fps;
            overlay.PartsLabel.text = PARTS;
            overlay.NetLabel.text = server ?? "";
            Vector2 most = Vector2.zero;
            foreach (float k in new[] { 1f, 1.5f, 2f })
            {
                overlay.Canvas.scaleFactor = k;
                overlay.Fit(DebugOverlay.Room(size.x));
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(plate);
                most = Vector2.Max(most, plate.rect.size);
            }
            overlay.NetLabel.text = "";
            Vector2 min = Vector2.Scale(plate.anchorMin, size) + plate.anchoredPosition - Vector2.Scale(plate.pivot, most);
            return new Rect(min.x, size.y - min.y - most.y, most.x, most.y);
        }

        static bool Shown(VisualElement e) => e.resolvedStyle.display != DisplayStyle.None && e.resolvedStyle.visibility == Visibility.Visible;

        /// <summary>What a player reads, taps or looks at under `e`: every text, button, field, icon and drawing, as the part
        /// of it that is seen (`clip`: what its parents leave of it). A ground (more than half the screen: a page's
        /// backdrop, a shade, the key art) is none of these.</summary>
        void Seen(VisualElement e, Rect clip, List<(string, Rect)> into)
        {
            if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.opacity <= 0f)
                return;
            Rect at = e.worldBound;
            if (e.resolvedStyle.visibility == Visibility.Visible && IsContent(e))
            {
                Rect seen = Cut(at, clip);
                if (seen.width > 0.5f && seen.height > 0.5f && seen.width * seen.height < 0.5f * size.x * size.y)
                    into.Add((Name(e), seen));
            }
            if (e.style.overflow.value == Overflow.Hidden || e.name == "unity-content-viewport")
                clip = Cut(at, clip);
            for (int i = 0; i < e.hierarchy.childCount; i++)
                Seen(e.hierarchy[i], clip, into);
        }

        static bool IsContent(VisualElement e) => e is UiButton || e is Canvas2D || e is Image || e.focusable
            || e is TextElement t && !string.IsNullOrWhiteSpace(t.text)
            || e.resolvedStyle.backgroundImage.texture != null || e.resolvedStyle.backgroundImage.sprite != null;

        static string Name(VisualElement e)
        {
            string text = e is TextElement t && !string.IsNullOrEmpty(t.text) ? " \"" + t.text.Replace('\n', ' ') + "\"" : "";
            VisualElement named = e;
            while (named != null && string.IsNullOrEmpty(named.name))
                named = named.parent;
            return e.GetType().Name + " " + (named != null ? named.name : "") + text;
        }

        static Rect Cut(Rect a, Rect b)
        {
            float x = Mathf.Max(a.xMin, b.xMin), y = Mathf.Max(a.yMin, b.yMin);
            return new Rect(x, y, Mathf.Max(Mathf.Min(a.xMax, b.xMax) - x, 0f), Mathf.Max(Mathf.Min(a.yMax, b.yMax) - y, 0f));
        }

        /// <summary>The places of what a canvas drew (Godot's calls by name), but for what covers half the screen (a flash,
        /// a shade).</summary>
        static List<(string, Rect)> Drawn(RecordingCanvas canvas, Vector2 size)
        {
            var all = new List<(string, Rect)>();
            Transform2D now = Transform2D.Identity;
            foreach (CanvasCall c in canvas.Calls)
            {
                string what = c.Op;
                Vector2[] points = null;
                switch (c.Op)
                {
                    case "reset_transform":
                        now = Transform2D.Identity;
                        continue;
                    case "draw_set_transform":
                        now = new Transform2D((float)c["rotation"], (Vector2)c["scale"], 0f, (Vector2)c["position"]);
                        continue;
                    case "draw_set_transform_matrix":
                        now = (Transform2D)c["xform"];
                        continue;
                    case "draw_rect":
                    case "draw_texture_rect":
                    case "draw_texture_rect_region":
                        points = Corners((Rect)c["rect"]);
                        break;
                    case "draw_circle":
                    case "draw_arc":
                        Vector2 m = (Vector2)c[c.Op == "draw_circle" ? "position" : "center"];
                        float r = (float)c["radius"];
                        points = Corners(new Rect(m.x - r, m.y - r, 2f * r, 2f * r));
                        break;
                    case "draw_line":
                        points = new[] { (Vector2)c["from"], (Vector2)c["to"] };
                        break;
                    case "draw_string":
                        points = Corners(OfText(canvas, c));
                        what += " \"" + c["text"] + "\"";
                        break;
                    case "draw_string_outline":
                        continue;                   // (its text is a draw_string too)
                    default:
                        points = (Vector2[])c["points"];
                        break;
                }
                if (points == null || points.Length == 0)
                    continue;
                Vector2 lo = now.Xform(points[0]), hi = lo;
                foreach (Vector2 p in points)
                {
                    lo = Vector2.Min(lo, now.Xform(p));
                    hi = Vector2.Max(hi, now.Xform(p));
                }
                Rect at = Cut(new Rect(lo, hi - lo), new Rect(Vector2.zero, size));
                if (at.width * at.height < 0.5f * size.x * size.y && (at.width > 0f || at.height > 0f))
                    all.Add((what, at));
            }
            return all;
        }

        static Vector2[] Corners(Rect r) => new[] { r.min, new Vector2(r.xMax, r.yMin), r.max, new Vector2(r.xMin, r.yMax) };

        static Rect OfText(RecordingCanvas canvas, CanvasCall c)
        {
            string kind = (string)c["font"], text = (string)c["text"];
            int fontSize = (int)c["font_size"];
            Vector2 pos = (Vector2)c["pos"];
            float w = canvas.StringWidth(kind, text, fontSize), room = (float)c["width"];
            float x = pos.x + (room > w ? (HAlign)(int)c["alignment"] == HAlign.Center ? (room - w) / 2f : (HAlign)(int)c["alignment"] == HAlign.Right ? room - w : 0f : 0f);
            float up = canvas.FontAscent(kind, fontSize);
            return new Rect(x, pos.y - up, w, up + canvas.FontDescent(kind, fontSize));
        }
    }
}
