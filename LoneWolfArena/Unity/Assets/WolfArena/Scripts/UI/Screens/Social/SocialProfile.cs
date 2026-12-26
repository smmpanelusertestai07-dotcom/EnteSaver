// Social lane: PROFILE in the lobby and another player's card (scripts/lobby_profile.gd on main). PROFILE is a
// full-screen layer ("Profile") over the lobby: vertical tabs on the left (CAREER, HISTORY, NAME CARD, BLOCKED), the
// open tab in the middle, this player's name card on the right (banner, picture, name with EDIT, level with its XP
// bar, PLAYER ID with COPY, the signature with EDIT, PLAYING SINCE). Not as Godot, where it stands on a blurred picture of the
// lobby: the yard shines through, and beside CAREER's words the player's own figure stands in what he wears (ProfileFigure),
// so the name card has no line for the outfit. The player card (OpenPlayer) is
// another player's name card in a popup: their banner, picture, name, level, FRIEND / BLOCKED, online now or when
// last seen, ID with COPY, CHAT (a friend), the outfit, the signature, their CAREER (or that they hide it: SHOW MY
// CAREER), and DUEL 1 VS 1, ADD FRIEND / REQUEST SENT / REMOVE FRIEND, BLOCK / UNBLOCK (asked first). Its X and back
// go back to the FRIENDS window's tab it came from.
// Lane sp-zones (new in Unity, OWNER CHANGE 15 Dec: REPORT A PLAYER): the card has REPORT for another real player
// (ReportHooks.CanReport), the REPORT sheet over the card, "card", or "history" with the match's time when the card came
// from a HISTORY row; Android back closes the sheet first.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>PROFILE and the player card (LobbyProfile).</summary>
    public sealed class SocialProfile
    {
        public const string ADD_FAILED = SocialTexts.NOT_SENT;
        public const string BLOCKED_LINE = "BLOCKED: THEIR CHALLENGES AND FRIEND REQUESTS ARE IGNORED";
        const float COPIED_S = 1.5f;
        const float FOCUS_S = 0.2f;
        // BY MODE's columns: a counter, the word over it and how wide it is (px); a row's margins at its sides
        static readonly (string Key, string Word, string Node, float Width)[] COUNTS =
            { ("matches", "MATCHES", "Matches", 72f), ("wins", "WINS", "Wins", 50f), ("kills", "KILLS", "Kills", 54f) };
        const float MODE_LEFT = 14f, MODE_RIGHT = 6f, BIG_GAP = 8f;

        static readonly PolyCanvas canvas = new PolyCanvas();          // the draw callbacks' scratch (one thread)
        static readonly string[] BR = { "br" };
        static readonly Vector2[] quad = new Vector2[4];
        static readonly Color[] quadColors = new Color[4];
        static readonly Vector2[] dot = Dot();

        readonly SocialLobby s;
        UiScroll scroll;
        UiBox list;
        UiBox cardBox;
        float cardW = 384f;
        // CAREER, this game's own: the words' width and the page's (px), the part of the screen between the words and the name card,
        // where this player's own figure is seen (shares of its width), the lobby's stage he stands on (null: none), and the page's
        // dark ground beside him and, on another tab, over him
        float words = SocialTexts.WORDS_MIN, width = 1280f;
        Vector2 seen;
        IFigureStage figure;
        VisualElement beside, over;
        float scrollBack = -1f;
        string playerId = "";
        string playerBack = "";
        long playerMatchT = -1;          // [sp-zones] the HISTORY row's match time (unix s) the card came from; -1: none
        UiBox playerBox;
        string playerShown = "";
        double playerT;
        string playerNote = "";
        string blockedShown = "";
        double blockedT;
        bool dirOn;
        // what the name card shows (_card_key), compared field by field each frame: nothing is built for it
        string kName, kAvatar, kBanner, kSig, kBundle, kId;
        long kXp = -1, kCreated = -1;

        public SocialProfile(SocialLobby owner)
        {
            s = owner;
        }

        /// <summary>The PROFILE layer (node "Profile") while it is open, else null.</summary>
        public VisualElement Layer { get; private set; }

        /// <summary>The open tab (a key of PROFILE_TABS).</summary>
        public string Tab { get; private set; } = "career";

        /// <summary>The open tab's content (null: closed).</summary>
        public UiBox List => list;

        /// <summary>The name card's column ("NameCard"; null: closed).</summary>
        public UiBox Card => cardBox;

        /// <summary>The open player card's content ("PlayerCardPopup"; null: none).</summary>
        public UiBox PlayerBox => Alive(playerBox) ? playerBox : null;

        /// <summary>The player the player card shows ("" none).</summary>
        public string PlayerId => playerId;

        ISocialLink Link => s.Link;
        GameState Game => s.Game;
        ISocialDialogs Dialogs => s.Dialogs;

        bool Alive(VisualElement e)
        {
            var m = Dialogs.Modal;
            return e != null && m != null && (m == e || m.Contains(e));
        }

        // ---------------------------------------------------------------- the PROFILE layer

        /// <summary>A dark ground over the whole page: how dark at which share of its width.</summary>
        static UiTextureRect Ground(params (float at, float dark)[] stops)
        {
            var ink = new (float, Color)[stops.Length];
            for (int i = 0; i < stops.Length; i++)
                ink[i] = (stops[i].at, UiColor.WithAlpha(UiKit.INK, stops[i].dark));
            var ground = UiKit.GradientRect(ink, true);
            UiKit.FullRect(ground);
            return ground;
        }

        /// <summary>open: PROFILE on a tab (a key of PROFILE_TABS); open already, it switches to that tab.</summary>
        public void Open(string startTab = "career")
        {
            if (Layer != null)
            {
                Dialogs.CloseModal();           // (the FRIENDS page over it, its BLOCKED tapped)
                ShowTab(startTab);
                return;
            }
            Dialogs.CloseModal();
            Layer = new VisualElement { name = "Profile" };
            UiKit.FullRect(Layer);
            UiLayout.SetMouseFilter(Layer, UiLayout.MOUSE_FILTER_STOP);
            Dialogs.Root.Add(Layer);
            s.Env.ShowLobby?.Invoke(false);
            // The name card is about 30 % of the width. Before it the yard shines through, as under WARDROBE, and this player's own
            // figure stands there beside CAREER's words; another tab gets the whole rest (at least 590 px), dark.
            float vw = s.Env.ViewportWidth != null ? s.Env.ViewportWidth() : 1280f;
            cardW = Mathf.Clamp((float)GMath.Roundf(vw * 0.3f), 384f, 460f);
            float cardLeft = vw - SocialTexts.MARGIN - cardW;
            words = SocialTexts.WordsWidth(cardLeft);
            width = vw;
            seen = new Vector2(SocialTexts.WORDS_LEFT + words, cardLeft) / vw;
            // (soft edges beside him; nothing shines through at the screen's right edge, where the arrow to the friends waits)
            beside = Ground((0f, 0.94f), (seen.x - 80f / vw, 0.9f), (seen.x - 10f / vw, 0.5f), (seen.x + 50f / vw, 0f),
                (seen.y - 40f / vw, 0f), (seen.y, 0.5f), (seen.y + 40f / vw, 0.86f), (1f, 1f));
            over = Ground((0f, 0.97f), (1f, 1f));
            Layer.Add(beside);
            Layer.Add(over);
            figure = Dialogs.Root is Lobby lobby ? ProfileFigure.Of?.Invoke(lobby) : null;
            // the page frame's corner as on FRIENDS: the X box in the corner, PROFILE right-aligned beside it
            var (closeB, _) = SocialDialogs.PageCorner(Layer, "PROFILE", Close);
            closeB.name = "ProfileClose";
            var tabs = SocialKit.VBox(10);
            tabs.name = "ProfileTabs";
            tabs.style.position = Position.Absolute;
            tabs.style.left = SocialTexts.MARGIN;
            tabs.style.top = SocialTexts.TOP;
            Layer.Add(tabs);
            foreach (string[] t in SocialTexts.PROFILE_TABS)
                tabs.AddChild(TabButton(t[0], t[1]));
            scroll = new UiScroll { name = "ProfileBody" };
            UiKit.StyleScroll(scroll);
            Layer.Add(scroll);
            list = SocialKit.VBox(10);
            UiLayout.SetSizeFlagsHorizontal(list, UiLayout.SIZE_EXPAND_FILL);
            scroll.Add(list);
            cardBox = SocialKit.VBox(0);
            cardBox.name = "NameCard";
            UiKit.Anchor(cardBox, 1f, 0f, 1f, 0f, -(SocialTexts.MARGIN + cardW), SocialTexts.TOP, -SocialTexts.MARGIN, SocialTexts.TOP);
            cardBox.style.bottom = StyleKeyword.Auto;
            cardBox.style.marginBottom = StyleKeyword.Null;
            Layer.Add(cardBox);
            closeB.BringToFront();
            BuildCard();
            ShowTab(startTab);
            UiKit.FadeIn(Layer, 0.15f);
        }

        /// <summary>close: the layer goes, the lobby's own controls and its player card come back.</summary>
        public void Close()
        {
            if (Layer != null)
            {
                Layer.RemoveFromHierarchy();
                Layer = null;
                scroll = null;
                list = null;
                cardBox = null;
                beside = over = null;
                figure?.LeaveFigure();
                figure = null;
                ProfileFigure.Across = Vector2.zero;
            }
            s.Env.ShowLobby?.Invoke(true);
            s.Env.PlayerCardChanged?.Invoke();
            WantDirectory(false);
        }

        /// <summary>on_lobby_exit: the player cards are not wanted any more.</summary>
        public void OnLobbyExit() => WantDirectory(false);

        /// <summary>process: the name card follows the profile (the name editor, the signature, a new id), BLOCKED and an
        /// open player card follow what changes elsewhere (every 0.5 s), and the player cards are listened to while
        /// BLOCKED or a player card opened from PROFILE, a room or the social panel shows (FRIENDS listens for its own).</summary>
        public void Process(double delta)
        {
            if (Layer != null)
                figure?.ShowFigure((seen.x + seen.y) * 0.5f);
            if (Layer != null && cardBox != null && CardChanged())
                BuildCard();
            if (scrollBack >= 0f && scroll != null)
            {
                scroll.ScrollVertical = scrollBack;          // (set_deferred: after the new rows are laid out)
                scrollBack = -1f;
            }
            bool cardOpen = Alive(playerBox);
            if (cardOpen)
            {
                playerT -= delta;
                if (playerT <= 0.0)
                {
                    playerT = 0.5;
                    if (PlayerState() != playerShown)
                        FillPlayer();
                }
            }
            else if (playerBox != null)
                playerBox = null;
            if (Layer != null && Tab == "blocked")
            {
                blockedT -= delta;
                if (blockedT <= 0.0)
                {
                    blockedT = 0.5;
                    if (BlockedKey() != blockedShown)
                        ShowTab("blocked", true);
                }
            }
            WantDirectory((Layer != null && Tab == "blocked") || (cardOpen && (playerBack == "" || playerBack == "room")));
        }

        void WantDirectory(bool on)
        {
            if (on == dirOn)
                return;
            dirOn = on;
            if (on)
                Link.StartDirectory("profile");
            else
                Link.StopDirectory("profile");
        }

        UiButton TabButton(string key, string text)
        {
            var b = new UiButton { name = "ProfileTab_" + key, text = text, focusable = false };
            b.style.unityTextAlign = TextAnchor.MiddleLeft;
            b.CustomMinimumSize = new Vector2(SocialTexts.TAB_W, 64f);
            b.AddThemeFontOverride(UiKit.TAB_FONT);
            b.AddThemeFontSizeOverride(22);
            b.Pressed += () =>
            {
                if (key != Tab)
                {
                    UiKit.Play("ui_select", -6.0);
                    ShowTab(key);
                }
            };
            return b;
        }

        /// <summary>_show_tab: a tab; again: built anew where it was scrolled to (keepScroll, BLOCKED after a change).</summary>
        public void ShowTab(string key, bool keepScroll = false)
        {
            if (Layer == null)
                return;
            float was = scroll.ScrollVertical;
            Tab = "career";
            foreach (string[] known in SocialTexts.PROFILE_TABS)
            {
                if (known[0] == key)
                    Tab = key;
            }
            foreach (string[] t in SocialTexts.PROFILE_TABS)
            {
                if (Layer.Q<UiButton>("ProfileTab_" + t[0]) is UiButton b)
                    UiKit.StyleSideTab(b, t[0] == Tab);
            }
            bool career = Tab == "career";
            UiKit.Anchor(scroll, 0f, 0f, 1f, 1f, SocialTexts.WORDS_LEFT, SocialTexts.TOP,
                career ? SocialTexts.WORDS_LEFT + words - width : -(SocialTexts.MARGIN + cardW + 24f), -20f);
            UiLayout.SetVisible(beside, career);
            UiLayout.SetVisible(over, !career);
            ProfileFigure.Across = career ? seen : Vector2.zero;
            list.Clear();
            scroll.ScrollVertical = 0f;
            scrollBack = keepScroll && was > 0f ? was : -1f;
            switch (Tab)
            {
                case "history":
                    FillHistory();
                    break;
                case "namecard":
                    FillNamecard();
                    break;
                case "blocked":
                    FillBlocked();
                    break;
                default:
                    FillCareer();
                    break;
            }
            UiKit.DragScroll(scroll, list);          // a finger drag on a row scrolls the tab
        }

        /// <summary>_head_row: a section title with a dim note after it.</summary>
        static UiBox HeadRow(string title, string note)
        {
            var h = SocialKit.HBox(14);
            h.AddChild(UiKit.Section(title, 21));
            var n = UiKit.Label(note, 17, UiKit.TEXT_DIM, "bold");
            n.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsVertical(n, UiLayout.SIZE_FILL);
            h.AddChild(n);
            return h;
        }

        /// <summary>_empty_plate: a plate with a big title and a dim line under it (a tab with nothing to list).</summary>
        static UiPanel EmptyPlate(string nodeName, string title, string text)
        {
            var p = new UiPanel { name = nodeName };
            var st = UiKit.Chamfer(UiColor.WithAlpha(UiKit.LINE, 0.04f), 10, 1, UiColor.WithAlpha(UiKit.LINE, 0.09f), 24f, BR);
            st.ContentMarginTop = 26f;
            st.ContentMarginBottom = 26f;
            p.AddThemeStyleboxOverride("panel", st);
            var v = SocialKit.VBox(6);
            p.Add(v);
            var t = UiKit.Label(title, 28, UiKit.TEXT, "heavy");
            t.style.unityTextAlign = TextAnchor.UpperCenter;
            v.AddChild(t);
            var l = SocialKit.Wrapped(text, 17, UiKit.TEXT_DIM, "semi", 360f);
            l.style.unityTextAlign = TextAnchor.UpperCenter;
            v.AddChild(l);
            return p;
        }

        // ---------------------------------------------------------------- CAREER

        void FillCareer()
        {
            GDict p = Game.Profile;
            long firstWin = Game.FirstWin();
            list.AddChild(HeadRow("TOTALS", firstWin > 0 ? "FIRST WIN " + SocialTexts.DayText(firstWin, SocialTexts.LocalBiasS()) : "EVERY COUNTED MATCH"));
            var big = SocialKit.HBox((int)BIG_GAP);
            big.name = "CareerBig";
            list.AddChild(big);
            var rows = SocialKit.VBox(0);
            rows.name = "Career";
            list.AddChild(rows);
            foreach (string[] st in SocialTexts.CareerStats(p))
            {
                if (SocialTexts.CAREER_BIG.Contains(st[0]))
                    big.AddChild(BigPlate(st[0], st[1], st[2]));
                else
                    rows.AddChild(StatRow(st[0], st[1], st[2], rows.childCount % 2 == 0));
            }
            list.AddChild(UiKit.Spacer(2f));
            list.AddChild(ModeHead());
            foreach (string m in GameState.CAREER_MODES)
                list.AddChild(ModePlate(m, SocialTexts.ModeStats(p, m)));
        }

        /// <summary>One of the three plates across the words' width: the number large, its word under it.</summary>
        UiPanel BigPlate(string key, string caption, string value)
        {
            float wide = (words - BIG_GAP * (SocialTexts.CAREER_BIG.Count - 1)) / SocialTexts.CAREER_BIG.Count;
            var plate = new UiPanel { name = "Big_" + key };
            var st = UiKit.Chamfer(UiColor.WithAlpha(UiKit.LINE, 0.08f), 8, 0, null, 4f, BR);
            st.ContentMarginTop = 6f;
            st.ContentMarginBottom = 8f;
            st.BorderWidthBottom = 3;
            st.BorderColor = UiColor.WithAlpha(UiKit.LINE, 0.34f);
            plate.AddThemeStyleboxOverride("panel", st);
            UiLayout.SetSizeFlagsHorizontal(plate, UiLayout.SIZE_EXPAND_FILL);
            // (a third of the list each, whatever its number says; the list is a little narrower than the words' room)
            plate.style.flexBasis = 0f;
            UiLayout.SetCustomMinimumSize(plate, new Vector2(0f, 92f));
            var v = SocialKit.VBox(0);
            v.Alignment = UiBox.AlignmentMode.Center;
            plate.Add(v);
            var val = UiKit.Label(value, FitSize(value, "number", 44, 24, wide - 12f), value == "-" ? UiKit.TEXT_DIM : UiKit.TEXT, "number");
            val.name = "Career_" + key;
            val.style.unityTextAlign = TextAnchor.MiddleCenter;
            v.AddChild(val);
            var cap = UiKit.Label(caption, 18, UiKit.TEXT_DIM, "bold");
            cap.style.unityTextAlign = TextAnchor.MiddleCenter;
            v.AddChild(cap);
            return plate;
        }

        /// <summary>A plain row: the word on the left, the number on the right; every second one on a pale ground.</summary>
        static UiPanel StatRow(string key, string caption, string value, bool ground)
        {
            var row = new UiPanel { name = "Row_" + key };
            var st = UiKit.Box(UiColor.WithAlpha(UiKit.LINE, ground ? 0.04f : 0f), 0, 0, Color.clear, 10f);
            st.ContentMarginTop = 0f;
            st.ContentMarginBottom = 0f;
            row.AddThemeStyleboxOverride("panel", st);
            UiLayout.SetCustomMinimumSize(row, new Vector2(0f, 40f));
            var h = SocialKit.HBox(8);
            row.Add(h);
            var cap = UiKit.Label(caption, 18, UiKit.TEXT_DIM, "bold");
            cap.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(cap, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(cap);
            var val = UiKit.Label(value, 24, value == "-" ? UiKit.TEXT_DIM : UiKit.TEXT, "number");
            val.name = "Career_" + key;
            val.style.unityTextAlign = TextAnchor.MiddleRight;
            h.AddChild(val);
            return row;
        }

        /// <summary>BY MODE with the words of its three columns, once over all rows.</summary>
        static UiBox ModeHead()
        {
            var h = SocialKit.HBox(4);
            h.name = "ModeHead";
            var title = UiKit.Section("BY MODE", 21);
            UiLayout.SetSizeFlagsHorizontal(title, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(title);
            foreach (var c in COUNTS)
            {
                var cap = UiKit.Label(c.Word, 17, UiKit.TEXT_DIM, "bold");
                cap.style.unityTextAlign = TextAnchor.MiddleCenter;
                UiLayout.SetCustomMinimumSize(cap, new Vector2(c.Width, 0f));
                UiLayout.SetSizeFlagsVertical(cap, UiLayout.SIZE_FILL);
                h.AddChild(cap);
            }
            var end = new VisualElement { pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(end, new Vector2(MODE_RIGHT - 4f, 0f));      // (the plates' right margin)
            h.AddChild(end);
            return h;
        }

        UiPanel ModePlate(string m, GDict n)
        {
            var plate = new UiPanel { name = "CareerMode_" + m };
            var st = UiKit.Chamfer(UiColor.WithAlpha(UiKit.LINE, 0.04f), 8, 0, null, MODE_LEFT, BR);
            st.ContentMarginTop = 4f;
            st.ContentMarginBottom = 4f;
            st.ContentMarginRight = MODE_RIGHT;
            st.BorderWidthLeft = 4;
            st.BorderColor = UiColor.WithAlpha(UiKit.LINE, 0.34f);
            plate.AddThemeStyleboxOverride("panel", st);
            UiLayout.SetCustomMinimumSize(plate, new Vector2(0f, 40f));
            var h = SocialKit.HBox(4);
            plate.Add(h);
            float counts = 0f;
            foreach (var c in COUNTS)
                counts += c.Width + 4f;
            string called = Game.ModeName(m);
            var title = UiKit.Ellipsis(UiKit.Label(called, FitSize(called, "heavy", 22, 17, words - counts - MODE_LEFT - MODE_RIGHT - 4f), UiKit.TEXT, "heavy"));
            UiLayout.SetSizeFlagsHorizontal(title, UiLayout.SIZE_EXPAND_FILL);
            title.style.unityTextAlign = TextAnchor.MiddleLeft;
            h.AddChild(title);
            foreach (var c in COUNTS)
            {
                string said = SocialTexts.Thousands(SocialTexts.Num(n.Get(c.Key, 0L), 0));
                var num = UiKit.Label(said, FitSize(said, "number", 24, 17, c.Width), UiKit.TEXT, "number");
                num.name = c.Node;
                num.style.unityTextAlign = TextAnchor.MiddleCenter;
                UiLayout.SetCustomMinimumSize(num, new Vector2(c.Width, 0f));
                h.AddChild(num);
            }
            return plate;
        }

        // ---------------------------------------------------------------- HISTORY

        void FillHistory()
        {
            var history = SocialTexts.Items(Game.Profile, "history");
            list.AddChild(HeadRow("LAST MATCHES", GStr.Format("NEWEST FIRST  ·  THE LAST %d", GameState.MAX_HISTORY)));
            if (history.Count == 0)
            {
                list.AddChild(EmptyPlate("HistoryEmpty", "NO MATCHES YET", GStr.Format(
                    "Your last %d matches show up here: TRAINING GROUND against bots, LONE WOLF online, SOLO, DUO and SQUAD. A match you quit counts as LEFT, a defeat. The target dummy is not counted.",
                    GameState.MAX_HISTORY)));
                return;
            }
            long now = s.Env.Now();
            for (int i = 0; i < history.Count; i++)
                list.AddChild(HistoryRow(history[i] as GDict ?? new GDict(), i, now));
        }

        /// <summary>_history_row: one HISTORY row (HistoryRow_&lt;n&gt;); against another player it is a button with a "&gt;"
        /// that opens their card; against the bot a plain plate.</summary>
        VisualElement HistoryRow(GDict e, int i, long now)
        {
            UiBox hb = HistoryContent(e, now);
            var st = UiKit.Chamfer(UiColor.WithAlpha(UiKit.LINE, 0.04f), 8, 0, null, 12f, BR);
            st.ContentMarginLeft = 0f;
            st.ContentMarginTop = 0f;
            st.ContentMarginBottom = 0f;
            st.ContentMarginRight = 40f;               // every row keeps the ">" room: the columns line up
            string id = GV.Str(e.Get("id", ""));
            string rowName = GStr.Format("HistoryRow_%d", i);
            if (!Game.IsPlayerId(id))
            {
                var plate = new UiPanel { name = rowName };
                plate.AddThemeStyleboxOverride("panel", st);
                UiLayout.SetCustomMinimumSize(plate, new Vector2(0f, 64f));
                plate.Add(hb);
                return plate;
            }
            var b = new UiButton { name = rowName, focusable = false };
            b.CustomMinimumSize = new Vector2(0f, 64f);
            var hover = (StyleBoxFlat)st.Duplicate();
            hover.BgColor = UiColor.WithAlpha(UiKit.LINE, 0.13f);
            var down = (StyleBoxFlat)st.Duplicate();
            down.BgColor = UiColor.WithAlpha(UiKit.LINE, 0.16f);
            b.AddThemeStyleboxOverride("normal", st);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("pressed", down);
            b.AddThemeStyleboxOverride("hover_pressed", down);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            UiKit.Anchor(hb, 0f, 0f, 1f, 1f, 0f, 0f, -st.ContentMarginRight, 0f);      // room for the ">"
            hb.pickingMode = PickingMode.Ignore;
            hb.Query<VisualElement>().ForEach(n => n.pickingMode = PickingMode.Ignore);   // the touch is the row button's
            b.Add(hb);
            b.Draw += mgc =>
            {
                Vector2 c = new Vector2(b.Size.x - 20f, b.Size.y * 0.5f);
                canvas.DrawPolyline(new[] { c + new Vector2(-4f, -8f), c + new Vector2(4f, 0f), c + new Vector2(-4f, 8f) },
                    b.IsHovered() || b.IsPressed() ? UiKit.TEXT : UiColor.WithAlpha(UiKit.LINE, 0.62f), 2.5f, true);
                canvas.Paint(mgc);
            };
            long matchT = Math.Max(SocialTexts.Num(e.Get("t", 0L), 0), 0);       // (HistoryEntry keeps it a time)
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                OpenPlayer(id, "", matchT);         // [sp-zones] (its REPORT names this match: ctx "history")
            };
            return b;
        }

        /// <summary>_history_content: the result slab (word, rounds), VS the opponent, the mode and how long ago, then
        /// kills, damage and headshots.</summary>
        UiBox HistoryContent(GDict e, long now)
        {
            string r = GV.Str(e.Get("result", "lost"));
            Color col = SocialTexts.ResultColor(r);
            var hb = SocialKit.HBox(10);
            var slab = new UiPanel();
            var ss = UiKit.Box(UiColor.WithAlpha(col, 0.17f), 0, 0, Color.clear, 12f);
            ss.BorderWidthLeft = 5;
            ss.BorderColor = col;
            ss.ContentMarginTop = 4f;
            ss.ContentMarginBottom = 4f;
            slab.AddThemeStyleboxOverride("panel", ss);
            UiLayout.SetCustomMinimumSize(slab, new Vector2(112f, 0f));
            var sv = SocialKit.VBox(-5);
            sv.Alignment = UiBox.AlignmentMode.Center;
            slab.Add(sv);
            bool bay = GV.Str(e.Get("mode", "")) == GameState.BAY_MODE;
            var word = UiKit.Label(bay && r == "lost" ? "OUT" : SocialTexts.RESULT_WORDS.TryGetValue(r, out string w) ? w : "DEFEAT", 23, col, "heavy");
            word.name = "Result";
            sv.AddChild(word);
            if (e.Get("left_by_them", false) is bool gone && gone)
            {
                // a win because the opponent left: the rounds (often 0 - 2) would read as a loss
                var left = UiKit.Label("OPPONENT LEFT", 17, UiKit.TEXT_DIM, "heavy");
                left.name = "OpponentLeft";
                sv.AddChild(left);
            }
            else
            {
                var score = UiKit.Label(bay ? SocialTexts.PlaceText(e)
                    : GStr.Format("%d - %d", SocialTexts.Num(e.Get("score", 0L), 0), SocialTexts.Num(e.Get("enemy_score", 0L), 0)),
                    20, UiKit.TEXT, "number");
                score.name = "Score";
                sv.AddChild(score);
            }
            hb.AddChild(slab);
            var info = SocialKit.VBox(-2);
            UiLayout.SetSizeFlagsHorizontal(info, UiLayout.SIZE_EXPAND_FILL);
            info.Alignment = UiBox.AlignmentMode.Center;
            string[] texts = SocialTexts.HistoryTexts(e, Game);
            var who = UiKit.Ellipsis(UiKit.Label(texts[0], 21, UiKit.TEXT, "bold"));
            who.name = "Enemy";
            info.AddChild(who);
            string when = SocialTexts.TimeAgo(SocialTexts.Num(e.Get("t", 0L), 0), now);
            var sub = UiKit.Ellipsis(UiKit.Label(texts[1] + (e.Get("local", false) is bool loc && loc ? " · LOCAL" : "")
                + (when != "" ? "  ·  " + when : ""), 17, UiKit.TEXT_DIM, "bold"));
            sub.name = "When";
            info.AddChild(sub);
            hb.AddChild(info);
            foreach (var (k, cap, node, wide) in new[] { ("kills", "KILLS", "Kills", 48f), ("damage", "DAMAGE", "Damage", 66f), ("headshots", "HEADSHOTS", "Headshots", 88f) })
            {
                var c = SocialKit.VBox(-4);
                UiLayout.SetCustomMinimumSize(c, new Vector2(wide, 0f));
                c.Alignment = UiBox.AlignmentMode.Center;
                var val = UiKit.Label(SocialTexts.Thousands(SocialTexts.Num(e.Get(k, 0L), 0)), 22, UiKit.TEXT, "number");
                val.name = node;
                val.style.unityTextAlign = TextAnchor.UpperCenter;
                c.AddChild(val);
                var cl = UiKit.Label(cap, 17, UiKit.TEXT_DIM, "bold");
                cl.style.unityTextAlign = TextAnchor.UpperCenter;
                c.AddChild(cl);
                hb.AddChild(c);
            }
            return hb;
        }

        // ---------------------------------------------------------------- NAME CARD

        /// <summary>_fill_namecard: the banners and the pictures in rows that wrap to the page's width.</summary>
        void FillNamecard()
        {
            list.AddChild(HeadRow("BANNER", "THE ART BEHIND YOUR NAME CARD"));
            var grid = Flow("Banners");
            list.AddChild(grid);
            foreach (string id in GameState.BANNERS)
                grid.Add(BannerChoice(id));
            list.AddChild(UiKit.Spacer(4f));
            if (LobbyHooks.LevelFrames)
            {
                list.AddChild(HeadRow("FRAMES", "THEY COME WITH YOUR LEVEL"));
                list.AddChild(FramesRow());
                list.AddChild(UiKit.Spacer(4f));
            }
            list.AddChild(HeadRow("PROFILE PICTURE", "THE EMBLEM, ART OR AN OUTFIT"));
            var row = Flow("Avatars");                // 6 or 8 a row: as wide as the banners' rows
            list.AddChild(row);
            foreach (string a in Game.AvatarIds())
                row.Add(AvatarChoice(a));
            list.AddChild(SocialKit.Wrapped("Saved at once. Other players see your name card when they tap your name in their ONLINE window.",
                17, UiKit.TEXT_DIM, "semi", 300f));
        }

        /// <summary>The eight frames of the levels in one row, each with its level: those he has in their colours, the others pale. There is
        /// nothing to choose: the highest one stands round his picture by itself.</summary>
        VisualElement FramesRow()
        {
            const float GAP = 9f, LINE = 22f;
            int count = LevelFrames.LEVELS.Count, level = Game.Level();
            float wide = width - SocialTexts.WORDS_LEFT - SocialTexts.MARGIN - cardW - 24f;      // (the tab's own: ShowTab)
            float side = Mathf.Min(64f, Mathf.Floor((wide - GAP * (count - 1)) / count));
            var row = new VisualElement { name = "Frames", pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexShrink = 0f;
            for (int i = 0; i < count; i++)
            {
                int needs = LevelFrames.LEVELS[i];
                var cell = new VisualElement { name = "Frame_" + needs, pickingMode = PickingMode.Ignore };
                cell.style.width = side;
                cell.style.height = side + LINE;
                cell.style.marginRight = i < count - 1 ? GAP : 0f;
                cell.style.flexShrink = 0f;
                var pic = new DrawnElement { name = "FramePicture", pickingMode = PickingMode.Ignore };
                pic.OnDraw = (ci, size) => LevelFrame.Draw(ci, needs, new Rect(Vector2.zero, size));
                pic.style.width = side;
                pic.style.height = side;
                pic.style.opacity = level >= needs ? 1f : 0.45f;
                cell.Add(pic);
                var says = UiKit.Label("LV " + needs, 17, level >= needs ? UiKit.TEXT : UiKit.TEXT_DIM, "bold");
                says.name = "FrameLevel";
                says.style.unityTextAlign = TextAnchor.MiddleCenter;
                UiKit.Anchor(says, 0f, 1f, 1f, 1f, -4f, -LINE, 4f, 0f);
                cell.Add(says);
                row.Add(cell);
            }
            return row;
        }

        /// <summary>HFlowContainer with h / v separation 10: children in rows that wrap (each keeps 10 px right and below;
        /// the row's last 10 px are taken back).</summary>
        static VisualElement Flow(string name)
        {
            var f = new VisualElement { name = name };
            f.style.flexDirection = FlexDirection.Row;
            f.style.flexWrap = Wrap.Wrap;
            f.style.marginRight = -10f;
            f.style.marginBottom = -10f;
            f.style.flexShrink = 0f;
            return f;
        }

        static void Plain(UiButton b)
        {
            b.focusable = false;
            foreach (string st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
        }

        UiButton BannerChoice(string id)
        {
            var b = new UiButton { name = "Banner_" + id };
            Vector2 size = SocialTexts.BANNER_CHOICE;
            b.CustomMinimumSize = size;
            b.style.marginRight = 10f;
            b.style.marginBottom = 10f;
            Plain(b);
            Sprite art = SocialKit.BannerArt(id);
            b.Draw += mgc =>
            {
                Vector2 sz = b.Size;
                DrawCover(art, new Rect(Vector2.zero, sz));
                canvas.DrawRect(new Rect(0f, sz.y - 25f, sz.x, 25f), UiColor.WithAlpha(UiKit.GLASS, 0.62f));
                if (GV.Str(Game.Profile.Get("banner", "")) == id)
                {
                    canvas.DrawRect(new Rect(new Vector2(1.5f, 1.5f), sz - new Vector2(3f, 3f)), UiKit.ACCENT, false, 3f);
                    UiKit.DrawTickCorner(canvas, sz, 30f);
                }
                else if (b.IsHovered() || b.IsPressed())
                    canvas.DrawRect(new Rect(Vector2.one, sz - new Vector2(2f, 2f)), UiColor.WithAlpha(UiKit.LINE, 0.8f), false, 2f);
                else
                    canvas.DrawRect(new Rect(new Vector2(0.5f, 0.5f), sz - Vector2.one), UiColor.WithAlpha(UiKit.LINE, 0.18f), false, 1f);
                canvas.Paint(mgc);
            };
            var title = UiKit.Ellipsis(UiKit.Label(SocialTexts.BannerName(id), 17, UiKit.TEXT, "bold"));
            title.name = "BannerName";
            title.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiKit.Anchor(title, 0f, 1f, 1f, 1f, 9f, -25f, -31f, 0f);
            b.Add(title);
            b.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                Game.Profile["banner"] = id;
                Game.SaveProfile();
                AfterCardChange();
            };
            return b;
        }

        UiButton AvatarChoice(string avatar)
        {
            var b = new UiButton { name = "Avatar_" + avatar };
            b.CustomMinimumSize = new Vector2(88f, 114f);
            b.style.marginRight = 10f;
            b.style.marginBottom = 10f;
            Plain(b);
            Sprite art = SocialKit.AvatarArt(avatar, Game);
            b.Draw += mgc =>
            {
                float w = b.Size.x;
                var tile = new Rect(0f, 0f, w, w);
                canvas.DrawRect(tile, UiColor.WithAlpha(UiKit.GLASS, 0.88f));
                SocialKit.DrawAvatar(canvas, art, new Rect(4f, 4f, w - 8f, w - 8f));
                if (GameState.ShownAvatar(GV.Str(Game.Profile.Get("avatar", ""))) == avatar)
                {
                    canvas.DrawRect(new Rect(new Vector2(1.5f, 1.5f), tile.size - new Vector2(3f, 3f)), UiKit.ACCENT, false, 3f);
                    UiKit.DrawTickCorner(canvas, tile.size, 26f);
                }
                else if (b.IsHovered() || b.IsPressed())
                    canvas.DrawRect(new Rect(Vector2.one, tile.size - new Vector2(2f, 2f)), UiColor.WithAlpha(UiKit.LINE, 0.8f), false, 2f);
                else
                    canvas.DrawRect(new Rect(new Vector2(0.5f, 0.5f), tile.size - Vector2.one), UiColor.WithAlpha(UiKit.LINE, 0.18f), false, 1f);
                canvas.Paint(mgc);
            };
            var title = UiKit.Ellipsis(UiKit.Label(SocialTexts.AvatarName(avatar), 17, UiKit.TEXT_DIM, "bold"));
            title.name = "AvatarName";
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            UiKit.Anchor(title, 0f, 1f, 1f, 1f, 0f, -22f, 0f, 0f);
            b.Add(title);
            PaintPicked(b);
            b.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                Game.Profile["avatar"] = avatar;
                Game.SaveProfile();
                AfterCardChange();
            };
            return b;
        }

        /// <summary>A picture's name in the picker: TEXT when it is the one picked, else TEXT_DIM.</summary>
        void PaintPicked(UiButton b)
        {
            if (UiKit.Child(b, "AvatarName") is Label l)
                l.style.color = b.name == "Avatar_" + GameState.ShownAvatar(GV.Str(Game.Profile.Get("avatar", ""))) ? UiKit.TEXT : UiKit.TEXT_DIM;
        }

        /// <summary>_after_card_change: a banner or picture was picked: the pickers, the name card and the lobby's player
        /// card follow.</summary>
        void AfterCardChange()
        {
            foreach (string n in new[] { "Banners", "Avatars" })
            {
                var box = list != null ? UiKit.Child(list, n) : null;
                if (box == null)
                    continue;
                for (int i = 0; i < box.childCount; i++)
                {
                    box[i].MarkDirtyRepaint();
                    if (box[i] is UiButton b)
                        PaintPicked(b);
                }
            }
            BuildCard();
            s.Env.PlayerCardChanged?.Invoke();
        }

        // ---------------------------------------------------------------- BLOCKED

        /// <summary>The blocked players, then [Unity only: Godot forgets a mute at its end] the muted ones.</summary>
        void FillBlocked()
        {
            blockedShown = BlockedKey();
            var blocked = SocialTexts.Items(Game.Profile, "blocked");
            list.AddChild(HeadRow("BLOCKED PLAYERS", GStr.Format("%d OF %d", blocked.Count, GameState.MAX_BLOCKED)));
            list.AddChild(SocialKit.Wrapped(SocialTexts.BLOCKED_NOTE, 17, UiKit.TEXT_DIM, "semi", 300f));
            if (blocked.Count == 0)
                list.AddChild(EmptyPlate("BlockedEmpty", SocialTexts.NO_BLOCKED, SocialTexts.NO_BLOCKED_TEXT));
            ListPlayers(blocked, "BlockedRow_", "UNBLOCK", "Unblock_", AskUnblockListed);

            var muted = SocialTexts.Items(Game.Profile, "muted");
            list.AddChild(HeadRow("MUTED PLAYERS", GStr.Format("%d OF %d", muted.Count, GameState.MAX_MUTED)));
            list.AddChild(SocialKit.Wrapped(SocialTexts.MUTED_NOTE, 17, UiKit.TEXT_DIM, "semi", 300f));
            if (muted.Count == 0)
                list.AddChild(EmptyPlate("MutedEmpty", SocialTexts.NO_MUTED, SocialTexts.NO_MUTED_TEXT));
            ListPlayers(muted, "MutedRow_", "UNMUTE", "Unmute_", (id, who) =>
            {
                VoiceButtons.Voice.SetMuted(id, false);
                ShowTab("blocked", true);
            });
        }

        /// <summary>A row for each of `players`, the latest first: their name, which opens their card, and `button`, which
        /// lifts it (`lift`: the id and the label).</summary>
        void ListPlayers(IList players, string rowName, string button, string buttonName, Action<string, string> lift)
        {
            for (int i = players.Count - 1; i >= 0; i--)
            {
                var e = players[i] as GDict;
                string id = e != null ? GV.Str(e.Get("id", "")) : "";
                string code = SocialTexts.FriendCode(id);
                var row = SocialKit.HBox(12);
                row.name = rowName + code;
                string label = SocialTexts.WhoLabel(id, Game, Link, e);
                var nb = SocialKit.PlayerButton(id, label);
                nb.Pressed += () => OpenPlayer(id, "");
                row.AddChild(nb);
                var un = UiKit.Button(button, 19, "light", new Vector2(170f, 56f));
                un.name = buttonName + code;
                un.Pressed += () => lift(id, label);
                row.AddChild(un);
                list.AddChild(row);
            }
        }

        /// <summary>_blocked_key: what BLOCKED shows, in one string: the blocks and mutes, and the names known for them.</summary>
        string BlockedKey()
        {
            var parts = new List<string>();
            foreach (string k in new[] { "blocked", "muted" })
            {
                foreach (object o in SocialTexts.Items(Game.Profile, k))
                {
                    var e = o as GDict;
                    parts.Add(SocialTexts.WhoLabel(e != null ? GV.Str(e.Get("id", "")) : "", Game, Link, e));
                }
                parts.Add(k);
            }
            return string.Join("|", parts);
        }

        void AskUnblockListed(string id, string who)
        {
            Dialogs.Confirm("UNBLOCK PLAYER", SocialTexts.UnblockQuestion(who), "UNBLOCK", () =>
            {
                Game.Unblock(id);
                ShowTab("blocked", true);
            });
        }

        // ---------------------------------------------------------------- the name card (own)

        bool CardChanged()
        {
            GDict p = Game.Profile;
            return (p.Get("name") as string ?? "") != kName || (p.Get("avatar") as string ?? "") != kAvatar
                || (p.Get("banner") as string ?? "") != kBanner || (p.Get("signature") as string ?? "") != kSig
                || (p.Get("bundle") as string ?? "") != kBundle || SocialTexts.Num(p.Get("xp"), 0) != kXp
                || SocialTexts.Num(p.Get("created"), 0) != kCreated || Link.MyId != kId;
        }

        void KeepCardKey()
        {
            GDict p = Game.Profile;
            kName = p.Get("name") as string ?? "";
            kAvatar = p.Get("avatar") as string ?? "";
            kBanner = p.Get("banner") as string ?? "";
            kSig = p.Get("signature") as string ?? "";
            kBundle = p.Get("bundle") as string ?? "";
            kXp = SocialTexts.Num(p.Get("xp"), 0);
            kCreated = SocialTexts.Num(p.Get("created"), 0);
            kId = Link.MyId;
        }

        /// <summary>_build_card: the name card again (banner head, ID with COPY, signature with EDIT, outfit, since).</summary>
        void BuildCard()
        {
            if (cardBox == null)
                return;
            cardBox.Clear();
            KeepCardKey();
            GDict p = Game.Profile;
            cardBox.AddChild(BannerHead(GV.Str(p.Get("name", "")), GV.Str(p.Get("avatar", "")), GV.Str(p.Get("banner", "")), Game.Level(),
                cardW, (float)GMath.Roundf(cardW / 3f), true));
            var body = new UiPanel();
            var st = UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.88f), 14, 1, UiColor.WithAlpha(UiKit.LINE, 0.09f), 16f, BR);
            st.ContentMarginTop = 10f;
            st.ContentMarginBottom = 14f;
            st.BorderWidthTop = 0;
            body.AddThemeStyleboxOverride("panel", st);
            cardBox.AddChild(body);
            var v = SocialKit.VBox(8);
            body.Add(v);
            string myId = Link.MyId;
            var idRow = SocialKit.HBox(12);
            v.AddChild(idRow);
            var idf = Field("PLAYER ID", myId != "" ? "#" + SocialTexts.FriendCode(myId) : "GETTING READY...", 26, "heavy", UiKit.TEXT, "CardId");
            UiLayout.SetSizeFlagsHorizontal(idf, UiLayout.SIZE_EXPAND_FILL);
            idRow.AddChild(idf);
            var copy = UiKit.Button("COPY", 18, "light", new Vector2(124f, 56f));
            copy.name = "CardCopy";
            copy.Disabled = myId == "";
            copy.Pressed += () =>
            {
                string full = Link.MyId;
                if (full != "")
                {
                    s.Env.ClipboardSet?.Invoke(full);        // the whole id: a search finds a player by its start
                    Copied(copy);
                }
            };
            idRow.AddChild(copy);
            var sigRow = SocialKit.HBox(12);
            v.AddChild(sigRow);
            string sig = GV.Str(p.Get("signature", ""));
            string sigText = sig != "" ? "“" + sig + "”" : "NO SIGNATURE YET";
            // The line beside EDIT (the card's inner width less EDIT and the gap) shrinks a long signature to fit, as
            // the name does: other players see it whole on their wider popup.
            float sigW = cardW - 32f - 56f - 12f;
            var sf = Field("SIGNATURE", sigText, FitSize(sigText, "semi", 19, 17, sigW - 4f), "semi", sig != "" ? UiKit.TEXT : UiKit.TEXT_DIM,
                "CardSignature");
            UiLayout.SetSizeFlagsHorizontal(sf, UiLayout.SIZE_EXPAND_FILL);
            sigRow.AddChild(sf);
            var edit = SocialKit.PencilButton();
            edit.name = "CardEditSignature";
            edit.Pressed += EditSignature;
            sigRow.AddChild(edit);
            var since = UiKit.Label(SocialTexts.SinceText(SocialTexts.Num(p.Get("created", 0L), 0), s.Env.Now(), s.Env.Bias()), 17, UiKit.TEXT_DIM, "bold");
            since.name = "CardSince";
            v.AddChild(since);
            cardBox.AddChild(UiKit.Spacer(10f));
            // (Godot says that the career stays on this phone: Tools/ported_from/gap_social.txt)
            cardBox.AddChild(SocialKit.Wrapped("Other players see this name card, and your career unless you turn SHOW MY CAREER off.", 17,
                UiKit.TEXT_DIM, "semi", cardW));
        }

        /// <summary>_field: a small caption over a value (the name card's rows); the value label is named `valueName`.</summary>
        static UiBox Field(string caption, string value, int fontSize, string kind, Color color, string valueName)
        {
            var v = SocialKit.VBox(-3);
            v.Alignment = UiBox.AlignmentMode.Center;
            v.AddChild(UiKit.Label(caption, 17, UiKit.TEXT_DIM, "bold"));
            var l = UiKit.Ellipsis(UiKit.Label(value, fontSize, color, kind));
            l.name = valueName;
            v.AddChild(l);
            return v;
        }

        /// <summary>fit_size: the largest font size from `size` down to `smallest` at which `text` fits `width`.</summary>
        public static int FitSize(string text, string kind, int size, int smallest, float width)
        {
            int fs = size;
            while (fs > smallest && UiKit.StringWidth(kind, text, fs) > width)
                fs--;
            return fs;
        }

        /// <summary>outfit_thumb: an outfit as its wardrobe picture (PlayerOutfit; its name as the tooltip): the portrait
        /// on the outfit's colour glow with its colour bar.</summary>
        public static VisualElement OutfitThumb(string id)
        {
            string oid = SocialTexts.OutfitId(id);
            var t = new VisualElement { name = "PlayerOutfit", tooltip = SocialTexts.OutfitName(oid) };
            UiLayout.SetCustomMinimumSize(t, new Vector2(66f, 86f));
            UiLayout.SetMouseFilter(t, UiLayout.MOUSE_FILTER_PASS);
            Color col = SocialTexts.OutfitColor(oid);
            Texture2D pic = UiKit.Texture("bundle_" + oid + ".png");
            var glow = UiKit.RadialGlow(UiColor.WithAlpha(col, 0.55f));
            t.generateVisualContent += mgc =>
            {
                var r = new Rect(Vector2.zero, t.layout.size);
                canvas.DrawRect(r, WardrobeRules.ITEM_BG);
                canvas.DrawTextureRectRegion(glow.Texture, new Rect(0f, 0f, r.width, r.height - 4f), new Rect(0f, 0f, 1f, 1f), Color.white);
                if (pic != null)
                {
                    float ph = r.height - 8f;
                    float pw = ph * 0.75f;
                    canvas.DrawTextureRectRegion(pic, new Rect((r.width - pw) * 0.5f, 2f, pw, ph), new Rect(0f, 0f, 1f, 1f), Color.white);
                }
                canvas.DrawRect(new Rect(0f, r.height - 4f, r.width, 4f), col);
                canvas.DrawRect(r, UiColor.WithAlpha(UiKit.LINE, 0.18f), false, 1f);
                canvas.Paint(mgc);
            };
            return t;
        }

        /// <summary>_copied: COPY says COPIED for a moment.</summary>
        static void Copied(UiButton b)
        {
            b.text = "COPIED";
            b.schedule.Execute(() =>
            {
                if (b.parent != null)
                    b.text = "COPY";
            }).StartingIn((long)(COPIED_S * 1000f));
        }

        void DrawCover(Sprite art, Rect r)
        {
            if (art == null)
                canvas.DrawRect(r, UiKit.INK);
            else
                Login.DrawCover(canvas, art, r, Color.white);
        }

        /// <summary>
        /// _banner_head: the top of a name card: the banner art with the profile picture, the name and the level over its
        /// darker left part. own: this player's (the picture opens NAME CARD, the name has EDIT, an XP bar to the next
        /// level); else another player's (FRIEND / BLOCKED chips, and the status line under the level).
        /// </summary>
        VisualElement BannerHead(string who, string avatar, string banner, long level, float w, float h, bool own,
            string status = "", bool online = false, bool friend = false, bool blocked = false)
        {
            var head = new VisualElement { name = "CardHead" };
            UiLayout.SetCustomMinimumSize(head, new Vector2(w, h));
            head.style.overflow = Overflow.Hidden;                // clip_contents
            Sprite art = SocialKit.BannerArt(banner);
            UiLayout.SetMeta(head, "banner", banner);
            head.generateVisualContent += mgc =>
            {
                Vector2 sz = head.layout.size;
                DrawCover(art, new Rect(Vector2.zero, sz));
                // the left part darker, so the name reads over any banner (their motifs sit on the right)
                float x1 = sz.x * 0.46f;
                float x2 = sz.x * 0.92f;
                var a = UiColor.WithAlpha(UiKit.GLASS, 0.84f);
                var b = new Color(0f, 0f, 0f, 0.55f);
                var c = new Color(0f, 0f, 0f, 0f);
                Quad(0f, x1, sz.y, a, b);
                canvas.DrawPolygon(quad, quadColors);
                Quad(x1, x2, sz.y, b, c);
                canvas.DrawPolygon(quad, quadColors);
                canvas.DrawRect(new Rect(0f, sz.y - 3f, sz.x, 3f), UiColor.WithAlpha(UiKit.LINE, 0.34f));
                canvas.Paint(mgc);
            };
            float avS = h - 36f;
            Sprite pic = SocialKit.AvatarArt(avatar, Game);
            VisualElement av;
            if (own)
            {
                var ab = new UiButton();
                Plain(ab);
                ab.Pressed += () =>
                {
                    UiKit.Play("ui_click", -4.0);
                    ShowTab("namecard");
                };
                var change = UiKit.Label("CHANGE", 17, UiKit.TEXT, "bold");
                change.name = "AvatarChange";
                change.style.unityTextAlign = TextAnchor.MiddleCenter;
                float up = LevelFrame.Has(level) ? (h - 18f) * LevelFrames.OPENING * 0.5f - (h - 36f) * 0.5f : 0f;         // (to the frame's opening)
                UiKit.Anchor(change, 0f, 1f, 1f, 1f, 3f, -23f + up, -3f, -3f + up);
                ab.Add(change);
                void Hot() => change.style.color = ab.IsHovered() || ab.IsPressed() ? UiKit.ACCENT : UiKit.TEXT;
                ab.RegisterCallback<PointerEnterEvent>(_ => Hot());
                ab.RegisterCallback<PointerLeaveEvent>(_ => Hot());
                ab.RegisterCallback<PointerDownEvent>(_ => Hot(), TrickleDown.TrickleDown);
                ab.RegisterCallback<PointerUpEvent>(_ => Hot(), TrickleDown.TrickleDown);
                ab.RegisterCallback<PointerCaptureOutEvent>(_ => Hot());
                ab.Draw += mgc =>
                {
                    AvatarTile(ab.Size, pic, true, ab.IsHovered() || ab.IsPressed(), level);
                    canvas.Paint(mgc);
                };
                av = ab;
            }
            else
            {
                av = new VisualElement { pickingMode = PickingMode.Ignore };
                var plain = av;
                av.generateVisualContent += mgc =>
                {
                    AvatarTile(plain.layout.size, pic, false, false, level);
                    canvas.Paint(mgc);
                };
            }
            av.name = "CardAvatar";
            UiLayout.SetMeta(av, "avatar", avatar);
            UiKit.Anchor(av, 0f, 0f, 0f, 0f, 16f, 18f, 16f + avS, 18f + avS);
            head.Add(av);
            float x = 16f + avS + 16f;
            float nameW = w - x - (own ? 80f : 16f);
            var nm = UiKit.Ellipsis(UiKit.Outlined(UiKit.Label(who, FitSize(who, "heavy", own ? 31 : 36, 22, nameW - 8f), UiKit.TEXT, "heavy"),
                4, UiColor.WithAlpha(UiKit.GLASS, 0.62f)));
            nm.name = "CardName";
            nm.style.unityTextAlign = TextAnchor.MiddleLeft;
            float ny = own ? 10f : 14f;
            UiKit.Anchor(nm, 0f, 0f, 0f, 0f, x, ny, x + nameW, ny + 44f);
            head.Add(nm);
            var lvRow = SocialKit.HBox(10);
            lvRow.pickingMode = PickingMode.Ignore;
            lvRow.style.position = Position.Absolute;
            lvRow.style.left = x;
            lvRow.style.top = own ? 52f : 62f;
            head.Add(lvRow);
            if (level > 0)                     // 0: unknown (a card from before v2, or none yet)
            {
                var lv = UiKit.Outlined(UiKit.Label(GStr.Format("LV %d", level), 23, UiKit.TEXT, "heavy"), 3, new Color(0f, 0f, 0f, 0.5f));
                lv.name = "CardLevel";
                lvRow.AddChild(lv);
            }
            if (own)
            {
                var edit = SocialKit.PencilButton();
                edit.name = "CardEditName";
                UiKit.Anchor(edit, 0f, 0f, 0f, 0f, w - 12f - 56f, 8f, w - 12f, 64f);
                edit.Pressed += () => s.Env.EditName?.Invoke();
                head.Add(edit);
                long xpNow = SocialTexts.Num(Game.Profile.Get("xp", 0L), 0) % GameState.XP_PER_LEVEL;
                var xpL = UiKit.Outlined(UiKit.Label(GStr.Format("%d / %d XP", xpNow, GameState.XP_PER_LEVEL), 17, UiKit.TEXT, "bold"), 3,
                    new Color(0f, 0f, 0f, 0.5f));
                xpL.name = "CardXpText";
                xpL.style.unityTextAlign = TextAnchor.MiddleLeft;
                UiLayout.SetSizeFlagsVertical(xpL, UiLayout.SIZE_FILL);
                lvRow.AddChild(xpL);
                int next = LobbyHooks.LevelFrames ? LevelFrames.Next(level) : -1;
                if (next >= 0)
                {
                    var frame = UiKit.Outlined(UiKit.Label(GStr.Format("NEXT FRAME: %s AT LV %d", LevelFrames.NAMES[next], LevelFrames.LEVELS[next]), 17, UiKit.TEXT, "heavy"), 3,
                        new Color(0f, 0f, 0f, 0.5f));
                    frame.name = "CardNextFrame";
                    frame.style.unityTextAlign = TextAnchor.MiddleLeft;
                    UiKit.Anchor(frame, 0f, 0f, 0f, 0f, x, 86f, w - 18f, 110f);
                    head.Add(frame);
                }
                var bar = new VisualElement { name = "CardXp", pickingMode = PickingMode.Ignore };
                UiKit.Anchor(bar, 0f, 0f, 0f, 0f, x, h - 26f, w - 18f, h - 18f);
                bar.generateVisualContent += mgc =>
                {
                    Vector2 bs = bar.layout.size;
                    canvas.DrawRect(new Rect(Vector2.zero, bs), UiColor.WithAlpha(UiKit.LINE, 0.16f));
                    canvas.DrawRect(new Rect(0f, 0f, bs.x * (float)Game.LevelProgress(), bs.y), UiKit.TEXT);
                    canvas.Paint(mgc);
                };
                head.Add(bar);
                return head;
            }
            foreach (var (word, bg, fg, on) in new[] { ("FRIEND", UiKit.ACCENT, UiKit.INK, friend), ("BLOCKED", UiKit.DANGER_FILL, UiKit.TEXT, blocked) })
            {
                if (!on)
                    continue;
                var pc = new UiPanel { name = "Chip_" + word };
                var cs = UiKit.Chamfer(bg, 6, 0, Color.clear, 9f, BR);
                cs.ContentMarginTop = 1f;
                cs.ContentMarginBottom = 1f;
                pc.AddThemeStyleboxOverride("panel", cs);
                UiLayout.SetSizeFlagsVertical(pc, UiLayout.SIZE_SHRINK_CENTER);
                pc.Add(UiKit.Label(word, 17, fg, "heavy"));
                lvRow.AddChild(pc);
            }
            var stRow = SocialKit.HBox(8);
            stRow.pickingMode = PickingMode.Ignore;
            stRow.style.position = Position.Absolute;
            stRow.style.left = x;
            stRow.style.top = 104f;
            head.Add(stRow);
            var d = new VisualElement { name = "StatusDot", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(d, new Vector2(14f, 14f));
            UiLayout.SetSizeFlagsVertical(d, UiLayout.SIZE_SHRINK_CENTER);
            Color dc = online ? SocialTexts.ONLINE_GREEN : UiColor.WithAlpha(UiKit.LINE, 0.2f);
            d.generateVisualContent += mgc =>
            {
                canvas.DrawColoredPolygon(dot, dc);
                canvas.DrawPolyline(dot, new Color(0f, 0f, 0f, 0.5f), 1.5f, true);
                canvas.Paint(mgc);
            };
            stRow.AddChild(d);
            var stl = UiKit.Outlined(UiKit.Label(status, 19, online ? SocialTexts.ONLINE_GREEN : UiKit.TEXT, "bold"), 3, new Color(0f, 0f, 0f, 0.5f));
            stl.name = "PlayerStatus";
            stRow.AddChild(stl);
            return head;
        }

        static void Quad(float xa, float xb, float h, Color ca, Color cb)
        {
            quad[0] = new Vector2(xa, 0f);
            quad[1] = new Vector2(xb, 0f);
            quad[2] = new Vector2(xb, h);
            quad[3] = new Vector2(xa, h);
            quadColors[0] = ca;
            quadColors[1] = cb;
            quadColors[2] = cb;
            quadColors[3] = ca;
        }

        /// <summary>The status dot: a circle of radius 6 round (7, 7), closed (draw_circle's 64 points are more than a
        /// 14 px dot shows: 32).</summary>
        static Vector2[] Dot()
        {
            const int n = 32;
            var pts = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.PI * 2f * i / n;
                pts[i] = new Vector2(7f + Mathf.Cos(a) * 6f, 7f + Mathf.Sin(a) * 6f);
            }
            return pts;
        }

        /// <summary>_draw_avatar_tile: a profile picture on its tile with an accent frame; this player's own one (a button)
        /// says CHANGE along its foot (its label).</summary>
        void AvatarTile(Vector2 sz, Sprite pic, bool button, bool hot, long level)
        {
            if (LevelFrame.Has(level))
            {
                // (the frame reaches 9 px out of the tile, into the card's own margin: the picture keeps most of its size)
                var room = new Rect(-9f, -9f, sz.x + 18f, sz.y + 18f);
                Rect open = LevelFrame.Opening(room);
                canvas.DrawRect(open, UiColor.WithAlpha(UiKit.GLASS, 0.88f));
                SocialKit.DrawAvatar(canvas, pic, open);
                if (button)
                    canvas.DrawRect(new Rect(open.x, open.yMax - 22f, open.width, 22f), UiColor.WithAlpha(UiKit.GLASS, hot ? 0.84f : 0.66f));
                LevelFrame.Draw(canvas, level, room);
                return;
            }
            canvas.DrawRect(new Rect(Vector2.zero, sz), UiColor.WithAlpha(UiKit.GLASS, 0.88f));
            SocialKit.DrawAvatar(canvas, pic, new Rect(new Vector2(3f, 3f), sz - new Vector2(6f, 6f)));
            if (button)
                canvas.DrawRect(new Rect(3f, sz.y - 23f, sz.x - 6f, 20f), UiColor.WithAlpha(UiKit.GLASS, 0.76f));
            canvas.DrawRect(new Rect(Vector2.one, sz - new Vector2(2f, 2f)), hot ? Color.white : UiKit.ACCENT, false, 2f);
        }

        /// <summary>edit_signature: the signature line's editor (the name card's EDIT): up to SIGNATURE_MAX of the name
        /// characters (Game.clean_text); empty removes it.</summary>
        public void EditSignature()
        {
            UiBox v = Dialogs.OpenModal("SIGNATURE", 680f, true);
            v.AddChild(SocialKit.Wrapped(GStr.Format("A line under your name on your name card, for every player to see: up to %d letters, digits, spaces and _ - .",
                GameState.SIGNATURE_MAX), 17, UiKit.TEXT_DIM, "semi", 620f));
            var le = new UiLineEdit
            {
                name = "SignatureEdit",
                Text = GV.Str(Game.Profile.Get("signature", "")),
                PlaceholderText = "E.G. ONE MORE ROUND",
                MaxLength = GameState.SIGNATURE_MAX,
            };
            UiLayout.SetCustomMinimumSize(le, new Vector2(0f, 56f));
            le.AddThemeFontOverride("bold");
            le.AddThemeFontSizeOverride(24);
            le.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 14f, BR));
            le.AddThemeStyleboxOverride("focus", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 2, UiKit.TEXT, 14f, BR));
            le.AddThemeColorOverride("font_color", UiKit.TEXT);
            le.AddThemeColorOverride("font_placeholder_color", UiKit.TEXT_DIM);
            le.AddThemeColorOverride("caret_color", UiKit.TEXT);
            v.AddChild(le);
            var row = SocialKit.HBox(12);
            row.Alignment = UiBox.AlignmentMode.End;
            var cancel = UiKit.Button("CANCEL", 20, "light", new Vector2(170f, 56f));
            cancel.Pressed += Dialogs.CloseModal;
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(170f, 56f));
            ok.name = "SignatureOk";
            Action apply = () =>
            {
                Game.Profile["signature"] = Game.CleanText(le.Text, GameState.SIGNATURE_MAX);
                Game.SaveProfile();
                Dialogs.CloseModal();
                BuildCard();
            };
            ok.Pressed += apply;
            le.TextSubmitted += _ => apply();
            row.AddChild(cancel);
            row.AddChild(ok);
            v.AddChild(row);
            // Focus once the popup is up (the keyboard opens under it), if the field is still there by then.
            le.schedule.Execute(() =>
            {
                if (le.panel != null)
                {
                    le.Focus();
                    le.CaretColumn = le.Text.Length;
                }
            }).StartingIn((long)(FOCUS_S * 1000f));
        }

        // ---------------------------------------------------------------- another player's card

        /// <summary>open_player: another player's card in a popup. backTo: the FRIENDS window's tab it was opened from
        /// ("online", "friends"), opened again when it closes; "" just closes it (PROFILE stays below). [sp-zones]
        /// matchT: the match's time (unix s) when it is opened from a HISTORY row (its REPORT then names that match), else
        /// -1.</summary>
        public void OpenPlayer(string id, string backTo = "", long matchT = -1)
        {
            if (!Game.IsPlayerId(id))
                return;
            playerId = id;
            playerBack = backTo ?? "";
            playerMatchT = matchT;
            playerNote = "";
            UiBox v = Dialogs.OpenModal("PLAYER CARD", SocialTexts.POPUP_W);
            Dialogs.OnBack = BackOnCard;
            playerBox = SocialKit.VBox(12);
            playerBox.name = "PlayerCardPopup";
            v.AddChild(playerBox);
            FillPlayer();
        }

        /// <summary>
        /// The chat's way back to a player card (lobby_net.gd back_to): "card:&lt;tab&gt;", the tab the card goes back to
        /// (OpenPlayer's backTo; lobby_net.gd go_back). [sp-zones] A card opened from a HISTORY row also carries that match's
        /// time (unix s) after one more ":" ("card:friends:1765432100", "card::1765432100"), so the card the chat goes back to
        /// still REPORTs that match (no tab holds a ":").
        /// </summary>
        public static string CardBack(string tab, long matchT) =>
            "card:" + (tab ?? "") + (matchT >= 0 ? ":" + matchT.ToString(CultureInfo.InvariantCulture) : "");

        /// <summary>[sp-zones] CardBack read back: the card's tab and match time (-1: none); false for a way back that is no
        /// card's ("friends", "").</summary>
        public static bool ReadCardBack(string back, out string tab, out long matchT)
        {
            tab = "";
            matchT = -1;
            if (back == null || !back.StartsWith("card:", StringComparison.Ordinal))
                return false;
            tab = back.Substring(5);
            int at = tab.IndexOf(':');
            if (at >= 0)
            {
                if (long.TryParse(tab.Substring(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out long t))
                    matchT = t;
                tab = tab.Substring(0, at);
            }
            return true;
        }

        /// <summary>[sp-zones] Android back over the card: an open REPORT sheet closes first (ReportHooks.Back), else the
        /// card (ClosePlayer).</summary>
        void BackOnCard()
        {
            if (!ReportHooks.Back())
                ClosePlayer();
        }

        /// <summary>_close_player: the player card's X and back: to the list it came from.</summary>
        void ClosePlayer()
        {
            playerBox = null;
            if (playerBack != "")
            {
                s.Friends.Open(playerBack, true);          // where the list was scrolled to
                return;
            }
            Dialogs.CloseModal();
            if (Layer != null && Tab == "blocked")
                ShowTab("blocked", true);
        }

        /// <summary>_player_state: what the player card shows that can change while it is open.</summary>
        string PlayerState()
        {
            GDict card = Link.Directory.Get(playerId) as GDict ?? new GDict();
            GDict peer = Link.Peers.Get(playerId) as GDict ?? new GDict();
            return GV.Str(peer.Get("name", "-")) + "|" + GV.Str(peer.Get("bundle", "-")) + "|" + GV.Str(SocialTexts.Num(card.Get("ts", 0L), 0))
                + "|" + Game.IsFriend(playerId) + "|" + Link.FriendAsked(playerId) + "|" + Game.IsBlocked(playerId) + "|" + Link.WaitingFor()
                + "|" + playerNote;
        }

        void FillPlayer()
        {
            if (!Alive(playerBox))
                return;
            playerBox.Clear();
            playerShown = PlayerState();
            playerT = 0.5;
            string id = playerId;
            GDict peer = Link.Peers.Get(id) as GDict ?? new GDict();
            GDict card = Link.Directory.Get(id) as GDict ?? new GDict();
            bool online = !peer.IsEmpty();
            bool blocked = Game.IsBlocked(id);
            bool friend = Game.IsFriend(id);
            string who = GV.Str(peer.Get("name", card.Get("name", "")));
            if (who == "")
                who = SocialTexts.KnownName(id, Game, Link);
            string named = who;                                 // [sp-zones] REPORT's name ("": A PLAYER)
            if (who == "")
                who = "PLAYER";
            string status = "ONLINE NOW";
            if (!online)
                status = card.Has("ts") ? SocialTexts.Ago(SocialTexts.Num(card.Get("ts"), 0), s.Env.Now()) : "OFFLINE";
            float w = SocialTexts.POPUP_W - 52f;
            playerBox.AddChild(BannerHead(who, GV.Str(card.Get("avatar", GameState.DEFAULT_PROFILE["avatar"])),
                GV.Str(card.Get("banner", GameState.DEFAULT_PROFILE["banner"])), SocialTexts.Num(card.Get("level", 0L), 0), w, 168f, false,
                status, online, friend, blocked));
            var row = SocialKit.HBox(14);
            playerBox.AddChild(row);
            var idf = Field("PLAYER ID", "#" + SocialTexts.FriendCode(id), 26, "heavy", UiKit.TEXT, "PlayerId");
            UiLayout.SetCustomMinimumSize(idf, new Vector2(190f, 0f));
            row.AddChild(idf);
            var copy = UiKit.Button("COPY", 18, "light", new Vector2(124f, 56f));
            copy.name = "PlayerCopy";
            copy.Pressed += () =>
            {
                s.Env.ClipboardSet?.Invoke(id);
                Copied(copy);
            };
            row.AddChild(copy);
            if (friend && !blocked)
                row.AddChild(SocialKit.ChatButton(Link, s.Env, id, who, CardBack(playerBack, playerMatchT), 124f));   // [sp-zones] (the match time too)
            if (ReportHooks.CanReport(id))                      // [sp-zones] REPORT, blocked or not
            {
                var report = UiKit.Button(ReportRules.REPORT, 18, "dark", new Vector2(124f, 56f));
                report.name = "PlayerReport";
                report.Pressed += () => Report(id, named);
                row.AddChild(report);
            }
            row.AddChild(SocialKit.Gap());
            if (!(peer.IsEmpty() && card.IsEmpty()))           // the outfit only when this phone has seen it
                row.AddChild(OutfitThumb(GV.Str(peer.Get("bundle", card.Get("bundle", "default")))));
            string sig = GV.Str(card.Get("signature", ""));
            string sigText = "“" + sig + "”";
            if (sig == "")
                sigText = !card.IsEmpty() ? "NO SIGNATURE YET" : "NO NAME CARD SEEN YET";
            playerBox.AddChild(Field("SIGNATURE", sigText, 21, "semi", sig != "" ? UiKit.TEXT : UiKit.TEXT_DIM, "PlayerSignature"));
            UiBox career = SocialKit.CareerBlock(card, w);     // card v3: their CAREER, or that they hide it
            if (career != null)
                playerBox.AddChild(career);
            string note = playerNote;
            if (note == "" && blocked)
                note = BLOCKED_LINE;
            if (note != "")
            {
                var nl = SocialKit.Wrapped(note, 17, UiKit.TEXT, "bold", w);
                nl.name = "PlayerNote";
                playerBox.AddChild(nl);
            }
            if (friend && !blocked && Services.TryGet(out ServerApi api) && api.GiftShown())
            {
                var give = SocialKit.HBox(12);                  // SEND COINS (not in Godot): only while the server has gifts on
                give.Alignment = UiBox.AlignmentMode.End;
                playerBox.AddChild(give);
                var send = UiKit.Button(CoinsTexts.GIFT_TITLE, 19, "light", new Vector2(220f, 56f));
                send.name = "PlayerGift";
                send.Pressed += () => AskGift(api, id, who);
                give.AddChild(send);
            }
            var acts = SocialKit.HBox(12);
            acts.Alignment = UiBox.AlignmentMode.End;
            playerBox.AddChild(acts);
            var blockB = UiKit.Button(blocked ? "UNBLOCK" : "BLOCK", 19, blocked ? "light" : "dark", new Vector2(170f, 56f));
            blockB.name = "PlayerBlock";
            blockB.Pressed += () => AskBlock(id, who, blocked);
            acts.AddChild(blockB);
            if (blocked)
                return;
            UiButton fb;
            if (friend)
            {
                fb = UiKit.Button("REMOVE FRIEND", 19, "dark", new Vector2(220f, 56f));
                fb.Pressed += () => AskRemove(id, who);
            }
            else if (Link.FriendAsked(id))
            {
                fb = UiKit.Button("REQUEST SENT", 19, "dark", new Vector2(220f, 56f));
                fb.Disabled = true;
            }
            else
            {
                fb = UiKit.Button("ADD FRIEND", 19, "light", new Vector2(220f, 56f));
                fb.Pressed += () => AddFriend(id);
            }
            fb.name = "PlayerFriend";
            acts.AddChild(fb);
            if (online)
            {
                bool waiting = Link.WaitingFor() != "";
                var duel = UiKit.Button(waiting ? "CANCEL CHALLENGE" : "DUEL 1 VS 1", 21, waiting ? "light" : "primary", new Vector2(236f, 56f));
                duel.name = "PlayerDuel";
                duel.Pressed += () => Duel(id);
                acts.AddChild(duel);
            }
        }

        /// <summary>
        /// [sp-zones] REPORT on a player card (new in Unity, OWNER CHANGE 15 Dec): the REPORT sheet over the card
        /// (ReportHooks.Open, its own words and rules: Server/ReportRules.cs), "card"; from a HISTORY row "history" with
        /// that match's time (ReportRules keeps a time of its window, else the server takes the day).
        /// </summary>
        void Report(string id, string who)
        {
            UiKit.Play("ui_click", -4.0);
            var t = new ReportTarget { Id = id, Name = who ?? "", Ctx = ReportRules.CTX_CARD };
            if (playerMatchT >= 0)
            {
                t.Ctx = ReportRules.CTX_HISTORY;
                t.CtxT = playerMatchT * 1000;
            }
            ReportHooks.Open(t, Dialogs.Modal);
        }

        /// <summary>_duel: DUEL 1 VS 1 on a player card: back to the FRIENDS window, which then shows the challenge waiting
        /// for an answer (a second tap there or here cancels it).</summary>
        void Duel(string id)
        {
            s.Friends.Open(playerBack != "" ? playerBack : "online", playerBack != "");
            s.Friends.Challenge(id);
        }

        void AddFriend(string id)
        {
            string back = playerBack;
            long matchT = playerMatchT;
            if (!s.Friends.AddFriend(id, () => OpenPlayer(id, back, matchT)))
                return;                  // (a player found by the start of an ID only: asked first, then this card again)
            playerNote = Link.FriendAsked(id) ? "" : ADD_FAILED;
            FillPlayer();
        }

        void AskRemove(string id, string who)
        {
            string back = playerBack;
            long matchT = playerMatchT;
            Action reopen = () => OpenPlayer(id, back, matchT);
            Dialogs.Confirm("REMOVE FRIEND", SocialTexts.RemoveQuestion(who), "REMOVE", () =>
            {
                Game.RemoveFriend(id);
                reopen();
            }, reopen, true);
        }

        const float GIFT_W = 640f, GIFT_TEXT_W = 588f;

        /// <summary>SEND COINS on a friend's card (not in Godot): how many coins can go now (GET /v1/gift/limits), the server's amounts, and
        /// the tapped one asked once more (SendGift). X, back and CANCEL go back to the card.</summary>
        void AskGift(ServerApi api, string id, string who)
        {
            string back = playerBack;
            long matchT = playerMatchT;
            Action card = () => OpenPlayer(id, back, matchT);
            UiBox v = GiftPopup(card, out VisualElement modal);
            var to = SocialKit.Wrapped("TO " + who, 22, UiKit.TEXT, "heavy", GIFT_TEXT_W);
            to.name = "GiftTo";
            v.AddChild(to);
            var note = SocialKit.Wrapped(CoinsTexts.TxEmptyText(-1), 18, UiKit.TEXT_DIM, "semi", GIFT_TEXT_W);
            note.name = "GiftNote";
            v.AddChild(note);
            api.GiftLimits(r =>
            {
                if (Dialogs.Modal != modal)
                    return;
                note.text = r.Ok ? CoinsTexts.GiftNote(r.Data) : ServerApi.ErrText(r.Err, r.Data);
                if (!r.Ok)
                    return;
                long can = CoinsTexts.GiftCan(r.Data);
                UiBox row = null;
                foreach (long n in api.GiftAmounts())
                {
                    if (row == null || row.childCount == 3)
                    {
                        row = SocialKit.HBox(12);
                        row.Alignment = UiBox.AlignmentMode.Center;
                        v.AddChild(row);
                    }
                    long amount = n;
                    var b = UiKit.Button(CoinsTexts.Coins(n), 22, "primary", new Vector2(188f, UiKit.TOUCH_MIN));
                    b.name = "Gift_" + n.ToString(CultureInfo.InvariantCulture);
                    b.Disabled = n > can;
                    b.Pressed += () => Dialogs.Confirm(CoinsTexts.GIFT_TITLE, CoinsTexts.GiftQuestion(amount, who), "SEND",
                        () => SendGift(api, id, who, amount, card), card);
                    row.AddChild(b);
                }
            });
        }

        /// <summary>The gift he confirmed (ServerApi.Gift: confirmed again after no answer it is still the one gift), and what became of
        /// it; OK, X and back go back to the card.</summary>
        void SendGift(ServerApi api, string id, string who, long amount, Action card)
        {
            UiBox v = GiftPopup(card, out VisualElement modal);
            var note = SocialKit.Wrapped(CoinsTexts.SENDING, 21, UiKit.TEXT, "semi", GIFT_TEXT_W);
            note.name = "GiftNote";
            v.AddChild(note);
            api.Gift(id, amount, r =>
            {
                if (Dialogs.Modal != modal)
                    return;
                note.text = r.Ok ? CoinsTexts.GiftSent(amount, who) : CoinsTexts.GiftErrText(r.Err, r.Data);
                var row = SocialKit.HBox(12);
                row.Alignment = UiBox.AlignmentMode.End;
                v.AddChild(row);
                var ok = UiKit.Button("OK", 22, "primary", new Vector2(190f, 56f));
                ok.name = "GiftOk";
                ok.Pressed += Dialogs.Back;
                row.AddChild(ok);
            });
        }

        UiBox GiftPopup(Action back, out VisualElement modal)
        {
            UiBox v = Dialogs.OpenModal(CoinsTexts.GIFT_TITLE, GIFT_W);
            Dialogs.OnBack = back;
            modal = Dialogs.Modal;
            return v;
        }

        /// <summary>_ask_block: BLOCK / UNBLOCK on a player card, asked again. A block hides the player: from a list, back
        /// to it (they are gone from it); else the card shows UNBLOCK.</summary>
        void AskBlock(string id, string who, bool unblock)
        {
            string backTo = playerBack;
            long matchT = playerMatchT;
            Action reopen = () => OpenPlayer(id, backTo, matchT);
            if (unblock)
            {
                Dialogs.Confirm("UNBLOCK PLAYER", SocialTexts.UnblockQuestion(who), "UNBLOCK", () =>
                {
                    Game.Unblock(id);
                    reopen();
                }, reopen);
                return;
            }
            Dialogs.Confirm("BLOCK PLAYER", SocialTexts.BlockQuestion(who, Game, Link), "BLOCK", () =>
            {
                Block(id);
                if (backTo != "")
                {
                    s.Friends.Open(backTo, true);
                    s.Friends.Note(GStr.Format("%s BLOCKED", who));        // they are gone from the list: say why
                }
                else
                    reopen();
            }, reopen, true);
        }

        /// <summary>_block: the online part first (Cloud.drop_player: a challenge either way, their room seat and the
        /// friend request sent to them end), then the profile (Game.block, with the name this phone knows them by).</summary>
        void Block(string id)
        {
            string who = SocialTexts.KnownName(id, Game, Link);
            Link.DropPlayer(id);
            Game.Block(id, who);
        }
    }
}
