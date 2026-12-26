// sp-lineup lane, tests only: LobbyChatRules, the lobby's chat strip and ADD as lobby.gd decides them: the strip's sizes
// and its width in the line-up (chat_strip_width: the hero's plate and the voice pill kept free, a left camera cutout, the
// narrowest strip), the ticker's lines and badge (_refresh_chat_strip), where ADD leads (add_route) and when it shows
// (add_shown: the TEAM box over it, a full group, a room).
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class LobbyChatRulesTests
    {
        const float PILL_W = 112f;      // VoiceButtons.PILL.x (voice_buttons.gd PILL)

        [Test]
        public void TheConstantsAreLobbyGds()
        {
            Assert.That(LobbyChatRules.CHAT_W, Is.EqualTo(390f), "(Godot: 470)");
            Assert.That(LobbyChatRules.VOICE_PLACE_LEFT, Is.EqualTo(66f));
            Assert.That(LobbyChatRules.MIN_W, Is.EqualTo(180f));
            Assert.That((LobbyChatRules.LEFT, LobbyChatRules.FOOT), Is.EqualTo((8f, 75f)), "over the foot's bar (Godot: 12 and 76)");
            Assert.That((LobbyChatRules.ICON_W, LobbyChatRules.ICON_H), Is.EqualTo((50f, 36f)));
            Assert.That(LobbyChatRules.TICKER_X, Is.GreaterThan(LobbyChatRules.ICON_W + 8f), "the line begins behind the sign and its yellow line");
            Assert.That(LobbyChatRules.TICKER_TRIM, Is.EqualTo(LobbyChatRules.TICKER_X + 4f));
            Assert.That(LobbyChatRules.REFRESH_S, Is.EqualTo(0.5), "_chat_t = 0.5");
            Assert.That(LobbyChatRules.FIRST_WORDS, Is.EqualTo(40));
            Assert.That((LobbyChatRules.ADD_ICON_Y, LobbyChatRules.ADD_ICON, LobbyChatRules.ADD_CAPTION_Y), Is.EqualTo((26f, 26f, 52f)));
            Assert.That((LobbyChatRules.ADD_CAPTION, LobbyChatRules.ADD_CAPTION_SIZE), Is.EqualTo(("ADD", 18)));
        }

        [Test]
        public void AloneTheStripIsFullWidth()
        {
            Assert.That(LobbyChatRules.StripWidth(false, 300f, PILL_W, 1280f, 0f), Is.EqualTo(LobbyChatRules.CHAT_W));
            Assert.That(LobbyChatRules.StripWidth(false, 300f, PILL_W, 640f, 90f), Is.EqualTo(LobbyChatRules.CHAT_W), "whatever the screen");
        }

        [Test]
        public void InTheLineupTheStripEndsShortOfTheHerosPlateAndThePill()
        {
            // 1280 wide: the hero at 0.42 (537.6); a plate 160 wide: half of (160 + 6 + 112) + 6 = 145; 537.6 - 145 - 12
            Assert.That(LobbyChatRules.StripWidth(true, 160f, PILL_W, 1280f, 0f), Is.EqualTo(380f));
            // a short plate and pill: VOICE_PLACE_LEFT kept free at least (half of (0 + 6 + 100) + 6 is 59, under 66)
            Assert.That(LobbyChatRules.StripWidth(true, 0f, 100f, 1280f, 0f), Is.EqualTo((float)System.Math.Floor(0.42f * 1280f - 66f - 12f)));
            // a left camera cutout moves the strip right, not the hero
            Assert.That(LobbyChatRules.StripWidth(true, 160f, PILL_W, 1280f, 40f), Is.EqualTo(340f));
            // a wide screen: never wider than alone
            Assert.That(LobbyChatRules.StripWidth(true, 160f, PILL_W, 2400f, 0f), Is.EqualTo(LobbyChatRules.CHAT_W));
            // a narrow one: never narrower than 180
            Assert.That(LobbyChatRules.StripWidth(true, 232f, PILL_W, 800f, 60f), Is.EqualTo(180f));
            // floorf: whole pixels
            float w = LobbyChatRules.StripWidth(true, 161f, PILL_W, 1279f, 0f);
            Assert.That(w, Is.EqualTo((float)System.Math.Floor(w)));
        }

        [Test]
        public void TheTickersLines()
        {
            Assert.That(LobbyChatRules.FriendLine(false, "ANN", "see you at nine"), Is.EqualTo("[FRIEND] ANN: see you at nine"));
            Assert.That(LobbyChatRules.FriendLine(true, "ANN", "see you at nine"), Is.EqualTo("[FRIEND] YOU: see you at nine"));
            Assert.That(LobbyChatRules.GroupLine("TEAM", "BOB", "go go"), Is.EqualTo("[TEAM] BOB: go go"));
            Assert.That(LobbyChatRules.GroupLine("ROOM", "BOB", "go go"), Is.EqualTo("[ROOM] BOB: go go"));
            Assert.That(LobbyChatRules.Badge(0), Is.EqualTo(0L));
            Assert.That(LobbyChatRules.Badge(3), Is.EqualTo(3L));
            Assert.That(LobbyChatRules.Badge(9), Is.EqualTo(9L));
            Assert.That(LobbyChatRules.Badge(42), Is.EqualTo(9L), "mini(n, 9)");
        }

        [Test]
        public void WhereAddLeads()
        {
            // alone, in a room, or with the social panel's arrow hidden: FRIENDS on PLAYERS
            Assert.That(LobbyChatRules.AddRoute(false, false, true, true), Is.EqualTo("players"));
            Assert.That(LobbyChatRules.AddRoute(true, true, true, true), Is.EqualTo("players"), "a room");
            Assert.That(LobbyChatRules.AddRoute(true, false, false, true), Is.EqualTo("players"), "no arrow");
            // a group's leader invites; a member opens TEAM (only the leader invites)
            Assert.That(LobbyChatRules.AddRoute(true, false, true, true), Is.EqualTo("invite"));
            Assert.That(LobbyChatRules.AddRoute(true, false, true, false), Is.EqualTo("team"));
        }

        [Test]
        public void WhenAddShows()
        {
            Assert.That(LobbyChatRules.AddShown(false, false, false, 0, 4), Is.True, "alone");
            Assert.That(LobbyChatRules.AddShown(true, false, false, 0, 4), Is.False, "the team-size box hides ADD under it");
            Assert.That(LobbyChatRules.AddShown(false, true, false, 2, 4), Is.True, "a place is free");
            Assert.That(LobbyChatRules.AddShown(false, true, false, 3, 4), Is.True);
            Assert.That(LobbyChatRules.AddShown(false, true, false, 4, 4), Is.False, "the group is full");
            Assert.That(LobbyChatRules.AddShown(false, true, true, 8, 4), Is.True, "a room is not a group's places");
            Assert.That(LobbyChatRules.AddShown(true, true, true, 1, 4), Is.False);
        }
    }
}
