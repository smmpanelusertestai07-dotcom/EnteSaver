using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The lobby's group (UI/Screens/Social/SocialTeam.cs, SocialGroup.cs) against lobby_team.gd, lobby_friends.gd's group
    /// part and lobby_social.gd's keypad and code asks on main, over a fake online service: the TEAM bar (a group, not a
    /// room), its panel (TEAM n/4, the GROUP CODE row or a member's note, the members with LEADER / YOU, REMOVE, + INVITE,
    /// TEAMS, EXIT / DISBAND asked first), the GROUP INVITE out (INVITED, JOINED, DECLINED, unreachable) and in (ACCEPT,
    /// DECLINE, BLOCK, JOIN ME ANYTIME, BUSY, UPDATE NEEDED, waiting behind a loading match), the GROUP CODE keypad (keys,
    /// PASTE, GO, its line following Cloud.code_state, closed once in), the leader's code asks (ACCEPT, why it let nobody
    /// in, no answer = no), TEAMS (the leader moves a member) and what the lobby calls (SocialHooks, the SocialEnv hooks
    /// this lane fills). The invite -> join -> duel start protocol itself is CloudGroupCodeTests' (Net.Protocol).
    /// </summary>
    public sealed class SocialGroupTests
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

        string Me => kit.Link.MyId;

        T Find<T>(string name) where T : VisualElement => root.Q<T>(name);

        T InModal<T>(string name) where T : VisualElement => dialogs.Modal?.Q<T>(name);

        static void Tap(UiButton b, string what)
        {
            Assert.That(b, Is.Not.Null, what);
            Assert.That(b.Disabled, Is.False, what + " can be tapped");
            b.EmitPressed();
        }

        void Tap(string name) => Tap(InModal<UiButton>(name) ?? Find<UiButton>(name), name);

        string ModalText(string name) => InModal<Label>(name)?.text;

        string ToastText() => Find<Label>("ToastText")?.text;

        string ToastCaption() => Find<Label>("ToastCaption")?.text;

        /// <summary>This phone leads ANN and BOB.</summary>
        void LeadAnnAndBob() => kit.Link.SetGroup("g1", (Me, "NEO WOLF 7"), (Id("ann"), "ANN"), (Id("bob"), "BOB"));

        // ---------------------------------------------------------------- pure rules

        [Test]
        public void Rules_Bar_Actions_StartGate_CodeTexts()
        {
            Assert.That(SocialTeam.BarShown("lonewolf", false), Is.True, "LONE WOLF picked: the bar's place is offered");
            Assert.That(SocialTeam.BarShown("duel", false), Is.False);
            Assert.That(SocialTeam.BarShown("duel", true), Is.True, "already in a group");
            Assert.That(SocialTeam.BarShown("lonewolf", true, false), Is.False, "online teams off");
            GDict lead = SocialTeam.BarActions(true, true, 2, 2);
            Assert.That(GV.Truthy(lead["invite_on"]) && GV.Truthy(lead["disband"]) && GV.Truthy(lead["remove"]) && GV.Truthy(lead["teams"]), Is.True);
            Assert.That(GV.Truthy(lead["exit"]), Is.False);
            Assert.That(GV.Truthy(SocialTeam.BarActions(true, true, 4, 2)["invite_on"]), Is.False, "a full group");
            GDict member = SocialTeam.BarActions(true, false, 2, 1);
            Assert.That(GV.Truthy(member["exit"]), Is.True);
            Assert.That(GV.Truthy(member["invite_on"]) || GV.Truthy(member["disband"]) || GV.Truthy(member["remove"]) || GV.Truthy(member["teams"]), Is.False);
            Assert.That(SocialTeam.StartGateText(false, false, "ANN"), Is.EqualTo(""));
            Assert.That(SocialTeam.StartGateText(true, true, "ANN"), Is.EqualTo(""));
            Assert.That(SocialTeam.StartGateText(true, false, "ANN"), Is.EqualTo("WAITING FOR ANN TO START"));
            Assert.That(SocialTeam.StartGateText(true, false, ""), Is.EqualTo("WAITING FOR THE LEADER TO START"));
            Assert.That(SocialTeam.CodeStateText("asking"), Is.EqualTo("LOOKING FOR THE GROUP..."));
            Assert.That(SocialTeam.CodeStateText("none"), Is.EqualTo("NO GROUP WITH THIS CODE"));
            Assert.That(SocialTeam.CodeStateText(""), Is.EqualTo(""));
            Assert.That(SocialGroup.PadText("waiting"), Is.EqualTo("ASKED THE LEADER..."));
            Assert.That(SocialGroup.PadText("said_no"), Is.EqualTo("THE LEADER SAID NO"));
            Assert.That(SocialGroup.PadText("no_answer"), Is.EqualTo("THE LEADER DID NOT ANSWER"));
            Assert.That(SocialGroup.PadText("full"), Is.EqualTo("THE GROUP IS FULL"));
            Assert.That(SocialGroup.CodeRefusalText(new GDict()), Is.EqualTo("THE REQUEST RAN OUT"));
            Assert.That(SocialGroup.CodeRefusalText(new GDict { ["t"] = "gno", ["full"] = true }), Is.EqualTo("THE GROUP IS FULL"));
            Assert.That(SocialGroup.CodeRefusalText(new GDict { ["t"] = "gno", ["no"] = true }), Is.EqualTo("YOU CANNOT TAKE PLAYERS IN RIGHT NOW"));
        }

        [Test]
        public void Rules_InviteRows_TeamEntries_LeaderName()
        {
            var friends = new GDict { [Id("zed")] = new GDict { ["name"] = "ZED" }, [Id("amy")] = new GDict { ["name"] = "AMY" },
                [Id("bob")] = new GDict { ["name"] = "BOB" }, [Id("cat")] = new GDict { ["name"] = "CAT" } };
            kit.Game.Block(Id("cat"), "CAT");
            var online = new GDict { [Id("zed")] = new GDict { ["im"] = true } };
            List<GDict> rows = SocialTeam.InviteRows(kit.Game, friends, online, new[] { Id("bob") });
            Assert.That(rows.ConvertAll(r => GV.Str(r["name"])), Is.EqualTo(new[] { "ZED", "AMY" }), "online first, then by name; no member, never a blocked one");
            Assert.That(GV.Truthy(rows[0]["in_match"]), Is.True);

            var list = new List<object>
            {
                new GDict { ["id"] = "l", ["name"] = "LEAD", ["leader"] = true, ["me"] = true },
                new GDict { ["id"] = "a", ["name"] = "A" },
                new GDict { ["id"] = "b", ["name"] = "B", ["team"] = 0L, ["slot"] = 1L },
                new GDict { ["id"] = "c", ["name"] = "C" },
            };
            List<GDict> duo = SocialTeam.TeamEntries(list, 2);
            var at = new Dictionary<string, string>();
            foreach (GDict e in duo)
                at[GV.Str(e["id"])] = GStr.Format("%d_%d", e["team"], e["slot"]);
            Assert.That(at["b"], Is.EqualTo("0_1"), "a member's own place wins");
            Assert.That(at["l"], Is.EqualTo("0_0"), "the rest in join order");
            Assert.That(at["a"], Is.EqualTo("1_0"));
            Assert.That(at["c"], Is.EqualTo("1_1"));
            Assert.That(GV.Truthy(duo.Find(e => GV.Str(e["id"]) == "l")["host"]), Is.True);
            List<GDict> squad = SocialTeam.TeamEntries(list, 4);
            Assert.That(squad.TrueForAll(e => GV.Int(e["team"]) == 0), Is.True, "SQUAD: all BLUE");
            Assert.That(SocialTeam.LeaderName(list), Is.EqualTo("LEAD"));
            Assert.That(SocialTeam.LeaderName(new List<object>()), Is.EqualTo(""));
        }

        /// <summary>tests/group_lobby_unit.gd (main): _gating, all 7 checks, and _texts' 3 checks of LobbyTeam and
        /// LobbyFriends (its SearchTab and LobbyDialogs checks are other lanes').</summary>
        [Test]
        public void Gating_AndTexts_GroupLobbyUnit()
        {
            Assert.That(SocialTeam.BarShown("lonewolf", false, true) && !SocialTeam.BarShown("training", false, true)
                && SocialTeam.BarShown("training", true, true) && !SocialTeam.BarShown("lonewolf", true, false), Is.True,
                "the GROUP bar: LONE WOLF or in a group, never with online teams off");
            GDict solo = SocialTeam.BarActions(false, true, 0, 2);
            Assert.That(GV.Truthy(solo["invite_on"]) && !GV.Truthy(solo["exit"]) && !GV.Truthy(solo["disband"]) && !GV.Truthy(solo["remove"])
                && !GV.Truthy(solo["teams"]), Is.True, "a solo invites, nothing else");
            GDict leader = SocialTeam.BarActions(true, true, 3, 2);
            Assert.That(GV.Truthy(leader["invite_on"]) && GV.Truthy(leader["disband"]) && GV.Truthy(leader["remove"]) && !GV.Truthy(leader["exit"])
                && GV.Truthy(leader["teams"]), Is.True, "the leader: INVITE, REMOVE, DISBAND, TEAMS");
            Assert.That(GV.Truthy(SocialTeam.BarActions(true, true, 4, 2)["invite_on"]), Is.False, "INVITE is greyed in a full group");
            GDict member = SocialTeam.BarActions(true, false, 3, 2);
            Assert.That(!GV.Truthy(member["invite_on"]) && GV.Truthy(member["exit"]) && !GV.Truthy(member["disband"]) && !GV.Truthy(member["remove"])
                && GV.Truthy(member["invite"]), Is.True, "a member: EXIT GROUP, INVITE greyed");
            Assert.That(GV.Truthy(SocialTeam.BarActions(true, true, 2, 1)["teams"]), Is.False, "no TEAMS in 1 VS 1");
            Assert.That(SocialTeam.LeaderName(new List<object> { new GDict { ["name"] = "A", ["leader"] = false }, new GDict { ["name"] = "B", ["leader"] = true } }) == "B"
                && SocialTeam.LeaderName(new List<object>()) == "", Is.True, "the leader's name");
            Assert.That(SocialTeam.StartGateText(true, false, "ZORA"), Is.EqualTo("WAITING FOR ZORA TO START"), "a member waits for the leader");
            Assert.That(SocialTeam.StartGateText(true, true, "ME") == "" && SocialTeam.StartGateText(false, true, "") == "", Is.True,
                "the leader's and a solo's START works");
            Assert.That(SocialTexts.GroupInviteText("VIPER"), Is.EqualTo("VIPER invites you to their group"), "GROUP INVITE's words");
        }

        /// <summary>tests/group_lobby_unit.gd _real_api (main), its lobby side: the lobby reads the service's group (its
        /// players counted without copying them, a group whose members are not a list counts none) and the search's
        /// progress. (The Cloud's own half, a solo leading itself and a member's list leader first: CloudGroupCodeTests.)</summary>
        [Test]
        public void RealApi_TheLobbyReadsTheGroup_ItsPlayers_TheSearch()
        {
            SocialTeam team = social.Team;
            kit.Link.GroupDict = new GDict();
            Assert.That(team.Group(), Is.SameAs(kit.Link.GroupDict), "the lobby reads the service's group");
            Assert.That(team.GroupMax(), Is.EqualTo(4));
            Assert.That(team.Players(), Is.EqualTo(0), "a solo: no group players");
            kit.Link.GroupDict = new GDict { ["gid"] = "g0", ["members"] = "broken" };
            Assert.That(team.Players(), Is.EqualTo(0), "a group whose members are not a list counts none");
            kit.Link.GroupDict = new GDict { ["gid"] = "g1", ["leader"] = "other", ["status"] = "idle", ["mode"] = "lonewolf", ["size"] = 2L,
                ["members"] = new List<object>
                {
                    new GDict { ["id"] = "other", ["name"] = "BOSS", ["bundle"] = "default", ["team"] = 0L, ["slot"] = 0L },
                    new GDict { ["id"] = Me, ["name"] = "ME", ["bundle"] = "default", ["team"] = 0L, ["slot"] = 1L },
                } };
            Assert.That(team.Players(), Is.EqualTo(2), "the group's players counted");
            kit.Link.SearchFound = 3;
            kit.Link.SearchNeeded = 4;
            Assert.That(team.SearchProgress(), Is.EqualTo((3L, 4L)), "the search's progress");
            kit.Link.SearchFound = 0;
            kit.Link.SearchNeeded = 0;
            Assert.That(team.SearchProgress(), Is.EqualTo((0L, 0L)), "not searching");
        }

        // ---------------------------------------------------------------- the TEAM bar and its panel

        [Test]
        public void TeamBar_ShowsInAGroup_NotInARoom_FollowsTheGroup()
        {
            UiButton bar = social.Team.Bar;
            Assert.That(bar, Is.Not.Null);
            Assert.That(bar.name, Is.EqualTo("TeamBar"));
            Assert.That(UiLayout.IsVisible(bar), Is.False, "no group: no bar");
            LeadAnnAndBob();
            kit.Env.Calls.Clear();
            kit.Link.FireGroup();
            Assert.That(UiLayout.IsVisible(bar), Is.True, "in a group");
            Assert.That(kit.Env.Calls, Does.Contain("size box"), "the mode card's TEAM box follows");
            kit.Link.Room = true;
            kit.Link.FireGroup();
            Assert.That(UiLayout.IsVisible(bar), Is.False, "a custom room shows its own slots");
            kit.Link.Room = false;
            kit.Link.FireGroup();
            kit.Audio.Played.Clear();
            Tap(bar, "TeamBar");
            Assert.That(kit.Audio.Played, Does.Contain(("ui_click", -4.0)));
            Assert.That(social.Team.PanelRows, Is.Not.Null, "a tap opens the TEAM panel");
            kit.Link.SetGroup("");
            kit.Link.FireGroup();
            Assert.That(UiLayout.IsVisible(bar), Is.False);
            Assert.That(dialogs.Modal, Is.Null, "the group is gone: so is its panel");
        }

        [Test]
        public void TeamPanel_Leader_CodeRow_Members_Remove_Disband()
        {
            LeadAnnAndBob();
            kit.Link.FireGroup();
            social.Team.OpenPanel();
            Assert.That(ModalText("GroupHead"), Is.EqualTo("TEAM  3/4"));
            Assert.That(InModal<VisualElement>("GroupCodeRow"), Is.Not.Null, "the leader sees the GROUP CODE");
            Assert.That(ModalText("GroupCode"), Is.EqualTo(Cloud.CodeDisplay(kit.Link.Code)));
            Assert.That(InModal<VisualElement>("GroupCodeNote"), Is.Null);
            for (int n = 1; n <= 3; n++)
                Assert.That(InModal<VisualElement>("GroupMember_" + n), Is.Not.Null, "member " + n);
            Assert.That(InModal<VisualElement>("GroupMember_1").Q<VisualElement>("LeaderTag"), Is.Not.Null, "the leader's flag");
            Assert.That(InModal<VisualElement>("GroupMember_1").Q<VisualElement>("SpeakMark_1"), Is.Not.Null);
            Assert.That(InModal<UiButton>("GroupRemove_1"), Is.Null, "never on the leader");
            Assert.That(InModal<UiButton>("GroupRemove_2"), Is.Not.Null);
            Assert.That(InModal<UiButton>("GroupInvite").Disabled, Is.False, "3 of 4: + INVITE");
            Assert.That(InModal<UiButton>("GroupTeams"), Is.Null, "SOLO: no TEAMS");
            Assert.That(InModal<UiButton>("GroupExit"), Is.Null);
            Tap("GroupRemove_2");
            Assert.That(ModalText("ConfirmText"), Is.EqualTo("Remove ANN from your group?"));
            Tap("ConfirmOk");
            Assert.That(kit.Link.Kicked, Is.EqualTo(new[] { Id("ann") }));

            kit.Game.TeamSize = 2;
            social.Team.OpenPanel();
            Assert.That(InModal<UiButton>("GroupTeams"), Is.Not.Null, "DUO: TEAMS");
            Tap("GroupInvite");
            Assert.That(social.Panel.Tab, Is.EqualTo("friends"), "+ INVITE: the social panel's FRIENDS");
            social.Team.OpenPanel();
            Tap("GroupDisband");
            Assert.That(ModalText("ConfirmText"), Is.EqualTo("Disband your group? Every member leaves it."));
            Tap("ConfirmOk");
            Assert.That(kit.Link.Leaves, Is.EqualTo(1));
            Assert.That(UiLayout.IsVisible(social.Team.Bar), Is.False);
        }

        [Test]
        public void TeamPanel_Member_NoteUntilJoinByCode_CopyAndExit()
        {
            kit.Link.SetGroup("g2", (Id("ann"), "ANN"), (Me, "NEO WOLF 7"));
            kit.Link.FireGroup();
            social.Team.OpenPanel();
            Assert.That(ModalText("GroupHead"), Is.EqualTo("TEAM  2/4"));
            Assert.That(InModal<VisualElement>("GroupCodeNote"), Is.Not.Null, "the leader's JOIN BY CODE is off");
            Assert.That(InModal<VisualElement>("GroupCodeNote").Q<Label>().text, Is.EqualTo(SocialTeam.CODE_NOTE));
            Assert.That(InModal<VisualElement>("GroupCodeRow"), Is.Null);
            Assert.That(InModal<UiButton>("GroupInvite").Disabled, Is.True, "a member invites nobody");
            Assert.That(InModal<UiButton>("GroupRemove_1"), Is.Null);
            Assert.That(InModal<UiButton>("GroupDisband"), Is.Null);
            kit.Link.CodeIsOpen = true;
            kit.Link.FireGroup();
            Assert.That(InModal<VisualElement>("GroupCodeRow"), Is.Not.Null, "JOIN BY CODE on: the panel follows");
            Tap("GroupCodeCopy");
            Assert.That(kit.Env.Clip, Is.EqualTo(kit.Link.Code), "the bare digits");
            Assert.That(kit.Link.CodeJoins, Is.Empty, "a member's COPY switches nothing");
            Assert.That(ToastText(), Is.EqualTo("GROUP CODE COPIED"));
            Assert.That(ToastCaption(), Is.EqualTo(Cloud.CodeDisplay(kit.Link.Code)));
            Tap("GroupExit");
            Assert.That(ModalText("ConfirmText"), Is.EqualTo("Leave ANN's group? The others stay together."));
            Tap("ConfirmOk");
            Assert.That(kit.Link.Leaves, Is.EqualTo(1));
        }

        [Test]
        public void CodeRow_LeadersCopy_TurnsJoinByCodeOn_ThroughTheHooks()
        {
            Assert.That(SocialHooks.CodeRow("1234567890", true), Is.Null, "no lobby attached");
            SocialHooks.Attach(social);
            VisualElement row = SocialHooks.CodeRow("1234567890", true);
            Assert.That(row.name, Is.EqualTo("GroupCodeRow"));
            Assert.That(row.Q<Label>("GroupCode").text, Is.EqualTo(Cloud.CodeDisplay("1234567890")));
            root.Add(row);
            Tap(row.Q<UiButton>("GroupCodeCopy"), "GroupCodeCopy");
            Assert.That(kit.Env.Clip, Is.EqualTo("1234567890"));
            Assert.That(kit.Link.CodeJoins, Is.EqualTo(new[] { true }), "copying means sharing: JOIN BY CODE on");
            Assert.That(ToastCaption(), Is.EqualTo("JOIN BY CODE IS ON"));
            Assert.That(SocialHooks.CodeNote().name, Is.EqualTo("GroupCodeNote"));
        }

        [Test]
        public void Teams_TheLeaderMovesAMember_OthersOnlySee()
        {
            kit.Game.TeamSize = 2;
            kit.Link.SetGroup("g3", (Me, "NEO WOLF 7"), (Id("ann"), "ANN"));
            kit.Link.FireGroup();
            social.Team.OpenTeams();
            Assert.That(dialogs.Modal.Q<VisualElement>("GroupTeamPanel"), Is.Not.Null);
            SlotPanel slots = social.Team.Slots;
            Assert.That(slots, Is.Not.Null);
            Assert.That(slots.Editable, Is.True, "the leader moves members");
            slots.OnSlot(1, 0);                      // ANN (ORANGE 1)
            Assert.That(slots.Picked, Is.EqualTo(Id("ann")));
            slots.OnSlot(0, 1);                      // to BLUE 2
            Assert.That(kit.Link.TeamMoves, Is.EqualTo(new[] { Id("ann") + ":0:1" }), "Cloud's slot: team x per_team + place");
            kit.Link.Leader = false;
            kit.Link.FireGroup();
            Assert.That(social.Team.Slots.Editable, Is.False, "the panel follows: not the leader any more");
        }

        // ---------------------------------------------------------------- GROUP INVITE out

        [Test]
        public void InviteOut_InvitedThenJoinedOrDeclined_UnreachableSaysSo()
        {
            kit.Link.SetGroup("g4", (Me, "NEO WOLF 7"));
            social.Team.AskFriend(Id("ann"), "ANN");
            Assert.That(kit.Link.GroupInvites, Is.EqualTo(new[] { Id("ann") }));
            Assert.That(ModalText("GroupInvited"), Is.EqualTo("INVITED ANN"));
            kit.Link.SetGroup("g4", (Me, "NEO WOLF 7"), (Id("ann"), "ANN"));
            kit.Link.FireGroup();
            Assert.That(ModalText("GroupInvited"), Is.EqualTo("ANN JOINED YOUR GROUP"));
            Tap("GroupInvitedOk");
            Assert.That(dialogs.Modal, Is.Null);

            social.Team.AskFriend(Id("bob"), "BOB");
            social.Team.OnAnswered(false, "SOMEONE ELSE");
            Assert.That(ModalText("GroupInvited"), Is.EqualTo("INVITED BOB"), "another player's answer");
            social.Team.OnAnswered(false, "BOB");
            Assert.That(ModalText("GroupInvited"), Is.EqualTo("BOB DECLINED"));

            dialogs.CloseModal();
            kit.Link.GroupInviteOk = false;
            social.Team.AskFriend(Id("cat"), "CAT");
            Assert.That(dialogs.Modal, Is.Null, "no popup for an invite that did not go out");
            Assert.That(ToastText(), Is.EqualTo("CAT COULD NOT BE REACHED"));
            Assert.That(ToastCaption(), Is.EqualTo("INVITE AGAIN WHEN THEY ARE ONLINE"));
        }

        // ---------------------------------------------------------------- GROUP INVITE in

        void InviteFromAnn()
        {
            kit.Link.GroupInviteIn = new GDict { ["id"] = Id("ann"), ["name"] = "ANN" };
            kit.Link.FireGroupInvited("ANN");
        }

        [Test]
        public void InviteIn_Popup_Decline_Accept_Block()
        {
            kit.Audio.Played.Clear();
            InviteFromAnn();
            Assert.That(ModalText("GroupInviteText"), Is.EqualTo(SocialTexts.GroupInviteText("ANN")));
            Assert.That(kit.Audio.Played, Does.Contain(("ui_select", 0.0)));
            Assert.That(kit.Platform.Buzzes, Does.Contain(250), "VIBRATION on");
            Tap("DeclineButton");
            Assert.That(kit.Link.GroupAnswers, Is.EqualTo(new[] { false }));
            Assert.That(dialogs.Modal, Is.Null);

            InviteFromAnn();
            dialogs.Back();
            Assert.That(kit.Link.GroupAnswers, Is.EqualTo(new[] { false, false }), "back is DECLINE");

            InviteFromAnn();
            Tap("AcceptButton");
            Assert.That(kit.Link.GroupAnswers, Is.EqualTo(new[] { false, false, true }));
            Assert.That(dialogs.Modal, Is.Null);

            InviteFromAnn();
            Tap("GroupInviteBlock");
            Assert.That(dialogs.Modal.Q<Label>("ConfirmText"), Is.Not.Null, "asked first");
            Tap("ConfirmCancel");
            Assert.That(ModalText("GroupInviteText"), Is.EqualTo(SocialTexts.GroupInviteText("ANN")), "CANCEL: back to the invite");
            Tap("GroupInviteBlock");
            Tap("ConfirmOk");
            Assert.That(kit.Link.GroupAnswers, Is.EqualTo(new[] { false, false, true, false }));
            Assert.That(kit.Game.IsBlocked(Id("ann")), Is.True);
        }

        /// An invite waits Cloud.INVITE_TIMEOUT_MS for an answer; then the cloud lets it go and only says that the group
        /// changed (Cloud.TickInvites). Its popup must not stay with an ACCEPT that joins nobody.
        [Test]
        public void InviteIn_ThatRanOutTakesItsPopupWithIt_AndSaysSo()
        {
            InviteFromAnn();
            kit.Link.FireGroup();                             // (something else of the group: the invite still waits)
            Assert.That(ModalText("GroupInviteText"), Is.EqualTo(SocialTexts.GroupInviteText("ANN")));
            kit.Link.GroupInviteIn = new GDict();
            kit.Link.FireGroup();
            Assert.That(dialogs.Modal, Is.Null, "the popup went with the invite");
            Assert.That(ToastText(), Is.EqualTo("ANN'S GROUP INVITE RAN OUT"));
            Assert.That(ToastCaption(), Is.EqualTo("ASK FOR A NEW ONE"));
            Assert.That(kit.Link.GroupAnswers, Is.Empty, "nobody answered it: no word goes out");
        }

        /// The invite is gone from the cloud as soon as it is answered, and the group changes with it: that is no invite that
        /// ran out. Nor does one that ran out close a popup that is not its own.
        [Test]
        public void InviteIn_AnsweredOrBehindAnotherPopup_IsNotCalledRunOut()
        {
            foreach (string button in new[] { "DeclineButton", "AcceptButton" })
            {
                InviteFromAnn();
                Tap(button);
                Assert.That(dialogs.Modal, Is.Null, button);
                Assert.That(ToastText(), Is.Null, button + ": no notice");
            }
            InviteFromAnn();
            Tap("GroupInviteBlock");                          // (BLOCK PLAYER: the question stands where the invite stood)
            kit.Link.GroupInviteIn = new GDict();
            kit.Link.FireGroup();
            Assert.That(dialogs.Modal.Q<Label>("ConfirmText"), Is.Not.Null, "the question stays");
            Assert.That(ToastText(), Is.Null, "the question: no notice");
            Tap("ConfirmOk");
            Assert.That(kit.Game.IsBlocked(Id("ann")), Is.True, "BLOCK still blocks");
        }

        [Test]
        public void InviteIn_JoinMeAnytimeJoins_BusyDeclines_UpdateNeededAsks()
        {
            kit.Game.Settings["team_status"] = 0L;           // JOIN ME ANYTIME
            InviteFromAnn();
            Assert.That(kit.Link.GroupAnswers, Is.EqualTo(new[] { true }));
            Assert.That(dialogs.Modal, Is.Null);
            Assert.That(ToastText(), Is.EqualTo("YOU JOINED ANN'S TEAM"));
            Assert.That(ToastCaption(), Is.EqualTo("JOIN ME ANYTIME"));
            kit.Game.Settings["team_status"] = 2L;           // BUSY
            InviteFromAnn();
            Assert.That(kit.Link.GroupAnswers, Is.EqualTo(new[] { true, false }));
            Assert.That(dialogs.Modal, Is.Null);
            kit.Game.Settings["team_status"] = 0L;
            kit.Env.Update = true;                            // a version the server no longer takes never joins by itself
            InviteFromAnn();
            Assert.That(kit.Link.GroupAnswers, Is.EqualTo(new[] { true, false }));
            Tap("AcceptButton");
            Assert.That(kit.Link.GroupAnswers, Is.EqualTo(new[] { true, false, false }));
            Assert.That(kit.Env.Calls, Does.Contain("update"), "UPDATE NEEDED");
        }

        [Test]
        public void InviteIn_WaitsWhileAMatchLoads_ShowsWhenAsked()
        {
            kit.Env.Loading = true;
            InviteFromAnn();
            Assert.That(dialogs.Modal, Is.Null, "no popup while a match loads");
            kit.Env.Loading = false;
            social.Group.ShowWaitingInvite();
            Assert.That(ModalText("GroupInviteText"), Is.EqualTo(SocialTexts.GroupInviteText("ANN")), "the invite that waited");
            Tap("AcceptButton");
            kit.Link.GroupInviteIn = new GDict();
            social.Group.ShowWaitingInvite();
            Assert.That(dialogs.Modal, Is.Null, "none waits");
        }

        // ---------------------------------------------------------------- GROUP CODE keypad

        [Test]
        public void CodeRow_ShareSendsTheCodeWithWhereItGoes_AndTheKeypadFindsItAgain()
        {
            var shared = new List<string>();
            bool opens = true;
            social.Team.ShareText = text => { shared.Add(text); return opens; };
            LeadAnnAndBob();
            kit.Link.FireGroup();
            social.Team.OpenPanel();
            Assert.That(ModalText("GroupCodeState"), Is.EqualTo("YOU ARE ASKED FIRST"));
            Assert.That(InModal<UiButton>("GroupCodeShare").parent, Is.SameAs(InModal<UiButton>("GroupCodeCopy").parent), "beside COPY");
            Tap("GroupCodeShare");
            string sentence = RoomTexts.ShareTeam(Cloud.CodeDisplay(kit.Link.Code), "");
            Assert.That(shared, Is.EqualTo(new[] { sentence }));
            Assert.That(kit.Link.CodeJoins, Is.EqualTo(new[] { true }), "sharing opens it, as copying does");
            Assert.That(kit.Env.Clip, Is.Not.EqualTo(sentence), "the sheet opened: nothing is copied");
            kit.Link.CodeIsOpen = true;
            kit.Link.FireGroup();
            Assert.That(ModalText("GroupCodeState"), Is.EqualTo("OPEN TO ANYONE WITH THE CODE"), "the panel follows");
            opens = false;
            Tap("GroupCodeShare");
            Assert.That(kit.Env.Clip, Is.EqualTo(sentence), "no sheet: it is copied");
            Assert.That(ToastText(), Is.EqualTo("GROUP CODE COPIED"));

            kit.Link.SetGroup("");
            kit.Link.FireGroup();
            social.Group.OpenPad();
            kit.Env.Clip = RoomTexts.ShareTeam("48 1516 2342", "https://downloads.example.invalid/v24");
            Tap("CodeKeyPaste");
            Assert.That(social.Group.PadDigits, Is.EqualTo("4815162342"));
            string hint = ModalText("CodePadState");
            kit.Env.Clip = RoomTexts.ShareRoom("482913", true, "9044");
            Tap("CodeKeyPaste");
            Assert.That(social.Group.PadDigits, Is.EqualTo(""), "a room's ID and password are no group's code");
            Assert.That(ModalText("CodePadState"), Is.EqualTo(RoomTexts.ROOM_NOT_TEAM));
            kit.Env.Clip = "4815162342";
            Tap("CodeKeyPaste");
            Assert.That(ModalText("CodePadState"), Is.EqualTo(hint));
        }

        [Test]
        public void CodeRow_WithoutAShareSheet_HasCopyAlone_AndFitsBothPlaces()
        {
            LeadAnnAndBob();
            kit.Link.FireGroup();
            social.Team.OpenPanel();
            Assert.That(InModal<UiButton>("GroupCodeShare"), Is.Null, "no share sheet (the Editor, tests)");
            social.Team.ShareText = _ => true;
            SocialHooks.Attach(social);
            // the narrowest it stands in: the mode card's box, 418 with 10 at each side
            VisualElement row = SocialHooks.CodeRow("1234567890", true);
            row.style.position = Position.Absolute;
            row.style.width = 398f;
            using var window = new GodotWindow(kit.Fonts);
            window.Root.Add(row);
            window.LayOut();
            Assert.That(row.worldBound.width, Is.EqualTo(398f));
            Rect code = row.Q<Label>("GroupCode").worldBound, copy = row.Q("GroupCodeCopy").worldBound, share = row.Q("GroupCodeShare").worldBound;
            Assert.That(share.size, Is.EqualTo(new Vector2(100f, 56f)));
            Assert.That(copy.size, Is.EqualTo(new Vector2(72f, 56f)));
            Assert.That(code.xMax <= copy.x && copy.xMax <= share.x && share.xMax <= row.worldBound.xMax, Is.True, code + " " + copy + " " + share);
        }

        [Test]
        public void Keypad_Keys_Paste_Go_FollowsTheState_ClosesOnceIn()
        {
            social.Group.OpenPad();
            Assert.That(dialogs.Modal.Q<VisualElement>("CodePad"), Is.Not.Null);
            Assert.That(ModalText("CodePadShown"), Is.EqualTo(new string('-', (int)Cloud.CODE_LEN)));
            Assert.That(ModalText("CodePadState"), Is.EqualTo("Enter a friend's 10-digit GROUP CODE (with their JOIN BY CODE off, they are asked)."));
            Tap("CodeKey_4");
            Tap("CodeKey_8");
            Assert.That(social.Group.PadDigits, Is.EqualTo("48"));
            Assert.That(ModalText("CodePadShown"), Is.EqualTo(Cloud.CodeDisplay("48")));
            Tap("CodeKeyBack");
            Assert.That(social.Group.PadDigits, Is.EqualTo("4"));
            kit.Env.Clip = "48-1516 2342 99";
            Tap("CodeKeyPaste");
            Assert.That(social.Group.PadDigits, Is.EqualTo("4815162342"), "the clipboard's digits, CODE_LEN at most");
            Tap("CodeKey_1");
            Assert.That(social.Group.PadDigits, Is.EqualTo("4815162342"), "no more than CODE_LEN");
            Tap("CodeKeyGo");
            Assert.That(kit.Link.JoinedCodes, Is.EqualTo(new[] { "4815162342" }));
            Assert.That(ModalText("CodePadState"), Is.EqualTo("LOOKING FOR THE GROUP..."));
            kit.Link.CodeStateNow = "waiting";
            social.Process(0.016);
            Assert.That(ModalText("CodePadState"), Is.EqualTo("ASKED THE LEADER..."), "the line follows Cloud.code_state");
            kit.Link.SetGroup("g5", (Id("ann"), "ANN"), (Me, "NEO WOLF 7"));
            social.Process(0.016);
            Assert.That(dialogs.Modal, Is.Null, "in: the pad closes");
        }

        [Test]
        public void Keypad_SaysWhyNot_AndInAGroupAlready()
        {
            social.Group.OpenPad();
            kit.Link.JoinWhy = "THAT IS YOUR OWN GROUP CODE";
            Tap("CodeKeyGo");
            Assert.That(ModalText("CodePadState"), Is.EqualTo("THAT IS YOUR OWN GROUP CODE"));
            social.Process(0.016);
            Assert.That(dialogs.Modal, Is.Not.Null, "the pad stays");
            kit.Link.SetGroup("g6", (Me, "NEO WOLF 7"), (Id("ann"), "ANN"));
            social.Group.OpenPad();
            Assert.That(ModalText("CodePadState"), Is.EqualTo("EXIT YOUR GROUP FIRST: a code joins another group."));
            social.Process(0.016);
            Assert.That(dialogs.Modal, Is.Not.Null, "a player in a group already: the pad stays open");
        }

        // ---------------------------------------------------------------- the leader's code asks

        [Test]
        public void CodeAsk_AcceptLetsIn_RefusalSaysWhy_NoAnswerIsNo()
        {
            kit.Audio.Played.Clear();
            kit.Link.FireCodeAsked(Id("ann"), "ANN");
            UiPanel ask = Find<UiPanel>("AskToast");
            Assert.That(ask, Is.Not.Null);
            Assert.That(ask.Q<Label>("AskText").text, Is.EqualTo("ANN WANTS TO JOIN"));
            Assert.That(kit.Audio.Played, Does.Contain(("ui_invite", -4.0)));
            Assert.That(social.Group.OpenAsks, Is.EqualTo(1));
            Tap(ask.Q<UiButton>("AskAccept"), "AskAccept");
            Assert.That(kit.Link.CodeAnswers, Is.EqualTo(new[] { (Id("ann"), true) }));
            Assert.That(social.Group.OpenAsks, Is.EqualTo(0));
            Assert.That(ask.parent, Is.Null, "answered: the notice goes");

            kit.Link.AskAnswer = new GDict { ["t"] = "gno", ["full"] = true };
            kit.Link.FireCodeAsked(Id("bob"), "BOB");
            Tap(Find<UiPanel>("AskToast").Q<UiButton>("AskAccept"), "AskAccept");
            Assert.That(ToastText(), Is.EqualTo("COULD NOT LET BOB IN"));
            Assert.That(ToastCaption(), Is.EqualTo("THE GROUP IS FULL"));

            kit.Link.FireCodeAsked(Id("cat"), "CAT");
            kit.Link.FireCodeAsked(Id("dan"), "DAN");
            var tops = new List<float>();
            root.Query<UiPanel>("AskToast").ForEach(p => tops.Add(p.style.top.value.value));
            Assert.That(tops, Is.EquivalentTo(new[] { (float)SocialGroup.TOAST_TOP, (float)(SocialGroup.TOAST_TOP + SocialGroup.TOAST_STEP) }), "one row each");
            Tap(root.Q<UiPanel>("AskToast").Q<UiButton>("AskDecline"), "AskDecline");
            Assert.That(kit.Link.CodeAnswers[kit.Link.CodeAnswers.Count - 1], Is.EqualTo((Id("cat"), false)));
            social.Process(Cloud.CODE_ASK_WAIT_MS / 1000.0 - 1.0);
            Assert.That(social.Group.OpenAsks, Is.EqualTo(1), "still asking");
            social.Process(1.5);
            Assert.That(social.Group.OpenAsks, Is.EqualTo(0));
            Assert.That(kit.Link.CodeAnswers[kit.Link.CodeAnswers.Count - 1], Is.EqualTo((Id("dan"), false)), "no answer: no");
        }

        // ---------------------------------------------------------------- what the lobby calls

        [Test]
        public void Hooks_Team_Leave_Refresh_Chat_WhileAttached()
        {
            Assert.That(SocialHooks.OpenTeam(), Is.False, "no lobby attached");
            Assert.That(SocialHooks.AskLeave(), Is.False);
            Assert.That(SocialHooks.RefreshTeam(), Is.False);
            Assert.That(SocialHooks.OpenGroupChat(), Is.False);
            Assert.That(SocialHooks.ChatTickerFriend(), Is.EqualTo(""));
            SocialHooks.Attach(social);
            LeadAnnAndBob();
            kit.Link.FireGroup();
            Assert.That(SocialHooks.OpenTeam(), Is.True);
            Assert.That(social.Team.PanelRows, Is.Not.Null);
            Assert.That(SocialHooks.AskLeave(), Is.True);
            Assert.That(ModalText("ConfirmText"), Is.EqualTo("Disband your group? Every member leaves it."), "the leader's leave glyph");
            dialogs.CloseModal();
            Assert.That(SocialHooks.RefreshTeam(), Is.True);
            Assert.That(SocialHooks.OpenGroupChat(), Is.True);
            Assert.That(social.Chat.IsGroup() && social.Chat.IsOpen, Is.True, "the TEAM chat");
            kit.Game.AddFriend(Id("fay"), "FAY");
            Assert.That(SocialHooks.ChatTickerFriend(), Is.EqualTo(Id("fay")));
            Assert.That(SocialHooks.OpenChat(Id("fay"), "FAY"), Is.True);
            Assert.That(social.Chat.Id, Is.EqualTo(Id("fay")));
        }

        [Test]
        public void EnvHooks_TheLobbyLeavesNull_AreThisLanesPages()
        {
            var env = new SocialTestEnv();
            env.Env.OpenChat = null;
            env.Env.AskFriendToGroup = null;
            env.Env.OpenGroupCode = null;
            env.Env.GroupInviteWaiting = null;
            env.Env.InviteAnswered = null;
            var root2 = new VisualElement { name = "LobbyUi2" };
            var dialogs2 = new SocialDialogs(root2);
            var other = new SocialLobby(kit.Game, kit.Link, dialogs2, env.Env);
            other.Ready();
            try
            {
                kit.Game.AddFriend(Id("fay"), "FAY");
                env.Env.OpenChat(Id("fay"), "FAY", "");
                Assert.That(other.Chat.Id, Is.EqualTo(Id("fay")), "OpenChat: the chat panel");
                env.Env.AskFriendToGroup(Id("ann"), "ANN");
                Assert.That(dialogs2.Modal.Q<Label>("GroupInvited").text, Is.EqualTo("INVITED ANN"), "the GROUP INVITE out");
                env.Env.InviteAnswered(false, "ANN");
                Assert.That(dialogs2.Modal.Q<Label>("GroupInvited").text, Is.EqualTo("ANN DECLINED"));
                env.Env.OpenGroupCode();
                Assert.That(dialogs2.Modal.Q<VisualElement>("CodePad"), Is.Not.Null, "the keypad");
                kit.Link.GroupInviteIn = new GDict { ["id"] = Id("ann"), ["name"] = "ANN" };
                env.Env.GroupInviteWaiting();
                Assert.That(dialogs2.Modal.Q<Label>("GroupInviteText"), Is.Not.Null, "the invite that waited");
            }
            finally
            {
                other.Exit();
            }
        }

        [Test]
        public void Exit_LetsGo_OfTheGroupsLinks()
        {
            social.Exit();
            kit.Link.GroupInviteIn = new GDict { ["id"] = Id("ann"), ["name"] = "ANN" };
            kit.Link.FireGroupInvited("ANN");
            kit.Link.FireCodeAsked(Id("bob"), "BOB");
            Assert.That(dialogs.Modal, Is.Null, "no popup after the lobby went");
            Assert.That(Find<VisualElement>("AskToast"), Is.Null);
            Assert.That(social.Team.Bar, Is.Null, "the bar went");
            Assert.That(Find<VisualElement>("VoicePill"), Is.Null, "the voice pill went");
        }
    }
}
