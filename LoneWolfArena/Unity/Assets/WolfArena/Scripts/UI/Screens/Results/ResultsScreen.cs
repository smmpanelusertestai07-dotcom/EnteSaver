using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>A full-size element that paints with a PolyCanvas callback (a Godot Control's `draw` signal).</summary>
    public sealed class DrawnElement : VisualElement
    {
        static readonly PolyCanvas canvas = new PolyCanvas();
        public Action<PolyCanvas, Vector2> OnDraw;

        public DrawnElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += mgc =>
            {
                var s = layout.size;
                if (OnDraw == null || !(s.x > 0f) || !(s.y > 0f)) return;
                canvas.Clear();
                OnDraw(canvas, s);
                canvas.Paint(mgc);
            };
        }
    }

    /// <summary>
    /// scripts/results_screen.gd, class ResultsScreen: the end-of-match results over the arena, in two pages. Setup(result)
    /// gets the dictionary the arena built (Arena.Result). Page 1 (node Page1): the hero (IHeroView), the medal, the big
    /// title (gold VICTORY / grey DEFEAT / white DRAW / red INVALID) with its line, the rounds beside it (PageScore), the plate beside
    /// him (HeroPlate: name, ELIMINATIONS, DAMAGE, HEADSHOTS; after a DUO / SQUAD the best of the team, TeamBest), the honour
    /// tag and the XP with its level bar (a new level: LevelBand over it), CONTINUE. Page 2 (node Page2): the title again
    /// (TableTitle), the two sides with the round score (SideScore), a table per side (Stats: YourRow, EnemyRow; a DUO / SQUAD result: TeamTables), LOBBY. On both:
    /// PLAY AGAIN (PlayAgain) or the online REMATCH / PLAY AGAIN TOGETHER (ResultsScreen.Online.cs), ADD FRIEND, REPORT (new in
    /// Unity: on each other player's own row of a team's tables), a custom
    /// room's BACK TO ROOM, and a paid room's outcome line (PaidOutcome). Android back (GoBack): page 2 to page 1, page 1 to
    /// the lobby. Node names as the Godot screen's.
    /// </summary>
    public sealed partial class ResultsScreen : VisualElement
    {
        /// <summary>How much of the page's ink lies over the match behind the results: all over it, at the left edge, in the middle and at
        /// the right edge, and at the foot, where the words and buttons are. A win stays bright.</summary>
        public static (float page, float left, float middle, float right, float foot) Shade(string kind) =>
            kind == "victory" ? (0.12f, 0.35f, 0f, 0.20f, 0.55f) : (kind == "draw" ? 0.28f : 0.42f, 0.55f, 0.10f, 0.35f, 0.70f);

        /// <summary>The light behind the hero of a win: marigold, this much of it in the middle, GLOW_W wide.</summary>
        public const float GLOW = 0.22f, GLOW_W = 675f;

        /// <summary>The round tiles of page 1, one at each side of the word: their size, how far from the page's middle they begin (clear of
        /// the widest word) and how high they hang. The middle under the word stays the hero's: his raised hand is there.</summary>
        public const float TILE = 63f, TILE_IN = 151f, TILE_TOP = 66f;

        /// <summary>How much ink lies over the hall behind page 2's table: after a win, and after any other end.</summary>
        public const float TABLE_INK_WIN = 0.58f, TABLE_INK = 0.68f;
        /// <summary>The least width of the plates beside the hero: ELIMINATIONS, DAMAGE and HEADSHOTS whole, over numbers of four
        /// digits.</summary>
        public const float PLATE_W = 296f;

        /// <summary>A new level's band over the XP: how long it is there.</summary>
        public const double LEVEL_BAND_S = 1.5;
        public const string LEVEL_SOUND = "Pages/level_up";
        /// The line under VICTORY after the first match a player ever won.
        public const string FIRST_WIN = "YOUR FIRST WIN";

        /// <summary>The hero of page 1: the player's own character model (ModelHeroView; tests put theirs in).</summary>
        public static Func<IHeroView> HeroFactory = () => new ModelHeroView();

        /// <summary>results_screen.gd _build_hero_view: the clip a win shows, WARDROBE > VICTORY POSE (the profile's
        /// "victory_pose", a VICTORY_POSES clip; "" = the game's own choice: "victory_pose").</summary>
        public static string VictoryClip(GDict profile)
        {
            string pose = profile != null ? GV.Str(profile.Get("victory_pose", "")) : "";
            return pose.Length > 0 && GameState.VICTORY_POSES.Contains(pose) ? pose : "victory_pose";
        }

        // The screen's own calls, made by the app (ISceneFlow): tests put theirs in.
        public Action GoLobby = () => { if (Services.TryGet<ISceneFlow>(out var f)) f.GotoLobby(); };
        /// <summary>PLAY AGAIN's way (and a rematch's over a session): the match card (LoadMatch) unless another is put in.</summary>
        public Action StartMatch;

        /// <summary>The scoreboard's rows (Arena.ScoreboardRows: the opponent's row, a team match's tables); a test's own go here.</summary>
        public Func<IReadOnlyList<GDict>> Scoreboard;

        /// <summary>room_match(): whether the match was started from a custom room (a test's probe goes here).</summary>
        public Func<bool> RoomProbe = RoomMatch;

        GDict result = new GDict();
        string kind = "victory";
        bool built;
        Vector2 viewport = new Vector2(1280f, 720f);
        UI.Loading card;                        // the match card over these results once the next match loads (LoadMatch)
        GameState game;
        Arena arena;
        readonly UiTweens tweens = new UiTweens();
        DrawnElement medal;
        DrawnElement xpBar;
        Label levelLabel;
        int shownLv = -1;                       // the level the label shows once the bar levels up (no string built per frame)
        Label title;
        UiPanel levelBand;                      // LEVEL n, over the XP as the bar passes it (null: no new level in this match)
        double t;
        float xpFill, xpFrom, xpTo;
        bool levelled;
        int lvBefore = 1;
        VisualElement page1, page2, friendSlot, tableBox;
        VisualElement heroStage, heroBox;       // the hall, its light and the hero in it; he alone
        readonly List<VisualElement> tiles = new List<VisualElement>(2);
        List<GDict> teamRows;
        UiButton continueButton, lobbyButton, again;
        IHeroView hero;
        GDict enemy;
        string[] sides = { "", "" };
        bool team, teamOnline, teamAgain, roomMatch, online;
        GDict againTeam = new GDict();
        string enemyId = "", peerId = "", peerName = "THE OPPONENT";
        Label paidLine;
        VisualElement paidGem;
        Canvas2D paidFx;                // [sp-coins] F13: the trophy's canvas (PaidTrophy), drawn again every frame
        double paidAge, paidWonAt = -100.0;

        public ResultsScreen() => StartMatch = LoadMatch;

        public int Page { get; private set; } = 1;
        public string Kind => kind;
        public GDict Result => result;
        public string[] Sides => sides;
        public UiButton PlayAgainButton => again;
        public UiButton ContinueButton => continueButton;
        public UiButton LobbyButton => lobbyButton;
        public UiButton RematchButton => rematch;
        public UiButton FriendButton => friend;
        public Label StatusLabel => status;
        public string Tagline { get; private set; } = "";
        public Label PaidLine => paidLine;
        public bool IsOnline => online;
        public bool IsTeam => team;
        public bool IsRoomMatch => roomMatch;
        public bool TeamAgain => teamAgain;

        /// <summary>The element called `name` anywhere under the screen (null when there is none).</summary>
        public VisualElement Find(string name) => this.Q<VisualElement>(name);

        /// <summary>Page 1's hero (HeroFactory's; null before Setup, after the screen left, or without a factory): the
        /// results tour asks it for the character model (tests/shots_results.gd: HeroModel is a CharacterModel).</summary>
        public IHeroView Hero => hero;

        /// <summary>The match's HUD (the scene's `hud`), hidden by Setup: the arena's, or the one set before Setup where there
        /// is no Arena behind (a match on the match server: App's OnlineScreens).</summary>
        public IHud MatchHud { get; set; }

        /// <summary>setup(result): builds the screen. `arena` is the match behind (its scoreboard and rematch calls), or null.</summary>
        public void Setup(GDict r, Arena arenaBehind, Vector2 canvas)
        {
            result = r ?? new GDict();
            arena = arenaBehind;
            viewport = canvas;
            name = "ResultsScreen";
            UiKit.FullRect(this);
            UiLayout.SetMouseFilter(this, UiLayout.MOUSE_FILTER_STOP);
            if (built) return;
            built = true;
            Services.TryGet<GameState>(out game);
            kind = ResultsRules.KindOf(result);
            enemyId = GV.Str(result.Get("enemy_id", ""));
            online = GV.Str(result.Get("mode_id", "")) == "lonewolf" && !(result.Get("local", false) is bool lb && lb) && game != null && game.IsPlayerId(enemyId);
            peerId = enemyId;
            peerName = GV.Str(result.Get("enemy", "THE OPPONENT"));
            if (Server != null && Server.CanAsk)
            {
                serverMatch = Server;
                serverLobby = new RematchLobby(this, SearchSide);
            }
            team = GV.Truthy(result.Get("team", false));
            var tm = game != null ? game.TeamMatch : new GDict();
            if (team)
            {
                online = false;
                teamOnline = GV.Truthy(result.Get("online", (game != null && game.Online) || GV.Truthy(tm.Get("online", false))));
                var other = ResultsRules.OtherPlayer(tm, game);
                teamAgain = teamOnline && ResultsRules.TeamAgainOffered(result, tm, game);
                if (teamAgain && other != null)
                {
                    peerId = GV.Str(other.Get("id"));
                    peerName = GV.Str(other.Get("name"));
                    againTeam = new GDict { { "size", GV.Int(tm.Get("size", 0L)) }, { "coop", GV.Truthy(tm.Get("coop", false)) } };
                }
                else teamAgain = false;
            }
            roomMatch = RoomProbe();
            if (roomMatch)
            {
                online = false;
                teamAgain = false;
            }
            HideMatchHud();
            enemy = team ? null : EnemyRow();
            Build();
            AnimateIn();
            RegisterCallback<DetachFromPanelEvent>(_ => ExitTree());
        }

        /// <summary>_hide_match_hud: the match's HUD goes away under the results, its banners and what hangs on it with it
        /// (PauseMenu.ShowHud, set by App: a hidden HUD draws nothing and takes no finger).</summary>
        void HideMatchHud()
        {
            IHud hud = MatchHud ?? (arena != null ? arena.Hud : null);
            if (!PauseMenu.Alive(hud)) return;
            hud.MatchOver = true;
            PauseMenu.ShowHud?.Invoke(hud, false);
        }

        /// <summary>_enemy_row: the opponent's row of the arena's scoreboard (not the player's), null without one.</summary>
        GDict EnemyRow()
        {
            var rows = Rows();
            if (rows != null)
                foreach (var row in rows)
                    if (!GV.Truthy(row.Get("me", false))) return row;
            return null;
        }

        IReadOnlyList<GDict> Rows() => Scoreboard != null ? Scoreboard() : arena?.ScoreboardRows();

        /// <summary>room_match(): this match was started from a custom room (Cloud.room_keep remembered the room).</summary>
        static bool RoomMatch() => Services.TryGet<Cloud>(out var c) && c != null && !c.RoomAgain.IsEmpty();

        /// <summary>_seed: what the side names and the tagline come from, the same on every phone of an online match.</summary>
        long SeedValue() => Server?.MatchSeed("sides") ?? ResultsRules.SessionSeed(game) ?? ResultsRules.SeedOf(result);

        bool AmHost()
        {
            if (Server != null) return Server.Hosted();
            if (team && game != null) return GV.Truthy(game.TeamMatch.Get("host", true));
            if (arena != null && arena.Rematch != null) return arena.Rematch.Hosted();
            return true;
        }

        /// <summary>The two sides' names wherever the page names a side, the player's own first (its bar is the blue one on every phone,
        /// the other's is orange): the two players' own names after a 1 vs 1, _pick_sides' two after a DUO or a SQUAD. Not as Godot,
        /// which gave one player alone a team's name, and which calls a custom room's sides BLUE and ORANGE: a player of its orange
        /// side read ORANGE on the blue bar. Here a room's match takes the names every online match has.</summary>
        string[] PickSides()
        {
            if (!team)
                return new[] { GStr.ToUpper(game != null ? GV.Str(game.Profile.Get("name", "PLAYER")) : "PLAYER"), GStr.ToUpper(GV.Str(result.Get("enemy", "THE OPPONENT"))) };
            var tm = game != null ? game.TeamMatch : new GDict();
            bool swap = game != null && game.Online && !AmHost();
            int side = Server != null ? Server.Side : -1;      // (the match server's seat: its team_match has no roster)
            var pair = ResultsRules.SideNames(SeedValue());
            return side >= 0 ? ResultsRules.OwnFirst(pair, side) : ResultsRules.SidesFor(pair, tm, swap);
        }

        // ---------------------------------------------------------------------------------------------- build

        static VisualElement PageLayer(string nodeName)
        {
            var c = new VisualElement { name = nodeName };
            UiKit.FullRect(c);
            c.pickingMode = PickingMode.Ignore;
            return c;
        }

        void Build()
        {
            var r = result;
            reportT = Services.TryGet<IClock>(out var clock) ? clock.UnixMs : 0L;
            var pal = ResultsRules.Palette(kind);
            var ink = Shade(kind);
            var shade = new UiColorRect { Color = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, ink.page) };
            UiKit.FullRect(shade);
            Add(shade);
            var side = UiKit.GradientRect(new[] { (0f, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, ink.left)), (0.45f, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, ink.middle)),
                (1f, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, ink.right)) }, true);
            UiKit.FullRect(side);
            Add(side);
            var low = UiKit.GradientRect(new[] { (0f, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0f)), (0.6f, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0f)),
                (1f, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, ink.foot)) });
            UiKit.FullRect(low);
            Add(low);
            FitCutout(shade, side, low);       // _fit_cutout: ResultsScreen.Fit.cs
            sides = PickSides();
            page1 = PageLayer("Page1");
            page2 = PageLayer("Page2");
            Add(page1);
            Add(page2);
            UiLayout.SetVisible(page2, false);
            // Mode + map, top-left (both pages).
            var head = new UiBox(true) { name = "Head", Separation = -6 };
            head.pickingMode = PickingMode.Ignore;
            head.style.position = Position.Absolute;
            head.style.left = 40f;
            head.style.top = 24f;
            HeadPlate(head);
            Add(head);
            head.AddChild(UiKit.Shadowed(UiKit.Label(GStr.ToUpper(GV.Str(r.Get("mode", game != null ? game.ModeName(GV.Str(r.Get("mode_id", ""))) : ""))), 36, UiKit.TEXT, "heavy")));
            head.AddChild(UiKit.Shadowed(UiKit.Label(GStr.ToUpper(GV.Str(r.Get("map", "CARGO CAGE"))), 28, new Color(0.72f, 0.72f, 0.74f), "heavy")));
            var sub = UiKit.Outlined(UiKit.Label("VS " + sides[1] + "  ·  " + GStr.ToUpper(GV.Str(r.Get("difficulty", ""))), 17, UiKit.TEXT, "bold"), 4);
            head.AddChild(UiKit.Spacer(8f));
            head.AddChild(sub);
            // ---- page 1
            BuildHeroView();
            medal = new DrawnElement { name = "Medal" };
            UiKit.Anchor(medal, 0.85f, 0f, 0.85f, 0f, -190f, 70f, 190f, 240f);
            medal.style.transformOrigin = new TransformOrigin(190f, 85f, 0f);
            medal.style.scale = new Scale(new Vector3(ResultsRules.MEDAL_SCALE, ResultsRules.MEDAL_SCALE, 1f));
            medal.OnDraw = DrawMedal;
            if (kind == "defeat") Desaturate(medal);       // _medal.material = _desaturate(): ResultsScreen.Fit.cs
            page1.Add(medal);
            title = TitleLabel("Title", 80, pal, 52f);
            page1.Add(title);
            Tagline = ResultsRules.TaglineOf(result, kind, SeedValue());
            bool first = kind == "victory" && GV.Truthy(r.Get("first_win", false));
            if (first)
                Tagline = FIRST_WIN;
            else if (kind == "defeat" && game != null)
            {
                string better = ResultsRules.BetterThanLast(r, game.Profile.Get("history") as System.Collections.IList, ReferenceEquals(game.LastResult, r));
                if (better != "") Tagline = better;
            }
            var line = UiKit.Outlined(UiKit.Label(Tagline, first ? 25 : 22, first ? UiKit.TEXT : Color.Lerp(pal[0], Color.white, 0.4f), first ? "heavy" : "bold"), 4);
            line.name = "Tagline";
            UiKit.Anchor(line, 0.25f, 0f, 0.75f, 0f, 0f, 140f, 0f, 168f);
            line.style.unityTextAlign = TextAnchor.MiddleCenter;
            page1.Add(line);
            page1.Add(PageScore());
            string note = "";
            if (kind == "invalid") note = ResultsRules.INVALID_NOTE;
            else if (GV.Truthy(r.Get("opponent_left", false))) note = sides[1] + " LEFT THE MATCH  -  THE WIN IS YOURS";
            if (note != "")
            {
                var why = UiKit.Outlined(UiKit.Label(note, 17, kind == "invalid" ? new Color(1f, 0.6f, 0.55f) : new Color(1f, 0.86f, 0.45f), "bold"), 4);
                why.name = kind == "invalid" ? "InvalidNote" : "OpponentLeft";
                UiKit.Anchor(why, 0.25f, 0f, 0.75f, 0f, 0f, 172f, 0f, 196f);
                why.style.unityTextAlign = TextAnchor.MiddleCenter;
                UiKit.Ellipsis(why);
                page1.Add(why);
            }
            page1.Add(HeroPlate());
            if (team) page1.Add(TeamBest());
            // ---- page 2
            TableGround();
            var again2 = TitleLabel("TableTitle", 48, pal, 46f);
            page2.Add(again2);
            page2.Add(SideScore());
            if (team) BuildTeamTables();
            else BuildTable();
            FollowTable();                     // resized.connect(_layout_table): ResultsScreen.Fit.cs
            BuildFooter();
        }

        /// <summary>Behind the match's three lines, on both pages: a dark plate with soft edges, so that a lamp or a white wall of the hall
        /// never swallows the small one. So dark it is in the middle, so far it reaches round them.</summary>
        public const float HEAD_DARK = 0.5f, HEAD_ROOM = 24f;

        void HeadPlate(VisualElement head)
        {
            var plate = new DrawnElement { name = "HeadPlate", OnDraw = DrawHeadPlate };
            plate.style.position = Position.Absolute;
            Add(plate);
            head.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                Rect r = head.layout;
                plate.style.left = r.x - HEAD_ROOM;
                plate.style.top = r.y - HEAD_ROOM;
                plate.style.width = r.width + 2f * HEAD_ROOM;
                plate.style.height = r.height + 2f * HEAD_ROOM;
            });
        }

        static readonly Vector2[] plateAt = new Vector2[4];
        static readonly Color[] plateInk = new Color[4];

        /// <summary>The plate `size` large: full in the middle, gone at its edges.</summary>
        public static void DrawHeadPlate(PolyCanvas ci, Vector2 size)
        {
            float Line(int i, float whole) => i == 0 ? 0f : i == 1 ? HEAD_ROOM : i == 2 ? whole - HEAD_ROOM : whole;
            void Corner(int k, int x, int y)
            {
                plateAt[k] = new Vector2(Line(x, size.x), Line(y, size.y));
                plateInk[k] = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, x % 3 != 0 && y % 3 != 0 ? HEAD_DARK : 0f);
            }
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                {
                    Corner(0, x, y);
                    Corner(1, x + 1, y);
                    Corner(2, x + 1, y + 1);
                    Corner(3, x, y + 1);
                    ci.DrawPolygon(plateAt, plateInk);
                }
        }

        /// <summary>The match's word in its own fade of colours, `fs` high (80 on page 1), from `top` on.</summary>
        Label TitleLabel(string nodeName, int fs, Color[] pal, float top)
        {
            float k = fs / 80f;
            var l = UiKit.Shadowed(UiKit.Outlined(UiKit.Label(ResultsRules.TitleText(kind), fs, Color.white, "italic"), Mathf.RoundToInt(11f * k), new Color(0.06f, 0.04f, 0.02f, 0.95f)),
                new Vector2(0f, 6f * k), new Color(0, 0, 0, 0.45f));
            l.name = nodeName;
            UiKit.Anchor(l, 0.25f, 0f, 0.75f, 0f, 0f, top, 0f, top + 96f * k);
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            GradientText.Set(l, pal[0], pal[1], ResultsRules.TITLE_FADE * k, ResultsRules.TITLE_TOP * k, ResultsRules.TITLE_BASE * k);
            UiKit.CenterItalic(l, fs);
            return l;
        }

        /// <summary>A side's rounds on its own colour: the player's blue, the other's orange.</summary>
        UiPanel RoundTile(int i, Vector2 size, int fs, string label)
        {
            var tile = new UiPanel { Panel = UiKit.Box(i == 0 ? UiKit.BLUE : UiKit.ORANGE, 0, 0, Color.clear, 0f) };
            UiLayout.SetCustomMinimumSize(tile, size);
            var num = UiKit.Label(GV.Int(result.Get(i == 0 ? "score_player" : "score_bot", 0L)).ToString(), fs, UiKit.TEXT, "number");
            num.name = label;
            num.style.unityTextAlign = TextAnchor.MiddleCenter;
            tile.AddChild(num);
            return tile;
        }

        /// <summary>Page 1's rounds, one at each side of the word: how close it was is read with it, and nothing lies on the hero's hand
        /// under it. Each swells as it comes (ResultsScreen.Moves.cs).</summary>
        UiBox PageScore()
        {
            var bar = new UiBox(false) { name = "PageScore", Separation = (int)(2f * TILE_IN), Alignment = UiBox.AlignmentMode.Center };
            bar.pickingMode = PickingMode.Ignore;
            UiKit.Anchor(bar, 0.5f, 0f, 0.5f, 0f, -TILE_IN - TILE, TILE_TOP, TILE_IN + TILE, TILE_TOP + TILE);
            for (int i = 0; i < 2; i++)
            {
                var tile = RoundTile(i, new Vector2(TILE, TILE), 48, "PageRounds_" + i);
                tile.name = "PageTile_" + i;
                bar.AddChild(tile);
                tiles.Add(tile);
            }
            return bar;
        }

        /// <summary>A short swell of `e` after `wait` seconds: here is a number.</summary>
        void Pop(VisualElement e, double wait) => tweens.Create().Interval(wait)
            .Property(() => 1f, s => e.style.scale = new Scale(new Vector3(s, s, 1f)), 1.3f, 0.08)
            .Property(() => 1.3f, s => e.style.scale = new Scale(new Vector3(s, s, 1f)), 1f, 0.18, 0.0, UiTween.Ease.BackOut);

        void BuildHeroView()
        {
            var dim = UiKit.GradientRect(new[]
            {
                (0f, new Color(0.56f, 0.6f, 0.66f, 0.97f)), (0.55f, new Color(0.78f, 0.8f, 0.84f, 0.97f)),
                (0.56f, new Color(0.5f, 0.48f, 0.44f, 0.97f)), (1f, new Color(0.3f, 0.29f, 0.28f, 0.97f)),
            });
            dim.name = "HeroBackdrop";
            UiKit.FullRect(dim);
            page1.Add(dim);
            // a win begins with the hall and the hero a little nearer (ResultsScreen.Moves.cs): on LOW he alone comes back
            bool moves = kind == "victory", low = moves && Level() == 0;
            heroStage = PageLayer("HeroStage");
            if (moves && !low) heroStage.usageHints = UsageHints.DynamicTransform;
            heroStage.style.transformOrigin = new TransformOrigin(Length.Percent(ResultsTimes.PIVOT_X * 100f), Length.Percent(ResultsTimes.PIVOT_Y * 100f), 0f);
            page1.Add(heroStage);
            var box = new VisualElement { name = "HeroView" };
            if (low) box.usageHints = UsageHints.DynamicTransform;
            UiKit.Anchor(box, 0.3f, 0.2f, 0.7f, 0.99f);
            box.pickingMode = PickingMode.Ignore;
            heroStage.Add(box);
            heroBox = box;
            nearer = !moves ? null : low ? heroBox : heroStage;
            hero = HeroFactory?.Invoke();
            if (hero != null)
            {
                string bundle = game != null ? GV.Str(game.Profile.Get("bundle", "default")) : "default";
                List<ResultsTeam.One> stand = team ? ResultsTeam.Of(TeamRows(), ResultsRules.BestOf(TeamRows(), true), bundle, TeamBodies()) : null;
                if (stand != null && stand.Count > 1)
                {
                    // as high as for one alone, and wide: his mates stand beside him
                    UiKit.Anchor(box, 0.5f, 0.2f, 0.5f, 0.99f, -TEAM_BOX_W * 0.5f, 0f, TEAM_BOX_W * 0.5f, 0f);
                    hero.ShowTeam(box, stand, kind == "victory", VictoryClip(game?.Profile));
                }
                else
                    hero.Show(box, kind == "victory", bundle, VictoryClip(game?.Profile));
            }
            ToTheEdges(dim, heroStage.Q(HeroPlace.NODE), heroStage.Q(HeroPlace.VEIL));
            corner = heroStage.Q(HeroPlace.CORNER);
            if (kind != "victory") return;
            // the light of a win, on the place the hero stands in and behind him
            var halo = new UiTextureRect { name = "HeroHalo", StretchMode = UiTextureRect.STRETCH_SCALE, pickingMode = PickingMode.Ignore };
            halo.Gradient = UiKit.RadialGlow(UiColor.WithAlpha(UiKit.GOLD, GLOW));
            UiKit.Anchor(halo, 0.5f, 0.55f, 0.5f, 0.55f, -GLOW_W * 0.5f, -GLOW_W * 0.5f, GLOW_W * 0.5f, GLOW_W * 0.5f);
            heroStage.Insert(heroStage.IndexOf(box), halo);
        }

        /// <summary>The graphics level (0: LOW).</summary>
        int Level() => (int)GV.Int(game != null ? game.Settings.Get("graphics", 1L) : 1L);

        /// <summary>Behind page 2's table: page 1's hall again (its picture is in memory already), under ink. The match behind it, a man
        /// who fell last and all, made the numbers hard to read.</summary>
        void TableGround()
        {
            var hall = Resources.Load<Texture2D>(HeroPlace.PICTURE);
            if (hall == null) return;
            UiTextureRect place = UiKit.Cover(hall);
            place.name = "TablePlace";
            page2.Add(place);
            var ink = new UiColorRect { name = "TableInk", Color = UiColor.WithAlpha(UiKit.INK, kind == "victory" ? TABLE_INK_WIN : TABLE_INK), pickingMode = PickingMode.Ignore };
            UiKit.FullRect(ink);
            page2.Add(ink);
            ToTheEdges(place, ink);
        }

        /// <summary>The width of the box a team stands in: its film at the height the page gives it.</summary>
        const float TEAM_BOX_W = 720f * 0.79f * CapsuleHeroView.TEAM_W / CapsuleHeroView.TEAM_H;

        int TeamBodies() => ResultsTeam.Most(Level(), WolfArena.Game.World.ThisPhone.MemoryMb());

        /// <summary>A plate's place beside him, from `top` to `bottom`: a fifth of the screen, and on a 16:9 screen as much more to
        /// the left as the three words over the numbers need (PLATE_W).</summary>
        static void BesideHim(VisualElement plate, float top, float bottom)
        {
            UiKit.Anchor(plate, 0.64f, top, 0.84f, bottom);
            plate.style.left = StyleKeyword.Auto;
            plate.style.width = Length.Percent(20f);
            plate.style.minWidth = PLATE_W;
        }

        /// <summary>His name and what he did, in the free place beside him: he himself stays whole.</summary>
        UiPanel HeroPlate()
        {
            var plate = new UiPanel { name = "HeroPlate" };
            BesideHim(plate, 0.42f, 0.60f);
            plate.Panel = UiKit.Chamfer(UiColor.WithAlpha(UiKit.INK, 0.82f), 12, 0, Color.clear, 12f, new[] { "tl", "br" });
            var v = new UiBox(true) { Separation = 4 };
            plate.AddChild(v);
            var top = new UiBox(false) { Separation = 8 };
            v.AddChild(top);
            string pname = game != null ? GStr.ToUpper(GV.Str(game.Profile.Get("name", "PLAYER"))) : "PLAYER";
            var nm = UiKit.Ellipsis(UiKit.Label(pname, 24, UiKit.TEXT, "heavy"));
            nm.name = "HeroName";
            UiLayout.SetSizeFlagsHorizontal(nm, UiLayout.SIZE_EXPAND_FILL);
            top.AddChild(nm);
            var lv = UiKit.Label("LV " + (game != null ? game.Level() : 1), 17, UiKit.ACCENT_LINE, "bold");
            top.AddChild(lv);
            var bar = new UiColorRect { Color = UiColor.WithAlpha(UiKit.BLUE, 0.85f) };
            UiLayout.SetCustomMinimumSize(bar, new Vector2(0f, 2f));
            v.AddChild(bar);
            var cells = new UiBox(false) { Separation = 10 };
            v.AddChild(cells);
            foreach (var c in new[] { ("KILLS", "kills", "HeroKills"), ("DAMAGE", "damage", "HeroDamage"), ("HEADSHOTS", "headshots", "HeroHeadshots") })
            {
                // (each as wide as its own word, and the rest shared: the longest is twice the shortest)
                var cell = new UiBox(true) { Separation = -6 };
                UiLayout.SetSizeFlagsHorizontal(cell, UiLayout.SIZE_EXPAND_FILL);
                cells.AddChild(cell);
                cell.AddChild(UiKit.Label(c.Item1, 17, UiKit.TEXT_DIM, "bold"));
                var n = UiKit.Label(GV.Int(result.Get(c.Item2, 0L)).ToString(), 36, UiKit.TEXT, "number");
                n.name = c.Item3;
                cell.AddChild(n);
            }
            return plate;
        }

        /// <summary>BEST, on the reward's marigold: before the best player's name in each side's table, and on page 1.</summary>
        static UiPanel BestChip()
        {
            var chip = new UiPanel { name = "Best", Panel = UiKit.Box(UiKit.GOLD, 0, 0, Color.clear, 0f) };
            UiLayout.SetCustomMinimumSize(chip, new Vector2(50f, 22f));
            UiLayout.SetSizeFlagsVertical(chip, UiLayout.SIZE_SHRINK_CENTER);
            var l = UiKit.Label("BEST", 17, UiKit.INK, "heavy");
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            chip.AddChild(l);
            return chip;
        }

        /// <summary>After a DUO or SQUAD, under his plate: who of the own side was the best.</summary>
        UiPanel TeamBest()
        {
            var plate = new UiPanel { name = "TeamBest", Panel = UiKit.Box(UiColor.WithAlpha(UiKit.INK, 0.82f), 0, 0, Color.clear, 12f) };
            BesideHim(plate, 0.608f, 0.658f);
            int best = ResultsRules.BestOf(TeamRows(), true);
            UiLayout.SetVisible(plate, best >= 0);
            if (best < 0) return plate;
            GDict d = teamRows[best];
            var h = new UiBox(false) { Separation = 8 };
            plate.AddChild(h);
            h.AddChild(BestChip());
            var who = UiKit.Ellipsis(UiKit.Label("OF THE TEAM: " + (GV.Truthy(d.Get("me", false)) ? "YOU" : GStr.ToUpper(GV.Str(d.Get("name", "?")))), 18, UiKit.TEXT, "bold"));
            who.name = "TeamBestName";
            UiLayout.SetSizeFlagsHorizontal(who, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(who);
            return plate;
        }

        UiBox SideScore()
        {
            var bar = new UiBox(false) { name = "SideScore", Separation = 10, Alignment = UiBox.AlignmentMode.Center };
            bar.pickingMode = PickingMode.Ignore;
            UiKit.Anchor(bar, 0.5f, 0f, 0.5f, 0f, -330f, 128f, 330f, 176f);
            for (int i = 0; i < 2; i++)
            {
                var nm = UiKit.Ellipsis(UiKit.Outlined(UiKit.Label(sides[i], 24, UiKit.TEXT, "heavy"), 4));
                nm.name = "SideName_" + i;
                UiLayout.SetCustomMinimumSize(nm, new Vector2(210f, 0f));
                nm.style.unityTextAlign = i == 0 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                var numP = RoundTile(i, new Vector2(56f, 48f), 34, "SideRounds_" + i);
                if (i == 0)
                {
                    bar.AddChild(nm);
                    bar.AddChild(numP);
                    var vs = UiKit.Outlined(UiKit.Label("VS", 28, UiKit.TEXT, "italic"), 4);
                    vs.style.unityTextAlign = TextAnchor.MiddleLeft;
                    bar.AddChild(vs);
                }
                else
                {
                    bar.AddChild(numP);
                    bar.AddChild(nm);
                }
            }
            return bar;
        }

        float TableWidth() => TableWidthFor(float.NaN, viewport.x, ReportRoom);

        void PlaceTable(VisualElement table, float bottom)
        {
            float w = TableWidth();
            UiKit.Anchor(table, 0.5f, 0f, 0.5f, 0f, -w * 0.5f, 192f, w * 0.5f, bottom);
        }

        void BuildTable()
        {
            var r = result;
            var table = new UiBox(true) { name = "Stats", Separation = 2 };
            table.pickingMode = PickingMode.Ignore;
            PlaceTable(table, 560f);
            page2.Add(table);
            tableBox = table;
            double t0 = GV.Float(r.Get("time", 0.0));
            string myName = game != null ? GV.Str(game.Profile.Get("name", "PLAYER")) : "PLAYER";
            table.AddChild(SideHead(0));
            table.AddChild(ColumnHead());
            table.AddChild(StatRow("YourRow", myName, "LV " + (game != null ? game.Level() : 1), new[]
            {
                ResultsRules.Kd(r),
                ResultsRules.Fmt(GV.Float(r.Get("damage", 0L)), "%d"), ResultsRules.Fmt(GV.Float(r.Get("headshots", 0L)), "%d"),
                ResultsRules.Fmt(GV.Float(r.Get("accuracy", 0.0)), "%d%%"), ResultsRules.Fmt(t0, "time"), ResultsRules.Fmt(GV.Float(r.Get("hp_left", 0L)), "%d"),
            }, true));
            if (enemy != null)
            {
                var e = enemy;
                table.AddChild(UiKit.Spacer(12f));
                table.AddChild(SideHead(1));
                table.AddChild(ColumnHead());
                bool onlineMode = GV.Str(r.Get("mode_id", "")) == "lonewolf";
                string tag = GV.Truthy(r.Get("opponent_left", false)) ? "LEFT" : (GV.Truthy(r.Get("local", false)) ? "LOCAL" : "ONLINE");
                table.AddChild(StatRow("EnemyRow", GStr.ToUpper(GV.Str(e.Get("name", r.Get("enemy", "BOT")))),
                    onlineMode ? tag : "BOT  ·  " + GStr.ToUpper(GV.Str(r.Get("difficulty", ""))), new[]
                    {
                        ResultsRules.Kd(e),
                        ResultsRules.Fmt(GV.Float(e.Get("damage", 0L)), "%d"), ResultsRules.Fmt(GV.Float(e.Get("headshots", 0L)), "%d"),
                        ResultsRules.Accuracy(e), ResultsRules.Fmt(t0, "time"), ResultsRules.Fmt(GV.Float(e.Get("hp", 0L)), "%d"),
                    }, false));
            }
        }

        UiPanel SideHead(int i)
        {
            var head = new UiPanel { name = "SideHead_" + i };
            // (the winner's name stands out: the other side's colour is half ink; nothing shines through either)
            bool lost = kind == (i == 0 ? "defeat" : "victory");
            Color its = i == 0 ? UiKit.BLUE : UiKit.ORANGE;
            head.Panel = UiKit.Box(lost ? Color.Lerp(UiKit.INK, its, 0.5f) : its, 0, 0, Color.clear, 10f);
            UiLayout.SetCustomMinimumSize(head, new Vector2(0f, 48f));
            var hh = new UiBox(false) { Separation = 10 };
            head.AddChild(hh);
            var tl = UiKit.Label(sides[i], 20, UiKit.TEXT, "heavy");
            UiLayout.SetSizeFlagsHorizontal(tl, UiLayout.SIZE_EXPAND_FILL);
            hh.AddChild(UiKit.Ellipsis(tl));
            if (i == 1) friendSlot = hh;
            return head;
        }

        // The six numbers of a row share the room beside its name equally, as Godot's HBoxContainer shares it: each starts from
        // no width (WrapsInItsShare: LobbyWallets), not from its text's, or a big number would push its row's numbers off
        // their headings. The name's box keeps its width and cuts the name.

        /// <summary>The ground of the tables' headings.</summary>
        static readonly Color HEADING = UiColor.WithAlpha(UiKit.CARD, 0.94f);

        UiPanel ColumnHead()
        {
            var header = new UiPanel();
            header.Panel = UiKit.Box(HEADING, 0, 0, Color.clear, 0f);
            UiLayout.SetCustomMinimumSize(header, new Vector2(0f, 30f));
            var hh = new UiBox(false);
            header.AddChild(hh);
            var nameH = UiKit.Label("NAME", 17, UiKit.TEXT_DIM, "bold");
            UiLayout.SetCustomMinimumSize(nameH, new Vector2(ResultsRules.NAME_W, 0f));
            nameH.style.unityTextAlign = TextAnchor.MiddleCenter;
            hh.AddChild(nameH);
            foreach (var c in ResultsRules.COLUMNS)
            {
                var l = UiKit.Label(c, 17, UiKit.TEXT_DIM, "bold");
                UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
                l.style.flexBasis = 0f;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                hh.AddChild(l);
            }
            return header;
        }

        /// <summary>_stat_row: [avatar | name + sub] then the six values; the own row blue, 64 px, bigger digits; the
        /// opponent's orange, 54 px. The numbers are final at once; each pops in turn.</summary>
        VisualElement StatRow(string nodeName, string whoName, string sub, string[] values, bool own)
        {
            var row = new DrawnElement { name = nodeName };
            UiLayout.SetCustomMinimumSize(row, new Vector2(0f, own ? 64f : 54f));
            Color bas = own ? new Color(0f, 0.32f, 0.55f, 0.92f) : new Color(0.36f, 0.15f, 0.06f, 0.9f);
            Color cells = own ? new Color(0.02f, 0.39f, 0.6f, 0.95f) : new Color(0.50f, 0.21f, 0.07f, 0.9f);
            Color edge = own ? new Color(0.35f, 0.75f, 1f, 0.9f) : new Color(1f, 0.55f, 0.3f, 0.75f);
            row.OnDraw = (ci, s) =>
            {
                ci.DrawRect(new Rect(0f, 0f, s.x, s.y), bas);
                ci.DrawRect(new Rect(ResultsRules.NAME_W, 0f, s.x - ResultsRules.NAME_W, s.y), cells);
                ci.DrawRect(new Rect(ResultsRules.NAME_W, 0f, s.x - ResultsRules.NAME_W, 2f), edge);
                ci.DrawRect(new Rect(ResultsRules.NAME_W, s.y - 2f, s.x - ResultsRules.NAME_W, 2f), edge);
                ci.DrawRect(new Rect(0f, 0f, ResultsRules.NAME_W, s.y), new Color(0f, 0f, 0f, 0.35f));
            };
            var rh = new UiBox(false);
            UiKit.FullRect(rh);
            row.Add(rh);
            var who = new UiBox(false) { Separation = 10 };
            UiLayout.SetCustomMinimumSize(who, new Vector2(ResultsRules.NAME_W, 0f));
            who.style.maxWidth = ResultsRules.NAME_W;
            rh.AddChild(who);
            who.AddChild(UiKit.Spacer(0f));
            var av = UiKit.Texture("emblem.png");
            if (av != null)
            {
                var a = new UiTextureRect { Texture = av };
                a.StretchMode = UiTextureRect.STRETCH_KEEP_ASPECT_CENTERED;
                UiLayout.SetCustomMinimumSize(a, own ? new Vector2(50f, 50f) : new Vector2(42f, 42f));
                UiLayout.SetSizeFlagsVertical(a, UiLayout.SIZE_SHRINK_CENTER);
                if (!own) a.Modulate = new Color(1f, 0.62f, 0.48f);
                who.AddChild(a);
            }
            if (sub == "LEFT") who.AddChild(LeftMark());
            var nv = new UiBox(true) { Separation = -4, Alignment = UiBox.AlignmentMode.Center };
            var pname = UiKit.Ellipsis(UiKit.Label(whoName, own ? 24 : 21, UiKit.TEXT, "bold"));
            // pname's 168 px; beside a LEFT mark what NAME_W leaves of them (in Godot that row's name box grows by 20 px)
            UiLayout.SetSizeFlagsHorizontal(nv, UiLayout.SIZE_EXPAND_FILL);
            nv.style.flexBasis = 0f;
            nv.style.maxWidth = 168f;
            nv.AddChild(pname);
            nv.AddChild(UiKit.Label(sub, 17, own ? UiKit.ACCENT_LINE : new Color(1f, 0.72f, 0.55f), "bold"));
            who.AddChild(nv);
            for (int i = 0; i < values.Length; i++)
            {
                var l = UiKit.Label(values[i], own ? 36 : 30, UiKit.TEXT, "number");
                l.name = ResultsRules.ValueName(ResultsRules.COLUMNS[i]);
                UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
                l.style.flexBasis = 0f;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                rh.AddChild(l);
                Pop(l, 0.3 + i * 0.06 + (own ? 0.0 : 0.2));
            }
            return row;
        }

        /// <summary>left_mark(): a small red LEFT mark in front of the row of a player who left the match.</summary>
        public static UiPanel LeftMark()
        {
            var l = UiKit.Label("LEFT", 17, Color.white, "bold");
            l.name = "LeftMark";
            var p = new UiPanel();
            p.Panel = UiKit.Box(new Color(0.82f, 0.12f, 0.1f, 0.95f), 0, 0, Color.clear, 3f);
            UiLayout.SetSizeFlagsVertical(p, UiLayout.SIZE_SHRINK_CENTER);
            p.AddChild(l);
            return p;
        }

        /// <summary>The rows of a DUO / SQUAD: result.rows, else the arena's scoreboard.</summary>
        List<GDict> TeamRows()
        {
            if (teamRows != null) return teamRows;
            teamRows = new List<GDict>();
            if (result.Get("rows") is List<object> given)
                foreach (var o in given) if (o is GDict d) teamRows.Add(d);
            if (teamRows.Count == 0 && Rows() != null) teamRows.AddRange(Rows());
            return teamRows;
        }

        /// <summary>The name's cell in a team's row: BEST or LEFT stands in it before the name. Where the places for REPORT and the plus take
        /// the room, it gives of its own: a name too long ends in "...", a number and a heading never.</summary>
        public const float TEAM_NAME_W = 184f;

        /// <summary>The room between the words of two columns beside each other.</summary>
        public const float TEAM_WORDS_APART = 4f;

        /// <summary>Each column after the name is as wide as its heading or its longest number, the same in every row of both tables; what is
        /// left over they share alike. Measured as the labels are laid out (a sum of the letters' own widths is up to 6 units less on a
        /// coarse screen), as soon as they are, before the first picture.</summary>
        static void FitTeamColumns(VisualElement tables)
        {
            for (int i = 0; i < ResultsRules.TEAM_COLUMNS.Length; i++)
            {
                List<Label> column = tables.Query<Label>("Value_" + i).ToList();
                float wide = 0f;
                foreach (Label l in column)
                    wide = Mathf.Max(wide, l.MeasureTextSize(l.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x);
                wide = Mathf.Ceil(wide) + TEAM_WORDS_APART;
                foreach (Label l in column)
                    if (l.style.flexBasis.value.value != wide)
                        l.style.flexBasis = wide;
            }
        }

        /// <summary>DUO / SQUAD: both teams' tables side by side (TeamRows), BEST on the best of each. Where a player on
        /// them can be reported (ReportIdOf) every row, the headings' too, has a place for REPORT at its end, and where one can be asked to
        /// be a friend (FriendIdOf) a place for the plus before it, so the numbers stay under their headings, and is high enough for a
        /// finger.</summary>
        void BuildTeamTables()
        {
            var rows = TeamRows();
            for (int i = 0; i < rows.Count; i++)
            {
                string id = ReportIdOf(rows[i]);
                if (id != "") rowReports.Add(id);
                id = FriendIdOf(rows[i]);
                if (id != "") rowFriends[id] = null;        // (its button comes with its row)
            }
            var box = new UiBox(false) { name = "TeamTables", Separation = 20 };
            box.RegisterCallback<GeometryChangedEvent>(_ => FitTeamColumns(box));
            box.pickingMode = PickingMode.Ignore;
            PlaceTable(box, 580f);
            page2.Add(box);
            tableBox = box;
            long n = Math.Max(GV.Int(result.Get("team_size", 0L)), 1L);
            int high = RowReports || RowFriends ? (int)UiKit.TOUCH_MIN : n <= 2 ? 50 : 46;
            for (int sideIx = 0; sideIx < 2; sideIx++)
            {
                bool mine = sideIx == 0;
                var col = new UiBox(true) { name = "TeamTable_" + sideIx, Separation = 2 };
                UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
                col.style.flexBasis = 0f;                // (each half the width, whatever its rows say)
                box.AddChild(col);
                col.AddChild(SideHead(sideIx));
                col.AddChild(TeamCells("TeamHeader_" + sideIx, "NAME", "", ResultsRules.TEAM_COLUMNS, HEADING, UiKit.TEXT_DIM, 17, 30));
                int shown = 0, best = ResultsRules.BestOf(rows, mine);
                for (int i = 0; i < rows.Count; i++)
                {
                    var d = rows[i];
                    bool me = GV.Truthy(d.Get("me", false));
                    if (GV.Truthy(d.Get("ally", me)) != mine) continue;
                    shown++;
                    string sub = me ? "YOU" : GV.Truthy(d.Get("bot", false)) ? "BOT" : GV.Str(d.Get("status", "")) == "left" ? "LEFT" : "PLAYER";
                    var vals = new[]
                    {
                        ResultsRules.Kd(d), GV.Int(d.Get("damage", 0L)).ToString(),
                        GV.Int(d.Get("knocks", 0L)).ToString(), GV.Int(d.Get("revives", 0L)).ToString(), GV.Int(d.Get("headshots", 0L)).ToString(),
                    };
                    Color bas = mine ? new Color(0f, 0.32f, 0.55f, 0.92f) : new Color(0.36f, 0.15f, 0.06f, 0.9f);
                    if (me) bas = new Color(0.02f, 0.42f, 0.68f, 0.96f);
                    col.AddChild(TeamCells("TeamRow_" + i, GStr.ToUpper(GV.Str(d.Get("name", "?"))), sub, vals, bas, UiKit.TEXT, 22, high, ReportButtonOf(d), i == best, FriendButtonOf(d)));
                }
                if (shown == 0) col.AddChild(UiKit.Label("NO PLAYERS", 17, UiKit.TEXT_DIM, "bold"));
            }
        }

        UiPanel TeamCells(string nodeName, string who, string sub, string[] values, Color bg, Color ink, int fs, int h, UiButton report = null, bool best = false, UiButton add = null)
        {
            var row = new UiPanel { name = nodeName };
            row.Panel = UiKit.Box(bg, 0, 0, Color.clear, 4f);
            UiLayout.SetCustomMinimumSize(row, new Vector2(0f, h));
            // The HBoxContainer of separation 0 by hand: a UiBox gives its EXPAND children the row's shares, and these begin at widths of
            // their own (FitTeamColumns), the same in every row
            var rh = new VisualElement { pickingMode = PickingMode.Ignore };
            rh.style.flexDirection = FlexDirection.Row;
            rh.style.alignItems = Align.Center;
            row.AddChild(rh);
            // the name's cell; a LEFT mark or BEST takes its room of it (in Godot it stands before the cell and moves the row's numbers)
            var cell = new UiBox(false) { Separation = 6 };
            if (sub == "LEFT") cell.AddChild(LeftMark());
            else if (best) cell.AddChild(BestChip());
            var nv = new UiBox(true) { Separation = -4, Alignment = UiBox.AlignmentMode.Center };
            UiLayout.SetSizeFlagsHorizontal(nv, UiLayout.SIZE_EXPAND_FILL);
            nv.style.flexBasis = 0f;
            var nl = UiKit.Ellipsis(UiKit.Label(who, fs, ink, "bold"));
            nl.name = "Name";
            nv.AddChild(nl);
            if (sub != "") nv.AddChild(UiKit.Label(sub, 17, sub == "YOU" ? UiKit.ACCENT_LINE : new Color(1f, 1f, 1f, 0.65f), "bold"));
            cell.AddChild(nv);
            cell.style.flexGrow = 0f;
            cell.style.flexShrink = 1f;
            cell.style.flexBasis = TEAM_NAME_W;
            cell.style.minWidth = 0f;
            rh.Add(cell);
            for (int i = 0; i < values.Length; i++)
            {
                var l = UiKit.Label(values[i], fs, ink, sub != "" ? "number" : "bold");
                l.name = "Value_" + i;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                l.style.overflow = Overflow.Hidden;
                l.style.flexGrow = 1f;
                l.style.flexShrink = 0f;
                rh.Add(l);
            }
            if (RowFriends) rh.Add(RowPlace(add));
            if (RowReports) rh.Add(RowPlace(report));
            return row;
        }

        /// <summary>SIZE_EXPAND_FILL with a stretch ratio in a row that is no UiBox: the ratios alone share the row's width, and a
        /// child whose share is less than its minimum keeps that, the others share the rest (BoxContainer's rule, and flex-grow's
        /// from a flex-basis of 0).</summary>
        static VisualElement Share(VisualElement e, float ratio, float minimum)
        {
            e.style.flexGrow = ratio;
            e.style.flexShrink = 1f;
            e.style.flexBasis = 0f;
            e.style.minWidth = minimum;
            return e;
        }

        // ---------------------------------------------------------------------------------------------- footer

        void BuildFooter()
        {
            var r = result;
            string tag = ResultsRules.Honour(r);
            if (tag != "")
            {
                var slot = new UiBox(false) { name = "HonourSlot", Alignment = UiBox.AlignmentMode.End };
                slot.pickingMode = PickingMode.Ignore;
                UiKit.Anchor(slot, 0.026f, 0.828f, 0.37f, 0.882f);
                page1.Add(slot);
                var tp = new UiPanel { name = "Honour" };
                var st = UiKit.Chamfer(UiKit.ACCENT, 10, 0, Color.clear, 14f, new[] { "tl", "br" }, 0f);
                st.ContentMarginTop = 2f;
                st.ContentMarginBottom = 2f;
                tp.Panel = st;
                tp.Draw += mgc =>
                {
                    var c = new PolyCanvas();
                    UiKit.DrawHazard(c, new Rect(tp.Size.x - 34f, tp.Size.y - 6f, 24f, 4f), 4f, UiColor.WithAlpha(UiKit.INK, 0.6f), Color.clear);
                    c.Paint(mgc);
                };
                var th = new UiBox(false) { Separation = 8 };
                var ic = UiKit.Icon(ResultsRules.HonourIcon(tag), 26f, UiKit.INK);
                UiLayout.SetSizeFlagsVertical(ic, UiLayout.SIZE_SHRINK_CENTER);
                th.AddChild(ic);
                th.AddChild(UiKit.Label(tag, 25, UiKit.INK, "heavy"));
                var hn = UiKit.Label(ResultsRules.HonourNote(tag, r), 17, UiColor.WithAlpha(UiKit.INK, 0.85f), "bold");
                hn.name = "HonourNote";
                th.AddChild(hn);
                tp.AddChild(th);
                slot.AddChild(tp);
            }
            // XP gained + level bar.
            long today = GV.Int(r.Get("day_xp", 0L)), week = GV.Int(r.Get("week_xp", 0L));     // (TODAY's, by itself: Save/DayBoard.cs)
            long xp = GV.Int(r.Get("xp", 0L)) + today + week;
            long total = game != null ? GV.Int(game.Profile.Get("xp", 0L)) : 0L;
            bool recorded = game != null && ReferenceEquals(game.LastResult, r);
            long before = recorded ? Math.Max(total - xp, 0L) : total;
            long after = before + xp;
            const int PER = GameState.XP_PER_LEVEL;
            long lvB = 1 + before / PER, lvA = 1 + after / PER;
            xpFrom = (float)(before % PER) / PER;
            xpTo = (float)(after % PER) / PER + (lvA - lvB);
            var xr = new UiBox(false) { name = "XpRow", Separation = 14 };
            xr.pickingMode = PickingMode.Ignore;
            UiKit.Anchor(xr, 0.026f, 0.88f, 0.37f, 0.96f);
            page1.Add(xr);
            BuildToday(tag != "");
            var xpl = UiKit.Shadowed(UiKit.Label("+" + xp + " XP", 32, xp > 0 ? UiKit.ACCENT : UiKit.TEXT_DIM, "number_italic"));
            xpl.name = "XpGain";
            xr.AddChild(xpl);
            var col = new UiBox(true) { Separation = 3, Alignment = UiBox.AlignmentMode.Center };
            UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
            xr.AddChild(col);
            var top = new UiBox(false);
            col.AddChild(top);
            levelLabel = UiKit.Label("LV " + lvB, 17, UiKit.TEXT, "bold");
            levelLabel.name = "LevelLabel";
            UiLayout.SetSizeFlagsHorizontal(levelLabel, UiLayout.SIZE_EXPAND_FILL);
            top.AddChild(levelLabel);
            if (today + week > 0)
            {
                var gift = UiKit.Label((today > 0 ? "TODAY +" + today : "") + (week > 0 ? (today > 0 ? "   " : "") + "WEEK +" + week : ""), 17, UiKit.GOLD, "heavy");
                gift.name = "XpToday";
                UiLayout.SetSizeFlagsHorizontal(gift, UiLayout.SIZE_EXPAND_FILL);
                top.AddChild(gift);
            }
            var note = UiKit.Label((after % PER) + " / " + PER + " XP", 17, UiKit.TEXT_DIM, "bold");
            note.name = "XpNote";
            top.AddChild(note);
            xpBar = new DrawnElement { name = "XpBar" };
            UiLayout.SetCustomMinimumSize(xpBar, new Vector2(0f, 12f));
            xpBar.OnDraw = DrawXp;
            col.AddChild(xpBar);
            xpFill = xpFrom;
            levelled = lvA != lvB;
            lvBefore = (int)lvB;
            if (levelled) page1.Add(LevelBand(lvB, lvA));
            // Buttons in the reference band.
            if (CupsHooks.Played.Length != 0) BuildBackToCup();         // (not in Godot: after a cup's match)
            else if (online) BuildOnline();
            else if ((team && teamOnline) || roomMatch) BuildTeamOnline();
            else
            {
                var ag = UiKit.HeroButton("PLAY AGAIN", 30, new Vector2(0f, 46f));
                ag.name = "PlayAgain";
                Place(ag, 0.661f, 0.819f);
                again = ag;
                ag.Pressed += PlayAgain;
                Add(ag);
            }
            var lobby = UiKit.Button(roomMatch ? "BACK TO ROOM" : "LOBBY", roomMatch ? 22 : 26, "light", new Vector2(0f, 46f));
            lobby.name = roomMatch ? "BackToRoom" : "Lobby";
            Place(lobby, 0.836f, 0.992f);
            lobby.Pressed += ToLobby;
            Add(lobby);
            lobbyButton = lobby;
            var go = UiKit.Button("CONTINUE", 26, "light", new Vector2(0f, 46f));
            go.name = "Continue";
            Place(go, 0.836f, 0.992f);
            go.Pressed += () => ShowPage(2);
            Add(go);
            continueButton = go;
            BuildPaid();
            ShowPage(1);
        }

        /// <summary>LEVEL n over the XP's row, with the frame that level brings beside it: made with the page, shown for LEVEL_BAND_S as the
        /// bar passes the level with its own rising sound, and gone by itself or with a tap anywhere.</summary>
        UiPanel LevelBand(long before, long level)
        {
            levelBand = new UiPanel { name = "LevelBand", Panel = UiKit.Chamfer(UiColor.WithAlpha(UiKit.INK, 0.97f), 14, 0, Color.clear, 0f) };
            levelBand.pickingMode = PickingMode.Ignore;
            UiKit.Anchor(levelBand, 0.026f, 0.882f, 0.37f, 0.992f);
            string frame = LobbyHooks.LevelFrames ? LevelFrames.New(before, level) : "";
            var l = UiKit.Label("LEVEL " + level, 48, UiKit.ACCENT_LINE, "heavy");
            l.name = "LevelBandText";
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            int next = LobbyHooks.LevelFrames ? LevelFrames.Next(level) : -1;
            if (frame == "" && next < 0)
                levelBand.AddChild(l);
            else if (frame == "")
            {
                var words = new UiBox(true) { Separation = -8, Alignment = UiBox.AlignmentMode.Center };
                words.pickingMode = PickingMode.Ignore;
                l.style.fontSize = 40;
                words.AddChild(l);
                var says = UiKit.Label(LevelFrames.NAMES[next] + " FRAME AT LEVEL " + LevelFrames.LEVELS[next], 18, UiKit.GOLD, "heavy");
                says.name = "LevelBandNext";
                says.style.unityTextAlign = TextAnchor.MiddleCenter;
                words.AddChild(says);
                levelBand.AddChild(words);
            }
            else
            {
                var row = new UiBox(false) { Separation = 14, Alignment = UiBox.AlignmentMode.Center };
                row.pickingMode = PickingMode.Ignore;
                var pic = new DrawnElement { name = "LevelBandFrame" };
                UiLayout.SetCustomMinimumSize(pic, new Vector2(66f, 66f));
                UiLayout.SetSizeFlagsVertical(pic, UiLayout.SIZE_SHRINK_CENTER);
                Sprite face = Login.AvatarTexture(GameState.ShownAvatar(game != null ? GV.Str(game.Profile.Get("avatar", "")) : null));
                pic.OnDraw = (ci, s) =>
                {
                    var room = new Rect(Vector2.zero, s);
                    if (face != null) ci.DrawTextureRectRegion(face.texture, LevelFrame.Opening(room), Login.UvOf(face, new Rect(Vector2.zero, face.rect.size)), Color.white);
                    LevelFrame.Draw(ci, level, room);
                };
                row.AddChild(pic);
                var words = new UiBox(true) { Separation = -8, Alignment = UiBox.AlignmentMode.Center };
                words.pickingMode = PickingMode.Ignore;
                l.style.fontSize = 40;
                words.AddChild(l);
                var says = UiKit.Label("NEW FRAME: " + frame, 18, UiKit.GOLD, "heavy");
                says.name = "LevelBandNew";
                says.style.unityTextAlign = TextAnchor.MiddleCenter;
                words.AddChild(says);
                row.AddChild(words);
                levelBand.AddChild(row);
            }
            UiLayout.SetVisible(levelBand, false);
            return levelBand;
        }

        void ShowLevelBand()
        {
            VisualElement band = levelBand, words = levelBand.Q<Label>("LevelBandText");
            UiLayout.SetVisible(band, true);
            UiKit.Play(LEVEL_SOUND, -6.0);
            tweens.Create().Property(() => 1.3f, s => words.style.scale = new Scale(new Vector3(s, s, 1f)), 1f, 0.25, 0.0, UiTween.Ease.BackOut);
            tweens.Create().Interval(LEVEL_BAND_S - 0.2).Property(() => 1f, a => band.style.opacity = a, 0f, 0.2)
                .Callback(() => UiLayout.SetVisible(band, false));
            RegisterCallback<PointerDownEvent>(_ => EndLevelBand(), TrickleDown.TrickleDown);
        }

        public void EndLevelBand() => UiLayout.SetVisible(levelBand, false);

        /// <summary>_place: a button in the 0.88-0.96 H band between two shares of the width.</summary>
        static void Place(VisualElement c, float x0, float x1) => UiKit.Anchor(c, x0, 0.88f, x1, 0.96f);

        /// <summary>show_page(n): 1 or 2: CONTINUE on page 1, LOBBY on page 2.</summary>
        public void ShowPage(int n)
        {
            Page = Mathf.Clamp(n, 1, 2);
            if (page1 != null) UiLayout.SetVisible(page1, Page == 1);
            if (page2 != null) UiLayout.SetVisible(page2, Page == 2);
            hero?.SetActive(Page == 1);          // UPDATE_WHEN_VISIBLE: the hero is filmed only while page 1 shows
            if (continueButton != null) UiLayout.SetVisible(continueButton, Page == 1);
            if (lobbyButton != null) UiLayout.SetVisible(lobbyButton, Page == 2);
            if (Page == 2 && page2 != null)
            {
                page2.style.opacity = 0f;
                tweens.Create().Property(() => 0f, a => page2.style.opacity = a, 1f, 0.2);
            }
        }

        void PlayAgain()
        {
            if (again == null || again.Disabled || CupFirst()) return;
            again.Disabled = true;
            // [sp-e2e] a match on the match server (TakeServerRematch) searches its next one on a new ticket even though the
            // lobby loaded it as an online match (Lobby.LoadMatch(true): game.Online); only a match over a session (a
            // phone's own or LAN) is paired again in the lobby
            if (game != null && game.Online && !serverAgain)
            {
                ToLobby();           // (a match without internet: the next one is paired in the lobby)
                return;
            }
            StartMatch();
        }

        /// <summary>Loading.start_match(get_tree().current_scene): the next match loads, its card (the mode, the chips, a tip, the progress line)
        /// on top of these results and run by their frame; the card goes on to the arena's scene itself. Godot's is a CanvasLayer over
        /// the whole screen: here it reaches under a camera cutout with the shades (ResultsScreen.Fit.cs).</summary>
        public void LoadMatch()
        {
            if (card != null) return;
            card = UI.Loading.StartMatch(this, viewport);
            shades.Add(card);
            ApplyCutout();
        }

        /// <summary>Android back: an open REPORT sheet, or a ban's notice over the results, closes; page 2 back to page 1; page 1 LOBBY, except
        /// while PLAY AGAIN's (or a rematch's) match loads.</summary>
        public void GoBack()
        {
            if (ReportHooks.Back() || BanNotice.Back()) return;       // an open REPORT sheet closes first
            if (!built) return;
            if (Page == 2)
            {
                ShowPage(1);
                return;
            }
            if ((again != null && again.Disabled) || loading) return;
            ToLobby();
        }

        // ---------------------------------------------------------------------------------------------- paid challenge

        void BuildPaid()
        {
            // G1, the paid guard: only the match of the paid challenge's own room (ResultDue), never a local one (a bot,
            // TRAINING or PLAY WITHOUT INTERNET: result "local")
            if (!Services.TryGet<ServerApi>(out var server) || !server.ResultDue() || GV.Truthy(result.Get("local", false))) return;
            var plate = new UiPanel { name = "PaidOutcome" };
            plate.pickingMode = PickingMode.Ignore;
            UiKit.Anchor(plate, 0.38f, 0.812f, 0.992f, 0.872f);
            var st = UiKit.Chamfer(new Color(0.06f, 0.045f, 0.02f, 0.9f), 10, 1, UiColor.WithAlpha(UiKit.ACCENT, 0.75f), 14f, new[] { "tl", "br" });
            st.ContentMarginTop = 2f;
            st.ContentMarginBottom = 2f;
            plate.Panel = st;
            Add(plate);
            var h = new UiBox(false) { Separation = 12 };
            plate.AddChild(h);
            // [sp-coins] F13: PaidTrophy draws prize_banner.gd's draw_trophy (its glint every GLINT_S) and draw_burst (the
            // diamonds of a prize won), PaidArt's ports; PaidGem is lobby_coins.gd gem_icon(30) (CoinsDraw.GemIcon)
            VisualElement trophy = CoinsDraw.Drawn(34f, DrawPaidTrophy, "PaidTrophy");
            UiLayout.SetSizeFlagsVertical(trophy, UiLayout.SIZE_FILL);
            paidFx = trophy.Q<Canvas2D>();
            h.AddChild(trophy);
            long fee = GV.Int(server.Paid.Get("fee", 0L));
            var cap = UiKit.Label(GStr.Format(PAID_CAPTION_FMT, fee), 17, UiKit.TEXT_DIM, "bold");      // [sp-coins] invariant
            cap.style.unityTextAlign = TextAnchor.MiddleLeft;           // [sp-coins] vertical_alignment CENTER
            UiLayout.SetSizeFlagsVertical(cap, UiLayout.SIZE_FILL);                                   // [sp-coins]
            h.AddChild(cap);
            VisualElement gem = CoinsDraw.GemIcon(30f);                                               // [sp-coins]
            gem.name = "PaidGem";
            UiLayout.SetVisible(gem, false);
            paidGem = gem;
            h.AddChild(gem);
            paidLine = UiKit.Ellipsis(UiKit.Label(ServerApi.WAITING_LINE, 22, UiKit.TEXT, "heavy"));
            paidLine.name = "PaidLine";
            paidLine.style.unityTextAlign = TextAnchor.MiddleLeft;      // [sp-coins] vertical_alignment CENTER
            UiLayout.SetSizeFlagsHorizontal(paidLine, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(paidLine, UiLayout.SIZE_FILL);                              // [sp-coins]
            h.AddChild(paidLine);
            bool invalid = GV.Truthy(result.Get("invalid", false));
            long mine = ResultsRules.PaidTeam(team && game != null ? game.TeamMatch : new GDict(), GV.Int(server.Paid.Get("team", -1L)));
            server.ReportResult(ServerApi.WinTeam(GV.Truthy(result.Get("won", false)), GV.Truthy(result.Get("draw", false)), invalid, mine), invalid, OnPaidLine);
        }

        /// <summary>LobbyCoins.GEM_BLUE (CoinsDraw.GEM_BLUE): the outcome line of a prize won.</summary>
        public static readonly Color GEM_BLUE = CoinsDraw.GEM_BLUE;

        /// <summary>[sp-coins] F13, _build_paid's caption: "PAID CHALLENGE  ·  ENTRY %d COINS" with Server.paid's fee.</summary>
        public const string PAID_CAPTION_FMT = "PAID CHALLENGE  \u00b7  ENTRY %d COINS";

        /// <summary>[sp-coins] F13, _build_paid's trophy.draw: PrizeBanner.draw_trophy (30 high, its glint fmod(_paid_age,
        /// GLINT_S)) and draw_burst (gems: the diamonds of a prize won, from the moment the line said it), at the centre.</summary>
        void DrawPaidTrophy(ICanvas2D ci, Vector2 s)
        {
            Vector2 c = s * 0.5f;
            PaidArt.DrawTrophy(ci, c, 30f, (float)PrizeBannerRules.Fmod(paidAge, PrizeBannerRules.GLINT_S));
            PaidArt.DrawBurst(ci, c, (float)(paidAge - paidWonAt), true);
        }

        /// <summary>_on_paid_line: the server's outcome line: a prize in the DIAMONDS' blue after our gem, grey for ENTRY LOST.</summary>
        public void OnPaidLine(string text)
        {
            if (paidLine == null) return;
            string was = paidLine.text;
            paidLine.text = text;
            Color col = UiKit.TEXT;
            bool won = ResultsRules.WonLine(text);
            if (won)
            {
                col = GEM_BLUE;
                if (!ResultsRules.WonLine(was)) paidWonAt = paidAge;
            }
            else if (text == "ENTRY LOST") col = UiKit.TEXT_DIM;
            if (paidGem != null) UiLayout.SetVisible(paidGem, won);
            paidLine.style.color = col;
        }

        // ---------------------------------------------------------------------------------------------- drawing and time

        void DrawXp(PolyCanvas ci, Vector2 s)
        {
            var pts = UiKit.ChamferPoints(new Rect(Vector2.zero, s), 5f, new[] { "br" });
            ci.DrawColoredPolygon(pts, new Color(0f, 0f, 0f, 0.55f));
            float w = s.x * Mathf.Clamp01(xpFill);
            if (w > 1f)
            {
                ci.DrawRect(new Rect(2f, 2f, w - 4f, s.y - 4f), UiKit.ACCENT);
                ci.DrawRect(new Rect(2f, 2f, w - 4f, 3f), new Color(1f, 0.95f, 0.75f));
            }
            float old = s.x * Mathf.Clamp01(xpFrom);
            if (old > 1f && !levelled) ci.DrawRect(new Rect(2f, 2f, old - 4f, s.y - 4f), new Color(0.85f, 0.6f, 0.05f));
            var line = new List<Vector2>(pts) { pts[0] };
            ci.DrawPolyline(line, new Color(1f, 1f, 1f, 0.25f), 1f);
        }

        // The medal's shapes live in fields: it is repainted every frame for VICTORY / DRAW and allocates nothing.
        const int RAYS = 18;
        Color[] medalPal;
        Vector2[][] medalRays;
        Vector2[][] medalWings;
        Color[][] medalWingCols;
        Vector2[] medalHexO, medalHexI, medalOutline;
        Color[] medalHexCols;
        Color medalHexInner = new Color(0.07f, 0.065f, 0.06f);

        void DrawMedal(PolyCanvas ci, Vector2 s)
        {
            if (medalPal == null)
            {
                medalPal = ResultsRules.Palette(kind);
                medalRays = new Vector2[RAYS][];
                for (int i = 0; i < RAYS; i++) medalRays[i] = new Vector2[3];
                medalWings = new Vector2[6][];
                medalWingCols = new Color[6][];
                for (int i = 0; i < 6; i++)
                {
                    medalWings[i] = new Vector2[4];
                    medalWingCols[i] = new Color[4];
                }
                medalHexO = new Vector2[6];
                medalHexI = new Vector2[6];
                medalOutline = new Vector2[7];
                medalHexCols = new Color[6];
            }
            Color light = medalPal[2], dark = medalPal[3];
            var c = new Vector2(s.x * 0.5f, 80f);
            bool shine = kind == "victory" || kind == "draw";
            if (shine)
            {
                for (int i = 0; i < RAYS; i++)
                {
                    float a = Mathf.PI * 2f * i / RAYS + (float)t * 0.15f;
                    float a2 = a + Mathf.PI * 2f / RAYS * 0.35f;
                    var ray = medalRays[i];
                    ray[0] = c;
                    ray[1] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 150f;
                    ray[2] = c + new Vector2(Mathf.Cos(a2), Mathf.Sin(a2)) * 150f;
                    ci.DrawColoredPolygon(ray, UiColor.WithAlpha(light, 0.10f));
                }
            }
            int w = 0;
            for (int side = 0; side < 2; side++)
            {
                float sgn = side == 0 ? -1f : 1f;
                for (int k = 0; k < 3; k++, w++)
                {
                    float y = c.y - 30f + k * 22f;
                    float x0 = c.x + sgn * (78f + k * 6f);
                    float bar = 92f - k * 22f;
                    var p = medalWings[w];
                    p[0] = new Vector2(x0, y);
                    p[1] = new Vector2(x0 + sgn * bar, y - 10f);
                    p[2] = new Vector2(x0 + sgn * (bar - 14f), y + 8f);
                    p[3] = new Vector2(x0, y + 14f);
                    var col = medalWingCols[w];
                    col[0] = light;
                    col[1] = Color.Lerp(light, dark, 0.4f);
                    col[2] = dark;
                    col[3] = dark;
                    ci.DrawPolygon(p, col);
                }
            }
            for (int i = 0; i < 6; i++)
            {
                float a = Mathf.PI * 2f * i / 6f + Mathf.PI / 6f;
                medalHexO[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 78f;
                medalHexI[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 64f;
                medalHexCols[i] = Color.Lerp(light, dark, Mathf.Clamp01((Mathf.Sin(a) + 1f) * 0.5f));
                medalOutline[i] = medalHexO[i];
            }
            medalOutline[6] = medalHexO[0];
            ci.DrawPolygon(medalHexO, medalHexCols);
            ci.DrawColoredPolygon(medalHexI, medalHexInner);
            var em = UiKit.Texture("emblem.png");
            if (em != null)
            {
                Color tint = kind == "victory" ? Color.white : (kind != "invalid" ? new Color(0.75f, 0.75f, 0.78f) : new Color(1f, 0.5f, 0.45f));
                ci.DrawTextureRectRegion(em, new Rect(c - new Vector2(56f, 56f), new Vector2(112f, 112f)), new Rect(0f, 0f, 1f, 1f), tint);
            }
            DrawLight(ci, c);
            ci.DrawPolyline(medalOutline, new Color(1f, 1f, 1f, 0.5f), 2f, true);
        }

        /// <summary>_process: the intro, the XP bar, the rematch timers, the medal's rays and the paid line's burst, once a frame.</summary>
        public void Process(double delta)
        {
            if (!built) return;
            t += delta;
            tweens.Step(delta);
            if (paidFx != null)
            {
                paidAge += delta;
                paidFx.QueueRedraw();
            }
            StepIntro(delta);                  // (and the XP bar: ResultsScreen.Moves.cs)
            StepRematch();
            if (medal != null && (kind == "victory" || kind == "draw")) medal.MarkDirtyRepaint();
            again?.MarkDirtyRepaint();
            card?.Process(delta);
        }
    }
}
