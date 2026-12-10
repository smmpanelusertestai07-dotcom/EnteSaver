// Ported from the Godot Engine 4.7.2 (the viewport's focus on a press: Viewport::_gui_input_event,
// scene/main/viewport.cpp), MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c)
// 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System.Runtime.CompilerServices;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// Godot's focus on a press, for the app's panel. Godot 4.7.2 (Viewport::_gui_input_event, a left press; measured
    /// headless with a LineEdit holding the focus): the walk goes up from the control under the pointer; the first
    /// control whose focus_mode is not FOCUS_NONE takes the focus, and a control that stops the mouse
    /// (MOUSE_FILTER_STOP) ends the walk; when no control takes it, the focus stays where it was. So a press on a
    /// FOCUS_NONE button (every button ui.gd and the screens make: the typing bar's OK and SEND, RANDOM, the tiles),
    /// on a panel (the typing bar itself) or on nothing leaves a field typing, and its OK still submits it.
    /// UI Toolkit's focus controller instead takes the focus away from the focused element on a press on anything that
    /// cannot take it, before the button's release. So the panel's root sees every press first (trickle down) and has
    /// the focus controller leave such a press alone (FocusController.IgnoreEvent). A press that reaches an element
    /// that can take the focus (a UiLineEdit, made of UI Toolkit's own parts; a Button left focusable, as Godot's
    /// Button.new() is) is UI Toolkit's own: that element takes the focus. (The one case the rule leaves to UI Toolkit
    /// that Godot does otherwise, a press on a non-focusable part of a focusable container, does not occur in the
    /// game: its only focusable controls are its fields.)
    /// </summary>
    public static class UiFocus
    {
        static readonly ConditionalWeakTable<VisualElement, object> watched = new ConditionalWeakTable<VisualElement, object>();
        static readonly EventCallback<PointerDownEvent> onPress = OnPress;
        static readonly EventCallback<AttachToPanelEvent> onAttach = e => WatchPanel(e.destinationPanel);

        /// <summary>The panel `element` is on, now or once it is attached to one (a scene's UI root, the typing
        /// bar's layer), keeps Godot's focus on a press; each panel is watched once.</summary>
        public static void Watch(VisualElement element)
        {
            if (element == null)
                return;
            element.RegisterCallback(onAttach);
            WatchPanel(element.panel);
        }

        /// <summary>Whether `panel` keeps Godot's focus on a press (Watch was called for an element on it).</summary>
        public static bool Watches(IPanel panel) => panel?.visualTree != null && watched.TryGetValue(panel.visualTree, out _);

        static void WatchPanel(IPanel panel)
        {
            var root = panel?.visualTree;
            if (root == null || watched.TryGetValue(root, out _))
                return;
            watched.Add(root, null);
            root.RegisterCallback(onPress, TrickleDown.TrickleDown);
        }

        static void OnPress(PointerDownEvent e)
        {
            var focus = (e.currentTarget as VisualElement)?.panel?.focusController;
            if (focus != null && KeepsFocus(e.target as VisualElement))
                focus.IgnoreEvent(e);
        }

        /// <summary>Godot's walk for a press on `target` (the element under the pointer; null: nothing): true when the
        /// focus stays where it is, false when an element takes it (UI Toolkit's own handling).</summary>
        public static bool KeepsFocus(VisualElement target)
        {
            for (var c = target; c != null; c = c.hierarchy.parent)
            {
                if (c is UiLineEdit)
                    return false;      // a field, whichever of its parts was pressed: it takes the focus
            }
            for (var c = target; c != null; c = c.hierarchy.parent)
            {
                if (c.focusable)
                    return false;      // focus_mode not FOCUS_NONE: it takes the focus
                if (UiLayout.GetMouseFilter(c) == UiLayout.MOUSE_FILTER_STOP)
                    return true;       // MOUSE_FILTER_STOP ends the walk
            }
            return true;
        }
    }
}
