// rematch lane, tests only: Assets/WolfArena/Tests/UI/ResultsSidesTests.cs (EditMode, WolfArena.UI.Tests).
// results_screen.gd _pick_sides, side_names and tagline: page 2 names the two sides of a match, page 1 has a line under the
// title, and every phone of the match shows the same name for the same side. A 1 vs 1 has the two players' own names there (not as
// Godot, which gave each of them a team's name). Held:
//   the live game's    the names and the line of a number, and the number of a match (cloud.gd match_seed of the room's keys),
//                      are the ones the Godot game's own functions give (Goldens/UI/results_sides.json, made by
//                      make_results_sides.gd)
//   the match server   every phone of a match has the number from its seat's room id (OnlineRematch.MatchSeed): one line under the
//                      title; the four of a DUO one pair of names, each phone's own side (its seat's: OnlineRematch.Side) first
//   the small line     VS and the other side's name, the one that stands beside the score
//   a custom room      the same names as every online match, not the room's BLUE and ORANGE (not as Godot: the own side's bar is
//                      blue and the other's orange on every phone, so half of the players read ORANGE on the blue bar)
//   without internet   the number of the session the two phones play over (Arena.GameSession)
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public class ResultsSidesTests
    {
        const string ROOM = "q-0123456789abcdef01234567";      // (the golden's first match: RED FANGS, GHOST PACK)

        UiFonts fonts;
        MemRelay.Phone p;
        GDict golden;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(new FakeLog());
            Services.Register<IPlatform>(new FakePlatform { RefreshRate = 60f });
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ResultsScreen.HeroFactory = () => null;
            var relay = new MemRelay();
            p = relay.Add("A", 1, "LEADA");
            Services.Register<IClock>(relay.Clock);
            Services.Register(p.C);
            Services.Register(p.Game);
            golden = Golden();
        }

        [TearDown]
        public void TearDown()
        {
            Arena.GameSession = null;
            ResultsScreen.HeroFactory = () => new CapsuleHeroView();
            Services.Reset();
            fonts.Dispose();
        }

        static GDict Golden()
        {
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "no Goldens folder above the run's");
            return (GDict)GodotJson.ParseString(File.ReadAllText(Path.Combine(dir, "Goldens", "UI", "results_sides.json")));
        }

        static List<object> Rows(GDict g, string key) => (List<object>)g[key];

        /// <summary>Three of the Godot game's names said a colour, which was the wrong one on half of the phones: they have others in
        /// their places of the list, so every number still gives the same two places.</summary>
        static readonly Dictionary<string, string> RENAMED = new Dictionary<string, string>
        {
            { "RED FANGS", "RIVER FANGS" }, { "CRIMSON OWLS", "NIGHT OWLS" }, { "JADE SCORPIONS", "STONE SCORPIONS" },
        };

        static string[] Names(GDict row) => Rows(row, "names").ConvertAll(o => RENAMED.TryGetValue((string)o, out string now) ? now : (string)o).ToArray();

        static long SeedOf(GDict row) => long.Parse((string)row["seed"], System.Globalization.CultureInfo.InvariantCulture);

        static void SameAsGodot(GDict row, long seed)
        {
            string say = "seed " + row["seed"];
            Assert.That(ResultsRules.SideNames(seed), Is.EqualTo(Names(row)), say);
            var lines = (GDict)row["lines"];
            foreach (string kind in new[] { "victory", "defeat", "draw", "invalid" })
                Assert.That(ResultsRules.Tagline(kind, seed), Is.EqualTo(lines[kind]), say + " " + kind);
        }

        [Test]
        public void TheNamesAndTheLineOfANumberAreTheGodotGames()
        {
            List<object> rows = Rows(golden, "names");
            Assert.That(rows.Count, Is.GreaterThan(15));
            foreach (object o in rows)
                SameAsGodot((GDict)o, SeedOf((GDict)o));
        }

        [Test]
        public void AMatchServersRoomGivesTheNumberGodotMakesWithItsKeys()
        {
            List<object> rows = Rows(golden, "matches");
            Assert.That(rows.Count, Is.GreaterThan(3));
            foreach (object o in rows)
            {
                var row = (GDict)o;
                string id = (string)row["id"];
                Assert.That(MatchTalkKeys.Room(id), Is.EqualTo(row["room"]), "the talk room of " + id);
                Assert.That(GStr.HexEncode(MatchTalkKeys.Mac(id)), Is.EqualTo(row["mac"]));
                long? seed = new OnlineRematch(null) { RoomId = () => id }.MatchSeed("sides");
                Assert.That(seed, Is.EqualTo(SeedOf(row)), id);
                SameAsGodot(row, seed.Value);
            }
            Assert.That(new OnlineRematch(null).MatchSeed("sides"), Is.Null, "no seat's room");
            Assert.That(new OnlineRematch(null) { RoomId = () => "" }.MatchSeed("sides"), Is.Null);
        }

        // ------------------------------------------------------------------ the results of one phone of a match

        // the match server's view of the phone on `slot` of a room of `size` a side
        static MatchView View(int slot, int size, int winner)
        {
            var v = new MatchView();
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = (byte)slot, Team = (byte)(slot / size),
                Mode = (byte)(size == 1 ? MatchMode.Solo : MatchMode.Duo), Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz,
                SnapEvery = 2, InputBatch = 2, MaxPlayers = 8, Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100,
                Jump = 100, GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(v.OnWelcome(in w, 0), Is.True);
            var m = new MatchRoomMessage();
            m.Clear();
            m.Type = RoomMsg.Result;
            m.Result.Winner = (byte)winner;
            m.Result.Reason = (byte)ResultReason.RoundsWon;
            v.OnMessage(m, 0);
            return v;
        }

        // its results: numbers of its own on every phone, as a match gives them
        ResultsScreen Results(int slot, int size, IServerRematch server, bool won, bool left = false)
        {
            p.Game.Online = true;
            p.Game.TeamMatch = new GDict { { "size", (long)size }, { "online", true }, { "mode_id", size == 1 ? "solo" : "duo" } };
            var s = new ResultsScreen { Server = server };
            new VisualElement().Add(s);
            s.Setup(new GDict
            {
                { "won", won }, { "draw", false }, { "invalid", false }, { "kills", (long)slot }, { "damage", 100L * slot }, { "headshots", 0L },
                { "accuracy", 40.0 }, { "time", 140.0 + slot }, { "xp", 200L }, { "enemy", "PLAYER " + (3 - slot) }, { "enemy_id", "" },
                { "mode", "LONE WOLF" }, { "mode_id", "lonewolf" }, { "team", size > 1 }, { "size", (long)size }, { "map", "CARGO CAGE" }, { "weapon", "M4" },
                { "score_player", won ? 5L : 1L }, { "score_bot", won ? 1L : 5L }, { "hp_left", 50L }, { "difficulty", "ONLINE" }, { "taken", 150L },
                { "deaths", 1L }, { "assists", 0L }, { "local", false }, { "opponent_left", left },
            }, null, new Vector2(1280f, 720f));
            return s;
        }

        static string[] Sides(ResultsScreen s) => new[] { s.Q<Label>("SideName_0").text, s.Q<Label>("SideName_1").text };

        // the small line under the map: VS and whom
        static string Versus(ResultsScreen s) => s.Q("Head").Query<Label>().ToList().Find(l => l.text.StartsWith("VS ", StringComparison.Ordinal)).text;

        OnlineRematch Server(MatchView v, string room) => new OnlineRematch(null) { ViewOf = () => v, RoomId = () => room };

        [Test]
        public void AOneVsOneHasTheTwoPlayersNamesOnBothPhonesEachOnesOwnFirst()
        {
            var lines = (GDict)((GDict)Rows(golden, "matches")[0])["lines"];
            p.Game.Profile["name"] = "Player 2";
            ResultsScreen a = Results(0, 1, Server(View(0, 1, 0), ROOM), true);
            Assert.That(Sides(a), Is.EqualTo(new[] { "PLAYER 2", "PLAYER 3" }), "nobody plays for a team here");
            Assert.That(Versus(a), Is.EqualTo("VS PLAYER 3  ·  ONLINE"));
            Assert.That(a.Q("SideHead_0").Q<Label>().text, Is.EqualTo("PLAYER 2"), "over the own row");
            Assert.That(a.Tagline, Is.EqualTo(lines["victory"]));
            p.Game.Profile["name"] = "Player 3";
            ResultsScreen b = Results(1, 1, Server(View(1, 1, 0), ROOM), false);
            Assert.That(Sides(b), Is.EqualTo(new[] { "PLAYER 3", "PLAYER 2" }), "the other phone: its own first");
            Assert.That(Versus(b), Is.EqualTo("VS PLAYER 2  ·  ONLINE"));
            Assert.That(b.Tagline, Is.EqualTo(lines["defeat"]), "the line of the same number");
        }

        [Test]
        public void ATeamHasOneNameOnTheWholePageAndAPlayerWhoLeftHasHisOwn()
        {
            string[] pair = Names((GDict)Rows(golden, "matches")[0]);
            ResultsScreen s = Results(0, 2, Server(View(0, 2, 0), ROOM), true);
            Assert.That(Versus(s), Is.EqualTo("VS " + pair[1] + "  ·  ONLINE"), "the name beside the score, not another one");
            Assert.That(s.Q("SideHead_0").Q<Label>().text, Is.EqualTo(pair[0]));
            Assert.That(s.Q("SideHead_1").Q<Label>().text, Is.EqualTo(pair[1]));
            Assert.That(Results(0, 2, Server(View(0, 2, 0), ROOM), true, true).Q<Label>("OpponentLeft").text, Does.StartWith(pair[1] + " LEFT THE MATCH"));
            Assert.That(Results(0, 1, Server(View(0, 1, 0), ROOM), true, true).Q<Label>("OpponentLeft").text, Does.StartWith("PLAYER 3 LEFT THE MATCH"));
        }

        [Test]
        public void TheFourPhonesOfADuoShowTheSameNamesTheirOwnSideFirst()
        {
            string[] pair = Names((GDict)Rows(golden, "matches")[0]);
            for (int slot = 0; slot < 4; slot++)
            {
                ResultsScreen s = Results(slot, 2, Server(View(slot, 2, 0), ROOM), slot < 2);
                Assert.That(Sides(s), Is.EqualTo(slot < 2 ? pair : new[] { pair[1], pair[0] }), "slot " + slot);
            }
        }

        [Test]
        public void ACustomRoomsMatchHasTheNamesOfEveryOnlineMatchAndNoColourWords()
        {
            string[] pair = Names((GDict)Rows(golden, "matches")[0]), swapped = { pair[1], pair[0] };
            // a SOLO, wherever the two sat in the room (the host on ORANGE; places not known): the two players
            foreach (long place in new[] { 0L, 1L, -1L })
            {
                p.C.RoomAgain = new GDict { { "code", "483920" }, { "host", true }, { "team", place } };
                Assert.That(Sides(Results(0, 1, Server(View(0, 1, 0), ROOM), true)), Is.EqualTo(new[] { "LEADA", "PLAYER 3" }), "place " + place);
                p.C.RoomAgain = new GDict { { "code", "483920" }, { "host", false }, { "team", place < 0 ? place : 1 - place } };
                Assert.That(Sides(Results(1, 1, Server(View(1, 1, 0), ROOM), false)), Is.EqualTo(new[] { "LEADA", "PLAYER 2" }), "the other phone, place " + place);
            }
            // a DUO: its seat's team
            for (int slot = 0; slot < 4; slot++)
            {
                p.C.RoomAgain = new GDict { { "code", "483920" }, { "host", slot == 0 }, { "team", (long)(slot / 2) } };
                Assert.That(Sides(Results(slot, 2, Server(View(slot, 2, 0), ROOM), slot < 2)), Is.EqualTo(slot < 2 ? pair : swapped), "slot " + slot);
            }
        }

        [Test]
        public void AMatchWithoutInternetTakesTheNumberOfItsSession()
        {
            var row = (GDict)Rows(golden, "names")[9];
            Arena.GameSession = new SeedSession { Seed = SeedOf(row) };
            ResultsScreen s = Results(0, 1, null, true);
            Assert.That(Sides(s), Is.EqualTo(new[] { "LEADA", "PLAYER 3" }), "one against one: the two players");
            Assert.That(s.Tagline, Is.EqualTo(((GDict)row["lines"])["victory"]));
            Assert.That(((SeedSession)Arena.GameSession).Asked, Is.EqualTo("sides"));
            p.Game.Online = false;
            Assert.That(ResultsRules.SessionSeed(p.Game), Is.Null, "a match on this phone has no session");
        }

        /// A session of a match without internet as the results read it: its match_seed; the rest stays quiet.
        sealed class SeedSession : ISession
        {
            public long Seed;
            public string Asked = "";

            public long MatchSeed(string what)
            {
                Asked = what;
                return Seed;
            }

            public bool InSession => true;
            public bool IsHost => true;
            public bool Local => true;
            public string MyId => "";
            public GDict Opponent { get; } = new GDict();
            public List<object> Queue { get; } = new List<object>();
            public bool Resumed => false;
            public GDict ResumeNote { get; } = new GDict();
            public string LastEndReason => "";
            public List<object> RejoinNotice { get; } = new List<object>();
            public double StateInterval => 0.05;
            public long LastStateSentMs => -1;
            public long PeerRtt => -1;
            public long RelayRtt => -1;
            public event Action<string, List<object>> EventReceived { add { } remove { } }
            public event Action<float[]> StateReceived { add { } remove { } }
            public event Action<string> SessionEnded { add { } remove { } }
            public event Action<string, bool> PeerAwayChanged { add { } remove { } }
            public event Action<string, string, bool> ChatFrom { add { } remove { } }
            public event Action<long, string> StickerFrom { add { } remove { } }
            public void SendEvent(string kind, List<object> data = null) { }
            public bool SendState(float[] state) => false;
            public void EndSession(string reason = "left") { }
            public bool Rejoining() => false;
            public void Rejoined() { }
            public void NoteMatch(bool counted, long mine, long theirs, string mode, long roundOn = 0, string picks = "", string modeId = "lonewolf") { }
            public void MatchRecorded() { }
            public bool AppPaused() => false;
            public bool ResumeAllowed() => false;
            public long MatchPing() => -1;
            public string LinkTag() => "LOCAL";
            public string SendChat(string text, bool teamOnly = false) => "OFF";
            public string SendQuick(long id, bool teamOnly = false) => "OFF";
            public string SendSticker(long id) => "OFF";
        }
    }
}
