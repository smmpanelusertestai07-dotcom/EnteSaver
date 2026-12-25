// MY REPORTS, new in Unity (no Godot source: OWNER CHANGE 15 Dec): the players this account reported in the last 30 days,
// newest first (GET /v1/reports through IReportLink.Mine; Server/ReportRules.cs cleans and sorts the rows), each row the
// player's name (A PLAYER for an account that is gone), the reason's words, the day in India's clock and the server's
// answer: RECEIVED (grey), ACTION TAKEN (green), NO VIOLATION FOUND (white), CLOSED (grey); LOADING... while it is read,
// NO REPORTS IN THE LAST 30 DAYS. with none, a line when it could not be read, and the footer WE NEVER TELL A PLAYER WHO
// REPORTED THEM. Shown as a page over the settings panel (Settings > ONLINE > REPORTS > My reports: OpenIn) and inside
// the REPORT sheet after its thank-you line (ReportSheet.ShowMine).
// Node names: MyReports, MyReportsScroll, MyReportsRows (MyReport_<n>: ReportName, ReportWhat, ReportState),
// MyReportsLine, MyReportsFooter; the settings row's MyReportsOpen.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class MyReports : UiBox
    {
        /// <summary>The list's height inside the REPORT sheet (the settings page's list fills its page).</summary>
        public const float SHEET_LIST_H = 330f;
        public const float ROW_H = 58f;
        /// <summary>The settings page's width.</summary>
        public const float PAGE_W = 900f;
        /// <summary>The settings row's help line.</summary>
        public const string ROW_NOTE = "The players you reported in the last 30 days and what happened";
        /// <summary>The meta that marks the settings rows new in Unity (no Godot source): the tests that hold the ONLINE
        /// page to Godot's leave them out.</summary>
        public const string NEW_IN_UNITY = "unity_only";

        readonly IReportLink link;
        readonly UiBox rows;

        /// <summary>The list read is on its way.</summary>
        public bool Loading { get; private set; }
        /// <summary>The rows shown (null until read, and when it could not be read).</summary>
        public List<ReportRow> Shown { get; private set; }
        public UiScroll Scroll { get; }
        /// <summary>LOADING..., the empty line or the failed one (hidden while rows show).</summary>
        public Label Line { get; }
        public Label Footer { get; }
        public UiBox RowsBox => rows;

        /// <summary>The list over `link` (ReportHooks.LinkNow() in the game); `listH` 0: it fills its page, else that tall.</summary>
        public MyReports(IReportLink link, float listH) : base(true)
        {
            this.link = link;
            name = "MyReports";
            Separation = 10;
            Scroll = new UiScroll { name = "MyReportsScroll" };
            UiKit.StyleScroll(Scroll);
            UiLayout.SetSizeFlagsHorizontal(Scroll, UiLayout.SIZE_EXPAND_FILL);
            if (listH > 0f)
                UiLayout.SetCustomMinimumSize(Scroll, new Vector2(0f, listH));
            else
                UiLayout.SetSizeFlagsVertical(Scroll, UiLayout.SIZE_EXPAND_FILL);
            AddChild(Scroll);
            rows = new UiBox(true) { name = "MyReportsRows" };
            rows.Separation = 6;
            UiLayout.SetSizeFlagsHorizontal(rows, UiLayout.SIZE_EXPAND_FILL);
            Scroll.Add(rows);
            Line = UiKit.Label("", 18, UiKit.TEXT_DIM, "semi");
            Line.name = "MyReportsLine";
            Line.style.whiteSpace = WhiteSpace.Normal;
            rows.AddChild(Line);
            Footer = UiKit.Label(ReportRules.MY_FOOTER, 17, UiKit.TEXT_DIM, "bold");
            Footer.name = "MyReportsFooter";
            Footer.style.whiteSpace = WhiteSpace.Normal;
            AddChild(Footer);
        }

        /// <summary>Reads the list (again): LOADING... until the server answers.</summary>
        public void Load()
        {
            Loading = true;
            Shown = null;
            rows.Clear();
            rows.AddChild(Line);
            Line.text = ReportRules.MY_LOADING;
            Line.style.color = UiKit.TEXT_DIM;
            UiLayout.SetVisible(Line, true);
            link.Mine(Show);
        }

        /// <summary>The server's rows (newest first; null: not read).</summary>
        void Show(List<ReportRow> got)
        {
            Loading = false;
            rows.Clear();
            rows.AddChild(Line);
            if (got == null)
            {
                Line.text = ReportRules.MY_FAILED;
                Line.style.color = UiKit.BAD;
                return;
            }
            Shown = new List<ReportRow>(got);
            if (Shown.Count == 0)
            {
                Line.text = ReportRules.MY_EMPTY;
                Line.style.color = UiKit.TEXT_DIM;
                return;
            }
            UiLayout.SetVisible(Line, false);
            for (int i = 0; i < Shown.Count; i++)
                rows.AddChild(Row(Shown[i], i));
            UiKit.DragScroll(Scroll, rows);          // a finger drag on a row scrolls the list
        }

        /// <summary>A state word's colour: grey, green (the game's green: the PAID pills') or white.</summary>
        public static Color ToneColor(ReportTone tone)
        {
            switch (tone)
            {
                case ReportTone.Green: return CoinsDraw.GREEN;
                case ReportTone.White: return UiKit.TEXT;
                default: return UiKit.TEXT_DIM;
            }
        }

        /// <summary>One report: the name over the reason and the day, the state word at the right end.</summary>
        static UiPanel Row(ReportRow r, int i)
        {
            var row = new UiPanel { name = "MyReport_" + i };
            var st = UiKit.Chamfer(UiKit.ROW, 6, 0, Color.clear, 14f, new[] { "br" });
            st.ContentMarginTop = 6f;
            st.ContentMarginBottom = 6f;
            row.AddThemeStyleboxOverride("panel", st);
            UiLayout.SetCustomMinimumSize(row, new Vector2(0f, ROW_H));
            var h = new UiBox(false);
            h.Separation = 12;
            row.AddChild(h);
            var col = new UiBox(true);
            col.Separation = 0;
            UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(col);
            Label who = UiKit.Ellipsis(UiKit.Label(ReportRules.RowName(r), 19, UiKit.TEXT, "bold"));
            who.name = "ReportName";
            col.AddChild(who);
            string day = ReportRules.DayText(r.At);
            Label what = UiKit.Ellipsis(UiKit.Label(ReportRules.RowReason(r.Reason) + (day != "" ? "  ·  " + day : ""), 17, UiKit.TEXT_DIM, "semi"));
            what.name = "ReportWhat";
            col.AddChild(what);
            Label state = UiKit.Label(ReportRules.StateWord(r.State), 17, ToneColor(ReportRules.StateTone(r.State)), "heavy");
            state.name = "ReportState";
            UiLayout.SetSizeFlagsVertical(state, UiLayout.SIZE_SHRINK_CENTER);
            h.AddChild(state);
            return row;
        }

        // ------------------------------------------------------------------ the settings panel

        /// <summary>SettingsOnline's REPORTS section: "My reports" with OPEN (MY REPORTS as a page over the panel).</summary>
        public static void AddSettingsRows(SettingsPanel panel)
        {
            UiBox section = UiKit.Section("REPORTS");
            UiLayout.SetMeta(section, NEW_IN_UNITY, true);
            panel.Body.AddChild(section);
            var open = UiKit.Button("OPEN", 18, "light", new Vector2(170f, 52f));
            open.name = "MyReportsOpen";
            open.Pressed += () => OpenIn(panel);
            UiPanel row = panel.Plate("My reports", open, ROW_NOTE);
            UiLayout.SetSizeFlagsHorizontal(open, UiLayout.SIZE_SHRINK_END);    // at the row's end (the note takes the rest)
            UiLayout.SetMeta(row, NEW_IN_UNITY, true);
            panel.Body.AddChild(row);
        }

        /// <summary>MY REPORTS as a page over the settings panel (its X and Android back close it), read at once.</summary>
        public static MyReports OpenIn(SettingsPanel panel)
        {
            UiBox v = panel.OpenSheet(ReportRules.MY_REPORTS, PAGE_W);
            var list = new MyReports(ReportHooks.LinkNow(), 0f);
            UiLayout.SetSizeFlagsVertical(list, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsHorizontal(list, UiLayout.SIZE_EXPAND_FILL);
            v.AddChild(list);
            list.Load();
            return list;
        }
    }
}
