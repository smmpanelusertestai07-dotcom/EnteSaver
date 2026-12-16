using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/lobby_dialogs.gd (main), class LobbyDialogs: the lobby's popups and pages. The popup frame (open_modal:
    /// the light header with its X over the dark body, the lobby blurred behind), the full page (open_page: the page's
    /// dark ramp, the X box in the corner, side tabs, foot and body), close_modal and back (a popup's own way back:
    /// OnBack), confirm and notice; SELECT MODE (select_mode: the MODES tab, the mode cards with their art, the "?"
    /// help and LONE WOLF's DUEL tick, the row CUSTOM ROOM | PLAY WITHOUT INTERNET | TRAINING | HOW TO PLAY, which is
    /// CUSTOM ROOM | TRAINING | HOW TO PLAY while LobbyRules.LAN_SHOWN is off: OWNER CHANGE 15 Dec), the
    /// mode card's TEAM box (open_size_box: the group's rows, the type tiles, TRAINING GROUND's bot levels), the name
    /// editor (edit_name) and the quit question (confirm_quit, quit_popup, which the guest login asks too). The
    /// group's code row and the help's content come from other lanes (LobbyHooks). It is the coins lane's IPopupFrame
    /// too (the integration's CoinsFrame.LobbyFrame): one popup stack for the lobby and the coins pages, as Godot's one
    /// lobby.dialogs.
    /// </summary>
    public sealed class LobbyDialogs : IPopupFrame
    {
        /// <summary>quit_popup's fade in: modulate:a from 0 to 1 over 0.12 s.</summary>
        public const float QUIT_FADE_S = 0.12f;

        /// <summary>quit_popup's frame: 680 px wide in the middle of the screen (offsets -340 / 340).</summary>
        public const float QUIT_W = 680f;

        /// <summary>open_modal's fade in (0.15 s); open_page's and the TEAM box's (0.12 s).</summary>
        public const float MODAL_FADE_S = 0.15f;
        public const float PAGE_FADE_S = 0.12f;
        public const float BOX_FADE_S = 0.12f;

        /// <summary>PAGE_TAB_W: a page's side tabs' share of the width.</summary>
        public const float PAGE_TAB_W = 0.16f;

        /// <summary>WAY_SIZE: "The mode page's bottom row: each button at least this big (the reference's ~170 x 44, as
        /// tall as our smallest touch target, UI.TOUCH_MIN)."</summary>
        public static readonly Vector2 WAY_SIZE = new Vector2(170f, UiKit.TOUCH_MIN);

        /// <summary>edit_name's hint and its preview when nothing typed can be shown.</summary>
        public const string NAME_HINT = "Type a name or tap RANDOM. Up to 14 letters or digits; shown in matches.";
        public const string NAME_NOTHING = "USE LETTERS A-Z OR DIGITS: NOTHING HERE CAN BE SHOWN";

        readonly Lobby lobby;

        /// <summary>The open popup or page (node "Modal", or "QuitDialog"); null when none is open.</summary>
        public VisualElement Modal { get; private set; }

        /// <summary>The open popup's own way back (Godot's meta "on_back"): its X and Android back call it instead of
        /// closing (null: close). Cleared with the popup.</summary>
        public Action OnBack { get; set; }

        /// <summary>The TEAM box (node SizeBox, open while not null).</summary>
        public VisualElement SizeBox { get; private set; }

        /// <summary>modal_closed: "A popup closed (also when another one replaces it)".</summary>
        public event Action ModalClosed;

        public LobbyDialogs(Lobby owner)
        {
            lobby = owner;
        }

        static GameState Game => Services.TryGet<GameState>(out var g) ? g : null;

        static bool IsMember() => LobbyHooks.Online != null && LobbyHooks.Online.IsMember();

        /// <summary>LobbyTeam.in_group(): Cloud.in_group, a group of 2 or more.</summary>
        static bool InGroup() => LobbyHooks.Online != null && LobbyHooks.Online.GroupPlayers() > 1;

        // ---------------------------------------------------------------- the popup frame

        /// <summary>
        /// open_modal: "A popup in the reference look: the light header strip (dark caps title, hazard line, X on a
        /// dark tile), then the near-black body with a yellow corner mark. Returns the body column. top: the frame sits
        /// at the top of the screen, clear of the on-screen keyboard (text entry)."
        /// </summary>
        public UiBox OpenModal(string title, float width = 980f, bool top = false)
        {
            CloseModal();
            var m = new VisualElement { name = "Modal" };
            UiKit.FullRect(m);
            UiLayout.SetMouseFilter(m, UiLayout.MOUSE_FILTER_STOP);
            lobby.Add(m);
            Modal = m;
            m.Add(UiKit.FullRect(UiKit.BlurShade(0.72f)));       // the lobby blurred and darkened behind
            var frame = new UiBox(true) { name = "Frame" };
            frame.Separation = 0;
            float y = top ? 18f : 0f;
            float a = top ? 0f : 0.5f;
            UiKit.Anchor(frame, 0.5f, a, 0.5f, a, -width * 0.5f, y, width * 0.5f, y);
            frame.style.bottom = StyleKeyword.Auto;
            frame.style.marginBottom = StyleKeyword.Null;
            if (!top)
                frame.style.translate = new Translate(0f, Length.Percent(-50f));    // grow_vertical BOTH
            m.Add(frame);
            var head = UiKit.PopupHeader(title, 26, 56f);
            ((UiButton)UiKit.Child(head, "Close")).Pressed += Back;
            frame.AddChild(head);
            var panel = UiKit.PopupBody();
            frame.AddChild(panel);
            var v = new UiBox(true) { name = "Body" };
            v.Separation = 12;
            panel.AddChild(v);
            UiKit.FadeIn(m, MODAL_FADE_S);
            return v;
        }

        /// <summary>open_page's parts: the side tabs, the foot strip under them, the content column and the title.</summary>
        public sealed class Page
        {
            public UiBox tabs, foot, body;
            public Label title;
        }

        static readonly PolyCanvas pageCanvas = new PolyCanvas();

        /// <summary>
        /// A page another lane builds whole (its own background, title and X: the rooms screens), shown as the lobby's
        /// page: full screen over the lobby in `modal` (one page or popup at a time, touches stop there); Android back
        /// runs `back` (the page's own way back; null: it closes). Returns the modal.
        /// </summary>
        public VisualElement Host(VisualElement page, Action back = null)
        {
            CloseModal();
            var m = new VisualElement { name = "Modal" };
            UiLayout.SetMeta(m, "page", true);
            UiKit.FullRect(m);
            UiLayout.SetMouseFilter(m, UiLayout.MOUSE_FILTER_STOP);
            lobby.Add(m);
            Modal = m;
            m.Add(page);
            OnBack = back;
            return m;
        }

        /// <summary>
        /// open_page: "A full page in the reference look (FRIENDS): the lobby hidden under the page's dark ramp, the
        /// title in caps at the top right beside the X box in the corner ("Close": back()), a column of boxed side tabs
        /// on the left (the returned "tabs" VBox, PAGE_TAB_W wide), a foot strip under it ("foot": light buttons such
        /// as BLOCKED) and the content column on the right ("body", node "PageBody"). One page or popup at a time, in
        /// `modal` like a popup. side_tabs false (SELECT MODE, HOW TO PLAY): no side tabs or foot strip, the body spans
        /// the page; with no title the body starts at the top (the page puts its own tab bar there)."
        /// </summary>
        public Page OpenPage(string title, bool sideTabs = true)
        {
            CloseModal();
            var m = new VisualElement { name = "Modal" };
            UiLayout.SetMeta(m, "page", true);
            UiKit.FullRect(m);
            UiLayout.SetMouseFilter(m, UiLayout.MOUSE_FILTER_STOP);
            lobby.Add(m);
            Modal = m;
            var bg = new VisualElement { name = "PageBg", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(bg);
            bg.generateVisualContent += mgc =>
            {
                pageCanvas.Clear();
                UiKit.DrawPageBg(pageCanvas, bg.layout.size);
                pageCanvas.Paint(mgc);
            };
            m.Add(bg);
            var inner = new VisualElement { name = "PageInner", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(inner);
            m.Add(inner);
            UiKit.KeepClearOfCutout(inner);
            var (close, t) = PageCorner(inner, title, Back);   // the X box and the title beside it
            var tabs = new UiBox(true) { name = "PageTabs" };
            tabs.Separation = 6;
            UiKit.Anchor(tabs, 0f, 0f, PAGE_TAB_W, 0f, 8f, 92f, -6f, 92f);
            tabs.style.bottom = StyleKeyword.Auto;               // (as tall as its tabs, down from 92 px)
            tabs.style.marginBottom = StyleKeyword.Null;
            inner.Add(tabs);
            var foot = new UiBox(true) { name = "PageFoot" };
            foot.Separation = 8;
            UiKit.Anchor(foot, 0f, 1f, PAGE_TAB_W, 1f, 8f, -14f, -6f, -14f);
            foot.style.top = StyleKeyword.Auto;                  // grow_vertical BEGIN: up from 14 px over the bottom
            foot.style.marginTop = StyleKeyword.Null;
            foot.style.bottom = 14f;
            foot.style.marginBottom = StyleKeyword.Null;
            inner.Add(foot);
            var body = new UiBox(true) { name = "PageBody" };
            body.Separation = 10;
            UiKit.Anchor(body, PAGE_TAB_W, 0f, 1f, 1f, 18f, 76f, -22f, -14f);
            inner.Add(body);
            if (!sideTabs)
            {
                UiLayout.SetVisible(tabs, false);
                UiLayout.SetVisible(foot, false);
                UiKit.Anchor(body, 0f, 0f, 1f, 1f, 22f, string.IsNullOrEmpty(title) ? 4f : 76f, -22f, -14f);
            }
            close.BringToFront();       // the X last, so it is hit-tested before a body that reaches up beside it (no title)
            UiKit.FadeIn(m, PAGE_FADE_S);
            return new Page { tabs = tabs, foot = foot, body = body, title = t };
        }

        /// <summary>ui.gd page_corner: the page's X box in the top right corner ("Close", 60 px) and its title in caps
        /// beside it ("PageTitle", 30 px, right-aligned).</summary>
        public static (UiButton close, Label title) PageCorner(VisualElement parent, string title, Action onClose)
        {
            var close = UiKit.CloseButton(60f);
            close.name = "Close";
            UiKit.Anchor(close, 1f, 0f, 1f, 0f, -64f, 4f, -4f, 64f);
            if (onClose != null)
                close.Pressed += onClose;
            parent.Add(close);
            var t = UiKit.Label(GStr.ToUpper(title ?? ""), 30, UiKit.TEXT, "heavy");
            t.name = "PageTitle";
            t.style.unityTextAlign = TextAnchor.MiddleRight;
            UiKit.Anchor(t, 1f, 0f, 1f, 0f, -420f, 4f, -84f, 64f);
            t.pickingMode = PickingMode.Ignore;
            parent.Add(t);
            return (close, t);
        }

        /// <summary>IPopupFrame's open_page: the page's "body", the content column (the coins pages have no side
        /// tabs).</summary>
        UiBox IPopupFrame.OpenPage(string title, bool sideTabs) => OpenPage(title, sideTabs).body;

        /// <summary>close_modal: the popup or page goes (its drawn buttons with it), modal_closed.</summary>
        public void CloseModal()
        {
            if (Modal == null)
                return;
            var m = Modal;
            Modal = null;
            OnBack = null;
            lobby.ForgetDrawn(m);
            m.RemoveFromHierarchy();
            ModalClosed?.Invoke();
        }

        /// <summary>back: "The popup's X and Android back: its own way back when it set one (meta "on_back", a
        /// Callable: a player card goes back to the list it came from, a confirmation to what asked), else close."</summary>
        public void Back()
        {
            if (Modal == null)
                return;
            var to = OnBack;
            if (to != null)
                to();
            else
                CloseModal();
        }

        /// <summary>confirm: "A yes / no question in a popup: CANCEL (and X, back) calls on_cancel, else just closes;
        /// the OK button (yellow, or red when `danger`) calls on_ok after closing."</summary>
        public void Confirm(string title, string text, string okText, Action onOk, Action onCancel = null, bool danger = false)
        {
            var v = OpenModal(title, 680f);
            var t = UiKit.Label(text, 20, UiKit.TEXT, "semi");
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(600f, 0f));
            v.AddChild(t);
            v.AddChild(UiKit.Spacer(4f));
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            v.AddChild(row);
            var cancel = UiKit.Button("CANCEL", 20, "light", new Vector2(190f, 56f));
            cancel.name = "ConfirmCancel";
            row.AddChild(cancel);
            var ok = UiKit.Button(okText, 22, danger ? "danger" : "primary", new Vector2(210f, 56f));
            ok.name = "ConfirmOk";
            row.AddChild(ok);
            if (onCancel != null)
                OnBack = onCancel;
            cancel.Pressed += Back;
            ok.Pressed += () =>
            {
                CloseModal();
                onOk?.Invoke();
            };
        }

        /// <summary>notice: "A message with one OK (X and back close it too): an online match that was called off, a
        /// challenge that never got going." (NoticeText, NoticeOk)</summary>
        public void Notice(string title, string text)
        {
            var v = OpenModal(title, 680f);
            var t = UiKit.Label(text, 21, UiKit.TEXT, "semi");
            t.name = "NoticeText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(600f, 0f));
            v.AddChild(t);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            v.AddChild(row);
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(190f, 56f));
            ok.name = "NoticeOk";
            ok.Pressed += CloseModal;
            row.AddChild(ok);
        }

        // ---------------------------------------------------------------- select mode (the mode page)

        /// <summary>
        /// select_mode: SELECT MODE, "laid out like the reference's mode page: a full page (open_page without side tabs:
        /// the X box top right, Android back closes it), one tab MODES at the top centre (ModeTabs / ModeTab [...]), the
        /// modes as big picture cards (ModeCards: Mode_&lt;m&gt; in MODE_ORDER, LONE WOLF first) and a bottom right row of
        /// four dark buttons with an icon and a caps label (ModeWays [...])." "A tap on a card picks that mode (kept as
        /// the setting "mode") and goes back to the lobby, whose mode card shows it. A group member gets a notice
        /// instead (the leader picks)." CUSTOM ROOM's count of open rooms is the online lane's (SetRoomsCount): 0 here.
        /// </summary>
        public void SelectMode()
        {
            var game = Game;
            if (IsMember())
            {
                // In a group the leader picks (Cloud.group's mode / size, shown on the mode card).
                Notice("SELECT MODE", LobbyRules.MemberModeText(LobbyHooks.Online.LeaderName(),
                    game != null ? game.ModeName() : "", game != null ? game.TeamType() : "solo"));
                return;
            }
            var page = OpenPage("", false);
            UiLayout.SetMeta(Modal, "mode_page", true);
            var v = page.body;
            v.AddChild(ModeTabs());
            var row = new UiBox(false) { name = "ModeCards" };
            UiLayout.SetSizeFlagsVertical(row, UiLayout.SIZE_EXPAND_FILL);
            row.Separation = 14;
            v.AddChild(row);
            foreach (string m in LobbyRules.MODE_ORDER)
                row.AddChild(ModeChoice(m));
            v.AddChild(UiKit.Spacer(6f));
            var ways = new UiBox(false) { name = "ModeWays", Alignment = UiBox.AlignmentMode.End };
            ways.Separation = 8;
            v.AddChild(ways);
            foreach (var w in LobbyRules.MODE_WAYS)
                ways.AddChild(ModeWay(w.kind, w.text, w.icon));
            v.AddChild(UiKit.Spacer(4f));
            SetRoomsCount(Modal, 0);
        }

        /// <summary>_mode_tabs: "The mode page's tab bar (ModeTabs): one tab, MODES (ModeTab), yellow caps over a 3 px
        /// yellow underline, on a thin line across the top centre (the reference's tab bar, our one tab)."</summary>
        static VisualElement ModeTabs()
        {
            var bar = new VisualElement { name = "ModeTabs", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(bar, new Vector2(0f, 60f));
            var line = new Canvas2D { name = "ModeTabsLine" };
            line.Draw += ci =>
            {
                var s = ci.Size;
                float y = s.y - 1f;
                ci.DrawLine(new Vector2(s.x * 0.28f, y), new Vector2(s.x * 0.72f, y), new Color(1f, 1f, 1f, 0.16f), 1f);
                // the tab's underline: under its label (whose bottom is 4 px over the bar's), its words' width + 48
                float w = ci.StringWidth("heavy", "MODES", 28) + 48f;
                ci.DrawRect(new Rect((s.x - w) * 0.5f, s.y - 4f, w, 3f), UiKit.ACCENT);
            };
            bar.Add(line);
            var tab = UiKit.Label("MODES", 28, UiKit.ACCENT, "heavy");
            tab.name = "ModeTab";
            tab.style.unityTextAlign = TextAnchor.MiddleCenter;
            UiKit.Anchor(tab, 0.5f, 0f, 0.5f, 1f, -130f, 0f, 130f, -4f);
            bar.Add(tab);
            return bar;
        }

        /// <summary>_mode_way: "A button of the mode page's bottom row (ModeWay_&lt;kind&gt;): dark, an icon and a caps
        /// label, at least WAY_SIZE (wider when its words need it)."</summary>
        UiButton ModeWay(string kind, string text, string iconName)
        {
            var b = UiKit.Button(text, 17, "dark", WAY_SIZE);
            b.name = "ModeWay_" + kind;
            b.Icon = UiKit.IconTexture(iconName);
            b.AddThemeConstantOverride("icon_max_width", 26);
            b.AddThemeConstantOverride("h_separation", 10);
            b.CustomMinimumSize = new Vector2(Mathf.Max(WAY_SIZE.x, UiKit.StringWidth("bold", text, 17) + 76f), WAY_SIZE.y);
            b.Pressed += () => OnWay(kind);
            return b;
        }

        void OnWay(string kind)
        {
            if (kind == "help")
                HowToPlay();
            else if (kind == "training")
                lobby.StartPractice();
            else
                lobby.OpenFriends(kind);
        }

        /// <summary>set_rooms_count: "The number of rooms with a free place on SELECT MODE's CUSTOM ROOM button
        /// (ModeWay_rooms): a yellow tag over its top right corner (RoomsOpen: "&lt;n&gt; OPEN"), none at 0." (Godot's tag
        /// is a label with its own cut box; the kit's labels draw no cut corners (UiKit.SetLabelStyle), so here the
        /// box is the tag RoomsOpen and its words the label RoomsOpenText in it.)</summary>
        public static void SetRoomsCount(VisualElement page, int n)
        {
            var b = page?.Q<UiButton>("ModeWay_rooms");
            if (b == null)
                return;
            var tag = b.Q<UiPanel>("RoomsOpen");
            Label words;
            if (tag == null)
            {
                words = UiKit.Label("", 14, UiKit.INK, "heavy");
                words.name = "RoomsOpenText";
                words.pickingMode = PickingMode.Ignore;
                words.style.unityTextAlign = TextAnchor.MiddleCenter;
                tag = new UiPanel { name = "RoomsOpen", pickingMode = PickingMode.Ignore };
                tag.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiKit.ACCENT, 6, 0, Color.clear, 8f));
                tag.style.position = Position.Absolute;     // top right, growing to the left
                tag.style.right = 6f;
                tag.style.top = -11f;
                tag.style.minHeight = 24f;
                tag.AddChild(words);
                b.Add(tag);
            }
            else
            {
                words = tag.Q<Label>("RoomsOpenText");
            }
            words.text = n > 0 ? GStr.Format("%d OPEN", (long)Math.Min(n, 99)) : "";
            UiLayout.SetVisible(tag, n > 0);
        }

        /// <summary>how_to_play: "HOW TO PLAY from the mode page: the help (HowToPlay.page()) as a full page; its X and
        /// Android back come back to SELECT MODE." (The help's content is LobbyHooks.HelpContent's.)</summary>
        public void HowToPlay()
        {
            var page = OpenPage("HOW TO PLAY", false);
            page.body.AddChild(HelpContent(""));
            OnBack = SelectMode;
        }

        /// <summary>mode_help: "A mode's picture help (ModeHelp: its pages with dots, arrows and swipe) in a popup; its X
        /// and Android back go back to the mode page (SELECT MODE)."</summary>
        public void ModeHelp(string m)
        {
            var game = Game;
            var v = OpenModal(GStr.Format("%s · HOW IT PLAYS", game != null ? game.ModeName(m) : m), 980f);
            v.AddChild(HelpContent(m));
            OnBack = SelectMode;
        }

        static VisualElement HelpContent(string m)
        {
            return LobbyHooks.HelpContent?.Invoke(m) ?? LobbyHooks.StubNote();
        }

        static readonly Vector2[] footQuad = new Vector2[4];
        static readonly Color[] footCols = new Color[4];

        /// <summary>
        /// _mode_choice: "One mode's card on the mode page (node Mode_&lt;m&gt;), in the reference's recipe: the art
        /// filling it, darkened towards its foot; the name (ModeTitle) at the lower left over a short yellow bar; the
        /// arena box (ModeArena) under them; the "?" square bottom right (Help_&lt;m&gt;); LONE WOLF's DUEL tick top
        /// left (DuelTick); a 3 px yellow frame on the current mode." A tap picks the mode.
        /// </summary>
        UiButton ModeChoice(string m)
        {
            var game = Game;
            var card = lobby.DrawnButton("Mode_" + m, (ci, c) =>
            {
                var s = ci.Size;
                Lobby.DrawModeArt(ci, m, new Rect(Vector2.zero, s));
                // the foot darkened under the words (the art stays bright above)
                float y0 = s.y * 0.45f;
                var clear = new Color(0.03f, 0.025f, 0.04f, 0f);
                var dark = new Color(0.03f, 0.025f, 0.04f, 0.82f);
                footQuad[0] = new Vector2(0f, y0);
                footQuad[1] = new Vector2(s.x, y0);
                footQuad[2] = new Vector2(s.x, s.y);
                footQuad[3] = new Vector2(0f, s.y);
                footCols[0] = clear;
                footCols[1] = clear;
                footCols[2] = dark;
                footCols[3] = dark;
                ci.DrawPolygon(footQuad, footCols);
                // the short yellow bar under the name, the dark box behind the arena's name
                ci.DrawRect(new Rect(20f, s.y - 60f, 34f, 4f), UiKit.ACCENT);
                float aw = ci.StringWidth("semi", LobbyRules.ARENA, 19);
                ci.DrawRect(new Rect(0f, s.y - 48f, 18f + aw + 22f, 36f), new Color(0.04f, 0.035f, 0.05f, 0.78f));
                if (c.IsPressed())
                    ci.DrawRect(new Rect(Vector2.zero, s), new Color(0f, 0f, 0f, 0.15f));
                var g = Game;
                if (g != null && g.Mode == m)
                    ci.DrawRect(new Rect(new Vector2(1.5f, 1.5f), s - new Vector2(3f, 3f)), UiKit.ACCENT, false, 3f);
                else if (c.IsHovered() || c.IsPressed())
                    ci.DrawRect(new Rect(new Vector2(1f, 1f), s - new Vector2(2f, 2f)), new Color(1f, 1f, 1f, 0.6f), false, 2f);
                else
                    ci.DrawRect(new Rect(new Vector2(0.5f, 0.5f), s - new Vector2(1f, 1f)), new Color(1f, 1f, 1f, 0.16f), false, 1f);
            });
            card.CustomMinimumSize = new Vector2(360f, 300f);
            UiLayout.SetSizeFlagsHorizontal(card, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(card, UiLayout.SIZE_EXPAND_FILL);
            card.style.overflow = Overflow.Hidden;      // clip_contents
            var title = UiKit.Shadowed(UiKit.Label(game != null ? game.ModeName(m) : m, 42, UiKit.TEXT, "heavy"),
                new Vector2(0f, 3f), new Color(0f, 0f, 0f, 0.7f));
            title.name = "ModeTitle";
            title.pickingMode = PickingMode.Ignore;
            title.style.position = Position.Absolute;   // bottom left: offsets top -112, bottom -62
            title.style.left = 18f;
            title.style.bottom = 62f;
            title.style.height = 50f;
            card.Add(title);
            var arena = UiKit.Label(LobbyRules.ARENA, 19, new Color(0.9f, 0.89f, 0.92f), "semi");
            arena.name = "ModeArena";
            arena.pickingMode = PickingMode.Ignore;
            arena.style.position = Position.Absolute;   // bottom left: offsets top -46, bottom -14
            arena.style.left = 18f;
            arena.style.bottom = 14f;
            arena.style.height = 32f;
            arena.style.unityTextAlign = TextAnchor.MiddleLeft;
            card.Add(arena);
            card.Add(HelpButton(m));
            if (m == "lonewolf")
                card.Add(DuelTick(card));
            card.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                Pick(m);
            };
            return card;
        }

        /// <summary>_help_button: "The "?" square in a mode card's bottom right corner (node Help_&lt;m&gt;): a dark
        /// square with a white "?" on a 56 px touch area; a tap opens the mode's picture help instead of picking it."</summary>
        UiButton HelpButton(string m)
        {
            var b = lobby.DrawnButton("Help_" + m, (ci, btn) =>
            {
                bool hot = btn.IsHovered() || btn.IsPressed();
                var sq = new Rect(ci.Size - new Vector2(44f, 44f), new Vector2(34f, 34f));
                ci.DrawRect(sq, !hot ? new Color(0.16f, 0.15f, 0.17f, 0.92f) : UiColor.WithAlpha(UiKit.ACCENT, 0.9f));
                ci.DrawRect(sq, new Color(1f, 1f, 1f, 0.3f), false, 1f);
                HudDraw.Text(ci, "?", sq.center + new Vector2(0f, 1f), 24, hot ? UiKit.INK : UiKit.TEXT, 1, 0, "heavy");
            });
            UiKit.Anchor(b, 1f, 1f, 1f, 1f, -UiKit.TOUCH_MIN - 2f, -UiKit.TOUCH_MIN - 2f, -2f, -2f);
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                ModeHelp(m);
            };
            return b;
        }

        static readonly Vector2[] tickPts = new Vector2[3];

        /// <summary>
        /// _duel_tick: "LONE WOLF's DUEL tick in its card's top left corner (DuelTick, a 56 px touch area): a tick box
        /// and the word DUEL on a dark strip; ticked = LONE WOLF's team type DUEL [...] A tap ticks or unticks it, picks
        /// LONE WOLF too (saved, the yellow frame moves to its card, the lobby's mode card and a group follow [...]) and
        /// keeps the page open; a group member's tap does what a tap on the card does (_pick: the leader's choice
        /// stands)."
        /// </summary>
        UiButton DuelTick(VisualElement card)
        {
            var b = lobby.DrawnButton("DuelTick", (ci, btn) =>
            {
                var g = Game;
                bool on = g != null && g.Duel && g.TeamSize == 1;
                ci.DrawRect(new Rect(0f, 6f, 134f, 40f), new Color(0.03f, 0.025f, 0.04f, 0.72f));
                var bx = new Rect(12f, 15f, 22f, 22f);
                if (on)
                {
                    ci.DrawRect(bx, UiKit.ACCENT);
                    tickPts[0] = bx.position + new Vector2(4f, 11f);
                    tickPts[1] = bx.position + new Vector2(9f, 17f);
                    tickPts[2] = bx.position + new Vector2(18f, 5f);
                    ci.DrawPolyline(tickPts, UiKit.INK, 3f, true);
                }
                else
                {
                    ci.DrawRect(bx, new Color(0f, 0f, 0f, 0.4f));
                    ci.DrawRect(bx, new Color(1f, 1f, 1f, btn.IsPressed() ? 0.85f : 0.65f), false, 2f);
                }
                HudDraw.Text(ci, "DUEL", new Vector2(44f, 26f), 19, UiKit.TEXT, 0, 0, "heavy");
            });
            Lobby.Place(b, 0f, 0f, 150f, UiKit.TOUCH_MIN);
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                if (IsMember())
                {
                    Pick("lonewolf");
                    return;
                }
                var game = Game;
                if (game == null)
                    return;
                bool to = !(game.Duel && game.TeamSize == 1);
                game.Mode = "lonewolf";
                game.SetTeamType(to ? "duel" : "solo");
                game.SaveSettings();
                lobby.RefreshMode();
                if (InGroup())
                    LobbyHooks.Online.SetGroupMode(game.Mode, game.TeamSize, game.Duel);
                lobby.RedrawOf(b);
                var row = card.parent;          // (the frame leaves the other card)
                if (row != null)
                    for (int i = 0; i < row.childCount; i++)
                        if (row[i] is UiButton other)
                            lobby.RedrawOf(other);
            };
            return b;
        }

        /// <summary>_pick: "A mode picked on the mode page (a card) or with the TEAM box (a tile): kept (the setting
        /// "mode", saved with the team type and the bot's level), the mode page closes and the lobby's mode card
        /// follows; in a group the members' cards follow too" (ILobbyOnline.SetGroupMode).</summary>
        public void Pick(string m)
        {
            if (IsMember())
            {
                CloseModal();                   // (the leader's choice stands: Lobby.OnGroupChanged)
                lobby.OnGroupChanged();
                return;
            }
            var game = Game;
            if (game == null)
                return;
            game.Mode = m;
            game.SaveSettings();
            CloseModal();
            lobby.RefreshMode();
            if (InGroup())
                LobbyHooks.Online.SetGroupMode(game.Mode, game.TeamSize, game.Duel);     // the members' cards follow
        }

        // ---------------------------------------------------------------- the TEAM box (the mode card's)

        /// <summary>
        /// open_size_box: the mode card's TEAM box (SizeBox, its panel SizeBoxPanel) just above the card and as wide as
        /// it. Where the group lives (LONE WOLF with online teams, not in a room: team_rows_shown) first the group's
        /// rows: the code row (the online lane's, LobbyHooks.Online.CodeRow), JOIN BY CODE (GroupCodeSwitch; greyed
        /// without the online lane) and FILL EMPTY PLACES (TeamFillTick: the setting team_fill, on by default; not a
        /// member's). Then the square type tiles (SizeTile_&lt;1|2|4|duel&gt;) and for TRAINING GROUND the bot's level
        /// (LevelTile_&lt;EASY|NORMAL|HARD&gt;), the chosen ones framed yellow with the tick corner. A tile picks at once
        /// and the box stays open on the new choice; a tap anywhere outside it, or Android back, closes it. A group
        /// member's box shows the leader's choice, greyed. Not during a search (size_box_allowed).
        /// </summary>
        public void OpenSizeBox(bool fade = true)
        {
            CloseSizeBox();
            if (!LobbyRules.SizeBoxAllowed(IsMember(), Lobby.SearchKind().Length != 0))
                return;
            var game = Game;
            if (game == null)
                return;
            bool member = IsMember();
            var online = LobbyHooks.Online;
            var box = new VisualElement { name = "SizeBox" };
            UiKit.FullRect(box);
            UiLayout.SetMouseFilter(box, UiLayout.MOUSE_FILTER_STOP);
            box.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == box)
                    CloseSizeBox();
            });
            lobby.Add(box);
            SizeBox = box;
            var holder = new VisualElement { name = "SizeBoxHolder", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(holder);
            box.Add(holder);
            UiKit.KeepClearOfCutout(holder);       // (the mode card's own place on the screen)
            var panel = new UiPanel { name = "SizeBoxPanel" };
            panel.AddThemeStyleboxOverride("panel", UiKit.Chamfer(new Color(0.045f, 0.04f, 0.05f, 0.95f), 10, 1,
                new Color(1f, 1f, 1f, 0.12f), 10f, new[] { "tl" }));
            UiLayout.SetMouseFilter(panel, UiLayout.MOUSE_FILTER_STOP);
            // just above the mode card (offsets -430 / -170 / -12 / -98 from the bottom right), 6 px over it, as wide
            panel.style.position = Position.Absolute;
            panel.style.right = 12f;
            panel.style.bottom = 170f + 6f;
            panel.style.width = 418f;
            holder.Add(panel);
            var v = new UiBox(true) { name = "SizeBoxRows" };
            v.Separation = 4;
            panel.Add(v);
            string m = game.Mode;
            bool grouped = online != null && online.GroupPlayers() > 1;
            bool inRoom = online != null && online.InRoom();
            if (LobbyRules.TeamRowsShown(m, grouped, inRoom))
            {
                var code = online?.CodeRow(lobby, member);
                if (code != null)
                    v.AddChild(code);
                bool open = online != null && online.CodeOpen();
                var join = TickRow("JOIN BY CODE", open, online != null && !member, () => online?.SetCodeJoin(!open));
                join.name = "GroupCodeSwitch";
                v.AddChild(join);
                if (!member)
                {
                    var fill = TickRow("FILL EMPTY PLACES", GV.Truthy(game.Settings.Get("team_fill", true)), true, () =>
                    {
                        game.Settings["team_fill"] = !GV.Truthy(game.Settings.Get("team_fill", true));
                        game.SaveSettings();
                    });
                    fill.name = "TeamFillTick";
                    v.AddChild(fill);
                }
                v.AddChild(UiKit.Spacer(2f));
            }
            var row = new UiBox(false) { name = "TypeTiles" };
            row.Separation = 6;
            v.AddChild(row);
            string current = game.TeamType(m);
            foreach (string t in LobbyRules.BoxTypes(m))
                row.AddChild(TypeTile(m, t, t == current, !member));
            if (m == "training")
            {
                var lv = new UiBox(false) { name = "LevelTiles" };
                lv.Separation = 6;
                v.AddChild(lv);
                for (int i = 0; i < GameState.DIFFICULTY_NAMES.Count; i++)
                    lv.AddChild(LevelTile(i, !member));
            }
            if (fade)
                UiKit.FadeIn(panel, BOX_FADE_S);
        }

        /// <summary>close_size_box: the TEAM box goes; the card's figure is drawn white again.</summary>
        public void CloseSizeBox()
        {
            if (SizeBox == null)
                return;
            var box = SizeBox;
            SizeBox = null;
            lobby.ForgetDrawn(box);
            box.RemoveFromHierarchy();
            lobby.RedrawOf(lobby.SizeBoxButton);
        }

        /// <summary>refresh_size_box: "The open TEAM box follows the group (a member sees the leader's choice; the code's
        /// switch) and a tile's pick (it stays open on the new choice)."</summary>
        public void RefreshSizeBox()
        {
            if (SizeBox != null)
                OpenSizeBox(false);
        }

        /// <summary>_tick_row: "A tick row of the TEAM box: a yellow box with a tick when on, the words beside it;
        /// `on_tap` then the box redraws. Read-only (`may` false): greyed, a tap does nothing."</summary>
        UiButton TickRow(string text, bool on, bool may, Action onTap)
        {
            var b = lobby.DrawnButton("TickRow", (ci, btn) =>
            {
                var sz = ci.Size;
                float a = may ? 1f : 0.5f;
                if (btn.IsPressed())
                    ci.DrawRect(new Rect(Vector2.zero, sz), new Color(1f, 1f, 1f, 0.08f));
                var bx = new Rect(new Vector2(8f, sz.y * 0.5f - 12f), new Vector2(24f, 24f));
                if (on)
                {
                    ci.DrawRect(bx, UiColor.WithAlpha(UiKit.ACCENT, a));
                    tickPts[0] = bx.position + new Vector2(5f, 12f);
                    tickPts[1] = bx.position + new Vector2(10f, 18f);
                    tickPts[2] = bx.position + new Vector2(19f, 6f);
                    ci.DrawPolyline(tickPts, UiColor.WithAlpha(UiKit.INK, a), 3f, true);
                }
                else
                {
                    ci.DrawRect(bx, new Color(0f, 0f, 0f, 0.5f));
                    ci.DrawRect(bx, new Color(1f, 1f, 1f, 0.5f * a), false, 2f);
                }
                HudDraw.Text(ci, text, new Vector2(44f, sz.y * 0.5f), 17, UiColor.WithAlpha(UiKit.TEXT, a), 0, 0, "bold");
            });
            b.CustomMinimumSize = new Vector2(0f, UiKit.TOUCH_MIN);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.Disabled = !may;
            UiLayout.SetMeta(b, "on", on);
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                onTap();
                RefreshSizeBox();
            };
            return b;
        }

        static readonly Vector2[] cornerTri = new Vector2[3];
        static readonly Vector2[] cornerTick = new Vector2[3];

        /// <summary>_draw_tile: "The look the TEAM box's tiles share: a dark square, the chosen one framed yellow with the
        /// tick corner; `a` dims a member's read-only tiles."</summary>
        static void DrawTile(ICanvas2D ci, UiButton b, bool lit, float a)
        {
            var sz = ci.Size;
            ci.DrawRect(new Rect(Vector2.zero, sz), b.IsPressed() ? new Color(1f, 1f, 1f, 0.12f * a) : new Color(0.09f, 0.085f, 0.1f, 0.9f * a));
            if (lit)
            {
                ci.DrawRect(new Rect(new Vector2(1.5f, 1.5f), sz - new Vector2(3f, 3f)), UiColor.WithAlpha(UiKit.ACCENT, a), false, 3f);
                DrawTickCorner(ci, sz, 24f);
            }
            else
            {
                ci.DrawRect(new Rect(new Vector2(0.5f, 0.5f), sz - new Vector2(1f, 1f)), new Color(1f, 1f, 1f, 0.16f * a), false, 1f);
            }
        }

        /// <summary>ui.gd draw_tick_corner on a canvas: "Yellow corner triangle with a black tick (selected / equipped
        /// marker) for a card of `card_size`, placed in its bottom-right corner."</summary>
        public static void DrawTickCorner(ICanvas2D ci, Vector2 e, float s = 30f)
        {
            cornerTri[0] = new Vector2(e.x, e.y - s);
            cornerTri[1] = e;
            cornerTri[2] = new Vector2(e.x - s, e.y);
            ci.DrawColoredPolygon(cornerTri, UiKit.ACCENT);
            var a = new Vector2(e.x - s * 0.40f, e.y - s * 0.22f);
            cornerTick[0] = a + new Vector2(-s * 0.16f, -s * 0.14f);
            cornerTick[1] = a;
            cornerTick[2] = a + new Vector2(s * 0.26f, -s * 0.34f);
            ci.DrawPolyline(cornerTick, UiKit.INK, Mathf.Max(2f, s * 0.08f), true);
        }

        /// <summary>_type_tile: "One team-type tile of the TEAM box (SizeTile_&lt;1|2|4|duel&gt;): its figure icon
        /// (v_team_&lt;t&gt;) over its caps word, the chosen one framed yellow. `may` false (a group member): shown
        /// only."</summary>
        UiButton TypeTile(string m, string t, bool lit, bool may)
        {
            var b = lobby.DrawnButton(LobbyRules.TileNode(t), (ci, btn) =>
            {
                float a = may ? 1f : 0.5f;
                DrawTile(ci, btn, lit, a);
                var sz = ci.Size;
                HudDraw.Icon(ci, HudDraw.Tex("v_team_" + t), new Vector2(sz.x * 0.5f, sz.y * 0.38f), new Vector2(44f, 44f), new Color(1f, 1f, 1f, 0.95f * a));
                HudDraw.Text(ci, LobbyRules.TypeName(t), new Vector2(sz.x * 0.5f, sz.y * 0.8f), 17, UiColor.WithAlpha(UiKit.TEXT, a), 1, 0, "heavy");
            });
            b.CustomMinimumSize = new Vector2(0f, LobbyRules.TILE_H);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.Disabled = !may;
            UiLayout.SetMeta(b, "on", lit);
            b.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                PickType(m, t);
                RefreshSizeBox();
            };
            return b;
        }

        static readonly Vector2[] pip = new Vector2[4];

        /// <summary>_level_tile: "One bot-level tile of TRAINING GROUND's TEAM box (LevelTile_&lt;EASY|NORMAL|HARD&gt;):
        /// the word over one to three pips, the chosen level framed yellow."</summary>
        UiButton LevelTile(int idx, bool may)
        {
            string word = GameState.DIFFICULTY_NAMES[idx];
            bool lit = idx == LobbyRules.Difficulty(Game);
            var b = lobby.DrawnButton("LevelTile_" + word, (ci, btn) =>
            {
                float a = may ? 1f : 0.5f;
                DrawTile(ci, btn, lit, a);
                var sz = ci.Size;
                HudDraw.Text(ci, word, new Vector2(sz.x * 0.5f, sz.y * 0.4f), 17, UiColor.WithAlpha(UiKit.TEXT, a), 1, 0, "heavy");
                for (int i = 0; i < 3; i++)
                {
                    var c = new Vector2(sz.x * 0.5f + (i - 1) * 14f, sz.y * 0.74f);
                    pip[0] = c + new Vector2(0f, -5f);
                    pip[1] = c + new Vector2(5f, 0f);
                    pip[2] = c + new Vector2(0f, 5f);
                    pip[3] = c + new Vector2(-5f, 0f);
                    ci.DrawColoredPolygon(pip, i <= idx ? UiColor.WithAlpha(UiKit.ACCENT, a) : new Color(1f, 1f, 1f, 0.22f * a));
                }
            });
            b.CustomMinimumSize = new Vector2(0f, LobbyRules.LEVEL_TILE_H);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.Disabled = !may;
            UiLayout.SetMeta(b, "on", lit);
            b.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                PickLevel(idx);
                RefreshSizeBox();
            };
            return b;
        }

        /// <summary>pick_type: "A team type picked with a mode (the TEAM box's tiles; pick_size for a size): the type
        /// (Game.set_team_type: its size, DUEL's flag), then the mode as a tap on its card (_pick [...]). DUEL is LONE
        /// WOLF's only."</summary>
        public void PickType(string m, string t)
        {
            if (!ContainsOrdinal(LobbyRules.BoxTypes(m), t))
                return;
            if (IsMember())
                return;
            Game?.SetTeamType(t);
            Pick(m);
        }

        /// <summary>pick_size: "A team size picked with a mode (SOLO 1, DUO 2, SQUAD 4): pick_type with its type."</summary>
        public void PickSize(string m, int n)
        {
            if (GameState.SIZE_TYPES.TryGetValue(n, out string t))
                PickType(m, t);
        }

        /// <summary>pick_level: "TRAINING GROUND's bot level picked on its TEAM box (the setting difficulty): kept, the
        /// mode card follows."</summary>
        public void PickLevel(int idx)
        {
            if (IsMember() || idx < 0 || idx >= GameState.DIFFICULTY_NAMES.Count)
                return;
            var game = Game;
            if (game == null)
                return;
            game.Settings["difficulty"] = (long)idx;
            Pick("training");
        }

        static bool ContainsOrdinal(IReadOnlyList<string> list, string s)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], s, StringComparison.Ordinal))
                    return true;
            return false;
        }

        // ---------------------------------------------------------------- player name

        /// <summary>
        /// edit_name: "The name editor. first: asked once at start (new installs and ones from before this prompt): type
        /// a name or roll a random one; closing it keeps the current name." CHOOSE YOUR NAME / PLAYER NAME at the top of
        /// the screen (clear of the keyboard): the hint, the field (NameEdit, 14 at most) and RANDOM (NameRandom), what
        /// others will see (NamePreview: Game.clean_name, as it is typed), KEEP / CANCEL (NameCancel) and OK (NameOk:
        /// kept when something can be shown, else the preview says so and the editor stays). The first prompt marks
        /// "name prompt" and "ui name_ok" once laid out; the field takes the focus after 0.2 s.
        /// </summary>
        public void EditName(bool first = false)
        {
            var game = Game;
            if (game == null)
                return;
            var v = OpenModal(first ? "CHOOSE YOUR NAME" : "PLAYER NAME", 640f, true);
            var modal = Modal;
            v.AddChild(UiKit.Label(NAME_HINT, 16, UiKit.TEXT_DIM, "semi"));
            var line = new UiBox(false);
            line.Separation = 10;
            var le = new UiLineEdit { name = "NameEdit" };
            le.Text = GV.Str(game.Profile.Get("name", ""));
            le.MaxLength = GameState.NAME_MAX;
            UiLayout.SetSizeFlagsHorizontal(le, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetCustomMinimumSize(le, new Vector2(0f, 56f));
            le.SelectAllOnFocus = first;
            le.AddThemeFontOverride("bold");
            le.AddThemeFontSizeOverride(26);
            var br = new[] { "br" };
            le.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.5f), 8, 1, new Color(1f, 1f, 1f, 0.25f), 14f, br));
            le.AddThemeStyleboxOverride("focus", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.5f), 8, 2, UiKit.ACCENT, 14f, br));
            le.AddThemeColorOverride("font_color", UiKit.TEXT);
            le.AddThemeColorOverride("caret_color", UiKit.ACCENT);
            line.AddChild(le);
            var dice = UiKit.Button("RANDOM", 20, "light", new Vector2(150f, 56f));
            dice.name = "NameRandom";
            dice.Pressed += () =>
            {
                le.Text = game.RandomName();            // (set by code: no text_changed, as Godot's)
                le.CaretColumn = GStr.Length(le.Text);
                UiKit.Play("ui_click", -4.0);
            };
            line.AddChild(dice);
            v.AddChild(line);
            // What other players will see, as it is typed (accents become plain letters, other scripts and symbols are
            // left out, Game.clean_name).
            var preview = UiKit.Label("", 18, UiKit.TEXT_DIM, "bold");
            preview.name = "NamePreview";
            v.AddChild(preview);
            void ShowPreview(string t)
            {
                string shown = game.CleanName(t);
                preview.text = shown.Length != 0 ? "SHOWN AS:  " + shown : NAME_NOTHING;
                preview.style.color = shown.Length != 0 ? UiKit.TEXT_DIM : UiKit.BAD;
            }
            le.TextChanged += ShowPreview;
            ShowPreview(le.Text);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            var cancel = UiKit.Button(first ? "KEEP" : "CANCEL", 20, "light", new Vector2(170f, 56f));
            cancel.name = "NameCancel";
            void Keep()
            {
                if (first)
                {
                    game.Profile["name_set"] = true;
                    game.SaveProfile();
                }
                CloseModal();
            }
            cancel.Pressed += Keep;
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(170f, 56f));
            ok.name = "NameOk";
            void Apply()
            {
                string n = game.CleanName(le.Text);
                if (n.Length == 0)
                {
                    ShowPreview(le.Text);       // nothing that can be shown: the editor stays open and says so
                    return;
                }
                game.Profile["name"] = n;
                game.Profile["name_set"] = true;
                game.SaveProfile();
                lobby.RefreshPlayerCard();
                CloseModal();
            }
            ok.Pressed += Apply;
            le.TextSubmitted += _ => Apply();
            row.AddChild(cancel);
            row.AddChild(ok);
            v.AddChild(row);
            if (first)
            {
                if (modal.Q<UiButton>("Close") is UiButton x)
                    x.Pressed += Keep;                  // (its X keeps the name too)
                GameMarks.Mark("name prompt");
                Lobby.MarkUiLaidOut("name_ok", ok);
            }
            // Focus once the dialog is up: the keyboard then opens under it, with the field in view.
            le.schedule.Execute(() =>
            {
                if (le.panel != null && Modal == modal)
                {
                    le.Focus();
                    le.CaretColumn = GStr.Length(le.Text);
                }
            }).ExecuteLater(200);
        }

        // ---------------------------------------------------------------- quit

        /// <summary>confirm_quit: ""QUIT THE GAME?" in the normal popup frame, as every other question (quit_popup).
        /// QUIT first calls off a PAID CUSTOM room not started yet (ServerApi.leave_then: every fee back)."</summary>
        public void ConfirmQuit()
        {
            CloseModal();
            Modal = QuitPopup(lobby, CloseModal, () => QuitSteps(lobby.QuitGame), LobbyRules.QUIT_TEXT);
        }

        /// <summary>quit_steps: "What QUIT does: the lobby's signed "bye" first (Cloud.say_goodbye: the others take this
        /// phone off their lists at once [...]), the paid challenge left (ServerApi.leave_then), then `quit`."</summary>
        public static void QuitSteps(Action quit)
        {
            if (Services.TryGet<Cloud>(out var cloud))
                cloud.SayGoodbye();
            if (Services.TryGet<ServerApi>(out var server))
                server.LeaveThen(quit);
            else
                quit?.Invoke();
        }

        /// <summary>
        /// quit_popup: "QUIT THE GAME?" in the normal popup frame (node "QuitDialog", added to `parent`, the screen
        /// darkened and blurred behind it): `text` over CANCEL ("QuitCancel", `onCancel`, as the header's X) and
        /// QUIT ("QuitConfirm", `onQuit`). It takes every touch on the screen (mouse_filter STOP) and fades in.
        /// </summary>
        public static VisualElement QuitPopup(VisualElement parent, Action onCancel, Action onQuit, string text)
        {
            var m = new VisualElement { name = "QuitDialog" };
            UiKit.FullRect(m);
            UiLayout.SetMouseFilter(m, UiLayout.MOUSE_FILTER_STOP);
            parent.Add(m);
            m.Add(UiKit.FullRect(UiKit.BlurShade(0.72f)));
            // "Frame": anchors 0.5, offsets -340 / 340 across, as tall as it needs and centred on the anchor
            // (grow_vertical BOTH)
            var frame = new UiBox(true) { name = "Frame" };
            frame.Separation = 0;
            UiKit.Anchor(frame, 0.5f, 0.5f, 0.5f, 0.5f, -QUIT_W * 0.5f, 0f, QUIT_W * 0.5f, 0f);
            frame.style.bottom = StyleKeyword.Auto;
            frame.style.marginBottom = StyleKeyword.Null;
            frame.style.translate = new Translate(0f, Length.Percent(-50f));
            m.Add(frame);
            var head = UiKit.PopupHeader("QUIT THE GAME?", 26, 56f);
            ((UiButton)UiKit.Child(head, "Close")).Pressed += () => onCancel?.Invoke();
            frame.AddChild(head);
            var panel = UiKit.PopupBody();
            frame.AddChild(panel);
            var v = new UiBox(true);
            v.Separation = 12;
            panel.AddChild(v);
            var t = UiKit.Label(text, 20, UiKit.TEXT, "semi");
            t.style.whiteSpace = WhiteSpace.Normal;      // autowrap_mode WORD_SMART
            UiLayout.SetCustomMinimumSize(t, new Vector2(600f, 0f));
            v.AddChild(t);
            v.AddChild(UiKit.Spacer(4f));
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            v.AddChild(row);
            var cancel = UiKit.Button("CANCEL", 20, "light", new Vector2(190f, 56f));
            cancel.name = "QuitCancel";
            cancel.Pressed += () => onCancel?.Invoke();
            row.AddChild(cancel);
            var quit = UiKit.Button("QUIT", 22, "primary", new Vector2(210f, 56f));
            quit.name = "QuitConfirm";
            quit.Pressed += () => onQuit?.Invoke();
            row.AddChild(quit);
            UiKit.FadeIn(m, QUIT_FADE_S);
            return m;
        }
    }
}
