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
            Assert.That(LobbyChatRules.CHAT_W, Is.EqualTo(470f));
            Assert.That(LobbyChatRules.VOICE_PLACE_LEFT, Is.EqualTo(66f));
            Assert.That(LobbyChatRules.MIN_W, Is.EqualTo(180f));
            Assert.That(LobbyChatRules.LEFT, Is.EqualTo(12f), "offset_left 12");
            Assert.That(LobbyChatRules.BAR_GAP, Is.EqualTo(8f), "offset_bottom -12 - TOUCH_MIN - 8");
            Assert.That(LobbyChatRules.ICON_W, Is.EqualTo(52f));
            Assert.That(LobbyChatRules.ICON_H, Is.EqualTo(44f));
            Assert.That(LobbyChatRules.TICKER_X, Is.EqualTo(62f), "ticker.position = Vector2(62, 0)");
            Assert.That(LobbyChatRules.TICKER_TRIM, Is.EqualTo(66f), "ticker.size.x = CHAT_W - 66");
            Assert.That(LobbyChatRules.REFRESH_S, Is.EqualTo(0.5), "_chat_t = 0.5");
            Assert.That(LobbyChatRules.FIRST_WORDS, Is.EqualTo(40));
            Assert.That(LobbyChatRules.NO_FRIEND, Is.EqualTo("BRING A FRIEND"));
            Assert.That((LobbyChatRules.ADD_LEFT, LobbyChatRules.ADD_TOP, LobbyChatRules.ADD_RIGHT, LobbyChatRules.ADD_BOTTOM),
                Is.EqualTo((-80f, -60f, 0f, 30f)), "not Godot's -84 / -10 / -14 / 60: the upper half of the dock at the right edge");
            Assert.That((LobbyChatRules.DOCK_W, LobbyChatRules.DOCK_TOP, LobbyChatRules.DOCK_HALF), Is.EqualTo((80f, -60f, 90f)));
            Assert.That((LobbyChatRules.FACES, LobbyChatRules.FACE, LobbyChatRules.FACE_STEP), Is.EqualTo((3, 54f, 62f)));
            Assert.That((LobbyChatRules.ADD_ICON_Y, LobbyChatRules.ADD_ICON, LobbyChatRules.ADD_CAPTION_Y), Is.EqualTo((33f, 36f, 74f)));
            Assert.That((LobbyChatRules.ADD_CAPTION, LobbyChatRules.ADD_CAPTION_SIZE, LobbyChatRules.ADD_CAPTION_OUTLINE),
                Is.EqualTo(("ADD", 18, 4)));
        }

        [Test]
        public void AloneTheStripIsFullWidth()
        {
            Assert.That(LobbyChatRules.StripWidth(false, 300f, PILL_W, 1280f, 0f), Is.EqualTo(470f));
            Assert.That(LobbyChatRules.StripWidth(false, 300f, PILL_W, 640f, 90f), Is.EqualTo(470f), "whatever the screen");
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
            Assert.That(LobbyChatRules.StripWidth(true, 160f, PILL_W, 2400f, 0f), Is.EqualTo(470f));
            // a narrow one: never narrower than 180
            Assert.That(LobbyChatRules.StripWidth(true, 232f, PILL_W, 800f, 60f), Is.EqualTo(180f));
            // floorf: whole pixels
            float w = LobbyChatRules.StripWidth(true, 161f, PILL_W, 1279f, 0f);
            Assert.That(w, Is.EqualTo((float)System.Math.Floor(w)));
        }

        [Test]
        public void TheTickersLines()
        {
            Assert.That(LobbyChatRules.FriendLine(false, "SEE YOU AT NINE"), Is.EqualTo("SEE YOU AT NINE"), "(his name stands before it)");
            Assert.That(LobbyChatRules.FriendLine(true, "SEE YOU AT NINE"), Is.EqualTo("YOU: SEE YOU AT NINE"));
            Assert.That(LobbyChatRules.GroupInvite("TEAM"), Is.EqualTo("TAP TO CHAT WITH YOUR TEAM"));
            Assert.That(LobbyChatRules.GroupInvite("ROOM"), Is.EqualTo("TAP TO CHAT WITH YOUR ROOM"));
            Assert.That(LobbyChatRules.GroupLine("BOB", "go go"), Is.EqualTo("BOB: go go"));
            Assert.That(LobbyChatRules.SlideX(0.0, 400f), Is.EqualTo(400f), "a new line comes from the right ...");
            Assert.That(LobbyChatRules.SlideX(LobbyChatRules.SLIDE_S * 0.5, 400f), Is.EqualTo(50f), "... most of the way at once ...");
            Assert.That(LobbyChatRules.SlideX(LobbyChatRules.SLIDE_S, 400f), Is.Zero, "... and stands after a quarter of a second");
            Assert.That(LobbyChatRules.SlideX(9.0, 400f), Is.Zero);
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
