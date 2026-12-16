// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_screens, the screenshots walkthrough
// (--autotest=screens; tools/qa/capture.sh plays it with a renderer): the lobby, its wardrobe, its SETTINGS and their
// CONTROLS tab, the HUD editor, then a match's countdown, a run, the scripted fight's firing, its end and the results;
// the PNGs as capture.sh's: 01_lobby, 02_bundles, 03_settings, 04_settings_controls, 05_hud_editor, 06_countdown,
// 07_running, 08_firing, 09_end, 10_results. A screen this build does not have yet is skipped with a line
// (RunRules.Skipped; Godot's waits are kept, so the rest of the walkthrough keeps its timing). Its lines and numbers:
// RunRules (engine-free); the other lanes' parts: TourGaps (TODO(lobby), TODO(hud2), TODO(combat)).
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public static class ScreensTour
    {
        public static IEnumerator Run(AutoTour at)
        {
            GameState game = at.Game;
            game.Settings["difficulty"] = 0L;
            yield return at.Wait(3.0);
            VisualElement lobby = TourGaps.Lobby();
            if (lobby != null)
                yield return at.Shot("01_lobby");
            else
                at.Log(RunRules.Skipped("01_lobby", "the lobby"));
            bool wardrobe = lobby != null && TourGaps.OpenWardrobe(lobby);
            yield return at.Wait(0.6);
            if (wardrobe)
                TourGaps.PressBundleCard(lobby, "Bundle_neon");
            yield return at.Wait(1.2);
            if (wardrobe)
                yield return at.Shot("02_bundles");
            else
                at.Log(RunRules.Skipped("02_bundles", "the lobby's wardrobe"));
            if (lobby != null)
            {
                TourGaps.CloseWardrobe(lobby);
                TourGaps.Wear(lobby, GV.Str(game.Profile["bundle"]));
            }
            bool settings = lobby != null && TourGaps.OpenSettings(lobby);
            yield return at.Wait(0.8);
            if (settings)
                yield return at.Shot("03_settings");
            else
                at.Log(RunRules.Skipped("03_settings", "the lobby's SETTINGS"));
            List<SettingsPanel> panels = TourGaps.SettingsPanels(lobby);
            if (panels.Count == 0)
                at.Log(RunRules.Skipped("04_settings_controls", "the lobby's SETTINGS"));
            foreach (SettingsPanel n in panels)
            {
                n.ShowTab(2);
                yield return at.Wait(0.5);
                yield return at.Shot("04_settings_controls");
                n.ClosePanel();
            }
            bool editor = SceneEntry.EntryFor(SceneNames.HudEditor) != null;
            yield return at.GotoHudEditor();
            yield return at.Wait(1.5);
            if (editor)
                yield return at.Shot("05_hud_editor");
            else
                at.Log(RunRules.Skipped("05_hud_editor", "the HUD editor"));
            yield return at.GotoArena();
            yield return at.Wait(1.2);
            yield return at.Shot("06_countdown");
            Arena arena = AutoTour.CurrentArena();
            double guard = 0.0;
            while (arena.Phase != ArenaPhase.Fight && guard < 60.0)
            {
                yield return at.Wait(0.25);
                guard += 0.25;
            }
            yield return at.Wait(1.5);
            Player p = arena.Player;
            Bot b = arena.Bot;
            p.MoveDir = new Vector2(0f, 1f);
            yield return at.Wait(1.0);
            yield return at.Shot("07_running");
            // Bring the bot into view for a deterministic fight screenshot.
            Vector3 fwd = p.transform.forward;                     // -p.global_basis.z
            b.Place(AutoTour.ClosestNavPoint(arena, p.Position + fwd * (float)RunRules.SCREENS_BOT_AHEAD));
            yield return at.Wait(0.4);
            Vector2 vs = AutoTour.ViewSize();
            Vector2 fireC = TourGaps.FireCenter(vs);
            at.AimAt(p, TourGaps.ChestPosition(b));
            at.Touch(RunRules.SCREENS_FINGER, at.Win(fireC), true);
            for (int i = 0; i < RunRules.SCREENS_FIRE_STEPS; i++)
            {
                yield return at.Wait(0.05);
                if (!b.Alive)
                    break;
                at.AimAt(p, TourGaps.ChestPosition(b) + new Vector3(0f, (float)AutoTour.RandfRange(-0.05, 0.12), 0f));
                var jiggle = new Vector2((float)AutoTour.RandfRange(-2, 2), (float)AutoTour.RandfRange(-2, 2));
                var rel = new Vector2((float)AutoTour.RandfRange(-1, 1), (float)AutoTour.RandfRange(-1, 1));
                // (rel: root.get_final_transform().basis_xform(...), the window's stretch: Win)
                at.Drag(RunRules.SCREENS_FINGER, at.Win(fireC + jiggle), at.Win(rel));
                if (i == RunRules.SCREENS_FIRING_SHOT)
                    yield return at.Shot("08_firing");
            }
            double t = 0.0;
            while (b.Alive && p.Alive && t < RunRules.SCREENS_FIGHT_S)
            {
                at.AimAt(p, AutoTour.Randf() < 0.3 ? TourGaps.HeadPosition(b) : TourGaps.ChestPosition(b));
                yield return at.Wait(0.05);
                t += 0.05;
            }
            at.Touch(RunRules.SCREENS_FINGER, at.Win(fireC), false);
            if (b.Alive && p.Alive)
            {
                // At the capture box's frame rate the scripted fight can run out of time: end it, so the walkthrough
                // always reaches the results screen.
                TourGaps.TakeDamage(b, 9999.0, "head", p, p.Position);
            }
            yield return at.Wait(1.2);
            yield return at.Shot("09_end");
            // The end delay runs on game time, which lags far behind real time at a few FPS.
            long start = AutoTour.TicksMsec();
            while (!arena.ResultShown && AutoTour.TicksMsec() - start < RunRules.SCREENS_RESULTS_MS)
                yield return at.Wait(0.5);
            yield return at.Wait(1.0);
            yield return at.Shot("10_results");
            at.Log(RunRules.ScreensDone(p.Hp, b.Hp));
            at.Quit(0);
        }
    }
}
