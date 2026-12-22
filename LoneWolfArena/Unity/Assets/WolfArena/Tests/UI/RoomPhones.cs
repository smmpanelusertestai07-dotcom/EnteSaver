// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomPhones.cs (EditMode, WolfArena.UI.Tests).
// Phones in one CUSTOM ROOM as they are in the game: each a whole Cloud on the relay in memory (Net.Protocol's MemRelay
// through ChallengePhones) with its own GameState, and the room screens (RoomsScreen) over that Cloud's REAL link
// (SocialRooms.Link: CloudRoomsLink), not over a fake that says what the real one would. A ("LEADA") hosts, B ("JOINB")
// joins by the room's ID, a third phone ("THIRDC") when a test asks for it. Nothing here talks to a network.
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

        public RoomPhones()
        {
            Services.Reset();
            RoomsHooks.ResetForTests();
            ChallengePhones.Fresh();
            (Relay, A, B) = ChallengePhones.TwoPhones();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<IClock>(Relay.Clock);
            Services.Register(A.Game);
        }

        public void Dispose()
        {
            foreach (RoomsScreen s in pages)
                s.Drop();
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

        /// A opens a PRIVATE room of `size` with a password and B joins it by its ID.
        public void OpenRoom(long size)
        {
            Code = A.C.OpenRoom(PIN, new GDict(), "", size, false);
            Run(0.2);
            Join(B, 2);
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
            var s = new RoomsScreen(SocialRooms.Link(p.C, null, () => Relay.Clock.TicksMs), Server, env);
            pages.Add(s);
            s.Open("room");
            return s;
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
    }
}
