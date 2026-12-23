using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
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
    /// server's one-line notice (LobbyNotice), the logo at about 0.75 of the width, FRIENDS and SETTINGS top right;
    /// bottom left the bar WARDROBE | PROFILE; bottom right START (the hero button: pulsing, dimmed with the reason
    /// when the mode card's choice cannot start, MATCHING... during a search, a member's GroupWaitLeader) under the
    /// mode card (ModeCard: the mode's name over the arena's, a tap opens SELECT MODE; its right end SizeBoxButton,
    /// the team type's figure, opens the TEAM box). START plays the mode card's choice (start_route): TRAINING GROUND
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

        /// <summary>CARD_ICON_W: the mode card's right end, the team-type icon's width behind a thin divider.</summary>
        public const float CARD_ICON_W = 74f;

        /// <summary>START's pulse: 1 + sin(t x PULSE_RATE) x PULSE (scale about its centre) while it can be pressed.</summary>
        public const double PULSE_RATE = 3.2;
        public const double PULSE = 0.012;

        /// <summary>update_start_gate runs this often (4 times a second).</summary>
        public const double GATE_S = 0.25;

        /// <summary>_show_gate: a dimmed START's slab (self_modulate) and caption (modulate) colours.</summary>
        public static readonly Color GATE_DIM = new Color(0.47f, 0.47f, 0.47f);
        public static readonly Color GATE_CAPTION = new Color(0.55f, 0.5f, 0.4f);

        /// <summary>HERO_X: where the hero stands on the screen (a share of its width); the drag zone is round it.</summary>
        public const float HERO_X = 0.5f;

        /// <summary>MODE_ART: "The art each mode shows (mode card, SELECT MODE): [texture, the part of it to show]. LONE
        /// WOLF is the two fighters facing off, TRAINING GROUND our hero aiming at a far-off target." (Resources
        /// Art/UI: UiKit.Texture.)</summary>
        public static readonly ReadOnlyDictionary<string, (string path, Rect part)> MODE_ART =
            new ReadOnlyDictionary<string, (string path, Rect part)>(new Dictionary<string, (string path, Rect part)>(StringComparer.Ordinal)
            {
                { "training", ("keyart_clean.jpg", new Rect(380f, 150f, 1320f, 660f)) },
                { "lonewolf", ("mode_lonewolf.jpg", new Rect(0f, 30f, 640f, 320f)) },
            });

        /// <summary>The popups and pages (lobby_dialogs.gd).</summary>
        public LobbyDialogs Dialogs { get; }

        /// <summary>_main_ui: the lobby's own controls (kept clear of a camera cutout); popups go over it, on the
        /// lobby itself (Godot's `ui` layer).</summary>
        public VisualElement MainUi { get; private set; }

        public UiButton StartButton { get; private set; }
        public Label StartReason { get; private set; }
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

        double time;
        double gateT;
        bool firstFrame = true;
        string gateShown;
        float modeCardOpacity = 1f;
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
            if (game != null)
            {
                game.TeamMatch = new GDict();       // a team match is set up by START or a team invite, never left over
                game.Practice = false;              // the target dummy is the TRAINING button's match only (start_practice)
            }
            LobbyHooks.BackInLobby?.Invoke(this);
            LobbyHooks.WearAura?.Invoke(this);
            Server?.UnbindPaid();                   // G1: a lobby again: no match is the paid challenge's now
            BuildUi();
            if (game != null && !GV.Truthy(game.Profile.Get("name_set", false)))
                Dialogs.EditName(true);             // (Godot: call_deferred, after the build)
            var notice = GameScenes.TakePendingNotice();    // (taken: shown once, and emptied)
            if (notice.HasValue)        // (over the name editor too: lobby_friends.gd's deferred notice opens in its place)
                Dialogs.Notice(notice.Value.title, notice.Value.text);     // a match that could not start or ended early says why
            SayPaidEnd(notice);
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
        /// the tab moves right on a screen too narrow for it to clear the wallet bar, the logo hides while the tab
        /// would cover it, and the notice line runs up to the tab while it shows (PlaceTopTabs).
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
            searchHolder.RegisterCallback<GeometryChangedEvent>(_ => PlaceTopTabs(false));     // (holder.resized)
        }

        /// <summary>keep_tabs_clear's place: the search tab shifted right of the wallet bar (LobbyRules.TabShift) and
        /// the notice line's width up to it while it shows (LobbyRules.NoticeW), on a holder laid out
        /// (GeometryChangedEvent) or a tab shown or hidden; on a tab shown or hidden (`shownChanged`) the logo hides
        /// while the tab covers it.</summary>
        void PlaceTopTabs(bool shownChanged)
        {
            if (searchHolder == null)
                return;
            float w = searchHolder.layout.width;
            if (float.IsNaN(w) || w <= 0f)
                w = Viewport.x;             // (not laid out yet: the canvas the lobby was built for)
            PlaceTopTabs(w, shownChanged);
        }

        /// <summary>keep_tabs_clear's place on a holder `holderW` wide (tests).</summary>
        public void PlaceTopTabs(float holderW, bool shownChanged)
        {
            if (Search == null)
                return;
            float tw = SearchTab.TAB_W;
            float shift = LobbyRules.TabShift(holderW, tw);
            Search.style.marginLeft = -tw * 0.5f + shift;
            tabLeft[0] = holderW * 0.5f - tw * 0.5f + shift;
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
            if (Logo == null)
                return;
            // (the logo's place on the lobby's root, which has the holder's width: LOGO_X of it, logoW wide, or beside the envelope)
            Vector2 logo = PlaceLogo(holderW);
            float x0 = tabLeft[0], x1 = x0 + tw;
            if (shownChanged)
                UiLayout.SetVisible(Logo, !(Search.IsShown && x1 > logo.x && x0 < logo.x + logo.y));
        }

        /// <summary>_build_right_column: START (bottom right) with its StartReason line, a member's GroupWaitLeader in
        /// its place, the greyed MatchingPlate during a search, and the mode card above it.</summary>
        void BuildRightColumn(VisualElement root)
        {
            StartButton = UiKit.HeroButton("START", 52, new Vector2(330f, 78f));
            StartButton.name = "StartButton";
            UiKit.Anchor(StartButton, 1f, 1f, 1f, 1f, -342f, -90f, -12f, -12f);
            StartButton.Pressed += PressStart;
            // a dimmed START (_show_gate): its slab at GATE_DIM (Godot's self_modulate), drawn over the hero's slab
            StartButton.Draw += mgc =>
            {
                if (!string.IsNullOrEmpty(gateShown))
                {
                    gateCanvas.Clear();
                    var r = new Rect(Vector2.zero, StartButton.Size);
                    UiKit.HeroPoints(r, Mathf.Min(r.height * 0.24f, 22f), gatePts);     // (drawn every frame: no new array)
                    gateCanvas.DrawColoredPolygon(gatePts, new Color(0f, 0f, 0f, 1f - GATE_DIM.r));
                    gateCanvas.Paint(mgc);
                }
            };
            root.Add(StartButton);
            StartReason = UiKit.Outlined(UiKit.Label("", 15, UiKit.TEXT, "heavy"), 3, new Color(0f, 0f, 0f, 0.45f));
            StartReason.name = "StartReason";
            StartReason.style.unityTextAlign = TextAnchor.MiddleCenter;
            UiKit.Anchor(StartReason, 0f, 1f, 1f, 1f, 18f, -28f, -50f, -8f);
            StartReason.pickingMode = PickingMode.Ignore;
            UiLayout.SetVisible(StartReason, false);
            StartButton.Add(StartReason);
            // A member's phone shows who starts in START's place.
            WaitLeader = new UiPanel { name = "GroupWaitLeader" };
            UiKit.Anchor(WaitLeader, 1f, 1f, 1f, 1f, -342f, -90f, -12f, -12f);
            WaitLeader.AddThemeStyleboxOverride("panel", UiKit.Chamfer(new Color(0.02f, 0.02f, 0.025f, 0.8f), 12, 2,
                UiColor.WithAlpha(UiKit.ACCENT, 0.7f), 10f, new[] { "tl", "br" }));
            UiLayout.SetMouseFilter(WaitLeader, UiLayout.MOUSE_FILTER_STOP);
            UiLayout.SetVisible(WaitLeader, false);
            WaitLabel = UiKit.Label("", 21, UiKit.ACCENT, "heavy");
            WaitLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            WaitLabel.style.whiteSpace = WhiteSpace.Normal;
            WaitLabel.style.flexGrow = 1f;
            WaitLeader.Add(WaitLabel);
            root.Add(WaitLeader);
            // While a search runs, START is a greyed plate (the search tab at the top cancels it).
            MatchingPlate = UiKit.HeroButton("MATCHING...", 40, new Vector2(330f, 78f));
            MatchingPlate.name = "MatchingPlate";
            MatchingPlate.Disabled = true;
            UiKit.Anchor(MatchingPlate, 1f, 1f, 1f, 1f, -342f, -90f, -12f, -12f);
            UiLayout.SetVisible(MatchingPlate, false);
            root.Add(MatchingPlate);
            BuildModeCard(root);
            RefreshMode();
        }

        static readonly PolyCanvas gateCanvas = new PolyCanvas();
        static readonly Vector2[] gatePts = new Vector2[5];

        /// <summary>The mode card above START: the mode's name (ModeName) over the arena's (ModeFormat), the team-type
        /// icon at its right end (SizeBoxButton); a tap opens SELECT MODE (a CUSTOM ROOM's page in a room; a notice
        /// during a search), the icon the TEAM box.</summary>
        void BuildModeCard(VisualElement root)
        {
            ModeCard = DrawnButton("ModeCard", DrawModeCard);
            UiKit.Anchor(ModeCard, 1f, 1f, 1f, 1f, -430f, -170f, -12f, -98f);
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
            text.style.left = 22f;
            text.style.top = 5f;
            text.style.width = 418f - CARD_ICON_W - 30f;
            text.style.height = 62f;
            ModeCard.Add(text);
            // (a Label's own alignment, left and top: a UiButton centres its text and its children would inherit that)
            ModeName = UiKit.Ellipsis(UiKit.Shadowed(UiKit.Label("", 30, UiKit.ACCENT, "heavy")));
            ModeName.name = "ModeName";
            ModeName.style.unityTextAlign = TextAnchor.UpperLeft;
            text.AddChild(ModeName);
            ModeFormat = UiKit.Ellipsis(UiKit.Label("", 19, new Color(0.85f, 0.84f, 0.88f), "semi"));
            ModeFormat.name = "ModeFormat";
            ModeFormat.style.unityTextAlign = TextAnchor.UpperLeft;
            text.AddChild(ModeFormat);
            // _build_size_box_button: the chosen type's figure, white, yellow while held or while the TEAM box is open
            SizeBoxButton = DrawnButton("SizeBoxButton", (ci, b) =>
            {
                var s = ci.Size;
                var c = s * 0.5f + new Vector2(2f, 0f);
                bool hot = b.IsHovered() || b.IsPressed() || Dialogs.SizeBox != null;
                if (b.IsPressed())
                    ci.DrawRect(new Rect(new Vector2(2f, 4f), s - new Vector2(4f, 8f)), new Color(1f, 1f, 1f, 0.1f));
                HudDraw.Icon(ci, HudDraw.Tex("v_team_" + TeamType()), c, new Vector2(46f, 46f), hot ? UiKit.ACCENT : Color.white);
            });
            UiKit.Anchor(SizeBoxButton, 1f, 0f, 1f, 1f, -CARD_ICON_W, 0f, 0f, 0f);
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

        static readonly Color[] cardColors = new Color[5];
        static readonly List<Vector2> cardFrame = new List<Vector2>(6);

        /// <summary>_draw_mode_card: "the purple to blue ramp with its cut top-left corner, a 2 px yellow frame, the
        /// thin divider before the team-type icon."</summary>
        void DrawModeCard(ICanvas2D ci, UiButton c)
        {
            var s = ci.Size;
            float a = c.IsPressed() ? 0.98f : 0.92f;
            var pts = UiKit.ChamferPoints(new Rect(Vector2.zero, s), 12f, new[] { "tl" });
            var purple = new Color(0.37f, 0.21f, 0.58f, a);        // (#5E3595)
            var blue = new Color(0.23f, 0.33f, 0.77f, a);          // (#3B55C4)
            cardColors[0] = purple;
            cardColors[1] = UiColor.Lerp(purple, blue, 0.6f);
            cardColors[2] = blue;
            cardColors[3] = UiColor.Lerp(blue, purple, 0.3f);
            cardColors[4] = purple;
            if (pts.Length == cardColors.Length)
                ci.DrawPolygon(pts, cardColors);
            else
                ci.DrawColoredPolygon(pts, purple);
            float dx = s.x - CARD_ICON_W;
            ci.DrawLine(new Vector2(dx, 12f), new Vector2(dx, s.y - 12f), new Color(1f, 1f, 1f, 0.42f), 1.5f);
            bool hot = c.IsHovered() || c.IsPressed();
            cardFrame.Clear();
            cardFrame.AddRange(pts);
            cardFrame.Add(pts[0]);
            ci.DrawPolyline(cardFrame, hot ? UiColor.Lightened(UiKit.ACCENT, 0.3f) : UiKit.ACCENT, 2f, true);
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
        /// SELECT MODE)", then START's gate.</summary>
        public void RefreshMode()
        {
            var game = Game;
            string m = game != null ? game.Mode : GameState.DEFAULT_MODE;
            ModeName.text = game != null ? game.ModeName() : GameState.MODE_NAMES[GameState.DEFAULT_MODE];
            ModeFormat.text = LobbyRules.ModeLine(m, LobbyRules.Difficulty(game));
            RedrawOf(ModeCard);
            RedrawOf(SizeBoxButton);
            UpdateStartGate();
        }

        /// <summary>The mode card's team type (Game.team_type()).</summary>
        static string TeamType()
        {
            var game = Game;
            return game != null ? game.TeamType() : "solo";
        }

        /// <summary>
        /// draw_mode_art: "Draws a mode's art into `dest` of `ci`, cut from its MODE_ART part to dest's shape
        /// (centred)"; without the texture the plain ground.
        /// </summary>
        public static void DrawModeArt(ICanvas2D ci, string m, Rect dest)
        {
            var art = MODE_ART.TryGetValue(m ?? "", out var found) ? found : MODE_ART[GameState.DEFAULT_MODE];
            var tex = UiKit.Texture(art.path);
            if (tex == null)
            {
                ci.DrawRect(dest, new Color(0.12f, 0.11f, 0.1f));
                return;
            }
            var src = art.part;
            float want = dest.width / Mathf.Max(dest.height, 1f);
            if (src.width / src.height > want)
            {
                float w = src.height * want;
                src = new Rect(src.x + (src.width - w) * 0.5f, src.y, w, src.height);
            }
            else
            {
                float h = src.width / want;
                src = new Rect(src.x, src.y + (src.height - h) * 0.5f, src.width, h);
            }
            ci.DrawTextureRectRegion(tex, dest, src, Color.white);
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
            if (LobbyRules.IsOnlineRoute(route) && server != null && server.UpdateNeeded())
            {
                LobbyWallets.UpdatePanel(this);     // (a version the server no longer takes: online play waits for the update)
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
                    var team = LobbyRules.OfflineMatch(size, "training", LobbyRules.Difficulty(game),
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
        public void StartPractice()
        {
            if (InRoom())
            {
                OpenRoomPage();             // (a match here would close the room for everyone in it)
                return;
            }
            if (SearchKind().Length != 0)
            {
                Dialogs.Notice(LobbyRules.PRACTICE_TITLE, LobbyRules.CANCEL_SEARCH_FIRST);
                return;
            }
            if ((LobbyHooks.Online != null && LobbyHooks.Online.DuelWaiting())
                || (Services.TryGet(out Cloud cloud) && cloud.WaitingForId().Length != 0))
            {
                Dialogs.Notice(LobbyRules.PRACTICE_TITLE, LobbyRules.WAIT_DUEL_FIRST);   // (a challenge out: its match may start any moment)
                return;
            }
            if (IsMember())
            {
                Dialogs.Notice(LobbyRules.PRACTICE_TITLE, LobbyRules.PRACTICE_MEMBER_TEXT);
                return;
            }
            if (StartButton.Disabled)
                return;
            Dialogs.CloseModal();
            var game = Game;
            if (game == null)
                return;
            game.Practice = true;
            game.TeamMatch = new GDict();
            LoadMatch();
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
                }
                Dialogs.Notice(ServerApi.PAID_MATCH_TITLE, why);
                return;
            }
            if (game != null)
                game.Online = online;
            if (online)
                CloseLayers();
            StartButton.Disabled = true;
            UiKit.SetCaption(StartButton, "LOADING");
            Match = Loading.StartMatch(this, Viewport);
        }

        /// <summary>
        /// update_start_gate: "START or, for a member, who starts in its place; while a search runs (search_kind) the
        /// greyed MATCHING... plate (MatchingPlate) for everyone [...] and on the leader's phone while its DUEL waits
        /// (duel_waiting). Polled 4 times a second." In a room START reads IN ROOM and the mode card is dimmed; the
        /// TEAM box's icon hides during a search.
        /// </summary>
        public void UpdateStartGate()
        {
            if (WaitLeader == null)
                return;
            var game = Game;
            bool searching = SearchKind().Length != 0;
            bool room = InRoom();
            bool member = IsMember();
            string text = "";
            if (member && !searching && !room)
                text = LobbyRules.StartGateText(true, false, LobbyHooks.Online?.LeaderName() ?? "");
            if (!string.Equals(WaitLabel.text, text, StringComparison.Ordinal))
                WaitLabel.text = text;
            UiLayout.SetVisible(WaitLeader, text.Length != 0);
            bool waiting = LobbyHooks.Online != null && LobbyHooks.Online.DuelWaiting();
            bool matching = (searching || waiting) && !StartButton.Disabled && !room;
            UiLayout.SetVisible(MatchingPlate, matching);
            UiLayout.SetVisible(StartButton, text.Length == 0 && !matching);
            string why = "";
            if (!member && !StartButton.Disabled && !room && game != null)
            {
                string m = game.Mode;
                int size = game.TeamSize;
                bool duel = game.Duel;
                int groupN = GroupPlayers();
                why = LobbyRules.StartGate(m, size, groupN, duel);
                if (why.Length == 0 && !TeamArenaIn(m, size, groupN, duel))
                    why = LobbyHooks.STUB_TEXT;
            }
            ShowGate(why);
            if (!StartButton.Disabled)
            {
                var cap = UiKit.Child(StartButton, "Caption") as Label;
                string want = room ? "IN ROOM" : "START";
                if (cap != null && !string.Equals(cap.text, want, StringComparison.Ordinal))
                    UiKit.SetCaption(StartButton, want);
            }
            float dim = room ? LobbyRules.MODE_CARD_DIM : 1f;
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

        /// <summary>_show_gate: "START dimmed with `why` on its lower part (StartReason) [...]; "" gives the bright
        /// START back. Still tappable: _start shows the way on." The caption moves up 22 px and drops to 40 px.</summary>
        void ShowGate(string why)
        {
            if (string.Equals(StartReason.text, why, StringComparison.Ordinal) && UiLayout.IsVisible(StartReason) == (why.Length != 0)
                && string.Equals(gateShown ?? "", why, StringComparison.Ordinal))
                return;
            gateShown = why;
            StartReason.text = why;
            UiLayout.SetVisible(StartReason, why.Length != 0);
            if (UiKit.Child(StartButton, "Caption") is Label cap)
            {
                cap.style.bottom = why.Length != 0 ? 22f : 0f;
                cap.style.fontSize = why.Length != 0 ? 40 : 52;
                cap.style.color = why.Length != 0 ? UiKit.INK * GATE_CAPTION : UiKit.INK;
            }
            StartButton.MarkDirtyRepaint();
        }

        // ---------------------------------------------------------------- the online lane's answers (offline: a solo)

        /// <summary>lobby.gd search_kind (LobbyHooks.Online; "" offline).</summary>
        public static string SearchKind() => LobbyHooks.Online?.SearchKind() ?? "";

        /// <summary>cancel_search: "The search tab's X and Android back: the search stops (a member's search is the
        /// leader's)."</summary>
        public void CancelSearch()
        {
            if (string.Equals(SearchKind(), "group", StringComparison.Ordinal) && IsMember())
                return;
            LobbyHooks.Online?.CancelSearch();
        }

        /// <summary>
        /// _follow_search: "Every frame: the search tab follows what searches (shown, its X, the time, PLAYERS n/N)."
        /// A new kind of search counts from 0:00; a member's group search shows no X. The time is the online lane's
        /// (ILobbyOnline.SearchElapsed: NetMatch.elapsed) or, below 0, the frames counted since the tab showed (a group
        /// search); its line and its PLAYERS n/N are the online lane's too. Allocates nothing.
        /// </summary>
        void FollowSearch(double delta)
        {
            if (Search == null)
                return;
            string kind = SearchKind();
            var online = LobbyHooks.Online;
            if (kind.Length == 0 || online == null)
            {
                if (Search.End())
                    PlaceTopTabs(true);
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
                PlaceTopTabs(true);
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
                PlaceTopTabs(false);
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
        /// _process: one frame of `delta` seconds: START's pulse (and its hero slab drawn again: the light sweep), the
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
            time += delta;
            PollDrawn();
            if (!StartButton.Disabled)
            {
                float s = (float)(1.0 + Math.Sin(time * PULSE_RATE) * PULSE);
                StartButton.style.scale = new Scale(new Vector3(s, s, 1f));
            }
            StartButton.MarkDirtyRepaint();
            Ping?.Process(delta);
            FollowSearch(delta);
            Search?.Step(delta);
            FollowRoom();
            ProcessLineup(delta);                   // [sp-lineup] the group's line-up and its plates (Lobby.Lineup.cs)
            ProcessChat(delta);                     // [sp-lineup] the chat strip twice a second, ADD shown (Lobby.Chat.cs)
            gateT -= delta;
            if (gateT <= 0.0)
            {
                gateT = GATE_S;
                UpdateStartGate();
                LobbyWallets.Follow(this, ref noticeKind, ref noticeText);
                LobbyWallets.FollowWallets(this, ref walletsSeen);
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
            FindSettings()?.Process(delta);
            Match?.Process(delta);
            KeepLayersOnTop();
            firstFrame = false;
        }

        /// <summary>
        /// Android back (NOTIFICATION_WM_GO_BACK_REQUEST): "closes the top-most layer (settings, the TEAM box, a popup:
        /// its own way back, PROFILE, the wardrobe); with nothing open it cancels a running search (the search tab's X),
        /// else asks before quitting; while START's match loading runs it does nothing." The port's own: a ban notice
        /// (BanNotice, over the lobby's UI document) is the top-most layer and closes first.
        /// </summary>
        public void GoBack()
        {
            if (BanNotice.Back())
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
