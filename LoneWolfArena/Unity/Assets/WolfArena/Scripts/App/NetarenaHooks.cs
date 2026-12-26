// netarena lane: Assets/WolfArena/Scripts/App/NetarenaHooks.cs, assembly WolfArena.App.
// What the online match (Game/Online) gets from the app: the player's controls (MatchControls, the HUD's IPlayerControls
// at player.gd's input rules), the match's view for the HUD and the effects (OnlineArenaView), the match's HUD bound to
// both when there is one (NewHud, else the arena's ArenaEntry.NewHud: the HUD lane's HUD, as team_arena_net.gd keeps
// arena.gd's HUD.new()), and the screens over the match (OnlineScreens: flow's PauseMenu, as arena.gd's pause_layer holds
// it online, hiding the match's HUD while it is open: pause_menu.gd _hide_match_hud). TeamArenaNetEntry calls Attach
// once, in its Start, after its own OnlineControls (one line, append-only). The match's effects are warmed up once as it
// is attached (arena.gd _ready's Effects.warm_up(self), which team_arena_net.gd keeps: Arena.WarmUpEffects).
// QUIT MATCH (PauseMenu: the record first, arena.gd record_left, then out) leaves the room (OnlineMatch.Quit, also while
// the line is lost) and the scene at once, as pause_menu.gd _quit_now does (Game.goto_lobby): game.gd's team_match
// cleared, then the lobby when its scene is in the build, else the 1 vs 1 arena (TeamArenaNetEntry's own way back).
// THE END (OnlineEnd: the way back of a lost line, the end's words, records and results; it holds OnlineMatch's Done, so
// the scene stays for them): its way back to the lobby is the same way out; the results (OnlineScreens.ShowResults:
// flow's ResultsScreen with the match view's rows) go to the lobby the same way: LOBBY, and PLAY AGAIN on a new ticket
// (OnlineRematch: the old room left), whose search is the lobby's own START, pressed for the player as soon as that lobby is up
// (NetarenaAgain below; for a group its leader's, unity/sp-start: MatchmakeHooks.AgainTogether). A QUICK MATCH that was never
// played (the opponent left before the first fight, nobody came) is searched again the same way (SearchesAgain). Only a rematch,
// whose seat is there already, goes from the results into the match's scene again. The HUD's RECONNECTING... is OnlineMatch.Rejoining
// (OnlineNetView.Rejoin).
// The match's session for the HUD (OnlineNetView, Game.session's IHudNetLink: the ping, the friends' requests, the talk)
// is one for the app: registered where the HUD looks it up the first time a match is attached, then pointed at each match
// attached (with the match's scene gone it is no session). The match's talk (OnlineTalk: the relay match room keyed by
// the seat's server room; [sp-talk] its room the game's Cloud, CloudTalkRoom, which App's TalkHooks registers) goes on
// the match too: the session's talk, the ids it hears on the seats as the match's PlayerIdOf; the way out leaves it
// first (arena.gd leave_session). The fighters' bodies
// (OnlineFighters: the chars lane's CharacterModel for every fighter, the player's own too, in the ROSTER's outfits; the
// victory pose; MatchSession's capsules only without the character's GLB) go on the match too.
// Android back (Escape) on the match's scene is Back (TeamArenaNetEntry.Update calls it): arena.gd _notification's
// NOTIFICATION_WM_GO_BACK_REQUEST, the pause menu in the match (OnlineArenaView.GoBack; an open one takes it itself, and
// its QUIT MATCH asks first: PauseMenu), also while the line is lost and the way back is open; out before the match (the
// search, the socket under way); nothing once it is over for good, where the results take it (OnlineScreens:
// results_screen.gd's back, page 2 to page 1, then the lobby) and the scene goes back on its own.
// THE COVER over the join (OnlineCurtain, pmatch lane): plain, dark, LOADING..., over the HUD too, in the scene's first picture
// already and until the match can be seen; drawn by OnlineScreens.Cover, which hides the HUD as the pause menu does (so no
// finger on the cover walks, or picks a gun behind it: OnlineArenaView.Covered). A page over the match (Back's pause menu)
// takes it away first (OnlineScreens.Uncover). A scene that has to search for a seat itself (none was handed to it) does it under
// the same cover, with the lobby's own search tab on it: MATCHING..., the time, the X (out, as Back is).
// sp-net: a match rejoined after the app was closed (OnlineMatch.Resumed) counts in the match's view as it did (its saved
// note: OnlineArenaView.Resume), and the view's note goes with the seat on disk (OnlineMatch.NoteSeat). The lobby's way
// back to it is NetarenaRejoin below (lobby_friends.gd _show_rejoin: REJOINING MATCH... with LEAVE MATCH).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Net;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App
{
    /// The netarena lane's hooks into the app (see the file's head).
    public static class NetarenaHooks
    {
        /// The online match's HUD under the scene's entry (null: none, the stand-in controls stay on). Unset (the game),
        /// the arena's (ArenaEntry.NewHud: the HUD lane's HUD, the one Godot's team_arena_net.gd keeps from arena.gd);
        /// tests set their own.
        public static Func<Transform, IHud> NewHud { get; set; }

        /// The online match's session for the HUD (made on the first Attach; see the file's head).
        public static OnlineNetView Net { get; private set; }

        /// What Android back does on the match's scene (BackOf).
        public enum BackWay : byte
        {
            Nothing = 0,
            Pause = 1,          // the pause menu (OnlineArenaView.GoBack)
            Leave = 2,          // out of the match (OnlineMatch.Quit)
        }

        /// Back's rule (the file's head): in the match (Playing; Over while the line is lost and the way back is open)
        /// the pause menu, or out when there is none to open; before it (the search, the socket under way) out; nothing
        /// before it began or once it is over for good.
        public static BackWay BackOf(OnlineMatchState state, bool overForGood, bool hasPause)
        {
            switch (state)
            {
                case OnlineMatchState.Searching:
                case OnlineMatchState.Joining:
                    return BackWay.Leave;
                case OnlineMatchState.Playing:
                    return hasPause ? BackWay.Pause : BackWay.Leave;
                case OnlineMatchState.Over:
                    return overForGood ? BackWay.Nothing : hasPause ? BackWay.Pause : BackWay.Leave;
                default:
                    return BackWay.Nothing;
            }
        }

        /// Android back (Escape) on the scene of `match`, whose view (Attach's) is `arena`: BackOf's way.
        public static void Back(OnlineMatch match, OnlineArenaView arena)
        {
            if (match == null)
                return;
            switch (BackOf(match.State, match.OverForGood, arena != null && arena.Screens != null))
            {
                case BackWay.Pause:
                    arena.GoBack();
                    break;
                case BackWay.Leave:
                    match.Quit();
                    break;
            }
        }

        /// What goes with the match on now: the cup's whose page it was started from, or the entry of the paid room it is bound to.
        public static MatchStake Stake() => CupsHooks.Played.Length != 0 ? MatchStake.Cup
            : Services.TryGet(out ServerApi api) && api.PaidMatchNow() ? MatchStake.Entry : MatchStake.None;

        /// The room has gone past its lobby: who leaves it from there on has lost.
        public static bool Begun(MatchView view) => view != null && view.HasRound && view.Phase != MatchPhase.Lobby;

        /// A mate of his is still in the match: his team plays on when he leaves.
        public static bool Mates(MatchView view)
        {
            for (int i = 0; view != null && i < view.RosterCount; i++)
            {
                ref readonly MatchRosterPlayer p = ref view.Player(i);
                if (view.IsMate(p.Slot) && (p.Flags & RosterFlags.Left) == 0)
                    return true;
            }
            return false;
        }

        /// The controls, the match's view, its HUD and the pause menu on the online match `match` that `entry` plays on
        /// `map`, seen through `view`. `stand` is the stand-in controls (OnlineControls): the switch of MatchControls, and
        /// muted once a HUD drives the player. Returns the match's view (null without a match). `through` (the big map's: BayNetEntry)
        /// is given the HUD just made (null: none) and the view before they are bound, and gives what the view speaks to in its place.
        public static OnlineArenaView Attach(Component entry, OnlineMatch match, OnlineControls stand, Camera view, IMapBuilder map,
            Func<IHud, OnlineArenaView, IHud> through = null)
        {
            if (entry == null || match == null)
                return null;
            GameObject go = match.gameObject;
            var controls = go.AddComponent<MatchControls>();
            controls.Switch = stand;
            controls.ViewCamera = view;
            controls.Session = match.Session;
            var arena = go.AddComponent<OnlineArenaView>();
            arena.Session = match.Session;
            arena.Controls = controls;
            arena.Map = map;
            if (Services.TryGet(out GameState game))
                arena.ModeId = GV.Str(game.TeamMatch.Get("mode_id", ""));
            arena.Resume(match.Resumed);         // sp-net: a match rejoined after the app was closed counts as it did
            if (match.Resumed != null && GV.Truthy(match.Resumed.Ask.Get("cup", false)))
                CupsHooks.Played = CupsHooks.FOUND;     // (it was a cup's: so are its question, its end and the way back)
            arena.NoteMatch = match.NoteSeat;    // (cloud.gd note_match: the match's note kept with its seat on disk)
            arena.MatchRecorded = match.MatchRecorded;  // (cloud.gd match_recorded: the seat's file goes with the record)
            controls.Arena = arena;
            var end = go.AddComponent<OnlineEnd>();
            end.Match = match;
            end.Arena = arena;
            end.Back = () =>
            {
                if (SearchesAgain(end))
                    SearchAgain(match);
                Out(end);
            };
            end.NobodyComes = () => NobodyComes(match);
            end.Stake = Stake;                   // (a cup's match, a paid room's: the game's server settles it)
            match.HoldEnd();                     // (OnlineEnd tells the end: the scene stays for the results)
            var rematch = new OnlineRematch(match);
            var screens = go.AddComponent<OnlineScreens>();
            screens.Entry = entry;
            screens.State = () => new PauseMenu.QuitState(arena.Mode, arena.Online, arena.Practice, arena.Counted,
                PauseMenu.StakeOf(Stake(), Begun(arena.View)), Mates(arena.View));
            screens.RecordLeft = arena.RecordLeft;
            screens.Leave = () => Out(end);
            screens.Scoreboard = arena.ScoreboardRows;
            screens.Rematch = rematch;
            screens.StartRematch = () => Next(end, screens);   // (the search side handed the new seat: the scene plays it)
            screens.PlayAgain = () =>
            {
                if (rematch.Together)
                    MatchmakeHooks.AgainTogether();    // (unity/sp-start: the group back to its lobby, its leader's START again)
                else
                    NetarenaAgain.Ask(match.Mode);     // (alone: the lobby too, its own START for what was played)
                Out(end);
            };
            screens.GoLobby = () => Out(end);
            screens.Hud = () => arena.Hud;
            screens.Match = match;
            arena.Screens = screens;
            Net ??= new OnlineNetView();
            Net.Arena = arena;
            Net.Rejoin = () => match != null && match.Rejoining;
            if (!Services.TryGet(out IHudNetLink link) || !ReferenceEquals(link, Net))
                Services.Register<IHudNetLink>(Net);
            var talk = go.AddComponent<OnlineTalk>();
            talk.Arena = arena;
            talk.Net = Net;
            if (through == null)
                talk.ServerRoom = () => SeatRoom(match);     // (on the big map nobody talks: each is alone, and its room would hold twenty)
            arena.PlayerIdOf = talk.IdOf;
            arena.RoomId = () => SeatRoom(match);
            rematch.IdOf = talk.IdOf;
            rematch.RoomId = () => SeatRoom(match);
            Net.Talk = talk;
            var bodies = go.AddComponent<OnlineFighters>();
            bodies.Arena = arena;
            controls.Bodies = bodies;            // (his emotes on his figure, told to the others; theirs on theirs)
            controls.Tell = talk.SendEmote;
            talk.EmoteSeen += bodies.PlayEmote;
            IHud hud = (NewHud ?? ArenaEntry.NewHud)?.Invoke(entry.transform);
            if (through != null)
                hud = through(hud, arena);
            if (hud != null)
            {
                arena.BindHud(hud);
                arena.CounterCame = () => HudShop.Attach(hud as HUD, arena);     // (GUN COUNTER's page: Arena.Shop.cs)
                if (stand != null)
                    stand.Session = null;        // (the HUD's touch controls drive the player now; the switch stays on)
            }
            arena.Bind();
            Arena.WarmUpEffects?.Invoke(arena);  // sp-fixnow: Effects.warm_up(self) (team_arena_net.gd keeps arena.gd _ready's)
            var curtain = go.AddComponent<OnlineCurtain>();
            curtain.Match = match;
            curtain.Fighters = bodies;
            curtain.End = end;
            curtain.Show = cover =>
            {
                screens.Cover(cover);
                arena.Covered = screens.CoverView != null;
            };
            screens.Uncover = curtain.Drop;
            screens.Reached = () => curtain.Reached;
            curtain.Step(0);                     // (over the scene's first picture already, above the HUD just made)
            return arena;
        }

        /// What the lobby's notice says after its own words when it searches again.
        public const string AGAIN_TEXT = " Searching again.";

        // a QUICK MATCH of this phone, from its lobby or from a warm-up (LobbyOnline.QuickSeat)
        static bool IsQuickMatch(OnlineMatch match) => match != null && match.Search != null && MatchmakeHooks.Online != null
            && ReferenceEquals(match.Search, MatchmakeHooks.Online.QuickSeat);

        /// Whether the lobby after this end searches again by itself (new in Unity: Tools/ported_from/unity_only.txt): a QUICK
        /// MATCH of this phone that was never played: the other side left before the first fight, or the room called the match off
        /// uncounted (nobody came).
        public static bool SearchesAgain(OnlineEnd end) => end != null && IsQuickMatch(end.Match)
            && (end.Kind == OnlineEndKind.OtherLeft || (end.Kind == OnlineEndKind.CalledOff && end.Arena != null && !end.Arena.Counted));

        /// Whether this phone's own QUICK MATCH can never begin though its room still waits for its players: the only other one has
        /// left it for good (ROSTER). The room calls such a match off a minute after it was made; the phone goes back at once.
        /// Allocates nothing (every frame until the match ends).
        public static bool NobodyComes(OnlineMatch match)
        {
            MatchView v = match != null && match.Session != null && match.Session.Client != null ? match.Session.Client.View : null;
            if (v == null || !v.HasWelcome || !v.HasRound || v.Phase != MatchPhase.Lobby || !IsQuickMatch(match))
                return false;
            int left = 0;
            for (int i = 0; i < v.RosterCount; i++)
            {
                ref readonly MatchRosterPlayer p = ref v.Player(i);
                if (p.Slot == v.Slot)
                    continue;
                if ((p.Flags & RosterFlags.Left) == 0)
                    return false;
                left++;
            }
            return left > 0;
        }

        static void SearchAgain(OnlineMatch match)
        {
            NetarenaAgain.Ask(match.Mode);
            List<object> said = OnlineEnd.MatchNotice;
            if (said != null && said.Count == 2)
                OnlineEnd.MatchNotice = new List<object> { said[0], GV.Str(said[1]) + AGAIN_TEXT };
        }

        // the way out of the match's scene (QUIT MATCH, a match called off, the results' LOBBY): the room left, then game.gd
        // goto_lobby (team_match cleared as a lobby opens)
        static void Out(OnlineEnd end)
        {
            LeaveMatch(end);
            if (!Services.TryGet(out ISceneFlow flow))
                return;
            if (Services.TryGet(out GameState game))
                game.TeamMatch = new GDict();
            if (SceneEntry.EntryFor(SceneNames.Lobby) != null)
                flow.GotoLobby();
            else
                flow.GotoArena();
        }

        // the way on to a rematch's match (its seat is there), team_match kept: the room left, then the match card over the results,
        // which goes on to goto_arena (Loading.start_match)
        static void Next(OnlineEnd end, OnlineScreens screens)
        {
            LeaveMatch(end);
            screens.LoadMatch();
        }

        // out of the match for good: its talk room, its room on the match server
        static void LeaveMatch(OnlineEnd end)
        {
            OnlineMatch match = end != null ? end.Match : null;
            if (end != null)
                end.Leaving = true;
            if (end != null && end.Arena != null)
                end.Arena.Hush();                // (no sting over the lobby that loads)
            OnlineTalk talk = match != null ? match.GetComponent<OnlineTalk>() : null;
            if (talk != null)
                talk.Leave();                    // (arena.gd leave_session: out of the talk room for good)
            if (match != null)
                match.Quit();
        }

        // the server match's room id, the seat's ("" no seat yet): the talk room's key (OnlineTalk), the match a report names
        static string SeatRoom(OnlineMatch match)
        {
            MatchSeat seat = match != null && match.Search != null ? match.Search.Seat : null;
            return seat != null ? seat.Room ?? "" : "";
        }
    }

    /// <summary>
    /// arena.gd's pause_layer over an online match (IMatchScreens): flow's PauseMenu in a UI document of the scene's entry
    /// (made on first use), run each frame on unscaled time, with the match's own QUIT MATCH question, record and way out.
    /// Nothing stands still while it is open (the online rule: the tree is never paused). The results over the match:
    /// flow's ResultsScreen set up with the match's result and no Arena behind it (ResultsScreen.Setup(result, null,
    /// canvas)), the match view's rows (Scoreboard), PLAY AGAIN on a new ticket (Rematch: ResultsScreen.TakeServerRematch),
    /// the lobby (GoLobby); Android back reaches it (Back). And the cover over the match until it can be seen, or while the scene
    /// searches for one itself (Cover: OnlineCurtain's), under both.
    /// </summary>
    public sealed class OnlineScreens : MonoBehaviour, IMatchScreens
    {
        /// The cover's name, its words' name and its words: the join's (the boot screen's: UI's Loading) and the scene's own
        /// search's (the lobby's plate in START's place).
        public const string COVER = "MatchCover";
        public const string COVER_WORDS = "MatchCoverWords";
        public const string COVER_LOADING = "LOADING...";
        public const string COVER_MATCHING = "MATCHING...";
        /// The cover's picture while the scene searches itself: the match card's (DarkPicture).
        public const string COVER_ART = "MatchCoverArt";
        /// The cover's colour under it: the side tabs' near-black, with nothing of the match through it.
        public static readonly Color COVER_COLOR = new Color(UiKit.TAB_DARK.r, UiKit.TAB_DARK.g, UiKit.TAB_DARK.b, 1f);

        /// The scene's entry the UI document goes under.
        public Component Entry;
        /// The match (its own search, under the cover); none: no search to show.
        public OnlineMatch Match;
        /// The pause menu's question about the match (mode, online, practice, counted).
        public Func<PauseMenu.QuitState> State;
        /// QUIT MATCH's record (OnlineArenaView.RecordLeft).
        public Action RecordLeft;
        /// QUIT MATCH's way out, after the record.
        public Action Leave;
        /// The results' tables (OnlineArenaView.ScoreboardRows).
        public Func<IReadOnlyList<GDict>> Scoreboard;
        /// The results' REMATCH and PLAY AGAIN (OnlineRematch), its group's caption (PLAY AGAIN TOGETHER:
        /// OnlineRematch.Together) and its way (the next match's search); none: the results' own.
        public IMatchRematch Rematch;
        public Action PlayAgain;
        /// The way into a rematch's match once its seat is there (ResultsScreen.StartRematch).
        public Action StartRematch;
        /// The results' LOBBY (and Android back on their first page); none: the results' own (the scene flow's lobby).
        public Action GoLobby;
        /// The match's HUD (OnlineArenaView.Hud), which the pause menu hides while it is open and the results for good
        /// (_hide_match_hud in pause_menu.gd and results_screen.gd: PauseMenu.MatchHud, ResultsScreen.MatchHud); none:
        /// nothing to hide.
        public Func<IHud> Hud;
        /// The cover's end (OnlineCurtain.Drop), asked for before a page opens over the match: none opens under the cover, and the
        /// menu, which shows the HUD again as it found it, never finds it hidden; none: nothing covers.
        public Action Uncover;
        /// How far the join is (OnlineCurtain.Reached), for the percent on the cover; none: it stands.
        public Func<int> Reached;

        UIDocument document;
        PauseMenu menu;
        Action menuClosed;
        ResultsScreen results;
        VisualElement cover;
        double coverAt;                         // when it came, in s since the app's start
        readonly CoverFade leaving = new CoverFade();
        Loading coverPage;                      // the join's cover: the match card's page (null while the scene searches itself)
        Label coverWords;                       // the search's (null: the page has its own)
        SearchTab search;                       // on the cover while the scene searches itself

        /// The pause menu (null when none is open).
        public PauseMenu Menu => menu;

        /// The results over the match (null before they open).
        public ResultsScreen ResultsView => results;

        public bool PauseOpen => menu != null && !menu.IsClosing;

        VisualElement Root()
        {
            if (document == null)
                document = UiRoot.Create(Entry != null ? Entry : this, null, "MatchScreens");
            return document.rootVisualElement;
        }

        static Vector2 Canvas() => UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height));

        /// The cover over the match (null: none).
        public VisualElement CoverView => cover;

        /// Puts the cover over the match and its HUD, changes what it says, or takes it away (OnlineCurtain.Show). The HUD is hidden
        /// meanwhile, as the pause menu hides it: it takes the screen's fingers itself, under any page (UI.Hud's TouchRouter).
        public void Cover(OnlineCover what)
        {
            if (what == OnlineCover.None)
            {
                if (cover == null)
                    return;
                EndSearch();
                leaving.Begin(cover);               // (touches pass through it from now on)
                Debug.Log(Loading.WayLine(coverAt, -1.0, Time.realtimeSinceStartupAsDouble));
                cover = null;
                coverPage = null;
                coverWords = null;
                ShowHud(true);
                return;
            }
            if (!Services.TryGet(out IUiFonts _))
                return;                         // (without the app's start, a test's, nothing is drawn: as the HUD)
            bool searching = what == OnlineCover.Search;
            if (cover == null)
                MakeCover(searching);
            if (coverWords != null)
                coverWords.text = searching ? COVER_MATCHING : COVER_LOADING;
            if (!searching)
                EndSearch();
            else if (search == null)
                BeginSearch();
        }

        // The match card (Loading.StartMatch) went with the scene it lay over. The same page stands here again (Loading.StartCover), so
        // that the player sees one loading page until the match: the same lesson, tip and words, and a percent that goes on with what
        // has come (Reached). The card's pictures are kept: nothing is loaded for it in the scene's first frame. (A match gone back
        // to after the app was opened again had no card: the page is read and its picture made here then, once.) While the scene
        // searches itself there is no match to tell of: the page's picture under the same dark, MATCHING... and the lobby's tab,
        // and with the seat LOADING... in its place.
        void MakeCover(bool searching)
        {
            var c = new UiColorRect { name = COVER, Color = COVER_COLOR };
            UiKit.FullRect(c);                  // (it takes every tap: nothing under it may be pressed)
            if (searching)
                DarkPicture(c);
            else
                coverPage = Loading.StartCover(c, Canvas());
            cover = c;
            coverAt = Time.realtimeSinceStartupAsDouble;
            Root().Insert(0, c);
            ShowHud(false);
        }

        void DarkPicture(UiColorRect c)
        {
            Texture2D art = Loading.BlurredArt();
            if (art != null)
            {
                UiTextureRect picture = UiKit.Cover(art);
                picture.name = COVER_ART;
                c.Add(picture);
                UiTextureRect edges = UiKit.GradientRect(new[]
                {
                    (0f, new Color(0f, 0f, 0f, 0.72f)), (0.14f, new Color(0f, 0f, 0f, 0f)),
                    (Loading.FOOT_DARK, new Color(0f, 0f, 0f, 0f)), (1f, UiColor.WithAlpha(UiKit.GLASS, 0.76f)),
                });
                UiKit.FullRect(edges);
                c.Add(edges);
                var dark = new UiColorRect { Color = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.46f), pickingMode = PickingMode.Ignore };
                UiKit.FullRect(dark);
                c.Add(dark);
            }
            Label words = UiKit.Label("", 26, UiKit.TEXT, "heavy");
            words.name = COVER_WORDS;
            words.pickingMode = PickingMode.Ignore;
            words.style.unityTextAlign = TextAnchor.MiddleCenter;
            UiKit.Anchor(words, 0f, 0.5f, 1f, 0.5f, 0f, -24f, 0f, 24f);
            c.Add(words);
            coverWords = words;
        }

        // the scene's own search: the lobby's search tab at the top of the cover, clear of a camera cutout as there, its X out of the
        // search and the scene (Back's way)
        void BeginSearch()
        {
            var holder = new VisualElement { pickingMode = PickingMode.Ignore };
            UiKit.FullRect(holder);
            UiKit.KeepClearOfCutout(holder);
            cover.Add(holder);
            search = new SearchTab();
            holder.Add(search);
            search.Begin(() => Match?.Quit());
            StepSearch(0);
        }

        void EndSearch()
        {
            search?.End();
            search?.parent.RemoveFromHierarchy();
            search = null;
        }

        // the tab's time and line, as the lobby's frame sets them (Lobby.FollowSearch)
        void StepSearch(double delta)
        {
            search.Elapsed += delta;
            search.SetStatus(Match?.Search != null && Searches.Connecting(Match.Search) ? QuickSearch.CONNECTING : "");
            search.Refresh();
            search.Step(delta);
        }

        void ShowHud(bool on)
        {
            IHud hud = Hud?.Invoke();
            if (hud != null && !(hud is UnityEngine.Object o && o == null))
                PauseMenu.ShowHud?.Invoke(hud, on);
        }

        /// open_pause's menu (the arena is the online one's: `arena` is not used).
        public void OpenPause(Arena arena, Action closed)
        {
            if (PauseOpen)
                return;
            Uncover?.Invoke();
            menuClosed = closed;
            var m = new PauseMenu();
            m.Closed += () =>
            {
                if (menu == m)
                    menu = null;
                Action c = menuClosed;
                menuClosed = null;
                c?.Invoke();
            };
            menu = m;
            Root().Add(m);
            Func<PauseMenu.QuitState> state = State ?? (() => new PauseMenu.QuitState("", true, false, false));
            m.MatchHud = Hud?.Invoke();            // (_hide_match_hud as the menu opens, _restore_match_hud as it goes)
            m.Ready(Canvas(), state, RecordLeft, Leave);
        }

        public void ClosePause() => menu?.Close();

        /// The app goes to the background: the match's settings save at once (settings_panel.gd).
        public void AppPaused() => menu?.Settings?.AppPaused();

        public void Back()
        {
            if (results != null)
                results.GoBack();
            else
                menu?.GoBack();
        }

        /// _show_results' screen: flow's ResultsScreen over the match (see the class's head; `arena` is null for a match on
        /// the match server), once.
        public void ShowResults(GDict result, Arena arena)
        {
            if (results != null)
                return;
            Uncover?.Invoke();
            ClosePause();
            var screen = new ResultsScreen();
            if (Scoreboard != null)
                screen.Scoreboard = Scoreboard;
            if (GoLobby != null)
                screen.GoLobby = GoLobby;
            screen.MatchHud = Hud?.Invoke();
            screen.Server = Rematch as IServerRematch;
            screen.StartRematch = StartRematch;
            results = screen;
            Root().Add(screen);
            screen.Setup(result, arena, Canvas());
            if (Rematch != null && PlayAgain != null)
                screen.TakeServerRematch(Rematch, Rematch is OnlineRematch r && r.Together, PlayAgain);
        }

        /// The next match loads: its card over the results (ResultsScreen.LoadMatch), which goes on to its scene; with no
        /// results open the scene at once.
        public void LoadMatch()
        {
            if (results != null)
                results.LoadMatch();
            else if (Services.TryGet(out ISceneFlow flow))
                flow.GotoArena();
        }

        /// Each frame, the menu's and the results' timers (unscaled time, as flow's MatchScreens), and before them the
        /// match's side of the rematch (OnlineRematch.Step: the other player's "rm" and "bye" from the RESULT on); the search
        /// tab's while the scene searches itself, the percent's while the match is joined.
        public void Process(double delta)
        {
            leaving.Step(delta);
            if (search != null)
                StepSearch(delta);
            if (coverPage != null)
            {
                coverPage.Reached = Reached != null ? Reached() : 0;
                coverPage.Process(delta);
            }
            (Rematch as OnlineRematch)?.Step();
            menu?.Process(delta);
            results?.Process(delta);
        }

        void Update()
        {
            // results_screen.gd's back (NOTIFICATION_WM_GO_BACK_REQUEST) while the results are open: the scene's entry's
            // Escape (NetarenaHooks.Back) does nothing once the match is over for good
            if (results != null && Input.GetKeyDown(KeyCode.Escape))
                results.GoBack();
            Process(Time.unscaledDeltaTime);
        }

        void OnDestroy() => (Rematch as OnlineRematch)?.Close();
    }

    /// <summary>
    /// pmatch lane: PLAY AGAIN alone after an online match (the results' button when nobody can be asked for a rematch: a DUO or
    /// SQUAD with strangers, a 1 vs 1 whose other player's id was never heard). The player goes back to his lobby, and the lobby's
    /// own START goes by itself for what was just played: one tap, and the next search is the lobby's in everything, asked for in
    /// his outfit, with MATCHING..., the time, PLAYERS n/N and the X, with WARDROBE, FRIENDS and the chat in reach meanwhile, and
    /// with words when it cannot go (an update, no server, FILL EMPTY PLACES off). Until 23 Dec it was the match's scene again,
    /// which searched by itself in an empty yard. (A group's goes the same way: MatchmakeHooks.AgainTogether; and a QUICK MATCH
    /// that was never played, with no tap at all: NetarenaHooks.SearchesAgain.)
    /// The mode card is set to what was played first: a challenge or a room may have been another mode than the card's. A player who
    /// sits in a custom room or a lobby group of two or more by then finds only his lobby: that START is theirs together. A lobby
    /// that does not come within WAIT_S starts nothing any more.
    /// </summary>
    public static class NetarenaAgain
    {
        /// How long the lobby is waited for (its scene loads), in s.
        public const double WAIT_S = 30.0;

        static readonly Action<double> step = Step;
        static double left;             // s

        /// The team size the next lobby's START is to go for: 1, 2 or 4 (0: nothing asked).
        public static int Size { get; private set; }

        /// PLAY AGAIN was pressed after a match of `mode` (MatchMode).
        public static void Ask(int mode)
        {
            Size = Searches.SizeOf(mode);
            left = WAIT_S;
            Pump.Add(step);                     // (once: Pump.Add keeps one of each; after MatchmakeHooks', which serves the lobby)
        }

        /// Nothing asked any more.
        public static void Forget() => Size = 0;

        /// Every frame (App's Pump): START in the lobby served, once. Allocates nothing while it waits.
        public static void Step(double delta)
        {
            if (Size == 0)
                return;
            left -= delta;
            Lobby lobby = MatchmakeHooks.Served;
            if (lobby == null)
            {
                if (left <= 0)
                    Forget();
                return;
            }
            int size = Size;
            Forget();
            LobbyOnline online = MatchmakeHooks.Online;
            if (online == null || online.InRoom() || online.IsMember() || online.GroupPlayers() > 1 || !Services.TryGet(out GameState game))
                return;
            if (game.Way.Length != 0 || !string.Equals(game.Mode, "lonewolf", StringComparison.Ordinal) || game.TeamSize != size || game.Duel)
            {
                game.Mode = "lonewolf";         // (as the TEAM box picks it: LobbyDialogs.PickSize)
                game.SetTeamType(GameState.SIZE_TYPES[size]);
                game.SaveSettings();
                lobby.RefreshMode();
            }
            lobby.PressStart();
        }
    }

    /// <summary>
    /// sp-net: the lobby's way back into the online match a closed app was in (scripts/lobby_friends.gd on_lobby_ready's
    /// try_resume, _show_rejoin, _on_net_ended; scripts/cloud.gd try_resume, end_session's rejoin_notice): as a lobby's
    /// controls are built (LobbyHooks.BackInLobby, then App's Pump), a seat on disk still in time (MatchResume.Offer: a
    /// counted one too late is recorded as LEFT and goes) is asked for again at once with its saved q and fields
    /// (Server's MatchRejoin over a MatchSearch of the game's ServerApi), under the popup REJOINING MATCH... (680 wide;
    /// "Your match against NAME is still on. Taking you back to it." or the team match's line; LEAVE MATCH, red, 240 x 56;
    /// its X and Android back are LEAVE MATCH too). wa-api's answer with the same room's seat hands it to the match's scene
    /// (OnlineMatch.OpenResume: game.gd's team_match of the seat's mode, the scene flow's goto_arena; the popup closes as
    /// lobby.close_layers does); another room, a new search, a failed search or the room's 30 s gone: the popup closes and
    /// the lobby says CONNECTION LOST with the rejoin's words (a counted match LEFT); LEAVE MATCH gives it up (a counted
    /// match LEFT, no notice). A popup already open as the rejoin begins (a notice, the name of a first start) stays: the
    /// rejoin's own comes once it closes, and comes back after one that replaced it. The lobby leaving its panel before
    /// an answer forgets the search (nothing sent): the file stays for the next lobby while the room keeps the slot.
    /// </summary>
    public static class NetarenaRejoin
    {
        /// lobby_friends.gd's names: the popup and its button.
        public const string MODAL = "RejoinModal";
        public const string LEAVE_BUTTON = "LeaveMatch";

        /// The search the rejoin asks with (null: one over the game's ServerApi; none registered, the file waits). Tests
        /// set their own.
        public static Func<MatchSearch> NewSearch { get; set; }
        /// The clock of the seat's file, unix ms (null: the system's). Tests set their own.
        public static Func<long> UnixMs { get; set; }

        static Lobby waiting;           // a lobby in its Ready (BackInLobby): the rejoin begins once its controls are built
        static Lobby lobby;             // the lobby the rejoin is on
        static MatchRejoin rejoin;      // the way back while asking (null once handed on, lost or left)
        static VisualElement popup;     // REJOINING MATCH... while it is the popup open
        static bool behind;             // another popup was open: the rejoin's own once it closes
        static string[] notice;         // the rejoin lost: CONNECTION LOST once no other popup is open

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeTheFirstScene() => Install();

        /// The hook (a test that reset LobbyHooks sets it again with this).
        public static void Install()
        {
            LobbyHooks.BackInLobby -= OnBackInLobby;
            LobbyHooks.BackInLobby += OnBackInLobby;
        }

        /// The way back under way (null: none).
        public static MatchRejoin Current => rejoin;

        /// The lobby's popup REJOINING MATCH... (null when it is not the popup open).
        public static VisualElement Popup => popup;

        static long Now() => UnixMs != null ? UnixMs() : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        static void OnBackInLobby(Lobby l)
        {
            waiting = l;
            Pump.Add(Step);                     // (once: Pump.Add keeps one of each)
        }

        /// Every frame (App's Pump): a lobby whose controls are built begins the rejoin (try_resume), then the search's
        /// next ask and its answer, the popup and the notice.
        public static void Step(double delta)
        {
            if (waiting != null && waiting.MainUi != null)
            {
                Lobby l = waiting;
                waiting = null;
                Begin(l);
            }
            MatchRejoin r = rejoin;
            if (r != null)
            {
                r.Step(delta, Now());
                if (r.State == MatchRejoinState.Seated)
                {
                    Seated(r);
                    return;
                }
                if (r.State == MatchRejoinState.Lost)
                    Lost(r);
            }
            Lobby at = lobby;
            if (at == null)
                return;
            VisualElement open = at.Dialogs.Modal;
            if (popup != null && !ReferenceEquals(open, popup))
            {
                popup = null;                   // (another popup took its place: back once that one closes)
                behind = true;
            }
            if (open != null)
                return;
            if (behind && rejoin != null)
                ShowPopup();
            else if (notice != null)
            {
                string[] n = notice;
                Forget();
                at.Dialogs.Notice(n[0], n[1]);
            }
        }

        // try_resume: a seat still in time asked for again (the popup now, or once the popup open closes)
        static void Begin(Lobby l)
        {
            MatchRejoin before = rejoin;
            Forget();
            before?.Search.Stop();              // (another lobby's, never answered: asked again from the file here)
            if (!Services.TryGet(out GameState game) || !Services.TryGet(out IFileStore files) || !files.Exists(MatchResume.PATH))
                return;
            MatchSearch search = NewSearch != null ? NewSearch() : GameSearch();
            if (search == null)
                return;                         // (no server to ask: the file waits for a lobby that has one)
            MatchRejoin r = MatchRejoin.Begin(files, game, search, Now(), MatchProtocol.Numbers);
            if (r == null)
                return;
            Debug.Log("WolfArena: online: rejoining the match the app was in (" + r.Seat.Room + ")");
            rejoin = r;
            lobby = l;
            l.RegisterCallback<DetachFromPanelEvent>(OnDetached);
            if (l.Dialogs.Modal == null)
                ShowPopup();
            else
                behind = true;
        }

        // the game's own search: its ServerApi, signed by the game's Cloud (made here if nothing made it yet)
        static MatchSearch GameSearch()
        {
            if (!Services.TryGet(out ServerApi api))
                return null;
            if (api.Cloud == null)
                NetHost.CloudService();
            return new MatchSearch(api);
        }

        // _show_rejoin
        static void ShowPopup()
        {
            behind = false;
            LobbyDialogs d = lobby.Dialogs;
            UiBox v = d.OpenModal(MatchRejoin.TITLE, 680f);
            d.Modal.name = MODAL;
            var t = UiKit.Label(rejoin.Line, 21, UiKit.TEXT, "semi");
            t.name = "RejoinText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(600f, 0f));
            v.AddChild(t);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            v.AddChild(row);
            var leave = UiKit.Button(MatchRejoin.LEAVE, 22, "danger", new Vector2(240f, 56f));
            leave.name = LEAVE_BUTTON;
            row.AddChild(leave);
            leave.Pressed += Leave;
            d.OnBack = Leave;
            popup = d.Modal;
        }

        /// LEAVE MATCH (the popup's button, its X, Android back): the way back given up (a counted match LEFT), the popup
        /// closed, no notice.
        public static void Leave()
        {
            MatchRejoin r = rejoin;
            Lobby l = lobby;
            bool ours = popup != null && l != null && ReferenceEquals(l.Dialogs.Modal, popup);
            Forget();
            r?.Leave();
            if (ours)
                l.Dialogs.CloseModal();
        }

        // _on_net_session: the same room's seat: the match's scene plays it (the popup closes as the match loads)
        static void Seated(MatchRejoin r)
        {
            Lobby l = lobby;
            bool ours = popup != null && l != null && ReferenceEquals(l.Dialogs.Modal, popup);
            Forget();
            if (ours)
                l.Dialogs.CloseModal();
            if (!Services.TryGet(out GameState game) || !Services.TryGet(out ISceneFlow flow))
            {
                r.Search.Stop();                // (no scene to play it in: the file waits for the next lobby)
                return;
            }
            Debug.Log("WolfArena: online: the match to rejoin is still on: back to it");
            OnlineMatch.OpenResume(game, flow, r.Search, r.Seat);
        }

        // _on_net_ended for the rejoin's session: the popup closes, then CONNECTION LOST with the rejoin's words
        static void Lost(MatchRejoin r)
        {
            Debug.LogWarning("WolfArena: online: the match to rejoin is lost: " + r.Why);
            Lobby l = lobby;
            if (popup != null && l != null && ReferenceEquals(l.Dialogs.Modal, popup))
                l.Dialogs.CloseModal();
            rejoin = null;
            popup = null;
            behind = false;
            notice = r.Notice;
        }

        static void OnDetached(DetachFromPanelEvent e)
        {
            MatchRejoin r = rejoin;
            Forget();
            r?.Search.Stop();                   // (nothing sent: the next lobby asks again while the room keeps the slot)
        }

        static void Forget()
        {
            lobby?.UnregisterCallback<DetachFromPanelEvent>(OnDetached);
            lobby = null;
            rejoin = null;
            popup = null;
            behind = false;
            notice = null;
        }

        /// Tests: nothing under way, the test hooks and the lobby hook taken back.
        public static void ResetForTests()
        {
            Forget();
            waiting = null;
            NewSearch = null;
            UnixMs = null;
            LobbyHooks.BackInLobby -= OnBackInLobby;
            Pump.Remove(Step);
        }
    }
}
