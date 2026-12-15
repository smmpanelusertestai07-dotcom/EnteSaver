// Integration of the matchmake and social lanes, tests only: Assets/WolfArena/Tests/UI/Search/LobbyOnlineSocialTests.cs
// (EditMode, WolfArena.UI.Tests). LobbyOnline (lobby.gd's search side) over the social lane's Cloud and screens: the TEAM
// box's code row and JOIN BY CODE (lobby_dialogs.gd open_size_box: a leader's GROUP CODE with COPY always, a member's only
// while the leader's JOIN BY CODE is on, else THE LEADER SHARES THE GROUP CODE), and the group's search saying
// group_changed where cloud.gd's _search_begin and group_search_stop do (the leader's roster that goes with it: Cloud's
// own tests, CloudGroupCodeTests.TheSearchSidesRoster_TheMemberFollowsAtOnce).
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;

namespace WolfArena.UI.Tests
{
    public class LobbyOnlineSocialTests
    {
        SocialTestKit kit;
        SocialLobby social;
        TicketDesk desk;
        FakeLobby lobby;
        Cloud cloud;
        LobbyOnline online;

        [SetUp]
        public void SetUp()
        {
            kit = new SocialTestKit();                  // (fonts, sound, clock, platform and a GameState as services)
            Searches.ResetForTests();
            social = new SocialLobby(kit.Game, kit.Link, new SocialDialogs(new VisualElement { name = "LobbyUi" }), kit.Env.Env);
            social.Ready();
            SocialHooks.Attach(social);
            desk = new TicketDesk();
            lobby = new FakeLobby();
            cloud = new Cloud(null, null, null, null, null, null);
            online = new LobbyOnline(desk.NewSearch, () => cloud);
        }

        [TearDown]
        public void TearDown()
        {
            SocialHooks.Detach(social);
            social.Exit();
            Searches.ResetForTests();
            kit.Dispose();
        }

        /// A group of `n` (ids a, b, ...) on team 0, led by `leader`, this phone "a". Each member is one as net_group.gd
        /// keeps it ({id, name, bundle, team, slot}): the leader's roster (_roster_msg) packs every member's outfit.
        static void Group(Cloud c, int n, string leader)
        {
            var members = new List<object>();
            for (int i = 0; i < n; i++)
            {
                var m = new GDict();
                m["id"] = ((char)('a' + i)).ToString();
                m["name"] = "PLAYER " + ((char)('A' + i)).ToString();
                m["bundle"] = "default";
                m["team"] = 0L;
                m["slot"] = (long)i;
                members.Add(m);
            }
            var g = new GDict();
            g["gid"] = "g1";
            g["leader"] = leader;
            g["members"] = members;
            c.Group = g;
            c.MyId = "a";
        }

        [Test]
        public void TheTeamBoxsCodeRow_IsTheGroupCode_AMembersOnlyWhileJoinByCodeIsOn()
        {
            // a member: the leader's code from its roster, shown only while the leader's JOIN BY CODE is on
            Group(cloud, 2, "b");
            cloud.Group["code"] = "1234567890";
            Assert.That(online.CodeOpen(), Is.False);
            Assert.That(online.CodeRow(lobby, true).name, Is.EqualTo("GroupCodeNote"), "THE LEADER SHARES THE GROUP CODE");
            cloud.Group["code_join"] = true;
            Assert.That(online.CodeOpen(), Is.True);
            VisualElement row = online.CodeRow(lobby, true);
            Assert.That(row.name, Is.EqualTo("GroupCodeRow"));
            Assert.That(row.Q<Label>("GroupCode").text, Is.EqualTo(Cloud.CodeDisplay("1234567890")));

            // the leader: its own code always; JOIN BY CODE is its own switch
            Group(cloud, 2, "a");
            row = online.CodeRow(lobby, false);
            Assert.That(row.name, Is.EqualTo("GroupCodeRow"));
            Assert.That(row.Q<Label>("GroupCode").text, Is.EqualTo(Cloud.CodeDisplay(cloud.GroupCode())));
            Assert.That(online.CodeOpen(), Is.False, "off until turned on, every run");
            online.SetCodeJoin(true);
            Assert.That(cloud.CodeJoin, Is.True);
            Assert.That(online.CodeOpen(), Is.True);
            online.SetCodeJoin(false);
            Assert.That(online.CodeOpen(), Is.False);

            // no Cloud: no code and no switch
            cloud = null;
            Assert.That(online.CodeRow(lobby, false), Is.Null);
            Assert.That(online.CodeOpen(), Is.False);
            online.SetCodeJoin(true);
        }

        [Test]
        public void TheGroupsSearch_SaysGroupChangedWhereCloudsSearchDid()
        {
            Group(cloud, 2, "a");
            cloud.Group["size"] = 4L;
            int changed = 0;
            cloud.GroupChanged += () => changed++;
            Assert.That(online.Start(lobby, "team_search", 4), Is.EqualTo(""));
            Assert.That(GV.Str(cloud.Group.Get("status", "")), Is.EqualTo("searching"));
            Assert.That(cloud.SearchNeeded, Is.EqualTo(8));
            Assert.That(changed, Is.EqualTo(1), "_search_begin: group_changed");
            online.CancelSearch();
            Assert.That(GV.Str(cloud.Group.Get("status", "")), Is.EqualTo("idle"));
            Assert.That(cloud.SearchNeeded, Is.EqualTo(0));
            Assert.That(changed, Is.EqualTo(2), "group_search_stop: group_changed");
        }
    }
}
