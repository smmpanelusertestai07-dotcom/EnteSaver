// The PAID CUSTOM mark where a page shows it (scripts/prize_banner.gd glint_on, GlintTicker): on the PAID CUSTOM tab, a paid card's
// badge, VIEW DETAILS' head and a paid room's ENTRY chip. It glints in the first part of each GLINT_S (the cards one after the other)
// and is drawn again each frame only then, and once more after. Godot draws the whole button again with it; here the mark is an element
// of its own, so nothing else of a card (its texts, its plate) is ever drawn again for a glint.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class PaidMark : VisualElement
    {
        const float ROOM = 1.25f;                // its square over the mark's height: the glint's points reach past the cup
        readonly Canvas2D art = new Canvas2D { name = "MarkArt" };
        bool glinted;

        /// <summary>The mark, `high` px high. `phase`: how many seconds its glint is ahead (glint_on's).</summary>
        public PaidMark(string nodeName, float high, double phase = 0.0)
        {
            name = nodeName;
            pickingMode = PickingMode.Ignore;
            High = high;
            Phase = phase;
            art.Draw += ci => PaidArt.DrawPaidIcon(ci, ci.Size * 0.5f, High, (float)PrizeBannerRules.GlintAt(UiTime.TicksMs, PrizeBannerRules.GLINT_S, Phase));
            Add(art);
            schedule.Execute(() => Follow(UiTime.TicksMs)).Every(0);
        }

        public float High { get; }
        public double Phase { get; set; }

        /// <summary>The mark on its owner: its centre `x` px from the left, in the middle of the owner's height (`dy` px under it).</summary>
        public PaidMark At(float x, float dy = 0f)
        {
            float half = High * ROOM * 0.5f;
            UiKit.Anchor(this, 0f, 0.5f, 0f, 0.5f, x - half, dy - half, x + half, dy + half);
            return this;
        }

        /// <summary>GlintTicker's _process for this mark, every frame: true when it is drawn again now. A mark outside the screen (a card
        /// scrolled away) rests.</summary>
        public bool Follow(long nowMs)
        {
            bool on = PrizeBannerRules.Glinting(nowMs, PrizeBannerRules.GLINT_S, Phase) && (panel == null || panel.visualTree.worldBound.Overlaps(worldBound));
            bool again = on || glinted;
            glinted = on;
            if (again)
                art.QueueRedraw();
            return again;
        }
    }
}
