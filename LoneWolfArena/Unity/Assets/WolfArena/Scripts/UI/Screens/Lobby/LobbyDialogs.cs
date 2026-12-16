using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/lobby_dialogs.gd (pin 19eeff1), class LobbyDialogs: the lobby's popups. So far quit_popup, which the
    /// guest login asks before quitting with (login.gd _confirm_quit); the rest of the file (SELECT MODE and how each
    /// mode starts, open_modal, notice, the room dialogs) comes with lanes/ui.txt STEP 3.
    /// </summary>
    public static class LobbyDialogs
    {
        /// <summary>quit_popup's fade in: modulate:a from 0 to 1 over 0.12 s.</summary>
        public const float QUIT_FADE_S = 0.12f;

        /// <summary>quit_popup's frame: 680 px wide in the middle of the screen (offsets -340 / 340).</summary>
        public const float QUIT_W = 680f;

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
