// EditMode tests of the lobby's two doors (LobbyDoors.cs): CUPS and ROOMS in one card under the TODAY card, what stands under each word, when
// the cups are asked for, that a tap opens the page and back leads to the lobby, and that the card covers nothing.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyDoorsTests
    {
        const long MIN = FakeCupsLink.MIN, HOUR = 60 * MIN, DAY = 24 * HOUR, START = FakeCupsLink.START;

        UiFonts fonts;
        FakeClock clock;
        FakeCupsLink cups;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            CupsHooks.ResetForTests();
            RoomsHooks.ResetForTests();
            LobbyHooks.Doors = true;            // (the app's)
            CupsHooks.Link = cups = new FakeCupsLink();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            var log = new FakeLog();
            clock = new FakeClock { Ms = 5000000 };
            var game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "Asha";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
        }

        [TearDown]
        public void DropTheServices()
        {
            LobbyHooks.ResetForTests();
            CupsHooks.ResetForTests();
            RoomsHooks.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Lobby Make(float wide = 1280f)
        {
            var view = new Lobby();
            view.Ready(new Vector2(wide, 720f));
            return view;
        }

        static bool Seen(VisualElement e)
        {
            for (; e != null; e = e.hierarchy.parent)
                if (!UiLayout.IsVisible(e))
                    return false;
            return true;
        }

        static CupCard Cup(string phase, long start, string me = "", int entry = 0) => new CupCard { Phase = phase, Start = start, Me = me, Entry = entry };

        [Test]
        public void OnlyTheAppHasThem()
        {
            Assert.That(Make().Doors, Is.Not.Null);
            LobbyHooks.Doors = false;
            Lobby view = Make();
            Assert.That(view.Doors, Is.Null);
            Assert.That(view.Q("LobbyDoors"), Is.Null);
        }

        /// Rows under each other at the left, each as long as its word; without cups ROOMS stands in CUPS' place.
        [Test]
        public void TheyStandUnderEachOtherAndRoomsAloneWithoutCups([Values(true, false)] bool on)
        {
            cups.On = on;
            using var window = new GodotWindow(fonts, 1280, 720);
            Lobby view = window.Show(Make());
            window.LayOut();
            const float over = (UiKit.TOUCH_MIN - LobbyPlaces.DOOR_H) * 0.5f;
            Assert.That(Seen(view.Doors.Cups), Is.EqualTo(on));
            Rect rooms = view.Doors.Rooms.worldBound, first = on ? view.Doors.Cups.worldBound : rooms;
            Assert.That((first.x, first.y + over), Is.EqualTo((LobbyPlaces.DOORS_X, LobbyPlaces.DOORS_Y)));
            Assert.That(first.y + over, Is.GreaterThan(LobbyPlaces.STRIP_H), "under the player's strip");
            Assert.That(first.height, Is.EqualTo(UiKit.TOUCH_MIN), "a finger high");
            if (on)
                Assert.That((rooms.x, rooms.y), Is.EqualTo((first.x, first.y + LobbyPlaces.DOOR_STEP)));
            foreach ((UiButton door, string word) in new[] { (view.Doors.Cups, CupsRules.TITLE), (view.Doors.Rooms, LobbyDoors.ROOMS) })
                if (Seen(door))
                    Assert.That(door.worldBound.width, Is.EqualTo(LobbyPlaces.DOOR_WORD + UiKit.StringWidth("bold", word, LobbyPlaces.DOOR_SIZE) + LobbyPlaces.DOOR_END).Within(1f), word);
            cups.On = !on;
            view.Doors.Follow();
            Assert.That(UiLayout.IsVisible(view.Doors.Cups), Is.EqualTo(!on), "the server's word may come later");
        }

        /// The mark on CUPS has a reason: a sign-up is open, or his own cup begins soon or runs; a cup with an entry counts only where the
        /// game shows it.
        [Test]
        public void TheMarkStandsWhileThereIsSomethingToDo()
        {
            long now = START - HOUR;
            bool Mark(bool paid, params CupCard[] list) => LobbyDoors.Mark(new List<CupCard>(list), paid, now);
            Assert.That(LobbyDoors.Mark(null, true, now), Is.False, "nothing is known yet");
            Assert.That(Mark(true), Is.False);
            Assert.That(Mark(true, Cup("sign", START)), Is.True);
            Assert.That(Mark(false, Cup("sign", START, "", 20)), Is.False, "a cup with an entry is not shown there");
            Assert.That(Mark(true, Cup("sign", START, "", 20)), Is.True);
            Assert.That(Mark(false, Cup("sign", START, "in")), Is.False, "his own begins in an hour");
            Assert.That(LobbyDoors.Mark(new List<CupCard> { Cup("sign", START, "in") }, false, START - LobbyDoors.SOON_MS + 1000), Is.True, "soon");
            Assert.That(Mark(true, Cup("run", START - DAY, "in")), Is.True, "it runs");
            Assert.That(Mark(true, Cup("set", START + DAY), Cup("run", START - HOUR), Cup("paid", START - DAY), Cup("off", START)), Is.False);
        }

        /// Once when the lobby opens and then once a minute, while the card is seen; an answer that did not come is asked for again sooner.
        [Test]
        public void TheCupsAreAskedForOnceAMinuteAndNotMore()
        {
            int Asked() => cups.Asked.Count(a => a == "list");
            LobbyDoors doors = Make().Doors;
            Assert.That(Asked(), Is.EqualTo(1), "when the lobby opens");
            bool marked = doors.Marked;
            for (int i = 0; i < 118; i++)
            {
                clock.Ms += 500;
                doors.Follow();
            }
            Assert.That(Asked(), Is.EqualTo(1));
            clock.Ms += 1000;
            doors.Follow();
            Assert.That(Asked(), Is.EqualTo(2), "a minute later");
            doors.Stand(false);
            clock.Ms += 10 * LobbyDoors.ASK_MS;
            doors.Follow();
            Assert.That(Asked(), Is.EqualTo(2), "not while it is away");
            cups.ListSaid = FakeCupsLink.No("net");
            doors.Stand(true);
            Assert.That(Asked(), Is.EqualTo(3), "and at once when it is back");
            Assert.That(doors.Marked, Is.EqualTo(marked), "what was known stays");
            clock.Ms += LobbyDoors.RETRY_MS;
            doors.Follow();
            Assert.That(Asked(), Is.EqualTo(4));
            cups.ListSaid = FakeCupsLink.Cups("list");
            Assert.That(Make().Doors.Marked, Is.EqualTo(marked), "the next lobby");
        }

        [Test]
        public void ATapOpensThePageAndBackLeadsToTheLobby()
        {
            var opened = new List<string>();
            LobbyHooks.OpenFriends = (lobby, kind) => opened.Add(kind);
            Lobby view = Make();
            Assert.That(view.Dialogs.Modal, Is.Null, "nothing opens by itself");
            view.Doors.Cups.EmitPressed();
            Assert.That(CupsPage.Of(view), Is.Not.Null);
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "back to the lobby, not to the mode page");
            view.Doors.Rooms.EmitPressed();
            Assert.That(opened, Is.EqualTo(new[] { "rooms" }));
        }

        [Test]
        public void TheyAreAwayUnderAPageTheTeamBoxASearchAndInARoom()
        {
            var online = new Online();
            LobbyHooks.Online = online;
            Lobby view = Make();
            bool Stands()
            {
                view.Process(0.016);
                return UiLayout.IsVisible(view.Doors);
            }
            Assert.That(Stands(), Is.True);
            view.Dialogs.SelectMode();
            Assert.That(Stands(), Is.False, "a page");
            view.Dialogs.CloseModal();
            Assert.That(Stands(), Is.True, "there again in the same frame");
            view.Dialogs.OpenSizeBox();
            Assert.That(Stands(), Is.False, "the TEAM box");
            view.Dialogs.CloseSizeBox();
            Assert.That(Stands(), Is.True);
            online.Searching = "quick";
            Assert.That(Stands(), Is.False, "a search");
            online.Searching = "";
            Assert.That(Stands(), Is.True);
            online.Room = true;
            Assert.That(Stands(), Is.False, "a room");
            online.Room = false;
            view.Dialogs.Notice("A", "B");
            Assert.That(Stands(), Is.True, "a small window leaves the lobby as it is");
        }

        [Test]
        public void TheyCoverNothingAndNothingCoversThem([Values(1280f, 1600f, 1607f)] float wide, [Values(true, false)] bool today, [Values(true, false)] bool on)
        {
            LobbyHooks.Today = today;
            cups.On = on;
            using var window = new GodotWindow(fonts, (int)wide, 720);
            Lobby view = window.Show(Make(wide));
            window.LayOut();
            Rect card = view.Doors.worldBound;
            var others = new List<string>();
            view.Query<VisualElement>().ForEach(e =>
            {
                bool touch = e is UiButton || e.name == "ChatStrip" || e.name == "PlayerCard" || e.name == "TodayCard";
                if (touch && !view.Doors.Contains(e) && Seen(e) && e.worldBound.width > 0f && e.worldBound.Overlaps(card))
                    others.Add(e.name + " " + e.worldBound);
            });
            Assert.That(others, Is.Empty, string.Join(", ", others));
        }

        [Test]
        public void LookingAllocatesNothing()
        {
            LobbyDoors doors = Make().Doors;
            doors.Follow();
            QuietFrame.AllocatesNothing(() => { for (int i = 0; i < 20; i++) doors.Follow(); }, "ten seconds of the lobby's doors");
        }

        /// The online lane as far as the doors look at it.
        sealed class Online : ILobbyOnline
        {
            public string Searching = "";
            public bool Room;
            public string Start(Lobby lobby, string route, int size) => "";
            public string SearchKind() => Searching;
            public void CancelSearch() => Searching = "";
            public double SearchElapsed() => -1.0;
            public string SearchStatus() => "";
            public void SearchPlayers(out int found, out int needed) => found = needed = 0;
            public GDict Group() => new GDict();
            public void SetGroupMode(string mode, int size, bool duel) { }
            public int GroupPlayers() => 0;
            public bool IsMember() => false;
            public string LeaderName() => "";
            public bool InRoom() => Room;
            public bool DuelWaiting() => false;
            public bool CodeOpen() => false;
            public void SetCodeJoin(bool on) { }
            public VisualElement CodeRow(Lobby lobby, bool member) => null;
        }
    }
}
