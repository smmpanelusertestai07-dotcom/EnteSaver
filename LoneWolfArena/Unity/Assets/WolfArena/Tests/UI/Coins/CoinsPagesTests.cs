// The coins lane's step 2 (scripts/lobby_coins.gd on main): TRANSACTIONS and its filter, WITHDRAW (amounts, the UPI
// ID check, the question, SENDING..., the answer's panel or why not), ACCOUNT (player ID, recovery code, RESTORE COINS
// greyed in a paid room) and RESTORE COINS's popup (locked while its call is out, why a code did not work, COINS
// RESTORED), NOT ENOUGH COINS, the ENTRY FEE question and SERVER IS FULL. The server's answers come from AnswerHttp, a
// stand-in in the test (LW_SERVER_URL: a local test server's address; nothing leaves the test).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class CoinsPagesTests
    {
        /// <summary>The server's answers, in order (a body: its JSON text); none left: no answer (no network). Hold
        /// keeps the calls until Release.</summary>
        sealed class AnswerHttp : IHttp
        {
            public readonly List<HttpReq> Sent = new List<HttpReq>();
            readonly List<KeyValuePair<int, object>> answers = new List<KeyValuePair<int, object>>();
            readonly List<Action<HttpResp>> held = new List<Action<HttpResp>>();
            public bool Hold;

            public void Answer(int code, object body) => answers.Add(new KeyValuePair<int, object>(code, body));

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                Sent.Add(req);
                if (Hold)
                {
                    held.Add(done);
                    return;
                }
                done(Next());
            }

            public void Release()
            {
                Hold = false;
                var list = new List<Action<HttpResp>>(held);
                held.Clear();
                foreach (Action<HttpResp> done in list)
                    done(Next());
            }

            HttpResp Next()
            {
                if (answers.Count == 0)
                    return new HttpResp { Result = 2, Code = 0 };
                KeyValuePair<int, object> a = answers[0];
                answers.RemoveAt(0);
                return new HttpResp { Result = 0, Code = a.Key, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(a.Value)) };
            }

            public string LastPath => Sent.Count > 0 ? Sent[Sent.Count - 1].Url.Substring(ServerApi.BaseUrl().Length) : "";
        }

        /// <summary>A phone with its key made (its calls are signed and sent).</summary>
        sealed class KeyedPhone : ICloudLink
        {
            public string MyId => "a0000000000000000000000000000001";
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "c2ln";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => new GDict();
        }

        const string TEST_SERVER = "http://127.0.0.1:47841";

        UiFonts fonts;
        ServerApi api;
        AnswerHttp http;
        VisualElement host;
        IPopupFrame frame;
        string urlWas;

        [SetUp]
        public void SetUp()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TEST_SERVER);
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            http = new AnswerHttp();
            api = new ServerApi(http, new FakeClock(), new FakeFiles(), null, new FakeLog());
            api.Cloud = new KeyedPhone();
            api.SetCfg(ServerApi.DefaultCfg());         // (the server said its settings: every part on)
            Services.Register(api);
            host = new VisualElement();
            frame = CoinsFrame.For(host);
            CoinsTx.Filter = "all";
            CoinsWithdraw.Amount = 0;
            CoinsPopups.FullTold = false;
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            CoinsFrame.LobbyFrame = null;
            CoinsTx.Filter = "all";
            CoinsWithdraw.Amount = 0;
            CoinsPopups.FullTold = false;
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
            CoinsTexts.TestMoney = false;
            Services.Reset();
            fonts.Dispose();
        }

        T Find<T>(string name) where T : VisualElement => host.Q<T>(name);

        string Text(string name) => Find<Label>(name)?.text;

        static string Caption(UiButton b) => UiKit.Child(b, "Caption") is Label cap ? cap.text : b.text;

        static string LineText(VisualElement line) => ((Label)UiKit.Child(line, "Text")).text;

        /// <summary>Both wallets as GET /v1/me says them (and the paid room the server says this account is in).</summary>
        void Wallets(long coins, long win, string active = "")
        {
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = coins, ["win_coins"] = win, ["ledger"] = new List<object>(), ["active"] = active });
            api.FetchMe();
        }

        // ------------------------------------------------------------------ TRANSACTIONS

        static GDict TxAnswer() => new GDict
        {
            ["ok"] = true,
            ["rows"] = new List<object>
            {
                new GDict
                {
                    ["at"] = 3000L, ["d"] = 100L, ["w"] = 0L, ["kind"] = "buy", ["reason"] = "", ["ref"] = "WA1",
                    ["order"] = new GDict { ["oid"] = "WA1", ["inr"] = 100L, ["coins"] = 100L, ["state"] = "paid", ["utr"] = "4321", ["created"] = 3000L },
                },
                new GDict { ["at"] = 2000L, ["d"] = -20L, ["w"] = -15L, ["kind"] = "fee", ["reason"] = "entry fee 777777" },
                new GDict
                {
                    ["at"] = 1000L, ["d"] = -100L, ["w"] = -100L, ["kind"] = "withdraw", ["reason"] = "withdraw to name@bank",
                    ["withdrawal"] = new GDict { ["upi"] = "name@bank", ["state"] = "rejected", ["note"] = "wrong UPI ID" },
                },
            },
            ["orders"] = new List<object> { new GDict { ["oid"] = "WA2", ["inr"] = 50L, ["coins"] = 50L, ["state"] = "pending", ["created"] = 4000L } },
        };

        [Test]
        public void TransactionsListsTheRowsNewestFirst()
        {
            Wallets(250, 70);
            http.Answer(200, TxAnswer());
            CoinsPage.Open(host);
            http.Answer(200, TxAnswer());
            Find<UiButton>("CoinsTx").EmitPressed();
            Assert.That(Text("PageTitle"), Is.EqualTo("TRANSACTIONS"));
            Assert.That(http.LastPath, Is.EqualTo("/v1/tx"));
            Assert.That(LineText(Find<VisualElement>("TxBalance")), Is.EqualTo("180"));
            Assert.That(LineText(Find<VisualElement>("TxGems")), Is.EqualTo("70"));
            var list = Find<UiBox>("TxList");
            Assert.That(list.childCount, Is.EqualTo(4));
            Assert.That(api.Tx.Count, Is.EqualTo(4));
            // the order not paid: its coins grey, PENDING
            VisualElement r0 = list[0];
            Assert.That(r0.name, Is.EqualTo("TxRow_0"));
            Assert.That(UiLayout.GetMeta(r0, "tx"), Is.SameAs(api.Tx[0]));
            Assert.That(r0.Q<Label>("TxAmount").text, Is.EqualTo("+50"));
            Assert.That(r0.Q<Label>("TxAmount").style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            Assert.That(UiLayout.GetMeta(r0.Q<VisualElement>("TxStatus"), "text"), Is.EqualTo("PENDING"));
            Assert.That(r0.Q<Label>("TxOrder").text, Is.EqualTo("ORDER ID WA2  ·  ₹50"));
            // the buy: green, PAID, its order line
            VisualElement r1 = list[1];
            Assert.That(r1.Q<Label>("TxAmount").text, Is.EqualTo("+100"));
            Assert.That(r1.Q<Label>("TxAmount").style.color.value, Is.EqualTo(CoinsDraw.GREEN));
            Assert.That(UiLayout.GetMeta(r1.Q<VisualElement>("TxStatus"), "text"), Is.EqualTo("PAID"));
            Assert.That(r1.Q<Label>("TxOrder").text, Is.EqualTo("ORDER ID WA1  ·  UTR 4321  ·  ₹100"));
            Assert.That(r1.Q<Label>("TxReason").text, Is.EqualTo(ServerApi.TxReason((GDict)api.Tx[1])));
            Assert.That(r1.Q<Label>("TxWhen").text, Is.EqualTo(ServerApi.IstText(3000)));
            // the fee: both wallets, on two lines, smaller
            VisualElement r2 = list[2];
            Assert.That(r2.Q<Label>("TxAmount").text, Is.EqualTo("-5"));
            Assert.That(r2.Q<Label>("TxGemAmount").text, Is.EqualTo("-15"));
            Assert.That(r2.Q<Label>("TxAmount").style.fontSize.value.value, Is.EqualTo(26f));
            Assert.That(r2.Q<Label>("TxGemAmount").style.color.value, Is.EqualTo(UiColor.Lightened(UiKit.BAD, 0.15f)));
            Assert.That(r2.Q<Label>("TxReason").text, Is.EqualTo("ENTRY FEE 777777"));
            Assert.That(r2.Q<VisualElement>("TxStatus"), Is.Null, "no pill");
            // the withdrawal: its state chip and its note
            VisualElement r3 = list[3];
            Assert.That(r3.Q<Label>("TxAmount"), Is.Null, "the diamonds' only");
            Assert.That(r3.Q<Label>("TxGemAmount").text, Is.EqualTo("-100"));
            Assert.That(r3.Q<Label>("TxGemAmount").style.fontSize.value.value, Is.EqualTo(34f));
            Assert.That(UiLayout.GetMeta(r3.Q<VisualElement>("TxState"), "text"), Is.EqualTo("REJECTED"));
            Assert.That(r3.Q<Label>("TxNote").text, Is.EqualTo("NOTE: wrong UPI ID"));
            Assert.That(r3.Q<Label>("TxNote").style.color.value, Is.EqualTo(UiColor.Lightened(UiKit.BAD, 0.35f)));
            Assert.That(CoinsPage.Back(), Is.True);
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null, "back: the COINS page");
        }

        [Test]
        public void TheFilterChipsPickTheRows()
        {
            CoinsPage.PaidCustomShown = () => true;             // (money on: WITHDRAWALS shows)
            http.Answer(200, TxAnswer());
            CoinsTx.Open(frame);
            var chips = Find<UiBox>("TxChips");
            Assert.That(UiLayout.GetMeta(chips.Q<UiButton>("TxFilter_all"), "on"), Is.EqualTo(true));
            Assert.That(Find<UiButton>("TxFilter_all").CustomMinimumSize, Is.EqualTo(new Vector2(120f, UiKit.TOUCH_MIN)), "120 px at least");
            var seen = new List<int>();
            foreach (string key in new[] { "added", "matches", "withdrawals", "all" })
            {
                Find<UiButton>("TxFilter_" + key).EmitPressed();
                Assert.That(CoinsTx.Filter, Is.EqualTo(key));
                Assert.That(UiLayout.GetMeta(Find<UiButton>("TxFilter_" + key), "on"), Is.EqualTo(true));
                Assert.That(UiLayout.GetMeta(Find<UiButton>(key == "all" ? "TxFilter_added" : "TxFilter_all"), "on"), Is.EqualTo(false));
                seen.Add(Find<UiBox>("TxList").childCount);
            }
            Assert.That(seen, Is.EqualTo(new[] { 2, 1, 1, 4 }));
            // the filter is kept: the page opened again shows the same chip
            Find<UiButton>("TxFilter_matches").EmitPressed();
            CoinsTx.Open(frame);
            Assert.That(UiLayout.GetMeta(Find<UiButton>("TxFilter_matches"), "on"), Is.EqualTo(true));
            Assert.That(Find<UiBox>("TxList").Q<VisualElement>("TxError"), Is.Not.Null, "no answer this time: the rows kept, and why");
        }

        static GDict TxOf(int rows)
        {
            var list = new List<object>();
            for (int i = 0; i < rows; i++)
                list.Add(new GDict { ["at"] = 2000L + i, ["d"] = -20L, ["w"] = 0L, ["kind"] = "fee", ["reason"] = "entry fee 777777" });
            return new GDict { ["ok"] = true, ["rows"] = list, ["orders"] = new List<object>() };
        }

        /// <summary>The page's list is a ScrollContainer in SCROLL_MODE_RESERVE: the bar's lane is kept, and the bar is in it
        /// once there is more than the page holds (scroll_container.cpp update_scrollbars). Nothing moves when it
        /// comes.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TheScrollBarShowsOnceThereIsMoreThanThePageHolds(bool coins)
        {
            var go = new GameObject("CoinsPages");
            try
            {
                host.style.position = Position.Absolute;
                host.style.width = 1280f;
                host.style.height = 720f;
                UiRoot.Create(go.transform, fonts).rootVisualElement.Add(host);
                var widths = new List<float>();
                foreach (bool more in new[] { false, true })
                {
                    UiScroll sc;
                    VisualElement content;
                    if (coins)
                    {
                        CoinsPage.Open(frame);
                        sc = Find<UiScroll>("CoinsScroll");
                        content = Find<UiBox>("CoinsPage");
                        content.style.maxHeight = more ? StyleKeyword.None : new StyleLength(200f);   // (a page shorter than the screen)
                        content.style.minHeight = more ? 1200f : 0f;
                    }
                    else
                    {
                        http.Answer(200, TxOf(more ? 12 : 1));
                        CoinsTx.Open(frame);
                        Find<UiButton>("TxFilter_all").EmitPressed();    // the rows that came, now (the page fills itself in the next frame)
                        sc = Find<UiScroll>("TxScroll");
                        content = Find<UiBox>("TxList");
                        Assert.That(content.childCount, Is.EqualTo(more ? 12 : 1));
                    }
                    ScreenTree.LayOut(host);
                    sc.UpdateScrollbars();
                    ScreenTree.LayOut(host);
                    Assert.That(content.layout.height > sc.layout.height, Is.EqualTo(more), "the content " + content.layout.height + ", the page " + sc.layout.height);
                    var bar = sc.GetVScrollBar();
                    Assert.That(bar.resolvedStyle.display, Is.EqualTo(more ? DisplayStyle.Flex : DisplayStyle.None), more ? "more than fits: the bar" : "all of it is there: no bar");
                    if (more)
                    {
                        Assert.That(bar.worldBound.xMax, Is.EqualTo(sc.worldBound.xMax).Within(0.01f), "at the right edge");
                        Assert.That(bar.worldBound.xMin, Is.GreaterThanOrEqualTo(content.worldBound.xMax), "beside the rows");
                        Assert.That(bar.layout.width, Is.EqualTo(8f).Within(0.01f));
                    }
                    widths.Add(content.layout.width);
                }
                Assert.That(widths[1], Is.EqualTo(widths[0]).Within(0.01f), "the rows as wide as without it");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TransactionsSayLoadingEmptyOrWhy()
        {
            http.Hold = true;
            CoinsTx.Open(frame);
            Assert.That(Find<VisualElement>("TxEmpty").Q<Label>("EmptyText").text, Is.EqualTo("LOADING..."));
            http.Release();                                    // no answer
            var err = Find<VisualElement>("TxError");
            Assert.That(err.Q<Label>("EmptyText").text, Is.EqualTo("SERVER NOT REACHABLE"));
            Assert.That(err.style.minHeight.value.value, Is.EqualTo(320f));
            Assert.That(Find<VisualElement>("TxEmpty"), Is.Null);
            http.Answer(200, new GDict { ["ok"] = true, ["rows"] = new List<object>(), ["orders"] = new List<object>() });
            CoinsTx.Open(frame);
            Assert.That(Find<VisualElement>("TxEmpty").Q<Label>("EmptyText").text, Is.EqualTo("NO TRANSACTIONS YET"));
            Assert.That(Find<VisualElement>("TxError"), Is.Null);
        }

        [Test]
        public void AReasonEndsAtAWordOnItsSecondLine()
        {
            Func<string, float> w10 = s => s.Length * 10f;
            Assert.That(CoinsTx.TrimLines("AAAA BBBB CCCC DDDD", 95f, 2, w10), Is.EqualTo("AAAA BBBB CCCC DDDD"), "two lines: as it is");
            Assert.That(CoinsTx.TrimLines("AAAA BBBB CCCC DDDD EEEE", 95f, 2, w10), Is.EqualTo("AAAA BBBB\nCCCC…"));
            Assert.That(CoinsTx.TrimLines("AAAA BBBB CC DD EEEE", 95f, 2, w10), Is.EqualTo("AAAA BBBB\nCC DD…"));
            Assert.That(CoinsTx.TrimLines("WITHDRAW TO NAME.SURNAME@OKBANK", 200f, 2, w10), Is.EqualTo("WITHDRAW TO NAME.SURNAME@OKBANK"),
                "a long UPI ID: on the second line, whole (the label wraps it)");
            Assert.That(CoinsTx.TrimLines("WITHDRAWTOAVERYLONGUPIID@BANK X Y", 95f, 2, w10), Is.EqualTo("WITHDRAWT\nOAVERYLO…"),
                "a word wider than the line: broken at the edge, then cut");
            Assert.That(CoinsTx.TrimLines("", 95f, 2, w10), Is.EqualTo(""));
        }

        // ------------------------------------------------------------------ WITHDRAW

        [Test]
        public void WithdrawShortOfDiamondsSaysWhereTheyAreWon()
        {
            CoinsPage.OpenPaidCustom = () => { };
            CoinsPage.PaidCustomShown = () => true;
            Wallets(250, 70);
            CoinsWithdraw.Open(frame);
            Assert.That(Text("PageTitle"), Is.EqualTo("WITHDRAW"));
            var chip = Find<UiButton>("WithdrawAmount_100");
            Assert.That(chip.Disabled, Is.True);
            Assert.That(UiLayout.GetMeta(chip, "under"), Is.EqualTo("NEED 30 MORE"));
            Assert.That(UiLayout.GetMeta(chip, "on"), Is.EqualTo(false));
            Assert.That(chip.CustomMinimumSize, Is.EqualTo(new Vector2(200f, 80f)));
            Assert.That(Text("WithdrawNeed"), Is.EqualTo("YOU NEED 100 DIAMONDS TO WITHDRAW"));
            Assert.That(UiLayout.IsVisible(Find<Label>("WithdrawNeed")), Is.True);
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.True);
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("WithdrawHint")), Is.True);
            Assert.That(Find<VisualElement>("WithdrawHint").Q<VisualElement>("CoinsWinHint"), Is.Not.Null);
            Assert.That(Text("WithdrawHave"), Is.EqualTo("70"));
            Assert.That(Text("WithdrawRate"), Is.EqualTo("100 DIAMONDS = ₹100"));
            Assert.That(Text("WithdrawHow"), Is.EqualTo(CoinsTexts.WithdrawHow(-1)), "the server has not said yet how much must be bought");
            Assert.That(Find<VisualElement>("WithdrawClosed"), Is.Null);
            // the diamonds came: the page follows
            Wallets(1010, 250);
            Assert.That(Find<UiButton>("WithdrawAmount_100").Disabled, Is.False);
            Assert.That(UiLayout.GetMeta(Find<UiButton>("WithdrawAmount_100"), "on"), Is.EqualTo(true));
            Assert.That(UiLayout.IsVisible(Find<Label>("WithdrawNeed")), Is.False);
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("WithdrawHint")), Is.False);
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.False);
            Assert.That(Text("WithdrawHave"), Is.EqualTo("250"));
            Assert.That(CoinsPage.Back(), Is.True);
            Assert.That(CoinsPage.PageFocus, Is.EqualTo("win"), "back: the COINS page on its DIAMONDS side");
        }

        /// <summary>W03 (hidden, not greyed): short of diamonds while the paid rooms are hidden, WITHDRAW says what it needs but
        /// shows no PAID CUSTOM hint (CoinsPage.WinHintShown); once they show, the hint comes as the page follows.</summary>
        [Test]
        public void WithdrawShortOfDiamondsShowsNoPaidCustomHintWhileThePaidRoomsAreHidden()
        {
            bool shown = false;
            CoinsPage.OpenPaidCustom = () => { };
            CoinsPage.PaidCustomShown = () => shown;
            Wallets(250, 70);
            CoinsWithdraw.Open(frame);
            Assert.That(Text("WithdrawNeed"), Is.EqualTo("YOU NEED 100 DIAMONDS TO WITHDRAW"));
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("WithdrawHint")), Is.False, "no hint to a hidden tab");
            Assert.That(Find<VisualElement>("WithdrawHint").Q<VisualElement>("CoinsWinHint"), Is.Null);
            shown = true;
            Wallets(250, 80);
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("WithdrawHint")), Is.True, "the paid rooms show: the hint comes");
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("WithdrawHint").Q<VisualElement>("CoinsWinHint")), Is.True);
        }

        /// <summary>The coins that must be bought before a withdrawal (the server's withdraw_min_bought and the account's "bought"):
        /// the page says it before a request, not only as the answer to one, and follows both. Not in Godot (gap_money.txt THE
        /// MINIMUM BEFORE A WITHDRAWAL).</summary>
        [Test]
        public void WithdrawSaysWhatMustBeBoughtBeforeARequest()
        {
            CoinsPage.OpenPaidCustom = () => { };
            CoinsPage.PaidCustomShown = () => true;
            void Me(long win, long bought)
            {
                http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 500L, ["win_coins"] = win, ["bought"] = bought, ["active"] = "", ["ledger"] = new List<object>() });
                api.FetchMe();
            }
            void Minimum(long rupees) => api.SetCfg(ServerApi.CleanCfg(new GDict { ["withdraw_min_bought"] = rupees }));
            Minimum(10);
            Me(250, 0);
            CoinsWithdraw.Open(frame);
            Assert.That(Text("WithdrawHow"), Is.EqualTo(CoinsTexts.WithdrawHow(10)));
            Assert.That(Text("WithdrawNeed"), Is.EqualTo("BUY COINS FOR AT LEAST ₹10 FIRST, THEN WITHDRAW"));
            Assert.That(UiLayout.IsVisible(Find<Label>("WithdrawNeed")), Is.True);
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.True, "no request that the server would refuse");
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("WithdrawHint")), Is.False, "the diamonds are there: no word of winning them");
            Assert.That(Find<UiButton>("WithdrawAmount_100").Disabled, Is.False, "an amount can be picked");
            // some bought, then enough: the page follows
            Minimum(25);
            Me(250, 10);
            Assert.That(Text("WithdrawNeed"), Is.EqualTo("BUY COINS FOR ₹15 MORE FIRST, THEN WITHDRAW"));
            Assert.That(Text("WithdrawHow"), Is.EqualTo(CoinsTexts.WithdrawHow(25)));
            Me(250, 25);
            Assert.That(UiLayout.IsVisible(Find<Label>("WithdrawNeed")), Is.False);
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.False);
            // short of diamonds too: that first
            Me(70, 0);
            Assert.That(Text("WithdrawNeed"), Is.EqualTo("YOU NEED 100 DIAMONDS TO WITHDRAW"));
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("WithdrawHint")), Is.True);
            // a server without this rule
            Minimum(0);
            Me(250, 0);
            Assert.That(UiLayout.IsVisible(Find<Label>("WithdrawNeed")), Is.False);
            Assert.That(Text("WithdrawHow"), Is.EqualTo(CoinsTexts.WITHDRAW_HOW));
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.False);
        }

        [Test]
        public void TheServersAmountsAndTheOnePicked()
        {
            Wallets(1010, 250);
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["withdraw_amounts"] = new List<object> { 500L, 100L, 200L } }));
            CoinsWithdraw.Open(frame);
            var grid = Find<UiGrid>("WithdrawAmounts");
            Assert.That(grid.Columns, Is.EqualTo(3));
            Assert.That(grid.childCount, Is.EqualTo(3));
            Assert.That(grid[0].name + " " + grid[1].name + " " + grid[2].name, Is.EqualTo("WithdrawAmount_100 WithdrawAmount_200 WithdrawAmount_500"));
            Assert.That(((UiButton)grid[2]).Disabled, Is.True);
            Assert.That(UiLayout.GetMeta(grid[2], "under"), Is.EqualTo("NEED 250 MORE"));
            Assert.That(UiLayout.GetMeta(grid[1], "under"), Is.EqualTo("= ₹200"));
            ((UiButton)grid[1]).EmitPressed();
            Assert.That(CoinsWithdraw.Amount, Is.EqualTo(200));
            Assert.That(UiLayout.GetMeta(Find<UiButton>("WithdrawAmount_200"), "on"), Is.EqualTo(true));
            Assert.That(UiLayout.GetMeta(Find<UiButton>("WithdrawAmount_100"), "on"), Is.EqualTo(false));
            // more amounts than a row: rows of 4 sharing the form's width
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["withdraw_amounts"] = new List<object> { 100L, 200L, 300L, 400L, 500L } }));
            grid = Find<UiGrid>("WithdrawAmounts");
            Assert.That(grid.Columns, Is.EqualTo(4));
            Assert.That(((UiButton)grid[0]).CustomMinimumSize.x, Is.EqualTo(0f));
            Assert.That(CoinsWithdraw.Amount, Is.EqualTo(200), "the one picked kept");
            // a chip of a row of 4: the biggest amount and its NEED n MORE fit it (fit_px)
            float chipW = (CoinsTexts.WITHDRAW_FORM_W - 12f * (CoinsTexts.AMOUNT_COLS - 1)) / CoinsTexts.AMOUNT_COLS;
            var canvas = new Canvas2D { Fonts = fonts };
            string big = GStr.Format("%d", ServerApi.AMOUNT_MAX);
            string needBig = CoinsTexts.AmountLine(ServerApi.AMOUNT_MAX, 1);
            Assert.That(HudDraw.TextWidth(canvas, big, CoinsWithdraw.FitPx(canvas, big, 30, 18, chipW - 50f, "number"), "number"), Is.LessThanOrEqualTo(chipW - 50f));
            Assert.That(HudDraw.TextWidth(canvas, needBig, CoinsWithdraw.FitPx(canvas, needBig, 16, 11, chipW - 14f, "heavy"), "heavy"), Is.LessThanOrEqualTo(chipW - 14f));
            Assert.That(CoinsWithdraw.FitPx(canvas, "100", 30, 18, chipW - 50f, "number"), Is.EqualTo(30));
        }

        /// <summary>More amounts than a row: 4 columns share the form's width (Godot's own places); a row of up to 3 keeps
        /// its 200 px chips.</summary>
        [Test]
        public void TheAmountsShareTheFormsWidth()
        {
            using var window = new GodotWindow(fonts);
            window.Show(host);
            Wallets(1010, 250);
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["withdraw_amounts"] = new List<object> { 100L, 200L, 300L, 400L, 500L } }));
            CoinsWithdraw.Open(frame);
            window.LayOut();
            Assert.That(Places("WithdrawAmounts"), Is.EqualTo("0,0 151x80 | 163,0 151x80 | 326,0 151x80 | 489,0 151x80 | 0,92 151x80"));
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["withdraw_amounts"] = new List<object> { 100L, 200L, 500L } }));
            CoinsWithdraw.Open(frame);
            window.LayOut();
            Assert.That(Places("WithdrawAmounts"), Is.EqualTo("0,0 200x80 | 212,0 200x80 | 424,0 200x80"));
        }

        /// <summary>WITHDRAW's right column takes the room the 640 px form leaves (Godot's 574 px of a page of 1236): the
        /// diamonds' card, the rate and how it works, wrapped on 4 lines there.</summary>
        [Test]
        public void WithdrawsRightColumnTakesTheRoomLeftOfThePage()
        {
            using var window = new GodotWindow(fonts);
            window.Show(host);
            Wallets(1010, 250);
            CoinsWithdraw.Open(frame);
            window.LayOut();
            var page = Find<UiBox>("WithdrawPage");
            var side = Find<UiBox>("WithdrawSide");
            Assert.That(side.layout.width, Is.EqualTo(page.layout.width - CoinsTexts.WITHDRAW_FORM_W - 22f).Within(1f));
            Assert.That(side.worldBound.xMax, Is.LessThanOrEqualTo(window.Root.worldBound.xMax), "on the screen");
            var how = Find<Label>("WithdrawHow");
            Assert.That(how.layout.width, Is.EqualTo(side.layout.width).Within(1f));
            Assert.That(how.layout.height, Is.GreaterThan(4f * how.resolvedStyle.fontSize), "its 4 lines");
        }

        /// <summary>The wallets changed while TRANSACTIONS is open (a withdrawal came back: the lobby's poll says it): the rows are read
        /// again, once, so no row says REQUESTED over diamonds that are back. The same wallets, or a page that is gone, read nothing.</summary>
        [Test]
        public void AnOpenPageReadsItsRowsAgainWhenTheWalletsChange()
        {
            Wallets(1010, 150);
            http.Answer(200, TxAnswer());
            CoinsTx.Open(frame);
            Assert.That(http.LastPath, Is.EqualTo("/v1/tx"));
            int sent = http.Sent.Count;
            Wallets(1010, 150);
            Assert.That(http.Sent.Count, Is.EqualTo(sent + 1), "the same wallets: /v1/me alone");
            // the diamonds come back
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 1110L, ["win_coins"] = 250L, ["ledger"] = new List<object>(), ["active"] = "" });
            GDict after = TxAnswer();
            ((List<object>)after["rows"]).Insert(0, new GDict { ["at"] = 5000L, ["d"] = 100L, ["w"] = 100L, ["kind"] = "withdraw_back", ["reason"] = "withdrawal returned" });
            http.Answer(200, after);
            api.FetchMe();
            Assert.That(http.Sent.Count, Is.EqualTo(sent + 3), "/v1/me and the rows, once");
            Assert.That(http.LastPath, Is.EqualTo("/v1/tx"));
            Assert.That(Find<UiBox>("TxList").childCount, Is.EqualTo(5), "the new row shows");
            frame.CloseModal();
            Wallets(1111, 250);
            Assert.That(http.Sent.Count, Is.EqualTo(sent + 4), "the page is gone: /v1/me alone");
        }

        /// <summary>A rejected withdrawal's longest note wraps left of its REJECTED chip, which keeps its place at the
        /// row's end.</summary>
        [Test]
        public void ALongNoteWrapsLeftOfItsChip()
        {
            using var window = new GodotWindow(fonts);
            window.Show(host);
            GDict answer = TxAnswer();
            ((GDict)((GDict)((List<object>)answer["rows"])[2])["withdrawal"])["note"] =
                new StringBuilder().Insert(0, "THE BANK DOES NOT KNOW THIS UPI ID. ", 5).ToString(0, (int)ServerApi.TX_NOTE_MAX);
            http.Answer(200, answer);
            api.FetchTx();                                      // (known as the page opens: on a live panel its own answer shows a frame later)
            CoinsTx.Open(frame);
            window.LayOut();
            var row = Find<VisualElement>("TxRow_3");
            var note = row.Q<Label>("TxNote");
            var chip = row.Q<VisualElement>("TxState");
            Assert.That(note.text, Has.Length.GreaterThan(150), "the note whole");
            Assert.That(row.worldBound.xMax, Is.LessThanOrEqualTo(window.Root.worldBound.xMax));
            Assert.That(chip.worldBound.xMax, Is.LessThanOrEqualTo(row.worldBound.xMax), "the chip in its row");
            Assert.That(note.worldBound.xMax, Is.LessThanOrEqualTo(chip.worldBound.xMin), "the note left of it");
            Assert.That(note.layout.height, Is.GreaterThan(1.5f * row.Q<Label>("TxWhen").layout.height), "on two lines");
        }

        /// <summary>A grid's children as they are laid out: "x,y WIDTHxHEIGHT".</summary>
        string Places(string gridName)
        {
            var places = new List<string>();
            foreach (VisualElement c in Find<UiGrid>(gridName).Children())
                places.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1} {2}x{3}", c.layout.x, c.layout.y, c.layout.width, c.layout.height));
            return string.Join(" | ", places);
        }

        [Test]
        public void WithdrawChecksTheUpiIdThenAsks()
        {
            Wallets(1010, 250);
            CoinsWithdraw.Open(frame);
            Find<UiLineEdit>("WithdrawUpi").Text = "name";
            Find<UiButton>("WithdrawGo").EmitPressed();
            Assert.That(Text("WithdrawNote"), Is.EqualTo("CHECK UPI ID"));
            Assert.That(UiLayout.GetMeta(Find<UiLineEdit>("WithdrawUpi"), "kb_action"), Is.EqualTo("OK"));
            Assert.That(Find<UiLineEdit>("WithdrawUpi").PlaceholderText, Is.EqualTo("NAME@BANK"));
            Assert.That(Find<UiLineEdit>("WithdrawUpi").MaxLength, Is.EqualTo(60));
            Find<UiLineEdit>("WithdrawUpi").Text = " Name.1@okBank ";
            Find<UiButton>("WithdrawGo").EmitPressed();
            Assert.That(Text("Title"), Is.EqualTo("WITHDRAW 100 DIAMONDS?"));
            string ask = CoinsTexts.WithdrawAskText(100, "name.1@okbank");
            Assert.That(host.Query<Label>().ToList().Exists(l => l.text == ask), Is.True, ask);
            Assert.That(Caption(Find<UiButton>("ConfirmOk")), Is.EqualTo("WITHDRAW"));
            // CANCEL: the page again, the UPI ID kept (as checked)
            Find<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(Find<UiLineEdit>("WithdrawUpi").Text, Is.EqualTo("name.1@okbank"));
            Assert.That(http.Sent.Count, Is.EqualTo(1), "nothing sent but /v1/me");
        }

        [Test]
        public void ARequestSentShowsItsPanel()
        {
            CoinsPage.PaidCustomShown = () => true;             // (money on: WITHDRAWALS shows among the transactions)
            Wallets(1010, 250);
            CoinsWithdraw.Open(frame, "name@bank");
            Find<UiButton>("WithdrawGo").EmitPressed();
            http.Hold = true;
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(http.LastPath, Is.EqualTo("/v1/withdraw"));
            var body = (GDict)GodotJson.ParseString(http.Sent[http.Sent.Count - 1].Body);
            string op = GV.Str(body.Get("op", ""));
            Assert.That(op, Is.Not.Empty, "the request's own ID (not in Godot: gap_money.txt ASKED TWICE)");
            Assert.That(http.Sent[http.Sent.Count - 1].Body, Is.EqualTo(GodotJson.Stringify(new GDict { ["upi"] = "name@bank", ["amount"] = 100L, ["op"] = op })));
            Assert.That(Text("WithdrawNote"), Is.EqualTo("SENDING..."));
            Assert.That(Find<Label>("WithdrawNote").style.color.value, Is.EqualTo(UiKit.ACCENT));
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.True);
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["notice"] = "X" }));   // (a change meanwhile: still greyed)
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.True);
            http.Release();                                    // /v1/withdraw: no answer (the wallets are read again)
            Assert.That(http.LastPath, Is.EqualTo("/v1/me"));
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.False);
            Assert.That(Text("WithdrawNote"), Is.EqualTo("SERVER NOT REACHABLE"));
            // again: 402 buy {need, bought}
            Find<UiButton>("WithdrawGo").EmitPressed();
            http.Answer(402, new GDict { ["ok"] = false, ["err"] = "buy", ["need"] = 10L, ["bought"] = 0L });
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(GV.Str(((GDict)GodotJson.ParseString(http.Sent[http.Sent.Count - 1].Body)).Get("op", "")), Is.EqualTo(op), "confirmed again after no answer: the same request");
            Assert.That(Text("WithdrawNote"), Is.EqualTo("BUY COINS FOR AT LEAST ₹10 FIRST, THEN WITHDRAW"));
            Assert.That(Find<Label>("WithdrawNote").style.color.value, Is.EqualTo(UiColor.Lightened(UiKit.BAD, 0.2f)));
            // and taken
            Find<UiButton>("WithdrawGo").EmitPressed();
            http.Answer(200, new GDict { ["ok"] = true, ["wid"] = "W1", ["amount"] = 100L, ["state"] = "requested", ["note"] = "", ["coins"] = 910L, ["win_coins"] = 150L });
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Find<VisualElement>("WithdrawDone"), Is.Not.Null);
            Assert.That(Text("WithdrawSent"), Is.EqualTo("REQUEST SENT"));
            Assert.That(Text("WithdrawId"), Is.EqualTo("W1"));
            Assert.That(Text("WithdrawTo"), Is.EqualTo("name@bank"));
            Assert.That(LineText(Find<VisualElement>("WithdrawCoins")), Is.EqualTo("100 DIAMONDS  =  ₹100"));
            Assert.That(UiLayout.GetMeta(Find<VisualElement>("WithdrawState"), "text"), Is.EqualTo("REQUESTED"));
            Assert.That(Text("WithdrawNext"), Is.EqualTo(CoinsTexts.WITHDRAW_NEXT));
            Assert.That(api.WinCoins, Is.EqualTo(150));
            Find<UiButton>("WithdrawTx").EmitPressed();
            Assert.That(Text("PageTitle"), Is.EqualTo("TRANSACTIONS"));
            Assert.That(CoinsTx.Filter, Is.EqualTo("withdrawals"));
            Assert.That(UiLayout.GetMeta(Find<UiButton>("TxFilter_withdrawals"), "on"), Is.EqualTo(true));
        }

        /// <summary>Confirmed again after its answer was lost: the server answers with that request as it is by now, which its operator may
        /// have answered meanwhile (not in Godot: gap_money.txt ASKED TWICE).</summary>
        [TestCase("requested", "Waiting to be paid.", "REQUESTED", CoinsTexts.WITHDRAW_NEXT)]
        [TestCase("paid", "Bank ref 4711", "PAID", "NOTE: Bank ref 4711")]
        [TestCase("rejected", "Wrong UPI ID", "REJECTED", "NOTE: Wrong UPI ID")]
        [TestCase("paid", "", "PAID", "")]
        public void ARequestConfirmedAgainIsSaidAsItIsByNow(string state, string note, string pill, string next)
        {
            Wallets(1010, 250);
            CoinsWithdraw.Open(frame, "name@bank");
            Find<UiButton>("WithdrawGo").EmitPressed();
            Find<UiButton>("ConfirmOk").EmitPressed();         // (no answer)
            Assert.That(Text("WithdrawNote"), Is.EqualTo("SERVER NOT REACHABLE"));
            Find<UiButton>("WithdrawGo").EmitPressed();
            http.Answer(200, new GDict { ["ok"] = true, ["wid"] = "W1", ["amount"] = 100L, ["state"] = state, ["note"] = note, ["coins"] = 910L, ["win_coins"] = 150L });
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Text("WithdrawId"), Is.EqualTo("W1"));
            Assert.That(UiLayout.GetMeta(Find<VisualElement>("WithdrawState"), "text"), Is.EqualTo(pill));
            Assert.That(Text("WithdrawNext"), Is.EqualTo(next));
        }

        /// <summary>The test-world build with money: WITHDRAW says on top that nothing is paid out, and none of its texts promises a
        /// payment, from the page to the panel of a request sent.</summary>
        [Test]
        public void ATestAppsWithdrawalPromisesNoPayment()
        {
            Wallets(1010, 250);
            CoinsWithdraw.Open(frame, "name@bank");
            Assert.That(Find<Label>("WithdrawTest"), Is.Null, "no other build says it");
            CoinsTexts.TestMoney = true;
            CoinsWithdraw.Open(frame, "name@bank");
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["withdraw_min_bought"] = 0L }));
            Assert.That(host.Query<Label>("WithdrawTest").ToList().Count, Is.EqualTo(1), "once, however often the page follows the settings");
            Assert.That(Text("WithdrawTest"), Is.EqualTo("TEST APP: NOTHING IS PAID OUT."));
            Assert.That(Text("WithdrawHow"), Is.EqualTo(CoinsTexts.TEST_HOW));
            Find<UiButton>("WithdrawGo").EmitPressed();
            string ask = "₹100 to name@bank. Test app: no money is sent, and your diamonds come back soon.";
            Assert.That(host.Query<Label>().ToList().Exists(l => l.text == ask), Is.True, ask);
            http.Answer(200, new GDict { ["ok"] = true, ["wid"] = "W1", ["amount"] = 100L, ["state"] = "requested", ["note"] = "", ["coins"] = 910L, ["win_coins"] = 150L });
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Text("WithdrawNext"), Is.EqualTo(CoinsTexts.TEST_NEXT));
        }

        [Test]
        public void WithdrawClosedSaysWhy()
        {
            Wallets(1010, 250);
            CoinsWithdraw.Open(frame, "name@bank");
            Find<UiButton>("WithdrawGo").EmitPressed();
            http.Answer(503, new GDict { ["ok"] = false, ["err"] = "maintenance", ["msg"] = "Back at 6 PM" });
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Find<VisualElement>("WithdrawClosed").Q<Label>("ClosedWhy").text, Is.EqualTo("Back at 6 PM"));
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.True);
            Assert.That(Find<UiLineEdit>("WithdrawUpi").Text, Is.EqualTo("name@bank"));
            Assert.That(Text("WithdrawNote"), Is.EqualTo(""));
        }

        /// <summary>The answers that say more than their code (ServerApi.Answers.cs): WITHDRAW after RESTORE COINS says until when it
        /// waits and stays open for later; BUY COINS says the day's spending limit in the server's words, on lines of its own inside
        /// the popup.</summary>
        [Test]
        public void TheAnswersOwnReasonIsShownWhole()
        {
            Wallets(1010, 250);
            CoinsWithdraw.Open(frame, "name@bank");
            Find<UiButton>("WithdrawGo").EmitPressed();
            http.Answer(403, new GDict { ["ok"] = false, ["err"] = "off", ["what"] = "withdraw", ["why"] = "restored", ["until"] = 1766491200000L });
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Text("WithdrawNote"), Is.EqualTo("COINS WERE RESTORED ON THIS PHONE: WITHDRAWALS OPEN AGAIN 23 DEC 2025  ·  17:30 IST"));
            Assert.That(Find<VisualElement>("WithdrawClosed"), Is.Null, "WITHDRAW itself is not switched off");
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.False);

            CoinsPage.PaidCustomShown = () => true;             // (money on: ADD COINS shows)
            using var window = new GodotWindow(fonts);
            window.Show(host);
            CoinsPage.Open(host);
            http.Answer(429, new GDict { ["ok"] = false, ["err"] = "slow", ["why"] = "spend", ["limit"] = 500L, ["msg"] = "Your coin purchases have a limit of Rs 500 a day. Try again later." });
            ((UiButton)Find<UiGrid>("CoinsPacks")[0]).EmitPressed();
            window.LayOut();
            Assert.That(Text("BuyWait"), Is.EqualTo("YOUR COIN PURCHASES HAVE A LIMIT OF RS 500 A DAY. TRY AGAIN LATER."));
            Assert.That(new PageTexts(host).Faults(), Is.Empty);
            Label l = Find<Label>("BuyWait");
            Assert.That(l.worldBound.xMax, Is.LessThanOrEqualTo(Find<VisualElement>("Frame").worldBound.xMax - 14f), "inside the popup");
        }

        // ------------------------------------------------------------------ ACCOUNT, RESTORE COINS

        [Test]
        public void TheAccountShowsTheIdAndTheRecoveryCode()
        {
            api.KeepRecovery("ABCD-EFGH-JKMN", "a0000000000000000000000000000001");
            CoinsPage.Open(host);
            Assert.That(Text("CoinsPlayerId"), Is.EqualTo("A0000000"));
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo("ABCD-EFGH-JKMN"));
            Assert.That(Find<UiButton>("CoinsRestore").Disabled, Is.False);
            Assert.That(Find<VisualElement>("CoinsRestoreWait"), Is.Null);
            int told = 0;
            api.AccountChanged += () => told++;
            Find<UiButton>("CoinsSaved").EmitPressed();
            Assert.That(Caption(Find<UiButton>("ConfirmOk")), Is.EqualTo("I SAVED IT"));
            Find<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo("ABCD-EFGH-JKMN"), "CANCEL: kept");
            Find<UiButton>("CoinsSaved").EmitPressed();
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Find<VisualElement>("CoinsRecovery"), Is.Null);
            Assert.That(api.KeptRecovery("a0000000000000000000000000000001"), Is.EqualTo(""));
            Assert.That(told, Is.EqualTo(1));
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            // no key yet on this phone: no ID
            api.Cloud = null;
            CoinsPage.Open(host);
            Assert.That(Text("CoinsPlayerId"), Is.EqualTo("--------"));
        }

        [Test]
        public void RestoreCoinsWaitsForAPaidRoom()
        {
            CoinsPage.Open(host);
            Wallets(100, 0, "t5");
            Assert.That(Find<UiButton>("CoinsRestore").Disabled, Is.True);
            Assert.That(Text("CoinsRestoreWait"), Is.EqualTo("A PAID ROOM STILL HOLDS YOUR ENTRY FEE: WAIT UNTIL THE SERVER CLOSES IT (30 MINUTES AT MOST), THEN RESTORE"));
            Assert.That(Find<Label>("CoinsRestoreWait").style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal));
            Wallets(100, 0, "");
            Assert.That(Find<UiButton>("CoinsRestore").Disabled, Is.False);
            Assert.That(Find<VisualElement>("CoinsRestoreWait"), Is.Null);
        }

        [Test]
        public void RestoreCoinsLocksWhileItsCallIsOut()
        {
            CoinsPage.Open(host);
            Find<UiButton>("CoinsRestore").EmitPressed();
            var field = Find<UiLineEdit>("RestoreCode");
            Assert.That(field.PlaceholderText, Is.EqualTo("ABCD-EFGH-JKLM"));
            Assert.That(field.MaxLength, Is.EqualTo(18));
            field.Text = "ABCD";
            Find<UiButton>("RestoreGo").EmitPressed();
            Assert.That(Text("RestoreNote"), Is.EqualTo("THE CODE HAS 12 LETTERS, LIKE ABCD-EFGH-JKLM"));
            field.Text = "abcd efgh jkmn";
            http.Hold = true;
            int sent = http.Sent.Count;
            field.EmitTextSubmitted();
            Assert.That(http.Sent.Count, Is.EqualTo(sent + 1));
            Assert.That(http.LastPath, Is.EqualTo("/v1/recover"));
            Assert.That(Text("RestoreNote"), Is.EqualTo("RESTORING..."));
            Assert.That(Find<UiButton>("RestoreGo").Disabled, Is.True);
            Assert.That(Find<UiButton>("ConfirmCancel").Disabled, Is.True);
            UiButton x = Find<VisualElement>("Frame").Q<UiButton>("Close");
            Assert.That(x.Disabled, Is.True);
            Assert.That(x.style.opacity.value, Is.EqualTo(0.35f));
            Assert.That(field.Editable, Is.False);
            VisualElement modal = frame.Modal;
            Assert.That(CoinsPage.Back(), Is.True);
            Assert.That(frame.Modal, Is.SameAs(modal), "back does nothing meanwhile");
            Find<UiButton>("RestoreGo").EmitPressed();
            Assert.That(http.Sent.Count, Is.EqualTo(sent + 1), "sent once");
            http.Answer(404, new GDict { ["ok"] = false, ["err"] = "code" });
            http.Release();
            Assert.That(Text("RestoreNote"), Is.EqualTo("CODE NOT FOUND"));
            Assert.That(Find<UiButton>("RestoreGo").Disabled, Is.False);
            Assert.That(x.Disabled, Is.False);
            Assert.That(x.style.opacity.value, Is.EqualTo(1f));
            Assert.That(field.Editable, Is.True);
            // a paid room holds this account's fee (409 busy {mine: true})
            http.Answer(409, new GDict { ["ok"] = false, ["err"] = "busy", ["mine"] = true });
            Find<UiButton>("RestoreGo").EmitPressed();
            Assert.That(Text("RestoreNote"), Does.StartWith("A PAID ROOM STILL HOLDS YOUR ENTRY FEE"));
            // moved: COINS RESTORED in its place
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 400L, ["win_coins"] = 0L, ["bonus_back"] = 10L });
            Find<UiButton>("RestoreGo").EmitPressed();
            Assert.That(Find<VisualElement>("RestoreCode"), Is.Null);
            Assert.That(Text("NoticeText"), Is.EqualTo("Your coins and diamonds are on this phone now: 400 in all.\n"
                + "This phone's welcome bonus (10 coins) went back: one welcome bonus per player."));
            Assert.That(api.Restored.IsEmpty(), Is.True, "said once");
            Find<UiButton>("NoticeOk").EmitPressed();
            Assert.That(frame.Modal, Is.Null);
            CoinsAccount.ShowRestored(host);
            Assert.That(frame.Modal, Is.Null, "nothing more to say");
        }

        [Test]
        public void CancelGoesBackToTheCoinsPage()
        {
            CoinsPage.Open(host);
            Find<UiButton>("CoinsRestore").EmitPressed();
            Find<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
        }

        // ------------------------------------------------------------------ NOT ENOUGH COINS, the ENTRY FEE question

        static GDict Card(long fee) => new GDict { ["tid"] = "t1", ["code"] = "424242", ["fee"] = fee, ["size"] = 2L, ["name"] = "Friday brawl" };

        [Test]
        public void TheFeeQuestion()
        {
            Wallets(55, 25);
            int joined = 0;
            CoinsPopups.ConfirmFee(host, Card(20), () => joined++);
            Assert.That(LineText(Find<VisualElement>("FeeHead")), Is.EqualTo("ENTRY FEE 20 COINS"));
            Assert.That(LineText(Find<VisualElement>("FeePool")), Is.EqualTo("PRIZE POOL UP TO 80 DIAMONDS"));
            Assert.That(Text("FeeText"), Is.EqualTo(CoinsTexts.FEE_RULES));
            Assert.That(Text("FeeLine"), Is.EqualTo("FRIDAY BRAWL  ·  YOU HAVE 30 COINS AND 25 DIAMONDS"));
            Assert.That(UiLayout.GetMeta(frame.Modal, "rooms_live"), Is.EqualTo(true));
            Assert.That(Caption(Find<UiButton>("ConfirmOk")), Is.EqualTo("JOIN FOR 20"));
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(joined, Is.EqualTo(1));
            Assert.That(frame.Modal, Is.Null);
            // the diamonds pay what the coins do not
            CoinsPopups.ConfirmFee(host, Card(50), () => joined++);
            Assert.That(Text("FeeText"), Is.EqualTo(CoinsTexts.FEE_RULES + " The fee takes your 30 coins and 20 diamonds."));
            int back = 0;
            CoinsPopups.ConfirmFee(host, Card(50), () => joined++, () => back++);
            Find<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(back, Is.EqualTo(1));
            Assert.That(joined, Is.EqualTo(1));
        }

        [Test]
        public void TooFewCoinsAskToAddSome()
        {
            Wallets(55, 25);
            int back = 0;
            CoinsPopups.ConfirmFee(host, Card(100), () => { }, () => back++);
            Assert.That(Find<VisualElement>("NoCoins"), Is.Not.Null);
            Assert.That(LineText(Find<VisualElement>("NoCoinsHaveCoins")), Is.EqualTo("30 COINS"));
            Assert.That(LineText(Find<VisualElement>("NoCoinsHaveGems")), Is.EqualTo("25 DIAMONDS"));
            Assert.That(Text("NoCoinsText"), Is.EqualTo(CoinsTexts.NotEnoughText(100)));
            Find<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(back, Is.EqualTo(1));
            // the wallets drop while the question is open: NOT ENOUGH COINS in its place
            CoinsPopups.ConfirmFee(host, Card(50), () => { });
            Assert.That(Find<VisualElement>("NoCoins"), Is.Null);
            Wallets(40, 25);
            Assert.That(Find<VisualElement>("NoCoins"), Is.Not.Null);
            Assert.That(Text("NoCoinsText"), Is.EqualTo(CoinsTexts.NotEnoughText(50)));
            Find<UiButton>("NoCoinsAdd").EmitPressed();
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null, "ADD COINS: the COINS page");
            CoinsPopups.NotEnough(host);
            Assert.That(Text("NoCoinsText"), Is.EqualTo("Entry fees use your coins first, then your diamonds. Add coins with any UPI app, then try again."));
        }

        [Test]
        public void ServerFullIsSaidOnce()
        {
            Assert.That(CoinsPopups.FullNotice(host), Is.False, "not full");
            http.Answer(403, new GDict { ["ok"] = false, ["err"] = "server_full" });
            api.Hello();
            Assert.That(api.Full, Is.True);
            Assert.That(CoinsPopups.FullNotice(host), Is.True);
            Assert.That(Text("NoticeText"), Is.EqualTo(CoinsTexts.FullNote(api)));
            Find<UiButton>("NoticeOk").EmitPressed();
            Assert.That(CoinsPopups.FullNotice(host), Is.False, "once a run");
        }

        [Test]
        public void TheWelcomeBonusOnceOverAFreeLobby()
        {
            var ledger = new List<object> { new GDict { ["at"] = 1700000000000L, ["d"] = 10L, ["w"] = 0L, ["kind"] = "bonus", ["reason"] = "welcome bonus" } };
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 10L, ["win_coins"] = 0L, ["ledger"] = ledger, ["active"] = "" });
            api.FetchMe();
            Assert.That(api.BonusDue.IsEmpty(), Is.False, "the ledger brought it");
            CoinsPopups.BareLobby(host, true);
            Assert.That(Find<VisualElement>("WelcomeBonus"), Is.Null, "busy: later");
            CoinsPopups.BareLobby(host, false);
            Assert.That(Find<VisualElement>("WelcomeBonus"), Is.Not.Null);
            Assert.That(Text("BonusAmount"), Is.EqualTo("+10 COINS"));
            Assert.That(Text("BonusText"), Is.EqualTo(CoinsTexts.BONUS_TEXT));
            Assert.That(Text("BonusRule"), Is.EqualTo(CoinsTexts.BONUS_RULE));
            Assert.That(api.BonusDue.IsEmpty(), Is.True, "kept as seen");
            Find<UiButton>("BonusOk").EmitPressed();
            Assert.That(Find<VisualElement>("WelcomeBonus"), Is.Null);
            CoinsPopups.BareLobby(host, false);
            Assert.That(Find<VisualElement>("WelcomeBonus"), Is.Null, "once");
        }

        // ------------------------------------------------------------------ only over a bare lobby (lobby_bare)

        [Test]
        public void TheBonusWaitsForAnOpenPage()
        {
            var ledger = new List<object> { new GDict { ["at"] = 1700000000000L, ["d"] = 10L, ["w"] = 0L, ["kind"] = "bonus", ["reason"] = "welcome bonus" } };
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 10L, ["win_coins"] = 0L, ["ledger"] = ledger, ["active"] = "" });
            api.FetchMe();
            Assert.That(api.BonusDue.IsEmpty(), Is.False);
            // the COINS page open (a new install that tapped COINS before /me answered): it stays
            CoinsPage.Open(host);
            VisualElement page = frame.Modal;
            CoinsPopups.BareLobby(host, false);
            Assert.That(frame.Modal, Is.SameAs(page), "the page stays");
            Assert.That(Find<VisualElement>("WelcomeBonus"), Is.Null);
            Assert.That(api.BonusDue.IsEmpty(), Is.False, "still due");
            // PAY WITH UPI open: the order is still watched
            GDict order = ServerApi.CleanOrder(new GDict
            {
                ["oid"] = "WA0123456789ABCDEF01234567", ["pack"] = GV.Str(((GDict)api.Packs()[0])["id"]), ["coins"] = 100L,
                ["inr"] = "100.00", ["qr_svg"] = "", ["pay_url"] = "", ["ttl"] = 180L,
            }, UiTime.TicksMs);
            PayWatch watch = CoinsBuy.OpenPay(frame, order);
            CoinsPopups.BareLobby(host, false);
            Assert.That(Find<VisualElement>("PayPage"), Is.Not.Null);
            Assert.That(watch.InTree, Is.True);
            // closed: the bonus now
            frame.CloseModal();
            CoinsPopups.BareLobby(host, false);
            Assert.That(Find<VisualElement>("WelcomeBonus"), Is.Not.Null);
            Assert.That(api.BonusDue.IsEmpty(), Is.True);
        }

        [Test]
        public void ServerFullWaitsForAnOpenPage()
        {
            http.Answer(403, new GDict { ["ok"] = false, ["err"] = "server_full" });
            api.Hello();
            Assert.That(api.Full, Is.True);
            CoinsPage.Open(host);
            Assert.That(CoinsPopups.FullNotice(host), Is.False, "not over a page");
            Assert.That(CoinsPopups.FullTold, Is.False, "not said yet");
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            frame.CloseModal();
            Assert.That(CoinsPopups.FullNotice(host), Is.True);
            Assert.That(Text("NoticeText"), Is.EqualTo(CoinsTexts.FullNote(api)));
        }
    }
}
