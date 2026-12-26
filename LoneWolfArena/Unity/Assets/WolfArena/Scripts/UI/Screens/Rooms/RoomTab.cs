// The lobby's room tab (RoomTab), ported from scripts/lobby.gd's in_room_now, room_tab_text, _build_room_tab and _follow_room: while
// this phone hosts or sits in a CUSTOM ROOM, a small yellow plate hangs from the top centre of the lobby, as the search tab does
// ("IN ROOM n/m": the players in the room and its places, as the room's page counts them), and leads back to the room's page
// (Lobby.OpenRoomPage) whenever the lobby shows with nothing open over it. The room is the room screens' relay side
// (RoomsHooks.Link: Game.cloud_service()). The lobby holds the tab beside its search tab (Lobby.BuildSearchLayer), places both clear
// of the wallets (Lobby.PlaceTopTabs) and follows it every frame (Lobby.Process).
using System;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    public sealed class RoomTab : UiButton
    {
        /// <summary>_build_room_tab: the tab's width (offset_left -130 .. offset_right 130).</summary>
        public const float TAB_W = 260f;

        static readonly string[] FONT_STATES = { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" };
        static readonly string[] PLATE_STATES = { "normal", "hover", "pressed", "hover_pressed", "focus" };

        bool known;                 // the text below follows these (it is made again only when one changes)
        bool inRoomSeen, codeSeen;
        long countSeen, sizeSeen;
        string tabText = "";

        /// <summary>lobby.gd _build_room_tab: "a small yellow plate hanging from the top centre (as the search tab), with the room's
        /// count; a tap opens the room's page (open_room_page)". Hidden until _follow_room shows it.</summary>
        public RoomTab(Action openRoomPage)
        {
            name = "RoomTab";
            UiLayout.SetVisible(this, false);
            focusable = false;          // focus_mode = FOCUS_NONE
            // PRESET_CENTER_TOP, -TAB_W / 2 .. TAB_W / 2, offset_top 0 .. offset_bottom UI.TOUCH_MIN (Lobby.PlaceTopTabs shifts it)
            UiKit.Anchor(this, 0.5f, 0f, 0.5f, 0f, -TAB_W * 0.5f, 0f, TAB_W * 0.5f, UiKit.TOUCH_MIN);
            AddThemeFontOverride("heavy");
            AddThemeFontSizeOverride(22);
            foreach (string st in FONT_STATES)
                AddThemeColorOverride(st, SearchTab.INK_DARK);
            StyleBox plate = UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.76f), 14, 2, UiKit.ACCENT_EDGE, 10f, new[] { "bl", "br" });
            foreach (string st in PLATE_STATES)
                AddThemeStyleboxOverride(st, plate);
            Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                openRoomPage?.Invoke();
            };
        }

        /// <summary>lobby.gd in_room_now: "Whether this phone hosts a CUSTOM ROOM or sits in one (Cloud.in_room; a host's room open
        /// before its group exists too)."</summary>
        public static bool InRoomNow(IRoomsLink link) => link != null && (link.InRoom() || link.RoomCode.Length != 0);

        /// <summary>lobby.gd room_tab_text: "IN ROOM n/m" (the players in it and its places, as the room's page counts them:
        /// RoomCount), "IN ROOM" before the room's group exists, "" out of a room.</summary>
        public static string RoomTabText(IRoomsLink link)
        {
            if (!InRoomNow(link))
                return "";
            if (!link.InRoom())
                return "IN ROOM";
            return GStr.Format("IN ROOM %d/%d", link.MemberCount(), NetGroup.Cap(link.GroupSize(), true));
        }

        /// <summary>
        /// lobby.gd _follow_room, every frame: the tab shows in a room while the lobby is in view (`lobbyClear`: no popup, page,
        /// panel or window over it, no search tab, START not greyed by a match loading) and follows the room's count. True when it
        /// was shown or hidden now (the top tabs are placed again: keep_tabs_clear's visibility_changed). Allocates nothing while
        /// the room's count stays the same.
        /// </summary>
        public bool Follow(IRoomsLink link, bool lobbyClear)
        {
            bool inRoom = link != null && link.InRoom();
            bool code = link != null && link.RoomCode.Length != 0;
            long count = inRoom ? link.MemberCount() : 0;
            long size = inRoom ? link.GroupSize() : 0;
            if (!known || inRoom != inRoomSeen || code != codeSeen || count != countSeen || size != sizeSeen)
            {
                known = true;
                inRoomSeen = inRoom;
                codeSeen = code;
                countSeen = count;
                sizeSeen = size;
                tabText = RoomTabText(link);
            }
            bool shown = tabText.Length != 0 && lobbyClear;
            bool changed = shown != UiLayout.IsVisible(this);
            if (changed)
                UiLayout.SetVisible(this, shown);
            if (shown && !string.Equals(text, tabText, StringComparison.Ordinal))
                text = tabText;
            return changed;
        }
    }
}
