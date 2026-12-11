using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// The coins pages' popup frame: scripts/lobby_dialogs.gd's open_modal, open_page, close_modal, back, confirm and
    /// notice (on main), as the COINS page, BUY COINS and PAY WITH UPI use them, built under `Host` (the lobby's UI
    /// layer). One popup or page at a time (`Modal`, node "Modal"); `OnBack` is a popup's own way back (Godot's meta
    /// "on_back": the header's X and the phone's back go there, else close). The lobby lane's own LobbyDialogs can take
    /// this frame over later: everything the coins pages open goes through it.
    /// </summary>
    public sealed class CoinsFrame
    {
        /// <summary>open_page's side tab column: PAGE_TAB_W of the width.</summary>
        public const float PAGE_TAB_W = 0.16f;

        static CoinsFrame shared;

        /// <summary>The frame the coins pages open in `host` (one per host: a new host, a new frame).</summary>
        public static CoinsFrame For(VisualElement host)
        {
            if (shared == null || shared.Host != host)
                shared = new CoinsFrame(host);
            return shared;
        }

        /// <summary>The frame now (null before the COINS page was first opened).</summary>
        public static CoinsFrame Current => shared;

        public readonly VisualElement Host;

        /// <summary>The open popup or page (node "Modal"); null when none is open.</summary>
        public VisualElement Modal { get; private set; }

        /// <summary>meta "on_back": the open popup's own way back (null: back closes it).</summary>
        public Action OnBack;

        /// <summary>modal_closed: a popup closed (also when another one replaces it).</summary>
        public event Action ModalClosed;

        public CoinsFrame(VisualElement host)
        {
            Host = host;
        }

        /// <summary>The parts of a page (open_page's Dictionary).</summary>
        public sealed class Page
        {
            public UiBox Tabs, Foot, Body;
            public Label Title;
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
        /// `sideTabs` false: no side tabs or foot strip, the body spans the page.</summary>
        public Page OpenPage(string title, bool sideTabs = true)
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
            return new Page { Tabs = tabs, Foot = foot, Body = body, Title = t };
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

        /// <summary>confirm: a yes / no question: CANCEL (and X, back) calls `onCancel`, else just closes; the OK button
        /// (yellow, red when `danger`) calls `onOk` after closing. Returns the popup's CANCEL (ConfirmCancel).</summary>
        public UiButton Confirm(string title, string text, string okText, Action onOk, Action onCancel = null, bool danger = false)
        {
            UiBox v = OpenModal(title, 680f);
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
            return cancel;
        }

        /// <summary>notice: a message with one OK (X and back close it too).</summary>
        public void Notice(string title, string text)
        {
            UiBox v = OpenModal(title, 680f);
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
    }
}
