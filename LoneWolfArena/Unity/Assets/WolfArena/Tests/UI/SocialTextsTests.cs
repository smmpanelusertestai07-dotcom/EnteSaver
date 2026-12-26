using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The social screens' texts and rules (UI/Screens/Social/SocialTexts.cs) against Godot's unit checks on main:
    /// run_tests.gd _test_career, the names of _test_profile, _test_blocking's names and BLOCK question,
    /// _test_id_search; net_security_unit.gd's search by ID; net_feature_check.gd's CAREER block values;
    /// team_lobby_unit.gd's HISTORY lines and challenge popup; group_lobby_unit.gd's GROUP INVITE and presence tag.
    /// </summary>
    public sealed class SocialTextsTests
    {
        SocialTestKit kit;

        [SetUp]
        public void Fresh() => kit = new SocialTestKit();

        [TearDown]
        public void Drop() => kit.Dispose();

        static Dictionary<string, string> Career(GDict p)
        {
            var outStats = new Dictionary<string, string>();
            foreach (string[] s in SocialTexts.CareerStats(p))
                outStats[s[0]] = s[2];
            return outStats;
        }

        [Test]
        public void Career_CountsRatesAndAverages_AsGodotShowsThem()
        {
            var z = Career(GameState.DefaultProfile());
            Assert.That(z.Count, Is.EqualTo(14));
            foreach (string k in new[] { "matches", "wins", "kills", "deaths", "headshots", "damage", "rounds_won", "rounds_lost" })
                Assert.That(z[k], Is.EqualTo("0"), k);
            Assert.That(z["time_played"], Is.EqualTo("0M"));
            foreach (string k in new[] { "win_rate", "kd", "headshot_rate", "accuracy", "avg_damage" })
                Assert.That(z[k], Is.EqualTo("-"), "no rate or average without data: " + k);

            GDict p = GameState.DefaultProfile();
            foreach (var kv in new Dictionary<string, long> { ["matches"] = 48, ["wins"] = 29, ["kills"] = 151, ["deaths"] = 97,
                ["headshots"] = 63, ["hits"] = 702, ["shots"] = 1880, ["damage"] = 61234, ["time_played"] = 30250,
                ["rounds_won"] = 178, ["rounds_lost"] = 131 })
                p[kv.Key] = kv.Value;
            var n = Career(p);
            Assert.That(new[] { n["matches"], n["win_rate"], n["kd"], n["headshot_rate"], n["accuracy"] },
                Is.EqualTo(new[] { "48", "60.4%", "1.56", "9.0%", "37.3%" }));
            Assert.That(new[] { n["damage"], n["avg_damage"], n["time_played"], n["rounds_won"], n["rounds_lost"] },
                Is.EqualTo(new[] { "61,234", "1,276", "8H 24M", "178", "131" }));

            foreach (var kv in new Dictionary<string, long> { ["matches"] = 3, ["wins"] = 0, ["kills"] = 5, ["deaths"] = 0,
                ["shots"] = 0, ["hits"] = 0, ["headshots"] = 0, ["damage"] = 0 })
                p[kv.Key] = kv.Value;
            n = Career(p);
            Assert.That(new[] { n["kd"], n["accuracy"], n["headshot_rate"], n["win_rate"], n["avg_damage"] },
                Is.EqualTo(new[] { "5.00", "-", "-", "0.0%", "0" }), "K/D before the first death, no shots, no wins");

            n = Career(new GDict { ["matches"] = "lots", ["wins"] = -4L, ["kills"] = null, ["hits"] = 9L, ["shots"] = 3L,
                ["time_played"] = new List<object> { 1L } });
            Assert.That(new[] { n["matches"], n["wins"], n["win_rate"], n["kills"], n["accuracy"], n["time_played"] },
                Is.EqualTo(new[] { "0", "0", "-", "0", "100.0%", "0M" }), "junk reads as 0, a rate stays within 100 %");

            p["modes"] = new GDict { ["training"] = new GDict { ["matches"] = 6L, ["wins"] = 3L, ["kills"] = 8L } };
            Assert.That(GV.Equal(SocialTexts.ModeStats(p, "training"), new GDict { ["matches"] = 6L, ["wins"] = 3L, ["kills"] = 8L }), Is.True);
            Assert.That(GV.Equal(SocialTexts.ModeStats(p, "lonewolf"), new GDict { ["matches"] = 0L, ["wins"] = 0L, ["kills"] = 0L }), Is.True);
            Assert.That(GV.Equal(SocialTexts.ModeStats(new GDict { ["modes"] = 7L }, "training"),
                new GDict { ["matches"] = 0L, ["wins"] = 0L, ["kills"] = 0L }), Is.True);

            Assert.That(SocialTexts.PlayTime(59), Is.EqualTo("0M"));
            Assert.That(SocialTexts.PlayTime(3600), Is.EqualTo("1H 00M"));
            Assert.That(SocialTexts.PlayTime(-5), Is.EqualTo("0M"));
            Assert.That(SocialTexts.Thousands(1234567), Is.EqualTo("1,234,567"));
            Assert.That(SocialTexts.Thousands(999), Is.EqualTo("999"));
            Assert.That(SocialTexts.Thousands(1000), Is.EqualTo("1,000"));
            Assert.That(SocialTexts.Thousands(-1000), Is.EqualTo("-1,000"));
        }

        [Test]
        public void TimeTexts_AgoAndSince()
        {
            const long now = 1790000000;
            Assert.That(SocialTexts.TimeAgo(0, now), Is.EqualTo(""));
            Assert.That(SocialTexts.TimeAgo(now - 30, now), Is.EqualTo("JUST NOW"));
            Assert.That(SocialTexts.TimeAgo(now - 300, now), Is.EqualTo("5 MIN AGO"));
            Assert.That(SocialTexts.TimeAgo(now - 7200, now), Is.EqualTo("2 H AGO"));
            Assert.That(SocialTexts.TimeAgo(now - 86400, now), Is.EqualTo("1 DAY AGO"));
            Assert.That(SocialTexts.TimeAgo(now - 3 * 86400, now), Is.EqualTo("3 DAYS AGO"));
            Assert.That(SocialTexts.TimeAgo(now + 500, now), Is.EqualTo("JUST NOW"));
            Assert.That(SocialTexts.SinceText(1780000000, now, 0), Is.EqualTo("PLAYING SINCE 28 MAY 2026"));
            Assert.That(SocialTexts.SinceText(0, now, 0), Is.EqualTo(SocialTexts.SinceText(now, now, 0)), "today before the first save");
            Assert.That(SocialTexts.SinceText(1780000000 - 3600, now, 3600), Is.EqualTo("PLAYING SINCE 28 MAY 2026"), "the phone's time zone");

            Assert.That(SocialTexts.Ago(now - 100, now), Is.EqualTo("SEEN JUST NOW"));
            Assert.That(SocialTexts.Ago(now - 600, now), Is.EqualTo("LAST SEEN 10 MIN AGO"));
            Assert.That(SocialTexts.Ago(now - 7300, now), Is.EqualTo("LAST SEEN 2 H AGO"));
            Assert.That(SocialTexts.Ago(now - 86400, now), Is.EqualTo("LAST SEEN 1 DAY AGO"));
            Assert.That(SocialTexts.Ago(now - 2 * 86400, now), Is.EqualTo("LAST SEEN 2 DAYS AGO"));
        }

        [Test]
        public void Names_EveryBannerAndPicture_HasItsName()
        {
            foreach (string b in GameState.BANNERS)
                Assert.That(SocialTexts.BannerName(b), Is.EqualTo(SocialTexts.BANNER_NAMES[b]), b);
            Assert.That(GameState.BANNERS.Count, Is.GreaterThanOrEqualTo(12));
            Assert.That(SocialTexts.BannerName("nope"), Is.EqualTo("EMBER RIDGE"));
            Assert.That(SocialTexts.AvatarName("emblem"), Is.EqualTo("EMBLEM"));
            foreach (string a in GameState.AVATAR_ART)
            {
                Assert.That(SocialTexts.OUTFIT_NAMES.ContainsKey(a), Is.False, "a drawn picture is no outfit's id: " + a);
                Assert.That(SocialTexts.AvatarName(a), Is.Not.Empty.And.Not.EqualTo("ROOKIE"), a);
            }
            Assert.That(SocialTexts.AvatarName("wolf"), Is.EqualTo("NIGHT ALPHA"));
            Assert.That(SocialTexts.AvatarName("strike"), Is.EqualTo("GOLD STRIKE"));
            Assert.That(SocialTexts.OutfitName("who"), Is.EqualTo("ROOKIE"), "an unknown outfit is the first one");
            Assert.That(SocialTexts.OutfitColor("who"), Is.EqualTo(UiKit.TEXT));
            Assert.That(SocialTexts.RESULT_WORDS["ended"], Is.EqualTo("ENDED"));
        }

        [Test]
        public void Blocking_NamesAndTheBlockQuestion()
        {
            GameState g = kit.Game;
            string x = SocialTestKit.Id("blocked-x");
            g.Block(x, " xena! ");
            Assert.That(SocialTexts.KnownName(x, g, kit.Link), Is.EqualTo("XENA"));
            Assert.That(SocialTexts.WhoLabel(x, g, kit.Link), Is.EqualTo("XENA  #" + SocialTexts.FriendCode(x)));
            g.Unblock(x);
            Assert.That(SocialTexts.WhoLabel(x, g, kit.Link), Is.EqualTo("#" + SocialTexts.FriendCode(x)), "a name nobody knows: the code");
            var many = new List<string>();
            for (int i = 0; i < GameState.MAX_BLOCKED; i++)
            {
                many.Add(SocialTestKit.Id("pest" + i));
                g.Block(many[i], i == 0 ? "PEST 0" : "");
            }
            string full = SocialTexts.BlockQuestion("NEWCOMER", g, kit.Link);
            Assert.That(full, Does.StartWith("Block NEWCOMER? Their challenges and friend requests will be ignored"));
            Assert.That(full, Does.Contain("lifts your oldest block, PEST 0  #" + SocialTexts.FriendCode(many[0])));
            ((List<object>)g.Profile["blocked"]).Clear();
            Assert.That(SocialTexts.BlockQuestion("NEWCOMER", g, kit.Link), Does.Not.Contain("oldest"));

            // [Unity only] and the one kept with a mute
            string z = SocialTestKit.Id("muted-z");
            g.Mute(z, "Zed");
            Assert.That(SocialTexts.WhoLabel(z, g, kit.Link), Is.EqualTo("ZED  #" + SocialTexts.FriendCode(z)));

            // the names this phone knows a player by, in Godot's order
            string y = SocialTestKit.Id("player-y");
            Assert.That(SocialTexts.KnownName(y, g, kit.Link), Is.EqualTo(""));
            ((List<object>)g.Profile["history"]).Add(new GDict { ["id"] = y, ["enemy"] = "HIST" });
            Assert.That(SocialTexts.KnownName(y, g, kit.Link), Is.EqualTo("HIST"));
            ((List<object>)g.Profile["recent"]).Add(new GDict { ["id"] = y, ["name"] = "RECENT", ["t"] = 1L });
            Assert.That(SocialTexts.KnownName(y, g, kit.Link), Is.EqualTo("RECENT"));
            kit.Link.Card(y, "CARD", 1);
            Assert.That(SocialTexts.KnownName(y, g, kit.Link), Is.EqualTo("CARD"));
            kit.Link.Online(y, "ONLINE");
            Assert.That(SocialTexts.KnownName(y, g, kit.Link), Is.EqualTo("ONLINE"));
            g.AddFriend(y, "PAL");
            Assert.That(SocialTexts.KnownName(y, g, kit.Link), Is.EqualTo("PAL"));
            Assert.That(SocialTexts.ListedName(y, kit.Link), Is.EqualTo("ONLINE"));
            Assert.That(SocialTexts.ListedName(SocialTestKit.Id("nobody"), kit.Link), Is.EqualTo("PLAYER"));
        }

        [Test]
        public void IdSearch_TheWholeIdIsKept_AStartWarns()
        {
            string id = SocialTestKit.Id("someone");
            string up = GStr.ToUpper(id);
            Assert.That(SocialTexts.IdMatches(id, SocialTexts.FriendCode(id)), Is.True);
            Assert.That(SocialTexts.IdMatches(id, GStr.Left(up, 14)), Is.True);
            Assert.That(SocialTexts.IdMatches(id, SocialTexts.FriendCode(SocialTestKit.Id("someone else"))), Is.False);

            Assert.That(SocialTexts.FriendQuery(" " + id + " ", kit.Game), Is.EqualTo(up));
            Assert.That(SocialTexts.FriendQuery("#" + SocialTexts.FriendCode(id), kit.Game), Is.EqualTo(SocialTexts.FriendCode(id)));
            Assert.That(SocialTexts.IdMatches(id, SocialTexts.FriendQuery(id, kit.Game)), Is.True);
            Assert.That(SocialTexts.FriendQuery("wolf 7", kit.Game), Is.EqualTo("WOLF 7"));
            Assert.That(SocialTexts.IsIdQuery("WOLF 7"), Is.False);
            Assert.That(SocialTexts.IsIdQuery("ABCDEF1"), Is.False);
            Assert.That(SocialTexts.IdSearchHint("WOLF", 3), Is.EqualTo(""));
            Assert.That(SocialTexts.IdSearchHint(SocialTexts.FriendCode(id), 1), Does.StartWith("Found by the start of the ID only."));
            Assert.That(SocialTexts.IdSearchHint(SocialTexts.FriendCode(id), 2), Does.StartWith("More than one player found."));
            Assert.That(SocialTexts.IdSearchHint(up, 1), Is.EqualTo(""));
            Assert.That(SocialTexts.IdSearchHint(SocialTexts.FriendCode(id), 0), Is.EqualTo(""));

            string code16 = GStr.Left(up, 16);
            Assert.That(SocialTexts.IdPart2(id), Is.EqualTo(GStr.Substr(up, 8, 8)));
            Assert.That(SocialTexts.Part2Text(id), Is.EqualTo("2ND PART:  " + GStr.Substr(up, 8, 8)));
            Assert.That(SocialTexts.Part2Text(""), Is.EqualTo("2ND PART:  --------"));
            Assert.That(SocialTexts.MyIdText(id), Is.EqualTo("YOUR ID:  " + SocialTexts.FriendCode(id)));
            Assert.That(SocialTexts.FriendQuery(SocialTexts.FriendCode(id) + " " + GStr.ToLower(SocialTexts.IdPart2(id)), kit.Game), Is.EqualTo(code16));
            Assert.That(SocialTexts.FriendQuery("dead beef", kit.Game), Is.EqualTo("DEAD BEEF"), "a short name stays a name");
            Assert.That(SocialTexts.IdSearchHint(code16, 1), Is.EqualTo(""));
            Assert.That(SocialTexts.IdSearchHint(code16, 2), Does.StartWith("More than one player found."));
            // [Unity only] the whole ID, and only that, names the player to ask for
            Assert.That(SocialTexts.WholeId(up), Is.EqualTo(id));
            foreach (string no in new[] { null, "", "WOLF 7", code16, up.Substring(1), up.Substring(1) + "G" })
                Assert.That(SocialTexts.WholeId(no), Is.EqualTo(""), no);

            Assert.That(SocialTexts.IdNeedsCheck(SocialTexts.FriendCode(id), id), Is.True);
            Assert.That(SocialTexts.IdNeedsCheck(GStr.Left(up, 12), id), Is.True);
            Assert.That(SocialTexts.IdNeedsCheck(code16, id), Is.False);
            Assert.That(SocialTexts.IdNeedsCheck(up, id), Is.False);
            Assert.That(SocialTexts.IdNeedsCheck("WOLF", id), Is.False);
            Assert.That(SocialTexts.IdNeedsCheck("", id), Is.False);
            Assert.That(SocialTexts.IdNeedsCheck(SocialTexts.FriendCode(kit.Link.MyId), id), Is.False);
            string question = SocialTexts.IdCheckText("NIGHTFOX", id);
            Assert.That(question, Does.StartWith("NIGHTFOX"));
            Assert.That(question, Does.EndWith(SocialTexts.IdPart2(id)));
        }

        [Test]
        public void CareerBlock_Values()
        {
            Assert.That(SocialTexts.CareerValues(new GDict { ["matches"] = 40L, ["wins"] = 25L, ["kills"] = 120L, ["kd"] = 315L, ["hs"] = 27L }, 12),
                Is.EqualTo(new[] { "40", "25", "120", "3.15", "27%", "12" }));
            Assert.That(SocialTexts.CareerValues(new GDict { ["matches"] = 0L, ["wins"] = 0L, ["kills"] = 0L, ["kd"] = -1L, ["hs"] = -1L }, 3),
                Is.EqualTo(new[] { "0", "0", "0", "-", "-", "3" }));
            Assert.That(SocialTexts.CareerValues(new GDict(), 0)[5], Is.EqualTo("1"), "level 1 at least");
        }

        [Test]
        public void History_Lines_OneVsOne_DuoAndSquad()
        {
            GameState g = kit.Game;
            string rival = SocialTestKit.Id("rival");
            Assert.That(SocialTexts.HistoryTexts(new GDict { ["mode"] = "lonewolf", ["enemy"] = "NIGHT FOX" }, g),
                Is.EqualTo(new[] { "VS  NIGHT FOX", "LONE WOLF" }));
            Assert.That(SocialTexts.HistoryTexts(new GDict { ["mode"] = "duo", ["enemy"] = "ORANGE TEAM", ["size"] = 2L, ["with"] = "", ["id"] = "" }, g),
                Is.EqualTo(new[] { "DUO · VS BOTS", "LONE WOLF" }));
            Assert.That(SocialTexts.HistoryTexts(new GDict { ["mode"] = "squad", ["enemy"] = "ORANGE TEAM", ["size"] = 4L, ["with"] = "BUDDY", ["id"] = "" }, g),
                Is.EqualTo(new[] { "SQUAD · WITH BUDDY", "LONE WOLF" }));
            Assert.That(SocialTexts.HistoryTexts(new GDict { ["mode"] = "duo", ["enemy"] = "RIVAL", ["size"] = 2L, ["with"] = "", ["id"] = rival }, g),
                Is.EqualTo(new[] { "DUO · VS RIVAL", "LONE WOLF" }));
            Assert.That(SocialTexts.HistoryTexts(new GDict { ["mode"] = "training", ["enemy"] = "ORANGE TEAM", ["size"] = 4L }, g),
                Is.EqualTo(new[] { "SQUAD · VS BOTS", "TRAINING GROUND" }));
            Assert.That(SocialTexts.HistoryTexts(new GDict { ["mode"] = "bay", ["result"] = "left", ["enemy"] = "", ["place"] = 9L, ["men"] = 20L }, g),
                Is.EqualTo(new[] { "LEFT BEFORE THE END", "MONSOON BAY" }));
            Assert.That(SocialTexts.HistoryTexts(new GDict { ["mode"] = "bay", ["result"] = "lost", ["enemy"] = "THE WATER" }, null),
                Is.EqualTo(new[] { "OUT BY  THE WATER", "MONSOON BAY" }));
            Assert.That(SocialTexts.ResultColor("won"), Is.EqualTo(UiKit.GOLD));
            Assert.That(SocialTexts.ResultColor("draw"), Is.EqualTo(UiKit.TEXT));
        }

        [Test]
        public void Popups_ChallengeGroupInviteAndPresence()
        {
            Assert.That(SocialTexts.ChallengeText("VIPER", new GDict()), Is.EqualTo(new[] { "DUEL CHALLENGE", "VIPER challenges you to a 1 vs 1 duel" }));
            Assert.That(SocialTexts.ChallengeText("VIPER", new GDict { ["size"] = 2L, ["coop"] = true }),
                Is.EqualTo(new[] { "TEAM INVITE", "VIPER wants you in their DUO team: YOU TWO VS BOTS" }));
            string[] sq = SocialTexts.ChallengeText("VIPER", new GDict { ["size"] = 4L, ["coop"] = true });
            Assert.That(sq[0], Is.EqualTo("TEAM INVITE"));
            Assert.That(sq[1], Does.StartWith("VIPER wants you in their SQUAD").And.Contain("2 BOTS"));
            Assert.That(SocialTexts.ChallengeText("VIPER", new GDict { ["size"] = 2L, ["coop"] = false })[1],
                Is.EqualTo("VIPER wants a DUO match: each of you with bot teammates"));
            Assert.That(SocialTexts.GroupInviteText("VIPER"), Is.EqualTo("VIPER invites you to their team"));
            Assert.That(SocialTexts.PresenceTag("  ·  ONLINE", true), Is.EqualTo("  ·  IN A MATCH"));
            Assert.That(SocialTexts.PresenceTag("  ·  ONLINE", false), Is.EqualTo("  ·  ONLINE"));
            Assert.That(SocialTexts.PresenceTag("  ·  OFFLINE", true), Is.EqualTo("  ·  OFFLINE"));
            Assert.That(SocialTexts.RequestsCaption(0), Is.EqualTo("REQUESTS"));
            Assert.That(SocialTexts.RequestsCaption(3), Is.EqualTo("REQUESTS  3"));
            Assert.That(SocialTexts.RequestsWaiting(1), Is.EqualTo("1 FRIEND REQUEST WAITING"));
            Assert.That(SocialTexts.RequestsWaiting(2), Is.EqualTo("2 FRIEND REQUESTS WAITING"));
        }

        [Test]
        public void Panel_StatusAndPlayersOnline()
        {
            GameState g = kit.Game;
            Assert.That(SocialTexts.Status(g), Is.EqualTo(1), "ONLINE by default");
            g.Settings["team_status"] = 7L;
            Assert.That(SocialTexts.Status(g), Is.EqualTo(2));
            g.Settings["team_status"] = "x";
            Assert.That(SocialTexts.Status(g), Is.EqualTo(1));
            Assert.That(new[] { SocialTexts.InviteAnswer(0), SocialTexts.InviteAnswer(1), SocialTexts.InviteAnswer(2) },
                Is.EqualTo(new[] { "accept", "ask", "decline" }));

            var link = kit.Link;
            string a = SocialTestKit.Id("pa"), b = SocialTestKit.Id("pb"), c = SocialTestKit.Id("pc"), f = SocialTestKit.Id("pf");
            link.Online(link.MyId, "ME");
            link.Online(b, "ZED");
            link.Online(a, "AMY");
            link.Online(c, "BLOCKED");
            link.Online(f, "FRIEND");
            g.Block(c, "BLOCKED");
            g.AddFriend(f, "FRIEND");
            Assert.That(SocialTexts.OnlinePlayers(link, g), Is.EqualTo(new[] { a, b }), "by name; never me, a friend or a blocked one");
            for (int i = 0; i < 8; i++)
                link.Online(SocialTestKit.Id("more" + i), "P" + i);
            Assert.That(SocialTexts.OnlinePlayers(link, g).Count, Is.EqualTo(SocialTexts.ONLINE_MAX));
        }

        [Test]
        public void OfflinePlayers_NewestFirst_ByIdForAnIdSearch_BlockedLeftOut()
        {
            GameState g = kit.Game;
            var link = kit.Link;
            string a = SocialTestKit.Id("oa"), b = SocialTestKit.Id("ob"), c = SocialTestKit.Id("oc"), on = SocialTestKit.Id("on");
            link.Card(a, "ALPHA", 100);
            link.Card(b, "BRAVO", 300);
            link.Card(c, "CHARLIE", 200);
            link.Card(on, "ONLINE", 400);
            link.Online(on, "ONLINE");
            Assert.That(SocialTexts.OfflinePlayers(link, g, ""), Is.EqualTo(new[] { b, c, a }));
            g.Block(c, "");
            Assert.That(SocialTexts.OfflinePlayers(link, g, ""), Is.EqualTo(new[] { b, a }));
            Assert.That(SocialTexts.OfflinePlayers(link, g, "RAV"), Is.EqualTo(new[] { b }), "part of the name");
            Assert.That(SocialTexts.OfflinePlayers(link, g, SocialTexts.FriendCode(a)), Is.EqualTo(new[] { a }), "an ID's start");
            Assert.That(SocialTexts.NetStatus("online", "", "", "", "online", 0), Is.EqualTo(SocialTexts.LOOKING));
            Assert.That(SocialTexts.NetStatus("online", "", "", "", "online", 2), Is.EqualTo(SocialTexts.PLAYERS_ONLINE));
            Assert.That(SocialTexts.NetStatus("online", "", "AMY", "", "online", 2), Is.EqualTo("WAITING FOR AMY TO ACCEPT..."));
            Assert.That(SocialTexts.NetStatus("online", "", "AMY", "NOTE", "friends", 2, true), Is.EqualTo("AMY ACCEPTED. STARTING THE MATCH..."));
            Assert.That(SocialTexts.NetStatus("connecting", "CONNECTING...", "AMY", "", "online", 2, true), Is.EqualTo("CONNECTING..."));
            Assert.That(SocialTexts.NetStatus("connecting", "CONNECTING...", "AMY", "", "online", 2), Is.EqualTo("CONNECTING..."));
            Assert.That(SocialTexts.NetStatus("online", "", "", "ID COPIED", "friends", 2), Is.EqualTo("ID COPIED"));
            Assert.That(SocialTexts.NetStatus("online", "", "", "", "friends", 2), Is.EqualTo(""));
        }
    }
}
