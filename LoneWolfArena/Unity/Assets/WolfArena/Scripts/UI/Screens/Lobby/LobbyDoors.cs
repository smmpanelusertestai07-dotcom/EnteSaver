// The lobby's two doors under the TODAY card, this game's own: CUPS, the tournaments, and ROOMS, a room of one's own for friends. One card
// of TODAY's family with a thin line in its middle; a tap opens the page that the mode page opens too, and back leads to the lobby. Under
// CUPS stands when his cup begins, or that one can sign up, or when the next one begins; under ROOMS how many are open. Without cups ROOMS
// has the whole card. The cups are asked for once when the lobby opens and then once a minute while the card is seen (CupBar hears the
// same answer); the rooms are not asked for here: their number is the one a page with the live list showed a moment ago.
// Node names: LobbyDoors, DoorCups, DoorRooms.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class LobbyDoors : VisualElement
    {
        public const float W = LobbyToday.W, H = 60f, GAP = 10f;
        /// Its place under the TODAY card, and in its stead where there is none.
        public const float UNDER = LobbyToday.Y + LobbyToday.H + GAP, ALONE = LobbyToday.Y;
        public const string ROOMS = "ROOMS", WITH_FRIENDS = "FRIENDS", NO_CUP = "NO CUP NOW", OVER = "OVER";
        /// How often it looks at what the phone knows; how often it asks for the cups, and again after no answer; how long the number of
        /// the open rooms is believed after the page that showed it was closed.
        public const int FOLLOW_MS = 500;
        public const long ASK_MS = 60000, RETRY_MS = 15000, SEEN_MS = 60000;
        const float LEFT_W = 162f, CUT = 10f, ICON = 26f, ICON_X = 24f, WORD_X = 45f;
        const long DAY_MS = 86400000;

        static readonly Color CREAM = UiKit.TEXT;
        static readonly Vector2[] leftEdge = { new Vector2(LEFT_W, 0f), new Vector2(CUT, 0f), new Vector2(0f, CUT), new Vector2(0f, H), new Vector2(LEFT_W, H) };
        static readonly Vector2[] rightEdge = { Vector2.zero, new Vector2(W - LEFT_W, 0f), new Vector2(W - LEFT_W, H), new Vector2(0f, H) };

        // the cups as the server said them last, for each lobby of this run (a new lobby comes after every match)
        static List<CupCard> known;
        static int version;

        readonly Lobby lobby;
        bool cups, stands = true, asking, cupLit;
        long askAt, lineAt, countAt, openAt;
        int drawn = -1, open;
        string cupLine = "", roomLine = WITH_FRIENDS;

        public UiButton Cups { get; }
        public UiButton Rooms { get; }

        /// <summary>The second lines as they stand there now (tests).</summary>
        public (string cups, string rooms) Lines => (cupLine, roomLine);

        public LobbyDoors(Lobby lobby)
        {
            this.lobby = lobby;
            name = "LobbyDoors";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = LobbyToday.X;
            style.top = LobbyHooks.Today ? UNDER : ALONE;
            style.width = W;
            style.height = H;
            Cups = Door("DoorCups", PaintCups, () => CupsPage.Open(lobby));
            Rooms = Door("DoorRooms", PaintRooms, () => lobby.OpenFriends("rooms"));
            Arrange();
            Follow();
            schedule.Execute(Follow).Every(FOLLOW_MS);
        }

        UiButton Door(string node, Action<ICanvas2D> paint, Action go)
        {
            UiButton b = lobby.DrawnButton(node, (ci, _) => paint(ci));
            b.style.position = Position.Absolute;
            b.style.top = 0f;
            b.style.height = H;
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                go();
            };
            Add(b);
            return b;
        }

        // CUPS at the left and ROOMS beside it, or ROOMS alone
        void Arrange()
        {
            UiLayout.SetVisible(Cups, cups);
            Cups.style.left = 0f;
            Cups.style.width = LEFT_W;
            Rooms.style.left = cups ? LEFT_W : 0f;
            Rooms.style.width = cups ? W - LEFT_W : W;
            lobby.RedrawOf(Rooms);
        }

        public static void ResetForTests()
        {
            known = null;
            version = 0;
        }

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

        /// <summary>Twice a second: asks when it is time and draws a door again whose line has changed.</summary>
        public void Follow()
        {
            ICupsLink link = CupsHooks.LinkNow();
            long t = UiTime.TicksMs;
            if (link.On != cups)
            {
                cups = !cups;
                Arrange();
            }
            if (cups && stands && !asking && t >= askAt)
                Ask(link);
            if (cups && (drawn != version || t >= lineAt))
            {
                drawn = version;
                lineAt = t + ASK_MS;                // (TODAY and a start that has gone by)
                (string text, bool lit) = CupLine(known, link.PaidShown, link.NowMs);
                if (lit != cupLit || !string.Equals(text, cupLine, StringComparison.Ordinal))
                {
                    (cupLine, cupLit) = (text, lit);
                    lobby.RedrawOf(Cups);
                }
            }
            CountRooms(t);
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
                version++;
                CupBar.Heard(a.List, link.NowMs);       // (its own next question waits as long)
                Follow();
            });
        }

        // The live list is heard only while a page that shows it is open (the mode page, the rooms'): what it said last stands here for a
        // while after.
        void CountRooms(long t)
        {
            VisualElement page = lobby.Dialogs?.Modal;
            if (page != null && UiLayout.HasMeta(page, "rooms_live"))
            {
                if (t < countAt)
                    return;
                countAt = t + 1000;
                IRoomsLink link = RoomsHooks.Link;
                Open(link != null && link.Online ? link.Rooms(t, 0, true).Count : 0);
                openAt = t;
            }
            else if (open > 0 && t - openAt > SEEN_MS)
                Open(0);
        }

        void Open(int n)
        {
            if (open == n)
                return;
            open = n;
            roomLine = n > 0 ? n.ToString(CultureInfo.InvariantCulture) + " OPEN" : WITH_FRIENDS;
            lobby.RedrawOf(Rooms);
        }

        /// <summary>What stands under CUPS, and whether he can sign up now: when his own cup begins (how it stands once it has begun), else
        /// that one has its sign-up open, else when the next one begins. "" while nothing is known yet.</summary>
        public static (string text, bool lit) CupLine(List<CupCard> list, bool paid, long now)
        {
            if (list == null)
                return ("", false);
            CupCard mine = null, next = null;
            bool sign = false;
            foreach (CupCard c in list)
            {
                if (c.Over || !(c.Free || paid || c.Me.Length != 0))        // (as the page's own list: CupsPage)
                    continue;
                if (c.Mine)
                    mine = mine == null || c.Start < mine.Start ? c : mine;
                else if (string.Equals(c.Phase, CupsRules.SIGN, StringComparison.Ordinal))
                    sign = true;
                else if (!c.Began && c.Start > now)
                    next = next == null || c.Start < next.Start ? c : next;
            }
            if (mine != null)
                return (string.Equals(mine.Phase, CupsRules.DONE, StringComparison.Ordinal) ? OVER : mine.Began ? CupsRules.PhaseText(mine) : When(mine.Start, now), false);
            if (sign)
                return (SIGN_UP, true);
            return (next != null ? When(next.Start, now) : NO_CUP, false);
        }

        static readonly string SIGN_UP = CupsRules.PhaseText(new CupCard { Phase = CupsRules.SIGN });

        /// <summary>A start as short as the door is wide: "8:00 PM" today, within a week "SAT 8:00 PM", else "SUN 3 JAN".</summary>
        public static string When(long start, long now)
        {
            if (string.Equals(CupsRules.DayText(start, now), CupsRules.DayText(now, now), StringComparison.Ordinal))
                return CupsRules.TimeText(start);
            string date = CupsRules.DayText(start, start + 10 * DAY_MS);        // ("SAT 26 DEC", never TOMORROW)
            return start > now && start - now < 6 * DAY_MS ? date.Substring(0, 3) + " " + CupsRules.TimeText(start) : date;
        }

        static Color A(Color c, float a) => UiColor.WithAlpha(c, a);

        void PaintCups(ICanvas2D ci)
        {
            HudDraw.CutPlate(ci, new Rect(0f, 0f, LEFT_W, H), CUT, A(UiKit.INK, Cups.IsPressed() ? 0.94f : 0.8f));
            ci.DrawPolyline(leftEdge, A(CREAM, 0.16f), 1f, true);
            Words(ci, "v_trophy", UiKit.TEXT, CupsRules.TITLE, cupLine, cupLit ? UiKit.TEXT : UiKit.TEXT_DIM);
        }

        void PaintRooms(ICanvas2D ci)
        {
            Color plate = A(UiKit.INK, Rooms.IsPressed() ? 0.94f : 0.8f);
            if (cups)
            {
                ci.DrawRect(new Rect(0f, 0f, W - LEFT_W, H), plate);
                ci.DrawPolyline(rightEdge, A(CREAM, 0.16f), 1f, true);
                ci.DrawLine(new Vector2(0.5f, 12f), new Vector2(0.5f, H - 12f), A(CREAM, 0.3f), 1f);
            }
            else
            {
                HudDraw.CutPlate(ci, new Rect(0f, 0f, W, H), CUT, plate);
                HudDraw.CutEdge(ci, new Rect(0f, 0f, W, H), CUT, A(CREAM, 0.16f), 1.0);
            }
            Words(ci, "v_friends", UiKit.TEXT, ROOMS, roomLine, open > 0 ? UiKit.TEXT : A(UiKit.TEXT, 0.75f));
        }

        static void Words(ICanvas2D ci, string icon, Color sign, string word, string line, Color col)
        {
            HudDraw.Icon(ci, UiKit.IconTexture(icon), new Vector2(ICON_X, H * 0.5f), new Vector2(ICON, ICON), sign);
            HudDraw.Text(ci, word, new Vector2(WORD_X, line.Length != 0 ? 21f : H * 0.5f), 22, UiKit.TEXT, 0, 0, "bold");
            if (line.Length != 0)
                HudDraw.Text(ci, line, new Vector2(WORD_X, 42f), 17, col, 0, 0, "heavy");
        }
    }
}
