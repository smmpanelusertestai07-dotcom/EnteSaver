using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Map;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/lobby.gd (main), class Lobby: the main screen's 2D half, built in code by the Lobby scene's entry (App
    /// LobbyEntry, which also builds the 3D stage with the hero on the podium). Laid out as the Godot lobby: the soft
    /// vignette; top left the player card (PlayerCard: picture, level, name with the pencil EditName, LV and the XP
    /// line; a tap opens PROFILE), right of it the wallet bar (WalletBar: COINS and DIAMONDS, LobbyWallets) over the
    /// server's one-line notice (LobbyNotice), FRIENDS and SETTINGS top right; bottom left the bar WARDROBE | PROFILE.
    /// The lower right is the game's own (Tools/ported_from/look.txt): one joined bar (FootBar), its left half the chosen
    /// mode on its map's picture (ModeCard: the mode's name over the arena's, a tap opens the mode page; the team type's
    /// figure at its end, SizeBoxButton, opens the TEAM box), its right half PLAY (StartButton: dimmed with the reason
    /// when the choice cannot start, MATCHING during a search, a member's GroupWaitLeader). No logo stands in the
    /// lobby: the player has read it on the way in. PLAY plays the choice (start_route): TRAINING GROUND
    /// loads the match card at once (SOLO against the bot; DUO / SQUAD with bot teammates against bots), the online
    /// routes go to the online lane's hook (LobbyHooks.Online). Android back closes the top-most layer, else asks
    /// before quitting. The popups are LobbyDialogs'; the pages other lanes build open through LobbyHooks.
    /// While LONE WOLF searches, the search tab hangs from the top centre over everything the lobby opens (SearchTab,
    /// followed every frame: FollowSearch); a group's member follows its leader's mode (OnGroupChanged).
    /// The group's line-up and its name plates are Lobby.Lineup.cs (with App's LobbyStage.Lineup.cs), the chat strip over
    /// the bottom bar and ADD on the right edge Lobby.Chat.cs, the room tab over the screen RoomTab (on the search tab's
    /// layer). The social panel with its arrow tab and the voice pill are the social screens' over this lobby
    /// (SocialLobby: SocialPanel, VoiceButtons.LobbyPill).
    /// </summary>
    public sealed partial class Lobby : VisualElement
    {
        /// <summary>The music while the lobby is up (Audio.play_music("lobby_music", -4.0)).</summary>
        public const string MUSIC = "lobby_music";
        public const double MUSIC_DB = -4.0;

        /// <summary>The team type's figure at the end of the foot's mode: a finger wide (Godot's card: 74 px behind a
        /// divider).</summary>
        public const float TEAM_ICON_W = UiKit.TOUCH_MIN;

        /// <summary>How far the mode's picture runs on under PLAY, whose cut corner shows it: the two halves are one bar.</summary>
        public const float FOOT_UNDER = 20f;

        /// <summary>update_start_gate runs this often (4 times a second).</summary>
        public const double GATE_S = 0.25;

        /// <summary>HERO_X: where the hero stands on the screen (a share of its width); the drag zone is round it.</summary>
        public const float HERO_X = 0.5f;

        /// <summary>MODE_ART: "The art each mode shows (the lobby's foot, the mode page): [texture, the part of it to show]. LONE
        /// WOLF is the two fighters facing off, TRAINING GROUND our hero aiming at a far-off target." Both are this game's own
        /// people in its own hall, wide enough for the mode page (Tools/ported_from/look.txt, THE PICTURES OF THE MODES).</summary>
        public static readonly ReadOnlyDictionary<string, (string path, Rect part)> MODE_ART =
            new ReadOnlyDictionary<string, (string path, Rect part)>(new Dictionary<string, (string path, Rect part)>(StringComparer.Ordinal)
            {
                { "training", (UiKit.LOOK_DIR + "practice.jpg", new Rect(0f, 0f, 1600f, 800f)) },
                { "lonewolf", (UiKit.LOOK_DIR + "duel.jpg", new Rect(0f, 0f, 1600f, 800f)) },
            });

        /// <summary>What LONE WOLF shows when a team plays it: four of our people who run together, not two against each other.</summary>
        public static readonly (string path, Rect part) TEAM_ART = (UiKit.LOOK_DIR + "squad.jpg", new Rect(0f, 0f, 1600f, 800f));

        /// <summary>What TRAINING GROUND shows when COACH SHED is the hall picked for it (it lies with its hall: a match elsewhere has no
        /// part of it in memory).</summary>
        public static readonly (string path, Rect part) SHED_ART = (UiKit.MAP_DIR + "coach_shed/practice.jpg", new Rect(0f, 0f, 1600f, 800f));

        /// <summary>MONSOON BAY's and GUN COUNTER's pictures, taken in the game itself: the land in the water, the counter in the hall.</summary>
        public static readonly (string path, Rect part) BAY_ART = (UiKit.LOOK_DIR + "bay.jpg", new Rect(0f, 0f, 1600f, 800f));
        public static readonly (string path, Rect part) COUNTER_ART = (UiKit.LOOK_DIR + "counter.jpg", new Rect(0f, 0f, 1600f, 800f));

        /// <summary>The large pictures of what PLAY plays. The lobby holds one of them, the one it shows, and a second only while a page
        /// over it shows another (KeepOneArt).</summary>
        public static readonly ReadOnlyCollection<string> LARGE_ART = Array.AsReadOnly(new[]
        {
            MODE_ART["lonewolf"].path, TEAM_ART.path, MODE_ART["training"].path, SHED_ART.path, BAY_ART.path, COUNTER_ART.path,
        });

        /// <summary>Of what a low, wide place cuts away of a mode's picture, this share goes at its upper edge (Godot: half): the
        /// people's heads stand high in it, so the rest goes at their feet.</summary>
        public const float ART_UP = 0.2f;

        /// <summary>The popups and pages (lobby_dialogs.gd).</summary>
        public LobbyDialogs Dialogs { get; }

        /// <summary>_main_ui: the lobby's own controls (kept clear of a camera cutout); popups go over it, on the
        /// lobby itself (Godot's `ui` layer).</summary>
        public VisualElement MainUi { get; private set; }

        /// <summary>The joined bar at the lower right: ModeCard, then PLAY.</summary>
        public VisualElement FootBar { get; private set; }

        PlayPlate play;                         // PLAY and its reason
        public UiButton StartButton => play?.Button;
        public Label StartReason => play?.Reason;
        public UiPanel WaitLeader { get; private set; }
        public Label WaitLabel { get; private set; }
        public UiButton MatchingPlate { get; private set; }
        public UiButton ModeCard { get; private set; }
        public Label ModeName { get; private set; }
        public Label ModeFormat { get; private set; }
        public UiButton SizeBoxButton { get; private set; }

        /// <summary>The match card START opened over the lobby (Loading.start_match); null before.</summary>
        public Loading Match { get; private set; }

        /// <summary>What QUIT does once the lobby's quit steps are done (tree.quit): Application.Quit; tests replace it.</summary>
        public Action QuitGame = Application.Quit;

        /// <summary>The canvas the lobby was built for (get_viewport_rect().size).</summary>
        public Vector2 Viewport { get; private set; }

        double gateT;
        bool firstFrame = true;
        float modeCardOpacity = float.NaN;                  // (not said yet)
        string noticeKind = "", noticeText = "";
        (long deposit, long win, bool known, bool full, int account) walletsSeen = (-2L, -2L, false, false, -1);
        bool fullDue = true;        // PillFx._on_full is due: the first frame, or the server just turned full
        bool fullSeen;              // ServerApi.Full at the last gate

        /// <summary>search_tab: the search tab (lobby_search.gd) on its own layer over everything the lobby opens
        /// (SearchLayer: Godot's CanvasLayer ui.layer + 1), followed every frame (FollowSearch).</summary>
        public SearchTab Search { get; private set; }

        /// <summary>_search_layer: the search tab's layer, kept over the popups, pages and SETTINGS (KeepLayersOnTop).</summary>
        public VisualElement SearchLayer { get; private set; }

        /// <summary>_search_layer.layer: ui.layer + 1 (the lobby's `ui` is a CanvasLayer with the class's own 1).</summary>
        const int SEARCH_LAYER = 2;

        /// <summary>room_tab: "While this phone hosts or sits in a CUSTOM ROOM (in_room_now): a small tab at the top centre ("IN
        /// ROOM n/m") that leads back to the room's page whenever the lobby shows with nothing open over it (_follow_room)."
        /// (UI/Screens/Rooms/RoomTab.cs, beside the search tab on its layer.)</summary>
        public RoomTab RoomTab { get; private set; }

        VisualElement searchHolder;             // the layer's full-rect holder, kept clear of a camera cutout
        string searchWas = "";                  // _search_was: the kind of search the tab shows
        readonly Action cancelSearch;           // cancel_search (the tab's X), made once
        readonly float[] tabLeft = new float[1];    // keep_tabs_clear's `shown`: the search tab's left edge
        readonly float[] roomLeft = new float[1];   // ... the room tab's
        readonly float[] bothLeft = new float[2];   // ... both tabs' (the search tab's, the room tab's)

        public Lobby()
        {
            name = "Lobby";
            Dialogs = new LobbyDialogs(this);
            cancelSearch = CancelSearch;
        }

        static GameState Game => Services.TryGet<GameState>(out var g) ? g : null;

        static ServerApi Server => Services.TryGet<ServerApi>(out var s) ? s : null;

        /// <summary>
        /// _ready (its 2D half): no team match or practice left over (a team match is set up by START or a team
        /// invite), the controls built for a canvas of `viewport`, the lobby music, "[LoneWolf] lobby ready"; START's
        /// place is marked once it is laid out (mark_ui "start"); a player who never set a name is asked for one
        /// (LobbyDialogs.EditName(true)); a match that could not start or ended before its result is explained once
        /// (GameScenes.TakePendingNotice: lobby_friends.gd on_lobby_ready's match_notice).
        /// </summary>
        public void Ready(Vector2 viewport)
        {
            Viewport = viewport;
            UiKit.FullRect(this);
            pickingMode = PickingMode.Ignore;
            var game = Game;
            string tried = GunsPage.Tried;          // (the gun of the training this lobby comes from: back to its page, once)
            GunsPage.Tried = "";
            if (game != null)
            {
                game.TryGun = "";
                game.TeamMatch = new GDict();       // a team match is set up by START or a team invite, never left over
                game.Practice = false;              // the target dummy is the TRAINING button's match only (start_practice)
            }
            LessonStart.Take();                     // (nor is the led first round anybody's but its own match's)
            WolfArena.Game.Bay.BayStart.Take();     // (nor the big map)
            Loading.TakeBoot();                     // (a login after this lobby does not follow the start)
            afterLesson = LessonStart.TakeNext();
            LobbyHooks.BackInLobby?.Invoke(this);
            LobbyHooks.WearAura?.Invoke(this);
            Server?.UnbindPaid();                   // G1: a lobby again: no match is the paid challenge's now
            BuildUi();
            if (LobbyHooks.SettingsNext)
                OpenSettings();                     // (back from the button editor; under what has to be said first)
            LobbyHooks.SettingsNext = false;
            if (game != null && !GV.Truthy(game.Profile.Get("name_set", false)))
                Dialogs.EditName(true);             // (Godot: call_deferred, after the build)
            var notice = GameScenes.TakePendingNotice();    // (taken: shown once, and emptied)
            if (notice.HasValue)        // (over the name editor too: lobby_friends.gd's deferred notice opens in its place)
                Dialogs.Notice(notice.Value.title, notice.Value.text);     // a match that could not start or ended early says why
            SayPaidEnd(notice);
            if (tried.Length != 0 && Dialogs.Modal == null)
                GunsPage.Open(this, tried);
            if (Services.TryGet<IAudio>(out var audio))
                audio.PlayMusic(MUSIC, MUSIC_DB);
            GameMarks.Mark("lobby ready");
            MarkUiLaidOut("start", StartButton);
        }

        /// <summary>A paid match that ended without its results (called off, the other side gone before the first fight, the line lost
        /// for good): its notice also says what becomes of the entry fee, as the game's server settles it (not in Godot:
        /// Tools/ported_from/gap_money.txt A PAID MATCH WITHOUT RESULTS). With no notice (the player left it) nothing is asked.
        /// </summary>
        void SayPaidEnd((string title, string text)? notice)
        {
            var server = Server;
            if (server == null)
                return;
            Label said = notice.HasValue ? Dialogs.Modal?.Q<Label>("NoticeText") : null;
            if (said == null)
            {
                server.ReadPaidEnd(null);
                return;
            }
            string text = notice.Value.text;
            bool calledOff = string.Equals(notice.Value.title, OnlineEnd.CALLED_OFF, StringComparison.Ordinal);
            server.ReadPaidEnd(line => said.text = text + "\n" + RoomTexts.PaidEndText(calledOff, line));
        }

        // ---------------------------------------------------------------- layout

        void BuildUi()
        {
            MainUi = new VisualElement { name = "MainUi", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(MainUi);
            Add(MainUi);
            UiKit.KeepClearOfCutout(MainUi);        // the menus, cards and START stay out of a camera cutout
            // soft vignette so text reads over the 3D; light at the bottom, where the podium's glowing front edge shows
            var top = UiKit.GradientRect(new[]
            {
                (0f, new Color(0f, 0f, 0f, 0.5f)), (0.16f, new Color(0f, 0f, 0f, 0f)),
                (0.9f, new Color(0f, 0f, 0f, 0f)), (1f, new Color(0f, 0f, 0f, 0.25f)),
            });
            top.name = "Vignette";
            top.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(top);
            MainUi.Add(top);
            BuildTopBar(MainUi);
            BuildRightColumn(MainUi);
            BuildBottomBar(MainUi);
            BuildChatStrip(MainUi);                 // [sp-lineup] ChatStrip (lobby.gd _build_ui)
            BuildAddButton(MainUi);                 // [sp-lineup] AddFriendButton
            BuildPlates(MainUi);                    // [sp-lineup] HeroPlate (lobby.gd _build_ui)
            BuildSearchLayer();
        }

        /// <summary>
        /// The search tab hangs over everything the lobby opens (WARDROBE, PROFILE, SETTINGS, popups), so the search
        /// stays in sight and its X in reach while the player looks around: SearchLayer (full rect, touches pass)
        /// holds a full-rect holder kept clear of a camera cutout with the tab in it. LobbyCoins.keep_tabs_clear:
        /// the tab stands clear of the wallet bar (the search tab beside the man's head: LobbyRules.SearchLeft), and the notice line runs up
        /// to the tab while it shows (PlaceTopTabs).
        /// </summary>
        void BuildSearchLayer()
        {
            SearchLayer = new VisualElement { name = "SearchLayer", pickingMode = PickingMode.Ignore };
            UiLayout.MarkCanvasLayer(SearchLayer, SEARCH_LAYER);    // (no Control over SETTINGS: SettingsPanel.Covered)
            UiKit.FullRect(SearchLayer);
            Add(SearchLayer);
            searchHolder = new VisualElement { name = "SearchHolder", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(searchHolder);
            SearchLayer.Add(searchHolder);
            UiKit.KeepClearOfCutout(searchHolder);
            Search = new SearchTab();
            searchHolder.Add(Search);
            RoomTab = new RoomTab(OpenRoomPage);
            searchHolder.Add(RoomTab);
            searchHolder.RegisterCallback<GeometryChangedEvent>(_ => PlaceTopTabs());     // (holder.resized)
        }

        /// <summary>keep_tabs_clear's place: the search tab beside the man's head (LobbyRules.SearchLeft), the room's right of the wallet
        /// bar (TabShift), and the notice line's width up to the one that shows (LobbyRules.NoticeW), on a holder laid out
        /// (GeometryChangedEvent), a tab shown or hidden, or the line-up come or gone (he stands further left in it).</summary>
        void PlaceTopTabs()
        {
            if (searchHolder == null)
                return;
            float w = searchHolder.layout.width;
            if (float.IsNaN(w) || w <= 0f)
                w = Viewport.x;             // (not laid out yet: the canvas the lobby was built for)
            PlaceTopTabs(w);
        }

        /// <summary>keep_tabs_clear's place on a holder `holderW` wide (tests).</summary>
        public void PlaceTopTabs(float holderW)
        {
            if (Search == null)
                return;
            tabLeft[0] = LobbyRules.SearchLeft(holderW, SearchTab.TAB_W, LineupRules.HeroX(lineupOn));
            Search.style.marginLeft = tabLeft[0] - holderW * 0.5f;      // (anchored to the middle)
            bool roomShown = false;
            if (RoomTab != null)
            {
                float rw = RoomTab.TAB_W;
                float rshift = LobbyRules.TabShift(holderW, rw);
                RoomTab.style.marginLeft = -rw * 0.5f + rshift;
                roomLeft[0] = holderW * 0.5f - rw * 0.5f + rshift;
                roomShown = UiLayout.IsVisible(RoomTab);
            }
            if (NoticeLine != null)
            {
                bothLeft[0] = tabLeft[0];
                bothLeft[1] = roomLeft[0];
                NoticeLine.style.width = LobbyRules.NoticeW(Search.IsShown ? (roomShown ? bothLeft : tabLeft) : roomShown ? roomLeft : null);
                RedrawOf(NoticeLine);
            }
        }

        /// <summary>_build_right_column, in the game's own arrangement: one joined bar (FootBar: LobbyRules.FOOT_LEFT ..
        /// FOOT_RIGHT of the width), at its left the mode (BuildModeCard), at its right PLAY with its StartReason line, a
        /// member's GroupWaitLeader in PLAY's place and the greyed MatchingPlate during a search.</summary>
        void BuildRightColumn(VisualElement root)
        {
            var bed = new Canvas2D { name = "FootBed", pickingMode = PickingMode.Ignore };
            bed.Draw += DrawFootBed;
            UiKit.Anchor(bed, LobbyRules.FOOT_LEFT, 1f, 1f, 1f, -FOOT_BED.x, -FOOT_BED.y, 0f, 0f);
            root.Add(bed);
            FootBar = new VisualElement { name = "FootBar", pickingMode = PickingMode.Ignore };
            UiKit.Anchor(FootBar, LobbyRules.FOOT_LEFT, 1f, LobbyRules.FOOT_RIGHT, 1f, 0f, -LobbyRules.FOOT_GAP - LobbyRules.FOOT_H,
                0f, -LobbyRules.FOOT_GAP);
            root.Add(FootBar);
            BuildModeCard(FootBar);
            var least = new Vector2(180f, LobbyRules.FOOT_H);
            play = new PlayPlate("StartButton", "StartReason", 54, least);
            PutInFoot(StartButton);
            StartButton.Pressed += PressStart;
            // A member's phone shows who starts in PLAY's place.
            WaitLeader = new UiPanel { name = "GroupWaitLeader" };
            WaitLeader.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
            UiLayout.SetMouseFilter(WaitLeader, UiLayout.MOUSE_FILTER_STOP);
            UiLayout.SetVisible(WaitLeader, false);
            // (not as Godot, whose plate only said for whom he waits: he says here whether he is ready, Lobby.Ready.cs)
            WaitLabel = UiKit.Ellipsis(UiKit.Label("", 15, UiKit.INK, "heavy"));
            WaitLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            WaitLabel.pickingMode = PickingMode.Ignore;
            UiKit.Anchor(WaitLabel, 0f, 1f, 1f, 1f, 8f, -30f, -8f, -8f);
            WaitLeader.Add(WaitLabel);
            BuildReady();
            PutInFoot(WaitLeader);
            // While a search runs, PLAY sleeps (the search tab at the top cancels it).
            MatchingPlate = UiKit.HeroButton(LobbyRules.MATCHING, 36, least, "waiting");
            MatchingPlate.name = "MatchingPlate";
            MatchingPlate.Disabled = true;
            UiLayout.SetVisible(MatchingPlate, false);
            PutInFoot(MatchingPlate);
            RefreshMode();
        }

        /// <summary>The dark bed behind the bar: how far it begins left of it and how high it is (px), and how dark it is at the
        /// screen's foot. PLAY and the mode's words stand out from the bright wet ground.</summary>
        public static readonly Vector2 FOOT_BED = new Vector2(68f, 168f);
        /// <summary>... it is this dark where the bar begins, FOOT_BED_RISE px under its own upper edge.</summary>
        public const float FOOT_BED_BAR = 0.7f, FOOT_BED_RISE = 60f;
        public const float FOOT_BED_DARK = 0.9f;        // (the screen mixes light, not numbers: a bright ground needs this much)

        // nothing at its upper edge and at its left one, dark from the bar's upper edge to the screen's foot
        public static void DrawFootBed(ICanvas2D ci)
        {
            var s = ci.Size;
            Bed(ci, 0f, FOOT_BED_RISE, 0f, FOOT_BED_BAR, s.x);
            Bed(ci, FOOT_BED_RISE, s.y, FOOT_BED_BAR, FOOT_BED_DARK, s.x);
        }

        // one strip of the bed from y0 to y1, `a0` and `a1` dark there: its left end fades out, the rest is even
        static void Bed(ICanvas2D ci, float y0, float y1, float a0, float a1, float w)
        {
            Color none = UiColor.WithAlpha(UiKit.INK, 0f), up = UiColor.WithAlpha(UiKit.INK, a0), down = UiColor.WithAlpha(UiKit.INK, a1);
            veilPts[0] = new Vector2(0f, y0);
            veilPts[1] = new Vector2(FOOT_BED.x, y0);
            veilPts[2] = new Vector2(FOOT_BED.x, y1);
            veilPts[3] = new Vector2(0f, y1);
            veilCols[0] = veilCols[3] = none;
            veilCols[1] = up;
            veilCols[2] = down;
            ci.DrawPolygon(veilPts, veilCols);
            veilPts[0] = new Vector2(FOOT_BED.x, y0);
            veilPts[1] = new Vector2(w, y0);
            veilPts[2] = new Vector2(w, y1);
            veilPts[3] = new Vector2(FOOT_BED.x, y1);
            veilCols[0] = veilCols[1] = up;
            veilCols[2] = veilCols[3] = down;
            ci.DrawPolygon(veilPts, veilCols);
        }

        /// <summary>PLAY's place, the bar's right part.</summary>
        void PutInFoot(VisualElement e)
        {
            UiKit.Anchor(e, LobbyRules.FOOT_MODE, 0f, 1f, 1f);
            FootBar.Add(e);
        }

        /// <summary>The bar's left part: the mode's name (ModeName) over the arena's (ModeFormat) on the map's picture, the
        /// team type's figure at its end (SizeBoxButton); a tap opens the mode page (a CUSTOM ROOM's page in a room; a
        /// notice during a search), the figure the TEAM box. It runs FOOT_UNDER px on under PLAY.</summary>
        void BuildModeCard(VisualElement root)
        {
            ModeCard = DrawnButton("ModeCard", DrawModeCard);
            UiKit.Anchor(ModeCard, 0f, 0f, LobbyRules.FOOT_MODE, 1f, 0f, 0f, FOOT_UNDER, 0f);
            ModeCard.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                if (InRoom())
                {
                    OpenRoomPage();         // (dimmed in a room: the room's page holds its mode)
                    return;
                }
                if (SearchKind().Length != 0)
                {
                    Dialogs.Notice("SELECT MODE", LobbyRules.CANCEL_SEARCH_FIRST);
                    return;
                }
                Dialogs.SelectMode();
            };
            root.Add(ModeCard);
            var text = new UiBox(true) { name = "ModeText", pickingMode = PickingMode.Ignore };
            text.Separation = -2;
            text.style.position = Position.Absolute;
            text.style.left = 20f;
            text.style.top = 10f;
            text.style.right = FOOT_UNDER + TEAM_ICON_W;
            text.style.height = 66f;
            ModeCard.Add(text);
            // (a Label's own alignment, left and top: a UiButton centres its text and its children would inherit that)
            ModeName = UiKit.Ellipsis(UiKit.Shadowed(UiKit.Label("", 30, UiKit.TEXT, "heavy")));
            ModeName.name = "ModeName";
            ModeName.style.unityTextAlign = TextAnchor.UpperLeft;
            text.AddChild(ModeName);
            ModeFormat = UiKit.Ellipsis(UiKit.Label("", 17, UiKit.TEXT, "semi"));
            ModeFormat.name = "ModeFormat";
            ModeFormat.style.unityTextAlign = TextAnchor.UpperLeft;
            text.AddChild(ModeFormat);
            // _build_size_box_button: the chosen type's figure on a small dark plate, light teal while held or while the TEAM box
            // is open
            SizeBoxButton = DrawnButton("SizeBoxButton", (ci, b) =>
            {
                var c = ci.Size * 0.5f;
                bool hot = b.IsHovered() || b.IsPressed() || Dialogs.SizeBox != null;
                UiKit.HeroPoints(new Rect(c.x - 23f, c.y - 25f, 46f, 50f), 8f, modePts);
                ci.DrawColoredPolygon(modePts, UiColor.WithAlpha(UiKit.INK, b.IsPressed() ? 0.85f : 0.55f));
                HudDraw.Icon(ci, HudDraw.Tex("v_team_" + TeamType()), c, new Vector2(40f, 40f), hot ? UiKit.ACCENT_LINE : UiKit.TEXT);
            });
            UiKit.Anchor(SizeBoxButton, 1f, 0f, 1f, 1f, -TEAM_ICON_W - FOOT_UNDER, 0f, -FOOT_UNDER, 0f);
            SizeBoxButton.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                if (Dialogs.SizeBox != null)
                    Dialogs.CloseSizeBox();
                else
                    Dialogs.OpenSizeBox();
                RedrawOf(SizeBoxButton);
            };
            ModeCard.Add(SizeBoxButton);
        }

        /// <summary>The mode's two lines end before this (px from the bar's left end; the longest: "Cargo Cage  ·  Bot: Normal").</summary>
        public const float MODE_WORDS = 204f;

        /// <summary>How soon after the words the plate's colour is gone from the picture (px).</summary>
        public const float SIGN_FALL = 60f;

        static readonly Vector2[] modePts = new Vector2[5], signLine = new Vector2[6], veilPts = new Vector2[4];
        static readonly Color[] veilCols = new Color[4];

        /// <summary>_draw_mode_card in the game's own look, a painted sign: one dark plate with the house cut, the map's picture
        /// on its right part coming out from under the plate's own colour (solid where the words stand), a thin cream line
        /// inside the edge (light teal while touched) and the teal foot that leads on to PLAY.</summary>
        void DrawModeCard(ICanvas2D ci, UiButton c)
        {
            var game = Game;
            DrawModeSign(ci, LobbyRules.Picked(game), c.IsHovered(), c.IsPressed(), TeamType(), GameMaps.OfPractice(game));
        }

        /// <summary>DrawModeCard for a mode, a team type and TRAINING GROUND's hall (tests): the words stand on the first MODE_WORDS px, where at least
        /// 0.8 of the ground is the plate's own colour.</summary>
        public static void DrawModeSign(ICanvas2D ci, string mode, bool hot, bool held, string type = "solo", int hall = Maps.First)
        {
            var s = ci.Size;
            float cut = UiKit.HeroCut(s.y), from = s.x * 0.26f, words = Mathf.Max(s.x * 0.62f, MODE_WORDS);
            UiKit.HeroPoints(new Rect(Vector2.zero, s), cut, modePts);
            ci.DrawColoredPolygon(modePts, UiKit.CARD);
            DrawModeArt(ci, mode, new Rect(from, 0f, s.x - from, s.y), type, hall);
            Veil(ci, from, words, s.y, 1f, 0.8f);
            Veil(ci, words, Mathf.Min(words + SIGN_FALL, s.x), s.y, 0.8f, 0.05f);       // (then the picture is clear)
            if (held)
                ci.DrawColoredPolygon(modePts, new Color(0f, 0f, 0f, 0.2f));
            UiKit.HeroPoints(new Rect(4f, 4f, s.x - FOOT_UNDER - 8f, s.y - 12f), cut - 2f, modePts);
            for (int i = 0; i < 5; i++)
                signLine[i] = modePts[i];
            signLine[5] = modePts[0];
            ci.DrawPolyline(signLine, held || hot ? UiKit.ACCENT_LINE : UiColor.WithAlpha(UiKit.LINE, 0.45f), 1.5f, true);
            ci.DrawRect(new Rect(0f, s.y - 4f, s.x, 4f), UiColor.WithAlpha(UiKit.LINE, 0.34f));
        }

        /// <summary>The plate's colour over the picture from x0 (`a0` of it) to x1 (`a1`), `h` tall.</summary>
        static void Veil(ICanvas2D ci, float x0, float x1, float h, float a0, float a1)
        {
            veilPts[0] = new Vector2(x0, 0f);
            veilPts[1] = new Vector2(x1, 0f);
            veilPts[2] = new Vector2(x1, h);
            veilPts[3] = new Vector2(x0, h);
            veilCols[0] = veilCols[3] = UiColor.WithAlpha(UiKit.GLASS, 0.76f * a0);
            veilCols[1] = veilCols[2] = UiColor.WithAlpha(UiKit.GLASS, 0.76f * a1);
            ci.DrawPolygon(veilPts, veilCols);
        }

        /// <summary>_own_pick: "A member's own mode and team type from before it followed its group's leader ({} when
        /// it follows nobody): given back when it leaves the group (on_group_changed). Kept across the lobby built
        /// again after a match (static)."</summary>
        internal static (string mode, int size, bool duel)? ownPick;

        string groupGid = "";       // _group_gid: the group whose mode this phone (its leader) has set

        /// <summary>
        /// on_group_changed: "The group changed (Cloud.group_changed): a member's mode card follows the leader's
        /// choice, the leader's choice goes to a new group, then [...] START's place follow[s]." A member keeps its own
        /// pick first (ownPick) and takes the group's mode, size and DUEL (LobbyRules.MemberDuel); out of the group it
        /// followed it gets its own back (saved). The online lane calls it on Cloud.group_changed and once when the
        /// lobby is up (a group from before this lobby); a member's pick on SELECT MODE calls it too. (The group's
        /// line-up and plates follow Cloud.group_changed themselves: Lobby.Lineup.cs, ShowGroupMembers.)
        /// </summary>
        public void OnGroupChanged()
        {
            var game = Game;
            var online = LobbyHooks.Online;
            if (game == null)
                return;
            var g = online?.Group() ?? new GDict();
            string gid = GV.Str(g.Get("gid", ""));
            if (IsMember())
            {
                if (ownPick == null)
                    ownPick = (game.Mode, game.TeamSize, game.Duel);       // (given back on leaving)
                string m = GV.Str(g.Get("mode", game.Mode));
                long n = GV.Int(g.Get("size", (long)game.TeamSize));
                bool d = LobbyRules.MemberDuel(g, InRoom(), GroupPlayers());
                if (GameState.MODE_NAMES.ContainsKey(m) && GameState.TEAM_SIZES.Contains(n)
                    && (!string.Equals(m, game.Mode, StringComparison.Ordinal) || n != game.TeamSize || d != game.Duel))
                {
                    game.Mode = m;
                    game.TeamSize = (int)n;
                    game.Duel = d;
                    RefreshMode();
                }
            }
            else if (ownPick != null)
            {
                // Out of the group it followed: this player's own mode and team type again (a DUEL the leader picked
                // does not stay on the card of a player who has no group).
                var own = ownPick.Value;
                game.Mode = own.mode;
                game.TeamSize = own.size;
                game.Duel = own.duel;
                ownPick = null;
                game.SaveSettings();
                RefreshMode();
            }
            if (!IsMember() && gid.Length != 0 && !string.Equals(gid, groupGid, StringComparison.Ordinal))
            {
                // (set first: set_group_mode emits group_changed at once, which comes back here)
                groupGid = gid;
                online?.SetGroupMode(game.Mode, game.TeamSize, game.Duel);
            }
            groupGid = gid;
            UpdateStartGate();
        }

        /// <summary>_refresh_mode: "The mode card follows Game.mode, the team type and the bot's level (the TEAM box,
        /// SELECT MODE)", the open mode page too, then PLAY's gate.</summary>
        public void RefreshMode()
        {
            var game = Game;
            string m = LobbyRules.Picked(game);
            ModeName.text = LobbyRules.PickName(m);
            ModeName.style.fontSize = SocialProfile.FitSize(ModeName.text, "heavy", 30, 21, MODE_WORDS - 20f);      // (TRAINING GROUND is long)
            ModeFormat.text = LobbyRules.ModeLine(m, LobbyRules.Difficulty(game), Halls.PracticeWord(game), bayReal);
            RedrawOf(ModeCard);
            RedrawOf(SizeBoxButton);
            Dialogs.Modes?.Refresh();
            artGoesIn = ART_GOES;
            UpdateStartGate();
        }

        /// <summary>The mode card's team type (Game.team_type()).</summary>
        static string TeamType()
        {
            var game = Game;
            return LobbyRules.PickType(game, LobbyRules.Picked(game));
        }

        /// <summary>So many frames after another picture is shown (the card and the page have drawn it by then) the one before goes out of
        /// memory.</summary>
        public const int ART_GOES = 3;
        int artGoesIn;
        bool bayReal;                       // (as the card says it: MONSOON BAY looks for real players)

        // how many of the large pictures are in memory now
        static int ArtHeld()
        {
            int n = 0;
            for (int i = 0; i < LARGE_ART.Count; i++)
                if (UiKit.Holds(LARGE_ART[i]))
                    n++;
            return n;
        }

        /// <summary>Of the large pictures (LARGE_ART) only the one PLAY's mode shows stays in memory; one asked for again is loaded
        /// again.</summary>
        public static void KeepOneArt()
        {
            var game = Game;
            string kept = ArtOf(LobbyRules.Picked(game), TeamType(), GameMaps.OfPractice(game)).path;
            foreach (string path in LARGE_ART)
                if (!string.Equals(path, kept, StringComparison.Ordinal))
                    UiKit.Unload(path);
        }

        /// <summary>
        /// draw_mode_art: "Draws a mode's art into `dest` of `ci`, cut from its MODE_ART part to dest's shape
        /// (centred)"; without the texture the plain ground. (Not centred in its height here: ART_UP.)
        /// </summary>
        public static void DrawModeArt(ICanvas2D ci, string m, Rect dest, string type = "solo", int hall = Maps.First)
        {
            var art = ArtOf(m, type, hall);
            if (!DrawArt(ci, art.path, art.part, dest, Color.white))
                DrawNoArt(ci, m, dest, 0.5f);
        }

        /// <summary>Where a mode's picture would stand while it is not in: the plain ground, and the icon of what has one
        /// (MONSOON BAY, GUN COUNTER) in its middle, `share` of the place's height.</summary>
        public static void DrawNoArt(ICanvas2D ci, string m, Rect dest, float share)
        {
            ci.DrawRect(dest, LobbyRules.IsWay(m) ? UiKit.CARD : UiKit.INK);
            if (!LobbyRules.IsWay(m))
                return;
            string icon = string.Equals(m, LobbyRules.BAY, StringComparison.Ordinal) ? LobbyRules.BAY_WAY.icon : LobbyRules.COUNTER_WAY.icon;
            float s = Mathf.Min(dest.height, dest.width) * share;
            HudDraw.Icon(ci, UiKit.IconTexture(icon), dest.center, new Vector2(s, s), UiColor.WithAlpha(UiKit.TEXT, 0.55f));
        }

        /// <summary>A picture's `part` over `dest`, cut to its shape (ART_UP) and multiplied with `tint`; false: there is no such
        /// picture.</summary>
        public static bool DrawArt(ICanvas2D ci, string path, Rect part, Rect dest, Color tint)
        {
            var tex = UiKit.Texture(path);
            if (tex == null)
                return false;
            var src = part;
            float want = dest.width / Mathf.Max(dest.height, 1f);
            if (src.width / src.height > want)
            {
                float w = src.height * want;
                src = new Rect(src.x + (src.width - w) * 0.5f, src.y, w, src.height);
            }
            else
            {
                float h = src.width / want;
                src = new Rect(src.x, src.y + (src.height - h) * ART_UP, src.width, h);
            }
            ci.DrawTextureRectRegion(tex, dest, src, tint);
            return true;
        }

        /// <summary>The picture of a mode for a team type ("solo", "duel", "duo", "squad") and the hall that TRAINING GROUND is played
        /// in (Maps; the other modes have one).</summary>
        public static (string path, Rect part) ArtOf(string m, string type, int hall = Maps.First)
        {
            if (hall == Maps.CoachShed && string.Equals(m, "training", StringComparison.Ordinal))
                return SHED_ART;
            if (LobbyRules.IsWay(m))
                return string.Equals(m, LobbyRules.BAY, StringComparison.Ordinal) ? BAY_ART : COUNTER_ART;
            bool team = string.Equals(type, "duo", StringComparison.Ordinal) || string.Equals(type, "squad", StringComparison.Ordinal);
            if (team && string.Equals(m, "lonewolf", StringComparison.Ordinal))
                return TEAM_ART;
            return MODE_ART.TryGetValue(m ?? "", out var found) ? found : MODE_ART[GameState.DEFAULT_MODE];
        }

        // ---------------------------------------------------------------- START

        /// <summary>
        /// _start: "START plays the mode on the card with its team type (start_route): TRAINING GROUND loads the match at
        /// once (SOLO: against the bot; DUO / SQUAD: the player and bot teammates against bots); LONE WOLF SOLO searches
        /// for a random player (QUICK MATCH, NetMatch), DUEL plays the friend in a group of two (start_duel), DUO / SQUAD
        /// the group's match or search (start_group). A type that cannot start now leaves START dimmed with the reason
        /// on it (start_gate); a tap on it shows the way on [...]" An online route on a version the server no longer
        /// takes shows UPDATE NEEDED instead; the online routes themselves are the online lane's (StartOnline).
        /// </summary>
        public void PressStart()
        {
            Loading.Asked();
            if (StartButton.Disabled)
                return;
            if (InRoom())
            {
                OpenRoomPage();             // (in a room START reads IN ROOM: it never starts another match there)
                return;
            }
            if (IsMember())
                return;                     // (a member's START is the leader's: GroupWaitLeader shows instead)
            var game = Game;
            if (game == null)
                return;
            int size = game.TeamSize;
            int groupN = GroupPlayers();
            string route = LobbyRules.StartRoute(game.Mode, size, GameState.TEAMS_ONLINE, groupN, game.Duel);
            var server = Server;
            if (game.Way.Length == 0 && LobbyRules.IsOnlineRoute(route) && server != null && server.UpdateNeeded())
            {
                LobbyWallets.UpdatePanel(this);     // (a version the server no longer takes: online play waits for the update)
                return;
            }
            string way = game.Way;
            // (not in Godot: a cup of his starts soon or runs: asked once, then this press again; the big map and the gun counter ask
            // where they start)
            if (way.Length == 0 && (LobbyRules.IsOnlineRoute(route) || route.StartsWith("training", StringComparison.Ordinal))
                && CupsHooks.AsksFirst(this, PressStart))
                return;
            if (LobbyHooks.FirstLesson && game.LessonDue() && groupN < 2 && (way.Length != 0 || LobbyRules.IsLessonRoute(route)))
            {
                StartLesson(true);                      // (a new player's first PLAY)
                return;
            }
            if (way.Length != 0)
            {
                if (string.Equals(way, LobbyRules.BAY, StringComparison.Ordinal))
                    StartBay();
                else
                    StartCounter();
                return;
            }
            switch (route)
            {
                case "duel_invite":
                    InviteForDuel();
                    break;
                case "duel_group":
                    Dialogs.Notice("DUEL", LobbyRules.DuelGroupText(groupN));
                    break;
                case "solo_group":
                    Dialogs.Notice("SOLO", LobbyRules.SOLO_GROUP_TEXT);
                    break;
                case "team_later":
                    Dialogs.Notice(LobbyRules.TEAM_LATER_TITLE, LobbyRules.TEAM_LATER_TEXT);
                    break;
                case "training_team":
                    var team = LobbyRules.OfflineMatch(size, "training", easyOnce ? 0 : LobbyRules.Difficulty(game),
                        GV.Str(game.Profile.Get("name", "")), GV.Str(game.Profile.Get("bundle", "")));
                    if (!GameScenes.ArenaIn(team))
                    {
                        var (t, text) = GameScenes.ArenaMissing(team);      // (no team arena in this build: no match)
                        Dialogs.Notice(t, text);
                        break;
                    }
                    game.TeamMatch = team;
                    LoadMatch();
                    break;
                case "training":
                    game.TeamMatch = new GDict();
                    LoadMatch();
                    break;
                default:
                    if (!AsksAboutReady(groupN, () => StartOnline(route, size, groupN)))
                        StartOnline(route, size, groupN);
                    break;
            }
        }

        /// <summary>
        /// The online routes (quick, duel, duel_invite, team_search): no team match left over (NetMatch.open, start_duel
        /// and start_group clear it); start_group's FILL EMPTY PLACES check (the setting team_fill, on by default: off,
        /// a start that needs places filled says why instead); then the online lane's hook (LobbyHooks.Online.Start:
        /// the search or the match ticket; the app's is LobbyOnline, App/MatchmakeHooks.cs), whose refusal is a notice.
        /// Without the online lane (LobbyHooks.Online null) a notice says online play is not available right now.
        /// </summary>
        void StartOnline(string route, int size, int groupN)
        {
            var game = Game;
            if (!string.Equals(route, "duel_invite", StringComparison.Ordinal))
                game.TeamMatch = new GDict();
            string title = OnlineTitle(route, size);
            if (string.Equals(route, "team_search", StringComparison.Ordinal))
            {
                int n = Math.Max(groupN, 1);
                if (!GV.Truthy(game.Settings.Get("team_fill", true)) && LobbyRules.FillNeeded(size, n) && !InRoom())
                {
                    var (t, text) = LobbyRules.FillOffNotice(size);
                    Dialogs.Notice(t, text);
                    return;
                }
            }
            var online = LobbyHooks.Online;
            if (online == null)
            {
                Dialogs.Notice(title, ServerApi.CLOSED_TEXT);
                return;
            }
            string why = online.Start(this, route, size) ?? "";
            if (why.Length != 0)
                Dialogs.Notice(title, why);
            UpdateStartGate();
        }

        /// <summary>invite_for_duel: "DUEL picked and no friend in the group: the social panel's friends, whose "+"
        /// invites one into a group of two (online teams on, not in a room; else FRIENDS)." (The social panel is the
        /// online lane's: its kind "social", LobbyHooks.OpenFriends.)</summary>
        public void InviteForDuel()
        {
            OpenFriends(GameState.TEAMS_ONLINE && !InRoom() ? "social" : "friends");
        }

        /// <summary>The notices' title for an online route: "DUEL" (start_duel), "LONE WOLF DUO" / "LONE WOLF SQUAD"
        /// (start_group), else "LONE WOLF SOLO".</summary>
        public static string OnlineTitle(string route, int size)
        {
            if (string.Equals(route, "duel", StringComparison.Ordinal) || string.Equals(route, "duel_invite", StringComparison.Ordinal))
                return "DUEL";
            string type = GameState.SIZE_TYPES.TryGetValue(size, out string t) ? t
                : string.Equals(route, "team_search", StringComparison.Ordinal) ? "duo" : "solo";     // (start_group: "duo")
            return GStr.Format("LONE WOLF %s", LobbyRules.TypeName(type));
        }

        /// <summary>
        /// start_practice: "The mode page's TRAINING button: the target dummy at once (Game.practice for this match only:
        /// endless HP, no zone, no clock, nothing counted), whatever the mode card holds; not while a search runs or
        /// for a group member (the leader's lobby)."
        /// </summary>
        public void StartPractice() => StartPractice("");

        /// <summary>The same with the gun `gun` in hand, without the gun pick (the page GUNS' TRY IT; "": as ever), and the way back
        /// to that page (Ready).</summary>
        public void StartPractice(string gun)
        {
            if (!MayGo(LobbyRules.PRACTICE_TITLE, LobbyRules.PRACTICE_MEMBER_TEXT) || CupsHooks.AsksFirst(this, () => StartPractice(gun)))
                return;
            Dialogs.CloseModal();
            var game = Game;
            if (game == null)
                return;
            game.Practice = true;
            game.TeamMatch = new GDict();
            game.TryGun = gun;
            LoadMatch();
            GunsPage.Tried = game.TryGun;           // ("" when it may not start: LoadMatch)
        }

        LessonAfter afterLesson;        // what the led round's SKIP or its last page leaves for this lobby to do

        /// <summary>The led first round at once (Game/Arena/Arena.Lesson.cs), under the same conditions as TRAINING: a new player's
        /// first PLAY, and PLAY THE LESSON on HOW TO PLAY.</summary>
        public void StartLesson(bool byPlay = false)
        {
            if (!MayGo(LobbyRules.LESSON_TITLE, LobbyRules.LESSON_MEMBER_TEXT) || CupsHooks.AsksFirst(this, () => StartLesson(byPlay)))
                return;
            CloseLayers();
            var game = Game;
            if (game == null)
                return;
            game.Practice = false;
            game.TeamMatch = new GDict();
            LessonStart.Ask(byPlay);
            LoadMatch();
            if (!StartButton.Disabled)
                LessonStart.Take();             // (a paid challenge holds this phone: LoadMatch said so)
        }

        bool easyOnce;                  // the match PLAY starts now has its bots on EASY, whatever BOT LEVEL says

        // PLAY presses itself once the lobby stands with nothing open over it: as the mode card says, or for a real player whatever it
        // says, or for the first team fight against bots: they are on EASY this once, his BOT LEVEL stays as it is.
        void PlayAfterLesson()
        {
            bool real = afterLesson == LessonAfter.RealPlayer, squad = afterLesson == LessonAfter.Squad;
            afterLesson = LessonAfter.Nothing;
            var game = Game;
            if (game == null)
                return;
            if (squad)
            {
                game.TeamSize = 4;
                game.Duel = false;
                Dialogs.Choose("training");
                easyOnce = true;
                PressStart();
                easyOnce = false;
                return;
            }
            if (real && (game.Way.Length != 0
                || !LobbyRules.FindsAPlayer(LobbyRules.StartRoute(game.Mode, game.TeamSize, GameState.TEAMS_ONLINE, GroupPlayers(), game.Duel))))
            {
                game.TeamSize = 1;
                game.Duel = false;
                Dialogs.Choose("lonewolf");
            }
            PressStart();
        }

        /// <summary>PLAY of MONSOON BAY, under the same conditions as TRAINING: real players are looked for while the server says that it is
        /// open (LobbyOnline.Bay.cs), else the match on the big map against bots at once.</summary>
        public void StartBay()
        {
            if (!MayGo(LobbyRules.BAY_WAY.text, LobbyRules.BAY_MEMBER_TEXT))
                return;
            string why = Server?.LocalMatchWhy() ?? "";
            if (why.Length != 0)
            {
                Dialogs.Notice(ServerApi.PAID_MATCH_TITLE, why);
                return;
            }
            if (CupsHooks.AsksFirst(this, StartBay))
                return;
            Dialogs.CloseModal();
            if (LobbyHooks.BayOpen)
            {
                ((IBayOnline)LobbyHooks.Online).StartBay(this);
                return;
            }
            var game = Game;
            if (game != null)
                game.Practice = false;
            WolfArena.Game.Bay.BayStart.Go();
            LoadMatch();
        }

        /// <summary>PLAY of GUN COUNTER: four against four with bots and a counter before every round (Arena.Shop.cs).</summary>
        public void StartCounter()
        {
            var game = Game;
            if (game == null || !MayGo(LobbyRules.COUNTER_WAY.text, LobbyRules.COUNTER_MEMBER_TEXT))
                return;
            string why = Server?.LocalMatchWhy() ?? "";
            if (why.Length != 0)
            {
                Dialogs.Notice(ServerApi.PAID_MATCH_TITLE, why);
                return;
            }
            if (CupsHooks.AsksFirst(this, StartCounter))
                return;
            var team = LobbyRules.OfflineMatch(4, "training", LobbyRules.Difficulty(game),
                GV.Str(game.Profile.Get("name", "")), GV.Str(game.Profile.Get("bundle", "")));
            team["shop"] = true;
            if (!GameScenes.ArenaIn(team))
            {
                var (t, text) = GameScenes.ArenaMissing(team);
                Dialogs.Notice(t, text);
                return;
            }
            Dialogs.CloseModal();
            game.Practice = false;
            game.TeamMatch = team;
            LoadMatch();
        }

        // Whether the target dummy or the big map may start now: no room, no search, no duel's answer awaited, no group's member; a
        // notice under `title` says why not.
        bool MayGo(string title, string memberText)
        {
            if (InRoom())
            {
                OpenRoomPage();             // (a match here would close the room for everyone in it)
                return false;
            }
            if (SearchKind().Length != 0)
            {
                Dialogs.Notice(title, LobbyRules.CANCEL_SEARCH_FIRST);
                return false;
            }
            if ((LobbyHooks.Online != null && LobbyHooks.Online.DuelWaiting())
                || (Services.TryGet(out Cloud cloud) && cloud.WaitingForId().Length != 0))
            {
                Dialogs.Notice(title, LobbyRules.WAIT_DUEL_FIRST);   // (a challenge out: its match may start any moment)
                return false;
            }
            if (IsMember())
            {
                Dialogs.Notice(title, memberText);
                return false;
            }
            return !StartButton.Disabled;
        }

        /// <summary>load_match: "The match on this phone loads now (Game.team_match set by the caller: {} for the 1 vs
        /// 1). Not while a paid challenge holds this phone (G1, ServerApi.local_match_why): its notice instead, and the
        /// caller's choices for it (the target dummy, a team against bots) go": offline, START greyed with LOADING, the match
        /// card over the lobby (Loading.start_match), which then goes on to the arena.</summary>
        public void LoadMatch() => LoadMatch(false);

        /// <summary>load_match (`online` false), or lobby_friends.gd _on_net_session's load of an online match (`online`
        /// true: the search side's seat, Game.team_match its online team match): Game.online, every window on the lobby
        /// closed first (lobby.close_layers: "a window open meanwhile closes: the match loads"), START greyed with
        /// LOADING, the match card (Loading.start_match), which goes on to the online match's scene.</summary>
        public void LoadMatch(bool online)
        {
            var game = Game;
            string why = online ? "" : Server?.LocalMatchWhy() ?? "";
            if (why.Length != 0)
            {
                if (game != null)
                {
                    game.Practice = false;
                    game.TeamMatch = new GDict();
                    game.TryGun = "";
                }
                Dialogs.Notice(ServerApi.PAID_MATCH_TITLE, why);
                return;
            }
            if (game != null)
                game.Online = online;
            if (online)
            {
                WolfArena.Game.Bay.BayStart.Take();     // (the seat goes first)
                Loading.Asked();
                CloseLayers();
            }
            // The search the player looks at has found somebody: its tab says so for a moment, and the match's page, which loads from now on,
            // comes into sight after it. (A card that is up already, a warm-up's, has covered the tab: the match's page takes its place at once.)
            bool found = online && Match == null && Search != null && Search.Found(string.Equals(searchWas, "group", StringComparison.Ordinal));
            StartButton.Disabled = true;
            play.Caption = "LOADING";
            Match = Loading.StartMatch(this, Viewport);
            if (found)
                Match.HoldPicture(SearchTab.FOUND_S);
        }

        /// <summary>
        /// update_start_gate: "START or, for a member, who starts in its place; while a search runs (search_kind) the
        /// greyed MATCHING plate (MatchingPlate) for everyone [...] and on the leader's phone while its DUEL waits
        /// (duel_waiting). Polled 4 times a second." In a room START reads IN ROOM and the mode card is dimmed, a little less while a
        /// search runs; the TEAM box's icon hides during a search. While the tab says OPPONENT FOUND everything stays as in the search.
        /// </summary>
        public void UpdateStartGate()
        {
            if (WaitLeader == null)
                return;
            var game = Game;
            bool found = Search != null && Search.IsFound;
            bool searching = found || SearchKind().Length != 0;
            bool room = InRoom();
            bool member = IsMember();
            if (game != null && game.Way.Length != 0 && (room || member || GroupPlayers() > 1))
            {
                game.Way = "";              // (a team and a room play a mode: the card shows it, and RefreshMode comes back here)
                RefreshMode();
                return;
            }
            if (bayReal != LobbyHooks.BayOpen)
            {
                bayReal = !bayReal;         // (the server opened or closed MONSOON BAY: the card says who plays there, and back here)
                RefreshMode();
                return;
            }
            string text = "";
            if (member && !searching && !room)
                text = LobbyRules.ReadyLine(SaysReady(), LobbyHooks.Online?.LeaderName() ?? "");
            StepReady();
            if (!string.Equals(WaitLabel.text, text, StringComparison.Ordinal))
                WaitLabel.text = text;
            UiLayout.SetVisible(WaitLeader, text.Length != 0);
            bool waiting = LobbyHooks.Online != null && LobbyHooks.Online.DuelWaiting();
            bool matching = found || ((searching || waiting) && !StartButton.Disabled && !room);
            UiLayout.SetVisible(MatchingPlate, matching);
            UiLayout.SetVisible(StartButton, text.Length == 0 && !matching);
            string why = "";
            if (!member && !StartButton.Disabled && !room && game != null && game.Way.Length == 0)
            {
                string m = game.Mode;
                int size = game.TeamSize;
                bool duel = game.Duel;
                int groupN = GroupPlayers();
                why = LobbyRules.StartGate(m, size, groupN, duel);
                if (why.Length == 0 && !TeamArenaIn(m, size, groupN, duel))
                    why = LobbyHooks.STUB_TEXT;
            }
            bool invite = LobbyRules.IsInvite(why);         // (a DUEL without a friend: the bright button is the way to one)
            play.Show(invite ? "" : why);
            if (!StartButton.Disabled)
                play.Caption = room ? "IN ROOM" : invite ? LobbyRules.INVITE : LobbyRules.PLAY;
            Dialogs.FollowModePage(member || room, matching, why);
            if (artGoesIn == 0 && Dialogs.Modal == null && ArtHeld() > 1)
                artGoesIn = ART_GOES;           // (a page that showed another one is closed)
            float dim = room ? LobbyRules.MODE_CARD_DIM : matching ? LobbyRules.MODE_CARD_WAITS : 1f;
            if (modeCardOpacity != dim)
            {
                modeCardOpacity = dim;
                ModeCard.style.opacity = dim;
            }
            bool boxOk = LobbyRules.SizeBoxAllowed(member, searching) && !room;
            UiLayout.SetVisible(SizeBoxButton, boxOk);
            if (!boxOk)
                Dialogs.CloseSizeBox();
        }

        /// <summary>Whether the mode card's choice can be played in this build: true but for TRAINING GROUND's DUO / SQUAD
        /// while the team arena's scene is not in (GameScenes.SceneIsIn; START is dimmed with NOT IN THIS BUILD YET and
        /// says so: GameScenes.ArenaMissing).</summary>
        static bool TeamArenaIn(string m, int size, int groupN, bool duel)
        {
            string route = LobbyRules.StartRoute(m, size, GameState.TEAMS_ONLINE, groupN, duel);
            return !string.Equals(route, "training_team", StringComparison.Ordinal) || GameScenes.SceneIsIn(SceneNames.TeamArena);
        }

        // ---------------------------------------------------------------- the online lane's answers (offline: a solo)

        /// <summary>lobby.gd search_kind (LobbyHooks.Online; "" offline).</summary>
        public static string SearchKind() => LobbyHooks.Online?.SearchKind() ?? "";

        /// <summary>cancel_search: "The search tab's X and Android back: the search stops (a member's search is the
        /// leader's)."</summary>
        public void CancelSearch()
        {
            if (Search != null && Search.IsFound)
                return;                     // (the seat is taken)
            if (string.Equals(SearchKind(), "group", StringComparison.Ordinal) && IsMember())
                return;
            LobbyHooks.Online?.CancelSearch();
        }

        /// <summary>
        /// _follow_search: "Every frame: the search tab follows what searches (shown, its X, the time, PLAYERS n/N)."
        /// A new kind of search counts from 0:00; a member's group search shows no X. The time is the online lane's
        /// (ILobbyOnline.SearchElapsed: NetMatch.elapsed) or, below 0, the frames counted since the tab showed (a group
        /// search); its line and its PLAYERS n/N are the online lane's too. While the tab says that somebody is found it stays as it is
        /// until the match's page is in sight. Allocates nothing.
        /// </summary>
        void FollowSearch(double delta)
        {
            if (Search == null)
                return;
            if (Search.IsFound)
            {
                if (Match != null && Match.Held)
                    return;
                Search.End();
                searchWas = "";
                PlaceTopTabs();
            }
            string kind = SearchKind();
            var online = LobbyHooks.Online;
            if (kind.Length == 0 || online == null)
            {
                if (Search.End())
                    PlaceTopTabs();
                searchWas = "";
                return;
            }
            bool changed = false;
            if (!string.Equals(kind, searchWas, StringComparison.Ordinal))
            {
                changed = Search.End();     // (a new kind of search counts from 0:00)
                searchWas = kind;
            }
            bool member = string.Equals(kind, "group", StringComparison.Ordinal) && IsMember();
            changed |= Search.Begin(member ? null : cancelSearch);
            if (changed)
                PlaceTopTabs();
            double elapsed = online.SearchElapsed();
            Search.Elapsed = elapsed >= 0.0 ? elapsed : Search.Elapsed + delta;
            Search.SetStatus(online.SearchStatus());
            online.SearchPlayers(out int found, out int needed);
            Search.SetPlayers(found, needed);
            Search.Refresh();
        }

        /// <summary>_follow_room: "Every frame: the top tab shows in a room while the lobby is in view (no popup, page, panel or
        /// window over it; no search tab, no match loading) and follows the room's count" (RoomTab.Follow); shown or hidden, the
        /// top tabs are placed again (keep_tabs_clear). Allocates nothing while the room's count stays the same.</summary>
        void FollowRoom()
        {
            if (RoomTab == null)
                return;
            bool clear = Bare() && !Search.IsShown && !StartButton.Disabled;
            if (RoomTab.Follow(RoomsHooks.Link, clear))
                PlaceTopTabs();
        }

        /// <summary>Godot's canvas layers, as the lobby's children drawn in order (UiLayout.KeepCanvasLayers): over whatever
        /// opened on the lobby (popups, pages, SETTINGS: the `ui` layer) the search tab's layer (ui.layer + 1), then
        /// lobby_net.gd's notices (NoticeLayer, 20) and asks (AskLayer, 21: an invite's ACCEPT and DECLINE stay in sight and
        /// in reach whatever the player opens meanwhile), and START's match card (loading.gd's 100) over all. Run each frame:
        /// what opened since goes back under them.</summary>
        void KeepLayersOnTop() => UiLayout.KeepCanvasLayers(this);

        static bool InRoom() => LobbyHooks.Online != null && LobbyHooks.Online.InRoom();

        static bool IsMember() => LobbyHooks.Online != null && LobbyHooks.Online.IsMember();

        static int GroupPlayers() => LobbyHooks.Online?.GroupPlayers() ?? 0;

        /// <summary>open_room_page: "Back to the room's page (START's IN ROOM, the dimmed mode card, the top tab): what
        /// is open over the lobby closes first."</summary>
        public void OpenRoomPage()
        {
            CloseLayers();
            OpenFriends("room");
        }

        /// <summary>close_layers: "A match was found: every window on the lobby goes (a popup, SETTINGS, PROFILE,
        /// WARDROBE), so the match loads in their place."</summary>
        public void CloseLayers()
        {
            Dialogs.CloseSizeBox();
            Dialogs.CloseModal();
            FindSettings()?.ClosePanel();
            if (ProfileToClose())
                LobbyHooks.CloseProfile(this);      // profile_ui.close()
            if (Wardrobe.IsOpenOn(this))
                Wardrobe.Find(this).Close();        // _close_wardrobe (what was not equipped goes back)
        }

        // ---------------------------------------------------------------- the pages (LobbyHooks)

        /// <summary>_open_settings: the SETTINGS panel over the lobby (one at a time).</summary>
        public void OpenSettings()
        {
            if (FindSettings() != null)
                return;
            var sp = new SettingsPanel();
            Add(sp);
            sp.Ready(Viewport);
            sp.Closed += () => Dialogs.FadeGround(sp);
        }

        /// <summary>_find_settings: the SETTINGS panel open over the lobby, or null.</summary>
        public SettingsPanel FindSettings()
        {
            for (int i = 0; i < childCount; i++)
                if (this[i] is SettingsPanel sp)
                    return sp;
            return null;
        }

        /// <summary>_open_friends(kind) (lobby_friends.gd open): the online lane's pages; a stand-in without it. Not as Godot
        /// (OWNER CHANGE 15 Dec): "local" (PLAY WITHOUT INTERNET) opens nothing while LobbyRules.LAN_SHOWN is off, even
        /// when a lane's LobbyHooks.OpenFriends would open it.</summary>
        public void OpenFriends(string kind)
        {
            if (string.Equals(kind, "local", StringComparison.Ordinal) && !LobbyRules.LAN_SHOWN)
                return;
            if (LobbyHooks.OpenRooms != null
                && (string.Equals(kind, "rooms", StringComparison.Ordinal) || string.Equals(kind, "room", StringComparison.Ordinal)))
            {
                LobbyHooks.OpenRooms(this, kind);
                return;
            }
            RoomsHost.OtherPage(this);          // (lobby_friends.gd open: _net_kind is this page's now, not CUSTOM ROOM's)
            if (LobbyHooks.OpenFriends != null)
            {
                LobbyHooks.OpenFriends(this, kind);
                return;
            }
            LobbyHooks.StubPage(this, FriendsTitle(kind));
        }

        /// <summary>The stand-in page's title for a kind of lobby_friends.gd's pages.</summary>
        public static string FriendsTitle(string kind)
        {
            switch (kind)
            {
                case "rooms":
                case "room":
                    return "CUSTOM ROOM";
                case "local":
                    return "PLAY WITHOUT INTERNET";
                default:
                    return "FRIENDS";
            }
        }

        /// <summary>lobby_coins.gd open_page(lobby, focus): the COINS page (the coins lane's); a stand-in without it.</summary>
        public void OpenCoins(string focus = "")
        {
            if (LobbyHooks.OpenCoins != null)
            {
                LobbyHooks.OpenCoins(this, focus ?? "");
                return;
            }
            LobbyHooks.StubPage(this, "COINS");
        }

        /// <summary>_open_wardrobe: WARDROBE (its lane's); a stand-in without it.</summary>
        public void OpenWardrobe()
        {
            if (LobbyHooks.OpenWardrobe != null)
            {
                LobbyHooks.OpenWardrobe(this);
                return;
            }
            LobbyHooks.StubPage(this, "WARDROBE");
        }

        /// <summary>GUNS: every gun of the game, big, with what it does (Unity's own: the Godot game has no such page).</summary>
        public void OpenGuns() => GunsPage.Open(this);

        /// <summary>_open_profile: PROFILE (its lane's); a stand-in without it.</summary>
        public void OpenProfile()
        {
            if (LobbyHooks.OpenProfile != null)
            {
                LobbyHooks.OpenProfile(this);
                return;
            }
            LobbyHooks.StubPage(this, "PROFILE");
        }

        // ---------------------------------------------------------------- the frame, back

        /// <summary>_modal_open: a popup, the TEAM box, SETTINGS or PROFILE over the lobby (the hero is not turned under them).
        /// WARDROBE is none of them: it is a layer of the lobby's own, under the popups (HeroDrag turns the hero in its
        /// zone).</summary>
        public bool ModalOpen() => Dialogs.Modal != null || Dialogs.SizeBox != null || FindSettings() != null || Match != null
            || ProfileOpen();

        /// <summary>lobby_bare: "Whether the lobby is bare: nothing open over it (no popup or page, panel, window or
        /// TEAM box)." PROFILE is the social lane's layer of its own (ProfileOpen; its stand-in page is Dialogs.Modal);
        /// WARDROBE is a layer of its own too (Wardrobe.IsOpenOn). While START's match card loads the lobby is not bare
        /// either (Godot: the card's CanvasLayer 100 is over everything, so nothing new shows over it).</summary>
        public bool Bare() =>
            Dialogs.Modal == null && Dialogs.SizeBox == null && FindSettings() == null && Match == null && !Wardrobe.IsOpenOn(this)
            && !ProfileOpen();

        /// <summary>lobby_bare's profile_ui.layer != null: PROFILE is open over this lobby (the social lane's SocialProfile.Open
        /// puts its full-screen layer, node "Profile", on the lobby: not a Dialogs.Modal). Allocates nothing (every frame:
        /// _follow_room).</summary>
        public bool ProfileOpen()
        {
            for (int i = childCount - 1; i >= 0; i--)
                if (string.Equals(this[i].name, "Profile", StringComparison.Ordinal))
                    return true;
            return false;
        }

        /// <summary>busy_for_invites: "Whether this phone is busy for an invite: in a room (hosting, joining or in one),
        /// a group, a search or a match (ServerApi.invite_shows' `busy`)", or START's match loading; busy without the
        /// Cloud.</summary>
        public bool BusyForInvites()
        {
            if (!Services.TryGet<Cloud>(out var cloud) || cloud == null)
                return true;
            var server = Server;
            return cloud.RoomCode.Length != 0 || cloud.JoinState.Length != 0 || cloud.InRoom() || cloud.InGroup() || cloud.InSession
                || cloud.SessionMulti || SearchKind().Length != 0 || (server != null && !server.Paid.IsEmpty()) || StartButton.Disabled;
        }

        /// <summary>_in_drag_zone: "Where a drag turns the character: around it, clear of the bars and the mode card",
        /// `p` in canvas pixels of a `vs` canvas.</summary>
        public static bool InDragZone(Vector2 p, Vector2 vs)
        {
            float x = p.x / Mathf.Max(vs.x, 1f);
            float y = p.y / Mathf.Max(vs.y, 1f);
            return x > HERO_X - 0.22f && x < HERO_X + 0.16f && y > 0.1f && y < 0.86f;
        }

        /// <summary>
        /// _process: one frame of `delta` seconds: PLAY drawn again (its water moves; the mode page's too), the
        /// drawn buttons that changed state redrawn, the search tab following what searches (FollowSearch, its drop),
        /// START's gate 4 times a second, the coins lane's frame over the bare lobby (LobbyHooks.ServerFull,
        /// BareLobby), then what is open over the lobby (WARDROBE, SETTINGS, the match card) runs its own frame, and the
        /// layers over the lobby (the search tab, the notices and asks, the match card) go back on top (KeepLayersOnTop).
        /// Allocates nothing (the gate's reads of GameState.TeamSize box, 4 times a second).
        /// </summary>
        public void Process(double delta)
        {
            if (StartButton == null)
                return;
            PollDrawn();
            StartButton.MarkDirtyRepaint();
            Dialogs.Modes?.Step();
            Dialogs.Step(delta);
            Ping?.Process(delta);
            FollowSearch(delta);
            Search?.Step(delta);
            FollowRoom();
            Doors?.Stand(SearchKind().Length == 0 && Search?.IsShown != true && !InRoom() && Dialogs.SizeBox == null
                && (Dialogs.Modal == null || !UiLayout.HasMeta(Dialogs.Modal, "page")));
            ProcessLineup(delta);                   // [sp-lineup] the group's line-up and its plates (Lobby.Lineup.cs)
            ProcessChat(delta);                     // [sp-lineup] the chat strip twice a second, ADD shown (Lobby.Chat.cs)
            gateT -= delta;
            if (gateT <= 0.0)
            {
                gateT = GATE_S;
                UpdateStartGate();
                LobbyWallets.Follow(this, ref noticeKind, ref noticeText);
                LobbyWallets.FollowWallets(this, ref walletsSeen);
                if (afterLesson != LessonAfter.Nothing && Bare())
                    PlayAfterLesson();
                bool full = Server != null && Server.Full;
                if (full && !fullSeen)
                    fullDue = true;         // (full_changed)
                fullSeen = full;
            }
            if ((LobbyHooks.BareLobby != null || (fullDue && LobbyHooks.ServerFull != null)) && Bare())
            {
                if (fullDue)
                    LobbyHooks.ServerFull?.Invoke(this);
                LobbyHooks.BareLobby?.Invoke(this, BusyForInvites());
            }
            fullDue = false;
            Wardrobe.Find(this)?.Process();         // wardrobe_ui.process()
            GunsPage.Of(this)?.Process(delta);
            FindSettings()?.Process(delta);
            Match?.Process(delta);
            KeepLayersOnTop();
            if (artGoesIn > 0 && --artGoesIn == 0)
                KeepOneArt();
            firstFrame = false;
        }

        /// <summary>
        /// Android back (NOTIFICATION_WM_GO_BACK_REQUEST): a "?"'s open tooltip first, then "closes the top-most layer (settings, the TEAM box, a popup:
        /// its own way back, PROFILE, the wardrobe); with nothing open it cancels a running search (the search tab's X),
        /// else asks before quitting; while START's match loading runs it does nothing." The port's own: a ban notice
        /// (BanNotice, over the lobby's UI document) is the top-most layer and closes first.
        /// </summary>
        public void GoBack()
        {
            if (UiKit.CloseTooltip(panel) || BanNotice.Back())
                return;
            if (StartButton == null || StartButton.Disabled)
                return;                     // the match is loading
            var sp = FindSettings();
            if (sp != null && !sp.Covered())
            {
                sp.GoBack();                // the panel closes itself
                return;
            }
            if (Dialogs.Modal != null)
                Dialogs.Back();
            else if (CloseEmotes())
                return;                     // the emotes' wheel
            else if (Dialogs.SizeBox != null)
                Dialogs.CloseSizeBox();
            else if (ProfileToClose())
                LobbyHooks.CloseProfile(this);      // profile_ui.close()
            else if (Wardrobe.IsOpenOn(this))
                Wardrobe.Find(this).Close();        // _close_wardrobe
            else if (SearchKind().Length != 0 && Search != null && Search.OnCancel != null)
                CancelSearch();             // with no window open, back cancels the search (not a member's)
            else
                Dialogs.ConfirmQuit();
        }

        /// <summary>lobby.gd's `profile_ui.layer` for Android back: PROFILE (the social lane's page) is open over this lobby
        /// and the social screens can close it (LobbyHooks.ProfileOpen and CloseProfile, both set by App's
        /// SocialIntegration). Private and named apart from the rooms lane's public Lobby.ProfileOpen (its node "Profile"
        /// on the lobby, for lobby_bare), so the two lanes' lobbies merge into one that compiles.</summary>
        bool ProfileToClose() => LobbyHooks.ProfileOpen != null && LobbyHooks.CloseProfile != null && LobbyHooks.ProfileOpen(this);

        /// <summary>True until the first frame ran (tests).</summary>
        public bool BeforeFirstFrame => firstFrame;

        // ---------------------------------------------------------------- drawn buttons

        // A Godot Button drawn by its `draw` signal: here a UiButton with a full-size Canvas2D on it (touches pass to the
        // button), drawn again when the button's look changes (held, hovered: polled each frame, as Godot's connections
        // to button_down / button_up / mouse_entered / mouse_exited redraw it) or when its owner says (RedrawOf).
        readonly List<UiButton> drawnButtons = new List<UiButton>();
        readonly List<Canvas2D> drawnCanvases = new List<Canvas2D>();
        readonly List<int> drawnStates = new List<int>();

        /// <summary>A button with no look of its own, drawn by `draw` (the canvas, the button) on a canvas as big as
        /// it.</summary>
        public UiButton DrawnButton(string nodeName, Action<ICanvas2D, UiButton> draw)
        {
            var b = new UiButton { name = nodeName };
            b.focusable = false;
            foreach (var st in UiButton.STYLE_NAMES)
                b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            var c = new Canvas2D { name = nodeName + "Draw" };
            c.Draw += ci => draw(ci, b);
            b.Add(c);
            drawnButtons.Add(b);
            drawnCanvases.Add(c);
            drawnStates.Add(-1);
            return b;
        }

        /// <summary>A drawn button's canvas (null for another element).</summary>
        public Canvas2D CanvasOf(UiButton b)
        {
            int i = drawnButtons.IndexOf(b);
            return i >= 0 ? drawnCanvases[i] : null;
        }

        /// <summary>queue_redraw() of a drawn button.</summary>
        public void RedrawOf(UiButton b)
        {
            if (b != null)
                CanvasOf(b)?.QueueRedraw();
        }

        /// <summary>Every drawn button in or under `root` is let go (`root` left the screen).</summary>
        public void ForgetDrawn(VisualElement root)
        {
            for (int i = drawnButtons.Count - 1; i >= 0; i--)
            {
                var b = drawnButtons[i];
                if (b == root || root.Contains(b))
                {
                    drawnButtons.RemoveAt(i);
                    drawnCanvases.RemoveAt(i);
                    drawnStates.RemoveAt(i);
                }
            }
        }

        void PollDrawn()
        {
            for (int i = 0; i < drawnButtons.Count; i++)
            {
                int s = (int)drawnButtons[i].GetDrawMode();
                if (s != drawnStates[i])
                {
                    drawnStates[i] = s;
                    drawnCanvases[i].QueueRedraw();
                }
            }
        }

        /// <summary>game.gd mark_ui(what, c, c.size / 2.0) once `c` is laid out (at once when it is).</summary>
        internal static void MarkUiLaidOut(string what, VisualElement c)
        {
            var size = c.layout.size;
            if (size.x > 0f && size.y > 0f)
            {
                GameMarks.MarkUi(what, c, size * 0.5f);
                return;
            }
            EventCallback<GeometryChangedEvent> laidOut = null;
            laidOut = e =>
            {
                var s = e.newRect.size;
                if (!(s.x > 0f && s.y > 0f))
                    return;
                c.UnregisterCallback(laidOut);
                GameMarks.MarkUi(what, c, s * 0.5f);
            };
            c.RegisterCallback(laidOut);
        }
    }
}
