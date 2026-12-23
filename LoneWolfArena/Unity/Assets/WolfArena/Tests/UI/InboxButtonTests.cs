// tests only: Assets/WolfArena/Tests/UI/InboxButtonTests.cs (EditMode, WolfArena.UI.Tests).
// The two ways to the page INBOX and SUPPORT (new in Unity, OWNER CHANGE 23 Dec): the envelope in the lobby's top bar, there
// while the owner has one of the two switched on, with a red count of what is unread in both, clear of everything else on that
// bar; and SETTINGS > ACCOUNT > SUPPORT.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using static WolfArena.UI.Tests.FakeInboxLink;

namespace WolfArena.UI.Tests
{
    public sealed class InboxButtonTests
    {
        InboxScreen screen;

        [TearDown]
        public void TearDown() => screen?.Dispose();

        InboxButton Letters => screen.Lobby.Letters;

        void Counts(int inbox, int support)
        {
            screen.Link.InboxUnread = inbox;
            screen.Link.SupportUnread = support;
            Letters.Follow();
            screen.Settle();
        }

        [Test]
        public void TheEnvelopeIsThereWhileOneOfTheTwoIsOn_ItsCountIsOfBoth()
        {
            screen = new InboxScreen();
            foreach (var (inbox, support, shown, says) in new[]
                { (-1, -1, false, ""), (0, -1, true, ""), (-1, 0, true, ""), (2, 1, true, "3"), (-1, 4, true, "4"), (9, -1, true, "9"), (9, 1, true, "9+"), (0, 0, true, "") })
            {
                Counts(inbox, support);
                string what = inbox + " and " + support;
                Assert.That(UiLayout.IsVisible(Letters), Is.EqualTo(shown), what);
                Assert.That(Letters.Shown, Is.EqualTo(shown), what);
                var badge = Letters.Q<Label>("UnreadBadge");
                Assert.That(UiLayout.IsVisible(badge), Is.EqualTo(says != ""), what + ": the red circle");
                if (says != "")
                    Assert.That(badge.text, Is.EqualTo(says), what);
            }
        }

        /// <summary>The see-through ring of the red count and of a state's pill is painted once where its round ends meet: painted
        /// more often it stood out there as dark specks, most of all on a bright tab.</summary>
        [Test]
        public void TheRingsOfTheCountAndTheStateHaveNoSpecks()
        {
            foreach (var (box, w, h, layers) in new[]
            {
                (InboxDraw.CountBox(), 24f, 24f, 1), (InboxDraw.CountBox(), 29f, 24f, 1), (InboxDraw.StateBox(UiKit.ACCENT_LINE), 154f, 30f, 1),
                (UiKit.Box(UiKit.DANGER_FILL, 12, 2, new Color(0f, 0f, 0f, 0.55f), 0f), 24f, 24f, 3),        // (what this look finds in a circle of the full radius)
            })
            {
                var mesh = new UiMesh();
                box.Draw(mesh, new Rect(0f, 0f, w, h));
                foreach (Vector2 p in new[] { new Vector2(1f, h * 0.5f + 0.3f), new Vector2(w - 1f, h * 0.5f - 0.3f) })
                    Assert.That(Layers(mesh, p), Is.EqualTo(layers), w + " x " + h + " at " + p);
            }
        }

        /// How many of the mesh's triangles paint the point.
        static int Layers(UiMesh mesh, Vector2 p)
        {
            int n = 0;
            for (int i = 0; i < mesh.Indices.Count; i += 3)
            {
                Vector2 a = mesh.Points[mesh.Indices[i]], b = mesh.Points[mesh.Indices[i + 1]], c = mesh.Points[mesh.Indices[i + 2]];
                float ab = Side(a, b, p), bc = Side(b, c, p), ca = Side(c, a, p);
                n += (ab > 0f && bc > 0f && ca > 0f) || (ab < 0f && bc < 0f && ca < 0f) ? 1 : 0;
            }
            return n;
        }

        static float Side(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        [Test]
        public void ATapOnItOpensThePageAtWhatIsUnread()
        {
            screen = new InboxScreen();
            var asked = new List<string>();
            LobbyHooks.OpenInbox = (lobby, tab) =>
            {
                Assert.That(lobby, Is.SameAs(screen.Lobby));
                asked.Add(tab);
                InboxPage.Open(lobby, tab);
            };
            Counts(0, 1);
            Press.TapOn(Letters.Tile, true);
            Assert.That(asked, Is.EqualTo(new[] { "" }));
            Assert.That(InboxPage.Of(screen.Lobby).Tab, Is.EqualTo(InboxPage.SUPPORT));
        }

        static readonly object[] SCREENS =
        {
            new object[] { 1280, 720 }, new object[] { 1440, 720 }, new object[] { 1560, 720 }, new object[] { 1600, 720 }, new object[] { 1760, 720 }, new object[] { 1280, 960 },
        };

        /// <summary>On every screen the envelope, its count, the logo, the friends, the settings, the ping and the room's tab stand
        /// clear of each other. On a 16:9 one the logo makes room, and stands again as it did once the envelope is gone.</summary>
        [TestCaseSource(nameof(SCREENS))]
        public void ItStandsClearOfTheTopBar(int w, int h)
        {
            screen = new InboxScreen(w, h);
            Lobby lobby = screen.Lobby;
            Counts(-1, -1);
            Rect logoAlone = lobby.Logo.worldBound;
            UiLayout.SetVisible(lobby.RoomTab, true);
            Counts(7, 7);
            lobby.PlaceTopTabs(w, true);
            screen.Settle();
            Rect tile = Letters.Tile.worldBound, badge = Letters.Q("UnreadBadge").worldBound;
            Assert.That(tile.size, Is.EqualTo(new Vector2(UiKit.TOUCH_MIN, UiKit.TOUCH_MIN)), "as big as FRIENDS and SETTINGS");
            Assert.That(tile.y, Is.EqualTo(lobby.FriendsButton.worldBound.y).Within(0.6f), "in their row");
            Assert.That(lobby.FriendsButton.worldBound.x - tile.xMax, Is.EqualTo(8f).Within(0.6f), "beside FRIENDS, as the others stand");
            Assert.That(badge.y, Is.GreaterThanOrEqualTo(0f), "the count on the screen");
            var all = new List<(string name, Rect at)>
            {
                ("the envelope", Rect.MinMaxRect(tile.x, Mathf.Min(tile.y, badge.y), Mathf.Max(tile.xMax, badge.xMax), tile.yMax)), ("FRIENDS", lobby.FriendsButton.worldBound),
                ("SETTINGS", lobby.SettingsButton.worldBound), ("the ping", lobby.Ping.worldBound), ("the room's tab", lobby.RoomTab.worldBound),
                ("the logo", lobby.Logo.worldBound),
            };
            for (int i = 0; i < all.Count; i++)
            {
                Assert.That(all[i].at.width, Is.GreaterThan(0f), all[i].name);
                for (int k = i + 1; k < all.Count; k++)
                    Assert.That(all[i].at.Overlaps(all[k].at), Is.False, all[i].name + " " + all[i].at + " and " + all[k].name + " " + all[k].at);
            }
            Rect logo = lobby.Logo.worldBound;
            Assert.That(logo.width, Is.GreaterThan(logoAlone.width * 0.8f), "the logo is still read");
            if (w >= 1560)
                Assert.That(logo, Is.EqualTo(logoAlone), "a wide phone has room for both");
            Counts(-1, -1);
            screen.Settle();
            Assert.That(lobby.Logo.worldBound, Is.EqualTo(logoAlone), "the envelope gone: the logo as it was");
        }

        /// <summary>The search's tab hides a logo it covers, wherever that stands now.</summary>
        [Test]
        public void TheLogoBesideTheEnvelopeStillHidesUnderTheSearchsTab()
        {
            screen = new InboxScreen();
            Counts(1, 0);
            screen.Lobby.Search.Begin(null);
            screen.Lobby.PlaceTopTabs(1280f, true);
            Assert.That(UiLayout.IsVisible(screen.Lobby.Logo), Is.False, "16:9: the tab covers it");
            screen.Lobby.PlaceTopTabs(1600f, true);
            Assert.That(UiLayout.IsVisible(screen.Lobby.Logo), Is.True, "20:9: it does not");
        }

        [Test]
        public void LookingAtTheCountsAllocatesNothing()
        {
            screen = new InboxScreen();
            Counts(3, 1);
            QuietFrame.AllocatesNothing(() => Letters.Follow(), "the envelope's look at the counts");
        }

        // ------------------------------------------------------------------ SETTINGS > ACCOUNT

        [Test]
        public void SettingsAccountHasSupport_ItOpensOverTheSettings()
        {
            screen = new InboxScreen();
            screen.Link.InboxUnread = 3;                // (messages wait: SUPPORT opens all the same)
            LobbyHooks.OpenInbox = (lobby, tab) => InboxPage.Open(lobby, tab);
            screen.Lobby.OpenSettings();
            var panel = screen.Lobby.Q<SettingsPanel>();
            panel.ShowTab(5);
            screen.Settle();
            var open = panel.Q<UiButton>("SupportOpen");
            Assert.That(open, Is.Not.Null);
            VisualElement row = open;
            while (row.parent != panel.Body)
                row = row.parent;
            Assert.That(UiLayout.HasMeta(row, MyReports.NEW_IN_UNITY), Is.True, "(not Godot's: the tests that hold the page to it leave it out)");
            Assert.That(row.Q<Label>().text, Is.EqualTo("Support"));
            Assert.That(panel.Body.IndexOf(row), Is.EqualTo(2), "under the Player ID");
            Press.TapOn(open, true);
            Assert.That(InboxPage.Of(screen.Lobby), Is.Not.Null);
            Assert.That(InboxPage.Of(screen.Lobby).Tab, Is.EqualTo(InboxPage.SUPPORT));
            screen.Lobby.GoBack();
            Assert.That(screen.Modal, Is.Null, "back closes the page");
            Assert.That(screen.Lobby.Q<SettingsPanel>(), Is.SameAs(panel), "and he is in the settings again");
        }

        /// <summary>The page is the lobby's: a match's settings have no such row.</summary>
        [Test]
        public void InAMatchThereIsNoSuchRow()
        {
            screen = new InboxScreen();
            var panel = new SettingsPanel();
            panel.Ready(new Vector2(1280f, 720f), true);
            screen.Lobby.Add(panel);
            panel.ShowTab(5);
            Assert.That(panel.Q("SupportOpen"), Is.Null);
        }
    }
}
