// tests only: Assets/WolfArena/Tests/UI/PageTexts.cs (EditMode, WolfArena.UI.Tests).
// What a player can read on a laid-out page: every text it shows (a label's, a button's, a field's, a canvas's) with the place
// of its letters, and what is wrong with them: two that lie on each other, one that goes under a plate or is hidden by it, one
// that leaves its plate, one that is cut (by the screen, a list's sides, its own box) with no "..." to say so. (A field scrolls
// what is typed in it; an empty one shows its placeholder.)
// What is over the page is read by itself: a popup, a sheet or a side panel (an element as large as the page that takes every
// touch) ends the page under it, and a notice (UiLayout.MarkCanvasLayer) may stand on what it comes over, as in Godot.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using FontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace WolfArena.UI.Tests
{
    sealed class PageTexts : ICanvasSink
    {
        /// Letters may touch by this much (UI Toolkit rounds a text's width and height up to a whole pixel each).
        const float NEAR = 1f;

        public sealed class Shown
        {
            public string Text;
            /// Its letters: from the top of the first line's capitals to under the last line, in the page's pixels.
            public Rect Box;
            /// What of them a list's window and the clipping parents leave.
            public Rect Seen;
            /// The element that draws it, the list it moves with and the notice it is in (null: none).
            public VisualElement On, List, Notice;
            public string Fault;

            public override string ToString() => string.Format(CultureInfo.InvariantCulture, "\"{0}\" ({1}: {2:0} {3:0} {4:0}x{5:0})",
                Text.Length > 40 ? Text.Substring(0, 40) + "..." : Text.Replace('\n', '/'), Name(On), Box.x, Box.y, Box.width, Box.height);
        }

        /// The page's texts in the order they are drawn.
        public readonly List<Shown> All = new List<Shown>();

        struct Run
        {
            public string Text;
            public Vector2 At;
            public float Size;
            public FontAsset Font;
        }

        readonly List<Run> runs = new List<Run>();      // what a canvas draws, as Canvas2D hands it over (ICanvasSink)
        readonly Rect screen;
        VisualElement notice;                           // (the notice the walk is in; null: the page itself)

        public PageTexts(VisualElement page)
        {
            screen = page.panel.visualTree.worldBound;
            Walk(page, screen, screen, null, null);
        }

        /// The one text that reads `text` (null: the page shows none, or more than one).
        public Shown Find(string text)
        {
            Shown found = null;
            foreach (Shown t in All)
            {
                if (!string.Equals(t.Text, text, StringComparison.Ordinal)) continue;
                if (found != null) return null;
                found = t;
            }
            return found;
        }

        /// What is wrong with the page, one line each.
        public List<string> Faults()
        {
            var faults = new List<string>();
            for (int i = 0; i < All.Count; i++)
            {
                Shown a = All[i];
                if (a.Fault != null) faults.Add(a + " " + a.Fault);
                for (int j = 0; j < i; j++)
                {
                    Shown b = All[j];
                    bool together = Together(a.List, b.List);
                    if (On(together ? a.Box : a.Seen, together ? b.Box : b.Seen)) faults.Add(b + " and " + a + " lie on each other");
                }
            }
            return faults;
        }

        /// Two pieces of one list move together: what the list's window hides of them now it shows then.
        static bool Together(VisualElement a, VisualElement b) => a != null && ReferenceEquals(a, b);

        static bool On(Rect a, Rect b) =>
            Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.x, b.x) > NEAR && Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.y, b.y) > NEAR;

        static bool Inside(Rect a, Rect b) =>
            a.x >= b.x - NEAR && a.y >= b.y - NEAR && a.xMax <= b.xMax + NEAR && a.yMax <= b.yMax + NEAR;

        static Rect Meet(Rect a, Rect b)
        {
            float x = Mathf.Max(a.x, b.x), y = Mathf.Max(a.y, b.y);
            return new Rect(x, y, Mathf.Max(0f, Mathf.Min(a.xMax, b.xMax) - x), Mathf.Max(0f, Mathf.Min(a.yMax, b.yMax) - y));
        }

        /// The nearest name on the way up, for the messages.
        static string Name(VisualElement e)
        {
            for (VisualElement at = e; at != null; at = at.hierarchy.parent)
                if (!string.IsNullOrEmpty(at.name)) return ReferenceEquals(at, e) ? at.name : at.name + " > " + e.GetType().Name;
            return e.GetType().Name;
        }

        static string Places(Rect r) => string.Format(CultureInfo.InvariantCulture, "{0:0} {1:0} {2:0}x{3:0}", r.x, r.y, r.width, r.height);

        static bool Clips(VisualElement e) => e.style.overflow.keyword == StyleKeyword.Undefined && e.style.overflow.value == Overflow.Hidden;

        /// The box an element draws under what stands in it (null: none), and how much that hides of what was drawn before.
        static StyleBox BoxOf(VisualElement e, out float hides)
        {
            StyleBox box = e is UiPanel panel ? panel.Panel : e is UiPanelBox plate ? plate.Panel
                : e is UiButton button ? button.DrawnStyleBox(button.GetDrawMode()) : e is Label label ? UiKit.LabelStyle(label) : null;
            hides = e.resolvedStyle.backgroundColor.a;
            if (box is StyleBoxFlat flat && flat.DrawCenter) hides = Mathf.Max(hides, flat.BgColor.a);
            return box is StyleBoxEmpty ? null : box;
        }

        /// In the order UI Toolkit paints: an element, then its children. `seen`: what the parents leave to be seen; `room`:
        /// where a text has to stay (the screen, a list from its left to its right, a clipping parent); `plate`: the box it
        /// stands on.
        void Walk(VisualElement e, Rect seen, Rect room, VisualElement list, VisualElement plate)
        {
            if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden) return;
            VisualElement was = notice;
            if (UiLayout.IsCanvasLayer(e)) notice = e;
            Rect bound = e.worldBound;
            if (notice == null && All.Count > 0 && UiLayout.GetMouseFilter(e) == UiLayout.MOUSE_FILTER_STOP && Inside(screen, bound)) All.Clear();
            StyleBox box = BoxOf(e, out float hides);
            if (hides >= 0.5f) Cover(e, Meet(bound, seen), list);
            if (box != null || hides > 0f) plate = e;
            if (e is TextElement text)
            {
                var field = e.GetFirstAncestorOfType<UiLineEdit>();
                bool typed = field != null && field.Text != "";
                string words = field != null && !typed ? field.PlaceholderText : text.text;
                if (Letters(text, words, out Rect letters))
                {
                    Rect at = e.LocalToWorld(letters);
                    Add(words, typed ? Meet(at, e.hierarchy.parent.worldBound) : at, e, seen, Clips(e) ? Meet(room, bound) : room, list, plate);
                }
            }
            else if (e is Canvas2D canvas) Drawn(canvas, seen, room, list, plate);
            if (Clips(e))
            {
                seen = Meet(seen, bound);
                if (e.name == "ScrollViewport")
                {
                    // (a list goes on under its window, never beside it; what it stands on outside is not its texts' plate)
                    room = new Rect(Mathf.Max(room.x, bound.x), -100000f, Mathf.Min(room.xMax, bound.xMax) - Mathf.Max(room.x, bound.x), 200000f);
                    list = e;
                    plate = null;
                }
                else room = Meet(room, bound);
            }
            foreach (VisualElement c in e.hierarchy.Children()) Walk(c, seen, room, list, plate);
            notice = was;
        }

        void Add(string text, Rect box, VisualElement on, Rect seen, Rect room, VisualElement list, VisualElement plate)
        {
            var shown = new Shown { Text = text, Box = box, Seen = Meet(box, seen), On = on, List = list, Notice = notice };
            if (!Inside(box, room)) shown.Fault = "is cut: its room is " + Places(room);
            else if (plate != null && !Inside(box, plate.worldBound)) shown.Fault = "leaves its plate " + Name(plate) + " (" + Places(plate.worldBound) + ")";
            All.Add(shown);
        }

        /// A plate is drawn over what is there: a text goes under it, or is hidden by it (a button on another one: its text is
        /// gone). What a notice comes over for a moment is not read then.
        void Cover(VisualElement plate, Rect area, VisualElement list)
        {
            for (int i = All.Count - 1; i >= 0; i--)
            {
                Shown t = All[i];
                bool together = Together(t.List, list);
                Rect text = together ? t.Box : t.Seen, over = together ? plate.worldBound : area;
                if (!On(text, over)) continue;
                if (notice != null && !ReferenceEquals(t.Notice, notice)) All.RemoveAt(i);
                else if (t.Fault == null) t.Fault = (Inside(text, over) ? "is hidden by " : "goes under ") + Name(plate) + " (" + Places(plate.worldBound) + ")";
            }
        }

        /// Where a label's, a button's or a field's letters (`text`) are in it (false: it shows none), as UI Toolkit places them; a
        /// text that ends in "..." is as wide as its room.
        static bool Letters(TextElement e, string text, out Rect letters)
        {
            letters = default;
            FontAsset font = e.resolvedStyle.unityFontDefinition.fontAsset;
            if (string.IsNullOrWhiteSpace(text) || font == null || e.resolvedStyle.color.a < 0.05f) return false;
            Rect room = e.contentRect;
            bool wraps = e.resolvedStyle.whiteSpace == WhiteSpace.Normal || e.resolvedStyle.whiteSpace == WhiteSpace.PreWrap;
            Vector2 size = e.MeasureTextSize(text, wraps ? room.width : 0f, wraps ? VisualElement.MeasureMode.AtMost : VisualElement.MeasureMode.Undefined,
                0f, VisualElement.MeasureMode.Undefined);
            if (!wraps && Clips(e) && e.resolvedStyle.textOverflow == TextOverflow.Ellipsis) size.x = Mathf.Min(size.x, room.width);
            TextAnchor align = e.resolvedStyle.unityTextAlign;
            float x = align == TextAnchor.UpperLeft || align == TextAnchor.MiddleLeft || align == TextAnchor.LowerLeft ? room.x
                : align == TextAnchor.UpperRight || align == TextAnchor.MiddleRight || align == TextAnchor.LowerRight ? room.xMax - size.x : room.center.x - size.x * 0.5f;
            float y = align == TextAnchor.UpperLeft || align == TextAnchor.UpperCenter || align == TextAnchor.UpperRight ? room.y
                : align == TextAnchor.LowerLeft || align == TextAnchor.LowerCenter || align == TextAnchor.LowerRight ? room.yMax - size.y : room.center.y - size.y * 0.5f;
            letters = Letters(new Rect(x, y, size.x, size.y), text, font, e.resolvedStyle.fontSize);
            return true;
        }

        const string BELOW = "gjpqy,;()[]{}|/\\_@$&Q";        // the letters that go under the line

        /// A text's lines without the room the font leaves over its capitals and under what goes below the last line.
        static Rect Letters(Rect lines, string text, FontAsset font, float size)
        {
            float em = size / font.faceInfo.pointSize;
            float over = (font.faceInfo.ascentLine - font.faceInfo.capLine) * em, under = -font.faceInfo.descentLine * em;
            if (text.IndexOfAny(BELOW.ToCharArray()) >= 0) under = Mathf.Max(0f, under - 0.2f * size);
            return new Rect(lines.x, lines.y + over, lines.width, lines.height - over - under);
        }

        /// The texts a canvas draws (its outlines' and shadows' copies are the same text: one).
        void Drawn(Canvas2D canvas, Rect seen, Rect room, VisualElement list, VisualElement plate)
        {
            runs.Clear();
            canvas.Size = canvas.contentRect.size;
            canvas.PixelsPerPoint = 1f;
            canvas.Rebuild();
            canvas.Paint(this);
            for (int i = 0; i < runs.Count; i++)
            {
                Run r = runs[i];
                bool copy = false;
                for (int j = i + 1; j < runs.Count && !copy; j++)
                    copy = runs[j].Text == r.Text && (runs[j].At - r.At).magnitude <= 0.4f * r.Size;
                if (copy) continue;
                float em = r.Size / r.Font.faceInfo.pointSize;
                var lines = new Rect(r.At.x, r.At.y, canvas.Metrics.Width(r.Font, r.Text, r.Size), (r.Font.faceInfo.ascentLine - r.Font.faceInfo.descentLine) * em);
                Add(r.Text, canvas.LocalToWorld(Letters(lines, r.Text, r.Font, r.Size)), canvas, seen, room, list, plate);
            }
        }

        void ICanvasSink.Mesh(CanvasGeometry geometry, in CanvasCommand command) { }

        void ICanvasSink.Text(string text, Vector2 position, float fontSize, Color color, FontAsset font)
        {
            if (color.a >= 0.05f && !string.IsNullOrWhiteSpace(text)) runs.Add(new Run { Text = text, At = position, Size = fontSize, Font = font });
        }
    }
}
