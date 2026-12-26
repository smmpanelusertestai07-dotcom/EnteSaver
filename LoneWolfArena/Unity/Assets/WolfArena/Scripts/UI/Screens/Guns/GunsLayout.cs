// Guns lane: where everything stands on the page GUNS, for a canvas of any width. Numbers only.
using UnityEngine;

namespace WolfArena.UI
{
    /// <summary>
    /// The page's places in canvas units (720 high), from its width inside the cutouts: the classes and their guns at the left, down to the
    /// page's foot, everything else is the gun's: its name, itself as large as the room allows in the picture's own shape (GunView's
    /// film), and at the right foot, under the thumb, MAKE IT MY GUN and TRY IT.
    /// </summary>
    public readonly struct GunsLayout
    {
        public const float MARGIN = 26f, TOP = 74f, TAB_W = 162f, TAB_H = 95f, TAB_STEP = 105f, CARD_W = 180f, CARD_H = 147f,
            CARD_STEP = 157.67f, CARD_NAME_H = 38f, NAME_H = 68f, MINE_W = 330f, TRY_W = 250f, BUTTON_H = 78f;
        /// <summary>The letters on a class's tab and of a gun's name on its card.</summary>
        public const int TAB_TEXT = 22, CARD_TEXT = 26;
        const float CARDS_X = MARGIN + TAB_W + 12f, GUN_X = CARDS_X + CARD_W + 19f, GAP = 14f;

        public readonly Rect Name, Window, Mine, Try;

        GunsLayout(float w, float h)
        {
            float room = w - GUN_X - MARGIN;
            Name = new Rect(GUN_X, TOP, room, NAME_H);
            Try = new Rect(w - MARGIN - TRY_W, h - MARGIN - BUTTON_H, TRY_W, BUTTON_H);
            Mine = new Rect(Try.x - GAP - MINE_W, Try.y, MINE_W, BUTTON_H);
            float top = Name.yMax + 4f, free = Try.y - GAP - top;
            float wide = Mathf.Min(room, free * GunView.FILM_W / GunView.FILM_H), high = wide * GunView.FILM_H / GunView.FILM_W;
            Window = new Rect(GUN_X + (room - wide) * 0.5f, top + (free - high) * 0.5f, wide, high);
        }

        public static GunsLayout For(float width, float height) => new GunsLayout(width, height);

        public static Rect Tab(int k) => new Rect(MARGIN, TOP + k * TAB_STEP, TAB_W, TAB_H);

        /// <summary>The gun on a card, over its name.</summary>
        public static Rect CardPicture => new Rect(7f, 8f, CARD_W - 14f, CARD_H - CARD_NAME_H - 14f);

        public static Rect Card(int k) => new Rect(CARDS_X, TOP + k * CARD_STEP, CARD_W, CARD_H);
    }
}
