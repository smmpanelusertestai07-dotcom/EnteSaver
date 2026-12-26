using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Map;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The lobby's chat panel (UI/Screens/Social/SocialChat.cs) against lobby_net.gd on main, over a fake online service:
    /// a friend's chat only (not a blocked one, not a stranger), the field's limit (NetChat.FRIEND_MAX), SEND and why a
    /// message did not go out (REASONS: EMPTY, WAIT, OFFLINE, OFF, NOT A FRIEND, NO KEY, NO GROUP), the conversation's
    /// rows and times, a message coming in (refilled, read), the quick phrases, the TEAM / ROOM channel (its tab first,
    /// its players, unread on its tab, closed when the group goes), back to where it was opened, the player cards wanted
    /// while a friend's key is missing, and chat_ticker_friend.
    /// </summary>
    public sealed class SocialChatTests
    {
        SocialTestKit kit;
        VisualElement root;
        SocialDialogs dialogs;
        SocialLobby social;
        string ann;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            root = new VisualElement { name = "LobbyUi" };
            dialogs = new SocialDialogs(root);
            social = new SocialLobby(kit.Game, kit.Link, dialogs, kit.Env.Env);
            social.Ready();
            ann = Id("ann");
            kit.Game.AddFriend(ann, "ANN");
            kit.Link.Keys[ann] = "PUBLIC KEY";
        }

        [TearDown]
        public void Drop()
        {
            SocialHooks.Detach(social);
            social.Exit();
            kit.Dispose();
        }

        static string Id(string seed) => SocialTestKit.Id(seed);

        string Me => kit.Link.MyId;

        T InChat<T>(string name) where T : VisualElement => dialogs.Modal?.Q<T>(name);

        static void Tap(UiButton b, string what)
        {
            Assert.That(b, Is.Not.Null, what);
            Assert.That(b.Disabled, Is.False, what + " can be tapped");
            b.EmitPressed();
        }

        void Tap(string name) => Tap(InChat<UiButton>(name) ?? root.Q<UiButton>(name), name);

        string NoteText => social.Chat.Note?.text;

        const string CAUTION = "(NEVER SEND A CODE OR MONEY TO ANYBODY)";

        /// <summary>The conversation as it reads, in order; what the chat says itself in brackets.</summary>
        List<string> Lines()
        {
            var lines = new List<string>();
            foreach (VisualElement row in social.Chat.List.Children())
                lines.Add(row is Label l ? "(" + l.text + ")" : row.Query<UiPanel>().Last()?.Q<Label>()?.text ?? row.name);
            return lines;
        }

        /// <summary>The names of the messages' rows, in order (not the chat's own lines).</summary>
        List<string> Rows()
        {
            var names = new List<string>();
            UiBox list = social.Chat.List;
            if (list == null)
                return names;
            foreach (VisualElement c in list.Children())
            {
                if (c.name != "ChatSaid")
                    names.Add(c.name);
            }
            return names;
        }

        static List<object> Msg(long ts, bool mine, string text) => new List<object> { ts, mine, text };

        // ---------------------------------------------------------------- opening

        [Test]
        public void Open_AFriendOnly_TheWindowNamesThem()
        {
            social.Chat.Open(Id("stranger"), "STRANGER", "");
            Assert.That(social.Chat.IsOpen, Is.False, "only friends can chat");
            kit.Game.AddFriend(Id("bob"), "BOB");
            kit.Game.Block(Id("bob"), "BOB");
            social.Chat.Open(Id("bob"), "BOB", "");
            Assert.That(social.Chat.IsOpen, Is.False, "never a blocked one");
            social.Chat.Open(ann, "ANN", "");
            Assert.That(social.Chat.IsOpen, Is.True);
            VisualElement window = InChat<VisualElement>("ChatWindow");
            Assert.That(window, Is.Not.Null);
            Assert.That(UiLayout.GetMeta(window, "id"), Is.EqualTo(ann), "the notices check the friend on screen");
            Assert.That(InChat<Label>("ChatWith").text, Is.EqualTo("ANN  #" + SocialTexts.FriendCode(ann)));
            Assert.That(InChat<VisualElement>("ChatTab_friends"), Is.Not.Null);
            Assert.That(InChat<VisualElement>("ChatTab_team"), Is.Null, "no group: no TEAM tab");
            Assert.That(InChat<Label>("ChatEmpty").text, Is.EqualTo("NO MESSAGES YET. SAY HELLO!"));
            Assert.That(InChat<Label>("ChatStatus").text, Is.EqualTo("OFFLINE"));
            Assert.That(NoteText, Is.EqualTo("END-TO-END ENCRYPTED. WHILE YOUR FRIEND IS OFFLINE, YOUR LAST MESSAGE WAITS FOR THEM."));
            Assert.That(kit.Link.MarkedRead, Does.Contain(ann), "opened: read");
            kit.Link.Online(ann, "ANN");
            social.Chat.Refresh();
            Assert.That(InChat<Label>("ChatStatus").text, Is.EqualTo("ONLINE NOW"));
            kit.Link.Peers.Erase(ann);
            kit.Link.Status = "offline";
            social.Chat.Refresh();
            Assert.That(InChat<Label>("ChatStatus").text, Is.EqualTo("YOU ARE OFFLINE"));
        }

        /// <summary>The conversation takes the room right of the friends (Godot's 499 and 668 px): SEND and the note end in
        /// the window, and a long message wraps at 330 px on every screen.</summary>
        [TestCase(1280, 499f)]
        [TestCase(1600, 668f)]
        public void TheConversationKeepsToTheWindow_ALongMessageWraps(int screen, float width)
        {
            using var window = new GodotWindow(kit.Fonts, screen, 720);
            window.Show(root);
            const string LONG = "The other phone has an older version of the game. Both phones need the same one to play together ok.";
            Assert.That(LONG.Length, Is.EqualTo(NetChat.FRIEND_MAX), "the longest a friend can send");
            kit.Link.Chats[ann] = new List<object> { Msg(1, false, LONG), Msg(2, true, LONG), Msg(3, false, "READY?") };
            social.Chat.Open(ann, "ANN", "");
            window.LayOut();
            var conv = InChat<VisualElement>("ChatConv");
            Assert.That(conv.layout.width, Is.EqualTo(width).Within(1f));
            float end = InChat<VisualElement>("Frame").worldBound.xMax;
            foreach (string part in new[] { "ChatConv", "ChatSend", "ChatNote", "ChatStatus" })
                Assert.That(InChat<VisualElement>(part).worldBound.xMax, Is.LessThanOrEqualTo(end + 0.5f), part);
            foreach (string row in new[] { "ChatTheirs_0", "ChatMine_1" })
            {
                Label text = InChat<VisualElement>(row).Query<Label>().ToList().Find(l => l.text == LONG);
                Assert.That(text.layout.width, Is.EqualTo(330f).Within(1f), row);
                Assert.That(text.layout.height, Is.GreaterThan(3f * text.resolvedStyle.fontSize), row + ": on 3 lines");
            }
            Label ready = InChat<VisualElement>("ChatTheirs_2").Query<Label>().ToList().Find(l => l.text == "READY?");
            Assert.That(ready.layout.width, Is.EqualTo(60f).Within(2f), "a short one is as wide as its words");
        }

        /// <summary>A short message stays on one line in every script: the letters the game's own font lacks (Hindi, emojis: a
        /// fallback font draws them) count 0 in UiKit.StringWidth until they were drawn, so it never limits the message.
        /// (NetChat.Clean lets none of those letters through today: a guard for the day it does.)</summary>
        [TestCase("\u092d\u093e\u0908 \u0915\u094d\u092f\u093e \u0939\u093e\u0932 \u0939\u0948", TestName = "AShortMessageStaysOnOneLine_Hindi")]
        [TestCase("GG \U0001F600\U0001F525 \U0001F44D", TestName = "AShortMessageStaysOnOneLine_Emojis")]
        [TestCase("SURE, AFTER 9. BRING THE SNIPER", TestName = "AShortMessageStaysOnOneLine_Latin")]
        public void AShortMessageStaysOnOneLine(string words)
        {
            using var window = new GodotWindow(kit.Fonts);
            window.Show(root);
            kit.Link.Chats[ann] = new List<object> { Msg(1, false, words) };
            social.Chat.Open(ann, "ANN", "");
            window.LayOut();
            Label text = InChat<VisualElement>("ChatTheirs_0").Query<Label>().ToList().Find(l => l.text == words);
            Vector2 line = text.MeasureTextSize(words, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
            Assert.That(line.x, Is.GreaterThan(20f).And.LessThan(330f), "(it fits one line)");
            Assert.That(text.layout.width, Is.GreaterThanOrEqualTo(line.x - 0.5f), "as wide as its words");
            Assert.That(text.layout.height, Is.LessThan(line.y * 1.5f), "one line");
        }

        /// <summary>The widest name there can be is cut with "..." in its row (ui.gd ellipsis: such a label's minimum width is
        /// 0), so what stands right of it keeps its place: REPORT, LEAD, a notice's caption and an ask's buttons.</summary>
        [Test]
        public void AVeryWideNameLeavesTheRestOfItsRowInPlace()
        {
            string wide = new string('W', GameState.NAME_MAX);
            using var window = new GodotWindow(kit.Fonts);
            window.Show(root);
            try
            {
                ReportHooks.ResetForTests();
                ReportHooks.Link = new FakeReportLink { MyId = Me };
                kit.Link.Status = "offline";                                    // (YOU ARE OFFLINE: the longest status)
                social.Chat.Open(ann, wide, "");
                window.LayOut();
                float end = InChat<UiButton>("ChatSend").worldBound.xMax;       // (the column's right edge)
                Assert.That(InChat<UiButton>("ChatReport").worldBound.xMax, Is.EqualTo(end).Within(1f), "REPORT");
                kit.Link.Status = "online";
                kit.Link.SetGroup("g7", (Me, wide), (ann, wide));
                social.Chat.OpenGroup();
                window.LayOut();
                var member = InChat<VisualElement>("ChatMember_0");
                Assert.That(member[member.childCount - 1], Is.InstanceOf<Label>().With.Property("text").EqualTo("LEAD"));
                Assert.That(member[member.childCount - 1].worldBound.xMax, Is.LessThanOrEqualTo(member.worldBound.xMax + 0.5f), "LEAD");
                dialogs.CloseModal();
                UiButton toast = social.Toast(wide + " COULD NOT BE REACHED", "INVITE AGAIN WHEN THEY ARE ONLINE", null);
                window.LayOut();
                Assert.That(toast.Q<Label>("ToastCaption").worldBound.xMax, Is.EqualTo(toast.worldBound.xMax - 18f).Within(1f), "the caption");
                // (his caption has letters of 14, ours of 17, no word is under that: the text has what they take less)
                float larger = toast.Q<Label>("ToastCaption").layout.width * (17f - 14f) / 17f;
                Assert.That(toast.Q<Label>("ToastText").layout.width, Is.EqualTo(358f - larger).Within(4f), "Godot's room for the text");
                UiPanel ask = social.Group.AskToast(wide + wide + " WANTS TO JOIN", 30.0, () => { }, () => { });
                window.LayOut();
                Assert.That(ask.Q<UiButton>("AskDecline").worldBound.xMax, Is.EqualTo(ask.worldBound.xMax - 14f).Within(1f), "DECLINE");
                Assert.That(ask.Q<Label>("AskText").layout.width, Is.EqualTo(372f).Within(1f), "Godot's room for the ask");
            }
            finally { ReportHooks.ResetForTests(); }
        }

        [Test]
        public void Field_KeepsToTheLimit()
        {
            social.Chat.Open(ann, "ANN", "");
            UiLineEdit field = social.Chat.Field;
            Assert.That(field.name, Is.EqualTo("ChatField"));
            Assert.That(field.MaxLength, Is.EqualTo((int)NetChat.FRIEND_MAX));
            Assert.That(field.PlaceholderText, Is.EqualTo("MESSAGE (100 CHARACTERS)"));
        }

        // ---------------------------------------------------------------- sending

        [Test]
        public void Send_GoesOut_OrSaysWhyNot()
        {
            social.Chat.Open(ann, "ANN", "");
            social.Chat.Field.Text = "hello there";
            Tap("ChatSend");
            Assert.That(kit.Link.SentFriend, Is.EqualTo(new[] { ann + ":hello there" }));
            Assert.That(social.Chat.Field.Text, Is.EqualTo(""), "sent: the field is cleared");
            Assert.That(NoteText, Is.EqualTo("SENT, ENCRYPTED."));
            Assert.That(social.Chat.Note.style.color.value, Is.EqualTo(UiTheme.DEFAULT_FONT_COLOR), "remove_theme_color_override: a Label's own colour");
            social.Chat.Field.Text = "   ";
            social.Chat.Send();
            Assert.That(NoteText, Is.EqualTo("TYPE A MESSAGE FIRST"));
            Assert.That(social.Chat.Note.style.color.value, Is.EqualTo(UiKit.ACCENT));
            // [Unity only] something was typed, but no letter a chat can carry
            kit.Link.SendWhy = "EMPTY";
            social.Chat.Field.Text = "\u0928\u092E\u0938\u094D\u0924\u0947";
            social.Chat.Send();
            Assert.That(NoteText, Is.EqualTo(SocialChat.ONLY_LETTERS));
            Assert.That(NetChat.Clean(SocialChat.ONLY_LETTERS, 200), Does.Contain("KAISE HO"), "what it says to write can be sent");
            var why = new Dictionary<string, string>
            {
                ["WAIT"] = "ONE MESSAGE A SECOND",
                ["OFFLINE"] = "YOU ARE OFFLINE: TRY AGAIN WHEN CONNECTED",
                ["OFF"] = "FRIENDS CHAT IS OFF (SETTINGS, ONLINE)",
                ["NOT A FRIEND"] = "ONLY FRIENDS CAN CHAT",
                ["NO KEY"] = "LOOKING FOR YOUR FRIEND'S PLAYER CARD: TRY AGAIN IN A MOMENT",
                ["NO GROUP"] = "YOU ARE NOT IN A TEAM ANY MORE",
                ["SOMETHING NEW"] = "SOMETHING NEW",
            };
            foreach (var kv in why)
            {
                kit.Link.SendWhy = kv.Key;
                social.Chat.Field.Text = "again";
                social.Chat.Send();
                Assert.That(NoteText, Is.EqualTo(kv.Value), kv.Key);
                Assert.That(social.Chat.Field.Text, Is.EqualTo("again"), "not sent: the text stays");
            }
            Assert.That(kit.Link.SentFriend.Count, Is.EqualTo(1));
        }

        /// <summary>[Changed on purpose, 24 Dec: Godot's tap sent the phrase at once] The ready sentences stand in two columns; a
        /// tap puts one into the field, SEND sends it.</summary>
        [Test]
        public void ReadySentences_ATapPutsOneIntoTheField_SendSendsIt()
        {
            social.Chat.Open(ann, "ANN", "");
            Tap("ChatQuickButton");
            Assert.That(social.Chat.QuickOpen, Is.True);
            Assert.That(NetChat.CHAT_QUICK, Has.Count.EqualTo(8));
            for (int i = 0; i < NetChat.CHAT_QUICK.Count; i++)
            {
                var b = root.Q<UiButton>("Quick_" + i);
                Assert.That(b.text, Is.EqualTo(NetChat.CHAT_QUICK[i]));
                Assert.That(b.parent, Is.SameAs(root.Q<UiButton>("Quick_" + i / 2 * 2).parent), "two in a line");
                Assert.That(b.parent.IndexOf(b), Is.EqualTo(i % 2));
            }
            Tap(root.Q<UiButton>("Quick_3"), "Quick_3");
            Assert.That(kit.Link.SentFriend, Is.Empty, "nothing goes by itself");
            Assert.That(social.Chat.Field.Text, Is.EqualTo("2 MINUTES"));
            Assert.That(social.Chat.QuickOpen, Is.False, "the list closes");
            Tap("ChatQuickButton");
            Tap(root.Q<UiButton>("Quick_6"), "Quick_6");
            Assert.That(social.Chat.Field.Text, Is.EqualTo("GOOD GAME"), "another one takes its place");
            social.Chat.Field.Text = "well done";
            Tap("ChatQuickButton");
            Tap(root.Q<UiButton>("Quick_1"), "Quick_1");
            Assert.That(social.Chat.Field.Text, Is.EqualTo("well done ONE MORE MATCH?"), "his own words stay");
            Tap("ChatSend");
            Assert.That(kit.Link.SentFriend, Is.EqualTo(new[] { ann + ":well done ONE MORE MATCH?" }));
            string full = new string('a', (int)NetChat.FRIEND_MAX - 5);
            social.Chat.Field.Text = full;
            Tap("ChatQuickButton");
            Tap(root.Q<UiButton>("Quick_0"), "Quick_0");
            Assert.That(social.Chat.Field.Text, Is.EqualTo(full), "no room for it");
            Tap("ChatQuickButton");
            Tap(root.Q<UiButton>("ChatQuickList"), "ChatQuickList");
            Assert.That(social.Chat.QuickOpen, Is.False, "a tap beside the list closes it");
            Assert.That(kit.Link.SentFriend.Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- the conversation

        [Test]
        public void Conversation_RowsAndTimes_AMessageComingInIsRead()
        {
            long now = kit.Env.Now;
            kit.Link.Chats[ann] = new List<object> { Msg(now - 90000, false, "yesterday's"), Msg(now - 60, true, "mine") };
            social.Chat.Open(ann, "ANN", "");
            Assert.That(Rows(), Is.EqualTo(new[] { "ChatTheirs_0", "ChatMine_1" }));
            int reads = kit.Link.MarkedRead.Count;
            kit.Audio.Played.Clear();
            kit.Link.Chats[ann].Add(Msg(now, false, "new one"));
            kit.Link.FireChat(ann);
            Assert.That(Rows(), Is.EqualTo(new[] { "ChatTheirs_0", "ChatMine_1", "ChatTheirs_2" }), "refilled");
            Assert.That(kit.Link.MarkedRead.Count, Is.GreaterThan(reads), "and read");
            Assert.That(kit.Audio.Played, Does.Contain(("ui_select", -6.0)));
            kit.Link.FireChat(Id("someone"));
            Assert.That(Rows().Count, Is.EqualTo(3), "another friend's message: only their unread count");
        }

        /// <summary>[Unity only] Once a day, before its first message (behind the last one while nothing was said yet), stands the one
        /// sentence every player should know.</summary>
        [Test]
        public void OneWordOfCautionADay_BeforeTheDaysFirstMessage()
        {
            social.Chat.Open(ann, "ANN", "");
            Assert.That(Lines(), Is.EqualTo(new[] { CAUTION, "(NO MESSAGES YET. SAY HELLO!)" }));
            long now = kit.Env.Now;
            kit.Link.Chats[ann] = new List<object> { Msg(now - 80000, false, "yesterday's"), Msg(now - 60, true, "mine"), Msg(now, false, "hers") };
            kit.Link.FireChat(ann);
            Assert.That(Lines(), Is.EqualTo(new[] { "yesterday's", CAUTION, "mine", "hers" }));
            kit.Env.Now += 86400;
            social.Process(0.6);
            Assert.That(Lines(), Is.EqualTo(new[] { "yesterday's", "mine", "hers", CAUTION }), "the next day: for what is said on it");
        }

        /// <summary>[Unity only] INVITE's line is a ticket in a friend's chat, that very line alone.</summary>
        [Test]
        public void AnInvitationIsReadWordForWord()
        {
            string code, pin;
            Assert.That(SocialChat.ReadInvite(RoomTexts.ShareRoom("482913", true, "1234"), out code, out pin), Is.True);
            Assert.That((code, pin), Is.EqualTo(("482913", "1234")));
            Assert.That(SocialChat.ReadInvite(RoomTexts.ShareRoom("048291", false, "1234"), out code, out pin), Is.True, "a player's: he sends no password");
            Assert.That((code, pin), Is.EqualTo(("048291", "")));
            Assert.That(SocialChat.InOneLine(RoomTexts.ShareRoom("482913", true, "1234")), Is.EqualTo("JOIN MY CUSTOM ROOM!"), "no ID and no password in the lobby");
            Assert.That(SocialChat.InOneLine("HELLO!"), Is.EqualTo("HELLO!"));
            foreach (string text in new[] { null, "", "482913", RoomTexts.ShareRoom("48291", false, ""), RoomTexts.ShareRoom("48291A", false, ""),
                RoomTexts.ShareRoom("482913", false, "") + " NOW", RoomTexts.ShareRoom("482913", true, "12"), RoomTexts.ShareRoom("482913", true, "1234") + " HI",
                RoomTexts.ShareRoom("482913", true, "12A4"), RoomTexts.ShareRoom("482913", true, "1234567"), "HEY " + RoomTexts.ShareRoom("482913", false, "") })
                Assert.That(SocialChat.ReadInvite(text, out code, out pin), Is.False, text ?? "null");
        }

        /// <summary>[Unity only] The ticket: JOIN goes to its room with its password; TOO LATE when the room is full or turned this
        /// phone away, and after half an hour; none on this phone's own.</summary>
        [Test]
        public void AnInvitationIsATicket_JoinGoesToItsRoom()
        {
            var rooms = new FakeRoomsLink();
            IRoomsLink was = RoomsHooks.Link;
            RoomsHooks.Link = rooms;
            try
            {
                var joined = new List<string>();
                kit.Env.Env.JoinRoom = (code, pin) => joined.Add(code + "|" + pin);
                long now = kit.Env.Now;
                kit.Link.Chats[ann] = new List<object> { Msg(now - 60, false, RoomTexts.ShareRoom("482913", true, "1234")) };
                social.Chat.Open(ann, "ANN", "");
                Assert.That(social.Chat.List.Query("ChatTicket").ToList(), Has.Count.EqualTo(1));
                Assert.That(InChat<VisualElement>("ChatTheirs_0").Q<UiPanel>(), Is.Null, "no bubble round it");
                Assert.That(social.RoomsLive(), Is.True, "the live list of rooms says how many are in");
                UiButton join = InChat<UiButton>("TicketJoin");
                Assert.That((UiLayout.IsVisible(join), join.text), Is.EqualTo((true, "JOIN")));
                Tap(join, "JOIN");
                Assert.That(joined, Is.EqualTo(new[] { "482913|1234" }));

                var card = new GDict { ["code"] = "482913", ["id"] = ann, ["filled"] = 1L, ["total"] = 2L, ["sv"] = 9L };
                rooms.Listed.Add(card);
                social.Process(0.6);
                Assert.That(UiLayout.IsVisible(join), Is.True, "1 OF 2");
                card["filled"] = 2L;
                social.Process(0.6);
                Assert.That(UiLayout.IsVisible(join), Is.False, "full: TOO LATE");
                rooms.Listed.Clear();
                social.Process(0.6);
                Assert.That(UiLayout.IsVisible(join), Is.True, "not on the list: its host may be in another app");
                rooms.Joining = "482913";
                rooms.JoinState = "none";
                social.Process(0.6);
                rooms.Joining = rooms.JoinState = "";
                social.Process(0.6);
                Assert.That(UiLayout.IsVisible(join), Is.False, "it turned this phone away");

                kit.Link.Chats[ann] = new List<object> { Msg(now - 1800, false, RoomTexts.ShareRoom("111111", false, "")), Msg(now, true, RoomTexts.ShareRoom("222222", true, "")) };
                kit.Link.FireChat(ann);
                List<UiButton> joins = social.Chat.List.Query<UiButton>("TicketJoin").ToList();
                Assert.That(joins.ConvertAll(UiLayout.IsVisible), Is.EqualTo(new[] { false, false }), "half an hour old; his own");
            }
            finally
            {
                RoomsHooks.Link = was;
            }
        }

        /// <summary>[Unity only] The ticket names the hall its room is played in once the list of rooms has said it, and keeps it.</summary>
        [Test]
        public void ATicketNamesItsRoomsOwnHall()
        {
            var rooms = new FakeRoomsLink();
            IRoomsLink was = RoomsHooks.Link;
            RoomsHooks.Link = rooms;
            try
            {
                kit.Link.Chats[ann] = new List<object> { Msg(kit.Env.Now - 60, false, RoomTexts.ShareRoom("482914", true, "1234")) };
                social.Chat.Open(ann, "ANN", "");
                string[] Words()
                {
                    var ci = new RecordingCanvas { Size = new Vector2(372f, 96f) };
                    social.Chat.List.Q<VisualElement>("ChatTicket").Q<Canvas2D>().DrawTo(ci);
                    return ci.Calls.FindAll(c => c.Op == "draw_string").ConvertAll(c => (string)c["text"]).ToArray();
                }
                Assert.That(Words(), Is.EqualTo(new[] { "CUSTOM ROOM", "ROOM 482914" }), "not on the list: nobody here knows its hall");
                var card = new GDict { ["code"] = "482914", ["id"] = ann, ["filled"] = 1L, ["total"] = 2L, ["sv"] = 9L };
                rooms.Listed.Add(card);
                social.Process(0.6);
                Assert.That(Words(), Is.EqualTo(new[] { "CUSTOM ROOM", "CARGO CAGE", "ROOM 482914  \u00B7  1 OF 2" }));
                card["full_rules"] = new GDict { [RoomRules.MAP] = (long)Maps.CoachShed };
                social.Process(0.6);
                Assert.That(Words(), Is.EqualTo(new[] { "CUSTOM ROOM", "COACH SHED", "ROOM 482914  \u00B7  1 OF 2" }), "only the hall is another");
                rooms.Listed.Clear();
                social.Process(0.6);
                Assert.That(Words(), Is.EqualTo(new[] { "CUSTOM ROOM", "COACH SHED", "ROOM 482914" }), "off the list: its hall stays");
            }
            finally
            {
                RoomsHooks.Link = was;
            }
        }

        [Test]
        public void TimeText_TodayYesterdayOrTheDate()
        {
            long now = 1790000000;                 // 2026-09-21 14:13:20 UTC
            Assert.That(SocialChat.TimeText(now - 60, now, 0), Is.EqualTo("TODAY 14:12"));
            Assert.That(SocialChat.TimeText(now - 86400, now, 0), Is.EqualTo("YESTERDAY 14:13"));
            Assert.That(SocialChat.TimeText(now - 3 * 86400, now, 0), Is.EqualTo("18/09 14:13"));
            Assert.That(SocialChat.TimeText(now - 60, now, 7200), Is.EqualTo("TODAY 16:12"), "the phone's own time zone");
            Assert.That(SocialChat.TimeText(now - 15 * 3600, now, 0), Is.EqualTo("YESTERDAY 23:13"), "by the day, not 24 hours");
        }

        /// <summary>time_text takes any number, as Godot's Time.get_datetime_dict_from_unix_time does (a chat.json can hold
        /// any ts): the texts Godot 4.7 printed for them (lobby_net.gd time_text, run headless).</summary>
        [Test]
        public void TimeText_AnyNumber_AsGodotShowsIt()
        {
            const long now = 1765800000;
            Assert.That(SocialChat.TimeText(1000000000000000, now, 0), Is.EqualTo("05/07 01:46"), "the year 31690708");
            Assert.That(SocialChat.TimeText(1000000000000000, now, 19800), Is.EqualTo("05/07 07:16"));
            Assert.That(SocialChat.TimeText(999999999999999, now, -43200), Is.EqualTo("04/07 13:46"));
            Assert.That(SocialChat.TimeText(253402300800, now, 0), Is.EqualTo("01/01 00:00"), "the year 10000");
            Assert.That(SocialChat.TimeText(253402300799, now, 3600), Is.EqualTo("01/01 00:59"));
            Assert.That(SocialChat.TimeText(-62135596801, now, 0), Is.EqualTo("31/12 23:59"), "the year 0");
            Assert.That(SocialChat.TimeText(-1, now, 0), Is.EqualTo("31/12 23:59"));
            Assert.That(SocialChat.TimeText(1765756800, now, -18000), Is.EqualTo("YESTERDAY 19:00"));
            Assert.That(SocialChat.TimeText(1765713600, now, 0), Is.EqualTo("YESTERDAY 12:00"));
            Assert.That(SocialChat.TimeText(1000000000000000, 1000000000000000, 0), Is.EqualTo("TODAY 01:46"));
        }

        [Test]
        public void TheListOfFriends_CountsWhatIsUnreadInWholeNumbers()
        {
            string bob = Id("bob");
            kit.Game.AddFriend(bob, "BOB");
            kit.Link.UnreadBy[bob] = 1;
            social.Chat.Open(ann, "ANN", "");
            var row = InChat<UiButton>("ChatPerson_" + SocialTexts.FriendCode(bob)).Q<Canvas2D>();
            row.Size = new Vector2(240f, 60f);
            row.PixelsPerPoint = 1f;
            row.Rebuild();
            var words = new List<string>();
            foreach (var t in row.Geometry.Texts)
                words.Add(t.Text);
            Assert.That(words, Is.EquivalentTo(new[] { "BOB", "1" }));
        }

        [Test]
        public void TickerFriend_UnreadFirst_ThenTheLatest_NeverBlocked()
        {
            Assert.That(SocialChat.TickerFriend(kit.Game, kit.Link), Is.EqualTo(ann), "the only friend");
            string bob = Id("bob"), cat = Id("cat");
            kit.Game.AddFriend(bob, "BOB");
            kit.Game.AddFriend(cat, "CAT");
            kit.Link.Chats[bob] = new List<object> { Msg(500, false, "b") };
            kit.Link.Chats[cat] = new List<object> { Msg(900, false, "c") };
            Assert.That(SocialChat.TickerFriend(kit.Game, kit.Link), Is.EqualTo(cat), "the latest message");
            kit.Link.UnreadBy[bob] = 1;
            Assert.That(SocialChat.TickerFriend(kit.Game, kit.Link), Is.EqualTo(bob), "unread first");
            kit.Game.Block(bob, "BOB");
            Assert.That(SocialChat.TickerFriend(kit.Game, kit.Link), Is.EqualTo(cat));
        }

        // ---------------------------------------------------------------- the group's channel

        [Test]
        public void TeamChannel_TabFirst_ItsPlayers_SendAndLeave()
        {
            social.Chat.OpenGroup();
            Assert.That(social.Chat.IsOpen, Is.False, "no group: no TEAM chat");
            kit.Link.SetGroup("g7", (Me, "NEO WOLF 7"), (Id("bob"), "BOB"));
            kit.Link.GroupUnreadBy["g7"] = 3;
            social.Chat.Open(ann, "ANN", "");
            Assert.That(InChat<UiButton>("ChatTab_team").text, Is.EqualTo("TEAM  3"), "the TEAM tab first, its unread count");
            Tap("ChatTab_team");
            Assert.That(social.Chat.IsGroup(), Is.True);
            Assert.That(InChat<Label>("ChatWith").text, Is.EqualTo("TEAM CHAT"));
            Assert.That(InChat<Label>("ChatStatus").text, Is.EqualTo("2 PLAYERS"));
            Assert.That(kit.Link.GroupMarked, Does.Contain("g7"), "read");
            Assert.That(InChat<VisualElement>("ChatMember_0"), Is.Not.Null, "its players in the column");
            Assert.That(NoteText, Is.EqualTo("ENCRYPTED WITH YOUR TEAM'S OWN KEY."));
            Assert.That(InChat<Label>("ChatEmpty").text, Is.EqualTo("NO MESSAGES YET: SAY HI TO YOUR TEAM!"));
            kit.Link.GroupChats["g7"] = new List<object> { new List<object> { kit.Env.Now, false, "BOB", "hi team" } };
            kit.Link.FireGroupChat();
            Assert.That(Rows(), Is.EqualTo(new[] { "ChatTheirs_0" }));
            social.Chat.Field.Text = "hey";
            Tap("ChatSend");
            Assert.That(kit.Link.SentGroup, Is.EqualTo(new[] { "hey" }));
            Tap("ChatTab_friends");
            Assert.That(social.Chat.Id, Is.EqualTo(ann), "FRIENDS: the ticker's friend");
            Tap("ChatTab_team");
            kit.Link.SetGroup("");
            kit.Link.FireGroup();
            Assert.That(social.Chat.IsOpen, Is.False, "out of the group: its channel closes");
        }

        /// <summary>[Unity only] A player muted here (NetVoice.SetMuted) says nothing in the TEAM chat either: neither in the
        /// window, open or opened again, nor on its tab's count; UNMUTE brings the lines back.</summary>
        [Test]
        public void TeamChannel_AMutedPlayersLinesAreGoneFromTheWindowAndTheCount()
        {
            string bob = Id("bob"), cat = Id("cat");
            NetVoice.ResetForTests();
            NetChat.ResetForTest();
            kit.Link.OwnGroupChat = true;
            kit.Link.SetGroup("g7", (Me, "NEO WOLF 7"), (bob, "BOB"), (cat, "CAT"));
            NetChat.GroupAdd("g7", kit.Env.Now, false, "BOB", "ONE", bob);
            NetChat.GroupAdd("g7", kit.Env.Now, false, "CAT", "TWO", cat);
            NetChat.GroupAdd("g7", kit.Env.Now, false, "BOB", "THREE", bob);
            social.Chat.Open(ann, "ANN", "");
            Assert.That(InChat<UiButton>("ChatTab_team").text, Is.EqualTo("TEAM  3"));
            NetVoice.SetMuted(bob, true);
            social.Chat.Open(ann, "ANN", "");
            Assert.That(InChat<UiButton>("ChatTab_team").text, Is.EqualTo("TEAM  1"), "CAT's alone is counted");
            Tap("ChatTab_team");
            Assert.That(Said(), Is.EqualTo(new[] { "TWO" }));
            NetVoice.SetMuted(bob, false);
            social.Process(0.6);
            Assert.That(Said(), Is.EqualTo(new[] { "ONE", "TWO", "THREE" }), "UNMUTE");
            NetVoice.SetMuted(cat, true);
            social.Process(0.6);
            Assert.That(Said(), Is.EqualTo(new[] { "ONE", "THREE" }), "muted while the window is open");
            NetVoice.ResetForTests();
            NetChat.ResetForTest();
        }

        /// <summary>What the conversation's lines say, in order.</summary>
        List<string> Said()
        {
            var said = new List<string>();
            foreach (VisualElement row in social.Chat.List.Children())
            {
                if (row.name != "ChatSaid")
                    said.Add(row.Query<UiPanel>().Last()?.Q<Label>()?.text ?? row.name);
            }
            return said;
        }

        /// <summary>[Unity only] The chat says itself who came into the team and who left it: between the messages, in the middle,
        /// without a box; nothing twice when the player comes back from a match with the same team.</summary>
        [Test]
        public void TeamChannel_SaysWhoCameAndWhoLeft()
        {
            (string, string) me = (Me, "NEO WOLF 7"), bob = (Id("bob"), "BOB"), cat = (Id("cat"), "CAT");
            kit.Link.SetGroup("g7", me, bob);
            kit.Link.FireGroup();
            social.Chat.OpenGroup();
            Assert.That(Lines(), Is.EqualTo(new[] { CAUTION, "(BOB IS HERE)", "(NO MESSAGES YET: SAY HI TO YOUR TEAM!)" }));
            kit.Link.GroupChats["g7"] = new List<object> { new List<object> { kit.Env.Now, false, "BOB", "hi team", bob.Item1 } };
            kit.Link.SetGroup("g7", me, bob, cat);
            kit.Link.FireGroup();
            kit.Link.GroupChats["g7"].Add(new List<object> { kit.Env.Now, true, "NEO WOLF 7", "hello", Me });
            kit.Link.SetGroup("g7", me, cat);
            kit.Link.FireGroup();
            kit.Link.FireGroup();
            social.Process(0.6);
            string[] all = { CAUTION, "(BOB IS HERE)", "hi team", "(CAT IS HERE)", "hello", "(BOB LEFT)" };
            Assert.That(Lines(), Is.EqualTo(all));
            Label line = social.Chat.List.Query<Label>("ChatSaid").Last();
            Assert.That(line.style.unityTextAlign.value, Is.EqualTo(TextAnchor.MiddleCenter));
            Assert.That(line.parent, Is.SameAs(social.Chat.List), "no box round it");
            Color teal = UiKit.ACCENT_LINE;
            teal.a = 0.8f;
            Assert.That(line.style.color.value, Is.EqualTo(teal));

            social.Exit();
            dialogs.CloseModal();
            social = new SocialLobby(kit.Game, kit.Link, dialogs, kit.Env.Env);
            social.Ready();
            social.Chat.OpenGroup();
            Assert.That(Lines(), Is.EqualTo(all), "back from a match");
        }

        /// <summary>[Unity only] Who comes into a team himself is not told who was there before him (they stand beside the chat), and
        /// a custom room's chat names its map.</summary>
        [Test]
        public void TeamChannel_OneWhoJoinsHearsOfTheNextOnes_ARoomNamesItsMap()
        {
            (string, string) me = (Me, "NEO WOLF 7"), bob = (Id("bob"), "BOB"), cat = (Id("cat"), "CAT");
            kit.Link.SetGroup("g8", bob, me);
            kit.Link.FireGroup();
            social.Chat.OpenGroup();
            Assert.That(Lines(), Is.EqualTo(new[] { CAUTION, "(NO MESSAGES YET: SAY HI TO YOUR TEAM!)" }));
            kit.Link.SetGroup("g8", bob, me, cat);
            kit.Link.FireGroup();
            social.Process(0.6);
            Assert.That(Lines(), Is.EqualTo(new[] { CAUTION, "(CAT IS HERE)", "(NO MESSAGES YET: SAY HI TO YOUR TEAM!)" }));
            dialogs.CloseModal();
            kit.Link.Room = true;
            kit.Link.SetGroup("r1", me, bob);
            kit.Link.FireGroup();
            social.Chat.OpenGroup();
            Assert.That(Lines(), Is.EqualTo(new[] { CAUTION, "(MAP: CARGO CAGE)", "(BOB IS HERE)", "(NO MESSAGES YET: SAY HI TO YOUR ROOM!)" }));
        }

        [Test]
        public void RoomChannel_IsNamedRoom()
        {
            kit.Link.SetGroup("r1", (Me, "NEO WOLF 7"), (Id("bob"), "BOB"));
            kit.Link.Room = true;
            social.Chat.OpenGroup();
            Assert.That(InChat<UiButton>("ChatTab_room"), Is.Not.Null);
            Assert.That(InChat<Label>("ChatWith").text, Is.EqualTo("ROOM CHAT"));
        }

        // ---------------------------------------------------------------- back, X, the player cards

        [Test]
        public void Back_ToWhereItWasOpened()
        {
            social.Chat.Open(ann, "ANN", "");
            Tap("Close");
            Assert.That(dialogs.Modal, Is.Null, "opened from the lobby: X just closes");
            social.Chat.Open(ann, "ANN", "friends");
            dialogs.Back();
            Assert.That(social.Chat.IsOpen, Is.False);
            Assert.That(dialogs.Modal, Is.Not.Null, "back to the FRIENDS tab");
            social.Chat.Open(ann, "ANN", "");
            Tap("ChatOutside");
            Assert.That(dialogs.Modal, Is.Null, "a tap on the lobby beside it closes it");
        }

        [Test]
        public void NoKey_WantsTheFriendsPlayerCard_WhileOpen()
        {
            kit.Link.Keys.Remove(ann);
            social.Chat.Open(ann, "ANN", "");
            // (every player's card was asked for here: the friend's own could be dropped among them)
            Assert.That(kit.Link.CardAsks, Is.EqualTo(new[] { ann }), "the friend's key comes with their card, theirs alone");
            Assert.That(kit.Link.DirectoryCalls, Is.Empty, "nobody else's");
            dialogs.CloseModal();
            social.Process(0.016);
            Assert.That(kit.Link.CardAsks, Is.EqualTo(new[] { ann, "" }), "closed: not wanted any more");
            // another page asked for somebody else meanwhile: that ask stays
            social.Chat.Open(ann, "ANN", "");
            dialogs.CloseModal();
            kit.Link.AskCard("somebody");
            social.Process(0.016);
            Assert.That(kit.Link.CardAsks[kit.Link.CardAsks.Count - 1], Is.EqualTo("somebody"));
            kit.Link.Keys[ann] = "PUBLIC KEY";
            kit.Link.CardAsks.Clear();
            social.Chat.Open(ann, "ANN", "");
            Assert.That(kit.Link.CardAsks, Is.Empty, "a known key wants nothing");
        }

        [Test]
        public void Process_RefreshesTwiceASecond_AndSlidesIn()
        {
            social.Chat.Open(ann, "ANN", "");
            int reads = kit.Link.MarkedRead.Count;
            social.Process(0.6);
            Assert.That(kit.Link.MarkedRead.Count, Is.GreaterThan(reads), "refreshed");
            social.Process(0.2);
            VisualElement frame = InChat<VisualElement>("Frame");
            Assert.That(frame.style.translate.value.x.value, Is.EqualTo(0f).Within(0.01f), "slid in");
        }
    }
}
