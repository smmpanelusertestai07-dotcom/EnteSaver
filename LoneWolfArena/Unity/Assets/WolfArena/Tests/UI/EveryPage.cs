// tests only: Assets/WolfArena/Tests/UI/EveryPage.cs (EditMode, WolfArena.UI.Tests).
// Every page, popup and sheet of the app a test can open without a network, one after the other, each filled with the longest
// words a player can put there (names of 14 wide letters, a long chat line, the largest room, the largest amounts) and laid out
// on a live panel as big as the phone's canvas. `look` gets each page's name and its root; a page that cannot be opened fails
// the test.
// A new page belongs in here: PageTextTests then reads it on every screen size.
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    static class EveryPage
    {
        public delegate void Look(string page, VisualElement root);

        /// The tour of a phone whose server has every money part switched off and whose player owns no diamonds: the same pages, but
        /// for those that only a money part opens (the `Money` and `Paid` ones below). MoneyDoorsPageTests reads it.
        public static bool MoneyOff;

        /// The server's settings (GET /v1/status) with `offer` in them; on MoneyOff's tour every money part is off.
        static GDict Cfg(GDict offer)
        {
            GDict c = offer.Duplicate(true);
            if (MoneyOff)
            {
                var off = new GDict();
                foreach (string part in ServerApi.MONEY_PARTS)
                    off[part] = false;
                c["features"] = off;
            }
            return ServerApi.CleanCfg(c);
        }

        static long Diamonds => MoneyOff ? 0L : 999999999L;

        /// A line of a chat or a notice as long as they get.
        const string LONG = "The friend's phone has an older version of the game: both need the same version to play together. Update the game on both phones, then ask again.";

        /// The widest and a usual name of 14 letters, the longest a player can have (GameState.NAME_MAX).
        const string WIDE = "WWWWWWWWWWWWWW", NAME = "SHADOWHUNTER77";

        /// The longest UPI ID a withdrawal takes, in wide letters.
        static readonly string LONG_UPI = new string('w', 48) + "@examplebank";

        sealed class NoHttp : IHttp
        {
            public void Send(HttpReq req, Action<HttpResp> done) { }
        }

        /// A phone with its key made: the server below is asked.
        sealed class KeyedPhone : ICloudLink
        {
            public string MyId => new string('a', 32);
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

        /// The recovery code the server below makes, in its widest letters.
        const string NEW_CODE = "WWWW-MMMM-WWWW";

        /// The server of a player with the fullest wallets (no diamonds on MoneyOff's tour), a welcome bonus he has not seen and every
        /// kind of row in TRANSACTIONS, who gets a new recovery code; it answers nothing else.
        sealed class RichHttp : IHttp
        {
            public void Send(HttpReq req, Action<HttpResp> done)
            {
                GDict said = req.Url.EndsWith("/v1/me", StringComparison.Ordinal)
                    ? new GDict { ["ok"] = true, ["coins"] = 1999999998L, ["win_coins"] = Diamonds, ["ledger"] = new List<object> { Row(10, 0, "bonus", "welcome bonus") }, ["active"] = "" }
                    : req.Url.EndsWith("/v1/tx", StringComparison.Ordinal) ? new GDict { ["ok"] = true, ["rows"] = Rows(), ["orders"] = new List<object> { Order("pending"), Order("failed") } }
                    : req.Url.EndsWith("/v1/hello", StringComparison.Ordinal) ? new GDict { ["ok"] = true, ["coins"] = 1999999998L, ["bought"] = 100L, ["fresh"] = false, ["recovery"] = "" }
                    : req.Url.EndsWith("/v1/recovery/new", StringComparison.Ordinal) ? new GDict { ["ok"] = true, ["recovery"] = NEW_CODE } : null;
                if (said != null) done(new HttpResp { Code = 200, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(said)) });
            }

            long at = 1797600000000;

            GDict Order(string state) => new GDict
            {
                ["oid"] = "WA0123456789ABCDEF" + state.ToUpperInvariant().PadRight(8, '0'), ["inr"] = 100000L, ["coins"] = 1000000L, ["state"] = state,
                ["utr"] = "123456789012", ["created"] = at -= 60000,
            };

            GDict Row(long all, long win, string kind, string reason) =>
                new GDict { ["at"] = at -= 60000, ["d"] = all, ["w"] = win, ["kind"] = kind, ["reason"] = reason, ["ref"] = "" };

            List<object> Rows()
            {
                var rows = new List<object> { Row(-100000, -40000, "fee", "entry fee 777777"), Row(800000, 800000, "prize", "prize 777777"), Row(100000, 40000, "refund", "") };
                GDict bought = Row(1000000, 0, "buy", "");
                bought["order"] = Order("paid");
                rows.Add(bought);
                foreach (var (state, note) in new[] { ("requested", ""), ("paid", "UTR 123456789012"), ("rejected", LONG) })
                {
                    GDict sent = Row(-100000, -100000, "withdraw", "withdraw to " + LONG_UPI);
                    sent["withdrawal"] = new GDict { ["upi"] = LONG_UPI, ["state"] = state, ["note"] = note };
                    rows.Add(sent);
                }
                return rows;
            }
        }

        /// The server of an account whose coins went to another phone (RESTORE COINS there): every call is answered 403 "closed".
        sealed class ClosedHttp : IHttp
        {
            public void Send(HttpReq req, Action<HttpResp> done) =>
                done(new HttpResp { Code = 403, Body = new UTF8Encoding(false).GetBytes("{\"ok\":false,\"err\":\"closed\"}") });
        }

        /// A server that cannot be reached: no call gets an answer.
        sealed class DeadHttp : IHttp
        {
            public void Send(HttpReq req, Action<HttpResp> done) => done(new HttpResp { Result = 2 });
        }

        /// PLAY WITHOUT INTERNET on a phone that is on no Wi-Fi: no socket opens. `Says`: what the phone says of its
        /// networks (LanAddresses.HINT_VPN, HINT_MOBILE).
        sealed class NoLan : ILanNet, ILanPhone, ILanGame
        {
            public string Says = "";
            public IUdpPeer NewUdp() => null;
            public ITcpPeer NewTcp() => null;
            public ITcpServer NewTcpServer() => null;
            public string[] LocalAddresses() => new[] { "127.0.0.1" };
            public IMulticastLock AcquireMulticastLock() => null;
            public Lan Lan { get; set; }
            public Lan LanService() => Lan;
            public GameState State { get; set; }
            public void SetSession(Lan lan) { }
            public string LocalMatchWhy() => "";
            public void Look() { }
            public string Hint() => Says;
        }

        /// A laid-out page: the containers sort and the scrolls follow as they do in each frame of the game (a test's panel runs
        /// no scheduler), until nothing moves any more.
        public static void Settle(VisualElement under)
        {
            VisualElement window = under.panel.visualTree;
            for (int pass = 0; pass < 3; pass++)
            {
                under.Query<VisualElement>().ForEach(e => (e as ISortsChildren)?.Sort());
                ScreenTree.LayOut(window);
                under.Query<UiScroll>().ForEach(s => s.UpdateScrollbars());
            }
            ScreenTree.LayOut(window);
        }

        /// What a test wants to see of each page in its first picture, before the frames after it; null: nothing.
        public static Look AtFirst;

        static void Page(string page, GodotWindow window, Look look, Func<VisualElement> open)
        {
            VisualElement root = open();
            Assert.That(root, Is.Not.Null, page + " opens");
            if (AtFirst != null)
            {
                ScreenTree.LayOut(root.panel.visualTree);
                AtFirst(page, root);
            }
            Settle(root);
            look(page, root);
        }

        /// The lobby's 3D half as WARDROBE asks for it, with no hero on it.
        sealed class NoStage : IWardrobeStage
        {
            public string Worn => null;
            public void Wear(string bundleId) { }
            public void SetPoseChoice(string clip) { }
            public void PlayLobby(bool cheer) { }
            public void PlayVictory(string clip) { }
            public bool PlayClip(string clip, double blend) => false;
            public void Stand(double blend) { }
            public void MoveCloser(bool closer) { }
            public void ShowInMatch(bool on) { }
            public void Act(string clip, double blend) { }
            public void LookAtHimself(double blend) { }
            public void Step(double delta) { }
            public void MoveCamera(bool wardrobe) { }
        }

        /// login.gd: the start page, its two papers, its question, the profile step's two tabs; and the lobby's WARDROBE.
        public static void LoginAndWardrobe(int w, int h, Look look)
        {
            using var services = new SmalluiServices();
            LobbyHooks.ResetForTests();
            try
            {
                services.Game.Profile["name"] = WIDE;
                Services.Register<ISceneFlow>(new FakeSceneFlow());
                using (var window = new GodotWindow(services.Fonts, w, h))
                {
                    var login = new Login();
                    login.Ready(new Vector2(w, h));
                    window.Show(login);
                    UiLayout.SetVisible(login.Fade, false);     // (the cut in from black is over)
                    Page("LOGIN", window, look, () => login);
                    foreach (var paper in new (string, List<(string title, string text)>)[] { ("TERMS OF USE", Login.TermsSections()), ("PRIVACY POLICY", Login.PrivacySections()) })
                        Page("LOGIN " + paper.Item1, window, look, () =>
                        {
                            login.OpenDoc(paper.Item1, paper.Item2);
                            return login.Modal;
                        });
                    Page("LOGIN quit", window, look, () =>
                    {
                        login.ConfirmQuit();
                        return login.Modal;
                    });
                    login.CloseModal();
                    Page("LOGIN profile pictures", window, look, () =>
                    {
                        login.GuestButton.EmitPressed();
                        login.Process(0.5);                     // (the step fades in)
                        return login;
                    });
                    Page("LOGIN name cards", window, look, () =>
                    {
                        login.ProfileBox.Q<UiButton>("TabCards").EmitPressed();
                        return login;
                    });
                }
                using (var window = new GodotWindow(services.Fonts, w, h))
                {
                    LobbyHooks.OpenWardrobe = on =>
                    {
                        Wardrobe wardrobe = Wardrobe.Of(on);
                        wardrobe.Stage = new NoStage();
                        wardrobe.Open();
                    };
                    var lobby = new Lobby();
                    lobby.Ready(new Vector2(w, h));
                    window.Show(lobby);
                    lobby.OpenWardrobe();
                    foreach (var (kind, caption) in WardrobeRules.KINDS)
                        Page("WARDROBE " + caption, window, look, () =>
                        {
                            lobby.Q<UiButton>(WardrobeRules.TabNode(kind)).EmitPressed();
                            return lobby;
                        });
                }
            }
            finally
            {
                LobbyHooks.ResetForTests();
            }
        }

        /// lobby.gd with every popup of its own, the paid rooms' popups and the coins pages.
        public static void LobbyAndCoins(int w, int h, Look look)
        {
            string urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", "http://127.0.0.1:9");       // (no server: NoHttp never sends)
            using var services = new SmalluiServices();
            LobbyHooks.ResetForTests();
            try
            {
                Services.Register<ISceneFlow>(new FakeSceneFlow());
                var api = new ServerApi(new NoHttp(), services.Clock, services.Files, null, services.Log);
                Services.Register(api);
                api.SetCfg(Cfg(new GDict()));
                CoinsPage.PaidCustomShown = () => !MoneyOff;
                CoinsPage.OpenPaidCustom = () => { };
                using var window = new GodotWindow(services.Fonts, w, h);
                var lobby = new Lobby();
                lobby.Ready(new Vector2(w, h));
                window.Show(lobby);
                IPopupFrame frame = lobby.Dialogs;
                void Popup(string page, Action open) => Page(page, window, look, () =>
                {
                    open();
                    return lobby.Dialogs.Modal;
                });
                void Money(string page, Action open)            // (a page only a money part opens)
                {
                    if (!MoneyOff) Popup(page, open);
                }
                Page("LOBBY", window, look, () => lobby);
                Popup("CONFIRM", () => lobby.Dialogs.Confirm("QUIT THE GAME?", LONG, "QUIT", () => { }));
                foreach (string gun in Core.Rules.Combat.Weapons.GunIds())
                    Popup("GUNS " + gun, () => GunsPage.Open(lobby, gun));
                Popup("NOTICE", () => lobby.Dialogs.Notice("NOTICE", LONG));
                Popup("EDIT NAME", () => lobby.Dialogs.EditName());
                Popup("EDIT NAME first", () => lobby.Dialogs.EditName(true));
                Popup("QUIT", () => lobby.Dialogs.ConfirmQuit());
                Popup("TEAM SIZE", () => lobby.Dialogs.OpenSizeBox());
                Popup("SELECT MODE", () =>
                {
                    lobby.Dialogs.SelectMode();
                    LobbyDialogs.SetRoomsCount(lobby.Dialogs.Modal, 99);
                });
                foreach (string mode in new[] { "lonewolf", "training", "duo" })
                    Popup("MODE HELP " + mode, () => lobby.Dialogs.ModeHelp(mode));
                Money("PAID ROOMS CLOSED", () => LobbyWallets.ClosedNotice(lobby, "paid"));
                Popup("UPDATE from the lobby", () => LobbyWallets.UpdatePanel(lobby));
                foreach (string room in new[] { "Friday Brawl", WIDE + " " + WIDE.Substring(0, 5), "" })
                    Money("PAID CHALLENGE INVITE " + room, () => PaidInvitePopup.Show(frame, Invite(room, WIDE, 4, 1000), _ => { }, (_, __) => { }));
                Money("ENTRY FEE", () => CoinsPopups.ConfirmFee(frame, new GDict { ["tid"] = "t1", ["code"] = "424242", ["fee"] = 20L, ["size"] = 2L, ["name"] = "Friday brawl" }, () => { }));
                foreach (string upi in new[] { "name@bank", "a.very.long.name.of.a.player.1234567890@somebank" })
                {
                    Money("REQUEST SENT " + upi, () => CoinsWithdraw.Done(frame, "W1234567890", 100000, upi));
                    GDict answered = new GDict { ["state"] = "rejected", ["note"] = GStr.Left(LONG + " " + LONG, (int)ServerApi.TX_NOTE_MAX) };
                    Money("A REQUEST ANSWERED MEANWHILE " + upi, () => CoinsWithdraw.Done(frame, "W1234567890", 100000, upi, answered));
                }
                Popup("COINS", () => CoinsPage.Open(frame));
                Popup("COINS at the diamonds", () => CoinsPage.Open(frame, "win"));
                Money("WITHDRAW", () => CoinsWithdraw.Open(frame));
                Popup("TRANSACTIONS", () => CoinsTx.Open(frame));
                Popup("UPDATE", () => CoinsPage.UpdatePanel(frame));
                Money("NOT ENOUGH COINS", () => CoinsPopups.NotEnough(frame, 50));
                Popup("RESTORE", () => CoinsAccount.RestorePopup(frame));
                GDict order = ServerApi.CleanOrder(new GDict
                {
                    ["oid"] = "WA0123456789ABCDEF01234567", ["pack"] = GV.Str(((GDict)api.Packs()[0])["id"]), ["coins"] = 100L,
                    ["inr"] = "100.00", ["qr_svg"] = "", ["pay_url"] = "", ["ttl"] = 180L,
                }, UiTime.TicksMs);
                Money("PAY", () => CoinsBuy.OpenPay(frame, order));
                foreach (string end in new[] { "paid", "failed", "expired" })
                    Money("PAY " + end, () =>
                    {
                        CoinsBuy.OpenPay(frame, order);
                        CoinsBuy.ShowEnd(frame, frame.Modal.Q("PayPage"), order, end);
                    });
                Money("PAY, leave", () => CoinsBuy.AskLeave(frame, order));
                Money("PAY, cancel", () => CoinsBuy.AskLeave(frame, order, true));
                Money("PAID CHALLENGE, its fee", () => lobby.Dialogs.Notice("PAID CHALLENGE", RoomTexts.FeeText(ServerApi.FEE_MAX)));
                Money("CANNOT START, a paid match", () => lobby.Dialogs.Notice(RoomTickets.CANNOT_START, RoomTexts.NoSeatText(Searches.OTHER_APP_TEXT, false)));

                // the same pages for a player with the fullest wallets, with the most and the largest packs and amounts a server offers
                api = new ServerApi(new RichHttp(), services.Clock, services.Files, null, services.Log) { Cloud = new KeyedPhone() };
                Services.Register(api);
                var packs = new List<object>();
                for (int i = 1; i <= ServerApi.PACKS_MAX; i++)
                    packs.Add(new GDict { ["id"] = "p" + i, ["coins"] = ServerApi.PACK_COINS_MAX / 10 * (i + 2), ["inr"] = ServerApi.PACK_INR_MAX / 10 * (i + 2) - 0.5 });
                GDict offer = new GDict { ["packs"] = packs, ["withdraw_amounts"] = new List<object> { 100L, 500L, 1000L, 5000L, 10000L, 20000L, 50000L, ServerApi.AMOUNT_MAX } };
                api.SetCfg(Cfg(offer));
                api.FetchMe();
                Assert.That(api.WinCoins, Is.EqualTo(Diamonds), "the wallets came");
                Popup("BONUS", () => CoinsPopups.ShowBonus(frame));
                Assert.That(frame.Modal.Q("WelcomeBonus"), Is.Not.Null, "the bonus came with them");
                Popup("COINS, all full", () => CoinsPage.Open(frame));
                Popup("COINS, all full, at the diamonds", () => CoinsPage.Open(frame, "win"));
                Popup("TRANSACTIONS with rows", () => CoinsTx.Open(frame));
                Assert.That(api.Tx.Count, Is.EqualTo(9), "the rows came");
                foreach (string upi in MoneyOff ? new string[0] : new[] { "name@bank", LONG_UPI })
                {
                    Popup("WITHDRAW to " + upi, () =>
                    {
                        CoinsWithdraw.Amount = ServerApi.AMOUNT_MAX;
                        CoinsWithdraw.Open(frame, upi);
                    });
                    Popup("WITHDRAW to " + upi + "?", () => frame.Modal.Q<UiButton>("WithdrawGo").EmitPressed());
                    Assert.That(frame.Modal.Q("ConfirmOk"), Is.Not.Null, "WITHDRAW n DIAMONDS?");
                }
                offer["features"] = new GDict { ["buy"] = false, ["withdraw"] = false, ["paid"] = false };
                api.SetCfg(Cfg(offer));
                Popup("COINS, closed", () => CoinsPage.Open(frame));
                Money("WITHDRAW, closed", () => CoinsWithdraw.Open(frame));
                offer.Erase("features");
                api.SetCfg(Cfg(offer));
                Money("BUY COINS", () => CoinsBuy.Start(frame, "p1"));

                // not Godot's: a new recovery code while none is kept on the phone, and a phone that could not copy the old game's files
                // (a client of its own: the last one still waits for BUY COINS' answer)
                api = new ServerApi(new RichHttp(), services.Clock, services.Files, null, services.Log) { Cloud = new KeyedPhone() };
                Services.Register(api);
                api.SetCfg(Cfg(new GDict()));
                api.Hello();
                Assert.That(api.HelloOk, Is.True, "the server knows the account");
                Popup("THE CODE BY ITSELF, none kept", () => CoinsCode.AfterPurchase(frame, () => { }));
                Assert.That(frame.Modal.Q("CodePage")?.Q("CoinsNewCodeRow"), Is.Not.Null, "coins were bought: a new code is offered");
                Popup("COINS, no recovery code", () => CoinsPage.Open(frame));
                Popup("GET A NEW CODE", () => frame.Modal.Q<UiButton>("CoinsNewCode").EmitPressed());
                Popup("YOUR NEW CODE", () => frame.Modal.Q<UiButton>("NewCodeGo").EmitPressed());
                Assert.That(frame.Modal.Q<Label>("CoinsRecoveryCode")?.text, Is.EqualTo(NEW_CODE), "the new code came");
                Popup("THE CODE BY ITSELF", () => CoinsCode.AfterPurchase(frame, () => { }));
                Assert.That(frame.Modal.Q("CodePage")?.Q("CoinsRecoveryCode"), Is.Not.Null, "coins were bought: the code kept here");
                Popup("NOTHING IS SAVED NOW", () => lobby.Dialogs.Notice(Said("NOT_COPIED_TITLE"), Said("NOT_COPIED_TEXT")));
                api = new ServerApi(new ClosedHttp(), services.Clock, services.Files, null, services.Log) { Cloud = new KeyedPhone() };
                Services.Register(api);
                api.SetCfg(Cfg(new GDict()));
                api.FetchMe();
                Assert.That(api.Closed && !api.AccountBlocked, Is.True, "this phone's coins are on another one");
                Popup("COINS, moved to another phone", () => CoinsPage.Open(frame));
                Assert.That(frame.Modal.Q("CoinsRecovery"), Is.Null, "its code is used up: none to write down");
                api = new ServerApi(new DeadHttp(), services.Clock, services.Files, null, services.Log) { Cloud = new KeyedPhone() };
                Services.Register(api);
                api.SetCfg(Cfg(new GDict()));
                foreach (string what in new[] { "buy", "withdraw", "paid" })
                    Money("ARE YOU 18 OR OLDER, " + what, () => CoinsAdult.Ask(frame, what, () => { }, () => { }));
                Money("ARE YOU 18 OR OLDER, no answer", () => frame.Modal.Q<UiButton>("AdultYes").EmitPressed());
                Assert.That(MoneyOff || frame.Modal.Q<Label>("AdultNote").text == CoinsTexts.ADULT_NOT_SENT, Is.True, "YES did not reach the server");

                // lobby_lan.gd: the window's steps, for the host and for the one who joins
                services.Game.Profile["name"] = WIDE;
                var game = new NoLan { State = services.Game };
                var lan = game.Lan = new Lan(game, services.Clock, services.Files, services.Game, null, services.Log, null);
                lan.Ready();
                var local = new LanPage(frame, new LanTab(null, new LanMatchStart(frame.CloseModal, new FakeSceneFlow()), game));
                foreach (string says in new[] { "", LanAddresses.HINT_VPN, LanAddresses.HINT_MOBILE })
                {
                    game.Says = says;
                    Popup("PLAY WITHOUT INTERNET " + says, local.Open);
                }
                lan.Role = "host";
                lan.Code = "0427";
                Popup("PLAY WITHOUT INTERNET, HOST", local.Open);
                lan.OtherSeekMs = services.Clock.TicksMs;
                Popup("PLAY WITHOUT INTERNET, HOST beside a phone of another version", local.Open);
                lan.Asking = new LanAsking(null, null, new GDict { ["id"] = new string('f', 32), ["name"] = WIDE, ["bundle"] = "default" }, null, null, 0);
                Popup("PLAY WITHOUT INTERNET, a guest asks", local.Open);
                lan.Asking = null;
                lan.Role = "join";
                Popup("PLAY WITHOUT INTERNET, JOIN", local.Open);
                foreach (string who in new[] { WIDE, NAME })
                    lan.Hosts[new string(who[0], 32)] = new GDict { ["name"] = who, ["ip"] = "192.168.1.10", ["port"] = 47791L };
                local.Lan.Tab.Picked = new string(WIDE[0], 32);
                foreach (long proto in new[] { Lan.PROTOCOL - 1, Lan.PROTOCOL + 1 })
                    lan.Hosts[new string(proto < Lan.PROTOCOL ? 'a' : 'b', 32)] = new GDict
                    {
                        ["name"] = WIDE, ["ip"] = "192.168.1.11", ["v"] = new string('W', 16), ["proto"] = proto, ["update"] = true,
                    };
                Popup("PLAY WITHOUT INTERNET, a game picked", local.Open);
                lan.Role = "";
                lobby.Dialogs.CloseModal();
            }
            finally
            {
                CoinsPage.PaidCustomShown = null;
                CoinsPage.OpenPaidCustom = null;
                CoinsFrame.LobbyFrame = null;
                CoinsWithdraw.Amount = 0;
                LobbyHooks.ResetForTests();
                Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            }
        }

        /// A part of the app these tests build no code against.
        static Type AppType(string name) => Type.GetType("WolfArena.App." + name + ", WolfArena.App", true);

        /// What the app's scene flow gives the lobby to say (SceneFlow, its constant `name`).
        static string Said(string name) => (string)AppType("SceneFlow").GetField(name).GetRawConstantValue();

        /// LICENCES with the texts that ship (App's Licences gives them when the game starts).
        static List<(string title, string text)> Notices() =>
            (List<(string title, string text)>)AppType("Licences").GetMethod("Pages", Type.EmptyTypes).Invoke(null, null);

        /// GET /v1/lobby's invite to a paid room.
        public static GDict Invite(string room, string host, long size, long fee) => new GDict
        {
            ["tid"] = "t2", ["host"] = new string('c', 32), ["host_name"] = host, ["name"] = room, ["code"] = "424242",
            ["fee"] = fee, ["size"] = size, ["paid"] = 2L, ["total"] = 2L * size, ["pw"] = false, ["invited"] = 0L,
        };

        /// settings_panel.gd's ten pages, in a match and from the lobby, and their questions.
        public static void Settings(int w, int h, Look look)
        {
            string urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", "http://127.0.0.1:9");
            using var services = new SmalluiServices();
            LobbyHooks.ResetForTests();
            try
            {
                Services.Register<ISceneFlow>(new FakeSceneFlow());
                var api = new ServerApi(new NoHttp(), services.Clock, services.Files, null, services.Log);
                api.SetCfg(Cfg(new GDict()));
                Services.Register(api);
                CoinsPage.PaidCustomShown = () => !MoneyOff;
                HowToPlay.Notices = Notices;
                foreach (bool inMatch in new[] { true, false })
                {
                    using var window = new GodotWindow(services.Fonts, w, h);
                    var p = new SettingsPanel { EditHud = () => { } };
                    p.Ready(new Vector2(w, h), inMatch);
                    window.Show(p);
                    string at = inMatch ? " in a match" : "";
                    for (int i = 0; i < SettingsPanel.TABS.Count; i++)
                    {
                        int tab = i;
                        Page("SETTINGS " + SettingsPanel.TABS[i] + at, window, look, () =>
                        {
                            p.ShowTab(tab);
                            return p;
                        });
                    }
                    if (inMatch)
                    {
                        Page("SETTINGS help" + at, window, look, () =>
                        {
                            p.OpenHelp();
                            return p.Sheet;
                        });
                        // not Godot's: LICENCES at its foot, open, then each of its texts under its button
                        VisualElement Tapped(string button)
                        {
                            p.Sheet.Q<UiButton>(button).EmitPressed();
                            return p.Sheet;
                        }
                        Page("SETTINGS help, LICENCES" + at, window, look, () => Tapped("HowToLicencesShow"));
                        int texts = 0;
                        for (; p.Sheet.Q<UiButton>("HowToLicence" + texts) is UiButton title; texts++)
                            Page("SETTINGS help, LICENCES " + title.text + at, window, look, () => Tapped(title.name));
                        Assert.That(texts, Is.GreaterThan(5), "its texts");
                        continue;
                    }
                    foreach (var ask in new (string, Action)[] { ("reset", p.AskReset), ("delete", () => SettingsAccount.AskDelete(p)), ("code", () => SettingsAccount.ShowCode(p, "ABCD-EFGH-JKLM")) })
                        Page("SETTINGS " + ask.Item1, window, look, () =>
                        {
                            ask.Item2();
                            return p;
                        });
                    // DELETE MY DATA of a player with the fullest wallets whose recovery code is still kept on this phone: all it can say
                    var phone = new KeyedPhone();
                    var rich = new ServerApi(new RichHttp(), services.Clock, services.Files, null, services.Log) { Cloud = phone };
                    rich.SetCfg(Cfg(new GDict()));
                    Services.Register(rich);
                    Services.Register(new Cloud(null, services.Clock, services.Files, services.Game, null, services.Log) { MyId = phone.MyId });
                    rich.FetchMe();
                    Assert.That(rich.KeepRecovery(NEW_CODE, phone.MyId, rich.RecoveryPath), Is.True, "the code is kept");
                    Page("SETTINGS delete, all full", window, look, () =>
                    {
                        SettingsAccount.AskDelete(p);
                        Assert.That(p.Q<Label>("DeleteMoney").text, Does.Contain(MoneyOff ? "1999999998 coins" : "999999999 coins and 999999999 diamonds"));
                        Assert.That(p.Q("SaveRecovery"), Is.Not.Null, "SAVE RECOVERY CODE");
                        return p;
                    });
                    // .. and of one whose coins went to another phone: the same code is used up
                    var moved = new ServerApi(new ClosedHttp(), services.Clock, services.Files, null, services.Log) { Cloud = phone };
                    moved.SetCfg(Cfg(new GDict()));
                    Services.Register(moved);
                    moved.FetchMe();
                    Page("SETTINGS delete, moved to another phone", window, look, () =>
                    {
                        SettingsAccount.AskDelete(p);
                        Assert.That(p.Q<Label>("DeleteMoney").text, Is.EqualTo(DeleteMoneyNote.MONEY_MOVED));
                        Assert.That(p.Q("SaveRecovery"), Is.Null, "no code to save");
                        return p;
                    });
                    var rows = new List<object>();
                    foreach (var (who, reason, state) in new[] { (WIDE, "leaving", ReportRules.STATE_NO_VIOLATION), (NAME, "abuse_chat", ReportRules.STATE_ACTION), (WIDE, "cheat", "received") })
                        rows.Add(new GDict { ["id"] = rows.Count + 1.0, ["name"] = who, ["reason"] = reason, ["at"] = 1797309000000.0, ["state"] = state });
                    ReportHooks.Link = new FakeReportLink { Rows = ReportRules.RowsOf(rows) };
                    Page("SETTINGS my reports", window, look, () =>
                    {
                        MyReports.OpenIn(p);
                        return p.Sheet;
                    });
                }
            }
            finally
            {
                CoinsPage.PaidCustomShown = null;
                HowToPlay.Notices = null;
                ReportHooks.ResetForTests();
                LobbyHooks.ResetForTests();
                Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            }
        }

        /// The page CUPS (new in Unity, design/CUPS.txt): no list, each moment of a cup, every tab, the longest names.
        public static void Cups(int w, int h, Look look)
        {
            using var screen = new CupsScreen(w, h);
            FakeCupsLink link = screen.Link;
            void On(string page, Action open) => Page(page, screen.Window, look, () =>
            {
                open();
                return screen.Modal;
            });

            On("CUPS on the mode page", () => screen.Lobby.ModeCard.EmitPressed());
            foreach (var (err, off) in new[] { ("net", false), ("server_error", false), ("off", true) })
            {
                link.ListSaid = FakeCupsLink.No(err, off);
                On("CUPS " + err, () => screen.Open());
            }
            link.ListSaid = FakeCupsLink.Cups("list");
            foreach (string moment in new[] { "free_open", "free_full", "free_queue", "free_check", "free_late", "free_next", "free_over", "paid_in", "paid_run", "paid_won", "paid_over", "few_off" })
                On("CUPS " + moment, () => screen.Open(moment));
            foreach (string moment in new[] { "free_table", "paid_third" })
                foreach (string tab in new[] { CupsPage.PRIZES, CupsPage.WHO, CupsPage.MINE, CupsPage.RULES })
                    if (moment != "free_table" || tab != CupsPage.PRIZES)
                        On("CUPS " + moment + " " + tab, () =>
                        {
                            screen.Open(moment);
                            screen.Page.ShowTab(tab);
                        });
            // (the longest name of a cup and of a player, the dearest entry, the longest refusal)
            GDict cup = FakeCupsLink.Of("paid_in");
            ((GDict)cup["cup"])["name"] = new string('W', 24);
            ((GDict)cup["cup"])["entry"] = 50L;
            foreach (object o in (List<object>)cup["players"])
                ((GDict)o)["name"] = new string('W', 16);
            GDict list = FakeCupsLink.Of("list");
            foreach (object o in (List<object>)list["list"])
                ((GDict)o)["name"] = new string('W', 24);
            link.ListSaid = new CupsAnswer { Ok = true, Data = list, List = CupsData.ListOf(list) };
            foreach (string tab in new[] { CupsPage.PRIZES, CupsPage.WHO, CupsPage.RULES })
                On("CUPS the longest names " + tab, () =>
                {
                    link.Said[""] = FakeCupsLink.With(cup);
                    CupsPage.Open(screen.Lobby, FakeCupsLink.PAID).ShowTab(tab);
                });
            On("CUPS a sign-up with an entry", () =>
            {
                link.Said[""] = FakeCupsLink.PaidOpen();
                screen.Open("", FakeCupsLink.PAID).Press();
            });
        }

        /// The lobby with its envelope, and the page INBOX and SUPPORT behind it: every state of its two tabs, a message to the team
        /// about each topic, a talk.
        public static void Inbox(int w, int h, Look look)
        {
            const long NOW = FakeInboxLink.NOW, DAY = FakeInboxLink.DAY;
            // (the longest title and text of a message, and the longest words of a player: NotesRules, SupportRules)
            string title = new string('W', NotesRules.TITLE_MAX), body = new string('W', NotesRules.BODY_MAX), words = new string('W', SupportRules.WORDS_MAX);
            string lines = string.Join("\n", LONG, LONG, LONG).Substring(0, 400);
            using var screen = new InboxScreen(w, h);
            FakeInboxLink link = screen.Link;
            void On(string page, Action open) => Page(page, screen.Window, look, () =>
            {
                open();
                return screen.Modal;
            });

            link.InboxUnread = 50;
            link.SupportUnread = 10;
            screen.Lobby.Letters.Follow();
            Page("LOBBY with letters", screen.Window, look, () => screen.Lobby);

            link.NotesSaid = FakeInboxLink.NoNotes("net", 0);
            On("INBOX no internet", () => screen.Open(InboxPage.INBOX));
            link.NotesSaid = FakeInboxLink.NotesOf(0, 0);
            On("INBOX empty", () => screen.Open(InboxPage.INBOX));
            link.NotesSaid = FakeInboxLink.NotesOf(9, 9, FakeInboxLink.Note("n9", title, body, "tx", NOW - DAY, false), FakeInboxLink.Note("n8", LONG, LONG, "update", NOW - 2 * DAY, false),
                FakeInboxLink.Note("n7", title, body, "", NOW - 3 * DAY), FakeInboxLink.Note("n6", "A", "B", "", NOW - 40 * DAY));
            On("INBOX messages", () => screen.Open(InboxPage.INBOX));

            foreach (var (state, err, code) in new[] { ("off", "off", 404), ("blocked", "blocked", 403), ("no internet", "net", 0) })
            {
                link.ListSaid = FakeInboxLink.NoList(err, code);
                On("SUPPORT " + state, () => screen.Open(InboxPage.SUPPORT));
            }
            var asked = new List<GDict>();
            foreach (var (topic, state, about) in new[] { ("privacy", "answered", ""), ("other", "open", ""), ("withdraw", "open", FakeInboxLink.WITHDRAWAL), ("room", "closed", FakeInboxLink.ROOM) })
                asked.Add(FakeInboxLink.Ticket(asked.Count + 1, topic, state, asked.Count == 0, about,
                    FakeInboxLink.Me(NOW - 3 * DAY, lines), FakeInboxLink.Team(NOW - 2 * DAY, words), FakeInboxLink.Me(NOW - DAY, words)));
            link.ListSaid = FakeInboxLink.ListOf(5, asked.ToArray());
            On("SUPPORT questions", () => screen.Open(InboxPage.SUPPORT));
            On("SUPPORT talk", () => screen.Talk(1));
            On("SUPPORT all questions", () =>
            {
                screen.Open(InboxPage.SUPPORT);
                screen.Tap("SupportAll");
            });
            On("SUPPORT closed talk", () => screen.Tap("SupportRow_4"));

            link.ListSaid = FakeInboxLink.ListOf(5);
            link.Tx = FakeInboxLink.SomeMoney();
            On("SUPPORT first question", () => screen.Open(InboxPage.SUPPORT));
            foreach (KeyValuePair<string, string> topic in SupportRules.TOPICS)
                On("SUPPORT " + topic.Value, () => screen.Form(topic.Key));
            link.TxRead = false;
            On("SUPPORT orders not all loaded", () => screen.Form("payment"));
            link.Tx = new List<object>();
            On("SUPPORT withdrawals not loaded", () => screen.Form("withdraw"));
            link.TxRead = true;
            On("SUPPORT not sent", () =>
            {
                link.SentSaid = FakeInboxLink.NotSent("net", 0);
                screen.Type(words);
                screen.Tap("SupportSend");
            });
            link.ListSaid = FakeInboxLink.ListOf(5, asked[1], asked[2]);
            On("SUPPORT two questions wait", () => screen.Form("bug"));
        }

        static GDict Played(string result, string mode, string enemy, string id, long score, long enemyScore, long t) => new GDict
        {
            ["result"] = result, ["mode"] = mode, ["enemy"] = enemy, ["id"] = id, ["score"] = score, ["enemy_score"] = enemyScore,
            ["kills"] = 7L, ["damage"] = 1250L, ["headshots"] = 2L, ["t"] = t,
        };

        /// The lobby's people: friends, the profile, the side panel, the chats, the team, the toasts.
        public static void Social(int w, int h, Look look)
        {
            using var kit = new SocialTestKit();
            using var window = new GodotWindow(kit.Fonts, w, h);
            var root = new VisualElement { name = "LobbyUi" };
            window.Show(root);
            var dialogs = new SocialDialogs(root);
            var social = new SocialLobby(kit.Game, kit.Link, dialogs, kit.Env.Env);
            social.Ready();
            ReportHooks.ResetForTests();
            void Slide()
            {
                for (int i = 0; i < 4; i++)
                    social.Process(0.5);                        // (a panel slides in)
            }

            void At(string page, Action open) => Page(page, window, look, () =>
            {
                open();
                return root;
            });
            try
            {
                string a = SocialTestKit.Id("ann"), b = SocialTestKit.Id("bob"), c = SocialTestKit.Id("cat");
                kit.Game.AddFriend(a, WIDE);
                kit.Game.AddFriend(b, NAME);
                kit.Link.Online(a, WIDE, true);
                kit.Link.Online(c, "SHADOWHAWK");
                ((GDict)kit.Game.Profile["friend_in"])[c] = new GDict { ["name"] = "SHADOWHAWK", ["t"] = 1L };
                kit.Game.Block(SocialTestKit.Id("dan"), "DANGERMAN_2005");
                for (int i = 0; i < 14; i++)
                    kit.Game.AddFriend(SocialTestKit.Id("friend" + i), "PLAYER_" + i);
                kit.Game.Profile["history"] = new List<object>
                {
                    Played("won", "lonewolf", NAME, b, 5, 3, kit.Env.Now - 120), Played("lost", "training", "BOT", "", 2, 5, kit.Env.Now - 7200),
                };
                foreach (string k in new[] { "online", "friends", "requests" })
                    At("FRIENDS " + k, () => social.Friends.Open(k));
                At("CHALLENGE", () => social.Friends.ShowChallenge(NAME));
                foreach (string k in new[] { "career", "history", "namecard", "blocked" })
                    At("PROFILE " + k, () => social.Profile.Open(k));
                At("SIGNATURE", () => social.Profile.EditSignature());
                At("PLAYER", () => social.Profile.OpenPlayer(b));
                dialogs.CloseModal();
                foreach (string k in new[] { "friends", "group", "requests" })
                    At("SIDE PANEL " + k, () =>
                    {
                        social.Panel.Open(k);
                        Slide();
                    });
                kit.Link.Chats[a] = new List<object> { new List<object> { 1L, true, LONG }, new List<object> { 2L, false, LONG }, new List<object> { 3L, false, "ok" } };
                At("CHAT", () =>
                {
                    social.Chat.Open(a, WIDE, "");
                    Slide();
                });
                kit.Link.Asks(SocialTestKit.Id("eve"), WIDE);
                foreach (string who in new[] { "SHADOWHAWK", WIDE })
                {
                    At("FRIEND REQUEST " + who, () =>
                    {
                        dialogs.CloseModal();
                        kit.Link.FireFriends();
                    });
                    Assert.That(dialogs.Modal?.Q("AcceptFriendButton"), Is.Not.Null, "the request of " + who);
                }
                At("GROUP INVITE sent", () =>
                {
                    social.Panel.Open();
                    social.Team.AskFriend(a, WIDE);
                });
                At("GROUP INVITE", () =>
                {
                    dialogs.CloseModal();
                    social.Group.ShowGroupInvite(NAME);
                    Slide();
                });
                root.Q(InviteCard.TEAM).Q<UiButton>("DeclineButton").EmitPressed();
                At("ROOM INVITE", () =>
                {
                    Assert.That(social.Group.ShowRoomInvite(a, WIDE, "483920", ""), Is.True);
                    Slide();
                });
                root.Q(InviteCard.ROOM).Q<UiButton>("DeclineButton").EmitPressed();
                At("GROUP CODE", () => social.Group.OpenPad());
                At("GROUP CODE, nobody answers", () =>
                {
                    kit.Env.Clip = "4815162342";
                    social.Group.PadKey("PASTE");
                    dialogs.Modal.Q<UiButton>("CodeKeyGo").EmitPressed();
                    kit.Link.CodeQuietNow = true;
                    social.Process(0.016);
                });
                kit.Link.CancelGroupCode();
                At("TEAM", () => social.Team.OpenPanel());
                At("TEAM LEAVE", () => social.Team.AskLeave());
                At("TEAMS", () => social.Team.OpenTeams());
                ReportHooks.Link = new FakeReportLink { MyId = kit.Link.MyId };
                kit.Link.Peers.Clear();
                foreach (var (id, who) in new[] { (b, NAME), (a, WIDE) })
                {
                    kit.Link.Chats[id] = new List<object> { new List<object> { 1L, true, LONG } };
                    foreach (string status in new[] { "online", "offline" })
                    {
                        kit.Link.Status = status;
                        At("CHAT " + who + " " + status, () =>
                        {
                            social.Chat.Open(id, who, "");
                            Slide();
                        });
                    }
                    kit.Link.Status = "online";
                    kit.Link.SetGroup("g9" + who, (kit.Link.MyId, who), (c, who));
                    At("GROUP CHAT " + who, () =>
                    {
                        social.Chat.OpenGroup();
                        Slide();
                    });
                    At("TEAM " + who, () =>
                    {
                        social.Team.OpenPanel();
                        Slide();
                    });
                    At("TEAMS " + who, () => social.Team.OpenTeams());
                    kit.Link.SetGroup("g8" + who, (c, who), (kit.Link.MyId, who), (a, who));
                    ((GDict)kit.Link.MemberList[0])["away"] = ((GDict)kit.Link.MemberList[2])["away"] = true;
                    At("TEAM, two are away " + who, () =>
                    {
                        social.Team.OpenPanel();
                        Slide();
                    });
                    kit.Link.SetGroup("");
                    dialogs.CloseModal();
                    foreach (var (text, line) in new[]
                    {
                        (who + ": " + NetChat.FirstWords(LONG), "TAP TO OPEN"),
                        (who + " COULD NOT BE REACHED", "Invite again when they are online."),
                        ("COULD NOT LET " + who + " IN", "You cannot take players in right now."),
                        ("FRIEND REQUEST: " + who + "  #49915E0D", "TAP TO SEE"),
                    })
                        At("TOAST " + text, () =>
                        {
                            social.Toast(text, line, null);
                            Slide();
                        });
                    At("ASK " + who, () => social.Group.AskToast(who + " WANTS TO JOIN", 30.0, () => { }, () => { }));
                    UiKit.Child(root, "AskLayer").Clear();
                }
            }
            finally
            {
                social.Exit();
                ReportHooks.ResetForTests();
            }
        }

        /// The scoreboard after a match of `team` against `team`: the player's side, then the other one, whose first player left.
        static List<GDict> Players(string who, int team)
        {
            var rows = new List<GDict>();
            for (int i = 0; i < 2 * team; i++)
                rows.Add(new GDict
                {
                    ["me"] = i == 0, ["ally"] = i < team, ["name"] = i == 0 ? who : i % 2 == 0 ? NAME : WIDE, ["bot"] = i > 0 && i != team,
                    ["status"] = i == team ? "left" : "", ["kills"] = i == 0 ? 12L : i, ["deaths"] = 3L, ["assists"] = i == 0 ? 11L : 0L, ["damage"] = i == 0 ? 2410L : 90L * i,
                    ["knocks"] = 1L * i, ["revives"] = 2L, ["headshots"] = 1L, ["accuracy"] = i == 0 ? 100.0 : 30.4, ["hp"] = 0L,
                });
            return rows;
        }

        /// What a match shows before it, over itself and after it: the team search, the loading screens, pause, ban, report, the
        /// results, the HUD's editor.
        public static void MatchScreens(int w, int h, Look look)
        {
            var view = new Vector2(w, h);
            using var services = new SmalluiServices();
            ReportHooks.ResetForTests();
            ResultsScreen.HeroFactory = () => null;
            try
            {
                Services.Register<ISceneFlow>(new FakeSceneFlow());
                ReportHooks.Link = new FakeReportLink();
                using (var window = new GodotWindow(services.Fonts, w, h))
                {
                    var menu = new PauseMenu();
                    window.Root.Add(menu);
                    menu.Ready(view, () => new PauseMenu.QuitState("duo", true, false, true), () => { }, () => { });
                    window.Show(menu);
                    Page("PAUSE", window, look, () => menu);
                    Page("PAUSE quit", window, look, () =>
                    {
                        menu.Quit.EmitPressed();
                        return menu;
                    });
                }
                using (var window = new GodotWindow(services.Fonts, w, h))
                {
                    var over = new VisualElement();
                    window.Show(over);
                    foreach (string reason in new[] { "aim", "tamper", "cheat", "abuse_chat" })
                        Page("BAN " + reason, window, look, () =>
                        {
                            BanNotice.ResetForTests();
                            over.Clear();
                            BanNotice.Show(1797600000, 2, reason, over);
                            return over;
                        });
                    BanNotice.ResetForTests();
                    foreach (string ctx in new[] { ReportRules.CTX_MATCH, ReportRules.CTX_CARD, ReportRules.CTX_CHAT })
                        Page("REPORT " + ctx, window, look, () =>
                        {
                            over.Clear();
                            return ReportHooks.Open(new ReportTarget
                            {
                                Id = "0123456789abcdef0123456789abcdef", Name = NAME, Ctx = ctx, CtxId = "room", CtxT = 1764950340000,
                                Lines = new List<string> { LONG, "ok" },
                            }, over);
                        });
                }
                foreach (string who in new[] { "NEO WOLF 7", WIDE })
                    foreach (int team in new[] { 1, 2, 4 })
                        using (var window = new GodotWindow(services.Fonts, w, h))
                        {
                            services.Game.Profile["name"] = who;
                            var s = new ResultsScreen { Scoreboard = () => Players(who, team) };
                            window.Root.Add(s);
                            s.Setup(new GDict
                            {
                                ["won"] = true, ["draw"] = false, ["invalid"] = false, ["kills"] = 3L, ["damage"] = 412L, ["headshots"] = 1L,
                                ["accuracy"] = 41.6, ["time"] = 187.0, ["xp"] = 250L, ["enemy"] = NAME, ["mode"] = "TRAINING GROUND",
                                ["mode_id"] = "training", ["map"] = "CARGO CAGE", ["weapon"] = "M4", ["score_player"] = 3L, ["score_bot"] = 1L,
                                ["hp_left"] = 120L, ["difficulty"] = "NORMAL", ["taken"] = 140L, ["deaths"] = 1L, ["assists"] = 0L,
                                ["enemy_id"] = "", ["local"] = false, ["opponent_left"] = false, ["team"] = team > 1, ["team_size"] = (long)team,
                            }, null, view);
                            window.Show(s);
                            for (int i = team == 1 ? 1 : 2; i <= 2; i++)      // (a team's first page is the 1 vs 1's)
                            {
                                int page = i;
                                Page("RESULTS " + i + (team == 1 ? " " : team == 2 ? " of a DUO " : " of a SQUAD ") + who, window, look, () =>
                                {
                                    s.ShowPage(page);
                                    return s;
                                });
                            }
                        }
                IntroSting.AutomatedRun = true;             // (the studio mark over the boot screen is gone)
                using (var window = new GodotWindow(services.Fonts, w, h))
                {
                    var load = new Loading();
                    load.Ready(null, view);
                    window.Show(load);
                    Page("LOADING", window, look, () => load);
                }
                void Card(string page)
                {
                    using var window = new GodotWindow(services.Fonts, w, h);
                    var over = new VisualElement();
                    window.Show(over);
                    Page("MATCH CARD " + page, window, look, () => Loading.StartMatch(over, view));
                }
                foreach (string topic in Loading.TOPIC_KEYS)
                {
                    Loading.TopicForTest = topic;
                    Card(topic);
                }
                services.Game.TeamMatch = LobbyRules.OfflineMatch(4, "training", 1, WIDE, "");
                Card("of a SQUAD");
                services.Game.TeamMatch = new GDict();
                services.Game.Online = true;
                Loading.Session = () => (WIDE, false);
                Card("online");
                using (var window = new GodotWindow(services.Fonts, w, h))
                {
                    var over = new FakeLobby();
                    window.Show(over.Root);
                    var search = new TeamMatchPopup(new TicketDesk().NewSearch());
                    Page("TEAM SEARCH", window, look, () =>
                    {
                        search.Open(over, services.Game, 4);
                        return over.Dialogs.Modal;
                    });
                    search.Cancel();
                }
                using (var window = new GodotWindow(services.Fonts, w, h))
                {
                    var hud = new HudEditor();
                    hud.Ready(view);
                    window.Show(hud);
                    Page("EDIT HUD", window, look, () => hud);
                }
            }
            finally
            {
                IntroSting.AutomatedRun = false;
                Loading.TopicForTest = "";
                Loading.Session = null;
                Searches.ResetForTests();
                ResultsScreen.HeroFactory = () => new ModelHeroView();
                BanNotice.ResetForTests();
                ReportHooks.ResetForTests();
            }
        }

        /// CUSTOM ROOM: the list, a room's details, the create form's pages and questions, the room for its host and for a player.
        public static void Rooms(int w, int h, Look look)
        {
            Services.Reset();
            RoomsHooks.ResetForTests();
            using var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            var link = new FakeRoomsLink();
            var server = new FakeRoomsServer { PaidOn = !MoneyOff };
            var screen = new RoomsScreen(link, server, new RoomsEnv { Ticks = () => 5_000_000, PlayerName = () => WIDE });
            try
            {
                using var window = new GodotWindow(fonts, w, h);
                window.Show(screen);
                void At(string page, Action open) => Page(page, window, look, () =>
                {
                    open();
                    return screen;
                });
                void Paid(string page, Action open)             // (a page of the paid rooms)
                {
                    if (!MoneyOff) At(page, open);
                }
                void Tap(string button) => screen.Q<UiButton>(button).EmitPressed();
                string RoundsStep() => screen.Q<UiButton>("Rule_rounds").text;
                GDict all = RoomRules.Classic(4);
                all["gun"] = "fixed";
                all["name"] = WIDE + " ROOM";
                all["rounds"] = 7L;                              // (the longest value of the rule table: MAX 9 ROUNDS)
                link.Listed.Add(new GDict
                {
                    ["code"] = "483920", ["id"] = "h7", ["name"] = WIDE + " ROOM", ["host"] = WIDE, ["size"] = 4L, ["filled"] = 7L, ["total"] = 8L,
                    ["pw"] = true, ["sv"] = NetRooms.SIGNS, ["playing"] = false, ["rules"] = "FIRST TO 5", ["full_rules"] = all,
                });
                At("ROOMS", () => screen.Open("rooms"));
                At("ROOM DETAILS", () => Tap("PublicRoomOpen_483920"));
                screen.Back();
                At("ROOM PASSWORD", () => screen.AskPin("483920", WIDE + " ROOM", true, link.Listed[0], new GDict()));
                screen.Back();
                server.Open = new List<object>
                {
                    new GDict
                    {
                        ["tid"] = "t1", ["code"] = "483920", ["host"] = "h7", ["host_name"] = WIDE, ["name"] = WIDE + " ROOM", ["fee"] = 500L, ["size"] = 4L, ["paid"] = 7L,
                        ["total"] = 8L, ["pw"] = true, ["rules"] = RoomRules.Text(all), ["created"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    },
                };
                Paid("PAID CUSTOM", () =>
                {
                    screen.Flow.RoomsPaid = true;
                    screen.Open("rooms");
                });
                Paid("PAID CUSTOM, VIEW DETAILS", () => Tap("PaidDetails_483920"));
                if (!MoneyOff) screen.Back();
                Paid("PAID CUSTOM closed", () =>
                {
                    server.Closed = LONG;
                    screen.Tick();
                });
                server.Closed = "";
                Paid("PAID CUSTOM empty", () =>
                {
                    server.Open = new List<object>();
                    screen.Tick();
                });
                screen.Flow.RoomsPaid = false;
                foreach (bool paid in MoneyOff ? new[] { false } : new[] { false, true })
                {
                    string kind = paid ? " paid" : "";
                    At("CREATE ROOM" + kind, () => screen.Flow.CreatePage(paid));
                    At("CREATE ROOM game" + kind, () => Tap("RoomPage_game"));
                }
                At("CREATE ROOM game, one gun", () => Tap("Rule_gun_fixed"));
                At("CREATE ROOM game, first to 7", () =>
                {
                    for (int i = 0; i < RoomRules.ROUNDS.Count && RoundsStep() != "FIRST TO 7"; i++)
                        Tap("Rule_rounds");
                });
                Assert.That(RoundsStep(), Is.EqualTo("FIRST TO 7"));
                link.RoomCode = "654321";
                link.RoomRules = all;
                link.JoinedRules = all;
                link.Size = 4;
                At("ROOM of its host", () => screen.Open("room"));
                link.RoomCode = "";
                link.InRoomNow = true;
                link.JoinState = "in";
                link.Joining = "654321";
                At("ROOM of a player", () => screen.Open("room"));
                link.InRoomNow = false;
                link.JoinState = "wrong";
                At("ROOM, the room has a password", () => screen.Open("room"));
                link.Locked = true;
                At("ROOM, the join ended", () => screen.Open("room"));
                link.Locked = false;
                link.JoinState = "asking";
                link.Quiet = true;
                At("ROOM, nobody answers the join", () => screen.Open("room"));
                link.JoinState = "in";
                link.InRoomNow = true;
                GDict Seat(string id, long team, long slot, bool host, bool away) => new GDict
                {
                    ["id"] = id, ["name"] = WIDE, ["team"] = team, ["slot"] = slot, ["leader"] = host, ["me"] = id == link.MyId, ["away"] = away,
                    ["lk"] = new List<object> { "", "", 99L },
                };
                link.MembersNow = new List<GDict> { Seat("h7", 0L, 0L, true, true), Seat(link.MyId, 1L, 0L, false, false), Seat("p3", 1L, 1L, false, true) };
                At("ROOM of a player, its host is away", () => screen.Open("room"));
                link.RoomCode = "654321";
                link.Leader = true;
                link.MembersNow = new List<GDict> { Seat(link.MyId, 0L, 0L, true, false), Seat("p2", 1L, 0L, false, true) };
                At("ROOM of its host, a player is away", () => screen.Open("room"));
                At("ROOM, START without a player who is away", () => Tap("RoomStart"));
                Assert.That(screen.PopupOpen, Is.True, "it asks first");
            }
            finally
            {
                screen.Drop();
                RoomsHooks.ResetForTests();
                Services.Reset();
            }
        }
    }
}
