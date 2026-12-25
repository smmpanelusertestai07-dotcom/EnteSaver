// The lobby's TODAY card under the player card (this game's own; its counting is Save/DayBoard.cs): the day's one task and how far it
// is, what it gives, and the week's days with a match. It says and asks nothing more: its points come by themselves, a tap opens the
// mode page, and a finished task is a chalk tick and the promise of a new one tomorrow.
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    public sealed class LobbyToday : VisualElement
    {
        public const float X = 11f, Y = 72f, W = 287f, H = 120f;
        public const string TITLE = "TODAY", DONE = "DONE. NEW ONE TOMORROW";
        /// How often it looks at the profile, and how long the chalk takes for the tick.
        public const int FOLLOW_MS = 500;
        public const float TICK_S = 0.25f;
        const float PAD = 13f, SQUARE = 21f, GAP = 6f;

        static readonly Color CREAM = new Color32(0xF3, 0xEB, 0xD8, 0xFF);
        static readonly string TaskGives = "+" + N(DayBoard.TASK_XP) + " XP", WeekGives = "+" + N(DayBoard.WEEK_XP) + " XP";
        static long tickedOn = -1;                  // the day whose tick was drawn before the player's eyes

        readonly Lobby lobby;
        DayView now;
        bool looked;
        string progress = "", days = "";
        float since = TICK_S;                       // of the tick

        public UiButton Tile { get; }
        public DayView Shown => now;

        static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

        public LobbyToday(Lobby lobby)
        {
            this.lobby = lobby;
            name = "TodayCard";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = X;
            style.top = Y;
            style.width = W;
            style.height = H;
            Tile = lobby.DrawnButton("TodayTile", (ci, b) => Paint(ci));
            UiKit.FullRect(Tile);
            Tile.Pressed += () => lobby.ModeCard.EmitPressed();         // (in a room its page, in a search its word, else the mode page)
            Add(Tile);
            Follow();
            schedule.Execute(Follow).Every(FOLLOW_MS);
        }

        /// What the profile says now; drawn again only when that has changed.
        public void Follow()
        {
            if (!Services.TryGet<GameState>(out var game))
                return;
            DayView v = game.Today();
            if (looked && v.Task.Id == now.Task.Id && v.Have == now.Have && v.Mask == now.Mask && v.Today == now.Today)
                return;
            looked = true;
            now = v;
            progress = N(v.Have) + " / " + N(v.Task.Goal);
            days = N(Math.Min(v.Days, DayBoard.WEEK_GOAL)) + " / " + N(DayBoard.WEEK_GOAL) + " DAYS";
            long day = GV.Int(((GDict)game.Profile["day"])["day"]);
            if (v.Done && tickedOn != day)
            {
                tickedOn = day;
                since = CalmMotion.Calm ? TICK_S : 0f;
                if (since < TICK_S)
                    schedule.Execute(Chalk).Every(16).Until(() => since >= TICK_S);
            }
            lobby.RedrawOf(Tile);
        }

        void Chalk(TimerState t)
        {
            since = Mathf.Min(since + t.deltaTime / 1000f, TICK_S);
            lobby.RedrawOf(Tile);
        }

        static Color A(Color c, float a) => UiColor.WithAlpha(c, a);

        void Paint(ICanvas2D ci)
        {
            HudDraw.CutPlate(ci, new Rect(0f, 0f, W, H), 10.0, A(UiKit.INK, Tile.IsPressed() ? 0.94f : 0.8f));
            HudDraw.CutEdge(ci, new Rect(0f, 0f, W, H), 10.0, A(CREAM, 0.16f), 1.0);
            HudDraw.Text(ci, TITLE, new Vector2(PAD, 18f), 17, UiKit.GOLD, 0, 0, "heavy");
            HudDraw.Text(ci, TaskGives, new Vector2(W - PAD, 18f), 15, now.Done ? A(CREAM, 0.55f) : UiKit.ACCENT_LINE, 2, 0, "heavy");
            if (now.Done)
            {
                Tick(ci, new Vector2(PAD + 9f, 43f), 9f, since / TICK_S, CREAM, 3f);
                HudDraw.Text(ci, DONE, new Vector2(PAD + 27f, 43f), 16, UiKit.TEXT, 0, 0, "bold");
            }
            else
            {
                HudDraw.Text(ci, now.Task.Words, new Vector2(PAD, 43f), 18, UiKit.TEXT, 0, 0, "bold");
                HudDraw.Text(ci, progress, new Vector2(W - PAD, 43f), 17, UiKit.TEXT, 2, 0, "heavy");
            }
            float wide = W - 2f * PAD;
            ci.DrawRect(new Rect(PAD, 59f, wide, 7f), A(CREAM, 0.16f));
            float full = now.Task.Goal > 0 ? Mathf.Clamp01((float)now.Have / now.Task.Goal) : 0f;
            if (full > 0f)
                ci.DrawRect(new Rect(PAD, 59f, wide * full, 7f), UiKit.ACCENT);
            for (int i = 0; i < DayBoard.WEEK; i++)
            {
                var r = new Rect(PAD + i * (SQUARE + GAP), 84f, SQUARE, SQUARE);
                bool played = now.Played(i);
                ci.DrawRect(r, played ? UiKit.ACCENT : A(CREAM, 0.2f));
                if (played)
                    Tick(ci, r.center, 6f, 1f, UiKit.INK, 2.6f);
                if (i == now.Today)
                    ci.DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), UiKit.GOLD, false, 2f);
            }
            bool week = now.Days >= DayBoard.WEEK_GOAL;
            HudDraw.Text(ci, days, new Vector2(W - PAD, 86f), 14, week ? UiKit.ACCENT_LINE : UiKit.TEXT, 2, 0, "bold");
            HudDraw.Text(ci, WeekGives, new Vector2(W - PAD, 104f), 14, week ? A(CREAM, 0.55f) : UiKit.ACCENT_LINE, 2, 0, "bold");
        }

        // A tick of half the size `k` round `c`, drawn as far as `part` (0 to 1): the short stroke, then the long one.
        internal static void Tick(ICanvas2D ci, Vector2 c, float k, float part, Color col, float width)
        {
            Vector2 a = c + new Vector2(-k, -0.05f * k), b = c + new Vector2(-0.3f * k, 0.7f * k), e = c + new Vector2(k, -0.75f * k);
            const float FIRST = 0.35f;
            if (part <= 0f)
                return;
            ci.DrawLine(a, part < FIRST ? Vector2.Lerp(a, b, part / FIRST) : b, col, width, true);
            if (part > FIRST)
                ci.DrawLine(b, Vector2.Lerp(b, e, (part - FIRST) / (1f - FIRST)), col, width, true);
        }
    }
}
