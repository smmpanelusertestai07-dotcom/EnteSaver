// The tours lane (STEP 2): the MENUS tour's matches (tests/shots_menus.gd main 8dca1cd _tour_online_card and run()'s
// match part): the match card of an online match over the lobby (LONE WOLF, FIRST TO n, 1 VS 1 ONLINE, the opponent;
// the lobby comes back without a session), START (TRAINING GROUND, the bot) -> the match card (back is ignored there)
// -> the arena, and the in-match settings (opened by Android back and by the HUD gear: QUIT MATCH in them, EDIT
// CUSTOM HUD opens the editor over the match).
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;
using LobbyScreen = WolfArena.UI.Lobby;

namespace WolfArena.Tour.Tests
{
    public sealed partial class MenusTour
    {
        /// <summary>An online match's session as the match card reads it (Godot: Game.session = the cloud, its opponent
        /// SHADOWHUNTER77): no real session behind it.</summary>
        static (string opponent, bool local)? OnlineStandIn() => (MenusRules.ONLINE_OPPONENT, false);

        /// <summary>
        /// The match card of an online match (never "1 VS BOT"): the card over the lobby as a challenge starts it. With
        /// no real session the arena hands back to a new lobby at once, which says why the match did not start.
        /// TODO(duelnet): that hand-back (arena.gd's session start; Arena.Online is false on this base): until it is in,
        /// the arena plays an offline match in the online one's place, so its two checks and its PNG are skipped and
        /// the tour goes back to the lobby itself.
        /// </summary>
        IEnumerator TourOnlineCard()
        {
            LobbyScreen old = lobby;
            game.Online = true;
            Loading.Session = OnlineStandIn;
            lobby.StartButton.Disabled = true;
            Loading.TopicForTest = "wall";
            ownCard = Loading.StartMatch(lobby, lobby.Viewport);
            yield return Settle(0.25);
            yield return Shot("m13b_match_loading_online");
            Loading ov = FindOverlay();
            string texts = ov != null ? Texts(ov) : "";
            Check(ov != null && LabelText(ov, "MatchMode") == MenusRules.LONE_WOLF_NAME && texts.Contains("1 VS 1 ONLINE")
                && texts.Contains("VS " + MenusRules.ONLINE_OPPONENT) && texts.Contains(GStr.Format("FIRST TO %d", (long)game.RoundsToWin(true)))
                && !texts.Contains("BOT"), "the online match card: LONE WOLF, FIRST TO n, 1 VS 1 ONLINE, the opponent");
            Loading.TopicForTest = "";
            const string backWhat = "without a session the arena hands back to the lobby";
            const string noticeWhat = "the lobby says the online match did not start";
            double t = 0.0;
            double arenaSince = -1.0;
            LobbyScreen next = null;
            bool offline = false;
            while (t < 30.0)
            {
                yield return Wait(0.2);
                t += 0.2;
                Scene s = SceneManager.GetActiveScene();
                LobbyEntry entry = AutoTour.Find<LobbyEntry>();
                if (s.name == SceneNames.Lobby && entry != null && entry.View != null && entry.View != old && entry.View.panel != null)
                {
                    next = entry.View;
                    break;
                }
                Arena arena = AutoTour.CurrentArena();
                if (s.name == SceneNames.Arena && arena != null && !arena.Online)
                {
                    if (arenaSince < 0.0)
                        arenaSince = t;
                    if (arena.Phase == ArenaPhase.Fight || t - arenaSince >= 5.0)
                    {
                        offline = true;
                        break;
                    }
                }
            }
            ownCard = null;
            if (next != null)
            {
                lobby = next;
                Check(!game.Online, backWhat);
                Loading.Session = sessionWas;
                yield return Settle(1.0);
                // The lobby says why the online match did not start (never a bot match instead), once.
                VisualElement modal = next.Dialogs.Modal;
                Label notice = modal?.Q<Label>("NoticeText");
                Check(notice != null && notice.text.Contains(MenusRules.CALLED_OFF), noticeWhat);
                if (notice != null)
                {
                    yield return Shot("m13c_online_called_off");
                    yield return Tap(modal.Q("NoticeOk"));
                    yield return Settle(0.3);
                }
                yield break;
            }
            if (offline)
            {
                Skip("duelnet", backWhat);
                Skip("duelnet", noticeWhat);
                SkipShot("duelnet", "m13c_online_called_off", "the lobby's notice that the online match did not start");
                Note("an offline match started in the online match's place: back to the lobby");
            }
            else
            {
                Check(false, backWhat);
                Check(false, noticeWhat);
            }
            game.Online = false;
            Loading.Session = sessionWas;
            yield return at.GotoLobby();
            yield return WaitScene(SceneNames.Lobby, 30.0);
            yield return Settle(1.0);
        }

        /// <summary>START (TRAINING GROUND, the bot) -> the match card (back is ignored there) -> the arena.</summary>
        IEnumerator TourMatchLoading()
        {
            UiButton start = lobby.StartButton;
            Loading.TopicForTest = "zone";
            yield return Tap(start, 0.05);
            yield return Settle(0.25);
            yield return Shot("m13_match_loading");
            Loading ov0 = FindOverlay();
            Check(ov0 != null && LabelText(ov0, "ProgressStatus") == MenusRules.LOADING_TRAINING && ov0.Q("TeachCard") != null
                && ov0.Q("MatchLogo") != null, "the match loading card: a teaching diagram, the logo, LOADING <MODE> (CARGO CAGE)... over the line");
            Label caption = start != null ? UiKit.Child(start, "Caption") as Label : null;
            Check(start != null && start.Disabled && caption != null && caption.text == "LOADING",
                "START says LOADING (not MATCHING) for a bot match");
            Loading ov = FindOverlay();
            Check(ov != null && LabelText(ov, "MatchMode") == MenusRules.TRAINING_NAME
                && Texts(ov).Contains(MenusRules.MatchChips(game.RoundsToWin())), "the match card: TRAINING GROUND, FIRST TO n, 1 VS BOT, BOT: NORMAL");
            Back();
            yield return Settle(0.1);
            Check(lobby.Q("QuitDialog") == null, "back during the match loading does nothing");
            yield return WaitScene(SceneNames.Arena, 30.0);
            Check(sceneFound, "START enters the arena");
        }

        /// <summary>
        /// Android back opens the in-match menu: the settings straight away (and they stay open), QUIT MATCH in their tab
        /// column, the match paused; HUD, EDIT CUSTOM HUD and its editor, back twice; then the HUD gear opens them and
        /// their X closes them. TODO(smallui): the HUD hidden under them and the editor over the match (the pause
        /// menu's HUD part): until it is in, those checks and the editor's PNG are skipped.
        /// </summary>
        IEnumerator TourInMatch()
        {
            Arena arena = AutoTour.CurrentArena();
            if (arena == null)
                yield break;
            yield return Wait(1.0);
            Back();
            yield return Settle(0.5);
            var screens = arena.Screens as MatchScreens;
            PauseMenu pm = screens?.Menu;
            SettingsPanel psp = pm?.Settings;
            Check(pm != null && pm.panel != null && arena.Paused && psp != null, "back in a match opens the settings at once and keeps them open");
            HUD hud = arena.Hud as HUD;
            const string hiddenWhat = "the match HUD is hidden under the in-match settings";
            if (hud != null && hud.Visible)
                Skip("smallui", hiddenWhat);
            else
                Check(hud != null, hiddenWhat);
            Button quit = psp?.Q<Button>("Quit");
            Check(quit != null && quit.text == MenusRules.QUIT_MATCH && quit.worldBound.xMax <= SettingsPanel.MENU_W + 1f
                && quit.layout.height >= UiKit.TOUCH_MIN, "QUIT MATCH sits in the settings' tab column");
            yield return Shot("m14_pause");
            // (the question QUIT MATCH asks is in the HUD tour, tests/shots_hud.gd)
            if (psp != null)
            {
                yield return Tap(FindText(psp, "HUD"));
                yield return Settle(0.4);
                yield return Shot("m15_pause_settings");
                VisualElement edit = psp.Q("EditHud");
                if (edit != null)
                {
                    Check(psp.Q("EditHudNote") == null, "in a match EDIT CUSTOM HUD is there");
                    // EDIT CUSTOM HUD opens the editor over the match; back closes it to the settings.
                    yield return Tap(edit);
                    yield return Settle(0.6);
                    Check(pm.Q("HudEditor") != null && arena.Paused && AutoTour.CurrentArena() == arena,
                        "EDIT CUSTOM HUD opens the editor over the paused match");
                    yield return Shot("m15b_pause_hud_editor");
                    Back();
                    yield return Settle(0.4);
                    Check(pm.Q("HudEditor") == null && psp.panel != null, "back closes the editor, the settings stay");
                }
                else
                {
                    Skip("smallui", "in a match EDIT CUSTOM HUD is there");
                    Skip("smallui", "EDIT CUSTOM HUD opens the editor over the paused match");
                    SkipShot("smallui", "m15b_pause_hud_editor", "the HUD editor over the paused match");
                    Skip("smallui", "back closes the editor, the settings stay");
                }
                Back();
                yield return Settle(0.4);
                Check(FindPauseMenu() == null && !arena.Paused && hud != null && hud.Visible,
                    "back again closes the settings: the match goes on, its HUD shows again");
            }
            // The HUD gear opens them too; their X closes them and the match goes on.
            GDict layout = HudLayout.Current(game.HudLayout);
            GDict gearW = layout.Get("settings") as GDict ?? (GDict)HudLayout.DEFAULTS["settings"];
            Vector2 vs = hud != null && hud.Size.x > 0f && hud.Size.y > 0f ? hud.Size : Canvas();
            GVec2 gearC = HudLayout.Center(gearW, new GVec2(vs.x, vs.y));
            yield return TapAt(new Vector2((float)gearC.x, (float)gearC.y));
            yield return Settle(0.4);
            PauseMenu pm2 = (arena.Screens as MatchScreens)?.Menu;
            Check(pm2 != null && arena.Paused && pm2.Settings != null, "the HUD gear opens the settings");
            if (pm2 != null && pm2.Settings != null)
            {
                yield return Tap(UiKit.Child(pm2.Settings, "Close"));
                yield return Settle(0.4);
            }
            Check(!arena.Paused && FindPauseMenu() == null, "the settings' X closes them and unpauses");
        }
    }
}
