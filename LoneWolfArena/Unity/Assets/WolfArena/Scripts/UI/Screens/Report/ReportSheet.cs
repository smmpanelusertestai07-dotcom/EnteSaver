// The REPORT sheet, new in Unity (no Godot source: OWNER CHANGE 15 Dec), in the lobby's popup look (the screen blurred
// and darkened behind, ui.gd's popup_header with its X over popup_body): "REPORT <NAME>", one reason picked from big
// rows, TELL US MORE (OPTIONAL) with its counter (200 characters; the keyboard lift serves the field as every field),
// for a chat line the lines it will send (ADD THEIR LAST MESSAGES, on), ALSO BLOCK <NAME> (off; the game's own
// block), SEND (once a reason is picked; once per sheet; SENDING... while it goes) and CANCEL. The server's answer
// replaces the form with its line (ReportRules.AnswerText) and CLOSE; after a report that went, MY REPORTS shows the
// list in the sheet (MyReports). Words and rules: Server/ReportRules.cs; the door: ReportHooks.
// Node names: ReportSheet, Frame, Close (the X), ReportReason_<code>, ReportWordsHead, ReportWords, ReportCount,
// ReportLinesToggle, ReportLines (ReportLine_<n>), ReportBlock, ReportAnswer, ReportCancel, ReportSend, ReportMine,
// MyReports.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class ReportSheet : VisualElement
    {
        /// <summary>The frame's width; the answer's and the lines' text wrap inside it.</summary>
        public const float WIDTH = 780f;
        public const float TEXT_W = 700f;
        /// <summary>A reason row's height (two rows side by side, three deep: the sheet with five chat lines fits
        /// the 720 px canvas).</summary>
        public const float ROW_H = 48f;
        /// <summary>open_modal's fade in.</summary>
        public const float FADE_S = 0.15f;

        readonly IReportLink link;
        readonly Dictionary<string, UiButton> reasons = new Dictionary<string, UiButton>(StringComparer.Ordinal);
        readonly List<string> lines;
        readonly UiBox form, column, buttons;
        readonly Label titleLabel;

        /// <summary>The sheet has gone (CANCEL, CLOSE, the X, Android back, or the screen under it went).</summary>
        public event Action Closed;

        /// <summary>Who is reported and where (a copy of what Open was given).</summary>
        public ReportTarget Target { get; }
        /// <summary>The reason picked ("" none yet).</summary>
        public string Reason { get; private set; } = "";
        /// <summary>SEND went (it goes once).</summary>
        public bool Sent { get; private set; }
        /// <summary>The server's answer (null until it came).</summary>
        public ReportAnswer Answer { get; private set; }
        public bool IsClosed { get; private set; }

        public IReadOnlyDictionary<string, UiButton> Reasons => reasons;
        /// <summary>The header's X (node "Close").</summary>
        public UiButton X { get; }
        public UiLineEdit Words { get; }
        public Label Count { get; }
        /// <summary>ADD THEIR LAST MESSAGES (a chat report with lines; else null) and the lines it sends.</summary>
        public UiButton LinesToggle { get; }
        public UiBox LinesBox { get; }
        /// <summary>ALSO BLOCK <NAME> (null when the player is blocked already).</summary>
        public UiButton BlockTick { get; }
        /// <summary>The answer's line (shown once the server answered).</summary>
        public Label AnswerLine { get; }
        public UiButton SendButton { get; }
        public UiButton CancelButton { get; }
        /// <summary>MY REPORTS under the thank-you line (shown once a report went) and the list it shows (null until).</summary>
        public UiButton MineButton { get; }
        public MyReports Mine { get; private set; }
        /// <summary>The header's title (REPORT <NAME>; MY REPORTS once the list shows).</summary>
        public Label TitleLabel => titleLabel;

        public ReportSheet(ReportTarget t, IReportLink link)
        {
            this.link = link;
            Target = new ReportTarget
            {
                Id = t.Id ?? "", Name = t.Name ?? "", Ctx = t.Ctx ?? "", CtxId = t.CtxId ?? "", CtxT = t.CtxT,
                Lines = t.Lines != null ? new List<string>(t.Lines) : new List<string>(),
            };
            lines = ReportRules.LinesOf(Target);
            name = "ReportSheet";
            UiKit.FullRect(this);
            pickingMode = PickingMode.Position;                  // mouse_filter STOP: the screen under it takes no touch
            Add(UiKit.FullRect(UiKit.BlurShade(0.72f)));
            var frame = new UiBox(true) { name = "Frame" };
            frame.Separation = 0;
            frame.style.position = Position.Absolute;
            frame.style.left = Length.Percent(50f);
            frame.style.top = Length.Percent(50f);
            frame.style.width = WIDTH;
            frame.style.marginLeft = -WIDTH * 0.5f;
            frame.style.translate = new Translate(0f, Length.Percent(-50f));
            Add(frame);
            var head = UiKit.PopupHeader(ReportRules.Title(Target.Name), 26, 56f);
            X = (UiButton)UiKit.Child(head, "Close");
            titleLabel = (Label)UiKit.Child(UiKit.Child(head, "Strip"), "Title");
            X.Pressed += Close;
            frame.AddChild(head);
            var panel = UiKit.PopupBody();
            frame.AddChild(panel);
            var v = new UiBox(true);
            v.Separation = 8;
            panel.AddChild(v);
            column = v;

            form = new UiBox(true) { name = "ReportForm" };
            form.Separation = 8;
            v.AddChild(form);
            // the reasons: big rows, two side by side, one picked (a group of toggles)
            var group = new UiButtonGroup();
            UiBox pair = null;
            for (int i = 0; i < ReportRules.REASONS.Count; i++)
            {
                if (i % 2 == 0)
                {
                    pair = new UiBox(false);
                    pair.Separation = 8;
                    form.AddChild(pair);
                }
                string code = ReportRules.REASONS[i].Key;
                UiButton b = ReasonRow(ReportRules.REASONS[i].Value, group);
                b.name = "ReportReason_" + code;
                b.Pressed += () => Pick(code);
                reasons[code] = b;
                pair.AddChild(b);
            }
            // TELL US MORE (OPTIONAL) and its counter
            var wordsHead = new UiBox(false);
            var wordsLabel = UiKit.Label(ReportRules.WORDS_HEAD, 17, UiKit.TEXT_DIM, "bold");
            wordsLabel.name = "ReportWordsHead";
            UiLayout.SetSizeFlagsHorizontal(wordsLabel, UiLayout.SIZE_EXPAND_FILL);
            wordsHead.AddChild(wordsLabel);
            Count = UiKit.Label(ReportRules.CountText(""), 17, UiKit.TEXT_DIM, "bold");
            Count.name = "ReportCount";
            wordsHead.AddChild(Count);
            form.AddChild(wordsHead);
            Words = new UiLineEdit { name = "ReportWords" };
            Words.MaxLength = ReportRules.WORDS_MAX;
            UiLayout.SetSizeFlagsHorizontal(Words, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetCustomMinimumSize(Words, new Vector2(0f, 52f));
            Words.AddThemeFontOverride("semi");
            Words.AddThemeFontSizeOverride(20);
            var br = new[] { "br" };
            Words.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 14f, br));
            Words.AddThemeStyleboxOverride("focus", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 2, UiKit.TEXT, 14f, br));
            Words.AddThemeColorOverride("font_color", UiKit.TEXT);
            Words.AddThemeColorOverride("caret_color", UiKit.TEXT);
            Words.TextChanged += s => Count.text = ReportRules.CountText(s);
            form.AddChild(Words);
            // a chat line: the lines it sends (on), each on one line
            if (lines.Count > 0)
            {
                LinesToggle = Tick(ReportRules.LINES_HEAD, true);
                LinesToggle.name = "ReportLinesToggle";
                LinesToggle.Toggled += on => UiLayout.SetVisible(LinesBox, on);
                form.AddChild(LinesToggle);
                LinesBox = new UiBox(true) { name = "ReportLines" };
                LinesBox.Separation = 2;
                for (int i = 0; i < lines.Count; i++)
                {
                    Label l = UiKit.Ellipsis(UiKit.Label("\"" + lines[i] + "\"", 17, UiKit.TEXT_DIM, "semi"));
                    l.name = "ReportLine_" + i;
                    UiLayout.SetCustomMinimumSize(l, new Vector2(TEXT_W, 0f));
                    LinesBox.AddChild(l);
                }
                form.AddChild(LinesBox);
            }
            // ALSO BLOCK <NAME> (off)
            if (!link.IsBlocked(Target.Id))
            {
                BlockTick = Tick(ReportRules.BlockText(Target.Name), false);
                BlockTick.name = "ReportBlock";
                form.AddChild(BlockTick);
            }
            // the answer (once it came)
            AnswerLine = UiKit.Label("", 21, UiKit.TEXT, "semi");
            AnswerLine.name = "ReportAnswer";
            AnswerLine.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(AnswerLine, new Vector2(TEXT_W, 0f));
            UiLayout.SetVisible(AnswerLine, false);
            v.AddChild(AnswerLine);
            // CANCEL, SEND (MY REPORTS once a report went)
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End, name = "ReportButtons" };
            buttons = row;
            row.Separation = 12;
            CancelButton = UiKit.Button(ReportRules.CANCEL, 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            CancelButton.name = "ReportCancel";
            CancelButton.Pressed += Close;
            row.AddChild(CancelButton);
            SendButton = UiKit.Button(ReportRules.SEND, 22, "primary", new Vector2(230f, UiKit.TOUCH_MIN));
            SendButton.name = "ReportSend";
            SendButton.Disabled = true;
            SendButton.Pressed += Send;
            row.AddChild(SendButton);
            MineButton = UiKit.Button(ReportRules.MY_REPORTS, 20, "primary", new Vector2(230f, UiKit.TOUCH_MIN));
            MineButton.name = "ReportMine";
            MineButton.Pressed += ShowMine;
            UiLayout.SetVisible(MineButton, false);
            row.AddChild(MineButton);
            v.AddChild(row);
            RegisterCallback<DetachFromPanelEvent>(_ => Gone());
            UiKit.FadeIn(this, FADE_S);
        }

        /// <summary>A reason's big row: a toggle of the group, dark, lit yellow once picked.</summary>
        static UiButton ReasonRow(string text, UiButtonGroup group)
        {
            var b = new UiButton { text = text };
            b.ToggleMode = true;
            b.ButtonGroup = group;
            b.focusable = false;
            b.CustomMinimumSize = new Vector2(0f, ROW_H);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.style.flexBasis = 0f;                 // (the two of a row are equally wide, whatever they say)
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(19);
            var corners = new[] { "br" };
            var normal = UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.76f), 8, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 12f, corners);
            var hover = (StyleBoxFlat)normal.Duplicate();
            hover.BgColor = UiColor.WithAlpha(UiKit.LINE, 0.08f);
            var on = UiKit.Chamfer(UiKit.ACCENT, 8, 0, null, 12f, corners);
            b.AddThemeStyleboxOverride("normal", normal);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("pressed", on);
            b.AddThemeStyleboxOverride("hover_pressed", on);
            b.AddThemeStyleboxOverride("disabled", normal);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.AddThemeColorOverride("font_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_hover_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_pressed_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_hover_pressed_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_disabled_color", UiKit.TEXT_DIM);
            b.Pressed += () => UiKit.Play("ui_select", -6.0);
            return b;
        }

        /// <summary>A tick: a toggle row, dark when off, a light slab when on.</summary>
        static UiButton Tick(string text, bool on)
        {
            var b = new UiButton { text = text };
            b.ToggleMode = true;
            b.ButtonPressed = on;
            b.focusable = false;
            b.CustomMinimumSize = new Vector2(0f, 44f);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(17);
            var corners = new[] { "br" };
            var normal = UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 6, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 12f, corners);
            var lit = UiKit.Chamfer(UiKit.LIGHT, 6, 1, UiKit.LIGHT, 12f, corners);
            b.AddThemeStyleboxOverride("normal", normal);
            b.AddThemeStyleboxOverride("hover", normal);
            b.AddThemeStyleboxOverride("pressed", lit);
            b.AddThemeStyleboxOverride("hover_pressed", lit);
            b.AddThemeStyleboxOverride("disabled", normal);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.AddThemeColorOverride("font_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_hover_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_pressed_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_hover_pressed_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_disabled_color", UiKit.TEXT_DIM);
            b.Pressed += () => UiKit.Play("ui_click", -4.0);
            return b;
        }

        /// <summary>The reason picked (a row's tap): SEND can go.</summary>
        public void Pick(string code)
        {
            if (Sent || !reasons.TryGetValue(code, out UiButton b))
                return;
            Reason = code;
            b.ButtonPressed = true;
            SendButton.Disabled = false;
        }

        /// <summary>SEND: once, with a reason. The block (ticked) is made at once, whatever the server answers; the
        /// chat lines go only while ADD THEIR LAST MESSAGES is on.</summary>
        public void Send()
        {
            if (Sent || IsClosed || Reason == "")
                return;
            Sent = true;
            SendButton.text = ReportRules.SENDING;
            SendButton.Disabled = true;
            foreach (UiButton b in reasons.Values)
                b.Disabled = true;
            Words.Editable = false;
            if (LinesToggle != null)
                LinesToggle.Disabled = true;
            if (BlockTick != null)
            {
                BlockTick.Disabled = true;
                if (BlockTick.ButtonPressed)
                    link.Block(Target.Id, Target.Name);
            }
            var sent = new ReportTarget
            {
                Id = Target.Id, Name = Target.Name, Ctx = Target.Ctx, CtxId = Target.CtxId, CtxT = Target.CtxT,
                Lines = LinesToggle != null && LinesToggle.ButtonPressed ? new List<string>(lines) : new List<string>(),
            };
            link.Send(sent, Reason, Words.Text, OnAnswer);
        }

        /// <summary>The server's answer: its line in the form's place, CLOSE for CANCEL, MY REPORTS when it went.</summary>
        void OnAnswer(ReportAnswer a)
        {
            if (IsClosed)
                return;                                      // (closed while it went: the report went all the same)
            Answer = a ?? ReportRules.AnswerOf(false, null, "net", 0);
            UiLayout.SetVisible(form, false);
            AnswerLine.text = Answer.Text;
            AnswerLine.style.color = Answer.Ok ? UiKit.TEXT : UiKit.BAD;
            UiLayout.SetVisible(AnswerLine, true);
            UiLayout.SetVisible(SendButton, false);
            UiLayout.SetVisible(MineButton, Answer.Ok);
            CancelButton.text = ReportRules.CLOSE;
        }

        /// <summary>MY REPORTS (the thank-you line's button): the list in the answer's place, read at once; CLOSE stays.</summary>
        public void ShowMine()
        {
            if (IsClosed || Mine != null || Answer == null || !Answer.Ok)
                return;
            titleLabel.text = ReportRules.MY_REPORTS;
            UiLayout.SetVisible(AnswerLine, false);
            UiLayout.SetVisible(MineButton, false);
            Mine = new MyReports(link, MyReports.SHEET_LIST_H);
            column.Insert(column.IndexOf(buttons), Mine);
            column.Sort();
            Mine.Load();
        }

        /// <summary>Android back: the sheet goes.</summary>
        public void Back() => Close();

        /// <summary>CANCEL, CLOSE, the X: the sheet goes (a report already sent is not called back).</summary>
        public void Close()
        {
            if (IsClosed)
                return;
            IsClosed = true;
            RemoveFromHierarchy();
            Closed?.Invoke();
        }

        /// <summary>The screen under it went (the sheet left the panel with it): closed as well, its answer not shown.</summary>
        void Gone()
        {
            if (IsClosed)
                return;
            IsClosed = true;
            Closed?.Invoke();
        }
    }
}
