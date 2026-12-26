// Where the lobby's parts stand and how large they are, on the canvas (720 high, as wide as the phone): one table, read by the page and by its
// tests. Lengths count from the left and the upper edge, R_ from the right edge, F_ from the lower one, M_ from the middle of the height. None of
// it is the Godot game's, whose lobby stood in framed plates: here the signs are bare, and what belongs together lies on one thin dark ground
// (Tools/ported_from/ui3.txt). A finger's place is never lower than UiKit.TOUCH_MIN, however low the drawing in it is.
using UnityEngine;

namespace WolfArena.UI
{
    public static class LobbyPlaces
    {
        // ---- the strip at the upper left: the player's picture and name, his coins, his diamonds
        public const float STRIP_H = 50f, STRIP_CUT = 22f, STRIP_DARK = 0.7f, STRIP_END = 12f;
        public const float CARD_W = 250f, PICTURE_X = 8f, NAME_X = 65f, NAME_Y = 4f, NAME_W = 178f;
        public const int NAME_SIZE = 18, LEVEL_SIZE = 14;
        /// The line of his experience, along the strip's foot.
        public const float XP_X = 60f, XP_H = 2f;
        /// In a wallet's button: its sign's middle, its number's left end, the plus behind the number.
        public const float COIN_AT = 18f, NUMBER_AT = 40f, PLUS_AFTER = 15f, PLUS = 13f;
        public const int NUMBER_SIZE = 21;

        // ---- the bare signs at the upper right: friends, letters, settings, the line
        public const float SIGN = 27f, SIGN_STEP = 50f, SIGN_Y = 23f, R_SIGNS = 4f;

        // ---- the doors under each other at the left: a sign and a word on a dark plate as long as the word
        public const float DOORS_X = 8f, DOORS_Y = 72f, DOOR_H = 46f, DOOR_STEP = 58f, DOOR_ICON = 30f, DOOR_ICON_AT = 26f, DOOR_WORD = 50f, DOOR_END = 16f;
        public const int DOOR_SIZE = 21;

        // ---- ADD over the arrow of the friends' page, at the right edge
        public const float R_DOCK = 9f, DOCK_W = 106f, M_DOCK = 20f, ADD_H = 69f, ARROW_H = 33f, ARROW_SLANT = 26f;

        // ---- the chosen mode over PLAY, at the lower right
        public const float R_MODE = 8f, MODE_W = 352f, MODE_H = 69f, F_MODE = 88f;
        public const float R_START = 8f, START_W = 270f, START_H = 71f, F_START = 11f;
        /// In the mode's plate: the hall's small picture, the line behind it, the words, the line before the team's figure.
        public const float HALL_X = 14f, HALL = 45f, MODE_LINE = 76f, WORDS_X = 86f, FIGURE_W = 66f;
        public const int MODE_SIZE = 25, HALL_SIZE = 18, START_SIZE = 46;

        // ---- the foot: the wardrobe and the guns
        public const float BAR_X = 8f, F_BAR = 19f, BAR_H = 46f, BAR_DOOR = 192f;
        public const int BAR_SIZE = 20;

        // ---- a word of the server, over the mode
        public const float SAID_H = 56f, F_SAID = F_MODE + MODE_H + 6f;

        /// Parts this lobby once had of its own that its page does not show: TODAY's card and the next cup's line under it, the two places on the
        /// ground beside him, the faces of friends over ADD. (static readonly, not const: what they guard stays reachable code, as LobbyRules.LAN_SHOWN.)
        public static readonly bool TODAY = false, PLACES = false, FACES = false;
    }
}
