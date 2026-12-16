using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>The server and the game as the REPORT sheet and MY REPORTS see them: the reports sent (answered when the
    /// test says), MY REPORTS' rows (at once, or held until the test answers), the blocks made.</summary>
    sealed class FakeReportLink : IReportLink
    {
        public readonly List<(ReportTarget t, string reason, string words)> Sent = new List<(ReportTarget, string, string)>();
        public readonly List<(string id, string name)> Blocks = new List<(string, string)>();
        public readonly HashSet<string> Blocked = new HashSet<string>(StringComparer.Ordinal);
        public Action<ReportAnswer> Pending;
        public List<ReportRow> Rows;
        public int MineCalls;
        public Action<List<ReportRow>> MinePending;
        public bool HoldMine;

        public string MyId { get; set; } = ReportSheetTests.ME;

        public void Send(ReportTarget t, string reason, string words, Action<ReportAnswer> done)
        {
            Sent.Add((t, reason, words));
            Pending = done;
        }

        public void Mine(Action<List<ReportRow>> done)
        {
            MineCalls++;
            if (HoldMine)
                MinePending = done;
            else
                done(Rows);
        }

        public bool IsBlocked(string id) => Blocked.Contains(id);

        public void Block(string id, string name)
        {
            Blocks.Add((id, name));
            Blocked.Add(id);
        }

        /// <summary>The server's answer to the last report (the queue's reply as ServerApi.SendReport maps it).</summary>
        public void Answer(bool ok, GDict data, string err, int code) => Pending(ReportRules.AnswerOf(ok, data, err, code));
    }

    /// <summary>
    /// REPORT A PLAYER's sheet (new in Unity, OWNER CHANGE 15 Dec): "REPORT <NAME>", one reason of six, TELL US MORE
    /// with its counter, a chat report's last lines (on), ALSO BLOCK (off; the game's block), SEND once a reason is
    /// picked and only once, the server's answer in words; and ReportHooks.Open, the door every place calls: no sheet
    /// for yourself or a name that is no player's, one sheet at a time, Android back closes it. The words and the
    /// request's body are ReportRulesTests' and ServerApiReportTests'.
    /// </summary>
    public sealed class ReportSheetTests
    {
        public const string THEM = "0123456789abcdef0123456789abcdef";
        public const string ME = "fedcba9876543210fedcba9876543210";

        UiFonts fonts;
        FakeAudio audio;
        FakeReportLink link;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            audio = new FakeAudio();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            ReportHooks.ResetForTests();
            link = new FakeReportLink();
            ReportHooks.Link = link;
        }

        [TearDown]
        public void DropTheServices()
        {
            ReportHooks.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static ReportTarget Target(string ctx, string name = "Ravi_07", List<string> lines = null) => new ReportTarget
        {
            Id = THEM, Name = name, Ctx = ctx, CtxId = ctx == ReportRules.CTX_MATCH ? "room-7f3a" : "", CtxT = 1764950340000,
            Lines = lines ?? new List<string>(),
        };

        static ReportSheet Open(ReportTarget t, VisualElement layer = null)
        {
            var sheet = ReportHooks.Open(t, layer ?? new VisualElement());
            Assert.That(sheet, Is.Not.Null, "a sheet for " + t.Ctx);
            return sheet;
        }

        static string Title(ReportSheet sheet) => sheet.Q<Label>("Title").text;

        // ------------------------------------------------------------------ what it shows

        [Test]
        public void TheSheetNamesThePlayerAndOffersTheSixReasonsInOrder()
        {
            var sheet = Open(Target(ReportRules.CTX_MATCH));
            Assert.That(Title(sheet), Is.EqualTo("REPORT RAVI_07"));
            var shown = new List<string>();
            sheet.Query<UiButton>().ForEach(b =>
            {
                if (b.name.StartsWith("ReportReason_", StringComparison.Ordinal))
                    shown.Add(b.name.Substring("ReportReason_".Length) + "=" + b.text);
            });
            Assert.That(shown, Is.EqualTo(new[]
            {
                "cheat=CHEATING OR HACKS", "abuse_chat=ABUSIVE CHAT", "abuse_voice=ABUSIVE VOICE CHAT", "name=OFFENSIVE NAME",
                "leaving=QUITTING MATCHES ON PURPOSE", "other=SOMETHING ELSE",
            }));
            Assert.That(sheet.Q<Label>("ReportWordsHead").text, Is.EqualTo("TELL US MORE (OPTIONAL)"));
            Assert.That(sheet.Count.text, Is.EqualTo("0/200"));
            Assert.That(sheet.Words.MaxLength, Is.EqualTo(200));
            Assert.That(sheet.BlockTick.text, Is.EqualTo("ALSO BLOCK RAVI_07"));
            Assert.That(sheet.BlockTick.ButtonPressed, Is.False, "the block tick starts off");
            Assert.That(sheet.LinesToggle, Is.Null, "only a chat report sends lines");
            Assert.That(sheet.SendButton.text, Is.EqualTo("SEND"));
            Assert.That(sheet.CancelButton.text, Is.EqualTo("CANCEL"));
            Assert.That(UiLayout.IsVisible(sheet.AnswerLine), Is.False);
        }

        [Test]
        public void ANamelessPlayerIsAPlayer()
        {
            var sheet = Open(Target(ReportRules.CTX_CARD, ""));
            Assert.That(Title(sheet), Is.EqualTo("REPORT A PLAYER"));
            Assert.That(sheet.BlockTick.text, Is.EqualTo("ALSO BLOCK A PLAYER"));
        }

        [Test]
        public void TheCounterCountsTheWords()
        {
            var sheet = Open(Target(ReportRules.CTX_MATCH));
            sheet.Words.Text = "he aims through walls";
            sheet.Words.EmitTextChanged();
            Assert.That(sheet.Count.text, Is.EqualTo("21/200"));
            sheet.Words.Text = new string('x', 250);
            sheet.Words.EmitTextChanged();
            Assert.That(sheet.Words.Text.Length, Is.EqualTo(200), "the field takes 200 characters");
            Assert.That(sheet.Count.text, Is.EqualTo("200/200"));
        }

        [Test]
        public void AChatReportShowsTheLinesItWillSendAndSendsThemOnlyWhileOn()
        {
            var said = new List<string> { "one", "two", "three", "four", "you are trash", "uninstall" };
            var sheet = Open(Target(ReportRules.CTX_CHAT, "Ravi_07", said));
            Assert.That(sheet.LinesToggle, Is.Not.Null);
            Assert.That(sheet.LinesToggle.text, Is.EqualTo("ADD THEIR LAST MESSAGES (UP TO 5)"));
            Assert.That(sheet.LinesToggle.ButtonPressed, Is.True, "on");
            var shown = new List<string>();
            sheet.LinesBox.Query<Label>().ForEach(l => shown.Add(l.text));
            Assert.That(shown, Is.EqualTo(new[] { "\"two\"", "\"three\"", "\"four\"", "\"you are trash\"", "\"uninstall\"" }),
                "the newest five, oldest first");
            sheet.Pick("abuse_chat");
            sheet.SendButton.EmitPressed();
            Assert.That(link.Sent[0].t.Lines, Is.EqualTo(new[] { "two", "three", "four", "you are trash", "uninstall" }));

            var second = Open(Target(ReportRules.CTX_CHAT, "Ravi_07", said));
            second.LinesToggle.EmitPressed();
            Assert.That(second.LinesToggle.ButtonPressed, Is.False);
            Assert.That(UiLayout.IsVisible(second.LinesBox), Is.False, "off: the lines are not shown");
            second.Pick("abuse_chat");
            second.SendButton.EmitPressed();
            Assert.That(link.Sent[1].t.Lines, Is.Empty, "off: no lines sent");
        }

        [Test]
        public void AChatReportWithNoLinesHasNoToggle()
        {
            var sheet = Open(Target(ReportRules.CTX_CHAT, "Ravi_07", new List<string> { " ", "\u200B" }));
            Assert.That(sheet.LinesToggle, Is.Null);
            Assert.That(sheet.Q("ReportLines"), Is.Null);
        }

        // ------------------------------------------------------------------ SEND

        [Test]
        public void SendWaitsForAReason()
        {
            var sheet = Open(Target(ReportRules.CTX_MATCH));
            Assert.That(sheet.SendButton.Disabled, Is.True, "no reason yet");
            sheet.SendButton.EmitPressed();
            sheet.Send();
            Assert.That(link.Sent, Is.Empty, "nothing goes without a reason");
            sheet.Reasons["leaving"].EmitPressed();
            Assert.That(sheet.Reason, Is.EqualTo("leaving"));
            Assert.That(sheet.Reasons["leaving"].ButtonPressed, Is.True);
            Assert.That(sheet.SendButton.Disabled, Is.False);
            sheet.Reasons["cheat"].EmitPressed();
            Assert.That(sheet.Reason, Is.EqualTo("cheat"), "one reason: the last picked");
            Assert.That(sheet.Reasons["leaving"].ButtonPressed, Is.False);
            sheet.Reasons["cheat"].EmitPressed();
            Assert.That(sheet.Reasons["cheat"].ButtonPressed, Is.True, "a second tap keeps it picked");
        }

        [Test]
        public void TheSheetSendsOnce()
        {
            var sheet = Open(Target(ReportRules.CTX_MATCH));
            sheet.Reasons["cheat"].EmitPressed();
            sheet.Words.Text = "he aims through walls";
            sheet.SendButton.EmitPressed();
            sheet.SendButton.EmitPressed();
            sheet.Send();
            Assert.That(link.Sent.Count, Is.EqualTo(1), "one send per sheet");
            var (t, reason, words) = link.Sent[0];
            Assert.That((t.Id, t.Name, t.Ctx, t.CtxId, t.CtxT), Is.EqualTo((THEM, "Ravi_07", "match", "room-7f3a", 1764950340000L)));
            Assert.That(reason, Is.EqualTo("cheat"));
            Assert.That(words, Is.EqualTo("he aims through walls"));
            Assert.That(sheet.Sent, Is.True);
            Assert.That(sheet.SendButton.text, Is.EqualTo("SENDING..."));
            Assert.That(sheet.SendButton.Disabled, Is.True);
            Assert.That(sheet.Reasons["other"].Disabled, Is.True, "the reasons are fixed while it goes");
            sheet.Pick("other");
            Assert.That(sheet.Reason, Is.EqualTo("cheat"));
            Assert.That(sheet.Words.Editable, Is.False);
            link.Answer(true, new GDict { ["ok"] = true, ["again"] = false, ["id"] = 12.0 }, "", 200);
            sheet.Send();
            Assert.That(link.Sent.Count, Is.EqualTo(1), "nothing more after the answer");
        }

        [Test]
        public void TheBlockTickBlocks()
        {
            var sheet = Open(Target(ReportRules.CTX_MATCH));
            sheet.BlockTick.EmitPressed();
            Assert.That(sheet.BlockTick.ButtonPressed, Is.True);
            sheet.Pick("abuse_voice");
            Assert.That(link.Blocks, Is.Empty, "nothing before SEND");
            sheet.SendButton.EmitPressed();
            Assert.That(link.Blocks, Is.EqualTo(new[] { (THEM, "Ravi_07") }), "blocked at SEND, whatever the answer");
            link.Answer(false, new GDict(), "net", 0);
            Assert.That(link.Blocks.Count, Is.EqualTo(1));
        }

        [Test]
        public void TheBlockTickLeftOffBlocksNobody()
        {
            var sheet = Open(Target(ReportRules.CTX_ROOM));
            sheet.Pick("name");
            sheet.SendButton.EmitPressed();
            link.Answer(true, new GDict { ["ok"] = true, ["again"] = false, ["id"] = 3.0 }, "", 200);
            Assert.That(link.Blocks, Is.Empty);
        }

        [Test]
        public void APlayerBlockedAlreadyHasNoBlockTick()
        {
            link.Blocked.Add(THEM);
            var sheet = Open(Target(ReportRules.CTX_MATCH));
            Assert.That(sheet.BlockTick, Is.Null);
            Assert.That(sheet.Q("ReportBlock"), Is.Null);
            sheet.Pick("cheat");
            sheet.SendButton.EmitPressed();
            Assert.That(link.Sent.Count, Is.EqualTo(1));
            Assert.That(link.Blocks, Is.Empty);
        }

        // ------------------------------------------------------------------ the answers

        [Test]
        public void EachAnswerSaysItsLine()
        {
            var cases = new (bool ok, GDict data, string err, int code, string line)[]
            {
                (true, new GDict { ["ok"] = true, ["again"] = false, ["id"] = 12.0 }, "", 200,
                    "THANKS. WE GOT YOUR REPORT. MY REPORTS SHOWS WHAT HAPPENS."),
                (true, new GDict { ["ok"] = true, ["again"] = true }, "", 200, "YOU ALREADY REPORTED THIS PLAYER FOR THIS."),
                (false, new GDict(), "reports", 429, "YOU SENT TOO MANY REPORTS TODAY. TRY AGAIN TOMORROW."),
                (false, new GDict(), "player", 404, "THIS PLAYER NO LONGER EXISTS."),
                (false, new GDict(), "busy", 503, "REPORTS ARE PAUSED. TRY AGAIN LATER."),
                (false, new GDict(), "net", 0, "NO INTERNET: YOUR REPORT WAS NOT SENT."),
                (false, new GDict(), "bad", 400, "YOUR REPORT WAS NOT SENT. TRY AGAIN LATER."),
                (false, new GDict(), "maintenance", 503, "YOUR REPORT WAS NOT SENT. TRY AGAIN LATER."),
            };
            foreach (var c in cases)
            {
                var sheet = Open(Target(ReportRules.CTX_MATCH));
                sheet.Pick("cheat");
                sheet.SendButton.EmitPressed();
                link.Answer(c.ok, c.data, c.err, c.code);
                string what = c.code + " " + c.err;
                Assert.That(sheet.Answer, Is.Not.Null, what);
                Assert.That(sheet.AnswerLine.text, Is.EqualTo(c.line), what);
                Assert.That(UiLayout.IsVisible(sheet.AnswerLine), Is.True, what);
                Assert.That(UiLayout.IsVisible(sheet.Q("ReportForm")), Is.False, what + ": the form gives way to the answer");
                Assert.That(UiLayout.IsVisible(sheet.SendButton), Is.False, what);
                Assert.That(sheet.CancelButton.text, Is.EqualTo("CLOSE"), what);
                sheet.CancelButton.EmitPressed();
                Assert.That(sheet.IsClosed, Is.True, what);
            }
            Assert.That(link.Sent.Count, Is.EqualTo(cases.Length));
        }

        [Test]
        public void AnAnswerAfterTheSheetClosedChangesNothing()
        {
            var sheet = Open(Target(ReportRules.CTX_MATCH));
            sheet.Pick("cheat");
            sheet.SendButton.EmitPressed();
            sheet.X.EmitPressed();
            Assert.That(sheet.IsClosed, Is.True);
            Assert.DoesNotThrow(() => link.Answer(true, new GDict { ["ok"] = true, ["again"] = false, ["id"] = 1.0 }, "", 200));
            Assert.That(sheet.Answer, Is.Null);
        }

        // ------------------------------------------------------------------ the door

        [Test]
        public void ReportHooksOpensTheSheetForEachPlace()
        {
            var layer = new VisualElement();
            foreach (string ctx in new[] { "match", "room", "history", "card", "chat" })
            {
                var t = Target(ctx, "Ravi_07", ctx == "chat" ? new List<string> { "uninstall" } : null);
                ReportSheet sheet = ReportHooks.Open(t, layer);
                Assert.That(sheet, Is.Not.Null, ctx);
                Assert.That(ReportHooks.Current, Is.SameAs(sheet), ctx);
                Assert.That(sheet.parent, Is.SameAs(layer), ctx);
                Assert.That(layer.childCount, Is.EqualTo(1), ctx + ": one sheet at a time (the last one opened)");
                Assert.That(sheet.Target.Ctx, Is.EqualTo(ctx));
                Assert.That(sheet.LinesToggle != null, Is.EqualTo(ctx == "chat"), ctx);
                sheet.Pick("other");
                sheet.SendButton.EmitPressed();
                Assert.That(link.Sent[link.Sent.Count - 1].t.Ctx, Is.EqualTo(ctx));
            }
        }

        [Test]
        public void ReportHooksOpenUsesTheLayerAScreenSet()
        {
            var layer = new VisualElement();
            ReportHooks.Layer = () => layer;
            ReportHooks.Open(Target(ReportRules.CTX_CARD));
            Assert.That(ReportHooks.Current, Is.Not.Null);
            Assert.That(ReportHooks.Current.parent, Is.SameAs(layer));
        }

        [Test]
        public void WithNoLayerTheSheetGoesOnTheScenesUiNeverOnTheKeyboardsLayer()
        {
            Services.Register<IClock>(new FakeClock { Ms = 1000 });
            KeyboardLift.Ensure(fonts);
            VisualElement keyboard = KeyboardLift.Document.rootVisualElement;
            var host = new UnityEngine.GameObject("ReportHost");
            try
            {
                ReportHooks.Open(Target(ReportRules.CTX_CARD));
                Assert.That(keyboard.Q<ReportSheet>(), Is.Null, "no scene UI: still never on the keyboard lift's layer");
                VisualElement root = UiRoot.Create(host.transform, fonts).rootVisualElement;
                ReportHooks.Open(Target(ReportRules.CTX_CARD));
                Assert.That(ReportHooks.Current, Is.Not.Null);
                Assert.That(ReportHooks.Current.panel, Is.SameAs(root.panel), "on the app's panel, with the scene's UI");
                Assert.That(keyboard.Q<ReportSheet>(), Is.Null,
                    "never on the keyboard lift's layer: it outlives the scene, and its bar stays over the sheet's field");
            }
            finally
            {
                ReportHooks.ResetForTests();
                UnityEngine.Object.DestroyImmediate(host);
                KeyboardLift.ResetForTests();
            }
        }

        [Test]
        public void NoSheetForYourselfOrForWhatIsNoPlayer()
        {
            var layer = new VisualElement();
            foreach (string id in new[] { ME, "", "bot_2", "0123456789ABCDEF0123456789ABCDEF", THEM + "0", null })
            {
                var t = Target(ReportRules.CTX_MATCH);
                t.Id = id;
                Assert.That(ReportHooks.Open(t, layer), Is.Null, id ?? "null");
                Assert.That(ReportHooks.CanReport(id), Is.False, id ?? "null");
            }
            var odd = Target("lobby");
            Assert.That(ReportHooks.Open(odd, layer), Is.Null, "a place the server does not know");
            Assert.That(ReportHooks.Open(null, layer), Is.Null);
            Assert.That(ReportHooks.Open(Target(ReportRules.CTX_MATCH), null), Is.Null);
            Assert.That(layer.childCount, Is.EqualTo(0));
            Assert.That(ReportHooks.Current, Is.Null);
            Assert.That(ReportHooks.CanReport(THEM), Is.True);
            link.MyId = "";
            Assert.That(ReportHooks.CanReport(THEM), Is.True, "signed out the button still shows; the send answers");
        }

        [Test]
        public void AndroidBackCancelAndTheXCloseIt()
        {
            var layer = new VisualElement();
            Assert.That(ReportHooks.Back(), Is.False, "no sheet: back is the screen's");
            var sheet = ReportHooks.Open(Target(ReportRules.CTX_ROOM), layer);
            int closed = 0;
            sheet.Closed += () => closed++;
            Assert.That(ReportHooks.Back(), Is.True);
            Assert.That(sheet.IsClosed, Is.True);
            Assert.That(sheet.parent, Is.Null);
            Assert.That(closed, Is.EqualTo(1));
            Assert.That(ReportHooks.Current, Is.Null);
            Assert.That(ReportHooks.Back(), Is.False);

            var second = ReportHooks.Open(Target(ReportRules.CTX_ROOM), layer);
            second.CancelButton.EmitPressed();
            Assert.That(second.IsClosed, Is.True);
            Assert.That(ReportHooks.Current, Is.Null);
            var third = ReportHooks.Open(Target(ReportRules.CTX_ROOM), layer);
            third.X.EmitPressed();
            Assert.That(third.IsClosed, Is.True);
            Assert.That(layer.childCount, Is.EqualTo(0));
            Assert.That(link.Sent, Is.Empty, "closing sends nothing");
        }

        [Test]
        public void TheSheetCopiesItsTarget()
        {
            var t = Target(ReportRules.CTX_CHAT, "Ravi_07", new List<string> { "uninstall" });
            var sheet = Open(t);
            t.Id = ME;
            t.Lines.Add("later");
            sheet.Pick("abuse_chat");
            sheet.SendButton.EmitPressed();
            Assert.That(link.Sent[0].t.Id, Is.EqualTo(THEM));
            Assert.That(link.Sent[0].t.Lines, Is.EqualTo(new[] { "uninstall" }));
        }
    }
}
