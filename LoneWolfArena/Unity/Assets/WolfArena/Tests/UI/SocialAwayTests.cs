// Tests only: Assets/WolfArena/Tests/UI/SocialAwayTests.cs (EditMode, WolfArena.UI.Tests).
// A team while somebody is in another app (Tools/ported_from/gap_away.txt; not in the Godot game), over a fake online service: AWAY in
// the TEAM panel. (On the places in the lobby: LobbyLineupTests. What the phones say to each other: CloudAwayTests.)
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI.Tests
{
    public sealed class SocialAwayTests
    {
        SocialTestKit kit;
        SocialDialogs dialogs;
        SocialLobby social;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            dialogs = new SocialDialogs(new VisualElement { name = "LobbyUi" });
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

        List<string> Words(int n)
        {
            var words = new List<string>();
            dialogs.Modal.Q("GroupMember_" + n).Query<Label>().ForEach(l => words.Add(l.text));
            return words;
        }

        [Test]
        public void TheTeamPanelSaysWhoIsAway()
        {
            kit.Link.SetGroup("g1", (SocialTestKit.Id("ann"), "ANN"), (kit.Link.MyId, "NEO WOLF 7"), (SocialTestKit.Id("bob"), "BOB"));
            social.Team.OpenPanel();
            Assert.That(Words(1), Does.Contain("LEADER"));
            Assert.That(Words(3), Does.Contain("MEMBER"));
            ((GDict)kit.Link.MemberList[0])["away"] = true;
            ((GDict)kit.Link.MemberList[2])["away"] = true;
            kit.Link.FireGroup();                   // (the panel is open: it follows)
            Assert.That(Words(1), Does.Contain("LEADER  ·  AWAY"));
            Assert.That(Words(2), Does.Contain("YOU"));
            Assert.That(Words(3), Does.Contain("AWAY"));
            ((GDict)kit.Link.MemberList[0]).Erase("away");
            ((GDict)kit.Link.MemberList[2]).Erase("away");
            kit.Link.FireGroup();
            Assert.That(Words(1), Does.Contain("LEADER"));
            Assert.That(Words(3), Does.Contain("MEMBER"));
        }
    }
}
