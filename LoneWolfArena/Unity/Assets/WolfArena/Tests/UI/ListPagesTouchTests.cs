using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Server;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The app's own lists under a real finger (PhoneTouch): a drag that starts on any kind of thing a page has in its
    /// list (a button, a line that can be tapped, a picture, a word, the room between them) scrolls the list and
    /// presses nothing, as ui.gd's drag_scroll has it. ListTouchTests has the rules one by one, on a list of its
    /// own; here every page of SETTINGS, MY REPORTS, the FRIENDS window, the lobby's social panel and the chat's column of
    /// friends stand on the panel as the app shows them.
    /// </summary>
    public class ListPagesTouchTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);
        const float LOW = 400f;          // a page's height when each of its lists shall be longer than it
        const int PLACES = 12;           // how many screenfuls of one page are tried at most

        SocialTestKit kit;
        GameObject host;
        VisualElement root;
        PhoneTouch phone;
        readonly List<string> pressed = new List<string>();
        readonly HashSet<UiButton> heard = new HashSet<UiButton>();

        [SetUp]
        public void AnApp()
        {
            kit = new SocialTestKit();
            Services.Register<AutoGraphics>(new AutoGraphics(kit.Game, null, () => 1) { Autotest = "unit" });
            host = new GameObject("TouchPages");
            root = new VisualElement { name = "Page" };
            root.style.position = Position.Absolute;
            root.style.left = 0f;
            root.style.top = 0f;
            root.style.width = VIEW.x;
            root.style.height = VIEW.y;
            UiRoot.Create(host.transform, kit.Fonts).rootVisualElement.Add(root);
            phone = new PhoneTouch(root);
            pressed.Clear();
            heard.Clear();
        }

        [TearDown]
        public void NoApp()
        {
            phone.Dispose();
            Object.DestroyImmediate(host);
            kit.Dispose();
        }

        // ------------------------------------------------------------------ the finger over a page

        /// <summary>What lies under a finger: the kinds of elements from it up to the list.</summary>
        static string KindOf(VisualElement picked, UiScroll sc)
        {
            var sb = new StringBuilder();
            for (var e = picked; e != null && e != sc; e = e.hierarchy.parent)
                sb.Append(e.GetType().Name).Append(e is UiButton b && b.Disabled ? " (off) < " : " < ");
            return sb.ToString();
        }

        void HearEveryButton()
        {
            root.Query<UiButton>().ForEach(b =>
            {
                if (heard.Add(b))
                    b.Pressed += () => pressed.Add(b.name + " " + b.text);
            });
        }

        /// <summary>A drag from each kind of thing the list shows, at its top and further down. How many it tried.</summary>
        int DragFromEverything(UiScroll sc, string page)
        {
            Assert.That(sc, Is.Not.Null, page + " has its list");
            for (int i = 0; i < 3; i++)
            {
                root.Query<UiPanel>().ForEach(p => p.Sort());      // (every frame of the app)
                ScreenTree.LayOut(root);
                sc.UpdateScrollbars();
            }
            Assert.That(sc.layout.height, Is.GreaterThan(100f), page + ": the list stands on the page");
            HearEveryButton();
            var bar = sc.GetVScrollBar();
            float most = (float)(bar.MaxValue - bar.Page);
            if (most < 40f)
                return 0;    // all of it is in view
            var tried = new HashSet<string>();
            int n = 0;
            for (int k = 0; k < PLACES; k++)
            {
                float place = Mathf.Min(most, k * sc.layout.height * 0.8f);
                sc.ScrollVertical = place;
                ScreenTree.LayOut(root);
                var view = sc.worldBound;
                for (float y = view.yMin + 14f; y < view.yMax - 8f; y += 22f)
                {
                    for (float x = view.xMin + 6f; x < view.xMax - 24f; x += 44f)
                    {
                        var at = new Vector2(x, y);
                        var picked = root.panel.Pick(at);
                        if (picked == null || !sc.Contains(picked) || picked == bar || !tried.Add(KindOf(picked, sc)))
                            continue;
                        string what = page + ": " + picked.name + " (" + KindOf(picked, sc) + ") at " + at;
                        TestContext.WriteLine(what);
                        DragFrom(sc, at, place, most, what);
                        n++;
                    }
                }
                if (place >= most)
                    break;
            }
            return n;
        }

        void DragFrom(UiScroll sc, Vector2 at, float place, float most, string what)
        {
            pressed.Clear();
            float way = place + 35f <= most ? 1f : -1f;      // on, or back at the list's end
            // a field keeps its finger, and a slider of SETTINGS (settings_panel.gd: MOUSE_FILTER_STOP after drag_scroll)
            bool kept = false;
            for (var e = root.panel.Pick(at); e != null && e != sc; e = e.hierarchy.parent)
                kept |= e is UiLineEdit || (e is UiSlider && UiLayout.GetMouseFilter(e) == UiLayout.MOUSE_FILTER_STOP);
            phone.Down(at);
            phone.Move(at - new Vector2(0f, 10f * way));
            Assert.That(sc.ScrollVertical, Is.EqualTo(place).Within(0.01f), what + ": a wobble");
            phone.Move(at - new Vector2(0f, 20f * way));     // past the dead zone (12 px): it follows from here
            phone.Move(at - new Vector2(0f, 45f * way));
            float want = kept ? place : place + 35f * way;
            Assert.That(sc.ScrollVertical, Is.EqualTo(want).Within(0.01f), what + ": the list follows the finger");
            phone.Up();
            phone.Frame();
            Assert.That(pressed, Is.Empty, what + ": a drag presses nothing");
            Assert.That(sc.Dragging, Is.False, what + ": the finger is up");
            root.Query<UiButton>().ForEach(b => Assert.That((b.IsPressed(), b.IsHovered()), Is.EqualTo((false, false)), what + ": " + b.name + " is not lit after it"));
            sc.ScrollVertical = place;
            ScreenTree.LayOut(root);
        }

        // ------------------------------------------------------------------ the pages

        [Test]
        public void EveryPageOfTheSettings()
        {
            root.style.height = LOW;       // so that the short pages scroll as well
            var p = new SettingsPanel();
            p.Ready(new Vector2(VIEW.x, LOW), false);
            root.Add(p);
            int tried = 0, pages = 0;
            for (int page = 0; page < SettingsPanel.TABS.Count; page++)
            {
                p.ShowTab(page);
                int n = DragFromEverything(p.Scroll, "SETTINGS " + SettingsPanel.TABS[page]);
                TestContext.WriteLine(SettingsPanel.TABS[page] + ": " + n.ToString(CultureInfo.InvariantCulture));
                tried += n;
                if (n > 0)
                    pages++;
            }
            Assert.That(pages, Is.GreaterThanOrEqualTo(5), "pages longer than the screen");
            Assert.That(tried, Is.GreaterThanOrEqualTo(20), "things to start a drag on");
        }

        /// <summary>MY REPORTS is new in Unity (no Godot source): its rows are plates, as those of TRANSACTIONS.</summary>
        [Test]
        public void MyReportsList()
        {
            var link = new FakeReportLink { Rows = new List<ReportRow>() };
            for (int i = 0; i < 12; i++)
                link.Rows.Add(new ReportRow { Id = i, Name = "PLAYER " + i.ToString("00", CultureInfo.InvariantCulture), Reason = "cheat", At = 1797309000000 - i, State = "received" });
            var list = new MyReports(link, LOW);
            list.style.width = 900f;
            root.Add(list);
            list.Load();
            int n = DragFromEverything(list.Scroll, "MY REPORTS");
            Assert.That(n, Is.GreaterThanOrEqualTo(2), "a report, the room between two");
        }

        /// <summary>COINS: a drag that starts on a pack or a wallet scrolls the page and taps no pack.</summary>
        [Test]
        public void TheCoinsPage()
        {
            root.style.height = LOW;
            Func<bool> shown = CoinsPage.PaidCustomShown;
            try
            {
                CoinsPage.PaidCustomShown = () => true;
                var api = new ServerApi(null, new FakeClock(), new FakeFiles(), null, new FakeLog());
                api.SetCfg(ServerApi.DefaultCfg());
                Services.Register(api);
                IPopupFrame frame = CoinsFrame.For(root);
                CoinsPage.Open(frame);
                VisualElement page = frame.Modal;
                int n = DragFromEverything(root.Q<UiScroll>("CoinsScroll"), "COINS");
                Assert.That(n, Is.GreaterThanOrEqualTo(3), "a wallet, a pack, the room between them");
                Assert.That(frame.Modal, Is.SameAs(page), "no order was made");
            }
            finally
            {
                CoinsPage.PaidCustomShown = shown;
            }
        }

        /// <summary>The lobby's layers over a fake online service with `n` players in it.</summary>
        SocialLobby Lobby(int n)
        {
            var lobbyUi = UiKit.FullRect(new VisualElement { name = "LobbyUi" });
            root.Add(lobbyUi);
            var social = new SocialLobby(kit.Game, kit.Link, new SocialDialogs(lobbyUi), kit.Env.Env);
            social.Ready();
            for (int i = 0; i < n; i++)
            {
                string name = "PLAYER " + i.ToString("00", CultureInfo.InvariantCulture);
                string id = SocialTestKit.Id(name);
                kit.Link.Online(id, name);
                kit.Link.Card(id, name, kit.Env.Now - 10);
            }
            return social;
        }

        /// <summary>The panel's repaint of a frame: the pictures that asked for it (Canvas2D.QueueRedraw) draw themselves again.</summary>
        void Draw()
        {
            MethodInfo repaint = root.panel.GetType().GetMethod("UpdateForRepaint",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            Assert.That(repaint, Is.Not.Null, "this Unity's " + root.panel.GetType().FullName + ".UpdateForRepaint");
            repaint.Invoke(root.panel, null);
        }

        /// <summary>The TEAM bar, a picture in a button, is drawn darker under a finger (lobby_team.gd: button_down and button_up
        /// draw it again), and as it was once the finger is up or the phone took the touch away (a call, a gesture of its own),
        /// not only when something else draws it the next time.</summary>
        [TestCase("up")]
        [TestCase("taken away")]
        public void TheTeamBarIsDrawnPressedUnderAFingerOnly(string end)
        {
            var social = Lobby(0);
            kit.Link.SetGroup("g1", (kit.Link.MyId, "NEO WOLF 7"), (SocialTestKit.Id("ann"), "ANN"));
            kit.Link.FireGroup();
            social.Process(1.0);
            ScreenTree.LayOut(root);
            var bar = root.Q<UiButton>("TeamBar");
            var drawn = new List<bool>();
            bar.Q<Canvas2D>("TeamBarArt").Draw += _ => drawn.Add(bar.IsPressed());
            Draw();
            Assert.That(drawn, Is.EqualTo(new[] { false }), "drawn as it came");
            phone.Down(PhoneTouch.On(bar));
            Draw();
            Assert.That(drawn, Is.EqualTo(new[] { false, true }), "darker under the finger");
            if (end == "up")
                phone.Up();
            else
                phone.Cancel();
            Draw();
            Assert.That(drawn[drawn.Count - 1], Is.False, "the finger " + end + ": as it was");
            social.Exit();
        }

        [Test]
        public void TheFriendsWindow()
        {
            var social = Lobby(16);
            social.Friends.Open("online");
            social.Process(1.0);
            var sc = social.Friends.List.GetFirstAncestorOfType<UiScroll>();
            int n = DragFromEverything(sc, "FRIENDS");
            Assert.That(n, Is.GreaterThanOrEqualTo(3), "a player's row, its buttons, the room between them");
            social.Exit();
        }

        [Test]
        public void TheSocialPanel()
        {
            var social = Lobby(16);
            for (int i = 0; i < 12; i++)
            {
                string name = "FRIEND " + i.ToString("00", CultureInfo.InvariantCulture);
                kit.Game.AddFriend(SocialTestKit.Id(name), name);
                kit.Link.Online(SocialTestKit.Id(name), name);
            }
            social.Panel.Open("friends");
            social.Process(1.0);           // it has slid in
            var sc = social.Panel.List.GetFirstAncestorOfType<UiScroll>();
            int n = DragFromEverything(sc, "the social panel");
            Assert.That(n, Is.GreaterThanOrEqualTo(3), "a friend's row, its +, a line that opens a player's card");
            Assert.That(social.Profile.PlayerBox, Is.Null, "no drag opened a player's card");
            social.Exit();
        }

        [Test]
        public void TheChatsFriends()
        {
            var social = Lobby(0);
            for (int i = 0; i < 16; i++)
            {
                string name = "FRIEND " + i.ToString("00", CultureInfo.InvariantCulture);
                kit.Game.AddFriend(SocialTestKit.Id(name), name);
                kit.Link.Keys[SocialTestKit.Id(name)] = "PUBLIC KEY";
            }
            string open = SocialTestKit.Id("FRIEND 00");
            social.Chat.Open(open, "FRIEND 00", "");
            social.Process(1.0);           // it has slid in
            var first = root.Q<UiButton>("ChatPerson_" + SocialTexts.FriendCode(open));
            Assert.That(first, Is.Not.Null, "the chat's column has the friend");
            int n = DragFromEverything(first.GetFirstAncestorOfType<UiScroll>(), "the chat's friends");
            Assert.That(n, Is.GreaterThanOrEqualTo(1), "a friend's button");
            Assert.That(social.Chat.Id, Is.EqualTo(open), "no drag opened another chat");
            social.Exit();
        }
    }
}
