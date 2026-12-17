// The tours lane (STEP 2): tests/shots_menus.gd (main 8dca1cd), the MENUS tour: every menu screen and dialog outside
// the match, in the Godot tour's order and with its PNG names (MenusRules.SHOTS, the names tools/qa/capture.sh's script
// tours give: capture.sh <out_dir> 1560x720 script:res://tests/shots_menus.gd), with its real-input checks: the boot
// screen and LoadingCache, the first start's name prompt, the lobby's layout and the drag that turns the hero, the modes
// (the mode page, each card's "?" help, LONE WOLF's START, the TEAM box), the name editor, PROFILE, the players online
// and FRIENDS, the wardrobe, every SETTINGS tab with its questions and pages, the quit dialog, the online match card, the
// bot match card and the arena, the in-match settings (Android back and the HUD gear), the results of each kind in an
// empty scene, their LOBBY, back and PLAY AGAIN, and the honours. Android back is each screen's own back, as the app's
// scene entries deliver KeyCode.Escape (Back). Returns the number of failed checks; the last line
// "MENUS TOUR DONE fails=<n>".
// What only another lane makes (not on this base) is skipped with a line "skipped: TODO(<lane>) <the check's words>"
// (a PNG of it: "skipped: TODO(<lane>) <name>.png: <what it shows>"); where the port must do a step differently a
// line "menus: <what>" says so; without a renderer (the Editor under -nographics) no PNG is saved and one line says so.
// Its lines, names, texts and numbers: MenusRules (engine-free); its parts: MenusTour.*.cs; the results' empty scene:
// MenusResultsHost. LW_AUTOTEST=script:res://tests/shots_menus.gd (uwrun shot), or the PlayMode tests MenusTourTests.
using System;
using System.Collections;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.UI;
using LobbyScreen = WolfArena.UI.Lobby;

namespace WolfArena.Tour.Tests
{
    [GodotScript(MenusRules.SCRIPT)]
    public sealed partial class MenusTour : ScriptTour
    {
        AutoTour at;
        GameState game;
        int fails;

        /// <summary>The lobby on the screen (WaitScene sets it; null after a wait for the lobby that timed out).</summary>
        LobbyScreen lobby;

        GDict savedSettings;
        string savedBundle = "";
        string savedName = "";
        bool savedGuest;
        Func<(string opponent, bool local)?> sessionWas;

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            game = at.Game;
            savedSettings = game.Settings.Duplicate(true);
            savedBundle = GV.Str(game.Profile.Get("bundle", ""));
            savedName = GV.Str(game.Profile.Get("name", ""));
            savedGuest = GV.Truthy(game.Profile.Get("guest_ok", false));
            sessionWas = Loading.Session;
            game.Settings["difficulty"] = 1L;
            game.Mode = "training";
            game.Practice = false;
            // The automated boot goes straight to the lobby; wait for it, then look at the boot screen.
            yield return WaitScene(SceneNames.Lobby, 30.0);
            yield return TourBoot();
            if (lobby == null)
                throw new InvalidOperationException("WolfArena: no lobby after the boot screen: the menus tour stops here "
                    + "(the Godot tour stops at its next use of the lobby)");
            yield return TourFirstStart();
            yield return Settle(1.0);
            yield return Shot("m02_lobby");
            if (string.Equals(Environment.GetEnvironmentVariable(MenusRules.STOP_ENV), MenusRules.STOP_AT_LOBBY, StringComparison.Ordinal))
            {
                RestoreSettings();             // (quick look while tuning the stage)
                yield return Gave(fails);
                yield break;
            }
            yield return TourLobbyLayout();
            yield return TourDrag();
            yield return TourModes();
            yield return TourName();
            yield return TourProfileAndFriends();
            yield return TourWardrobe();
            yield return TourSettings();
            yield return TourQuitDialog();
            yield return TourOnlineCard();
            if (lobby == null)
                throw new InvalidOperationException("WolfArena: no lobby after the online match card: the menus tour stops here");
            yield return TourMatchLoading();
            yield return TourInMatch();
            yield return TourResults();
            yield return TourResultButtons();
            TourHonour();
            PutBack();
            at.LogLine(MenusRules.DoneLine(fails));
            yield return Gave(fails);
        }

        /// <summary>Game.settings = saved_settings (the port's settings are one dictionary the app keeps: refilled).</summary>
        void RestoreSettings()
        {
            game.Settings.Clear();
            game.Settings.Merge(savedSettings, true);
        }

        /// <summary>The end: the settings and the profile as they were, saved; the match card's test switches off.</summary>
        void PutBack()
        {
            RestoreSettings();
            game.SaveSettings();
            game.Practice = false;
            game.Profile["bundle"] = savedBundle;
            game.Profile["name"] = savedName;
            game.SaveProfile();
            game.Online = false;
            Loading.TopicForTest = "";
            Loading.Session = sessionWas;
            Loading.HoldForTest = false;
        }
    }
}
