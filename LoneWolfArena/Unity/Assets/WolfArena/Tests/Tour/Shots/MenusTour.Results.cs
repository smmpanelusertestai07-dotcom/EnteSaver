// The tours lane (STEP 2): the MENUS tour's results (tests/shots_menus.gd main 8dca1cd, run()'s last part, _sample,
// _results_scene): the results of each kind (win, defeat, draw, invalid, online) in an empty scene whose stub
// scoreboard stands in for the arena (MenusResultsHost; the key art behind), with the opponent's row; LOBBY, back on the
// results and PLAY AGAIN; the honours.
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public sealed partial class MenusTour
    {
        /// <summary>The results screen _results_scene put up last.</summary>
        ResultsScreen results;

        /// <summary>The empty scenes made so far (their names are kept apart).</summary>
        static int stages;

        IEnumerator TourResults()
        {
            foreach (string kind in MenusRules.KINDS)
            {
                GDict r = Sample(kind);
                yield return ResultsScene(r);
                ResultsScreen rs = results;
                yield return Settle(2.8);
                yield return Shot(MenusRules.ResultsShot(kind));
                string mode = GV.Str(r.Get("mode", ""));
                Check(FindLabel(rs, mode) != null, GStr.Format("the results name the mode %s (%s)", mode, kind));
                // Page 2 (the tables, EnemyRow among them): CONTINUE turns to it (results in two pages).
                yield return Tap(rs?.Find("Continue"));
                yield return Settle(0.5);
                Check(rs != null && rs.Page == 2, GStr.Format("CONTINUE turns the results to their tables (%s)", kind));
                yield return Shot(MenusRules.TablesShot(kind));
                if (kind == "online")
                    Check(rs != null && rs.Find("Rematch") != null && rs.Find("AddFriend") != null && rs.Find("PlayAgain") == null
                        && rs.Find("Lobby") != null, "online results: REMATCH and ADD FRIEND (not PLAY AGAIN) + LOBBY");
                else
                    Check(rs != null && rs.Find("PlayAgain") != null && rs.Find("Lobby") != null,
                        GStr.Format("results buttons PlayAgain + Lobby (%s)", kind));
                Check(rs != null && rs.Find("EnemyRow") != null, GStr.Format("the opponent's row comes from the scoreboard (%s)", kind));
                if (kind == "online")
                {
                    // (on page 2, where EnemyRow is: FindLabel wants it shown)
                    var botWords = new List<string>();
                    foreach (string w in Texts(rs).Split('|'))
                        if (w.Contains("BOT"))
                            botWords.Add(w);
                    Check(FindLabel(rs?.Find("EnemyRow"), "ONLINE") != null && botWords.Count == 0,
                        "an online opponent is ONLINE, never a BOT level " + MenusRules.ArrayText(botWords));
                }
            }
        }

        /// <summary>LOBBY tap, back on the results, PLAY AGAIN tap.</summary>
        IEnumerator TourResultButtons()
        {
            yield return ResultsScene(Sample("defeat"));
            ResultsScreen rs2 = results;
            yield return Settle(0.6);
            yield return Tap(rs2?.Find("Continue"));          // (LOBBY is on page 2)
            yield return Settle(0.4);
            yield return Tap(rs2?.Find("Lobby"));
            yield return WaitScene(SceneNames.Lobby, 30.0);
            Check(sceneFound, "LOBBY returns to the lobby");
            yield return ResultsScene(Sample("draw"));
            yield return Settle(0.6);
            Back();
            yield return WaitScene(SceneNames.Lobby, 30.0);
            Check(sceneFound, "back on the results returns to the lobby");
            yield return ResultsScene(Sample("victory"));
            rs2 = results;
            yield return Settle(0.6);
            yield return Tap(rs2?.Find("PlayAgain"));
            yield return Settle(0.2);
            Check(FindOverlay() != null || SceneManager.GetActiveScene().name == SceneNames.Arena, "PLAY AGAIN shows the match loading");
            Back();
            yield return WaitScene(SceneNames.Arena, 30.0);
            Check(sceneFound, "PLAY AGAIN starts a new match (back ignored while it loads)");
        }

        void TourHonour()
        {
            foreach ((GDict result, string honour, string what) in MenusRules.HonourCases())
                Check(ResultsRules.Honour(result) == honour, what);
        }

        /// <summary>_sample(kind): a result as the arena builds it.</summary>
        GDict Sample(string kind) => MenusRules.Sample(kind, m => game.ModeName(m), Weapons.DEFS[Weapons.DEFAULT_PICK].Name);

        /// <summary>
        /// _results_scene(r): an empty scene (the one on the screen, every other unloaded: change_scene_to_node) with the
        /// key art and a stub scoreboard (what the arena offers: MenusRules.ScoreRows), then, 0.3 s later, the results
        /// screen on top, set up with `r` and no arena behind (into `results`).
        /// </summary>
        IEnumerator ResultsScene(GDict r)
        {
            Time.timeScale = 1f;
            stages += 1;
            Scene stage = SceneManager.CreateScene("ResultsTest " + stages.ToString(CultureInfo.InvariantCulture));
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
            var root = new GameObject("ResultsTest");
            MenusResultsHost host = root.AddComponent<MenusResultsHost>();
            host.Build(UiKit.Texture(MenusRules.RESULTS_ART));
            yield return Wait(0.3);
            results = host.Show(r, MenusRules.ScoreRows(r));
        }
    }
}
