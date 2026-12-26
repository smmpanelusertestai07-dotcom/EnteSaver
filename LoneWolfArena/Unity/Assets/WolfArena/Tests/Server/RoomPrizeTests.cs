// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the prize banner's numbers, the slot panel's seats and
// the player banner's look (Server/RoomPrize.cs) held to scripts/prize_banner.gd, slot_panel.gd and player_banner.gd.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class RoomPrizeTests
    {
        static GDict P(long fee, long size, long players = 0) => new GDict { ["fee"] = fee, ["size"] = size, ["players"] = players };

        [Test]
        public void Numbers_OneVsOne_IsTheWholePot()
        {
            PrizeInfo n = PrizeBannerRules.Numbers(P(20, 1));
            Assert.That(n.Fee, Is.EqualTo(20));
            Assert.That(n.Pot, Is.EqualTo(40));
            Assert.That(n.Share, Is.EqualTo(40));
            Assert.That(n.Team, Is.False);
            Assert.That(PrizeBannerRules.PrizeText(n, n.Prize), Is.EqualTo("PRIZE 40"));
            Assert.That(PrizeBannerRules.EntryText(n), Is.EqualTo("ENTRY 20"));
        }

        [Test]
        public void Numbers_Team_ShowsEachWinnersShare()
        {
            PrizeInfo n = PrizeBannerRules.Numbers(P(20, 2));      // (players not known: 2 x size = 4)
            Assert.That(n.Pot, Is.EqualTo(80));
            Assert.That(n.Share, Is.EqualTo(40));
            Assert.That(n.Team, Is.True);
            Assert.That(PrizeBannerRules.PrizeText(n, n.Prize), Is.EqualTo("PRIZE 40 EACH"));
            PrizeInfo r = PrizeBannerRules.Numbers(P(10, 4, 6));   // a roster of 6: pot 60, 3 winners
            Assert.That(r.Pot, Is.EqualTo(60));
            Assert.That(r.Share, Is.EqualTo(20));
            Assert.That(PrizeBannerRules.Numbers(P(10, 4, 1)).Pot, Is.EqualTo(80), "a roster under 2: 2 x size");
        }

        /// The server shares the pot among the players of the side that wins (server/src/settle.js payout): with uneven sides that
        /// is not half the roster. The banner says what this phone's player gets when his side wins (`mates`: its players, he too).
        /// Not as Godot (Tools/ported_from/gap_money.txt THE PRIZE OF UNEVEN SIDES).
        [Test]
        public void Numbers_UnevenSides_AreWhatThisPlayersWinPays()
        {
            PrizeInfo two = PrizeBannerRules.Numbers(P(10, 2, 3), 2);      // one of the two against one: pot 30
            Assert.That(two.Pot, Is.EqualTo(30));
            Assert.That(two.Prize, Is.EqualTo(15));
            Assert.That(PrizeBannerRules.PrizeText(two, two.Prize), Is.EqualTo("PRIZE 15 EACH"));
            PrizeInfo one = PrizeBannerRules.Numbers(P(10, 2, 3), 1);      // the one against two
            Assert.That(one.Prize, Is.EqualTo(30));
            Assert.That(PrizeBannerRules.PrizeText(one, one.Prize), Is.EqualTo("PRIZE 30"), "alone on his side: nobody shares it");
            Assert.That(PrizeBannerRules.Numbers(P(10, 4, 5), 3).Prize, Is.EqualTo(16), "50 for three: 16 each at least, as the server divides it");
            Assert.That(PrizeBannerRules.Numbers(P(10, 4, 5), 2).Prize, Is.EqualTo(25));
            // even sides, a 1 vs 1, and a side not known: Godot's
            Assert.That(PrizeBannerRules.Numbers(P(20, 2, 4), 2).Prize, Is.EqualTo(40));
            Assert.That(PrizeBannerRules.PrizeText(PrizeBannerRules.Numbers(P(20, 1, 2), 1), 40), Is.EqualTo("PRIZE 40"));
            foreach (long odd in new long[] { 0, -1, 3, 9 })
                Assert.That(PrizeBannerRules.Numbers(P(10, 2, 3), odd).Prize, Is.EqualTo(PrizeBannerRules.Numbers(P(10, 2, 3)).Prize), "no side of a roster of 3 has " + odd);
        }

        [Test]
        public void Numbers_OddValues()
        {
            PrizeInfo n = PrizeBannerRules.Numbers(new GDict());
            Assert.That(n.Fee, Is.EqualTo(0));
            Assert.That(n.Pot, Is.EqualTo(0));
            PrizeInfo z = PrizeBannerRules.Numbers(P(7, 0));       // size under 1 counts as 1
            Assert.That(z.Pot, Is.EqualTo(14));
            Assert.That(PrizeBannerRules.Shows(true, false, n), Is.False, "no fee: no banner");
            Assert.That(PrizeBannerRules.Shows(false, false, z), Is.False, "result not due: no banner");
            Assert.That(PrizeBannerRules.Shows(false, true, z), Is.True, "force (tours and tests)");
            Assert.That(PrizeBannerRules.Shows(true, false, z), Is.True);
        }

        [Test]
        public void Counted_EasesFromZeroToThePrize()
        {
            Assert.That(PrizeBannerRules.Counted(80, 0.0), Is.EqualTo(0));
            Assert.That(PrizeBannerRules.Counted(80, -1.0), Is.EqualTo(0));
            Assert.That(PrizeBannerRules.Counted(80, 0.8), Is.EqualTo(70));     // 80 x (1 - 0.5^3)
            Assert.That(PrizeBannerRules.Counted(80, PrizeBannerRules.COUNT_S), Is.EqualTo(80));
            Assert.That(PrizeBannerRules.Counted(80, 99.0), Is.EqualTo(80));
        }

        [Test]
        public void Glint_Clock()
        {
            Assert.That(PrizeBannerRules.Glinting(0, 3.5), Is.True);
            Assert.That(PrizeBannerRules.Glinting(700, 3.5), Is.True);
            Assert.That(PrizeBannerRules.Glinting(900, 3.5), Is.False);
            Assert.That(PrizeBannerRules.Glinting(3500, 3.5), Is.True, "the next cycle");
            Assert.That(PrizeBannerRules.GlintAt(4000, 3.5, 0.0), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(PrizeBannerRules.GlintAt(0, 3.5, 0.4), Is.EqualTo(0.4).Within(1e-9));
        }

        [Test]
        public void Seats_Map_And_Places()
        {
            var entries = new List<GDict>
            {
                new GDict { ["id"] = "a", ["team"] = 0L, ["slot"] = 0L },
                new GDict { ["id"] = "b", ["team"] = 1L, ["slot"] = 2L },
                new GDict { ["id"] = "c" },
            };
            Dictionary<string, GDict> map = SlotSeats.SeatMap(entries);
            Assert.That(map.ContainsKey("1_2"), Is.True);
            Assert.That(map["0_0"]["id"], Is.EqualTo("c"), "a later entry on the same place wins (no team and slot: 0 and 0)");
            Assert.That(SlotSeats.PlacesFor(1), Is.EqualTo(1));
            Assert.That(SlotSeats.PlacesFor(2), Is.EqualTo(2));
            Assert.That(SlotSeats.PlacesFor(3), Is.EqualTo(1));
            Assert.That(SlotSeats.PlacesFor(4), Is.EqualTo(4));
            Assert.That(SlotSeats.PlacesFor(8), Is.EqualTo(4));
            Assert.That(SlotSeats.TEAM_NAMES, Is.EqualTo(new[] { "BLUE", "ORANGE" }));
        }

        [Test]
        public void Seats_Taps()
        {
            var other = new GDict { ["id"] = "x", ["team"] = 0L, ["slot"] = 0L };
            var mine = new GDict { ["id"] = "m", ["team"] = 0L, ["slot"] = 1L, ["me"] = true };
            var none = new GDict();
            // the leader's panel: pick, then move
            Assert.That(SlotSeats.OnSlot(true, false, false, "", other, null, 0, 0), Is.EqualTo(SlotSeats.Tap.Pick));
            Assert.That(SlotSeats.OnSlot(true, false, false, "", none, null, 0, 1), Is.EqualTo(SlotSeats.Tap.None));
            Assert.That(SlotSeats.OnSlot(true, false, false, "x", none, other, 1, 0), Is.EqualTo(SlotSeats.Tap.Move));
            Assert.That(SlotSeats.OnSlot(true, false, false, "x", other, other, 0, 0), Is.EqualTo(SlotSeats.Tap.None), "the place they are on");
            // a room's player
            Assert.That(SlotSeats.OnSlot(false, true, true, "", none, null, 1, 1), Is.EqualTo(SlotSeats.Tap.TakeEmpty));
            Assert.That(SlotSeats.OnSlot(false, true, true, "", other, null, 0, 0), Is.EqualTo(SlotSeats.Tap.PlayerTapped));
            Assert.That(SlotSeats.OnSlot(false, true, true, "", mine, null, 0, 1), Is.EqualTo(SlotSeats.Tap.None), "your own place: nothing");
            Assert.That(SlotSeats.OnSlot(false, true, false, "", other, null, 0, 0), Is.EqualTo(SlotSeats.Tap.None), "not a seats panel");
        }

        static string Clean(string s) => s.Trim().ToUpperInvariant();
        static readonly string[] Avatars = { "emblem", "wolf" };

        [Test]
        public void BannerLook_Defaults_And_Levels()
        {
            BannerLook d = BannerLook.Of(new GDict(), Clean, Avatars);
            Assert.That(d.Name, Is.EqualTo("PLAYER"));
            Assert.That(d.Banner, Is.EqualTo(GV.Str(GameState.DEFAULT_PROFILE["banner"])));
            Assert.That(d.Avatar, Is.EqualTo(GV.Str(GameState.DEFAULT_PROFILE["avatar"])));
            Assert.That(d.Level, Is.EqualTo(0));
            Assert.That(d.Progress, Is.EqualTo(-1.0));
            BannerLook x = BannerLook.Of(new GDict { ["name"] = " ann ", ["avatar"] = "wolf", ["banner"] = "nope", ["xp"] = 1250L }, Clean, Avatars);
            Assert.That(x.Name, Is.EqualTo("ANN"));
            Assert.That(x.Avatar, Is.EqualTo("wolf"));
            Assert.That(x.Banner, Is.EqualTo(GV.Str(GameState.DEFAULT_PROFILE["banner"])), "an unknown banner: the default");
            Assert.That(x.Level, Is.EqualTo(3));
            Assert.That(x.Progress, Is.EqualTo(0.5).Within(1e-9));
            Assert.That(BannerLook.Of(new GDict { ["xp"] = 10L, ["level"] = 5000L }, Clean, Avatars).Level, Is.EqualTo(999), "level wins and is capped");
            Assert.That(BannerLook.Of(new GDict { ["level"] = -4L }, Clean, Avatars).Level, Is.EqualTo(0));
            Assert.That(BannerLook.Of(new GDict { ["name"] = 5L, ["avatar"] = 3L }, Clean, Avatars).Name, Is.EqualTo("PLAYER"), "a name that is no text");
            string known = GameState.BANNERS[1];
            Assert.That(BannerLook.Of(new GDict { ["banner"] = known }, Clean, Avatars).Banner, Is.EqualTo(known));
        }

        [Test]
        public void BannerLook_FromMember()
        {
            GDict m = new GDict { ["id"] = "i1", ["name"] = "BOB", ["me"] = true, ["leader"] = true,
                ["lk"] = new List<object> { "wolf", "default", 7L } };
            GDict i = BannerLook.FromMember(m);
            Assert.That(i["style"], Is.EqualTo("seat"));
            Assert.That(i["host"], Is.EqualTo(true));
            Assert.That(i["me"], Is.EqualTo(true));
            Assert.That(i["avatar"], Is.EqualTo("wolf"));
            Assert.That(i["level"], Is.EqualTo(7L));
            GDict old = BannerLook.FromMember(new GDict { ["id"] = "i2", ["name"] = "OLD", ["lk"] = new List<object>() });
            Assert.That(old.TryGetValue("avatar", out _) || old.TryGetValue("level", out _), Is.False, "a phone before 1.12: no look");
            Assert.That(old["host"], Is.EqualTo(false));
        }
    }
}
