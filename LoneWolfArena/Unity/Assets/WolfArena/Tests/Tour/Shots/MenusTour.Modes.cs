// The tours lane (STEP 2): the MENUS tour's modes (tests/shots_menus.gd main 8dca1cd _tour_modes, _tour_mode_help): the
// lobby's foot shows TRAINING GROUND (the default) over "Cargo Cage · Bot: Normal"; the mode page lists both modes in big
// words (LONE WOLF first, no chips) over its other ways to play (Godot's four; three while PLAY WITHOUT INTERNET is
// hidden, not as Godot: OWNER CHANGE 15 Dec, LobbyRules.LAN_SHOWN) and shows the picked one in one large picture, whose "?"
// opens the mode's picture help (its pages a swipe, a dot and the arrow turn); LONE WOLF's PLAY searches for an opponent
// (QUICK MATCH); the TEAM box picks the bot's level and DUO (no TEAM bar for TRAINING DUO); back to TRAINING GROUND SOLO
// at the end. (The page's arrangement is not Godot's: Tools/ported_from/look.txt.)
using System.Collections;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.UI;
using LobbyScreen = WolfArena.UI.Lobby;

namespace WolfArena.Tour.Tests
{
    public sealed partial class MenusTour
    {
        IEnumerator TourModes()
        {
            VisualElement card = lobby.Q("ModeCard");
            Check(lobby.Q("PracticeButton") == null && lobby.Q("Difficulty") == null, "the lobby has no opponent chips of its own");
            Check(card != null && LabelText(card, "ModeName") == MenusRules.TRAINING_NAME && LabelText(card, "ModeFormat") == MenusRules.FORMAT_NORMAL,
                GStr.Format("the foot's mode: TRAINING GROUND over the arena and the bot's level (%s)", LabelText(card, "ModeFormat")));
            // The mode page from the foot's mode: both modes in the list, no chips; the ways (three while PLAY WITHOUT
            // INTERNET is hidden: LobbyRules.LAN_SHOWN, OWNER CHANGE 15 Dec).
            yield return Tap(card);
            yield return Settle(0.6);
            VisualElement popup = lobby.Dialogs.Modal;
            VisualElement tg = popup?.Q("Mode_training");
            VisualElement lw = popup?.Q("Mode_lonewolf");
            Check(popup != null && tg != null && lw != null && lw.worldBound.yMax <= tg.worldBound.yMin && popup.Q("ModeRows").childCount == 4,
                "the foot's mode opens the mode page: LONE WOLF at the top of the list, TRAINING GROUND at its end, the big map and the counter between them");
            Check(popup != null && popup.Q("Difficulty") == null && popup.Q("Sizes") == null && popup.Q("ModeStats") == null,
                "no size or level chips, no numbers in the list");
            VisualElement picture = popup?.Q("ModePicture");
            Check(picture != null && lw != null && picture.worldBound.xMin >= lw.worldBound.xMax && picture.worldBound.width > 0.6f * Canvas().x,
                "one large picture at the list's right");
            VisualElement ways = popup?.Q("ModeWays");
            Check(ways != null && ways.Q("ModeWay_rooms") != null && ways.Q("ModeWay_training") != null && ways.Q("ModeWay_help") != null
                && (ways.Q("ModeWay_local") != null) == LobbyRules.LAN_SHOWN,
                LobbyRules.LAN_SHOWN ? "under the modes: CUSTOM ROOM, PLAY WITHOUT INTERNET, TRAINING, HOW TO PLAY"
                    : "under the modes: CUSTOM ROOM, TRAINING, HOW TO PLAY (PLAY WITHOUT INTERNET hidden)");
            yield return Shot("m02b_select_mode");
            yield return TourModeHelp();
            // LONE WOLF.
            yield return PickMode("lonewolf");
            Check(LabelText(card, "ModeName") == MenusRules.LONE_WOLF_NAME && LabelText(card, "ModeFormat") == MenusRules.FORMAT_ARENA
                && game.TeamType() == "solo", "the foot's mode: LONE WOLF over the arena, SOLO");
            yield return Shot("m02c_lobby_lone_wolf");
            yield return TourLoneWolfStart();
            // And back to TRAINING GROUND.
            yield return Tap(card);
            yield return Settle(0.5);
            yield return PickMode("training");
            Check(game.Mode == "training" && LabelText(card, "ModeName") == MenusRules.TRAINING_NAME
                && LabelText(card, "ModeFormat") == MenusRules.FORMAT_NORMAL, "TRAINING GROUND is picked again");
            yield return TourTeamBox(card);
        }

        /// <summary>A tap on the mode's word on the open mode page picks it at once (kept as a setting) and the page stays: its
        /// picture and facts are the mode's; the X goes back to the lobby.</summary>
        IEnumerator PickMode(string m)
        {
            VisualElement popup = lobby.Dialogs.Modal;
            if (popup != null)
            {
                yield return Tap(popup.Q("Mode_" + m));
                yield return Settle(0.4);
            }
            Check(game.Mode == m && GV.Str(game.Settings.Get("mode", "")) == m && lobby.Dialogs.Modes != null
                && popup?.Q("Help_" + m) != null && LabelText(popup, "ModeFacts").Length != 0,
                GStr.Format("a tap on %s picks it and the page shows it", game.ModeName(m)));
            yield return Tap(lobby.Dialogs.Modal?.Q("Close"));
            yield return Settle(0.4);
            Check(lobby.Dialogs.Modal == null && game.Mode == m, "the page's X goes back to the lobby, the mode stays picked");
        }

        /// <summary>
        /// LONE WOLF's PLAY searches for a random opponent (QUICK MATCH: the search tab at the top with the time and its
        /// X; no popup, no match loads by itself); the X stops the search. TODO(matchmake): the search (NetMatch,
        /// LobbyHooks.Online): until it is in, PLAY answers with a notice that the online play is not available, which
        /// is closed with its OK; the search's checks and PNG are skipped. With it in, its tab and its X are checked
        /// (its search kind standing in for NetMatch.searching and the cloud's seeking).
        /// </summary>
        IEnumerator TourLoneWolfStart()
        {
            const string tabWhat = "LONE WOLF's PLAY shows the QUICK MATCH search tab (no popup)";
            const string stopWhat = "the search tab's X stops the search";
            bool online = LobbyHooks.Online != null;
            UiButton start = lobby.StartButton;
            yield return Tap(start);
            yield return Settle(1.2);
            SearchTab tab = lobby.Search;
            if (online)
                Check(lobby.Dialogs.Modal == null && tab != null && Shown(tab) && tab.Q("SearchCancel") != null
                    && LobbyScreen.SearchKind().Length != 0 && !start.Disabled, tabWhat);
            else
                Skip("matchmake", tabWhat);
            Check(FindOverlay() == null, "LONE WOLF's PLAY loads no match");
            if (online)
                yield return Shot("m02d_lone_wolf_start");
            else
                SkipShot("matchmake", "m02d_lone_wolf_start", "the QUICK MATCH search tab after LONE WOLF's PLAY");
            if (online)
            {
                if (tab != null)
                {
                    yield return Tap(tab.Q("SearchCancel"));
                    yield return Settle(0.4);
                }
                Check(tab != null && !Shown(tab) && LobbyScreen.SearchKind().Length == 0, stopWhat);
                yield break;
            }
            Skip("matchmake", stopWhat);
            VisualElement ok = lobby.Dialogs.Modal?.Q("NoticeOk");
            if (ok != null)
            {
                Note("LONE WOLF's PLAY without the online play: its notice closed with OK");
                yield return Tap(ok);
                yield return Settle(0.4);
            }
        }

        /// <summary>The TEAM box from the team's figure at the mode's right end: HARD, then DUO (the box stays open on
        /// each pick), then NORMAL and SOLO, and a tap outside closes it.</summary>
        IEnumerator TourTeamBox(VisualElement card)
        {
            yield return Tap(card?.Q("SizeBoxButton"));
            yield return Settle(0.4);
            LobbyDialogs dialogs = lobby.Dialogs;
            VisualElement box = dialogs.SizeBox;
            Check(box != null && box.Q("SizeTile_2") != null && box.Q("LevelTile_HARD") != null && dialogs.Modal == null,
                "the mode's team figure opens the TEAM box (not the mode page)");
            yield return Tap(box?.Q("LevelTile_HARD"));
            yield return Settle(0.4);
            Check(GV.Int(game.Settings.Get("difficulty", 0L)) == 2 && dialogs.SizeBox != null
                && LabelText(card, "ModeFormat") == MenusRules.FORMAT_HARD, "HARD on the TEAM box picks the bot's level");
            box = dialogs.SizeBox;
            yield return Tap(box?.Q("SizeTile_2"));
            yield return Settle(0.4);
            yield return Shot("m02g_size_box");
            // (The TEAM bar became LONE WOLF's GROUP bar in 1.5: TRAINING GROUND's DUO plays with bots and shows no group
            // bar. The bar, TeamBar, is the social screens' lobby_team.gd: SocialTeam.)
            VisualElement groupBar = lobby.Q("TeamBar");
            Check(game.TeamSize == 2 && game.TeamType() == "duo" && groupBar != null && !Shown(groupBar),
                "TRAINING DUO: no TEAM bar (bot teammates)");
            box = dialogs.SizeBox;
            yield return Tap(box?.Q("LevelTile_NORMAL"));
            yield return Settle(0.3);
            box = dialogs.SizeBox;
            yield return Tap(box?.Q("SizeTile_1"));
            yield return Settle(0.3);
            yield return TapAt(new UnityEngine.Vector2(Canvas().x * 0.5f, (float)MenusRules.OUTSIDE_TAP_Y));
            yield return Settle(0.4);
            Check(game.TeamSize == 1 && dialogs.SizeBox == null && GV.Int(game.Settings.Get("difficulty", 0L)) == 1
                && LabelText(card, "ModeFormat") == MenusRules.FORMAT_NORMAL, "SOLO and NORMAL again, a tap outside closes the box");
            yield return Shot("m02f_lobby_training");
        }

        /// <summary>
        /// _tour_mode_help: each mode picked in the list, then the "?" on its picture opens its picture help (mode_help.gd
        /// ModeHelp: the smallui lane's, through LobbyHooks.HelpContent) on page 1; one dot a page and no page before the
        /// first; a swipe to the left across the picture, a dot and the arrow turn to pages 2, 3 and 4 (a PNG of each);
        /// no page after the last; the back arrow turns back one; X (LONE WOLF) and Android back (TRAINING GROUND) go back
        /// to SELECT MODE. (sp-fixnow R6-2: no longer skipped as TODO(smallui).)
        /// </summary>
        IEnumerator TourModeHelp()
        {
            foreach (string m in MenusRules.HELP_MODES)
            {
                VisualElement popup = lobby.Dialogs.Modal;
                yield return Tap(popup?.Q("Mode_" + m));
                yield return Settle(0.4);
                string modeWas = game.Mode;
                VisualElement q = popup?.Q("Help_" + m);
                Check(q != null && q.layout.width >= UiKit.TOUCH_MIN && q.layout.height >= UiKit.TOUCH_MIN,
                    GStr.Format("the picture of %s has a ? with a 56 px touch area", m));
                yield return Tap(q);
                yield return Settle(0.5);
                popup = lobby.Dialogs.Modal;
                ModeHelp help = popup?.Q<ModeHelp>("ModeHelp");
                int n = ModeHelp.PagesOf(m).Count;
                Check(help != null && help.Mode == m && help.Page == 0 && n >= 3 && n <= 4 && game.Mode == modeWas
                    && popup.Q("Mode_" + m) == null, MenusRules.HelpOpens(m, n));
                if (help == null)
                    continue;
                Check(help.Dots.childCount == n && help.Prev.Disabled, MenusRules.HelpDots(n));
                yield return Shot(MenusRules.HelpShot(m, 1));
                for (int i = 1; i < n; i++)
                {
                    if (i == 1)
                        yield return SwipeLeft(help.Picture);      // a swipe to the left across the picture: the next page
                    else if (i == 2)
                        yield return Tap(help.Q("HelpDot_2"));
                    else
                        yield return Tap(help.Next);
                    yield return Settle(0.3);
                    Check(help.Page == i, MenusRules.HelpTurned(m, i));
                    yield return Shot(MenusRules.HelpShot(m, i + 1));
                }
                Check(help.Next.Disabled, MenusRules.HELP_LAST);
                yield return Tap(help.Prev);
                yield return Settle(0.2);
                Check(help.Page == n - 2, MenusRules.HELP_BACK);
                if (m == "lonewolf")
                    yield return Tap(popup.Q("Close"));
                else
                    Back();
                yield return Settle(0.4);
                popup = lobby.Dialogs.Modal;
                Check(popup != null && popup.Q("ModeHelp") == null && popup.Q("Mode_" + m) != null && game.Mode == modeWas,
                    GStr.Format("%s closes the help, back to SELECT MODE", m == "lonewolf" ? "X" : "Android back"));
            }
        }
    }
}
