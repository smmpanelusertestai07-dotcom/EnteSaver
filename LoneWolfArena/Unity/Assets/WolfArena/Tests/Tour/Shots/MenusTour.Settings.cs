// The tours lane (STEP 2): the MENUS tour's SETTINGS over the lobby (tests/shots_menus.gd main 8dca1cd): open from the
// gear, walk the tabs with taps, tap a few options (HIGH graphics, EXTREME's question, a CONTROLS row's picture, the
// HIGH / DEFAULT sensitivity presets, RESET's question, SOUND, ACCOUNT with the Privacy Notice and DELETE MY DATA's
// question), HOW TO PLAY from the settings, and back to close them.
//
// Android back in the lobby reaches an open SETTINGS panel: Lobby.GoBack hands back to the panel while nothing visible
// comes after it but the lobby's own layers (SettingsPanel.Covered; the search layer the lobby keeps on top of what it
// opens, its match card, notices and asks are marked as those since sp-fixnow R6-2). Should a back open the quit dialog
// over the panel again, the three checks of a back here fail as they are; the tour says so (MenusRules.StrayQuit), taps
// the dialog's CANCEL and does with a tap what that back should have done, so it goes on where the Godot tour goes on.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public sealed partial class MenusTour
    {
        IEnumerator TourSettings()
        {
            yield return Tap(lobby.Q("SettingsButton"));
            yield return Settle(0.6);
            SettingsPanel sp = lobby.FindSettings();
            Check(sp != null, "settings opens from the gear");
            if (sp == null)
                yield break;
            yield return Shot("m07a_settings_hud");
            Check(sp.Q("EditHud") != null && sp.SubTabs != null && UiLayout.IsVisible(sp.SubTabs),
                "the settings open on IN-MATCH > HUD: lobby settings offer CUSTOM");
            yield return Tap(FindText(sp, "DISPLAY"));
            yield return Settle(0.4);
            yield return Shot("m07_settings_display");
            long gBefore = GraphicsLevel();
            Button highQ = FindText(sp, "HIGH");
            if (highQ != null)
                yield return Tap(highQ);
            Check(GraphicsLevel() == 2, "tapping HIGH sets graphics 2");
            // EXTREME asks first (it can heat the phone); back answers the question, not the panel.
            yield return Tap(FindText(sp, "EXTREME"));
            yield return Settle(0.4);
            yield return Shot("m07b_settings_extreme");
            Check(sp.Q("Confirm") != null && GraphicsLevel() == 2, "EXTREME asks before it applies");
            Back();
            yield return Settle(0.4);
            Check(lobby.FindSettings() != null && sp.Q("Confirm") == null && GraphicsLevel() == 2,
                "back closes the question and keeps the settings open");
            yield return AfterStrayQuit("the question's CANCEL", () => sp.Q("ConfirmCancel"));
            game.Settings["graphics"] = gBefore;
            yield return Tap(FindText(sp, "IN-MATCH"));
            yield return Settle(0.3);
            yield return Tap(FindText(sp, "CONTROLS"));
            yield return Settle(0.4);
            yield return Shot("m08_settings_controls");
            Check(sp.Pane != null && UiLayout.IsVisible(sp.Pane) && sp.Selected == "aim",
                "CONTROLS: the picture of the first row (aim precision)");
            if (sp.Scroll != null)
                sp.Scroll.ScrollVertical = 100000f;
            yield return Settle(0.4);
            VisualElement fl = sp.Q("Row_freelook_button");
            if (fl != null)
                yield return Tap(fl);
            yield return Settle(0.4);
            yield return Shot("m09_settings_controls_more");
            Check(sp.Selected == "freelook_button", "a tap on a row selects it (its picture shows)");
            yield return Tap(FindText(sp, "SENSITIVITY"));
            yield return Settle(0.3);
            Button fast = FindText(sp, "HIGH");
            if (fast != null)
                yield return Tap(fast);
            yield return Settle(0.3);
            yield return Shot("m10_settings_sensitivity");
            IReadOnlyDictionary<string, long> fp = SettingsPanel.SENS_PRESETS["HIGH"];
            Check(Setting("sens_general") == fp["sens_general"] && Setting("sens_sniper") == fp["sens_sniper"]
                && Setting("sens_2x") == fp["sens_2x"], "HIGH preset sets its values");
            Button standard = FindText(sp, "DEFAULT");
            if (standard != null)
                yield return Tap(standard);
            IReadOnlyDictionary<string, long> dp = SettingsPanel.SENS_PRESETS["DEFAULT"];
            Check(Setting("sens_general") == dp["sens_general"] && Setting("sens_sniper") == dp["sens_sniper"]
                && Setting("sens_2x") == dp["sens_2x"],
                GStr.Format("DEFAULT preset sets its values (%d / %d)", dp["sens_general"], dp["sens_sniper"]));
            // RESET asks first; CANCEL keeps everything.
            yield return Tap(sp.Q("Reset"));
            yield return Settle(0.4);
            yield return Shot("m10b_settings_reset_confirm");
            Check(sp.Q("Confirm") != null, "RESET asks before it resets");
            yield return Tap(sp.Q("ConfirmCancel"));
            yield return Settle(0.3);
            Check(sp.Q("Confirm") == null, "CANCEL closes the question");
            yield return Tap(FindText(sp, "SOUND"));
            yield return Settle(0.3);
            yield return Shot("m11_settings_sound");
            // (the port's SOUND page sets each channel with a stepper, not a slider: Stepper_vol_music, _sfx, _voice)
            Check(CountNamed(sp, "Stepper_vol_") == 3, "SOUND: effects, music, voice chat (no master)");
            // ACCOUNT: the player ID, CLEAR CACHE, the links along the bottom (no RESET).
            yield return Tap(FindText(sp, "ACCOUNT"));
            yield return Settle(0.4);
            yield return Shot("m11b_settings_account");
            Check(sp.Q("PlayerIdValue") != null && sp.Q("ClearCache") != null && sp.ResetButton != null && !UiLayout.IsVisible(sp.ResetButton),
                "ACCOUNT: the player ID, CLEAR CACHE, no RESET");
            yield return Tap(sp.Q("PrivacyLink"));
            yield return Settle(0.5);
            yield return Shot("m11c_settings_privacy");
            Check(UiKit.Child(sp, "Sheet") != null && sp.Q("DocScroll") != null, "the Privacy Notice opens over the settings");
            Back();
            yield return Settle(0.4);
            Check(UiKit.Child(sp, "Sheet") == null && lobby.FindSettings() != null, "back closes the Privacy Notice, not the settings");
            yield return AfterStrayQuit("the Privacy Notice's X", () => UiKit.Child(sp, "Sheet")?.Q("Close"));
            yield return Tap(sp.Q("DeleteData"));
            yield return Settle(0.4);
            yield return Shot("m11d_settings_delete_ask");
            Check(sp.Q("Confirm") != null, "DELETE MY DATA asks first");
            yield return Tap(sp.Q("ConfirmCancel"));
            yield return Settle(0.3);
            Check(sp.Q("Confirm") == null && GV.Truthy(game.Profile.Get("guest_ok", false)) == savedGuest, "CANCEL deletes nothing");
            yield return TourHowToPlay(sp);
            bool closed = false;
            sp.Closed += () => closed = true;
            Back();
            yield return Settle(0.4);
            Check(closed && lobby.FindSettings() == null && lobby.Dialogs.Modal == null,
                "back saves and closes the settings (and nothing else)");
            yield return AfterStrayQuit("the SETTINGS' X", () => UiKit.Child(sp, "Close"));
        }

        /// <summary>HOW TO PLAY under the tabs: a page with MODES on top; its X closes it. TODO(smallui): its content
        /// (how_to_play.gd, LobbyHooks.HelpContent): until it is in, the page is empty: its check and PNG are skipped,
        /// its X is checked.</summary>
        IEnumerator TourHowToPlay(SettingsPanel sp)
        {
            string modesWhat = GStr.Format("HOW TO PLAY (SETTINGS) explains both modes and first to %d", (long)GameState.ROUNDS_TO_WIN);
            yield return Tap(UiKit.Child(sp, "HowToPlay"));
            yield return Settle(0.6);
            VisualElement page = UiKit.Child(sp, "Sheet");
            VisualElement modesRow = page?.Q("HowToModes");
            if (modesRow != null)
            {
                yield return Shot("m04_how_to_play");
                Check(modesRow.childCount == GameState.MODE_NAMES.Count && FindLabel(page, MenusRules.TRAINING_NAME) != null
                    && FindLabel(page, MenusRules.LONE_WOLF_NAME) != null
                    && FindLabel(page, MenusRules.FirstTo(GameState.ROUNDS_TO_WIN)) != null, modesWhat);
            }
            else
            {
                SkipShot("smallui", "m04_how_to_play", "HOW TO PLAY from the SETTINGS, MODES on top");
                Skip("smallui", modesWhat);
            }
            if (page != null)
            {
                yield return Tap(page.Q("Close"));
                yield return Settle(0.3);
            }
            Check(UiKit.Child(sp, "Sheet") == null && lobby.FindSettings() != null, "the page's X closes HOW TO PLAY");
        }

        /// <summary>After a back over the lobby's SETTINGS (see the top of this file): when it opened the quit dialog,
        /// a line says so, the dialog's CANCEL is tapped, then `undo` (what that back should have closed).</summary>
        IEnumerator AfterStrayQuit(string undoWords, Func<VisualElement> undo)
        {
            VisualElement quit = lobby.Q("QuitDialog");
            if (quit == null)
                yield break;
            at.LogLine(MenusRules.StrayQuit(undoWords));
            yield return Tap(quit.Q("QuitCancel"));
            yield return Settle(0.3);
            VisualElement target = undo();
            if (target != null)
            {
                yield return Tap(target);
                yield return Settle(0.4);
            }
        }

        long GraphicsLevel() => GV.Int(game.Settings.Get("graphics", 0L));

        long Setting(string key) => GV.Int(game.Settings.Get(key, 0L));
    }
}
