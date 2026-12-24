using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// A text field of several lines (Godot's TextEdit, which no screen of the Godot game had; new in Unity, OWNER CHANGE 23 Dec:
    /// SUPPORT's words): a UiLineEdit whose text starts at the top left, wraps between words at the box's width and scrolls
    /// with its caret when it is longer than the box is high. The phone's keyboard has its ENTER as a new line; the box itself
    /// stands above that keyboard (InboxWrite), so the bar with one line of the text that KeyboardLift puts there for every other
    /// field stays away ("no_kb_bar").
    /// </summary>
    public sealed class UiTextBox : UiLineEdit
    {
        public UiTextBox()
        {
            multiline = true;
            verticalScrollerVisibility = ScrollerVisibility.Hidden;
            style.whiteSpace = WhiteSpace.PreWrap;      // its line breaks and spaces as typed, wrapped at its width
            style.unityTextAlign = TextAnchor.UpperLeft;
            UiLayout.SetMeta(this, "no_kb_bar", true);
            // (UI Toolkit's own styles for these come from its default theme, which the game does not load: UiLineEdit)
            VisualElement input = this.Q(className: inputUssClassName);
            TextElement text = input?.Q<TextElement>();
            if (text == null)
                return;
            text.style.whiteSpace = WhiteSpace.PreWrap;
            text.style.flexGrow = 1f;
            text.style.flexShrink = 1f;
            for (VisualElement e = text.hierarchy.parent; e != null && e != input; e = e.hierarchy.parent)
            {
                e.style.flexGrow = 1f;
                e.style.flexShrink = 1f;
                e.style.flexDirection = FlexDirection.Row;
                e.style.alignItems = Align.FlexStart;
            }
        }
    }
}
