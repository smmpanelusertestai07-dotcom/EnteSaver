// tests only: Assets/WolfArena/Tests/UI/MatchCardTests.cs (EditMode, WolfArena.UI.Tests).
// The match's own card on the loading screen (loading.gd _build_match) in a live panel:
//   its place   beside where Godot 4.7 puts it: MatchCard, MatchChips, each chip and MatchDesc of main's loading.gd, read with
//               get_global_rect in a headless run at 1280 x 720 and 1600 x 720 (the same on both: it stands on the left; how far
//               down is ours, LoadingTests.WhereWhatAndHowFarStandAtTheLowerLeft)
//   its names   whom an online DUO's or SQUAD's card names (team_info, which read the session's roster there; here
//               Searches.PlayersOf: the group or room this phone sits in, the match server's list of a room's players)
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class MatchCardTests
    {
        const string LONG = "WWWWWWWWWWWWWW";     // the longest name a player can have, in the widest letter (NAME_MAX)

        // Godot's card for each match: its height, each chip's words, x, width and row, the lines of the sentence under them
        // (the dummy's last chip said NO ZONE, 65 px wide: Tools/ported_from/flood_ring.txt)
        static readonly (string match, float height, (string words, float x, float width, int row)[] chips, int lines)[] GODOT =
        {
            ("training", 100f, new[] { ("FIRST TO 5", 60f, 75f, 0), ("1 VS BOT", 139f, 64f, 0), ("BOT: NORMAL", 207f, 92f, 0) }, 1),
            ("dummy", 100f, new[] { ("TARGET DUMMY", 60f, 105f, 0), ("ENDLESS HP", 169f, 86f, 0), ("NO FLOOD", 259f, 71f, 0) }, 1),
            ("squad training", 154f, new[] { ("FIRST TO 4", 60f, 76f, 0), ("4 VS 4", 140f, 53f, 0), ("VS BOTS", 197f, 64f, 0), ("BOT: NORMAL", 60f, 92f, 1) }, 2),
            ("squad, nobody found", 133f, new[] { ("FIRST TO 4", 60f, 76f, 0), ("4 VS 4", 140f, 53f, 0), ("VS BOTS", 197f, 64f, 0), ("BOT: NORMAL", 60f, 92f, 1) }, 1),
            ("duo with a friend", 154f, new[] { ("FIRST TO 4", 60f, 76f, 0), ("2 VS 2", 140f, 51f, 0), ("WITH " + LONG + " VS BOTS", 60f, 257f, 1) }, 2),
            ("duo against one", 154f, new[] { ("FIRST TO 4", 60f, 76f, 0), ("2 VS 2", 140f, 51f, 0), ("VS " + LONG, 60f, 193f, 1) }, 2),
        };
        const float CARD_X = 48f, CARD_W = 304f, INSIDE_X = 60f, INSIDE_W = 280f, ROW = 32f;     // (a chip's 28 px and the 4 under it)

        UiFonts fonts;
        GameState game;
        Cloud cloud;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Searches.ResetForTests();
            fonts = new UiFonts();
            var clock = new FakeClock();
            var log = new FakeLog();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IClock>(clock);
            Services.Register<ILog>(log);
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            game.Profile["name"] = "ASHA";
            game.PickBotLevel(1);                          // (the goldens' bot is NORMAL; a new player's first ones are easy: BotLadder)
            Services.Register(game);
            cloud = new Cloud(null, clock, null, null, null, null) { MyId = "a", Status = "online" };
            Services.Register(cloud);
            Loading.Session = null;
            Loading.DelayForTest = 0.0;
            Loading.TopicForTest = "rounds";
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
        }

        [TearDown]
        public void TearDown()
        {
            Loading.TopicForTest = "";
            Loading.Session = null;
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        // ------------------------------------------------------------------------------------- its place

        void Load(string match)
        {
            game.Practice = match == "dummy";
            GDict Team(long team, string name) => new GDict { ["slot"] = team * 2 + 1, ["team"] = team, ["bot"] = false, ["name"] = name };
            GDict Online(GDict other) => new GDict
            {
                ["size"] = 2L, ["online"] = true, ["mode_id"] = "duo", ["my_slot"] = 0L,
                ["roster"] = new List<object> { new GDict { ["slot"] = 0L, ["team"] = 0L, ["bot"] = false, ["name"] = "ME" }, other },
            };
            game.TeamMatch = match == "squad training" ? LobbyRules.OfflineMatch(4, "training", 1, "ME", "")
                : match == "squad, nobody found" ? LobbyRules.OfflineMatch(4, "squad", 1, "ME", "")
                : match == "duo with a friend" ? Online(Team(0, LONG)) : match == "duo against one" ? Online(Team(1, LONG)) : new GDict();
        }

        static Loading Show(GodotWindow window, int w, int h = 720)
        {
            var over = new VisualElement();
            window.Show(over);
            Loading card = Loading.StartMatch(over, new Vector2(w, h));
            window.LayOut();
            return card;
        }

        [TestCase(1280)]
        [TestCase(1600)]
        public void TheCardAndItsChipsStandWhereGodotPutsThem(int w)
        {
            var wrong = new StringBuilder();
            foreach (var g in GODOT)
            {
                Load(g.match);
                using var window = new GodotWindow(fonts, w, 720);
                Loading l = Show(window, w);
                void Near(string what, float got, float godots, float within = 1.5f)
                {
                    if (Mathf.Abs(got - godots) > within)
                        wrong.AppendLine(g.match + ": " + what + " " + got + ", Godot's " + godots);
                }
                Rect card = l.Q("MatchCard").worldBound, desc = l.Q("MatchDesc").worldBound, box = l.Q("MatchChips").worldBound;
                Near("the card's x", card.x, CARD_X);
                Near("the card's width", card.width, CARD_W);
                Near("the card's height", card.height, g.height, 6f);         // (the two engines' line heights: 1 to 3 px a line)
                var chips = new List<VisualElement>(l.Q("MatchChips").Children());
                Assert.That(chips.Count, Is.EqualTo(g.chips.Length), g.match);
                for (int i = 0; i < chips.Count; i++)
                {
                    Rect r = chips[i].worldBound;
                    Assert.That(chips[i].Q<Label>().text, Is.EqualTo(g.chips[i].words), g.match);
                    Near(g.chips[i].words + "'s x", r.x, g.chips[i].x);
                    Near(g.chips[i].words + "'s width", r.width, g.chips[i].width);
                    Near(g.chips[i].words + "'s y under the first row", r.y - box.y, g.chips[i].row * ROW);
                }
                Near("the sentence's x", desc.x, INSIDE_X);
                Near("the sentence's width", desc.width, INSIDE_W);
                Near("the sentence's y under the first row", desc.y - box.y, (g.chips[g.chips.Length - 1].row + 1) * ROW);
                Near("the sentence's height", desc.height, g.lines == 1 ? 19f : 41f, 6f);
                float diagram = l.Q("TeachCard").worldBound.x;
                if (card.xMax > diagram)
                    wrong.AppendLine(g.match + ": the card lies " + (card.xMax - diagram) + " px over the diagram");
            }
            Assert.That(wrong.ToString(), Is.EqualTo(""));
        }

        [TestCase(1280, 720)]           // 16:9
        [TestCase(1600, 720)]           // 20:9
        [TestCase(1280, 960)]           // 4:3 (the canvas grows downward: project.godot's stretch aspect "expand")
        public void WithTheLongestNamesEveryMatchsCardStaysInItsPlace(int w, int h)
        {
            var wrong = new StringBuilder();
            Together(4, ("a", "ASHA", 0, 0), ("b", LONG, 0, 1), ("c", LONG, 1, 4), ("d", LONG, 1, 5));
            var matches = new (string what, string badge, string last, Action load)[]
            {
                ("a duel online", "1 VS 1", "VS " + LONG, () => game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Solo), LONG)),
                ("a duel without internet", "1 VS 1", "VS " + LONG, () => { game.Online = true; Loading.Session = () => (LONG, true); }),
                ("a DUO of a group or a room, paid or not", "DUO", "VS " + LONG, () => game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Duo))),
                ("a SQUAD of a group or a room, paid or not", "SQUAD", "VS " + LONG, () => game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Squad))),
                ("the TRAINING GROUND", "SQUAD", "BOT: NORMAL", () => Load("squad training")),
                ("a search that found nobody", "SQUAD", "BOT: NORMAL", () => Load("squad, nobody found")),
            };
            foreach (var m in matches)
            {
                game.TeamMatch = new GDict();
                game.Online = false;
                Loading.Session = null;
                m.load();
                using var window = new GodotWindow(fonts, w, h);
                Loading l = Show(window, w, h);
                Assert.That(l.Q<Label>("MatchBadge").text.Trim(), Is.EqualTo(m.badge), m.what);
                VisualElement box = l.Q("MatchChips");
                Assert.That(box[box.childCount - 1].Q<Label>().text, Is.EqualTo(m.last), m.what);
                Rect card = l.Q("MatchCard").worldBound;
                void Inside(string what, Rect r)
                {
                    if (r.xMin < INSIDE_X - 0.5f || r.xMax > INSIDE_X + INSIDE_W + 0.5f || r.yMin < card.yMin || r.yMax > card.yMax)
                        wrong.AppendLine(m.what + ": " + what + " " + r + " leaves the card " + card);
                }
                foreach (VisualElement chip in box.Children())
                    Inside(chip.Q<Label>().text, chip.worldBound);
                Inside("the sentence", l.Q("MatchDesc").worldBound);
                if (Mathf.Abs(card.x - CARD_X) > 1.5f || Mathf.Abs(card.width - CARD_W) > 1.5f)
                    wrong.AppendLine(m.what + ": the card's place is " + card);
                if (card.xMax > l.Q("TeachCard").worldBound.x || card.yMax > l.Q("ProgressLine").worldBound.y - 40f)
                    wrong.AppendLine(m.what + ": the card " + card + " lies over the diagram or the water at the foot");
            }
            Assert.That(wrong.ToString(), Is.EqualTo(""));
        }

        // ------------------------------------------------------------------------------------- its names

        // the group or room this phone (ASHA, "a") sits in: each "id name team slot", in the order they came
        void Together(long size, params (string id, string name, long team, long slot)[] members)
        {
            var list = new List<object>();
            foreach (var m in members)
                list.Add(new GDict { ["id"] = m.id, ["name"] = m.name, ["bundle"] = "default", ["team"] = m.team, ["slot"] = m.slot });
            cloud.Group = new GDict { ["gid"] = "g1", ["leader"] = members[0].id, ["size"] = size, ["members"] = list };
        }

        static MatchSeat Seat(MatchMode mode) => new MatchSeat { Room = "room_1", Mode = (int)mode, Url = TicketDesk.SEAT_URL, Ticket = "payload.mac" };

        // the chips of the match's card as the player reads them
        static string Chips()
        {
            Loading card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
            var chips = new List<string>();
            card.Q("MatchChips").Query<Label>().ForEach(l => chips.Add(l.text));
            return string.Join(", ", chips);
        }

        [Test]
        public void AGroupsQuickDuoNamesTheFriend()
        {
            Together(2, ("a", "ASHA", 0, 0), ("b", "RAVI", 0, 1));
            game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Duo));
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, WITH RAVI, VS PLAYER"), "two strangers on the other side; nobody there is a bot");
        }

        [Test]
        public void ARoomsCardNamesATeammateAndAPlayerOfTheOtherSide()
        {
            // (team_info goes through the roster by slot: the last one of each side is the one it names)
            Together(4, ("c", "KIRAN", 1, 5), ("a", "ASHA", 0, 1), ("d", "MEERA", 1, 4), ("b", "RAVI", 0, 2), ("e", "DEV", 0, 0));
            game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Squad), "KIRAN");
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 4 VS 4, WITH RAVI, VS KIRAN"));
            cloud.MyId = "d";
            game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Squad), "KIRAN");
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 4 VS 4, WITH KIRAN, VS RAVI"), "from the other side");
            Together(2, ("a", "ASHA", 0, 0), ("b", "RAVI", 1, 2));
            cloud.MyId = "a";
            game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Duo), "RAVI");
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, VS RAVI"), "one player a side in a DUO room");
        }

        [Test]
        public void AGuestWhoseHostClosedTheRoomFirstReadsTheNamesTheMatchServerSaid()
        {
            // The usual order: the host has its seat first and closes its room, so the guest is in no group any more as its own
            // seat comes. Its ticket's last wait answer has the room's players with their sides.
            var desk = new TicketDesk();
            MatchSearch ticket = desk.NewSearch();
            ticket.Start(RoomTicket.CodeBody("123456", 1, false, ""));
            GDict Member(string name, long team, bool owner) => new GDict { ["name"] = name, ["team"] = team, ["owner"] = owner };
            void Wait(params object[] members) => desk.Answer(new ServerReply
            {
                Ok = true,
                Data = new GDict { ["wait"] = true, ["retry_ms"] = 500L, ["code"] = "123456", ["owner"] = false, ["members"] = new List<object>(members) },
            });
            void Seated(long slot, long team) => desk.Answer(new ServerReply
            {
                Ok = true,
                Data = new GDict
                {
                    ["room"] = "c-1", ["slot"] = slot, ["team"] = team, ["mode"] = (long)MatchMode.Duo, ["url"] = TicketDesk.SEAT_URL, ["ticket"] = "payload.mac",
                },
            });
            Wait(Member("KIRAN", 0, true), Member("ASHA", 1, false), Member("MEERA", 0, false), Member("RAVI", 1, false));
            ticket.Process(0.5);
            Seated(1, 1);
            Assert.That(ticket.Seat, Is.Not.Null);
            game.TeamMatch = Searches.SeatMatch(ticket.Seat, "KIRAN");     // (the host's name: all RoomTickets still has)
            Searches.Hand(ticket);
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, WITH RAVI, VS MEERA"));
            game.Profile["name"] = "ASHA2";                                // (a name the match server does not have: its place says who it is)
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, WITH RAVI, VS MEERA"));
            Searches.ResetForTests();
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, VS PLAYER"), "the scene took the seat: the next card's search finds others");
        }

        [Test]
        public void AQuickMatchsCardNamesTheStrangersItsSeatNames()
        {
            // (the match server's words, the last of each side by slot: matchmaker.js lastName; cleaned here as every name)
            MatchSeat seat = Seat(MatchMode.Squad);
            seat.With = "meera!";
            seat.Vs = "KABIR";
            game.TeamMatch = Searches.SeatMatch(seat, "KABIR");
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 4 VS 4, WITH MEERA, VS KABIR"), "a player alone in the quick search");
            Together(2, ("a", "ASHA", 0, 0), ("b", "RAVI", 0, 1));
            seat = Seat(MatchMode.Duo);
            seat.Vs = "KABIR";
            game.TeamMatch = Searches.SeatMatch(seat, "RAVI");             // (RoomTickets.OtherPlayer: a group's only other player)
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, WITH RAVI, VS KABIR"), "a friend is in the team, never on the other side");
            seat.With = "RAVI";
            game.TeamMatch = Searches.SeatMatch(seat, "RAVI");
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, WITH RAVI, VS KABIR"));
            cloud.Group = new GDict();
            seat.With = seat.Vs = "";
            game.TeamMatch = Searches.SeatMatch(seat);
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, VS PLAYER"), "players without a name, or a match server from before it");
        }

        [Test]
        public void AloneOrInANewSearchTheCardNamesNobody()
        {
            game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Squad));
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 4 VS 4, VS PLAYER"), "a player alone in the quick search: strangers");
            Together(2, ("a", "ASHA", 0, 0), ("b", "RAVI", 0, 1));
            game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Duo));
            Assert.That(Chips(), Does.Contain("WITH RAVI"));
            game.TeamMatch.Erase("vs");                                    // (nobody's name known)
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, VS PLAYER"));
            Together(2, ("a", "ASHA", 0, 0), ("b", "", 0, 1));
            game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Duo));
            Assert.That(Chips(), Is.EqualTo("FIRST TO 4, 2 VS 2, VS PLAYER"), "a friend without a name");
        }

        [Test]
        public void TwoLongNamesStayInsideTheCard()
        {
            Together(2, ("a", "ASHA", 0, 0), ("b", LONG, 0, 1), ("c", LONG, 1, 2));
            game.TeamMatch = Searches.SeatMatch(Seat(MatchMode.Duo));
            using var window = new GodotWindow(fonts, 1280, 720);
            Loading l = Show(window, 1280);
            Rect card = l.Q("MatchCard").worldBound;
            Assert.That(card.width, Is.EqualTo(CARD_W).Within(1.5f));
            Assert.That(l.Q("MatchChips").childCount, Is.EqualTo(4));
            foreach (VisualElement chip in l.Q("MatchChips").Children())
            {
                Assert.That(chip.worldBound.xMax, Is.LessThanOrEqualTo(INSIDE_X + INSIDE_W + 0.5f), chip.Q<Label>().text);
                Assert.That(card.Contains(chip.worldBound.center), Is.True, chip.Q<Label>().text);
            }
            Assert.That(card.yMax, Is.LessThan(l.Q("ProgressLine").worldBound.y - 40f), "well over the water at the foot");
        }
    }
}
