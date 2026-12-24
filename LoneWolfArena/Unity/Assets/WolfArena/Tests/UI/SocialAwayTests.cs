// Tests only: Assets/WolfArena/Tests/UI/SocialAwayTests.cs (EditMode, WolfArena.UI.Tests).
// A team while somebody is in another app (Tools/ported_from/gap_away.txt; not in the Godot game), over a fake online service: the
// GROUP CODE keypad of a join that nobody answers (it goes on for minutes: why nobody answers, CANCEL, another code, the pad closed),
// and AWAY in the TEAM panel. (On the places in the lobby: LobbyLineupTests. What the phones say to each other: CloudAwayTests.)
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI.Tests
{
    public sealed class SocialAwayTests
    {
        const string HINT = "Enter a friend's 10-digit GROUP CODE (with their JOIN BY CODE off, they are asked).";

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

        void Tap(string name)
        {
            var b = dialogs.Modal.Q<UiButton>(name);
            Assert.That(b, Is.Not.Null, name + " is there");
            Assert.That((UiLayout.IsVisible(b), b.Disabled), Is.EqualTo((true, false)), name + " can be tapped");
            b.EmitPressed();
        }

        /// The keypad's line, and whether it has CANCEL, a frame later.
        (string, bool) Pad()
        {
            social.Process(0.016);
            return (dialogs.Modal.Q<Label>("CodePadState").text, UiLayout.IsVisible(dialogs.Modal.Q("CodePadCancel")));
        }

        /// A code typed (from the clipboard), and JOIN.
        void Type(string code)
        {
            kit.Env.Clip = code;
            Tap("CodeKeyPaste");
            Tap("CodeKeyGo");
        }

        [Test]
        public void TheKeypadSaysWhyNobodyAnswers_AndCancelEndsTheJoin()
        {
            social.Group.OpenPad();
            Assert.That(Pad(), Is.EqualTo((HINT, false)));
            Type("4815162342");
            Assert.That(Pad(), Is.EqualTo(("LOOKING FOR THE GROUP...", true)));
            kit.Link.CodeQuietNow = true;           // (ten seconds without an answer)
            Assert.That(Pad(), Is.EqualTo(("NO ANSWER YET. THE LEADER MAY BE IN ANOTHER APP: ASK THEM TO OPEN THE GAME.\nOR IS THE CODE WRONG?", true)));
            Tap("CodePadCancel");
            Assert.That((kit.Link.CodeCancels, kit.Link.CodeState), Is.EqualTo((1, "")));
            Assert.That(Pad(), Is.EqualTo((HINT, false)), "the pad waits for a code again");
            Assert.That(social.Group.PadDigits, Is.EqualTo("4815162342"), "to put a digit right");
            Tap("CodeKeyGo");
            Assert.That(Pad(), Is.EqualTo(("LOOKING FOR THE GROUP...", true)));
            Assert.That(kit.Link.JoinedCodes, Is.EqualTo(new[] { "4815162342", "4815162342" }));
        }

        /// The leader opened his game: he is asked, or this player is in; at the end of the time there is no such group.
        [Test]
        public void TheKeypadFollowsTheJoinToItsEnd()
        {
            social.Group.OpenPad();
            Type("4815162342");
            kit.Link.CodeStateNow = "waiting";
            Assert.That(Pad(), Is.EqualTo(("ASKED THE LEADER...", true)));
            kit.Link.CodeStateNow = "none";
            Assert.That(Pad(), Is.EqualTo(("NO GROUP WITH THIS CODE", false)));
            Tap("CodeKeyBack");
            Tap("CodeKey_9");
            Tap("CodeKeyGo");
            Assert.That(kit.Link.JoinedCodes, Is.EqualTo(new[] { "4815162342", "4815162349" }), "CHANGE CODE is the pad itself");
            kit.Link.SetGroup("g5", (SocialTestKit.Id("ann"), "ANN"), (kit.Link.MyId, "NEO WOLF 7"));
            social.Process(0.016);
            Assert.That(dialogs.Modal, Is.Null, "in, without a tap");
            social.Process(0.016);
            Assert.That(kit.Link.CodeCancels, Is.EqualTo(0));
        }

        /// The pad closed: a join that nobody has answered ends with it (it would bring this player into the team minutes later); a leader
        /// who is asked now may still say yes, as ever.
        [TestCase("asking", 1)]
        [TestCase("waiting", 0)]
        public void AClosedKeypadEndsAJoinThatNobodyAnswers(string state, int cancels)
        {
            social.Group.OpenPad();
            Type("4815162342");
            kit.Link.CodeStateNow = state;
            social.Process(0.016);
            dialogs.CloseModal();
            social.Process(0.016);
            social.Process(0.016);
            Assert.That(kit.Link.CodeCancels, Is.EqualTo(cancels));
        }

        /// The keypad looked at and closed again, with a join that something else began: nothing ends.
        [Test]
        public void AKeypadThatAskedNothingEndsNothing()
        {
            kit.Link.CodeStateNow = "asking";
            social.Group.OpenPad();
            Assert.That(Pad().Item2, Is.False);
            dialogs.CloseModal();
            social.Process(0.016);
            Assert.That(kit.Link.CodeCancels, Is.EqualTo(0));
        }

        /// The keypad with its longest line stands on the lowest screen.
        [Test]
        public void TheKeypadWithItsLongestLineFitsOnTheScreen()
        {
            using var window = new GodotWindow(kit.Fonts);
            window.Show(dialogs.Root);
            social.Group.OpenPad();
            Type("4815162342");
            kit.Link.CodeQuietNow = true;
            Pad();
            window.LayOut();
            var pad = dialogs.Modal.Q("CodePad").worldBound;
            Assert.That((pad.yMin >= 0f, pad.yMax <= UiRoot.VIEWPORT_HEIGHT), Is.EqualTo((true, true)), "the pad " + pad);
            foreach (string name in new[] { "CodePadShown", "CodeKeyPaste", "CodePadCancel", "CodeKey_0", "CodeKeyGo", "CodePadState" })
            {
                var r = dialogs.Modal.Q(name).worldBound;
                Assert.That(r.height > 0f && r.yMin >= 0f && r.yMax <= UiRoot.VIEWPORT_HEIGHT, Is.True, name + " " + r);
            }
            Assert.That(dialogs.Modal.Q("CodeKeyPaste").worldBound.Overlaps(dialogs.Modal.Q("CodePadCancel").worldBound), Is.False);
        }

        // ---------------------------------------------------------------- the TEAM panel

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
