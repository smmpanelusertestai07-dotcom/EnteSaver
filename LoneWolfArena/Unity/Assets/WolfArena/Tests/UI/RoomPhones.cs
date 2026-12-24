// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomPhones.cs (EditMode, WolfArena.UI.Tests).
// Phones in one CUSTOM ROOM as they are in the game: each a whole Cloud on the relay in memory (Net.Protocol's MemRelay
// through ChallengePhones) with its own GameState, and the room screens (RoomsScreen) over that Cloud's REAL link
// (SocialRooms.Link: CloudRoomsLink), not over a fake that says what the real one would. A ("LEADA") hosts, B ("JOINB")
// joins by the room's ID, a third phone ("THIRDC") when a test asks for it. A phone's PhoneLobby is its lobby as far as the
// room pages need it: the popup layer with the page in it, and the social screens (friends, player cards, chats) over the
// phone's real link too. Nothing here talks to a network.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    sealed class RoomPhones : IDisposable
    {
        public const string PIN = "4321";

        internal readonly MemRelay Relay;
        internal readonly MemRelay.Phone A, B;
        internal MemRelay.Phone C { get; private set; }
        public readonly FakeRoomsServer Server = new FakeRoomsServer();
        /// The room's ID (OpenRoom's).
        public string Code { get; private set; } = "";

        readonly UiFonts fonts = new UiFonts();
        readonly List<RoomsScreen> pages = new List<RoomsScreen>();
        readonly List<GodotWindow> windows = new List<GodotWindow>();
        readonly List<SocialLobby> ready = new List<SocialLobby>();

        public RoomPhones()
        {
            Services.Reset();
            RoomsHooks.ResetForTests();
            ChallengePhones.Fresh();
            (Relay, A, B) = ChallengePhones.TwoPhones();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<IClock>(Relay.Clock);
            Services.Register<IFileStore>(new FakeFiles());         // (the chats: NetChat keeps one store for the whole process)
            Services.Register(A.Game);
            NetChat.ResetForTest();
        }

        public void Dispose()
        {
            foreach (RoomsScreen s in pages)
                s.Drop();
            foreach (SocialLobby s in ready)
                s.Exit();
            foreach (GodotWindow w in windows)
                w.Dispose();
            NetChat.ResetForTest();
            ChallengePhones.Forget();
            RoomsHooks.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        /// A third phone, online, that A and B list too.
        internal MemRelay.Phone Third() => C = ChallengePhones.Third(Relay, A, B);

        /// How a phone's player looks to the others: picture, banner and level (their profile's).
        internal static void Look(MemRelay.Phone p, string avatar, string banner, long level)
        {
            p.Game.Profile["avatar"] = avatar;
            p.Game.Profile["banner"] = banner;
            p.Game.Profile["xp"] = (level - 1) * GameState.XP_PER_LEVEL;
        }

        /// A opens a PRIVATE room of `size` with a password (`isPublic`: one in everyone's list; `pin`: its password, "" none);
        /// nobody has joined it.
        public void OpenAlone(long size, bool isPublic = false, string pin = PIN)
        {
            Code = A.C.OpenRoom(pin, new GDict(), "", size, isPublic);
            Run(0.2);
        }

        /// A opens a PRIVATE room of `size` with a password (`isPublic`: one in everyone's list) and B joins it by its ID.
        public void OpenRoom(long size, bool isPublic = false)
        {
            OpenAlone(size, isPublic);
            Join(B, 2);
        }

        /// Two phones that are each other's friends.
        internal static void Friends(MemRelay.Phone p, MemRelay.Phone q)
        {
            p.Game.AddFriend(q.Id, GV.Str(q.Game.Profile["name"]));
            q.Game.AddFriend(p.Id, GV.Str(p.Game.Profile["name"]));
        }

        /// A window of `w` x `h` (a phone's screen on the game's canvas) with `e` over the whole of it, laid out.
        public GodotWindow Window(VisualElement e, int w = UiRoot.VIEWPORT_WIDTH, int h = UiRoot.VIEWPORT_HEIGHT)
        {
            var win = new GodotWindow(fonts, w, h);
            windows.Add(win);
            win.Show(e);
            return win;
        }

        /// `p` joins A's room by its ID; `players` sit in it then, on both sides' phones.
        internal void Join(MemRelay.Phone p, int players)
        {
            p.C.JoinRoom(Code, PIN);
            Until(() => p.C.JoinState == "in" && p.C.InRoom() && Count(A.C) == players && Count(p.C) == players, p.Name + " in the room");
        }

        internal static int Count(Cloud c) => c.Group.Get("members") is List<object> m ? m.Count : 0;

        /// The room's page on a phone, as its lobby opens it, over the phone's real link.
        internal RoomsScreen Page(MemRelay.Phone p, RoomsEnv env = null)
        {
            env ??= new RoomsEnv();
            env.Ticks = () => Relay.Clock.TicksMs;
            env.PlayerName = () => GV.Str(p.Game.Profile["name"]);
            var s = new RoomsScreen(SocialRooms.Link(p.C), Server, env);
            pages.Add(s);
            s.Open("room");
            return s;
        }

        /// A phone's lobby with the room's page open in it; `ready`: its social screens stand under it as in the game (the voice pill).
        internal PhoneLobby LobbyOf(MemRelay.Phone p, bool ready = false)
        {
            var l = new PhoneLobby(this, p, ready);
            if (ready)
                this.ready.Add(l.Social);
            return l;
        }

        /// Frames for `seconds` (the Clouds and the relay between them), then every page follows its room as RoomsHost has
        /// it do every REFRESH_S.
        public void Run(double seconds)
        {
            Relay.Run(seconds);
            Follow();
        }

        public void Until(Func<bool> done, string what, double seconds = 12.0)
        {
            for (double t = 0; t < seconds; t += 0.016)
            {
                Relay.Frame();
                if (!done())
                    continue;
                Follow();
                return;
            }
            Assert.Fail("not after " + seconds + " s: " + what);
        }

        public void Follow()
        {
            foreach (RoomsScreen s in pages)
                s.Tick();
        }

        /// The banner on a place of the page (team 0 BLUE / 1 ORANGE, the place from 0), null when it is empty.
        public static PlayerBanner Seat(RoomsScreen s, int team, int place)
        {
            var b = s.Q<UiButton>("Slot_" + team + "_" + place);
            Assert.That(b, Is.Not.Null, "the page has the place " + team + "_" + place);
            return b.Q<PlayerBanner>("PlayerBanner");
        }

        /// Where a player of a DUO room sits (team, place) on a page.
        public static (int, int) PlaceOf(RoomsScreen s, string name)
        {
            for (int t = 0; t < 2; t++)
                for (int i = 0; i < 2; i++)
                    if (Seat(s, t, i)?.NameLabel.text == name)
                        return (t, i);
            Assert.Fail(name + " sits nowhere");
            return (0, 0);
        }
    }

    /// A phone's lobby as far as the room pages need it: its popup layer, its social screens over the phone's real link, and
    /// the room screens shown in that layer as RoomsHost shows them (its Shown, Reopen and way back).
    sealed class PhoneLobby
    {
        public readonly SocialDialogs Dialogs = new SocialDialogs(new VisualElement { name = "LobbyUi" });
        public readonly SocialLobby Social;
        public readonly RoomsScreen Rooms;
        /// What the pages put on the clipboard.
        public readonly List<string> Copied = new List<string>();

        internal PhoneLobby(RoomPhones room, MemRelay.Phone p, bool ready)
        {
            Social = new SocialLobby(p.Game, new CloudSocialLink(p.C), Dialogs, new SocialEnv { OpenOther = Open, ClipboardSet = Copied.Add });
            if (ready)
                Social.Ready();
            var env = new RoomsEnv { Social = () => Social, Reopen = Open, Close = Dialogs.CloseModal, ClipboardSet = Copied.Add };
            env.Shown = () => Dialogs.Modal != null && Rooms.parent == Dialogs.Modal;
            Rooms = room.Page(p, env);
            Dialogs.Host(Rooms, Rooms.Back);
        }

        /// lobby_friends.gd open(kind) for the room pages (RoomsHost.Open).
        public void Open(string which)
        {
            Dialogs.Host(Rooms, Rooms.Back);
            Rooms.Open(which);
        }

        /// A tap on the button `name` of what is open now (it must be there, and live).
        public void Tap(string name)
        {
            var b = Dialogs.Root.Q<UiButton>(name);
            Assert.That(b, Is.Not.Null, name + " is there");
            Assert.That(b.Disabled, Is.False, name + " can be tapped");
            b.EmitPressed();
        }

        public T Find<T>(string name) where T : VisualElement => Dialogs.Root.Q<T>(name);

        /// The word on a button of what is open now.
        public string Word(string name)
        {
            var b = Find<UiButton>(name);
            Assert.That(b, Is.Not.Null, name + " is there");
            return b.text;
        }

        /// The title of the popup over the room page.
        public string Title => Rooms.Q("Frame").Q<Label>("Title").text;
    }
}
