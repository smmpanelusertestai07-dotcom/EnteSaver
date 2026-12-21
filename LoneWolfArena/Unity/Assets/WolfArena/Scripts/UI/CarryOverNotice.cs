using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// The carry-over error (PLAN 2.5b). A file the Godot game wrote that this build could not read or verify, or
    /// that is newer than this build knows, is copied aside, kept read-only and never written over (CarryOver), and
    /// GameState.Unreadable has its "<file>: <why>" line. While such a line is there, LOADING (PLAN 2.5b: and the lobby)
    /// shows CarryOver.NOTICE with the names of those files, in the popup of the lobby's messages (lobby_dialogs.gd
    /// open_modal and notice, pin 19eeff1: the screen blurred and darkened behind, ui.gd's popup_header with its X
    /// over popup_body, the text, one OK). The Godot game has no such message: it starts fresh over a file it cannot
    /// read. A line is shown until the player closes a notice that listed it (OK, the X or Android back), once a
    /// run: a screen that comes later shows only the lines that came after (the lobby, after LOADING, a file first
    /// read there). Why each file could not be read stays in the log ("[LoneWolf] unreadable <file> <why>").
    /// Only LOADING calls ShowNew (Loading.cs): the lobby is ported (Lobby.cs) but does not call it on its UI layer, so
    /// a line first found after LOADING shows only in the settings panel's header, which says the same while a line is
    /// there (SettingsPanel.CarryOverNote).
    /// </summary>
    public sealed class CarryOverNotice : VisualElement
    {
        /// <summary>The header's title.</summary>
        public const string TITLE = "SAVED DATA";

        /// <summary>notice(): open_modal(title, 680.0) with its text at least 600 px wide.</summary>
        public const float WIDTH = 680f;
        public const float TEXT_MIN_W = 600f;

        /// <summary>open_modal's fade in: modulate:a from 0 to 1 over 0.15 s.</summary>
        public const float FADE_S = 0.15f;

        /// <summary>The lines a closed notice listed in this run.</summary>
        static readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

        readonly List<string> lines;

        /// <summary>The notice has gone (the player closed it).</summary>
        public event Action Closed;

        /// <summary>The lines it lists ("<file>: <why>"), oldest first.</summary>
        public IReadOnlyList<string> Lines => lines;

        /// <summary>CarryOver.NOTICE (node "NoticeText": notice()'s text).</summary>
        public Label Text { get; }

        /// <summary>The files' names, each once, in the lines' order (node "NoticeFiles").</summary>
        public Label Files { get; }

        /// <summary>OK (node "NoticeOk").</summary>
        public UiButton Ok { get; }

        /// <summary>The header's X (node "Close").</summary>
        public UiButton X { get; }

        /// <summary>True once the player has closed it.</summary>
        public bool IsClosed { get; private set; }

        CarryOverNotice(List<string> lines)
        {
            this.lines = lines;
            name = "CarryOverNotice";
            UiKit.FullRect(this);
            pickingMode = PickingMode.Position;                  // mouse_filter STOP: the screen under it takes no touch
            Add(UiKit.FullRect(UiKit.BlurShade(0.72f)));          // the screen blurred and darkened behind (plain at LOW)
            // "Frame": a VBox 680 px wide in the middle of the screen, as tall as it needs (anchors 0.5, offsets
            // -340 / 340, grow_vertical BOTH: centred on the anchor)
            var frame = new UiBox(true) { name = "Frame" };
            frame.Separation = 0;
            frame.style.position = Position.Absolute;
            frame.style.left = Length.Percent(50f);
            frame.style.top = Length.Percent(50f);
            frame.style.width = WIDTH;
            frame.style.marginLeft = -WIDTH * 0.5f;
            frame.style.translate = new Translate(0f, Length.Percent(-50f));
            Add(frame);
            var head = UiKit.PopupHeader(TITLE, 26, 56f);
            X = (UiButton)UiKit.Child(head, "Close");
            X.Pressed += Close;
            frame.AddChild(head);
            var panel = UiKit.PopupBody();
            frame.AddChild(panel);
            var v = new UiBox(true);
            v.Separation = 12;
            panel.AddChild(v);
            Text = Wrapped(UiKit.Label(CarryOver.NOTICE, 21, UiKit.TEXT, "semi"), "NoticeText");
            v.AddChild(Text);
            Files = Wrapped(UiKit.Label(string.Join(", ", FileNames(lines)), 18, UiKit.TEXT_DIM, "semi"), "NoticeFiles");
            v.AddChild(Files);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            v.AddChild(row);
            Ok = UiKit.Button("OK", 22, "primary", new Vector2(190f, 56f));
            Ok.name = "NoticeOk";
            Ok.Pressed += Close;
            row.AddChild(Ok);
            UiKit.FadeIn(this, FADE_S);
        }

        /// <summary>A label that wraps (autowrap_mode WORD_SMART) at the column's width, never narrower than
        /// TEXT_MIN_W.</summary>
        static Label Wrapped(Label l, string nodeName)
        {
            l.name = nodeName;
            l.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(l, new Vector2(TEXT_MIN_W, 0f));
            return l;
        }

        /// <summary>
        /// The notice over `screen` (a full-screen element: the boot screen, the lobby's UI layer, as its last child,
        /// over everything on it) for the lines of GameState.Unreadable that no closed notice has listed yet; null,
        /// and nothing shown, when there are none. Logs "[LoneWolf] carry-over notice: <the files>".
        /// </summary>
        public static CarryOverNotice ShowNew(VisualElement screen)
        {
            var fresh = NewLines();
            if (fresh.Count == 0)
                return null;
            var notice = new CarryOverNotice(fresh);
            screen.Add(notice);
            string line = "[LoneWolf] carry-over notice: " + string.Join(", ", FileNames(fresh));
            if (Services.TryGet<ILog>(out var log))
                log.Print(line);
            else
                Debug.Log(line);
            return notice;
        }

        /// <summary>GameState.Unreadable (the app's GameState; CarryOver's own lines, the same ones, while none is
        /// registered) without the lines a closed notice listed: a new list, oldest first.</summary>
        public static List<string> NewLines()
        {
            var all = Services.TryGet<GameState>(out var game) ? game.Unreadable : CarryOver.Lines();
            var fresh = new List<string>();
            foreach (var l in all)
                if (l != null && !seen.Contains(l))
                    fresh.Add(l);
            return fresh;
        }

        /// <summary>The files of "<file>: <why>" lines (a file's user path without "user://"), each once, in the
        /// lines' order; a line without ": " is all name.</summary>
        public static List<string> FileNames(IReadOnlyList<string> lines)
        {
            var names = new List<string>();
            foreach (var l in lines)
            {
                if (string.IsNullOrEmpty(l))
                    continue;
                int at = l.IndexOf(": ", StringComparison.Ordinal);
                string file = at >= 0 ? l.Substring(0, at) : l;
                if (file.Length > 0 && !names.Contains(file))
                    names.Add(file);
            }
            return names;
        }

        /// <summary>close_modal for this notice (OK, the X, Android back): it goes, and its lines count as seen.</summary>
        public void Close()
        {
            if (IsClosed)
                return;
            IsClosed = true;
            foreach (var l in lines)
                seen.Add(l);
            RemoveFromHierarchy();
            Closed?.Invoke();
        }

        /// <summary>Tests only: no line counts as seen (a new run).</summary>
        public static void ResetForTests() => seen.Clear();
    }
}
