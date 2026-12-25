using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The lobby's rules (LobbyRules: scripts/lobby.gd, lobby_dialogs.gd, lobby_coins.gd, lobby_search.gd and
    /// team_arena.gd's offline_match on main, 041233d) against the Godot code's own answers: what START does for each
    /// mode, team type and group (start_route) and why it is dimmed (start_gate), the mode card's line, the TEAM box's
    /// types and tiles, the notice line's order, the search tab's words, FILL EMPTY PLACES, the hero's drag turn and
    /// the TRAINING GROUND DUO / SQUAD roster.
    /// </summary>
    public class LobbyRulesTests
    {
        [Test]
        public void StartPlaysTheModeCardsChoiceAsStartRoute()
        {
            Assert.That(LobbyRules.StartRoute("training", 1), Is.EqualTo("training"), "the 1 vs 1 against the bot");
            Assert.That(LobbyRules.StartRoute("training", 2), Is.EqualTo("training_team"), "DUO against bots on this phone");
            Assert.That(LobbyRules.StartRoute("training", 4), Is.EqualTo("training_team"), "SQUAD against bots on this phone");
            Assert.That(LobbyRules.StartRoute("training", 1, true, 0, true), Is.EqualTo("training"), "DUEL is LONE WOLF's only");
            Assert.That(LobbyRules.StartRoute("lonewolf", 1), Is.EqualTo("quick"), "SOLO: QUICK MATCH");
            Assert.That(LobbyRules.StartRoute("lonewolf", 1, true, 1), Is.EqualTo("quick"));
            Assert.That(LobbyRules.StartRoute("lonewolf", 1, true, 2), Is.EqualTo("solo_group"));
            Assert.That(LobbyRules.StartRoute("lonewolf", 1, true, 0, true), Is.EqualTo("duel_invite"));
            Assert.That(LobbyRules.StartRoute("lonewolf", 1, true, 1, true), Is.EqualTo("duel_invite"));
            Assert.That(LobbyRules.StartRoute("lonewolf", 1, true, 2, true), Is.EqualTo("duel"));
            Assert.That(LobbyRules.StartRoute("lonewolf", 1, true, 3, true), Is.EqualTo("duel_group"));
            Assert.That(LobbyRules.StartRoute("lonewolf", 2), Is.EqualTo("team_search"));
            Assert.That(LobbyRules.StartRoute("lonewolf", 4, true, 4), Is.EqualTo("team_search"));
            Assert.That(LobbyRules.StartRoute("lonewolf", 2, false), Is.EqualTo("team_later"), "online teams off");
            Assert.That(GameState.TEAMS_ONLINE, Is.True, "game.gd TEAMS_ONLINE");
            foreach (var r in new[] { "quick", "duel", "duel_invite", "team_search" })
                Assert.That(LobbyRules.IsOnlineRoute(r), Is.True, r);
            foreach (var r in new[] { "training", "training_team", "solo_group", "duel_group", "team_later", "", null })
                Assert.That(LobbyRules.IsOnlineRoute(r), Is.False, r ?? "null");
        }

        [Test]
        public void ADimmedStartSaysWhy()
        {
            Assert.That(LobbyRules.StartGate("lonewolf", 1, 0, true), Is.EqualTo("INVITE A FRIEND TO DUEL"));
            Assert.That(LobbyRules.StartGate("lonewolf", 1, 3, true), Is.EqualTo("DUEL IS FOR TWO"));
            Assert.That(LobbyRules.StartGate("lonewolf", 1, 2, false), Is.EqualTo("LEAVE TEAM FOR SOLO"));
            Assert.That(LobbyRules.StartGate("lonewolf", 1, 0, false), Is.EqualTo(""));
            Assert.That(LobbyRules.StartGate("lonewolf", 1, 2, true), Is.EqualTo(""));
            Assert.That(LobbyRules.StartGate("lonewolf", 4, 3, false), Is.EqualTo(""));
            Assert.That(LobbyRules.StartGate("training", 2, 0, false), Is.EqualTo(""));
            Assert.That(LobbyRules.GATE_REASONS.Count, Is.EqualTo(3));
            Assert.That(LobbyRules.StartGateText(true, false, "ALPHA"), Is.EqualTo("WAITING FOR ALPHA TO START"));
            Assert.That(LobbyRules.StartGateText(true, false, ""), Is.EqualTo("WAITING FOR THE LEADER TO START"));
            Assert.That(LobbyRules.StartGateText(true, true, "ALPHA"), Is.EqualTo(""), "the leader's own START");
            Assert.That(LobbyRules.StartGateText(false, false, "ALPHA"), Is.EqualTo(""), "a solo's");
            Assert.That(LobbyRules.MODE_CARD_DIM, Is.EqualTo(0.45f));
        }

        [Test]
        public void StartsNoticesSayWhatToDo()
        {
            Assert.That(LobbyRules.DuelGroupText(3), Is.EqualTo("A DUEL is for two, and your team has 3. Pick DUO or SQUAD, or keep one friend."));
            Assert.That(LobbyRules.SOLO_GROUP_TEXT, Does.StartWith("SOLO is played alone."));
            Assert.That(LobbyRules.TEAM_LATER_TITLE, Is.EqualTo("ONLINE DUO / SQUAD"));
            Assert.That(LobbyRules.CANCEL_SEARCH_FIRST, Is.EqualTo("CANCEL THE SEARCH FIRST"));
            Assert.That(LobbyRules.QUIT_TEXT, Is.EqualTo("Your name, outfits, settings and progress stay saved on this phone."));
            Assert.That(Lobby.OnlineTitle("quick", 1), Is.EqualTo("LONE WOLF SOLO"));
            Assert.That(Lobby.OnlineTitle("team_search", 2), Is.EqualTo("LONE WOLF DUO"));
            Assert.That(Lobby.OnlineTitle("team_search", 4), Is.EqualTo("LONE WOLF SQUAD"));
            Assert.That(Lobby.OnlineTitle("team_search", 3), Is.EqualTo("LONE WOLF DUO"), "start_group's word for another size");
            Assert.That(Lobby.OnlineTitle("quick", 3), Is.EqualTo("LONE WOLF SOLO"));
            Assert.That(Lobby.OnlineTitle("duel", 1), Is.EqualTo("DUEL"));
            Assert.That(Lobby.OnlineTitle("duel_invite", 1), Is.EqualTo("DUEL"));
            Assert.That(Lobby.FriendsTitle("friends"), Is.EqualTo("FRIENDS"));
            Assert.That(Lobby.FriendsTitle("rooms"), Is.EqualTo("CUSTOM ROOM"));
            Assert.That(Lobby.FriendsTitle("local"), Is.EqualTo("PLAY WITHOUT INTERNET"));
        }

        [Test]
        public void FillEmptyPlacesIsNeededForAGroupSmallerThanATeam()
        {
            Assert.That(LobbyRules.FillNeeded(2, 1), Is.True, "a solo's DUO");
            Assert.That(LobbyRules.FillNeeded(2, 2), Is.False, "a DUO pair only searches for opponents");
            Assert.That(LobbyRules.FillNeeded(2, 4), Is.False, "a DUO group of 4 plays 2 VS 2 among itself");
            Assert.That(LobbyRules.FillNeeded(4, 2), Is.True);
            Assert.That(LobbyRules.FillNeeded(4, 3), Is.True);
            Assert.That(LobbyRules.FillNeeded(4, 4), Is.False);
            var (title, text) = LobbyRules.FillOffNotice(4);
            Assert.That(title, Is.EqualTo("LONE WOLF SQUAD"));
            Assert.That(text, Does.StartWith("Only a whole team starts: 4 players in SQUAD."));
            Assert.That(LobbyRules.FillOffNotice(2).title, Is.EqualTo("LONE WOLF DUO"));
        }

        [Test]
        public void TheModeCardsLineIsTheArenaAndTheBotsLevel()
        {
            Assert.That(LobbyRules.ModeLine("training", 1), Is.EqualTo("Cargo Cage  ·  Bot: Normal"));
            Assert.That(LobbyRules.ModeLine("training", 0), Is.EqualTo("Cargo Cage  ·  Bot: Easy"));
            Assert.That(LobbyRules.ModeLine("training", 2), Is.EqualTo("Cargo Cage  ·  Bot: Hard"));
            Assert.That(LobbyRules.ModeLine("training", 9), Is.EqualTo("Cargo Cage  ·  Bot: Hard"), "clamped");
            Assert.That(LobbyRules.ModeLine("training", -3), Is.EqualTo("Cargo Cage  ·  Bot: Easy"), "clamped");
            Assert.That(LobbyRules.ModeLine("lonewolf", 1), Is.EqualTo("Cargo Cage"));
            Assert.That(LobbyRules.Capitalize("NORMAL"), Is.EqualTo("Normal"));
            Assert.That(LobbyRules.Difficulty(null), Is.EqualTo(1));
            Assert.That(LobbyRules.MODE_ORDER, Is.EqualTo(new[] { "lonewolf", "training" }), "LONE WOLF first");
            // not as Godot (OWNER CHANGE 15 Dec): PLAY WITHOUT INTERNET hidden behind LAN_SHOWN
            Assert.That(LobbyRules.LAN_SHOWN, Is.False, "hidden until the LAN lane's U3 turns it on");
            Assert.That(Ways(LobbyRules.MODE_WAYS), Is.EqualTo(new[] { "rooms CUSTOM ROOM", "training " + "TRAINING", "help HOW TO PLAY" }), "under the four rows PLAY plays");
            Assert.That(Ways(LobbyRules.ModeWays(false)), Is.EqualTo(new[] { "rooms CUSTOM ROOM", "training " + "TRAINING", "help HOW TO PLAY" }));
            Assert.That(Ways(LobbyRules.ModeWays(true)), Is.EqualTo(new[] { "rooms CUSTOM ROOM", "local PLAY WITHOUT INTERNET", "training " + "TRAINING", "help HOW TO PLAY" }),
                "turned on: Godot's row, in its order");
            Assert.That(LobbyRules.ModeWays(true)[1].icon, Is.EqualTo("v_online"));
        }

        /// The mode page's list has the big map and the counter between the modes; they are picked like a mode, and the setting `mode`, which
        /// online play reads, never holds one.
        [Test]
        public void TheModePagesListHasTheBigMapAndTheCounterToo()
        {
            Assert.That(LobbyRules.PAGE_MODES, Is.EqualTo(new[] { "lonewolf", "bay", "counter", "training" }));
            foreach (string m in LobbyRules.PAGE_MODES)
            {
                Assert.That(LobbyRules.IsWay(m), Is.EqualTo(!LobbyRules.MODE_ORDER.Contains(m)), m);
                Assert.That(GameState.MODE_NAMES.ContainsKey(m), Is.EqualTo(!LobbyRules.IsWay(m)), m);
            }
            Assert.That(LobbyRules.IsWay(null) || LobbyRules.IsWay(""), Is.False);
            Assert.That((LobbyRules.PickName("lonewolf"), LobbyRules.PickName("bay"), LobbyRules.PickName("counter"), LobbyRules.PickName("training")),
                Is.EqualTo((GameState.MODE_NAMES["lonewolf"], "MONSOON BAY", "GUN COUNTER", GameState.MODE_NAMES["training"])));
            Assert.That(LobbyRules.PickName("nobody knows"), Is.EqualTo(GameState.MODE_NAMES[GameState.DEFAULT_MODE]));
            Assert.That((LobbyRules.HasLevel("lonewolf"), LobbyRules.HasLevel("bay"), LobbyRules.HasLevel("counter"), LobbyRules.HasLevel("training")),
                Is.EqualTo((false, true, true, true)), "where bots play one picks how good they are");
            Assert.That((LobbyRules.HasHalls("lonewolf"), LobbyRules.HasHalls("bay"), LobbyRules.HasHalls("counter"), LobbyRules.HasHalls("training")),
                Is.EqualTo((false, false, true, true)), "and where it is played in a hall on this phone, which one");
            Assert.That(LobbyRules.ModeLine("bay", 0, "Coach Shed"), Is.EqualTo("20 players  ·  Bot: Easy"));
            Assert.That(LobbyRules.ModeLine("counter", 2, "Coach Shed"), Is.EqualTo("Coach Shed  ·  Bot: Hard"));
            Assert.That(LobbyRules.Picked(null), Is.EqualTo(GameState.DEFAULT_MODE));
            Assert.That(LobbyRules.PickType(null, "bay"), Is.EqualTo("solo"));
            Assert.That(LobbyRules.PickType(null, "counter"), Is.EqualTo("squad"));
        }

        [Test]
        public void TheLobbysFootIsABarAtTheLowerRight()
        {
            // (parts of the screen: 62 to 98 % of its width, 84 to 96 % of a canvas 720 high)
            Assert.That(LobbyRules.FOOT_LEFT, Is.EqualTo(0.62f));
            Assert.That(LobbyRules.FOOT_RIGHT, Is.EqualTo(0.98f));
            Assert.That((720f - LobbyRules.FOOT_GAP - LobbyRules.FOOT_H) / 720f, Is.EqualTo(0.84f).Within(0.002f));
            Assert.That((720f - LobbyRules.FOOT_GAP) / 720f, Is.EqualTo(0.96f).Within(0.002f));
            Assert.That(LobbyRules.FOOT_MODE, Is.InRange(0.5f, 0.6f), "the mode's half and PLAY's");
            Assert.That(LobbyRules.PLAY, Is.EqualTo("PLAY"));
        }

        [Test]
        public void TheModePageSaysWhoPlaysAndHowManyRounds()
        {
            Assert.That(LobbyRules.ModeHint("lonewolf"), Is.EqualTo("Real players online"));
            Assert.That(LobbyRules.ModeHint("training"), Is.EqualTo("Bots, works without internet"));
            Assert.That(LobbyRules.ModeHint("bay"), Is.EqualTo("20 players, 9 minutes, bots"));
            Assert.That(LobbyRules.ModeHint("counter"), Is.EqualTo("4 vs 4, buy guns each round, bots"));
            Assert.That(LobbyRules.ModeFacts("bay", "solo", 5), Is.EqualTo("20 PLAYERS  ·  BOTS  ·  9 MINUTES"));
            Assert.That((LobbyRules.ModeHint("bay", true), LobbyRules.ModeFacts("bay", "solo", 5, true)),
                Is.EqualTo(("Up to 20 real players, 9 minutes", "UP TO 20 PLAYERS  ·  ONLINE  ·  9 MINUTES")), "while real players are looked for there");
            Assert.That((LobbyRules.ModeLine("bay", 0, "Coach Shed", true), LobbyRules.TypeSides("solo", "bay", true), LobbyRules.HasLevel("bay", true)),
                Is.EqualTo(("Up to 20 players  ·  Online", "1 VS ALL", false)));
            Assert.That((LobbyRules.ModeHint("counter", true), LobbyRules.ModeLine("counter", 2, "Coach Shed", true), LobbyRules.HasLevel("counter", true)),
                Is.EqualTo((LobbyRules.ModeHint("counter"), LobbyRules.ModeLine("counter", 2, "Coach Shed"), true)), "it opens the big map and nothing else");
            Assert.That(LobbyRules.ModeFacts("counter", "squad", 5), Is.EqualTo("4 VS 4  ·  BOTS  ·  FIRST TO 4"), "the counter's own number of rounds");
            Assert.That((Core.Rules.Bay.BayTown.MEN, Core.Rules.Shop.ShopRules.ROUNDS), Is.EqualTo((20, 4)), "as the words say");
            Assert.That(LobbyRules.ModeFacts("lonewolf", "solo", 5), Is.EqualTo("1 VS 1  ·  ONLINE  ·  FIRST TO 5"));
            Assert.That(LobbyRules.ModeFacts("lonewolf", "duo", 4), Is.EqualTo("2 VS 2  ·  ONLINE  ·  FIRST TO 4"));
            Assert.That(LobbyRules.ModeFacts("lonewolf", "squad", 4), Is.EqualTo("4 VS 4  ·  ONLINE  ·  FIRST TO 4"));
            Assert.That(LobbyRules.ModeFacts("lonewolf", "duel", 5), Is.EqualTo("1 VS 1  ·  A FRIEND  ·  FIRST TO 5"));
            Assert.That(LobbyRules.ModeFacts("training", "solo", 5), Is.EqualTo("1 VS 1  ·  BOTS  ·  FIRST TO 5"));
            Assert.That(LobbyRules.ModeFacts("training", "squad", 4), Is.EqualTo("4 VS 4  ·  BOTS  ·  FIRST TO 4"));
            Assert.That(LobbyRules.ENTRY_SHOWN, Is.False, "FREE and PAID have their place, not shown yet");
        }

        static List<string> Ways(IEnumerable<(string kind, string text, string icon)> ways)
        {
            var list = new List<string>();
            foreach (var w in ways)
                list.Add(w.kind + " " + w.text);
            return list;
        }

        [Test]
        public void TheTeamBoxOffersTheModesTypes()
        {
            Assert.That(LobbyRules.BoxTypes("lonewolf"), Is.EqualTo(new[] { "solo", "duo", "squad", "duel" }));
            Assert.That(LobbyRules.BoxTypes("training"), Is.EqualTo(new[] { "solo", "duo", "squad" }));
            Assert.That(LobbyRules.BoxTypes("bay"), Is.EqualTo(new[] { "solo" }), "one tile, and no other to pick");
            Assert.That(LobbyRules.BoxTypes("counter"), Is.EqualTo(new[] { "squad" }));
            Assert.That((LobbyRules.TypeSides("solo", "bay"), LobbyRules.TypeSides("squad", "counter"), LobbyRules.TypeSides("solo", "training")),
                Is.EqualTo(("1 VS 19", "4 VS 4", "1 VS 1")));
            Assert.That(LobbyRules.TileNode("solo"), Is.EqualTo("SizeTile_1"));
            Assert.That(LobbyRules.TileNode("duo"), Is.EqualTo("SizeTile_2"));
            Assert.That(LobbyRules.TileNode("squad"), Is.EqualTo("SizeTile_4"));
            Assert.That(LobbyRules.TileNode("duel"), Is.EqualTo("SizeTile_duel"));
            Assert.That((LobbyRules.TypeSides("solo"), LobbyRules.TypeSides("duo"), LobbyRules.TypeSides("squad"), LobbyRules.TypeSides("duel")),
                Is.EqualTo(("1 VS 1", "2 VS 2", "4 VS 4", "WITH A FRIEND")), "the small line on each tile: one sees that a DUEL needs a friend");
            Assert.That(LobbyRules.TypeName("duo"), Is.EqualTo("DUO"));
            Assert.That(LobbyRules.TypeName("nonsense"), Is.EqualTo("SOLO"));
            Assert.That(LobbyRules.SizeBoxAllowed(false, false), Is.True);
            Assert.That(LobbyRules.SizeBoxAllowed(true, false), Is.True, "a member sees it read-only");
            Assert.That(LobbyRules.SizeBoxAllowed(false, true), Is.False, "not while searching");
            Assert.That(LobbyRules.TeamRowsShown("lonewolf", false, false), Is.True);
            Assert.That(LobbyRules.TeamRowsShown("training", false, false), Is.False);
            Assert.That(LobbyRules.TeamRowsShown("training", true, false), Is.True, "already in a group");
            Assert.That(LobbyRules.TeamRowsShown("lonewolf", false, true), Is.False, "never in a custom room");
            Assert.That(LobbyRules.TeamRowsShown("lonewolf", false, false, false), Is.False, "online teams off");
            Assert.That(LobbyRules.MemberModeText("ALPHA", "LONE WOLF", "duo"),
                Is.EqualTo("ALPHA picks the mode: LONE WOLF DUO. LEAVE TEAM to pick your own."));
            Assert.That(LobbyRules.MemberModeText("", "LONE WOLF", "solo"), Does.StartWith("The leader picks the mode"));
        }

        [Test]
        public void TheNoticeLineSaysTheUpdateFirstThenTheMaintenanceThenTheNotice()
        {
            Assert.That(LobbyRules.NoticeNow(true, "DOWN", "hello"), Is.EqualTo(("update", "UPDATE NEEDED: TAP TO SEE")));
            Assert.That(LobbyRules.NoticeNow(false, "DOWN", "hello"), Is.EqualTo(("maintenance", "DOWN")));
            Assert.That(LobbyRules.NoticeNow(false, "", "hello"), Is.EqualTo(("notice", "hello")));
            Assert.That(LobbyRules.NoticeNow(false, "", ""), Is.EqualTo(("", "")));
            Assert.That(ServerApi.UPDATE_TITLE, Is.EqualTo("UPDATE NEEDED"));
            Assert.That(ServerApi.CLOSED_TEXT, Is.EqualTo("NOT AVAILABLE RIGHT NOW"), "an online START without the online lane");
            Assert.That(LobbyRules.BAR_W, Is.EqualTo(286f));
            Assert.That(LobbyRules.NoticeW(null), Is.EqualTo(LobbyRules.NOTICE_W));
            Assert.That(LobbyRules.NoticeW(new[] { 700f }), Is.EqualTo(700f - 8f - LobbyRules.BAR_X));
            Assert.That(LobbyRules.NoticeW(new[] { 400f }), Is.EqualTo(LobbyRules.BAR_W), "never narrower than the wallets");
            Assert.That(LobbyRules.TabShift(1280f, 340f), Is.EqualTo(312f + 286f + 8f - 470f), "16:9: the tab moves right");
            Assert.That(LobbyRules.TabShift(1600f, 340f), Is.EqualTo(0f), "20:9: it clears the wallets where it is");
        }

        /// <summary>The search tab covers nobody's face: it begins 108 units right of the man, in the line-up too, but never on the
        /// wallets' bar nor on the letters' button.</summary>
        [TestCase(1280f, 0.5f, 666f)]
        [TestCase(1440f, 0.5f, 826f)]
        [TestCase(1560f, 0.5f, 888f)]
        [TestCase(1600f, 0.5f, 908f)]
        [TestCase(1600f, 0.42f, 780f)]
        [TestCase(1280f, 0.42f, 645.6f)]
        [TestCase(1000f, 0.5f, 606f)]
        public void TheSearchTabStandsBesideTheMansHead(float screen, float heroX, float left)
        {
            float x = LobbyRules.SearchLeft(screen, SearchTab.TAB_W, heroX);
            Assert.That(x, Is.EqualTo(left).Within(0.01f));
            if (screen < 1280f)
                return;                     // (no phone is so narrow: the wallets stay readable)
            Assert.That(x - screen * heroX, Is.GreaterThan(25f), "past the middle of his head");
            Assert.That(x + SearchTab.TAB_W, Is.LessThanOrEqualTo(screen + InboxButton.LEFT - 8f), "clear of the letters");
        }

        [Test]
        public void TheSearchTabsWordsAreLobbySearchGds()
        {
            Assert.That(LobbyRules.SearchLine(0.0), Is.EqualTo("ESTIMATED 0:10"));
            Assert.That(LobbyRules.SearchLine(10.9), Is.EqualTo("ESTIMATED 0:10"));
            Assert.That(LobbyRules.SearchLine(11.0), Is.EqualTo("STILL SEARCHING..."));
            Assert.That(LobbyRules.TimerText(0.0), Is.EqualTo("0:00"));
            Assert.That(LobbyRules.TimerText(75.9), Is.EqualTo("1:15"));
            Assert.That(LobbyRules.TimerText(-3.0), Is.EqualTo("0:00"));
            Assert.That(LobbyRules.PlayersText(3, 4), Is.EqualTo("PLAYERS 3/4"));
            Assert.That(LobbyRules.PlayersText(9, 4), Is.EqualTo("PLAYERS 4/4"));
            Assert.That(LobbyRules.PlayersText(1, 0), Is.EqualTo(""), "the 1 vs 1");
        }

        [Test]
        public void ADragTurnsTheHeroAboutOnceAroundPerScreenWidth()
        {
            Assert.That(LobbyRules.TurnYaw(0f, 0f, 1280f), Is.EqualTo(0f));
            Assert.That(LobbyRules.TurnYaw(0f, 128f, 1280f), Is.EqualTo(0.6f).Within(1e-6f));
            Assert.That(LobbyRules.TurnYaw(3f, 100f, 1000f), Is.EqualTo((float)(3.6 - 2.0 * Math.PI)).Within(1e-6f), "wrapped to -PI .. PI");
            Assert.That(LobbyRules.TurnYaw(0f, -1000f, 1000f), Is.EqualTo((float)(-6.0 + 2.0 * Math.PI)).Within(1e-6f));
            Assert.That(LobbyRules.TurnYaw(0f, 10f, 0f), Is.EqualTo((float)GMath.Wrapf(60.0, -Math.PI, Math.PI)).Within(1e-5f), "no width: 1 px");
        }

        [Test]
        public void TrainingGroundsTeamsAreThePlayerAndBots()
        {
            var tm = LobbyRules.OfflineMatch(2, "training", 1, "NEO WOLF 7", "default");
            Assert.That(GV.Int(tm["size"]), Is.EqualTo(2));
            Assert.That(tm["online"], Is.EqualTo(false));
            Assert.That(tm["coop"], Is.EqualTo(false));
            Assert.That(tm["mode_id"], Is.EqualTo("training"));
            Assert.That(GV.Int(tm["my_slot"]), Is.EqualTo(0));
            Assert.That(tm["host"], Is.EqualTo(true));
            var roster = (List<object>)tm["roster"];
            Assert.That(roster.Count, Is.EqualTo(4));
            for (int i = 0; i < roster.Count; i++)
            {
                var e = (GDict)roster[i];
                Assert.That(GV.Int(e["slot"]), Is.EqualTo(i));
                Assert.That(GV.Int(e["team"]), Is.EqualTo(i < 2 ? 0 : 1), "slot " + i);
                Assert.That(e["bot"], Is.EqualTo(i != 0), "slot " + i);
                Assert.That(GV.Int(e["diff"]), Is.EqualTo(1));
                Assert.That(e["name"], Is.EqualTo(i == 0 ? "NEO WOLF 7" : ""));
                Assert.That(e["bundle"], Is.EqualTo(i == 0 ? "default" : ""));
            }
            Assert.That(((List<object>)LobbyRules.OfflineMatch(4, "training", 7, "", "")["roster"]).Count, Is.EqualTo(8));
            Assert.That(GV.Int(((GDict)((List<object>)LobbyRules.OfflineMatch(4, "training", 7, "", "")["roster"])[1])["diff"]), Is.EqualTo(2),
                "the level clamped");
            var info = Loading.TeamInfo(tm, Loading.TEAM_ROUNDS_TO_WIN);
            Assert.That(info["badge"], Is.EqualTo("DUO"));
            Assert.That((List<object>)info["chips"], Is.EqualTo(new[] { "FIRST TO 4", "2 VS 2", "VS BOTS", "BOT: NORMAL" }));
            Assert.That(info["mode"], Is.EqualTo("TRAINING GROUND"));
        }
    }
}
