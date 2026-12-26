// How page 1 comes in (ResultsTimes; results_screen.gd _animate_in fades the page and swells the medal, no more): the title slides in
// from the left, the medal swells, the numbers slide in from the right and count up with the level's bar, and a win has one light over
// its medal. Before all that a win has the hero alone in his hall for ResultsTimes.WIN_LEAD: he cheers, comes from a little nearer to his
// place and takes the pose that stays. A tap anywhere shows the end at once and does what it was made for as well; a player who has his
// phone's animations off (CalmMotion) sees the end from the start.
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.UI
{
    public sealed partial class ResultsScreen
    {
        /// <summary>The light over a win's medal: how much of the cream, how wide it is and how much it leans.</summary>
        const float LIGHT_ALPHA = 0.35f, LIGHT_W = 34f, LIGHT_LEAN = 0.45f, LIGHT_WAY = 118f;

        struct Coming
        {
            public VisualElement What;
            public double At, Length;
            public float Way;
        }

        /// <summary>A number that counts up: its label, the words around it and what it says in the end.</summary>
        sealed class Counter
        {
            public Label Says;
            public string Before = "", After = "";
            public long Whole, Shown = -1L;
            public StyleLength Width;
        }

        readonly List<Coming> coming = new List<Coming>(8);
        readonly List<Counter> counters = new List<Counter>(2);
        readonly List<Vector2> lightPts = new List<Vector2>(10), lightCut = new List<Vector2>(10);
        double introT = -1.0;                   // the page's own seconds (below 0: everything stands)
        double lead;                            // a win's hero has the page alone so long: what is said comes so much later
        VisualElement nearer;                   // what comes to its size meanwhile: the hall with him in it, on LOW he alone (null: nothing)
        bool posed;                             // (he has taken the pose that stays)
        int clicks;

        /// <summary>How far the light over the medal is on its way (0 to 1; 0 and 1: it is not there).</summary>
        public float MedalLight { get; private set; }

        /// <summary>Page 1 still comes in.</summary>
        public bool ComesIn => introT >= 0.0;

        void AnimateIn()
        {
            lead = nearer != null ? ResultsTimes.WIN_LEAD : 0.0;
            Comes("Title", ResultsTimes.TITLE_AT, ResultsTimes.TITLE_S, ResultsTimes.TITLE_WAY);
            Comes("Tagline", ResultsTimes.TITLE_AT, ResultsTimes.TITLE_S, ResultsTimes.TITLE_WAY);
            foreach (string node in new[] { "PageScore", "InvalidNote", "OpponentLeft" })
                Comes(node, ResultsTimes.MEDAL_AT, 0.12, 0f);
            foreach (string node in new[] { "HeroPlate", "TeamBest" })
                Comes(node, ResultsTimes.NUMBERS_AT, ResultsTimes.NUMBERS_S, ResultsTimes.NUMBERS_WAY);
            foreach (string node in new[] { "XpRow", "HonourSlot", "MateName_1", "MateName_2", "MateName_3" })
                Comes(node, ResultsTimes.NUMBERS_AT, 0.2, 0f);
            Comes("TodayRow", ResultsTimes.NUMBERS_AT, 0.2, 0f);
            TodayWaits();
            if (lead > 0.0)
                foreach (string node in new[] { "Head", "HeadPlate" })      // (the match's own three lines: after any other end they are there at once)
                    Comes(node, ResultsTimes.TITLE_AT, ResultsTimes.TITLE_S, 0f);
            Counts("HeroDamage");
            Counts("XpGain");
            RegisterCallback<PointerDownEvent>(_ => ShowTheEnd(), TrickleDown.TrickleDown);
            introT = 0.0;
            if (CalmMotion.Calm)
                ShowTheEnd();
            else
                ShowAt(-lead);
        }

        void Comes(string node, double at, double length, float way)
        {
            VisualElement what = this.Q<VisualElement>(node);
            if (what != null)
                coming.Add(new Coming { What = what, At = at, Length = length, Way = way });
        }

        // the label that is there knows its number: it counts up to what it says now
        void Counts(string node)
        {
            if (page1.Q<VisualElement>(node) is Label says && ResultsTimes.NumberIn(says.text, out int from, out int to, out long whole))
                counters.Add(new Counter
                {
                    Says = says, Before = says.text.Substring(0, from), Whole = whole, After = says.text.Substring(to), Width = says.style.minWidth,
                });
        }

        /// <summary>Everything of page 1 stands at once (a tap while it comes in; the tap goes on to what it was made for).</summary>
        public void ShowTheEnd()
        {
            if (introT < 0.0)
                return;
            ShowAt(ResultsTimes.END);
            introT = -1.0;
            TodayGrows();
        }

        void StepIntro(double delta)
        {
            if (introT < 0.0)
                return;
            introT += System.Math.Min(delta, ResultsTimes.LONGEST);
            if (introT - lead >= ResultsTimes.END)
                ShowTheEnd();
            else
                ShowAt(introT - lead);
        }

        // `at`: seconds since the words began to come (below 0: the hero is still alone)
        void ShowAt(double at)
        {
            style.opacity = ResultsTimes.Part(at + lead, 0.0, ResultsTimes.PAGE_S);
            if (nearer != null)
            {
                float near = ResultsTimes.Grown(at + lead);
                // (at the end no scale at all: a style takes a value for the same one if it differs by less than 0.00001, so the last small
                // steps to 1 would never arrive and the hall would stay a scaled picture)
                nearer.style.scale = at + lead >= ResultsTimes.MOVE_S ? new StyleScale(StyleKeyword.Null) : new Scale(new Vector3(near, near, 1f));
                if (!posed && at + lead >= ResultsTimes.MOVE_S)
                {
                    posed = true;
                    hero?.TakePose();
                }
            }
            foreach (Coming c in coming)
            {
                float k = ResultsTimes.Out(at, c.At, c.Length);
                c.What.style.opacity = k;
                if (c.Way != 0f && at >= c.At)
                    c.What.style.translate = new Translate(c.Way * (1f - k), 0f);
            }
            for (int i = 0; i < tiles.Count; i++)
            {
                float swell = ResultsTimes.Popped(at - ResultsTimes.MEDAL_AT - i * ResultsTimes.POP_NEXT);
                tiles[i].style.scale = new Scale(new Vector3(swell, swell, 1f));
            }
            float m = ResultsTimes.Part(at, ResultsTimes.MEDAL_AT, ResultsTimes.MEDAL_S);
            float size = Mathf.LerpUnclamped(0.4f, 1f, ResultsTimes.Back(m)) * ResultsRules.MEDAL_SCALE;       // (as Godot's medal)
            medal.style.scale = new Scale(new Vector3(size, size, 1f));
            medal.style.opacity = Mathf.Clamp01(m * 5f);
            MedalLight = kind == "victory" ? ResultsTimes.Part(at, ResultsTimes.LIGHT_AT, ResultsTimes.LIGHT_S) : 0f;
            if (at < ResultsTimes.NUMBERS_AT)
                return;                         // (the right numbers stand under what is not to be seen yet)
            foreach (Counter c in counters)
                Count(c, at);
            StepXp(ResultsTimes.Out(at, ResultsTimes.NUMBERS_AT, ResultsTimes.COUNT_S));
            int click = (int)((at - ResultsTimes.NUMBERS_AT) / ResultsTimes.CLICK_S);
            if (counters.Count != 0 && click > clicks && at < ResultsTimes.END)
            {
                clicks = click;
                UiKit.Play("ui_click", -14.0);
            }
        }

        static void Count(Counter c, double at)
        {
            long now = ResultsTimes.Counted(c.Whole, at);
            if (now == c.Shown)
                return;
            // (as wide as its last number all the while: what stands beside it does not move)
            float w = c.Says.resolvedStyle.width;
            if (c.Shown < 0L && w > 0f)
                c.Says.style.minWidth = w;
            c.Shown = now;
            c.Says.text = c.Before + now.ToString(CultureInfo.InvariantCulture) + c.After;
            if (at >= ResultsTimes.END)
                c.Says.style.minWidth = c.Width;
        }

        // the level's bar at `k` of its way; a new level as it passes it
        void StepXp(float k)
        {
            if (xpBar == null)
                return;
            float x = Mathf.Lerp(xpFrom, xpTo, k);
            int lv = lvBefore + Mathf.FloorToInt(x);
            xpFill = x - Mathf.Floor(x);
            if (lv != lvBefore && lv != shownLv)
            {
                shownLv = lv;
                levelLabel.text = "LV " + lv.ToString(CultureInfo.InvariantCulture);
                if (levelBand != null) ShowLevelBand();
            }
            xpBar.MarkDirtyRepaint();
        }

        // the light over the medal: a leaning band from the left to the right, cut at the medal's own edge
        void DrawLight(PolyCanvas ci, Vector2 c)
        {
            if (MedalLight <= 0f || MedalLight >= 1f)
                return;
            var across = new Vector2(1f, LIGHT_LEAN).normalized;
            float at = Vector2.Dot(c, across) + Mathf.Lerp(-LIGHT_WAY, LIGHT_WAY, MedalLight);
            lightPts.Clear();
            lightPts.AddRange(medalHexO);
            Cut(lightPts, across, at - LIGHT_W * 0.5f, lightCut);
            Cut(lightCut, -across, -(at + LIGHT_W * 0.5f), lightPts);
            if (lightPts.Count > 2)
                ci.DrawColoredPolygon(lightPts, UiColor.WithAlpha(UiKit.TEXT, LIGHT_ALPHA));
        }

        /// <summary>What of the convex `shape` lies on the side of the line where a point's share of `n` is at least `d`.</summary>
        public static void Cut(List<Vector2> shape, Vector2 n, float d, List<Vector2> into)
        {
            into.Clear();
            for (int i = 0; i < shape.Count; i++)
            {
                Vector2 a = shape[i], b = shape[(i + 1) % shape.Count];
                float at = Vector2.Dot(a, n) - d, bt = Vector2.Dot(b, n) - d;
                if (at >= 0f)
                    into.Add(a);
                if (at >= 0f != bt >= 0f)
                    into.Add(Vector2.Lerp(a, b, at / (at - bt)));
            }
        }
    }
}
