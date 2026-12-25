// The bar that calls a player to his cup, new in Unity (no Godot source; design/CUPS.txt): at the top middle of the lobby and of
// every page over it, only while he must act (the check-in of his cup is open, his match is called): CHECK IN NOW and YOUR MATCH
// in marigold, in the last minute of it in vermilion. One tap does it: the cup's page opens and he is checked in, or at the door
// of his match. One sound and one short buzz when a call comes, once each. No window opens by itself and no line counts down.
// It asks the server for the list of the cups only while he is in one (CupsCall.AskS: every 30 seconds, from the check-in until
// he is out every 5) and once when the game starts; it stands still in between, and nothing is allocated while nothing changes.
// LobbyHooks.BackInLobby puts one into each lobby (CupsHooks.Back). Node names: CupBar, CupBarHead, CupBarSub.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class CupBar
    {
        public const string NAME = "CupBar";
        public const float W = 450f, H = 64f, TOP = 6f;
        public const int BUZZ_MS = 300;
        const long FOLLOW_MS = 500, RETRY_MS = 10000, LONGEST_MS = 60000;
        static readonly Color URGENT = new Color(0.91f, 0.27f, 0.17f);      // vermilion

        // what the server said last, for every lobby of this run (a new lobby comes after each match)
        static List<CupCard> list;
        static bool asking, asked, owed;
        static long askAt, triedAt;
        static string rung = "";
        static int version;

        readonly Lobby lobby;
        readonly UiButton bar;
        readonly Label head, sub;
        VisualElement search;
        CupCall call;
        int drawn = -1;
        bool shown;
        float top = -1f;

        /// <summary>What it says now (Kind None: it is not there).</summary>
        public CupCall Call => call;
        public bool Shown => shown;

        /// <summary>The bar of `lobby` (a second one for the same lobby is the first).</summary>
        public static CupBar Attach(Lobby lobby)
        {
            if (lobby == null)
                return null;
            if (lobby.Q(NAME) is VisualElement old && UiLayout.GetMeta(old, NAME) is CupBar there)
                return there;
            return new CupBar(lobby);
        }

        CupBar(Lobby lobby)
        {
            this.lobby = lobby;
            bar = lobby.DrawnButton(NAME, Draw);
            UiLayout.SetMeta(bar, NAME, this);
            bar.style.position = Position.Absolute;
            bar.style.width = W;
            bar.style.height = H;
            bar.style.left = Length.Percent(50f);
            bar.style.marginLeft = -W / 2f;
            head = Line("CupBarHead", 27, "heavy", 5f);
            sub = Line("CupBarSub", 17, "bold", 37f);
            bar.Pressed += Tap;
            UiLayout.SetVisible(bar, false);
            lobby.Add(bar);
            if (Live(list))
                askAt = 0;                      // (after a match: what was said before it is old)
            bar.schedule.Execute(Follow).Every(FOLLOW_MS);
        }

        Label Line(string node, int size, string font, float y)
        {
            Label l = UiKit.Ellipsis(UiKit.Label("", size, UiKit.INK, font));
            l.name = node;
            l.pickingMode = PickingMode.Ignore;
            l.style.position = Position.Absolute;
            l.style.left = 18f;
            l.style.right = 18f;
            l.style.top = y;
            l.style.unityTextAlign = TextAnchor.UpperCenter;
            bar.Add(l);
            return l;
        }

        static bool Live(List<CupCard> cups)
        {
            for (int i = 0; cups != null && i < cups.Count; i++)
                if (cups[i].Mine && !cups[i].Over)
                    return true;
            return false;
        }

        /// <summary>The list as the server said it just now (the CUPS page's asks count too).</summary>
        public static void Heard(List<CupCard> cups, long now)
        {
            list = cups;
            asked = true;
            version++;
            double s = CupsCall.AskS(cups, now);
            askAt = owed ? 0 : s > 0.0 ? now + (long)(s * 1000.0) : long.MaxValue;
        }

        /// <summary>He signed up: the list is asked for once more, whatever is open by then, in this lobby or in the next one. (An answer
        /// that was on its way before does not count for it.)</summary>
        public static void AskAgain()
        {
            owed = true;
            askAt = 0;
        }

        /// <summary>The cup a match of his own choice would come in the way of (CupsCall.Soon), of the list as it was last heard.</summary>
        public static CupCard Soon(long now) => CupsCall.Soon(list, now);

        public static void ResetForTests()
        {
            list = null;
            asking = asked = owed = false;
            askAt = triedAt = 0;
            rung = "";
            version = 0;
        }

        /// <summary>Twice a second: asks when it is time, and shows what he must do. Allocates nothing else.</summary>
        public void Follow()
        {
            if (bar.panel == null)
                return;
            ICupsLink link = CupsHooks.LinkNow();
            if (!link.On)
            {
                Show(false);
                return;
            }
            long now = link.NowMs;
            CupsPage page = CupsPage.Of(lobby);
            if (!asking && (now >= askAt || (asked && askAt != long.MaxValue && askAt - now > LONGEST_MS)))
                Ask(link);
            if (drawn != version || now >= call.Until)
                Renew(now);
            Show(call.Kind != CupCallKind.None && (page == null || page.Cid != call.Cid) && !Pays(lobby.Dialogs.Modal));
        }

        VisualElement seen;
        bool coins;

        // a page where coins are bought, sent or paid out: the bar is not over it, and comes when it is closed
        bool Pays(VisualElement modal)
        {
            if (!ReferenceEquals(modal, seen))
            {
                seen = modal;
                coins = PopupFrames.IsCoins(modal);
            }
            return coins || CoinsBuy.Paying(modal);
        }

        /// <summary>The list as it was last heard (null: not yet), and a number that changes with it: the lobby's line about the next cup
        /// (LobbyTonight) reads it.</summary>
        internal static List<CupCard> Cups => list;
        internal static int Version => version;

        /// <summary>Asks for the list when the last try is `oldMs` or longer ago: who is in no cup is otherwise asked for once.</summary>
        internal static void Refresh(ICupsLink link, long oldMs)
        {
            long now = link.NowMs;
            if (!asking && (triedAt == 0 || now - triedAt >= oldMs || now < triedAt - LONGEST_MS))
                Ask(link);
        }

        static void Ask(ICupsLink link)
        {
            asking = true;
            owed = false;
            triedAt = link.NowMs;
            link.List(a =>
            {
                asking = false;
                long now = link.NowMs;
                if (a.Ok)
                    Heard(a.List, now);
                else
                    askAt = a.Off ? long.MaxValue : now + RETRY_MS;
            });
        }

        void Renew(long now)
        {
            drawn = version;
            call = CupsCall.Of(list, now);
            if (call.Kind == CupCallKind.None)
                return;
            head.text = call.Head;
            sub.text = call.Sub;
            head.style.color = sub.style.color = call.Urgent && call.Kind != CupCallKind.Back ? UiKit.TEXT : UiKit.INK;
            bar.MarkDirtyRepaint();
            foreach (VisualElement e in bar.Children())
                e.MarkDirtyRepaint();
            if (call.Key == rung || call.Kind == CupCallKind.Back)
                return;
            rung = call.Key;
            if (Services.TryGet<IAudio>(out IAudio audio))
                audio.Play("match_found", -2.0);
            if (Services.TryGet<GameState>(out GameState game) && game.VibrationOn("lobby") && Services.TryGet<IPlatform>(out IPlatform platform) && platform.HasFeature("mobile"))
                platform.Vibrate(BUZZ_MS);
        }

        void Show(bool on)
        {
            if (on != shown)
            {
                shown = on;
                UiLayout.SetVisible(bar, on);
            }
            if (!on)
                return;
            // over a page that opened after it, and under the plate of a search that runs
            VisualElement parent = bar.hierarchy.parent;
            if (parent != null && parent.hierarchy[parent.hierarchy.childCount - 1] != bar)
                bar.BringToFront();
            search = search ?? lobby.Q("SearchTab");
            float y = search != null && UiLayout.IsVisible(search) && search.layout.height > 0f ? TOP + search.layout.height : TOP;
            if (y != top)
                bar.style.top = top = y;
        }

        void Tap()
        {
            if (call.Kind == CupCallKind.None)
                return;
            seen = null;
            if (Pays(lobby.Dialogs.Modal))
            {
                Show(false);                    // (it opened just now: no tap takes it away)
                return;
            }
            string cid = call.Cid;
            if (Services.TryGet<IAudio>(out IAudio audio))
                audio.Play("ui_click");
            CupsPage.Open(lobby, cid, true);
            Show(false);
        }

        static readonly Vector2[] plate = new Vector2[5];

        void Draw(ICanvas2D ci, UiButton b)
        {
            Vector2 s = ci.Size;
            Color fill = call.Urgent && call.Kind != CupCallKind.Back ? URGENT : UiKit.GOLD;
            UiKit.HeroPoints(new Rect(Vector2.zero, s), 12f, plate);
            ci.DrawColoredPolygon(plate, b.IsPressed() ? UiColor.Lightened(fill, 0.12f) : fill);
            ci.DrawRect(new Rect(0f, s.y - 3f, s.x - 12f, 3f), UiColor.WithAlpha(UiKit.INK, 0.35f));
        }
    }
}
