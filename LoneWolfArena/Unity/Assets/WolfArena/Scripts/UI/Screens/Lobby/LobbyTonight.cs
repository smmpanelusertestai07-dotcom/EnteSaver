// The lobby's line about the next cup, under TODAY (this game's own): when it begins, its name, what it costs and how many are in. A tap
// opens that cup. It is there only while there is one to come (the runtime setting `cups`; the page CUPS says the same); it counts
// nothing down and calls nobody: that is CupBar's, once he is in one. The list is CupBar's too; while the lobby stands open it is asked for
// again every ten minutes.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class LobbyTonight : VisualElement
    {
        public const string NAME = "TonightLine";
        public const float X = LobbyToday.X, Y = LobbyToday.Y + LobbyToday.H + 4f, W = LobbyToday.W, H = 56f;
        public const int FOLLOW_MS = 1000;
        public const long OLD_MS = 600000;
        const float PAD = 13f, EDGE = 3f, APART = 10f;
        const int NAME_FS = 18, NAME_FS_LEAST = 17;

        readonly Lobby lobby;
        CupCard cup;
        int heard = -1;
        long minute = -1;
        bool paid;
        string when = "", price = "", how = "";

        public UiButton Tile { get; }
        /// <summary>The cup it names (null: it is not there).</summary>
        public CupCard Cup => cup;

        public LobbyTonight(Lobby lobby)
        {
            this.lobby = lobby;
            name = NAME;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = X;
            style.top = Y;
            style.width = W;
            style.height = H;
            Tile = lobby.DrawnButton("TonightTile", (ci, b) => Paint(ci));
            UiKit.FullRect(Tile);
            Tile.Pressed += () =>
            {
                if (cup != null)
                    CupsPage.Open(lobby, cup.Cid);
            };
            Add(Tile);
            UiLayout.SetVisible(this, false);
            Follow();
            schedule.Execute(Follow).Every(FOLLOW_MS);
        }

        /// <summary>What there is to say now: looked at again only when a new list has come or a minute is over.</summary>
        public void Follow()
        {
            ICupsLink link = CupsHooks.LinkNow();
            if (!link.On)
            {
                if (cup != null)
                    Say(null, 0);
                heard = -1;
                return;
            }
            CupBar.Refresh(link, OLD_MS);
            long now = link.NowMs;
            if (heard == CupBar.Version && minute == now / 60000 && paid == link.PaidShown)
                return;
            heard = CupBar.Version;
            minute = now / 60000;
            paid = link.PaidShown;
            Say(CupsTonight.Of(CupBar.Cups, now, paid), now);
        }

        void Say(CupCard c, long now)
        {
            cup = c;
            UiLayout.SetVisible(this, c != null);
            if (c == null)
                return;
            when = CupsTonight.When(c, now);
            price = CupsTonight.Price(c);
            how = CupsTonight.In(c);
            lobby.RedrawOf(Tile);
        }

        void Paint(ICanvas2D ci)
        {
            if (cup == null)
                return;
            HudDraw.CutPlate(ci, new Rect(0f, 0f, W, H), 10.0, UiColor.WithAlpha(UiKit.INK, Tile.IsPressed() ? 0.94f : 0.8f));
            ci.DrawRect(new Rect(0f, 10f, EDGE, H - 10f), UiKit.GOLD);
            HudDraw.Text(ci, when, new Vector2(PAD, 18f), 17, UiKit.GOLD, 0, 0, "heavy");
            HudDraw.Text(ci, price, new Vector2(W - PAD, 18f), 17, UiKit.TEXT, 2, 0, "heavy");
            double right = HudDraw.Text(ci, how, new Vector2(W - PAD, 40f), 17, UiKit.ACCENT_LINE, 2, 0, "heavy");
            // (a name too long for its room is one size smaller first, and only then cut)
            double room = W - 2.0 * PAD - right - APART;
            int size = HudDraw.TextWidth(ci, cup.Name, NAME_FS) <= room ? NAME_FS : NAME_FS_LEAST;
            HudDraw.Text(ci, Short(ci, cup.Name, size, room), new Vector2(PAD, 40f), size, UiKit.TEXT, 0, 0, "bold");
        }

        // (a cup's name has at most 24 letters; one made by hand may need a cut)
        static string Short(ICanvas2D ci, string t, int size, double room)
        {
            if (HudDraw.TextWidth(ci, t, size) <= room)
                return t;
            int n = t.Length;
            while (n > 1 && HudDraw.TextWidth(ci, t.Substring(0, n) + "...", size) > room)
                n--;
            return t.Substring(0, n).TrimEnd() + "...";
        }
    }
}
