// Wardrobe lane: lobby_wardrobe.gd's WardrobeTag, a Label with a "normal" StyleBox of its own: a chamfered plate whose
// 3 px lower edge takes the shown item's colour. UiKit.SetLabelStyle draws only a plain box under a label, so this label
// draws its StyleBox itself, under its text, as a Godot Label does.
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>A Label drawn over its own StyleBox (add_theme_stylebox_override("normal", box)): the box fills the
    /// label, its content margins pad the text.</summary>
    public sealed class WardrobeTag : Label
    {
        static readonly UiMesh boxMesh = new UiMesh();
        StyleBoxFlat box;

        public WardrobeTag()
        {
            enableRichText = false;
            pickingMode = PickingMode.Ignore;
            var text = generateVisualContent;
            generateVisualContent = Paint;              // the StyleBox first, under the text
            if (text != null)
                generateVisualContent += text;
        }

        /// <summary>The "normal" StyleBox (get_theme_stylebox("normal")).</summary>
        public StyleBoxFlat Box
        {
            get => box;
            set
            {
                box = value;
                UiKit.SetPadding(this, value);
                MarkDirtyRepaint();
            }
        }

        /// <summary>The box's border colour (st.border_color = ...), drawn again.</summary>
        public Color BorderColor
        {
            get => box != null ? box.BorderColor : Color.clear;
            set
            {
                if (box == null)
                    return;
                box.BorderColor = value;
                MarkDirtyRepaint();
            }
        }

        void Paint(MeshGenerationContext mgc)
        {
            var size = layout.size;
            if (box == null || !(size.x > 0f) || !(size.y > 0f))
                return;
            box.Draw(boxMesh, new Rect(Vector2.zero, size));
            boxMesh.Paint(mgc);
        }
    }
}
