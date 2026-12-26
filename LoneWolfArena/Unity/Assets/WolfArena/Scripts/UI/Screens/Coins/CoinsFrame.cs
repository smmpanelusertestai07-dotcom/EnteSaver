using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// The popup frame the coins pages open in: scripts/lobby_dialogs.gd's (on main) one popup or page at a time
    /// (`modal`). Godot has ONE such stack, lobby.dialogs: open_modal first closes what is open (a lobby popup closes a
    /// coins page and the other way round), back() goes to the open one's own way back (meta "on_back"), and
    /// lobby_bare reads its modal. So the coins pages code against this, and the lobby's own frame (LobbyDialogs,
    /// ulane/lobby) is the one they open in once it implements it: CoinsFrame.LobbyFrame. Without it (this branch, the
    /// tests) CoinsFrame is the frame.
    /// </summary>
    public interface IPopupFrame
    {
        /// <summary>modal: the open popup or page (node "Modal"); null when none is open.</summary>
        VisualElement Modal { get; }

        /// <summary>meta "on_back": the open popup's own way back (null: back closes it); cleared with the popup.</summary>
        Action OnBack { get; set; }

        /// <summary>modal_closed: a popup closed (also when another one replaces it).</summary>
        event Action ModalClosed;

        /// <summary>open_modal: a popup in the reference look (closes the one open first); returns the body's column.
        /// `top`: at the top of the screen (clear of the keyboard).</summary>
        UiBox OpenModal(string title, float width = 980f, bool top = false);

        /// <summary>open_page: a full page (closes the one open first); returns its "body", the content column (the
        /// coins pages have no side tabs).</summary>
        UiBox OpenPage(string title, bool sideTabs = true);

        /// <summary>close_modal.</summary>
        void CloseModal();

        /// <summary>back: the X and the phone's back: the popup's own way back when it set one, else close.</summary>
        void Back();
    }

    /// <summary>lobby_dialogs.gd's confirm and notice on any IPopupFrame (the popups LobbyDialogs.Confirm and Notice
    /// make, in the frame the coins pages are in).</summary>
    public static class PopupFrames
    {
        // a coins page's or popup's own node, one of them in each
        static readonly string[] COINS =
        {
            "CoinsPage", "PayPage", "BuyWait", "TxPage", "WithdrawPage", "WithdrawDone", "AdultAsk", "CodePage", "CoinsRecovery",
            "NewCodeText", "RestoreCode", "NoCoins", "WelcomeBonus", "ClosedNotice", "FeeText",
        };

        /// <summary>`modal` (a frame's Modal) is one of the coins pages or popups: no notice's tap closes it.</summary>
        public static bool IsCoins(VisualElement modal)
        {
            if (modal == null)
                return false;
            foreach (string name in COINS)
            {
                if (modal.Q(name) != null)
                    return true;
            }
            return false;
        }

        /// <summary>confirm: a yes / no question: CANCEL (and X, back) calls `onCancel`, else just closes; the OK button
        /// (yellow, red when `danger`) calls `onOk` after closing. Returns the popup's CANCEL (ConfirmCancel).</summary>
        public static UiButton Confirm(this IPopupFrame frame, string title, string text, string okText, Action onOk, Action onCancel = null,
            bool danger = false)
        {
            UiBox v = frame.OpenModal(title, 680f);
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
                frame.OnBack = onCancel;
            cancel.Pressed += frame.Back;
            ok.Pressed += () =>
            {
                frame.CloseModal();
                onOk?.Invoke();
            };
            return cancel;
        }

        /// <summary>notice: a message with one OK (X and back close it too).</summary>
        public static void Notice(this IPopupFrame frame, string title, string text)
        {
            UiBox v = frame.OpenModal(title, 680f);
            var t = UiKit.Label(text, 21, UiKit.TEXT, "semi");
            t.name = "NoticeText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(600f, 0f));
            v.AddChild(t);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            v.AddChild(row);
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(190f, 56f));
            ok.name = "NoticeOk";
            ok.Pressed += frame.CloseModal;
            row.AddChild(ok);
        }
    }

    /// <summary>
    /// The coins lane's own IPopupFrame (lobby_dialogs.gd's open_modal, open_page, close_modal and back, built under
    /// `Host`, the lobby's UI layer): the frame of a host the lobby does not answer for (CoinsFrame.LobbyFrame).
    /// </summary>
    public sealed class CoinsFrame : IPopupFrame
    {
        /// <summary>open_page's side tab column: PAGE_TAB_W of the width.</summary>
        public const float PAGE_TAB_W = 0.16f;

        /// <summary>
        /// The lobby's own frame for a host: one popup stack for the lobby and the coins pages, as Godot's
        /// lobby.dialogs. Set by the lobby at integration (LobbyDialogs : IPopupFrame, its OnBack made a property and
        /// `UiBox IPopupFrame.OpenPage(string title, bool sideTabs) => OpenPage(title, sideTabs).body;`):
        /// `CoinsFrame.LobbyFrame = host => (host as Lobby)?.Dialogs;`. Null (or null for a host): the coins lane's
        /// own frame there.
        /// </summary>
        public static Func<VisualElement, IPopupFrame> LobbyFrame;

        static CoinsFrame own;
        static IPopupFrame current;
        static VisualElement currentHost;       // (the lobby's own frame does not say whose it is)

        /// <summary>The frame the coins pages open in for `host`: the lobby's (LobbyFrame), else the coins lane's own
        /// (one per host: a new host, a new frame). A host that goes off its panel, a closed lobby, is let go of with its
        /// frame (HostLeft).</summary>
        public static IPopupFrame For(VisualElement host)
        {
            host?.RegisterCallback<DetachFromPanelEvent>(HostLeft);      // (asked again: still one)
            currentHost = host;
            IPopupFrame lobby = LobbyFrame?.Invoke(host);
            if (lobby != null)
                return current = lobby;
            if (own == null || own.Host != host)
                own = new CoinsFrame(host);
            return current = own;
        }

        /// <summary>A static frame would keep its lobby in memory, with all that it shows, until the next lobby opened its
        /// COINS page.</summary>
        static void HostLeft(DetachFromPanelEvent left)
        {
            var host = left.currentTarget as VisualElement;
            if (own != null && own.Host == host)
                own = null;
            if (currentHost != host)
                return;
            current = null;
            currentHost = null;
        }

        /// <summary>The frame the coins pages last opened in (null before the first, and once its lobby has closed).</summary>
        public static IPopupFrame Current => current;

        public readonly VisualElement Host;

        /// <summary>The open popup or page (node "Modal"); null when none is open.</summary>
        public VisualElement Modal { get; private set; }

        /// <summary>meta "on_back": the open popup's own way back (null: back closes it).</summary>
        public Action OnBack { get; set; }

        /// <summary>modal_closed: a popup closed (also when another one replaces it).</summary>
        public event Action ModalClosed;

        public CoinsFrame(VisualElement host)
        {
            Host = host;
        }

        /// <summary>open_modal: a popup in the reference look (the light header strip with the title and the X, the
        /// near-black body); returns the body's column. `top`: at the top of the screen (clear of the keyboard).</summary>
        public UiBox OpenModal(string title, float width = 980f, bool top = false)
        {
            CloseModal();
            Modal = new VisualElement { name = "Modal" };
            UiKit.FullRect(Modal);
            UiLayout.SetMouseFilter(Modal, UiLayout.MOUSE_FILTER_STOP);
            Host.Add(Modal);
            Modal.Add(UiKit.FullRect(UiKit.BlurShade(0.72f)));
            var frame = new UiBox(true) { name = "Frame" };
            frame.Separation = 0;
            if (top)
            {
                UiKit.Anchor(frame, 0.5f, 0f, 0.5f, 0f, -width * 0.5f, 18f, width * 0.5f, 18f);
                frame.style.bottom = StyleKeyword.Auto;
                frame.style.marginBottom = StyleKeyword.Null;
            }
            else
            {
                // grow_vertical BOTH: centred on the anchor, as tall as it needs
                UiKit.Anchor(frame, 0.5f, 0.5f, 0.5f, 0.5f, -width * 0.5f, 0f, width * 0.5f, 0f);
                frame.style.bottom = StyleKeyword.Auto;
                frame.style.marginBottom = StyleKeyword.Null;
                frame.style.translate = new Translate(0f, Length.Percent(-50f));
            }
            Modal.Add(frame);
            var head = UiKit.PopupHeader(title, 26, 56f);
            ((UiButton)UiKit.Child(head, "Close")).Pressed += Back;
            frame.AddChild(head);
            var panel = UiKit.PopupBody();
            frame.AddChild(panel);
            var v = new UiBox(true);
            v.Separation = 12;
            panel.AddChild(v);
            UiKit.FadeIn(Modal, 0.15f);
            return v;
        }

        /// <summary>open_page: a full page (the dark ramp over the lobby, the title at the top right beside the X box);
        /// `sideTabs` false: no side tabs or foot strip, the body spans the page. Returns the body.</summary>
        public UiBox OpenPage(string title, bool sideTabs = true)
        {
            CloseModal();
            Modal = new VisualElement { name = "Modal" };
            UiLayout.SetMeta(Modal, "page", true);
            UiKit.FullRect(Modal);
            UiLayout.SetMouseFilter(Modal, UiLayout.MOUSE_FILTER_STOP);
            Host.Add(Modal);
            var bg = new VisualElement { name = "PageBg" };
            UiKit.FullRect(bg);
            UiLayout.SetMouseFilter(bg, UiLayout.MOUSE_FILTER_IGNORE);
            var bgCanvas = new PolyCanvas();
            bg.generateVisualContent += mgc =>
            {
                Vector2 s = bg.layout.size;
                if (!(s.x > 0f) || !(s.y > 0f))
                    return;
                bgCanvas.Clear();
                UiKit.DrawPageBg(bgCanvas, s);
                bgCanvas.Paint(mgc);
            };
            Modal.Add(bg);
            var inner = new VisualElement();
            UiKit.FullRect(inner);
            UiLayout.SetMouseFilter(inner, UiLayout.MOUSE_FILTER_IGNORE);
            Modal.Add(inner);
            UiKit.KeepClearOfCutout(inner);
            // page_corner: the X box in the corner and the title beside it
            var close = UiKit.CloseButton(60f);
            close.name = "Close";
            UiKit.Anchor(close, 1f, 0f, 1f, 0f, -64f, 4f, -4f, 64f);
            close.Pressed += Back;
            inner.Add(close);
            var t = UiKit.Label(Core.GStr.ToUpper(title), 30, UiKit.TEXT, "heavy");
            t.name = "PageTitle";
            t.style.unityTextAlign = TextAnchor.MiddleRight;
            UiKit.Anchor(t, 1f, 0f, 1f, 0f, -420f, 4f, -84f, 64f);
            t.pickingMode = PickingMode.Ignore;
            inner.Add(t);
            var tabs = new UiBox(true) { name = "PageTabs" };
            tabs.Separation = 6;
            UiKit.Anchor(tabs, 0f, 0f, PAGE_TAB_W, 0f, 8f, 92f, -6f, 92f);
            tabs.style.bottom = StyleKeyword.Auto;
            inner.Add(tabs);
            var foot = new UiBox(true) { name = "PageFoot" };
            foot.Separation = 8;
            UiKit.Anchor(foot, 0f, 1f, PAGE_TAB_W, 1f, 8f, -14f, -6f, -14f);
            foot.style.top = StyleKeyword.Auto;      // grow_vertical BEGIN
            inner.Add(foot);
            var body = new UiBox(true) { name = "PageBody" };
            body.Separation = 10;
            UiKit.Anchor(body, PAGE_TAB_W, 0f, 1f, 1f, 18f, 76f, -22f, -14f);
            inner.Add(body);
            if (!sideTabs)
            {
                UiLayout.SetVisible(tabs, false);
                UiLayout.SetVisible(foot, false);
                UiKit.Anchor(body, 0f, 0f, 1f, 1f, 22f, title == "" ? 4f : 76f, -22f, -14f);
            }
            close.BringToFront();                     // (hit-tested before a body that reaches up beside it)
            UiKit.FadeIn(Modal, 0.12f);
            return body;
        }

        /// <summary>close_modal.</summary>
        public void CloseModal()
        {
            if (Modal == null)
                return;
            // (virtual_keyboard_hide: a field in it that has the focus lets it go, and the phone's keyboard with it)
            if (Modal.focusController?.focusedElement is VisualElement focused && Modal.Contains(focused))
                focused.Blur();
            Modal.RemoveFromHierarchy();
            Modal = null;
            OnBack = null;
            ModalClosed?.Invoke();
        }

        /// <summary>back: the X and the phone's back: the popup's own way back when it set one, else close.</summary>
        public void Back()
        {
            if (Modal == null)
                return;
            if (OnBack != null)
                OnBack();
            else
                CloseModal();
        }
    }
}
