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
        /// <summary>CHAT_W: "The chat strip's full width" (Godot: 470).</summary>
        public const float CHAT_W = 390f;

        /// <summary>VOICE_PLACE_LEFT: "the room it leaves in the line-up for the voice's mic / speaker pill beside the
        /// hero's plate under his feet (half the pill's width and a gap)" at least.</summary>
        public const float VOICE_PLACE_LEFT = 66f;

        /// <summary>chat_strip_width's narrowest strip (clampf(..., 180, CHAT_W)).</summary>
        public const float MIN_W = 180f;

        /// <summary>The strip's left edge and its button's lower edge over the screen's foot (Godot: 12, and 8 px over the bar); its sign's
        /// place in it (Godot: 52 x 44), where the line begins and how much narrower than the strip it is.</summary>
        public const float LEFT = 8f;
        public const float FOOT = 75f;
        public const float ICON_W = 50f;
        public const float ICON_H = 36f;
        public const float TICKER_X = 70f;
        public const float TICKER_TRIM = 74f;

        /// <summary>_process's _chat_t: the ticker follows the newest message twice a second.</summary>
        public const double REFRESH_S = 0.5;

        /// <summary>NetChat.first_words(text, 40): a message's first words on the ticker.</summary>
        public const int FIRST_WORDS = 40;

        /// <summary>add_route's answers: FRIENDS on PLAYERS (alone, in a room, or with the social panel's arrow hidden),
        /// the social panel's FRIENDS (a group's leader invites), the TEAM panel (a member, who cannot invite).</summary>
        public const string ROUTE_PLAYERS = "players";
        public const string ROUTE_INVITE = "invite";
        public const string ROUTE_TEAM = "team";

        /// <summary>ADD's glyph (its middle, its size) and its caption (its middle, its size) in its place at the right edge (Godot: 22 down,
        /// 36 px; 60 down, heavy 18).</summary>
        public const float ADD_ICON_Y = 26f;
        public const float ADD_ICON = 26f;
        public const float ADD_CAPTION_Y = 52f;
        public const int ADD_CAPTION_SIZE = 18;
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

        /// <summary>The line of a friend's newest message (`words`: its first words), or of one this player sent him.</summary>
        public static string FriendLine(bool mine, string name, string words) => "[FRIEND] " + (mine ? "YOU" : name) + ": " + words;

        /// <summary>The line of the newest message in a team (or a custom room), `tag` TEAM or ROOM (LobbyNet.group_title).</summary>
        public static string GroupLine(string tag, string who, string words) => "[" + tag + "] " + who + ": " + words;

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
