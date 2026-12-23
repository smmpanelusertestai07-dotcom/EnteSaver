// Ported from the Godot Engine 4.7.2 (GridContainer: scene/gui/grid_container.cpp; the minimum sizes of what stands in its
// cells: control.cpp, container.cpp, label.cpp, button.cpp, box_container.cpp, panel_container.cpp of scene/gui), MIT:
// Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel
// Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.UIElements;
using FontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace WolfArena.UI
{
    /// <summary>
    /// Godot's GridContainer: its shown children in `Columns` columns, row by row, `HSeparation` and `VSeparation` pixels
    /// apart (its "h_separation" and "v_separation" theme constants: 4 in Godot's default theme). As Godot's
    /// (scene/gui/grid_container.cpp, the Godot Engine 4.7.2, MIT: Licences.txt's Godot Engine entry), a column is as wide
    /// as its widest child's minimum and a row as tall as its tallest one's, each child stands in its cell by its size
    /// flags (SIZE_FILL fills it; a Label lower than its row stands in the row's middle), and the grid's own minimum size
    /// is the columns and rows with the separations between them. The columns with a SIZE_EXPAND child share the width the
    /// others leave (ShareWidth); the expanding rows Godot also has are not ported: no screen so far has a child that
    /// expands down in a grid.
    /// <para>A child's minimum size is Godot's get_combined_minimum_size: its custom_minimum_size (minWidth and minHeight)
    /// or what it shows, whichever is larger (Minimum): a text's width and its lines' height, a box's children and the
    /// separations between them, a panel's child and margins. So two texts of a table never lie on each other.</para>
    /// <para>The grid places its children itself (absolutely, as Godot's fit_child_in_rect does), sorted when it comes to a
    /// panel, again before each layout while it is shown, when a layout gives it another size and when a text in it changes.
    /// Before that, while its page is built, there is no screen its texts could be measured for (UI Toolkit writes a warning
    /// with its stack for each): it waits. A frame in which nothing changed measures no text, changes no style and allocates
    /// nothing.</para>
    /// </summary>
    public class UiGrid : VisualElement, ISortsChildren
    {
        /// <summary>Godot's default theme: GridContainer h_separation and v_separation.</summary>
        public const int DEFAULT_SEPARATION = 4;

        /// <summary>Godot's default theme: Label line_spacing, the pixels between the lines of a text.</summary>
        const float LINE_SPACING = 3f;

        int columns = 1, hSeparation = DEFAULT_SEPARATION, vSeparation = DEFAULT_SEPARATION;
        bool hSet, vSet;
        float[] colW = new float[1], rowH = new float[1];
        bool[] expands = new bool[1];       // the columns that share what the others leave

        /// <summary>A shown child, as Sort came to it: its minimum size, its size flags across, whether its text wraps.</summary>
        struct Cell
        {
            public VisualElement Of;
            public Vector2 Own;
            public int Across;
            public bool Wraps;
        }

        Cell[] cells = new Cell[4];

        /// <summary>A text as UI Toolkit last measured it for a cell: measured again only when one of these changed.</summary>
        struct Measured
        {
            public TextElement Of;
            public string Text;
            public FontAsset Font;
            public FontStyle Style;
            public float Size, Width;       // (the width its lines wrap at; 0: it does not wrap)
            public Vector2 Is;
        }

        Measured[] texts = new Measured[4];     // in the order Sort comes to them
        int textAt;

        public UiGrid()
        {
            style.flexShrink = 0f;
            schedule.Execute(Sort).Every(0);
            RegisterCallback<AttachToPanelEvent>(_ => Sort());
            RegisterCallback<GeometryChangedEvent>(_ => Sort());    // (its width is known: the columns share it in this layout)
            RegisterCallback<ChangeEvent<string>>(_ => Sort());     // (a text in it changed: its cell follows in this layout)
        }

        /// <summary>GridContainer.columns (at least 1).</summary>
        public int Columns
        {
            get => columns;
            set
            {
                columns = Math.Max(1, value);
                Sort();
            }
        }

        /// <summary>add_theme_constant_override("h_separation", n).</summary>
        public int HSeparation
        {
            get => hSeparation;
            set
            {
                hSeparation = value;
                hSet = true;
                Sort();
            }
        }

        /// <summary>add_theme_constant_override("v_separation", n).</summary>
        public int VSeparation
        {
            get => vSeparation;
            set
            {
                vSeparation = value;
                vSet = true;
                Sort();
            }
        }

        /// <summary>True once "h_separation" / "v_separation" was overridden.</summary>
        public bool HasHSeparationOverride => hSet;
        public bool HasVSeparationOverride => vSet;

        /// <summary>How many texts the grid has measured so far (tests: a quiet frame measures none).</summary>
        public int TextsMeasured { get; private set; }

        /// <summary>add_child: adds, and sorts at once when it is on a panel.</summary>
        public T AddChild<T>(T child) where T : VisualElement
        {
            Add(child);
            Sort();
            return child;
        }

        /// <summary>NOTIFICATION_SORT_CHILDREN: the column widths and row heights from the shown children's minimum
        /// sizes, the grid's minimum size from them, the expanding columns' share of its width, then each child in its
        /// cell. Sets only what changed. (Nothing before it is on a panel, where it is called as it comes there.)</summary>
        public void Sort()
        {
            if (panel == null) return;
            int shown = 0;
            textAt = 0;
            for (int i = 0; i < childCount; i++)
            {
                var c = this[i];
                if (UiLayout.Hidden(c)) continue;
                if (shown == cells.Length) Array.Resize(ref cells, shown * 2);
                cells[shown++] = new Cell { Of = c, Own = Minimum(c, 0f), Across = UiLayout.GetSizeFlagsHorizontal(c), Wraps = Wraps(c) };
            }
            for (int i = shown; i < cells.Length && cells[i].Of != null; i++) cells[i] = default;       // (gone: let go)
            int rows = (shown + columns - 1) / columns, usedCols = Math.Min(shown, columns);
            if (colW.Length < columns)
            {
                colW = new float[columns];
                expands = new bool[columns];
            }
            if (rowH.Length < Math.Max(rows, 1)) rowH = new float[Math.Max(rows, 1)];
            Array.Clear(colW, 0, colW.Length);
            Array.Clear(rowH, 0, rowH.Length);
            for (int i = 0; i < columns; i++) expands[i] = i >= shown;     // ("Consider all empty columns expanded")
            for (int k = 0; k < shown; k++)
            {
                colW[k % columns] = Mathf.Max(colW[k % columns], cells[k].Own.x);
                if ((cells[k].Across & UiLayout.SIZE_EXPAND) != 0) expands[k % columns] = true;
            }
            float w = 0f, h = 0f;
            for (int i = 0; i < usedCols; i++) w += colW[i] + (i > 0 ? hSeparation : 0);
            if (!UiLayout.Is(style.minWidth, w)) style.minWidth = w;
            bool laidOut = layout.width > 0f;
            for (int k = 0; k < shown; k++) cells[k].Wraps &= laidOut || !expands[k % columns];
            ShareWidth(Mathf.Max(layout.width, w), usedCols);      // (no width before the first layout, NaN: the minimum)
            for (int k = 0; k < shown; k++)
            {
                ref Cell c = ref cells[k];
                // a text that wraps is as tall as its lines at the width it gets (one line's height until that is known)
                if (c.Wraps) c.Own.y = Minimum(c.Of, (c.Across & UiLayout.SIZE_FILL) != 0 ? colW[k % columns] : c.Own.x).y;
                rowH[k / columns] = Mathf.Max(rowH[k / columns], c.Own.y);
            }
            for (int i = 0; i < rows; i++) h += rowH[i] + (i > 0 ? vSeparation : 0);
            if (!UiLayout.Is(style.minHeight, h)) style.minHeight = h;
            for (int i = textAt; i < texts.Length && texts[i].Of != null; i++) texts[i] = default;
            float x = 0f, y = 0f;
            for (int k = 0; k < shown; k++)
            {
                int col = k % columns, row = k / columns;
                if (col > 0) x += colW[col - 1] + hSeparation;
                else
                {
                    x = 0f;
                    if (row > 0) y += rowH[row - 1] + vSeparation;
                }
                VisualElement c = cells[k].Of;
                float left = x, top = y;
                float wide = Fit(cells[k].Across, cells[k].Own.x, colW[col], ref left);
                float high = Fit(UiLayout.GetSizeFlagsVertical(c), cells[k].Own.y, rowH[row], ref top);
                if (!Is(c.style.position, Position.Absolute)) c.style.position = Position.Absolute;
                if (!UiLayout.Is(c.style.left, left)) c.style.left = left;
                if (!UiLayout.Is(c.style.top, top)) c.style.top = top;
                if (!UiLayout.Is(c.style.width, wide)) c.style.width = wide;
                if (!UiLayout.Is(c.style.height, high)) c.style.height = high;
            }
        }

        /// <summary>Container.fit_child_in_rect along one axis: a child whose own size is `size` in a cell that starts at
        /// `at` and is `room` long. It fills the cell, or stands at its start, middle or end by its flags; its length.</summary>
        static float Fit(int flags, float size, float room, ref float at)
        {
            if ((flags & UiLayout.SIZE_FILL) != 0) return room;
            if ((flags & UiLayout.SIZE_SHRINK_END) != 0) at += room - size;
            else if ((flags & UiLayout.SIZE_SHRINK_CENTER) != 0) at += Mathf.Floor((room - size) * 0.5f);
            return size;
        }

        /// <summary>The expanding columns' widths, of a grid `width` wide with `used` columns that have a child: what the
        /// fixed columns and the separations leave, in whole pixels and equal parts, the pixels over one each to the
        /// first ones. A column whose minimum is more than its part keeps its minimum (the one with the largest first)
        /// and the others share what is left then. An empty column of a row that is not full takes its part too.</summary>
        void ShareWidth(float width, int used)
        {
            float left = Mathf.Floor(width + 0.01f) - hSeparation * Math.Max(used - 1, 0);   // (a layout's 599.9999 is 600)
            int sharing = 0;
            for (int i = 0; i < columns; i++)
            {
                if (expands[i]) sharing++;
                else left -= colW[i];
            }
            while (sharing > 0)
            {
                int widest = -1;
                for (int i = 0; i < columns; i++)
                    if (expands[i] && (widest < 0 || colW[i] > colW[widest])) widest = i;
                if (colW[widest] <= left / sharing) break;
                expands[widest] = false;
                left -= colW[widest];
                sharing--;
            }
            if (sharing == 0) return;
            int part = (int)left / sharing, over = (int)left % sharing;
            for (int i = 0; i < used; i++)
                if (expands[i]) colW[i] = part + (over-- > 0 ? 1 : 0);
        }

        // ------------------------------------------------------------------ what stands in the cells

        static float Px(StyleLength l) => l.keyword == StyleKeyword.Undefined && l.value.unit == LengthUnit.Pixel ? l.value.value : 0f;

        static bool Is(StyleEnum<Position> set, Position value) => set.keyword == StyleKeyword.Undefined && set.value == value;

        /// <summary>Control.get_combined_minimum_size in whole pixels, as GridContainer takes it: the custom minimum size,
        /// or what `e` shows where that is larger. `width`: the width a text's lines wrap at (0: not known yet).</summary>
        Vector2 Minimum(VisualElement e, float width)
        {
            Vector2 s = Shows(e, width);
            return new Vector2(Mathf.Floor(Mathf.Max(Px(e.style.minWidth), s.x) + 0.01f), Mathf.Floor(Mathf.Max(Px(e.style.minHeight), s.y) + 0.01f));
        }

        /// <summary>get_minimum_size of `e`'s class: a Label's and a Button's text, a box's children in their row or column,
        /// a panel's largest child, a grid's cells. Nothing for the others: a picture, a drawing and a rich text ask for
        /// their custom minimum size only (a field and a scroll would ask for more in Godot: no grid has one).</summary>
        Vector2 Shows(VisualElement e, float width)
        {
            switch (e)
            {
                case UiRichText _: return Vector2.zero;
                case TextElement text: return TextSize(text, width);
                case UiGrid grid:
                    grid.Sort();
                    return new Vector2(Px(grid.style.minWidth), Px(grid.style.minHeight));
                case UiBox box: return Children(box, true, box.Vertical, box.Separation);
                case UiPanel _: case UiCenter _: return Children(e, false, false, 0);
                default: return Vector2.zero;
            }
        }

        /// <summary>The room a container's shown children need inside its margins: `inARow` one after the other
        /// (`down` or across) `separation` apart, else the largest of them.</summary>
        Vector2 Children(VisualElement e, bool inARow, bool down, int separation)
        {
            var s = Vector2.zero;
            int n = 0;
            for (int i = 0; i < e.childCount; i++)
            {
                var c = e[i];
                if (UiLayout.Hidden(c) || Is(c.style.position, Position.Absolute)) continue;       // (one placed by its anchors asks for nothing)
                Vector2 m = Minimum(c, c.layout.width);         // (a wrapped text in a box: at the width it has)
                m = Vector2.Max(m, new Vector2(Px(c.style.width), Px(c.style.height)));
                if (inARow && down) s = new Vector2(Mathf.Max(s.x, m.x), s.y + m.y);
                else if (inARow) s = new Vector2(s.x + m.x, Mathf.Max(s.y, m.y));
                else s = Vector2.Max(s, m);
                n++;
            }
            if (inARow && n > 1) s[down ? 1 : 0] += separation * (n - 1);
            return s + Margins(e);
        }

        static Vector2 Margins(VisualElement e) =>
            new Vector2(Px(e.style.paddingLeft) + Px(e.style.paddingRight), Px(e.style.paddingTop) + Px(e.style.paddingBottom));

        /// <summary>autowrap_mode: the text goes on in another line where its box ends.</summary>
        static bool Wraps(VisualElement e)
        {
            if (!(e is Label) || e is UiRichText) return false;
            StyleEnum<WhiteSpace> set = e.style.whiteSpace;
            return set.keyword == StyleKeyword.Undefined && (set.value == WhiteSpace.Normal || set.value == WhiteSpace.PreWrap);
        }

        /// <summary>clip_text or an ellipsis: the text is cut at its box's edge and asks for no room of its own.</summary>
        static bool Cut(VisualElement e)
        {
            StyleEnum<Overflow> set = e.style.overflow;
            return set.keyword == StyleKeyword.Undefined && set.value == Overflow.Hidden;
        }

        /// <summary>Label.get_minimum_size and Button.get_minimum_size: as wide as the text and as tall as its lines, in the
        /// StyleBox's margins. A text that wraps or is cut at its edge asks for 1 pixel across; one that does both for 1
        /// pixel down too; a label without a text is a line high, a button without one has only its icon.</summary>
        Vector2 TextSize(TextElement e, float width)
        {
            Vector2 margins = Margins(e), s = Vector2.zero;
            if (e is UiButton button)
            {
                bool worded = !string.IsNullOrEmpty(button.text);
                if (worded) s = Lines(e, 0f);
                if (worded && Cut(e)) s.x = 0f;
                Texture2D icon = button.Icon;   // (a left icon's room beside a text is in the margins: UiButton.IconRoom)
                if (icon != null && !button.ExpandIcon) s = new Vector2(worded ? s.x : icon.width, Mathf.Max(s.y, icon.height));
                return s + margins;
            }
            bool wraps = Wraps(e), cut = Cut(e);
            if (wraps && cut) return Vector2.one + margins;
            s = Lines(e, wraps && width > margins.x ? width - margins.x : 0f);
            if (wraps || cut) s.x = 1f;
            else s.x = Mathf.Max(s.x, 1f);
            return s + margins;
        }

        /// <summary>The text's width and its lines' height: as many lines as UI Toolkit breaks it into at `width` (0: it does
        /// not wrap), each as high as Godot's (the font's ascent and descent, both rounded up) and LINE_SPACING apart, and
        /// never lower than UI Toolkit draws them.</summary>
        Vector2 Lines(TextElement e, float width)
        {
            float size = e.resolvedStyle.fontSize;
            FontAsset font = e.resolvedStyle.unityFontDefinition.fontAsset;
            Vector2 drawn = Measure(e, font, size, width);
            if (font == null) return drawn;             // (no font yet: nothing)
            FaceInfo face = font.faceInfo;
            float em = size / face.pointSize;
            float line = Mathf.Ceil(face.ascentLine * em - 0.001f) + Mathf.Ceil(-face.descentLine * em - 0.001f);
            int more = Math.Max(0, Mathf.RoundToInt((drawn.y - (face.ascentLine - face.descentLine) * em) / (face.lineHeight * em)));
            float high = line + more * (line + LINE_SPACING);
            // (UI Toolkit rounds a line's height up to a pixel more than Godot's: that is no more room)
            return new Vector2(drawn.x, drawn.y > high + (more > 0 ? 0f : 1f) ? drawn.y : high);
        }

        /// <summary>TextElement.MeasureTextSize, asked again only when the text, its font, its size or its width changed.</summary>
        Vector2 Measure(TextElement e, FontAsset font, float size, float width)
        {
            if (textAt == texts.Length) Array.Resize(ref texts, texts.Length * 2);
            ref Measured m = ref texts[textAt++];
            string text = e.text;
            FontStyle fontStyle = e.resolvedStyle.unityFontStyleAndWeight;
            if (ReferenceEquals(m.Of, e) && ReferenceEquals(m.Font, font) && m.Style == fontStyle && m.Size == size && m.Width == width
                && string.Equals(m.Text, text, StringComparison.Ordinal))
                return m.Is;
            TextsMeasured++;
            Vector2 s = e.MeasureTextSize(text, width, width > 0f ? MeasureMode.Exactly : MeasureMode.Undefined, 0f, MeasureMode.Undefined);
            m = new Measured { Of = e, Text = text, Font = font, Style = fontStyle, Size = size, Width = width };
            if (s.x >= 0f && s.y >= 0f)             // (NaN: it has no font yet, as before it is on a panel)
                m.Is = new Vector2(Mathf.Ceil(s.x - 0.01f), Mathf.Ceil(s.y - 0.01f));
            return m.Is;
        }
    }

    /// <summary>Godot's Panel: its "panel" StyleBox drawn over its rect, its children placed by their own anchors and
    /// offsets (a Panel is no container), touches stopped (mouse_filter STOP until set).</summary>
    public class UiPanelBox : VisualElement
    {
        static readonly UiMesh boxMesh = new UiMesh();
        StyleBox panelBox;

        public UiPanelBox()
        {
            generateVisualContent += Paint;
        }

        /// <summary>The "panel" StyleBox override (add_theme_stylebox_override("panel", box)).</summary>
        public StyleBox Panel
        {
            get => panelBox;
            set
            {
                panelBox = value;
                MarkDirtyRepaint();
            }
        }

        void Paint(MeshGenerationContext mgc)
        {
            var size = layout.size;
            if (panelBox == null || !(size.x > 0f) || !(size.y > 0f)) return;
            panelBox.Draw(boxMesh, new Rect(Vector2.zero, size));
            boxMesh.Paint(mgc);
        }
    }
}
