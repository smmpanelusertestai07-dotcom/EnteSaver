// HudPanels (hud lane): scripts/hud_panels.gd (main), the in-match HUD's overlay panels, drawn above everything else
// (the minimap too):
//  - the pre-round weapon pick: an ink plate, a header that names the rounds the pick holds
//    for (pick_header), "| GUN", a 6-column grid of gun cards (the gun in colour, name, class; the choice outlined in
//    light teal with a tick), what the choice does in a fight (Unity only: GunFacts' five bars as on the page GUNS, the
//    magazine as its rounds), how far it is for and its attachments as chips, a countdown and a teal SELECT. The cards stand by
//    kind (SHELF: not the order of the options, which are the numbers a match is played with). It calls on_pick exactly
//    once: SELECT confirms the choice, so does the timer. No X in a match (Unity only, Tools/ported_from/pages.txt: it
//    did what SELECT does); against the target dummy it has one. A 1 vs 1 adds the ROUNDS strip (a disc per round: blue the
//    rounds this player picks for, orange the other's, the pair being picked ringed) and greys the guns on
//    cooldown (a clock glyph and "n Rounds"; a tap does nothing). The GUN row says what the choice is for and how many
//    hits it needs (Unity only);
//  - while the other side picks (`watch`: the picker's name) no window but a strip in the top middle (Unity only): who picks,
//    for which rounds, the guns that rest, the seconds. It takes no finger, so the stick and every button work; the HUD closes
//    it once the pick arrives, and the gun taken is shown in it for a moment;
//  - the scoreboard (the arena's ScoreboardRows), clear of the widgets in Avoid (the minimap and the weapon panel):
//    narrower on 16:9, its header and columns shrinking to fit. DUO / SQUAD: grouped by team, BLUE (the player's)
//    then ORANGE, under their bands with the rounds won; STATUS, KILLS, KNOCKS, REVIVES, DAMAGE, HP.
// The HUD sends taps here first (Tap returns true when a panel used the tap). Per frame nothing is allocated: the
// texts are made when a panel opens, when the choice changes (the stat panel) and when the rows come (every 0.25 s).
// Its look is the menus' (Tools/ported_from/look.txt, THE MATCH SCREEN'S MARKS): plates and cards with the upper left corner
// cut, words that say what they mean (FIRST TO n).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed class HudPanels
    {
        public static readonly IReadOnlyDictionary<string, string> CLASS_NAMES = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AR"] = "ASSAULT RIFLE", ["SMG"] = "SUBMACHINE GUN", ["SG"] = "SHOTGUN", ["PISTOL"] = "PISTOL",
            ["DMR"] = "MARKSMAN RIFLE", ["SNIPER"] = "SNIPER RIFLE", ["MELEE"] = "MELEE",
        };
        public const int COLS = 6;
        public const double CARD_H = 0.16;           // a gun card's height (HUD units)
        public const double STAT_ROW = 0.044;        // one row of the chosen gun's numbers: GunFacts' five bars and MAGAZINE, in two columns
        public const int STAT_ROWS = 3;
        /// The letters of the numbers' rows.
        const double STAT_TEXT = 0.025;
        /// The strip while the other side picks (HUD units): its size and place, and what it leaves at the sides.
        const double WAIT_W = 0.896, WAIT_H = 0.1, WAIT_TOP = 0.135, WAIT_SIDES = 0.98, WAIT_GROUND = 0.86;
        /// The gun the other side took: it grows in POP_S and is gone after TAKEN_S.
        public const double POP_S = 0.15, TAKEN_S = 0.75;
        /// The cards from left to right, row by row (COLS each), for the eye only: the rifles and the guns that shoot fast, then
        /// the ones for close by, then the ones for far away.
        static readonly string[] SHELF =
        {
            "ar", "ak", "groza", "smg", "bizon", "sks",
            "lever", "sg", "pistol", "m1917", "sniper", "kar98k",
        };
        /// How far a gun is for, by its RANGE of 100: below the first, below the second, from there on.
        const double MID_FROM = 40.0, FAR_FROM = 83.0, REACH_TEXT = 0.0215;
        static readonly string[] REACH = { "SHORT RANGE", "MID RANGE", "LONG RANGE" };
        static readonly Color[] ReachGround = { UiKit.TEXT, UiKit.GOLD, UiKit.ACCENT };
        static readonly int RangeStat = Array.IndexOf(HudKit.STATS, "RANGE");
        /// The pick's plate and its cards: next to nothing of the arena behind them shows (the scoreboard lets more through).
        static readonly Color PICK_BG = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.98f), PICK_CARD = UiColor.WithAlpha(UiKit.CARD, 0.98f);

        static readonly Color Grey = new Color(0.72f, 0.76f, 0.82f);
        static readonly Color HeadGrey = new Color(0.7f, 0.74f, 0.8f);
        static readonly Color OutRed = new Color(1f, 0.4f, 0.35f);
        /// The house cut of the panel and of its cards and button (HUD units).
        const double CUT = 0.03, CARD_CUT = 0.018;
        static readonly string[] Cols = { "ROUNDS", "KILLS", "DAMAGE", "HEADSHOTS", "ACCURACY", "HP" };
        static readonly string[] TeamCols = { "STATUS", "KILLS", "KNOCKS", "REVIVES", "DAMAGE", "HP" };
        static readonly TextPart[] BothUse =
        {
            new TextPart("BOTH PLAYERS GET ", new Color(0.72f, 0.76f, 0.82f)), new TextPart("THIS GUN", UiKit.ACCENT_LINE),
        };
        static readonly TextPart[] OwnPick =
        {
            new TextPart("EVERY PLAYER PICKS ", new Color(0.72f, 0.76f, 0.82f)), new TextPart("THEIR OWN GUN", UiKit.ACCENT_LINE),
        };
        static readonly string[] RoundsWon = new string[32];

        HUD hud;
        IArenaView arena;
        Canvas2D canvas;

        bool pickOpen;
        readonly List<string> pickOptions = new List<string>(16);
        string pickChoice = "";
        double pickLeft, pickTotal = 1.0;
        int pickRound = 1;
        readonly Dictionary<string, int> pickCooldown = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly List<bool> pickStrip = new List<bool>(9);
        string pickWatch = "";
        int pickLast;
        bool boardOpen;
        readonly List<Rect> avoid = new List<Rect>(2);
        Action<string> pickCb;
        bool pickDone = true;
        double anim;
        double rowsT;
        int flashCard = -1;
        bool flashSelect;
        double flashT;
        bool loggedRows;

        // the pick's texts, made when it opens
        TextPart[] header = new TextPart[0];
        string stripNote = "";
        // the strip while the other side picks: who, for which rounds, the guns that rest; then the gun that was taken
        TextPart[] waitWho = new TextPart[0], waitFor = new TextPart[0];
        readonly List<string> waitRests = new List<string>(4);
        string takenGun = "", takenName = "";
        double takenT;
        readonly Dictionary<string, string> resting = new Dictionary<string, string>(StringComparer.Ordinal);
        // the chosen gun's, made when the choice changes (_stats_for)
        string statsId = "-";
        GunFacts facts;
        int reach;                             // (REACH's place)
        TextPart[] magParts = new TextPart[0];
        string shortWords = "";                // what the gun is for, in five words (GunWords)
        TextPart[] hitParts = new TextPart[0]; // how many hits it needs
        readonly List<string> chipNames = new List<string>(4), chipEffects = new List<string>(4);
        // the board's, made when it opens or what they show changes, and when the rows come
        readonly List<BoardRow> rows = new List<BoardRow>(8);
        TextPart[] titleFull = new TextPart[0], titleShort = new TextPart[0], rightParts = new TextPart[0];
        string titleMode, titleMap;
        int titleRound = -1, titleGoal = -1;

        /// A scoreboard row's texts (scoreboard_rows' dictionary as drawn).
        sealed class BoardRow
        {
            public string Name = "", NameUpper = "", Status = "up", StatusUpper = "UP";
            public bool Me, Alive, Ally;
            public double Hp, HpMax = 200.0;
            public readonly string[] Vals = new string[6];
            public readonly string[] TeamVals = new string[6];
        }

        /// The HUD whose size, layout and arena the panels use.
        public void Bind(HUD h, IArenaView a)
        {
            hud = h;
            arena = a;
        }

        /// The panels' element (an absolute full-screen canvas over the HUD and its minimap) drawn with `fonts`.
        public VisualElement MakeElement(IUiFonts fonts) => canvas = Canvas2D.ForMatch(fonts, "Panels", DrawOn);

        Vector2 ownSize = new Vector2(UiRoot.VIEWPORT_WIDTH, UiRoot.VIEWPORT_HEIGHT);

        /// Control.size: the HUD's (a full-screen child of it); set by hand without a HUD (the tests).
        public Vector2 Size
        {
            get => hud != null ? hud.Size : ownSize;
            set => ownSize = value;
        }

        // ------------------------------------------------------------------ what the HUD reads

        /// visible: a panel is open (the HUD sends it the taps first). The strip of the other side's pick is none: the stick and
        /// every button work under it.
        public bool Visible => pickOpen || boardOpen;

        /// The gun of the coming rounds is being picked, here or by the other side: the top middle is taken (the window, or the
        /// strip until the gun it shows at its end is gone).
        public bool PickOpen => pickOpen || Watching || takenT > 0.0;
        public string PickChoice => pickChoice;
        public double PickLeft => pickLeft;
        public bool BoardOpen => boardOpen;
        public int PickRound => pickRound;
        public int PickLast => pickLast;
        public IReadOnlyList<string> PickOptions => pickOptions;
        public IReadOnlyList<TextPart> Header => header;

        /// watching(): the other side picks: a strip in the top middle, no window.
        public bool Watching => pickWatch != "";

        /// The gun the other side took, while the strip shows it ("": none).
        public string Taken => takenT > 0.0 ? takenGun : "";

        /// avoid: screen rects the scoreboard keeps clear of (set by the HUD).
        public void SetAvoid(Rect a, Rect b)
        {
            avoid.Clear();
            avoid.Add(a);
            avoid.Add(b);
        }

        // ------------------------------------------------------------------ the weapon pick

        /// open_pick: `watch` the picker's name when this side only watches (no choice, no callback); `last` the match's
        /// last round, for the header's pair of rounds (0: "PICK YOUR GUN").
        public void OpenPick(IReadOnlyList<string> options, string preselect, double seconds, Action<string> onPick, int roundIndex = 1,
            IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null, string watch = "", int last = 0)
        {
            FrameMarks.Set(FrameMarks.Page);
            pickOptions.Clear();
            if (options != null)
                pickOptions.AddRange(options);
            if (pickOptions.Count == 0)
                pickOptions.Add(HudKit.DEFAULT_PICK);
            pickCooldown.Clear();
            resting.Clear();
            if (cooldown != null)
            {
                foreach (KeyValuePair<string, int> e in cooldown)
                {
                    pickCooldown[e.Key] = e.Value;
                    resting[e.Key] = GV.Str((long)e.Value) + " Round" + (e.Value == 1 ? "" : "s");
                }
            }
            pickStrip.Clear();
            if (strip != null)
                pickStrip.AddRange(strip);
            pickWatch = watch ?? "";
            pickLast = last;
            preselect ??= "";
            pickChoice = pickOptions.Contains(preselect) && !pickCooldown.ContainsKey(preselect) ? preselect : pickOptions[0];
            if (pickCooldown.ContainsKey(pickChoice))
            {
                foreach (string o in pickOptions)
                {
                    if (!pickCooldown.ContainsKey(o))
                    {
                        pickChoice = o;
                        break;
                    }
                }
            }
            takenT = 0.0;
            if (pickWatch != "")
                pickChoice = "";               // (the other side chooses: nothing is marked here)
            Shelve(pickOptions);               // (only now: the first free gun above is the match's, in the options' own order)
            pickTotal = Math.Max(seconds, 0.1);
            pickLeft = pickTotal;
            pickRound = roundIndex;
            pickCb = pickWatch != "" ? null : onPick;
            pickDone = pickWatch != "";
            pickOpen = pickWatch == "";
            anim = 0.0;
            if (pickOpen)
            {
                boardOpen = false;
                header = PickHeader(pickRound, pickLast, OwnPicks);
                stripNote = "THE GUN YOU PICK RESTS FOR THE " + GV.Str(RoundRules.COOLDOWN_ROUNDS) + " ROUNDS AFTER";
            }
            else
                WaitTexts();
            QueueRedraw();
        }

        /// The cards' order: SHELF's, whatever has no place there behind it as it came. No list is made (a pick opens in a match).
        static void Shelve(List<string> ids)
        {
            int at = 0;
            foreach (string id in SHELF)
            {
                int i = ids.IndexOf(id, at);
                if (i < 0)
                    continue;
                ids.RemoveAt(i);
                ids.Insert(at++, id);
            }
        }

        /// The place of gun `id`'s card (-1: it has none).
        public int CardOf(string id) => pickOptions.IndexOf(id);

        /// Whether the page has an X: only where it can be closed without a pick being made for good (the target dummy's page,
        /// which opens again at any time).
        public bool CanClose => pickLast <= 0 && !OwnPicks;

        /// close_pick: the panel closes without a callback (the arena picked for the player, or the pick watched arrived: then
        /// the strip shows the gun for TAKEN_S more, as long as nobody fights yet).
        public void ClosePick()
        {
            string gun = Watching && arena != null && arena.Phase == 0 ? arena.PickedWeapon ?? "" : "";
            pickDone = true;
            pickCb = null;
            pickOpen = false;
            pickWatch = "";
            if (!HudKit.Has(gun))
                return;
            takenGun = gun;
            takenName = HudKit.Name(gun);
            takenT = TAKEN_S;
            HUD.Play("ui_select", -6.0);
        }

        /// The strip's texts, made when it opens: who picks ("REX IS PICKING"), for which rounds and for whom, the guns that rest.
        void WaitTexts()
        {
            var name = new Color(1.0f, 0.72f, 0.52f);
            waitWho = new[] { new TextPart(GStr.ToUpper(pickWatch), name), new TextPart(" IS PICKING", Color.white) };
            string span = pickLast > 0 ? RoundRules.PickSpan(pickRound, pickLast) : "";
            waitFor = new[] { new TextPart(span.Length != 0 ? span + "  " : "", UiKit.ACCENT_LINE), new TextPart("ONE GUN FOR BOTH", Grey) };
            waitRests.Clear();
            foreach (string id in pickOptions)
                if (pickCooldown.ContainsKey(id))
                    waitRests.Add(id);
        }

        /// pick_header: the header as text parts. The picker "PICK FOR ROUNDS 1-2" (a pair cut short by the match's last
        /// round "PICK FOR ROUND 9"), DUO / SQUAD (`own`: every fighter picks for its round) "PICK YOUR GUN FOR ROUND n",
        /// the target dummy (`last` 0) "PICK YOUR GUN".
        public static TextPart[] PickHeader(int r, int last, bool own = false)
        {
            Color white = Color.white;
            if (own)
                return new[] { new TextPart("PICK YOUR GUN FOR ", white), new TextPart("ROUND " + GV.Str((long)r), UiKit.ACCENT_LINE) };
            if (last <= 0)
                return new[] { new TextPart("PICK YOUR GUN", white) };
            return new[] { new TextPart("PICK FOR ", white), new TextPart(RoundRules.PickSpan(r, last), UiKit.ACCENT_LINE) };
        }

        /// finish_pick: on_pick once, with the current choice, and the panel closes.
        public void FinishPick()
        {
            if (pickDone)
                return;
            pickDone = true;
            pickOpen = false;
            Action<string> cb = pickCb;
            pickCb = null;
            HUD.Play("ui_click", -4.0);
            cb?.Invoke(pickChoice);
        }

        /// select(id): a gun of the grid that is not resting becomes the choice.
        public void Select(string id)
        {
            if (pickOptions.Contains(id) && !pickCooldown.ContainsKey(id))
                pickChoice = id;
        }

        // ------------------------------------------------------------------ the scoreboard

        public void OpenBoard()
        {
            if (pickOpen)
                return;
            boardOpen = true;
            FrameMarks.Set(FrameMarks.Page);
            rowsT = 0.0;
            anim = 0.0;
            HUD.Play("ui_select", -8.0);
        }

        public void CloseBoard()
        {
            boardOpen = false;
        }

        /// ring_seconds: what the pick's ring shows: the prep clock (what the top clock reads) while the arena is in its
        /// prep, else the panel's own time left.
        public double RingSeconds()
        {
            if (arena != null && arena.Phase == 0)
                return Math.Min(arena.PrepLeft, pickTotal);
            return pickLeft;
        }

        /// tick: `delta` the game's time (the pick's timer follows the prep clock), `real` unscaled time (the animation).
        public void Tick(double delta, double real)
        {
            anim += real;
            flashT -= real;
            takenT -= real;
            if (pickOpen && !pickDone)
            {
                pickLeft -= delta;
                if (pickLeft <= 0.0)
                {
                    pickLeft = 0.0;
                    FinishPick();
                }
            }
            else if (Watching)
            {
                pickLeft = Math.Max(pickLeft - delta, 0.0);     // (the seconds run; the picker's phone picks)
            }
            if (boardOpen && arena != null)
            {
                rowsT -= real;
                if (rowsT <= 0.0)
                {
                    rowsT = 0.25;
                    FetchRows();
                }
            }
        }

        /// Its canvas asks for a redraw (the HUD, in every frame, a closed panel's too: the last drawing goes. HUD.QueueRedraws).
        public void QueueRedraw() => canvas?.QueueRedraw();

        void FetchRows()
        {
            IReadOnlyList<GDict> got;
            try
            {
                got = arena.ScoreboardRows();
            }
            catch (NotSupportedException e)
            {
                if (!loggedRows)
                {
                    loggedRows = true;
                    Debug.Log("WolfArena: the scoreboard shows its stand-in rows: " + e.Message);
                }
                got = null;
            }
            rows.Clear();
            if (got == null)
                return;
            for (int i = 0; i < got.Count; i++)
                rows.Add(MakeRow(got[i]));
        }

        static BoardRow MakeRow(GDict row)
        {
            var b = new BoardRow
            {
                Name = GV.Str(row.Get("name", "?")), Me = GV.Truthy(row.Get("me", false)), Alive = GV.Truthy(row.Get("alive", true)),
                Hp = GV.Float(row.Get("hp", 0L)), HpMax = GV.Float(row.Get("hp_max", 200.0)),
            };
            b.NameUpper = GStr.ToUpper(b.Name);
            b.Ally = GV.Truthy(row.Get("ally", b.Me));
            b.Status = GV.Str(row.Get("status", b.Alive ? "up" : "out"));
            b.StatusUpper = GStr.ToUpper(b.Status);
            b.Vals[0] = GV.Str(row.Get("rounds", 0L));
            b.Vals[1] = GV.Str(row.Get("kills", 0L));
            b.Vals[2] = GV.Str(row.Get("damage", 0L));
            b.Vals[3] = GV.Str(row.Get("headshots", 0L));
            b.Vals[4] = row.Has("accuracy") ? GV.Str(GV.Int(row["accuracy"])) + "%" : "-";     // (online nobody tells another's shots)
            b.Vals[5] = GV.Str(row.Get("hp", 0L));
            b.TeamVals[0] = b.StatusUpper;
            b.TeamVals[1] = b.Vals[1];
            b.TeamVals[2] = GV.Str(row.Get("knocks", 0L));
            b.TeamVals[3] = GV.Str(row.Get("revives", 0L));
            b.TeamVals[4] = b.Vals[2];
            b.TeamVals[5] = b.Status == "up" ? b.Vals[5] : "-";
            return b;
        }

        /// The rows drawn when the arena has none (yet): YOU and BOT at full health.
        static readonly BoardRow[] StandIn = MakeStandIn();

        static BoardRow[] MakeStandIn()
        {
            GDict Row(string name, bool me) => new GDict
            {
                ["name"] = name, ["me"] = me, ["alive"] = true, ["hp"] = 200L, ["kills"] = 0L, ["damage"] = 0L, ["headshots"] = 0L,
                ["accuracy"] = 0L, ["rounds"] = 0L,
            };
            return new[] { MakeRow(Row("YOU", true)), MakeRow(Row("BOT", false)) };
        }

        /// The board's rows now (scoreboard_rows, at most 0.25 s old), as drawn.
        public int RowCount => rows.Count;

        // ------------------------------------------------------------------ geometry

        double U() => HudLayout.Unit(new GVec2(Size.x, Size.y));

        public Rect PickRect()
        {
            double u = U();
            Vector2 size = Size;
            double x0 = 0.025 * u;
            double w = Math.Min(1.42 * u, size.x - x0 - 0.56 * u);
            int rowsN = CardRows();
            double sh = StatsH();
            double h = u * (0.08 + 0.06 + rowsN * CARD_H + (rowsN - 1) * 0.018 + 0.1) + StripH() + sh + u * (sh > 0.0 ? 0.016 : 0.03);
            double y0 = GMath.Clampf((size.y - h) * 0.5 - 0.03 * size.y, 0.105 * size.y, Math.Max(size.y - h - 4.0, 0.105 * size.y));
            return new Rect((float)x0, (float)y0, (float)w, (float)h);
        }

        int CardRows() => Math.Max(1, (int)Math.Ceiling(pickOptions.Count / (double)COLS));

        /// strip_h: the ROUNDS strip's height (0 without one: DUO / SQUAD, the target dummy).
        public double StripH() => pickStrip.Count > 0 ? 0.07 * U() : 0.0;

        /// stats_h: the numbers' height with the gap over them.
        public double StatsH() => (0.022 + STAT_ROWS * STAT_ROW) * U();

        /// The strip while the other side picks: in the top middle under the score, where the prep's own words stand without it,
        /// and as wide as the voice's column and the gun's panel beside it leave.
        public Rect WaitRect()
        {
            double u = U();
            double w = Math.Min(WAIT_W * u, Size.x - WAIT_SIDES * u);
            return new Rect((float)((Size.x - w) * 0.5), (float)(WAIT_TOP * u), (float)w, (float)(WAIT_H * u));
        }

        /// stats_rect: the chosen gun's numbers under the cards: two columns of STAT_ROWS rows.
        public Rect StatsRect()
        {
            double u = U();
            Rect r = PickRect();
            int rowsN = CardRows();
            double top = r.y + 0.14 * u + StripH() + (rowsN * CARD_H + (rowsN - 1) * 0.018 + 0.022) * u;
            return new Rect((float)(r.x + 0.03 * u), (float)top, (float)(r.width - 0.06 * u), (float)(STAT_ROWS * STAT_ROW * u));
        }

        /// The row of bar `i` of GunFacts.BARS (its question, the bar, the number); the place after the last bar is MAGAZINE's.
        public Rect StatRect(int i) => GunBars.Row(StatsRect(), i, 2, (float)(STAT_ROW * U()));

        /// strip_disc(r): the centre of the ROUNDS strip's disc for round `r` (1-based).
        public Vector2 StripDisc(int r)
        {
            double u = U();
            Rect pr = PickRect();
            return new Vector2((float)(pr.x + 0.2 * u + (r - 1) * 0.06 * u), (float)(pr.y + 0.08 * u + StripH() * 0.5));
        }

        Vector2 CardSize()
        {
            double u = U();
            Rect r = PickRect();
            double gap = 0.018 * u;
            return new Vector2((float)((r.width - 0.05 * u - gap * (COLS - 1)) / COLS), (float)(CARD_H * u));
        }

        public Rect CardRect(int i)
        {
            double u = U();
            Rect r = PickRect();
            Vector2 cs = CardSize();
            double gap = 0.018 * u;
            double top = r.y + 0.14 * u + StripH();
            return new Rect((float)(r.x + 0.025 * u + (i % COLS) * (cs.x + gap)), (float)(top + (i / COLS) * (cs.y + gap)), cs.x, cs.y);
        }

        public Rect SelectRect()
        {
            double u = U();
            Rect r = PickRect();
            var bs = new Vector2((float)(0.26 * u), (float)(0.072 * u));
            return new Rect((float)(r.xMax - 0.025 * u - bs.x), (float)(r.yMax - 0.024 * u - bs.y), bs.x, bs.y);
        }

        public Rect PickCloseRect()
        {
            double u = U();
            Rect r = PickRect();
            var c = new Vector2((float)(r.xMax - 0.045 * u), (float)(r.y + 0.042 * u));
            float h = (float)(0.032 * u);
            return new Rect(c.x - h, c.y - h, (float)(0.064 * u), (float)(0.064 * u));
        }

        /// team_board: a team arena's board (grouped by team).
        public bool TeamBoard() => HUD.TeamWanted(arena);

        /// The 1 vs 1's pick or a team arena's (arena is TeamArena: every fighter picks its own gun). The Arena is an
        /// ITeamArenaView in every mode (team size 0 in the 1 vs 1), so its team size tells it, as the board's.
        bool OwnPicks => HUD.TeamWanted(arena);

        /// board_row_h: the board's row height in HUD units.
        public double BoardRowH()
        {
            if (!TeamBoard())
                return 0.085;
            return rows.Count > 4 ? 0.056 : 0.07;
        }

        public Rect BoardRect()
        {
            double u = U();
            Vector2 size = Size;
            double h = (0.155 + Math.Max(rows.Count, 2) * BoardRowH() + (TeamBoard() ? 0.09 : 0.0) + 0.085) * u;
            double y0 = 0.17 * size.y;
            double lo = 0.05 * u;
            double hi = size.x - 0.05 * u;
            for (int i = 0; i < avoid.Count; i++)
            {
                Rect r = avoid[i];
                if (r.yMax <= y0 || r.y >= y0 + h)
                    continue;
                if (r.center.x < size.x * 0.5)
                    lo = Math.Max(lo, r.xMax + 0.02 * u);
                else
                    hi = Math.Min(hi, r.x - 0.02 * u);
            }
            double w = GMath.Clampf(hi - lo, 0.8 * u, 1.34 * u);
            double x = GMath.Clampf((size.x - w) * 0.5, lo, Math.Max(hi - w, lo));
            return new Rect((float)x, (float)y0, (float)w, (float)h);
        }

        public Rect BoardCloseRect()
        {
            double u = U();
            Rect r = BoardRect();
            var c = new Vector2((float)(r.xMax - 0.045 * u), (float)(r.y + 0.045 * u));
            float h = (float)(0.034 * u);
            return new Rect(c.x - h, c.y - h, (float)(0.068 * u), (float)(0.068 * u));
        }

        static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

        // ------------------------------------------------------------------ input

        /// tap(pos): true when a panel used the tap.
        public bool Tap(Vector2 pos)
        {
            if (pickOpen)
            {
                if (PickRect().Contains(pos))
                {
                    if (Grow(SelectRect(), 4f).Contains(pos) || (CanClose && Grow(PickCloseRect(), 6f).Contains(pos)))
                    {
                        flashSelect = true;
                        flashCard = -1;
                        flashT = 0.15;
                        FinishPick();
                        return true;
                    }
                    for (int i = 0; i < pickOptions.Count; i++)
                    {
                        if (CardRect(i).Contains(pos))
                        {
                            if (pickCooldown.ContainsKey(pickOptions[i]))
                                return true;       // resting: not pickable this time
                            if (pickChoice != pickOptions[i])
                                HUD.Play("ui_select", -6.0);
                            pickChoice = pickOptions[i];
                            flashCard = i;
                            flashSelect = false;
                            flashT = 0.15;
                            return true;
                        }
                    }
                    return true;
                }
            }
            if (boardOpen)
            {
                if (Grow(BoardCloseRect(), 8f).Contains(pos))
                {
                    CloseBoard();
                    HUD.Play("ui_back", -6.0);
                    return true;
                }
                if (BoardRect().Contains(pos))
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ drawing

        /// _draw on `ci` (the panels' canvas; a test's RecordingCanvas).
        public void DrawOn(ICanvas2D ci)
        {
            if (pickOpen)
                DrawPick(ci);
            else if (boardOpen)
                DrawBoard(ci);
            else if (Watching || takenT > 0.0)
                DrawWait(ci);
        }

        static Color A(Color c, double a) => new Color(c.r, c.g, c.b, (float)a);

        static Color W(double a) => new Color(1f, 1f, 1f, (float)a);

        void DrawPick(ICanvas2D ci)
        {
            double u = U();
            double a = GMath.Clampf(anim / 0.18, 0.0, 1.0);
            double slide = (1.0 - a) * -0.06 * u;
            ci.DrawSetTransform(new Vector2((float)slide, 0f));
            Rect r = PickRect();
            HudDraw.CutPlate(ci, r, CUT * u, A(PICK_BG, PICK_BG.a * a));
            float hy = (float)(r.y + 0.08 * u);
            ci.DrawLine(new Vector2(r.x, hy), new Vector2(r.xMax, hy), W(0.12 * a), 1f);
            // The header ("PICK FOR ROUNDS 1-2") with the rounds in light teal.
            Rect xr = PickCloseRect();
            HudDraw.TextParts(ci, header, new Vector2(r.center.x, (float)(r.y + 0.042 * u)), (int)(0.038 * u), 1, 0, "bold", a);
            if (CanClose)
                HudDraw.CloseButton(ci, xr.center, xr.width * 0.5, a);
            if (pickStrip.Count > 0)
                DrawStrip(ci, a, u);
            // "| GUN", who uses it, and at the right end what the chosen one is for and how many hits it needs
            double ly = r.y + 0.11 * u + StripH();
            ci.DrawRect(new Rect((float)(r.x + 0.025 * u), (float)(ly - 0.014 * u), (float)(0.007 * u), (float)(0.028 * u)), A(UiKit.ACCENT_LINE, a));
            double lw = HudDraw.Text(ci, "GUN", new Vector2((float)(r.x + 0.045 * u), (float)ly), (int)(0.03 * u), W(a), 0, 0, "bold");
            TextPart[] use = OwnPicks ? OwnPick : BothUse;
            double ux = r.x + 0.07 * u + lw;
            HudDraw.TextParts(ci, use, new Vector2((float)ux, (float)ly), (int)(0.021 * u), 0, 0, "semi", a);
            StatsFor(pickChoice);
            ux += HudDraw.PartsWidth(ci, use, (int)(0.021 * u), "semi") + 0.03 * u;
            DrawPurpose(ci, r.xMax - 0.026 * u, ly, r.xMax - 0.026 * u - ux, a, u);
            for (int i = 0; i < pickOptions.Count; i++)
                DrawCard(ci, i, a, u);
            // The footer: the choice's numbers, the countdown, SELECT.
            Rect sr = SelectRect();
            float fy = sr.center.y;
            double fx = r.x + 0.03 * u;
            DrawDetails(ci, new Vector2((float)fx, fy), sr.x - 0.11 * u - fx, a, u);
            DrawSeconds(ci, new Vector2((float)(sr.x - 0.06 * u), fy), a, u);
            bool pressed = flashSelect && flashT > 0.0;
            HudDraw.CutPlate(ci, sr, CARD_CUT * u, A(pressed ? UiColor.Darkened(UiKit.ACCENT, UiKit.TEAL_PRESSED) : UiKit.ACCENT, a));
            HudDraw.Text(ci, "SELECT", sr.center, (int)(0.036 * u), A(UiKit.INK, a), 1, 0, "bold");
            ci.DrawSetTransform(Vector2.zero);
        }

        /// The seconds left of the pick at `cc`, in a ring that empties.
        void DrawSeconds(ICanvas2D ci, Vector2 cc, double a, double u)
        {
            double cr = 0.03 * u;
            HudDraw.Disk(ci, cc, cr, new Color(0f, 0f, 0f, (float)(0.5 * a)));
            HudDraw.Ring(ci, cc, cr, W(0.18 * a), 3.0);
            double shown = RingSeconds();
            bool urgent = shown <= 3.0;
            HudDraw.Ring(ci, cc, cr, A(urgent ? HudDraw.RED : UiKit.ACCENT_LINE, a), 3.0, GMath.Clampf(shown / pickTotal, 0.0, 1.0));
            HudDraw.Text(ci, HUD.Num((int)Math.Max(GMath.Ceili(shown - 0.001), 0L)), cc, (int)(0.034 * u), urgent ? A(HudDraw.RED, a) : W(a), 1,
                0, "number");
        }

        /// What the chosen gun is for, in five words, and how many hits it needs, ending at `right`; both smaller where `room` is short.
        void DrawPurpose(ICanvas2D ci, double right, double y, double room, double a, double u)
        {
            int big = (int)(0.025 * u), small = (int)(0.023 * u);
            double gap = 0.02 * u;
            double w = HudDraw.TextWidth(ci, shortWords, big, "bold") + gap + HudDraw.PartsWidth(ci, hitParts, small, "semi");
            double k = Math.Min(1.0, room / Math.Max(w, 1.0));
            big = Math.Max(10, (int)(big * k));
            small = Math.Max(9, (int)(small * k));
            HudDraw.TextParts(ci, hitParts, new Vector2((float)right, (float)y), small, 2, 0, "semi", a);
            right -= HudDraw.PartsWidth(ci, hitParts, small, "semi") + gap * k;
            HudDraw.Text(ci, shortWords, new Vector2((float)right, (float)y), big, A(UiKit.TEXT, a), 2, 0, "bold");
        }

        /// The strip: who picks and for which rounds, the guns that rest, the seconds; once the gun is there it grows for a moment
        /// and stays until the strip goes.
        void DrawWait(ICanvas2D ci)
        {
            double u = U();
            double a = GMath.Clampf(anim / 0.18, 0.0, 1.0);
            Rect r = WaitRect();
            bool taken = !Watching;
            if (taken)
                a = GMath.Clampf(takenT / 0.12, 0.0, 1.0);
            HudDraw.CutPlate(ci, r, CARD_CUT * u, A(PICK_BG, WAIT_GROUND * a));
            float x = (float)(r.x + 0.03 * u), cy = r.center.y;
            if (taken)
            {
                double grown = GMath.Clampf((TAKEN_S - takenT) / POP_S, 0.0, 1.0);
                double k = 1.0 + 0.2 * grown;
                HudDraw.Text(ci, takenName, new Vector2(x, (float)(cy - 0.014 * u)), Fit(ci, takenName, 0.036 * u, r.width * 0.5, "bold"), W(a), 0, 0, "bold");
                HudDraw.Text(ci, "ONE GUN FOR BOTH", new Vector2(x, (float)(cy + 0.022 * u)), (int)(0.021 * u), A(Grey, a), 0, 0, "semi");
                var box = new Vector2((float)(0.2 * u * k), (float)(0.075 * u * k));
                var c = new Vector2((float)(r.xMax - 0.15 * u), cy);
                GunsPage.Picture(ci, takenGun, new Rect(c - box * 0.5f, box), (float)a);
                return;
            }
            double right = r.xMax - 0.05 * u;
            DrawSeconds(ci, new Vector2((float)right, cy), a, u);
            right -= 0.05 * u;
            for (int i = waitRests.Count - 1; i >= 0; i--)
            {
                var cell = new Rect((float)(right - 0.115 * u), (float)(r.y + 0.012 * u), (float)(0.115 * u), (float)(0.046 * u));
                GunsPage.Picture(ci, waitRests[i], cell, (float)(0.5 * a));
                HudDraw.Text(ci, resting[waitRests[i]], new Vector2(cell.center.x, (float)(r.yMax - 0.022 * u)), (int)(0.021 * u), A(Grey, a), 1, 0, "semi");
                right = cell.x - 0.008 * u;
            }
            double room = right - 0.012 * u - x;
            HudDraw.TextParts(ci, waitWho, new Vector2(x, (float)(cy - 0.014 * u)), FitParts(ci, waitWho, 0.034 * u, room, "bold"), 0, 0, "bold", a);
            HudDraw.TextParts(ci, waitFor, new Vector2(x, (float)(cy + 0.022 * u)), FitParts(ci, waitFor, 0.021 * u, room, "semi"), 0, 0, "semi", a);
        }

        static int FitParts(ICanvas2D ci, TextPart[] parts, double px, double room, string kind)
        {
            double w = HudDraw.PartsWidth(ci, parts, (int)px, kind);
            return Math.Max(9, (int)(px * Math.Min(1.0, room / Math.Max(w, 1.0))));
        }

        void DrawCard(ICanvas2D ci, int i, double a, double u)
        {
            string id = pickOptions[i];
            GDict def = HudKit.Def(id);
            Rect r = CardRect(i);
            bool sel = id == pickChoice;
            bool flash = flashCard == i && flashT > 0.0;
            HudDraw.CutPlate(ci, r, CARD_CUT * u, A(PICK_CARD, PICK_CARD.a * a));
            if (sel || flash)
                HudDraw.CutPlate(ci, r, CARD_CUT * u, A(UiKit.ACCENT, 0.22 * a));
            Color tc = W((sel ? 1.0 : 0.82) * a);
            double room = r.width - 0.032 * u - (sel ? 0.04 * u : 0.0);     // the tick sits top right
            string name = GV.Str(def["name"]);
            HudDraw.Text(ci, name, r.position + new Vector2((float)(0.016 * u), (float)(0.03 * u)), Fit(ci, name, 0.03 * u, room, "bold"), tc, 0, 0,
                "bold");
            string c = GV.Str(def["class"]);
            string cls = CLASS_NAMES.TryGetValue(c, out string cn) ? cn : c;
            HudDraw.Text(ci, cls, r.position + new Vector2((float)(0.016 * u), (float)(0.062 * u)), Fit(ci, cls, 0.021 * u, r.width - 0.032 * u, "semi"),
                A(Grey, a), 0, 0, "semi");
            GunsPage.Picture(ci, id, new Rect(r.x + r.width * 0.05f, r.y + r.height * 0.44f, r.width * 0.9f, r.height * 0.52f), (float)((sel ? 1.0 : 0.8) * a));
            if (resting.TryGetValue(id, out string rest))
                DrawResting(ci, r, rest, a, u);
            if (sel)
            {
                HudDraw.CutEdge(ci, r, CARD_CUT * u, A(UiKit.ACCENT_LINE, a), Math.Max(2.0, 0.004 * u));
                var tcen = new Vector2((float)(r.xMax - 0.024 * u), (float)(r.y + 0.024 * u));
                HudDraw.Disk(ci, tcen, 0.017 * u, A(UiKit.ACCENT_LINE, a));
                HudDraw.Icon(ci, HudDraw.Tex("v_tick"), tcen, new Vector2((float)(0.022 * u), (float)(0.022 * u)), A(UiKit.INK, a));
            }
        }

        /// _draw_resting: a gun on cooldown: the card dimmed, a clock glyph (a ring with two hands) and "n Rounds".
        static void DrawResting(ICanvas2D ci, Rect r, string text, double a, double u)
        {
            HudDraw.CutPlate(ci, r, CARD_CUT * u, new Color(0.02f, 0.03f, 0.04f, (float)(0.62 * a)));
            Vector2 c = r.center + new Vector2(0f, (float)(-0.01 * u));
            double cr = 0.026 * u;
            var ink = new Color(0.86f, 0.88f, 0.92f, (float)a);
            HudDraw.Disk(ci, c, cr, new Color(0f, 0f, 0f, (float)(0.55 * a)));
            HudDraw.Ring(ci, c, cr, ink, Math.Max(2.0, 0.005 * u));
            float w = (float)Math.Max(2.0, 0.004 * u);
            ci.DrawLine(c, c + new Vector2(0f, (float)(-cr * 0.62)), ink, w);
            ci.DrawLine(c, c + new Vector2((float)(cr * 0.5), (float)(cr * 0.18)), ink, w);
            HudDraw.Text(ci, text, new Vector2(c.x, (float)(c.y + cr + 0.026 * u)), (int)(0.026 * u), ink, 1, 2, "semi");
        }

        /// _draw_strip: the ROUNDS strip: "Rounds", a numbered disc per round of the match (blue: this player picks its
        /// gun, orange: the other one does; the pair being picked ringed), and what a pick means.
        void DrawStrip(ICanvas2D ci, double a, double u)
        {
            Rect pr = PickRect();
            double sh = StripH();
            double cy = pr.y + 0.08 * u + sh * 0.5;
            // (a darker bar holds the strip; a mark and "Rounds" at its left end)
            var bar = new Rect((float)(pr.x + 0.012 * u), (float)(cy - sh * 0.42), (float)(pr.width - 0.024 * u), (float)(sh * 0.84));
            ci.DrawRect(bar, new Color(0f, 0f, 0f, (float)(0.42 * a)));
            ci.DrawRect(new Rect((float)(bar.x + 0.008 * u), (float)(cy - 0.013 * u), (float)(0.004 * u), (float)(0.026 * u)), A(UiKit.ACCENT_LINE, a));
            HudDraw.Text(ci, "Rounds", new Vector2((float)(pr.x + 0.034 * u), (float)cy), (int)(0.027 * u), W(0.92 * a), 0, 0, "semi");
            double dr = 0.022 * u;
            long first = RoundRules.PickRoundOf(pickRound);
            for (int i = 0; i < pickStrip.Count; i++)
            {
                int rr = i + 1;
                Vector2 c = StripDisc(rr);
                Color col = pickStrip[i] ? HudDraw.BLUE : HudDraw.ORANGE;
                if (rr < first)
                    col = UiColor.Darkened(col, 0.45f);
                HudDraw.Disk(ci, c, dr, A(col, a));
                if (rr == first || rr == first + 1)
                    HudDraw.Ring(ci, c, dr + 0.006 * u, A(UiKit.ACCENT_LINE, a), Math.Max(2.0, 0.004 * u));
                HudDraw.Text(ci, HUD.Num(rr), c, (int)(0.024 * u), W(a), 1, 0, "number");
            }
            double nx = StripDisc(pickStrip.Count).x + 0.05 * u;
            HudDraw.Text(ci, stripNote, new Vector2((float)nx, (float)cy), Fit(ci, stripNote, 0.02 * u, pr.xMax - nx - 0.03 * u, "semi"), A(Grey, a),
                0, 0, "semi");
        }

        /// _fit: the font size for `t`: `px`, smaller when the text would be wider than `room`.
        static int Fit(ICanvas2D ci, string t, double px, double room, string kind)
        {
            double w = HudDraw.TextWidth(ci, t, (int)px, kind);
            return Math.Max(9, (int)(px * Math.Min(1.0, room / Math.Max(w, 1.0))));
        }

        /// _draw_details: what the chosen gun does in a fight (stats_rect: the page GUNS' five bars, GunBars, and the rounds of its
        /// magazine) and, on the footer's line left of the countdown (`at`, `width`), how far it is for and its attachments: the
        /// reach in one word on its own colour and a chip per attachment with what it does, these all at one size that fits.
        void DrawDetails(ICanvas2D ci, Vector2 at, double width, double a, double u)
        {
            StatsFor(pickChoice);
            Rect sr = StatsRect();
            float lineY = (float)(sr.y - 0.011 * u);
            ci.DrawLine(new Vector2(sr.x, lineY), new Vector2(sr.xMax, lineY), W(0.08 * a), 1f);
            Color grey = A(Grey, a);
            int fs = (int)(STAT_TEXT * u);
            GunBars.Draw(ci, sr, facts, 2, (float)(STAT_ROW * u), fs, (float)a);
            Rect mag = StatRect(GunFacts.BARS.Count);
            GunBars.Plain(ci, mag, "MAGAZINE", fs, (float)a);
            HudDraw.TextParts(ci, magParts, new Vector2(mag.xMax, mag.center.y), fs, 2, 0, "heavy", a);
            double pad = 0.014 * u;
            double gap = 0.01 * u;
            double ch = 0.044 * u;
            var near = new Rect(at.x, (float)(at.y - ch * 0.5), (float)(ReachWidth(ci, u) - gap), (float)ch);
            ci.DrawRect(near, A(ReachGround[reach], a));
            HudDraw.Text(ci, REACH[reach], new Vector2((float)(near.x + pad), at.y), (int)(REACH_TEXT * u), A(UiKit.INK, a), 0, 0, "bold");
            double x = near.xMax + gap;
            if (chipNames.Count == 0)
            {
                HudDraw.Text(ci, "NO ATTACHMENTS", new Vector2((float)(x + pad), at.y), (int)(0.019 * u), grey, 0, 0, "semi");
                return;
            }
            int cfs = ChipSize(ci, width, u);
            double k = cfs / (0.019 * u);
            double sep = 0.012 * u;
            for (int i = 0; i < chipNames.Count; i++)
            {
                double nw = HudDraw.TextWidth(ci, chipNames[i], cfs, "bold");
                double ew = HudDraw.TextWidth(ci, chipEffects[i], cfs, "semi");
                var box = new Rect((float)x, (float)(at.y - ch * 0.5), (float)(nw + ew + (pad * 2.0 + sep) * k), (float)ch);
                ci.DrawRect(box, W(0.07 * a));
                ci.DrawRect(new Rect(box.position, new Vector2((float)Math.Max(2.0, 0.004 * u), (float)ch)), A(UiKit.ACCENT_LINE, 0.9 * a));
                HudDraw.Text(ci, chipNames[i], new Vector2((float)(x + pad * k), at.y), cfs, W(a), 0, 0, "bold");
                HudDraw.Text(ci, chipEffects[i], new Vector2((float)(x + pad * k + nw + sep * k), at.y), cfs, grey, 0, 0, "semi");
                x = box.xMax + gap;
            }
        }

        /// The width the reach's chip takes of the footer's line, the gap behind it with it.
        double ReachWidth(ICanvas2D ci, double u) => HudDraw.TextWidth(ci, REACH[reach], (int)(REACH_TEXT * u), "bold") + 0.038 * u;

        /// chip_size: the attachments' font size (px): 0.019 u, smaller when the choice's chips would be wider than what the
        /// reach's leaves of `width`.
        public int ChipSize(ICanvas2D ci, double width, double u)
        {
            double fs = 0.019 * u;
            width -= ReachWidth(ci, u);
            double total = 0.01 * u * Math.Max(chipNames.Count - 1, 0);
            for (int i = 0; i < chipNames.Count; i++)
                total += HudDraw.TextWidth(ci, chipNames[i], (int)fs, "bold") + HudDraw.TextWidth(ci, chipEffects[i], (int)fs, "semi") + 0.04 * u;
            return Math.Max(9, (int)(fs * Math.Min(1.0, width / Math.Max(total, 1.0))));
        }

        /// _stats_for: the numbers and texts of gun `id`, made when the choice changes.
        void StatsFor(string id)
        {
            if (id == statsId)
                return;
            statsId = id;
            facts = GunFacts.For(id);
            shortWords = GunWords.Short(facts.Def.Id);
            hitParts = new[]
            {
                new TextPart("10 M ", Grey), new TextPart(HitText(10.0), Color.white), new TextPart("   20 M ", Grey),
                new TextPart(HitText(20.0), Color.white), new TextPart("   HEAD ", Grey), new TextPart(GV.Str((long)facts.HeadHits), Color.white),
            };
            double range = HudKit.StatBars(id)[RangeStat];
            reach = range < MID_FROM ? 0 : range < FAR_FROM ? 1 : 2;
            string mag = HudKit.MagazineText(id);
            int arrow = mag.IndexOf(" -> ", StringComparison.Ordinal);
            magParts = arrow < 0
                ? new[] { new TextPart(mag, Color.white) }
                : new[] { new TextPart(mag.Substring(0, arrow), Grey), new TextPart("  ->  ", Grey), new TextPart(mag.Substring(arrow + 4), UiKit.ACCENT_LINE) };
            chipNames.Clear();
            chipEffects.Clear();
            foreach (object att in HudKit.Attach(id))
            {
                string s = GV.Str(att);
                chipNames.Add(s);
                chipEffects.Add(HudKit.AttachEffect(s, id));
            }
        }

        string HitText(double m)
        {
            int n = GunFacts.HitsToDown(facts.Def, "body", m);
            return GV.Str((long)n) + (n == 1 ? " HIT" : " HITS");
        }

        /// What the GUN row says of gun `id`: what it is for, and its hits as one text.
        public (string Words, string Hits) Purpose(string id)
        {
            StatsFor(id);
            string hits = "";
            foreach (TextPart part in hitParts)
                hits += part.Text;
            return (shortWords, hits);
        }

        /// What the bars of gun `id` show, and what its chips say.
        public GunFacts Facts(string id)
        {
            StatsFor(id);
            return facts;
        }

        public IReadOnlyList<string> Chips(string id)
        {
            StatsFor(id);
            return chipEffects;
        }

        // ------------------------------------------------------------------ the scoreboard's drawing

        /// The board's header texts: made again only when the mode, the map, the round or the goal changes. The goal in words
        /// that say it: the first side with that many rounds wins.
        void BoardTexts()
        {
            string mode = arena?.ModeName ?? "";
            string map = arena?.MapName ?? "CARGO CAGE";
            int round = arena?.RoundIndex ?? 1;
            int goal = arena?.RoundsToWin ?? 1;
            if (mode == titleMode && map == titleMap && round == titleRound && goal == titleGoal)
                return;
            titleMode = mode;
            titleMap = map;
            titleRound = round;
            titleGoal = goal;
            var grey = new Color(0.72f, 0.76f, 0.82f);
            titleFull = new[] { new TextPart("SCOREBOARD   ", Color.white), new TextPart(mode + "  ·  " + map, grey) };
            titleShort = new[] { new TextPart("SCOREBOARD   ", Color.white), new TextPart(map, grey) };
            rightParts = new[]
            {
                new TextPart("ROUND " + GV.Str((long)round) + "   ·   FIRST TO ", new Color(1f, 1f, 1f, 0.85f)),
                new TextPart(GV.Str((long)goal), UiKit.ACCENT_LINE),
            };
        }

        void DrawBoard(ICanvas2D ci)
        {
            double u = U();
            double a = GMath.Clampf(anim / 0.15, 0.0, 1.0);
            Rect r = BoardRect();
            HudDraw.CutPlate(ci, r, CUT * u, A(HudDraw.PANEL_BG, HudDraw.PANEL_BG.a * a));
            float line = (float)(r.y + 0.09 * u);
            ci.DrawLine(new Vector2(r.x, line), new Vector2(r.xMax, line), W(0.12 * a), 1f);
            BoardTexts();
            // The header: the title on the left, the round and the goal on the right; on a narrow board the mode
            // name goes first, then the title shrinks, so the two never run into each other.
            double hy = r.y + 0.045 * u;
            ci.DrawRect(new Rect((float)(r.x + 0.03 * u), (float)(hy - 0.016 * u), (float)(0.007 * u), (float)(0.032 * u)), A(UiKit.ACCENT_LINE, a));
            int rfs = (int)(0.026 * u);
            double rightW = HudDraw.PartsWidth(ci, rightParts, rfs, "semi");
            double rightX = r.xMax - 0.1 * u;
            double titleX = r.x + 0.05 * u;
            double room = rightX - rightW - 0.03 * u - titleX;
            int tfs = (int)(0.032 * u);
            TextPart[] title = titleFull;
            if (HudDraw.PartsWidth(ci, title, tfs, "bold") > room)
                title = titleShort;
            double tw = HudDraw.PartsWidth(ci, title, tfs, "bold");
            if (tw > room)
                tfs = Math.Max(10, (int)(tfs * room / tw));
            HudDraw.TextParts(ci, title, new Vector2((float)titleX, (float)hy), tfs, 0, 0, "bold", a);
            HudDraw.TextParts(ci, rightParts, new Vector2((float)rightX, (float)hy), rfs, 2, 0, "semi", a);
            Rect xr = BoardCloseRect();
            HudDraw.CloseButton(ci, xr.center, xr.width * 0.5, a);
            if (TeamBoard())
            {
                DrawTeamRows(ci, r, u, a);
                return;
            }
            // The columns (the header's and the values' fonts fit the column width).
            double nameW = r.width * 0.33;
            double colW = (r.width - nameW - 0.06 * u) / Cols.Length;
            int hfs = (int)(0.022 * u);
            double widest = 0.0;
            for (int c = 0; c < Cols.Length; c++)
                widest = Math.Max(widest, HudDraw.TextWidth(ci, Cols[c], hfs, "semi"));
            if (widest > colW * 0.92)
                hfs = Math.Max(8, (int)(hfs * colW * 0.92 / widest));
            int vfs = Math.Min((int)(0.032 * u), (int)(colW * 0.92 / Math.Max(HudDraw.TextWidth(ci, "100%", 100, "number") / 100.0, 0.01)));
            double x0 = r.x + 0.03 * u;
            float hy2 = (float)(r.y + 0.125 * u);
            HudDraw.Text(ci, "PLAYER", new Vector2((float)(x0 + 0.03 * u), hy2), hfs, A(HeadGrey, a), 0, 0, "semi");
            for (int c = 0; c < Cols.Length; c++)
                HudDraw.Text(ci, Cols[c], new Vector2((float)(x0 + nameW + colW * (c + 0.5)), hy2), hfs, A(HeadGrey, a), 1, 0, "semi");
            double rowH = 0.085 * u;
            double y = r.y + 0.155 * u;
            IReadOnlyList<BoardRow> list = rows.Count > 0 ? (IReadOnlyList<BoardRow>)rows : StandIn;
            for (int i = 0; i < list.Count; i++)
            {
                BoardRow row = list[i];
                Color team = row.Me ? HudDraw.BLUE : HudDraw.ORANGE;
                var rr = new Rect((float)x0, (float)y, (float)(r.width - 0.06 * u), (float)(rowH - 0.012 * u));
                HudDraw.Band(ci, rr, A(team, 0.3 * a), A(team, 0.06 * a));
                ci.DrawRect(new Rect(rr.position, new Vector2((float)(0.008 * u), rr.height)), A(team, a));
                float cy = rr.center.y;
                int nfs = (int)(0.032 * u);
                double nw0 = HudDraw.TextWidth(ci, row.Name, nfs, "bold");
                if (nw0 > nameW - 0.07 * u)
                    nfs = Math.Max(10, (int)(nfs * (nameW - 0.07 * u) / nw0));
                double nw = HudDraw.Text(ci, row.Name, new Vector2((float)(x0 + 0.03 * u), cy), nfs, W(a), 0, 0, "bold");
                if (!row.Alive)
                {
                    double tagX = x0 + 0.045 * u + nw;
                    if (tagX + HudDraw.TextWidth(ci, "ELIMINATED", (int)(0.02 * u), "bold") < x0 + nameW - 0.01 * u)
                        HudDraw.Text(ci, "ELIMINATED", new Vector2((float)tagX, cy), (int)(0.02 * u), A(OutRed, a), 0, 0, "bold");
                    else
                        HudDraw.Icon(ci, HudDraw.Tex("v_skull"), new Vector2((float)(tagX + 0.012 * u), cy), new Vector2((float)(0.026 * u), (float)(0.026 * u)),
                            A(OutRed, a));
                }
                for (int c = 0; c < row.Vals.Length; c++)
                {
                    Color vc = c == 0 ? A(UiColor.Lightened(team, 0.35f), a) : W(a);
                    HudDraw.Text(ci, row.Vals[c], new Vector2((float)(x0 + nameW + colW * (c + 0.5)), (float)(cy - (c == 5 ? 0.008 * u : 0.0))), vfs, vc,
                        1, 0, "number");
                }
                // The HP mini bar under the number.
                double hpf = GMath.Clampf(row.Hp / row.HpMax, 0.0, 1.0);
                double bw = colW * 0.6;
                double bx = x0 + nameW + colW * 5.5 - bw * 0.5;
                ci.DrawRect(new Rect((float)bx, (float)(cy + 0.016 * u), (float)bw, (float)(0.006 * u)), new Color(0f, 0f, 0f, (float)(0.5 * a)));
                ci.DrawRect(new Rect((float)bx, (float)(cy + 0.016 * u), (float)(bw * hpf), (float)(0.006 * u)), A(HudDraw.HP_WHITE, a));
                y += rowH;
            }
            HudDraw.Text(ci, "TAP THE SCORE TO CLOSE", new Vector2(r.center.x, (float)(r.yMax - 0.03 * u)), (int)(0.019 * u), W(0.45 * a),
                1, 0, "semi");
        }

        static string Won(int n) => n >= 0 && n < RoundsWon.Length ? RoundsWon[n] ??= "ROUNDS " + GV.Str((long)n) : "ROUNDS " + GV.Str((long)n);

        /// _draw_team_rows: the team rows (scoreboard_rows with "ally", "status", "knocks", "revives"): the player's team
        /// first under a blue band, then the other under an orange one.
        void DrawTeamRows(ICanvas2D ci, Rect r, double u, double a)
        {
            double nameW = r.width * 0.3;
            double x0 = r.x + 0.03 * u;
            double colW = (r.width - nameW - 0.06 * u) / TeamCols.Length;
            int hfs = (int)(0.02 * u);
            double widest = 0.0;
            for (int c = 0; c < TeamCols.Length; c++)
                widest = Math.Max(widest, HudDraw.TextWidth(ci, TeamCols[c], hfs, "semi"));
            if (widest > colW * 0.92)
                hfs = Math.Max(8, (int)(hfs * colW * 0.92 / widest));
            float hy2 = (float)(r.y + 0.115 * u);
            HudDraw.Text(ci, "PLAYER", new Vector2((float)(x0 + 0.03 * u), hy2), hfs, A(HeadGrey, a), 0, 0, "semi");
            for (int c = 0; c < TeamCols.Length; c++)
                HudDraw.Text(ci, TeamCols[c], new Vector2((float)(x0 + nameW + colW * (c + 0.5)), hy2), hfs, A(HeadGrey, a), 1, 0, "semi");
            double rh = BoardRowH() * u;
            double y = r.y + 0.145 * u;
            int vfs = Math.Min((int)(0.028 * u), (int)(colW * 0.9 / Math.Max(HudDraw.TextWidth(ci, "100", 100, "number") / 100.0, 0.01)));
            for (int side = 0; side < 2; side++)
            {
                bool mine = side == 0;
                Color col = mine ? HudDraw.BLUE : HudDraw.ORANGE;
                var band = new Rect((float)x0, (float)y, (float)(r.width - 0.06 * u), (float)(0.04 * u));
                HudDraw.Band(ci, band, A(col, 0.75 * a), A(col, 0.1 * a));
                HudDraw.Text(ci, mine ? "BLUE TEAM" : "ORANGE TEAM", new Vector2((float)(x0 + 0.02 * u), band.center.y), (int)(0.024 * u), W(a), 0, 0,
                    "bold");
                int won = arena == null ? 0 : mine ? arena.ScorePlayer : arena.ScoreBot;
                HudDraw.Text(ci, Won(won), new Vector2((float)(band.xMax - 0.02 * u), band.center.y), (int)(0.022 * u), W(0.9 * a), 2, 0, "bold");
                y += 0.045 * u;
                for (int i = 0; i < rows.Count; i++)
                {
                    BoardRow row = rows[i];
                    if (row.Ally != mine)
                        continue;
                    var rr = new Rect((float)x0, (float)y, (float)(r.width - 0.06 * u), (float)(rh - 0.008 * u));
                    bool gone = row.Status == "out" || row.Status == "left";
                    HudDraw.Band(ci, rr, A(col, (gone ? 0.12 : 0.26) * a), A(col, 0.04 * a));
                    ci.DrawRect(new Rect(rr.position, new Vector2((float)(0.006 * u), rr.height)), A(col, a));
                    float cy = rr.center.y;
                    int nfs = (int)(0.028 * u);
                    double nw = HudDraw.TextWidth(ci, row.NameUpper, nfs, "bold");
                    if (nw > nameW - 0.05 * u)
                        nfs = Math.Max(9, (int)(nfs * (nameW - 0.05 * u) / nw));
                    Color nameCol = row.Me ? UiKit.ACCENT_LINE : Color.white;
                    HudDraw.Text(ci, row.NameUpper, new Vector2((float)(x0 + 0.025 * u), cy), nfs, A(nameCol, (gone ? 0.55 : 1.0) * a), 0, 0, "bold");
                    Color stCol = row.Status == "up" ? HudDraw.HEAL_GREEN
                        : row.Status == "knocked" ? HUD.KNOCK_RED
                        : row.Status == "left" ? HUD.OUT_GREY
                        : OutRed;
                    for (int c = 0; c < row.TeamVals.Length; c++)
                    {
                        Color vc = c == 0 ? A(stCol, a) : W((gone ? 0.6 : 1.0) * a);
                        HudDraw.Text(ci, row.TeamVals[c], new Vector2((float)(x0 + nameW + colW * (c + 0.5)), cy), c == 0 ? (int)(0.02 * u) : vfs, vc, 1,
                            0, c == 0 ? "bold" : "number");
                    }
                    y += rh;
                }
                y += 0.005 * u;
            }
            HudDraw.Text(ci, "TAP THE SCORE TO CLOSE", new Vector2(r.center.x, (float)(r.yMax - 0.025 * u)), (int)(0.019 * u), W(0.45 * a),
                1, 0, "semi");
        }
    }
}
