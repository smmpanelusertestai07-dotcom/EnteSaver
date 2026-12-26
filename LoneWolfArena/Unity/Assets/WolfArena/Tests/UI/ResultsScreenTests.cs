using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// scripts/results_screen.gd: the texts, the numbers and the buttons of the two pages, the sides and taglines (the same
    /// pair for the same seed), the honour tag, the rules of REMATCH / PLAY AGAIN TOGETHER, the paid outcome line, and
    /// the routing: CONTINUE, LOBBY, PLAY AGAIN and back, match end to results to lobby or a new match.
    /// </summary>
    public sealed class ResultsScreenTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeClock clock;
        FakeFiles files;
        FakePlatform platform;
        GameState game;
        FakeSceneFlow flow;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            platform = new FakePlatform { RefreshRate = 60f };
            flow = new FakeSceneFlow();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            profile["xp"] = 1130L;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(platform);
            Services.Register<ISceneFlow>(flow);
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ResultsScreen.HeroFactory = () => null;
        }

        [TearDown]
        public void DropTheServices()
        {
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            CarryOver.ResetForTests();
            LobbyHooks.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static GDict Result(bool won = true, bool draw = false, bool invalid = false) => new GDict
        {
            { "won", won }, { "draw", draw }, { "invalid", invalid }, { "kills", 3L }, { "damage", 412L }, { "headshots", 1L },
            { "accuracy", 41.6 }, { "time", 187.0 }, { "xp", 250L }, { "enemy", "Viper" }, { "mode", "TRAINING GROUND" },
            { "mode_id", "training" }, { "map", "CARGO CAGE" }, { "weapon", "M4" }, { "score_player", 3L }, { "score_bot", 1L },
            { "hp_left", 120L }, { "difficulty", "NORMAL" }, { "taken", 140L }, { "deaths", 1L }, { "assists", 0L },
            { "enemy_id", "" }, { "local", false }, { "opponent_left", false },
        };

        ResultsScreen Open(GDict r, Func<IReadOnlyList<GDict>> rows = null)
        {
            var s = new ResultsScreen { Scoreboard = rows };
            new VisualElement().Add(s);
            s.Setup(r, null, VIEW);
            return s;
        }

        static string TextOf(VisualElement e, string name) => ((Label)e.Q<VisualElement>(name)).text;

        // ---------------------------------------------------------------- the rules

        [Test]
        public void TheTitleAndItsLineAreTheGodotTexts()
        {
            Assert.That(ResultsRules.TitleText("victory"), Is.EqualTo("VICTORY"));
            Assert.That(ResultsRules.TitleText("defeat"), Is.EqualTo("DEFEAT"));
            Assert.That(ResultsRules.TitleText("draw"), Is.EqualTo("DRAW"));
            Assert.That(ResultsRules.TitleText("invalid"), Is.EqualTo("INVALID"));
            Assert.That(ResultsRules.KindOf(Result(true)), Is.EqualTo("victory"));
            Assert.That(ResultsRules.KindOf(Result(false)), Is.EqualTo("defeat"));
            Assert.That(ResultsRules.KindOf(Result(false, true)), Is.EqualTo("draw"));
            Assert.That(ResultsRules.KindOf(Result(true, true, true)), Is.EqualTo("invalid"), "invalid wins over the rest");
            Assert.That(ResultsRules.Tagline("victory", 0), Is.EqualTo("THE ARENA IS YOURS"));
            Assert.That(ResultsRules.Tagline("victory", 5), Is.EqualTo("LAST ONE STANDING"));
            Assert.That(ResultsRules.Tagline("defeat", -3), Is.EqualTo("THE NEXT ROUND IS YOURS"));
            Assert.That(ResultsRules.Tagline("draw", 4), Is.EqualTo("LAST ONE STANDING" == "" ? "" : "DEAD EVEN"), "4 % 3 = 1");
            Assert.That(ResultsRules.Tagline("invalid", 99), Is.EqualTo("THIS MATCH DOES NOT COUNT"));
            Assert.That(ResultsRules.INVALID_NOTE, Is.EqualTo("INTEGRITY CHECK FAILED  -  THIS MATCH DOES NOT COUNT"));
        }

        /// A badge is for something the player did, the first of the list that fits, and its note holds the match's own number.
        [Test]
        public void ABadgeIsForWhatThePlayerDidAndSaysHowMuch()
        {
            GDict R(params object[] more)
            {
                var r = Result(false);                         // lost 1 to 3: 412 damage, 1 headshot, 140 taken
                r["score_player"] = 1L;
                r["score_bot"] = 3L;
                for (int i = 0; i < more.Length; i += 2) r[(string)more[i]] = more[i + 1];
                return r;
            }
            void Badge(GDict r, string tag, string note)
            {
                Assert.That(ResultsRules.Honour(r), Is.EqualTo(tag), note);
                Assert.That(ResultsRules.HonourNote(tag, r), Is.EqualTo(note), tag);
                if (tag != "") Assert.That(UiKit.IconTexture(ResultsRules.HonourIcon(tag)), Is.Not.Null, tag + ": its picture");
            }
            Badge(R("won", true, "score_player", 5L, "score_bot", 0L, "headshots", 3L), "CLEAN SWEEP", "5 - 0");
            Badge(R("headshots", 2L, "hp_left", 10L), "SHARPSHOOTER", "2 HEADSHOTS");
            Badge(R("taken", 49L), "UNTOUCHABLE", "49 DAMAGE TAKEN");
            Badge(R("won", true, "score_player", 3L, "score_bot", 1L, "hp_left", 29L), "CLUTCH", "WON WITH 29 HP");
            Badge(R("revives", 2L), "LIFELINE", "2 REVIVES");
            Badge(R("knocks", 3L), "HARD HITTER", "3 KNOCKS");
            Badge(R("score_player", 4L, "score_bot", 5L, "damage", 900L), "TO THE WIRE", "LOST 4 - 5");
            Badge(R("damage", 800L), "HEAVY FIRE", "800 DAMAGE");
            // what everybody has is no badge
            Badge(R(), "", "");
            Badge(R("damage", 0L, "kills", 0L), "", "");
            Badge(R("damage", 499L, "knocks", 2L, "revives", 1L, "headshots", 1L, "taken", 50L), "", "");
            Badge(R("taken", 20L, "hp_left", 0L), "", "");         // dead is not untouchable
            Badge(R("won", true, "score_player", 3L, "hp_left", 30L, "score_bot", 1L), "", "");
            Badge(new GDict(), "", "");
            Badge(R("invalid", true, "headshots", 5L), "", "");
        }

        [Test]
        public void AMatchThatWasNotPlayedToItsEndHasNoBadgeForItsScore()
        {
            foreach (string way in new[] { "opponent_left", "left", "ended" })
            {
                var won = Result(true);
                won[way] = true;
                won["score_player"] = 2L;
                won["score_bot"] = 0L;
                Assert.That(ResultsRules.Honour(won), Is.EqualTo(""), way + ": no clean sweep");
                Assert.That(ResultsRules.TAGLINES["victory"], Does.Contain(ResultsRules.TaglineOf(won, "victory", 7)), way);
                var lost = Result(false);
                lost[way] = true;
                lost["score_player"] = 1L;
                lost["score_bot"] = 2L;
                Assert.That(ResultsRules.Honour(lost), Is.EqualTo(""), way + ": not to the wire");
                Assert.That(ResultsRules.TAGLINES["defeat"], Does.Contain(ResultsRules.TaglineOf(lost, "defeat", 7)), way);
            }
            var gone = Result(true);
            gone["opponent_left"] = true;
            gone["taken"] = 0L;
            gone["damage"] = 0L;
            Assert.That(ResultsRules.Honour(gone), Is.EqualTo(""), "nobody shot at him: he left at once");
        }

        /// The line under the title says how close it was; where the score says nothing it is one of the old lines.
        [Test]
        public void TheLineUnderTheTitleFitsTheScore()
        {
            string Line(string kind, long own, long their)
            {
                var r = Result(kind == "victory", kind == "draw");
                r["score_player"] = own;
                r["score_bot"] = their;
                return ResultsRules.TaglineOf(r, kind, 0);
            }
            Assert.That(Line("defeat", 4, 5), Is.EqualTo("ONE ROUND AWAY"));
            Assert.That(Line("victory", 5, 4), Is.EqualTo("WON ON THE LAST ROUND"));
            Assert.That(Line("victory", 5, 0), Is.EqualTo("NOT ONE ROUND GIVEN"));
            Assert.That(Line("defeat", 3, 5), Is.EqualTo("SHAKE IT OFF AND HUNT AGAIN"));
            Assert.That(Line("defeat", 0, 5), Is.EqualTo("SHAKE IT OFF AND HUNT AGAIN"));
            Assert.That(Line("victory", 5, 3), Is.EqualTo("THE ARENA IS YOURS"));
            Assert.That(Line("victory", 1, 0), Is.EqualTo("THE ARENA IS YOURS"), "one round: the score says nothing");
            Assert.That(Line("draw", 3, 3), Is.EqualTo("NEITHER SIDE BACKED DOWN"));
            GDict close = Result(false);
            close["score_player"] = 4L;
            close["score_bot"] = 5L;
            Assert.That(TextOf(Open(close), "Tagline"), Is.EqualTo("ONE ROUND AWAY"));
        }

        static GDict TeamRow(bool ally, long slot, long kills, long knocks, long revives, long damage, string status = "") => new GDict
        {
            { "me", ally && slot == 0 }, { "ally", ally }, { "slot", slot }, { "name", (ally ? "mate" : "foe") + slot }, { "kills", kills }, { "knocks", knocks },
            { "revives", revives }, { "damage", damage }, { "status", status },
        };

        [Test]
        public void TheBestOfASideIsTheOneWithTheMostPoints()
        {
            var rows = new List<GDict>
            {
                TeamRow(true, 0, 2, 1, 0, 400), TeamRow(true, 1, 1, 0, 4, 480), TeamRow(false, 2, 0, 0, 0, 0), TeamRow(false, 3, 0, 0, 0, 0),
            };
            Assert.That(ResultsRules.BestOf(rows, true), Is.EqualTo(1), "200 + 40 + 100 against 100 + 160 + 120");
            Assert.That(ResultsRules.BestOf(rows, false), Is.EqualTo(-1), "nobody there did anything");
            rows[2] = TeamRow(false, 2, 0, 0, 0, 3);
            Assert.That(ResultsRules.BestOf(rows, false), Is.EqualTo(2), "3 damage is something");
            rows[3] = TeamRow(false, 1, 0, 0, 0, 3);
            Assert.That(ResultsRules.BestOf(rows, false), Is.EqualTo(3), "as good: the lower slot, wherever its row stands");
            rows[3] = TeamRow(false, 1, 9, 9, 9, 999, "left");
            Assert.That(ResultsRules.BestOf(rows, false), Is.EqualTo(2), "not one who left");
            Assert.That(ResultsRules.BestOf(new List<GDict>(), true), Is.EqualTo(-1));
        }

        [Test]
        public void TheSideNamesAreTwoDifferentOnesAndTheSameForTheSameSeed()
        {
            for (long seed = -50; seed < 200; seed++)
            {
                var a = ResultsRules.SideNames(seed);
                Assert.That(a[0], Is.Not.EqualTo(a[1]), "seed " + seed);
                Assert.That(ResultsRules.SideNames(seed), Is.EqualTo(a));
                Assert.That(ResultsRules.SIDE_NAMES, Does.Contain(a[0]));
            }
            Assert.That(ResultsRules.SIDE_NAMES.Length, Is.EqualTo(20));
            Assert.That(ResultsRules.SIDE_NAMES, Is.Unique);
            // the same side is blue on its own phones and orange on the other's: no name says a colour
            foreach (string side in ResultsRules.SIDE_NAMES)
                Assert.That(side.Split(' '), Has.None.EqualTo("RED").And.None.EqualTo("CRIMSON").And.None.EqualTo("JADE").And.None.EqualTo("BLUE").And.None.EqualTo("ORANGE")
                    .And.None.EqualTo("GREEN").And.None.EqualTo("GOLD").And.None.EqualTo("BLACK").And.None.EqualTo("WHITE"), side);
        }

        [Test]
        public void SidesFollowTheTeamAndTheOtherPhoneSwaps()
        {
            var pair = new[] { "A", "B" };
            Assert.That(ResultsRules.SidesFor(pair, new GDict(), false), Is.EqualTo(new[] { "A", "B" }));
            Assert.That(ResultsRules.SidesFor(pair, new GDict(), true), Is.EqualTo(new[] { "B", "A" }));
            var tm = new GDict { { "my_slot", 2L }, { "roster", new List<object> { new GDict { { "slot", 0L }, { "team", 0L } }, new GDict { { "slot", 2L }, { "team", 1L } } } } };
            Assert.That(ResultsRules.SidesFor(pair, tm, false), Is.EqualTo(new[] { "B", "A" }), "team 1 takes the second name, its own side first");
            Assert.That(ResultsRules.OwnFirst(pair, 0), Is.EqualTo(new[] { "A", "B" }), "the match server's seat says the side");
            Assert.That(ResultsRules.OwnFirst(pair, 1), Is.EqualTo(new[] { "B", "A" }));
        }

        [Test]
        public void TheNumbersAreFormattedAsTheTableShowsThem()
        {
            Assert.That(ResultsRules.Kd(new GDict { { "kills", 3L }, { "deaths", 1L }, { "assists", 2L } }), Is.EqualTo("3 / 1"), "nobody counts assists: none are told");
            Assert.That(ResultsRules.ValueName("K / D"), Is.EqualTo("Value_KD"));
            Assert.That(ResultsRules.ValueName("HP LEFT"), Is.EqualTo("Value_HP_LEFT"));
            Assert.That(ResultsRules.Fmt(187.9, "time"), Is.EqualTo("3:07"));
            Assert.That(ResultsRules.Fmt(61, "time"), Is.EqualTo("1:01"));
            Assert.That(ResultsRules.Fmt(41.6, "%d%%"), Is.EqualTo("42%"));
            Assert.That(ResultsRules.Fmt(412.4, "%d"), Is.EqualTo("412"));
            Assert.That(ResultsRules.WonLine("+80 DIAMONDS WON"), Is.True);
            Assert.That(ResultsRules.WonLine("ENTRY LOST"), Is.False);
            Assert.That(ResultsRules.PaidTeam(new GDict(), 1), Is.EqualTo(1), "kept side");
            var tm = new GDict { { "my_slot", 1L }, { "roster", new List<object> { new GDict { { "slot", 1L }, { "team", 1L } } } } };
            Assert.That(ResultsRules.PaidTeam(tm, 0), Is.EqualTo(1), "the roster's team");
        }

        GDict OnlineTeam(bool coop = true, bool multi = false) => new GDict
        {
            { "online", true }, { "coop", coop }, { "multi", multi }, { "size", 2L }, { "my_slot", 0L }, { "host", true },
            { "roster", new List<object>
                {
                    new GDict { { "slot", 0L }, { "id", "me" }, { "name", "ME" }, { "bot", false }, { "team", 0L } },
                    new GDict { { "slot", 1L }, { "id", new string('a', 32) }, { "name", "Friend" }, { "bot", false }, { "team", 0L } },
                    new GDict { { "slot", 2L }, { "id", "" }, { "name", "Bot" }, { "bot", true }, { "team", 1L } },
                } },
        };

        [Test]
        public void TheOtherPlayerAndWhenTheResultsOfferAnotherMatch()
        {
            var tm = OnlineTeam();
            string friendId = (string)((GDict)((List<object>)tm.Get("roster"))[1]).Get("id");
            bool idOk = game.IsPlayerId(friendId);
            var other = ResultsRules.OtherPlayer(tm, game);
            if (!idOk)
            {
                Assert.That(other, Is.Null, "not a player id");
                return;
            }
            Assert.That(other.Get("name"), Is.EqualTo("Friend"));
            Assert.That(ResultsRules.TeamAgainOffered(new GDict(), tm, game), Is.True);
            Assert.That(ResultsRules.TeamAgainOffered(new GDict { { "opponent_left", true } }, tm, game), Is.False, "after a forfeit");
            Assert.That(ResultsRules.TeamAgainOffered(new GDict { { "left", true } }, tm, game), Is.False);
            Assert.That(ResultsRules.TeamAgainOffered(new GDict { { "ended", true } }, tm, game), Is.False);
            Assert.That(ResultsRules.TeamAgainOffered(new GDict { { "invalid", true } }, tm, game), Is.False);
            Assert.That(ResultsRules.TeamAgainOffered(new GDict { { "rows", new List<object> { new GDict { { "status", "left" } } } } }, tm, game), Is.False, "a player left");
            Assert.That(ResultsRules.TeamAgainOffered(new GDict(), OnlineTeam(true, true), game), Is.False, "an all-human group match: LOBBY only");
        }

        [Test]
        public void AnOfferIsARematchOnlyFromTheOldOpponentWithTheTeamWanted()
        {
            var duel = new GDict { { "id", "x" }, { "team", new GDict() } };
            Assert.That(ResultsRules.IsRematchInvite(duel, "x", new GDict()), Is.True);
            Assert.That(ResultsRules.IsRematchInvite(duel, "y", new GDict()), Is.False);
            Assert.That(ResultsRules.IsRematchInvite(duel, "", new GDict()), Is.False);
            var team = new GDict { { "id", "x" }, { "team", new GDict { { "size", 2L }, { "coop", true } } } };
            Assert.That(ResultsRules.IsRematchInvite(team, "x", new GDict()), Is.False, "a team invite is not a duel's rematch");
            Assert.That(ResultsRules.IsRematchInvite(team, "x", new GDict { { "size", 2L }, { "coop", true } }), Is.True);
            Assert.That(ResultsRules.IsRematchInvite(duel, "x", new GDict { { "size", 2L }, { "coop", true } }), Is.False);
        }

        // ---------------------------------------------------------------- the two pages

        [Test]
        public void PageOneShowsTheTitleTheLineThePlateAndTheXp()
        {
            var s = Open(Result(true));
            Assert.That(s.Page, Is.EqualTo(1));
            Assert.That(TextOf(s, "Title"), Is.EqualTo("VICTORY"));
            Assert.That(TextOf(s, "Tagline"), Is.EqualTo(s.Tagline));
            Assert.That(ResultsRules.TAGLINES["victory"], Does.Contain(s.Tagline));
            Assert.That(TextOf(s, "HeroName"), Is.EqualTo("NEO WOLF 7"));
            Assert.That(TextOf(s, "HeroKills"), Is.EqualTo("3"));
            Assert.That(TextOf(s, "HeroDamage"), Is.EqualTo("412"));
            Assert.That(TextOf(s, "HeroHeadshots"), Is.EqualTo("1"));
            Assert.That(TextOf(s, "PageRounds_0"), Is.EqualTo("3"), "his rounds, on the page he sees first");
            Assert.That(TextOf(s, "PageRounds_1"), Is.EqualTo("1"));
            Assert.That(s.Q("PageScore").parent.name, Is.EqualTo("Page1"));
            Assert.That(s.Q("TeamBest"), Is.Null, "a duel has no team");
            Assert.That(TextOf(s, "XpGain"), Is.EqualTo("+250 XP"));
            // 1130 XP is the profile's total and the result is not the recorded one: the bar starts from it.
            Assert.That(TextOf(s, "XpNote"), Is.EqualTo("380 / 500 XP"));
            Assert.That(TextOf(s, "LevelLabel"), Is.EqualTo("LV 3"));
            Assert.That(s.Q<VisualElement>("Honour"), Is.Null, "nothing to praise: no badge");
            var fine = Result(true);
            fine["damage"] = 640L;
            var praised = Open(fine);
            Assert.That(TextOf(praised, "HonourNote"), Is.EqualTo("640 DAMAGE"));
            Assert.That(s.Q<VisualElement>("OpponentLeft"), Is.Null);
            Assert.That(s.Q<VisualElement>("InvalidNote"), Is.Null);
        }

        [Test]
        public void TheXpBarStartsWhereTheMatchLeftTheLevelWhenTheResultIsRecorded()
        {
            var r = Result(true);
            game.LastResult = r;                     // (Game.record_match ran: the profile has the XP already)
            var s = Open(r);
            Assert.That(TextOf(s, "XpNote"), Is.EqualTo("130 / 500 XP"), "1130 total, 250 of it won now: 880 -> 1130");
            Assert.That(TextOf(s, "LevelLabel"), Is.EqualTo("LV 2"), "it fills over the next level");
        }

        /// What TODAY and the week gave with this match stands in the bar's numbers and is named beside them.
        [TestCase(150L, 0L, "TODAY +150")]
        [TestCase(0L, 500L, "WEEK +500")]
        [TestCase(150L, 500L, "TODAY +150   WEEK +500")]
        public void TodaysPointsAreInTheBarAndNamed(long day, long week, string said)
        {
            Assert.That(Open(Result(true)).Q("XpToday"), Is.Null, "nothing on another match");
            var r = Result(true);
            if (day > 0)
                r["day_xp"] = day;
            if (week > 0)
                r["week_xp"] = week;
            game.Profile["xp"] = 1130L + day + week;
            game.LastResult = r;
            var s = Open(r);
            Assert.That(TextOf(s, "XpToday"), Is.EqualTo(said));
            Assert.That(TextOf(s, "XpGain"), Is.EqualTo("+" + (250 + day + week) + " XP"));
            Assert.That(TextOf(s, "LevelLabel"), Is.EqualTo("LV 2"), "from the 880 before this match");
            Assert.That(TextOf(s, "XpNote"), Is.EqualTo((1130 + day + week) % 500 + " / 500 XP"));
        }

        /// A new level has its moment: a band over the XP as the bar passes it, gone by itself; no tap, no second page.
        [Test]
        public void ANewLevelIsShownOverTheXpForAMomentAndGoesByItself()
        {
            var plain = Open(Result(true));                    // 1130 + 250: level 3 before and after
            Assert.That(plain.Q("LevelBand"), Is.Null);
            var r = Result(true);
            game.LastResult = r;                               // 880 -> 1130: level 2 to 3
            var s = Open(r);
            var band = s.Q("LevelBand");
            Assert.That(TextOf(s, "LevelBandText"), Is.EqualTo("LEVEL 3"));
            Assert.That(UiLayout.IsVisible(band), Is.False, "not before the bar is there");
            Assert.That(band.pickingMode, Is.EqualTo(PickingMode.Ignore), "nothing to tap");
            double shownS = 0.0;
            bool seen = false;
            for (int i = 0; i < 80; i++)
            {
                clock.Ms += 50;
                s.Process(0.05);
                if (!UiLayout.IsVisible(band)) continue;
                seen = true;
                shownS += 0.05;
                Assert.That(TextOf(s, "LevelLabel"), Is.EqualTo("LV 3"));
            }
            Assert.That(seen, Is.True);
            Assert.That(shownS, Is.EqualTo(ResultsScreen.LEVEL_BAND_S).Within(0.11));
            Assert.That(UiLayout.IsVisible(band), Is.False, "gone by itself");
            Assert.That(s.Page, Is.EqualTo(1));
        }

        /// A level that brings a frame shows it beside the level, and a tap anywhere ends the moment.
        [Test]
        public void ANewLevelShowsTheFrameItBringsAndATapEndsIt()
        {
            LobbyHooks.LevelFrames = true;
            var r = Result(true);
            game.Profile["xp"] = 2100L;                        // 1850 -> 2100: level 4 to 5
            game.LastResult = r;
            var s = Open(r);
            Assert.That(TextOf(s, "LevelBandText"), Is.EqualTo("LEVEL 5"));
            Assert.That(TextOf(s, "LevelBandNew"), Is.EqualTo("NEW FRAME: TIN"));
            var band = s.Q("LevelBand");
            for (int i = 0; i < 60 && !UiLayout.IsVisible(band); i++)
            {
                clock.Ms += 50;
                s.Process(0.05);
            }
            Assert.That(UiLayout.IsVisible(band), Is.True);
            s.EndLevelBand();
            Assert.That(UiLayout.IsVisible(band), Is.False);
            game.Profile["xp"] = 1130L;                        // level 2 to 3: no new frame, so the next one is named
            s = Open(r);
            Assert.That(s.Q("LevelBandNew"), Is.Null);
            Assert.That(TextOf(s, "LevelBandNext"), Is.EqualTo("TIN FRAME AT LEVEL 5"));
            Assert.That(s.Q("LevelBandNext").style.fontSize.value.value, Is.GreaterThanOrEqualTo(17f));
            game.Profile["xp"] = 500L * 59 + 20L;              // level 59 to 60: there is no frame any more
            s = Open(r);
            Assert.That(TextOf(s, "LevelBandText"), Is.EqualTo("LEVEL 60"));
            Assert.That(s.Q("LevelBandNext") ?? s.Q("LevelBandNew"), Is.Null);
            LobbyHooks.LevelFrames = false;
            game.Profile["xp"] = 1130L;
            Assert.That(Open(r).Q("LevelBandNext"), Is.Null, "only the app has frames");
        }

        // What the strip TODAY draws: its words, and the two parts of its bar (0 to 1).
        static (string Words, float Old, float Added) Strip(ResultsScreen s)
        {
            var row = s.Q<Canvas2D>("TodayRow");
            var ci = new RecordingCanvas(new StripMetrics()) { Size = new Vector2(440f, 46.8f) };
            row.DrawTo(ci);
            var bars = ci.Calls.Where(c => c.Op == "draw_rect").ToList();
            float whole = ((Rect)bars[0]["rect"]).width;
            float Part(float alpha) => bars.Skip(1).Where(c => Mathf.Approximately(((Color)c["color"]).a, alpha)).Select(c => ((Rect)c["rect"]).width / whole).FirstOrDefault();
            Assert.That(ci.Calls.Where(c => c.Op == "draw_string").All(c => Convert.ToInt32(c["font_size"]) >= 17), Is.True, "nothing small");
            return (string.Join(" | ", ci.Calls.Where(c => c.Op == "draw_string").Select(c => (string)c["text"])), Part(0.5f), Part(1f));
        }

        sealed class StripMetrics : ITextMetrics
        {
            public float StringWidth(string kind, string text, int size) => 0.55f * size * (text?.Length ?? 0);
            public float Ascent(string kind, int size) => 0.95f * size;
            public float Descent(string kind, int size) => 0.25f * size;
        }

        static GDict Today(long before, long have, long goal) =>
            new GDict { ["words"] = "GET 5 KILLS", ["before"] = before, ["have"] = have, ["goal"] = goal, ["days"] = 2L };

        [TestCase(0L, 0L, "TODAY | GET 5 KILLS | 0 / 5", 0f, 0f)]
        [TestCase(1L, 3L, "TODAY | GET 5 KILLS | 3 / 5", 0.2f, 0.4f)]
        [TestCase(3L, 5L, "TODAY | GET 5 KILLS | +150 XP", 0.6f, 0.4f)]
        public void TheDaysTaskIsSaidAfterEachMatchWithWhatTheMatchAdded(long before, long have, string words, float old, float added)
        {
            var r = Result(true);
            r["today"] = Today(before, have, 5L);
            game.LastResult = r;
            var s = Open(r);
            for (int i = 0; i < 60; i++)            // (a win gives its hero the page first: ResultsTimes.WIN_LEAD)
            {
                clock.Ms += 50;
                s.Process(0.05);
            }
            var strip = Strip(s);
            Assert.That(strip.Words, Is.EqualTo(words));
            Assert.That(strip.Old, Is.EqualTo(old).Within(0.01f));
            Assert.That(strip.Added, Is.EqualTo(added).Within(0.01f));
        }

        [Test]
        public void WhatTheMatchAddedGrowsOnceTheLevelsBarStands()
        {
            var r = Result(true);
            r["today"] = Today(1L, 3L, 5L);
            game.LastResult = r;
            var s = Open(r);
            Assert.That(Strip(s).Added, Is.Zero);
            float most = 0f;
            int steps = 0;
            for (int i = 0; i < 60; i++)
            {
                clock.Ms += 50;
                s.Process(0.05);
                float now = Strip(s).Added;
                Assert.That(now, Is.GreaterThanOrEqualTo(most));
                if (now > most) steps++;
                most = now;
                Assert.That(s.ComesIn && now > 0f, Is.False, "not while the page still comes in");
            }
            Assert.That(steps, Is.GreaterThan(3));
            Assert.That(most, Is.EqualTo(0.4f).Within(0.01f));
        }

        [Test]
        public void ADoneTaskAndAMatchThatWasLeftHaveNoStrip()
        {
            var r = Result(true);
            Assert.That(Open(r).Q("TodayRow"), Is.Null, "a match that did not count");
            r["today"] = Today(5L, 5L, 5L);
            Assert.That(Open(r).Q("TodayRow"), Is.Null, "done in a match before");
        }

        [Test]
        public void TheStripCoversNeitherTheHonourNorTheLevelsBar([Values(1280, 1600)] int wide, [Values(false, true)] bool honour)
        {
            var r = Result(true);
            r["today"] = Today(1L, 3L, 5L);
            if (honour)
                r["taken"] = 0L;
            game.LastResult = r;
            using var window = new GodotWindow(fonts, wide, 720);
            var s = new ResultsScreen();
            window.Show(s);
            s.Setup(r, null, new Vector2(wide, 720f));
            window.LayOut();
            Assert.That(s.Q("HonourSlot") != null, Is.EqualTo(honour));
            Rect strip = s.Q("TodayRow").worldBound;
            foreach (string other in new[] { "HonourSlot", "XpRow", "PlayAgain", "Continue" })
                if (s.Q(other) is VisualElement e)
                    Assert.That(e.worldBound.Overlaps(strip), Is.False, other + " " + e.worldBound + " and " + strip);
        }

        [Test]
        public void TheFirstMatchEverWonSaysSo()
        {
            var r = Result(true);
            Assert.That(TextOf(Open(r), "Tagline"), Is.Not.EqualTo(ResultsScreen.FIRST_WIN));
            r["first_win"] = true;
            Assert.That(TextOf(Open(r), "Tagline"), Is.EqualTo("YOUR FIRST WIN"));
        }

        /// After a lost match the line under the title is one that is true: what went better than the last time in that mode.
        [Test]
        public void ALostMatchSaysWhatWentBetterThanTheLastTime()
        {
            GDict Last(long score, long kills, long headshots, long damage, string mode = "training", string how = "lost") => new GDict
            {
                ["result"] = how, ["mode"] = mode, ["score"] = score, ["kills"] = kills, ["headshots"] = headshots, ["damage"] = damage,
            };
            GDict now = Result(false);                         // 412 damage, 3 kills, 1 headshot
            now["score_player"] = 2L;
            now["score_bot"] = 5L;
            string Line(params GDict[] before) => ResultsRules.BetterThanLast(now, new List<object>(before), false);
            Assert.That(Line(Last(0, 9, 9, 999)), Is.EqualTo("LAST TIME 0 ROUNDS, NOW 2"));
            Assert.That(Line(Last(2, 1, 9, 999)), Is.EqualTo("LAST TIME 1 KILL, NOW 3"));
            Assert.That(Line(Last(2, 3, 0, 999)), Is.EqualTo("LAST TIME 0 HEADSHOTS, NOW 1"));
            Assert.That(Line(Last(2, 3, 1, 120)), Is.EqualTo("LAST TIME 120 DAMAGE, NOW 412"));
            Assert.That(Line(Last(2, 3, 1, 412)), Is.EqualTo(""), "nothing was better: the old lines");
            Assert.That(Line(), Is.EqualTo(""));
            Assert.That(Line(Last(0, 0, 0, 0, "lonewolf"), Last(1, 9, 9, 999)), Is.EqualTo("LAST TIME 1 ROUND, NOW 2"), "of the same mode");
            Assert.That(Line(Last(0, 0, 0, 0, "training", "left"), Last(1, 9, 9, 999)), Is.EqualTo("LAST TIME 1 ROUND, NOW 2"), "and played to its end");
            Assert.That(ResultsRules.BetterThanLast(now, new List<object> { Last(0, 0, 0, 0), Last(1, 9, 9, 999) }, true), Is.EqualTo("LAST TIME 1 ROUND, NOW 2"),
                "this match itself is the first of a recorded profile's");
            game.Profile["history"] = new List<object> { Last(1, 9, 9, 999) };
            Assert.That(TextOf(Open(now), "Tagline"), Is.EqualTo("LAST TIME 1 ROUND, NOW 2"));
        }

        /// No word of either page is smaller than 14: on a phone that is under a millimetre.
        [Test]
        public void NoWordOfTheResultsIsTooSmallToRead()
        {
            var rows = new List<object> { TeamRow(true, 0, 2, 1, 1, 300), TeamRow(true, 1, 1, 0, 0, 90, "left"), TeamRow(false, 2, 1, 0, 0, 200), TeamRow(false, 3, 0, 0, 0, 0) };
            var team = Result(true);
            team["team"] = true;
            team["team_size"] = 2L;
            team["rows"] = rows;
            var left = OnlineResult(true);
            var foe = new List<GDict> { new GDict { { "me", true } }, new GDict { { "me", false }, { "name", "Viper" }, { "kills", 1L } } };
            foreach (var s in new[] { Open(Result(true), () => foe), Open(Result(false), () => foe), Open(Result(false, false, true)), Open(team), Open(left, () => foe) })
            {
                int words = 0;
                s.Query<Label>().ForEach(l =>
                {
                    words++;
                    Assert.That(l.style.fontSize.value.value, Is.GreaterThanOrEqualTo(14f), l.name + " '" + l.text + "'");
                });
                Assert.That(words, Is.GreaterThan(20));
            }
        }

        /// The title fades from its kind's first colour to its second (Loading.gradient_text_material), its outline dark.
        [Test]
        public void TheTitleFadesFromItsFirstColourToItsSecond()
        {
            foreach (GDict r in new[] { Result(true), Result(false), Result(false, true), Result(false, false, true) })
            {
                var title = (Label)Open(r).Find("Title");
                Assert.That(title.PostProcessTextVertices, Is.Not.Null, title.text + ": its letters are coloured as their mesh is made");
                var fade = title.PostProcessTextVertices.Target as GradientText;
                Assert.That(fade, Is.Not.Null);
                Color[] pal = ResultsRules.Palette(title.text.ToLowerInvariant());
                var want = new GradientText(pal[0], pal[1], 118f, ResultsRules.TITLE_TOP, ResultsRules.TITLE_BASE);
                Assert.That(fade.At(16f), Is.EqualTo(want.At(16f)), title.text);
                Assert.That(fade.At(72f), Is.EqualTo(want.At(72f)), title.text);
                Assert.That(fade.At(16f), Is.Not.EqualTo(fade.At(72f)), "two colours");
                Assert.That(title.style.color.value, Is.EqualTo(Color.white), "the label's own colour, which the engine multiplies over them");
                Assert.That(title.style.unityTextOutlineColor.value, Is.EqualTo(new Color(0.06f, 0.04f, 0.02f, 0.95f)));
            }
        }

        [Test]
        public void ADefeatADrawAndAnInvalidMatchHaveTheirTitlesAndNotes()
        {
            Assert.That(TextOf(Open(Result(false)), "Title"), Is.EqualTo("DEFEAT"));
            Assert.That(TextOf(Open(Result(false, true)), "Title"), Is.EqualTo("DRAW"));
            var inv = Open(Result(false, false, true));
            Assert.That(TextOf(inv, "Title"), Is.EqualTo("INVALID"));
            Assert.That(TextOf(inv, "InvalidNote"), Is.EqualTo("INTEGRITY CHECK FAILED  -  THIS MATCH DOES NOT COUNT"));
            Assert.That(inv.Q<VisualElement>("Honour"), Is.Null, "no honour for an invalid match");
            var r = Result(true);
            r["opponent_left"] = true;
            Assert.That(TextOf(Open(r), "OpponentLeft"), Is.EqualTo("VIPER LEFT THE MATCH  -  THE WIN IS YOURS"));
        }

        [Test]
        public void PageTwoHasTheSidesTheRoundScoreAndTheTables()
        {
            var rows = new List<GDict>
            {
                new GDict { { "me", true }, { "name", "NEO WOLF 7" } },
                new GDict { { "me", false }, { "name", "Viper" }, { "kills", 1L }, { "deaths", 3L }, { "assists", 0L }, { "damage", 200L },
                    { "headshots", 0L }, { "accuracy", 30.4 }, { "hp", 0L } },
            };
            var s = Open(Result(true), () => rows);
            s.ShowPage(2);
            Assert.That(s.Page, Is.EqualTo(2));
            Assert.That(TextOf(s, "SideName_0"), Is.EqualTo(s.Sides[0]));
            Assert.That(TextOf(s, "SideName_1"), Is.EqualTo(s.Sides[1]));
            Assert.That(TextOf(s, "SideRounds_0"), Is.EqualTo("3"));
            Assert.That(TextOf(s, "SideRounds_1"), Is.EqualTo("1"));
            var mine = s.Q<VisualElement>("YourRow");
            Assert.That(TextOf(mine, "Value_KD"), Is.EqualTo("3 / 1"));
            Assert.That(TextOf(mine, "Value_DAMAGE"), Is.EqualTo("412"));
            Assert.That(TextOf(mine, "Value_HEADSHOTS"), Is.EqualTo("1"));
            Assert.That(TextOf(mine, "Value_ACCURACY"), Is.EqualTo("42%"));
            Assert.That(TextOf(mine, "Value_TIME"), Is.EqualTo("3:07"));
            Assert.That(TextOf(mine, "Value_HP_LEFT"), Is.EqualTo("120"));
            var theirs = s.Q<VisualElement>("EnemyRow");
            Assert.That(TextOf(theirs, "Value_KD"), Is.EqualTo("1 / 3"));
            Assert.That(TextOf(theirs, "Value_ACCURACY"), Is.EqualTo("30%"));
            Assert.That(TextOf(theirs, "Value_HP_LEFT"), Is.EqualTo("0"));
            Assert.That(TextOf(s, "TableTitle"), Is.EqualTo("VICTORY"), "who won stands over the table too");
            // how far a side's colour is from the page's ink; no heading lets what is behind it shine through
            float Strength(ResultsScreen of, int side)
            {
                Color c = ((StyleBoxFlat)((UiPanel)of.Q("SideHead_" + side)).Panel).BgColor, ink = UiKit.INK;
                Assert.That(c.a, Is.GreaterThan(0.9f), "side " + side);
                return Mathf.Abs(c.r - ink.r) + Mathf.Abs(c.g - ink.g) + Mathf.Abs(c.b - ink.b);
            }
            Assert.That(Strength(s, 0), Is.GreaterThan(Strength(s, 1) + 0.3f), "the winner's name stands out");
            var lost = Open(Result(false), () => rows);
            Assert.That(TextOf(lost, "TableTitle"), Is.EqualTo("DEFEAT"));
            Assert.That(Strength(lost, 1), Is.GreaterThan(Strength(lost, 0) + 0.3f));
            var even = Open(Result(false, true), () => rows);
            Assert.That((Strength(even, 0), Strength(even, 1)), Is.EqualTo((Strength(s, 0), Strength(lost, 1))), "a draw has no winner: both in their full colour");
        }

        [Test]
        public void AnAccuracyNobodyToldThisPhoneIsADash()
        {
            var foe = new GDict { { "me", false }, { "name", "Viper" }, { "kills", 1L }, { "deaths", 3L }, { "damage", 200L } };
            var s = Open(Result(true), () => new[] { new GDict { { "me", true }, { "name", "NEO WOLF 7" } }, foe });
            s.ShowPage(2);
            Assert.That(TextOf(s.Q<VisualElement>("YourRow"), "Value_ACCURACY"), Is.EqualTo("42%"));
            Assert.That(TextOf(s.Q<VisualElement>("EnemyRow"), "Value_ACCURACY"), Is.EqualTo("-"), "not 0 %: he may have hit with every shot");
            foe["accuracy"] = 0L;
            var known = Open(Result(true), () => new[] { foe });
            known.ShowPage(2);
            Assert.That(TextOf(known.Q<VisualElement>("EnemyRow"), "Value_ACCURACY"), Is.EqualTo("0%"), "known: he hit with none");
        }

        [Test]
        public void WithoutAScoreboardOnlyTheOwnRow()
        {
            var s = Open(Result(true));
            Assert.That(s.Q<VisualElement>("YourRow"), Is.Not.Null);
            Assert.That(s.Q<VisualElement>("EnemyRow"), Is.Null);
        }

        [Test]
        public void ADuoResultHasBothTeamsTablesWithTheirRows()
        {
            var r = Result(true);
            r["team"] = true;
            r["team_size"] = 2L;
            r["rows"] = new List<object>
            {
                new GDict { { "me", true }, { "ally", true }, { "name", "me" }, { "kills", 2L }, { "deaths", 1L }, { "assists", 1L }, { "damage", 300L }, { "knocks", 1L }, { "revives", 2L }, { "headshots", 1L }, { "accuracy", 50L } },
                new GDict { { "me", false }, { "ally", true }, { "name", "mate" }, { "bot", true } },
                new GDict { { "me", false }, { "ally", false }, { "name", "foe" }, { "status", "left" } },
            };
            var s = Open(r);
            s.ShowPage(2);
            Assert.That(s.Q<VisualElement>("TeamTables"), Is.Not.Null);
            Assert.That(s.Q<VisualElement>("Stats"), Is.Null, "no 1 vs 1 table");
            var row0 = s.Q<VisualElement>("TeamRow_0");
            Assert.That(TextOf(row0, "Name"), Is.EqualTo("ME"));
            Assert.That(TextOf(row0, "Value_0"), Is.EqualTo("2 / 1"));
            Assert.That(TextOf(row0, "Value_4"), Is.EqualTo("1"), "headshots");
            Assert.That(row0.Q("Value_5"), Is.Null, "no column of dashes: nobody tells a phone how well the others aimed");
            Assert.That(row0.Q("Best"), Is.Not.Null, "the best of his side");
            Assert.That(s.Q("TeamRow_1").Q("Best"), Is.Null);
            Assert.That(s.Q("TeamTable_1").Q("Best"), Is.Null, "nobody of the other side did anything");
            Assert.That(TextOf(s, "TeamBestName"), Is.EqualTo("OF THE TEAM: YOU"), "and on page 1");
            Assert.That(s.Q("TeamBest").parent.name, Is.EqualTo("Page1"));
            Assert.That(s.Q<VisualElement>("TeamTable_0").Q<VisualElement>("TeamRow_1"), Is.Not.Null, "the ally in the player's team");
            Assert.That(s.Q<VisualElement>("TeamTable_1").Q<VisualElement>("TeamRow_2"), Is.Not.Null);
            Assert.That(s.Q<VisualElement>("TeamTable_1").Q<VisualElement>("LeftMark"), Is.Not.Null, "a player who left");
            Assert.That(s.Q<VisualElement>("TeamHeader_0"), Is.Not.Null);
        }

        // ---------------------------------------------------------------- routing

        static UiButton Button(ResultsScreen s, string name) => s.Q<UiButton>(name);

        [Test]
        public void ContinueOpensPageTwoAndLobbyGoesToTheLobby()
        {
            var s = Open(Result(true));
            Assert.That(UiLayout.IsVisible(s.ContinueButton), Is.True);
            Assert.That(UiLayout.IsVisible(s.LobbyButton), Is.False, "LOBBY comes with page 2");
            Assert.That(s.ContinueButton.text, Is.EqualTo("CONTINUE"));
            s.ContinueButton.EmitPressed();
            Assert.That(s.Page, Is.EqualTo(2));
            Assert.That(UiLayout.IsVisible(s.ContinueButton), Is.False);
            Assert.That(UiLayout.IsVisible(s.LobbyButton), Is.True);
            Assert.That(s.LobbyButton.text, Is.EqualTo("LOBBY"));
            Assert.That(s.LobbyButton.name, Is.EqualTo("Lobby"));
            s.LobbyButton.EmitPressed();
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(1));
        }

        [Test]
        public void PlayAgainStartsAnotherMatchOnce()
        {
            var s = Open(Result(true));
            Assert.That(s.PlayAgainButton, Is.Not.Null);
            Assert.That(s.PlayAgainButton.name, Is.EqualTo("PlayAgain"));
            Assert.That(s.PlayAgainButton.Q<Label>("Caption").text, Is.EqualTo("PLAY AGAIN"));
            Assert.That(s.Find("MatchLoading"), Is.Null);
            s.PlayAgainButton.EmitPressed();
            s.PlayAgainButton.EmitPressed();
            Assert.That(s.Query<VisualElement>("MatchLoading").ToList(), Has.Count.EqualTo(1), "tapped twice, one match card (Loading.start_match)");
            Assert.That(s.Children().Last().name, Is.EqualTo("MatchLoading"), "on top of the results");
            Assert.That(((Label)s.Find("MatchMode")).text, Is.EqualTo("TRAINING GROUND"));
            Assert.That(s.PlayAgainButton.Disabled, Is.True);
            s.GoBack();
            for (int i = 0; i < 11; i++) s.Process(0.1);
            Assert.That(flow.Count("goto_arena"), Is.EqualTo(0), "the card is up MATCH_MIN_S");
            for (int i = 0; i < 5; i++) s.Process(0.1);
            Assert.That(flow.Count("goto_arena"), Is.EqualTo(1), "then the arena, once");
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(0), "no lobby while the next match loads");
        }

        [Test]
        public void PlayAgainOnlineGoesToTheLobbyToBePairedThere()
        {
            game.Online = true;
            var s = Open(Result(true));
            s.PlayAgainButton.EmitPressed();
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(1));
            Assert.That(flow.Count("goto_arena"), Is.EqualTo(0));
        }

        [Test]
        public void AndroidBackGoesFromPageTwoToOneAndFromOneToTheLobby()
        {
            var s = Open(Result(true));
            s.ShowPage(2);
            s.GoBack();
            Assert.That(s.Page, Is.EqualTo(1));
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(0));
            s.GoBack();
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(1));
        }

        [Test]
        public void ACustomRoomsMatchOffersBackToRoomInLobbysPlaceAndNoPlayAgain()
        {
            var s = new ResultsScreen { RoomProbe = () => true };
            new VisualElement().Add(s);
            s.Setup(Result(true), null, VIEW);
            Assert.That(s.IsRoomMatch, Is.True);
            Assert.That(s.PlayAgainButton, Is.Null, "its host starts the next one from the room");
            Assert.That(s.RematchButton, Is.Null);
            Assert.That(s.LobbyButton.name, Is.EqualTo("BackToRoom"));
            Assert.That(s.LobbyButton.text, Is.EqualTo("BACK TO ROOM"));
            Assert.That(s.Sides, Is.EqualTo(new[] { "NEO WOLF 7", "VIPER" }), "one against one: the two players");
            Assert.That(s.Sides, Has.None.EqualTo("BLUE").And.None.EqualTo("ORANGE"), "no colour words: the player's own bar is the blue one");
            s.ShowPage(2);
            s.LobbyButton.EmitPressed();
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(1));
        }

        GDict OnlineResult(bool left = false)
        {
            var r = Result(true);
            r["mode_id"] = "lonewolf";
            r["mode"] = "LONE WOLF";
            r["enemy_id"] = new string('b', 32);
            r["enemy"] = "Rival";
            r["opponent_left"] = left;
            return r;
        }

        [Test]
        public void AnOnlineMatchOffersRematchAndAddFriendInsteadOfPlayAgain()
        {
            var s = Open(OnlineResult());
            Assert.That(s.IsOnline, Is.True);
            Assert.That(s.PlayAgainButton, Is.Null);
            Assert.That(s.RematchButton.name, Is.EqualTo("Rematch"));
            Assert.That(s.RematchButton.Q<Label>("Caption").text, Is.EqualTo("REMATCH"));
            Assert.That(s.FriendButton.name, Is.EqualTo("AddFriend"));
            Assert.That(s.FriendButton.text, Is.EqualTo("ADD FRIEND"));
            Assert.That(s.Q<VisualElement>("RematchStatus"), Is.Not.Null);
        }

        [Test]
        public void ADuelAgainstAFriendHasNoAddFriend()
        {
            game.AddFriend(new string('b', 32), "Rival");
            var s = Open(OnlineResult());
            Assert.That(s.RematchButton, Is.Not.Null);
            Assert.That(s.FriendButton, Is.Null);
        }

        [Test]
        public void AfterAForfeitRematchStaysYellowThenGreysOutWithOpponentLeft()
        {
            var s = Open(OnlineResult(true));
            Assert.That(s.StatusLabel.text, Is.EqualTo("RIVAL LEFT: NO REMATCH"));
            Assert.That(s.RematchButton.Disabled, Is.True);
            Assert.That(s.RematchButton.style.opacity.value, Is.EqualTo(1f), "yellow for a moment");
            clock.Ms += ResultsRules.REMATCH_GREY_MS + 10;
            s.Process(0.016);
            Assert.That(s.StatusLabel.text, Is.EqualTo("OPPONENT LEFT"));
            Assert.That(s.RematchButton.style.opacity.value, Is.EqualTo(0.85f), "modulate (0.55, 0.55, 0.58, 0.85)");
            Assert.That(ResultsRules.REMATCH_GREY_MS, Is.EqualTo(5000));
        }

        [Test]
        public void TheRematchTextsAreTheGodotGamesWords()
        {
            var s = Open(OnlineResult());
            s.RematchButton.EmitPressed();         // (no match behind and no cloud: nothing to send a challenge through)
            Assert.That(s.RematchButton.Disabled, Is.True);
            Assert.That(s.StatusLabel.text, Is.EqualTo("SENDING RIVAL A REMATCH CHALLENGE..."));
            Assert.That(s.Starting, Is.True);
            clock.Ms += ResultsRules.INVITE_DELAY_MS + 10;
            s.Process(0.016);
            Assert.That(s.StatusLabel.text, Is.EqualTo("RIVAL IS NOT ONLINE NOW"));
            Assert.That(s.RematchButton.Disabled, Is.False, "REMATCH again");
            Assert.That(s.RematchButton.Q<Label>("Caption").text, Is.EqualTo("REMATCH"));
        }

        sealed class FakePaid : WolfArena.Server.IPaidResult
        {
            public readonly List<string> Reports = new List<string>();
            public Action<string> OnLine;
            public bool ResultDue(GDict paid) => true;

            public void ReportResult(WolfArena.Server.ServerApi api, long win, bool cheat, Action<string> onLine)
            {
                Reports.Add(win + "|" + cheat);
                OnLine = onLine;
                onLine(WolfArena.Server.ServerApi.WAITING_LINE);
            }
        }

        /// <summary>A paid challenge whose match this is (G1: bound to it, as ServerApi.MatchStarting binds the challenge's own
        /// room match; `bound` false: a match that is not its, such as TRAINING after it).</summary>
        FakePaid PaidRoom(long fee, long team, bool bound = true)
        {
            var api = new WolfArena.Server.ServerApi(null, clock, null, game, log);
            var fake = new FakePaid();
            api.PaidResult = fake;
            typeof(WolfArena.Server.ServerApi).GetProperty("Paid").GetSetMethod(true)
                .Invoke(api, new object[] { new GDict { { "fee", fee }, { "team", team }, { "started", true } } });
            typeof(WolfArena.Server.ServerApi).GetProperty("PaidBound").GetSetMethod(true).Invoke(api, new object[] { bound });
            Services.Register(api);
            return fake;
        }

        [Test]
        public void ThePaidOutcomeLineKeepsItsWordsAndColours()
        {
            Assert.That(Open(Result(true)).PaidLine, Is.Null, "no paid room: no outcome line");
            var paid = PaidRoom(50, 1);
            var s = Open(Result(true));
            Assert.That(paid.Reports, Is.EqualTo(new[] { "1|False" }), "win_team: the paid side (ORANGE 1) won");
            Assert.That(s.PaidLine.text, Is.EqualTo("WAITING FOR THE RESULT..."));
            Assert.That(s.PaidLine.style.color.value, Is.EqualTo(UiKit.TEXT));
            Assert.That(AnyLabel(s, "PAID CHALLENGE  \u00b7  ENTRY 50 COINS"), Is.True, "the caption");
            var gem = s.Q<VisualElement>("PaidGem");
            Assert.That(gem.style.display.value, Is.EqualTo(DisplayStyle.None), "no gem before a win");
            paid.OnLine("+80 DIAMONDS WON");
            Assert.That(s.PaidLine.style.color.value, Is.EqualTo(ResultsScreen.GEM_BLUE));
            Assert.That(gem.style.display.value, Is.EqualTo(DisplayStyle.Flex), "the gem for a prize");
            paid.OnLine("ENTRY LOST");
            Assert.That(s.PaidLine.style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            Assert.That(gem.style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        static bool AnyLabel(VisualElement root, string text) => root.Query<Label>().Where(l => l.text == text).First() != null;

        /// <summary>[sp-coins] F13: results_screen.gd _build_paid's PaidTrophy (34 px) draws PrizeBanner.draw_trophy, 30 high at its
        /// centre with its glint (fmod(_paid_age, GLINT_S)), and once the line says a prize was won, draw_burst's diamonds from that
        /// moment (PaidArt: the HUD banner's own drawings); PaidGem is lobby_coins.gd gem_icon(30) (CoinsDraw.GemIcon). Checked
        /// point by point against PaidArt drawn alone.</summary>
        [Test]
        public void ThePaidTrophyIsThePrizeBannersAndAPrizeBurstsItsDiamonds()
        {
            var paid = PaidRoom(20, 0);
            var s = Open(Result(true));
            var trophy = s.Q<VisualElement>("PaidTrophy");
            Assert.That(trophy, Is.Not.Null, "results_screen.gd: PaidTrophy");
            Assert.That(MinSize(trophy), Is.EqualTo(new Vector2(34f, 34f)));
            var canvas = trophy.Q<Canvas2D>();
            Assert.That(canvas, Is.Not.Null, "drawn on the trophy's canvas");
            var size = new Vector2(34f, 34f);
            Vector2 c = size * 0.5f;
            AssertSameDrawing(canvas, size, ci => PaidArt.DrawTrophy(ci, c, 30f, 0f), "before a win: the trophy alone, its glint at 0");
            paid.OnLine("+80 DIAMONDS WON");
            AssertSameDrawing(canvas, size, ci =>
            {
                PaidArt.DrawTrophy(ci, c, 30f, 0f);
                PaidArt.DrawBurst(ci, c, 0f, true);
            }, "a prize won: the trophy and draw_burst's diamonds from that moment");
            var gem = s.Q<VisualElement>("PaidGem");
            Assert.That(gem.Q<Canvas2D>(), Is.Not.Null, "PaidGem: CoinsDraw.GemIcon's drawing");
            Assert.That(MinSize(gem), Is.EqualTo(new Vector2(30f, 30f)), "gem_icon(30)");
            Assert.That(ResultsScreen.GEM_BLUE, Is.EqualTo(CoinsDraw.GEM_BLUE), "the line of a prize: LobbyCoins.GEM_BLUE");
        }

        // Control.custom_minimum_size as UiLayout.SetCustomMinimumSize keeps it
        static Vector2 MinSize(VisualElement e) => new Vector2(e.style.minWidth.value.value, e.style.minHeight.value.value);

        // `canvas` drawn at `size` gives the same points and colours as `draw` alone
        static void AssertSameDrawing(Canvas2D canvas, Vector2 size, Action<ICanvas2D> draw, string what)
        {
            canvas.Size = size;
            canvas.Rebuild();
            var reference = new Canvas2D { Size = size };
            reference.Draw += draw;
            reference.Rebuild();
            CanvasGeometry got = canvas.Geometry, want = reference.Geometry;
            Assert.That(got.VertexCount, Is.EqualTo(want.VertexCount), what + ": its points");
            Assert.That(got.VertexCount, Is.GreaterThan(0), what + ": something drawn");
            for (int i = 0; i < want.VertexCount; i++)
            {
                Assert.That(got.Positions[i], Is.EqualTo(want.Positions[i]), what + ": point " + i);
                Assert.That(got.Colors[i], Is.EqualTo(want.Colors[i]), what + ": colour " + i);
            }
        }

        [Test]
        public void ThePaidReportNamesTheSideThatWonOrADrawOrAVoidedMatch()
        {
            var paid = PaidRoom(10, 0);
            Open(Result(true));
            Open(Result(false));
            Open(Result(false, true));
            Open(Result(true, false, true));
            Assert.That(paid.Reports, Is.EqualTo(new[] { "0|False", "1|False", "-1|False", "-1|True" }),
                "BLUE 0 when the paid side won, ORANGE 1 when it lost, -1 for a draw or a voided match");
        }

        [Test]
        public void APaidChallengesResultComesOnlyFromItsOwnMatch()
        {
            // G1, the paid guard: TRAINING (or any match not bound to the challenge) after a paid challenge started shows no
            // paid plate and reports nothing; a local result never does, even while the challenge's match is bound
            var paid = PaidRoom(30, 0, false);
            var s = Open(Result(true));
            Assert.That(s.PaidLine, Is.Null, "not the challenge's match: no outcome line");
            Assert.That(s.Q<VisualElement>("PaidOutcome"), Is.Null);
            Assert.That(paid.Reports, Is.Empty, "and no result for it");
            paid = PaidRoom(30, 0);                                  // (a new server in its place: bound)
            var local = Result(true);
            local["local"] = true;
            s = Open(local);
            Assert.That(s.PaidLine, Is.Null, "a local match (a bot, TRAINING): no outcome line");
            Assert.That(paid.Reports, Is.Empty);
            Open(Result(true));
            Assert.That(paid.Reports, Is.EqualTo(new[] { "0|False" }), "the challenge's own match: its result, once");
        }

        /// <summary>The network: every request kept, none answered.</summary>
        sealed class SilentHttp : IHttp
        {
            public readonly List<HttpReq> Sent = new List<HttpReq>();

            public void Send(HttpReq req, Action<HttpResp> done) => Sent.Add(req);
        }

        /// <summary>A phone with its key, whose room's START came (code Started) until the ticket client leaves the room.</summary>
        sealed class TicketPhone : ICloudLink
        {
            public string Started = "1";
            public string MyId => "a0000000000000000000000000000001";
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "c2ln";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => Started;
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => new GDict();
        }

        [Test]
        public void TheRefereesPaidMatchShowsItsPlateAndReadsTheResultOnce()
        {
            // G1 (the critic's C1 case): the referee's paid match has no relay session; bound when it starts (its room's START
            // came), it stays the challenge's once the ticket client left the room: the plate, one GET, no vote
            string urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", "http://127.0.0.1:47841");     // (a local test address: SilentHttp sends nothing)
            try
            {
                var http = new SilentHttp();
                var phone = new TicketPhone();
                var api = new WolfArena.Server.ServerApi(http, clock, files, game, log) { Cloud = phone, PaidResult = new WolfArena.Server.RefereeResult() };
                typeof(WolfArena.Server.ServerApi).GetProperty("Paid").GetSetMethod(true).Invoke(api, new object[]
                    { new GDict { { "tid", "t5" }, { "fee", 20L }, { "role", "player" }, { "code", "1" }, { "started", true }, { "team", 1L } } });
                api.MatchStarting(phone);
                phone.Started = "";
                Services.Register(api);
                Assert.That(api.ResultDue(), Is.True, "bound: its result is due");
                var s = Open(Result(true));
                Assert.That(s.PaidLine, Is.Not.Null, "the outcome plate");
                Assert.That(s.PaidLine.text, Is.EqualTo("WAITING FOR THE RESULT..."));
                Assert.That(http.Sent.Count, Is.EqualTo(1), "one read");
                Assert.That(http.Sent[0].Method, Is.EqualTo("GET"));
                StringAssert.EndsWith("/v1/t/t5", http.Sent[0].Url, "GET /v1/t/<tid>, never POST /result");
                Assert.That(api.PaidBound || api.ResultDue(), Is.False, "reported: unbound, nothing more due");
                Assert.That(Open(Result(true)).PaidLine, Is.Null, "a second results screen shows and reads nothing");
                Assert.That(http.Sent.Count, Is.EqualTo(1));
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            }
        }

        // ---------------------------------------------------------------- the hero (results_screen.gd _build_hero_view)

        /// <summary>A hero that writes down what the screen asks of it.</summary>
        sealed class FakeHero : IHeroView
        {
            public readonly List<string> Calls = new List<string>();
            public void Show(VisualElement box, bool victory, string bundle, string victoryClip) =>
                Calls.Add((box != null ? box.name : "no box") + "|" + (victory ? "victory" : "calm") + "|" + bundle + "|" + victoryClip);
            public void SetActive(bool on) => Calls.Add(on ? "on" : "off");
            public void Dispose() => Calls.Add("disposed");
        }

        [Test]
        public void TheVictoryClipIsTheWardrobesPoseOrTheGamesOwn()
        {
            var p = new GDict();
            Assert.That(ResultsScreen.VictoryClip(p), Is.EqualTo("victory_pose"), "no pose chosen: the game's own");
            p["victory_pose"] = "";
            Assert.That(ResultsScreen.VictoryClip(p), Is.EqualTo("victory_pose"), "\"\" = the game's own choice");
            p["victory_pose"] = "victory";
            Assert.That(ResultsScreen.VictoryClip(p), Is.EqualTo("victory"));
            p["victory_pose"] = "victory_pose";
            Assert.That(ResultsScreen.VictoryClip(p), Is.EqualTo("victory_pose"));
            p["victory_pose"] = "dance";
            Assert.That(ResultsScreen.VictoryClip(p), Is.EqualTo("victory_pose"), "not a VICTORY_POSES clip");
            p["victory_pose"] = "VICTORY";
            Assert.That(ResultsScreen.VictoryClip(p), Is.EqualTo("victory_pose"), "compared as written");
            p["victory_pose"] = 1L;
            Assert.That(ResultsScreen.VictoryClip(p), Is.EqualTo("victory_pose"));
            p["victory_pose"] = null;
            Assert.That(ResultsScreen.VictoryClip(p), Is.EqualTo("victory_pose"), "String(null) is \"<null>\"");
            Assert.That(ResultsScreen.VictoryClip(null), Is.EqualTo("victory_pose"));
        }

        [Test]
        public void TheHeroWearsTheProfilesOutfitInTheWardrobesVictoryPose()
        {
            game.Profile["bundle"] = "desert";
            game.Profile["victory_pose"] = "victory";
            var won = new FakeHero();
            ResultsScreen.HeroFactory = () => won;
            var s = Open(Result(true));
            Assert.That(won.Calls, Is.EqualTo(new[] { "HeroView|victory|desert|victory", "on" }), "filmed while page 1 shows");
            Assert.That(s.Q<VisualElement>("Page1").Q<VisualElement>("HeroView"), Is.Not.Null, "the hero's box is on page 1");
            game.Profile["victory_pose"] = "";
            var lost = new FakeHero();
            ResultsScreen.HeroFactory = () => lost;
            Open(Result(false));
            Assert.That(lost.Calls, Is.EqualTo(new[] { "HeroView|calm|desert|victory_pose", "on" }), "a defeat stands calm");
            var drawn = new FakeHero();
            ResultsScreen.HeroFactory = () => drawn;
            Open(Result(false, true));
            Assert.That(drawn.Calls, Is.EqualTo(new[] { "HeroView|calm|desert|victory_pose", "on" }), "so does a draw");
            s.ShowPage(2);
            Assert.That(won.Calls[won.Calls.Count - 1], Is.EqualTo("off"), "page 2: the hero is not filmed");
        }

        [Test]
        public void TheModelHeroKeepsGodotsStageAndMakesNothingOutsidePlay()
        {
            Assert.That(ModelHeroView.MODEL_YAW, Is.EqualTo(Mathf.PI - 0.15f), "faces the camera, a little turned");
            Assert.That(GodotSpace.YawToUnityDeg(ModelHeroView.MODEL_YAW), Is.EqualTo(-171.4056f).Within(1e-3f));
            Assert.That(ModelHeroView.KEY_ENERGY, Is.InRange(0.6f, 1f), "ours, less than Godot's 1.25: white cloth keeps its folds");
            Assert.That(ModelHeroView.KEY_FROM, Is.EqualTo(new Vector3(2f, 3f, 3f)));
            Assert.That(ModelHeroView.RIM_ENERGY, Is.EqualTo(3f));
            Assert.That(ModelHeroView.RIM_RANGE, Is.EqualTo(6f));
            Assert.That(CapsuleHeroView.FOV, Is.EqualTo(36f));
            var hero = new ModelHeroView();
            var box = new VisualElement { name = "HeroView" };
            hero.Show(box, true, "default", "victory_pose");      // (edit mode: no stage, no picture)
            Assert.That(hero.Root, Is.Null);
            Assert.That(hero.Target, Is.Null);
            Assert.That(hero.Model, Is.Null);
            hero.SetActive(false);
            hero.Dispose();
            hero.Dispose();
        }

        // ---------------------------------------------------------------- the match's end to its results

        [Test]
        public void TheMatchScreensOpenTheResultsAndLobbyLeavesForTheLobby()
        {
            var host = new GameObject("results host");
            try
            {
                var screens = new MatchScreens(host.AddComponent<ResultsHost>());
                ResultsScreen.HeroFactory = () => null;
                screens.ShowResults(Result(true), null);
                Assert.That(screens.ResultsView, Is.Not.Null);
                Assert.That(screens.ResultsView.Page, Is.EqualTo(1));
                screens.Back();                                  // (page 1: back is the lobby)
                Assert.That(flow.Count("goto_lobby"), Is.EqualTo(1));
                screens.ShowResults(Result(false), null);        // (once: a second call changes nothing)
                Assert.That(screens.ResultsView.Kind, Is.EqualTo("victory"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        /// <summary>_hide_match_hud: the match's HUD, the end's banner with it, is hidden under the results. A menu open as the
        /// match ends is closed first (arena.gd _show_results), which shows the HUD again: the results still hide it.</summary>
        [Test]
        public void TheResultsHideTheMatchsHud()
        {
            Func<IHud, bool> shownWas = PauseMenu.HudShown;
            Action<IHud, bool> showWas = PauseMenu.ShowHud;
            var root = new GameObject("results over a match");
            var camera = new GameObject("results over a match camera", typeof(Camera)).GetComponent<Camera>();
            try
            {
                var hud = new HudEditorTests.EditorHud();
                bool visible = true;
                PauseMenu.HudShown = h => ReferenceEquals(h, hud) && visible;
                PauseMenu.ShowHud = (h, on) =>
                {
                    Assert.That(h, Is.SameAs(hud), "the match's HUD");
                    visible = on;
                };
                Arena arena = Arena.Create(root.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, false);
                var screens = new MatchScreens(root.AddComponent<ResultsHost>());
                screens.OpenPause(arena, null);
                Assert.That(visible, Is.False, "under the menu");
                screens.ClosePause();
                Assert.That(visible, Is.True, "back as the menu closes");
                screens.ShowResults(Result(true), arena);
                Assert.That(visible, Is.False, "gone under the results");
                Assert.That(hud.MatchOver, Is.True);
            }
            finally
            {
                PauseMenu.HudShown = shownWas;
                PauseMenu.ShowHud = showWas;
                foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
                    UnityEngine.Object.DestroyImmediate(r.sharedMaterial);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
        }

        sealed class ResultsHost : MonoBehaviour { }
    }
}
