// sp-fixnow R6-2 (the audit's S18: shot pairs as test code for the integration pass): tests/shots_results.gd (pin
// 524c5cd, its last commit ed20d823), the RESULTS tour as a script tour: both pages of a win, a loss, a draw, a SQUAD
// result, an online win with REMATCH and one whose opponent left, each in an empty scene over the key art with a stub
// scoreboard (MenusResultsHost, as tests/shots_menus.gd's results), with its checks on the way: page 1 shows the
// character (the results screen's ModelHeroView: the player's CharacterModel, R6-2 item 6), the title, the plate and
// CONTINUE (no LOBBY); a real tap on CONTINUE opens page 2 (the side names, the tables, LOBBY); Android back there goes
// back to page 1. Its PNGs keep the Godot tour's names (ResultsTourRules.SHOTS: res_<kind>_1, res_<kind>_2), so the
// integration pass pairs each with Godot's: tools/qa/capture.sh <dir> 1280x720 script:res://tests/shots_results.gd.
// Returns 1 when a check failed, else 0 (as the Godot tour); its last line "RESULTS TOUR DONE fails=<n>". Without a
// renderer (the Editor under -nographics) no PNG is saved, the port's results screen makes no character model, and the
// character check holds the hero's kind and its box instead (a line says so). LW_AUTOTEST=
// script:res://tests/shots_results.gd, or the PlayMode test ShotToursTests.TheResultsTourPasses.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    [GodotScript(ResultsTourRules.SCRIPT)]
    public sealed class ResultsTour : ScriptTour
    {
        AutoTour at;
        GameState game;
        int fails;
        bool noRendererSaid;
        bool noHeroSaid;

        /// <summary>The results screen Stage put up last, and the empty scene it is in.</summary>
        ResultsScreen results;
        Scene stage;

        /// <summary>The empty scenes made so far (their names are kept apart).</summary>
        static int stages;

        static bool NoRenderer => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            game = at.Game;
            string savedName = GV.Str(game.Profile.Get("name", "PLAYER"));
            game.Profile["name"] = ResultsTourRules.PLAYER;
            string weapon = Weapons.DEFS[Weapons.DEFAULT_PICK].Name;
            foreach (string kind in ResultsTourRules.KINDS)
            {
                yield return Stage(ResultsTourRules.Sample(kind, m => game.ModeName(m), weapon));
                ResultsScreen rs = results;
                Scene shown = stage;
                yield return Wait(ResultsTourRules.INTRO_S);
                rs?.ShowTheEnd();                 // (a slow machine's pictures: the page's own clock counts no more than 0.1 s for each)
                Check(rs != null && rs.Page == 1 && Visible(rs.Find("Page1")) && !Visible(rs.Find("Page2")),
                    ResultsTourRules.OnPage1(kind));
                Check(HasCharacter(rs) && rs.Find("HeroPlate") != null, ResultsTourRules.HeroAndPlate(kind));
                VisualElement go = rs?.Find("Continue");
                Check(go != null && Visible(go) && rs.Find("Lobby") is VisualElement lobby1 && !Visible(lobby1),
                    ResultsTourRules.ContinueNoLobby(kind));
                yield return Shot(ResultsTourRules.PageShot(kind, 1));
                yield return Tap(go);
                yield return Wait(ResultsTourRules.TURN_S);
                Check(rs != null && rs.Page == 2 && rs.Find("Lobby") is VisualElement lobby2 && Visible(lobby2),
                    ResultsTourRules.ContinueOpens(kind));
                string s0 = LabelText(rs, "SideName_0");
                string s1 = LabelText(rs, "SideName_1");
                bool team = GV.Truthy(rs?.Result.Get("team", false));        // (not as the script: one against one has the two players' names)
                Check(!string.Equals(s0, s1, StringComparison.Ordinal) && (team ? IsSideName(s0) && IsSideName(s1)
                    : s0 == ResultsTourRules.PLAYER && s1 == GStr.ToUpper(GV.Str(rs?.Result.Get("enemy", "")))), ResultsTourRules.TwoSides(kind, s0, s1));
                yield return Shot(ResultsTourRules.PageShot(kind, 2));
                rs?.GoBack();                     // rs.notification(NOTIFICATION_WM_GO_BACK_REQUEST)
                yield return Wait(ResultsTourRules.BACK_S);
                Check(rs != null && rs.Page == 1 && SceneManager.GetActiveScene() == shown, ResultsTourRules.BackToPage1(kind));
            }
            game.Profile["name"] = savedName;
            at.LogLine(ResultsTourRules.DoneLine(fails));
            yield return Gave(ResultsTourRules.Verdict(fails));
        }

        /// <summary>
        /// _scene(r): an empty scene (the one on the screen, every other unloaded: change_scene_to_node) named
        /// ResultsTest, with the key art and a stub scoreboard (ResultsTourRules.ScoreRows), then, STAGE_S later, the
        /// results screen on top, set up with `r` and no arena behind (into `results`).
        /// </summary>
        IEnumerator Stage(GDict r)
        {
            Time.timeScale = 1f;
            stages += 1;
            stage = SceneManager.CreateScene(ResultsTourRules.STAGE + " tour " + stages.ToString(CultureInfo.InvariantCulture));
            SceneManager.SetActiveScene(stage);
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s != stage && s.isLoaded)
                    others.Add(s);
            }
            foreach (Scene s in others)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(s);
                if (unload != null)
                    yield return unload;
            }
            var root = new GameObject(ResultsTourRules.STAGE);
            MenusResultsHost host = root.AddComponent<MenusResultsHost>();
            host.Build(UiKit.Texture(ResultsTourRules.ART));
            yield return Wait(ResultsTourRules.STAGE_S);
            results = host.Show(r, ResultsTourRules.ScoreRows(r));
        }

        /// <summary>rs.find_child("HeroModel") is CharacterModel: page 1's hero is the character model's view and it made
        /// the player's CharacterModel. Without a renderer the view makes no model (a line says so, once): its kind and
        /// its box then.</summary>
        bool HasCharacter(ResultsScreen rs)
        {
            if (rs == null || rs.Find("HeroView") == null || !(rs.Hero is ModelHeroView view))
                return false;
            if (!NoRenderer)
                return view.Model != null;
            if (!noHeroSaid)
            {
                noHeroSaid = true;
                at.LogLine(ResultsTourRules.NO_RENDERER_HERO);
            }
            return true;
        }

        static bool IsSideName(string s)
        {
            foreach (string n in ResultsRules.SIDE_NAMES)
                if (string.Equals(n, s, StringComparison.Ordinal))
                    return true;
            return false;
        }

        // ------------------------------------------------------------------ the tour's helpers

        /// <summary>_check(ok, what).</summary>
        void Check(bool ok, string what)
        {
            if (!ok)
                fails++;
            at.LogLine(ResultsTourRules.CheckLine(ok, what));
        }

        /// <summary>at.shot(name); without a renderer one line says no PNG is saved (once).</summary>
        IEnumerator Shot(string shotName)
        {
            if (NoRenderer)
            {
                if (!noRendererSaid)
                {
                    noRendererSaid = true;
                    at.LogLine(ResultsTourRules.NO_RENDERER);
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

        /// <summary>_tap(c): a finger down at the control's middle (window pixels), 0.08 s, up, then 0.12 s; FAIL "tap
        /// target exists" without one.</summary>
        IEnumerator Tap(VisualElement c)
        {
            if (c == null || c.panel == null || float.IsNaN(c.worldBound.width))
            {
                Check(false, "tap target exists");
                yield break;
            }
            Vector2 w = at.Win(c.worldBound.center);
            at.Touch(0, w, true);
            yield return Wait(0.08);
            at.Touch(0, w, false);
            yield return Wait(0.12);
        }

        /// <summary>Godot's `visible` (the node's own flag).</summary>
        static bool Visible(VisualElement e) => e != null && UiLayout.IsVisible(e);

        /// <summary>(rs.find_child(name) as Label).text ("" when there is none).</summary>
        static string LabelText(ResultsScreen rs, string labelName) => rs?.Find(labelName) is Label l ? l.text ?? "" : "";
    }
}
