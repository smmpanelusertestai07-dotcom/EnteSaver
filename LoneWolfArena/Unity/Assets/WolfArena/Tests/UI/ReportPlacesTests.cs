using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// Lane sp-zones: REPORT A PLAYER's places in the lobby's social screens (new in Unity, OWNER CHANGE 15 Dec), over the
    /// fake online service and a fake report link (FakeReportLink: what the sheet sends, never a server): a player card
    /// (REPORT for another real player, blocked or not, never this phone's own; the sheet over the card, "card"; from a
    /// HISTORY row "history" with that match's time), the chat (a friend's REPORT beside their name with their lines; a
    /// tap on another player's line, in a friend's chat or the TEAM / ROOM channel, with that player's lines up to the
    /// line; this phone's own lines and a line that names nobody take no tap), and Android back closing the sheet before
    /// the card or the chat under it. The sheet itself: ReportSheetTests; the results and the room seats: ReportEntryTests.
    /// </summary>
    public sealed class ReportPlacesTests
    {
        SocialTestKit kit;
        GameObject host;
        VisualElement root;
        SocialDialogs dialogs;
        SocialLobby social;
        FakeReportLink reports;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            // a live panel (the scene's document): a tap on a chat line is ui.gd's on_tap, pointer events on a panel
            host = new GameObject("SceneEntry");
            VisualElement doc = UiRoot.Create(host.transform, kit.Fonts).rootVisualElement;
            root = new VisualElement { name = "LobbyUi" };
            UiKit.FullRect(root);
            doc.Add(root);
            dialogs = new SocialDialogs(root);
            social = new SocialLobby(kit.Game, kit.Link, dialogs, kit.Env.Env);
            social.Ready();
            ReportHooks.ResetForTests();
            reports = new FakeReportLink { MyId = kit.Link.MyId };
            ReportHooks.Link = reports;
        }

        [TearDown]
        public void Drop()
        {
            ReportHooks.ResetForTests();
            SocialHooks.Detach(social);
            social.Exit();
            Object.DestroyImmediate(host);
            kit.Dispose();
        }

        static string Id(string seed) => SocialTestKit.Id(seed);

        long Now => kit.Env.Now;

        T InPlayer<T>(string name) where T : VisualElement => social.Profile.PlayerBox?.Q<T>(name);

        T InChat<T>(string name) where T : VisualElement => dialogs.Modal?.Q<T>(name);

        static void Tap(UiButton b, string what)
        {
            Assert.That(b, Is.Not.Null, what);
            Assert.That(b.Disabled, Is.False, what + " can be tapped");
            b.EmitPressed();
        }

        static List<object> Msg(long ts, bool mine, string text) => new List<object> { ts, mine, text };

        static List<object> GroupMsg(long ts, bool mine, string who, string text, string from) =>
            new List<object> { ts, mine, who, text, from };

        /// <summary>A finger's tap on `e` (down and up 2 px apart) as the panel delivers it: ui.gd on_tap's wiring.</summary>
        static void FingerTap(VisualElement e)
        {
            Assert.That(e, Is.Not.Null);
            Assert.That(e.panel, Is.Not.Null, "on the document's panel");
            var at = new Vector2(40f, 30f);         // (the event goes to `e`: where only counts for how far the finger moved)
            Send(e, PointerDownEvent.GetPooled(Finger(at, TouchPhase.Began), EventModifiers.None));
            Send(e, PointerUpEvent.GetPooled(Finger(at + new Vector2(2f, 0f), TouchPhase.Ended), EventModifiers.None));
        }

        static Touch Finger(Vector2 at, TouchPhase phase) =>
            new Touch { fingerId = 0, position = at, phase = phase, tapCount = 1, pressure = 1f, maximumPossiblePressure = 1f };

        static void Send(VisualElement e, EventBase ev)
        {
            using (ev)
            {
                ev.target = e;
                e.SendEvent(ev);
            }
        }

        /// <summary>The conversation's row named `name` (ChatTheirs_n, ChatMine_n).</summary>
        VisualElement Row(string name) => social.Chat.List?.Q<VisualElement>(name);

        // ---------------------------------------------------------------- a player card

        [Test]
        public void APlayerCardHasReport_TheSheetGoesOverTheCard_AndBackClosesItFirst()
        {
            string y = Id("player-y");
            kit.Link.Online(y, "YURI");
            kit.Link.Card(y, "YURI", Now - 50, 7);
            social.Profile.OpenPlayer(y);
            UiButton report = InPlayer<UiButton>("PlayerReport");
            Assert.That(report, Is.Not.Null, "REPORT on another player's card");
            Assert.That(report.text, Is.EqualTo(ReportRules.REPORT));
            Assert.That(report.parent, Is.SameAs(InPlayer<UiButton>("PlayerCopy").parent), "in the PLAYER ID row, after COPY");
            VisualElement card = dialogs.Modal;
            Tap(report, "REPORT");
            ReportSheet sheet = ReportHooks.Current;
            Assert.That(sheet, Is.Not.Null, "the REPORT sheet");
            Assert.That(sheet.parent, Is.SameAs(card), "over the card");
            Assert.That(sheet.TitleLabel.text, Is.EqualTo("REPORT YURI"));
            Assert.That(sheet.Target.Id, Is.EqualTo(y));
            Assert.That(sheet.Target.Ctx, Is.EqualTo(ReportRules.CTX_CARD));
            Assert.That(sheet.Target.CtxT, Is.EqualTo(0L), "a card names no match: the server takes the day");
            Assert.That(sheet.Target.Lines, Is.Empty);
            dialogs.Back();
            Assert.That(sheet.IsClosed, Is.True, "Android back: the sheet first");
            Assert.That(ReportHooks.Current, Is.Null);
            Assert.That(social.Profile.PlayerBox, Is.Not.Null, "the card stays");
            dialogs.Back();
            Assert.That(social.Profile.PlayerBox, Is.Null, "then the card goes");
        }

        [Test]
        public void AReportFromACardIsSentOnceWithItsReasonAndTheCardsPlace()
        {
            string y = Id("player-y");
            kit.Link.Card(y, "YURI", Now - 50, 7);
            social.Profile.OpenPlayer(y);
            Tap(InPlayer<UiButton>("PlayerReport"), "REPORT");
            ReportSheet sheet = ReportHooks.Current;
            Tap(sheet.Q<UiButton>("ReportReason_name"), "OFFENSIVE NAME");
            Tap(sheet.SendButton, "SEND");
            Assert.That(reports.Sent.Count, Is.EqualTo(1), "one report, through the link (ServerApi.SendReport in the game)");
            Assert.That(reports.Sent[0].t.Id, Is.EqualTo(y));
            Assert.That(reports.Sent[0].t.Ctx, Is.EqualTo(ReportRules.CTX_CARD));
            Assert.That(reports.Sent[0].reason, Is.EqualTo("name"));
        }

        [Test]
        public void ABlockedPlayersCardStillHasReport_ThisPhonesOwnCardHasNone()
        {
            string y = Id("player-y");
            kit.Game.Block(y, "YURI");
            social.Profile.OpenPlayer(y);
            Assert.That(InPlayer<UiButton>("PlayerBlock").text, Is.EqualTo("UNBLOCK"));
            Assert.That(InPlayer<UiButton>("PlayerReport"), Is.Not.Null, "a blocked player can still be reported");
            dialogs.Back();
            social.Profile.OpenPlayer(kit.Link.MyId);
            Assert.That(social.Profile.PlayerBox, Is.Not.Null);
            Assert.That(InPlayer<UiButton>("PlayerReport"), Is.Null, "never yourself");
        }

        [Test]
        public void AFriendsCardHasChatAndReport_AnUnknownNameIsAPlayer()
        {
            string f = Id("friend-f");
            kit.Link.Online(f, "FINN");
            kit.Link.Card(f, "FINN", Now - 50, 7);
            kit.Game.AddFriend(f, "FINN");
            social.Profile.OpenPlayer(f, "friends");
            Assert.That(InPlayer<UiButton>("PlayerReport"), Is.Not.Null, "friends too");
            dialogs.Back();
            string z = Id("nobody-known");
            social.Profile.OpenPlayer(z);
            Tap(InPlayer<UiButton>("PlayerReport"), "REPORT");
            Assert.That(ReportHooks.Current.Target.Name, Is.EqualTo(""), "no name this phone knows");
            Assert.That(ReportHooks.Current.TitleLabel.text, Is.EqualTo("REPORT " + ReportRules.A_PLAYER));
        }

        [Test]
        public void ACardFromAHistoryRowReportsThatMatch_EvenAfterABlockAndUnblock()
        {
            string y = Id("player-y");
            long t = Now - 120;
            kit.Game.Profile["history"] = new List<object>
            {
                new GDict
                {
                    ["result"] = "won", ["mode"] = "lonewolf", ["enemy"] = "YURI", ["id"] = y, ["score"] = 5L, ["enemy_score"] = 3L,
                    ["kills"] = 7L, ["damage"] = 1250L, ["headshots"] = 2L, ["t"] = t,
                },
            };
            social.Profile.Open("history");
            Tap(root.Q<UiButton>("HistoryRow_0"), "YURI's row");
            Tap(root.Q<UiButton>("MatchPlayer"), "PLAYER CARD, beside the list");
            Assert.That(social.Profile.PlayerId, Is.EqualTo(y));
            Tap(InPlayer<UiButton>("PlayerReport"), "REPORT");
            ReportSheet sheet = ReportHooks.Current;
            Assert.That(sheet.Target.Ctx, Is.EqualTo(ReportRules.CTX_HISTORY));
            Assert.That(sheet.Target.CtxT, Is.EqualTo(t * 1000), "the match's time (unix ms)");
            Assert.That(sheet.Target.Name, Is.EqualTo("YURI"), "the name HISTORY knows them by");
            sheet.Close();
            // BLOCK and UNBLOCK open the card again: it still came from that row
            Tap(InPlayer<UiButton>("PlayerBlock"), "BLOCK");
            Tap(ModalButton("BLOCK"), "BLOCK (asked)");
            Tap(InPlayer<UiButton>("PlayerBlock"), "UNBLOCK");
            Tap(ModalButton("UNBLOCK"), "UNBLOCK (asked)");
            Tap(InPlayer<UiButton>("PlayerReport"), "REPORT again");
            Assert.That(ReportHooks.Current.Target.Ctx, Is.EqualTo(ReportRules.CTX_HISTORY));
            Assert.That(ReportHooks.Current.Target.CtxT, Is.EqualTo(t * 1000));
            ReportHooks.Current.Close();
            dialogs.Back();
            // a card opened elsewhere names no match
            social.Profile.OpenPlayer(y);
            Tap(InPlayer<UiButton>("PlayerReport"), "REPORT from elsewhere");
            Assert.That(ReportHooks.Current.Target.Ctx, Is.EqualTo(ReportRules.CTX_CARD));
        }

        /// <summary>The open popup's button that reads `text` (null: none).</summary>
        UiButton ModalButton(string text)
        {
            UiButton found = null;
            dialogs.Modal?.Query<UiButton>().ForEach(b =>
            {
                if (found == null && b.text == text)
                    found = b;
            });
            return found;
        }

        // ---------------------------------------------------------------- the chat

        [Test]
        public void AFriendsChatHasReportBesideTheirName_WithTheirLines_AndBackClosesTheSheetFirst()
        {
            string ann = Id("ann");
            kit.Game.AddFriend(ann, "ANN");
            kit.Link.Keys[ann] = "PUBLIC KEY";
            kit.Link.Chats[ann] = new List<object>
            {
                Msg(Now - 300, false, "hi"), Msg(Now - 200, true, "hello"), Msg(Now - 100, false, "you are trash"),
            };
            social.Chat.Open(ann, "ANN", "");
            UiButton report = InChat<UiButton>("ChatReport");
            Assert.That(report, Is.Not.Null, "REPORT in the conversation's head");
            Assert.That(report.parent, Is.SameAs(InChat<Label>("ChatWith").parent), "beside their name");
            Tap(report, "REPORT");
            ReportSheet sheet = ReportHooks.Current;
            Assert.That(sheet, Is.Not.Null);
            Assert.That(sheet.parent, Is.SameAs(dialogs.Modal), "over the chat");
            Assert.That(sheet.Target.Id, Is.EqualTo(ann));
            Assert.That(sheet.Target.Name, Is.EqualTo("ANN"));
            Assert.That(sheet.Target.Ctx, Is.EqualTo(ReportRules.CTX_CHAT));
            Assert.That(sheet.Target.Lines, Is.EqualTo(new[] { "hi", "you are trash" }), "their lines, oldest first, never ours");
            Assert.That(sheet.Target.CtxT, Is.EqualTo((Now - 100) * 1000), "the time of their last line");
            Assert.That(sheet.LinesBox, Is.Not.Null, "the sheet shows the lines it will send");
            dialogs.Back();
            Assert.That(sheet.IsClosed, Is.True, "Android back: the sheet first");
            Assert.That(social.Chat.IsOpen, Is.True, "the chat stays");
            dialogs.Back();
            Assert.That(social.Chat.IsOpen, Is.False, "then the chat goes");
        }

        [Test]
        public void ATapOnAFriendsLineReportsThem_WithTheirLinesUpToThatLine_OurOwnLinesTakeNoTap()
        {
            string ann = Id("ann");
            kit.Game.AddFriend(ann, "ANN");
            kit.Link.Keys[ann] = "PUBLIC KEY";
            kit.Link.Chats[ann] = new List<object>
            {
                Msg(Now - 300, false, "one"), Msg(Now - 250, true, "mine"), Msg(Now - 200, false, "two"), Msg(Now - 100, false, "three"),
            };
            social.Chat.Open(ann, "ANN", "");
            Assert.That(UiLayout.GetMeta(Row("ChatTheirs_0"), "report"), Is.EqualTo(ann));
            Assert.That(UiLayout.GetMeta(Row("ChatMine_1"), "report"), Is.Null, "this phone's own line");
            FingerTap(Row("ChatTheirs_2"));
            ReportSheet sheet = ReportHooks.Current;
            Assert.That(sheet, Is.Not.Null, "a tap on their line");
            Assert.That(sheet.Target.Ctx, Is.EqualTo(ReportRules.CTX_CHAT));
            Assert.That(sheet.Target.Lines, Is.EqualTo(new[] { "one", "two" }), "up to the line tapped, not the later ones");
            Assert.That(sheet.Target.CtxT, Is.EqualTo((Now - 200) * 1000));
            sheet.Close();
            FingerTap(Row("ChatMine_1"));
            Assert.That(ReportHooks.Current, Is.Null, "no sheet for our own line");
        }

        [Test]
        public void ATapOnAnotherPlayersLineInTheTeamChannelReportsItsSender_WithOnlyTheirLines()
        {
            string bob = Id("bob"), cat = Id("cat"), me = kit.Link.MyId;
            kit.Link.SetGroup("g7", (me, "NEO WOLF 7"), (bob, "BOB"), (cat, "CAT"));
            kit.Link.GroupChats["g7"] = new List<object>
            {
                GroupMsg(Now - 500, false, "BOB", "b1", bob),
                GroupMsg(Now - 400, true, "NEO WOLF 7", "mine", me),
                GroupMsg(Now - 300, false, "CAT", "c1", cat),
                GroupMsg(Now - 200, false, "BOB", "b2", bob),
                new List<object> { Now - 150, false, "OLD", "an old line" },        // (no sender id: nobody to report)
                GroupMsg(Now - 100, false, "BOB", "b3", bob),
            };
            social.Chat.OpenGroup();
            Assert.That(social.Chat.IsGroup(), Is.True);
            Assert.That(InChat<UiButton>("ChatReport"), Is.Null, "the channel has no one player to report in its head");
            Assert.That(UiLayout.GetMeta(Row("ChatTheirs_2"), "report"), Is.EqualTo(cat));
            Assert.That(UiLayout.GetMeta(Row("ChatTheirs_4"), "report"), Is.Null, "a line that names nobody");
            FingerTap(Row("ChatTheirs_3"));
            ReportSheet sheet = ReportHooks.Current;
            Assert.That(sheet, Is.Not.Null);
            Assert.That(sheet.Target.Id, Is.EqualTo(bob));
            Assert.That(sheet.Target.Name, Is.EqualTo("BOB"));
            Assert.That(sheet.Target.Lines, Is.EqualTo(new[] { "b1", "b2" }), "BOB's lines up to the one tapped: not CAT's, not ours");
            Assert.That(sheet.Target.CtxT, Is.EqualTo((Now - 200) * 1000));
            Tap(sheet.Q<UiButton>("ReportReason_abuse_chat"), "ABUSIVE CHAT");
            Tap(sheet.SendButton, "SEND");
            Assert.That(reports.Sent.Count, Is.EqualTo(1));
            Assert.That(reports.Sent[0].t.Lines, Is.EqualTo(new[] { "b1", "b2" }), "the lines go with the report");
        }

        [Test]
        public void TheLastLinesOnlyGo_AndAPlayerWhoIsNoPlayerTakesNoTap()
        {
            string ann = Id("ann");
            kit.Game.AddFriend(ann, "ANN");
            kit.Link.Keys[ann] = "PUBLIC KEY";
            var msgs = new List<object>();
            for (int i = 0; i < 8; i++)
                msgs.Add(Msg(Now - 100 + i, false, "line " + i));
            kit.Link.Chats[ann] = msgs;
            social.Chat.Open(ann, "ANN", "");
            ReportSheet sheet = social.Chat.Report(ann, "ANN");
            Assert.That(sheet.Target.Lines.Count, Is.EqualTo(8), "the chat hands over every line of theirs");
            Assert.That(ReportRules.LinesOf(sheet.Target), Is.EqualTo(new[] { "line 3", "line 4", "line 5", "line 6", "line 7" }),
                "the sheet sends the newest LINES_MAX");
            sheet.Close();
            Assert.That(social.Chat.Report(kit.Link.MyId, "ME"), Is.Null, "never yourself");
            Assert.That(ReportHooks.Current, Is.Null);
        }
    }

    /// <summary>
    /// Lane sp-zones: the game's own link under the REPORT sheet (GameReportLink, no fake link set). ALSO BLOCK is the
    /// card's BLOCK (lobby_profile.gd _block): what goes on with the player online ends first (Cloud.DropPlayer: here
    /// their seat in the custom room this phone hosts, freed with RoomChanged while the profile does not block them
    /// yet), then the profile blocks them (GameState.Block). With no Cloud made yet, only the profile's block.
    /// </summary>
    public sealed class GameReportLinkTests
    {
        const string THEM = ReportSheetTests.THEM;
        const string ME = ReportSheetTests.ME;

        UiFonts fonts;
        GameState game;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            var log = new FakeLog();
            var clock = new FakeClock { Ms = 1000 };
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            Services.Register<GameState>(game);
            ReportHooks.ResetForTests();
        }

        [TearDown]
        public void DropTheServices()
        {
            ReportHooks.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        /// <summary>The game's Cloud as NetHost.CloudService registers it (as Cloud and as ICloudLink), offline.</summary>
        static Cloud GameCloud()
        {
            var cloud = new Cloud(null, null, null, null, null, null) { MyId = ME };
            Services.Register(cloud);
            Services.Register<ICloudLink>(cloud);
            return cloud;
        }

        /// <summary>The sheet for THEM over the game's own link, ALSO BLOCK ticked, a reason picked and SENT (no server
        /// registered: the answer is the network's line at once).</summary>
        static ReportSheet SendWithTheBlockTicked()
        {
            Assert.That(ReportHooks.LinkNow(), Is.InstanceOf<GameReportLink>(), "the game's own link");
            ReportSheet sheet = ReportHooks.Open(new ReportTarget { Id = THEM, Name = "Ravi_07", Ctx = ReportRules.CTX_ROOM },
                new VisualElement());
            Assert.That(sheet, Is.Not.Null);
            Assert.That(sheet.BlockTick, Is.Not.Null, "ALSO BLOCK for a player not blocked yet");
            sheet.BlockTick.EmitPressed();
            sheet.Pick("name");
            sheet.SendButton.EmitPressed();
            Assert.That(sheet.Sent, Is.True);
            return sheet;
        }

        [Test]
        public void AlsoBlockFreesTheirSeatInTheRoomThisPhoneHostsBeforeTheProfileBlocksThem()
        {
            Cloud cloud = GameCloud();
            cloud.RoomGuest = new GDict { { "id", THEM }, { "name", "Ravi_07" } };
            int changed = 0;
            bool blockedFirst = false;
            cloud.RoomChanged += () =>
            {
                changed++;
                blockedFirst |= game.IsBlocked(THEM);
            };
            SendWithTheBlockTicked();
            Assert.That(cloud.RoomGuest.IsEmpty(), Is.True, "their seat in this phone's room is free (Cloud.DropPlayer)");
            Assert.That(changed, Is.EqualTo(1), "the room's screens told once (RoomChanged)");
            Assert.That(blockedFirst, Is.False, "the online part first, as the card's BLOCK");
            Assert.That(game.IsBlocked(THEM), Is.True, "then the profile's block");
            Assert.That(ReportHooks.LinkNow().IsBlocked(THEM), Is.True);
        }

        [Test]
        public void AlsoBlockLeavesAnotherPlayersSeat()
        {
            Cloud cloud = GameCloud();
            string other = new string('c', 32);
            cloud.RoomGuest = new GDict { { "id", other }, { "name", "ANN" } };
            int changed = 0;
            cloud.RoomChanged += () => changed++;
            SendWithTheBlockTicked();
            Assert.That(GV.Str(cloud.RoomGuest.Get("id", "")), Is.EqualTo(other), "another player keeps their seat");
            Assert.That(changed, Is.EqualTo(0));
            Assert.That(game.IsBlocked(THEM), Is.True);
            Assert.That(game.IsBlocked(other), Is.False);
        }

        [Test]
        public void WithNoCloudYetAlsoBlockIsTheProfilesBlockAlone()
        {
            Assert.That(Services.TryGet<Cloud>(out _), Is.False);
            SendWithTheBlockTicked();
            Assert.That(game.IsBlocked(THEM), Is.True);
        }
    }
}
