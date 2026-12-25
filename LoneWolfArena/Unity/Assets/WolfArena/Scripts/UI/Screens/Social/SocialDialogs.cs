// Social lane: a stand-alone ISocialDialogs (lobby_dialogs.gd open_modal, open_page, close_modal, back, confirm,
// notice) over a host element, in the same look as the lobby lane's LobbyDialogs. The lobby gives the social screens
// its own LobbyDialogs through a thin adapter instead (one popup layer for the whole lobby); this one serves a host
// without a lobby and the tests.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>The lobby's popup layer for the social screens: one popup or page at a time, in Root.</summary>
    public sealed class SocialDialogs : ISocialDialogs
    {
        public const float MODAL_FADE_S = 0.15f;
        public const float PAGE_FADE_S = 0.12f;
        public const float PAGE_TAB_W = 0.16f;

        static readonly PolyCanvas pageCanvas = new PolyCanvas();

        public SocialDialogs(VisualElement host)
        {
            Root = host ?? throw new ArgumentNullException(nameof(host));
        }

        public VisualElement Root { get; }
        public VisualElement Modal { get; private set; }
        public Action OnBack { get; set; }
        public event Action ModalClosed;

        /// <summary>open_modal: the light header strip (title, X), then the near-black body; returns the body column.
        /// top: the frame sits at the top of the screen, clear of the on-screen keyboard.</summary>
        public UiBox OpenModal(string title, float width = 980f, bool top = false)
        {
            CloseModal();
            var m = new VisualElement { name = "Modal" };
            UiKit.FullRect(m);
            UiLayout.SetMouseFilter(m, UiLayout.MOUSE_FILTER_STOP);
            Root.Add(m);
            Modal = m;
            m.Add(UiKit.FullRect(UiKit.BlurShade(0.72f)));
            var frame = new UiBox(true) { name = "Frame" };
            frame.Separation = 0;
            float y = top ? 18f : 0f;
            float a = top ? 0f : 0.5f;
            UiKit.Anchor(frame, 0.5f, a, 0.5f, a, -width * 0.5f, y, width * 0.5f, y);
            frame.style.bottom = StyleKeyword.Auto;
            frame.style.marginBottom = StyleKeyword.Null;
            if (!top)
                frame.style.translate = new Translate(0f, Length.Percent(-50f));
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

        public VisualElement Host(VisualElement page, Action back = null, bool covers = false)
        {
            CloseModal();
            var m = new VisualElement { name = "Modal" };
            UiLayout.SetMeta(m, "page", true);
            UiLayout.SetMeta(m, LobbyDialogs.COVERS, covers);
            UiKit.FullRect(m);
            UiLayout.SetMouseFilter(m, UiLayout.MOUSE_FILTER_STOP);
            Root.Add(m);
            Modal = m;
            m.Add(page);
            OnBack = back;
            return m;
        }

        /// <summary>open_page: a full page (FRIENDS): the page's dark ramp, the X box and the title top right, the side
        /// tabs on the left with the foot strip under them, the content column on the right ("PageBody").</summary>
        public SocialPage OpenPage(string title, bool sideTabs = true)
        {
            CloseModal();
            var m = new VisualElement { name = "Modal" };
            UiLayout.SetMeta(m, "page", true);
            UiLayout.SetMeta(m, LobbyDialogs.COVERS, true);
            UiKit.FullRect(m);
            UiLayout.SetMouseFilter(m, UiLayout.MOUSE_FILTER_STOP);
            Root.Add(m);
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
            var (close, t) = PageCorner(inner, title, Back);
            var tabs = new UiBox(true) { name = "PageTabs" };
            tabs.Separation = 6;
            UiKit.Anchor(tabs, 0f, 0f, PAGE_TAB_W, 0f, 8f, 92f, -6f, 92f);
            tabs.style.bottom = StyleKeyword.Auto;
            tabs.style.marginBottom = StyleKeyword.Null;
            inner.Add(tabs);
            var foot = new UiBox(true) { name = "PageFoot" };
            foot.Separation = 8;
            UiKit.Anchor(foot, 0f, 1f, PAGE_TAB_W, 1f, 8f, -14f, -6f, -14f);
            foot.style.top = StyleKeyword.Auto;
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
            close.BringToFront();
            UiKit.FadeIn(m, PAGE_FADE_S);
            return new SocialPage { tabs = tabs, foot = foot, body = body, title = t };
        }

        /// <summary>ui.gd page_corner: the X box in the top right corner ("Close", 60 px) and the title beside it.</summary>
        public static (UiButton close, Label title) PageCorner(VisualElement parent, string title, Action onClose)
        {
            var close = UiKit.CloseButton(60f);
            close.name = "Close";
            UiKit.Anchor(close, 1f, 0f, 1f, 0f, -64f, 4f, -4f, 64f);
            if (onClose != null)
                close.Pressed += onClose;
            parent.Add(close);
            var t = UiKit.Label(GStr.ToUpper(title ?? ""), UiKit.PAGE_TITLE, UiKit.TEXT, UiKit.TAB_FONT);
            t.name = "PageTitle";
            t.style.unityTextAlign = TextAnchor.MiddleRight;
            UiKit.Anchor(t, 1f, 0f, 1f, 0f, -420f, 4f, -84f, 64f);
            t.pickingMode = PickingMode.Ignore;
            parent.Add(t);
            return (close, t);
        }

        public void CloseModal()
        {
            if (Modal == null)
                return;
            var m = Modal;
            Modal = null;
            OnBack = null;
            m.RemoveFromHierarchy();
            ModalClosed?.Invoke();
        }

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

        public void Confirm(string title, string text, string okText, Action onOk, Action onCancel = null, bool danger = false)
        {
            var v = OpenModal(title, 680f);
            var t = UiKit.Label(text, 20, UiKit.TEXT, "semi");
            t.name = "ConfirmText";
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
    }
}
