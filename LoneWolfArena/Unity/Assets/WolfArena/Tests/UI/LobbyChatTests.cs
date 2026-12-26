// sp-lineup lane, tests only (EditMode, WolfArena.UI.Tests): the lobby's chat strip and ADD (Lobby.Chat.cs) over the
// social screens' fake link, as lobby.gd's _build_chat_strip, _refresh_chat_strip, chat_strip_width, _build_add_button,
// add_route and add_shown have them: where they are built, the ticker's lines (no friend, a friend's newest message,
// this player's own, unread first, a team's and a room's chat; offline the same, from what the phone keeps), the badge,
// the strip twice a second, its taps (the TEAM chat, a friend's chat, FRIENDS), its width in the line-up (a left camera
// cutout too), the voice pill over it alone, ADD's routes (FRIENDS on PLAYERS, the leader's invite list, a member's TEAM
// panel) and when it shows (the TEAM box, a full group, a room), and a frame of ADD that allocates nothing.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyChatTests
    {
        const double FRAME = 1.0 / 60.0;
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        /// <summary>The 3D stage as the line-up drives it: the members standing (none can be placed: no plates here).</summary>
        sealed class FakeStage : ILineupStage
        {
            public int Members;
            public void ShowMembers(IReadOnlyList<(string id, int slot, string bundle)> others) => Members = others.Count;
            public int MemberCount => Members;
            public void SyncLineup(bool on, bool force) { }
            public void StepLineup(double delta, bool groupShown) { }
            public void FrameMainView() { }

            public bool PlatePoints(string id, float r, IPanel panel, out Vector2 lifted, out Vector2 feet, out Vector2 rim)
            {
                lifted = feet = rim = Vector2.zero;
                return false;
            }
        }

        SocialTestKit kit;
        FakeStage stage;
        Lobby view;
        SocialLobby social;
        GameObject host;
        readonly List<string> friendsOpened = new List<string>();

        string Me => kit.Link.MyId;
        static string Id(string seed) => SocialTestKit.Id(seed);

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "rounds";
            foreach (var pair in GameState.FIXED_SETTINGS)
                kit.Game.Settings[pair.Key] = pair.Value;
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(kit.Game, null, () => 1) { Autotest = "unit" });
            CalmMotion.Forced = false;
            stage = new FakeStage();
            friendsOpened.Clear();
        }

        [TearDown]
        public void Drop()
        {
            SocialOnLobby.Leave(social);
            social = null;
            view?.RemoveFromHierarchy();
            view = null;
            if (host != null)
                UnityEngine.Object.DestroyImmediate(host);
            host = null;
            CalmMotion.Forced = null;
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            Loading.TopicForTest = "";
            kit.Dispose();
        }

        /// <summary>The lobby over the fake stage with the social screens (their link has the chats and the group), on the
        /// app's panel at 1280 x 720 when `onPanel`, after its first frame; FRIENDS (lobby_friends.gd open) recorded.</summary>
        void Make(bool onPanel = false)
        {
            view = new Lobby { Lineup = stage };
            view.Ready(VIEW);
            kit.Env.Env.PillPlace = null;           // (the lobby's own: LobbyEnv fills each hook left null)
            kit.Env.Env.PillWaits = null;
            kit.Env.Env.WardrobeOpen = null;
            kit.Env.Env.ShowLobby = null;
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            LobbyHooks.OpenFriends = (l, kind) => friendsOpened.Add(kind);
            if (onPanel)
            {
                host = new GameObject("LobbyChatHost");
                UiRoot.Create(host.transform, kit.Fonts).rootVisualElement.Add(view);
                view.style.width = VIEW.x;
                view.style.height = VIEW.y;
                view.style.right = StyleKeyword.Auto;
                view.style.bottom = StyleKeyword.Auto;
                ScreenTree.LayOut(view);
            }
            view.Process(FRAME);
            social.Process(FRAME);                  // (the social panel's arrow shown)
        }

        /// <summary>The group as Cloud has it now (the first one leads; none or one: no group), its "members" as Cloud.group
        /// keeps them (LobbyTeam.players()), and its group_changed.</summary>
        void Group(params (string id, string name)[] members)
        {
            kit.Link.SetGroup("g1", members);
            if (members.Length > 1)
            {
                var ids = new List<object>();
                foreach (var m in members)
                    ids.Add(m.id);
                kit.Link.GroupDict["members"] = ids;
            }
            kit.Link.FireGroup();
            social.Process(FRAME);
        }

        static List<object> Msg(long ts, bool mine, string text) => new List<object> { ts, mine, text };

        static List<object> GroupMsg(long ts, bool mine, string who, string text) => new List<object> { ts, mine, who, text };

        UiButton Strip => (UiButton)view.ChatStrip;

        string Ticker() => view.ChatTicker.text;

        /// <summary>The badge's number as the strip draws it ("" none).</summary>
        string Badge()
        {
            var ci = new RecordingCanvas { Size = new Vector2(LobbyChatRules.CHAT_W, UiKit.TOUCH_MIN) };
            view.PaintChatStrip(ci);
            bool dot = false;
            string n = "";
            foreach (CanvasCall c in ci.Calls)
            {
                if (c.Op == "draw_circle" && (Color)c["color"] == UiKit.DANGER_FILL)
                    dot = true;
                if (c.Op == "draw_string")
                    n = (string)c["text"];
            }
            Assert.That(dot, Is.EqualTo(n.Length != 0), "the red dot with its number");
            return n;
        }

        // ---------------------------------------------------------------- built

        static int Grounds(VisualElement dock)
        {
            var ci = new RecordingCanvas { Size = new Vector2(LobbyPlaces.DOCK_W, LobbyPlaces.ADD_H + LobbyPlaces.ARROW_H) };
            ((Canvas2D)dock).DrawTo(ci);
            return ci.Calls.Count;
        }

        [Test]
        public void TheStripAndAddAreBuiltAtTheirPlaces()
        {
            Make();
            VisualElement strip = view.ChatStrip;
            Assert.That(strip, Is.Not.Null);
            Assert.That(strip, Is.InstanceOf<UiButton>());
            Assert.That(strip.name, Is.EqualTo("ChatStrip"));
            Assert.That(strip.parent, Is.SameAs(view.MainUi), "_build_ui: in the main UI");
            Assert.That(view.CanvasOf(Strip), Is.Not.Null, "drawn (Lobby.DrawnButton)");
            // bottom left, a full touch target over the bottom bar
            Assert.That(strip.style.left.value, Is.EqualTo(Length.Percent(0f)));
            Assert.That(strip.style.top.value, Is.EqualTo(Length.Percent(100f)));
            Assert.That(strip.style.marginLeft.value.value, Is.EqualTo(LobbyChatRules.LEFT));
            Assert.That(strip.style.marginTop.value.value, Is.EqualTo(-LobbyChatRules.FOOT - UiKit.TOUCH_MIN));
            Assert.That(strip.style.width.value.value, Is.EqualTo(LobbyChatRules.CHAT_W));
            Assert.That(strip.style.height.value.value, Is.EqualTo(UiKit.TOUCH_MIN));
            Label ticker = view.ChatTicker;
            Assert.That(ticker.name, Is.EqualTo("ChatTicker"));
            Assert.That(ticker.parent, Is.SameAs(strip));
            Assert.That(ticker.style.left.value.value, Is.EqualTo(LobbyChatRules.TICKER_X));
            Assert.That(ticker.style.width.value.value, Is.EqualTo(LobbyChatRules.CHAT_W - LobbyChatRules.TICKER_TRIM));
            Assert.That(ticker.style.height.value.value, Is.EqualTo(UiKit.TOUCH_MIN));
            Assert.That(ticker.style.fontSize.value.value, Is.EqualTo(17f));
            Assert.That(ticker.style.textOverflow.value, Is.EqualTo(TextOverflow.Ellipsis), "UI.ellipsis");
            Assert.That(ticker.style.unityTextAlign.value, Is.EqualTo(TextAnchor.MiddleLeft), "centred down the strip");
            Assert.That(ticker.pickingMode, Is.EqualTo(PickingMode.Ignore), "a tap is the strip's");
            Assert.That(Ticker(), Is.EqualTo(""), "nobody has said anything: the sign alone");
            // ADD over the arrow at the right edge, on one ground with it
            UiButton add = view.AddButton;
            Assert.That(add, Is.Not.Null);
            Assert.That(add.name, Is.EqualTo("AddFriendButton"));
            Assert.That(add.parent, Is.SameAs(view.MainUi));
            Assert.That(view.CanvasOf(add), Is.Not.Null);
            Assert.That(add.style.left.value, Is.EqualTo(Length.Percent(100f)));
            Assert.That(add.style.top.value, Is.EqualTo(Length.Percent(50f)));
            Assert.That(add.style.marginLeft.value.value, Is.EqualTo(-LobbyPlaces.R_DOCK - LobbyPlaces.DOCK_W));
            Assert.That(add.style.marginTop.value.value, Is.EqualTo(LobbyPlaces.M_DOCK));
            Assert.That((add.style.width.value.value, add.style.height.value.value), Is.EqualTo((LobbyPlaces.DOCK_W, LobbyPlaces.ADD_H)));
            VisualElement dock = view.MainUi.Q("FriendDock");
            Assert.That(dock.style.marginTop.value.value, Is.EqualTo(LobbyPlaces.M_DOCK));
            Assert.That(dock.style.height.value.value, Is.EqualTo(LobbyPlaces.ADD_H + LobbyPlaces.ARROW_H), "ADD, and the social screens' arrow under it");
            Assert.That(Grounds(dock), Is.EqualTo(2), "a ground for each");
            Assert.That(view.MainUi.IndexOf(dock) < view.MainUi.IndexOf(add), Is.True);
            Assert.That(UiLayout.IsVisible(add), Is.True, "alone ADD shows");
            // _build_ui's order: the bottom bar, the strip, ADD, then the hero's plate over them
            VisualElement ui = view.MainUi;
            int bar = ui.IndexOf(view.Q("BottomBar")), s = ui.IndexOf(strip), a = ui.IndexOf(add), plate = ui.IndexOf(view.HeroPlate);
            Assert.That(bar < s && s < a && a < plate, Is.True, "BottomBar " + bar + ", ChatStrip " + s + ", ADD " + a + ", HeroPlate " + plate);
            // without the social screens ADD stands on the dock alone
            SocialOnLobby.Leave(social);
            social = null;
            view.Process(FRAME);
            Assert.That(Grounds(dock), Is.EqualTo(1));
        }

        [Test]
        public void TheStripAndAddAreDrawn()
        {
            Make();
            var ci = new RecordingCanvas { Size = new Vector2(LobbyChatRules.CHAT_W, UiKit.TOUCH_MIN) };
            view.PaintChatStrip(ci);
            Assert.That(ci.Calls[0].Op, Is.EqualTo("draw_polygon"), "a dark ground that fades out");
            var edge = (Vector2[])ci.Calls[0]["points"];
            Assert.That((edge[0].y, edge[2].y, edge[1].x), Is.EqualTo((10f, 46f, LobbyChatRules.TICKER_X)), "no line: under the sign alone");
            Assert.That((Rect)ci.Calls[1]["rect"], Is.EqualTo(new Rect(10f, 16f, 29f, 19f)), "the bubble");
            Assert.That(ci.Calls[2].Op, Is.EqualTo("draw_colored_polygon"), "its tail");
            Assert.That(ci.Calls.Exists(c => c.Op == "draw_rect" && (Color)c["color"] == UiKit.GOLD), Is.False, "the yellow line comes with words");
            int dots = 0;
            foreach (CanvasCall c in ci.Calls)
                if (c.Op == "draw_circle" && (Color)c["color"] == UiKit.INK)
                    dots++;
            Assert.That(dots, Is.EqualTo(3), "three dots");
            Assert.That(Badge(), Is.EqualTo(""), "nothing unread: no badge");
            var ai = new RecordingCanvas { Size = new Vector2(LobbyPlaces.DOCK_W, LobbyPlaces.ADD_H) };
            view.PaintAddButton(ai);
            CanvasCall caption = ai.Calls.Find(c => c.Op == "draw_string");
            Assert.That(caption, Is.Not.Null);
            Assert.That((string)caption["text"], Is.EqualTo("ADD"));
            Assert.That((int)caption["font_size"], Is.EqualTo(18));
            Assert.That((Color)caption["modulate"], Is.EqualTo(UiKit.TEXT), "white until held");
        }

        // ---------------------------------------------------------------- the ticker

        [Test]
        public void TheTickerShowsTheNewestFriendMessageTwiceASecond()
        {
            Make();
            string ann = Id("ann"), bob = Id("bob");
            kit.Game.AddFriend(ann, "ANN");
            kit.Game.AddFriend(bob, "BOB");
            Assert.That(Ticker(), Is.EqualTo(""), "not refreshed yet");
            kit.Link.Chats[ann] = new List<object> { Msg(100, false, "see you at nine") };
            kit.Link.Chats[bob] = new List<object> { Msg(150, false, "hello"), Msg(200, true, "on my way") };
            for (int i = 0; i < 24; i++)
                view.Process(FRAME);            // 0.4 s: not yet
            Assert.That(Ticker(), Is.EqualTo(""));
            for (int i = 0; i < 12; i++)
                view.Process(FRAME);            // past 0.5 s
            Assert.That(Ticker(), Is.EqualTo("[FRIEND] YOU: on my way"), "the newest message: this player's own, to BOB");
            Assert.That(Badge(), Is.EqualTo(""));
            // unread first
            kit.Link.UnreadBy[ann] = 2;
            view.RefreshChatStrip();
            Assert.That(Ticker(), Is.EqualTo("[FRIEND] ANN: see you at nine"));
            Assert.That(Badge(), Is.EqualTo("2"), "NetChat.unread_total()");
            kit.Link.UnreadBy[bob] = 40;
            view.RefreshChatStrip();
            Assert.That(Badge(), Is.EqualTo("9"), "9 at most");
            // a long message: its first words
            string longText = "a message far longer than the forty characters the ticker shows";
            kit.Link.UnreadBy.Clear();
            kit.Link.Chats[ann].Add(Msg(300, false, longText));
            view.RefreshChatStrip();
            Assert.That(Ticker(), Is.EqualTo("[FRIEND] ANN: " + NetChat.FirstWords(longText, 40)));
            // offline: what the phone keeps, the same
            kit.Link.Status = "offline";
            view.RefreshChatStrip();
            Assert.That(Ticker(), Is.EqualTo("[FRIEND] ANN: " + NetChat.FirstWords(longText, 40)));
            // a friend with no messages yet
            kit.Link.Chats.Clear();
            view.RefreshChatStrip();
            Assert.That(Ticker(), Is.EqualTo(""));
        }

        [Test]
        public void InATeamOrARoomTheTickerShowsItsChat()
        {
            Make();
            string ann = Id("ann");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"));
            Assert.That(Ticker(), Is.EqualTo(""), "nobody has said anything");
            kit.Link.GroupChats["g1"] = new List<object> { GroupMsg(300, false, "ANN", "go go go") };
            kit.Link.GroupUnreadBy["g1"] = 1;
            kit.Game.AddFriend(Id("fay"), "FAY");
            kit.Link.UnreadBy[Id("fay")] = 2;
            view.RefreshChatStrip();
            Assert.That(Ticker(), Is.EqualTo("[TEAM] ANN: go go go"));
            Assert.That(Badge(), Is.EqualTo("3"), "a friend's unread and the team's");
            kit.Link.Room = true;
            view.RefreshChatStrip();
            Assert.That(Ticker(), Is.EqualTo("[ROOM] ANN: go go go"), "a custom room's chat");
            // out of the group: the friends again
            kit.Link.Room = false;
            Group();
            view.RefreshChatStrip();
            Assert.That(Ticker(), Is.EqualTo(""));
            Assert.That(Badge(), Is.EqualTo("2"), "the team's unread goes with it");
        }

        /// <summary>[Unity only] A player muted here (NetVoice.SetMuted): the ticker shows the newest line of the others, and
        /// the badge does not count theirs.</summary>
        [Test]
        public void AMutedPlayersLinesAreNeitherInTheTickerNorCounted()
        {
            Make();
            NetVoice.ResetForTests();
            NetChat.ResetForTest();
            kit.Link.OwnGroupChat = true;
            string ann = Id("ann"), bob = Id("bob");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"), (bob, "BOB"));
            NetChat.GroupAdd("g1", 300, false, "BOB", "READY?", bob);
            NetChat.GroupAdd("g1", 301, false, "ANN", "NOISE", ann);
            NetChat.GroupAdd("g1", 302, false, "ANN", "MORE NOISE", ann);
            view.RefreshChatStrip();
            Assert.That((Ticker(), Badge()), Is.EqualTo(("[TEAM] ANN: MORE NOISE", "3")));
            NetVoice.SetMuted(ann, true);
            view.RefreshChatStrip();
            Assert.That((Ticker(), Badge()), Is.EqualTo(("[TEAM] BOB: READY?", "1")));
            NetVoice.SetMuted(bob, true);
            view.RefreshChatStrip();
            Assert.That((Ticker(), Badge()), Is.EqualTo(("", "")), "nobody left to read");
            NetVoice.ResetForTests();
            NetChat.ResetForTest();
        }

        // ---------------------------------------------------------------- the taps

        [Test]
        public void ATapOpensFriendsAFriendsChatOrTheTeamsChat()
        {
            Make();
            Strip.EmitPressed();
            view.AddButton.EmitPressed();
            Assert.That(friendsOpened, Is.EqualTo(new[] { "online", "online" }), "nobody to chat with yet: BRING A FRIEND does what ADD does");
            Assert.That(kit.Audio.Played, Does.Contain(("ui_click", -4.0)));
            string ann = Id("ann");
            kit.Game.AddFriend(ann, "ANN");
            kit.Link.Chats[ann] = new List<object> { Msg(100, false, "hi") };
            Strip.EmitPressed();
            Assert.That(social.Chat.IsOpen, Is.True, "the chat panel");
            Assert.That(social.Chat.Id, Is.EqualTo(ann), "with the ticker's friend");
            view.Dialogs.CloseModal();
            Group((Me, "NEO WOLF 7"), (Id("bob"), "BOB"));
            Strip.EmitPressed();
            Assert.That(social.Chat.IsOpen && social.Chat.IsGroup(), Is.True, "in a team: its chat first");
            Assert.That(friendsOpened, Has.Count.EqualTo(2));
        }

        // ---------------------------------------------------------------- the width, the voice pill

        [Test]
        public void InTheLineupTheStripEndsShortOfTheHerosPlateAndThePill()
        {
            Make();
            Assert.That(view.ChatStripW, Is.EqualTo(LobbyChatRules.CHAT_W));
            string ann = Id("ann");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"));
            Assert.That(stage.Members, Is.EqualTo(1));
            float want = LobbyChatRules.StripWidth(true, view.HeroPlate.FitSize(true).x, VoiceButtons.PILL.x, VIEW.x, 0f);
            Assert.That(want, Is.LessThan(LobbyChatRules.CHAT_W));
            Assert.That(view.ChatStripW, Is.EqualTo(want), "show_group_members: _refresh_chat_strip");
            Assert.That(view.ChatStrip.style.width.value.value, Is.EqualTo(want));
            Assert.That(view.ChatTicker.style.width.value.value, Is.EqualTo(want - LobbyChatRules.TICKER_TRIM));
            UiKit.MarginsForTest = new Vector2(40f, 0f);
            view.RefreshChatStrip();
            Assert.That(view.ChatStripW, Is.EqualTo(Mathf.Max(want - 40f, LobbyChatRules.MIN_W)), "a left camera cutout");
            Group();
            Assert.That(view.ChatStripW, Is.EqualTo(LobbyChatRules.CHAT_W), "alone again: full width");
            Assert.That(view.ChatTicker.style.width.value.value, Is.EqualTo(LobbyChatRules.CHAT_W - LobbyChatRules.TICKER_TRIM));
        }

        [Test]
        public void AloneTheVoicePillStandsOverTheStrip()
        {
            Make(onPanel: true);
            view.Process(FRAME);
            Rect r = view.ChatStrip.worldBound;
            Rect bar = view.Q("BottomBar").worldBound;
            Assert.That(r.yMax, Is.LessThanOrEqualTo(bar.yMin + 0.5f), "over the bottom bar");
            Assert.That(r.x, Is.EqualTo(bar.x).Within(0.5f), "flush with its left edge");
            GVec2 at = LineupRules.SoloPillSpot(new GVec2(r.x, r.y), new GVec2(VoiceButtons.PILL.x, VoiceButtons.PILL.y));
            Assert.That(view.PillPlace(), Is.EqualTo((Vector2?)new Vector2(at.x, at.y)), "_solo_pill_spot");
            Assert.That(kit.Env.Env.PillPlace(), Is.EqualTo(view.PillPlace()), "the voice pill reads it");
        }

        [Test]
        public void TheVoicePillIsNotDrawnBeforeTheStripIsLaidOut()
        {
            // (the lobby's first frame on a phone: its elements are on the panel, their places come with the first layout)
            Make();
            Assert.That(kit.Env.Env.PillWaits(), Is.False, "off a panel nothing is laid out: under the hero, as Godot without a strip");
            host = new GameObject("LobbyChatHost");
            UiRoot.Create(host.transform, kit.Fonts).rootVisualElement.Add(view);
            view.Process(FRAME);
            Assert.That(view.PillPlace(), Is.Null, "nothing laid out yet");
            Assert.That(kit.Env.Env.PillWaits(), Is.True);
            view.style.width = VIEW.x;
            view.style.height = VIEW.y;
            view.style.right = StyleKeyword.Auto;
            view.style.bottom = StyleKeyword.Auto;
            ScreenTree.LayOut(view);
            view.Process(FRAME);
            Assert.That(view.PillPlace(), Is.Not.Null);
            Assert.That(kit.Env.Env.PillWaits(), Is.False);
        }

        // ---------------------------------------------------------------- ADD

        [Test]
        public void AddLeadsToPlayersTheLeadersInviteListOrAMembersTeamPanel()
        {
            Make();
            Assert.That(view.AddRoute(), Is.EqualTo("players"), "alone");
            view.AddButton.EmitPressed();
            Assert.That(friendsOpened, Is.EqualTo(new[] { "online" }), "FRIENDS on PLAYERS");
            Assert.That(kit.Audio.Played, Does.Contain(("ui_click", -4.0)));
            string ann = Id("ann");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"));
            Assert.That(view.AddRoute(), Is.EqualTo("invite"), "the leader");
            Assert.That(view.AddInvites(), Is.True);
            view.AddButton.EmitPressed();
            Assert.That(view.Dialogs.Modal?.Q<VisualElement>("SocialPanel"), Is.Not.Null, "the social panel's FRIENDS");
            view.Dialogs.CloseModal();
            Group((ann, "ANN"), (Me, "NEO WOLF 7"));
            Assert.That(view.AddRoute(), Is.EqualTo("team"), "a member cannot invite");
            Assert.That(view.AddInvites(), Is.False);
            view.AddButton.EmitPressed();
            Assert.That(view.Dialogs.Modal?.Q<VisualElement>("TeamLayer"), Is.Not.Null, "the TEAM panel");
            Assert.That(view.Dialogs.Modal?.Q<VisualElement>("SocialPanel"), Is.Null);
            view.Dialogs.CloseModal();
            kit.Link.Room = true;
            social.Process(FRAME);
            Assert.That(view.AddRoute(), Is.EqualTo("players"), "a room");
            Assert.That(friendsOpened, Has.Count.EqualTo(1));
        }

        [Test]
        public void AddShowsWhileAPlaceIsFreeAndHidesUnderTheTeamBox()
        {
            Make();
            Assert.That(UiLayout.IsVisible(view.AddButton), Is.True);
            view.Dialogs.OpenSizeBox();
            view.Process(FRAME);
            Assert.That(UiLayout.IsVisible(view.AddButton), Is.False, "the team-size box hides ADD under it");
            view.Dialogs.CloseSizeBox();
            view.Process(FRAME);
            Assert.That(UiLayout.IsVisible(view.AddButton), Is.True);
            string ann = Id("ann"), bob = Id("bob"), cat = Id("cat");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"), (bob, "BOB"));
            view.Process(FRAME);
            Assert.That(UiLayout.IsVisible(view.AddButton), Is.True, "a place is free");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"), (bob, "BOB"), (cat, "CAT"));
            view.Process(FRAME);
            Assert.That(UiLayout.IsVisible(view.AddButton), Is.False, "the group is full");
            kit.Link.Room = true;
            view.Process(FRAME);
            Assert.That(UiLayout.IsVisible(view.AddButton), Is.True, "a room is not a group's places");
            kit.Link.Room = false;
            Group();
            view.Process(FRAME);
            Assert.That(UiLayout.IsVisible(view.AddButton), Is.True, "alone again");
        }

        [Test]
        public void AFrameOfAddAllocatesNothing()
        {
            Make();
            Group((Me, "NEO WOLF 7"), (Id("ann"), "ANN"));
            view.ProcessChat(FRAME);
            QuietFrame.AllocatesNothing(() => view.ProcessChat(0.0), "a frame of the chat strip and ADD between refreshes");
        }
    }
}
