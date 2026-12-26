using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The lobby's social panel (UI/Screens/Social/SocialPanel.cs) against lobby_social.gd on main, over a fake online
    /// service: the arrow at the right edge (hidden in a room and in the wardrobe), FRIENDS (online first, by name; where
    /// each one is; the invite "+" on an online friend only, for the leader, into a group with room), RECENT (a stranger
    /// has ADD FRIEND, then ASKED), the search by name or ID start, the empty lines, PLAYERS ONLINE under the friends
    /// (five at most, by name, never a blocked player; a tap opens their card), the status, REFRESH, GROUP CODE, the
    /// rows following the players (group_lobby_check.gd _social_live: one refill for two signals, none with nothing
    /// changed) and the lobby's sounds for an invite or a message. SocialHooks: what the lobby's buttons call.
    /// </summary>
    public sealed class SocialPanelTests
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
            SocialHooks.Detach(social);
            social.Exit();
            kit.Dispose();
        }

        static string Id(string seed) => SocialTestKit.Id(seed);

        static string Code(string id) => SocialTexts.FriendCode(id);

        long Now => kit.Env.Now;

        T Find<T>(string name) where T : VisualElement => root.Q<T>(name);

        T InPanel<T>(string name) where T : VisualElement => dialogs.Modal?.Q<T>(name);

        static void Tap(UiButton b, string what)
        {
            Assert.That(b, Is.Not.Null, what);
            Assert.That(b.Disabled, Is.False, what + " can be tapped");
            b.EmitPressed();
        }

        void Tap(string name) => Tap(InPanel<UiButton>(name) ?? Find<UiButton>(name), name);

        /// <summary>The names under the open panel's list that start with `prefix`, in the order they show.</summary>
        List<string> Named(string prefix)
        {
            var names = new List<string>();
            social.Panel.List?.Query<VisualElement>().ForEach(e =>
            {
                if (e.name != null && e.name.StartsWith(prefix, System.StringComparison.Ordinal))
                    names.Add(e.name);
            });
            return names;
        }

        static string[] Rows(params string[] ids)
        {
            var names = new string[ids.Length];
            for (int i = 0; i < ids.Length; i++)
                names[i] = "SocialRow_" + Code(ids[i]);
            return names;
        }

        VisualElement Row(string id) => InPanel<VisualElement>("SocialRow_" + Code(id));

        string Where(string id) => Row(id).Q<Label>("SocialWhere").text;

        UiButton Plus(string id) => Row(id).Q<UiButton>("SocialInvite_" + Code(id));

        void Friend(string seed, string name, bool online = false, bool inMatch = false)
        {
            string id = Id(seed);
            kit.Game.AddFriend(id, name);
            if (online)
                kit.Link.Online(id, name, inMatch);
        }

        int Played(string sound)
        {
            int n = 0;
            foreach (var p in kit.Audio.Played)
            {
                if (p.name == sound)
                    n++;
            }
            return n;
        }

        static GDict Recent(string id, string name) => new GDict { ["id"] = id, ["name"] = name, ["t"] = 1L };

        // ---------------------------------------------------------------- the arrow

        [Test]
        public void Arrow_ShowsWithTheLobbysControls_AndOpensThePanel()
        {
            var arrow = Find<UiButton>("SocialArrow");
            Assert.That(arrow, Is.Not.Null, "the arrow at the right edge");
            Assert.That(arrow.text, Is.EqualTo("<"));
            Assert.That(arrow.GetThemeColor("font_color"), Is.EqualTo(UiKit.TEXT), "quiet: teal is PLAY's");
            social.Process(0.016);
            Assert.That(UiLayout.IsVisible(arrow), Is.True);
            kit.Link.Room = true;
            social.Process(0.016);
            Assert.That(UiLayout.IsVisible(arrow), Is.False, "not in a custom room");
            kit.Link.Room = false;
            kit.Env.Wardrobe = true;
            social.Process(0.016);
            Assert.That(UiLayout.IsVisible(arrow), Is.False, "not in the wardrobe");
            kit.Env.Wardrobe = false;
            social.Process(0.016);
            Assert.That(UiLayout.IsVisible(arrow), Is.True);
            Tap(arrow, "the arrow");
            Assert.That(InPanel<UiPanel>("SocialPanel"), Is.Not.Null);
            Assert.That(social.Panel.Tab, Is.EqualTo("friends"));
            Assert.That(InPanel<UiButton>("SocialTab_friends").text, Is.EqualTo("FRIENDS"));
            Assert.That(InPanel<UiButton>("SocialTab_recent").text, Is.EqualTo("RECENT"));
            Assert.That(InPanel<UiButton>("SocialClose").text, Is.EqualTo(">"));
            social.Exit();
            Assert.That(Find<UiButton>("SocialArrow"), Is.Null, "the arrow goes with the lobby");
        }

        // ---------------------------------------------------------------- FRIENDS

        [Test]
        public void Friends_OnlineFirstByName_WhereEachIs_TheInviteOnTheOnlineFriendOnly()
        {
            Friend("charlie", "CHARLIE");
            Friend("delta", "DELTA", true);
            Friend("bravo", "BRAVO", true, true);
            Friend("alfa", "ALFA", true);
            kit.Link.Mates.Add(kit.Link.MyId);
            kit.Link.Mates.Add(Id("delta"));
            social.Panel.Open("friends");
            Assert.That(Named("SocialRow_"), Is.EqualTo(Rows(Id("alfa"), Id("bravo"), Id("delta"), Id("charlie"))),
                "online first, then by name");
            Assert.That(Row(Id("alfa")).Q<Label>("SocialName").text, Is.EqualTo("ALFA"));
            Assert.That(Row(Id("alfa")).Q("RowAvatar"), Is.Not.Null, "the picture");
            Assert.That(Where(Id("alfa")), Is.EqualTo("ONLINE"));
            Assert.That(Row(Id("alfa")).Q<Label>("SocialWhere").style.color.value, Is.EqualTo(SocialTexts.ONLINE_GREEN));
            Assert.That(Where(Id("bravo")), Is.EqualTo("IN A MATCH"));
            Assert.That(Where(Id("delta")), Is.EqualTo("IN YOUR TEAM"));
            Assert.That(Where(Id("charlie")), Is.EqualTo("OFFLINE"));
            Assert.That(Row(Id("charlie")).Q<Label>("SocialWhere").style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            Assert.That(Plus(Id("alfa")).Disabled, Is.False, "the online friend can be invited");
            Assert.That(Plus(Id("bravo")).Disabled, Is.True, "not one in a match");
            Assert.That(Plus(Id("delta")).Disabled, Is.True, "not one in the group already");
            Assert.That(Plus(Id("charlie")).Disabled, Is.True, "not one offline");
            Assert.That(Row(Id("alfa")).Q<UiButton>("SocialAdd_" + Code(Id("alfa"))), Is.Null, "a friend has no ADD FRIEND");
            Tap(Plus(Id("alfa")), "ALFA's +");
            Assert.That(kit.Env.Calls, Does.Contain("ask ALFA"), "a GROUP INVITE through the lobby's group");
        }

        [Test]
        public void Invite_TheLeaderOnly_IntoAGroupWithRoom()
        {
            Friend("alfa", "ALFA", true);
            kit.Link.Leader = false;
            social.Panel.Open("friends");
            Assert.That(Plus(Id("alfa")).Disabled, Is.True, "a member does not invite");
            kit.Link.Leader = true;
            kit.Link.Mates.AddRange(new[] { kit.Link.MyId, Id("mate-a"), Id("mate-b"), Id("mate-c") });
            social.Panel.Open();
            Assert.That(Plus(Id("alfa")).Disabled, Is.True, "a full group (GROUP_MAX)");
            kit.Link.Mates.RemoveAt(3);
            social.Panel.Open();
            Assert.That(Plus(Id("alfa")).Disabled, Is.False, "a place is free");
        }

        /// <summary>Nothing under the tabs is glued to an edge of the panel: the tools, the search field, a row and the empty line
        /// keep SocialPanel.INSET from both, on both tabs, on the narrowest screen and on a wide one.</summary>
        [TestCase(1280)]
        [TestCase(1600)]
        public void WordsAndFieldsKeepOffThePanelsEdges(int screen)
        {
            using var window = new GodotWindow(kit.Fonts, screen, 720);
            window.Show(root);
            foreach (string tab in new[] { "friends", "recent" })
            {
                social.Panel.Open(tab);
                window.LayOut();
                foreach (string part in new[] { "SocialStatus", "SocialGroupCode", "SocialSearch", "SocialEmpty" })
                    KeepsOff(InPanel<VisualElement>(part), tab);
            }
            Friend("alfa", "ALFA");
            social.Panel.Open("friends");
            window.LayOut();
            KeepsOff(InPanel<VisualElement>("SocialRow_" + Code(Id("alfa"))), "a friend's row");
            Assert.That(InPanel<Label>("SocialName").layout.width, Is.GreaterThan(80f), "his name has its room");
        }

        void KeepsOff(VisualElement e, string where)
        {
            Rect panel = InPanel<VisualElement>("SocialPanel").worldBound, r = e.worldBound;
            Assert.That(r.width, Is.GreaterThan(0f), where + ": " + e.name);
            Assert.That(r.xMin, Is.GreaterThanOrEqualTo(panel.xMin + SocialPanel.INSET - 0.5f), where + ": " + e.name + ", left");
            Assert.That(r.xMax, Is.LessThanOrEqualTo(panel.xMax - SocialPanel.INSET + 0.5f), where + ": " + e.name + ", right");
        }

        [Test]
        public void Search_ByNameOrIdStart_TheEmptyLines_AddFriends()
        {
            Friend("alfa", "ALFA");
            Friend("bravo", "BRAVO");
            social.Panel.Open("friends");
            var search = InPanel<UiLineEdit>("SocialSearch");
            Assert.That(search.MaxLength, Is.EqualTo(24));
            Assert.That(search.PlaceholderText, Is.EqualTo("SEARCH NAME OR ID"));
            search.Text = "  al ";
            search.EmitTextSubmitted();
            Assert.That(Named("SocialRow_"), Is.EqualTo(Rows(Id("alfa"))), "a part of the name");
            Assert.That(InPanel<UiLineEdit>("SocialSearch").Text, Is.EqualTo("AL"), "the search stays in the box");
            search = InPanel<UiLineEdit>("SocialSearch");
            search.Text = "f144";
            search.EmitTextSubmitted();
            Assert.That(Named("SocialRow_"), Is.EqualTo(Rows(Id("bravo"))), "the start of the ID");
            search = InPanel<UiLineEdit>("SocialSearch");
            search.Text = GStr.Left(GStr.ToUpper(Id("bravo")), 24);
            search.EmitTextSubmitted();
            Assert.That(Named("SocialRow_"), Is.EqualTo(Rows(Id("bravo"))), "the ID as COPY gives it, as much of it as the box takes");
            search = InPanel<UiLineEdit>("SocialSearch");
            search.Text = "zzz";
            search.EmitTextSubmitted();
            Assert.That(InPanel<Label>("SocialEmpty").text, Is.EqualTo("NO PLAYERS MATCH"));
            Assert.That(InPanel<UiButton>("SocialAddFriends"), Is.Not.Null);
            search = InPanel<UiLineEdit>("SocialSearch");
            search.Text = "";
            search.EmitTextSubmitted();
            Assert.That(Named("SocialRow_").Count, Is.EqualTo(2));
            kit.Game.RemoveFriend(Id("alfa"));
            kit.Game.RemoveFriend(Id("bravo"));
            social.Panel.Open("recent");
            Assert.That(InPanel<Label>("SocialEmpty").text, Is.EqualTo("You have not played with others yet."));
            Assert.That(InPanel<UiButton>("SocialAddFriends"), Is.Null, "ADD FRIENDS is FRIENDS' own");
            social.Panel.Open("friends");
            Assert.That(InPanel<Label>("SocialEmpty").text, Is.EqualTo("NO FRIENDS YET"));
            Tap("SocialAddFriends");
            Assert.That(social.Friends.List, Is.Not.Null, "ADD FRIENDS: FRIENDS > PLAYERS");
            Assert.That(InPanel<UiButton>("Tab_online"), Is.Not.Null);
        }

        // ---------------------------------------------------------------- RECENT

        [Test]
        public void Recent_AStrangerHasAddFriend_ThenAsked_OrWhyNot()
        {
            string r1 = Id("romeo"), r2 = Id("tango"), r3 = Id("sierra"), f1 = Id("alfa");
            Friend("alfa", "ALFA");
            kit.Link.Card(r1, "ROMEO", Now - 600);
            kit.Game.Block(r3, "SIERRA");
            kit.Game.Profile["recent"] = new List<object> { Recent(r1, "ROMEO"), Recent(f1, "ALFA"), Recent(r3, "SIERRA"), Recent(r2, "TANGO") };
            social.Panel.Open("recent");
            Assert.That(social.Panel.Tab, Is.EqualTo("recent"));
            Assert.That(Named("SocialRow_"), Is.EqualTo(Rows(r1, f1, r2)), "the players last met, in their order; never a blocked one");
            Assert.That(Row(f1).Q<UiButton>("SocialInvite_" + Code(f1)), Is.Not.Null, "a friend: the +");
            var add = Row(r1).Q<UiButton>("SocialAdd_" + Code(r1));
            Assert.That(add.text, Is.EqualTo("ADD FRIEND"));
            Assert.That(Row(r1).Q<UiButton>("SocialInvite_" + Code(r1)), Is.Null, "only a friend can be invited");
            Tap(add, "ADD FRIEND");
            Assert.That(kit.Link.Requested, Is.EqualTo(new[] { r1 }));
            Assert.That(Find<Label>("ToastText").text, Is.EqualTo("FRIEND REQUEST SENT"));
            Assert.That(Find<Label>("ToastCaption").text, Is.EqualTo("ROMEO"));
            add = Row(r1).Q<UiButton>("SocialAdd_" + Code(r1));
            Assert.That(add.text, Is.EqualTo("ASKED"), "the panel again: the request went out");
            Assert.That(add.Disabled, Is.True);
            Tap(Row(r2).Q<UiButton>("SocialAdd_" + Code(r2)), "ADD FRIEND for a player never seen");
            Assert.That(Find<Label>("ToastText").text, Is.EqualTo("REQUEST NOT SENT"));
            Assert.That(Find<Label>("ToastCaption").text, Is.EqualTo("Try again when you are online."));
            Assert.That(Row(r2).Q<UiButton>("SocialAdd_" + Code(r2)).text, Is.EqualTo("ADD FRIEND"));
        }

        // ---------------------------------------------------------------- PLAYERS ONLINE

        [Test]
        public void PlayersOnline_UnderTheFriends_FiveAtMostByName_NeverBlockedOrMe()
        {
            Friend("friend-f", "FRIENDO", true);
            foreach (string p in new[] { "p6", "p2", "p7", "p4", "p1", "p5", "p3" })
                kit.Link.Online(Id(p), GStr.ToUpper(p));
            kit.Link.Online(Id("aaa"), "AAA");
            kit.Game.Block(Id("aaa"), "AAA");
            kit.Link.Online(kit.Link.MyId, "NEO WOLF 7");
            social.Panel.Open("friends");
            Assert.That(Named("SocialRow_"), Is.EqualTo(Rows(Id("friend-f"))), "the friends' rows");
            Assert.That(InPanel<Label>("SocialOnlineHead").text, Is.EqualTo("PLAYERS ONLINE"));
            var want = new List<string>();
            foreach (string p in new[] { "p1", "p2", "p3", "p4", "p5" })
                want.Add("SocialOnline_" + Code(Id(p)));
            Assert.That(Named("SocialOnline_"), Is.EqualTo(want), "ONLINE_MAX by name; not the blocked one, not this phone");
            var row = InPanel<VisualElement>("SocialOnline_" + Code(Id("p1")));
            Assert.That(row.Q<UiButton>("SocialAdd_" + Code(Id("p1"))).text, Is.EqualTo("ADD FRIEND"));
            Assert.That(row.Q<Label>("SocialWhere").text, Is.EqualTo("ONLINE"));
            var search = InPanel<UiLineEdit>("SocialSearch");
            search.Text = "fri";
            search.EmitTextSubmitted();
            Assert.That(InPanel<Label>("SocialOnlineHead"), Is.Null, "not while searching");
            social.Panel.Open("recent");
            Assert.That(InPanel<Label>("SocialOnlineHead"), Is.Null, "not on RECENT");
        }

        [Test]
        public void PlayersOnline_ATapOnTheRowOpensTheirCard()
        {
            var host = new GameObject("SceneEntry");
            try
            {
                UiRoot.Create(host.transform, kit.Fonts).rootVisualElement.Add(root);
                string p = Id("stranger-p");
                kit.Link.Online(p, "PAPA");
                social.Panel.Open("friends");
                var row = InPanel<VisualElement>("SocialOnline_" + Code(p));
                Assert.That(row, Is.Not.Null);
                Assert.That(row.panel, Is.Not.Null, "on a live panel");
                Send(row, PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = new Vector2(40f, 30f) }));
                Assert.That(social.Profile.PlayerBox, Is.Null, "nothing on the press (a drag would scroll the list)");
                Send(row, PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = new Vector2(42f, 31f) }));
                Assert.That(social.Profile.PlayerId, Is.EqualTo(p), "the release opens their card");
                Assert.That(social.Profile.PlayerBox, Is.Not.Null);
            }
            finally
            {
                root.RemoveFromHierarchy();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static void Send(VisualElement e, EventBase ev)
        {
            using (ev)
            {
                ev.target = e;
                e.SendEvent(ev);
            }
        }

        // ---------------------------------------------------------------- the friends who are online, over the arrow (not in Godot)

        string Faces()
        {
            social.Process(0.016);
            var ids = new List<string>();
            for (int i = 0; i < LobbyChatRules.FACES; i++)
                ids.Add(social.Panel.FaceId(i).Length == 0 ? "-" : ((GDict)((GDict)kit.Game.Profile.Get("friends")).Get(social.Panel.FaceId(i))).Get("name", "").ToString());
            return string.Join(" ", ids);
        }

        [Test]
        public void OnlineFriends_UpToThreeOverTheArrow_ATapAsksOne()
        {
            foreach (string f in new[] { "dora", "abby", "cleo", "bert", "eva" })
                Friend(f, f.ToUpperInvariant());
            Assert.That(Faces(), Is.EqualTo("- - -"), "nobody is online: nothing");
            kit.Link.Online(Id("dora"), "DORA");
            kit.Link.Online(Id("abby"), "ABBY");
            kit.Link.Online(Id("zed"), "ZED");              // (no friend)
            kit.Link.FirePeers();
            Assert.That(Faces(), Is.EqualTo("ABBY DORA -"));
            kit.Link.Online(Id("cleo"), "CLEO");
            kit.Link.Online(Id("bert"), "BERT");
            kit.Link.FirePeers();
            Assert.That(Faces(), Is.EqualTo("ABBY DORA BERT"), "who stands there stays in his place");

            kit.Env.Calls.Clear();
            Find<UiButton>("OnlineFriend1").EmitPressed();
            Assert.That(kit.Env.Calls, Is.EqualTo(new[] { "ask DORA" }), "one tap asks him");
            social.Team.Sent.Ask(Id("dora"), "DORA");
            Assert.That(Faces(), Is.EqualTo("ABBY DORA BERT"));
            Find<UiButton>("OnlineFriend1").EmitPressed();
            Assert.That(kit.Env.Calls.Count, Is.EqualTo(1), "asked: his answer comes, no second question");
            var ci = new RecordingCanvas { Size = new Vector2(LobbyChatRules.DOCK_W, LobbyChatRules.FACE_STEP) };
            social.Panel.PaintFace(ci, 1);
            CanvasCall line = ci.Calls[ci.Calls.Count - 1];
            Assert.That((Color)line["color"], Is.EqualTo(SocialTexts.ASKED_MARIGOLD));
            Assert.That(((Rect)line["rect"]).width, Is.EqualTo(LobbyChatRules.FACE), "the line still has its whole length");

            kit.Link.SetGroup("g1", (kit.Link.MyId, "ME"), (Id("dora"), "DORA"));
            kit.Link.FireGroup();
            Assert.That(Faces(), Is.EqualTo("ABBY BERT CLEO"), "he is in the team: the next one's turn");
            social.Panel.Covered = true;
            Assert.That(Faces(), Is.EqualTo("- - -"), "the team-size box lies over the edge");
            Assert.That(UiLayout.IsVisible(Find<UiButton>("SocialArrow")), Is.False);
            social.Panel.Covered = false;
            kit.Link.Room = true;
            Assert.That(Faces(), Is.EqualTo("- - -"), "not in a custom room");
        }

        // ---------------------------------------------------------------- following the players

        /// <summary>tests/group_lobby_check.gd _social_live (main): a friend coming online through the service's signals
        /// turns ONLINE with its picture and an enabled "+" without reopening the panel, two signals refill the rows once,
        /// nothing is rebuilt while nothing changed, a reopen inside the panel keeps it following, and a player online who
        /// is not a friend shows under PLAYERS ONLINE with ADD FRIEND (gone again when they leave).</summary>
        [Test]
        public void Live_AFriendComingOnline_OneRefill_NoneWithNothingChanged()
        {
            string pal = Id("abby"), vip = Id("viper");
            Friend("abby", "ABBY");
            Tap("SocialArrow");
            Assert.That(Plus(pal).Disabled, Is.True, "the friend starts OFFLINE (\"+\" greyed)");
            Assert.That(Where(pal), Is.EqualTo("OFFLINE"));
            int built = social.Panel.Rebuilds;
            kit.Link.Online(pal, "ABBY");
            kit.Link.Directory[pal] = new GDict { ["id"] = pal, ["name"] = "ABBY", ["avatar"] = "neon", ["level"] = 7L };
            kit.Link.FirePeers();
            kit.Link.FireDirectory();
            social.Process(0.016);
            Assert.That(Plus(pal).Disabled, Is.False, "ONLINE with an enabled \"+\" in the open panel");
            Assert.That(Where(pal), Is.EqualTo("ONLINE"));
            Assert.That(UiLayout.GetMeta(Row(pal).Q("RowAvatar"), "avatar"), Is.EqualTo("neon"), "with the picture from their card");
            Assert.That(social.Panel.Rebuilds, Is.EqualTo(built + 1), "the two signals refill the rows exactly once");
            built = social.Panel.Rebuilds;
            kit.Link.FirePeers();
            kit.Link.FireFriends();
            social.Process(0.016);
            Assert.That(social.Panel.Rebuilds, Is.EqualTo(built), "nothing rebuilt with nothing changed");
            kit.Link.Peers.Erase(pal);
            social.Process(0.016);
            Assert.That(social.Panel.Rebuilds, Is.EqualTo(built), "the rows follow the service's signals");
            kit.Link.Online(pal, "ABBY");
            Tap("SocialTab_recent");
            Tap("SocialTab_friends");
            kit.Link.Online(vip, "VIPER");
            kit.Link.FirePeers();
            social.Process(0.016);
            var orow = InPanel<VisualElement>("SocialOnline_" + Code(vip));
            Assert.That(InPanel<Label>("SocialOnlineHead"), Is.Not.Null, "a reopen inside the panel keeps it following");
            Assert.That(orow?.Q<UiButton>("SocialAdd_" + Code(vip)), Is.Not.Null, "a stranger online: PLAYERS ONLINE with ADD FRIEND");
            kit.Link.Peers.Erase(vip);
            kit.Link.FirePeers();
            social.Process(0.016);
            Assert.That(InPanel<Label>("SocialOnlineHead"), Is.Null, "PLAYERS ONLINE goes with nobody in it");
            dialogs.CloseModal();
            social.Process(0.016);
            built = social.Panel.Rebuilds;
            kit.Link.Online(vip, "VIPER");
            kit.Link.FirePeers();
            social.Process(0.016);
            Assert.That(social.Panel.List, Is.Null);
            Assert.That(social.Panel.Rebuilds, Is.EqualTo(built), "a closed panel follows nothing");
        }

        // ---------------------------------------------------------------- the tools

        [Test]
        public void Tools_StatusCyclesAndIsSaved_Refresh_GroupCode_Close()
        {
            social.Panel.Open("friends");
            Assert.That(InPanel<UiButton>("SocialStatus").text, Is.EqualTo("ONLINE"), "team_status 1 by default");
            kit.Files.Files.Remove(GameState.SETTINGS_PATH);
            Tap("SocialStatus");
            Assert.That(kit.Game.Settings["team_status"], Is.EqualTo(2L));
            Assert.That(kit.Files.Files.ContainsKey(GameState.SETTINGS_PATH), Is.True, "saved at once");
            Assert.That(InPanel<UiButton>("SocialStatus").text, Is.EqualTo("BUSY"));
            Tap("SocialStatus");
            Assert.That(InPanel<UiButton>("SocialStatus").text, Is.EqualTo("JOIN ME ANYTIME"));
            Tap("SocialStatus");
            Assert.That(InPanel<UiButton>("SocialStatus").text, Is.EqualTo("ONLINE"));
            int lobbies = kit.Link.Lobbies;
            Tap("SocialRefresh");
            Assert.That(kit.Link.Lobbies, Is.EqualTo(lobbies + 1), "REFRESH asks the service again");
            Assert.That(InPanel<UiPanel>("SocialPanel"), Is.Not.Null);
            Tap("SocialGroupCode");
            Assert.That(kit.Env.Calls, Does.Contain("group code"), "the group's keypad");
            Tap("SocialTab_recent");
            Assert.That(social.Panel.Tab, Is.EqualTo("recent"));
            Tap("SocialClose");
            Assert.That(dialogs.Modal, Is.Null);
            social.Panel.Open();
            Assert.That(social.Panel.Tab, Is.EqualTo("recent"), "open again on the tab open last");
            Tap("SocialOutside");
            Assert.That(dialogs.Modal, Is.Null, "a tap beside the panel closes it");
        }

        // ---------------------------------------------------------------- the sounds

        [Test]
        public void Sounds_InvitesAndMessages_NotOverAnOpenChat()
        {
            kit.Audio.Played.Clear();
            kit.Link.FireInvited("XENA");
            Assert.That(Played("ui_invite"), Is.EqualTo(1), "a challenge: the invite sound");
            Assert.That(kit.Audio.Played, Does.Contain(("ui_invite", -4.0)));
            Assert.That(kit.Platform.Buzzes, Does.Contain(120), "and a short buzz (VIBRATION on)");
            kit.Link.FireGroupInvited("XENA");
            Assert.That(Played("ui_invite"), Is.EqualTo(2), "a GROUP INVITE too");
            kit.Link.FireChat(Id("friend-f"));
            Assert.That(Played("ui_msg"), Is.EqualTo(1), "a friend's message");
            kit.Link.FireGroupChat();
            Assert.That(Played("ui_msg"), Is.EqualTo(2), "the group's chat");
            UiBox body = dialogs.OpenModal("CHAT");
            body.Add(new VisualElement { name = "ChatWindow" });
            kit.Link.FireChat(Id("friend-f"));
            kit.Link.FireGroupChat();
            Assert.That(Played("ui_msg"), Is.EqualTo(2), "an open chat shows the message itself");
            dialogs.CloseModal();
            social.Exit();
            kit.Link.FireInvited("XENA");
            kit.Link.FireGroupInvited("XENA");
            Assert.That(Played("ui_invite"), Is.EqualTo(2), "the sounds go with the lobby");
        }

        // ---------------------------------------------------------------- SocialHooks

        [Test]
        public void Hooks_OpenTheScreens_WhileTheLobbyIsAttached()
        {
            if (SocialHooks.Current != null)
                SocialHooks.Detach(SocialHooks.Current);
            string y = Id("player-y");
            kit.Link.Card(y, "YURI", Now - 300);
            Assert.That(SocialHooks.OpenFriends("online"), Is.False, "no lobby: nothing to open");
            SocialHooks.Attach(social);
            Assert.That(SocialHooks.Current, Is.SameAs(social));
            Assert.That(SocialHooks.OpenFriends("social"), Is.True);
            Assert.That(social.Panel.List, Is.Not.Null, "\"social\" (invite_for_duel): the social panel");
            Assert.That(social.Panel.Tab, Is.EqualTo("friends"));
            Assert.That(SocialHooks.OpenFriends("requests"), Is.True);
            Assert.That(social.Friends.List, Is.Not.Null);
            Assert.That(InPanel<UiButton>("Tab_requests"), Is.Not.Null);
            SocialHooks.OpenFriends("rooms");
            Assert.That(kit.Env.Calls, Does.Contain("open rooms"), "the rooms lane's pages");
            Assert.That(SocialHooks.OpenPlayer(y, "online"), Is.True);
            Assert.That(social.Profile.PlayerId, Is.EqualTo(y));
            Assert.That(SocialHooks.OpenPanel("recent"), Is.True);
            Assert.That(social.Panel.Tab, Is.EqualTo("recent"));
            Assert.That(SocialHooks.OpenProfile("history"), Is.True);
            Assert.That(social.Profile.Layer, Is.Not.Null);
            Assert.That(social.Profile.Tab, Is.EqualTo("history"));
            SocialHooks.Detach(new SocialLobby(kit.Game, kit.Link, dialogs, kit.Env.Env));
            Assert.That(SocialHooks.Current, Is.SameAs(social), "another lobby's detach leaves this one");
            SocialHooks.Detach(social);
            Assert.That(SocialHooks.Current, Is.Null);
            Assert.That(SocialHooks.OpenProfile(), Is.False);
            Assert.That(SocialHooks.OpenPanel(), Is.False);
            Assert.That(SocialHooks.OpenPlayer(y), Is.False);
        }
    }
}
