// The lobby's two doors under each other at the left: CUPS, the tournaments, and ROOMS, a room of one's own for friends. A sign and a word on a
// dark plate as long as the word; a tap opens the page that the mode page opens too, and back leads to the lobby. A small mark stands on CUPS
// while there is something to do there: a sign-up is open, or his own cup begins soon or runs. Without cups ROOMS stands alone. The cups are
// asked for once when the lobby opens and then once a minute while the doors are seen (CupBar hears the same answer).
// Node names: LobbyDoors, DoorCups, DoorRooms.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class LobbyDoors : VisualElement
    {
        public const string ROOMS = "ROOMS";
        /// How often it looks at what the phone knows; how often it asks for the cups, and again after no answer; how long before his own cup
        /// the mark stands.
        public const int FOLLOW_MS = 500;
        public const long ASK_MS = 60000, RETRY_MS = 15000, SOON_MS = 30 * 60000;
        const float OVER = (UiKit.TOUCH_MIN - LobbyPlaces.DOOR_H) * 0.5f;       // (a finger's height round the plate)

        static readonly Color PLATE = new Color(0.03f, 0.027f, 0.04f, 0.6f), HELD = new Color(0.03f, 0.027f, 0.04f, 0.85f);

        // the cups as the server said them last, for each lobby of this run (a new lobby comes after every match)
        static List<CupCard> known;

        readonly Lobby lobby;
        bool cups, stands = true, asking;
        long askAt;

        public UiButton Cups { get; }
        public UiButton Rooms { get; }

        /// <summary>Whether the mark stands on CUPS.</summary>
        public bool Marked { get; private set; }

        public LobbyDoors(Lobby lobby)
        {
            this.lobby = lobby;
            name = "LobbyDoors";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = LobbyPlaces.DOORS_X;
            style.top = LobbyPlaces.DOORS_Y - OVER;
            Cups = Door("DoorCups", "v_trophy", CupsRules.TITLE, UiKit.GOLD, () => CupsPage.Open(lobby));
            Rooms = Door("DoorRooms", "v_friends", ROOMS, UiKit.TEXT, () => lobby.OpenFriends("rooms"));
            Arrange();
            Follow();
            schedule.Execute(Follow).Every(FOLLOW_MS);
        }

        UiButton Door(string node, string icon, string word, Color col, Action go)
        {
            UiButton b = lobby.DrawnButton(node, (ci, btn) => Paint(ci, btn, icon, word, col));
            Lobby.Place(b, 0f, 0f, Mathf.Ceil(LobbyPlaces.DOOR_WORD + UiKit.StringWidth("bold", word, LobbyPlaces.DOOR_SIZE) + LobbyPlaces.DOOR_END), UiKit.TOUCH_MIN);
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                go();
            };
            Add(b);
            return b;
        }

        // ROOMS under CUPS, or in its place
        void Arrange()
        {
            UiLayout.SetVisible(Cups, cups);
            Rooms.style.top = cups ? LobbyPlaces.DOOR_STEP : 0f;
        }

        public static void ResetForTests() => known = null;

        /// <summary>Not while a page, the TEAM box or a search is open, nor in a room (Lobby.Process, every frame).</summary>
        public void Stand(bool stand)
        {
            if (stands == stand)
                return;
            stands = stand;
            UiLayout.SetVisible(this, stand);
            if (stand)
                Follow();
        }

        /// <summary>Twice a second: asks when it is time, and draws CUPS again when its mark comes or goes.</summary>
        public void Follow()
        {
            ICupsLink link = CupsHooks.LinkNow();
            if (link.On != cups)
            {
                cups = !cups;
                Arrange();
            }
            if (cups && stands && !asking && UiTime.TicksMs >= askAt)
                Ask(link);
            bool mark = cups && Mark(known, link.PaidShown, link.NowMs);
            if (mark == Marked)
                return;
            Marked = mark;
            lobby.RedrawOf(Cups);
        }

        void Ask(ICupsLink link)
        {
            asking = true;
            link.List(a =>
            {
                asking = false;
                askAt = UiTime.TicksMs + (a.Ok || a.Off ? ASK_MS : RETRY_MS);
                if (!a.Ok)
                    return;
                known = a.List;
                CupBar.Heard(a.List, link.NowMs);       // (its own next question waits as long)
                Follow();
            });
        }

        /// <summary>Whether he has something to do under CUPS now: a cup he is in begins within SOON_MS or runs, or one that he sees there
        /// takes sign-ups. Allocates nothing.</summary>
        public static bool Mark(List<CupCard> list, bool paid, long now)
        {
            if (list == null)
                return false;
            for (int i = 0; i < list.Count; i++)
            {
                CupCard c = list[i];
                if (c.Over || !(c.Free || paid || c.Me.Length != 0))        // (as the page's own list: CupsPage)
                    continue;
                if (c.Mine ? c.Began || c.Start - now < SOON_MS : string.Equals(c.Phase, CupsRules.SIGN, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        void Paint(ICanvas2D ci, UiButton b, string icon, string word, Color col)
        {
            float w = ci.Size.x, y = ci.Size.y * 0.5f;
            ci.DrawRect(new Rect(0f, OVER, w, LobbyPlaces.DOOR_H), b.IsPressed() ? HELD : PLATE);
            HudDraw.Icon(ci, UiKit.IconTexture(icon), new Vector2(LobbyPlaces.DOOR_ICON_AT, y), new Vector2(LobbyPlaces.DOOR_ICON, LobbyPlaces.DOOR_ICON), col);
            HudDraw.Text(ci, word, new Vector2(LobbyPlaces.DOOR_WORD, y), LobbyPlaces.DOOR_SIZE, col, 0, 0, "bold");
            if (Marked && b == Cups)
                ci.DrawRect(new Rect(w - 5f, OVER - 3f, 8f, 8f), UiKit.AMBER);
        }
    }
}
