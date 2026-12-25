using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The speed test's result, one page that fits on one screenshot: on top what is slow and the level to play on, under it
    /// the table of the steps and the phone's facts beside it, at the bottom what to do with it and AGAIN and DONE. The texts
    /// are SpeedTestReport's, the sizes are canvas units (UiRoot: 720 high, 1280 wide or more).
    /// </summary>
    public sealed class SpeedTestPage
    {
        public const string PROMPT = "TAKE A SCREENSHOT AND SEND IT";

        /// <summary>Over the match's HUD, its pause menu and results.</summary>
        public const float LAYER = 200f;

        const float ROW = 33f, ROW_MANY = 27f;       // (with the big map's rows)
        const int TEXT = 18;
        static readonly float[] WIDTHS = { 230f, 62f, 62f, 90f, 86f, 82f, 62f, 66f, 62f, 90f };       // (SpeedTestReport.COLUMNS)
        const float FACT_NAME = 104f;
        static readonly Color GROUND = new Color(0.06f, 0.05f, 0.08f, 1f);
        static readonly Color STRIPE = new Color(1f, 1f, 1f, 0.05f);

        readonly UIDocument document;

        /// <summary>The page itself (it covers the screen), and what a test reads of it.</summary>
        public VisualElement Root { get; }
        public Label SlowLine { get; }
        public Label BestLine { get; }
        public VisualElement Table { get; }
        public VisualElement Facts { get; }
        public UiButton AgainButton { get; }
        public UiButton DoneButton { get; }

        /// <summary>The page under `owner`: `again` and `done` are its two buttons; `bay`: the big map's rows, under the others.</summary>
        public SpeedTestPage(Component owner, SpeedPhone phone, IReadOnlyList<SpeedRow> rows, Action again, Action done, IReadOnlyList<SpeedRow> bay = null)
            : this(UiRoot.Create(owner, null, "SpeedTestPage"), phone, rows, again, done, bay)
        {
        }

        /// <summary>The page on `doc` (tests give a document that draws into a picture).</summary>
        public SpeedTestPage(UIDocument doc, SpeedPhone phone, IReadOnlyList<SpeedRow> rows, Action again, Action done, IReadOnlyList<SpeedRow> bay = null)
        {
            document = doc;
            document.sortingOrder = LAYER;
            SlowPart slow = SpeedTestRules.Slow(rows, phone.LimitFps, phone.Memory);
            int best = SpeedTestRules.BestLevel(rows, phone.LimitFps);

            Root = UiKit.FullRect(new VisualElement { name = "SpeedTest" });
            Root.style.backgroundColor = GROUND;
            Root.style.paddingTop = 14f;
            Root.style.paddingBottom = 14f;
            Root.style.paddingLeft = 24f;
            Root.style.paddingRight = 24f;
            document.rootVisualElement.Add(Root);
            var page = new VisualElement();
            page.style.flexGrow = 1f;
            Root.Add(page);
            UiKit.PadClearOfCutout(page, true, true);

            // What it means, in words.
            VisualElement top = Line();
            top.style.justifyContent = Justify.SpaceBetween;
            SlowLine = UiKit.Label(SpeedTestReport.SlowLine(slow), 34, slow == SlowPart.Nothing ? UiKit.TEXT : UiKit.ACCENT);
            top.Add(SlowLine);
            top.Add(UiKit.Label("SPEED TEST", 24, Palette.TextDim));
            page.Add(top);
            BestLine = UiKit.Label(SpeedTestReport.BestLine(best), 28);
            page.Add(BestLine);
            string helps = SpeedTestReport.HelpsLine(rows, phone.LimitFps);
            page.Add(UiKit.Label(helps.Length > 0 ? helps : " ", TEXT, Palette.TextDim, "semi"));

            // The steps, and the phone beside them.
            VisualElement middle = Line();
            middle.style.alignItems = Align.FlexStart;
            middle.style.marginTop = 6f;
            middle.style.flexGrow = 1f;
            page.Add(middle);
            Table = new VisualElement { name = "Table" };
            middle.Add(Table);
            Table.Add(Cells(SpeedTestReport.COLUMNS, Palette.TextDim, false));
            for (int i = 0; i < rows.Count; i++)
                Table.Add(Cells(SpeedTestReport.Cells(rows[i]), i == best ? UiKit.ACCENT
                    : i == SpeedTestRules.RUN && !SpeedTestRules.RunsWell(rows[i]) ? UiKit.GOLD : UiKit.TEXT, i % 2 == 0));
            for (int i = 0; bay != null && i < bay.Count; i++)
                Table.Add(Cells(SpeedTestReport.Cells(bay[i]), SpeedTestRules.BayWell(bay[i]) ? UiKit.TEXT : UiKit.GOLD, (rows.Count + i) % 2 == 0));
            if (bay != null && bay.Count > 0)
                for (int i = 0; i < Table.childCount; i++)
                    Table[i].style.height = ROW_MANY;
            Facts = new VisualElement { name = "Facts" };
            Facts.style.flexGrow = 1f;
            Facts.style.flexShrink = 1f;
            Facts.style.flexBasis = 0f;
            Facts.style.marginLeft = 22f;
            middle.Add(Facts);
            foreach ((string name, string value) in SpeedTestReport.Facts(phone))
                Facts.Add(Fact(name, value));

            // What to do with it.
            VisualElement bottom = Line();
            bottom.style.flexShrink = 0f;
            page.Add(bottom);
            Label prompt = UiKit.Label(PROMPT, 28, UiKit.ACCENT);
            prompt.style.flexGrow = 1f;
            bottom.Add(prompt);
            AgainButton = UiKit.Button("AGAIN", 22, "dark", new Vector2(180f, 60f));
            AgainButton.name = "Again";
            AgainButton.Pressed += again;
            bottom.Add(AgainButton);
            DoneButton = UiKit.Button("DONE", 22, "primary", new Vector2(220f, 60f));
            DoneButton.name = "Done";
            DoneButton.Pressed += done;
            DoneButton.style.marginLeft = 14f;
            bottom.Add(DoneButton);
        }

        /// <summary>The page goes.</summary>
        public void Close()
        {
            Root.RemoveFromHierarchy();
            if (document != null)
                UnityEngine.Object.Destroy(document.gameObject);
        }

        static VisualElement Line()
        {
            var e = new VisualElement();
            e.style.flexDirection = FlexDirection.Row;
            e.style.alignItems = Align.Center;
            return e;
        }

        static VisualElement Cells(IReadOnlyList<string> texts, Color color, bool stripe)
        {
            VisualElement row = Line();
            row.style.height = ROW;
            if (stripe)
                row.style.backgroundColor = STRIPE;
            for (int i = 0; i < texts.Count; i++)
            {
                Label cell = UiKit.Label(texts[i], TEXT, color, "semi");
                cell.style.width = WIDTHS[i];
                cell.style.unityTextAlign = i == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
                cell.style.paddingRight = 6f;
                cell.style.paddingLeft = i == 0 ? 6f : 0f;
                row.Add(cell);
            }
            return row;
        }

        static VisualElement Fact(string name, string value)
        {
            VisualElement line = Line();
            line.style.alignItems = Align.FlexStart;
            line.style.marginBottom = 5f;
            Label what = UiKit.Label(name, TEXT, Palette.TextDim, "semi");
            what.style.width = FACT_NAME;
            what.style.flexShrink = 0f;
            line.Add(what);
            Label told = UiKit.Label(value, TEXT, UiKit.TEXT, "semi");
            told.style.flexGrow = 1f;
            told.style.flexShrink = 1f;
            told.style.flexBasis = 0f;
            told.style.whiteSpace = WhiteSpace.Normal;
            line.Add(told);
            return line;
        }
    }
}
