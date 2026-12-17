// The tours lane (STEP 2): the MENUS tour's modes (tests/shots_menus.gd main 8dca1cd _tour_modes, _tour_mode_help): the
// mode card shows TRAINING GROUND (the default) over "Cargo Cage · Bot: Normal"; the mode page offers both modes as
// picture cards (LONE WOLF first, no chips) and the bottom row of its ways (Godot's four; three while PLAY WITHOUT
// INTERNET is hidden, not as Godot: OWNER CHANGE 15 Dec, LobbyRules.LAN_SHOWN); each card's "?" opens its picture help;
// LONE WOLF's START searches for an opponent (QUICK MATCH); the TEAM box picks the bot's level and DUO; back to
// TRAINING GROUND SOLO at the end.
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
                GStr.Format("the mode card: TRAINING GROUND over the arena and the bot's level (%s)", LabelText(card, "ModeFormat")));
            // The mode page from the mode card: both modes as picture cards, no chips; the ways (three while PLAY WITHOUT
            // INTERNET is hidden: LobbyRules.LAN_SHOWN, OWNER CHANGE 15 Dec).
            yield return Tap(card);
            yield return Settle(0.6);
            VisualElement popup = lobby.Dialogs.Modal;
            VisualElement tg = popup?.Q("Mode_training");
            VisualElement lw = popup?.Q("Mode_lonewolf");
            Check(popup != null && tg != null && lw != null && lw.worldBound.x < tg.worldBound.x,
                "the mode card opens the mode page: LONE WOLF's card, then TRAINING GROUND's");
            Check(popup != null && popup.Q("Difficulty") == null && popup.Q("Sizes") == null && popup.Q("ModeStats") == null,
                "no size or level chips, no numbers on the mode cards");
            VisualElement ways = popup?.Q("ModeWays");
            Check(ways != null && ways.childCount == (LobbyRules.LAN_SHOWN ? 4 : 3) && UiKit.Child(ways, "ModeWay_training") != null
                && (UiKit.Child(ways, "ModeWay_local") != null) == LobbyRules.LAN_SHOWN,
                LobbyRules.LAN_SHOWN ? "the mode page's bottom row: CUSTOM ROOM, PLAY WITHOUT INTERNET, TRAINING, HOW TO PLAY"
                    : "the mode page's bottom row: CUSTOM ROOM, TRAINING, HOW TO PLAY (PLAY WITHOUT INTERNET hidden)");
            yield return Shot("m02b_select_mode");
            yield return TourModeHelp();
            // LONE WOLF.
            popup = lobby.Dialogs.Modal;
            if (popup != null)
            {
                yield return TapArt(popup.Q("Mode_lonewolf"));
                yield return Settle(0.5);
            }
            Check(game.Mode == "lonewolf" && lobby.Dialogs.Modal == null && GV.Str(game.Settings.Get("mode", "")) == "lonewolf",
                "picking LONE WOLF keeps it and closes the page");
            Check(LabelText(card, "ModeName") == MenusRules.LONE_WOLF_NAME && LabelText(card, "ModeFormat") == MenusRules.FORMAT_ARENA
                && game.TeamType() == "solo", "the mode card: LONE WOLF over the arena, SOLO");
            yield return Shot("m02c_lobby_lone_wolf");
            yield return TourLoneWolfStart();
            // And back to TRAINING GROUND.
            yield return Tap(card);
            yield return Settle(0.5);
            popup = lobby.Dialogs.Modal;
            if (popup != null)
            {
                yield return TapArt(popup.Q("Mode_training"));
                yield return Settle(0.5);
            }
            Check(game.Mode == "training" && LabelText(card, "ModeName") == MenusRules.TRAINING_NAME
                && LabelText(card, "ModeFormat") == MenusRules.FORMAT_NORMAL, "TRAINING GROUND is picked again");
            yield return TourTeamBox(card);
        }

        /// <summary>
        /// LONE WOLF's START searches for a random opponent (QUICK MATCH: the search tab at the top with the time and its
        /// X; no popup, no match loads by itself); the X stops the search. TODO(matchmake): the search (NetMatch,
        /// LobbyHooks.Online): until it is in, START answers with a notice that the online play is not available, which
        /// is closed with its OK; the search's checks and PNG are skipped. With it in, its tab and its X are checked
        /// (its search kind standing in for NetMatch.searching and the cloud's seeking).
        /// </summary>
        IEnumerator TourLoneWolfStart()
        {
            const string tabWhat = "LONE WOLF's START shows the QUICK MATCH search tab (no popup)";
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
            Check(FindOverlay() == null, "LONE WOLF's START loads no match");
            if (online)
                yield return Shot("m02d_lone_wolf_start");
            else
                SkipShot("matchmake", "m02d_lone_wolf_start", "the QUICK MATCH search tab after LONE WOLF's START");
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
                Note("LONE WOLF's START without the online play: its notice closed with OK");
                yield return Tap(ok);
                yield return Settle(0.4);
            }
        }

        /// <summary>The TEAM box from the team-type icon at the card's right end: HARD, then DUO (the box stays open on
        /// each pick), then NORMAL and SOLO, and a tap outside closes it.</summary>
        IEnumerator TourTeamBox(VisualElement card)
        {
            yield return Tap(card?.Q("SizeBoxButton"));
            yield return Settle(0.4);
            LobbyDialogs dialogs = lobby.Dialogs;
            VisualElement box = dialogs.SizeBox;
            Check(box != null && box.Q("SizeTile_2") != null && box.Q("LevelTile_HARD") != null && dialogs.Modal == null,
                "the mode card's icon opens the TEAM box (not the mode page)");
            yield return Tap(box?.Q("LevelTile_HARD"));
            yield return Settle(0.4);
            Check(GV.Int(game.Settings.Get("difficulty", 0L)) == 2 && dialogs.SizeBox != null
                && LabelText(card, "ModeFormat") == MenusRules.FORMAT_HARD, "HARD on the TEAM box picks the bot's level");
            box = dialogs.SizeBox;
            yield return Tap(box?.Q("SizeTile_2"));
            yield return Settle(0.4);
            yield return Shot("m02g_size_box");
            // (TRAINING GROUND's DUO plays with bots and shows no group bar.) TODO(social): the group bar (TeamBar,
            // lobby_team.gd): until it is in, the DUO itself is checked and the bar's part is skipped.
            const string duoWhat = "TRAINING DUO: no TEAM bar (bot teammates)";
            VisualElement groupBar = lobby.Q("TeamBar");
            if (groupBar != null)
                Check(game.TeamSize == 2 && game.TeamType() == "duo" && !Shown(groupBar), duoWhat);
            else
            {
                Check(game.TeamSize == 2 && game.TeamType() == "duo", duoWhat);
                Skip("social", "the TEAM bar (TeamBar) is in the lobby, hidden for TRAINING DUO");
            }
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
        /// The "?" on each SELECT MODE card: its picture help (ModeHelp) with a page per PNG, turned by the arrow, a swipe
        /// and a dot; the mode is not picked by it; X (LONE WOLF) and Android back (TRAINING GROUND) go back to SELECT
        /// MODE. TODO(smallui): the picture help (mode_help.gd ModeHelp, LobbyHooks.HelpContent): until it is in, the "?"
        /// opens the help's popup with a stand-in line; the help's own checks and PNGs are skipped, the "?" and the way
        /// back are checked. With it in (an element "ModeHelp") its pages are saved by its arrow (HelpNext); its page
        /// checks need its API and stay skipped.
        /// </summary>
        IEnumerator TourModeHelp()
        {
            foreach (string m in MenusRules.HELP_MODES)
            {
                VisualElement popup = lobby.Dialogs.Modal;
                string modeWas = game.Mode;
                VisualElement q = popup?.Q("Help_" + m);
                Check(q != null && q.layout.width >= UiKit.TOUCH_MIN && q.layout.height >= UiKit.TOUCH_MIN,
                    GStr.Format("the %s card has a ? with a 56 px touch area", m));
                yield return Tap(q);
                yield return Settle(0.5);
                popup = lobby.Dialogs.Modal;
                VisualElement help = popup?.Q("ModeHelp");
                foreach ((string what, string shot) in MenusRules.HelpSteps(m, MenusRules.HELP_PAGES))
                {
                    if (shot == null)
                        Skip("smallui", what);
                    else if (help == null)
                        SkipShot("smallui", shot, what);
                    else
                    {
                        if (shot != MenusRules.HelpShot(m, 1))
                        {
                            yield return Tap(help.Q("HelpNext"));
                            yield return Settle(0.3);
                        }
                        yield return Shot(shot);
                    }
                }
                if (m == "lonewolf")
                    yield return Tap(popup?.Q("Close"));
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
