using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The FRIENDS window and the lobby's online signals (UI/Screens/Social/SocialFriends.cs) against lobby_friends.gd on
    /// main, over a fake online service: run_tests.gd _test_online_status (blocked players are not counted or listed),
    /// the lists (PLAYERS: online, then ALL PLAYERS by last seen; MY FRIENDS with CHAT; REQUESTS with ACCEPT / DECLINE),
    /// the search by name and ID (a start of an ID asks IS IT YOUR FRIEND? first), the challenge popup, a friend
    /// request's popup or notice and a friend's message notice, and SETTINGS > ONLINE's switches: FRIEND REQUESTS,
    /// FRIENDS CHAT and VIBRATION.
    /// </summary>
    public sealed class SocialFriendsTests
    {
        SocialTestKit kit;
        VisualElement root;
        SocialDialogs dialogs;
        SocialLobby social;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            root = new VisualElement { name = "LobbyUi" };
            dialogs = new SocialDialogs(root);
            social = new SocialLobby(kit.Game, kit.Link, dialogs, kit.Env.Env);
            social.Ready();
        }

        [TearDown]
        public void Drop()
        {
            social.Exit();
            kit.Dispose();
        }

        static string Id(string seed) => SocialTestKit.Id(seed);

        static string Code(string id) => SocialTexts.FriendCode(id);

        long Now => kit.Env.Now;

        T Find<T>(string name) where T : VisualElement => root.Q<T>(name);

        void Tap(string name)
        {
            var b = Find<UiButton>(name);
            Assert.That(b, Is.Not.Null, name);
            Assert.That(b.Disabled, Is.False, name + " can be tapped");
            b.EmitPressed();
        }

        /// <summary>The list row a player's name button sits in.</summary>
        VisualElement Row(string id)
        {
            var who = Find<UiButton>("Player_" + Code(id));
            return who?.parent;
        }

        List<string> Listed()
        {
            var ids = new List<string>();
            social.Friends.List.Query<UiButton>().ForEach(b =>
            {
                if (b.name.StartsWith("Player_", System.StringComparison.Ordinal))
                    ids.Add(b.name.Substring(7));
            });
            return ids;
        }

        Label TextLabel(string text)
        {
            Label found = null;
            root.Query<Label>().ForEach(l =>
            {
                if (found == null && l.text == text)
                    found = l;
            });
            return found;
        }

        /// <summary>The open popup's button that reads `text` (null: none).</summary>
        UiButton ButtonText(string text)
        {
            UiButton found = null;
            dialogs.Modal?.Query<UiButton>().ForEach(b =>
            {
                if (found == null && b.text == text)
                    found = b;
            });
            return found;
        }

        [Test]
        public void Online_StatusCountsOnlyTheListedPlayers_BlockedOnesLeftOut()
        {
            string x = Id("blocked-x");
            kit.Link.Online(x, "XENA");
            kit.Game.Block(x, "XENA");
            social.Friends.Open("online");
            Assert.That(kit.Link.DirectoryCalls, Does.Contain("start window"), "the window listens to the player cards");
            Assert.That(kit.Link.Lobbies, Is.GreaterThan(0));
            UiBox list = social.Friends.List;
            Assert.That(social.Friends.StatusLine.text, Is.EqualTo("LOOKING FOR PLAYERS ONLINE..."));
            Assert.That(list.childCount, Is.EqualTo(1), "a blocked player online is not listed");
            kit.Game.Unblock(x);
            social.Friends.Refresh();
            Assert.That(social.Friends.StatusLine.text, Is.EqualTo("PLAYERS ONLINE"));
            Assert.That(list.childCount, Is.EqualTo(2));
            Assert.That(UiLayout.IsVisible(social.Friends.StatusLine), Is.False, "the heading is the list's first row");
            Assert.That(list[0].name, Is.EqualTo("OnlineHead"));
            Assert.That(((Label)list[0]).text, Is.EqualTo("PLAYERS ONLINE"));
            Assert.That(Find<UiButton>("Player_" + Code(x)).text, Is.EqualTo("XENA  #" + Code(x)));
        }

        [Test]
        public void Online_AllPlayers_NewestFirst_LastSeen_BlockedLeftOut()
        {
            string y = Id("player-y"), z = Id("player-z"), w = Id("player-w");
            kit.Link.Card(y, "YURI", Now - 300);
            kit.Link.Card(z, "ZED", Now - 90000);
            kit.Link.Card(w, "WREN", Now - 10);
            kit.Game.Block(w, "WREN");
            social.Friends.Open("online");
            Assert.That(Find<Label>("AllPlayersHead").text, Is.EqualTo("ALL PLAYERS  ·  2"));
            Assert.That(Listed(), Is.EqualTo(new[] { Code(y), Code(z) }), "the most recently seen first, the blocked one left out");
            Assert.That(Row(y).Q<Label>("RowStatus").text, Is.EqualTo("LAST SEEN 5 MIN AGO"));
            Assert.That(Row(z).Q<Label>("RowStatus").text, Is.EqualTo("LAST SEEN 1 DAY AGO"));
            Assert.That(Row(y).Q<UiButton>("Add_" + Code(y)).text, Is.EqualTo("ADD FRIEND"));
            Assert.That(Row(y).Q<UiButton>("Duel_" + Code(y)), Is.Null, "no duel with a player who is offline");
            Assert.That(Row(y).Q<Label>("RowLevel").text, Is.EqualTo("LV 3"), "the level on the name's banner");
            Assert.That(UiLayout.GetMeta(Row(y).Q("RowAvatar"), "avatar"), Is.EqualTo("howler"), "the picture from their card");
        }

        /// <summary>The banner of a row lies under the player's name: it is the button's StyleBox (Godot's order: the StyleBox,
        /// the text, then what a Draw handler paints). Painted by a Draw handler it hid every friend's name and code.</summary>
        [Test]
        public void TheNameStandsOverItsBanner()
        {
            string y = Id("player-y");
            kit.Link.Card(y, "YURI", Now - 300);
            social.Friends.Open("online");
            var who = Find<UiButton>("Player_" + Code(y));
            Assert.That(who.text, Is.EqualTo("YURI  #" + Code(y)));
            Rect band = default;
            foreach (var (mode, shade) in new[] { (UiButton.DrawMode.Normal, 0.55f), (UiButton.DrawMode.Hover, 0.7f),
                (UiButton.DrawMode.Pressed, 0.4f), (UiButton.DrawMode.HoverPressed, 0.4f) })
            {
                var box = who.DrawnStyleBox(mode) as StyleBoxTexture;
                Assert.That(box, Is.Not.Null, mode + ": the banner is what the button draws under its text");
                Assert.That(box.Texture, Is.Not.Null, mode.ToString());
                Assert.That(box.ModulateColor, Is.EqualTo(new Color(shade, shade, shade)), mode + ": darkened for the name");
                Assert.That(box.GetMargin(StyleBox.Side.Left), Is.EqualTo(14f), mode.ToString());
                Assert.That(box.GetMargin(StyleBox.Side.Right), Is.EqualTo(40f), mode + ": the name ends before the \">\"");
                band = box.Region;
            }
            Sprite art = SocialKit.BannerArt("");
            Assert.That(band.height, Is.EqualTo(art.rect.height * 0.5f / art.texture.height).Within(1e-5f), "the middle half of the banner");
            Assert.That(band.center.y, Is.EqualTo(art.rect.center.y / art.texture.height).Within(1e-5f));
        }

        [Test]
        public void Online_Rows_AddFriend_Duel_Cancel_InAMatch()
        {
            string p = Id("pike"), q = Id("quin");
            kit.Link.Online(p, "PIKE");
            kit.Link.Online(q, "QUIN", inMatch: true);
            social.Friends.Open("online");
            Assert.That(Row(q).Q<Label>("RowStatus").text, Is.EqualTo("IN A MATCH"));
            Assert.That(Row(q).Q<UiButton>("Duel_" + Code(q)).Disabled, Is.True, "no challenge to a player in a match");
            Assert.That(Row(p).Q<Label>("RowStatus").text, Is.EqualTo("ONLINE"));
            Tap("Add_" + Code(p));
            Assert.That(kit.Link.Requested, Is.EqualTo(new[] { p }));
            var asked = Find<UiButton>("Add_" + Code(p));
            Assert.That(asked.text, Is.EqualTo("ASKED"));
            Assert.That(asked.Disabled, Is.True);
            Tap("Duel_" + Code(p));
            Assert.That(kit.Link.Invites, Is.EqualTo(new[] { p }));
            Assert.That(social.Friends.StatusLine.text, Is.EqualTo("WAITING FOR PIKE TO ACCEPT..."));
            Assert.That(UiLayout.IsVisible(social.Friends.StatusLine), Is.True);
            Tap("Cancel_" + Code(p));
            Assert.That(kit.Link.Cancels, Is.EqualTo(1));
            Assert.That(Find<UiButton>("Duel_" + Code(p)), Is.Not.Null, "the row reads DUEL 1 VS 1 again");
            kit.Env.Update = true;
            Tap("Duel_" + Code(p));
            Assert.That(kit.Env.Calls, Does.Contain("update"), "a version the server no longer takes challenges nobody");
            Assert.That(kit.Link.Invites.Count, Is.EqualTo(1));
        }

        [Test]
        public void Requests_AcceptAndDecline_TheCountFollows()
        {
            string a = Id("anna"), b = Id("boris");
            kit.Link.Asks(a, "ANNA");
            kit.Link.Asks(b, "BORIS");
            social.Friends.Open("requests");
            Assert.That(Find<UiButton>("Tab_requests").text, Is.EqualTo("REQUESTS  2"));
            Assert.That(TextLabel("WANTS TO BE FRIENDS"), Is.Not.Null);
            VisualElement annaRow = TextLabel("ANNA  #" + Code(a)).parent;
            annaRow.Q<UiButton>("FriendAccept").EmitPressed();
            Assert.That(kit.Game.IsFriend(a), Is.True);
            Assert.That(kit.Link.Answers, Is.EqualTo(new[] { (a, true) }));
            Assert.That(Find<UiButton>("Tab_requests").text, Is.EqualTo("REQUESTS  1"));
            Assert.That(TextLabel("ANNA  #" + Code(a)), Is.Null);
            TextLabel("BORIS  #" + Code(b)).parent.Q<UiButton>("FriendDecline").EmitPressed();
            Assert.That(kit.Game.IsFriend(b), Is.False);
            Assert.That(Find<UiButton>("Tab_requests").text, Is.EqualTo("REQUESTS"));
            Assert.That(Find<Label>("EmptyText").text, Is.EqualTo("NO FRIEND REQUESTS RIGHT NOW"));
            kit.Link.Asks(a, "ANNA");
            kit.Link.Status = "offline";
            social.Friends.Open("requests");
            Assert.That(Find<UiButton>("FriendAccept").Disabled, Is.True, "an answer goes through the relay: greyed offline");
            Assert.That(Find<UiButton>("FriendDecline").Disabled, Is.True);
            Assert.That(social.Friends.StatusLine.text, Is.EqualTo("CONNECTING..."), "offline the status says why");
        }

        [Test]
        public void Friends_IdAndCopy_FriendsWithChat_BlockedHidden_RequestsLink()
        {
            social.Friends.Open("friends");
            string me = kit.Link.MyId;
            Assert.That(Find<Label>("MyId").text, Is.EqualTo("YOUR ID:  " + Code(me)));
            Assert.That(Find<Label>("MyIdPart2").text, Is.EqualTo("2ND PART:  " + SocialTexts.IdPart2(me)));
            Assert.That(Find<Label>("EmptyText").text, Is.EqualTo("YOU HAVE NO FRIENDS YET"));
            Find<UiButton>("EmptyLink").EmitPressed();
            Assert.That(social.Friends.Kind, Is.EqualTo("online"), "FIND PLAYERS opens PLAYERS");
            social.Friends.Open("friends");
            Tap("CopyId");
            Assert.That(kit.Env.Clip, Is.EqualTo(GStr.ToUpper(me)), "COPY gives the whole ID");
            social.Friends.Refresh();
            Assert.That(social.Friends.StatusLine.text, Is.EqualTo("ID COPIED"));

            string f = Id("fern"), g = Id("gus"), x = Id("xena");
            kit.Game.AddFriend(f, "FERN");
            kit.Game.AddFriend(g, "GUS");
            kit.Link.Online(f, "FERN");
            kit.Link.Card(g, "GUS", Now - 7200);
            kit.Game.Block(x, "XENA");
            ((GDict)kit.Game.Profile["friends"])[x] = new GDict { ["name"] = "XENA" };     // (a friend entry for a blocked id)
            kit.Link.UnreadBy[f] = 3;
            kit.Link.Asks(Id("anna"), "ANNA");
            social.Friends.Open("friends");
            Assert.That(Listed(), Is.EquivalentTo(new[] { Code(f), Code(g) }), "never a blocked friend");
            Assert.That(Row(f).Q<Label>("RowStatus").text, Is.EqualTo("ONLINE"));
            Assert.That(Row(g).Q<Label>("RowStatus").text, Is.EqualTo("LAST SEEN 2 H AGO"));
            var chat = Row(f).Q<UiButton>("FriendChat");
            Assert.That(chat.text, Is.EqualTo("CHAT 3"));
            Assert.That(Row(g).Q<UiButton>("FriendChat").text, Is.EqualTo("CHAT"));
            Assert.That(Row(f).Q<UiButton>("Duel_" + Code(f)), Is.Not.Null, "an online friend can be challenged");
            Assert.That(Row(f).Q<UiButton>("Add_" + Code(f)), Is.Null);
            chat.EmitPressed();
            Assert.That(kit.Env.Calls, Does.Contain("chat FERN friends"));
            var link = Find<UiButton>("RequestsLink");
            Assert.That(link.text, Is.EqualTo("1 FRIEND REQUEST WAITING >>"));
            link.EmitPressed();
            Assert.That(social.Friends.Kind, Is.EqualTo("requests"));
            Find<UiButton>("FriendsBlocked").EmitPressed();
            Assert.That(social.Profile.Layer, Is.Not.Null, "BLOCKED opens PROFILE's BLOCKED");
            Assert.That(social.Profile.Tab, Is.EqualTo("blocked"));
        }

        void Search(string text)
        {
            Find<UiLineEdit>("FriendSearch").Text = text;
            Tap("FriendSearchGo");
        }

        [Test]
        public void ASearchForNothingSaysWhatToTypeWithOrWithoutTheNet()
        {
            social.Friends.Open("friends");
            Assert.That(Find<Label>("SearchEmpty"), Is.Null, "nothing was searched for yet");
            foreach (string text in new[] { "", "   " })
            {
                Search(text);
                Assert.That(Find<Label>("SearchEmpty").text, Is.EqualTo("TYPE A NAME OR ID"));
                Assert.That(Find<Label>("EmptyText").text, Is.EqualTo("YOU HAVE NO FRIENDS YET"), "the page is as it was");
            }
            Search("QQQQ");
            Assert.That(Find<Label>("SearchEmpty"), Is.Null, "a name was typed");
            Search("");
            Assert.That(Find<Label>("SearchEmpty"), Is.Not.Null);
            social.Friends.Open("friends");
            Assert.That(Find<Label>("SearchEmpty"), Is.Null, "the page opened again");
        }

        [Test]
        public void Search_ByNameAndById_AStartOfAnIdAsksFirst()
        {
            string y = Id("player-y"), b = Id("blocked-b");
            kit.Link.Card(y, "YURI", Now - 60);
            kit.Link.Card(b, "YUKO", Now - 60);
            kit.Game.Block(b, "YUKO");
            social.Friends.Open("friends");
            Search("yu");
            Assert.That(social.Friends.Query, Is.EqualTo("YU"));
            Assert.That(Listed(), Is.EqualTo(new[] { Code(y) }), "a found blocked player stays hidden");
            Assert.That(Row(y).Q<UiButton>("Add_" + Code(y)), Is.Not.Null, "a found player who is not a friend: ADD FRIEND");
            Assert.That(Find<Label>("IdSearchHint"), Is.Null, "a name search has no ID hint");
            Search("QQQQ");
            Assert.That(TextLabel("NO PLAYER MATCHES \"QQQQ\""), Is.Not.Null);

            Search(GStr.ToLower(Code(y)));
            Assert.That(Listed(), Is.EqualTo(new[] { Code(y) }));
            Assert.That(Find<Label>("IdSearchHint").text, Is.EqualTo(SocialTexts.START_ONLY));
            Tap("Add_" + Code(y));
            Assert.That(kit.Link.Requested, Is.Empty, "a player found by the start of an ID only is asked about first");
            Assert.That(Find<Label>("ConfirmText").text, Does.EndWith(SocialTexts.IdPart2(y)));
            Assert.That(Find<Label>("ConfirmText").text, Does.StartWith("YURI was found by the start of the ID only"));
            Tap("ConfirmOk");
            Assert.That(kit.Link.Requested, Is.EqualTo(new[] { y }));
            Assert.That(social.Friends.Kind, Is.EqualTo("friends"), "the window opens again");
            Assert.That(Find<UiButton>("Add_" + Code(y)).text, Is.EqualTo("ASKED"));

            string z = Id("player-z");
            kit.Link.Card(z, "ZED", Now - 60);
            Search(z);
            Assert.That(social.Friends.Query, Is.EqualTo(GStr.ToUpper(z)), "the whole ID that COPY gives");
            Assert.That(Find<Label>("IdSearchHint"), Is.Null, "the whole ID names one player for sure");
            Tap("Add_" + Code(z));
            Assert.That(kit.Link.Requested, Is.EqualTo(new[] { y, z }), "sent at once");
        }

        /// <summary>[Unity only] A whole ID is asked for by itself: who has it is found though this phone does not see them, and
        /// when nobody has it the page says so. Closing the window ends it.</summary>
        [Test]
        public void Search_ByTheWholeId_AsksForThatPlayer_AndSaysWhatCameOfIt()
        {
            string z = Id("player-z");
            social.Friends.Open("friends");
            string Answer() => Find<Label>("SearchNobody")?.text;
            Search("ZED");
            Search(Code(z));
            Assert.That(Answer(), Is.EqualTo("NO PLAYER MATCHES \"" + Code(z) + "\""));
            Assert.That(Find<Label>("IdSearchHint").text, Is.EqualTo(SocialTexts.PASTE_ID), "the start of an ID: the whole one finds them");
            Assert.That(kit.Link.CardAsks, Has.All.EqualTo(""), "a name or the start of an ID asks for nobody's card");

            Search(GStr.ToUpper(z));
            Assert.That(kit.Link.CardAsks[kit.Link.CardAsks.Count - 1], Is.EqualTo(z));
            Assert.That(Answer(), Is.EqualTo("LOOKING FOR THIS PLAYER..."));
            Assert.That(Find<Label>("IdSearchHint"), Is.Null);
            kit.Link.CardAnswer = "none";
            kit.Link.FireDirectory();
            social.Process(0.5);
            Assert.That(Answer(), Is.EqualTo("Not seen for 7 days. Check the ID, or ask them to open the game."));
            kit.Link.Card(z, "ZED", Now - 3 * 3600);
            kit.Link.CardAnswer = "here";
            kit.Link.FireDirectory();
            social.Process(0.5);
            Assert.That(Answer(), Is.Null);
            Assert.That(Listed(), Is.EqualTo(new[] { Code(z) }));
            Tap("Add_" + Code(z));
            Assert.That(kit.Link.Requested, Is.EqualTo(new[] { z }), "sent at once: the whole ID names one player");

            Search(Me());
            Assert.That(Answer(), Is.EqualTo(SocialTexts.OWN_ID));
            string b = Id("blocked-b");
            kit.Game.Block(b, "BOB");
            Search(b);
            Assert.That(Answer(), Is.EqualTo(SocialTexts.BLOCKED_ID));
            Assert.That(kit.Link.CardAsks[kit.Link.CardAsks.Count - 1], Is.EqualTo(""), "a blocked player is not asked for");
            kit.Link.Status = "offline";
            Search(Id("player-y"));
            Assert.That(Answer(), Is.EqualTo(SocialTexts.ID_OFFLINE));

            dialogs.CloseModal();
            social.Process(0.1);
            Assert.That(kit.Link.CardAsks[kit.Link.CardAsks.Count - 1], Is.EqualTo(""), "the window closed: nobody is asked for any more");
            social.Friends.Open("friends");
            Assert.That(kit.Link.CardAsks[kit.Link.CardAsks.Count - 1], Is.EqualTo(Id("player-y")), "open again, its search still there");
        }

        string Me() => kit.Link.MyId;

        [Test]
        public void FriendRequest_PopupOnce_AcceptOrDecline()
        {
            string a = Id("anna");
            kit.Link.Asks(a, "ANNA");
            kit.Link.FireFriends();
            Assert.That(dialogs.Modal, Is.Not.Null, "a popup when nothing else is open");
            Assert.That(TextLabel("ANNA  #" + Code(a) + " wants to be your friend"), Is.Not.Null);
            Assert.That(kit.Audio.Played, Does.Contain(("ui_select", 0.0)));
            Assert.That(kit.Platform.Buzzes, Is.EqualTo(new[] { 120 }));
            dialogs.CloseModal();
            kit.Link.FireFriends();
            Assert.That(dialogs.Modal, Is.Null, "a request pops up once");

            string b = Id("boris");
            kit.Link.Asks(b, "BORIS");
            kit.Link.FireFriends();
            Tap("AcceptFriendButton");
            Assert.That(kit.Game.IsFriend(b), Is.True);
            Assert.That(kit.Link.Answers, Is.EqualTo(new[] { (b, true) }));
            Assert.That(dialogs.Modal, Is.Null);

            string c = Id("cara");
            kit.Link.Asks(c, "CARA");
            kit.Link.FireFriends();
            ButtonText("DECLINE").EmitPressed();
            Assert.That(kit.Link.Answers, Is.EqualTo(new[] { (b, true), (c, false) }));
            Assert.That(kit.Game.IsFriend(c), Is.False);
            Assert.That(dialogs.Modal, Is.Null);
        }

        [Test]
        public void FriendRequest_SwitchesHonoured_FriendRequestsAndVibration()
        {
            kit.Game.Settings["friend_requests"] = false;              // SETTINGS > ONLINE > FRIEND REQUESTS off
            string d = Id("dora");
            kit.Link.Asks(d, "DORA");
            kit.Link.FireFriends();
            Assert.That(dialogs.Modal, Is.Null, "nothing pops up with FRIEND REQUESTS off");
            Assert.That(kit.Audio.Played, Is.Empty);
            Assert.That(kit.Platform.Buzzes, Is.Empty);
            Assert.That(Find<UiButton>("LobbyToast"), Is.Null);

            kit.Game.Settings["friend_requests"] = true;
            kit.Game.Settings["vibration"] = false;                    // SETTINGS > ONLINE > VIBRATION off
            kit.Link.FireFriends();
            Assert.That(Find<UiButton>("AcceptFriendButton"), Is.Not.Null, "on again: the request waiting shows");
            Assert.That(kit.Platform.Buzzes, Is.Empty, "no buzz with VIBRATION off");
            Assert.That(kit.Audio.Played, Does.Contain(("ui_select", 0.0)), "the sound stays");
        }

        [Test]
        public void FriendRequest_OverAnotherPopup_ANoticeWhoseTapOpensRequests()
        {
            dialogs.Notice("SOMETHING", "else is open");
            string d = Id("dora");
            kit.Link.Asks(d, "DORA");
            kit.Link.FireFriends();
            Assert.That(Find<Label>("NoticeText"), Is.Not.Null, "the open popup stays");
            var toast = Find<UiButton>("LobbyToast");
            Assert.That(toast, Is.Not.Null, "a notice at the top instead");
            Assert.That(toast.Q<Label>("ToastText").text, Is.EqualTo("FRIEND REQUEST: DORA  #" + Code(d)));
            Assert.That(toast.Q<Label>("ToastCaption").text, Is.EqualTo("TAP TO SEE"));
            toast.EmitPressed();
            Assert.That(Find<UiButton>("LobbyToast"), Is.Null, "a tap closes it");
            Assert.That(social.Friends.Kind, Is.EqualTo("requests"));
            Assert.That(social.Friends.List, Is.Not.Null);

            string e = Id("emil");
            kit.Link.Asks(e, "EMIL");
            kit.Link.FireFriends();
            Assert.That(Find<UiButton>("LobbyToast"), Is.Null, "with REQUESTS open it simply shows in the list");
            social.Friends.Refresh();
            Assert.That(TextLabel("EMIL  #" + Code(e)), Is.Not.Null);

            dialogs.Notice("SOMETHING", "else is open");
            kit.Env.Loading = true;
            kit.Link.Asks(Id("finn"), "FINN");
            kit.Link.FireFriends();
            Assert.That(Find<UiButton>("LobbyToast"), Is.Null, "no notice while a match loads");
        }

        [Test]
        public void FriendMessage_Notice_FriendsChatSwitchHonoured()
        {
            string f = Id("fern");
            kit.Game.AddFriend(f, "FERN");
            kit.Link.Chats[f] = new List<object> { new List<object> { 1L, false, "hello there wolf" } };
            kit.Link.FireChat(f);
            var toast = Find<UiButton>("LobbyToast");
            Assert.That(toast, Is.Not.Null);
            Assert.That(toast.Q<Label>("ToastText").text, Is.EqualTo("FERN: hello there wolf"));
            Assert.That(toast.Q<Label>("ToastCaption").text, Is.EqualTo("TAP TO OPEN"));
            Assert.That(kit.Audio.Played, Does.Contain(("ui_select", -12.0)));
            Assert.That(kit.Audio.Played, Does.Contain(("ui_msg", -4.0)), "the panel's message sound");
            toast.EmitPressed();
            Assert.That(kit.Env.Calls, Does.Contain("chat FERN "), "a tap opens their chat");

            kit.Game.Settings["friend_chat"] = false;                  // SETTINGS > ONLINE > FRIENDS CHAT off
            kit.Link.FireChat(f);
            Assert.That(Find<UiButton>("LobbyToast"), Is.Null, "no notice with FRIENDS CHAT off");
            kit.Game.Settings["friend_chat"] = true;
            kit.Env.Loading = true;
            kit.Link.FireChat(f);
            Assert.That(Find<UiButton>("LobbyToast"), Is.Null, "none while a match loads");
            kit.Env.Loading = false;
            kit.Link.Chats[f].Add(new List<object> { 2L, true, "my own line" });
            kit.Link.FireChat(f);
            Assert.That(Find<UiButton>("LobbyToast"), Is.Null, "not for this player's own message");
            kit.Game.Block(f, "FERN");
            kit.Link.Chats[f].Add(new List<object> { 3L, false, "after the block" });
            kit.Link.FireChat(f);
            Assert.That(Find<UiButton>("LobbyToast"), Is.Null, "never from a blocked player");
        }

        [Test]
        public void Challenge_Popup_Decline_Accept_Block_WaitsBehindABusyPopup()
        {
            string c = Id("carl");
            kit.Link.Incoming = new GDict { ["id"] = c, ["name"] = "CARL" };
            kit.Link.FireInvited("CARL");
            Assert.That(Find<Label>("ChallengeText").text, Is.EqualTo("CARL challenges you to a 1 vs 1 duel"));
            Assert.That(kit.Platform.Buzzes, Does.Contain(250));
            Assert.That(kit.Audio.Played, Does.Contain(("ui_invite", -4.0)), "the panel's invite sound");
            Tap("DeclineButton");
            Assert.That(kit.Link.ChallengeAnswers, Is.EqualTo(new[] { false }));
            Assert.That(dialogs.Modal, Is.Null);

            kit.Link.Incoming = new GDict { ["id"] = c, ["name"] = "CARL" };
            kit.Link.FireInvited("CARL");
            Tap("AcceptButton");
            Assert.That(kit.Link.ChallengeAnswers, Is.EqualTo(new[] { false, true }));
            Assert.That(Find<UiButton>("AcceptButton").Disabled, Is.True);
            Assert.That(Find<UiButton>("AcceptButton").text, Is.EqualTo("CONNECTING"));
            kit.Link.Incoming = new GDict();
            kit.Link.FireInviteFailed("CARL");
            Assert.That(Find<Label>("NoticeText").text, Is.EqualTo("CARL could not be reached: the duel did not start."));
            dialogs.CloseModal();

            dialogs.Confirm("A QUESTION", "Waiting for its answer", "OK", null);
            kit.Link.Incoming = new GDict { ["id"] = c, ["name"] = "CARL" };
            kit.Link.FireInvited("CARL");
            Assert.That(Find<UiButton>("AcceptButton"), Is.Null, "a question waiting for its answer is not replaced");
            Tap("ConfirmCancel");
            social.Process(0.016);
            Assert.That(Find<UiButton>("AcceptButton"), Is.Not.Null, "the challenge shows once the question closes");

            Tap("ChallengeBlock");
            Assert.That(Find<Label>("ConfirmText").text, Does.StartWith("Block CARL?"));
            Tap("ConfirmOk");
            Assert.That(kit.Link.Dropped, Is.EqualTo(new[] { c }));
            Assert.That(kit.Game.IsBlocked(c), Is.True);

            kit.Env.Update = true;
            string d = Id("dina");
            kit.Link.Incoming = new GDict { ["id"] = d, ["name"] = "DINA" };
            kit.Link.FireInvited("DINA");
            Tap("AcceptButton");
            Assert.That(kit.Link.ChallengeAnswers[kit.Link.ChallengeAnswers.Count - 1], Is.False, "an old version declines");
            Assert.That(kit.Env.Calls, Does.Contain("update"));
        }

        /// The PAY page, CREATING ORDER and every other coins page stay whatever the notice's tap says; the challenge shows once the
        /// page is closed.
        [TestCase("PayPage")]
        [TestCase("BuyWait")]
        [TestCase("WithdrawPage")]
        [TestCase("CoinsRecovery")]
        public void AChallengeNeverClosesACoinsPage(string node)
        {
            dialogs.OpenModal("COINS").Add(new VisualElement { name = node });
            VisualElement page = dialogs.Modal;
            kit.Link.Incoming = new GDict { ["id"] = Id("carl"), ["name"] = "CARL" };
            kit.Link.FireInvited("CARL");
            Assert.That(dialogs.Modal, Is.SameAs(page));
            Tap("LobbyToast");
            Assert.That(dialogs.Modal, Is.SameAs(page), "nor does the notice's tap");
            Assert.That(kit.Link.ChallengeAnswers, Is.Empty, "it waits for its answer");
            dialogs.CloseModal();
            social.Process(0.016);
            Assert.That(Find<UiButton>("AcceptButton"), Is.Not.Null);
        }

        /// Nor do the taps on a friend's message and on a friend request: they wait in the chat and in REQUESTS.
        [TestCase("PayPage")]
        [TestCase("BuyWait")]
        [TestCase("WithdrawPage")]
        [TestCase("CoinsRecovery")]
        public void AFriendsNoticeNeverClosesACoinsPage(string node)
        {
            dialogs.OpenModal("COINS").Add(new VisualElement { name = node });
            VisualElement page = dialogs.Modal;
            string f = Id("fern");
            kit.Game.AddFriend(f, "FERN");
            kit.Link.Chats[f] = new List<object> { new List<object> { 1L, false, "hello there" } };
            kit.Link.FireChat(f);
            Tap("LobbyToast");
            Assert.That(dialogs.Modal, Is.SameAs(page));
            Assert.That(kit.Env.Calls, Has.None.StartsWith("chat "), "the message waits in the chat");
            Assert.That(Find<UiButton>("LobbyToast"), Is.Null, "the tap closes the notice alone");
            kit.Link.Asks(Id("dora"), "DORA");
            kit.Link.FireFriends();
            Tap("LobbyToast");
            Assert.That(dialogs.Modal, Is.SameAs(page));
            Assert.That(social.Friends.Kind, Is.Not.EqualTo("requests"), "the request waits in REQUESTS");
            dialogs.CloseModal();
            kit.Link.FireChat(f);
            Tap("LobbyToast");
            Assert.That(kit.Env.Calls, Does.Contain("chat FERN "), "over the bare lobby the tap opens the chat");
        }

        /// CONNECTING: DECLINE and X end the duel that is on its way; BLOCK is off (the challenge is answered).
        [TestCase("DeclineButton")]
        [TestCase("back")]
        public void ANoAfterAcceptCallsTheDuelOff(string way)
        {
            kit.Link.Incoming = new GDict { ["id"] = Id("carl"), ["name"] = "CARL" };
            kit.Link.FireInvited("CARL");
            Tap("AcceptButton");
            kit.Link.Incoming = new GDict();           // (Cloud.Answer took it)
            Assert.That(Find<UiButton>("ChallengeBlock").Disabled, Is.True);
            Assert.That(kit.Link.CalledOff, Is.EqualTo(0));
            if (way == "back")
                dialogs.Back();
            else
                Tap(way);
            Assert.That(kit.Link.CalledOff, Is.EqualTo(1));
            Assert.That(kit.Link.ChallengeAnswers, Is.EqualTo(new[] { true }));
            Assert.That(dialogs.Modal, Is.Null);
        }

        [Test]
        public void Answers_Cancelled_Declined_TheBadge()
        {
            string p = Id("pike");
            kit.Link.Online(p, "PIKE");
            social.Friends.Open("online");
            kit.Link.FireAnswered(false, "PIKE");
            Assert.That(kit.Env.Calls, Does.Contain("declined PIKE"), "the lobby's group hears it");
            social.Friends.Refresh();
            Assert.That(social.Friends.StatusLine.text, Is.EqualTo("PIKE DECLINED (OR DID NOT ANSWER)"));
            kit.Link.FireAnswered(true, "PIKE");
            Assert.That(kit.Env.Calls, Does.Contain("accepted PIKE"));

            kit.Link.Incoming = new GDict { ["id"] = p, ["name"] = "PIKE" };
            VisualElement page = dialogs.Modal;
            kit.Link.FireInvited("PIKE");
            // (the challenge took the open window away here: it might have been a payment's)
            Assert.That(dialogs.Modal, Is.SameAs(page), "the open window stays");
            Assert.That(Find<UiButton>("LobbyToast").Q<Label>("ToastText").text, Is.EqualTo("PIKE challenges you to a 1 vs 1 duel"));
            Tap("LobbyToast");
            Assert.That(Find<UiButton>("AcceptButton"), Is.Not.Null, "the notice's tap lets the challenge in");
            kit.Link.Incoming = new GDict();
            kit.Link.FireInviteCancelled();
            Assert.That(dialogs.Modal, Is.Null, "the challenger called it off: its popup goes");

            var friendsButton = new VisualElement { name = "FriendsButton" };
            root.Add(friendsButton);
            kit.Link.UnreadBy[p] = 3;
            social.Process(0.6);
            var badge = friendsButton.Q<Label>("UnreadBadge");
            Assert.That(badge.text, Is.EqualTo("3"));
            Assert.That(UiLayout.IsVisible(badge), Is.True);
            kit.Link.UnreadBy[p] = 12;
            social.Process(0.6);
            Assert.That(badge.text, Is.EqualTo("9+"));
            kit.Link.UnreadBy.Clear();
            social.Process(0.6);
            Assert.That(UiLayout.IsVisible(badge), Is.False);
        }

        [Test]
        public void TheNumberOnFriendsCountsTheRequestsThatWaitForAnAnswer()
        {
            var friendsButton = new VisualElement { name = "FriendsButton" };
            root.Add(friendsButton);
            string anna = Id("anna"), pike = Id("pike");
            kit.Link.Asks(anna, "ANNA");             // (it came in a match, or while the app was closed: no lobby heard of it)
            social.Process(0.6);
            var badge = friendsButton.Q<Label>("UnreadBadge");
            Assert.That(badge.text, Is.EqualTo("1"));
            Assert.That(UiLayout.IsVisible(badge), Is.True);
            Assert.That(dialogs.Modal, Is.Null);

            dialogs.Confirm("A QUESTION", "Waiting for its answer", "OK", null);
            kit.Link.Asks(pike, "PIKE");             // over an open window there is only a short notice
            kit.Link.FireFriends();
            kit.Link.UnreadBy[Id("carl")] = 3;
            social.Process(0.6);
            Assert.That(badge.text, Is.EqualTo("5"), "two requests and three messages");
            kit.Link.UnreadBy.Clear();
            Tap("ConfirmCancel");

            kit.Link.AnswerFriend(anna, true);
            social.Process(0.6);
            Assert.That(badge.text, Is.EqualTo("1"));
            kit.Game.Settings["friend_requests"] = false;
            social.Process(0.6);
            Assert.That(UiLayout.IsVisible(badge), Is.False, "FRIEND REQUESTS off: none is shown and none is counted");
            kit.Game.Settings["friend_requests"] = true;
            social.Process(0.6);
            Assert.That(UiLayout.IsVisible(badge), Is.True);
            kit.Link.AnswerFriend(pike, false);
            social.Process(0.6);
            Assert.That(UiLayout.IsVisible(badge), Is.False, "all answered");
        }

        [Test]
        public void OtherPages_AreOtherLanes_AndTheExitCallsOffAChallenge()
        {
            kit.Env.Calls.Clear();                // (the lobby's ready: the TEAM box's size, SocialTeam.OnGroupChanged)
            social.Friends.Open("rooms");
            social.Friends.Open("local");
            Assert.That(kit.Env.Calls, Is.EqualTo(new[] { "open rooms", "open local" }));
            Assert.That(dialogs.Modal, Is.Null);
            social.Friends.Open("online");
            dialogs.CloseModal();
            social.Process(0.016);
            Assert.That(kit.Link.DirectoryCalls, Is.EqualTo(new[] { "start window", "stop window" }), "no window: the cards are let go");
            int cancels = kit.Link.Cancels;
            social.Exit();
            Assert.That(kit.Link.Cancels, Is.EqualTo(cancels + 1), "leaving the lobby calls off a challenge waiting");
            kit.Link.Asks(Id("anna"), "ANNA");
            kit.Link.FireFriends();
            Assert.That(dialogs.Modal, Is.Null, "the lobby gone, its links to the service are gone");
        }
    }
}
