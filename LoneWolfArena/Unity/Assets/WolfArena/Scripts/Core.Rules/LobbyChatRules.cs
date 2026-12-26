// sp-lineup lane: the lobby's chat strip and ADD without an engine. Ported from the Godot game's scripts/lobby.gd: the
// strip's sizes (CHAT_W, VOICE_PLACE_LEFT, _build_chat_strip's place and ticker), chat_strip_width (the room it leaves
// in the line-up for the hero's plate and the voice pill), _refresh_chat_strip's lines and its badge, add_route (where
// ADD leads) and add_shown (when it shows). The view is Unity's (UI/Screens/Lobby/Lobby.Chat.cs); what it shows and
// where a tap leads is decided here, so the dotnet tests check it (LobbyChatRulesTests).
using System;

namespace WolfArena.Core.Rules
{
    /// <summary>lobby.gd's chat strip over the bottom bar and ADD on the right edge: their sizes, lines and choices.</summary>
    public static class LobbyChatRules
    {
        /// <summary>CHAT_W: "The chat strip's full width".</summary>
        public const float CHAT_W = 470f;

        /// <summary>VOICE_PLACE_LEFT: "the room it leaves in the line-up for the voice's mic / speaker pill beside the
        /// hero's plate under his feet (half the pill's width and a gap)" at least.</summary>
        public const float VOICE_PLACE_LEFT = 66f;

        /// <summary>chat_strip_width's narrowest strip (clampf(..., 180, CHAT_W)).</summary>
        public const float MIN_W = 180f;

        /// <summary>The strip's left edge and its gap below to the bottom bar (offset_left 12; offset_bottom
        /// -12 - TOUCH_MIN - 8: 12 px from the screen's bottom, the bar's TOUCH_MIN and 8 px over it).</summary>
        public const float LEFT = 12f;
        public const float BAR_GAP = 8f;

        /// <summary>The icon square (52 x 44, centred), the ticker's left edge (62) and how much narrower than the strip
        /// the ticker is (CHAT_W - 66).</summary>
        public const float ICON_W = 52f;
        public const float ICON_H = 44f;
        public const float TICKER_X = 62f;
        public const float TICKER_TRIM = 66f;

        /// <summary>_process's _chat_t: the ticker follows the newest message twice a second.</summary>
        public const double REFRESH_S = 0.5;

        /// <summary>NetChat.first_words(text, 40): a message's first words on the ticker.</summary>
        public const int FIRST_WORDS = 40;

        /// <summary>The ticker of a player with no friend yet; the strip does what ADD does then. (Not as Godot's: its line asked
        /// him to chat with a friend he has not got.)</summary>
        public const string NO_FRIEND = "BRING A FRIEND";

        /// <summary>With a friend and no message yet: FRIENDS before the line.</summary>
        public const string FRIENDS = "FRIENDS";
        public const string FIRST_LINE = "TAP TO CHAT WITH A FRIEND";

        /// <summary>Not in Godot: the small coloured word before the line says whose chat it is (TEAM, ROOM, the friend's name),
        /// where Godot has "[TEAM] " in the line itself: its size, the gap after it, its widest.</summary>
        public const int TAG_SIZE = 14;
        public const float TAG_GAP = 8f;
        public const float TAG_MAX = 130f;

        /// <summary>Not in Godot: a new line comes in from the right in so long (s), quick first.</summary>
        public const double SLIDE_S = 0.25;

        /// <summary>How far right of its place a line that came `t` seconds ago stands, `width` wide.</summary>
        public static float SlideX(double t, float width)
        {
            double left = 1.0 - Math.Min(Math.Max(t / SLIDE_S, 0.0), 1.0);
            return (float)(width * left * left * left);
        }

        /// <summary>add_route's answers: FRIENDS on PLAYERS (alone, in a room, or with the social panel's arrow hidden),
        /// the social panel's FRIENDS (a group's leader invites), the TEAM panel (a member, who cannot invite).</summary>
        public const string ROUTE_PLAYERS = "players";
        public const string ROUTE_INVITE = "invite";
        public const string ROUTE_TEAM = "team";

        /// <summary>The dock at the right edge (not as Godot, where ADD and the social panel's arrow were two small marks far from each
        /// other): one plate, DOCK_TOP from the edge's middle, ADD its upper half and the arrow its lower one.</summary>
        public const float DOCK_W = 80f;
        public const float DOCK_TOP = -60f;
        public const float DOCK_HALF = 90f;

        /// <summary>Over it the friends who are online, this many at most: their pictures' side, and how far one stands over the
        /// other.</summary>
        public const int FACES = 3;
        public const float FACE = 54f;
        public const float FACE_STEP = 62f;

        /// <summary>ADD's place, the dock's upper half (Godot: 70 x 70, offsets -84 / -10 / -14 / 60 from the right edge's middle), its
        /// glyph's middle and size (Godot 22 down, 36 px) and its caption's baseline (Godot 60 down, heavy 18, outline 4).</summary>
        public const float ADD_LEFT = -DOCK_W;
        public const float ADD_TOP = DOCK_TOP;
        public const float ADD_RIGHT = 0f;
        public const float ADD_BOTTOM = DOCK_TOP + DOCK_HALF;
        public const float ADD_ICON_Y = 33f;
        public const float ADD_ICON = 36f;
        public const float ADD_CAPTION_Y = 74f;
        public const int ADD_CAPTION_SIZE = 18;
        public const int ADD_CAPTION_OUTLINE = 4;
        public const string ADD_CAPTION = "ADD";

        /// <summary>
        /// chat_strip_width: "CHAT_W, but in the line-up the hero stands further left (HERO_X_GROUP) with his plate and
        /// the voice pill side by side under his feet, so the strip ends short of that pair (half the plate as wide as its
        /// name, the gap, half the pill: VOICE_PLACE_LEFT at least; the hero is 3D: a left camera cutout moves the strip
        /// right, not the hero)." `members`: members stand beside the hero; `plateW` the hero's plate in the row
        /// (fit_size(true).x), `pillW` the voice pill's width, `canvasW` the canvas's width, `safeLeft` the camera
        /// cutout's margin on the left (safe_margins().x).
        /// </summary>
        public static float StripWidth(bool members, float plateW, float pillW, float canvasW, float safeLeft)
        {
            if (!members)
                return CHAT_W;
            float half = Math.Max(VOICE_PLACE_LEFT, (plateW + LineupRules.PILL_GAP + pillW) * 0.5f + 6f);
            float free = LineupRules.HeroX(true) * canvasW - half - safeLeft - 12f;
            return Math.Min(Math.Max((float)Math.Floor(free), MIN_W), CHAT_W);
        }

        /// <summary>A friend's newest message (`words`: its first words) after his name: his own as it is, "YOU: " before one of this
        /// player's.</summary>
        public static string FriendLine(bool mine, string words) => mine ? "YOU: " + words : words;

        /// <summary>In a team (or a custom room) with no line yet (`tag` TEAM or ROOM: LobbyNet.group_title).</summary>
        public static string GroupInvite(string tag) => "TAP TO CHAT WITH YOUR " + tag;

        /// <summary>In a team (or a custom room): its newest line.</summary>
        public static string GroupLine(string who, string words) => who + ": " + words;

        /// <summary>The unread badge's number: mini(n, 9) (none drawn at 0).</summary>
        public static long Badge(long unread) => Math.Min(unread, 9L);

        /// <summary>
        /// add_route: "Where ADD leads. In a group that is not a room (with the social panel's arrow there: online teams
        /// on): "invite" for its leader (the social panel's FRIENDS, where a friend's "+" invites into the free place),
        /// "team" for a member, who cannot invite [...]: the TEAM panel, with the GROUP CODE and COPY to share [...]. Else
        /// "players": FRIENDS on PLAYERS, as alone."
        /// </summary>
        public static string AddRoute(bool grouped, bool inRoom, bool arrowShown, bool leader)
        {
            if (!grouped || inRoom || !arrowShown)
                return ROUTE_PLAYERS;
            return leader ? ROUTE_INVITE : ROUTE_TEAM;
        }

        /// <summary>add_shown: "ADD shows with no TEAM box over its place, and in a group (not a room) only while one of its
        /// places is free: `players` in a group of at most `maxN`."</summary>
        public static bool AddShown(bool sizeBoxOpen, bool grouped, bool inRoom, int players, int maxN)
        {
            if (sizeBoxOpen)
                return false;
            return !grouped || inRoom || players < maxN;
        }
    }
}
