// Ported from the Godot Engine 4.7.2 (GridContainer: scene/gui/grid_container.cpp), MIT: Copyright (c) 2014-present
// Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships
// with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// Godot's GridContainer as login.gd uses it (the profile pictures, the name cards): its shown children in
    /// `Columns` columns, row by row, `HSeparation` and `VSeparation` pixels apart (its "h_separation" and
    /// "v_separation" theme constants: 4 in Godot's default theme). As Godot's (scene/gui/grid_container.cpp, the
    /// Godot Engine 4.7.2, MIT: Licences.txt's Godot Engine entry), a column is as wide as its widest child's
    /// minimum and a row as tall as its tallest one's, each child fills its cell (SIZE_FILL) from the top-left
    /// corner, and the grid's own minimum size is the columns and rows with the separations between them. The columns
    /// with a SIZE_EXPAND child share the width the others leave (ShareWidth); the expanding rows Godot also has are
    /// not ported: no screen so far has a child that expands down in a grid. A child's minimum size is its
    /// custom_minimum_size (minWidth and minHeight). The grid places its children itself (absolutely, as Godot's
    /// fit_child_in_rect does), sorted when built, again before each layout while it is shown and when a layout gives
    /// it another size (nothing is allocated).
    /// </summary>
    public class UiGrid : VisualElement, ISortsChildren
    {
        /// <summary>Godot's default theme: GridContainer h_separation and v_separation.</summary>
        public const int DEFAULT_SEPARATION = 4;

        int columns = 1, hSeparation = DEFAULT_SEPARATION, vSeparation = DEFAULT_SEPARATION;
        bool hSet, vSet;
        float[] colW = new float[1], rowH = new float[1];
        bool[] expands = new bool[1];       // the columns that share what the others leave

        public UiGrid()
        {
            style.flexShrink = 0f;
            schedule.Execute(Sort).Every(0);
            RegisterCallback<GeometryChangedEvent>(_ => Sort());    // (its width is known: the columns share it in this layout)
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

        /// <summary>add_child: adds and sorts at once.</summary>
        public T AddChild<T>(T child) where T : VisualElement
        {
            Add(child);
            Sort();
            return child;
        }

        static float Min(StyleLength l) => l.keyword == StyleKeyword.Undefined && l.value.unit == LengthUnit.Pixel ? l.value.value : 0f;

        /// <summary>NOTIFICATION_SORT_CHILDREN: the column widths and row heights from the shown children's minimum
        /// sizes, the grid's minimum size from them, the expanding columns' share of its width, then each child in its
        /// cell. Sets only what changed.</summary>
        public void Sort()
        {
            int shown = 0;
            for (int i = 0; i < childCount; i++)
                if (!UiLayout.Hidden(this[i])) shown++;
            int rows = (shown + columns - 1) / columns;
            if (colW.Length < columns)
            {
                colW = new float[columns];
                expands = new bool[columns];
            }
            if (rowH.Length < Math.Max(rows, 1)) rowH = new float[Math.Max(rows, 1)];
            Array.Clear(colW, 0, colW.Length);
            Array.Clear(rowH, 0, rowH.Length);
            for (int i = 0; i < columns; i++) expands[i] = i >= shown;     // ("Consider all empty columns expanded")
            int k = 0;
            for (int i = 0; i < childCount; i++)
            {
                var c = this[i];
                if (UiLayout.Hidden(c)) continue;
                int col = k % columns, row = k / columns;
                colW[col] = Mathf.Max(colW[col], Min(c.style.minWidth));
                rowH[row] = Mathf.Max(rowH[row], Min(c.style.minHeight));
                if ((UiLayout.GetSizeFlagsHorizontal(c) & UiLayout.SIZE_EXPAND) != 0) expands[col] = true;
                k++;
            }
            int usedCols = Math.Min(shown, columns);
            float w = 0f, h = 0f;
            for (int i = 0; i < usedCols; i++) w += colW[i] + (i > 0 ? hSeparation : 0);
            for (int i = 0; i < rows; i++) h += rowH[i] + (i > 0 ? vSeparation : 0);
            if (!UiLayout.Is(style.minWidth, w)) style.minWidth = w;
            if (!UiLayout.Is(style.minHeight, h)) style.minHeight = h;
            ShareWidth(Mathf.Max(layout.width, w), usedCols);      // (no width before the first layout, NaN: the minimum)
            k = 0;
            float y = 0f;
            for (int i = 0; i < childCount; i++)
            {
                var c = this[i];
                if (UiLayout.Hidden(c)) continue;
                int col = k % columns, row = k / columns;
                if (col == 0 && row > 0) y += rowH[row - 1] + vSeparation;
                float x = 0f;
                for (int j = 0; j < col; j++) x += colW[j] + hSeparation;
                if (c.style.position.keyword != StyleKeyword.Undefined || c.style.position.value != Position.Absolute)
                    c.style.position = Position.Absolute;
                if (!UiLayout.Is(c.style.left, x)) c.style.left = x;
                if (!UiLayout.Is(c.style.top, y)) c.style.top = y;
                if (!UiLayout.Is(c.style.width, colW[col])) c.style.width = colW[col];
                if (!UiLayout.Is(c.style.height, rowH[row])) c.style.height = rowH[row];
                k++;
            }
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
