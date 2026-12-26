// search lane (24 Dec): Assets/WolfArena/Scripts/UI/Screens/Search/WarmUpScene.cs, assembly WolfArena.UI.
// What a warm-up shows over its match (new in Unity: Tools/ported_from/unity_only.txt), in a document of the match's own scene,
// so it goes with it. The match under it is an ordinary one against the bot (Arena, its pause page and its results) that counts
// for nothing (Arena.WarmUp); the search behind it is SearchBehind's, run by the lobby's search side (LobbyOnline) as in the
// lobby. This draws and does, every frame (App/Scenes/ArenaEntry.cs):
//   the line        SEARCHING 0:42 under the score strip (WarmUpLine), SEARCH STOPPED once when it ended without a seat
//   the pause page  the row STOP SEARCHING over QUIT MATCH, while it searches
//   the results     after NEXT_S on one of their pages the next warm-up loads, as PLAY AGAIN loads it, while it searches
//   the seat        OPPONENT FOUND over everything, whatever the player was doing (fighting, down, in the pause page or its
//                   settings, in the results or under their match card): the match stands still, the controls let go, the
//                   count 3, 2, 1, then the match card of the real match, which loads as from the lobby. With the scene on its way
//                   to another one the seat waits for that one: a lobby plays it (LobbyOnline.TakeBack), a warm-up shows this.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Save;

namespace WolfArena.UI
{
    public sealed class WarmUpScene
    {
        /// How long one page of the warm-up's results stays before the next warm-up loads by itself.
        public const double NEXT_S = 8.0;
        public const string FOUND_TEXT = "OPPONENT FOUND";
        public const string READY_TEXT = "THE WARM-UP ENDS. YOUR MATCH STARTS IN";
        public const string STOP_TEXT = "STOP SEARCHING";
        const string NEXT_TEXT = "   NEXT WARM-UP IN ";
        // a longer frame counts as this one for the results' time: a page's first picture on a slow phone, the app back from a call
        const double LONG_FRAME_S = 0.25;
        /// Over the match's own documents (the HUD, the pause page and the results: 0), under a keyboard's.
        public const float SORTING_ORDER = 5f;

        readonly Component entry;
        readonly LobbyOnline online;
        readonly Arena arena;
        readonly MatchScreens screens;
        UIDocument document;
        VisualElement root;
        WarmUpLine line;
        UiButton stop;                   // STOP SEARCHING on the pause page that is open
        SettingsPanel stopOn;
        int pageSeen;                    // the results' page the time below runs for (0: none)
        double nextLeft;
        string nextOf = "";              // the line's words with the next warm-up's time, and what they were made of
        int nextShown = -1;
        string nextText = "";
        VisualElement found;             // OPPONENT FOUND (null: not yet)
        Label number;
        int numberShown;
        double left;
        bool over;                       // the count is over
        Loading card;                    // the real match's card then

        WarmUpScene(Component entry, LobbyOnline online, Arena arena, MatchScreens screens)
        {
            this.entry = entry;
            this.online = online;
            this.arena = arena;
            this.screens = screens;
        }

        static LobbyOnline Online => LobbyHooks.Online as LobbyOnline;

        /// Whether the match the scene builds now is a warm-up (SearchBehind.BeginMatch; asked once, before Arena.Create).
        public static bool Begins() => Online != null && Online.Behind.BeginMatch();

        /// What the warm-up `arena` shows over it (null: the match is none). `entry`: the scene's.
        public static WarmUpScene Over(Component entry, Arena arena, MatchScreens screens) =>
            arena.WarmUp && Online != null ? new WarmUpScene(entry, Online, arena, screens) : null;

        /// OPPONENT FOUND stands over the match: nothing of the match's pages runs any more (their own next match).
        public bool Holds => found != null;

        public WarmUpLine Line => line;
        public UiButton Stop => stop;
        public VisualElement Found => found;
        public Label Number => number;
        public Loading Card => card;

        static Vector2 Canvas() => UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height));

        /// Every frame, before the match's screens (`delta`: real time, the pause page stops the game's). Allocates nothing but
        /// for a new second's words.
        public void Process(double delta)
        {
            if (card != null)
            {
                card.Process(delta);
                return;
            }
            if (found != null)
            {
                Count(delta);
                return;
            }
            SearchBehind b = online.Behind;
            if (b.State == BehindState.Found && !online.OnItsWay())
            {
                ShowFound(b);
                return;
            }
            StopRow(b);
            string next = Next(b, delta);
            Say(b, next, delta);
        }

        VisualElement Root()
        {
            if (document == null)
            {
                document = UiRoot.Create(entry, null, "WarmUp");
                document.sortingOrder = SORTING_ORDER;
                root = document.rootVisualElement;
                root.pickingMode = PickingMode.Ignore;       // (the match under it takes the fingers)
                line = new WarmUpLine();
                root.Add(line);
            }
            return root;
        }

        // ------------------------------------------------------------------------------------- the line

        // (over the HUD editor nothing: the whole screen is the player's own layout there)
        void Say(SearchBehind b, string next, double delta)
        {
            string text = next.Length != 0 ? next : screens.PauseOpen && screens.Menu.Editor != null ? "" : b.Line;
            if (text.Length == 0 && line == null)
                return;
            Root();
            line.Say(text);
            if (text.Length == 0)
                return;
            line.Place(Canvas(), Services.TryGet<GameState>(out var game) ? game.HudLayout : null, Covered());
            b.LineSeen(delta);
        }

        // whether a page covers the match (the pause page, the results: they hide its HUD)
        bool Covered() => screens.PauseOpen || screens.ResultsView != null;

        // ------------------------------------------------------------------------------------- the pause page

        // the row on the pause page that is open, while it searches
        void StopRow(SearchBehind b)
        {
            SettingsPanel page = screens.PauseOpen ? screens.Menu.Settings : null;
            if (page != stopOn)
            {
                stop = null;
                stopOn = page;
                if (page != null && b.Searching)
                    stop = AddStopRow(page, b.Stop);
            }
            if (stop != null)
                UiLayout.SetVisible(stop, b.Searching);
        }

        /// STOP SEARCHING on the pause page `page`, over its QUIT MATCH (PauseMenu.OpenSettings: at -146 from the page's foot,
        /// UiKit.TOUCH_MIN high).
        public static UiButton AddStopRow(SettingsPanel page, Action tap)
        {
            var row = UiKit.Button(STOP_TEXT, 17, "dark", new Vector2(SettingsPanel.MENU_W - 48f, UiKit.TOUCH_MIN));
            row.name = "StopSearching";
            float foot = -146f - UiKit.TOUCH_MIN - 8f;
            UiKit.Anchor(row, 0f, 1f, 0f, 1f, 24f, foot - UiKit.TOUCH_MIN, SettingsPanel.MENU_W - 24f, foot);
            row.Pressed += tap;
            page.Add(row);
            return row;
        }

        // ------------------------------------------------------------------------------------- the results

        // the next warm-up, NEXT_S after one of the results' pages came: the line's words until then ("": no results, or no
        // search any more: then PLAY AGAIN and LOBBY are the player's, as after every match)
        string Next(SearchBehind b, double delta)
        {
            ResultsScreen results = screens.ResultsView;
            UiButton again = results?.PlayAgainButton;
            if (again == null || again.Disabled || !b.Searching || online.OnItsWay())       // (LOBBY was tapped: that way stays)
            {
                pageSeen = 0;
                return "";
            }
            if (results.Page != pageSeen)
            {
                pageSeen = results.Page;
                nextLeft = NEXT_S;
            }
            nextLeft -= Math.Min(delta, LONG_FRAME_S);
            if (nextLeft <= 0.0)
            {
                again.EmitPressed();
                return "";
            }
            int s = (int)Math.Ceiling(nextLeft);
            if (s != nextShown || !ReferenceEquals(nextOf, b.Line))
            {
                nextShown = s;
                nextOf = b.Line;
                nextText = nextOf + NEXT_TEXT + GV.Str((long)s);
            }
            return nextText;
        }

        // ------------------------------------------------------------------------------------- the seat

        void ShowFound(SearchBehind b)
        {
            arena.StandStill();
            if (arena.Hud != null)
                PauseMenu.ShowHud?.Invoke(arena.Hud, false);
            Root();
            line.Say("");
            found = FoundPage(b.Seat != null && Services.TryGet<GameState>(out var game) ? game.CleanName(b.Seat.Vs) : "", out number);
            left = SearchBehind.COUNT_S;
            numberShown = (int)Math.Ceiling(left);
            number.text = GV.Str((long)numberShown);
            root.Add(found);
            UiKit.Play("match_found", LobbyOnline.FOUND_DB);
        }

        /// OPPONENT FOUND in the middle of a darkened screen, who it is (`vs`; "": not known), and the count's `number` under it.
        public static VisualElement FoundPage(string vs, out Label number)
        {
            var page = new VisualElement { name = "OpponentFound" };
            UiKit.FullRect(page);
            page.pickingMode = PickingMode.Position;        // (every finger ends here)
            var shade = new UiColorRect { Color = new Color(0f, 0f, 0f, 0.72f) };
            UiKit.FullRect(shade);
            shade.pickingMode = PickingMode.Ignore;
            page.Add(shade);
            var col = new UiBox(true) { name = "FoundColumn", pickingMode = PickingMode.Ignore };
            col.Alignment = UiBox.AlignmentMode.Center;
            col.Separation = 2;
            UiKit.FullRect(col);
            page.Add(col);
            col.AddChild(Centred(UiKit.Shadowed(UiKit.Label(FOUND_TEXT, 64, UiKit.ACCENT_LINE, "heavy")), "FoundTitle"));
            if (vs.Length != 0)
                col.AddChild(Centred(UiKit.Shadowed(UiKit.Label("VS " + vs, 30, UiKit.TEXT, "heavy")), "FoundVs"));
            col.AddChild(UiKit.Spacer(18f));
            col.AddChild(Centred(UiKit.Shadowed(UiKit.Label(READY_TEXT, 19, UiKit.TEXT_DIM, "bold")), "FoundReady"));
            number = Centred(UiKit.Shadowed(UiKit.Label("3", 120, UiKit.AMBER, "title")), "FoundCount");
            col.AddChild(number);
            return page;
        }

        static Label Centred(Label l, string name)
        {
            l.name = name;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            return l;
        }

        void Count(double delta)
        {
            if (over)
                return;
            left -= delta;
            int n = (int)Math.Ceiling(left);
            if (n > 0)
            {
                if (n == numberShown)
                    return;
                numberShown = n;
                number.text = GV.Str((long)n);
                UiKit.Play("countdown_beep", -4.0);
                return;
            }
            over = true;
            if (online.PlaySeat())
                card = Loading.StartMatch(root, Canvas());
            else if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoLobby();                           // (no seat to play any more: the lobby)
        }
    }
}
