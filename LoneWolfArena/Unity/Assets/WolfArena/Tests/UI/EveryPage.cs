// tests only: Assets/WolfArena/Tests/UI/EveryPage.cs (EditMode, WolfArena.UI.Tests).
// Every page, popup and sheet of the app a test can open without a network, one after the other, each filled with the longest
// words a player can put there (names of 14 wide letters, a long chat line, the largest room) and laid out on a live panel as
// big as the phone's canvas. `look` gets each page's name and its root; a page that cannot be opened fails the test.
// A new page belongs in here: PageTextTests then reads it on every screen size.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    static class EveryPage
    {
        public delegate void Look(string page, VisualElement root);

        /// A line of a chat or a notice as long as they get.
        const string LONG = "The friend's phone has an older version of the game: both need the same version to play together. Update the game on both phones, then ask again.";

        /// The widest and a usual name of 14 letters, the longest a player can have (GameState.NAME_MAX).
        const string WIDE = "WWWWWWWWWWWWWW", NAME = "SHADOWHUNTER77";

        sealed class NoHttp : IHttp
        {
            public void Send(HttpReq req, Action<HttpResp> done) { }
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

        static void Page(string page, GodotWindow window, Look look, Func<VisualElement> open)
        {
            VisualElement root = open();
            Assert.That(root, Is.Not.Null, page + " opens");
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
                    foreach (var paper in new (string, List<(string title, string text)>)[] { ("TERMS OF USE", Login.TermsSections()), ("PRIVACY NOTICE", Login.PrivacySections()) })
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
                CoinsPage.PaidCustomShown = () => true;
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
                Page("LOBBY", window, look, () => lobby);
                Popup("CONFIRM", () => lobby.Dialogs.Confirm("QUIT THE GAME?", LONG, "QUIT", () => { }));
                Popup("NOTICE", () => lobby.Dialogs.Notice("NOTICE", LONG));
                Popup("EDIT NAME", () => lobby.Dialogs.EditName());
                Popup("EDIT NAME first", () => lobby.Dialogs.EditName(true));
                Popup("QUIT", () => lobby.Dialogs.ConfirmQuit());
                Popup("TEAM SIZE", () => lobby.Dialogs.OpenSizeBox());
                foreach (string mode in new[] { "lonewolf", "training", "duo" })
                    Popup("MODE HELP " + mode, () => lobby.Dialogs.ModeHelp(mode));
                Popup("PAID ROOMS CLOSED", () => LobbyWallets.ClosedNotice(lobby, "paid"));
                Popup("UPDATE from the lobby", () => LobbyWallets.UpdatePanel(lobby));
                foreach (string room in new[] { "Friday Brawl", WIDE + " " + WIDE.Substring(0, 5), "" })
                    Popup("PAID CHALLENGE INVITE " + room, () => PaidInvitePopup.Show(frame, Invite(room, WIDE, 4, 1000), _ => { }, (_, __) => { }));
                Popup("ENTRY FEE", () => CoinsPopups.ConfirmFee(frame, new GDict { ["tid"] = "t1", ["code"] = "424242", ["fee"] = 20L, ["size"] = 2L, ["name"] = "Friday brawl" }, () => { }));
                Popup("BONUS", () => CoinsPopups.ShowBonus(frame));
                foreach (string upi in new[] { "name@bank", "a.very.long.name.of.a.player.1234567890@somebank" })
                    Popup("REQUEST SENT " + upi, () => CoinsWithdraw.Done(frame, "W1234567890", 100000, upi));
                Popup("COINS", () => CoinsPage.Open(frame));
                Popup("COINS at the diamonds", () => CoinsPage.Open(frame, "win"));
                Popup("WITHDRAW", () => CoinsWithdraw.Open(frame));
                Popup("TRANSACTIONS", () => CoinsTx.Open(frame));
                Popup("UPDATE", () => CoinsPage.UpdatePanel(frame));
                Popup("NOT ENOUGH COINS", () => CoinsPopups.NotEnough(frame, 50));
                Popup("RESTORE", () => CoinsAccount.RestorePopup(frame));
                Popup("PAY", () => CoinsBuy.OpenPay(frame, ServerApi.CleanOrder(new GDict
                {
                    ["oid"] = "WA0123456789ABCDEF01234567", ["pack"] = GV.Str(((GDict)api.Packs()[0])["id"]), ["coins"] = 100L,
                    ["inr"] = "100.00", ["qr_svg"] = "", ["pay_url"] = "", ["ttl"] = 180L,
                }, UiTime.TicksMs)));
                lobby.Dialogs.CloseModal();
            }
            finally
            {
                CoinsPage.PaidCustomShown = null;
                CoinsPage.OpenPaidCustom = null;
                CoinsFrame.LobbyFrame = null;
                LobbyHooks.ResetForTests();
                Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            }
        }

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
                Services.Register(new ServerApi(new NoHttp(), services.Clock, services.Files, null, services.Log));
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
                        continue;
                    }
                    foreach (var ask in new (string, Action)[] { ("reset", p.AskReset), ("delete", () => SettingsAccount.AskDelete(p)), ("code", () => SettingsAccount.ShowCode(p, "ABCD-EFGH-JKLM")) })
                        Page("SETTINGS " + ask.Item1, window, look, () =>
                        {
                            ask.Item2();
                            return p;
                        });
                }
            }
            finally
            {
                LobbyHooks.ResetForTests();
                Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            }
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
                At("GROUP INVITE", () => social.Group.ShowGroupInvite(NAME));
                At("GROUP CODE", () => social.Group.OpenPad());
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
                    kit.Link.SetGroup("");
                    dialogs.CloseModal();
                    foreach (var (text, line) in new[]
                    {
                        (who + ": " + NetChat.FirstWords(LONG), "TAP TO OPEN"),
                        (who + " COULD NOT BE REACHED", "INVITE AGAIN WHEN THEY ARE ONLINE"),
                        ("COULD NOT LET " + who + " IN", "YOU CANNOT TAKE PLAYERS IN RIGHT NOW"),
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

        /// What a match shows over itself and after it: pause, ban, report, the results, the loading screen.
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
                    using (var window = new GodotWindow(services.Fonts, w, h))
                    {
                        services.Game.Profile["name"] = who;
                        var s = new ResultsScreen();
                        window.Root.Add(s);
                        s.Setup(new GDict
                        {
                            ["won"] = true, ["draw"] = false, ["invalid"] = false, ["kills"] = 3L, ["damage"] = 412L, ["headshots"] = 1L,
                            ["accuracy"] = 41.6, ["time"] = 187.0, ["xp"] = 250L, ["enemy"] = NAME, ["mode"] = "TRAINING GROUND",
                            ["mode_id"] = "training", ["map"] = "CARGO CAGE", ["weapon"] = "M4", ["score_player"] = 3L, ["score_bot"] = 1L,
                            ["hp_left"] = 120L, ["difficulty"] = "NORMAL", ["taken"] = 140L, ["deaths"] = 1L, ["assists"] = 0L,
                            ["enemy_id"] = "", ["local"] = false, ["opponent_left"] = false,
                        }, null, view);
                        window.Show(s);
                        for (int i = 1; i <= 2; i++)
                        {
                            int page = i;
                            Page("RESULTS " + i + " " + who, window, look, () =>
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
            }
            finally
            {
                IntroSting.AutomatedRun = false;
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
            var server = new FakeRoomsServer();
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
                void Tap(string button) => screen.Q<UiButton>(button).EmitPressed();
                GDict all = RoomRules.Classic(4);
                all["gun"] = "fixed";
                all["name"] = WIDE + " ROOM";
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
                foreach (bool paid in new[] { false, true })
                {
                    string kind = paid ? " paid" : "";
                    At("CREATE ROOM" + kind, () => screen.Flow.CreatePage(paid));
                    At("CREATE ROOM game" + kind, () => Tap("RoomPage_game"));
                }
                At("CREATE ROOM game, one gun", () => Tap("Rule_gun_fixed"));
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
                At("ROOM, the join ended", () => screen.Open("room"));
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
