// Whom the player has asked into his team (SentInvites, not in Godot): each friend's own state, side by side; the question stands 25 s,
// a "no" is shown for 3 s, and then he can be asked again.
using NUnit.Framework;

namespace WolfArena.UI.Tests
{
    public class SentInvitesTests
    {
        [Test]
        public void EachFriendHasHisOwnQuestionAndItsTime()
        {
            var sent = new SentInvites();
            sent.Ask("a", "ANN");
            sent.Step(10.0);
            sent.Ask("b", "BOB");
            Assert.That(sent.Share("a"), Is.EqualTo(0.6f).Within(1e-5f));
            Assert.That(sent.Share("b"), Is.EqualTo(1f));
            sent.Step(15.0);
            Assert.That(sent.Of("a"), Is.EqualTo(SentInvites.State.None), "25 s without an answer: he can be asked again");
            Assert.That(sent.Of("b"), Is.EqualTo(SentInvites.State.Asked));
            sent.Ask("b", "BOB");
            Assert.That(sent.Share("b"), Is.EqualTo(1f), "asked again: the whole time");
        }

        [Test]
        public void ANoIsShownForThreeSecondsAndOneWhoComesIsForgotten()
        {
            var sent = new SentInvites();
            sent.Ask("a", "ANN");
            sent.Ask("b", "SAM");
            sent.Ask("c", "SAM");
            int before = sent.Changes;
            Assert.That(sent.Decline("NOBODY"), Is.False);
            Assert.That(sent.Changes, Is.EqualTo(before));
            Assert.That(sent.Decline("SAM"), Is.True);
            Assert.That(sent.Of("c"), Is.EqualTo(SentInvites.State.Declined), "of two with one name, the one asked last");
            Assert.That(sent.Of("b"), Is.EqualTo(SentInvites.State.Asked));
            Assert.That(sent.Share("c"), Is.EqualTo(0f));
            sent.Step(2.9);
            Assert.That(sent.Of("c"), Is.EqualTo(SentInvites.State.Declined));
            sent.Step(0.2);
            Assert.That(sent.Of("c"), Is.EqualTo(SentInvites.State.None));
            sent.Forget("a");
            Assert.That(sent.Of("a"), Is.EqualTo(SentInvites.State.None));
            Assert.That(sent.Changes, Is.EqualTo(before + 3), "each change is seen once");
        }
    }
}
